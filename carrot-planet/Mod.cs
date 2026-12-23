using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Il2CppCarrotPlanet;
using Il2CppCarrotPlanet.Net;
using Il2CppCarrotPlanet.UI;
using HarmonyLib;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;
using UnityEngine.InputSystem;

[assembly: MelonInfo(typeof(CarrotDonation.Mod), "CarrotDonation", "1.2.0", "local")]
[assembly: MelonGame("Carrot Cult", "Carrot Planet")]

namespace CarrotDonation;

// The game's ServerCheat* functions silently return unless CheatScreen.Commands is true (off in release builds).
// Opened only while one of our events runs, so the game's own cheat keys and console stay locked.
[HarmonyPatch(typeof(CheatScreen), nameof(CheatScreen.Commands), MethodType.Getter)]
static class CheatGate
{
    public static bool Open;
    static void Postfix(ref bool __result) => __result |= Open;

    public static void Run(Action a)
    {
        Open = true;
        try { a(); }
        finally { Open = false; }
    }
}

public class Mod : MelonMod
{
    const string TestDonor = "테스트후원";
    static string Donor = TestDonor;
    static readonly System.Random Rng = new();

    static NetPlayer _target; // whose broadcast got the donation; null = the host
    static NetPlayer P => _target != null ? _target : NetPlayer.Local;
    static NetContent C => NetContent.Instance;
    static NetWorld W => NetWorld.Instance;
    static Vector3 At => P.transform.position;
    static Vector3 Look => P == NetPlayer.Local && Camera.main != null ? Camera.main.transform.forward : P.transform.forward;

    static void Show(TwitchShow s, int amount) => C.ServerTwitchShow(s, At, Donor, Rng.Next(), amount);

    static readonly (string Name, Action Run)[] Events =
    {
        ("에어쇼", () => Show(TwitchShow.AirShow, 1)), // visual only
        // The rain itself is visual only, so it comes with a real harvest.
        ("당근 비", () => { Show(TwitchShow.CarrotRain, 60); Log(C.ServerTwitchHarvest(P, Donor, Look, 30, false)); }),
        ("당근 심기", () => Log(C.ServerTwitchCarrot(P, Donor, Look, 10, false))),
        ("당근 수확", () => Log(C.ServerTwitchHarvest(P, Donor, Look, 10, false))),
        ("돈 증가", () => W.ServerCheatMoney(1000)),
        ("돈 감소", () => W.ServerCheatMoney(-1000)),
        ("거대 당근", () => NetCarry.Instance.ServerCheatSpawn(P, CarryKind.Giant)),
        ("속도 버프", () => C.ServerCheatBuff(BuffKind.Speed, false)),
        ("네잎클로버", () => C.ServerCheatClover(P, Look)),
        ("혜성", () => C.ServerCheatComet(P, Look)),
        ("무지개", () => C.ServerCheatRainbow(P, Look)),
        ("폭탄 당근", () => C.ServerCheatBoomer(P, Look)),
        ("바구니 비우기", () => { if (P.ServerSpill(1f) <= 0) { C.ServerCheatBoomer(P, Look); _status = "바구니가 비어 폭탄 당근으로 대체"; } }),
        ("섹터 당근 제거", () => W.ServerCheatWipe(At, 1)),
        ("시간 배속", () => { W.ServerCheatTimeScale(200f); _timeReset = Time.realtimeSinceStartup + 10f; }),
        ("슬롯머신", StartSpin),
    };

    // Donation slot: the game's own odds and buff table, without needing a machine nearby or charging the player.
    const float SpinSeconds = 3f;
    const float ResultSeconds = 4f;
    const double JackpotTimesPrice = 10; // our choice, not the game's multiplier
    static readonly string[] Symbols = { "당근", "클로버", "별", "무지개", "폭탄", "코인" };
    static readonly string[] Prizes = { "즙 가득 당근 + 안전 수확!", "번개 수확!", "날쌘 깡충 + 천하장사 앞발!", "무지개!", "폭탄 당근!", "머니 잭팟!" };
    static SlotSymbol _symbol;
    static string _slotDonor;
    static NetPlayer _slotTarget;
    static float _spinAt = -100;
    static bool _spinning;

