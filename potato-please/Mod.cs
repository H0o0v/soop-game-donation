using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using MelonLoader;
using Il2CppPotatoPeeler;
using UnityEngine;
using UnityEngine.InputSystem;
using Random = System.Random;

[assembly: MelonInfo(typeof(PotatoDonation.Mod), "PotatoDonation", "1.0.0", "PotatoDonation")]
[assembly: MelonGame(null, "PotatoPlease")]

namespace PotatoDonation
{
    // 로그는 영어: MelonLoader 콘솔이 한글을 깨뜨림.
    public class Mod : MelonMod
    {
        static readonly ConcurrentQueue<int> Balloons = new ConcurrentQueue<int>();
        static int PotatoChats; // "감자" 채팅 수 (HTTP/SOOP 스레드에서 증가, 메인 스레드에서 소비)
        public static Mod Instance { get; private set; }
        public string BjId => _bjId.Value;
        public bool HasOfficialSdk => !string.IsNullOrWhiteSpace(_clientId.Value);
        public static void AddPotatoChats(int n) => System.Threading.Interlocked.Add(ref PotatoChats, n);
        public void OpenWebPage()
        {
            if (_http == null) { Debuffs.ShowBanner(BridgeError ?? "공식 SDK 웹 연동이 꺼져 있어요 (cfg에 ClientId를 넣고 게임 재시작)"); return; }
            Process.Start(new ProcessStartInfo(Url) { UseShellExecute = true });
        }

        // 인게임 창에서 방송국 ID 저장 → cfg에 쓰고 바로 재연결
        public void SetBjId(string id)
        {
            _bjId.Value = (id ?? "").Trim();
            _cat.SaveToFile(false);
            _cfgTime = File.GetLastWriteTimeUtc(CfgPath);
            StartSoop();
        }
        MelonPreferences_Entry<string> _clientId, _clientSecret;
        MelonPreferences_Entry<int> _port;
        HttpListener _http;

        string Url => $"http://localhost:{_port.Value}/";

        public override void OnInitializeMelon()
        {
            Instance = this;
            var cat = MelonPreferences.CreateCategory("PotatoDonation");
            _clientId = cat.CreateEntry("ClientId", "", description: "SOOP Developers Client ID");
            _clientSecret = cat.CreateEntry("ClientSecret", "", description: "SOOP Developers Client Secret");
            _port = cat.CreateEntry("Port", 8787, description: "Local bridge port. SOOP Redirect URL = http://localhost:<Port>/");
            _bjId = cat.CreateEntry("BjId", "", description: "Temporary link: your SOOP station ID (reads public chat, no login). Empty = off");
            _cat = cat;
            SoopChatReader.LogUnknown = cat.CreateEntry("LogUnknownPackets", false,
                description: "Debug: log unknown SOOP chat packets (may include viewer IDs). Keep false").Value;
            cat.SaveToFile(false);
            _cfgTime = File.GetLastWriteTimeUtc(CfgPath);
            StartSoop();
            MissingMenu.LoadRecords(); // 3일 지난 지급 기록 삭제

            // 웹 브리지는 공식 SDK(ClientId 있음)일 때만 필요. 임시 연동만 쓰면 포트를 열지 않음.
            if (!HasOfficialSdk) { LoggerInstance.Msg("Web bridge off (no ClientId). F9 = in-game panel"); return; }
            try
            {
                _http = new HttpListener();
                _http.Prefixes.Add(Url);
                _http.Start();
                _http.BeginGetContext(OnRequest, null);
                LoggerInstance.Msg($"Bridge running at {Url} (F9 = in-game panel)");
            }
            catch (Exception e)
            {
                // 다른 프로그램이 포트를 쓰는 중 등: 모드의 나머지 기능은 그대로 동작
                _http = null;
                BridgeError = $"포트 {_port.Value}을(를) 열 수 없어요. cfg의 Port를 다른 번호로 바꾸고 SOOP Redirect URL도 맞춰 주세요.";
                LoggerInstance.Warning($"Web bridge failed on port {_port.Value}: {e.Message}");
            }
        }

        public static string BridgeError;

        public override void OnDeinitializeMelon() { _http?.Close(); SoopChatReader.Stop(); }

