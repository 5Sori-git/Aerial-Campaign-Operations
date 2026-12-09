using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using VRC.SDKBase;
using VRC.SDK3.UdonNetworkCalling;

namespace ACO
{
    /// 도장 고르기(6-367 — 데칼 스튜디오 [도장] 탭, 로컬 — 동기화 없음).
    ///  - 목록: 무늬 그룹마다 줄(색이 5개를 넘으면 다음 줄로 — 그룹 이름은 첫 줄에만), 5열 카드 스크롤(끌기 · 스크롤바 · ▲▼ 한 줄씩).
    ///    카드는 줄 ROWS개 × 5칸만 두고 스크롤 위치에 맞춰 내용을 바꿔 쓴다(가상 목록 — 도장이 늘어도 오브젝트 수 그대로).
    ///    카드 그림 = 셰이더(ACO/PaintCard)가 기체 평면도(위 · 아래)를 실기체와 같은 무늬로 칠한다 — 도장 번호는 RawImage.uvRect에 담는다.
    ///  - 카드를 누르면 고른 도장 = 오른쪽 '선택한 도장' 칸 + 격납고 샘플 기체에 미리 칠한다(못 가진 도장도 미리보기는 된다).
    ///    [장착] = 저장(가진 것만 — 조종 중이면 실기체에도 바로), [원래 도장으로] = 해제.
    ///  - 샘플 기체: 도장 탭에서는 고른 도장, 다른 탭에서는 장착한 도장(데칼 자리를 잡을 때도 실제로 날 모습).
    ///  - 숨긴 도장(ACO_PaintCatalog.IsHidden)은 목록에 없다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_PaintPicker : UdonSharpBehaviour
    {
        public const int ROWS = 5;
        public const int COLS = 5;

        [Header("연결 (Bake가 넣는다)")]
        public ACO_PaintCatalog Catalog;
        public ACO_PlayerProgress Progress;
        [Tooltip("번역 장치(6-166)")]
        public ACO_Localization Loc;
        public ACO_UiSound Sound;

        [Header("샘플 기체 (설치 도구가 넣는다 — 몸통 · 캐노피 E · F)")]
        public Renderer[] SampleRenderers;
        public int[] SampleSlots;
        public Material[] SamplePaintMaterials;
        [Tooltip("빌드 메시 데이터 지킴이(도장 설치가 샘플 아래 만들고 Bake가 잇는다) — 시작할 때 끈다")]
        public GameObject SampleMeshKeep;

        [Header("목록 (프리팹 빌더가 넣는다)")]
        public ScrollRect Scroll;
        [Tooltip("스크롤 내용(위 가운데 기준 — 줄이 이 안에서 아래로 쌓인다)")]
        public RectTransform Content;
        public float RowHeight = 205f;
        public RectTransform[] Rows;
        public TextMeshProUGUI[] RowHeaders;
        public TextMeshProUGUI[] RowOwned;
        [Tooltip("줄마다 5칸(줄 순서)")]
        public GameObject[] Cards;
        public Image[] CardFrames;
        public RawImage[] CardThumbs;
        public TextMeshProUGUI[] CardNames;
        public TextMeshProUGUI[] CardTags;
        [Tooltip("카드 오른쪽 위 등급 점(레어 보라 · 레전드 금 — 일반은 숨김)")]
        public Image[] CardTierDots;
        [Tooltip("카드 오른쪽 위 자물쇠(가지지 않은 도장 — LOCKED 글자 대신). 교환할 만큼 마일리지가 있으면 LockReady 색")]
        public Image[] CardLocks;
        public Color LockColor = new Color(0.55f, 0.62f, 0.58f, 1f);
        public Color LockReady = new Color(1f, 0.78f, 0.25f, 1f);
        [Tooltip("등급 색(0 일반 · 1 레어 · 2 레전드 — 보급 상자와 같게)")]
        public Color[] TierColors = { new Color(0.55f, 0.85f, 1f, 1f), new Color(0.75f, 0.35f, 1f, 1f), new Color(1f, 0.75f, 0.2f, 1f) };

        [Header("선택한 도장 (프리팹 빌더가 넣는다)")]
        public RawImage PreviewThumb;
        [Tooltip("옆모습(기체 왼쪽에서 — 카드와 같은 uvRect 규칙, 머티리얼만 옆모습 지도)")]
        public RawImage PreviewSide;
        public TextMeshProUGUI PreviewName;
        public TextMeshProUGUI PreviewColor;
        public Image[] PreviewSwatches;
        public TextMeshProUGUI PreviewState;
        public TextMeshProUGUI PreviewHint;
        public TextMeshProUGUI EquipLabel;
        public TextMeshProUGUI EquippedText;
        public TextMeshProUGUI TotalText;
        public TextMeshProUGUI MessageText;
        [Tooltip("보유만 필터 버튼(아래 줄) — 켜면 가진 도장만")]
        public Image FilterButton;
        public Color FilterOn = new Color(0.35f, 0.8f, 1f, 1f);
        public Color FilterOff = new Color(0.12f, 0.45f, 0.22f, 1f);

        [Header("색")]
        public Color FrameNormal = new Color(0.18f, 0.48f, 0.27f, 1f);
        public Color FrameEquipped = new Color(0.9f, 1f, 0.92f, 1f);
        public Color FrameSelected = new Color(0.35f, 0.8f, 1f, 1f);
        [Tooltip("못 가진 도장 카드 테두리(사용자 \"미소유 도장은 좀 어둡게\")")]
        public Color FrameLocked = new Color(0.12f, 0.2f, 0.15f, 1f);
        public Color TextOn = new Color(0.85f, 1f, 0.88f, 1f);
        public Color TextDim = new Color(0.45f, 0.55f, 0.47f, 1f);

        private bool _built;
        private int[] _order;       // 화면 순서의 도장 번호
        private int[] _rowGroup;    // 줄의 그룹
        private int[] _rowFirst;    // 줄 첫 칸의 _order 자리
        private int[] _rowLen;      // 줄의 칸 수
        private bool[] _rowHead;    // 그룹 첫 줄
        private int _rowCount;
        private int _orderCount;    // 목록에 든 도장 수(필터 후)
        private int[] _groupFirst;  // 그룹의 _order 시작
        private int[] _groupLen;
        private int[] _groupTotal;  // 그룹의 숨기지 않은 도장 수(필터와 상관없이)
        private bool _ownedOnly;    // 보유만 필터(로컬 — 스튜디오를 다시 열어도 남는다, 저장 안 함)
        private int[] _cardScheme = new int[ROWS * COLS];

        private bool _shown;
        private int _selected = -1;     // 고른 도장(-1 = 원래 도장)
        private int _firstRow = -1;
        private float _lastY = -99999f;
        private int _seenVersion = -1;
        private float _timer;
        private int _sampleShown = -2;
        private Material[] _sampleOrig;
        private MaterialPropertyBlock _mpb;
        private string _msgKey = "";
        private string _msgEn = "";
        private string _msgArg = "";
        private bool _msgRed;
        private int _exchangeArm = -1;   // 교환 확인을 기다리는 도장(한 번 더 누르면 교환 — 마일리지는 되돌릴 수 없다)
        private float _exchangeUntil;

        void Start()
        {
            if (SampleMeshKeep) { SampleMeshKeep.SetActive(false); }
            RefreshFilter();
            Build();
            Layout(true);
            RefreshPreview();
            ApplySample();
        }

        // ───────────── 목록 만들기 ─────────────

        private void Build()
        {
            if (_built || Catalog == null) { return; }
            _built = true;
            int n = Catalog.Count();
            int groups = Catalog.GroupCount();
            if (_order == null || _order.Length != n) { _order = new int[n]; }
            _groupFirst = new int[groups];
            _groupLen = new int[groups];
            _groupTotal = new int[groups];
            int k = 0;
            int rows = 0;
            for (int g = 0; g < groups; g++)
            {
                _groupFirst[g] = k;
                for (int i = 0; i < n; i++)
                {
                    if (Catalog.GetGroup(i) != g || Catalog.IsHidden(i)) { continue; }
                    _groupTotal[g]++;
                    if (_ownedOnly && !Owned(i)) { continue; }
                    _order[k] = i;
                    k++;
                }
                _groupLen[g] = k - _groupFirst[g];
                rows += (_groupLen[g] + COLS - 1) / COLS;
            }
            _rowGroup = new int[rows];
            _rowFirst = new int[rows];
            _rowLen = new int[rows];
            _rowHead = new bool[rows];
            int r = 0;
            for (int g = 0; g < groups; g++)
            {
                for (int s = 0; s < _groupLen[g]; s += COLS)
                {
                    _rowGroup[r] = g;
                    _rowFirst[r] = _groupFirst[g] + s;
                    _rowLen[r] = Mathf.Min(COLS, _groupLen[g] - s);
                    _rowHead[r] = s == 0;
                    r++;
                }
            }
            _rowCount = rows;
            _orderCount = k;
            if (Content) { Content.sizeDelta = new Vector2(Content.sizeDelta.x, rows * RowHeight + 12f); }
        }

        /// 목록을 다시 만든다(필터를 바꿨거나 필터 중에 보유가 바뀌었을 때).
        private int _filterOwned = -1;   // [보유만] 목록을 만들 때의 보유 수
        private int _eqIdx = -1;         // Layout 한 번 동안의 장착 번호(카드마다 200칸 문자열 검색을 두 번 하던 것)

        private void Rebuild()
        {
            _filterOwned = Progress != null ? Progress.CountOwnedPaints() : -1;
            _built = false;
            Build();
            _firstRow = -1;
        }

        /// 아래 줄 [보유만]: 켜면 가진 도장만 보인다(없는 그룹은 줄째 빠진다).
        public void ToggleOwnedOnly()
        {
            _ownedOnly = !_ownedOnly;
            Rebuild();
            ScrollToScheme(_selected >= 0 ? _selected : EquippedIndex());
            _lastY = -99999f;
            Layout(true);
            RefreshFilter();
            if (_ownedOnly && _orderCount == 0) { Message("paint.msg.noowned", "NO PAINTS OWNED YET — GET THEM FROM THE SUPPLY CRATE IN THE HANGAR", "", false); }
            else if (_ownedOnly && Progress != null && Progress.GetPaintMiles() >= MinExchangeCost()) { Message("paint.msg.filterexchange", "TURN THE FILTER OFF TO EXCHANGE MILEAGE FOR A LOCKED PAINT", "", false); }
            else { _msgKey = ""; RefreshPreview(); }
            Play(ACO_UiSound.KIND_CLICK);
        }

        private void RefreshFilter()
        {
            if (FilterButton) { FilterButton.color = _ownedOnly ? FilterOn : FilterOff; }
        }

        // ───────────── 표시 ─────────────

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
            _timer -= Time.deltaTime;
            if (_timer <= 0f)
            {
                _timer = 0.5f;
                // 장착 · 보유가 바뀌었다(다른 곳에서 장착 · 해금 · 저장 복원)
                int v = Progress != null ? Progress.GetVersion() : 0;
                if (v != _seenVersion && Near())
                {
                    _seenVersion = v;
                    ApplySample();
                    // [보유만] 목록은 보유 수가 바뀔 때만 다시 만든다 — 저장 버전은 비행 시간 · 크레딧마다 올라 매번 200 × 40 순회가 걸렸다(2026-11-26 디버깅)
                    if (_ownedOnly && Progress != null)
                    {
                        int oc = Progress.CountOwnedPaints();
                        if (oc != _filterOwned) { Rebuild(); }
                    }
                    if (_shown) { Layout(true); RefreshPreview(); }
                }
            }
            if (!_shown || Content == null) { return; }
            float y = Content.anchoredPosition.y;
            if (Mathf.Abs(y - _lastY) > 0.5f) { _lastY = y; Layout(false); }
        }

