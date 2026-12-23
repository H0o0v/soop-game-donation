using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Il2CppPotatoPeeler;
using SoopDonation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PotatoDonation
{
    // F7: API 누락 지급 메뉴 (가이드 #missing 탭). ↑/↓·W/S 선택, Enter 두 번 지급, F7/ESC 닫기. 기록은 3일간 보관 후 자동 삭제.
    public static class MissingMenu
    {
        static readonly (int n, string name)[] Items =
        {
            (33, "감자 증가 (700~1,300)"), (330, "감자 대량 증가 (7,000~15,000)"),
            (34, "감자 감소 (100~700)"), (340, "감자 대량 감소 (1,000~8,000)"),
            (50, "방해룰렛"), (51, "수호천사"), (77, "돈 +30"), (78, "돈 -30"),
            (100, "감자감자"), (112, "채소주문"), (200, "눈보라"), (1000, "피버타임"),
        };

        public static bool Open { get; private set; }
        static int _sel;
        static bool _armed; // Enter 한 번 누름 → 확인 대기
        static List<string> _records = new();
        static GUIStyle _title, _row, _rowSel, _note;
        static string LogPath => Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "PotatoDonation_grants.txt");

        public static void Update(Keyboard kb)
        {
            if (kb[Key.F7].wasPressedThisFrame) { SetOpen(!Open); return; }
            if (!Open) return;
            if (kb[Key.Escape].wasPressedThisFrame) { SetOpen(false); return; }
            if (kb[Key.UpArrow].wasPressedThisFrame || kb[Key.W].wasPressedThisFrame) { _sel = (_sel + Items.Length - 1) % Items.Length; _armed = false; }
            if (kb[Key.DownArrow].wasPressedThisFrame || kb[Key.S].wasPressedThisFrame) { _sel = (_sel + 1) % Items.Length; _armed = false; }
            if (kb[Key.Enter].wasPressedThisFrame || kb[Key.NumpadEnter].wasPressedThisFrame)
            {
                if (!_armed) { _armed = true; return; }
                _armed = false;
                Grant(Items[_sel]);
            }
        }

        static void Grant((int n, string name) item)
        {
            Effects.OnBalloon(item.n); // 실제 후원과 똑같이 처리
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\t{item.n}\t{item.name}";
            try { File.AppendAllText(LogPath, line + Environment.NewLine); }
            catch (Exception e) { MelonLoader.MelonLogger.Warning("Grant log write failed: " + e.Message); }
            Debuffs.ShowBanner($"누락 지급: {item.n}개 {item.name}");
            LoadRecords();
        }

        public static void LoadRecords()
        {
            try
            {
                _records = GrantLog.Prune(LogPath, DateTime.Now)
                    .Reverse().Take(8)
                    .Select(l => { var p = l.Split('\t'); return $"{p[0].Substring(5, 11)}  {p[1]}개 {p[2]}"; })
                    .ToList();
            }
            catch (Exception e) { _records = new List<string>(); MelonLoader.MelonLogger.Warning("Grant log: " + e.Message); }
        }

        static void SetOpen(bool open)
        {
            Open = open; _armed = false;
            if (open) LoadRecords();
            // W/S·방향키로 캐릭터가 움직이지 않게 조작 잠금
            try { EndGameDirector.Instance?._player?.SetControlsEnabled(!open, false); } catch { }
        }

        public static void OnGUI()
        {
            if (!Open) return;
            if (_title == null)
            {
                _title = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
                _row = new GUIStyle(GUI.skin.label) { fontSize = 16 };
                _rowSel = new GUIStyle(_row) { fontStyle = FontStyle.Bold };
                _rowSel.normal.textColor = Color.yellow;
                _note = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true };
            }
            float w = 440, h = 120 + Items.Length * 24 + 24 + Math.Max(1, _records.Count) * 20;
            var r = new Rect(Screen.width - w - 40, 40, w, h);
            GUI.Box(r, ""); GUI.Box(r, "");
            GUILayout.BeginArea(new Rect(r.x + 15, r.y + 10, r.width - 30, r.height - 20));
            GUILayout.Label("API 누락 지급", _title);
            GUILayout.Label("↑/↓ 또는 W/S 선택 · Enter 두 번 지급 · F7/ESC 닫기", _note);
            for (int i = 0; i < Items.Length; i++)
            {
                bool sel = i == _sel;
                string text = $"{(sel ? "▶ " : "   ")}{Items[i].n}개  {Items[i].name}";
                if (sel && _armed) text += "   ← Enter 한 번 더 누르면 지급";
                GUILayout.Label(text, sel ? _rowSel : _row);
            }
            GUILayout.Space(6);
            GUILayout.Label("최근 3일 지급 기록", _note);
            if (_records.Count == 0) GUILayout.Label("(없음)", _note);
            foreach (var rec in _records) GUILayout.Label(rec, _note);
            GUILayout.EndArea();
        }
    }
}
