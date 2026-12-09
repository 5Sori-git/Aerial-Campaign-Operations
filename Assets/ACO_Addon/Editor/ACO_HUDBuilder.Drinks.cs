using TMPro;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using ACO;

/// 자판기 음료(6-452): 후원 자판기 프리팹(ACO_SupporterBoard) 안의 [음료] 탭 화면과 캔 12개.
///  - 화면: 상태 줄 · 상품 카드 3장(캔 그림 · 이름 · 설명 · 값 · 남은 수 칸 · [구매] · 매진 도장) · 내 CR · 안내.
///  - 캔: 상품마다 4개(캔 i의 상품 = i / 4). VRCPickup + VRCObjectSync + Rigidbody, 픽업 층, 모델 셋(캔 · 찌그러진 캔 · MMP 탄두)은 처음에 숨김(재고).
///  - 배출구 칸 3개는 Tools/aco_interior_models.py vending()의 배출구(BAY x -0.37~0.14, 미끄럼판 높이 0.19, 문 앞면 0.46) 안에 캔을 눕힌 자리.
///  - 모델 · 라벨 · 아이콘은 Tools/aco_drink_can.py(Models/Drinks), 효과음은 Audio/SFX/ACO_Drink_*.mp3(ElevenLabs — 커밋하지 않는다).
public partial class ACO_HUDBuilder
{
    private const string DrinkDir = "Assets/ACO_Addon/Models/Drinks";
    private const string DrinkFbx = DrinkDir + "/ACO_DrinkCan.fbx";
    private const string DrinkSfxDir = "Assets/ACO_Addon/Audio/SFX";
    private const string DrinkMmpFbx = "Assets/ACO_Addon/Models/MMP/ACO_MMP_Missile.fbx";
    private const string DrinkMmpMat = "Assets/ACO_Addon/Generated/ACO_MMP_Missile.mat";
    private static readonly string[] DrinkNames = { "ACO LAGER", "AFTERBURNER", "ICE COLD" };
    private static readonly Color[] DrinkAccent =
    {
        new Color(0.93f, 0.74f, 0.27f, 1f),
        new Color(1f, 0.5f, 0.12f, 1f),
        new Color(0.45f, 0.85f, 1f, 1f),
    };
    private static readonly float[] DrinkTrayX = { -0.29f, -0.115f, 0.06f };   // 배출구 칸 가운데(자판기 로컬 x)
    private const float DrinkCanLen = 0.122f;
    private const float DrinkCanR = 0.033f;
    private const float DrinkLidY = 0.1194f;     // 뚜껑 판 높이(aco_drink_can.py LID_Y)
    private const float DrinkHingeZ = 0.0050f;   // 구멍 덮개 경첩(HINGE_Z)

