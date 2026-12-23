using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MelonLoader;

namespace PotatoDonation
{
    // 임시 연동: 공식 SDK 대신 SOOP 방송 채팅 서버에 익명으로 접속해 공개 채팅의 별풍선/채팅을 읽음.
    // 프로토콜은 비공식(soop4j 참고) → SOOP이 바꾸면 깨질 수 있음. 공식 SDK 승인 나면 그쪽으로.
    public static class SoopChatReader
    {
        const string Starter = "\u001b\t", Sep = "\f";
        static string _bj = "";
        static Action<int> _onBalloon;
        static Action _onPotatoChat;
        static CancellationTokenSource _cts;
        public static string Status { get; private set; } = "off";
        public static bool LogUnknown; // 도전미션 등 새 패킷 찾을 때만 cfg에서 켬 (시청자 ID가 로그에 남음)

        public static void Start(string bjId, Action<int> onBalloon, Action onPotatoChat)
        {
            _bj = (bjId ?? "").Trim();
            if (_bj.Length == 0) { Status = "off (BjId empty)"; return; }
            _onBalloon = onBalloon; _onPotatoChat = onPotatoChat;
            _cts = new CancellationTokenSource();
            new Thread(Run) { IsBackground = true }.Start(); // 람다 금지: Il2Cpp 참조 환경에서 NullableAttribute 오류
        }

        public static void Stop() => _cts?.Cancel();

        static void Run()
        {
            try { Loop(_cts.Token).Wait(); }
            catch (AggregateException) { } // 게임 종료/재연결로 취소됨: 정상. 안 잡으면 종료 시 스레드 예외로 튕길 수 있음
        }

        static async Task Loop(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try { await RunOnce(ct); }
                catch (Exception e) when (!ct.IsCancellationRequested) { Status = "error: " + e.Message; MelonLogger.Warning("SOOP chat: " + e.Message); }
                try { await Task.Delay(10000, ct); } catch (OperationCanceledException) { } // 방송 꺼짐/끊김 → 10초 후 재시도
            }
        }

        static async Task RunOnce(CancellationToken ct)
        {
            Status = "looking up broadcast";
            using var http = new HttpClient();
            var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["bid"] = _bj, ["type"] = "live", ["pwd"] = "", ["player_type"] = "html5", ["stream_type"] = "common",
                ["quality"] = "HD", ["mode"] = "landing", ["from_api"] = "0", ["is_revive"] = "false",
            });
            var resp = await http.PostAsync("https://live.sooplive.co.kr/afreeca/player_live_api.php?bjid=" + Uri.EscapeDataString(_bj), form, ct);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var ch = doc.RootElement.GetProperty("CHANNEL");
            if (ch.GetProperty("RESULT").GetInt32() != 1) { Status = "broadcast offline, retrying"; return; }
            string domain = ch.GetProperty("CHDOMAIN").GetString().ToLowerInvariant();
            int port = int.Parse(ch.GetProperty("CHPT").GetString()) + 1;
            string chatNo = ch.GetProperty("CHATNO").GetString();

            using var ws = new ClientWebSocket();
            ws.Options.AddSubProtocol("chat");
            await ws.ConnectAsync(new Uri($"wss://{domain}:{port}/Websocket/{Uri.EscapeDataString(_bj)}"), ct);
            await Send(ws, "0001", Sep + Sep + Sep + "16" + Sep, ct);
            Status = "connecting";
            MelonLogger.Msg($"SOOP chat: connected to {domain}:{port} for {_bj}");

            using var ping = new Timer(Ping, ws, 60000, 60000);
            var buf = new byte[65536];
            var msg = new List<byte>();
            while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                var r = await ws.ReceiveAsync(buf, ct);
                if (r.MessageType == WebSocketMessageType.Close) break;
                msg.AddRange(new ArraySegment<byte>(buf, 0, r.Count));
                if (!r.EndOfMessage) continue;
                string packet = Encoding.UTF8.GetString(msg.ToArray()); msg.Clear();
                if (packet.Length < 14 || !packet.StartsWith(Starter)) continue;
                string type = packet.Substring(2, 4);
                var p = packet.Split(Sep);
                switch (type)
                {
                    case "0001": await Send(ws, "0002", Sep + chatNo + Sep + Sep + Sep + Sep + Sep, ct); break; // 접속 확인 → 채팅방 입장
                    case "0002": Status = "connected"; MelonLogger.Msg("SOOP chat: joined room"); break;
                    case "0005": if (p.Length > 1 && p[1].Contains("감자")) _onPotatoChat(); break; // 채팅: [1]=메시지
                    case "0018": Balloon(p, 4, 3); break;  // 별풍선: [3]=닉네임 [4]=개수
                    case "0105": Balloon(p, 5, 4); break;  // 영상풍선
                    case "0087": Balloon(p, 10, 4); break; // 애드벌룬
                    // 핑/입퇴장/시청자 목록/이모티콘/방 정보 등 확인된 일상 패킷: 무시
                    case "0000": case "0004": case "0012": case "0127": case "0109": case "0148":
                    case "0054": case "0090": case "0094": case "0104": case "0019": case "0021": case "0110": break;
                    default:
                        // ponytail: 도전미션 패킷 번호를 아직 모름 → LogUnknownPackets=true로 켜고 찾으면 case 추가.
                        if (LogUnknown) MelonLogger.Msg($"SOOP pkt {type}: {packet.Substring(14, Math.Min(300, packet.Length - 14)).Replace(Sep, "|")}");
                        break;
                }
            }
            Status = "disconnected, retrying";
        }

        static void Balloon(string[] p, int countIdx, int nickIdx)
        {
            if (p.Length <= countIdx || !int.TryParse(p[countIdx], out var n) || n <= 0) return;
            MelonLogger.Msg($"SOOP balloon x{n}"); // ponytail: 닉네임은 로그에 안 남김 (콘솔 한글 깨짐)
            _onBalloon(n);
        }

        static void Ping(object state)
        {
            var ws = (ClientWebSocket)state;
            if (ws.State == WebSocketState.Open) _ = Send(ws, "0000", Sep, CancellationToken.None);
        }

        static readonly SemaphoreSlim SendLock = new SemaphoreSlim(1, 1); // 핑과 입장 패킷 동시 전송 방지

        static async Task Send(ClientWebSocket ws, string code, string body, CancellationToken ct)
        {
            string pkt = Starter + code + Encoding.UTF8.GetByteCount(body).ToString("D6") + "00" + body;
            await SendLock.WaitAsync(ct);
            try { await ws.SendAsync(Encoding.UTF8.GetBytes(pkt), WebSocketMessageType.Text, true, ct); }
            finally { SendLock.Release(); }
        }
    }
}
