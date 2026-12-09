using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using VRC.SDKBase;
using VRC.SDK3.Persistence;

namespace ACO
{
    /// 기체 표시 설정(6-368 — 데칼 스튜디오 [표시] 탭, 로컬 — 동기화 없음). 내 PlayerData에 저장하고, 다른 사람 화면은 조종사 값을 읽어 그린다
    /// (ACO_VehicleMarks — 헐넘버 · 콜사인 · 킬마크, ACO_VehicleDecal — 라운델 판).
    ///  - 자리 켜기: 스위치마다 비트(ToggleBits — ACO_VehicleMarks.M_*). 설정이 없으면 M_DEFAULT(예전 모습 — 새 자리는 꺼짐).
    ///  - 색: 헐넘버(기수 · 날개 · 꼬리 따로) · 콜사인 · 킬마크마다 팔레트 10색(ACO_VehicleMarks.PaletteColor — 번호 저장, 없으면 0 = 검정 · 날개 · 꼬리는 기수 색).
    ///  - 바꾸면 격납고 샘플 기체(표시 · 라운델 판)에 바로 보인다. 라운델은 라운델 탭에서 이미지를 불러와야 보인다.
    ///  - 콜사인 · 헐넘버 입력(사용자 "헐넘버랑 콜사인 입력도 이 탭에 넣어서 통일" — 기존 TAC 네임 패널은 그대로): ACO_TacName.SetCallsign · SetHull로 같은 키 · 같은 규칙.
    /// 버튼은 이 스크립트의 이벤트를 바로 부른다(T00 … 스위치, H0 … 기수 헐넘버 색, W0 … 날개 헐넘버 색, V0 … 꼬리 헐넘버 색, N0 … 콜사인 색, K0 … 킬마크 색).
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_MarkPicker : UdonSharpBehaviour
    {
        [Header("연결 (Bake가 넣는다)")]
        public ACO_Localization Loc;
        public ACO_UiSound Sound;
        public ACO_DecalStudio Studio;
        [Tooltip("격납고 샘플 기체의 표시(바꾸면 바로 다시 읽게)")]
        public ACO_VehicleMarks SampleMarks;
        [Tooltip("콜사인 · 헐넘버 저장 규칙(씬의 TAC 네임 — Bake가 넣는다)")]
        public ACO_TacName Tac;

        [Header("이름 입력 (프리팹 빌더가 넣는다)")]
        public InputField CallsignInput;
        public InputField HullInput;

        [Header("스위치 (프리팹 빌더가 넣는다)")]
        public Image[] ToggleBacks;
        public TextMeshProUGUI[] ToggleStates;
        [Tooltip("스위치마다 자리 비트(ACO_VehicleMarks.M_*)")]
        public int[] ToggleBits;

        [Header("색 (프리팹 빌더가 넣는다 — 줄마다 COLOR_COUNT칸: 헐넘버 기수 · 날개 · 꼬리 · 콜사인 · 킬마크)")]
        public Image[] SwatchFrames;
        public TextMeshProUGUI MessageText;

        [Header("색")]
        public Color ToggleOn = new Color(0.12f, 0.42f, 0.22f, 1f);
        public Color ToggleOff = new Color(0.05f, 0.12f, 0.08f, 1f);
        public Color FrameOn = new Color(0.9f, 1f, 0.92f, 1f);
        public Color FrameOff = new Color(0f, 0f, 0f, 0.6f);

        private bool _shown;
        private bool _restored;
        private string _msgKey = "";
        private string _msgEn = "";
        private bool _msgRed;

        void Start() { Refresh(); }

        public void SetShown(bool on)
        {
            _shown = on;
            if (on) { _msgKey = ""; FillNames(); Refresh(); }
        }

        /// 입력 칸을 저장 값으로(다른 패널에서 바꿨을 수 있다).
        private void FillNames()
        {
            if (Tac == null) { return; }
            if (CallsignInput) { CallsignInput.text = Tac.GetMyCallsign(); }
            if (HullInput) { HullInput.text = Tac.GetMyHull(); }
        }

        // ───────────── 콜사인 · 헐넘버 ─────────────

        public void SubmitCallsign() { SaveCallsign(CallsignInput ? CallsignInput.text : ""); }
        public void ClearCallsign() { SaveCallsign(""); }
        public void SubmitHull() { SaveHull(HullInput ? HullInput.text : ""); }
        public void ClearHull() { SaveHull(""); }

        private void SaveCallsign(string raw)
        {
            string name = Tac != null ? Tac.SetCallsign(raw) : null;
            if (name == null) { Message("common.loadingsave", "LOADING SAVE DATA...", true); Play(ACO_UiSound.KIND_DENY); return; }
            if (CallsignInput) { CallsignInput.text = name; }
            Message(name.Length > 0 ? "tac.msg.set" : "tac.msg.cleared", name.Length > 0 ? "CALLSIGN SET" : "CALLSIGN CLEARED", false);
            if (SampleMarks) { SampleMarks.RefreshNow(); }
            Play(name.Length > 0 ? ACO_UiSound.KIND_CONFIRM : ACO_UiSound.KIND_CLICK);
        }

        private void SaveHull(string raw)
        {
            string hull = Tac != null ? Tac.SetHull(raw) : null;
            if (hull == null) { Message("common.loadingsave", "LOADING SAVE DATA...", true); Play(ACO_UiSound.KIND_DENY); return; }
            if (HullInput) { HullInput.text = hull; }
            Message(hull.Length > 0 ? "mark.msg.hullset" : "mark.msg.hullcleared", hull.Length > 0 ? "HULL NUMBER SET" : "HULL NUMBER CLEARED", false);
            if (SampleMarks) { SampleMarks.RefreshNow(); }
            Play(hull.Length > 0 ? ACO_UiSound.KIND_CONFIRM : ACO_UiSound.KIND_CLICK);
        }

        // ───────────── 버튼 ─────────────

        public void T00() { Toggle(0); }
        public void T01() { Toggle(1); }
        public void T02() { Toggle(2); }
        public void T03() { Toggle(3); }
        public void T04() { Toggle(4); }
        public void T05() { Toggle(5); }
        public void T06() { Toggle(6); }
        public void T07() { Toggle(7); }
        public void T08() { Toggle(8); }
        public void T09() { Toggle(9); }
        public void T10() { Toggle(10); }
        public void T11() { Toggle(11); }

        public void H0() { SetColor(ACO_VehicleMarks.KEY_COL_HULL, 0); }
        public void H1() { SetColor(ACO_VehicleMarks.KEY_COL_HULL, 1); }
        public void H2() { SetColor(ACO_VehicleMarks.KEY_COL_HULL, 2); }
        public void H3() { SetColor(ACO_VehicleMarks.KEY_COL_HULL, 3); }
        public void H4() { SetColor(ACO_VehicleMarks.KEY_COL_HULL, 4); }
        public void H5() { SetColor(ACO_VehicleMarks.KEY_COL_HULL, 5); }
        public void H6() { SetColor(ACO_VehicleMarks.KEY_COL_HULL, 6); }
        public void H7() { SetColor(ACO_VehicleMarks.KEY_COL_HULL, 7); }
        public void H8() { SetColor(ACO_VehicleMarks.KEY_COL_HULL, 8); }
        public void H9() { SetColor(ACO_VehicleMarks.KEY_COL_HULL, 9); }
        public void W0() { SetColor(ACO_VehicleMarks.KEY_COL_HULL_FLAP, 0); }
        public void W1() { SetColor(ACO_VehicleMarks.KEY_COL_HULL_FLAP, 1); }
        public void W2() { SetColor(ACO_VehicleMarks.KEY_COL_HULL_FLAP, 2); }
        public void W3() { SetColor(ACO_VehicleMarks.KEY_COL_HULL_FLAP, 3); }
        public void W4() { SetColor(ACO_VehicleMarks.KEY_COL_HULL_FLAP, 4); }
        public void W5() { SetColor(ACO_VehicleMarks.KEY_COL_HULL_FLAP, 5); }
        public void W6() { SetColor(ACO_VehicleMarks.KEY_COL_HULL_FLAP, 6); }
        public void W7() { SetColor(ACO_VehicleMarks.KEY_COL_HULL_FLAP, 7); }
        public void W8() { SetColor(ACO_VehicleMarks.KEY_COL_HULL_FLAP, 8); }
        public void W9() { SetColor(ACO_VehicleMarks.KEY_COL_HULL_FLAP, 9); }
        public void V0() { SetColor(ACO_VehicleMarks.KEY_COL_HULL_FIN, 0); }
        public void V1() { SetColor(ACO_VehicleMarks.KEY_COL_HULL_FIN, 1); }
        public void V2() { SetColor(ACO_VehicleMarks.KEY_COL_HULL_FIN, 2); }
        public void V3() { SetColor(ACO_VehicleMarks.KEY_COL_HULL_FIN, 3); }
        public void V4() { SetColor(ACO_VehicleMarks.KEY_COL_HULL_FIN, 4); }
        public void V5() { SetColor(ACO_VehicleMarks.KEY_COL_HULL_FIN, 5); }
        public void V6() { SetColor(ACO_VehicleMarks.KEY_COL_HULL_FIN, 6); }
        public void V7() { SetColor(ACO_VehicleMarks.KEY_COL_HULL_FIN, 7); }
        public void V8() { SetColor(ACO_VehicleMarks.KEY_COL_HULL_FIN, 8); }
        public void V9() { SetColor(ACO_VehicleMarks.KEY_COL_HULL_FIN, 9); }
        public void N0() { SetColor(ACO_VehicleMarks.KEY_COL_NAME, 0); }
        public void N1() { SetColor(ACO_VehicleMarks.KEY_COL_NAME, 1); }
        public void N2() { SetColor(ACO_VehicleMarks.KEY_COL_NAME, 2); }
        public void N3() { SetColor(ACO_VehicleMarks.KEY_COL_NAME, 3); }
        public void N4() { SetColor(ACO_VehicleMarks.KEY_COL_NAME, 4); }
        public void N5() { SetColor(ACO_VehicleMarks.KEY_COL_NAME, 5); }
        public void N6() { SetColor(ACO_VehicleMarks.KEY_COL_NAME, 6); }
        public void N7() { SetColor(ACO_VehicleMarks.KEY_COL_NAME, 7); }
        public void N8() { SetColor(ACO_VehicleMarks.KEY_COL_NAME, 8); }
        public void N9() { SetColor(ACO_VehicleMarks.KEY_COL_NAME, 9); }
        public void K0() { SetColor(ACO_VehicleMarks.KEY_COL_KILL, 0); }
        public void K1() { SetColor(ACO_VehicleMarks.KEY_COL_KILL, 1); }
        public void K2() { SetColor(ACO_VehicleMarks.KEY_COL_KILL, 2); }
        public void K3() { SetColor(ACO_VehicleMarks.KEY_COL_KILL, 3); }
        public void K4() { SetColor(ACO_VehicleMarks.KEY_COL_KILL, 4); }
        public void K5() { SetColor(ACO_VehicleMarks.KEY_COL_KILL, 5); }
        public void K6() { SetColor(ACO_VehicleMarks.KEY_COL_KILL, 6); }
        public void K7() { SetColor(ACO_VehicleMarks.KEY_COL_KILL, 7); }
        public void K8() { SetColor(ACO_VehicleMarks.KEY_COL_KILL, 8); }
        public void K9() { SetColor(ACO_VehicleMarks.KEY_COL_KILL, 9); }

        private bool Ready()
        {
            // 저장 값을 불러오기 전에는 쓰지 않는다(덮어쓰기 방지)
            if (!_restored)
            {
                Message("common.loadingsave", "LOADING SAVE DATA...", true);
                Play(ACO_UiSound.KIND_DENY);
                return false;
            }
            return true;
        }

        private void Toggle(int i)
        {
            if (ToggleBits == null || i < 0 || i >= ToggleBits.Length || !Ready()) { return; }
            int mask = ACO_VehicleMarks.ReadMask(Networking.LocalPlayer) ^ ToggleBits[i];
            PlayerData.SetInt(ACO_VehicleMarks.KEY_MARK_ON, mask);
            Changed();
        }

        private void SetColor(string key, int index)
        {
            if (!Ready()) { return; }
            PlayerData.SetInt(key, index);
            Changed();
        }

        private void Changed()
        {
            _msgKey = "";
            Refresh();
            if (SampleMarks) { SampleMarks.RefreshNow(); }
            if (Studio) { Studio.RefreshMarks(); }
            Play(ACO_UiSound.KIND_CLICK);
        }

        // ───────────── 표시 ─────────────

        private void Refresh()
        {
            VRCPlayerApi me = Networking.LocalPlayer;
            int mask = ACO_VehicleMarks.ReadMask(me);
            if (ToggleBits != null)
            {
                for (int i = 0; i < ToggleBits.Length; i++)
                {
                    bool on = (mask & ToggleBits[i]) != 0;
                    if (ToggleBacks != null && i < ToggleBacks.Length && ToggleBacks[i]) { ToggleBacks[i].color = on ? ToggleOn : ToggleOff; }
                    if (ToggleStates != null && i < ToggleStates.Length && ToggleStates[i])
                    {
                        ToggleStates[i].text = on ? T("mark.state.on", "ON") : "<color=#7F9F88>" + T("mark.state.off", "OFF") + "</color>";
                    }
                }
            }
            if (SwatchFrames != null)
            {
                int n = ACO_VehicleMarks.COLOR_COUNT;
                int ch = ACO_VehicleMarks.ReadColor(me, ACO_VehicleMarks.KEY_COL_HULL);
                int cw = ACO_VehicleMarks.ReadColorOr(me, ACO_VehicleMarks.KEY_COL_HULL_FLAP, ch);
                int cv = ACO_VehicleMarks.ReadColorOr(me, ACO_VehicleMarks.KEY_COL_HULL_FIN, ch);
                int cn = ACO_VehicleMarks.ReadColor(me, ACO_VehicleMarks.KEY_COL_NAME);
                int ck = ACO_VehicleMarks.ReadColor(me, ACO_VehicleMarks.KEY_COL_KILL);
                for (int i = 0; i < SwatchFrames.Length; i++)
                {
                    if (!SwatchFrames[i]) { continue; }
                    int row = i / n, c = i % n;
                    int sel = row == 0 ? ch : (row == 1 ? cw : (row == 2 ? cv : (row == 3 ? cn : ck)));
                    SwatchFrames[i].color = c == sel ? FrameOn : FrameOff;
                }
            }
            if (MessageText)
            {
                string m = _msgKey.Length > 0 ? T(_msgKey, _msgEn) : "";
                MessageText.text = _msgRed && m.Length > 0 ? "<color=#FF5544>" + m + "</color>" : m;
            }
        }

        private void Message(string key, string english, bool red)
        {
            _msgKey = key;
            _msgEn = english;
            _msgRed = red;
            Refresh();
        }

        private void Play(int kind)
        {
            if (Sound) { Sound.PlayAt(kind, transform.position); }
        }

        public override void OnPlayerRestored(VRCPlayerApi player)
        {
            if (Utilities.IsValid(player) && player.isLocal) { _restored = true; SendCustomEventDelayedFrames(nameof(_FillLater), 2); Refresh(); }
        }

        /// 불러오기 직후: TAC 네임이 먼저 복원되도록 조금 뒤에 입력 칸을 채운다.
        public void _FillLater() { FillNames(); }

        /// 번역 장치가 언어를 바꾸면 부른다.
        public void LocalizationChanged() { Refresh(); }

        private string T(string key, string english)
        {
            if (Loc == null) { return english; }
            string s = Loc.Get(key);
            return s == key ? english : s;
        }
    }
}