    /// [음료] 탭 화면(page = 큰 화면 캔버스 안의 꽉 찬 묶음)과 캔들. 반환 = 음료 스크립트(루트 아래 "Drinks" 오브젝트 — 보드와 다른 오브젝트).
    private static ACO_VendingDrinks BuildSupplyDrinks(Transform root, RectTransform page, ACO_SupporterBoard board, TMP_FontAsset font, TMP_FontAsset digits, float H)
    {
        GameObject go = new GameObject("Drinks");
        go.transform.SetParent(root, false);
        ACO_VendingDrinks d = go.AddUdonSharpComponent<ACO_VendingDrinks>();
        d.Board = board;

        // ── 화면 ──
        float top = H * 0.5f - 360f;
        TextMeshProUGUI status = MakeUiText(page, "DrinkStatus", new Vector2(0f, top - 45f), new Vector2(960f, 80f), 44f, font, "-");
        status.enableAutoSizing = true;
        status.fontSizeMax = 44f;
        status.fontSizeMin = 24f;
        status.color = new Color(1f, 0.78f, 0.3f, 1f);
        status.raycastTarget = false;
        d.StatusText = status;

        int n = ACO_VendingDrinks.PRODUCTS, k = ACO_VendingDrinks.STOCK;
        d.PriceTexts = new TextMeshProUGUI[n];
        d.StockTexts = new TextMeshProUGUI[n];
        d.BuyLabels = new TextMeshProUGUI[n];
        d.BuyImages = new Image[n];
        d.BuyColors = (Color[])DrinkAccent.Clone();
        d.SoldOut = new GameObject[n];
        d.Pips = new Image[n * k];
        for (int p = 0; p < n; p++)
        {
            Vector2 c = new Vector2(0f, top - 290f - p * 410f);
            // LED 판 느낌(6-456): 거의 검은 카드 + 상품 색 테두리 빛줄
            Image card = MakeUiBox(page, "Card_" + p, c, new Vector2(960f, 400f), new Color(0.018f, 0.022f, 0.03f, 1f));
            RectTransform cr = card.rectTransform;
            Color edge = new Color(DrinkAccent[p].r, DrinkAccent[p].g, DrinkAccent[p].b, 0.55f);
            MakeUiBox(cr, "Edge_T", new Vector2(0f, 198f), new Vector2(960f, 4f), edge);
            MakeUiBox(cr, "Edge_B", new Vector2(0f, -198f), new Vector2(960f, 4f), edge);
            MakeUiBox(cr, "Edge_R", new Vector2(478f, 0f), new Vector2(4f, 400f), edge);
            MakeUiBox(cr, "Accent", new Vector2(-474f, 0f), new Vector2(12f, 400f), DrinkAccent[p]);
            Image icon = MakeIcon(cr, "Can", LoadDrinkSprite($"{DrinkDir}/ACO_DrinkIcon_{p}.png"), new Vector2(-350f, 0f), 330f);
            icon.rectTransform.sizeDelta = new Vector2(230f, 345f);
            icon.color = Color.white;
            TextMeshProUGUI name = MakeUiText(cr, "Name", new Vector2(30f, 125f), new Vector2(520f, 80f), 60f, font, DrinkNames[p]);
            name.alignment = TextAlignmentOptions.MidlineLeft;
            name.fontStyle = FontStyles.Bold;
            name.color = DrinkAccent[p];
            name.raycastTarget = false;
            TextMeshProUGUI desc = LocLabel(MakeUiText(cr, "Desc", new Vector2(30f, 55f), new Vector2(520f, 56f), 34f, font, ""), "drinks.desc." + p);
            desc.alignment = TextAlignmentOptions.MidlineLeft;
            desc.color = new Color(0.75f, 0.82f, 0.92f, 1f);
            desc.raycastTarget = false;
            // 효과 한 줄(6-455) — 재고 칸 아래
            TextMeshProUGUI eff = LocLabel(MakeUiText(cr, "Effect", new Vector2(0f, -168f), new Vector2(470f, 44f), 28f, font, ""), "drinks.effect." + p);
            eff.alignment = TextAlignmentOptions.MidlineLeft;
            eff.color = DrinkAccent[p];
            eff.raycastTarget = false;
            TextMeshProUGUI price = MakeUiText(cr, "Price", new Vector2(30f, -25f), new Vector2(520f, 70f), 50f, font, "-");
            price.alignment = TextAlignmentOptions.MidlineLeft;
            price.color = new Color(1f, 0.86f, 0.55f, 1f);   // LED 호박색 숫자
            price.raycastTarget = false;
            d.PriceTexts[p] = price;
            for (int j = 0; j < k; j++)
            {
                d.Pips[p * k + j] = MakeUiBox(cr, "Pip_" + j, new Vector2(-205f + j * 52f, -115f), new Vector2(40f, 40f), new Color(0.45f, 1f, 0.6f, 1f));
            }
            TextMeshProUGUI stock = MakeUiText(cr, "Stock", new Vector2(110f, -115f), new Vector2(220f, 50f), 30f, font, "-");
            stock.alignment = TextAlignmentOptions.MidlineLeft;
            stock.color = new Color(0.6f, 0.75f, 0.68f, 1f);
            stock.raycastTarget = false;
            d.StockTexts[p] = stock;
            // [구매] = 자판기 몸체의 빨간 SUPPORT 버튼 같은 둥근 불 들어오는 버튼(6-456): 금속 테 · 빛나는 면(상품 색) · 위쪽 반사광
            Sprite knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            Vector2 bc = new Vector2(345f, -30f);
            Image glow = MakeUiBox(cr, "Btn_Glow", bc, new Vector2(214f, 214f), new Color(DrinkAccent[p].r, DrinkAccent[p].g, DrinkAccent[p].b, 0.18f));
            glow.sprite = knob;
            Image bezel = MakeUiBox(cr, "Btn_Bezel", bc, new Vector2(184f, 184f), new Color(0.46f, 0.48f, 0.52f, 1f));
            bezel.sprite = knob;
            Image bezelIn = MakeUiBox(cr, "Btn_BezelIn", bc, new Vector2(166f, 166f), new Color(0.08f, 0.085f, 0.1f, 1f));
            bezelIn.sprite = knob;
            Image buy = MakeUiButton(cr, "Btn_Buy", bc, new Vector2(150f, 150f), font, "", 46f);
            buy.sprite = knob;
            buy.color = DrinkAccent[p];
            Image shine = MakeUiBox(buy.rectTransform, "Shine", new Vector2(0f, 38f), new Vector2(92f, 44f), new Color(1f, 1f, 1f, 0.28f));
            shine.sprite = knob;
            shine.transform.SetAsFirstSibling();
            TextMeshProUGUI buyLab = buy.GetComponentInChildren<TextMeshProUGUI>(true);
            buyLab.name = "BuyLabel";
            buyLab.text = "BUY";
            buyLab.fontStyle = FontStyles.Bold;
            buyLab.color = new Color(0.05f, 0.05f, 0.07f, 1f);
            buyLab.enableAutoSizing = true;
            buyLab.fontSizeMax = 46f;
            buyLab.fontSizeMin = 26f;
            d.BuyLabels[p] = buyLab;
            d.BuyImages[p] = buy;
            ACO_SupporterButton bb = buy.gameObject.AddUdonSharpComponent<ACO_SupporterButton>();
            bb.Board = board;
            bb.Index = 10 + p;
            WireClick(buy.GetComponent<Button>(), bb);
            // 매진: 카드를 어둡게 덮고 빨간 도장(누르는 건 막지 않는다 — [구매]가 거절음을 낸다)
            GameObject sold = new GameObject("SoldOut", typeof(RectTransform));
            RectTransform sr = sold.GetComponent<RectTransform>();
            sr.SetParent(cr, false);
            sr.anchorMin = Vector2.zero;
            sr.anchorMax = Vector2.one;
            sr.offsetMin = Vector2.zero;
            sr.offsetMax = Vector2.zero;
            MakeUiBox(sr, "Shade", Vector2.zero, new Vector2(960f, 400f), new Color(0f, 0f, 0f, 0.55f));
            Image stamp = MakeUiBox(sr, "Stamp", new Vector2(-60f, 0f), new Vector2(460f, 170f), new Color(0.85f, 0.1f, 0.08f, 0.9f));
            stamp.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 10f);
            MakeUiBox(stamp.rectTransform, "Inner", Vector2.zero, new Vector2(430f, 140f), new Color(0.2f, 0.02f, 0.02f, 0.92f));
            TextMeshProUGUI st = LocLabel(MakeUiText(stamp.rectTransform, "Text", Vector2.zero, new Vector2(420f, 130f), 96f, font, ""), "drinks.soldout");
            st.fontStyle = FontStyles.Bold;
            st.color = new Color(1f, 0.3f, 0.25f, 1f);
            st.raycastTarget = false;
            sold.SetActive(false);
            d.SoldOut[p] = sold;
        }
        TextMeshProUGUI wallet = MakeUiText(page, "Wallet", new Vector2(0f, -H * 0.5f + 225f), new Vector2(960f, 70f), 40f, font, "...");
        wallet.color = new Color(0.45f, 1f, 0.6f, 1f);
        wallet.raycastTarget = false;
        d.WalletText = wallet;
        TextMeshProUGUI hint = LocLabel(MakeUiText(page, "Hint", new Vector2(0f, -H * 0.5f + 100f), new Vector2(940f, 150f), 28f, font, ""), "drinks.hint");
        hint.enableWordWrapping = true;
        hint.color = new Color(0.62f, 0.7f, 0.82f, 1f);
        hint.fontSizeMin = 20f;
        hint.raycastTarget = false;

