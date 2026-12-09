using TMPro;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using VRC.Economy;
using ACO;

/// 후원 자판기 화면(6-451): 복도 자판기(Int_Vending — 함내 격실 메시 안)의 화면 자리에 겹치는 캔버스 셋. 루트 = 자판기 원점(바닥 가운데, 벽면), 앞면 = 루트 +Z.
///  - 큰 화면(0.51 × 0.98m): 제목 띠 · 탭 [음료] [후원자](6-452 — 처음은 음료, ACO_HUDBuilder.Drinks.cs).
///    후원자 탭 = 안내 · 상태 줄(후원자 수 / 감사 / 불러오는 중) · 후원자 이름 스크롤(끌기 · 스크롤바 · ▲▼).
///  - 표시창(0.13 × 0.12m): 후원자 수. 빨간 버튼(지름 0.12m): 보이지 않는 단추 + 버튼 위 글자 — 누르면 스토어 리스팅.
///  - 자리 값은 Tools/aco_interior_models.py vending()의 캔버스 자리(큰 화면 F-0.0205 · 표시창 F+0.0035 · 빨간 버튼 꼭대기 F+0.025, F = 0.46)와 같다.
/// 스크립트가 쓰는 글자는 오브젝트 이름이 번역 키가 아니다(Bake 라벨 번역에 걸리지 않게).
public partial class ACO_HUDBuilder
{
    public const string SupporterBoardPrefabName = "ACO_SupporterBoard";
    public const string SupporterProductPath = "Assets/UdonProducts/Guardian Angel.asset";   // UdonProducts Manager 기본 가져오기 폴더
    public const string SupporterProductId = "prod_0981b261-c479-4cb2-9eba-4bf1aa99c51e";
    public const string SupporterListingId = "prod_517f8e5d-ad89-4129-a1ee-81f8b922ab8a";
    private const float SupUnit = 0.0005f;          // 캔버스 1단위 = 0.5mm
    private const float VendFront = 0.46f;          // 자판기 문 앞면(벽에서)
    private static readonly Vector3 SupScreenPos = new Vector3(-0.115f, 1.09f, VendFront - 0.0205f + 0.001f);
    private static readonly Vector2 SupScreenSize = new Vector2(1020f, 1960f);
    private static readonly Vector3 SupLcdPos = new Vector3(0.29f, 1.49f, VendFront + 0.0035f + 0.001f);
    private static readonly Vector2 SupLcdSize = new Vector2(260f, 240f);
    private static readonly Vector3 SupButtonPos = new Vector3(0.29f, 0.92f, VendFront + 0.025f + 0.0015f);
    private static readonly Color SupPearl = new Color(1f, 0.949f, 0.8f, 1f);

    /// 후원 상품 에셋(VRChat 상품을 가리키는 ID). 없으면 만든다 — UdonProducts Manager로 가져온 것과 같은 자리 · 같은 ID.
    public static UdonProduct SupporterProduct()
    {
        UdonProduct p = AssetDatabase.LoadAssetAtPath<UdonProduct>(SupporterProductPath);
        if (p != null) { return p; }
        foreach (string g in AssetDatabase.FindAssets("t:UdonProduct"))
        {
            UdonProduct q = AssetDatabase.LoadAssetAtPath<UdonProduct>(AssetDatabase.GUIDToAssetPath(g));
            if (q != null && q.ID == SupporterProductId) { return q; }
        }
        EnsureFolder("Assets", "UdonProducts");
        p = ScriptableObject.CreateInstance<UdonProduct>();
        p.ID = SupporterProductId;
        p.Name = "Guardian Angel";
        AssetDatabase.CreateAsset(p, SupporterProductPath);
        AssetDatabase.SaveAssets();
        Debug.Log($"[ACO] 후원 상품 에셋을 만들었습니다: {SupporterProductPath} (ID {SupporterProductId})");
        return p;
    }

    public static void CreateSupporterBoardPrefab()
    {
        EnsureFolder("Assets/ACO_Addon", "Prefabs");
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        TMP_FontAsset digits = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FlightFontPath);
        if (font == null) { Debug.LogError($"[ACO] TMP 폰트를 찾지 못했습니다: {FontPath}"); return; }
        if (digits == null) { digits = font; }

        GameObject root = new GameObject(SupporterBoardPrefabName);
        ACO_SupporterBoard board = root.AddUdonSharpComponent<ACO_SupporterBoard>();
        board.Product = SupporterProduct();
        board.ListingId = SupporterListingId;