    static void StartSpin()
    {
        if (_spinning) { _status = "이미 도는 중"; return; }
        _symbol = SlotMachines.Draw();
        _slotDonor = Donor;
        _slotTarget = P;
        _spinAt = Time.realtimeSinceStartup;
        _spinning = true;
    }

    static void Payout()
    {
        _status = Prizes[(int)_symbol];
        switch (_symbol)
        {
            case SlotSymbol.Rainbow: C.ServerCheatRainbow(P, Look); break;
            case SlotSymbol.Bomb: C.ServerCheatBoomer(P, Look); break;
            case SlotSymbol.Coin: W.ServerCheatMoney(SlotMachines.Price() * JackpotTimesPrice); break;
            default:
                foreach (var b in SlotMachines.BuffsOf(_symbol)) C.ServerCheatBuff(b, false);
                break;
        }
    }

    static string SlotText()
    {
        float t = Time.realtimeSinceStartup - _spinAt;
        if (t > SpinSeconds + ResultSeconds) return null;
        var reels = "";
        for (int i = 0; i < 3; i++)
        {
            bool stopped = t >= SpinSeconds * (i + 1) / 3;
            int n = stopped ? (int)_symbol : ((int)(t * 15) + i * 2) % Symbols.Length;
            reels += $"[ {Symbols[n]} ] ";
        }
        return $"{_slotDonor}님의 슬롯머신\n{reels}\n{(_spinning ? "" : Prizes[(int)_symbol])}";
    }

    static float _timeReset;
    static int _sel;
    static bool _open;
    static string _status = "";

    static void Log(bool ok) => _status = ok ? "게임 응답: 성공" : "게임 응답: 거부됨";

    static string Blocked()
    {
        if (NetPlayer.Local == null || C == null || W == null || NetCarry.Instance == null) return "행성에 들어간 뒤 사용하세요";
        return C.IsServerInitialized ? null : "방장만 사용할 수 있어요";
    }

    // --- donations ---
    const float Gap = 1.5f;        // seconds between queued events
    const float AlertSeconds = 4f;

    static readonly ConcurrentQueue<(Station From, Donation D)> Incoming = new(); // filled by the SOOP threads
    static readonly List<(Station From, Donation D, string Event)> Pending = new();
    static Dictionary<int, string[]> _table = new();
    static MelonPreferences_Entry<string> _bjId, _crewPref;
    static List<Station> _stations = new(); // [0] is the host's own when set (see Mine)
    static Station Mine;
    static float _nextAt, _alertUntil;
    static string _alert;

    static string TablePath => Path.Combine(MelonEnvironment.UserDataDirectory, "CarrotDonation_table.txt");
    static string RecordPath => Path.Combine(MelonEnvironment.UserDataDirectory, "CarrotDonation_log.txt");

    public override void OnInitializeMelon()
    {
        var cat = MelonPreferences.CreateCategory("CarrotDonation");
        _bjId = cat.CreateEntry("BjId", "", description: "SOOP station ID (sooplive.co.kr/station/<ID>). Reads public chat, no login. Empty = off");
        _crewPref = cat.CreateEntry("Crew", "", description: "Collab: other streamers as stationId:steamId, comma separated. Edit in game with F9");
        MelonPreferences.Save();
        Connect();
    }

    // Startup and saving in the F9 window: reread the settings and the table, then reconnect.
    void Connect()
    {
        foreach (var st in _stations) st.Reader?.Stop();
        try { _table = Table.Load(TablePath, Events.Select(e => e.Name).ToArray(), LoggerInstance.Warning); }
        catch (Exception e) { LoggerInstance.Error($"table: {e.Message}"); }
        // Keep the same Station object for an unchanged ID so queued donations still know their player.
        var wanted = Station.Parse(_bjId.Value + "," + _crewPref.Value);
        var myId = _bjId.Value.Trim();
        _stations = wanted.Select(w =>
        {
            var old = _stations.FirstOrDefault(s => s.Id == w.Id);
            if (old == null) return w;
            old.Steam = w.Steam;
            return old;
        }).ToList();
        Mine = _stations.FirstOrDefault(s => s.Id == myId);
        LoggerInstance.Msg($"후원표 {_table.Count}개, 방송국 {_stations.Count}곳. F8 테스트 패널, F9 연동 창");
        foreach (var st in _stations)
        {
            st.Reader = new Soop(st.Id, d => Incoming.Enqueue((st, d)), LoggerInstance.Msg);
            st.Reader.Start();
        }
    }

