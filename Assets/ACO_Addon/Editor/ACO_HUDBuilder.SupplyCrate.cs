using ACO;
using TMPro;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// 격납고 보급 상자(도장 가챠, 6-367) 프리팹: 펠리컨 케이스 모델(Models/SupplyCrate — Tools/aco_supply_crate_model.py) + ACO_SupplyCrate,
/// 안쪽 빛 · 상태등 머티리얼 · 미니 기체 자리(ModelRoot — 메시는 도장 설치가 씬에서 넣는다) · 이름표(상자 위) · 옆 단말(케이스 2단 더미 앞면 화면).
/// 뚜껑 · 걸쇠가 여는 방향은 모델을 돌려 보고 정한다(FBX 축 변환을 손으로 맞추지 않게).
public static partial class ACO_HUDBuilder
{
    public const string SupplyCratePrefabName = "ACO_SupplyCrate";
    private const string CrateModelPath = "Assets/ACO_Addon/Models/SupplyCrate/ACO_SupplyCrate.fbx";
    private const string CrateAlbedoPath = "Assets/ACO_Addon/Models/SupplyCrate/ACO_SupplyCrate_Albedo.png";
    private const string CrateMatPath = "Assets/ACO_Addon/Generated/ACO_SupplyCrate.mat";
    private const string CrateLampMatPath = "Assets/ACO_Addon/Generated/ACO_SupplyCrate_Lamp.mat";
    private const string KioskMatPath = "Assets/ACO_Addon/Generated/ACO_SupplyKiosk.mat";
    private const string CrateSfxDir = "Assets/ACO_Addon/Audio/SFX/";

    public static void CreateSupplyCratePrefab()
    {
        EnsureFolder("Assets/ACO_Addon", "Prefabs");
        EnsureFolder("Assets/ACO_Addon", "Generated");
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(CrateModelPath);
        if (font == null || fbx == null) { Debug.LogError($"[ACO] 보급 상자: 폰트 또는 모델이 없습니다({FontPath} · {CrateModelPath})."); return; }

        GameObject root = new GameObject(SupplyCratePrefabName);
        ACO_SupplyCrate crate = root.AddUdonSharpComponent<ACO_SupplyCrate>();
        var col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.375f, 0f);
        col.size = new Vector3(1.56f, 0.75f, 1.0f);

        // 모델 + 머티리얼
        var model = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
        model.name = "Crate";
        model.transform.SetParent(root.transform, false);
        Material body = CrateMaterial();
        Material lamp = CrateLampMaterial();
        foreach (MeshRenderer mr in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            mr.sharedMaterial = mr.name == "Lamp" ? lamp : body;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }
        crate.Lid = model.transform.Find("Lid");
        crate.Lamp = model.transform.Find("Lamp") ? model.transform.Find("Lamp").GetComponent<Renderer>() : null;
        string[] latchNames = { "LatchF1", "LatchF2", "LatchL", "LatchR" };
        var latches = new Transform[latchNames.Length];
        var opens = new Vector3[latchNames.Length];
        for (int i = 0; i < latchNames.Length; i++)
        {
            latches[i] = model.transform.Find(latchNames[i]);
            opens[i] = latches[i] ? PickOpen(root.transform, latches[i], 150f, false) : Vector3.zero;
        }
        crate.Latches = latches;
        crate.LatchOpenEuler = opens;
        crate.LidOpenEuler = crate.Lid ? PickOpen(root.transform, crate.Lid, 100f, true) : new Vector3(-100f, 0f, 0f);

        // 안쪽 빛(연출 중만 켠다)
        var lightGo = new GameObject("InnerLight");
        lightGo.transform.SetParent(root.transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 0.62f, 0f);
        Light l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = 3f;
        l.intensity = 0f;
        l.shadows = LightShadows.None;
        l.enabled = false;
        crate.InnerLight = l;

