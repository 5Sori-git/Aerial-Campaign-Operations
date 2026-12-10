using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using VRC.SDK3.UdonNetworkCalling;

namespace ACO
{
    /// 격납고 강화 상점(로컬 전용, 동기화 없음). 분류 탭(ACO_PlayerProgress.CAT_*: 기체/일반 미사일/특수 대공/특수 대지/특수 폭탄)을 고르면
    /// 그 분류의 강화 항목이 줄마다 버튼 하나로 보인다. 줄은 분류 중 가장 긴 것만큼 있고 남는 줄은 숨긴다.
    /// 구매는 두 단계다(클릭 실수 방지): 줄을 누르면 고르기만 하고(줄이 강조되고 아래 구매 버튼에 다음 단계와 가격), 구매 버튼(BuyButton)을 눌러야 산다.
    /// 구매 버튼이 없는 예전 격납고 프리팹이면 줄을 누르자마자 산다.
    /// 버튼 글자: "이름  [##---]  +20%  4,000 CR". 보유 크레딧과 지난 미션 보상도 보여 준다. 진행도 값이 바뀔 때만 다시 그린다.
    /// 패널은 격납고 프리팹(ACO_Hangar)에 같이 있다 — 프리팹 빌더가 만든다. 강화는 다음 탑승부터 적용된다.
    /// 마지막 탭(TAB_SUPPLY, 화면 이름 EQUIPMENT — 예전 ITEMS)은 소모품 장비: 줄마다 "이름  효과  EQUIPPED/가격" — 고르고 구매 버튼으로 산다(종류마다 1개, 출격한 미션이 끝나면 사라진다).
    /// SUPPORT 탭(TAB_SUPPORT, 예전 OTHER 자리 — 기총은 AIRFRAME으로 옮겼다)은 지원 호출권(6-142): "이름  효과 ×장수  가격/MAX" — 산 만큼 쌓이고 남는다.
    /// 이번 출격에 가져갈 지원은 격납고 왼쪽 SUPPORT 줄에서 고른다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_Shop : UdonSharpBehaviour
    {
        /// 소모품 탭 번호(강화 분류 다음).
        public const int TAB_SUPPLY = ACO_PlayerProgress.CATEGORY_COUNT;
        /// 지원 호출권 탭(강화 분류 CAT_SUPPORT 자리 — 강화 항목 대신 호출권 줄).
        public const int TAB_SUPPORT = ACO_PlayerProgress.CAT_SUPPORT;
        /// 기종 탭(2026-11-28 — 탭 줄 맨 앞에 보인다): 강화 줄 대신 기종 카드 3장(실루엣 · 그래프 6칸 · 특징 · 선택/구매 버튼).
        public const int TAB_AIRCRAFT = TAB_SUPPLY + 1;
        /// 그래프 항목 수(속도 · 가속 · 기동성 · 내구 — 2026-11-28 선회 · 롤을 기동성으로 합치고 연료를 뺌)
        public const int AIRCRAFT_STATS = 4;
        /// 카드 특성란 줄 수(프로필 TraitKeys 앞에서부터)
        public const int AIRCRAFT_TRAITS = 3;
        /// 그래프 한 항목의 칸 수
        public const int AIRCRAFT_CELLS = 10;
        /// 특성 '?' 도움말 번호(프로필 TraitHelp — 2026-11-29): 0 = F-35B 저속 모드(STOVL), 1 = F/A-18F 후방석 미사일, 2 = F-14 후방석 피닉스(6-435)
        public const int HELP_STOVL = 0;
        public const int HELP_WSO = 1;
        public const int HELP_PHOENIX = 2;

        // 탭 설명(CAT_* 순서 + 소모품) — 영어(번역 장치가 없을 때). 번역 키는 _tabInfoKeys
        private string[] _tabInfoKeys = new string[] { "shop.tabinfo.airframe", "shop.tabinfo.missile", "shop.tabinfo.aam", "shop.tabinfo.agm", "shop.tabinfo.bomb", "shop.tabinfo.support", "shop.tabinfo.equipment", "shop.tabinfo.aircraft" };
        private string[] _tabInfo = new string[] {
            "YOUR AIRCRAFT: HULL, HANDLING, ENGINE, FUEL, FLARES AND GUN",
            "THE STANDARD MISSILES EVERY AIRCRAFT CARRIES",
            "APPLIES TO ALL SPECIAL AIR-TO-AIR WEAPONS",
            "APPLIES TO ALL SPECIAL AIR-TO-GROUND WEAPONS",
            "APPLIES TO ALL BOMBS AND ROCKETS",
            "CALLS ARE KEPT UNTIL USED. TAKE ONE ON A SORTIE UNDER SUPPORT (LEFT)",
            "FITTED FOR ONE MISSION. USED UP WHEN THE MISSION ENDS",
            "PICK THE AIRCRAFT FOR YOUR ROSTER SLOT. UPGRADES APPLY TO EVERY TYPE" };

        [Header("상세 칸 (줄을 고르면 아래 칸에 설명·수치 — 6-151)")]
        [Tooltip("상세 칸 글자(프리팹 빌더가 만든다). 비우면 상세 칸 없음(예전 프리팹)")]
        public TextMeshProUGUI DetailText;
        [Tooltip("강화 설명(강화 ID 순서, 30개)")]
        public string[] UpgradeDescriptions = new string[] {
            "REINFORCED AIRFRAME. TAKES MORE HITS BEFORE GOING DOWN.",
            "SHARPER CONTROL RESPONSE FOR TIGHTER TURNS AND FASTER ROLLS. HIGHER LEVELS UNLOCK PSM.",
            "MORE THRUST FOR FASTER CLIMBS AND ACCELERATION.",
            "LOWER FUEL BURN. STAY IN THE FIGHT LONGER.",
            "EXTRA FLARE CARTRIDGES IN THE DISPENSER.",
            "HEAVIER CANNON ROUNDS.",
            "BIGGER WARHEADS ON YOUR STANDARD MISSILES.",
            "MORE STANDARD MISSILES PER SORTIE.",
            "YOUR STANDARD MISSILES PULL HARDER TO STAY ON A TURNING TARGET.",
            "THE SEEKER LOCKS ON FASTER.",
            "LOCK TARGETS FROM FARTHER OUT.",
            "YOUR STANDARD MISSILES KEEP TRACKING AT WIDER ANGLES.",
            "RAILS RELOAD FASTER BETWEEN SHOTS.",
            "BIGGER WARHEADS ON SPECIAL AIR-TO-AIR WEAPONS.",
            "MORE SPECIAL AIR-TO-AIR WEAPONS PER SORTIE.",
            "SPECIAL AIR-TO-AIR WEAPONS PULL HARDER TO STAY ON A TURNING TARGET.",
            "THE SEEKER LOCKS ON FASTER.",
            "LOCK TARGETS FROM FARTHER OUT.",
            "SPECIAL AIR-TO-AIR WEAPONS KEEP TRACKING AT WIDER ANGLES.",
            "RAILS RELOAD FASTER BETWEEN SHOTS.",
            "BIGGER WARHEADS ON SPECIAL AIR-TO-GROUND WEAPONS.",
            "MORE SPECIAL AIR-TO-GROUND WEAPONS PER SORTIE.",
            "WIDER BLAST FROM EACH HIT.",
            "THE SEEKER LOCKS ON FASTER.",
            "LOCK TARGETS FROM FARTHER OUT.",
            "RAILS RELOAD FASTER BETWEEN SHOTS.",
            "BIGGER WARHEADS ON BOMBS AND ROCKETS.",
            "MORE BOMBS AND ROCKETS PER SORTIE.",
            "WIDER BLAST FROM EACH HIT.",
            "RAILS RELOAD FASTER BETWEEN SHOTS." };
        [Tooltip("장비(소모품) 설명(CONS_* 순서) — 셋째 줄에 정확한 효과 수치가 붙는다")]
        public string[] ConsumableDescriptions = new string[] {
            "BOLT-ON ARMOR FOR ONE MISSION.",
            "AN EXTRA FLARE POD FOR ONE MISSION.",
            "EXTRA SPECIAL WEAPON LOAD FOR ONE MISSION.",
            "AN EXTERNAL TANK FOR ONE MISSION." };
        [Tooltip("호출권 설명(CALL_* 순서)")]
        public string[] CallDescriptions = new string[] {
            "A BOMBER DROPS A GUIDED BOMB ON THE SPOT YOU MARK.",
            "A DRONE FLIES TO YOU AND REFILLS FUEL, AMMO AND FLARES.",
            "A DRONE FLIES ESCORT AND SHOOTS DOWN MISSILES AIMED AT YOU.",
            "TWO FRIENDLY AI FIGHTERS JOIN YOU AND ATTACK ENEMY FIGHTERS FIRST, THEN GROUND TARGETS. THEIR KILLS COUNT AS YOURS." };
        [Tooltip("호출권 주의사항(CALL_* 순서 — 상세 칸 셋째 줄, 노랑). 정확한 수치는 쓰지 않는다")]
        public string[] CallCautions = new string[] {
            "THE BOMB HITS THE SPOT MARKED WHEN YOU CALL IT AND TAKES TIME TO ARRIVE. MOVING TARGETS MAY BE GONE BY THEN.",
            "FLY STRAIGHT AND LEVEL AT A STEADY SPEED UNTIL THE HOSE CONNECTS. HARD TURNS OR FLYING TOO SLOW BREAK CONTACT.",
            "IT ONLY PROTECTS YOU, NOT YOUR WINGMEN, AND LEAVES AFTER A WHILE.",
            "ONLY DURING AN OPERATION. THEY CAN BE SHOT DOWN." };
        // 설명 · 상세 칸 · 안내 문장은 번역 표(prog.* · shop.*)에서 — 위 배열은 번역 장치가 없을 때의 영어(6-166)
        [Tooltip("번역 장치(6-166). Bake가 넣는다")]
        public ACO_Localization Loc;

        [Tooltip("빌드 시 ACO_SceneBaker가 씬의 진행도를 넣는다")]
        public ACO_PlayerProgress Progress;
        [Tooltip("Bake가 넣는다 — 기동성 상세 칸의 받음각 · 하중 한계를 계산할 플레이어 기체 강화 스크립트(6-179). 비면 그 두 줄은 없다")]
        public ACO_VehicleUpgrades MobilityPreview;

        [Header("게임 진행")]
        [Tooltip("빌드 시 ACO_SceneBaker가 넣는다. 모두 READY해 출격 카운트다운이 시작되면 강화 구매를 막는다")]
        public ACO_GameFlow Flow;

        [Header("패널 표시 (프리팹 빌더가 채운다)")]
        [Tooltip("보유 크레딧(크게)")]
        public TextMeshProUGUI CreditsText;
        [Tooltip("지난 미션 보상. 비면 CreditsText 둘째 줄에 쓴다")]
        public TextMeshProUGUI LastRewardText;
        [Tooltip("분류 탭 버튼 배경(CAT_* 순서)")]
        public Image[] TabImages;
        [Tooltip("지금 탭의 설명 한 줄")]
        public TextMeshProUGUI TabInfoText;
        [Tooltip("강화 칸 머리 탭 배경(0 강화, 1 기체 선택 — 2026-11-28). 강화를 고르면 분류 탭 줄이 보이고, 기체 선택이면 기종 카드만")]
        public Image[] HeaderTabImages;
        [Tooltip("머리 탭 글자(고른 탭은 금색)")]
        public TextMeshProUGUI[] HeaderTabTexts;
        public Color HeaderTabColor = new Color(0.035f, 0.05f, 0.055f, 1f);
        public Color HeaderTabSelectedColor = new Color(0.11f, 0.3f, 0.18f, 1f);
        public Color HeaderTextColor = new Color(0.62f, 0.7f, 0.66f, 1f);
        public Color HeaderTextSelectedColor = new Color(1f, 0.82f, 0.3f, 1f);
        [Tooltip("강화 줄 버튼(남는 줄은 끈다)")]
        public GameObject[] RowObjects;
        [Tooltip("강화 줄 버튼 글자")]
        public TextMeshProUGUI[] RowTexts;
        [Tooltip("강화 줄 버튼 배경")]
        public Image[] RowImages;
        [Tooltip("강화 줄 왼쪽 아이콘(줄마다 하나, 탭에 따라 그림이 바뀐다)")]
        public Image[] RowIcons;
        [Tooltip("강화 항목별 아이콘(강화 ID 순서, ACO_PlayerProgress.UPGRADE_COUNT개). 프리팹 빌더가 Textures/Icons에서 채운다")]
        public Sprite[] UpgradeIcons;
        [Tooltip("소모품 아이콘(CONS_* 순서). 프리팹 빌더가 채운다")]
        public Sprite[] ConsumableIcons;
        [Tooltip("지원 호출권 아이콘(CALL_* 순서). Bake가 채운다")]
        public Sprite[] CallIcons;
        [Tooltip("격납고 전시 기체의 장비 외형(CONS_* 순서: 장갑판, 대응탄 포드, 탄약 증량, 연료탱크). 사 둔 장비와 EQUIPMENT 탭에서 고른 장비를 켠다(로컬 — 사기 전 미리보기)")]
        public GameObject[] ConsumablePreviewVisuals;
        [Tooltip("안내/오류 한 줄")]
        public TextMeshProUGUI MessageText;
        [Tooltip("고른 줄을 사는 버튼(ACO_HangarButton, Action = 상점 구매). 비우면 줄을 누르자마자 산다(예전 방식)")]
        public GameObject BuyButton;
        [Tooltip("구매 버튼 글자(\"BUY LV3  4,000 CR\" 등)")]
        public TextMeshProUGUI BuyText;
        [Tooltip("적용 단계 버튼 묶음(− · + · 최대 — 출력 · 기동성을 골랐을 때만 켠다, 6-345). 프리팹 빌더가 채운다")]
        public GameObject AppliedControls;
        [Tooltip("장비 자동 구매 버튼(6-476 — EQUIPMENT 탭에서 줄을 골랐을 때만 켠다, ACO_HangarButton Action 12). 프리팹 빌더가 채운다")]
        public GameObject AutoBuyButton;
        [Tooltip("자동 구매 버튼 글자(AUTO BUY ON/OFF)")]
        public TextMeshProUGUI AutoBuyText;
        public Color AutoOnColor = new Color(0.1f, 0.42f, 0.58f, 1f);
        public Color AutoOffColor = new Color(0.16f, 0.17f, 0.17f, 1f);
        public Color NormalColor = new Color(0.08f, 0.3f, 0.14f, 1f);
        public Color MaxedColor = new Color(0.25f, 0.75f, 0.35f, 1f);
        public Color TooExpensiveColor = new Color(0.12f, 0.14f, 0.13f, 1f);
        [Tooltip("고른 줄 색")]
        public Color SelectedRowColor = new Color(0.45f, 0.4f, 0.12f, 1f);
        public Color TabColor = new Color(0.08f, 0.3f, 0.14f, 1f);
        public Color TabSelectedColor = new Color(0.25f, 0.75f, 0.35f, 1f);
        [Tooltip("구매 버튼 색: 살 수 있을 때 / 못 살 때(고른 게 없음·크레딧 부족·최대 단계)")]
        public Color BuyColor = new Color(0.45f, 0.4f, 0.12f, 1f);
        public Color BuyDisabledColor = new Color(0.16f, 0.17f, 0.17f, 1f);

        [Header("기종 탭 (프리팹 빌더가 채운다 — 2026-11-28)")]
        [Tooltip("기종 카드 묶음(기종 탭에서만 켠다)")]
        public GameObject AircraftPanel;
        [Tooltip("기종 탭에서 숨기는 강화 칸 물건(분류 탭 · 탭 안내 · 상세 칸 · 구매 버튼 등)")]
        public GameObject[] UpgradeOnlyObjects;
        [Tooltip("기체 선택 안내(두 줄 — 분류 탭 줄 자리에 쓴다)")]
        public TextMeshProUGUI AircraftInfoText;
        [Tooltip("카드(형식 번호 순서 — 안 쓰는 형식은 숨긴다)")]
        public GameObject[] AircraftCards;
        public Image[] AircraftCardFrames;
        public TextMeshProUGUI[] AircraftNames;
        public TextMeshProUGUI[] AircraftInfos;
        public Image[] AircraftSilhouettes;
        [Tooltip("그래프 칸(카드 × AIRCRAFT_STATS × AIRCRAFT_CELLS — 카드마다 속도 · 가속 · 기동성 · 내구, 항목마다 10칸)")]
        public Image[] AircraftStatCells;
        [Tooltip("특성란 글자(카드 × AIRCRAFT_TRAITS — 한 줄에 특성 하나)")]
        public TextMeshProUGUI[] AircraftTraitTexts;
        public Color TraitFeatureColor = new Color(0.9f, 0.93f, 0.92f, 1f);
        public Color TraitPlusColor = new Color(0.45f, 0.95f, 0.55f, 1f);
        public Color TraitMinusColor = new Color(1f, 0.6f, 0.25f, 1f);
        public Color StatOnColor = new Color(0.45f, 0.85f, 0.6f, 1f);
        public Color StatOffColor = new Color(0.08f, 0.11f, 0.11f, 1f);
        public Image[] AircraftButtonImages;
        public TextMeshProUGUI[] AircraftButtonTexts;
        public Color AircraftFrameColor = new Color(0.22f, 0.36f, 0.3f, 1f);
        public Color AircraftCurrentColor = new Color(1f, 0.82f, 0.3f, 1f);
        public Color SilhouetteColor = new Color(0.75f, 0.92f, 0.82f, 1f);
        public Color SilhouetteLockedColor = new Color(0.25f, 0.3f, 0.28f, 1f);

        [Header("특성 도움말 (프리팹 빌더가 채운다 — 2026-11-29)")]
        [Tooltip("특성 줄 오른쪽 '?' 버튼(카드 × AIRCRAFT_TRAITS — 프로필 TraitHelp가 0 이상인 줄만 켠다)")]
        public GameObject[] AircraftTraitHelpButtons;
        [Tooltip("도움말 창(카드 자리를 덮는다 — 내 화면에서만)")]
        public GameObject HelpPopup;
        [Tooltip("도움말 페이지들 · 각 페이지의 도움말 번호(HELP_* — 같은 번호 페이지를 순서대로 넘긴다)")]
        public GameObject[] HelpPages;
        public int[] HelpPageTopic;
        public GameObject HelpPrevButton;
        public GameObject HelpNextButton;
        [Tooltip("페이지 번호 글자(\"1 / 2\")")]
        public TextMeshProUGUI HelpPageText;

        private int _helpTopic = -1;
        private int _helpPage;   // 그 도움말 안의 페이지 순번

        private int _tab;
        private int _lastUpgradeTab;     // 강화 머리 탭으로 돌아올 때 열 분류(마지막으로 본 강화 분류)
        private int _selectedRow = -1;   // 지금 탭에서 고른 줄(-1 = 없음)
        private Image _buyImage;
        private bool _dirty = true;
        private int _seenVersion = -1;
        private int _seenAutoSerial;   // 진행도의 마지막 자동 구매 번호(6-476) — 바뀌면 결과를 메시지 줄에
        private Image _autoImage;
        private int _seenReward = -1;
        private int _confirmType = -1;   // 기종 구매 확인 중인 형식(두 번 눌러 산다)
        private float _confirmUntil;
        private float _aircraftPollAt;   // 기종 탭: 명단 · 탑승 상태가 바뀌니 가끔 다시 그린다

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

        void Update()
        {
            if (!Progress) { return; }
            if (_tab == TAB_AIRCRAFT && Time.time >= _aircraftPollAt)
            {
                _aircraftPollAt = Time.time + 0.5f;
                if (_confirmType >= 0 && Time.time > _confirmUntil) { _confirmType = -1; }
                if (Near()) { _dirty = true; }   // 멀리 있으면 기종 탭도 다시 그리지 않는다(돌아오면 버전 · 이 주기로 그린다)
            }
            if (!_dirty && !Near()) { return; }
            // 보상은 미션 관리자 쪽 상태로도 바뀌므로 지난 보상 액수도 같이 본다.
            if (!_dirty && Progress.GetVersion() == _seenVersion && Progress.GetLastReward() == _seenReward) { return; }
            _dirty = false;
            _seenVersion = Progress.GetVersion();
            _seenReward = Progress.GetLastReward();
            Refresh();
        }

        /// 번역 장치가 언어를 바꾸면 부른다. 안내 한 줄은 지난 언어라 처음 안내(고르고 구매)로 되돌린다.
        public void LocalizationChanged()
        {
            SetMessage(T("shop.hint", "SELECT AN UPGRADE, THEN PRESS BUY"));
            _dirty = true;
        }

        /// 번역 표의 문장(장치가 없거나 표에 없으면 english). {0} {1} {2}에 값을 끼운다 — 이어 붙이지 않는다(어순)
        private string T(string key, string english)
        {
            if (Loc == null) { return english; }
            string s = Loc.Get(key);
            return s == key ? english : s;
        }
        private string T1(string key, string english, string a) { return T(key, english).Replace("{0}", a); }
        private string T2(string key, string english, string a, string b) { return T(key, english).Replace("{0}", a).Replace("{1}", b); }
        private string T3(string key, string english, string a, string b, string c) { return T(key, english).Replace("{0}", a).Replace("{1}", b).Replace("{2}", c); }
        private string Red(string s) { return "<color=#FF5544>" + s + "</color>"; }
        private string Loading() { return Red(T("common.loadingsave", "LOADING SAVE DATA...")); }

        /// 탭 버튼(ACO_HangarButton, Action = 탭 선택)이 부른다.
        public void SelectTab(int cat)
        {
            _tab = Mathf.Clamp(cat, 0, TAB_AIRCRAFT);
            if (_tab != TAB_AIRCRAFT) { _lastUpgradeTab = _tab; }
            _selectedRow = -1;
            _confirmType = -1;
            SetMessage("");
            CloseHelp();
            _dirty = true;
        }

        // ───────────── 특성 도움말(2026-11-29) ─────────────

        /// 특성 줄 '?'(ACO_HangarButton): slot = 카드 × AIRCRAFT_TRAITS + 줄. 그 카드 프로필의 TraitHelp 번호 도움말을 1페이지부터 연다.
        public void OpenTraitHelp(int slot)
        {
            ACO_AirframeVariant v = Flow != null ? Flow.AnyAirframe() : null;
            if (v == null || slot < 0) { return; }
            int t = slot / AIRCRAFT_TRAITS;
            int k = slot % AIRCRAFT_TRAITS;
            if (t >= v.TypeCount()) { return; }
            ACO_AirframeProfile p = v.ProfileAt(t);
            if (p == null || p.TraitHelp == null || k >= p.TraitHelp.Length || p.TraitHelp[k] < 0) { return; }
            _helpTopic = p.TraitHelp[k];
            _helpPage = 0;
            ShowHelp();
        }

        /// 도움말 창 버튼: −1 이전, +1 다음, 0 닫기.
        public void HelpPage(int dir)
        {
            if (dir == 0) { CloseHelp(); return; }
            int n = HelpPageCount(_helpTopic);
            if (_helpTopic < 0 || n == 0) { CloseHelp(); return; }
            _helpPage = Mathf.Clamp(_helpPage + dir, 0, n - 1);
            ShowHelp();
        }

        private void CloseHelp()
        {
            _helpTopic = -1;
            if (HelpPopup && HelpPopup.activeSelf) { HelpPopup.SetActive(false); }
        }

        private int HelpPageCount(int topic)
        {
            int n = 0;
            int len = HelpPages != null && HelpPageTopic != null ? Mathf.Min(HelpPages.Length, HelpPageTopic.Length) : 0;
            for (int i = 0; i < len; i++) { if (HelpPages[i] && HelpPageTopic[i] == topic) { n++; } }
            return n;
        }

        private void ShowHelp()
        {
            int n = HelpPageCount(_helpTopic);
            if (!HelpPopup || n == 0) { CloseHelp(); return; }
            int len = Mathf.Min(HelpPages.Length, HelpPageTopic.Length);
            int seen = 0;
            for (int i = 0; i < len; i++)
            {
                if (!HelpPages[i]) { continue; }   // 빈 칸은 페이지 수에도 넣지 않는다(HelpPageCount)
                bool on = false;
                if (HelpPageTopic[i] == _helpTopic) { on = seen == _helpPage; seen++; }
                if (HelpPages[i].activeSelf != on) { HelpPages[i].SetActive(on); }
            }
            if (HelpPrevButton) { HelpPrevButton.SetActive(_helpPage > 0); }
            if (HelpNextButton) { HelpNextButton.SetActive(_helpPage < n - 1); }
            if (HelpPageText) { HelpPageText.text = (_helpPage + 1) + " / " + n; }
            if (!HelpPopup.activeSelf) { HelpPopup.SetActive(true); }
        }

        /// 머리 탭 버튼(ACO_HangarButton, Action = 머리 탭)이 부른다. 0 = 강화(마지막으로 본 분류), 1 = 기체 선택. 이미 그 탭이면 그대로.
        public void SelectHeader(int header)
        {
            bool aircraft = header == 1;
            if (aircraft == (_tab == TAB_AIRCRAFT)) { return; }
            SelectTab(aircraft ? TAB_AIRCRAFT : _lastUpgradeTab);
        }

        /// 줄 버튼(ACO_HangarButton, Action = 강화 줄)이 부른다. row = 지금 탭 안의 줄 번호. 구매 버튼이 있으면 고르기만 하고(클릭음),
        /// 없으면(예전 프리팹) 바로 산다. 효과음 종류(ACO_UiSound.KIND_*)를 돌려준다.
        public int ClickRow(int row)
        {
            if (!BuyButton) { return BuyRow(row); }
            if (!Progress || row < 0) { return ACO_UiSound.KIND_DENY; }
            int length = _tab == TAB_SUPPLY ? ACO_PlayerProgress.CONSUMABLE_COUNT : (_tab == TAB_SUPPORT ? ACO_PlayerProgress.CALL_COUNT : Progress.GetCategoryLength(_tab));
            if (row >= length) { return ACO_UiSound.KIND_DENY; }
            _selectedRow = row;
            SetMessage("");
            _dirty = true;
            return ACO_UiSound.KIND_CLICK;
        }

        /// 구매 버튼(ACO_HangarButton, Action = 상점 구매)이 부른다: 고른 줄을 산다. 고른 줄은 그대로 둔다(다음 단계를 이어 사려면 구매 버튼만 다시).
        public int BuySelected()
        {
            if (_selectedRow < 0) { SetMessage(T("shop.msg.select", "SELECT AN ITEM FIRST")); return ACO_UiSound.KIND_DENY; }
            int kind = BuyRow(_selectedRow);
            _dirty = true;
            return kind;
        }

        /// 고른 줄의 강화 번호 — 적용 단계를 고를 수 있는 강화(출력 · 기동성)일 때만, 아니면 -1.
        private int SelectedApplicableId()
        {
            if (!Progress || _selectedRow < 0 || _tab == TAB_SUPPLY || _tab == TAB_SUPPORT) { return -1; }
            if (_selectedRow >= Progress.GetCategoryLength(_tab)) { return -1; }
            int id = Progress.GetCategoryStart(_tab) + _selectedRow;
            return Progress.IsLevelSelectable(id) ? id : -1;
        }

        /// 적용 단계 버튼(ACO_HangarButton, Action = 적용 단계)이 부른다: dir −1 내림, +1 올림, 0 최대. 산 단계는 그대로(6-345).
        public int ChangeApplied(int dir)
        {
            int id = SelectedApplicableId();
            if (id < 0) { return ACO_UiSound.KIND_DENY; }
            if (!Progress.IsReady()) { SetMessage(Loading()); return ACO_UiSound.KIND_DENY; }
            if (Flow != null && Flow.IsLoadoutLocked()) { SetMessage(Red(T("shop.msg.lock.applied", "ALL READY - AIRCRAFT SETTINGS LOCKED"))); return ACO_UiSound.KIND_DENY; }
            int next = Progress.ChangeAppliedLevel(id, dir, dir == 0);
            if (next < 0) { SetMessage(T("shop.msg.appliedlimit", "CAN'T GO FURTHER")); return ACO_UiSound.KIND_DENY; }
            SetMessage(T2("shop.msg.applied", "{0} SET TO LV {1} - FROM NEXT BOARDING", Progress.GetUpgradeName(id), next.ToString()));
            _dirty = true;
            return ACO_UiSound.KIND_CLICK;
        }

        /// 실제 구매(고른 줄 또는 예전 방식의 줄 클릭). row = 지금 탭 안의 줄 번호.
        /// 효과음 종류(ACO_UiSound.KIND_*)를 돌려준다: 산 경우만 결정음, 아니면 거절음.
        public int BuyRow(int row)
        {
            if (_tab == TAB_SUPPLY) { return BuyConsumable(row); }
            if (_tab == TAB_SUPPORT) { return BuyCall(row); }
            if (!Progress || row < 0 || row >= Progress.GetCategoryLength(_tab)) { return ACO_UiSound.KIND_DENY; }
            int id = Progress.GetCategoryStart(_tab) + row;
            if (!Progress.IsReady()) { SetMessage(Loading()); return ACO_UiSound.KIND_DENY; }
            if (Flow != null && Flow.IsLoadoutLocked()) { SetMessage(Red(T("shop.msg.lock.upgrades", "ALL READY - UPGRADES LOCKED"))); return ACO_UiSound.KIND_DENY; }
            int cost = Progress.GetUpgradeCost(id);
            if (cost < 0) { SetMessage(T("shop.msg.maxlevel", "ALREADY AT MAX LEVEL")); return ACO_UiSound.KIND_DENY; }
            if (Progress.BuyUpgrade(id))
            {
                SetMessage(T2("shop.msg.upgraded", "{0} LV{1} - APPLIED ON NEXT SORTIE", Progress.GetUpgradeName(id), Progress.GetLevel(id).ToString()));
                return ACO_UiSound.KIND_CONFIRM;
            }
            SetMessage(Red(T1("shop.msg.nocredits", "NOT ENOUGH CREDITS ({0} CR)", cost.ToString("N0"))));
            return ACO_UiSound.KIND_DENY;
        }

        private int BuyCall(int c)
        {
            if (!Progress || c < 0 || c >= ACO_PlayerProgress.CALL_COUNT) { return ACO_UiSound.KIND_DENY; }
            if (Flow != null && Flow.IsLoadoutLocked()) { SetMessage(Red(T("shop.msg.lock.support", "ALL READY - SUPPORT LOCKED"))); return ACO_UiSound.KIND_DENY; }
            int r = Progress.BuyCall(c);
            string name = Progress.GetCallName(c);
            if (r == 1) { SetMessage(T2("shop.msg.callbought", "{0} x{1} - PICK IT UNDER SUPPORT (LEFT)", name, Progress.GetCallCount(c).ToString())); return ACO_UiSound.KIND_CONFIRM; }
            if (r == -1) { SetMessage(T2("shop.msg.callfull", "{0} FULL (MAX {1})", name, Progress.GetCallMax().ToString())); return ACO_UiSound.KIND_DENY; }
            if (r == -2) { SetMessage(Loading()); return ACO_UiSound.KIND_DENY; }
            SetMessage(Red(T1("shop.msg.nocredits", "NOT ENOUGH CREDITS ({0} CR)", Progress.GetCallPrice(c).ToString("N0"))));
            return ACO_UiSound.KIND_DENY;
        }

        private int BuyConsumable(int c)
        {
            if (!Progress || c < 0 || c >= ACO_PlayerProgress.CONSUMABLE_COUNT) { return ACO_UiSound.KIND_DENY; }
            if (Flow != null && Flow.IsLoadoutLocked()) { SetMessage(Red(T("shop.msg.lock.equipment", "ALL READY - EQUIPMENT LOCKED"))); return ACO_UiSound.KIND_DENY; }
            int r = Progress.BuyConsumable(c);
            string name = Progress.GetConsumableName(c);
            if (r == 1) { SetMessage(T1("shop.msg.equipbought", "{0} READY - USED UP WHEN YOUR NEXT MISSION ENDS", name)); return ACO_UiSound.KIND_CONFIRM; }
            if (r == -1) { SetMessage(T1("shop.msg.equiploaded", "{0} ALREADY LOADED", name)); return ACO_UiSound.KIND_DENY; }
            if (r == -2) { SetMessage(Loading()); return ACO_UiSound.KIND_DENY; }
            SetMessage(Red(T1("shop.msg.nocredits", "NOT ENOUGH CREDITS ({0} CR)", Progress.GetConsumablePrice(c).ToString("N0"))));
            return ACO_UiSound.KIND_DENY;
        }

        /// 자동 구매 버튼(ACO_HangarButton, Action = 자동 구매)이 부른다: 고른 장비의 자동 구매를 켜고 끈다(6-476).
        /// 켰는데 없으면 지금 한 번 산다(ALL READY 잠금 중에는 사지 않고 미션이 끝날 때). 효과음 종류를 돌려준다.
        public int ToggleAutoBuy()
        {
            if (NetworkCalling.InNetworkCall) { return ACO_UiSound.KIND_DENY; }   // 버튼 전용 — 크레딧을 쓰므로 네트워크 호출 무시
            if (!Progress || _tab != TAB_SUPPLY || _selectedRow < 0 || _selectedRow >= ACO_PlayerProgress.CONSUMABLE_COUNT) { return ACO_UiSound.KIND_DENY; }
            int c = _selectedRow;
            int r = Progress.ToggleConsumableAuto(c);
            if (r == -2) { SetMessage(Loading()); return ACO_UiSound.KIND_DENY; }
            _dirty = true;
            string name = Progress.GetConsumableName(c);
            if (r == 0) { SetMessage(T1("shop.msg.autooff", "{0} AUTO-BUY OFF", name)); return ACO_UiSound.KIND_CLICK; }
            if (Progress.HasConsumable(c)) { SetMessage(T1("shop.msg.autoon", "{0} AUTO-BUY ON - BOUGHT AGAIN WHEN A MISSION ENDS", name)); return ACO_UiSound.KIND_CLICK; }
            if (Flow != null && Flow.IsLoadoutLocked()) { SetMessage(T1("shop.msg.autoonlocked", "{0} AUTO-BUY ON - BOUGHT WHEN THIS MISSION ENDS", name)); return ACO_UiSound.KIND_CLICK; }
            if (Progress.BuyConsumable(c) == 1) { SetMessage(T1("shop.msg.autoonbought", "{0} AUTO-BUY ON - BOUGHT NOW AND AFTER EVERY MISSION", name)); return ACO_UiSound.KIND_CONFIRM; }
            SetMessage(Red(T2("shop.msg.autoonnocr", "{0} AUTO-BUY ON - NOT ENOUGH CREDITS ({1} CR), TRIES AGAIN WHEN A MISSION ENDS", name, Progress.GetConsumablePrice(c).ToString("N0"))));
            return ACO_UiSound.KIND_CLICK;
        }

        /// 진행도가 자동 구매를 했다(미션 종료 · 불러오기 직후): 산 것 / 못 산 것을 메시지 줄에.
        private void ShowAutoBuyResult()
        {
            string bought = AutoNames(Progress.GetAutoBought());
            string skipped = AutoNames(Progress.GetAutoSkipped());
            string s = "";
            if (bought != "") { s = T2("shop.msg.autobought", "AUTO-BUY: {0} (-{1} CR)", bought, Progress.GetAutoCost().ToString("N0")); }
            if (skipped != "") { s += (s != "" ? "   " : "") + Red(T1("shop.msg.autoskipped", "AUTO-BUY FAILED: {0} (NOT ENOUGH CREDITS)", skipped)); }
            if (s != "") { SetMessage(s); }
        }

        private string AutoNames(int mask)
        {
            string s = "";
            for (int c = 0; c < ACO_PlayerProgress.CONSUMABLE_COUNT; c++)
            {
                if ((mask & (1 << c)) == 0) { continue; }
                s += (s != "" ? ", " : "") + Progress.GetConsumableName(c);
            }
            return s;
        }

        /// 자동 구매 버튼: EQUIPMENT 탭에서 줄을 골랐을 때만, 켜짐 = 파랑.
        private void RefreshAutoBuyButton()
        {
            if (!AutoBuyButton) { return; }
            bool show = _tab == TAB_SUPPLY && _selectedRow >= 0 && _selectedRow < ACO_PlayerProgress.CONSUMABLE_COUNT;
            if (AutoBuyButton.activeSelf != show) { AutoBuyButton.SetActive(show); }
            if (!show) { return; }
            bool on = Progress.IsConsumableAuto(_selectedRow);
            string label = on ? T("shop.auto.on", "AUTO BUY ON") : T("shop.auto.off", "AUTO BUY OFF");
            if (AutoBuyText && AutoBuyText.text != label) { AutoBuyText.text = label; }
            if (_autoImage == null) { _autoImage = AutoBuyButton.GetComponent<Image>(); }
            if (_autoImage != null) { _autoImage.color = on ? AutoOnColor : AutoOffColor; }
        }

        /// 소모품 탭: 줄마다 이름 / 효과 / READY(사 둔 것) 또는 가격.
        private void RefreshSupply()
        {
            int credits = Progress.GetCredits();
            int rows = RowObjects != null ? RowObjects.Length : 0;
            for (int row = 0; row < rows; row++)
            {
                bool used = row < ACO_PlayerProgress.CONSUMABLE_COUNT;
                if (RowObjects[row] && RowObjects[row].activeSelf != used) { RowObjects[row].SetActive(used); }
                if (!used) { continue; }
                bool owned = Progress.HasConsumable(row);
                int price = Progress.GetConsumablePrice(row);
                if (RowTexts != null && row < RowTexts.Length && RowTexts[row])
                {
                    RowTexts[row].text = Progress.GetConsumableName(row) + "<pos=70%>" + (owned ? T("shop.row.equipped", "EQUIPPED") : price.ToString("N0") + " CR")
                        + (Progress.IsConsumableAuto(row) ? "   <color=#7FD8FF>" + T("shop.row.auto", "AUTO") + "</color>" : "");
                }
                if (RowIcons != null && row < RowIcons.Length && RowIcons[row] != null)
                {
                    Sprite icon = ConsumableIcons != null && row < ConsumableIcons.Length ? ConsumableIcons[row] : null;
                    if (RowIcons[row].sprite != icon) { RowIcons[row].sprite = icon; }
                    if (RowIcons[row].enabled != (icon != null)) { RowIcons[row].enabled = icon != null; }
                }
                if (RowImages != null && row < RowImages.Length && RowImages[row])
                {
                    RowImages[row].color = row == _selectedRow ? SelectedRowColor : (owned ? MaxedColor : (credits >= price ? NormalColor : TooExpensiveColor));
                }
            }
        }

        /// SUPPORT 탭: 호출권 줄만(나머지 줄은 숨긴다).
        private void RefreshSupport()
        {
            int credits = Progress.GetCredits();
            int rows = RowObjects != null ? RowObjects.Length : 0;
            for (int row = 0; row < rows; row++)
            {
                bool used = row < ACO_PlayerProgress.CALL_COUNT;
                if (RowObjects[row] && RowObjects[row].activeSelf != used) { RowObjects[row].SetActive(used); }
                if (used) { RefreshCallRow(row, row, credits); }
            }
        }

        /// 호출권 줄: 이름 / 효과 / ×장수 가격(최대면 MAX).
        private void RefreshCallRow(int row, int c, int credits)
        {
            int count = Progress.GetCallCount(c);
            bool full = count >= Progress.GetCallMax();
            int price = Progress.GetCallPrice(c);
            if (RowTexts != null && row < RowTexts.Length && RowTexts[row])
            {
                // 설명·수치는 상세 칸에(줄에는 이름 / ×장수 가격)
                RowTexts[row].text = Progress.GetCallName(c) + "<pos=70%><color=#FFD24D>x" + count + "</color>  " + (full ? T("shop.row.max", "MAX") : price.ToString("N0") + " CR");
            }
            if (RowIcons != null && row < RowIcons.Length && RowIcons[row] != null)
            {
                Sprite icon = CallIcons != null && c < CallIcons.Length ? CallIcons[c] : null;
                if (RowIcons[row].sprite != icon) { RowIcons[row].sprite = icon; }
                if (RowIcons[row].enabled != (icon != null)) { RowIcons[row].enabled = icon != null; }
            }
            if (RowImages != null && row < RowImages.Length && RowImages[row])
            {
                RowImages[row].color = row == _selectedRow ? SelectedRowColor : (full ? MaxedColor : (credits >= price ? NormalColor : TooExpensiveColor));
            }
        }

        /// 구매 버튼 글자·색: 고른 줄의 다음 단계와 가격(살 수 있으면 BuyColor, 아니면 회색 — 그래도 누르면 이유를 알려 준다).
        private void RefreshBuyButton()
        {
            if (!BuyButton) { return; }
            string label = T("shop.buy.select", "SELECT AN ITEM");
            bool can = false;
            int credits = Progress.GetCredits();
            if (_selectedRow >= 0 && _tab == TAB_SUPPORT)
            {
                int c = _selectedRow;
                string name = Progress.GetCallName(c);
                int price = Progress.GetCallPrice(c);
                if (Progress.GetCallCount(c) >= Progress.GetCallMax()) { label = T1("shop.buy.full", "{0} FULL", name); }
                else { label = T2("shop.buy.item", "BUY {0}   {1} CR", name, price.ToString("N0")); can = credits >= price; }
            }
            else if (_selectedRow >= 0 && _tab == TAB_SUPPLY)
            {
                string name = Progress.GetConsumableName(_selectedRow);
                int price = Progress.GetConsumablePrice(_selectedRow);
                if (Progress.HasConsumable(_selectedRow)) { label = T1("shop.buy.loaded", "{0} LOADED", name); }
                else { label = T2("shop.buy.item", "BUY {0}   {1} CR", name, price.ToString("N0")); can = credits >= price; }
            }
            else if (_selectedRow >= 0)
            {
                int id = Progress.GetCategoryStart(_tab) + _selectedRow;
                int cost = Progress.GetUpgradeCost(id);
                string name = Progress.GetUpgradeName(id);
                if (cost < 0) { label = T1("shop.buy.maxlevel", "{0} MAX LEVEL", name); }
                else { label = T3("shop.buy.upgrade", "BUY {0} LV{1}   {2} CR", name, (Progress.GetLevel(id) + 1).ToString(), cost.ToString("N0")); can = credits >= cost; }
            }
            if (BuyText && BuyText.text != label) { BuyText.text = label; }
            if (_buyImage == null) { _buyImage = BuyButton.GetComponent<Image>(); }
            if (_buyImage != null) { _buyImage.color = can ? BuyColor : BuyDisabledColor; }
        }

        // ───────────── 기종 탭(2026-11-28) ─────────────

        /// 명단 카드 기체 버튼(ACO_GameFlow)이 부른다: 기종 탭을 연다.
        public void OpenAircraftTab()
        {
            SelectTab(TAB_AIRCRAFT);
            SetMessage(T("shop.aircraft.hint", "PICK A TYPE FOR YOUR ROSTER SLOT"));
        }

        private void HideRows()
        {
            int rows = RowObjects != null ? RowObjects.Length : 0;
            for (int row = 0; row < rows; row++) { if (RowObjects[row] && RowObjects[row].activeSelf) { RowObjects[row].SetActive(false); } }
            if (AppliedControls && AppliedControls.activeSelf) { AppliedControls.SetActive(false); }
            if (AutoBuyButton && AutoBuyButton.activeSelf) { AutoBuyButton.SetActive(false); }
        }

        /// 기종 카드 버튼: 보유면 내 칸 기체를 그 기종으로, 미보유면 두 번 눌러 산다. 효과음 종류를 돌려준다.
        public int ClickAircraft(int t)
        {
            if (!Progress || !Flow) { return ACO_UiSound.KIND_DENY; }
            ACO_AirframeVariant v = Flow.AnyAirframe();
            if (v == null || t < 0 || t >= v.TypeCount() || !v.ProfileAvailable(t)) { return ACO_UiSound.KIND_DENY; }
            if (!Progress.IsReady()) { SetMessage(Loading()); return ACO_UiSound.KIND_DENY; }
            ACO_AirframeProfile p = v.ProfileAt(t);
            string name = p != null ? T(p.NameKey, p.NameFallback) : "";
            _dirty = true;
            if (!Flow.AircraftOwned(t))
            {
                int price = p != null ? p.Price : 0;
                int req = p != null ? p.PrestigeRequired : 0;
                if (!Progress.IsPrestigeUnlocked(req))   // 프레스티지 조건(2026-11-28 — F-35B ★1)
                {
                    _confirmType = -1;
                    SetMessage(Red(T2("shop.aircraft.needprestige", "AVAILABLE FROM PRESTIGE ★{0}: {1}", Progress.Roman(req), name)));
                    return ACO_UiSound.KIND_DENY;
                }
                if (Progress.GetCredits() < price)
                {
                    _confirmType = -1;
                    SetMessage(Red(T1("shop.msg.nocredits", "NOT ENOUGH CREDITS ({0} CR)", price.ToString("N0"))));
                    return ACO_UiSound.KIND_DENY;
                }
                if (_confirmType != t || Time.time > _confirmUntil)
                {
                    _confirmType = t;
                    _confirmUntil = Time.time + 3f;
                    SetMessage("<color=#FFD24D>" + T2("shop.aircraft.confirm", "PRESS AGAIN TO BUY {0} FOR {1} CR", name, price.ToString("N0")) + "</color>");
                    return ACO_UiSound.KIND_CLICK;
                }
                _confirmType = -1;
                int r = Progress.BuyAircraft(p.UnlockId, price);
                if (r == 1) { SetMessage(T1("shop.aircraft.bought", "{0} PURCHASED - PICK IT FOR YOUR SLOT", name)); return ACO_UiSound.KIND_CONFIRM; }
                if (r == -2) { SetMessage(Loading()); return ACO_UiSound.KIND_DENY; }
                if (r == 0) { SetMessage(Red(T1("shop.msg.nocredits", "NOT ENOUGH CREDITS ({0} CR)", price.ToString("N0")))); return ACO_UiSound.KIND_DENY; }
                return ACO_UiSound.KIND_DENY;
            }
            _confirmType = -1;
            int k = Flow.PickAircraftType(t);
            if (k == 2) { SetMessage(T1("shop.aircraft.prefset", "PREFERRED AIRCRAFT: {0} - YOUR SLOT SWITCHES TO IT WHEN YOU JOIN", name)); return ACO_UiSound.KIND_CONFIRM; }
            if (k == 1) { SetMessage(T1("shop.aircraft.picked", "AIRCRAFT CHANGED TO {0}", name)); return ACO_UiSound.KIND_CONFIRM; }
            if (k == 0) { SetMessage(T1("shop.aircraft.already", "ALREADY FLYING {0}", name)); return ACO_UiSound.KIND_CLICK; }
            SetMessage(Red(BlockText(-k)));
            return ACO_UiSound.KIND_DENY;
        }

        /// 바꿀 수 없는 이유(ACO_GameFlow.AircraftChangeBlock · PickAircraftType 음수).
        private string BlockText(int block)
        {
            if (block == 1) { return T("shop.aircraft.noslot", "JOIN THE ROSTER TO PICK AN AIRCRAFT"); }
            if (block == 2) { return T("shop.aircraft.locked", "ALL READY - AIRCRAFT TYPE LOCKED"); }
            if (block == 3) { return T("shop.aircraft.inuse", "YOUR AIRCRAFT IS IN USE OR RESPAWNING"); }
            if (block == 5) { return T("shop.aircraft.fail", "COULDN'T CHANGE THE AIRCRAFT - TRY AGAIN"); }
            return T("shop.aircraft.unavailable", "THIS TYPE CAN'T BE PICKED");
        }

        /// 그래프 값(항목 i): 속도 = √(최대 추력 ÷ 공기 저항), 가속 = 최대 추력, 내구 = 체력. 기동성(2)은 StatCells가 피치 · 롤 비율의 평균으로.
        private float StatRaw(ACO_AirframeProfile p, int i)
        {
            float thrust = p.ThrottleStrength * Mathf.Max(p.AfterburnerThrustMulti, 1f);
            if (i == 0) { return Mathf.Sqrt(thrust / Mathf.Max(p.AirFriction, 1e-6f)); }
            if (i == 1) { return thrust; }
            return p.FullHealth;
        }

        /// 칸 수(1~10): E(0번)를 7칸으로, 차이 1%마다 0.15칸(±6.7%마다 한 칸) — 차이가 작아도 눈에 보이게.
        private int StatCells(ACO_AirframeVariant v, int t, int i)
        {
            ACO_AirframeProfile p = v.ProfileAt(t);
            ACO_AirframeProfile e = v.ProfileAt(0);
            if (p == null || e == null) { return 0; }
            float ratio;
            if (i == 2)   // 기동성 = (피치 세기 비율 + 롤 세기 비율) ÷ 2
            {
                float rp = e.PitchStrength > 0f ? p.PitchStrength / e.PitchStrength : 1f;
                float rr = e.RollStrength > 0f ? p.RollStrength / e.RollStrength : 1f;
                ratio = (rp + rr) * 0.5f;
            }
            else
            {
                float baseV = StatRaw(e, i);
                ratio = baseV > 0f ? StatRaw(p, i) / baseV : 1f;
            }
            return Mathf.Clamp(Mathf.RoundToInt(7f + (ratio - 1f) * 15f), 1, 10);
        }

        private void RefreshAircraft()
        {
            if (TabInfoText) { TabInfoText.text = T("shop.tabinfo.aircraft", "PICK THE AIRCRAFT FOR YOUR ROSTER SLOT. UPGRADES APPLY TO EVERY TYPE"); }
            ACO_AirframeVariant v = Flow != null ? Flow.AnyAirframe() : null;
            int cards = AircraftCards != null ? AircraftCards.Length : 0;
            int mine = Flow != null ? Flow.MyAircraftType() : -1;
            int block = Flow != null ? Flow.AircraftChangeBlock() : 1;
            int pref = Flow != null ? Flow.PreferredAircraft() : -1;   // 명단 칸이 없을 때 고른 기종(2026-11-28)
            int credits = Progress.GetCredits();
            bool ready = Progress.IsReady();
            for (int t = 0; t < cards; t++)
            {
                bool show = v != null && t < v.TypeCount() && v.ProfileAvailable(t);
                if (AircraftCards[t] && AircraftCards[t].activeSelf != show) { AircraftCards[t].SetActive(show); }
                if (!show) { continue; }
                ACO_AirframeProfile p = v.ProfileAt(t);
                if (p == null) { continue; }   // 프로필이 없는 예전 기체(설치 도구 전) — 멈추지 않게
                bool owned = ready && Flow.AircraftOwned(t);
                bool current = t == mine;
                bool preferred = block == 1 && t == pref;   // 명단 칸이 없을 때: 선호 기종 카드를 지금 기종처럼 표시
                if (AircraftNames != null && t < AircraftNames.Length && AircraftNames[t]) { AircraftNames[t].text = T(p.NameKey, p.NameFallback); }
                if (AircraftInfos != null && t < AircraftInfos.Length && AircraftInfos[t])
                {
                    AircraftInfos[t].text = T(p.SeatKey, p.SeatFallback);   // 특징은 아래 특성란으로(2026-11-28)
                }
                for (int k = 0; k < AIRCRAFT_TRAITS; k++)
                {
                    int ti = t * AIRCRAFT_TRAITS + k;
                    if (AircraftTraitTexts == null || ti >= AircraftTraitTexts.Length || !AircraftTraitTexts[ti]) { continue; }
                    TextMeshProUGUI tt = AircraftTraitTexts[ti];
                    bool has = p.TraitKeys != null && k < p.TraitKeys.Length;
                    string line = "";
                    if (has)
                    {
                        string fb = p.TraitFallbacks != null && k < p.TraitFallbacks.Length ? p.TraitFallbacks[k] : p.TraitKeys[k];
                        line = "· " + T(p.TraitKeys[k], fb);
                        int kind = p.TraitKinds != null && k < p.TraitKinds.Length ? p.TraitKinds[k] : 0;
                        Color want = kind == 1 ? TraitPlusColor : (kind == 2 ? TraitMinusColor : TraitFeatureColor);
                        if (tt.color != want) { tt.color = want; }
                    }
                    if (tt.text != line) { tt.text = line; }
                    // '?' 도움말(2026-11-29): 도움말 번호가 있는 줄만
                    if (AircraftTraitHelpButtons != null && ti < AircraftTraitHelpButtons.Length && AircraftTraitHelpButtons[ti])
                    {
                        bool help = has && p.TraitHelp != null && k < p.TraitHelp.Length && p.TraitHelp[k] >= 0;
                        if (AircraftTraitHelpButtons[ti].activeSelf != help) { AircraftTraitHelpButtons[ti].SetActive(help); }
                    }
                }
                if (AircraftSilhouettes != null && t < AircraftSilhouettes.Length && AircraftSilhouettes[t])
                {
                    Image si = AircraftSilhouettes[t];
                    if (si.sprite != p.Silhouette) { si.sprite = p.Silhouette; }
                    if (si.enabled != (p.Silhouette != null)) { si.enabled = p.Silhouette != null; }
                    si.color = owned ? SilhouetteColor : SilhouetteLockedColor;
                }
                for (int i = 0; i < AIRCRAFT_STATS; i++)
                {
                    int n = StatCells(v, t, i);
                    int baseIdx = (t * AIRCRAFT_STATS + i) * AIRCRAFT_CELLS;
                    for (int c = 0; c < AIRCRAFT_CELLS; c++)
                    {
                        int idx = baseIdx + c;
                        if (AircraftStatCells == null || idx >= AircraftStatCells.Length || !AircraftStatCells[idx]) { continue; }
                        Color want = c < n ? StatOnColor : StatOffColor;
                        if (AircraftStatCells[idx].color != want) { AircraftStatCells[idx].color = want; }
                    }
                }
                if (AircraftCardFrames != null && t < AircraftCardFrames.Length && AircraftCardFrames[t]) { AircraftCardFrames[t].color = current || preferred ? AircraftCurrentColor : AircraftFrameColor; }
                string label;
                bool can;
                if (!ready) { label = T("common.loading", "LOADING..."); can = false; }
                else if (!owned)
                {
                    int price = p.Price;
                    if (!Progress.IsPrestigeUnlocked(p.PrestigeRequired)) { label = T1("load.prestige.req", "PRESTIGE ★{0}", Progress.Roman(p.PrestigeRequired)) + "\n<size=80%>" + price.ToString("N0") + " CR</size>"; can = false; }   // 둘째 줄에 가격(2026-11-28)
                    else if (_confirmType == t && Time.time <= _confirmUntil) { label = T("shop.aircraft.pressagain", "PRESS AGAIN TO BUY"); can = true; }
                    else if (credits >= price) { label = T1("shop.aircraft.buy", "BUY  {0} CR", price.ToString("N0")); can = true; }
                    else { label = T1("shop.aircraft.short", "NEED {0} MORE CR", (price - credits).ToString("N0")); can = false; }
                }
                else if (current) { label = T("shop.aircraft.current", "CURRENT"); can = false; }
                else if (preferred) { label = T("shop.aircraft.preferred", "PREFERRED"); can = false; }
                else if (block == 1) { label = T("shop.aircraft.select", "SELECT"); can = true; }   // 명단 칸이 없어도 고른다(선호 기종으로 저장)
                else if (block != 0) { label = BlockText(block); can = false; }
                else { label = T("shop.aircraft.select", "SELECT"); can = true; }
                if (AircraftButtonTexts != null && t < AircraftButtonTexts.Length && AircraftButtonTexts[t] && AircraftButtonTexts[t].text != label) { AircraftButtonTexts[t].text = label; }
                if (AircraftButtonImages != null && t < AircraftButtonImages.Length && AircraftButtonImages[t])
                {
                    AircraftButtonImages[t].color = current || preferred ? MaxedColor : (can ? (owned ? TabSelectedColor : BuyColor) : BuyDisabledColor);   // 고를 수 있으면 초록, 살 수 있으면 금색
                }
            }
        }

        private void SetMessage(string s)
        {
            if (MessageText) { MessageText.text = s; }
        }

        private void Refresh()
        {
            int autoSerial = Progress.GetAutoBuySerial();
            if (autoSerial != _seenAutoSerial) { _seenAutoSerial = autoSerial; ShowAutoBuyResult(); }
            if (ConsumablePreviewVisuals != null)
            {
                for (int c = 0; c < ConsumablePreviewVisuals.Length; c++)
                {
                    GameObject g = ConsumablePreviewVisuals[c];
                    if (!g) { continue; }
                    // 산 장비 + EQUIPMENT 탭에서 고른 장비(사기 전 미리보기)
                    bool on = Progress.HasConsumable(c) || (_tab == TAB_SUPPLY && _selectedRow == c);
                    if (g.activeSelf != on) { g.SetActive(on); }
                }
            }
            if (CreditsText)
            {
                string s = Progress.IsReady() ? Progress.GetCredits().ToString("N0") + "<size=50%> CR</size>" : "<size=50%>" + T("common.loading", "LOADING...") + "</size>";
                if (LastRewardText)
                {
                    string last = Progress.GetLastRewardSummary();
                    LastRewardText.text = last != "" ? T1("shop.lastmission", "LAST MISSION: {0}", last) : "";
                }
                CreditsText.text = s;
            }

            if (TabImages != null)
            {
                for (int c = 0; c < TabImages.Length; c++)
                {
                    if (TabImages[c]) { TabImages[c].color = c == _tab ? TabSelectedColor : TabColor; }
                }
            }

            if (TabInfoText) { TabInfoText.text = _tab < _tabInfo.Length ? T(_tabInfoKeys[_tab], _tabInfo[_tab]) : ""; }

            bool aircraft = _tab == TAB_AIRCRAFT;
            if (HeaderTabImages != null)
            {
                for (int h = 0; h < HeaderTabImages.Length; h++)
                {
                    bool on = (h == 1) == aircraft;
                    if (HeaderTabImages[h]) { HeaderTabImages[h].color = on ? HeaderTabSelectedColor : HeaderTabColor; }
                    if (HeaderTabTexts != null && h < HeaderTabTexts.Length && HeaderTabTexts[h]) { HeaderTabTexts[h].color = on ? HeaderTextSelectedColor : HeaderTextColor; }
                }
            }
            if (aircraft && AircraftInfoText && TAB_AIRCRAFT < _tabInfo.Length) { AircraftInfoText.text = T(_tabInfoKeys[TAB_AIRCRAFT], _tabInfo[TAB_AIRCRAFT]); }
            if (AircraftPanel && AircraftPanel.activeSelf != aircraft) { AircraftPanel.SetActive(aircraft); }
            if (UpgradeOnlyObjects != null)
            {
                for (int i = 0; i < UpgradeOnlyObjects.Length; i++) { if (UpgradeOnlyObjects[i] && UpgradeOnlyObjects[i].activeSelf == aircraft) { UpgradeOnlyObjects[i].SetActive(!aircraft); } }
            }
            if (aircraft) { HideRows(); RefreshAircraft(); return; }
            if (_tab == TAB_SUPPLY) { RefreshSupply(); RefreshBuyButton(); RefreshDetail(); return; }
            if (_tab == TAB_SUPPORT) { RefreshSupport(); RefreshBuyButton(); RefreshDetail(); return; }
            int start = Progress.GetCategoryStart(_tab);
            int length = Progress.GetCategoryLength(_tab);
            int max = Progress.GetMaxLevel();
            int credits = Progress.GetCredits();
            int rows = RowObjects != null ? RowObjects.Length : 0;
            for (int row = 0; row < rows; row++)
            {
                bool used = row < length;
                if (RowObjects[row] && RowObjects[row].activeSelf != used) { RowObjects[row].SetActive(used); }
                if (!used) { continue; }

                int id = start + row;
                int lv = Progress.GetLevel(id);
                int cost = Progress.GetUpgradeCost(id);
                if (RowTexts != null && row < RowTexts.Length && RowTexts[row])
                {
                    // 기본 TMP 폰트(LiberationSans)에 있는 글자만 쓴다.
                    // 10단계라 칸이 길다 — 작게, 고정 폭으로(다음 칸을 밀지 않게)
                    string pips = "<size=78%><mspace=0.5em>[";
                    for (int k = 0; k < max; k++) { pips += k < lv ? "#" : "-"; }
                    pips += "]</mspace></size>";
                    int applied = Progress.GetAppliedLevel(id);
                    string effect = applied < lv ? "<color=#FFD24D>" + Progress.GetUpgradeEffectAt(id, applied) + "</color>" : Progress.GetUpgradeEffectText(id);   // 적용 단계를 낮췄으면 적용 값(6-345)
                    RowTexts[row].text = Progress.GetUpgradeName(id) + "<pos=36%>" + pips + "<pos=58%>" + effect
                        + "<pos=70%>" + (cost < 0 ? T("shop.row.max", "MAX") : cost.ToString("N0") + " CR");
                }
                if (RowIcons != null && row < RowIcons.Length && RowIcons[row] != null)
                {
                    Sprite icon = UpgradeIcons != null && id < UpgradeIcons.Length ? UpgradeIcons[id] : null;
                    if (RowIcons[row].sprite != icon) { RowIcons[row].sprite = icon; }
                    if (RowIcons[row].enabled != (icon != null)) { RowIcons[row].enabled = icon != null; }
                }
                if (RowImages != null && row < RowImages.Length && RowImages[row])
                {
                    RowImages[row].color = row == _selectedRow ? SelectedRowColor : (cost < 0 ? MaxedColor : (credits >= cost ? NormalColor : TooExpensiveColor));
                }
            }
            RefreshBuyButton();
            RefreshDetail();
        }

        /// 적용 단계 버튼은 출력 · 기동성을 골랐고 한 단계 이상 샀을 때만 보인다.
        private void RefreshAppliedControls()
        {
            RefreshAutoBuyButton();
            if (!AppliedControls) { return; }
            int id = SelectedApplicableId();
            bool show = id >= 0 && Progress.GetLevel(id) > 0;
            if (AppliedControls.activeSelf != show) { AppliedControls.SetActive(show); }
        }

        /// 상세 칸: 고른 줄의 이름(+단계) / 설명 / 수치. 고른 게 없으면 안내 한 줄. 문장은 틀(Detail*)에 값을 끼운다.
        private void RefreshDetail()
        {
            RefreshAppliedControls();
            if (!DetailText) { return; }
            if (_selectedRow < 0) { SetDetail("<color=#8FA89A>" + T("shop.detail.empty", "SELECT AN ITEM TO SEE DETAILS") + "</color>"); return; }
            int credits = Progress.GetCredits();
            string title;
            string desc;
            string stats;
            string statColor = "#7FE39A";
            int need = 0;
            if (_tab == TAB_SUPPORT)
            {
                // 호출권: 수치 대신 주의사항(쓰는 법 — 노랑)
                int c = _selectedRow;
                title = Progress.GetCallName(c);
                string cid = Progress.GetCallSaveId(c);
                desc = T("prog.calldesc." + cid, Pick(CallDescriptions, c));
                stats = T("prog.callnote." + cid, Pick(CallCautions, c));
                statColor = "#FFD24D";
                if (Progress.GetCallCount(c) < Progress.GetCallMax()) { need = Progress.GetCallPrice(c) - credits; }
            }
            else if (_tab == TAB_SUPPLY)
            {
                int c = _selectedRow;
                title = Progress.GetConsumableName(c);
                desc = T("prog.eqdesc." + Progress.GetConsumableSaveId(c), Pick(ConsumableDescriptions, c));
                bool owned = Progress.HasConsumable(c);
                stats = Progress.GetConsumableEffect(c) + (owned ? "  |  " + T("shop.detail.equipped", "EQUIPPED FOR THE NEXT MISSION") : "")
                    + (Progress.IsConsumableAuto(c) ? "  |  <color=#7FD8FF>" + T("shop.detail.auto", "AUTO-BUY ON") + "</color>" : "");
                if (!owned) { need = Progress.GetConsumablePrice(c) - credits; }
            }
            else
            {
                int id = Progress.GetCategoryStart(_tab) + _selectedRow;
                int lv = Progress.GetLevel(id);
                int max = Progress.GetMaxLevel();
                int cost = Progress.GetUpgradeCost(id);
                title = Progress.GetUpgradeName(id) + "   <color=#FFD24D>" + T2("shop.detail.level", "LV {0}/{1}", lv.ToString(), max.ToString()) + "</color>";
                desc = T("prog.updesc." + Progress.GetUpgradeSaveId(id), Pick(UpgradeDescriptions, id));
                string now = Progress.GetUpgradeEffectAt(id, lv);
                stats = cost < 0 ? T1("shop.detail.maxed", "MAX LEVEL   {0}", now) : T2("shop.detail.nownext", "NOW {0}   >   NEXT {1}", now, Progress.GetUpgradeEffectAt(id, lv + 1));
                if (id == ACO_PlayerProgress.UP_MOBILITY && MobilityPreview != null) { stats += "\n" + MobilityLimits(lv, cost < 0); }
                if (Progress.IsLevelSelectable(id) && lv > 0)
                {
                    // 적용 단계(6-345): 최대면 '구매 따라감', 낮췄으면 노랑으로 단계 · 효과
                    int applied = Progress.GetAppliedLevel(id);
                    stats += "\n" + (Progress.GetLevelSetting(id) < 0
                        ? T1("shop.detail.appliedmax", "APPLIED: MAX (FOLLOWS PURCHASES)  {0}", now)
                        : "<color=#FFD24D>" + T3("shop.detail.applied", "APPLIED: LV {0}/{1}  {2}", applied.ToString(), lv.ToString(), Progress.GetUpgradeEffectAt(id, applied))
                          + (id == ACO_PlayerProgress.UP_MOBILITY && MobilityPreview != null ? "  ·  " + AoaText(MobilityPreview.GetAoALimitAt(applied)) + " · " + GText(MobilityPreview.GetGLimitAt(applied)) : "") + "</color>");
                }
                if (cost >= 0) { need = cost - credits; }
            }
            string s = "<b>" + title + "</b>\n<size=85%>" + desc + "</size>\n<color=" + statColor + ">" + stats + "</color>";
            if (need > 0) { s += "\n<color=#FF5544><size=85%>" + T1("shop.detail.need", "NEED {0} MORE CR", need.ToString("N0")) + "</size></color>"; }
            SetDetail(s);
        }

        /// 기동성 상세 칸 두 줄(6-179): 받음각 한계 · 최대 하중 — 지금 > 다음(최대 단계면 지금 값만). 받음각 한계가 크게 뛰는 단계(하이알파)는 다음 값을 노랑으로.
        private string MobilityLimits(int lv, bool maxed)
        {
            float aNow = MobilityPreview.GetAoALimitAt(lv);
            float gNow = MobilityPreview.GetGLimitAt(lv);
            if (maxed)
            {
                return T1("shop.detail.aoa1", "AOA LIMIT {0}", AoaText(aNow)) + "\n" + T1("shop.detail.glimit1", "MAX LOAD {0}", GText(gNow));
            }
            float aNext = MobilityPreview.GetAoALimitAt(lv + 1);
            float gNext = MobilityPreview.GetGLimitAt(lv + 1);
            string next = AoaText(aNext);
            bool jump = (aNext <= 0f && aNow > 0f) || (aNow > 0f && aNext - aNow > 5f);
            if (jump) { next = "<color=#FFD24D>" + next + "</color>"; }
            return T2("shop.detail.aoa", "AOA LIMIT {0}   >   {1}", AoaText(aNow), next) + "\n" + T2("shop.detail.glimit", "MAX LOAD {0}   >   {1}", GText(gNow), GText(gNext));
        }

        private string AoaText(float deg)
        {
            return deg <= 0f ? T("shop.detail.aoaoff", "NO LIMIT (PSM)") : deg.ToString("0.#") + "°";
        }

        private string GText(float g) { return Mathf.RoundToInt(g).ToString() + "G"; }

        private void SetDetail(string s)
        {
            if (DetailText.text != s) { DetailText.text = s; }
        }

        private string Pick(string[] a, int i) { return a != null && i >= 0 && i < a.Length ? a[i] : ""; }
    }
}
