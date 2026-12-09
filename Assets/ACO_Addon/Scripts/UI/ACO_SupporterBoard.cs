using TMPro;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.Economy;
using VRC.SDKBase;
using VRC.SDK3.UdonNetworkCalling;
using VRC.Udon.Common.Interfaces;

namespace ACO
{
    /// 후원 자판기(6-451, 로컬 전용 — 동기화 코드 없음): 복도 자판기(ACO SUPPLY)의 큰 화면 · 표시창 · 빨간 버튼 캔버스.
    ///  - 상품(Udon Product, Owner Names in Udon 켬)의 구매자 이름 전체를 VRChat에서 받아(Store.ListProductOwners) 큰 화면에 스크롤 목록으로, 표시창에 사람 수.
    ///  - 빨간 버튼 = VRChat 스토어 리스팅 열기(Store.OpenListing). 네트워크 호출이면 무시(모두의 구매창이 열리지 않게).
    ///  - 스토어 이벤트(구매 확인 · 만료 · 구매 정보 불러옴 · 구매자 목록)는 이 스크립트가 받아 이름표(ACO_PilotTag) · 조종사 기록판(ACO_PilotRecord)에 "다시 그려라"만 알린다.
    ///    그래서 다른 스크립트와 같은 오브젝트에 두지 않는다. 후원 칭호(supporter)의 판정도 여기(IsSupporter).
    ///  - 상품이나 리스팅 ID가 없으면 "준비 중"(버튼 숨김, 칭호 줄도 기록판에서 숨긴다).
    ///  - 목록 갱신: 시작 몇 초 뒤, 누가 방금 구매했을 때, 그 밖에는 RefreshInterval마다. 응답이 없으면 TimeoutSeconds 뒤 "불러오지 못함".
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_SupporterBoard : UdonSharpBehaviour
    {
        [Header("상품 (VRChat SDK → UdonProducts Manager로 가져온 상품, 리스팅 ID)")]
        public UdonProduct Product;
        public string ListingId = "";
        [Tooltip("목록에서만 뺄 이름(본인이 요청한 경우 — 칭호는 그대로)")]
        public string[] HiddenNames = new string[0];

        [Header("참조 (Bake가 넣는다)")]
        public ACO_Localization Loc;
        public ACO_PlayerProgress Progress;
        public ACO_PilotRecord Record;
        public ACO_PilotTag Tags;
        [Tooltip("빌드 시 ACO_SceneBaker가 씬의 버튼 효과음을 넣는다")]
        public ACO_UiSound Sound;

        [Header("표시 (프리팹 빌더가 채운다)")]
        public TextMeshProUGUI StatusText;
        public TextMeshProUGUI NamesText;
        public TextMeshProUGUI CountText;
        public ScrollRect Scroll;
        public RectTransform Viewport;
        public RectTransform Content;
        [Tooltip("빨간 버튼 위 캔버스 단추(준비 중이면 끈다)")]
        public GameObject BuyButton;

        [Header("탭 (6-452 — 큰 화면 [음료] · [후원자], 프리팹 빌더가 채운다)")]
        public ACO_VendingDrinks Drinks;
        public GameObject DrinksPage;
        public GameObject SupportersPage;
        public GameObject DrinksTitle;
        public GameObject SupportersTitle;
        public Image TabDrinks;
        public Image TabSupporters;

        [Header("시간")]
        public float FirstRequestDelay = 4f;
        public float RefreshInterval = 600f;
        public float TimeoutSeconds = 10f;
        public float ThanksSeconds = 30f;

        private const int STATE_WAIT = 0;     // 아직 받기 전
        private const int STATE_OK = 1;
        private const int STATE_FAILED = 2;
        private int _state;
        private string[] _owners = new string[0];
        private int _requestToken;
        private int _thanksToken;
        private string _thanksName = "";
        private bool _thanks;
        private bool _started;
        private int _tab;               // 0 음료(처음), 1 후원자

        void Start()
        {
            _started = true;
            ApplyTab();
            Redraw();
            if (IsReady()) { SendCustomEventDelayedSeconds(nameof(_Tick), FirstRequestDelay); }
        }

        /// 상품과 리스팅이 정해져 있다(웹사이트 쪽 상품을 가져와 연결했다).
        public bool IsReady() { return Product != null && !string.IsNullOrEmpty(ListingId); }

        /// 그 사람이 후원 상품을 가지고 있다(각자 화면에서 VRChat에 묻는다 — 동기화 없음). 구매 정보를 아직 못 받았으면 false.
        public bool IsSupporter(VRCPlayerApi p)
        {
            if (Product == null || !Utilities.IsValid(p)) { return false; }
            return Store.DoesPlayerOwnProduct(p, Product);
        }

        // ───────────── 목록 받기 ─────────────

        /// 주기 갱신(시작 몇 초 뒤부터 RefreshInterval마다).
        public void _Tick()
        {
            _RequestOwners();
            SendCustomEventDelayedSeconds(nameof(_Tick), RefreshInterval);
        }

        public void _RequestOwners()
        {
            if (!IsReady()) { return; }
            _requestToken++;
            _pendingChecks++;
            Store.ListProductOwners((IUdonEventReceiver)this, Product);
            SendCustomEventDelayedSeconds(nameof(_CheckTimeout), TimeoutSeconds);
        }

        private int _pendingChecks;
        private int _answeredToken;
        public void _CheckTimeout()
        {
            _pendingChecks--;
            if (_pendingChecks > 0) { return; }   // 그 뒤에 또 요청했다 — 마지막 요청의 확인이 맡는다
            _pendingChecks = 0;
            if (_answeredToken >= _requestToken) { return; }
            // 응답이 없었다: 처음이면 "불러오지 못함"(전에 받은 목록이 있으면 그대로 둔다), 1분 뒤 다시 묻는다
            if (_state != STATE_OK) { _state = STATE_FAILED; Redraw(); }
            SendCustomEventDelayedSeconds(nameof(_RequestOwners), 60f);
        }

        public override void OnListProductOwners(IProduct product, string[] owners)
        {
            if (!SameProduct(product)) { return; }
            _answeredToken = _requestToken;
            _owners = owners != null ? owners : new string[0];
            _state = STATE_OK;
            Redraw();
        }

        // ───────────── 구매 이벤트 ─────────────

        // 지원 중단 예정인 OnPurchaseConfirmed 대신 대체 이벤트를 쓴다(둘 다 매 구매마다 오므로 하나만).
        // quantity는 즉시 사용 리스팅에서만 1보다 크다 — 후원 상품은 영구라 쓰지 않는다.
        public override void OnPurchaseConfirmedMultiple(IProduct product, VRCPlayerApi player, bool purchasedNow, int quantity)
        {
            if (!SameProduct(product)) { return; }
            Notify(player);
            if (!purchasedNow) { return; }
            // 방금 산 사람: 모두의 화면에 30초 감사 문구, 몇 초 뒤 목록을 다시 받는다
            _thanksName = Utilities.IsValid(player) ? Clean(player.displayName) : "";
            _thanks = true;
            _thanksToken++;
            _tab = 1;                   // 감사 문구는 후원자 탭에 — 그쪽으로 넘긴다
            ApplyTab();
            SendCustomEventDelayedSeconds(nameof(_EndThanks), ThanksSeconds);
            SendCustomEventDelayedSeconds(nameof(_RequestOwners), 3f);
            Redraw();
        }

        public override void OnPurchaseExpired(IProduct product, VRCPlayerApi player)
        {
            if (!SameProduct(product)) { return; }
            // 상품이 사라졌다(환불 등): 내 것이면 장착한 후원 칭호를 푼다. 장착 해제는 이 이벤트 때만(불러오는 중 잘못 풀리지 않게)
            if (Utilities.IsValid(player) && player.isLocal && Progress != null && Progress.GetTitleId() == ACO_PilotRecord.SUPPORTER_TITLE)
            {
                Progress.SetTitle("");
                Debug.Log("[ACO] 후원 상품이 만료되어 후원 칭호 장착을 풀었습니다.");
            }
            Notify(player);
            SendCustomEventDelayedSeconds(nameof(_RequestOwners), 3f);
        }

        public override void OnPurchasesLoaded(IProduct[] products, VRCPlayerApi player) { Notify(player); }

        public void _EndThanks()
        {
            _thanksToken--;
            if (_thanksToken > 0) { return; }
            _thanksToken = 0;
            _thanks = false;
            Redraw();
        }

        /// 그 사람의 이름표를 다시 쓰고, 나라면 기록판(칭호 해금)도 다시 그린다.
        private void Notify(VRCPlayerApi player)
        {
            if (Tags != null && Utilities.IsValid(player)) { Tags.RefreshPlayer(player); }
            if (Record != null && (!Utilities.IsValid(player) || player.isLocal)) { Record.ForceRefresh(); }
            if (Drinks != null && (!Utilities.IsValid(player) || player.isLocal)) { Drinks._Redraw(); }   // 후원자면 음료 무료
        }

        private bool SameProduct(IProduct product)
        {
            return Product != null && product != null && product.ID == Product.ID;
        }

        // ───────────── 버튼 (ACO_SupporterButton) ─────────────

        /// 버튼 번호: 0 빨간 버튼(스토어), -1 ▲, -2 ▼, -3 [음료] 탭, -4 [후원자] 탭, 10 + 상품 = 음료 구매. 반환 = ACO_UiSound 종류(-1 소리 없음).
        public int Press(int index)
        {
            if (NetworkCalling.InNetworkCall) { return -1; }
            if (index == 0) { return Buy() ? ACO_UiSound.KIND_CONFIRM : ACO_UiSound.KIND_DENY; }
            if (index == -1 || index == -2) { return ScrollStep(index == -1 ? -1 : 1) ? ACO_UiSound.KIND_CLICK : ACO_UiSound.KIND_DENY; }
            if (index == -3 || index == -4)
            {
                _tab = index == -3 ? 0 : 1;
                ApplyTab();
                return ACO_UiSound.KIND_CLICK;
            }
            if (index >= 10 && Drinks != null) { return Drinks.Buy(index - 10); }
            return -1;
        }

        private void ApplyTab()
        {
            bool drinks = _tab == 0 && Drinks != null;
            if (DrinksPage && DrinksPage.activeSelf != drinks) { DrinksPage.SetActive(drinks); }
            if (SupportersPage && SupportersPage.activeSelf == drinks) { SupportersPage.SetActive(!drinks); }
            if (DrinksTitle && DrinksTitle.activeSelf != drinks) { DrinksTitle.SetActive(drinks); }
            if (SupportersTitle && SupportersTitle.activeSelf == drinks) { SupportersTitle.SetActive(!drinks); }
            Color on = new Color(0.16f, 0.32f, 0.7f, 1f), off = new Color(0.05f, 0.09f, 0.2f, 1f);
            if (TabDrinks) { TabDrinks.color = drinks ? on : off; }
            if (TabSupporters) { TabSupporters.color = drinks ? off : on; }
            if (drinks) { Drinks._Redraw(); }
        }

        /// 빨간 버튼: 스토어 리스팅을 연다. 네트워크 호출은 무시.
        public bool Buy()
        {
            if (NetworkCalling.InNetworkCall) { return false; }
            if (!IsReady()) { return false; }
            Store.OpenListing(ListingId);
            return true;
        }

        /// ▲(-1) ▼(+1): 반 화면씩. 움직였으면 true.
        public bool ScrollStep(int dir)
        {
            if (!Scroll || !Viewport || !Content) { return false; }
            float over = Content.rect.height - Viewport.rect.height;
            if (over <= 1f) { return false; }
            float pos = Scroll.verticalNormalizedPosition;
            float next = Mathf.Clamp01(pos - dir * (Viewport.rect.height * 0.5f / over));
            if (Mathf.Approximately(next, pos)) { return false; }
            Scroll.verticalNormalizedPosition = next;
            return true;
        }

        /// 번역 장치가 언어를 바꾸면 부른다.
        public void LocalizationChanged() { if (_started) { Redraw(); } }

        // ───────────── 글자 ─────────────

        private void Redraw()
        {
            bool ready = IsReady();
            if (BuyButton != null && BuyButton.activeSelf != ready) { BuyButton.SetActive(ready); }
            int shown = 0;
            string list = "";
            if (_state == STATE_OK)
            {
                for (int i = 0; i < _owners.Length; i++)
                {
                    string n = _owners[i];
                    if (string.IsNullOrEmpty(n) || IsHidden(n)) { continue; }
                    list += (shown > 0 ? "\n" : "") + Clean(n);
                    shown++;
                }
            }
            int total = _state == STATE_OK ? _owners.Length : -1;   // 숫자는 전체 기준(숨김 포함)

            string status;
            if (!ready) { status = T("supporter.notready", "COMING SOON"); }
            else if (_thanks) { status = "<color=#FFF2CC>" + T("supporter.thanks", "THANK YOU, {0}!").Replace("{0}", _thanksName) + "</color>"; }
            else if (_state == STATE_WAIT) { status = T("supporter.loading", "LOADING..."); }
            else if (_state == STATE_FAILED) { status = "<color=#FF8A6A>" + T("supporter.failed", "COULD NOT LOAD THE LIST") + "</color>"; }
            else { status = T("supporter.count", "{0} SUPPORTERS").Replace("{0}", total.ToString("N0")); }
            if (StatusText) { StatusText.text = status; }

            if (NamesText)
            {
                if (!ready || _state != STATE_OK) { NamesText.text = ""; }
                else if (shown == 0) { NamesText.text = "<color=#7FA08A>" + T("supporter.empty", "WAITING FOR THE FIRST SUPPORTER") + "</color>"; }
                else { NamesText.text = list; }
            }
            if (CountText) { CountText.text = !ready ? "--" : (total >= 0 ? total.ToString() : "..."); }
        }

        private bool IsHidden(string n)
        {
            if (HiddenNames == null) { return false; }
            for (int i = 0; i < HiddenNames.Length; i++) { if (HiddenNames[i] == n) { return true; } }
            return false;
        }

        /// TMP 태그로 해석되지 않게 꺾쇠를 바꾼다.
        private string Clean(string name)
        {
            if (string.IsNullOrEmpty(name)) { return ""; }
            name = name.Replace("<", "(").Replace(">", ")");
            return name.Length > 32 ? name.Substring(0, 32) : name;
        }

        private string T(string key, string english)
        {
            if (Loc == null) { return english; }
            string s = Loc.Get(key);
            return s == key ? english : s;
        }
    }
}
