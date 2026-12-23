using System;
using Il2CppPotatoPeeler;
using UnityEngine;

namespace PotatoDonation
{
    // F9 인게임 창: 방송국 ID 입력/연결 상태/테스트 버튼. 처음(ID 비어 있음) 게임에 들어오면 자동으로 한 번 열림.
    public static class Panel
    {
        public static bool Open { get; private set; }
        static string _bjInput;
        static bool _autoShown;
        static Rect _rect = new Rect(40, 40, 520, 250);
        static GUIStyle _big, _small;

        public static void Toggle() => SetOpen(!Open);

        // 창이 열려 있을 때 영문/숫자/밑줄 입력, Backspace 지우기, Enter 저장
        public static void Typing(UnityEngine.InputSystem.Keyboard kb)
        {
            if (!Open) return;
            if (kb[UnityEngine.InputSystem.Key.Escape].wasPressedThisFrame) { SetOpen(false); return; }
            if (kb[UnityEngine.InputSystem.Key.F10].wasPressedThisFrame && Mod.Instance.HasOfficialSdk) Mod.Instance.OpenWebPage();
            if (kb[UnityEngine.InputSystem.Key.Backspace].wasPressedThisFrame && _bjInput.Length > 0) _bjInput = _bjInput[..^1];
            if (kb[UnityEngine.InputSystem.Key.Enter].wasPressedThisFrame || kb[UnityEngine.InputSystem.Key.NumpadEnter].wasPressedThisFrame) { Mod.Instance.SetBjId(_bjInput); Debuffs.ShowBanner("방송국 ID 저장됨: " + _bjInput); }
            if (_bjInput.Length >= 40) return;
            for (var k = UnityEngine.InputSystem.Key.A; k <= UnityEngine.InputSystem.Key.Z; k++)
                if (kb[k].wasPressedThisFrame) _bjInput += (char)('a' + (k - UnityEngine.InputSystem.Key.A));
            for (var k = UnityEngine.InputSystem.Key.Digit1; k <= UnityEngine.InputSystem.Key.Digit0; k++)
                if (kb[k].wasPressedThisFrame) _bjInput += k == UnityEngine.InputSystem.Key.Digit0 ? '0' : (char)('1' + (k - UnityEngine.InputSystem.Key.Digit1));
            for (var k = UnityEngine.InputSystem.Key.Numpad0; k <= UnityEngine.InputSystem.Key.Numpad9; k++)
                if (kb[k].wasPressedThisFrame) _bjInput += (char)('0' + (k - UnityEngine.InputSystem.Key.Numpad0));
            if (kb[UnityEngine.InputSystem.Key.Minus].wasPressedThisFrame && (kb.shiftKey.isPressed)) _bjInput += '_';
        }

        // 처음 설치한 사람: 게임에 들어왔는데 ID가 비어 있으면 한 번 자동으로 열기
        public static void Tick()
        {
            if (_autoShown || Open || EndGameDirector.Instance?._player == null) return;
            _autoShown = true;
            if (string.IsNullOrWhiteSpace(Mod.Instance.BjId)) SetOpen(true);
        }

        static void SetOpen(bool open)
        {
            Open = open;
            if (open) _bjInput = Mod.Instance.BjId ?? "";
            try
            {
                EndGameDirector.Instance?._player?.SetControlsEnabled(!open, false);
            }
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
            GUILayout.Space(6);
            GUILayout.Label("SOOP 방송국 ID (방송국 주소 끝부분, 예: sooplive.co.kr/station/abc123 → abc123)", _small);
            // GUI.TextField는 이 게임 빌드에서 잘려 있고(unstripping failed) 마우스 클릭도 전달 안 됨 → 키보드 전용
            GUILayout.Box((_bjInput ?? "") + ((int)(Time.unscaledTime * 2) % 2 == 0 ? "|" : " "), GUILayout.Height(28));
            GUILayout.Label("Enter: 저장 후 연결   ·   Backspace: 지우기   ·   F9 / ESC: 닫기", _big);
            GUILayout.Label("연결 상태: " + StatusKo(SoopChatReader.Status), _small);
            GUILayout.Label("방송을 켠 상태여야 연결돼요. 로그인은 필요 없어요.", _small);

            GUILayout.Label("후원이 누락됐으면 F7 누락 지급 메뉴를 쓰세요.", _small);

            if (Mod.BridgeError != null) GUILayout.Label("공식 SDK 웹 연동: " + Mod.BridgeError, _small);
            else if (Mod.Instance.HasOfficialSdk) GUILayout.Label("F10: 공식 SDK 로그인 웹페이지 열기", _small);
            GUILayout.EndArea();
        }

        static string StatusKo(string s) =>
            s.StartsWith("connected") ? "연결됨" :
            s.StartsWith("off") ? "꺼짐 (ID 없음)" :
            s.StartsWith("broadcast offline") ? "방송이 꺼져 있음 (10초마다 재시도)" :
            s.StartsWith("looking") || s.StartsWith("connecting") ? "연결 중..." :
            s.StartsWith("disconnected") ? "끊김 (재연결 중)" : "오류: " + s;
    }
}