        // ── 큰 화면 ──
        RectTransform scr = SupCanvas(root.transform, "Screen", SupScreenPos, SupScreenSize, new Color(0.01f, 0.016f, 0.035f, 1f));
        RectTransform screenRoot = scr;
        float W = SupScreenSize.x, H = SupScreenSize.y;
        Color frame = new Color(0.2f, 0.32f, 0.55f, 1f);
        MakeUiBox(scr, "Band_T", new Vector2(0f, H * 0.5f - 120f), new Vector2(W, 240f), new Color(0.035f, 0.07f, 0.19f, 1f));
        MakeUiBox(scr, "Band_Line", new Vector2(0f, H * 0.5f - 243f), new Vector2(W, 6f), new Color(1f, 0.62f, 0.15f, 1f));
        // 제목: 음료 탭 = ACO SUPPLY, 후원자 탭 = 날개 아이콘 + 후원자
        RectTransform supTitle = SupGroup(scr, "SupportersTitle");
        for (int s = -1; s <= 1; s += 2)
        {
            Image ic = MakeIcon(supTitle, s < 0 ? "Icon_L" : "Icon_R", LoadIcon("rec_supporter"), new Vector2(s * 400f, H * 0.5f - 120f), 120f);
            ic.color = SupPearl;
        }
        TextMeshProUGUI title = LocLabel(MakeUiText(supTitle, "Title", new Vector2(0f, H * 0.5f - 120f), new Vector2(660f, 130f), 72f, font, ""), "supporter.title");
        title.color = SupPearl;
        RectTransform drinkTitle = SupGroup(scr, "DrinksTitle");
        TextMeshProUGUI supply = MakeUiText(drinkTitle, "Supply", new Vector2(0f, H * 0.5f - 120f), new Vector2(900f, 140f), 92f, font, "ACO SUPPLY");
        supply.fontStyle = FontStyles.Bold;
        supply.characterSpacing = 8f;
        supply.color = new Color(1f, 0.85f, 0.45f, 1f);
        supTitle.gameObject.SetActive(false);
        board.SupportersTitle = supTitle.gameObject;
        board.DrinksTitle = drinkTitle.gameObject;

        // 탭
        string[] tabKeys = { "drinks.tab", "supporter.tab" };
        for (int t = 0; t < 2; t++)
        {
            Image tab = MakeUiButton(scr, t == 0 ? "Tab_Drinks" : "Tab_Supporters", new Vector2(t == 0 ? -245f : 245f, H * 0.5f - 300f), new Vector2(470f, 100f), font, "", 46f);
            tab.color = t == 0 ? new Color(0.16f, 0.32f, 0.7f, 1f) : new Color(0.05f, 0.09f, 0.2f, 1f);
            TextMeshProUGUI tl = LocLabel(tab.GetComponentInChildren<TextMeshProUGUI>(true), tabKeys[t]);
            tl.color = new Color(0.9f, 0.95f, 1f, 1f);
            tl.fontStyle = FontStyles.Bold;
            ACO_SupporterButton tb = tab.gameObject.AddUdonSharpComponent<ACO_SupporterButton>();
            tb.Board = board;
            tb.Index = t == 0 ? -3 : -4;
            WireClick(tab.GetComponent<Button>(), tb);
            if (t == 0) { board.TabDrinks = tab; } else { board.TabSupporters = tab; }
        }
        RectTransform drinkPage = SupGroup(scr, "DrinksPage");
        board.Drinks = BuildSupplyDrinks(root.transform, drinkPage, board, font, digits, H);
        board.DrinksPage = drinkPage.gameObject;
        RectTransform supPage = SupGroup(scr, "SupportersPage");
        supPage.gameObject.SetActive(false);
        board.SupportersPage = supPage.gameObject;
        const float S = 110f;   // 탭 줄만큼 아래로
        scr = supPage;

        TextMeshProUGUI info = LocLabel(MakeUiText(scr, "Info", new Vector2(0f, H * 0.5f - 400f - S), new Vector2(940f, 260f), 32f, font, ""), "supporter.info");
        info.enableWordWrapping = true;
        info.alignment = TextAlignmentOptions.Center;
        info.color = new Color(0.78f, 0.86f, 0.95f, 1f);
        info.fontSizeMin = 22f;
        MakeUiBox(scr, "Divider", new Vector2(0f, H * 0.5f - 548f - S), new Vector2(940f, 4f), frame);
        TextMeshProUGUI status = MakeUiText(scr, "Status", new Vector2(0f, H * 0.5f - 610f - S), new Vector2(960f, 90f), 44f, font, "-");
        status.enableAutoSizing = true;
        status.fontSizeMax = 44f;
        status.fontSizeMin = 24f;
        status.color = new Color(1f, 0.78f, 0.3f, 1f);
        board.StatusText = status;