        /// 스크롤 위치에 맞춰 줄 ROWS개를 놓고 채운다.
        private void Layout(bool force)
        {
            if (!_built || Rows == null) { return; }
            float y = Content ? Content.anchoredPosition.y : 0f;
            int first = Mathf.Clamp(Mathf.FloorToInt(y / Mathf.Max(RowHeight, 1f)), 0, Mathf.Max(_rowCount - 1, 0));
            if (!force && first == _firstRow) { return; }
            _firstRow = first;
            _eqIdx = EquippedIndex();
            for (int k = 0; k < Rows.Length && k < ROWS; k++)
            {
                int r = first + k;
                bool used = r < _rowCount;
                if (Rows[k] == null) { continue; }
                if (Rows[k].gameObject.activeSelf != used) { Rows[k].gameObject.SetActive(used); }
                if (!used) { for (int c = 0; c < COLS; c++) { _cardScheme[k * COLS + c] = -1; } continue; }
                Rows[k].anchoredPosition = new Vector2(0f, -r * RowHeight);
                FillRow(k, r);
            }
        }

        private void FillRow(int k, int r)
        {
            int g = _rowGroup[r];
            if (RowHeaders != null && k < RowHeaders.Length && RowHeaders[k]) { RowHeaders[k].text = _rowHead[r] ? GroupName(g) : ""; }
            if (RowOwned != null && k < RowOwned.Length && RowOwned[k])
            {
                if (!_rowHead[r]) { RowOwned[k].text = ""; }
                else
                {
                    int own = 0;
                    for (int j = 0; j < _groupLen[g]; j++) { if (Owned(_order[_groupFirst[g] + j])) { own++; } }
                    RowOwned[k].text = T2("paint.owned", "OWNED {0} / {1}", own.ToString(), _groupTotal[g].ToString());
                }
            }
            for (int c = 0; c < COLS; c++)
            {
                int slot = k * COLS + c;
                bool used = c < _rowLen[r];
                int idx = used ? _order[_rowFirst[r] + c] : -1;
                _cardScheme[slot] = idx;
                if (Cards != null && slot < Cards.Length && Cards[slot] && Cards[slot].activeSelf != used) { Cards[slot].SetActive(used); }
                if (used) { FillCard(slot, idx); }
            }
        }

