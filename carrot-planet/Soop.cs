using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CarrotDonation;

public sealed class Donation
{
    public readonly string Nick;
    public readonly int Count;
    public Donation(string nick, int count) { Nick = nick; Count = count; }
}

// Reads a SOOP broadcast's public chat like a viewer does (unofficial, no login). No Unity types here: runs off the main thread.
public class Soop
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    readonly string _bj;
    readonly Action<Donation> _onDonation;
    readonly Action<string> _log;
    readonly CancellationTokenSource _stop = new();

    public volatile string Status = "연결 중";
    public int Packets;

    public Soop(string bj, Action<Donation> onDonation, Action<string> log)
    {
        _bj = bj; _onDonation = onDonation; _log = log;
    }

    public void Start() => Task.Run(Loop);
    public void Stop() => _stop.Cancel();

    async Task Loop()
    {
        string last = null;
        while (!_stop.IsCancellationRequested)
        {
            try { await RunOnce(); }
            catch (Exception e) when (!_stop.IsCancellationRequested) { Status = "오류: " + e.Message; }
            catch { return; }
            if (Status != last) _log("SOOP: " + (last = Status));
            try { await Task.Delay(10000, _stop.Token); } catch { return; }
        }
    }

    async Task RunOnce()
    {
        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["bid"] = _bj, ["type"] = "live", ["pwd"] = "", ["player_type"] = "html5", ["stream_type"] = "common",
            ["quality"] = "HD", ["mode"] = "landing", ["from_api"] = "0", ["is_revive"] = "false",
        });
        using var res = await Http.PostAsync("https://live.sooplive.co.kr/afreeca/player_live_api.php?bjid=" + Uri.EscapeDataString(_bj), form, _stop.Token);
        res.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        var ch = json.RootElement.GetProperty("CHANNEL");
        if (ch.GetProperty("RESULT").ToString() != "1") { Status = "방송 꺼짐 (10초마다 재시도)"; return; }

        var host = ch.GetProperty("CHDOMAIN").GetString().ToLowerInvariant();
        var port = int.Parse(ch.GetProperty("CHPT").ToString()) + 1;
        var room = ch.GetProperty("CHATNO").ToString();

        using var ws = new ClientWebSocket();
        ws.Options.AddSubProtocol("chat");
        await ws.ConnectAsync(new Uri($"wss://{host}:{port}/Websocket/{Uri.EscapeDataString(_bj)}"), _stop.Token);
        await Send(ws, "0001", "\f\f\f16\f");

        var buf = new byte[16384];
        using var msg = new MemoryStream();
        // Receive and ping on one loop: sends never overlap, and a cancelled receive would abort the socket.
        var recv = ws.ReceiveAsync(new ArraySegment<byte>(buf), _stop.Token);
        var ping = Task.Delay(60000, _stop.Token);
        while (true)
        {
            if (await Task.WhenAny(recv, ping) == ping)
            {
                await ping;
                await Send(ws, "0000", "\f");
                ping = Task.Delay(60000, _stop.Token);
                continue;
            }
            var r = await recv;
            if (r.MessageType == WebSocketMessageType.Close) break;
            msg.Write(buf, 0, r.Count);
            if (r.EndOfMessage)
            {
                var text = Encoding.UTF8.GetString(msg.GetBuffer(), 0, (int)msg.Length);
                msg.SetLength(0);
                Packets++;
                var code = Code(text);
                if (code == "0001") await Send(ws, "0002", "\f" + room + "\f\f\f\f\f");
                else if (code == "0002") { Status = "연결됨"; _log("SOOP: 연결됨"); }
                else if (Parse(text) is { } d) _onDonation(d);
            }
            recv = ws.ReceiveAsync(new ArraySegment<byte>(buf), _stop.Token);
        }
        Status = "끊김 (재연결 중)";
    }

    Task Send(ClientWebSocket ws, string code, string body)
    {
        var bytes = Encoding.UTF8.GetBytes($"\u001b\t{code}{Encoding.UTF8.GetByteCount(body):D6}00{body}");
        return ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, _stop.Token);
    }

    static string Code(string p) => p.Length >= 14 && p.StartsWith("\u001b\t", StringComparison.Ordinal) ? p.Substring(2, 4) : "";

    // Balloon, video balloon, ad balloon. Nicknames come from viewers, so markup characters are removed.
    public static Donation Parse(string packet)
    {
        var (nick, count) = Code(packet) switch { "0018" => (3, 4), "0105" => (4, 5), "0087" => (4, 10), _ => (0, 0) };
        if (count == 0) return null;
        var f = packet.Split('\f');
        if (f.Length <= count || !int.TryParse(f[count], out var n) || n <= 0) return null;
        var name = f[nick].Replace("<", "").Replace(">", "").Replace("\n", "").Trim();
        return new Donation(name.Length == 0 ? "익명" : name.Length > 20 ? name.Substring(0, 20) : name, n);
    }
}