        // 미니 기체 자리(폼 아래에서 떠오른다 — 메시는 도장 설치가 씬에서 넣는다)
        var mroot = new GameObject("GachaModel");
        mroot.transform.SetParent(root.transform, false);
        mroot.transform.localPosition = new Vector3(0f, crate.ModelLowY, 0f);
        mroot.SetActive(false);
        crate.ModelRoot = mroot.transform;

        // 이름표(상자 위 — 연출 중 내 쪽을 본다)
        var banner = new GameObject("Banner");
        banner.transform.SetParent(root.transform, false);
        banner.transform.localPosition = new Vector3(0f, 2.0f, 0f);
        RectTransform bc = MakeUiPanel(banner.transform, 1600f, 400f);
        Image bbg = bc.Find("Background").GetComponent<Image>();
        bbg.color = new Color(0.02f, 0.05f, 0.03f, 0.75f);
        crate.BannerName = MakeUiText(bc, "Name", new Vector2(0f, 120f), new Vector2(1500f, 80f), 56f, font, "PILOT");
        crate.BannerName.color = new Color(0.85f, 1f, 0.88f, 1f);
        crate.BannerPaint = MakeUiText(bc, "Paint", new Vector2(0f, 10f), new Vector2(1500f, 110f), 76f, font, "PAINT");
        crate.BannerPaint.enableAutoSizing = true;
        crate.BannerPaint.fontSizeMin = 40f;
        crate.BannerPaint.fontSizeMax = 76f;
        crate.BannerResult = MakeUiText(bc, "Result", new Vector2(0f, -120f), new Vector2(1500f, 80f), 50f, font, "NEW PAINT!");
        crate.Banner = banner.transform;
        banner.SetActive(false);

        // 옆 단말: 같은 케이스 두 개를 쌓은 더미 앞면에 화면(사용자 "상자 여러 개 쌓아 두고 그 앞에 패널을 붙이는 것처럼")
        BuildCrateKiosk(root.transform, crate, font, fbx, body, lamp);

        // 소리(3D)
        var src = root.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.spatialBlend = 1f;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.minDistance = 2f;
        src.maxDistance = 20f;
        src.volume = 1f;   // 소리마다 음량은 ACO_SupplyCrate(*Volume)
        crate.Audio = src;
        crate.LatchClip = Sfx("ACO_Crate_Latch");
        crate.HissClip = Sfx("ACO_Crate_Unseal");   // 예전 ACO_Crate_Hiss(치익)는 거슬려서 바꿨다
        crate.LidOpenClip = Sfx("ACO_Crate_LidOpen");
        crate.LidCloseClip = Sfx("ACO_Crate_LidClose");
        crate.TickClip = Sfx("ACO_Crate_Tick");
        // 등급 3개(일반 · 레어 · 레전드) — 레전드는 가장 화려한 Reveal3
        crate.RevealClips = new[] { Sfx("ACO_Crate_Reveal0"), Sfx("ACO_Crate_Reveal1"), Sfx("ACO_Crate_Reveal3") };
        crate.Price = 20000;