        private void FillCard(int slot, int idx)
        {
            if (CardTierDots != null && slot < CardTierDots.Length && CardTierDots[slot])
            {
                int tier = Catalog != null ? Catalog.GetTier(idx) : 0;
                bool dot = tier > 0;
                if (CardTierDots[slot].gameObject.activeSelf != dot) { CardTierDots[slot].gameObject.SetActive(dot); }
                if (dot) { CardTierDots[slot].color = TierColor(tier); }
            }
            bool owned = Owned(idx);
            bool equipped = idx == _eqIdx;
            if (CardThumbs != null && slot < CardThumbs.Length && CardThumbs[slot]) { CardThumbs[slot].uvRect = new Rect(idx * 2f, owned ? 0f : 2f, 1f, 1f); }
            if (CardNames != null && slot < CardNames.Length && CardNames[slot])
            {
                CardNames[slot].text = ColorName(idx);
                CardNames[slot].color = owned ? TextOn : TextDim;
            }
            if (CardTags != null && slot < CardTags.Length && CardTags[slot])
            {
                CardTags[slot].text = equipped ? T("paint.tag.equipped", "✓ EQUIPPED") : "";
            }
            if (CardLocks != null && slot < CardLocks.Length && CardLocks[slot])
            {
                bool locked = !owned;
                if (CardLocks[slot].gameObject.activeSelf != locked) { CardLocks[slot].gameObject.SetActive(locked); }
                if (locked) { CardLocks[slot].color = CanExchange(idx) ? LockReady : LockColor; }
            }
            if (CardFrames != null && slot < CardFrames.Length && CardFrames[slot])
            {
                CardFrames[slot].color = idx == _selected ? FrameSelected : (equipped ? FrameEquipped : (owned ? FrameNormal : FrameLocked));
            }
        }

