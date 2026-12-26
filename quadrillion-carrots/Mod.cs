using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Il2CppQuadrillionCarrots;
using Il2CppTryMyGames.UI;
using MelonLoader;
using MelonLoader.Utils;
using SoopDonation;
using UnityEngine;
using UnityEngine.InputSystem;

[assembly: MelonInfo(typeof(QuadrillionDonation.Mod), "QuadrillionDonation", "0.3.0", "local")]
[assembly: MelonGame("OWN IT SOLUTIONS", "Quadrillion Carrots")]

namespace QuadrillionDonation;

public partial class Mod : MelonMod
{
    // Optional extra link compiled in with -p:Extra=folder; without it these calls vanish.
    partial void TempInit();
    partial void TempStop();
    static partial void TempLinked(ref bool linked);
    static partial void TempKeys(Keyboard k);
    static partial void TempText(ref string text);

    static readonly System.Random Rng = new();

    static WorldService W => Game.World;
    static PlayerCharacter P => W.Player;
    static Inventory Bag => W.Inventory;
    static Vector3 At => P.transform.position;

    // --- effects ---
    // Nothing here creates mandragoras, robots, keys or field carrots: the game counts those for world completion.
    static readonly Dictionary<string, Action> Events = new()
    {
        ["주변 수확"] = () => Dig(At, HarvestRadius),
        // Priced in carrots, so it stays meaningful from the first field to the last.
        ["돈 증가"] = () => Bag.EarnCoins(Bag.GetCarrotCost(MoneyCarrots)),
        ["돈 감소"] = LoseMoney,
        // The fountain's own timed bonus: value v means x(1 + v). The game shows, saves and ends it.
        ["속도 버프"] = () => W.Bonus.AddTimedBonus(BonusType.MoveSpeed, 0.5f, 30f),
        ["느려지기"] = () => W.Bonus.AddTimedBonus(BonusType.MoveSpeed, -0.5f, 20f),
        ["빠른 손"] = () => W.Bonus.AddTimedBonus(BonusType.HarvestRate, 1f, 30f),
        ["힘 버프"] = () => W.Bonus.AddTimedBonus(BonusType.Damage, 1f, 60f),
        ["돈 2배"] = () => W.Bonus.AddTimedBonus(BonusType.Money, 1f, 60f),
        ["가방 쏟기"] = Spill,
        ["폭발 당근"] = () => SpawnBomber(3f),
        ["폭발 당근 떼"] = () => { for (int i = 0; i < 4; i++) SpawnBomber(5f); },
        ["당근 폭격"] = () => _strikes += 8,
        ["높이 점프"] = () => P.LaunchFromExplosion(new Vector3(0f, 18f, 0f), true),
        ["강제 귀환"] = () => W.RespawnPlayer(false),
        ["지진"] = () => _quakes += 15,
        ["이로운 효과"] = () => Draw(Good, 1),
        ["괴롭히기"] = () => Draw(Bad, 1),
        ["큰 이로운 효과"] = () => Draw(Good, 3),
        ["큰 괴롭히기"] = () => Draw(BigBad, 1),
    };

    static readonly string[] Good = { "주변 수확", "돈 증가", "속도 버프", "빠른 손", "힘 버프", "돈 2배" };
    static readonly string[] Bad = { "돈 감소", "느려지기", "가방 쏟기", "폭발 당근", "높이 점프", "지진" };
    static readonly string[] BigBad = { "당근 폭격", "폭발 당근 떼", "강제 귀환" };

    // Runs n different effects of the group and shows which ones came up.
    static void Draw(string[] group, int n)
    {
        var won = group.OrderBy(_ => Rng.Next()).Take(n).ToArray();
        var names = string.Join(", ", won);
        _alert += $"\n→ {names}";
        _status = "";
        foreach (var w in won) Events[w]();
        _status = names + (_status == "" ? "" : $" · {_status}");
    }

    const float HarvestRadius = 6f;
    const int MoneyCarrots = 100;

    // Same strength as the game's own explosive carrot.
    static void Dig(Vector3 at, float radius)
    {
        var e = Game.Config.ExplosiveCarrotPrefab;
        W.Carrots.DigUpInRadius(at, radius, e._carrotImpulse, e._carrotUpwardImpulse, e._rotationImpulse);
    }

    static Vector3 Near(float distance)
    {
        var a = Rng.NextDouble() * Math.PI * 2;
        var p = At + new Vector3((float)Math.Cos(a) * distance, 0f, (float)Math.Sin(a) * distance);
        // Indoors or in the maze the terrain can be far above or below; stay on the player's level there.
        if (WorldService.TryGetTerrainHeight(p, out var y) && Math.Abs(y - p.y) < 5f) p.y = y;
        return p;
    }

    static void SpawnBomber(float distance)
    {
        var c = W.SpawnExplosiveCarrot(Near(distance));
        c.ReceiveDamage(1f); // it sleeps until hit
    }