        UdonSharpEditorUtility.CopyProxyToUdon(crate);
        PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{SupplyCratePrefabName}.prefab");
        Object.DestroyImmediate(root);
        ACO_PrefabVersions.Stamp(SupplyCratePrefabName);
        Debug.Log($"[ACO] 보급 상자 프리팹을 만들었습니다(뚜껑 열기 {crate.LidOpenEuler}, 걸쇠 {string.Join(" · ", System.Array.ConvertAll(opens, v => v.ToString("F0")))}).");
    }

    // 케이스 더미: 가챠 상자 오른쪽(+X)에 같은 모델 2단(움직이지 않는 장식 — 뚜껑이 뒤로 열리니 뒤가 아니라 옆). 위 케이스 앞면에 화면.
    private const float StackX = 1.72f, StackZ = -0.05f, CaseTop = 0.759f;

    private static void BuildCrateKiosk(Transform root, ACO_SupplyCrate crate, TMP_FontAsset font, GameObject fbx, Material body, Material lamp)
    {
        Material km = KioskMaterial();
        var kiosk = new GameObject("Terminal");
        kiosk.transform.SetParent(root, false);
        kiosk.transform.localPosition = new Vector3(StackX, 0f, StackZ);
        StackCase(kiosk.transform, fbx, body, lamp, "Case_Lower", new Vector3(0f, 0f, 0f), 0f);
        StackCase(kiosk.transform, fbx, body, lamp, "Case_Upper", new Vector3(0.03f, CaseTop, -0.02f), 2.5f);
        // 화면: 위 케이스 앞(걸쇠보다 앞) — 받침 두 개로 케이스에 붙인다, 위를 조금 뒤로 기울인다
        var screen = new GameObject("Screen");
        screen.transform.SetParent(kiosk.transform, false);
        screen.transform.localPosition = new Vector3(0.03f, CaseTop + 0.37f, 0.53f);
        screen.transform.localRotation = Quaternion.Euler(-8f, 0f, 0f);
        KioskBox(screen.transform, "Housing", new Vector3(0f, 0f, -0.025f), new Vector3(0.96f, 0.7f, 0.04f), km, false);
        foreach (float bx in new[] { -0.3f, 0.3f })
        {
            KioskBox(screen.transform, "Bracket", new Vector3(bx, 0f, -0.07f), new Vector3(0.08f, 0.12f, 0.07f), km, false);
        }
        RectTransform c = MakeUiPanel(screen.transform, 900f, 640f);
        c.localPosition = new Vector3(0f, 0f, 0.001f);
        // 불투명 바탕(패널 기본 바탕이 반투명이라 뒤 케이스 글씨 "PRESS & PULL…"이 비쳤다 — 2026-11-26)
        MakeUiBox(c, "Opaque", Vector2.zero, new Vector2(900f, 640f), new Color(0.02f, 0.06f, 0.035f, 1f)).raycastTarget = false;
        // v9(2026-11-26 사용자 "가챠 패널 디자인 개선"): 머리(제목 · 내 크레딧) → 확률 칩 → 보유 막대 · 등급별 보유 → 마일리지 막대 · 교환 눈금 → 최근 결과 카드(등급 띠 · [장착]) → 상태 → [뽑기 · 가격]
        Color dim = new Color(0.18f, 0.48f, 0.27f, 1f);
        Color gold = new Color(1f, 0.85f, 0.35f, 1f);
        Color barBack = new Color(0.05f, 0.12f, 0.07f, 1f);
        // 머리
        MakeIcon(c, "TitleIcon", LoadIcon("crate"), new Vector2(-405f, 280f), 50f).color = IconColor;
        TextMeshProUGUI title = LocLabel(MakeUiText(c, "Title", new Vector2(25f, 280f), new Vector2(810f, 56f), 34f, font, ""), "gacha.title");
        title.alignment = TextAlignmentOptions.Left;
        title.enableAutoSizing = true;
        title.fontSizeMin = 22f;
        title.fontSizeMax = 34f;
        MakeUiBox(c, "TitleLine", new Vector2(0f, 248f), new Vector2(860f, 3f), dim);
        // 내 크레딧을 크게(사용자 "퍼센트 표기는 빼고 보유금액을 크게" — 확률 칩 자리)
        MakeIcon(c, "CreditsIcon", LoadIcon("credits"), new Vector2(-395f, 204f), 56f).color = gold;
        crate.CreditsText = MakeUiText(c, "Credits", new Vector2(40f, 204f), new Vector2(790f, 66f), 46f, font, "");
        crate.CreditsText.alignment = TextAlignmentOptions.Left;
        crate.CreditsText.color = gold;
        crate.CreditsText.enableAutoSizing = true;
        crate.CreditsText.fontSizeMin = 26f;
        crate.CreditsText.fontSizeMax = 46f;
        // 등급 글자색(눈금 글자 — 일반 하늘 · 레어 보라 · 레전드 금). 확률 칩은 뺐다(2026-11-26 사용자)
        Color[] chipText = { new Color(0.70f, 0.90f, 1f, 1f), new Color(0.85f, 0.65f, 1f, 1f), new Color(1f, 0.85f, 0.40f, 1f) };
        // 보유
        MakeIcon(c, "OwnedIcon", LoadIcon("decal"), new Vector2(-405f, 152f), 36f).color = IconColor;
        crate.OwnedText = MakeUiText(c, "Owned", new Vector2(-80f, 152f), new Vector2(600f, 44f), 28f, font, "");
        crate.OwnedText.alignment = TextAlignmentOptions.Left;
        MakeUiBox(c, "OwnedBar", new Vector2(0f, 120f), new Vector2(860f, 12f), barBack);
        Image ownFill = MakeUiBox(c, "OwnedFill", new Vector2(-430f, 120f), new Vector2(860f, 12f), new Color(0.35f, 0.85f, 0.45f, 1f));
        ownFill.rectTransform.pivot = new Vector2(0f, 0.5f);
        ownFill.rectTransform.anchoredPosition = new Vector2(-430f, 120f);
        ownFill.rectTransform.localScale = new Vector3(0.0001f, 1f, 1f);
        crate.OwnedFill = ownFill.rectTransform;
        crate.TierOwnedText = MakeUiText(c, "TierOwned", new Vector2(0f, 92f), new Vector2(860f, 34f), 22f, font, "");
        crate.TierOwnedText.alignment = TextAlignmentOptions.Left;
        crate.TierOwnedText.color = new Color(0.75f, 0.9f, 0.8f, 1f);
        crate.TierOwnedText.enableAutoSizing = true;
        crate.TierOwnedText.fontSizeMin = 14f;
        crate.TierOwnedText.fontSizeMax = 22f;
        // 마일리지
        MakeIcon(c, "MilesIcon", LoadIcon("mileage"), new Vector2(-405f, 48f), 36f).color = IconColor;
        crate.MilesText = MakeUiText(c, "Miles", new Vector2(-80f, 48f), new Vector2(600f, 44f), 28f, font, "");
        crate.MilesText.alignment = TextAlignmentOptions.Left;
        crate.MilesText.enableAutoSizing = true;
        crate.MilesText.fontSizeMin = 18f;
        crate.MilesText.fontSizeMax = 28f;
        MakeUiBox(c, "MilesBar", new Vector2(0f, 16f), new Vector2(860f, 16f), barBack);
        Image fill = MakeUiBox(c, "MilesFill", new Vector2(-430f, 16f), new Vector2(860f, 16f), new Color(1f, 0.82f, 0.3f, 1f));
        fill.rectTransform.pivot = new Vector2(0f, 0.5f);
        fill.rectTransform.anchoredPosition = new Vector2(-430f, 16f);
        fill.rectTransform.localScale = new Vector3(0.0001f, 1f, 1f);
        crate.MilesFill = fill.rectTransform;
        // 눈금 10 · 20(일반 · 레어 교환), 막대 끝 40(레전드) — 아래에 "10 일반" 같은 글자
        var ticks = new TextMeshProUGUI[3];
        float[] tickAt = { 0.25f, 0.5f, 1f };
        for (int t = 0; t < 3; t++)
        {
            float x = -430f + 860f * tickAt[t];
            if (t < 2) { MakeUiBox(c, "MilesTick" + t, new Vector2(x, 16f), new Vector2(3f, 26f), new Color(0.9f, 1f, 0.92f, 0.85f)); }
            ticks[t] = MakeUiText(c, "MilesTickText" + t, new Vector2(t < 2 ? x : x - 110f, -12f), new Vector2(220f, 28f), 20f, font, "");
            ticks[t].alignment = t < 2 ? TextAlignmentOptions.Center : TextAlignmentOptions.Right;
            ticks[t].color = chipText[t];
            ticks[t].enableAutoSizing = true;
            ticks[t].fontSizeMin = 12f;
            ticks[t].fontSizeMax = 20f;
        }
        crate.MilesTickTexts = ticks;
        // 최근 결과 카드(왼쪽 등급 색 띠 · 제목 · 도장 이름 · 새 도장/중복 · [장착])
        MakeUiBox(c, "LastCardFrame", new Vector2(0f, -92f), new Vector2(860f, 104f), dim);
        MakeUiBox(c, "LastCard", new Vector2(0f, -92f), new Vector2(854f, 98f), new Color(0.04f, 0.10f, 0.06f, 1f));
        Image stripe = MakeUiBox(c, "LastStripe", new Vector2(-421f, -92f), new Vector2(12f, 98f), dim);
        crate.LastStripe = stripe;
        TextMeshProUGUI lastHead = LocLabel(MakeUiText(c, "LastHead", new Vector2(-140f, -58f), new Vector2(540f, 26f), 20f, font, ""), "gacha.lastdraw");
        lastHead.alignment = TextAlignmentOptions.Left;
        lastHead.color = new Color(0.6f, 0.8f, 0.65f, 1f);
        crate.LastText = MakeUiText(c, "LastDraw", new Vector2(-140f, -88f), new Vector2(540f, 36f), 28f, font, "—");
        crate.LastText.alignment = TextAlignmentOptions.Left;
        crate.LastText.color = gold;
        crate.LastText.enableAutoSizing = true;
        crate.LastText.fontSizeMin = 16f;
        crate.LastText.fontSizeMax = 28f;
        crate.ResultText = MakeUiText(c, "Result", new Vector2(-140f, -120f), new Vector2(540f, 30f), 22f, font, "");
        crate.ResultText.alignment = TextAlignmentOptions.Left;
        crate.ResultText.enableAutoSizing = true;
        crate.ResultText.fontSizeMin = 12f;
        crate.ResultText.fontSizeMax = 22f;
        Image equip = LocButton(MakeUiButton(c, "Equip", new Vector2(300f, -92f), new Vector2(220f, 76f), font, "EQUIP", 32f), "gacha.equip");
        WireEvent(equip.GetComponent<Button>(), crate, "EquipLast");
        AddButtonIcon(equip, LoadIcon("decal"), 44f, IconColor);
        crate.EquipButton = equip.gameObject;
        equip.gameObject.SetActive(false);
        // 상태 · [뽑기 · 가격]
        crate.StatusText = MakeUiText(c, "Status", new Vector2(0f, -176f), new Vector2(860f, 40f), 26f, font, "");
        crate.StatusText.enableAutoSizing = true;
        crate.StatusText.fontSizeMin = 16f;
        crate.StatusText.fontSizeMax = 26f;
        Image draw = LocButton(MakeUiButton(c, "Draw", new Vector2(0f, -256f), new Vector2(860f, 100f), font, "DRAW", 50f), "gacha.draw");
        WireEvent(draw.GetComponent<Button>(), crate, "Draw");
        AddButtonIcon(draw, LoadIcon("crate"), 64f, IconColor);
        crate.DrawButton = draw;
        crate.PriceText = MakeUiText(draw.rectTransform, "Price", new Vector2(270f, 0f), new Vector2(280f, 60f), 34f, font, "20,000 CR");
        crate.PriceText.alignment = TextAlignmentOptions.Right;
        crate.PriceText.color = gold;
        crate.PriceText.raycastTarget = false;
    }

    private static void StackCase(Transform parent, GameObject fbx, Material body, Material lamp, string name, Vector3 pos, float yaw)
    {
        var g = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        foreach (MeshRenderer mr in g.GetComponentsInChildren<MeshRenderer>(true)) { mr.sharedMaterial = mr.name == "Lamp" ? lamp : body; }
        AddCaseCollider(g);
    }

    /// 쌓아 둔 케이스 하나의 충돌 상자(케이스 루트 기준 — 씬에서 복사해 놓은 케이스에도 같은 것을 단다).
    public static void AddCaseCollider(GameObject caseRoot)
    {
        BoxCollider bc = caseRoot.GetComponent<BoxCollider>();
        if (bc == null) { bc = caseRoot.AddComponent<BoxCollider>(); }
        bc.center = new Vector3(0f, 0.38f, 0f);
        bc.size = new Vector3(1.56f, 0.76f, 1.0f);
    }

    private static GameObject KioskBox(Transform parent, string name, Vector3 pos, Vector3 size, Material m, bool collider)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = size;
        g.GetComponent<MeshRenderer>().sharedMaterial = m;
        if (!collider) { Object.DestroyImmediate(g.GetComponent<BoxCollider>()); }
        return g;
    }

    /// 여는 회전 고르기: 축(X · Y) × 부호 넷 중 — 뚜껑은 가장 높이 올라가는 쪽, 걸쇠는 상자 밖으로 가장 많이 나가는 쪽.
    private static Vector3 PickOpen(Transform root, Transform part, float angle, bool lid)
    {
        Renderer r = part.GetComponent<Renderer>();
        Quaternion baseRot = part.localRotation;
        Vector3 c0 = r ? r.bounds.center : part.position;
        Vector3 outDir = c0 - root.position;
        outDir.y = 0f;
        outDir = outDir.sqrMagnitude > 1e-6f ? outDir.normalized : Vector3.forward;
        Vector3[] cands = { new Vector3(angle, 0f, 0f), new Vector3(-angle, 0f, 0f), new Vector3(0f, angle, 0f), new Vector3(0f, -angle, 0f) };
        Vector3 best = cands[0];
        float bestScore = float.MinValue;
        foreach (Vector3 e in cands)
        {
            part.localRotation = baseRot * Quaternion.Euler(e);
            Vector3 c1 = r ? r.bounds.center : part.position;
            Vector3 d = c1 - c0;
            float score = lid ? d.y : Vector3.Dot(d, outDir) - Mathf.Abs(Vector3.Dot(d, Vector3.Cross(Vector3.up, outDir)));
            if (score > bestScore) { bestScore = score; best = e; }
        }
        part.localRotation = baseRot;
        return best;
    }

    private static AudioClip Sfx(string name)
    {
        foreach (string ext in new[] { ".wav", ".ogg", ".mp3" })
        {
            AudioClip c = AssetDatabase.LoadAssetAtPath<AudioClip>(CrateSfxDir + name + ext);
            if (c != null) { return c; }
        }
        return null;
    }

    private static Material CrateMaterial()
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(CrateMatPath);
        if (m == null) { m = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(m, CrateMatPath); }
        m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(CrateAlbedoPath));
        m.color = Color.white;
        m.SetFloat("_Glossiness", 0.32f);
        m.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Material CrateLampMaterial()
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(CrateLampMatPath);
        if (m == null) { m = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(m, CrateLampMatPath); }
        m.color = new Color(0.85f, 0.9f, 0.88f, 1f);
        m.SetFloat("_Glossiness", 0.8f);
        m.EnableKeyword("_EMISSION");
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        m.SetColor("_EmissionColor", new Color(0.15f, 0.35f, 0.2f, 1f));
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Material KioskMaterial()
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(KioskMatPath);
        if (m == null) { m = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(m, KioskMatPath); }
        m.color = new Color(0.12f, 0.13f, 0.14f, 1f);
        m.SetFloat("_Glossiness", 0.35f);
        m.SetFloat("_Metallic", 0.4f);
        EditorUtility.SetDirty(m);
        return m;
    }
}