        /// 오른쪽 '선택한 도장' 칸 · 아래 전체 보유.
        private void RefreshPreview()
        {
            int idx = _selected;
            bool valid = Catalog != null && Catalog.Valid(idx);
            bool owned = !valid || Owned(idx);
            bool equipped = idx == EquippedIndex();
            if (PreviewThumb) { PreviewThumb.uvRect = new Rect(valid ? idx * 2f : -2f, 0f, 1f, 1f); }
            if (PreviewSide) { PreviewSide.uvRect = new Rect(valid ? idx * 2f : -2f, 0f, 1f, 1f); }
            if (PreviewName) { PreviewName.text = valid ? GroupName(Catalog.GetGroup(idx)) : T("paint.originalname", "ORIGINAL"); }
            if (PreviewColor)
            {
                int tier = valid ? Catalog.GetTier(idx) : 0;
                PreviewColor.text = valid ? ColorName(idx) + "  <color=#" + Hex(TierColor(tier)) + ">" + TierName(tier) + "</color>" : "";
            }
            if (PreviewSwatches != null)
            {
                for (int i = 0; i < PreviewSwatches.Length; i++)
                {
                    Image s = PreviewSwatches[i];
                    if (!s) { continue; }
                    if (s.gameObject.activeSelf != valid) { s.gameObject.SetActive(valid); }
                    if (valid) { s.color = i == 0 ? Catalog.GetColorA(idx) : (i == 1 ? Catalog.GetColorB(idx) : Catalog.GetColorC(idx)); }
                }
            }
            if (PreviewState)
            {
                PreviewState.text = equipped ? T("paint.state.equipped", "EQUIPPED")
                    : (owned ? T("paint.state.owned", "OWNED") : "<color=#FFD24D>" + T("paint.state.locked", "LOCKED — NOT OWNED YET") + "</color>");
            }
            if (PreviewHint) { PreviewHint.text = T("paint.state.preview", "PREVIEWING ON THE SAMPLE AIRCRAFT"); }
            if (EquipLabel)
            {
                EquipLabel.text = equipped ? T("paint.equip.done", "EQUIPPED") : (owned ? T("paint.equip", "EQUIP") : (CanExchange(idx) ? T1("paint.equip.exchange", "EXCHANGE ({0} MILEAGE)", Cost(idx).ToString())
                    : (valid ? T2("paint.equip.need", "LOCKED — MILEAGE {0} / {1}", (Progress != null ? Progress.GetPaintMiles() : 0).ToString(), Cost(idx).ToString()) : T("paint.equip.locked", "EQUIP (LOCKED)"))));
            }
            int eq = EquippedIndex();
            if (EquippedText) { EquippedText.text = T1("paint.equipped", "EQUIPPED: {0}", eq >= 0 ? FullName(eq) : T("paint.originalname", "ORIGINAL")); }
            if (TotalText)
            {
                // 필터와 상관없이 숨기지 않은 도장 전체 기준
                int own = 0;
                int total = 0;
                int n = Catalog != null ? Catalog.Count() : 0;
                for (int i = 0; i < n; i++)
                {
                    if (Catalog.IsHidden(i)) { continue; }
                    total++;
                    if (Owned(i)) { own++; }
                }
                int miles = Progress != null ? Progress.GetPaintMiles() : 0;
                TotalText.text = T2("paint.total", "TOTAL OWNED {0} / {1}", own.ToString(), total.ToString())
                    + "    " + T1("paint.miles", "MILEAGE {0}", miles.ToString());
            }
            if (MessageText)
            {
                string m = _msgKey.Length > 0 ? T1(_msgKey, _msgEn, _msgArg) : "";
                MessageText.text = _msgRed && m.Length > 0 ? "<color=#FF5544>" + m + "</color>" : m;
            }
        }