    static void Spill()
    {
        // The removed carrots keep their field ids, so picking them up again loses nothing.
        int n = Bag.RemoveCarrots(Bag.Carrots.Value, out var fields);
        if (n > 0) W.Carrots.SpawnPhysicalCarrots(P.transform, Vector3.up * 1.5f, n, 1f, 3f, 4f, 3f, 1f, fields);
        else Instead("가방이 비어");
    }

    static void LoseMoney()
    {
        if (Bag.Coins.Value > 0f) Bag.RemoveMoney(Math.Min(Bag.Coins.Value, Bag.GetCarrotCost(MoneyCarrots)));
        else Instead("돈이 없어");
    }

    // A donation should never do nothing.
    static void Instead(string why)
    {
        SpawnBomber(3f);
        _status = $"{why} 폭발 당근으로 대체";
        _alert += $"\n({_status})";
    }

    // Spread over time, so they need a tick.
    const float QuakeForce = 4f; // times the normal explosion shake
    static int _strikes, _quakes;
    static float _strikeAt, _quakeAt;

    static void TickEffects()
    {
        float now = Time.time;
        if (_strikes > 0 && now >= _strikeAt)
        {
            _strikes--;
            _strikeAt = now + 0.4f;
            var at = Near(4f + (float)Rng.NextDouble() * 8f);
            Dig(at, 4f);
            W.PlayExplosionVfx(at, 4f);
            Game.ScreenShake.PlayAt(at, ScreenShakeType.Explosion);
        }
        if (_quakes > 0 && now >= _quakeAt)
        {
            _quakes--;
            _quakeAt = now + 0.35f; // about 5 seconds in all
            Game.ScreenShake.PlayAt(At, ScreenShakeType.Explosion, QuakeForce);
            // The shake alone is easy to miss, so the ground also throws the player around.
            var a = Rng.NextDouble() * Math.PI * 2;
            if (_quakes % 2 == 0) P.LaunchFromExplosion(new Vector3((float)Math.Cos(a) * 5f, 4f, (float)Math.Sin(a) * 5f), true);
        }
    }

    static string Blocked()
    {
        var w = Game.World;
        if (w == null || !w.IsLoaded || w.IsLoading || w.Player == null || w.Inventory == null) return "게임을 시작한 뒤 사용하세요";
        if (w.IsPaused) return "일시정지 중";
        if (w.IsFinalCutscenePlaying || w.IsRespawning || Game.State.IsTransitioning) return "장면 전환 중";
        return w.Player.IsSitting ? "의자에서 일어나면 실행돼요" : null;
    }

    // --- donations ---
    const float Gap = 2.5f; // seconds between queued events
    const float AlertSeconds = 4f;

    static readonly List<(int Count, string Event)> Pending = new();
    static Dictionary<int, string[]> _table = new();
    static float _nextAt, _alertUntil;
    static string _alert = "", _status = "";

    static string TablePath => Path.Combine(MelonEnvironment.UserDataDirectory, "QuadrillionDonation_table.txt");
    static string RecordPath => Path.Combine(MelonEnvironment.UserDataDirectory, "QuadrillionDonation_records.txt");

    public override void OnInitializeMelon()
    {
        LoadTable();
        PruneRecords();
        BridgeConfig.Init("QuadrillionDonation", "Quadrillion Carrots 후원 연동", "", LoggerInstance.Msg);
        TempInit();
    }

    public override void OnDeinitializeMelon() { TempStop(); Bridge.Stop(); }

    void LoadTable()
    {
        try { _table = EffectTable.Load(TablePath, Table.Default, Table.Names, LoggerInstance.Warning); }
        catch (Exception e) { LoggerInstance.Error($"table: {e.Message}"); }
        LoggerInstance.Msg($"후원표 {_table.Count}개. F8 테스트 패널, F9 연동 창");
    }

