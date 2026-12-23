using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace SoopDonation
{
    // 공식 SOOP Chat SDK 연동 페이지를 이 PC(localhost)에만 띄우고, 후원 개수와 지정 단어 신호를 게임에 넘김.
    // 닉네임과 채팅 내용은 게임으로 오지 않음. 게임 API는 메인 스레드에서만 써야 하므로 받은 값은 큐에 넣기만 함.
    public static class Bridge
    {
        public static readonly ConcurrentQueue<int> Balloons = new ConcurrentQueue<int>();
        public static string Error { get; private set; }
        public static bool Running => _http != null;
        public static bool Connected => Environment.TickCount64 < Interlocked.Read(ref _aliveUntil);

        static HttpListener _http;
        static int _port, _chats, _issued, _tab; // _issued: 마지막으로 내준 페이지 번호, _tab: 지금 후원을 보낼 수 있는 페이지 번호
        static long _aliveUntil;
        static string _html, _key;
        static Action<string> _log;

        static string Origin => $"http://localhost:{_port}";
        // 쿠키는 포트를 구분하지 않아 이름에 포트를 넣음
        static string CookieName => "soopbridge" + _port;

        public static int TakeChats() => Interlocked.Exchange(ref _chats, 0);

        // word: 채팅에서 찾을 단어. 비우면 채팅을 전혀 보지 않음.
        public static void Start(string title, string word, string clientId, string clientSecret, int port, Action<string> log)
        {
            Stop();
            Error = null; _port = port; _log = log;
            if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret)) { log("Bridge off (no ClientId/ClientSecret)"); return; }
            _key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            using (var r = new StreamReader(typeof(Bridge).Assembly.GetManifestResourceStream("SoopDonation.bridge.html")))
                _html = r.ReadToEnd().Replace("/*CFG*/", $"window.CFG={{/*TAB*/title:{Js(title)},word:{Js(word)},clientId:{Js(clientId.Trim())},clientSecret:{Js(clientSecret.Trim())}}};");
            var http = new HttpListener();
            try
            {
                http.Prefixes.Add(Origin + "/");
                http.Start();
                _http = http;
                http.BeginGetContext(OnRequest, http);
                log($"Bridge running at {Origin}/");
            }
            catch (Exception e)
            {
                _http = null;
                Error = $"포트 {port}을(를) 열 수 없어요. 설정 파일의 Port와 SOOP Redirect URL을 같은 다른 번호로 바꿔 주세요.";
                log($"Bridge failed on port {port}: {e.Message}");
            }
        }

        public static void Stop()
        {
            var h = _http; _http = null;
            Interlocked.Exchange(ref _aliveUntil, 0);
            h?.Close();
        }

        // 게임에서 연 브라우저만 키를 받음: 실행마다 바뀌는 값을 주소로 넘기고 바로 쿠키로 바꿈
        public static string OpenUrl => $"{Origin}/open?k={_key}";
        public static void Open() { if (Running) Process.Start(new ProcessStartInfo(OpenUrl) { UseShellExecute = true }); }

        static void OnRequest(IAsyncResult ar)
        {
            var http = (HttpListener)ar.AsyncState;
            HttpListenerContext ctx;
            try { ctx = http.EndGetContext(ar); http.BeginGetContext(OnRequest, http); } catch { return; }
            try { Handle(ctx); }
            catch (Exception e) { _log("Bridge request failed: " + e.Message); try { ctx.Response.Abort(); } catch { } }
        }

        static void Handle(HttpListenerContext ctx)
        {
            var req = ctx.Request;
            var path = req.Url.AbsolutePath;
            if (req.HttpMethod == "GET" && path == "/open" && Same(req.QueryString["k"]))
            {
                // Lax: SOOP 로그인 후 돌아올 때(최상위 이동)는 쿠키가 필요하므로 Strict는 쓸 수 없음. 다른 사이트의 POST에는 안 실림.
                ctx.Response.AppendHeader("Set-Cookie", $"{CookieName}={_key}; Path=/; HttpOnly; SameSite=Lax");
                ctx.Response.RedirectLocation = "/";
                Reply(ctx, 302, "text/plain", "");
                return;
            }
            if (!Same(req.Cookies[CookieName]?.Value)) { Reply(ctx, 403, "text/plain; charset=utf-8", "게임에서 F9를 누른 뒤 F10으로 연동 페이지를 열어 주세요."); return; }
            if (req.HttpMethod == "GET" && path == "/")
            {
                // 페이지마다 번호만 주고, 권한은 /claim(POST)으로만 넘김. 여는 것만으로는 쓰던 페이지가 중지되지 않음.
                // own: 게임이나 이 페이지에서 연 경우. 다른 사이트가 연 페이지는 사용자가 버튼을 눌러야 시작함.
                var own = req.Headers["Sec-Fetch-Site"] is "none" or "same-origin";
                Reply(ctx, 200, "text/html; charset=utf-8", _html.Replace("/*TAB*/", $"tab:{Interlocked.Increment(ref _issued)},own:{(own ? "true" : "false")},"));
                return;
            }
            if (req.HttpMethod != "POST") { Reply(ctx, 404, "text/plain", "not found"); return; }

            var origin = req.Headers["Origin"];
            if (origin != Origin) { Reply(ctx, 403, "text/plain", "forbidden"); return; }
            if (path == "/claim")
            {
                if (!int.TryParse(req.Headers["X-Tab"], out var t) || t < 1 || t > Volatile.Read(ref _issued)) { Reply(ctx, 400, "text/plain", "bad tab"); return; }
                Volatile.Write(ref _tab, t);
                Reply(ctx, 200, "text/plain", "ok");
                return;
            }
            // 마지막으로 시작한 페이지만 받음. 두 개를 열어도 후원이 두 번 반영되지 않음.
            if (req.Headers["X-Tab"] != Volatile.Read(ref _tab).ToString()) { Reply(ctx, 409, "text/plain", "newer page is open"); return; }
            if (path == "/balloon")
            {
                if (req.ContentLength64 is < 1 or > 9) { Reply(ctx, 400, "text/plain", "bad count"); return; }
                using var r = new StreamReader(req.InputStream);
                if (!int.TryParse(r.ReadToEnd(), out var n) || n <= 0) { Reply(ctx, 400, "text/plain", "bad count"); return; }
                Balloons.Enqueue(n);
            }
            else if (path == "/chat") Interlocked.Increment(ref _chats);
            else if (path == "/alive") Interlocked.Exchange(ref _aliveUntil, Environment.TickCount64 + 90000); // 숨은 탭은 타이머가 1분에 1번까지 느려짐
            else { Reply(ctx, 404, "text/plain", "not found"); return; }
            Reply(ctx, 200, "text/plain", "ok");
        }

        static bool Same(string s) => s != null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(s), Encoding.UTF8.GetBytes(_key));
        static string Js(string s) => JsonSerializer.Serialize(s ?? "").Replace("<", "\\u003c");

        static void Reply(HttpListenerContext ctx, int code, string type, string body)
        {
            var bytes = Encoding.UTF8.GetBytes(body);
            var res = ctx.Response;
            res.StatusCode = code; res.ContentType = type; res.ContentLength64 = bytes.Length;
            res.Headers["Cache-Control"] = "no-store";
            res.Headers["X-Frame-Options"] = "DENY";
            res.Headers["X-Content-Type-Options"] = "nosniff";
            res.OutputStream.Write(bytes, 0, bytes.Length);
            res.Close();
        }
    }
}