        // ───────────── 버튼 ─────────────

        /// 데칼 스튜디오가 탭을 바꿀 때 부른다.
        public void SetShown(bool on)
        {
            if (on == _shown) { return; }
            _shown = on;
            if (on)
            {
                Build();
                _selected = EquippedIndex();
                _msgKey = "";
                ScrollToScheme(_selected);
                _lastY = -99999f;
                Layout(true);
                RefreshPreview();
            }
            ApplySample();
        }

        public void Card00() { Pick(0); }
        public void Card01() { Pick(1); }
        public void Card02() { Pick(2); }
        public void Card03() { Pick(3); }
        public void Card04() { Pick(4); }
        public void Card05() { Pick(5); }
        public void Card06() { Pick(6); }
        public void Card07() { Pick(7); }
        public void Card08() { Pick(8); }
        public void Card09() { Pick(9); }
        public void Card10() { Pick(10); }
        public void Card11() { Pick(11); }
        public void Card12() { Pick(12); }
        public void Card13() { Pick(13); }
        public void Card14() { Pick(14); }
        public void Card15() { Pick(15); }
        public void Card16() { Pick(16); }
        public void Card17() { Pick(17); }
        public void Card18() { Pick(18); }
        public void Card19() { Pick(19); }
        public void Card20() { Pick(20); }
        public void Card21() { Pick(21); }
        public void Card22() { Pick(22); }
        public void Card23() { Pick(23); }
        public void Card24() { Pick(24); }

