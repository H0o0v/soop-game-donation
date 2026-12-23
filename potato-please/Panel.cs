using Il2CppPotatoPeeler;
using SoopDonation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PotatoDonation
{
    // F9 인게임 창: 연동 상태와 연동 페이지 열기(F10). 앱 키가 없으면 게임에 들어올 때 한 번 자동으로 열림.
    // 이 게임 빌드는 마우스 클릭이 IMGUI 버튼에 전달되지 않아 키보드 전용.
    public static class Panel
    {
        public static bool Open { get; private set; }
        static bool _autoShown;
        static Rect _rect = new Rect(40, 40, 520, 210);
        static GUIStyle _big, _small;

        public static void Toggle() => SetOpen(!Open);

        public static void Keys(Keyboard kb)
        {
            if (kb[Key.Escape].wasPressedThisFrame) SetOpen(false);
            if (kb[Key.F10].wasPressedThisFrame) Bridge.Open();
        }

        public static void Tick()
        {
            if (_autoShown || Open || EndGameDirector.Instance?._player == null) return;
            _autoShown = true;
            if (!Bridge.Running) SetOpen(true);
        }

        static void SetOpen(bool open)
        {
            Open = open;
            try { EndGameDirector.Instance?._player?.SetControlsEnabled(!open, false); }
            catch { } // 메인 메뉴 등 플레이어가 없을 때
        }

        public static void OnGUI()
        {
            if (!Open) return;
            if (_big == null)
            {
                _big = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, wordWrap = true };
                _small = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true };
            }
            GUI.Box(_rect, "");
            GUILayout.BeginArea(new Rect(_rect.x + 15, _rect.y + 10, _rect.width - 30, _rect.height - 20));
            GUILayout.Label("감자 후원 연동", _big);
            GUILayout.Label("상태: " + BridgeConfig.Status, _small);
            GUILayout.Label("F10: 연동 페이지 열기   ·   F9 / ESC: 닫기", _big);
            GUILayout.Label("연동 페이지에서 SOOP에 로그인하고, 방송하는 동안 그 페이지를 열어 두세요.", _small);
            GUILayout.Label("후원이 누락됐으면 F7 누락 지급 메뉴를 쓰세요.", _small);
            GUILayout.EndArea();
        }
    }
}