        // 게임 실행 중에 cfg를 고쳐도 반영: 3초마다 파일 시각 확인 → 다시 읽고 BjId 바뀌면 재연결.
        // (안 하면 종료 시 MelonLoader가 메모리의 옛 값으로 cfg를 덮어씀)
        MelonPreferences_Entry<string> _bjId;
        MelonPreferences_Category _cat;
        DateTime _cfgTime, _nextCfgCheck;
        string _runningBj;
        static string CfgPath => Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "MelonPreferences.cfg");

        void StartSoop()
        {
            if (_bjId.Value == _runningBj) return;
            SoopChatReader.Stop();
            _runningBj = _bjId.Value;
            SoopChatReader.Start(_runningBj, n => Balloons.Enqueue(n), () => System.Threading.Interlocked.Increment(ref PotatoChats));
            LoggerInstance.Msg($"SOOP chat: {SoopChatReader.Status} (bj set={_runningBj.Length > 0})");
        }

        void CheckCfg()
        {
            if (DateTime.UtcNow < _nextCfgCheck) return;
            _nextCfgCheck = DateTime.UtcNow.AddSeconds(3);
            var t = File.GetLastWriteTimeUtc(CfgPath);
            if (t == _cfgTime) return;
            _cfgTime = t;
            _cat.LoadFromFile(false);
            StartSoop();
        }

        // HttpListener 스레드. 게임 API는 메인 스레드에서만 → 큐에 넣고 OnUpdate에서 처리.
        void OnRequest(IAsyncResult ar)
        {
            HttpListenerContext ctx;
            try { ctx = _http.EndGetContext(ar); } catch { return; }
            _http.BeginGetContext(OnRequest, null);
            try
            {
                var req = ctx.Request;
                // 다른 사이트가 브라우저로 몰래 POST 하는 것 차단: 같은 출처만 허용
                var origin = req.Headers["Origin"];
                if (req.HttpMethod == "POST" && origin != null && origin.TrimEnd('/') != Url.TrimEnd('/'))
                { Reply(ctx, 403, "text/plain", "forbidden"); return; }

                if (req.HttpMethod == "POST" && req.Url.AbsolutePath == "/balloon"
                    && int.TryParse(new StreamReader(req.InputStream).ReadToEnd(), out var count) && count > 0)
                {
                    Balloons.Enqueue(count);
                    Reply(ctx, 200, "text/plain", "ok");
                }
                else if (req.HttpMethod == "POST" && req.Url.AbsolutePath == "/chat")
                {
                    System.Threading.Interlocked.Increment(ref PotatoChats);
                    Reply(ctx, 200, "text/plain", "ok");
                }
                else
                    // 키는 HTML 안에 넣음: 별도 .js로 주면 다른 사이트가 <script>로 읽어갈 수 있음
                    Reply(ctx, 200, "text/html; charset=utf-8", Page().Replace("/*CFG*/",
                        $"window.CFG={{clientId:{Js(_clientId.Value)},clientSecret:{Js(_clientSecret.Value)}}};"));
            }
            catch (Exception e) { LoggerInstance.Error(e.ToString()); try { ctx.Response.Abort(); } catch { } }
        }

        static string Js(string s) => System.Text.Json.JsonSerializer.Serialize(s ?? "").Replace("<", "\\u003c");

        static string Page()
        {
            using var s = typeof(Mod).Assembly.GetManifestResourceStream("PotatoDonation.bridge.html");
            return new StreamReader(s).ReadToEnd();
        }

        static void Reply(HttpListenerContext ctx, int code, string type, string body)
        {
            var bytes = Encoding.UTF8.GetBytes(body);
            ctx.Response.StatusCode = code;
            ctx.Response.ContentType = type;
            ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
            ctx.Response.Close();
        }

        public override void OnGUI() { Debuffs.OnGUI(); Panel.OnGUI(); MissingMenu.OnGUI(); }