        private void Pick(int slot)
        {
            if (slot < 0 || slot >= _cardScheme.Length || _cardScheme[slot] < 0) { return; }
            _selected = _cardScheme[slot];
            _exchangeArm = -1;
            _msgKey = "";
            Layout(true);
            RefreshPreview();
            ApplySample();
            Play(ACO_UiSound.KIND_CLICK);
        }

        /// 다른 곳(보급 상자 단말 [장착])에서 이 도장을 보여 달라고 한다: 선택 · 오른쪽 칸 · 샘플 기체를 그 도장으로, 탭이 열려 있으면 그 줄로 스크롤.
        public void ShowScheme(int idx)
        {
            if (Catalog == null || !Catalog.Valid(idx)) { return; }
            if (_ownedOnly) { Rebuild(); }   // 방금 얻은 도장이 필터 목록에 들어가게
            _selected = idx;
            _exchangeArm = -1;
            _msgKey = "";
            if (Progress != null) { _seenVersion = Progress.GetVersion(); }
            if (_shown)
            {
                ScrollToScheme(idx);
                _lastY = -99999f;
                Layout(true);
            }
            RefreshPreview();
            ApplySample();
        }

        public void Equip()
        {
            if (NetworkCalling.InNetworkCall) { return; }   // 버튼 전용 — 네트워크 호출(개조 클라이언트의 SendCustomNetworkEvent)은 무시 (2026-11-26 업로드 전 점검)
            if (Progress == null || !Progress.IsReady()) { Message("common.loadingsave", "LOADING SAVE DATA...", "", true); Play(ACO_UiSound.KIND_DENY); return; }
            string id = Catalog != null && Catalog.Valid(_selected) ? Catalog.GetId(_selected) : "";
            if (!Progress.HasPaint(id) && CanExchange(_selected))
            {
                if (_exchangeArm != _selected || Time.time > _exchangeUntil)
                {
                    _exchangeArm = _selected;
                    _exchangeUntil = Time.time + 4f;
                    Message("paint.msg.exchange.confirm", "PRESS AGAIN TO SPEND {0} MILEAGE ON THIS PAINT", Cost(_selected).ToString(), false);
                    Play(ACO_UiSound.KIND_CLICK);
                    return;
                }
                _exchangeArm = -1;
                if (!Progress.ExchangePaint(_selected)) { Message("paint.msg.locked", "YOU DON'T OWN THIS PAINT YET", "", true); Play(ACO_UiSound.KIND_DENY); return; }
                Message("paint.msg.exchanged", "{0} UNLOCKED WITH MILEAGE — PRESS EQUIP", FullName(_selected), false);
                _seenVersion = Progress.GetVersion();
                if (_ownedOnly) { Rebuild(); }   // [보유만] 목록에 방금 얻은 도장을 넣는다(2026-11-26 디버깅)
                Layout(true);
                RefreshPreview();
                Play(ACO_UiSound.KIND_CONFIRM);
                return;
            }
            if (!Progress.HasPaint(id)) { Message("paint.msg.locked", "YOU DON'T OWN THIS PAINT YET", "", true); Play(ACO_UiSound.KIND_DENY); return; }
            Progress.EquipPaint(id);
            if (id.Length > 0) { Message("paint.msg.equipped", "{0} EQUIPPED", FullName(_selected), false); }
            else { Message("paint.msg.original", "BACK TO THE ORIGINAL PAINT", "", false); }
            _seenVersion = Progress.GetVersion();
            Layout(true);
            RefreshPreview();
            ApplySample();
            Play(ACO_UiSound.KIND_CONFIRM);
        }

