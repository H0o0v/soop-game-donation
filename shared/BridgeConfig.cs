using System;
using System.Diagnostics;
using System.IO;
using MelonLoader;

namespace SoopDonation
{
    // UserData\MelonPreferences.cfg의 앱 키를 읽어 Bridge를 켬. 게임 실행 중에 파일을 고쳐도 3초 안에 반영.
    // (안 하면 게임을 끌 때 MelonLoader가 메모리의 옛 값으로 파일을 덮어씀)
    public static class BridgeConfig
    {
        static MelonPreferences_Category _cat;
        static MelonPreferences_Entry<string> _id, _secret;
        static MelonPreferences_Entry<int> _port;
        static string _title, _word, _running;
        static Action<string> _log;
        static DateTime _time, _next;

        public static string FilePath => Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "MelonPreferences.cfg");

        public static void Init(string category, string title, string word, Action<string> log)
        {
            _title = title; _word = word; _log = log;
            _cat = MelonPreferences.CreateCategory(category);
            _id = _cat.CreateEntry("ClientId", "", description: "SOOP Developers Client ID");
            _secret = _cat.CreateEntry("ClientSecret", "", description: "SOOP Developers Client Secret. Never share this file or show it on stream");
            _port = _cat.CreateEntry("Port", 8787, description: "Local page port. SOOP Redirect URL = http://localhost:<Port>/");
            _cat.SaveToFile(false);
            _time = File.GetLastWriteTimeUtc(FilePath);
            Apply();
        }

        public static void Tick()
        {
            if (DateTime.UtcNow < _next) return;
            _next = DateTime.UtcNow.AddSeconds(3);
            var t = File.GetLastWriteTimeUtc(FilePath);
            if (t == _time) return;
            _time = t;
            _cat.LoadFromFile(false);
            Apply();
        }

        static void Apply()
        {
            var now = $"{_id.Value}\n{_secret.Value}\n{_port.Value}";
            if (now == _running) return;
            _running = now;
            Bridge.Start(_title, _word, _id.Value, _secret.Value, _port.Value, _log);
        }

        // F9 창에 보여줄 상태
        public static string Status =>
            Bridge.Error ?? (!Bridge.Running ? "꺼짐 (설정 파일에 ClientId와 ClientSecret을 넣어 주세요)"
            : Bridge.Connected ? "연결됨" : "연동 페이지에서 로그인해 주세요 (F10)");
    }
}
