using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Il2CppCarrotPlanet;
using Il2CppCarrotPlanet.Net;
using Il2CppCarrotPlanet.UI;
using HarmonyLib;
using MelonLoader;
using MelonLoader.Utils;
using SoopDonation;
using UnityEngine;
using UnityEngine.InputSystem;

[assembly: MelonInfo(typeof(CarrotDonation.Mod), "CarrotDonation", "2.0.0", "local")]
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
    const string Donor = "후원"; // the game wants a name; viewer nicknames never reach the game
    static readonly System.Random Rng = new();

    static NetPlayer P => NetPlayer.Local;
    static NetContent C => NetContent.Instance;
    static NetWorld W => NetWorld.Instance;
    static Vector3 At => P.transform.position;
    static Vector3 Look => Camera.main != null ? Camera.main.transform.forward : P.transform.forward;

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
    static float _spinAt = -100;
    static bool _spinning;

    static void StartSpin()
    {
        if (_spinning) { _status = "이미 도는 중"; return; }
        _symbol = SlotMachines.Draw();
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
        return $"후원 슬롯머신\n{reels}\n{(_spinning ? "" : Prizes[(int)_symbol])}";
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

    static readonly List<(int Count, string Event)> Pending = new();
    static Dictionary<int, string[]> _table = new();
    static float _nextAt, _alertUntil;
    static string _alert;

    static string TablePath => Path.Combine(MelonEnvironment.UserDataDirectory, "CarrotDonation_table.txt");
    static string RecordPath => Path.Combine(MelonEnvironment.UserDataDirectory, "CarrotDonation_records.txt");

    public override void OnInitializeMelon()
    {
        LoadTable();
        PruneRecords();
        BridgeConfig.Init("CarrotDonation", "당근 후원 연동", "", LoggerInstance.Msg);
    }

    void LoadTable()
    {
        try { _table = EffectTable.Load(TablePath, Table.Default, Events.Select(e => e.Name).ToArray(), LoggerInstance.Warning); }
        catch (Exception e) { LoggerInstance.Error($"table: {e.Message}"); }
        LoggerInstance.Msg($"후원표 {_table.Count}개. F8 테스트 패널, F9 연동 창");
    }

    void PruneRecords()
    {
        try { GrantLog.Prune(RecordPath, DateTime.Now); }
        catch (Exception e) { LoggerInstance.Error($"record: {e.Message}"); }
    }

    static IEnumerable<NetPlayer> Players()
    {
        var all = NetPlayer.All;
        for (int i = 0; i < all.Count; i++) if (all[i] != null) yield return all[i];
    }

    // Game chat reaches collab partners who do not have this mod. Alone, the on-screen alert is enough.
    void Announce(string text)
    {
        try { if (Players().Count() > 1) NetPlayer.Local.CmdChat(text); }
        catch (Exception e) { LoggerInstance.Error($"chat: {e.Message}"); }
    }

    public override void OnDeinitializeMelon() => Bridge.Stop();

    // Time, count and result only; lines older than 3 days are deleted.
    void Record(int count, string result)
    {
        PruneRecords();
        try { File.AppendAllText(RecordPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\t{count}개\t{result}\n"); }
        catch (Exception e) { LoggerInstance.Error($"record: {e.Message}"); }
    }

    void RunDonations()
    {
        while (Bridge.Balloons.TryDequeue(out var count))
        {
            if (!_table.TryGetValue(count, out var names)) { Record(count, "후원표에 없는 개수"); continue; }
            // Events only work in a world we host; queueing here would replay them later.
            if (NetPlayer.Local != null && C != null && !C.IsServerInitialized) { Record(count, "방장이 아니라 실행 안 함"); continue; }
            Record(count, "받음: " + string.Join(", ", names));
            foreach (var n in names) Pending.Add((count, n));
        }

        // Waits here while on the menu, not hosting, or a slot spin is still going.
        if (Pending.Count == 0 || _spinning || Time.realtimeSinceStartup < _nextAt || Blocked() != null) return;
        var (num, name) = Pending[0];
        Pending.RemoveAt(0);
        _nextAt = Time.realtimeSinceStartup + Gap;
        _alert = $"별풍선 {num}개\n{name}!";
        _alertUntil = Time.realtimeSinceStartup + AlertSeconds;
        Fire(name, Events.First(e => e.Name == name).Run);
        Announce($"별풍선 {num}개: {name}!");
        Record(num, "실행 " + _status);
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
            Fire("슬롯머신 결과", Payout);
            Announce($"슬롯머신: {Prizes[(int)_symbol]}");
        }

        RunDonations();
        BridgeConfig.Tick();

        var k = Keyboard.current;
        if (k == null) return;
        if (!_autoShown && Blocked() == null)
        {
            _autoShown = true; // first install: show once per session
            if (!Bridge.Running) _linkOpen = true;
        }
        if (k.f9Key.wasPressedThisFrame) _linkOpen = !_linkOpen;
        if (_linkOpen)
        {
            if (k.escapeKey.wasPressedThisFrame) _linkOpen = false;
            if (k.f10Key.wasPressedThisFrame) Bridge.Open();
            if (k.enterKey.wasPressedThisFrame) { LoadTable(); _alert = $"후원표 {_table.Count}개 적용"; _alertUntil = Time.realtimeSinceStartup + AlertSeconds; _linkOpen = false; }
            return;
        }
        if (k.f8Key.wasPressedThisFrame) _open = !_open;
        if (!_open) return;
        if (k.pageUpKey.wasPressedThisFrame) _sel = (_sel + Events.Length - 1) % Events.Length;
        if (k.pageDownKey.wasPressedThisFrame) _sel = (_sel + 1) % Events.Length;
        if (k.endKey.wasPressedThisFrame)
        {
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

    // --- F9 window: link status ---
    static bool _linkOpen, _autoShown;

    static string LinkText() => $"당근 후원 · SOOP 연동\n\n상태: {BridgeConfig.Status}\n\n" +
        "연동 페이지에서 SOOP에 로그인하고, 방송하는 동안 그 페이지를 열어 두세요.\n\n" +
        "F10 연동 페이지 열기 · Enter 후원표 다시 읽기 · F9 / ESC 닫기";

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
            if (_linkOpen) { Text(Screen.width * 0.22f, Screen.height * 0.2f, Screen.height / 40, LinkText()); return; }
            var slot = SlotText();
            if (slot != null) Text(Screen.width * 0.3f, Screen.height * 0.25f, Screen.height / 22, slot);
            else if (Time.realtimeSinceStartup < _alertUntil) Text(Screen.width * 0.3f, Screen.height * 0.25f, Screen.height / 22, _alert);
            if (!_open) return;
            var t = $"당근 후원 (F8 닫기 · F9 연동)\nSOOP: {BridgeConfig.Status} · 대기 {Pending.Count}\n";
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