        public void Original()
        {
            if (Progress == null || !Progress.IsReady()) { Message("common.loadingsave", "LOADING SAVE DATA...", "", true); Play(ACO_UiSound.KIND_DENY); return; }
            _selected = -1;
            Progress.EquipPaint("");
            Message("paint.msg.original", "BACK TO THE ORIGINAL PAINT", "", false);
            _seenVersion = Progress.GetVersion();
            Layout(true);
            RefreshPreview();
            ApplySample();
            Play(ACO_UiSound.KIND_CONFIRM);
        }

        public void ScrollUp() { ScrollBy(-1); }
        public void ScrollDown() { ScrollBy(1); }

        private void ScrollBy(int rows)
        {
            if (Content == null) { return; }
            if (Scroll) { Scroll.StopMovement(); }
            SetScrollY(Content.anchoredPosition.y + rows * RowHeight);
            Play(ACO_UiSound.KIND_CLICK);
        }

        private void SetScrollY(float y)
        {
            if (Content == null) { return; }
            float view = Scroll && Scroll.viewport ? Scroll.viewport.rect.height : RowHeight * 3f;
            float max = Mathf.Max(Content.sizeDelta.y - view, 0f);
            Content.anchoredPosition = new Vector2(Content.anchoredPosition.x, Mathf.Clamp(y, 0f, max));
        }

        /// 그 도장이 있는 줄이 맨 위에 오게(없으면 맨 위).
        private void ScrollToScheme(int idx)
        {
            int row = 0;
            if (idx >= 0 && _rowCount > 0)
            {
                for (int r = 0; r < _rowCount; r++)
                {
                    for (int c = 0; c < _rowLen[r]; c++) { if (_order[_rowFirst[r] + c] == idx) { row = r; } }
                }
                // 그룹 머리 줄부터 보이게
                while (row > 0 && !_rowHead[row]) { row--; }
            }
            SetScrollY(row * RowHeight);
        }

        // ───────────── 샘플 기체 ─────────────

        /// 샘플 기체: 도장 탭이면 고른 도장, 아니면 장착한 도장.
        private void ApplySample()
        {
            if (SampleRenderers == null || SampleSlots == null || Catalog == null) { return; }
            int want = _shown ? _selected : EquippedIndex();
            if (!Catalog.Valid(want)) { want = -1; }
            if (want == _sampleShown) { return; }
            if (_sampleOrig == null || _sampleOrig.Length != SampleRenderers.Length)   // 길이도 본다(편집기 사본이 빈 배열로 남아 원래 재질로 못 돌리던 것)
            {
                _sampleOrig = new Material[SampleRenderers.Length];
                for (int i = 0; i < SampleRenderers.Length; i++)
                {
                    Renderer r0 = SampleRenderers[i];
                    if (!r0 || i >= SampleSlots.Length) { continue; }
                    Material[] m0 = r0.sharedMaterials;
                    if (SampleSlots[i] >= 0 && SampleSlots[i] < m0.Length) { _sampleOrig[i] = m0[SampleSlots[i]]; }
                }
            }
            _sampleShown = want;
            if (want >= 0 && _mpb == null) { _mpb = new MaterialPropertyBlock(); }
            for (int i = 0; i < SampleRenderers.Length; i++)
            {
                Renderer r = SampleRenderers[i];
                if (!r || i >= SampleSlots.Length) { continue; }
                Material[] mats = r.sharedMaterials;
                int slot = SampleSlots[i];
                if (slot < 0 || slot >= mats.Length) { continue; }
                Material pm = want >= 0 && SamplePaintMaterials != null && i < SamplePaintMaterials.Length ? SamplePaintMaterials[i] : null;
                mats[slot] = pm != null ? pm : _sampleOrig[i];
                r.sharedMaterials = mats;
                if (pm == null) { continue; }
                r.GetPropertyBlock(_mpb);
                _mpb.SetFloat("_Mode", Catalog.GetMode(want));
                _mpb.SetFloat("_PatScale", Catalog.GetScale(want));
                _mpb.SetColor("_ColA", Catalog.GetColorA(want));
                _mpb.SetColor("_ColB", Catalog.GetColorB(want));
                _mpb.SetColor("_ColC", Catalog.GetColorC(want));
                r.SetPropertyBlock(_mpb);
            }
        }