        // 이름 목록: 위 H/2-670 ~ 아래 -H/2+120, 오른쪽 40은 스크롤바
        float top = H * 0.5f - 670f - S, bottom = -H * 0.5f + 120f;
        float listH = top - bottom;
        GameObject viewGo = new GameObject("ScrollView", typeof(RectTransform));
        RectTransform view = viewGo.GetComponent<RectTransform>();
        view.SetParent(scr, false);
        view.anchoredPosition = new Vector2(0f, (top + bottom) * 0.5f);
        view.sizeDelta = new Vector2(960f, listH);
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
        port.offsetMax = new Vector2(-40f, 0f);
        portGo.AddComponent<RectMask2D>();
        Image catcher = portGo.AddComponent<Image>();   // 빈 곳을 잡아도 끌린다
        catcher.color = new Color(0f, 0f, 0f, 0f);
        GameObject contentGo = new GameObject("Content", typeof(RectTransform));
        RectTransform content = contentGo.GetComponent<RectTransform>();
        content.SetParent(port, false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = new Vector2(0f, -listH);
        content.offsetMax = Vector2.zero;
        VerticalLayoutGroup layout = contentGo.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(10, 10, 16, 24);
        layout.childControlHeight = true;
        layout.childControlWidth = true;
        layout.childForceExpandHeight = false;
        layout.childForceExpandWidth = true;
        ContentSizeFitter fit = contentGo.AddComponent<ContentSizeFitter>();
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        fit.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        TextMeshProUGUI names = MakeUiText(content, "Names", Vector2.zero, new Vector2(900f, 60f), 42f, font, "");
        names.alignment = TextAlignmentOptions.Top;
        names.enableWordWrapping = true;
        names.overflowMode = TextOverflowModes.Overflow;
        names.lineSpacing = 18f;
        names.color = new Color(0.92f, 0.95f, 1f, 1f);
        board.NamesText = names;

        Image track = MakeUiBox(view, "Scrollbar", new Vector2(960f * 0.5f - 15f, 0f), new Vector2(30f, listH), new Color(0.5f, 0.7f, 1f, 0.12f));
        track.raycastTarget = true;
        GameObject areaGo = new GameObject("Sliding Area", typeof(RectTransform));
        RectTransform area = areaGo.GetComponent<RectTransform>();
        area.SetParent(track.rectTransform, false);
        area.anchorMin = Vector2.zero;
        area.anchorMax = Vector2.one;
        area.offsetMin = new Vector2(0f, 6f);
        area.offsetMax = new Vector2(0f, -6f);
        Image handle = MakeUiBox(area, "Handle", Vector2.zero, Vector2.zero, new Color(0.5f, 0.7f, 1f, 0.55f));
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
        board.Scroll = scroll;
        board.Viewport = port;
        board.Content = content;

        string[] chev = { "chevron_up", "chevron_down" };
        for (int i = 0; i < 2; i++)
        {
            Image img = MakeUiButton(scr, i == 0 ? "Btn_Up" : "Btn_Down", new Vector2(i == 0 ? -170f : 170f, -H * 0.5f + 60f), new Vector2(300f, 84f), font, "", 60f);
            img.color = new Color(0.06f, 0.14f, 0.34f, 1f);
            MakeIcon(img.rectTransform, "Icon", LoadIcon(chev[i]), Vector2.zero, 64f).color = new Color(0.75f, 0.85f, 1f, 1f);
            ACO_SupporterButton b = img.gameObject.AddUdonSharpComponent<ACO_SupporterButton>();
            b.Board = board;
            b.Index = i == 0 ? -1 : -2;
            WireClick(img.GetComponent<Button>(), b);
        }

        // ── LED 점 무늬(6-456): 큰 화면 맨 위에 덮는다(누르기는 그대로) ──
        SupLedGrid(screenRoot, W, H);

        // ── 표시창(후원자 수) ──
        RectTransform lcd = SupCanvas(root.transform, "Display", SupLcdPos, SupLcdSize, new Color(0.02f, 0.06f, 0.035f, 1f));
        TextMeshProUGUI lcdLab = LocLabel(MakeUiText(lcd, "Label", new Vector2(0f, 82f), new Vector2(240f, 50f), 26f, font, ""), "supporter.lcd");
        lcdLab.color = new Color(0.35f, 0.85f, 0.5f, 1f);
        TextMeshProUGUI count = MakeUiText(lcd, "Count", new Vector2(0f, -22f), new Vector2(240f, 150f), 120f, digits, "--");
        count.enableAutoSizing = true;
        count.fontSizeMax = 120f;
        count.fontSizeMin = 50f;
        count.color = new Color(0.45f, 1f, 0.6f, 1f);
        board.CountText = count;
        SupLedGrid(lcd, SupLcdSize.x, SupLcdSize.y);

        // ── 빨간 버튼(보이지 않는 단추 + 버튼 위 글자) ──
        RectTransform btnCanvas = SupCanvas(root.transform, "BuyButton", SupButtonPos, new Vector2(240f, 240f), new Color(0f, 0f, 0f, 0f));
        Image buy = MakeUiButton(btnCanvas, "Btn_Buy", Vector2.zero, new Vector2(240f, 240f), font, "", 40f);
        buy.color = new Color(1f, 1f, 1f, 0f);
        TextMeshProUGUI buyLab = buy.GetComponentInChildren<TextMeshProUGUI>(true);
        buyLab.rectTransform.offsetMin = new Vector2(30f, 70f);
        buyLab.rectTransform.offsetMax = new Vector2(-30f, -70f);
        LocLabel(buyLab, "supporter.buy");
        buyLab.color = new Color(1f, 0.96f, 0.92f, 1f);
        buyLab.fontStyle = FontStyles.Bold;
        buyLab.fontSizeMin = 20f;
        ACO_SupporterButton buyBtn = buy.gameObject.AddUdonSharpComponent<ACO_SupporterButton>();
        buyBtn.Board = board;
        buyBtn.Index = 0;
        WireClick(buy.GetComponent<Button>(), buyBtn);
        board.BuyButton = btnCanvas.parent.gameObject;

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{SupporterBoardPrefabName}.prefab");
        ACO_PrefabVersions.Stamp(SupporterBoardPrefabName);
        ACO_PrefabBuilder.DestroyAfterSetup(root);
        AssetDatabase.SaveAssets();
        Debug.Log($"[ACO] 후원 자판기 화면 프리팹을 만들었습니다: {AssetDatabase.GetAssetPath(prefab)} — Setup Check가 복도 자판기에 놓습니다.");
    }

