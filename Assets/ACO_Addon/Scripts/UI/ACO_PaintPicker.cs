using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using VRC.SDKBase;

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

        [Header("색")]
        public Color FrameNormal = new Color(0.18f, 0.48f, 0.27f, 1f);
        public Color FrameEquipped = new Color(0.9f, 1f, 0.92f, 1f);
        public Color FrameSelected = new Color(0.35f, 0.8f, 1f, 1f);
        public Color TextOn = new Color(0.85f, 1f, 0.88f, 1f);
        public Color TextDim = new Color(0.45f, 0.55f, 0.47f, 1f);

        private bool _built;
        private int[] _order;       // 화면 순서의 도장 번호
        private int[] _rowGroup;    // 줄의 그룹
        private int[] _rowFirst;    // 줄 첫 칸의 _order 자리
        private int[] _rowLen;      // 줄의 칸 수
        private bool[] _rowHead;    // 그룹 첫 줄
        private int _rowCount;
        private int[] _groupFirst;  // 그룹의 _order 시작
        private int[] _groupLen;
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

        void Start()
        {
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
            _order = new int[n];
            _groupFirst = new int[groups];
            _groupLen = new int[groups];
            int k = 0;
            int rows = 0;
            for (int g = 0; g < groups; g++)
            {
                _groupFirst[g] = k;
                for (int i = 0; i < n; i++)
                {
                    if (Catalog.GetGroup(i) != g || Catalog.IsHidden(i)) { continue; }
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
            if (Content) { Content.sizeDelta = new Vector2(Content.sizeDelta.x, rows * RowHeight + 12f); }
        }

        // ───────────── 표시 ─────────────

        void Update()
        {
            _timer -= Time.deltaTime;
            if (_timer <= 0f)
            {
                _timer = 0.5f;
                // 장착 · 보유가 바뀌었다(다른 곳에서 장착 · 해금 · 저장 복원)
                int v = Progress != null ? Progress.GetVersion() : 0;
                if (v != _seenVersion)
                {
                    _seenVersion = v;
                    ApplySample();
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
                    RowOwned[k].text = T2("paint.owned", "OWNED {0} / {1}", own.ToString(), _groupLen[g].ToString());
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
            bool owned = Owned(idx);
            bool equipped = idx == EquippedIndex();
            if (CardThumbs != null && slot < CardThumbs.Length && CardThumbs[slot]) { CardThumbs[slot].uvRect = new Rect(idx * 2f, owned ? 0f : 2f, 1f, 1f); }
            if (CardNames != null && slot < CardNames.Length && CardNames[slot])
            {
                CardNames[slot].text = ColorName(idx);
                CardNames[slot].color = owned ? TextOn : TextDim;
            }
            if (CardTags != null && slot < CardTags.Length && CardTags[slot])
            {
                CardTags[slot].text = equipped ? T("paint.tag.equipped", "✓ EQUIPPED") : (owned ? "" : T("paint.tag.locked", "LOCKED"));
            }
            if (CardFrames != null && slot < CardFrames.Length && CardFrames[slot])
            {
                CardFrames[slot].color = idx == _selected ? FrameSelected : (equipped ? FrameEquipped : FrameNormal);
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
            if (PreviewColor) { PreviewColor.text = valid ? ColorName(idx) : ""; }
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
                EquipLabel.text = equipped ? T("paint.equip.done", "EQUIPPED") : (owned ? T("paint.equip", "EQUIP") : T("paint.equip.locked", "EQUIP (LOCKED)"));
            }
            int eq = EquippedIndex();
            if (EquippedText) { EquippedText.text = T1("paint.equipped", "EQUIPPED: {0}", eq >= 0 ? FullName(eq) : T("paint.originalname", "ORIGINAL")); }
            if (TotalText)
            {
                int own = 0;
                int total = _order != null ? _order.Length : 0;
                for (int i = 0; i < total; i++) { if (Owned(_order[i])) { own++; } }
                TotalText.text = T2("paint.total", "TOTAL OWNED {0} / {1}", own.ToString(), total.ToString());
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
            _msgKey = "";
            Layout(true);
            RefreshPreview();
            ApplySample();
            Play(ACO_UiSound.KIND_CLICK);
        }

        public void Equip()
        {
            if (Progress == null || !Progress.IsReady()) { Message("common.loadingsave", "LOADING SAVE DATA...", "", true); Play(ACO_UiSound.KIND_DENY); return; }
            string id = Catalog != null && Catalog.Valid(_selected) ? Catalog.GetId(_selected) : "";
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
            if (_sampleOrig == null)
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