    static IEnumerable<NetPlayer> Players()
    {
        var all = NetPlayer.All;
        for (int i = 0; i < all.Count; i++) if (all[i] != null) yield return all[i];
    }

    // null = that streamer is not in this world (or not chosen yet)
    static NetPlayer PlayerOf(Station s) => s == Mine ? NetPlayer.Local : s.Steam == 0 ? null : Players().FirstOrDefault(p => p.SteamId == s.Steam);

    // Game chat reaches collab partners who do not have this mod. Alone, the on-screen alert is enough.
    void Announce(string text)
    {
        try { if (Players().Count() > 1) NetPlayer.Local.CmdChat(text); }
        catch (Exception e) { LoggerInstance.Error($"chat: {e.Message}"); }
    }

    public override void OnDeinitializeMelon()
    {
        foreach (var st in _stations) st.Reader?.Stop();
    }

    void Record(Station from, Donation d, string result)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\t{from.Id}\t{d.Nick}\t{d.Count}개\t{result}";
        try { File.AppendAllText(RecordPath, line + "\n"); }
        catch (Exception e) { LoggerInstance.Error($"record: {e.Message}"); }
    }

    void RunDonations()
    {
        while (Incoming.TryDequeue(out var got))
        {
            var (from, d) = got;
            if (!_table.TryGetValue(d.Count, out var names)) { Record(from, d, "후원표에 없는 개수"); continue; }
            // In someone else's world the host's mod handles this broadcast; queueing here would replay it later.
            if (NetPlayer.Local != null && C != null && !C.IsServerInitialized) { Record(from, d, "방장이 아니라 실행 안 함"); continue; }
            Record(from, d, "받음: " + string.Join(", ", names));
            foreach (var n in names) Pending.Add((from, d, n));
        }

        // Waits here while on the menu, not hosting, or a slot spin is still going.
        if (Pending.Count == 0 || _spinning || Time.realtimeSinceStartup < _nextAt || Blocked() != null) return;
        // Oldest donation whose streamer is in the world; one absent streamer does not hold up the others.
        var i = Pending.FindIndex(x => PlayerOf(x.From) != null);
        if (i < 0) return;
        var (src, don, name) = Pending[i];
        Pending.RemoveAt(i);
        _nextAt = Time.realtimeSinceStartup + Gap;
        _target = PlayerOf(src);
        Donor = don.Nick;
        var who = _stations.Count > 1 ? $" → {P.DisplayName}" : "";
        _alert = $"{don.Nick}님 별풍선 {don.Count}개{who}\n{name}!";
        _alertUntil = Time.realtimeSinceStartup + AlertSeconds;
        Fire(name, Events.First(e => e.Name == name).Run);
        Announce($"{don.Nick}님 별풍선 {don.Count}개{who}: {name}!");
        Record(src, don, "실행 " + _status);
        _target = null;
    }

    public override void OnUpdate()
    {
        if (_timeReset > 0 && Time.realtimeSinceStartup > _timeReset)
        {
            _timeReset = 0;
            if (Blocked() == null) CheatGate.Run(() => W.ServerCheatTimeScale(1f));
        }

        if (_spinning && Time.realtimeSinceStartup - _spinAt >= SpinSeconds)
        {
            _spinning = false;
            _target = _slotTarget;
            Fire("슬롯머신 결과", Payout);
            _target = null;
            Announce($"{_slotDonor}님 슬롯머신: {Prizes[(int)_symbol]}");
        }

        RunDonations();

        var k = Keyboard.current;
        if (k == null) return;
        if (!_askedId && _stations.Count == 0 && Blocked() == null)
        {
            _askedId = true; // first install: ask once per session
            SetTyping(true);
        }
        if (k.f9Key.wasPressedThisFrame) SetTyping(!_typing);
        if (_typing) { TypeId(k); return; }
        if (k.f8Key.wasPressedThisFrame) _open = !_open;
        if (!_open) return;
        if (k.pageUpKey.wasPressedThisFrame) _sel = (_sel + Events.Length - 1) % Events.Length;
        if (k.pageDownKey.wasPressedThisFrame) _sel = (_sel + 1) % Events.Length;
        if (k.endKey.wasPressedThisFrame)
        {
            Donor = TestDonor;
            Fire(Events[_sel].Name, Events[_sel].Run);
        }
    }

    static (string Name, double Value)[] Snapshot() => new (string, double)[]
    {
        ("돈", W._bank.Value),
        ("바구니", P.Carried),
        ("속도버프 남은초", Buffs.Remaining(BuffKind.Speed)),
        ("시간배속", DayCycle.Scale),
    };

    static string Diff((string Name, double Value)[] a, (string Name, double Value)[] b)
    {
        var t = "";
        for (int i = 0; i < a.Length; i++)
            if (Math.Abs(a[i].Value - b[i].Value) > 0.01) t += $"{a[i].Name} {a[i].Value:0.#} → {b[i].Value:0.#}  ";
        return t;
    }

    // --- F9 window: station IDs ---
    const int MaxRows = 8;
    static bool _typing, _askedId, _mapWasOn;
    static readonly List<Station> _rows = new(); // [0] = the host's own; edited copy, applied on Enter
    static int _row;

    static void SetTyping(bool on)
    {
        if (on == _typing) return;
        _typing = on;
        var map = Controls._map; // the game's own controls, off while typing so the rabbit does not walk
        if (on)
        {
            _rows.Clear();
            _rows.Add(new Station { Id = _bjId.Value.Trim() });
            _rows.AddRange(Station.Parse(_crewPref.Value));
            _row = 0;
            _mapWasOn = map != null && map.enabled;
            if (_mapWasOn) map.Disable();
        }
        else if (_mapWasOn && map != null) map.Enable();
    }

    static NetPlayer[] Guests() => Players().Where(p => p != NetPlayer.Local && p.SteamId != 0).ToArray();

    // Reads physical keys, so it works with the Korean IME on.
    void TypeId(Keyboard k)
    {
        if (k.escapeKey.wasPressedThisFrame) { SetTyping(false); return; }
        if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)
        {
            _bjId.Value = _rows[0].Id;
            _crewPref.Value = Station.Format(_rows.Skip(1).Where(x => x.Id != "" && x.Id != _rows[0].Id));
            MelonPreferences.Save();
            Connect();
            SetTyping(false);
            _alert = _stations.Count == 0 ? "SOOP 연동을 껐어요" : $"방송국 {_stations.Count}곳 저장됨";
            _alertUntil = Time.realtimeSinceStartup + AlertSeconds;
            return;
        }

        // One empty row is always offered below the last filled one.
        if (_rows[_rows.Count - 1].Id != "" && _rows.Count < MaxRows) _rows.Add(new Station());
        if (k.upArrowKey.wasPressedThisFrame) _row = (_row + _rows.Count - 1) % _rows.Count;
        if (k.downArrowKey.wasPressedThisFrame) _row = (_row + 1) % _rows.Count;
        var row = _rows[_row];

        int turn = (k.rightArrowKey.wasPressedThisFrame ? 1 : 0) - (k.leftArrowKey.wasPressedThisFrame ? 1 : 0);
        if (turn != 0 && _row > 0)
        {
            var ids = Guests().Select(p => p.SteamId).ToList();
            if (ids.Count > 0)
            {
                int at = ids.IndexOf(row.Steam);
                row.Steam = ids[at < 0 ? 0 : (at + turn + ids.Count) % ids.Count];
            }
        }

        if (k.backspaceKey.wasPressedThisFrame && row.Id.Length > 0) row.Id = row.Id.Substring(0, row.Id.Length - 1);
        if (k.deleteKey.wasPressedThisFrame) { row.Id = ""; row.Steam = 0; }
        if (row.Id.Length >= 30) return;
        for (var c = Key.A; c <= Key.Z; c++) if (k[c].wasPressedThisFrame) row.Id += (char)('a' + (c - Key.A));
        for (int d = 0; d < 10; d++)
            if (k[d == 0 ? Key.Digit0 : Key.Digit1 + (d - 1)].wasPressedThisFrame || k[Key.Numpad0 + d].wasPressedThisFrame) row.Id += d;
        if (k.minusKey.wasPressedThisFrame) row.Id += k.shiftKey.isPressed ? "_" : "-";
    }

    static string IdText()
    {
        var t = "당근 후원 · SOOP 연동\n방송국 ID = 방송국 주소의 끝부분 (예: sooplive.co.kr/station/abc123 → abc123)\n\n";
        for (int i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            t += (i == _row ? "▶ " : "    ") + (i == 0 ? "내 방송국: " : $"합방 {i}: ") + row.Id + (i == _row ? "_" : "");
            if (i > 0 && row.Id != "")
            {
                var p = row.Steam == 0 ? null : Players().FirstOrDefault(x => x.SteamId == row.Steam);
                t += "  →  " + (p != null ? p.DisplayName : row.Steam == 0 ? "플레이어 미지정 (←/→)" : "지금 접속 안 함");
            }
            var live = _stations.FirstOrDefault(s => s.Id == row.Id && row.Id != "");
            t += (live?.Reader != null ? $"   [{live.Reader.Status}]" : "") + "\n";
        }
        return t + "\n↑/↓ 줄 이동 · ←/→ 합방 플레이어 선택 · Delete 줄 지우기\nEnter 저장 후 연결 · F9 / ESC 저장 안 하고 닫기\n" +
            "합방은 월드를 연 방장만 입력하면 됩니다. 로그인은 필요 없어요.";
    }

    void Fire(string name, Action run)
    {
        _status = "호출됨";
        var why = Blocked();
        if (why != null) _status = why;
        else
            try
            {
                var before = Snapshot();
                CheatGate.Run(run);
                var diff = Diff(before, Snapshot());
                if (diff != "") _status = diff;
            }
            catch (Exception e) { _status = "오류 (로그 확인)"; LoggerInstance.Error($"{name}: {e}"); }
        _status = $"{name}: {_status}";
        LoggerInstance.Msg(_status);
    }

    // GUI.Box and GUI.DrawTexture are stripped from this game build; GUI.Label is intact.
    public override void OnGUI()
    {
        if (_guiBroken) return;
        try
        {
            if (_typing) { Text(Screen.width * 0.22f, Screen.height * 0.2f, Screen.height / 40, IdText()); return; }
            var slot = SlotText();
            if (slot != null) Text(Screen.width * 0.3f, Screen.height * 0.25f, Screen.height / 22, slot);
            else if (Time.realtimeSinceStartup < _alertUntil) Text(Screen.width * 0.3f, Screen.height * 0.25f, Screen.height / 22, _alert);
            if (!_open) return;
            var t = $"당근 후원 (F8 닫기 · F9 방송국 ID)\nSOOP: {(_stations.Count == 0 ? "꺼짐 (방송국 ID 없음)" : string.Join(", ", _stations.Select(x => x.Id + " " + x.Reader?.Status)))} · 대기 {Pending.Count}\n";
            for (int i = 0; i < Events.Length; i++) t += (i == _sel ? "▶ " : "    ") + Events[i].Name + "\n";
            t += "PgUp/PgDn 선택 · End 실행\n" + (Blocked() ?? _status);
            Text(Screen.height / 50, Screen.height * 0.16f, Screen.height / 50, t);
        }
        catch (Exception e)
        {
            _guiBroken = true;
            LoggerInstance.Error($"panel: {e}");
        }
    }

    static bool _guiBroken;

    static void Text(float x, float y, int size, string t)
    {
        float w = Screen.width - x, h = Screen.height - y;
        GUI.Label(new Rect(x + 2, y + 2, w, h), $"<size={size}><color=black>{t}</color></size>");
        GUI.Label(new Rect(x, y, w, h), $"<size={size}>{t}</size>");
    }
}