        // ── 자판기 몸체 충돌체(함내 메시에는 없다 — 사람이 통과하고 놓은 캔이 몸체를 뚫고 떨어졌다) ──
        // 앞면은 z 0.43까지: 큰 화면 캔버스(0.4405)보다 뒤라 화면 누르기를 막지 않는다. 배출구 구멍은 비우고 바닥 판만(캔이 놓인다)
        GameObject body = new GameObject("Body");
        body.transform.SetParent(root, false);
        const float zb = 0.05f, zf = 0.43f;
        float[,] boxes =
        {   // x0, x1, y0, y1, z0, z1
            { -0.43f, 0.43f, 0.42f, 1.86f, zb, zf },     // 배출구 위
            { -0.43f, 0.43f, 0f, 0.17f, zb, zf },        // 배출구 아래
            { -0.43f, -0.37f, 0.17f, 0.42f, zb, zf },    // 배출구 왼쪽
            { 0.14f, 0.43f, 0.17f, 0.42f, zb, zf },      // 배출구 오른쪽
            { -0.37f, 0.14f, 0.17f, 0.42f, zb, 0.31f },  // 배출구 안쪽 벽
            { -0.37f, 0.14f, 0.17f, 0.2f, 0.31f, 0.455f }, // 배출구 바닥(미끄럼판)
        };
        for (int b = 0; b < boxes.GetLength(0); b++)
        {
            BoxCollider bc = body.AddComponent<BoxCollider>();
            bc.center = new Vector3((boxes[b, 0] + boxes[b, 1]) * 0.5f, (boxes[b, 2] + boxes[b, 3]) * 0.5f, (boxes[b, 4] + boxes[b, 5]) * 0.5f);
            bc.size = new Vector3(boxes[b, 1] - boxes[b, 0], boxes[b, 3] - boxes[b, 2], boxes[b, 5] - boxes[b, 4]);
        }