        public override void OnUpdate()
        {
            while (Balloons.TryDequeue(out var n)) Effects.OnBalloon(n);
            Effects.OnPotatoChats(System.Threading.Interlocked.Exchange(ref PotatoChats, 0));
            Effects.Tick();
            CheckCfg();
            Panel.Tick();

            var kb = Keyboard.current;
            if (kb == null) return;
            if (Panel.Open) Panel.Typing(kb); else MissingMenu.Update(kb); // ID 입력 중 W/S가 메뉴를 움직이지 않게
            if (kb[Key.F9].wasPressedThisFrame) Panel.Toggle();
        }
    }

    public static class Effects
    {
        static readonly Random Rng = new Random();
        static DateTime Now => DateTime.UtcNow;

        // 가이드 사이트의 개수표. 정확히 그 개수일 때만 발동.
        public static void OnBalloon(int count)
        {
            MelonLogger.Msg($"Balloon x{count}");
            switch (count)
            {
                case 33: Change(+1, 700, 1300); break;
                case 330: Change(+1, 7000, 15000); break;
                case 34: Change(-1, 100, 700); break;
                case 340: Change(-1, 1000, 8000); break;
                case 100: StartPotatoChat(); break;
                case 200: Storm(); break;
                case 1000: Fever(); break;
                case 50: Debuffs.Roulette(); break;
                case 51: Debuffs.Angel(); break;
                case 112: VeggieOrder.Order(); break;
                case 77: Money.Change(+1); break;
                case 78: Money.Change(-1); break;
                default: break;
            }
        }

        static PotatoPileActivator Activator()
        {
            var a = EndGameDirector.Instance?.activator;
            if (a == null) MelonLogger.Warning("Not in gameplay");
            return a;
        }

        // ---- 피버타임 (1000개): 90초 동안 증감 2배, 또 터지면 90초 연장 ----
        static DateTime _feverUntil;
        public static int Mult => Now < _feverUntil ? 2 : 1;

        public static void AddPotatoes(int n, string why) { _toSpawn += n; MelonLogger.Msg($"[{why}] +{n} queued, {_toSpawn} to drop"); }

        // 마당 문 해금 여부. ponytail: 직접 플래그를 못 찾아 스토리 단계로 추정. 틀리면 로그의 stage/canOpen 보고 조정.
        public static bool DoorOpen()
        {
            var d = EndGameDirector.Instance;
            if (d == null) return true;
            bool open = d.Current >= EndGameDirector.Stage.Inside || d.Current == EndGameDirector.Stage.Waiting;
            MelonLogger.Msg($"  door check: stage={d.Current} canOpen={d.CanOpenDoor} -> open={open}");
            return open;
        }

        static void Fever()
        {
            _feverUntil = (Now > _feverUntil ? Now : _feverUntil).AddSeconds(90);
            MelonLogger.Msg($"FEVER until {_feverUntil.ToLocalTime():HH:mm:ss}");
        }

        static void Change(int sign, int min, int max)
        {
            var a = Activator();
            if (a == null) return;
            int n = Rng.Next(min, max + 1) * Mult;
            string tag = (sign > 0 ? "increase +" : "decrease -") + n + (Mult > 1 ? " (fever)" : "");
            // 증가: RefillPile은 숫자만 올리고 실제 감자는 거의 안 만듦 → 하나씩 떨어뜨림.
            // 감소: RefillPile로 낮추면 실제 감자가 사라짐 (v0.1.0에서 확인).
            if (sign > 0) { _toSpawn += n; MelonLogger.Msg($"[{tag}] queued, {_toSpawn} to drop"); }
            else
            {
                int before = EndGameDirector.Instance.PileRemaining;
                a.RefillPile(Math.Max(0, before - n));
                MelonLogger.Msg($"[{tag}] pile {before} -> {EndGameDirector.Instance.PileRemaining}");
            }
        }

        // ---- 감자감자 (100개): 1분 동안 "감자" 채팅 1개당 감자 추가, 1회당 최대 1000채팅, 중첩 ----
        // 마당 문 열기 전 1개 / 후 20개 (DoorOpen 추정 사용)
        static int PerChat => DoorOpen() ? 20 : 1;
        static readonly System.Collections.Generic.List<(DateTime until, int left)> _chatWindows = new();

        static void StartPotatoChat()
        {
            _chatWindows.Add((Now.AddSeconds(60), 1000));
            MelonLogger.Msg($"POTATO CHAT started ({_chatWindows.Count} active)");
        }

        public static void OnPotatoChats(int chats)
        {
            _chatWindows.RemoveAll(w => w.until < Now || w.left <= 0);
            if (chats <= 0 || _chatWindows.Count == 0) return;
            int per = PerChat; // 문 상태 확인은 묶음당 1번
            for (int c = 0; c < chats; c++)
                for (int i = 0; i < _chatWindows.Count; i++)
                    if (_chatWindows[i].left > 0)
                    {
                        _chatWindows[i] = (_chatWindows[i].until, _chatWindows[i].left - 1);
                        _toSpawn += per * Mult;
                    }
        }

        // ---- 눈보라 (200개): 2분간 감자 얼리기 + 정전 + 시야 흐림, 끝나면 녹임 ----
        // Strike/DebugStrike는 더미를 pileAfterStorm으로 깎으니(CullPile) 절대 안 씀.
        static DateTime _stormEnd;
        static float _volumeWeightBefore = -1f;

        static void Storm()
        {
            if (Activator() == null) return;
            var s = SnowStorm.Instance;

            // v0.7.1 테스트에서 감자가 실제로 얼었음 (사용자 확인) → 게임 원래 함수 사용
            if (s != null) Try("FreezeYard", s.FreezeYard);
            Power.Off();
            if (s != null)
            {
                Try("snowfall", () => s.SetEmission(true));
                Try("storm volume", () =>
                {
                    var v = s.stormVolume;
                    if (v == null) { MelonLogger.Msg("  no stormVolume"); return; }
                    if (_volumeWeightBefore < 0) _volumeWeightBefore = v.weight;
                    v.weight = 1f;
                });
            }
            else MelonLogger.Msg("  no SnowStorm in scene (visual effects skipped)");

            _stormEnd = (Now > _stormEnd ? Now : _stormEnd).AddSeconds(120);
            MelonLogger.Msg($"STORM until {_stormEnd.ToLocalTime():HH:mm:ss}");
        }

        static void EndStorm()
        {
            _stormEnd = default;
            var s = SnowStorm.Instance;
            if (s != null) { Try("ThawAll", s.ThawAll); Try("ClearFrost", s.ClearFrost); } // FreezeYard와 짝
            var v = s?.stormVolume;
            if (v != null && _volumeWeightBefore >= 0) { v.weight = _volumeWeightBefore; _volumeWeightBefore = -1f; }
            MelonLogger.Msg("STORM end (power auto-restores 5 min after cut, or flip the lever)");
        }

        static void Try(string name, Action act)
        {
            try { act(); MelonLogger.Msg($"  storm step ok: {name}"); }
            catch (Exception e) { MelonLogger.Warning($"  storm step failed: {name}: {e.Message}"); }
        }

        public static void Tick()
        {
            DropPotatoes();
            Debuffs.Tick();
            VeggieOrder.Tick();
            if (_stormEnd != default && Now >= _stormEnd) EndStorm();
        }

        // ---- 실제 감자 떨어뜨리기: 더미 꼭대기에서 프레임당 조금씩 ----
        const int DropPerFrame = 30;
        static int _toSpawn, _dropped, _dropFailed;
        static DateTime _nextDropLog;

        static void DropPotatoes()
        {
            if (_toSpawn <= 0) return;
            var a = EndGameDirector.Instance?.activator;
            var pile = a?.PileRenderer;
            if (pile == null) return;
            pile.EnsureField(); // 점유 필드가 없으면 SpawnGrain이 무조건 실패 (ISIL로 확인). 있으면 즉시 반환.
            var b = pile.PileBounds;
            for (int i = 0; i < DropPerFrame && _toSpawn > 0; i++)
            {
                var pos = new Vector3(
                    b.center.x + (float)(Rng.NextDouble() - 0.5) * b.size.x * 0.6f,
                    b.max.y - 0.3f, // 더미 범위(Bounds) 안이어야 생성됨 (ISIL로 확인)
                    b.center.z + (float)(Rng.NextDouble() - 0.5) * b.size.z * 0.6f);
                // activator.SpawnGrain은 활성 감자가 없으면 거절 → 더미에 직접 생성
                if (!pile.SpawnGrain(pos, UnityEngine.Random.rotation, 1f, a.RandomVariant(), new Vector3(0, -3f, 0)))
                {
                    _dropFailed++; // 동시에 움직이는 감자 한도 등 → 다음 프레임에 재시도
                    break;
                }
                _toSpawn--; _dropped++;
            }
            if (Now >= _nextDropLog || _toSpawn == 0)
            {
                _nextDropLog = Now.AddSeconds(2);
                MelonLogger.Msg($"drop: dropped={_dropped} failedFrames={_dropFailed} left={_toSpawn} pile={EndGameDirector.Instance.PileRemaining} " +
                    $"awake={a.AwakeGrainCount}/{pile.maxAwakeGrains}");
            }
        }
    }
}