    /// 루트 아래 빈 오브젝트(자리) + 캔버스(앞면 = +Z, 1단위 = SupUnit).
    /// 화면 캔버스 맨 위 LED 점 무늬 판(ACO/UiLedGrid, 점 간격 5 = 캔버스 단위). 캔버스 크기마다 머티리얼 하나.
    /// 4 · 밝기 0.72/0.2는 너무 고와서 LED처럼 안 보였다(2026-12-09 렌더) → 5 · 0.82/0.1 · 반지름 0.42(멀리서 평균 밝기 ≈ 1).
    private static void SupLedGrid(RectTransform canvas, float w, float h)
    {
        const float pitch = 5f;
        EnsureFolder("Assets/ACO_Addon", "Generated");
        string path = $"{GeneratedDir}/ACO_UiLedGrid_{Mathf.RoundToInt(w)}x{Mathf.RoundToInt(h)}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("ACO/UiLedGrid")) { name = System.IO.Path.GetFileNameWithoutExtension(path) };
            AssetDatabase.CreateAsset(m, path);
        }
        m.shader = Shader.Find("ACO/UiLedGrid");
        m.SetFloat("_Cols", Mathf.Round(w / pitch));
        m.SetFloat("_Rows", Mathf.Round(h / pitch));
        m.SetFloat("_Dot", 0.82f);
        m.SetFloat("_Gap", 0.1f);
        m.SetFloat("_Radius", 0.42f);
        EditorUtility.SetDirty(m);
        Image led = MakeUiBox(canvas, "LedGrid", Vector2.zero, new Vector2(w, h), Color.white);
        led.material = m;
        led.raycastTarget = false;
        led.transform.SetAsLastSibling();
    }

    private static RectTransform SupCanvas(Transform root, string name, Vector3 pos, Vector2 size, Color bg)
    {
        var holder = new GameObject(name);
        holder.transform.SetParent(root, false);
        holder.transform.localPosition = pos;
        RectTransform c = MakeUiPanel(holder.transform, size.x, size.y);
        c.localScale = Vector3.one * SupUnit;
        Image back = c.Find("Background").GetComponent<Image>();
        back.color = bg;
        if (bg.a <= 0f) { back.enabled = false; }
        return c;
    }
}