        // ───────────── 도움 ─────────────

        /// 마일리지로 바꿀 수 있는 도장인가(못 가졌고 숨기지 않았고 마일리지 20 이상).
        private bool CanExchange(int idx)
        {
            if (Progress == null || Catalog == null || !Catalog.Valid(idx) || Catalog.IsHidden(idx)) { return false; }
            return !Owned(idx) && Progress.GetPaintMiles() >= Cost(idx);
        }

        private int Cost(int idx) { return Progress != null ? Progress.GetExchangeCost(idx) : 20; }

        private int MinExchangeCost()
        {
            if (Progress == null || Progress.PaintExchangeCosts == null || Progress.PaintExchangeCosts.Length == 0) { return 20; }
            int m = 999999;
            for (int i = 0; i < Progress.PaintExchangeCosts.Length; i++) { if (Progress.PaintExchangeCosts[i] < m) { m = Progress.PaintExchangeCosts[i]; } }
            return m;
        }

        private Color TierColor(int tier)
        {
            if (TierColors == null || TierColors.Length == 0) { return Color.white; }
            return TierColors[Mathf.Clamp(tier, 0, TierColors.Length - 1)];
        }

        private string TierName(int tier) { return tier >= 2 ? T("gacha.tier.2", "LEGENDARY") : (tier == 1 ? T("gacha.tier.1", "RARE") : T("gacha.tier.0", "COMMON")); }

        private string Hex(Color c)
        {
            return Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f).ToString("X2") + Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f).ToString("X2")
                + Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f).ToString("X2");
        }

        private int EquippedIndex()
        {
            if (Progress == null || Catalog == null) { return -1; }
            return Catalog.IndexOf(Progress.GetPaintEquipped());
        }

        private bool Owned(int idx)
        {
            if (Progress == null || Catalog == null || !Catalog.Valid(idx)) { return false; }
            return Progress.HasPaintIndex(idx);   // 보유 비트를 번호로 바로(ID 찾기 없이)
        }

        private string GroupName(int g)
        {
            string key = Catalog != null ? Catalog.GetGroupKey(g) : "";
            return T("paint.g." + key, key.ToUpper());
        }

        private string ColorName(int idx)
        {
            string key = Catalog != null ? Catalog.GetColorKey(idx) : "";
            return T("paint.c." + key, key.ToUpper());
        }

        private string FullName(int idx) { return GroupName(Catalog.GetGroup(idx)) + " · " + ColorName(idx); }

        private void Message(string key, string english, string arg, bool red)
        {
            _msgKey = key;
            _msgEn = english;
            _msgArg = arg;
            _msgRed = red;
            RefreshPreview();
        }

        private void Play(int kind)
        {
            if (Sound) { Sound.PlayAt(kind, transform.position); }
        }

        /// 번역 장치가 언어를 바꾸면 부른다.
        public void LocalizationChanged()
        {
            Layout(true);
            RefreshPreview();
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