        // ── 배출구 칸 · 보관 자리 · 소리 ──
        Quaternion lying = Quaternion.LookRotation(Vector3.down, Vector3.right);   // 캔 축(+y)을 +x로 눕히고 라벨 앞(-x)을 앞(+z)으로
        d.TraySlots = new Transform[DrinkTrayX.Length];
        for (int s = 0; s < DrinkTrayX.Length; s++)
        {
            GameObject slot = new GameObject("Tray_" + s);
            slot.transform.SetParent(go.transform, false);
            slot.transform.localPosition = new Vector3(DrinkTrayX[s] - DrinkCanLen * 0.5f, 0.2f + DrinkCanR + 0.002f, VendFront - 0.085f);
            slot.transform.localRotation = lying;
            d.TraySlots[s] = slot.transform;
        }
        // ── 음료 효과(6-455, 로컬): 머리를 감싸는 라거 구(UI 레이어 — 사진에 안 찍힘) ──
        GameObject fx = new GameObject("DrinkEffects");
        fx.transform.SetParent(go.transform, false);
        ACO_DrinkEffects effects = fx.AddUdonSharpComponent<ACO_DrinkEffects>();
        GameObject buzz = new GameObject("BuzzSphere");
        buzz.transform.SetParent(fx.transform, false);
        buzz.transform.localScale = Vector3.one * 0.3f;
        buzz.layer = 5;
        buzz.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
        MeshRenderer buzzR = buzz.AddComponent<MeshRenderer>();
        buzzR.sharedMaterial = DrinkBuzzMaterial();
        buzzR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        buzzR.receiveShadows = false;
        buzzR.sortingOrder = ScreenFadeSortingOrder - 1;   // 화면 암전 바로 아래 — 다른 무엇보다 위
        buzzR.enabled = false;
        effects.Buzz = buzzR;
        d.Effects = effects;

