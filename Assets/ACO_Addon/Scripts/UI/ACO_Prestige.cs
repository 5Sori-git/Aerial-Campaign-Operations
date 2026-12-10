using TMPro;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDK3.UdonNetworkCalling;

namespace ACO
{
    /// 프레스티지(2026-11-26) — 격납고 LOADOUT 패널 머리줄 버튼 + 예/아니오 확인 창. 로컬(내 저장만, 동기화 없음).
    ///  - 모든 강화가 10단계이고 미션 · 출격 카운트다운 중이 아닐 때만 버튼이 켜진다(아니면 "모든 강화 10단계 필요 n / 31").
    ///  - 누르면 확인 창: 빨간 경고(강화가 0단계로 · 되돌릴 수 없음), 남는 것(크레딧 · 무기 · 도장 · 칭호), 이번 단계 보상.
    ///    [예]는 창이 뜬 뒤 3초 동안 잠겨 3 · 2 · 1을 세고, 20초 동안 아무것도 안 누르면 · 미션이나 카운트다운이 시작되면 창이 닫힌다.
    ///  - [예]: ACO_PlayerProgress.DoPrestige — 강화를 모두 0단계로 · 프레스티지 +1(저장). 보상 무장은 횟수로 열린다(격납고 OTHER 탭).
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_Prestige : UdonSharpBehaviour
    {
        public const float YES_DELAY = 3f;
        public const float TIMEOUT = 20f;

        [Header("연결 (Bake가 넣는다)")]
        public ACO_PlayerProgress Progress;
        public ACO_GameFlow Flow;
        public ACO_Localization Loc;
        public ACO_UiSound Sound;

        [Header("패널 (프리팹 빌더가 넣는다)")]
        public Image Button;
        public TextMeshProUGUI ButtonLabel;
        public GameObject Modal;
        public TextMeshProUGUI ModalTitle;
        public TextMeshProUGUI ModalWarning;
        public TextMeshProUGUI ModalBody;
        public Image YesButton;
        public TextMeshProUGUI YesLabel;
        public Color ButtonOn = new Color(0.55f, 0.42f, 0.08f, 1f);
        public Color ButtonOff = new Color(0.12f, 0.14f, 0.13f, 1f);
        public Color YesLocked = new Color(0.25f, 0.1f, 0.1f, 1f);
        public Color YesReady = new Color(0.75f, 0.12f, 0.1f, 1f);

        private bool _open;
        private float _openAt;
        private float _timer;
        private int _seenVersion = -1;
        private int _shownCount = -1;

        void Start()
        {
            if (Modal && Modal.activeSelf) { Modal.SetActive(false); }
            Refresh();
        }

        void Update()
        {
            if (_open)
            {
                float t = Time.time - _openAt;
                if (t > TIMEOUT || Busy()) { Close(); return; }
                int count = Mathf.CeilToInt(YES_DELAY - t);
                if (count != _shownCount)
                {
                    _shownCount = count;
                    if (YesButton) { YesButton.color = count > 0 ? YesLocked : YesReady; }
                    if (YesLabel) { YesLabel.text = count > 0 ? count.ToString() : T("prestige.yes", "YES, PRESTIGE"); }
                }
            }
            _timer -= Time.deltaTime;
            if (_timer > 0f) { return; }
            _timer = 0.5f;
            if (!_open && !Near()) { return; }
            Refresh();   // 미션 · 카운트다운 상태도 바뀌므로 0.5초마다
        }

        // 근처일 때만 다시 그린다(2026-11-30 — 비행 중에도 저장 버전이 오를 때마다(비행 시간 · 지원 쿨다운 · 크레딧) 격납고 패널들이 한 프레임에 한꺼번에
        // 다시 그려 끊겼다). 멀리 있는 동안 바뀐 것은 돌아와 NEAR_DISTANCE 안에 들면(1초 안에) 그린다.
        private const float NEAR_DISTANCE = 40f;
        private float _nearCheckAt = -1f;
        private bool _near = true;
        private bool Near()
        {
            if (Time.time < _nearCheckAt) { return _near; }
            _nearCheckAt = Time.time + 1f;
            VRC.SDKBase.VRCPlayerApi lp = VRC.SDKBase.Networking.LocalPlayer;
            _near = lp == null || (lp.GetPosition() - transform.position).sqrMagnitude < NEAR_DISTANCE * NEAR_DISTANCE;
            return _near;
        }

        private bool Busy()
        {
            if (Flow != null && Flow.IsLoadoutLocked()) { return true; }
            return Progress != null && (Progress.IsInMission() || Progress.IsPiloting() || Progress.IsRearSeated());
        }

        private bool Ready() { return Progress != null && Progress.IsReady(); }

        private void Refresh()
        {
            if (Progress != null) { _seenVersion = Progress.GetVersion(); }
            if (!ButtonLabel && !Button) { return; }
            // 작은 버튼(2026-11-26 사용자 "현재레벨/최대레벨로 해서 작게"): "★n  강화 단계 합 / 최대 합" — 다 차면 금색으로 켜지고 누르면 확인 창.
            string text;
            bool on = false;
            if (!Ready()) { text = "..."; }
            else
            {
                on = Progress.CanPrestige() && !Busy();
                int max = Progress.CountUpgradeSlots() * Progress.GetMaxLevel();
                // "★II-248/310"(2026-11-27 — 로마 숫자 + 하이픈), 프레스티지 전엔 "★ 248/310"
                int pr = Progress.GetPrestige();
                text = (pr > 0 ? Progress.PrestigePrefix(pr) : "<color=#FFD24D>★</color> ") + Progress.SumUpgradeLevels() + "/" + max;
            }
            if (ButtonLabel) { ButtonLabel.text = text; }
            if (Button) { Button.color = on ? ButtonOn : ButtonOff; }
        }

        // ───────────── 버튼 ─────────────

        public void Open()
        {
            if (NetworkCalling.InNetworkCall) { return; }   // 버튼 전용 — 네트워크 호출(개조 클라이언트의 SendCustomNetworkEvent)은 무시 (2026-11-26 업로드 전 점검)
            if (!Ready() || !Progress.CanPrestige() || Busy()) { Play(ACO_UiSound.KIND_DENY); Refresh(); return; }
            _open = true;
            _openAt = Time.time;
            _shownCount = -1;
            FillModal();
            if (Modal && !Modal.activeSelf) { Modal.SetActive(true); }
            Play(ACO_UiSound.KIND_CLICK);
        }

        private void FillModal()
        {
            int next = (Progress != null ? Progress.GetPrestige() : 0) + 1;
            string nextRoman = Progress != null ? Progress.Roman(next) : next.ToString();
            if (ModalTitle) { ModalTitle.text = T1("prestige.title", "PRESTIGE ★{0}", nextRoman); }
            if (ModalWarning) { ModalWarning.text = T("prestige.warn", "ALL 31 UPGRADES RETURN TO LV 0.\nTHIS CANNOT BE UNDONE."); }
            if (ModalBody)
            {
                string reward = next == 1 ? T("prestige.reward.1", "REWARD: DUAL RAIL GUN (RGP-D) UNLOCKS, F-35B CAN BE BOUGHT")
                    : next == 2 ? T("prestige.reward.2", "REWARD: MULTI-PURPOSE SATURATION MISSILE CANISTER (MSMC) UNLOCKS")   // ★2 보상(2026-12-01)
                    : next == 3 ? T("prestige.reward.3", "REWARD: DUAL TACTICAL LASER POD (TLP-D) UNLOCKS")   // ★3 보상(2026-12-09, 6-469)
                    : next == 4 ? T("prestige.reward.4", "REWARD: ADVANCED ELECTRONIC WARFARE SYSTEM (AEWS) UNLOCKS")   // ★4 보상(2026-12-10, 6-471)
                    : T1("prestige.reward.star", "REWARD: ★{0} ON YOUR NAME TAG", nextRoman);
                ModalBody.text = T("prestige.keep", "CREDITS, WEAPONS YOU BOUGHT, PAINTS AND TITLES STAY.") + "\n\n<color=#FFD24D>" + reward + "</color>";
            }
        }

        public void Yes()
        {
            if (NetworkCalling.InNetworkCall) { return; }   // 버튼 전용 — 네트워크 호출(개조 클라이언트의 SendCustomNetworkEvent)은 무시 (2026-11-26 업로드 전 점검)
            if (!_open) { return; }
            if (Time.time - _openAt < YES_DELAY) { Play(ACO_UiSound.KIND_DENY); return; }
            if (Busy() || !Ready() || !Progress.CanPrestige()) { Close(); Play(ACO_UiSound.KIND_DENY); return; }
            bool ok = Progress.DoPrestige();
            Close();
            Play(ok ? ACO_UiSound.KIND_CONFIRM : ACO_UiSound.KIND_DENY);
        }

        public void No()
        {
            Close();
            Play(ACO_UiSound.KIND_CLICK);
        }

        private void Close()
        {
            _open = false;
            if (Modal && Modal.activeSelf) { Modal.SetActive(false); }
            Refresh();
        }

        private void Play(int kind)
        {
            if (Sound) { Sound.PlayAt(kind, transform.position); }
        }

        /// 번역 장치가 언어를 바꾸면 부른다.
        public void LocalizationChanged()
        {
            Refresh();
            if (_open) { _shownCount = -1; FillModal(); }
        }

        private string T(string key, string english)
        {
            if (Loc == null) { return english; }
            string s = Loc.Get(key);
            return s == key ? english : s;
        }
        private string T1(string key, string english, string a) { return T(key, english).Replace("{0}", a); }
        private string T2(string key, string english, string a, string b) { return T(key, english).Replace("{0}", a).Replace("{1}", b); }
    }
}
