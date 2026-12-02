using TMPro;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using ACO;

/// 데칼 스튜디오 [도장] 탭(6-367): 왼쪽 5열 카드 스크롤(무늬 그룹 줄, 가상 목록 — 줄 ACO_PaintPicker.ROWS개 × 5칸) + 오른쪽 '선택한 도장' 칸 +
/// 아래 전체 보유 · ▲▼. 카드 그림은 ACO/PaintCard 머티리얼 하나(도장 번호 = RawImage.uvRect). 버튼은 고르기 스크립트의 이벤트를 바로 부른다(Card00 … · Equip · Original · ScrollUp/Down).
/// 판 좌표는 데칼 스튜디오 캔버스(1600 × 980) 기준.
public partial class ACO_HUDBuilder
{
    private const float PaintListX = -195f, PaintListY = -62f, PaintListW = 1170f, PaintListH = 755f;
    private const float PaintRowH = 205f;
    private const float PaintCardW = 214f, PaintCardH = 150f, PaintCardStep = 222f;

    private static ACO_PaintPicker BuildPaintPage(Transform root, RectTransform page, TMP_FontAsset font)
    {
        GameObject pgo = new GameObject("PaintPicker");
        pgo.transform.SetParent(root, false);
        ACO_PaintPicker picker = pgo.AddUdonSharpComponent<ACO_PaintPicker>();
        picker.RowHeight = PaintRowH;
        // AddUdonSharpComponent는 Continuous로 붙는다 — 로컬 전용(동기화 없음)
        VRC.Udon.UdonBehaviour pub = UdonSharpEditorUtility.GetBackingUdonBehaviour(picker);
        if (pub != null) { pub.SyncMethod = VRC.SDKBase.Networking.SyncType.None; }
        Material cardMat = ACO_PaintInstaller.EnsureCardMaterial();
        Color dim = new Color(0.49f, 0.78f, 0.56f, 1f);
        Color light = new Color(0.85f, 1f, 0.88f, 1f);
        Color gold = new Color(1f, 0.82f, 0.3f, 1f);
        Color back = new Color(0.03f, 0.09f, 0.05f, 1f);

        // ── 스크롤 목록(오른쪽 30 = 스크롤바)
        MakeUiBox(page, "PaintListBack", new Vector2(PaintListX, PaintListY), new Vector2(PaintListW, PaintListH), back);
        GameObject viewGo = new GameObject("PaintScroll", typeof(RectTransform));
        RectTransform view = viewGo.GetComponent<RectTransform>();
        view.SetParent(page, false);
        view.anchoredPosition = new Vector2(PaintListX, PaintListY);
        view.sizeDelta = new Vector2(PaintListW, PaintListH);
        ScrollRect scroll = viewGo.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.inertia = true;
        scroll.decelerationRate = 0.135f;
        scroll.scrollSensitivity = 60f;
        GameObject portGo = new GameObject("Viewport", typeof(RectTransform));
        RectTransform port = portGo.GetComponent<RectTransform>();
        port.SetParent(view, false);
        port.anchorMin = Vector2.zero;
        port.anchorMax = Vector2.one;
        port.offsetMin = Vector2.zero;
        port.offsetMax = new Vector2(-34f, 0f);
        portGo.AddComponent<RectMask2D>();
        Image catcher = portGo.AddComponent<Image>();   // 빈 곳을 잡아도 끌린다
        catcher.color = new Color(0f, 0f, 0f, 0f);
        GameObject contentGo = new GameObject("Content", typeof(RectTransform));
        RectTransform content = contentGo.GetComponent<RectTransform>();
        content.SetParent(port, false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = new Vector2(0f, PaintRowH * 4f);   // 실행 중에 줄 수에 맞춘다

        int rows = ACO_PaintPicker.ROWS, cols = ACO_PaintPicker.COLS;
        var rowRts = new RectTransform[rows];
        var heads = new TextMeshProUGUI[rows];
        var owned = new TextMeshProUGUI[rows];
        var cards = new GameObject[rows * cols];
        var frames = new Image[rows * cols];
        var thumbs = new RawImage[rows * cols];
        var names = new TextMeshProUGUI[rows * cols];
        var tags = new TextMeshProUGUI[rows * cols];
        var dots = new Image[rows * cols];
        var locks = new Image[rows * cols];
        Sprite knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
        var udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(picker);
        float cardX0 = -(cols - 1) * 0.5f * PaintCardStep - 17f;   // 스크롤바 몫만큼 왼쪽
        for (int r = 0; r < rows; r++)
        {
            GameObject rowGo = new GameObject("Row_" + r, typeof(RectTransform));
            RectTransform rr = rowGo.GetComponent<RectTransform>();
            rr.SetParent(content, false);
            rr.anchorMin = new Vector2(0.5f, 1f);
            rr.anchorMax = new Vector2(0.5f, 1f);
            rr.pivot = new Vector2(0.5f, 1f);
            rr.sizeDelta = new Vector2(PaintListW - 34f, PaintRowH);
            rr.anchoredPosition = new Vector2(0f, -r * PaintRowH);
            rowRts[r] = rr;
            heads[r] = MakeUiText(rr, "Header", new Vector2(-280f, PaintRowH * 0.5f - 24f), new Vector2(520f, 38f), 28f, font, "");
            heads[r].alignment = TextAlignmentOptions.Left;
            heads[r].color = new Color(0.35f, 1f, 0.45f, 1f);
            owned[r] = MakeUiText(rr, "Owned", new Vector2(300f, PaintRowH * 0.5f - 24f), new Vector2(420f, 38f), 24f, font, "");
            owned[r].alignment = TextAlignmentOptions.Right;
            owned[r].color = dim;
            for (int c = 0; c < cols; c++)
            {
                int slot = r * cols + c;
                Vector2 pos = new Vector2(cardX0 + c * PaintCardStep + 17f, PaintRowH * 0.5f - 124f);   // 줄 가운데 기준
                Image frame = MakeUiButton(rr, "Card_" + slot.ToString("00"), pos, new Vector2(PaintCardW, PaintCardH), font, "", 20f);
                frame.color = new Color(0.18f, 0.48f, 0.27f, 1f);
                Object.DestroyImmediate(frame.transform.Find("Label").gameObject);
                MakeUiBox(frame.rectTransform, "Back", Vector2.zero, new Vector2(PaintCardW - 6f, PaintCardH - 6f), new Color(0.06f, 0.16f, 0.09f, 1f));
                GameObject tg = new GameObject("Thumb", typeof(RectTransform));
                RectTransform tr = tg.GetComponent<RectTransform>();
                tr.SetParent(frame.rectTransform, false);
                tr.anchoredPosition = new Vector2(0f, 14f);
                tr.sizeDelta = new Vector2(200f, 112f);
                RawImage ri = tg.AddComponent<RawImage>();
                ri.material = cardMat;
                ri.raycastTarget = false;
                ri.uvRect = new Rect(0f, 0f, 1f, 1f);
                TextMeshProUGUI nm = MakeUiText(frame.rectTransform, "Name", new Vector2(0f, -58f), new Vector2(204f, 30f), 22f, font, "");
                nm.color = light;
                TextMeshProUGUI tag = MakeUiText(frame.rectTransform, "Tag", new Vector2(44f, 58f), new Vector2(118f, 28f), 20f, font, "");
                tag.alignment = TextAlignmentOptions.Right;
                tag.color = gold;
                if (udon != null) { UnityEditor.Events.UnityEventTools.AddStringPersistentListener(frame.GetComponent<Button>().onClick, udon.SendCustomEvent, "Card" + slot.ToString("00")); }
                // 끌기 흡수(내용 없는 ScrollRect — 아무것도 안 움직인다): 목록 ScrollRect가 끌기를 가져가면 클릭이 취소된다.
                // ClientSim은 끌기 문턱이 0픽셀이고 클릭 위치가 매 프레임 미세하게 흔들려 카드 클릭이 거의 안 먹었다(VR 레이저 흔들림도 같다).
                ScrollRect dragSink = frame.gameObject.AddComponent<ScrollRect>();
                dragSink.content = null;
                dragSink.horizontal = false;
                dragSink.vertical = false;
                dragSink.inertia = false;
                cards[slot] = frame.gameObject;
                frames[slot] = frame;
                thumbs[slot] = ri;
                names[slot] = nm;
                tags[slot] = tag;
                // 등급 점(왼쪽 위 — 레어 보라 · 레전드 금, 일반은 숨김. 색은 스크립트가)
                Image dot = MakeUiBox(frame.rectTransform, "TierDot", new Vector2(-88f, 56f), new Vector2(20f, 20f), Color.white);
                dot.sprite = knob;
                dot.gameObject.SetActive(false);
                dots[slot] = dot;
                // 잠금 자물쇠(오른쪽 위 — "LOCKED" 글자 대신, 2026-11-26). 교환할 만큼 마일리지가 있으면 금색(스크립트가)
                Image lk = MakeIcon(frame.rectTransform, "Lock", LoadIcon("lock"), new Vector2(86f, 56f), 26f);
                lk.raycastTarget = false;
                lk.gameObject.SetActive(false);
                locks[slot] = lk;
            }
        }
        // 스크롤바
        Image track = MakeUiBox(view, "Scrollbar", new Vector2(PaintListW * 0.5f - 16f, 0f), new Vector2(20f, PaintListH - 10f), new Color(0.35f, 1f, 0.45f, 0.12f));
        track.raycastTarget = true;
        GameObject areaGo = new GameObject("Sliding Area", typeof(RectTransform));
        RectTransform area = areaGo.GetComponent<RectTransform>();
        area.SetParent(track.rectTransform, false);
        area.anchorMin = Vector2.zero;
        area.anchorMax = Vector2.one;
        area.offsetMin = new Vector2(0f, 4f);
        area.offsetMax = new Vector2(0f, -4f);
        Image handle = MakeUiBox(area, "Handle", Vector2.zero, Vector2.zero, new Color(0.35f, 1f, 0.45f, 0.55f));
        handle.raycastTarget = true;
        handle.rectTransform.anchorMin = Vector2.zero;
        handle.rectTransform.anchorMax = Vector2.one;
        handle.rectTransform.offsetMin = Vector2.zero;
        handle.rectTransform.offsetMax = Vector2.zero;
        Scrollbar bar = track.gameObject.AddComponent<Scrollbar>();
        bar.handleRect = handle.rectTransform;
        bar.targetGraphic = handle;
        bar.direction = Scrollbar.Direction.BottomToTop;
        var barNav = bar.navigation;
        barNav.mode = Navigation.Mode.None;
        bar.navigation = barNav;
        scroll.content = content;
        scroll.viewport = port;
        scroll.verticalScrollbar = bar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

        // ── 아래 줄: 전체 보유 · 안내 · ▼ ▲
        picker.TotalText = MakeUiText(page, "PaintTotal", new Vector2(-560f, -467f), new Vector2(420f, 44f), 30f, font, "");
        picker.TotalText.alignment = TextAlignmentOptions.Left;
        picker.TotalText.color = new Color(0.35f, 1f, 0.45f, 1f);
        picker.MessageText = MakeUiText(page, "PaintMessage", new Vector2(-150f, -467f), new Vector2(400f, 44f), 24f, font, "");
        picker.MessageText.enableAutoSizing = true;
        picker.MessageText.fontSizeMin = 16f;
        picker.MessageText.fontSizeMax = 24f;
        // 보유만 필터(켜면 가진 도장만 — 색으로 켜짐 표시)
        Image filter = LocButton(MakeUiButton(page, "Btn_PaintOwnedOnly", new Vector2(145f, -467f), new Vector2(170f, 44f), font, "OWNED ONLY", 22f), "paint.filter.owned");
        picker.FilterButton = filter;
        Image down = MakeUiButton(page, "Btn_PaintDown", new Vector2(PaintListX + PaintListW * 0.5f - 120f, -467f), new Vector2(70f, 44f), font, "", 28f);
        MakeIcon(down.rectTransform, "Icon", LoadIcon("chevron_down"), Vector2.zero, 36f);
        Image up = MakeUiButton(page, "Btn_PaintUp", new Vector2(PaintListX + PaintListW * 0.5f - 42f, -467f), new Vector2(70f, 44f), font, "", 28f);
        MakeIcon(up.rectTransform, "Icon", LoadIcon("chevron_up"), Vector2.zero, 36f);
        if (udon != null)
        {
            UnityEditor.Events.UnityEventTools.AddStringPersistentListener(down.GetComponent<Button>().onClick, udon.SendCustomEvent, "ScrollDown");
            UnityEditor.Events.UnityEventTools.AddStringPersistentListener(up.GetComponent<Button>().onClick, udon.SendCustomEvent, "ScrollUp");
            UnityEditor.Events.UnityEventTools.AddStringPersistentListener(filter.GetComponent<Button>().onClick, udon.SendCustomEvent, "ToggleOwnedOnly");
        }

        // ── 오른쪽 '선택한 도장' 칸
        const float px = 600f;
        MakeUiBox(page, "PreviewFrame", new Vector2(px, PaintListY), new Vector2(370f, PaintListH), new Color(0.18f, 0.48f, 0.27f, 1f));
        MakeUiBox(page, "PreviewBack", new Vector2(px, PaintListY), new Vector2(366f, PaintListH - 4f), back);
        TextMeshProUGUI ptitle = LocLabel(MakeUiText(page, "PreviewTitle", new Vector2(px, 285f), new Vector2(340f, 40f), 28f, font, ""), "paint.selected");
        ptitle.color = dim;
        // 위 · 아래 평면도(카드와 같은 지도 — 가로:세로 1.6) + 그 밑에 옆모습(기체 왼쪽에서, 3:1 — 사용자 "선택창에 옆모습도 있으면 좋겠는데")
        MakeUiBox(page, "PreviewThumbFrame", new Vector2(px, 172f), new Vector2(292f, 184f), new Color(0.35f, 0.8f, 1f, 1f));
        GameObject pt = new GameObject("PreviewThumb", typeof(RectTransform));
        RectTransform ptr = pt.GetComponent<RectTransform>();
        ptr.SetParent(page, false);
        ptr.anchoredPosition = new Vector2(px, 172f);
        ptr.sizeDelta = new Vector2(288f, 180f);
        RawImage pri = pt.AddComponent<RawImage>();
        pri.material = cardMat;
        pri.raycastTarget = false;
        pri.uvRect = new Rect(-2f, 0f, 1f, 1f);
        picker.PreviewThumb = pri;
        MakeUiBox(page, "PreviewSideFrame", new Vector2(px, 18f), new Vector2(344f, 118f), new Color(0.35f, 0.8f, 1f, 1f));
        GameObject ps = new GameObject("PreviewSide", typeof(RectTransform));
        RectTransform psr = ps.GetComponent<RectTransform>();
        psr.SetParent(page, false);
        psr.anchoredPosition = new Vector2(px, 18f);
        psr.sizeDelta = new Vector2(340f, 114f);
        RawImage psi = ps.AddComponent<RawImage>();
        psi.material = ACO_PaintInstaller.EnsureCardSideMaterial();
        psi.raycastTarget = false;
        psi.uvRect = new Rect(-2f, 0f, 1f, 1f);
        picker.PreviewSide = psi;
        picker.PreviewName = MakeUiText(page, "PreviewName", new Vector2(px, -70f), new Vector2(340f, 46f), 34f, font, "");
        picker.PreviewName.color = light;
        picker.PreviewName.enableAutoSizing = true;
        picker.PreviewName.fontSizeMin = 22f;
        picker.PreviewName.fontSizeMax = 34f;
        picker.PreviewColor = MakeUiText(page, "PreviewColor", new Vector2(px, -108f), new Vector2(340f, 36f), 28f, font, "");
        picker.PreviewColor.color = dim;
        var sw = new Image[3];
        for (int i = 0; i < 3; i++)
        {
            MakeUiBox(page, "SwatchEdge_" + i, new Vector2(px - 70f + i * 70f, -148f), new Vector2(64f, 38f), new Color(0f, 0f, 0f, 0.6f));
            sw[i] = MakeUiBox(page, "Swatch_" + i, new Vector2(px - 70f + i * 70f, -148f), new Vector2(60f, 34f), Color.gray);
        }
        picker.PreviewSwatches = sw;
        picker.PreviewState = MakeUiText(page, "PreviewState", new Vector2(px, -195f), new Vector2(350f, 40f), 28f, font, "");
        picker.PreviewState.enableAutoSizing = true;
        picker.PreviewState.fontSizeMin = 18f;
        picker.PreviewState.fontSizeMax = 28f;
        picker.PreviewHint = MakeUiText(page, "PreviewHint", new Vector2(px, -228f), new Vector2(350f, 32f), 22f, font, "");
        picker.PreviewHint.color = dim;
        picker.PreviewHint.enableAutoSizing = true;
        picker.PreviewHint.fontSizeMin = 14f;
        picker.PreviewHint.fontSizeMax = 22f;
        Image equip = MakeUiButton(page, "Btn_PaintEquip", new Vector2(px, -290f), new Vector2(320f, 74f), font, "", 32f);
        picker.EquipLabel = equip.GetComponentInChildren<TextMeshProUGUI>(true);
        picker.EquipLabel.name = "EquipLabel";   // 스크립트가 쓴다(번역 라벨 아님)
        Image orig = LocButton(MakeUiButton(page, "Btn_PaintOriginal", new Vector2(px, -368f), new Vector2(320f, 64f), font, "", 28f), "paint.original");
        if (udon != null)
        {
            UnityEditor.Events.UnityEventTools.AddStringPersistentListener(equip.GetComponent<Button>().onClick, udon.SendCustomEvent, "Equip");
            UnityEditor.Events.UnityEventTools.AddStringPersistentListener(orig.GetComponent<Button>().onClick, udon.SendCustomEvent, "Original");
        }
        picker.EquippedText = MakeUiText(page, "PaintEquipped", new Vector2(px, -418f), new Vector2(350f, 30f), 21f, font, "");
        picker.EquippedText.color = dim;
        picker.EquippedText.enableAutoSizing = true;
        picker.EquippedText.fontSizeMin = 14f;
        picker.EquippedText.fontSizeMax = 21f;

        picker.Scroll = scroll;
        picker.Content = content;
        picker.Rows = rowRts;
        picker.RowHeaders = heads;
        picker.RowOwned = owned;
        picker.Cards = cards;
        picker.CardFrames = frames;
        picker.CardThumbs = thumbs;
        picker.CardNames = names;
        picker.CardTags = tags;
        picker.CardTierDots = dots;
        picker.CardLocks = locks;
        return picker;
    }
}
