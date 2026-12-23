using System;
using System.Collections.Generic;
using MelonLoader;
using Il2CppPotatoPeeler;
using UnityEngine;
using Random = System.Random;

namespace PotatoDonation
{
    // 방해룰렛(50개) 디버프와 수호천사(51개). 가이드 사이트 #roulette 탭 기준.
    public static class Debuffs
    {
        static readonly Random Rng = new Random();
        static float T => Time.unscaledTime;

        // 디버프별 종료 시각 (Time.unscaledTime). 0이면 꺼짐.
        static float _spinUntil, _slipUntil, _drunkUntil, _coneUntil, _rabbitUntil;
        static float _nextSlip, _nextHiccup;
        static string _banner; static float _bannerUntil;

        public static readonly string[] Names = { "spin", "power", "slip", "drunk", "cone", "rabbit", "money+", "money-" };
        static readonly Dictionary<string, string> Korean = new()
        {
            ["spin"] = "빙글빙글", ["power"] = "정전", ["slip"] = "미끌손",
            ["drunk"] = "만취", ["cone"] = "고깔고깔 대작전", ["rabbit"] = "나는 토끼",
            ["money+"] = "돈 증가", ["money-"] = "돈 감소",
        };

        static Player Player() => EndGameDirector.Instance?._player;

        // 방해룰렛(50): 디버프 6종 + 돈 감소. 돈 증가는 수호천사(51) 성공 보상.
        static readonly string[] RoulettePool = { "spin", "power", "slip", "drunk", "cone", "rabbit", "money-" };
        public static void Roulette() => Apply(RoulettePool[Rng.Next(RoulettePool.Length)]);

        public static void Apply(string name)
        {
            if (Player() == null) { MelonLogger.Warning("Debuff: no player"); return; }
            Banner("방해룰렛: " + (Korean.TryGetValue(name, out var k) ? k : name));
            MelonLogger.Msg($"DEBUFF {name}");
            switch (name)
            {
                case "spin": _spinUntil = T + 15f; Player().SetControlsEnabled(false, false); break;
                case "power": Power.Off(); break;
                case "slip": _slipUntil = T + 30f; _nextSlip = T + 1f; break;
                case "drunk": _drunkUntil = T + 30f; _nextHiccup = T + 3f; break;
                case "cone": _coneUntil = T + 30f; break;
                case "rabbit": _rabbitUntil = T + 30f; StopPeeling(); break;
                case "money+": Money.Change(+1); break;
                case "money-": Money.Change(-1); break;
            }
        }

        public static void ShowBanner(string text) => Banner(text);

        // 수호천사: 40% 확률로 걸린 디버프 해제
        public static void Angel()
        {
            bool ok = Rng.NextDouble() < 0.4;
            MelonLogger.Msg($"ANGEL {(ok ? "saved" : "failed")}");
            if (!ok) { Banner("수호천사: 실패..."); return; }
            if (_spinUntil > 0) EndSpin();
            _slipUntil = _drunkUntil = _coneUntil = _rabbitUntil = 0;
            Power.On();
            Money.Change(+1);
            Banner("수호천사: 디버프 해제 + 돈 +30!");
        }

        static void Banner(string text) { _banner = text; _bannerUntil = T + 4f; }

        static void StopPeeling()
        {
            try { var ps = PeelSession.Instance; if (ps != null && ps.IsActive) ps.ExitMode(); }
            catch (Exception e) { MelonLogger.Warning("ExitMode: " + e.Message); }
        }

        static void EndSpin()
        {
            _spinUntil = 0;
            Player()?.SetControlsEnabled(true, false);
        }

        public static void Tick()
        {
            Power.Tick();
            var p = Player();
            if (p == null) return;
            float dt = Time.unscaledDeltaTime;

            if (_spinUntil > 0)
            {
                if (T >= _spinUntil) EndSpin();
                else { p.Look.AddYaw(240f * dt); p.Look.ApplyRotation(); }
            }

            if (_slipUntil > 0)
            {
                if (T >= _slipUntil) _slipUntil = 0;
                else if (T >= _nextSlip)
                {
                    _nextSlip = T + 1f;
                    if (Rng.NextDouble() < 0.3)
                    {
                        var push = new Vector3((float)Rng.NextDouble() - 0.5f, 0.3f, (float)Rng.NextDouble() - 0.5f);
                        bool dropped = false;
                        try { dropped = PeelSession.Instance != null && PeelSession.Instance.DropForKnock(push); } catch { }
                        if (!dropped) StopPeeling();
                        MelonLogger.Msg($"slip! dropped={dropped}");
                    }
                }
            }

            if (_drunkUntil > 0)
            {
                if (T >= _drunkUntil) _drunkUntil = 0;
                else
                {
                    // 출렁이는 시야: 매 프레임 사인파만큼 고개를 흔듦 (원래 방향으로 되돌아오도록 미분값 사용)
                    float yawRate = Mathf.Cos(T * 1.3f) * 1.3f * 12f;
                    float pitchRate = Mathf.Cos(T * 1.9f) * 1.9f * 6f;
                    p.Look.SetRotation(p.Look.Yaw + yawRate * dt, p.Look.Pitch + pitchRate * dt);
                    if (T >= _nextHiccup)
                    {
                        _nextHiccup = T + 3f + (float)Rng.NextDouble() * 4f;
                        p.Look.SetRotation(p.Look.Yaw, p.Look.Pitch - 6f); // 딸꾹!
                        MelonLogger.Msg("hic!");
                    }
                }
            }

            if (_rabbitUntil > 0)
            {
                if (T >= _rabbitUntil) _rabbitUntil = 0;
                else
                {
                    if (p.Move.IsGrounded) p.Move.QueueJump();
                    var fwd = p.Camera != null ? p.Camera.transform.forward : p.transform.forward;
                    fwd.y = 0; fwd.Normalize();
                    p.Move._controller?.Move(fwd * 4f * dt);
                }
            }
        }