    void PruneRecords()
    {
        try { GrantLog.Prune(RecordPath, DateTime.Now); }
        catch (Exception e) { LoggerInstance.Error($"record: {e.Message}"); }
    }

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
            Record(count, "받음: " + string.Join(", ", names));
            foreach (var n in names) Pending.Add((count, n));
        }

        // Waits here while on the menu, paused or changing scenes.
        if (Pending.Count == 0 || Time.realtimeSinceStartup < _nextAt || Blocked() != null) return;
        var (num, name) = Pending[0];
        Pending.RemoveAt(0);
        _nextAt = Time.realtimeSinceStartup + Gap;
        Alert($"별풍선 {num}개\n{name}!");
        Fire(name);
        Record(num, "실행 " + _status);
    }

    static void Alert(string text) { _alert = text; _alertUntil = Time.realtimeSinceStartup + AlertSeconds; }

    static (string Name, double Value)[] Snapshot() => new (string, double)[] { ("돈", Bag.Coins.Value), ("가방", Bag.Carrots.Value) };

    void Fire(string name)
    {
        _status = Blocked();
        if (_status == null)
            try
            {
                _status = "호출됨";
                var before = Snapshot();
                Events[name]();
                var diff = string.Join("  ", before.Zip(Snapshot(), (a, b) => a.Value == b.Value ? null : $"{a.Name} {a.Value:0.#} → {b.Value:0.#}").Where(x => x != null));
                if (diff != "") _status += $" ({diff})";
            }
            catch (Exception e) { _status = "오류 (로그 확인)"; LoggerInstance.Error($"{name}: {e}"); }
        _status = $"{name}: {_status}";
        LoggerInstance.Msg(_status);
    }

    // --- keys and windows ---
    static bool _linkOpen, _autoShown, _open, _guiBroken;
    static int _sel;

    public override void OnUpdate()
    {
        if (Blocked() == null)
        {
            try { TickEffects(); }
            catch (Exception e) { _strikes = _quakes = 0; LoggerInstance.Error($"effect: {e}"); }
            if (!_autoShown)
            {
                _autoShown = true; // first install: show once per session
                bool linked = Bridge.Running;
                TempLinked(ref linked);
                if (!linked) SetLink(true);
            }
        }
        else if (Game.World == null || !Game.World.IsLoaded) _strikes = _quakes = 0; // left the world

        RunDonations();
        BridgeConfig.Tick();

        var k = Keyboard.current;
        if (k == null) return;
        if (k.f9Key.wasPressedThisFrame) SetLink(!_linkOpen);
        if (_linkOpen)
        {
            if (k.escapeKey.wasPressedThisFrame) { SetLink(false); return; }
            if (k.f10Key.wasPressedThisFrame) Bridge.Open();
            if (k.enterKey.wasPressedThisFrame) { LoadTable(); Alert($"후원표 {_table.Count}개 적용"); SetLink(false); }
            TempKeys(k);
            return;
        }
        if (k.f8Key.wasPressedThisFrame) _open = !_open;
        if (!_open) return;
        int n = Table.Names.Length;
        if (k.pageUpKey.wasPressedThisFrame) _sel = (_sel + n - 1) % n;
        if (k.pageDownKey.wasPressedThisFrame) _sel = (_sel + 1) % n;
        if (k.endKey.wasPressedThisFrame) { Alert(Table.Names[_sel]); Fire(Table.Names[_sel]); }
    }

    static SimpleInputMapRequest _block;

    // The game's own way to ignore controls, so typing or ESC in the window does not reach the game.
    static void SetLink(bool open)
    {
        if (open == _linkOpen) return;
        _linkOpen = open;
        try
        {
            if (open && Game.World != null)
            {
                var off = Game.World._disableInput;
                _block = new SimpleInputMapRequest { Priority = off.Priority, ActiveMaps = off.ActiveMaps, MouseLockState = off.MouseLockState, MouseVisible = off.MouseVisible };
                UIManager.AddInputRequest(_block.Cast<IInputMapRequest>());
            }
            else if (!open && _block != null)
            {
                UIManager.RemoveInputRequest(_block.Cast<IInputMapRequest>());
                _block = null;
            }
        }
        catch (Exception e) { MelonLogger.Error($"input: {e}"); }
    }

    static string LinkText()
    {
        var t = $"Quadrillion Carrots 후원 · SOOP 연동\n\n상태: {BridgeConfig.Status}\n\n" +
        "연동 페이지에서 SOOP에 로그인하고, 방송하는 동안 그 페이지를 열어 두세요.\n\n" +
        "F10 연동 페이지 열기 · Enter 후원표 다시 읽기 · F9 / ESC 닫기";
        TempText(ref t);
        return t;
    }

    public override void OnGUI()
    {
        if (_guiBroken) return;
        try
        {
            if (_linkOpen) { Text(Screen.width * 0.22f, Screen.height * 0.2f, Screen.height / 40, LinkText()); return; }
            if (Time.realtimeSinceStartup < _alertUntil) Text(Screen.width * 0.3f, Screen.height * 0.25f, Screen.height / 22, _alert);
            if (!_open) return;
            var t = $"후원 테스트 (F8 닫기 · F9 연동)\nSOOP: {BridgeConfig.Status} · 대기 {Pending.Count}\n";
            for (int i = 0; i < Table.Names.Length; i++) t += (i == _sel ? "▶ " : "    ") + Table.Names[i] + "\n";
            Text(Screen.height / 50, Screen.height * 0.16f, Screen.height / 50, t + "PgUp/PgDn 선택 · End 실행\n" + (Blocked() ?? _status));
        }
        catch (Exception e)
        {
            _guiBroken = true;
            LoggerInstance.Error($"panel: {e}");
        }
    }

    // Only the GUI.Label overload that takes a style survives in this game build.
    static void Text(float x, float y, int size, string t)
    {
        float w = Screen.width - x, h = Screen.height - y;
        var style = GUI.skin.label;
        // Dark outline on all sides: white text alone disappears against the bright sky and rocks.
        int d = Math.Max(1, size / 14);
        for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
                if (dx != 0 || dy != 0) GUI.Label(new Rect(x + dx * d, y + dy * d, w, h), $"<size={size}><b><color=#000000>{t}</color></b></size>", style);
        GUI.Label(new Rect(x, y, w, h), $"<size={size}><b><color=#FFFFFF>{t}</color></b></size>", style);
    }
}