        GameObject stash = new GameObject("Stash");
        stash.transform.SetParent(go.transform, false);
        stash.transform.localPosition = new Vector3(0f, 1.0f, 0.25f);
        d.Stash = stash.transform;
        GameObject tray = new GameObject("TrayAudio");
        tray.transform.SetParent(go.transform, false);
        tray.transform.localPosition = new Vector3(-0.115f, 0.3f, VendFront - 0.05f);
        d.TrayAudio = DrinkAudio(tray, 12f);
        d.DropClip = DrinkClip("ACO_Drink_Drop");
        d.ThudClip = DrinkClip("ACO_Drink_Thud");
        d.OpenClip = DrinkClip("ACO_Drink_Open");
        d.GulpClip = DrinkClip("ACO_Drink_Gulp");
        d.CrushClip = DrinkClip("ACO_Drink_Crush");
        d.BeepClip = DrinkClip("ACO_Drink_Beep");

        // ── 캔 ──
        Mesh full = null, crushed = null, tabMesh = null, mouthMesh = null;
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(DrinkFbx))
        {
            Mesh m = o as Mesh;
            if (m == null) { continue; }
            if (m.name == "ACO_DrinkCan") { full = m; }
            else if (m.name == "ACO_DrinkCan_Crushed") { crushed = m; }
            else if (m.name == "ACO_DrinkCan_Tab") { tabMesh = m; }
            else if (m.name == "ACO_DrinkCan_Mouth") { mouthMesh = m; }
        }
        if (full == null || crushed == null || tabMesh == null || mouthMesh == null) { Debug.LogError($"[ACO] 음료 캔 메시를 찾지 못했습니다: {DrinkFbx} (Tools/aco_drink_can.py)"); }
        Mesh mmpMesh = null;
        GameObject mmpFbx = AssetDatabase.LoadAssetAtPath<GameObject>(DrinkMmpFbx);
        MeshFilter mmpMf = mmpFbx != null ? mmpFbx.GetComponentInChildren<MeshFilter>(true) : null;
        if (mmpMf != null) { mmpMesh = mmpMf.sharedMesh; }
        Material mmpMat = AssetDatabase.LoadAssetAtPath<Material>(DrinkMmpMat);
        Material[] mats = new Material[n];
        for (int p = 0; p < n; p++) { mats[p] = DrinkMaterial(p); }

        GameObject cansGo = new GameObject("Cans");
        cansGo.transform.SetParent(go.transform, false);
        d.Cans = new ACO_DrinkCan[n * k];
        int pickupLayer = LayerMask.NameToLayer("Pickup");
        for (int i = 0; i < n * k; i++)
        {
            int p = i / k;
            GameObject cg = new GameObject($"Can_{i:00}");
            cg.transform.SetParent(cansGo.transform, false);
            cg.transform.localPosition = stash.transform.localPosition;
            cg.layer = pickupLayer >= 0 ? pickupLayer : 0;
            CapsuleCollider cc = cg.AddComponent<CapsuleCollider>();
            cc.direction = 1;
            cc.center = new Vector3(0f, DrinkCanLen * 0.5f, 0f);
            cc.radius = DrinkCanR;
            cc.height = DrinkCanLen;
            cc.enabled = false;
            cc.isTrigger = true;   // 물리 충돌 없음(기체 피해 방지 — ACO_DrinkCan이 직접 날려 내려놓는다)
            CapsuleCollider mc = cg.AddComponent<CapsuleCollider>();
            mc.direction = 1;
            mc.center = new Vector3(0f, DrinkCanLen * 0.5f, 0f);
            mc.radius = 0.0475f;
            mc.height = 0.26f;
            mc.enabled = false;
            mc.isTrigger = true;
            Rigidbody rb = cg.AddComponent<Rigidbody>();
            rb.mass = 0.1f;
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            var pickup = cg.AddComponent<VRC.SDK3.Components.VRCPickup>();
            pickup.AutoHold = VRC.SDKBase.VRC_Pickup.AutoHoldMode.Yes;
            pickup.InteractionText = DrinkNames[p];
            pickup.UseText = "OPEN";
            pickup.pickupable = false;
            cg.AddComponent<VRC.SDK3.Components.VRCObjectSync>();
            GameObject fm = DrinkModel(cg.transform, "Full", full, mats[p]);
            // 뚜껑(6-454): 피벗 = 리벳 · 경첩(Tools/aco_drink_can.py TAB_Y · LID_Y · HINGE_Z)
            GameObject tabGo = DrinkModel(fm.transform, "Tab", tabMesh, mats[p]);
            tabGo.transform.localPosition = new Vector3(0f, DrinkLidY + 0.0003f, 0f);
            tabGo.SetActive(true);
            GameObject mouthGo = DrinkModel(fm.transform, "Mouth", mouthMesh, mats[p]);
            mouthGo.transform.localPosition = new Vector3(0f, DrinkLidY, DrinkHingeZ);
            mouthGo.SetActive(true);
            GameObject em = DrinkModel(cg.transform, "Empty", crushed, mats[p]);
            GameObject mm = DrinkModel(cg.transform, "MMP", mmpMesh, mmpMat);
            mm.transform.localPosition = new Vector3(0f, DrinkCanLen * 0.5f, 0f);
            mm.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            GameObject au = new GameObject("Audio");
            au.transform.SetParent(cg.transform, false);
            au.transform.localPosition = new Vector3(0f, DrinkCanLen, 0f);
            ACO_DrinkCan can = cg.AddUdonSharpComponent<ACO_DrinkCan>();
            can.Machine = d;
            can.Index = i;
            can.Pickup = pickup;
            can.CanCollider = cc;
            can.MmpCollider = mc;
            can.FullModel = fm;
            can.EmptyModel = em;
            can.MmpModel = mm;
            can.Tab = tabGo.transform;
            can.Mouth = mouthGo.transform;
            can.Audio = DrinkAudio(au, 8f);
            d.Cans[i] = can;
        }
        return d;
    }

    private static GameObject DrinkModel(Transform parent, string name, Mesh mesh, Material mat)
    {
        GameObject g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.layer = parent.gameObject.layer;
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer mr = g.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        g.SetActive(false);
        return g;
    }

    private static AudioSource DrinkAudio(GameObject g, float range)
    {
        AudioSource a = g.AddComponent<AudioSource>();
        a.playOnAwake = false;
        a.spatialBlend = 1f;
        a.rolloffMode = AudioRolloffMode.Linear;
        a.minDistance = 0.5f;
        a.maxDistance = range;
        a.dopplerLevel = 0f;
        return a;
    }

    private static AudioClip DrinkClip(string name)
    {
        AudioClip c = AssetDatabase.LoadAssetAtPath<AudioClip>($"{DrinkSfxDir}/{name}.mp3");
        if (c == null) { Debug.LogWarning($"[ACO] 음료 효과음이 없습니다: {DrinkSfxDir}/{name}.mp3 (Tools/aco_sfx_gen.py — 커밋하지 않는 파일)"); }
        return c;
    }

    private static Material DrinkBuzzMaterial()
    {
        string path = $"{DrinkDir}/ACO_DrinkBuzz.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("ACO/DrinkBuzz")) { name = "ACO_DrinkBuzz" };
            AssetDatabase.CreateAsset(m, path);
        }
        m.shader = Shader.Find("ACO/DrinkBuzz");
        m.SetColor("_Color", new Color(1f, 0.6f, 0.15f, 1f));
        m.SetFloat("_Strength", 0f);
        m.renderQueue = 4920;
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Material DrinkMaterial(int p)
    {
        string path = $"{DrinkDir}/ACO_DrinkCan_{p}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Standard")) { name = $"ACO_DrinkCan_{p}" };
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_Color", Color.white);
        m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>($"{DrinkDir}/ACO_DrinkCan_{p}_Albedo.png"));
        m.SetFloat("_Metallic", 0.55f);
        m.SetFloat("_Glossiness", 0.72f);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Sprite LoadDrinkSprite(string path)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) { Debug.LogWarning($"[ACO] 음료 아이콘이 없습니다: {path}"); return null; }
        if (importer.textureType != TextureImporterType.Sprite || !importer.alphaIsTransparency || !importer.mipmapEnabled)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    /// 꽉 찬 빈 묶음(탭 화면 · 제목 묶음).
    private static RectTransform SupGroup(RectTransform parent, string name)
    {
        GameObject g = new GameObject(name, typeof(RectTransform));
        g.layer = 0;
        RectTransform r = g.GetComponent<RectTransform>();
        r.SetParent(parent, false);
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = Vector2.zero;
        r.offsetMax = Vector2.zero;
        return r;
    }
}