        // ---- 화면 오버레이: 고깔(가운데 원만 보임) + 룰렛 결과 배너 ----
        static Texture2D _hole;

        public static void OnGUI()
        {
            if (_coneUntil > 0)
            {
                if (T >= _coneUntil) _coneUntil = 0;
                else DrawCone();
            }
            if (_banner != null && T < _bannerUntil)
            {
                var style = new GUIStyle(GUI.skin.label) { fontSize = 40, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                style.normal.textColor = Color.yellow;
                GUI.Label(new Rect(0, Screen.height * 0.15f, Screen.width, 60), _banner, style);
            }
        }

        // ponytail: 흑백 처리는 생략 (URP 포스트프로세싱 필요). 가운데 원만 남기고 검게.
        static void DrawCone()
        {
            if (_hole == null)
            {
                const int n = 256;
                _hole = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x, y), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                        _hole.SetPixel(x, y, new Color(0, 0, 0, Mathf.Clamp01((d - 0.25f) / 0.05f)));
                    }
                _hole.Apply();
                _hole.hideFlags = HideFlags.HideAndDontSave;
            }
            float h = Screen.height, w = Screen.width, side = (w - h) / 2f;
            GUI.DrawTexture(new Rect(side, 0, h, h), _hole);
            var old = GUI.color; GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, side + 1, h), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(w - side - 1, 0, side + 1, h), Texture2D.whiteTexture);
            GUI.color = old;
        }
    }

    // 돈 증가(77개, 수호천사 성공)/감소(78개, 방해룰렛): 30 고정. 감소는 게임의 벌금(Fine)이라 빚이 될 수 있음.
    public static class Money
    {
        const long Amount = 30;

        public static void Change(int sign)
        {
            var eco = EconomyManager.Instance;
            if (eco == null) { MelonLogger.Warning("Money: no EconomyManager"); return; }
            long amount = Amount * Currency.UnitsPerRuble;
            long before = eco.Balance;
            if (sign > 0) eco.AddIncome(amount, EndGameDirector.Instance?._player?.Position ?? Vector3.zero, IncomeSource.Other);
            else eco.Fine(amount);
            string text = (sign > 0 ? "돈 +" : "돈 -") + Currency.Format(amount);
            Debuffs.ShowBanner(text);
            MelonLogger.Msg($"MONEY {(sign > 0 ? "+" : "-")}{amount} units: {before} -> {eco.Balance}");
        }
    }

    // 정전: 스위치를 내리고 5분 뒤 자동 복구. 플레이어가 레버로 먼저 올려도 됨.
    // ponytail: 원래 모드의 수리 미니게임 6종은 생략.
    public static class Power
    {
        static readonly List<PowerSwitch> _off = new();
        static float _restoreAt;

        public static void Off()
        {
            try
            {
                // 켜져 있던 스위치(메인 포함)를 먼저 기록 → TripMains로 꺼진 메인도 복구 대상에 들어감
                foreach (var sw in PowerGrid.Switches) if (sw != null && sw._on && !_off.Contains(sw)) _off.Add(sw);
                if (PowerGrid.HasMain) PowerGrid.TripMains(false);
                foreach (var sw in _off) if (sw._on) sw.Set(false, true);
                _restoreAt = Time.unscaledTime + 300f;
                MelonLogger.Msg($"POWER off: hasMain={PowerGrid.HasMain} switches={_off.Count}, auto restore in 5 min");
            }
            catch (Exception e) { MelonLogger.Warning("Power off failed: " + e.Message); }
        }

        public static void On()
        {
            int n = 0;
            foreach (var sw in _off) if (sw != null && !sw._on) { sw.Set(true, true); n++; }
            _off.Clear(); _restoreAt = 0;
            if (n > 0) MelonLogger.Msg($"POWER restored: {n} switches, mainsOn={PowerGrid.MainsOn}");
        }

        public static void Tick() { if (_restoreAt > 0 && Time.unscaledTime >= _restoreAt) On(); }
    }
}
