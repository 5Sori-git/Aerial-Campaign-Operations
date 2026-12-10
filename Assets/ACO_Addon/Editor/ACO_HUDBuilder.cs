using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UdonSharpEditor;
using TMPro;
using ACO;

/// 점수 HUD + 표적 마커 풀을 가진 ACO_HUD 프리팹을 만든다(기존 파일은 덮어씀). 메뉴는 ACO → Create Prefabs... 창.
/// 마커 테두리 메시(사각형/육각형)와 항상 위에 그리는 머티리얼은 Assets/ACO_Addon/Generated에 에셋으로 저장한다.
public static partial class ACO_HUDBuilder
{
    private const string GeneratedDir = "Assets/ACO_Addon/Generated";
    private const string PrefabDir = "Assets/ACO_Addon/Prefabs";
    private const string FontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";
    private const string FlightFontPath = "Assets/TextMesh Pro/Examples & Extras/Resources/Fonts & Materials/Electronic Highway Sign SDF.asset";
    private const int MarkerCount = 96;   // 판 3: 64 → 96(시가지 정밀 타격 도시 차량 17대가 함께 뜨면 아군기 · 폭격기 마커가 모자랐다)
    // 테두리 두께(마커 한 변 1 기준)
    private const float FrameThickness = 0.04f;   // 마커 테두리·락온 마름모(한 변의 4% — 예전 8%)
    // 체력 바 크기(마커 한 변 1 기준)
    private const float BarWidth = 1.2f;
    private const float BarHeight = 0.09f;

    // 반투명: 테두리는 배경이 비쳐 보이게 옅게, 글자는 읽히도록 조금 더 진하게.
    // 하늘·안개 앞에서 보이게 순녹색, 불투명하게(예전 0.35, 1, 0.45 / 55%). 플레이어가 HUD 설정에서 색을 바꿀 수 있다(ITEM_HUD_COLOR)
    public static readonly Color SkyGreen = new Color(0f, 1f, 0f, 1f);
    private static readonly Color HudGreen = new Color(0f, 1f, 0f, 0.85f);
    private static readonly Color TargetRed = new Color(1f, 0.25f, 0.2f, 0.75f);
    private static readonly Color TextGreen = new Color(0f, 1f, 0f, 0.95f);
    private static readonly Color TextRed = new Color(1f, 0.25f, 0.2f, 0.9f);

    /// ACO → Create Prefabs... 창에서 부른다.
    public static void CreateHUDPrefab()
    {
        EnsureFolder("Assets/ACO_Addon", "Generated");
        EnsureFolder("Assets/ACO_Addon", "Prefabs");

        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null)
        {
            Debug.LogError($"[ACO] TMP 폰트를 찾지 못했습니다: {FontPath} — Window → TextMeshPro → Import TMP Essential Resources를 먼저 실행하세요.");
            return;
        }
        Shader markerShader = Shader.Find("ACO/MarkerOverlay");
        Shader textShader = Shader.Find("TextMeshPro/Distance Field Overlay");
        if (markerShader == null || textShader == null)
        {
            Debug.LogError("[ACO] 셰이더를 찾지 못했습니다(ACO/MarkerOverlay 또는 TextMeshPro/Distance Field Overlay).");
            return;
        }

        // 사각형: 꼭짓점이 대각선 방향(45°)이어야 변이 축과 나란하다. 반지름은 한 변 1이 되게.
        Mesh airMesh = SaveMesh(BuildRingMesh(4, 0.5f * Mathf.Sqrt(2f), 45f, "ACO_MarkerSquare"), "ACO_MarkerSquare");
        // 육각형: 위/아래가 평평하게(꼭짓점 0°). 반지름 0.55로 사각형과 비슷한 크기.
        Mesh groundMesh = SaveMesh(BuildRingMesh(6, 0.55f, 0f, "ACO_MarkerHexagon"), "ACO_MarkerHexagon");

        Material airMat = SaveMaterial(markerShader, HudGreen, "ACO_MarkerAir");
        Material groundMat = SaveMaterial(markerShader, HudGreen, "ACO_MarkerGround");
        Material objectiveMat = SaveMaterial(markerShader, TargetRed, "ACO_MarkerObjective");
        Material friendlyMat = SaveMaterial(markerShader, FriendlyBlue, "ACO_MarkerFriendly");
        Material waypointMat = SaveMaterial(markerShader, WaypointBlue, "ACO_MarkerWaypoint");
        Material destinationMat = SaveMaterial(markerShader, DestinationCyan, "ACO_MarkerDestination");
        // 체력 바: 배경을 먼저, 채움을 나중에 그리도록 큐를 나눈다(둘 다 ZTest Always라 깊이로는 순서가 안 정해진다).
        Material barBackMat = SaveMaterial(markerShader, new Color(0f, 0f, 0f, 0.45f), "ACO_HealthBack", 4010);
        Material barHighMat = SaveMaterial(markerShader, new Color(0.35f, 1f, 0.45f, 0.8f), "ACO_HealthHigh", 4011);
        Material barMidMat = SaveMaterial(markerShader, new Color(1f, 0.85f, 0.25f, 0.8f), "ACO_HealthMid", 4011);
        Material barLowMat = SaveMaterial(markerShader, new Color(1f, 0.25f, 0.2f, 0.85f), "ACO_HealthLow", 4011);
        Mesh quadMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");

        Material textMat = new Material(font.material) { shader = textShader, name = "ACO_HUDTextOverlay" };
        textMat = SaveAsset(textMat, $"{GeneratedDir}/ACO_HUDTextOverlay.mat");
        ApplyTextShadow(textMat);

        GameObject root = new GameObject("ACO_HUD");
        ACO_ScoreHUD hud = root.AddUdonSharpComponent<ACO_ScoreHUD>();
        ACO_TargetMarkers markers = root.AddUdonSharpComponent<ACO_TargetMarkers>();

        // ── 점수 패널: 한 단위 = 0.03m. 글자 크기 10 ≈ 1단위라 한 줄이 약 3cm.
        GameObject panel = new GameObject("ScorePanel");
        panel.transform.SetParent(root.transform, false);
        panel.transform.localScale = Vector3.one * 0.03f;

        TextMeshPro mainText = MakeText(panel.transform, "MainText", Vector3.zero, 9f, TextGreen,
            TextAlignmentOptions.TopLeft, new Vector2(40f, 14f), new Vector2(0f, 1f), font, textMat, "SCORE 0\nTIME 00:00\nTGT 0/0   WAVE 0");
        // ── 결과·안내 묶음: 점수 패널과 따로 머리를 따라온다(ACO_ScoreHUD.ResultOffset = 시야 가운데 조금 위, 거리는 점수 패널과 같다). 단위는 점수 패널과 같다.
        GameObject resultGroup = new GameObject("ResultGroup");
        resultGroup.transform.SetParent(root.transform, false);
        resultGroup.transform.localScale = Vector3.one * 0.03f;
        TextMeshPro resultText = MakeText(resultGroup.transform, "ResultText", Vector3.zero, 14f, new Color(1f, 0.85f, 0.3f, 0.9f),
            TextAlignmentOptions.Center, new Vector2(60f, 20f), new Vector2(0.5f, 0.5f), font, textMat, "MISSION COMPLETE\nRANK S");
        resultText.gameObject.SetActive(false);

        hud.Panel = panel.transform;
        hud.MainText = mainText;
        hud.ResultText = resultText;
        hud.ResultGroup = resultGroup.transform;
        hud.ResultOffset = new Vector2(0f, -0.19f);   // 6-239 기본값(ACO_ScoreHUD와 같다)
        hud.NoticeText = MakeNoticeText(resultGroup.transform, NoticeOffset, font, textMat);

        // ── 마커 풀: 마커 한 변 = 1(실행 중 스크립트가 각도 크기에 맞춰 스케일한다)
        GameObject pool = new GameObject("Markers");
        pool.transform.SetParent(root.transform, false);

        var markerRoots = new Transform[MarkerCount];
        var frames = new MeshFilter[MarkerCount];
        var frameRenderers = new MeshRenderer[MarkerCount];
        var tgtLabels = new TextMeshPro[MarkerCount];
        var infoLabels = new TextMeshPro[MarkerCount];
        var healthBars = new Transform[MarkerCount];
        var healthFills = new Transform[MarkerCount];
        var healthFillRenderers = new MeshRenderer[MarkerCount];

        for (int i = 0; i < MarkerCount; i++)
        {
            GameObject m = new GameObject($"Marker_{i:00}");
            m.transform.SetParent(pool.transform, false);

            GameObject frame = new GameObject("Frame");
            frame.transform.SetParent(m.transform, false);
            MeshFilter mf = frame.AddComponent<MeshFilter>();
            mf.sharedMesh = airMesh;
            MeshRenderer mr = frame.AddComponent<MeshRenderer>();
            mr.sharedMaterial = airMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            TextMeshPro tgt = MakeText(m.transform, "TGT", new Vector3(0f, 0.85f, 0f), 4f, TextRed,
                TextAlignmentOptions.Center, new Vector2(4f, 1f), new Vector2(0.5f, 0.5f), font, textMat, "TGT");
            tgt.gameObject.SetActive(false);
            TextMeshPro info = MakeText(m.transform, "Info", new Vector3(0f, -0.85f, 0f), 3.2f, TextGreen,
                TextAlignmentOptions.Center, new Vector2(6f, 1f), new Vector2(0.5f, 0.5f), font, textMat, "VET  4.2km");
            info.gameObject.SetActive(false);

            // 체력 바(정보 글자 바로 아래, 폭 1.2): 채움은 왼쪽 끝 기준점의 X 스케일로 줄인다.
            GameObject bar = new GameObject("HealthBar");
            bar.transform.SetParent(m.transform, false);
            bar.transform.localPosition = new Vector3(0f, -1.22f, 0f);
            MakeQuad(bar.transform, "Back", Vector3.zero, new Vector3(BarWidth + 0.04f, BarHeight + 0.04f, 1f), quadMesh, barBackMat);
            GameObject fillPivot = new GameObject("Fill");
            fillPivot.transform.SetParent(bar.transform, false);
            fillPivot.transform.localPosition = new Vector3(-BarWidth * 0.5f, 0f, 0f);
            MeshRenderer fillRenderer = MakeQuad(fillPivot.transform, "Bar", new Vector3(BarWidth * 0.5f, 0f, 0f),
                new Vector3(BarWidth, BarHeight, 1f), quadMesh, barHighMat);
            bar.SetActive(false);

            m.SetActive(false);
            markerRoots[i] = m.transform;
            frames[i] = mf;
            frameRenderers[i] = mr;
            tgtLabels[i] = tgt;
            infoLabels[i] = info;
            healthBars[i] = bar.transform;
            healthFills[i] = fillPivot.transform;
            healthFillRenderers[i] = fillRenderer;
        }

        markers.AirMesh = airMesh;
        markers.GroundMesh = groundMesh;
        markers.AirMaterial = airMat;
        markers.GroundMaterial = groundMat;
        markers.ObjectiveMaterial = objectiveMat;
        markers.FriendlyMaterial = friendlyMat;
        markers.WaypointMaterial = waypointMat;
        markers.DestinationMaterial = destinationMat;
        markers.Markers = markerRoots;
        markers.Frames = frames;
        markers.FrameRenderers = frameRenderers;
        markers.TgtLabels = tgtLabels;
        markers.InfoLabels = infoLabels;
        markers.HealthHighMaterial = barHighMat;
        markers.HealthMidMaterial = barMidMat;
        markers.HealthLowMaterial = barLowMat;
        markers.HealthBars = healthBars;
        markers.HealthFills = healthFills;
        markers.HealthFillRenderers = healthFillRenderers;

        // 락온 표시: 진행 마름모 하나(사각 테두리를 45° 돌려 쓴다) + 조준 중/락온 머티리얼.
        markers.LockingMaterial = SaveMaterial(markerShader, LockingGreen, "ACO_MarkerLocking");
        markers.LockedMaterial = SaveMaterial(markerShader, LockedRed, "ACO_MarkerLocked");
        MakeLockDiamonds(root.transform, markers);
        EnsureLockVisuals(markers);   // 특수무장용 십자 메시
        EnsureCrosshair(markers);
        EnsureRwr(markers);
        ACO_RadarBuilder.EnsureHudRadar(markers);

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/ACO_HUD.prefab");
        ACO_PrefabVersions.Stamp("ACO_HUD");
        ACO_PrefabBuilder.DestroyAfterSetup(root);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"[ACO] HUD 프리팹 생성 완료: {AssetDatabase.GetAssetPath(prefab)} — 씬에 하나 두고 ACO → Bake NPC References로 생성기/관리자를 연결하세요.");
        Selection.activeObject = prefab;
    }

    /// 작전판(미션 로그/디브리핑 보드) 프리팹. 4m x 2.5m 패널, 앞면은 루트의 +Z(파란 화살표) 쪽 — 화살표가 관객을 보게 놓는다.
    /// 월드에 놓는 판이라 글자는 일반 TMP 머티리얼(벽 뒤에선 가려짐)을 쓴다.
    public static void CreateMissionBoardPrefab()
    {
        EnsureFolder("Assets/ACO_Addon", "Generated");
        EnsureFolder("Assets/ACO_Addon", "Prefabs");

        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null)
        {
            Debug.LogError($"[ACO] TMP 폰트를 찾지 못했습니다: {FontPath} — Window → TextMeshPro → Import TMP Essential Resources를 먼저 실행하세요.");
            return;
        }
        Shader bgShader = Shader.Find("Unlit/Color");
        if (bgShader == null)
        {
            Debug.LogError("[ACO] 셰이더를 찾지 못했습니다(Unlit/Color).");
            return;
        }
        var bgMat = new Material(bgShader) { name = "ACO_BoardBackground" };
        bgMat.SetColor("_Color", new Color(0.02f, 0.05f, 0.04f, 1f));
        bgMat = SaveAsset(bgMat, $"{GeneratedDir}/ACO_BoardBackground.mat");

        GameObject root = new GameObject("ACO_MissionBoard");
        ACO_MissionLog log = root.AddUdonSharpComponent<ACO_MissionLog>();

        // TMP 글자는 -Z 쪽에서 읽히므로 앞면을 180° 돌려 루트 +Z에서 읽히게 한다.
        GameObject face = new GameObject("Face");
        face.transform.SetParent(root.transform, false);
        face.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

        GameObject bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
        bg.name = "Background";
        Object.DestroyImmediate(bg.GetComponent<Collider>());
        bg.transform.SetParent(face.transform, false);
        bg.transform.localPosition = new Vector3(0f, 0f, 0.01f);
        bg.transform.localScale = new Vector3(4f, 2.5f, 1f);
        MeshRenderer bgr = bg.GetComponent<MeshRenderer>();
        bgr.sharedMaterial = bgMat;
        bgr.shadowCastingMode = ShadowCastingMode.Off;
        bgr.receiveShadows = false;

        // 글자: 한 단위 = 0.05m, 판은 80 x 50 단위.
        GameObject texts = new GameObject("Texts");
        texts.transform.SetParent(face.transform, false);
        texts.transform.localScale = Vector3.one * 0.05f;

        Material textMat = font.material;
        MakeWorldIcon(texts.transform, "HeaderIcon", LoadIcon("operation"), new Vector3(-35f, 19.8f, 0f), 7.4f, IconColor);
        TextMeshPro header = MakeText(texts.transform, "HeaderText", new Vector3(-30f, 23.5f, 0f), 26f, TextGreen,
            TextAlignmentOptions.TopLeft, new Vector2(44f, 8f), new Vector2(0f, 1f), font, textMat, "OPERATION LOG\n<size=60%>AWAITING MISSION</size>");
        MakeWorldIcon(texts.transform, "ScoreIcon", LoadIcon("score"), new Vector3(17.8f, 18.4f, 0f), 5.6f, HangarGold);
        LocLabel3D(MakeText(texts.transform, "ScoreTitle", new Vector3(21.5f, 20.6f, 0f), 18f, HangarGold,
            TextAlignmentOptions.TopLeft, new Vector2(16.5f, 5f), new Vector2(0f, 1f), font, textMat, ""), "log.scoretitle");
        TextMeshPro logText = MakeText(texts.transform, "LogText", new Vector3(-34.5f, 14.5f, 0f), 13f, TextGreen,
            TextAlignmentOptions.TopLeft, new Vector2(46.5f, 38f), new Vector2(0f, 1f), font, textMat, "TIME<pos=13%>GRID<pos=27%>PILOT");
        TextMeshPro pilotText = MakeText(texts.transform, "PilotText", new Vector3(15f, 14.5f, 0f), 13f, TextGreen,
            TextAlignmentOptions.TopLeft, new Vector2(23f, 38f), new Vector2(0f, 1f), font, textMat, "PILOT<pos=58%>KILLS");

        log.HeaderText = header;
        log.LogText = logText;
        log.PilotText = pilotText;
        AddLogScrollButtons(root.transform, log, font);
        ApplyBoardLayout(log, texts.transform, font);

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/ACO_MissionBoard.prefab");
        ACO_PrefabVersions.Stamp("ACO_MissionBoard");
        ACO_PrefabBuilder.DestroyAfterSetup(root);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"[ACO] 작전판 프리팹 생성 완료: {AssetDatabase.GetAssetPath(prefab)} — 씬(브리핑 룸 등)에 두고 ACO → Bake NPC References로 관리자/생성기를 연결하세요.");
        Selection.activeObject = prefab;
    }

    /// 월드 판(작전판)의 아이콘: size = 부모 단위의 한 변. 글자처럼 앞면이 -Z다.
    private static void MakeWorldIcon(Transform parent, string name, Sprite sprite, Vector3 pos, float size, Color color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        SpriteRenderer r = go.AddComponent<SpriteRenderer>();
        r.sprite = sprite;
        r.color = color;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        if (sprite != null) { go.transform.localScale = Vector3.one * (size / sprite.bounds.size.x); }
    }

    public const string LogScrollName = "ScrollButtons";

    private const float BoardScale = 0.7f;   // 4 x 2.5m → 2.8 x 1.75m

    /// 판을 줄이고, 긴 결과는 제목 칸 안에서 줄을 바꿔 글자를 줄이며, 오른쪽 아래에 최고 획득 순위를 놓는다.
    private static void ApplyBoardLayout(ACO_MissionLog log, Transform texts, TMP_FontAsset font)
    {
        log.transform.localScale = Vector3.one * BoardScale;
        TextMeshPro header = log.HeaderText;
        header.enableWordWrapping = true;
        header.overflowMode = TextOverflowModes.Truncate;
        header.fontSizeMax = header.fontSize;
        header.fontSizeMin = 11f;
        header.enableAutoSizing = true;
        // 높이 8.6: 기록 표 첫 줄(y 14.5) 위에서 끝나게 — 언어 · 페이즈 이름이 길면 이 칸 안에서 줄어든다(6-166)
        header.rectTransform.sizeDelta = new Vector2(46f, 8.6f);
        log.PilotText.rectTransform.sizeDelta = new Vector2(23f, 16f);
        log.MaxPilots = Mathf.Min(log.MaxPilots, 8);
        // 조종사 표 아래: 이번 미션의 내 결과
        Material textMat = font.material;
        MakeWorldIcon(texts, "MyIcon", LoadIcon("credits"), new Vector3(17.4f, -4.4f, 0f), 3.6f, HangarGold);
        LocLabel3D(MakeText(texts, "MyTitle", new Vector3(20f, -2.9f, 0f), 13f, HangarGold,
            TextAlignmentOptions.TopLeft, new Vector2(18f, 3f), new Vector2(0f, 1f), font, textMat, ""), "log.mytitle");
        log.MyResultText = MakeText(texts, "MyResult", new Vector3(15f, -7.4f, 0f), 18f, TextGreen,
            TextAlignmentOptions.TopLeft, new Vector2(23f, 10f), new Vector2(0f, 1f), font, textMat, "KILLS<pos=45%>-\nCREDITS<pos=45%>-");
    }

    public const string HiScoreName = "ACO_HiScoreBoard";
    public const string HiScoreTextName = "BestText";

    /// 복도 게시 공간의 하이스코어판. 판에 Udon이 없고, 글자는 작전판(ACO_MissionLog.BestText)이 쓴다. Bake가 잇는다.
    public static GameObject CreateHiScorePrefab()
    {
        EnsureFolder("Assets/ACO_Addon", "Prefabs");
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null)
        {
            Debug.LogError($"[ACO] TMP 폰트를 찾지 못했습니다: {FontPath}");
            return null;
        }
        var root = new GameObject(HiScoreName);
        // TMP 글자는 -Z 쪽에서 읽히므로 앞면을 180° 돌려 루트 +Z에서 읽히게 한다.
        var face = new GameObject("Face");
        face.transform.SetParent(root.transform, false);
        face.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        GameObject bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
        bg.name = "Background";
        Object.DestroyImmediate(bg.GetComponent<Collider>());
        bg.transform.SetParent(face.transform, false);
        bg.transform.localPosition = new Vector3(0f, 0f, 0.01f);
        bg.transform.localScale = new Vector3(3.2f, 2.4f, 1f);
        MeshRenderer r = bg.GetComponent<MeshRenderer>();
        r.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{GeneratedDir}/ACO_BoardBackground.mat");
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;

        // 글자: 한 단위 = 0.05m, 판은 64 x 48 단위.
        var texts = new GameObject("Texts");
        texts.transform.SetParent(face.transform, false);
        texts.transform.localScale = Vector3.one * 0.05f;
        Material textMat = font.material;
        MakeWorldIcon(texts.transform, "BestIcon", LoadIcon("score"), new Vector3(-26f, 18.6f, 0f), 6f, HangarGold);
        LocLabel3D(MakeText(texts.transform, "BestTitle", new Vector3(-21f, 21.5f, 0f), 34f, HangarGold,
            TextAlignmentOptions.TopLeft, new Vector2(46f, 6f), new Vector2(0f, 1f), font, textMat, ""), "log.hiscore");
        MakeText(texts.transform, HiScoreTextName, new Vector3(-29f, 13.5f, 0f), 30f, TextGreen,
            TextAlignmentOptions.TopLeft, new Vector2(58f, 34f), new Vector2(0f, 1f), font, textMat, "PILOT<pos=62%>BEST CR");
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{HiScoreName}.prefab");
        ACO_PrefabVersions.Stamp(HiScoreName);
        ACO_PrefabBuilder.DestroyAfterSetup(root);
        AssetDatabase.SaveAssets();
        return prefab;
    }

    /// 작전판 스크롤 UI 버튼. 기록 왼쪽의 세로 막대로, 위가 최신이다: 겹친 쉐브론(최신으로) · 위(최근 쪽) · 맨 아래 아래(오래된 쪽).
    /// 프리팹을 만들 때만 넣는다.
    private static void AddLogScrollButtons(Transform board, ACO_MissionLog log, TMP_FontAsset font)
    {
        RectTransform canvas = MakeUiPanel(board, 200f, 1900f);
        canvas.name = LogScrollName;
        // 기록 칸(세로 14.5 ~ -23.5 글자 단위)의 왼쪽. 앞면이 +Z라 왼쪽이 +X다
        canvas.localPosition = new Vector3(1.88f, -0.225f, 0.02f);
        Object.DestroyImmediate(canvas.Find("Background").gameObject);   // 버튼만 보이게
        MakeUiBox(canvas, "Track", new Vector2(0f, -95f), new Vector2(10f, 1350f), new Color(0.35f, 1f, 0.45f, 0.18f));
        string[] labels = { "LATEST", "NEWER", "OLDER" };
        string[] icons = { "chevron_top", "chevron_up", "chevron_down" };
        int[] steps = { 0, -1, 1 };
        float[] heights = { 865f, 680f, -865f };
        for (int i = 0; i < labels.Length; i++)
        {
            Image img = MakeUiButton(canvas, "Btn_" + labels[i], new Vector2(0f, heights[i]), new Vector2(200f, 170f), font, "", 80f);
            MakeIcon(img.rectTransform, "Icon", LoadIcon(icons[i]), Vector2.zero, 130f);
            ACO_LogScrollButton btn = img.gameObject.AddUdonSharpComponent<ACO_LogScrollButton>();
            btn.Log = log;
            btn.Step = steps[i];
            WireClick(img.GetComponent<Button>(), btn);
        }
    }

    /// 작전 콘솔 글자 이름 — Bake가 이 이름으로 찾아 ACO_GameFlow의 BannerTexts/PhaseTexts/PhaseInfoTexts/TerrainTexts에 넣는다.
    public const string FlowBannerName = "ACO_FlowBanner";
    public const string FlowPhasesName = "ACO_FlowPhases";
    public const string FlowPhaseInfoName = "ACO_FlowPhaseInfo";
    public const string FlowPhaseIconName = "ACO_FlowPhaseIcon";
    public const string FlowTerrainName = "ACO_FlowTerrain";
    private const int ConsoleSlotCards = 4;   // 기체 4대 — 칸을 크게(6-173: 특수무장 · 서포트 두 줄)

    /// 작전 콘솔 프리팹(월드 공간 Canvas 2.4 x 1.5m, 앞면은 루트 +Z 쪽).
    ///  위 = 상태 배너(큰 상태 + 내 다음 할 일 + 거절 안내), 왼쪽 = 작전 카드(공용 설정: 페이즈 −/+ · 예상 시간 · 지형 · NEW TERRAIN · 바꾼 사람),
    ///  오른쪽 = 명단 칸 카드 8장(2열 — 기체 수보다 많은 카드는 게임 진행이 숨긴다, 빈 칸을 누르면 그 칸으로 참가),
    ///  아래 = 내 행동 버튼(JOIN → READY → LAUNCH) + LEAVE. 글자·버튼 상태는 모두 게임 진행이 쓴다.
    /// NEW TERRAIN 버튼 자리를 둘로 나눠 자유 비행 버튼을 놓는다.
    private static bool AddFreeFlightButton(RectTransform canvas, TMP_FontAsset font)
    {
        RectTransform reroll = canvas.Find("Reroll") as RectTransform;
        if (reroll == null || canvas.Find("FreeFlight") != null) { return false; }
        Vector2 pos = reroll.anchoredPosition;
        const float width = 480f;
        float height = reroll.sizeDelta.y;
        float oldWidth = reroll.sizeDelta.x;
        reroll.sizeDelta = new Vector2(width, height);
        reroll.anchoredPosition = pos + new Vector2(-255f, 0f);
        RectTransform icon = reroll.Find("Icon") as RectTransform;
        if (icon != null) { icon.anchoredPosition += new Vector2((oldWidth - width) * 0.5f, 0f); }
        TextMeshProUGUI label = reroll.GetComponentInChildren<TextMeshProUGUI>();
        if (label != null) { label.fontSize = Mathf.Min(label.fontSize, 38f); }
        Image ff = MakeFlowButton(canvas, "FreeFlight", pos + new Vector2(255f, 0f), new Vector2(width, height), font, "FREE FLIGHT: OFF", ACO_GameFlow.ACTION_FREE_FLIGHT, 42f);
        AddButtonIcon(ff, LoadIcon("free_flight"), 90f, IconColor);
        return true;
    }

    public static void CreateMissionConsolePrefab()
    {
        EnsureFolder("Assets/ACO_Addon", "Prefabs");
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null)
        {
            Debug.LogError($"[ACO] TMP 폰트를 찾지 못했습니다: {FontPath} — Window → TextMeshPro → Import TMP Essential Resources를 먼저 실행하세요.");
            return;
        }

        GameObject root = new GameObject("ACO_MissionConsole");
        RectTransform canvas = MakeUiPanel(root.transform, 2400f, 1500f);

        // 상태 배너
        MakeUiBox(canvas, "BannerBox", new Vector2(0f, 590f), new Vector2(2300f, 240f), new Color(0.03f, 0.17f, 0.1f, 1f));
        TextMeshProUGUI banner = MakeUiText(canvas, FlowBannerName, new Vector2(0f, 590f), new Vector2(2300f, 240f), 70f, font, "BRIEFING");
        banner.alignment = TextAlignmentOptions.Left;
        // 오른쪽 위 튜토리얼 버튼(판 기준 x 580~1100) 밑으로 글자가 들어가지 않게 오른쪽을 비운다. 언어마다 길이가 달라 넘치면 줄인다(6-166)
        banner.margin = new Vector4(190f, 10f, 600f, 10f);
        LocFit(banner, 70f);
        MakeIcon(canvas, "BannerIcon", LoadIcon("operation"), new Vector2(-1060f, 590f), 150f);

        // 작전 카드(공용 설정)
        const float lx = -640f;
        MakeUiBox(canvas, "OperationBox", new Vector2(lx, -20f), new Vector2(1020f, 900f), new Color(0.04f, 0.08f, 0.06f, 1f));
        // 카드 제목은 번역 표 키(6-166) — 나머지 글자 · 버튼은 게임 진행이 지금 언어로 쓴다
        LocLabel(MakeUiLabel(canvas, "OperationTitle", new Vector2(lx + 30f, 390f), new Vector2(900f, 60f), 36f, font, ""), "flow.title.operation");
        MakeIcon(canvas, "OperationIcon", LoadIcon("operation"), new Vector2(lx - 370f, 390f), 58f);
        LocLabel(MakeUiLabel(canvas, "PhasesTitle", new Vector2(lx + 20f, 310f), new Vector2(900f, 50f), 34f, font, ""), "flow.title.phases");
        MakeIcon(canvas, "PhasesIcon", LoadIcon("phases"), new Vector2(lx - 105f, 310f), 50f);
        MakeFlowButton(canvas, "PhasesDown", new Vector2(lx - 290f, 190f), new Vector2(170f, 170f), font, "-", ACO_GameFlow.ACTION_PHASES_DOWN, 110f);
        MakeUiText(canvas, FlowPhasesName, new Vector2(lx - 100f, 190f), new Vector2(190f, 190f), 150f, font, "3");
        // 난이도 아이콘: 병아리 → 참새 → 매 → 독수리 → 왕관 쓴 독수리, 초록 → 빨강(게임 진행이 그림·색을 바꾼다)
        MakeIcon(canvas, FlowPhaseIconName, LoadIcon("phase_3"), new Vector2(lx + 95f, 190f), 180f);
        MakeFlowButton(canvas, "PhasesUp", new Vector2(lx + 290f, 190f), new Vector2(170f, 170f), font, "+", ACO_GameFlow.ACTION_PHASES_UP, 110f);
        MakeUiText(canvas, FlowPhaseInfoName, new Vector2(lx, 30f), new Vector2(960f, 120f), 34f, font, "ABOUT 15 MIN");
        LocLabel(MakeUiLabel(canvas, "TerrainTitle", new Vector2(lx + 20f, -80f), new Vector2(900f, 50f), 34f, font, ""), "flow.title.terrain");
        MakeIcon(canvas, "TerrainIcon", LoadIcon("terrain"), new Vector2(lx - 115f, -80f), 54f);
        MakeUiText(canvas, FlowTerrainName, new Vector2(lx, -180f), new Vector2(960f, 150f), 64f, font, "-");
        Image reroll = MakeFlowButton(canvas, "Reroll", new Vector2(lx, -360f), new Vector2(720f, 130f), font, "NEW TERRAIN", ACO_GameFlow.ACTION_REROLL, 48f);
        AddButtonIcon(reroll, LoadIcon("reroll"), 100f, IconColor);

        // 명단 칸 카드
        const float rx = 560f;
        MakeUiBox(canvas, "RosterBox", new Vector2(rx, -20f), new Vector2(1240f, 900f), new Color(0.04f, 0.08f, 0.06f, 1f));
        LocLabel(MakeUiLabel(canvas, "RosterTitle", new Vector2(rx + 30f, 390f), new Vector2(1120f, 60f), 36f, font, ""), "flow.title.roster");
        MakeIcon(canvas, "RosterIcon", LoadIcon("roster"), new Vector2(rx - 385f, 390f), 62f);
        for (int k = 0; k < ConsoleSlotCards; k++)
        {
            int col = k % 2, row = k / 2;
            var pos = new Vector2(rx + (col == 0 ? -305f : 305f), 140f - row * 410f);
            Image img = MakeUiButton(canvas, $"Slot_{k}", pos, new Vector2(590f, 395f), font, $"{k + 1}. OPEN", 66f);
            ACO_FlowButton fb = img.gameObject.AddUdonSharpComponent<ACO_FlowButton>();
            fb.Action = ACO_GameFlow.ACTION_JOIN_SLOT;
            fb.Slot = k;
            fb.Label = img.GetComponentInChildren<TextMeshProUGUI>();
            fb.Label.lineSpacing = -20f;
            fb.Background = img;
            WireClick(img.GetComponent<Button>(), fb);
            // 왼쪽 칸(6-343): 위 아이콘, 아래 기체 형식 버튼(기체 이름 + 좌석 수 — 누르면 E ↔ F, 그 슬롯 주인만). 오른쪽 정보는 왼쪽 정렬
            float colX = -295f + SlotCardColInset + SlotCardColWidth * 0.5f;
            MakeIcon(img.rectTransform, "Icon", LoadIcon("tab_airframe"), new Vector2(colX, 85f), 92f).color = IconColor;
            fb.Label.margin = new Vector4(SlotCardColInset + SlotCardColWidth + 20f, 0f, 16f, 0f);
            fb.Label.alignment = TextAlignmentOptions.Left;
            fb.Label.fontSizeMax = fb.Label.fontSize;
            fb.Label.fontSizeMin = 18f;
            fb.Label.enableAutoSizing = true;
            fb.Label.spriteAsset = RecIconSpriteAsset();   // 칭호 앞 아이콘(6-341)
            Image af = MakeFlowButton(canvas, $"Airframe_{k}", pos + new Vector2(colX, -80f), new Vector2(SlotCardColWidth, 130f), font, "F/A-18E\n<size=70%>1-SEAT</size>", ACO_GameFlow.ACTION_AIRFRAME, 38f);
            af.GetComponent<ACO_FlowButton>().Slot = k;
            TextMeshProUGUI afl = af.GetComponentInChildren<TextMeshProUGUI>();
            afl.lineSpacing = -10f;
            afl.margin = new Vector4(6f, 0f, 6f, 0f);
            afl.fontSizeMax = 38f;
            afl.fontSizeMin = 20f;
            afl.enableAutoSizing = true;
        }

        AddFreeFlightButton(canvas, font);
        // 기체 선택 창(6-375)은 로드아웃 패널 기종 탭으로 옮겼다(2026-11-28) — 형식 버튼은 그 탭을 연다

        // 내 행동 + LEAVE
        Image primary = MakeFlowButton(canvas, "Primary", new Vector2(-300f, -620f), new Vector2(1700f, 180f), font, "JOIN", ACO_GameFlow.ACTION_PRIMARY, 76f);
        MakeIcon(primary.rectTransform, "Icon", LoadIcon("launch"), new Vector2(-560f, 0f), 130f);
        Image leave = MakeFlowButton(canvas, "Leave", new Vector2(900f, -620f), new Vector2(500f, 180f), font, "LEAVE", ACO_GameFlow.ACTION_LEAVE, 50f);
        AddButtonIcon(leave, LoadIcon("leave"), 96f, IconColor);

        AddFlowCountdown(canvas);
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/ACO_MissionConsole.prefab");
        ACO_PrefabVersions.Stamp("ACO_MissionConsole");
        ACO_PrefabBuilder.DestroyAfterSetup(root);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"[ACO] 작전 콘솔 프리팹 생성 완료: {AssetDatabase.GetAssetPath(prefab)} — 씬에 두고 ACO → Bake NPC References로 관리자를 연결하세요.");
        Selection.activeObject = prefab;
    }

    /// 격납고 프리팹: 왼쪽 = 특수무장 선택/해금(ACO_Loadout), 오른쪽 = 강화 상점(ACO_Shop), 위 = 보유 크레딧과 지난 미션 보상.
    /// 무장 목록(ACO_Loadout 기본값)만큼 무장 버튼, 강화 항목(ACO_PlayerProgress.UPGRADE_COUNT)만큼 강화 버튼을 만든다.
    /// 판 2.8m x 1.5m(월드 공간 Canvas), 앞면은 루트 +Z 쪽. 무장을 더하면 ACO_Loadout의 목록 기본값을 늘리고 이 프리팹을 다시 만든다.
    /// 진행도(ACO_PlayerProgress)는 씬에 따로 하나 둔다(ACO → Create Player Progress) — Bake가 연결한다.
    public static void CreateHangarPrefab()
    {
        EnsureFolder("Assets/ACO_Addon", "Prefabs");
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null)
        {
            Debug.LogError($"[ACO] TMP 폰트를 찾지 못했습니다: {FontPath} — Window → TextMeshPro → Import TMP Essential Resources를 먼저 실행하세요.");
            return;
        }

        GameObject root = new GameObject("ACO_Hangar");
        ACO_Loadout loadout = root.AddUdonSharpComponent<ACO_Loadout>();
        string[] names = loadout.SpecialNames != null && loadout.SpecialNames.Length > 0 ? loadout.SpecialNames : loadout.SpecialIds;
        int count = names != null ? names.Length : 0;
        const int pageSize = 5;   // 목록 줄 수(한 분류 화면)

        ACO_Shop shop = root.AddUdonSharpComponent<ACO_Shop>();

        // 강화 항목이 늘어 강화 칸을 넓히고 특수무장 칸을 줄였다. 두 카드 사이 40, 양끝 20
        const float left = -810f;
        const float right = 590f;
        const float specialWidth = 1140f;
        const float upgradeWidth = 1580f;
        const float sortieLeft = -700f;
        RectTransform canvas = MakeUiPanel(root.transform, 2800f, 1900f);
        // 배치(6-151): 머리줄 하나(왼쪽 LOADOUT — 6-162에서 HANGAR를 바꿈, 오른쪽 보유 크레딧 — 지난 보상은 뺐다)로 줄이고, 생긴 높이(약 240)만큼 두 카드를 위로 늘려
        // 카드 아래에 상세 칸(왼쪽 무장, 오른쪽 강화·소모품·호출권)을 둔다. 아래 출격 줄은 명단 + JOIN/LEAVE + READY + LAUNCH.
        // 구획 카드(글자·버튼 뒤): 특수무장, 강화(위 700 ~ 아래 -680), 출격
        MakeUiBox(canvas, "SpecialCard", new Vector2(left, 10f), new Vector2(specialWidth, 1380f), HangarCardColor);
        MakeUiBox(canvas, "UpgradeCard", new Vector2(right, 10f), new Vector2(upgradeWidth, 1380f), HangarCardColor);
        MakeUiBox(canvas, "SortieCard", new Vector2(0f, -805f), new Vector2(2760f, 270f), HangarCardColor);

        // 고정 글자는 번역 표 키(6-166) — 이름 = 키, 기본 글자 = 영어
        TextMeshProUGUI title = LocLabel(MakeUiText(canvas, "load.title", new Vector2(-895f, 840f), new Vector2(700f, 130f), 90f, font, ""), "load.title");
        title.alignment = TextAlignmentOptions.Left;
        MakeIcon(canvas, "TitleIcon", LoadIcon("hangar"), new Vector2(-1330f, 840f), 110f);

        // 보유 크레딧(오른쪽 위): 금색 테두리 판 + 동전 + 큰 숫자
        MakeUiBox(canvas, "CreditsFrame", new Vector2(900f, 840f), new Vector2(940f, 150f), new Color(1f, 0.82f, 0.3f, 0.75f));
        MakeUiBox(canvas, "CreditsPlate", new Vector2(900f, 840f), new Vector2(928f, 138f), new Color(0.13f, 0.1f, 0.03f, 1f));
        Image creditsIcon = MakeIcon(canvas, "CreditsIcon", LoadIcon("credits"), new Vector2(520f, 840f), 110f);
        creditsIcon.color = HangarGold;
        TextMeshProUGUI credits = MakeUiText(canvas, "Credits", new Vector2(960f, 840f), new Vector2(720f, 130f), 96f, font, "-");
        credits.color = HangarGold;
        credits.fontStyle = FontStyles.Bold;

        // 왼쪽: 특수무장
        LocLabel(MakeHangarHeader(canvas, "SpecialHeader", "tab_missile", new Vector2(left, 650f), specialWidth, font, ""), "load.hdr.special");
        TextMeshProUGUI selection = MakeUiText(canvas, "Selection", new Vector2(left, 530f), new Vector2(specialWidth - 60f, 150f), 44f, font, "SPECIAL WEAPON: -");
        // 분류 넘김: < 분류 이름 > (공대공 → 공대지 → 폭탄 → 기타)
        Image prev = MakeUiButton(canvas, "PrevPage", new Vector2(left - 450f, 390f), new Vector2(160f, 90f), font, "<", 60f);
        Image next = MakeUiButton(canvas, "NextPage", new Vector2(left + 450f, 390f), new Vector2(160f, 90f), font, ">", 60f);
        TextMeshProUGUI pageText = MakeUiText(canvas, "PageText", new Vector2(left, 390f), new Vector2(700f, 90f), 46f, font, "AIR-TO-AIR");
        pageText.color = new Color(1f, 0.85f, 0.35f, 1f);
        Image pageIcon = MakeIcon(canvas, "PageIcon", LoadIcon("tab_sp_aam"), new Vector2(left - 310f, 390f), 76f);
        pageIcon.color = pageText.color;
        loadout.PageIcon = pageIcon;
        loadout.PageIcons = new[] { LoadIcon("tab_sp_aam"), LoadIcon("tab_sp_agm"), LoadIcon("tab_sp_bomb"), LoadIcon("cm_pod") };
        // 목록: 줄마다 왼쪽 아이콘 + 오른쪽 이름·상태(EQUIPPED / OWNED / 가격) + 잠긴 무장 자물쇠. 글자·아이콘은 게임 중 ACO_Loadout이 분류에 맞게 쓴다.
        var images = new Image[pageSize];
        var labels = new TextMeshProUGUI[pageSize];
        var icons = new Image[pageSize];
        var locks = new GameObject[pageSize];
        Sprite lockSprite = LoadIcon("lock");
        for (int k = 0; k < pageSize; k++)
        {
            float y = 290f - k * 100f;
            string name = k < count ? names[k] : "-";
            Image img = MakeUiButton(canvas, $"Button_{k}", new Vector2(left, y), new Vector2(specialWidth - 120f, 92f), font, name, 42f);
            TextMeshProUGUI label = img.GetComponentInChildren<TextMeshProUGUI>();
            label.alignment = TextAlignmentOptions.Left;
            label.margin = new Vector4(130f, 0f, 70f, 0f);
            string id = loadout.SpecialIds != null && k < loadout.SpecialIds.Length ? loadout.SpecialIds[k] : "";
            Image icon = MakeIcon(img.rectTransform, "Icon", k < count ? SpecialIcon(id) : null, new Vector2(-450f, 0f), 80f);
            Image lockIcon = MakeIcon(img.rectTransform, "Lock", lockSprite, new Vector2(475f, 0f), 46f);
            lockIcon.color = new Color(1f, 0.85f, 0.3f, 0.95f);
            labels[k] = label;
            icons[k] = icon;
            locks[k] = lockIcon.gameObject;
            if (k >= count) { img.gameObject.SetActive(false); }
            ACO_HangarButton hb = img.gameObject.AddUdonSharpComponent<ACO_HangarButton>();
            hb.Loadout = loadout;
            hb.Action = ACO_HangarButton.ACTION_SELECT_SPECIAL;
            hb.Index = k;
            WireClick(img.GetComponent<Button>(), hb);
            images[k] = img;
        }
        TextMeshProUGUI empty = LocLabel(MakeUiText(canvas, "load.empty", new Vector2(left, 90f), new Vector2(specialWidth - 120f, 100f), 40f, font, ""), "load.empty");
        empty.color = new Color(0.56f, 0.66f, 0.6f, 1f);
        empty.gameObject.SetActive(false);
        loadout.EmptyText = empty.gameObject;
        foreach (Image pager in new[] { prev, next })
        {
            ACO_HangarButton pb = pager.gameObject.AddUdonSharpComponent<ACO_HangarButton>();
            pb.Loadout = loadout;
            pb.Action = ACO_HangarButton.ACTION_SPECIAL_PAGE;
            pb.Index = pager == prev ? -1 : 1;
            WireClick(pager.GetComponent<Button>(), pb);
        }
        Image buy = MakeUiButton(canvas, "BuySpecial", new Vector2(left, -425f), new Vector2(800f, 90f), font, "BUY", 48f);
        buy.color = new Color(0.45f, 0.4f, 0.12f, 1f);
        AddButtonIcon(buy, LoadIcon("credits"), 68f, HangarGold);
        ACO_HangarButton buyButton = buy.gameObject.AddUdonSharpComponent<ACO_HangarButton>();
        buyButton.Loadout = loadout;
        buyButton.Action = ACO_HangarButton.ACTION_BUY_SPECIAL;
        WireClick(buy.GetComponent<Button>(), buyButton);
        // 지원(6-142, 6-180): 특수무장처럼 제목 줄 + 테두리 칸 [<] 아이콘 · 이름(금색) / 남은 횟수 [>] — 이번 출격에 가져갈 호출(호출권은 오른쪽 지원 탭에서 산다).
        // 고르지 않았으면 칸 가운데 안내(호출권이 있으면 노랑 + 테두리가 천천히 깜빡임, 없으면 흐리게 — ACO_Loadout).
        Vector2 supPos = new Vector2(left, -610f);
        LocLabel(MakeHangarHeader(canvas, "SupportHeader", "sup_radio", new Vector2(left, -515f), specialWidth, font, ""), "load.hdr.support");
        FitHangarHeader(canvas, "SupportHeader", 76f, 62f, 46f);
        Image supFrame = MakeUiBox(canvas, "SupportFrame", supPos, new Vector2(specialWidth - 108f, 108f), HangarEdge);
        MakeUiBox(canvas, "SupportBox", supPos, new Vector2(specialWidth - 120f, 96f), HangarRowDim);
        Image supPrev = MakeUiButton(canvas, "SupportPrev", supPos + new Vector2(-440f, 0f), new Vector2(140f, 84f), font, "<", 58f);
        Image supNext = MakeUiButton(canvas, "SupportNext", supPos + new Vector2(440f, 0f), new Vector2(140f, 84f), font, ">", 58f);
        TextMeshProUGUI supText = MakeUiText(canvas, "SupportText", supPos + new Vector2(80f, 0f), new Vector2(580f, 92f), 44f, font, "-");
        supText.alignment = TextAlignmentOptions.Left;
        supText.enableAutoSizing = true;
        supText.fontSizeMax = 44f;
        supText.fontSizeMin = 26f;
        supText.raycastTarget = false;
        TextMeshProUGUI supHint = MakeUiText(canvas, "SupportHint", supPos, new Vector2(740f, 92f), 38f, font, "");
        supHint.enableAutoSizing = true;
        supHint.fontSizeMax = 38f;
        supHint.fontSizeMin = 24f;
        supHint.raycastTarget = false;
        Image supIcon = MakeIcon(canvas, "SupportIcon", null, supPos + new Vector2(-300f, 0f), 84f);
        supIcon.color = HangarGold;
        supIcon.enabled = false;
        loadout.SupportHint = supHint;
        loadout.SupportFrame = supFrame;
        loadout.SupportFrameColor = HangarEdge;
        loadout.SupportAlertColor = HangarGold;
        foreach (Image pager in new[] { supPrev, supNext })
        {
            ACO_HangarButton sb = pager.gameObject.AddUdonSharpComponent<ACO_HangarButton>();
            sb.Loadout = loadout;
            sb.Action = ACO_HangarButton.ACTION_SUPPORT;
            sb.Index = pager == supPrev ? -1 : 1;
            WireClick(pager.GetComponent<Button>(), sb);
        }
        loadout.SupportText = supText;
        loadout.SupportIcon = supIcon;
        loadout.SupportIcons = SupportCallIcons();

        loadout.SelectionText = selection;
        // 무장 상세 칸(목록 아래): 부제 / 설명 / 기본 수치
        loadout.DetailText = MakeHangarDetail(canvas, "SpecialDetail", new Vector2(left, -265f), new Vector2(specialWidth - 120f, 200f), font);
        loadout.ButtonImages = images;
        loadout.ButtonLabels = labels;
        loadout.ButtonIcons = icons;
        loadout.LockIcons = locks;
        loadout.PageText = pageText;
        loadout.PagerObjects = new[] { prev.gameObject, next.gameObject };
        var specialIcons = new Sprite[loadout.SpecialIds != null ? loadout.SpecialIds.Length : 0];
        for (int i = 0; i < specialIcons.Length; i++) { specialIcons[i] = SpecialIcon(loadout.SpecialIds[i]); }
        loadout.SpecialIcons = specialIcons;
        loadout.BuyButton = buy.gameObject;
        loadout.BuyText = buy.GetComponentInChildren<TextMeshProUGUI>();

        // 오른쪽: 강화 상점 — 분류 탭(CAT_*) + 강화 줄(분류 중 가장 긴 것만큼, 게임 중 상점이 탭에 맞게 글자를 쓰고 남는 줄을 숨긴다)
        // 머리 탭(2026-11-28): [강화] [기체 선택] — 예전 강화 제목 띠 자리. 강화 = 아래 분류 탭 줄 + 강화 줄, 기체 선택 = 기종 카드
        string[] headerKeys = { "load.hdr.upgrades", "load.hdr.aircraft" };
        string[] headerIcons = { "upgrade", "hangar" };
        const float headerGap = 12f;
        float headerW = (upgradeWidth - headerGap) * 0.5f;
        var headerImages = new Image[2];
        var headerTexts = new TextMeshProUGUI[2];
        for (int h = 0; h < 2; h++)
        {
            float hx = right + (h - 0.5f) * (headerW + headerGap);
            Image hi = LocButton(MakeUiButton(canvas, $"HeaderTab_{h}", new Vector2(hx, 650f), new Vector2(headerW, 90f), font, "", 52f), headerKeys[h]);
            TextMeshProUGUI ht = hi.GetComponentInChildren<TextMeshProUGUI>();
            ht.alignment = TextAlignmentOptions.Left;
            ht.margin = new Vector4(110f, 0f, 20f, 0f);
            ht.fontStyle = FontStyles.Bold;
            MakeIcon(hi.rectTransform, "Icon", LoadIcon(headerIcons[h]), new Vector2(-headerW * 0.5f + 62f, 0f), 72f);
            ACO_HangarButton hhb = hi.gameObject.AddUdonSharpComponent<ACO_HangarButton>();
            hhb.Shop = shop;
            hhb.Action = ACO_HangarButton.ACTION_SHOP_HEADER;
            hhb.Index = h;
            WireClick(hi.GetComponent<Button>(), hhb);
            headerImages[h] = hi;
            headerTexts[h] = ht;
        }
        shop.HeaderTabImages = headerImages;
        shop.HeaderTabTexts = headerTexts;
        // 기본 이름(프리팹 글자 미리보기용)
        var defaultsGo = new GameObject("ACO_ProgressDefaults");
        ACO_PlayerProgress defaults = defaultsGo.AddComponent<ACO_PlayerProgress>();
        string[] upgradeNames = defaults.UpgradeNames;
        int rowCount = 0;
        for (int c = 0; c < ACO_PlayerProgress.CATEGORY_COUNT; c++) { rowCount = Mathf.Max(rowCount, defaults.GetCategoryLength(c)); }
        rowCount = Mathf.Max(rowCount, ACO_PlayerProgress.CONSUMABLE_COUNT);   // EQUIPMENT 탭
        shop.UpgradeIcons = BuildUpgradeIcons(defaults);
        shop.ConsumableIcons = new[] { LoadIcon("hull"), LoadIcon("cm_pod"), LoadIcon("ammo"), LoadIcon("fuel") };
        Object.DestroyImmediate(defaultsGo);

        // 탭: 강화 분류 + EQUIPMENT(소모품 장비 — 예전 ITEMS). 기종(ACO_Shop.TAB_AIRCRAFT)은 머리 탭 기체 선택으로 옮겼다(2026-11-28). 강화 칸 폭에 맞춰 나눈다.
        int tabCount = ACO_Shop.TAB_SUPPLY + 1;
        float rowWidth = upgradeWidth - 60f;
        float tabStep = rowWidth / tabCount;
        var tabImages = new Image[tabCount];
        for (int c = 0; c < tabCount; c++)
        {
            string tabKey = c < HangarTabKeys.Length ? HangarTabKeys[c] : "";
            string label = tabKey != "" ? ACO_LocalizationSetup.English(tabKey) : $"TAB {c}";
            float x = right + (c - (tabCount - 1) * 0.5f) * tabStep;
            Image img = MakeUiButton(canvas, $"Tab_{c}", new Vector2(x, 560f), new Vector2(tabStep - 10f, 100f), font, label, 24f);
            Sprite tabIcon = c < TabIconNames.Length ? LoadIcon(TabIconNames[c]) : null;
            if (tabIcon != null)
            {
                // 왼쪽 선(8) 뒤에 아이콘 50, 그 뒤 8을 띄워 글자를 놓는다. 긴 이름은 줄인다
                TextMeshProUGUI tabLabel = img.GetComponentInChildren<TextMeshProUGUI>();
                if (tabKey != "") { tabLabel.name = tabKey; }
                tabLabel.margin = new Vector4(72f, 0f, 6f, 0f);
                tabLabel.fontSizeMax = tabLabel.fontSize;
                tabLabel.fontSizeMin = 16f;
                tabLabel.enableAutoSizing = true;
                MakeIcon(img.rectTransform, "Icon", tabIcon, new Vector2(-(tabStep - 10f) * 0.5f + 39f, 0f), 50f);
            }
            ACO_HangarButton hb = img.gameObject.AddUdonSharpComponent<ACO_HangarButton>();
            hb.Shop = shop;
            hb.Action = ACO_HangarButton.ACTION_SHOP_TAB;
            hb.Index = c;
            WireClick(img.GetComponent<Button>(), hb);
            tabImages[c] = img;
        }

        TextMeshProUGUI tabInfo = MakeUiText(canvas, "TabInfo", new Vector2(right, 480f), new Vector2(rowWidth, 44f), 30f, font, "");
        tabInfo.color = HangarGold;

        var rowObjects = new GameObject[rowCount];
        var rowTexts = new TextMeshProUGUI[rowCount];
        var rowImages = new Image[rowCount];
        var rowIcons = new Image[rowCount];
        for (int row = 0; row < rowCount; row++)
        {
            string label = upgradeNames != null && row < upgradeNames.Length ? upgradeNames[row] : $"UPGRADE {row}";
            Image img = MakeUiButton(canvas, $"Upgrade_{row}", new Vector2(right, 408f - row * 100f), new Vector2(rowWidth, 88f), font, label, 40f);
            TextMeshProUGUI t = img.GetComponentInChildren<TextMeshProUGUI>();
            t.alignment = TextAlignmentOptions.Left;
            t.margin = new Vector4(130f, 0f, 30f, 0f);
            rowIcons[row] = MakeIcon(img.rectTransform, "Icon", null, new Vector2(-rowWidth * 0.5f + 60f, 0f), 76f);
            ACO_HangarButton hb = img.gameObject.AddUdonSharpComponent<ACO_HangarButton>();
            hb.Shop = shop;
            hb.Action = ACO_HangarButton.ACTION_BUY_UPGRADE;
            hb.Index = row;
            WireClick(img.GetComponent<Button>(), hb);
            rowObjects[row] = img.gameObject;
            rowTexts[row] = t;
            rowImages[row] = img;
        }
        // 상세 칸(줄 아래): 고른 줄의 이름·단계 / 설명 / 수치(NOW > NEXT, 호출권은 실제 피해·반경·시간) / 부족한 크레딧
        shop.DetailText = MakeHangarDetail(canvas, "UpgradeDetail", new Vector2(right, -370f), new Vector2(rowWidth, 230f), font);
        // 구매 버튼: 줄을 눌러 고르고 이 버튼으로 산다(클릭 실수 방지). 글자·색은 게임 중 상점이 고른 줄에 맞게 쓴다.
        // 적용 단계 버튼(6-345 — 출력 · 기동성을 골랐을 때만 상점이 켠다): 구매 버튼 왼쪽 − · + · 최대
        var applied = new GameObject("AppliedLevel", typeof(RectTransform));
        RectTransform appliedRt = (RectTransform)applied.transform;
        appliedRt.SetParent(canvas, false);
        appliedRt.sizeDelta = Vector2.zero;
        appliedRt.anchoredPosition = Vector2.zero;
        float appliedLeft = right - rowWidth * 0.5f;
        string[] appliedLabels = { "-", "+", "MAX" };
        int[] appliedDirs = { -1, 1, 0 };
        float[] appliedX = { appliedLeft + 50f, appliedLeft + 165f, appliedLeft + 300f };
        float[] appliedW = { 100f, 100f, 140f };
        for (int a = 0; a < 3; a++)
        {
            Image ab = MakeUiButton(appliedRt, $"Applied_{a}", new Vector2(appliedX[a], -565f), new Vector2(appliedW[a], 84f), font, appliedLabels[a], a == 2 ? 32f : 52f);
            if (a == 2) { LocButton(ab, "shop.applied.max"); }
            ACO_HangarButton abh = ab.gameObject.AddUdonSharpComponent<ACO_HangarButton>();
            abh.Shop = shop;
            abh.Action = ACO_HangarButton.ACTION_SHOP_APPLIED;
            abh.Index = appliedDirs[a];
            WireClick(ab.GetComponent<Button>(), abh);
        }
        applied.SetActive(false);
        shop.AppliedControls = applied;
        // 장비 자동 구매 버튼(6-476 — EQUIPMENT 탭에서 줄을 골랐을 때만 상점이 켠다, 적용 단계 버튼과 같은 자리): 글자 · 색은 상점이 쓴다
        Image autoBuy = MakeUiButton(canvas, "AutoBuy", new Vector2(appliedLeft + 190f, -565f), new Vector2(370f, 84f), font, "AUTO BUY OFF", 34f);
        autoBuy.color = new Color(0.16f, 0.17f, 0.17f, 1f);
        ACO_HangarButton autoBuyButton = autoBuy.gameObject.AddUdonSharpComponent<ACO_HangarButton>();
        autoBuyButton.Shop = shop;
        autoBuyButton.Action = ACO_HangarButton.ACTION_SHOP_AUTO;
        WireClick(autoBuy.GetComponent<Button>(), autoBuyButton);
        autoBuy.gameObject.SetActive(false);
        shop.AutoBuyButton = autoBuy.gameObject;
        shop.AutoBuyText = autoBuy.GetComponentInChildren<TextMeshProUGUI>(true);
        Image shopBuy = MakeUiButton(canvas, "BuyUpgrade", new Vector2(right + 130f, -565f), new Vector2(1000f, 84f), font, "SELECT AN ITEM", 40f);
        shopBuy.color = new Color(0.16f, 0.17f, 0.17f, 1f);
        AddButtonIcon(shopBuy, LoadIcon("credits"), 62f, HangarGold);
        ACO_HangarButton shopBuyButton = shopBuy.gameObject.AddUdonSharpComponent<ACO_HangarButton>();
        shopBuyButton.Shop = shop;
        shopBuyButton.Action = ACO_HangarButton.ACTION_SHOP_BUY;
        WireClick(shopBuy.GetComponent<Button>(), shopBuyButton);
        shop.BuyButton = shopBuy.gameObject;
        shop.BuyText = shopBuy.GetComponentInChildren<TextMeshProUGUI>();

        AddAircraftTab(canvas, shop, font, right, rowWidth);

        // 안내 한 줄: 상점이 쓴다(언어가 바뀌면 상점이 안내 문장 shop.hint로 되돌린다 — 라벨 키로 두지 않는다)
        TextMeshProUGUI message = MakeUiText(canvas, "UpgradeMessage", new Vector2(right, -645f), new Vector2(rowWidth, 60f), 34f, font,
            ACO_LocalizationSetup.English("shop.hint"));
        LocFit(message, 34f);

        shop.CreditsText = credits;
        shop.TabImages = tabImages;
        shop.TabInfoText = tabInfo;
        shop.RowObjects = rowObjects;
        shop.RowTexts = rowTexts;
        shop.RowImages = rowImages;
        shop.RowIcons = rowIcons;
        shop.MessageText = message;

        // 아래: 출격 — 명단·준비 상태(게임 진행이 글자를 쓴다) + JOIN/LEAVE(명단 — 콘솔에 가지 않아도) + READY(미션 전) + LAUNCH(미션 중 재출격)
        MakeIcon(canvas, "RosterIcon", LoadIcon("roster"), new Vector2(-1310f, -730f), 96f);
        MakeFlowStatus(canvas, new Vector2(sortieLeft - 60f, -805f), new Vector2(1180f, 270f), 34f, font, 120f);
        Image join = MakeFlowButton(canvas, "Join", new Vector2(130f, -810f), new Vector2(400f, 170f), font, "JOIN", ACO_GameFlow.ACTION_TOGGLE_JOIN);
        AddButtonIcon(join, LoadIcon("roster"), 80f, IconColor);
        Image ready = MakeFlowButton(canvas, "Ready", new Vector2(590f, -810f), new Vector2(400f, 170f), font, "READY", ACO_GameFlow.ACTION_TOGGLE_READY);
        AddButtonIcon(ready, LoadIcon("ready"), 84f, IconColor);
        Image launch = MakeFlowButton(canvas, "Launch", new Vector2(1050f, -810f), new Vector2(400f, 170f), font, "LAUNCH", ACO_GameFlow.ACTION_LAUNCH);
        AddButtonIcon(launch, LoadIcon("launch"), 96f, IconColor);
        ApplyHangarStyle(canvas, shop, loadout);

        AddFlowCountdown(canvas);
        AddPrestigeUi(root, canvas, font);
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/ACO_Hangar.prefab");
        ACO_PrefabVersions.Stamp("ACO_Hangar");
        ACO_PrefabBuilder.DestroyAfterSetup(root);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"[ACO] 격납고 프리팹 생성 완료: {AssetDatabase.GetAssetPath(prefab)} — 씬에 두면 Bake가 기체의 특수무장 슬롯에 연결합니다.");
        Selection.activeObject = prefab;
    }

    /// 기종 탭(2026-11-28): 강화 칸 오른쪽 카드 자리에 기종 카드 3장(이름 · 좌석/특징 · 실루엣 · 그래프 6항목 × 10칸 · 선택/구매 버튼).
    /// 글자 · 색 · 실루엣 · 칸은 게임 중 ACO_Shop.RefreshAircraft가 쓴다. 기종 탭에서는 강화 상세 칸 · 구매 버튼을 숨긴다(UpgradeOnlyObjects).
    private static readonly string[] AircraftStatKeys = { "shop.aircraft.stat.speed", "shop.aircraft.stat.accel", "shop.aircraft.stat.maneuver", "shop.aircraft.stat.armor" };   // 2026-11-28 선회 · 롤 → 기동성, 연료 뺌
    private const int AircraftCardCount = 4;   // ACO_AirframeVariant 형식 수(E · F · F-35B · F-14 — 없는 형식 카드는 상점이 숨긴다)

    private static void AddAircraftTab(RectTransform canvas, ACO_Shop shop, TMP_FontAsset font, float right, float rowWidth)
    {
        var panel = new GameObject("AircraftPanel", typeof(RectTransform));
        RectTransform pr = (RectTransform)panel.transform;
        pr.SetParent(canvas, false);
        pr.sizeDelta = Vector2.zero;
        pr.anchoredPosition = Vector2.zero;

        const float gap = 20f;
        const float cardH = 1040f;
        const float cardY = -75f;   // 위 445(탭 안내 줄 아래) ~ 아래 -595(안내 한 줄 위)
        float cardW = (rowWidth - gap * (AircraftCardCount - 1)) / AircraftCardCount;
        string[] previewNames = { "F/A-18E", "F/A-18F", "F-35B", "F-14" };

        var cards = new GameObject[AircraftCardCount];
        var frames = new Image[AircraftCardCount];
        var names = new TextMeshProUGUI[AircraftCardCount];
        var infos = new TextMeshProUGUI[AircraftCardCount];
        var silhouettes = new Image[AircraftCardCount];
        var cells = new Image[AircraftCardCount * ACO_Shop.AIRCRAFT_STATS * ACO_Shop.AIRCRAFT_CELLS];
        var traits = new TextMeshProUGUI[AircraftCardCount * ACO_Shop.AIRCRAFT_TRAITS];
        var helpButtons = new GameObject[AircraftCardCount * ACO_Shop.AIRCRAFT_TRAITS];
        var buttons = new Image[AircraftCardCount];
        var buttonTexts = new TextMeshProUGUI[AircraftCardCount];
        Color statOff = new Color(0.08f, 0.11f, 0.11f, 1f);
        Color statOn = new Color(0.45f, 0.85f, 0.6f, 1f);

        for (int t = 0; t < AircraftCardCount; t++)
        {
            float x = right + (t - (AircraftCardCount - 1) * 0.5f) * (cardW + gap);
            Image frame = MakeUiBox(pr, $"AircraftCard_{t}", new Vector2(x, cardY), new Vector2(cardW, cardH), HangarEdge);
            RectTransform fr = frame.rectTransform;
            MakeUiBox(fr, "Inner", Vector2.zero, new Vector2(cardW - 10f, cardH - 10f), HangarRowDim);

            TextMeshProUGUI nm = MakeUiText(fr, "Name", new Vector2(0f, 455f), new Vector2(cardW - 40f, 80f), 54f, font, previewNames[t]);
            nm.color = HangarGold;
            nm.fontStyle = FontStyles.Bold;
            nm.enableAutoSizing = true;
            nm.fontSizeMax = 54f;
            nm.fontSizeMin = 30f;
            nm.raycastTarget = false;
            TextMeshProUGUI info = MakeUiText(fr, "Info", new Vector2(0f, 390f), new Vector2(cardW - 40f, 56f), 30f, font, "-");
            info.enableAutoSizing = true;
            info.fontSizeMax = 30f;
            info.fontSizeMin = 18f;
            info.raycastTarget = false;

            Image sil = MakeIcon(fr, "Silhouette", null, new Vector2(0f, 205f), 300f);
            sil.rectTransform.sizeDelta = new Vector2(cardW - 60f, 300f);
            sil.preserveAspect = true;
            sil.raycastTarget = false;
            sil.enabled = false;

            // 그래프: 왼쪽 항목 이름, 오른쪽 10칸
            // 카드 4장(F-14 — 6-411)이면 카드 폭이 365라 칸을 줄여 항목 이름 자리를 남긴다(3장일 때 25 / 28)
            float cellStep = AircraftCardCount >= 4 ? 18f : 28f;
            float cellW = cellStep - 3f;
            float cellsLeft = cardW * 0.5f - 30f - cellStep * ACO_Shop.AIRCRAFT_CELLS + (cellStep - cellW);
            for (int i = 0; i < ACO_Shop.AIRCRAFT_STATS; i++)
            {
                float y = 10f - i * 62f;
                TextMeshProUGUI lbl = LocLabel(MakeUiText(fr, AircraftStatKeys[i], new Vector2((-cardW * 0.5f + 30f + cellsLeft - 10f) * 0.5f, y), new Vector2(cellsLeft + cardW * 0.5f - 40f, 50f), 30f, font, ""), AircraftStatKeys[i]);
                lbl.alignment = TextAlignmentOptions.Left;
                lbl.raycastTarget = false;
                lbl.enableAutoSizing = true;
                lbl.fontSizeMax = 30f;
                lbl.fontSizeMin = 16f;
                for (int c = 0; c < ACO_Shop.AIRCRAFT_CELLS; c++)
                {
                    Image cell = MakeUiBox(fr, $"Stat_{i}_{c}", new Vector2(cellsLeft + cellW * 0.5f + c * cellStep, y), new Vector2(cellW, 32f), c < 7 ? statOn : statOff);
                    cell.raycastTarget = false;
                    cells[(t * ACO_Shop.AIRCRAFT_STATS + i) * ACO_Shop.AIRCRAFT_CELLS + c] = cell;
                }
            }

            // 특성란(2026-11-28): 그래프 아래 제목 + 한 줄에 특성 하나(색 = 기능 · 장점 · 단점 — 게임 중 상점이 쓴다)
            MakeUiBox(fr, "TraitRule", new Vector2(0f, -205f), new Vector2(cardW - 60f, 3f), HangarEdge).raycastTarget = false;
            TextMeshProUGUI th = LocLabel(MakeUiText(fr, "shop.aircraft.traits", new Vector2(0f, -232f), new Vector2(cardW - 60f, 40f), 30f, font, ""), "shop.aircraft.traits");
            th.alignment = TextAlignmentOptions.Left;
            th.color = HangarGold;
            th.raycastTarget = false;
            string[] previewTraits = { "STANDARD AIRFRAME", "BALANCED PERFORMANCE", "" };
            for (int k = 0; k < ACO_Shop.AIRCRAFT_TRAITS; k++)
            {
                float ty = -268f - k * 37f;
                TextMeshProUGUI tl = MakeUiText(fr, $"Trait_{k}", new Vector2(0f, ty), new Vector2(cardW - 60f, 36f), 30f, font, previewTraits[k] != "" ? "· " + previewTraits[k] : "");
                tl.alignment = TextAlignmentOptions.Left;
                tl.margin = new Vector4(12f, 0f, 64f, 0f);   // 오른쪽은 '?' 자리
                tl.enableAutoSizing = true;
                tl.fontSizeMax = 30f;
                tl.fontSizeMin = 18f;
                tl.raycastTarget = false;
                traits[t * ACO_Shop.AIRCRAFT_TRAITS + k] = tl;
                // 특성 도움말 '?'(2026-11-29): 줄 오른쪽 끝 — 프로필 TraitHelp가 있는 줄만 상점이 켠다
                // VR 레이저로 누르기 쉽게 56 × 42(2026-11-29 검토 — 40 × 36은 작았다). 줄 간격 37보다 높지만 '?'는 도움말 있는 줄에만 켜진다
                Image hq = MakeUiButton(fr, $"TraitHelp_{k}", new Vector2(cardW * 0.5f - 30f - 28f, ty), new Vector2(56f, 42f), font, "?", 34f);
                hq.color = HelpButtonColor;
                TextMeshProUGUI hqt = hq.GetComponentInChildren<TextMeshProUGUI>();
                hqt.color = HangarGold;
                hqt.fontStyle = FontStyles.Bold;
                ACO_HangarButton hqb = hq.gameObject.AddUdonSharpComponent<ACO_HangarButton>();
                hqb.Shop = shop;
                hqb.Action = ACO_HangarButton.ACTION_TRAIT_HELP;
                hqb.Index = t * ACO_Shop.AIRCRAFT_TRAITS + k;
                WireClick(hq.GetComponent<Button>(), hqb);
                hq.gameObject.SetActive(false);
                helpButtons[t * ACO_Shop.AIRCRAFT_TRAITS + k] = hq.gameObject;
            }

            Image btn = MakeUiButton(fr, "Button", new Vector2(0f, -440f), new Vector2(cardW - 50f, 110f), font, "SELECT", 36f);
            TextMeshProUGUI bt = btn.GetComponentInChildren<TextMeshProUGUI>();
            bt.enableAutoSizing = true;
            bt.fontSizeMax = 36f;
            bt.fontSizeMin = 20f;
            bt.margin = new Vector4(12f, 0f, 12f, 0f);
            ACO_HangarButton hb = btn.gameObject.AddUdonSharpComponent<ACO_HangarButton>();
            hb.Shop = shop;
            hb.Action = ACO_HangarButton.ACTION_AIRCRAFT;
            hb.Index = t;
            WireClick(btn.GetComponent<Button>(), hb);

            cards[t] = frame.gameObject;
            frames[t] = frame;
            names[t] = nm;
            infos[t] = info;
            silhouettes[t] = sil;
            buttons[t] = btn;
            buttonTexts[t] = bt;
        }
        AddTraitHelpPopup(pr, shop, font, new Vector2(right, cardY), new Vector2(rowWidth, cardH));
        shop.AircraftTraitHelpButtons = helpButtons;
        panel.SetActive(false);

        shop.AircraftPanel = panel;
        shop.AircraftCards = cards;
        shop.AircraftCardFrames = frames;
        shop.AircraftNames = names;
        shop.AircraftInfos = infos;
        shop.AircraftSilhouettes = silhouettes;
        shop.AircraftStatCells = cells;
        shop.AircraftTraitTexts = traits;
        shop.AircraftButtonImages = buttons;
        shop.AircraftButtonTexts = buttonTexts;
        shop.AircraftFrameColor = HangarEdge;
        shop.AircraftCurrentColor = HangarGold;
        shop.StatOnColor = statOn;
        shop.StatOffColor = statOff;
        // 기체 선택 안내: 분류 탭 줄 · 탭 안내 자리(두 줄)
        TextMeshProUGUI aircraftInfo = MakeUiText(pr, "AircraftInfo", new Vector2(right, 535f), new Vector2(rowWidth, 120f), 32f, font, "");
        aircraftInfo.color = HangarGold;
        aircraftInfo.enableAutoSizing = true;
        aircraftInfo.fontSizeMax = 32f;
        aircraftInfo.fontSizeMin = 22f;
        aircraftInfo.raycastTarget = false;
        shop.AircraftInfoText = aircraftInfo;

        var hide = new System.Collections.Generic.List<GameObject>();
        for (int c = 0; c <= ACO_Shop.TAB_SUPPLY; c++) { hide.Add(canvas.Find($"Tab_{c}").gameObject); }
        foreach (string n in new[] { "TabInfo", "UpgradeDetailBox", "UpgradeDetail", "BuyUpgrade" })
        {
            Transform h = canvas.Find(n);
            if (h != null) { hide.Add(h.gameObject); }
        }
        shop.UpgradeOnlyObjects = hide.ToArray();
    }

    private static readonly Color HelpButtonColor = new Color(0.16f, 0.2f, 0.18f, 1f);
    private static readonly Color HelpBodyColor = new Color(0.78f, 0.94f, 0.83f, 1f);

    // 특성 도움말 페이지(2026-11-29): 도움말 번호 · 제목 키 · 소제목 키 · 줄 키들(글자는 번역 표 — 줄 안 <b>는 굵게)
    private static readonly (int topic, string title, string head, string[] lines)[] TraitHelpPages =
    {
        // 저속 모드 3페이지(2026-11-29 사용자 — 들어가기 조건을 자세히): 1 들어가기 · 나가기 · 주의, 2 조작, 3 이착륙
        (ACO_Shop.HELP_STOVL, "help.stovl.title", "help.stovl.p1.head", new[] { "help.stovl.p1.l1", "help.stovl.p1.l2", "help.stovl.p1.l3", "help.stovl.p1.l4", "help.stovl.p1.l5" }),
        (ACO_Shop.HELP_STOVL, "help.stovl.title", "help.stovl.p2.head", new[] { "help.stovl.p2.l1", "help.stovl.p2.l2", "help.stovl.p2.l3", "help.stovl.p2.l4", "help.stovl.p2.l5" }),
        (ACO_Shop.HELP_STOVL, "help.stovl.title", "help.stovl.p3.head", new[] { "help.stovl.p3.l1", "help.stovl.p3.l2" }),
        // 후방석 도움말(6-435 — 사용자 "F-35 STOVL 튜토리얼처럼 설명"): F/A-18F 후방석 미사일 1페이지, F-14 피닉스 2페이지(스코프 · 락온 · 발사, 유도)
        (ACO_Shop.HELP_WSO, "help.wso.title", "help.wso.p1.head", new[] { "help.wso.p1.l1", "help.wso.p1.l2", "help.wso.p1.l3", "help.wso.p1.l4", "help.wso.p1.l5" }),
        (ACO_Shop.HELP_PHOENIX, "help.phx.title", "help.phx.p1.head", new[] { "help.phx.p1.l1", "help.phx.p1.l2", "help.phx.p1.l3", "help.phx.p1.l4", "help.phx.p1.l5" }),
        (ACO_Shop.HELP_PHOENIX, "help.phx.title", "help.phx.p2.head", new[] { "help.phx.p2.l1", "help.phx.p2.l2", "help.phx.p2.l3", "help.phx.p2.l4" }),
    };

    /// 특성 '?' 도움말 창(2026-11-29): 기종 카드 자리를 덮는 창(뒤 버튼은 가려 눌리지 않는다) — 페이지마다 제목 · 소제목 · 줄,
    /// 아래 [이전] 페이지 번호 [다음], 오른쪽 위 X. 여닫기 · 페이지는 ACO_Shop(내 화면에서만). 탭을 바꾸면 닫힌다.
    private static void AddTraitHelpPopup(RectTransform parent, ACO_Shop shop, TMP_FontAsset font, Vector2 center, Vector2 size)
    {
        Image frame = MakeUiBox(parent, "TraitHelpPopup", center, size, HangarGold);
        frame.raycastTarget = true;
        RectTransform fr = frame.rectTransform;
        Image inner = MakeUiBox(fr, "Inner", Vector2.zero, new Vector2(size.x - 8f, size.y - 8f), new Color(0.03f, 0.05f, 0.05f, 1f));
        inner.raycastTarget = true;
        float top = size.y * 0.5f;
        float half = size.x * 0.5f;

        var pages = new GameObject[TraitHelpPages.Length];
        var topics = new int[TraitHelpPages.Length];
        for (int i = 0; i < TraitHelpPages.Length; i++)
        {
            var def = TraitHelpPages[i];
            var page = new GameObject($"HelpPage_{i}", typeof(RectTransform));
            RectTransform pr = (RectTransform)page.transform;
            pr.SetParent(fr, false);
            pr.sizeDelta = size;
            pr.anchoredPosition = Vector2.zero;

            TextMeshProUGUI title = LocLabel(MakeUiText(pr, def.title, new Vector2(0f, top - 65f), new Vector2(size.x - 220f, 70f), 46f, font, ""), def.title);
            title.color = HangarGold;
            title.fontStyle = FontStyles.Bold;
            title.raycastTarget = false;
            TextMeshProUGUI head = LocLabel(MakeUiText(pr, def.head, new Vector2(0f, top - 130f), new Vector2(size.x - 120f, 50f), 36f, font, ""), def.head);
            head.color = HelpBodyColor;
            head.raycastTarget = false;
            MakeUiBox(pr, "Rule", new Vector2(0f, top - 168f), new Vector2(size.x - 100f, 3f), HangarEdge).raycastTarget = false;

            // 줄: 소제목 아래부터 아래 버튼 줄 위까지 고르게 나눈다(한 줄에 2~3행까지 — 길면 글자가 줄어든다). 줄이 적으면 위에서부터 칸 높이 150까지만
            float areaTop = top - 185f;
            float areaBottom = -top + 130f;
            int n = def.lines.Length;
            float step = Mathf.Min((areaTop - areaBottom) / n, 150f);
            for (int k = 0; k < n; k++)
            {
                float y = areaTop - step * (k + 0.5f);
                TextMeshProUGUI line = LocLabel(MakeUiText(pr, def.lines[k], new Vector2(0f, y), new Vector2(size.x - 120f, step - 10f), 34f, font, ""), def.lines[k]);
                line.alignment = TextAlignmentOptions.Left;
                line.color = HelpBodyColor;
                line.enableWordWrapping = true;
                line.enableAutoSizing = true;
                line.fontSizeMax = 34f;
                line.fontSizeMin = 22f;
                line.raycastTarget = false;
            }
            page.SetActive(i == 0);
            pages[i] = page;
            topics[i] = def.topic;
        }

        Image close = HelpButton(fr, shop, font, "HelpClose", new Vector2(half - 55f, top - 50f), new Vector2(70f, 70f), "X", 0);
        close.GetComponentInChildren<TextMeshProUGUI>().fontStyle = FontStyles.Bold;
        Image prev = LocButton(HelpButton(fr, shop, font, "HelpPrev", new Vector2(-half + 190f, -top + 65f), new Vector2(300f, 90f), "", -1), "help.prev");
        Image next = LocButton(HelpButton(fr, shop, font, "HelpNext", new Vector2(half - 190f, -top + 65f), new Vector2(300f, 90f), "", 1), "help.next");
        TextMeshProUGUI pageText = MakeUiText(fr, "HelpPageNo", new Vector2(0f, -top + 65f), new Vector2(240f, 60f), 34f, font, "1 / 2");
        pageText.color = HelpBodyColor;
        pageText.raycastTarget = false;

        frame.gameObject.SetActive(false);
        shop.HelpPopup = frame.gameObject;
        shop.HelpPages = pages;
        shop.HelpPageTopic = topics;
        shop.HelpPrevButton = prev.gameObject;
        shop.HelpNextButton = next.gameObject;
        shop.HelpPageText = pageText;
    }

    private static Image HelpButton(RectTransform parent, ACO_Shop shop, TMP_FontAsset font, string name, Vector2 pos, Vector2 size, string label, int index)
    {
        Image b = MakeUiButton(parent, name, pos, size, font, label, 40f);
        ACO_HangarButton hb = b.gameObject.AddUdonSharpComponent<ACO_HangarButton>();
        hb.Shop = shop;
        hb.Action = ACO_HangarButton.ACTION_HELP_PAGE;
        hb.Index = index;
        WireClick(b.GetComponent<Button>(), hb);
        return b;
    }

    /// 격납고 상세 칸: 카드 안에 파인 어두운 칸 + 왼쪽 위부터 쓰는 글자(길면 줄어든다 — 다른 언어도 들어가게 넉넉히).
    private static TextMeshProUGUI MakeHangarDetail(RectTransform canvas, string name, Vector2 pos, Vector2 size, TMP_FontAsset font)
    {
        MakeUiBox(canvas, name + "Box", pos, size, HangarRowDim);
        TextMeshProUGUI t = MakeUiText(canvas, name, pos, size - new Vector2(60f, 30f), 34f, font, "");
        t.alignment = TextAlignmentOptions.TopLeft;
        t.enableWordWrapping = true;
        t.fontSizeMax = 34f;
        t.fontSizeMin = 22f;
        t.enableAutoSizing = true;
        t.raycastTarget = false;
        return t;
    }

    /// 지원 호출 아이콘(ACO_PlayerProgress.CALL_* 순서): 벙커버스터 = 폭탄 탭, 급유 드론 = 연료, 가디언 드론 = 장갑.
    public static Sprite[] SupportCallIcons() { return new[] { LoadIcon("sup_strike"), LoadIcon("sup_tanker"), LoadIcon("sup_guardian"), LoadIcon("sup_wingmen") }; }   // CALL_* 순서(벙커버스터 · 급유 드론 · 가디언 드론 · 아군 편대)

    /// 게임 진행 상태 글자. Bake가 이 이름(FlowStatusName)의 글자를 찾아 ACO_GameFlow.StatusTexts에 넣는다.
    public const string FlowStatusName = "ACO_FlowStatus";

    private static readonly Color HangarGold = new Color(1f, 0.82f, 0.3f, 1f);
    private const float StudioGrowTop = 50f;   // 데칼 스튜디오 판을 위로 키운 길이(탭 안내 줄 — 2026-11-26)

    /// 프레스티지(2026-11-26): 머리줄 가운데 버튼 + 예/아니오 확인 창. 창은 패널 전체를 덮는 어두운 판(뒤 버튼을 막는다) 위에 경고 · 남는 것 · 보상, [아니오] · [예](3초 잠김).
    private static void AddPrestigeUi(GameObject root, RectTransform canvas, TMP_FontAsset font)
    {
        ACO_Prestige prestige = root.AddUdonSharpComponent<ACO_Prestige>();
        // 작은 버튼(2026-11-26 사용자 "현재레벨/최대레벨로 해서 작게"): "★n  강화 단계 합/최대" — 크레딧 칸 왼쪽에 붙인다.
        Image pbtn = MakeUiButton(canvas, "Prestige", new Vector2(160f, 840f), new Vector2(460f, 110f), font, "★0  0/310", 48f);
        AddButtonIcon(pbtn, LoadIcon("upgrade"), 60f, HangarGold);
        TextMeshProUGUI plabel = pbtn.GetComponentInChildren<TextMeshProUGUI>();
        plabel.enableAutoSizing = true;
        plabel.fontSizeMin = 24f;
        plabel.fontSizeMax = 48f;
        plabel.margin = new Vector4(80f, 0f, 16f, 0f);
        WireEvent(pbtn.GetComponent<Button>(), prestige, "Open");
        prestige.Button = pbtn;
        prestige.ButtonLabel = plabel;

        var modal = new GameObject("PrestigeModal", typeof(RectTransform));
        RectTransform mr = modal.GetComponent<RectTransform>();
        mr.SetParent(canvas, false);
        mr.anchorMin = Vector2.zero;
        mr.anchorMax = Vector2.one;
        mr.offsetMin = Vector2.zero;
        mr.offsetMax = Vector2.zero;
        Image dim = modal.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.78f);
        dim.raycastTarget = true;   // 창이 떠 있는 동안 뒤 버튼을 못 누르게
        MakeUiBox(mr, "Frame", new Vector2(0f, 60f), new Vector2(1560f, 980f), new Color(0.85f, 0.2f, 0.15f, 1f));
        MakeUiBox(mr, "Box", new Vector2(0f, 60f), new Vector2(1544f, 964f), new Color(0.05f, 0.05f, 0.05f, 1f));
        prestige.ModalTitle = MakeUiText(mr, "Title", new Vector2(0f, 440f), new Vector2(1400f, 120f), 84f, font, "PRESTIGE");
        prestige.ModalTitle.color = HangarGold;
        prestige.ModalWarning = MakeUiText(mr, "Warning", new Vector2(0f, 240f), new Vector2(1420f, 230f), 56f, font, "");
        prestige.ModalWarning.color = new Color(1f, 0.35f, 0.3f, 1f);
        prestige.ModalWarning.enableWordWrapping = true;
        prestige.ModalBody = MakeUiText(mr, "Body", new Vector2(0f, 10f), new Vector2(1420f, 220f), 42f, font, "");
        prestige.ModalBody.enableWordWrapping = true;
        Image no = LocButton(MakeUiButton(mr, "No", new Vector2(-340f, -270f), new Vector2(600f, 160f), font, "NO", 60f), "prestige.no");
        WireEvent(no.GetComponent<Button>(), prestige, "No");
        no.GetComponentInChildren<TextMeshProUGUI>().color = Color.white;   // 예 · 아니오 글자 흰색(2026-11-26 사용자)
        Image yes = MakeUiButton(mr, "Yes", new Vector2(340f, -270f), new Vector2(600f, 160f), font, "3", 60f);
        WireEvent(yes.GetComponent<Button>(), prestige, "Yes");
        prestige.YesButton = yes;
        prestige.YesLabel = yes.GetComponentInChildren<TextMeshProUGUI>();
        prestige.YesLabel.color = Color.white;
        prestige.YesLabel.enableAutoSizing = true;
        prestige.YesLabel.fontSizeMin = 30f;
        prestige.YesLabel.fontSizeMax = 60f;
        prestige.Modal = modal;
        modal.SetActive(false);
    }
    private static readonly Color HangarCardColor = new Color(1f, 1f, 1f, 0.05f);

    // 격납고 층: 판 < 항목(카드 안에 파인 칸) < 카드. 상태는 채도로만 나타내고, 눌러서 사는 버튼만 금색으로 밝다
    private static readonly Color HangarPanelBase = new Color(0.025f, 0.035f, 0.04f, 0.97f);
    private static readonly Color HangarCardBase = new Color(0.075f, 0.1f, 0.105f, 1f);
    private static readonly Color HangarStripBase = new Color(0.11f, 0.16f, 0.15f, 1f);
    private static readonly Color HangarStripOn = new Color(0.1f, 0.3f, 0.18f, 1f);          // 고른 머리 탭(강화 / 기체 선택)
    private static readonly Color HangarHeaderTextDim = new Color(0.62f, 0.7f, 0.66f, 1f);   // 고르지 않은 머리 탭 글자
    private static readonly Color HangarRowBase = new Color(0.035f, 0.05f, 0.055f, 1f);
    private static readonly Color HangarRowDim = new Color(0.03f, 0.038f, 0.042f, 1f);
    private static readonly Color HangarRowOwned = new Color(0.05f, 0.15f, 0.1f, 1f);
    private static readonly Color HangarRowOn = new Color(0.07f, 0.26f, 0.15f, 1f);
    private static readonly Color HangarRowPick = new Color(0.24f, 0.2f, 0.06f, 1f);
    private static readonly Color HangarEdge = new Color(0.22f, 0.36f, 0.3f, 1f);

    private static void SetImageColor(RectTransform canvas, string name, Color color)
    {
        Transform t = canvas.Find(name);
        Image img = t != null ? t.GetComponent<Image>() : null;
        if (img != null) { img.color = color; }
    }

    // 항목 왼쪽 끝의 가는 선 — 어두운 칸이 눌리는 곳임을 보여 준다
    private static void AddHangarRow(RectTransform canvas, string name)
    {
        Transform t = canvas.Find(name);
        if (t == null) { return; }
        t.GetComponent<Image>().color = HangarRowBase;
        if (t.Find("Edge") != null) { return; }
        RectTransform rt = (RectTransform)t;
        Image edge = MakeUiBox(rt, "Edge", new Vector2(-rt.sizeDelta.x * 0.5f + 4f, 0f), new Vector2(8f, rt.sizeDelta.y), HangarEdge);
        edge.transform.SetAsFirstSibling();
    }

    private static void ApplyHangarStyle(RectTransform canvas, ACO_Shop shop, ACO_Loadout loadout)
    {
        SetImageColor(canvas, "Background", HangarPanelBase);
        foreach (string card in new[] { "SpecialCard", "UpgradeCard", "SortieCard" }) { SetImageColor(canvas, card, HangarCardBase); }
        foreach (string strip in new[] { "SpecialHeaderStrip", "SupportHeaderStrip" }) { SetImageColor(canvas, strip, HangarStripBase); }
        for (int i = 0; i < canvas.childCount; i++)
        {
            string name = canvas.GetChild(i).name;
            if (name.StartsWith("Button_") || name.StartsWith("Upgrade_") || name.StartsWith("Tab_") || name.StartsWith("HeaderTab_") || name == "PrevPage" || name == "NextPage" || name == "SupportPrev" || name == "SupportNext")
            {
                AddHangarRow(canvas, name);
            }
        }
        shop.NormalColor = HangarRowBase;
        shop.MaxedColor = HangarRowOwned;
        shop.TooExpensiveColor = HangarRowDim;
        shop.SelectedRowColor = HangarRowPick;
        shop.TabColor = HangarRowBase;
        shop.TabSelectedColor = HangarRowOn;
        shop.HeaderTabColor = HangarRowBase;
        shop.HeaderTabSelectedColor = HangarStripOn;
        shop.HeaderTextColor = HangarHeaderTextDim;
        shop.HeaderTextSelectedColor = HangarGold;
        shop.BuyDisabledColor = HangarRowDim;
        loadout.NormalColor = HangarRowBase;
        loadout.SelectedColor = HangarRowOn;
        loadout.LockedColor = HangarRowDim;
        loadout.PreviewColor = HangarRowPick;
        loadout.BuyDisabledColor = HangarRowDim;
    }

    private const float ButtonIconInset = 26f;
    // 명단 칸 카드 왼쪽 칸(아이콘 · 기체 형식 버튼, 6-343)
    private const float SlotCardColInset = 15f;
    private const float SlotCardColWidth = 170f;
    private const float ButtonIconGap = 18f;

    /// 글자를 아이콘 오른쪽 남은 칸의 가운데에 두고, 넘치면 글자를 줄인다.
    private static bool SetIconGap(Image button, float iconSize)
    {
        TextMeshProUGUI label = button.GetComponentInChildren<TextMeshProUGUI>();
        if (label == null) { return false; }
        var margin = new Vector4(ButtonIconInset + iconSize + ButtonIconGap, 0f, 12f, 0f);
        if (label.margin == margin) { return false; }
        label.margin = margin;
        label.fontSizeMax = label.fontSize;
        label.fontSizeMin = 18f;
        label.enableAutoSizing = true;
        return true;
    }

    // 상점 탭 글자의 번역 키(CAT_* 순서 + 마지막 EQUIPMENT)
    private static readonly string[] HangarTabKeys = { "prog.cat.airframe", "prog.cat.missile", "prog.cat.aam", "prog.cat.agm", "prog.cat.bomb", "prog.cat.support", "shop.tab.equipment" };

    /// 버튼 글자를 번역 라벨로(글자 오브젝트 이름 = 키). 버튼 오브젝트 이름은 그대로 둔다.
    private static Image LocButton(Image button, string key)
    {
        TextMeshProUGUI t = button.GetComponentInChildren<TextMeshProUGUI>(true);
        if (t != null) { LocLabel(t, key); }
        return button;
    }

    /// 3D 판 글자(TextMeshPro)를 번역 라벨로: 이름 = 키, 글자 = 표의 영어, 넘치면 70%까지 줄인다.
    private static TextMeshPro LocLabel3D(TextMeshPro t, string key)
    {
        t.name = key;
        t.text = ACO_LocalizationSetup.English(key);
        t.enableAutoSizing = true;
        t.fontSizeMax = t.fontSize;
        t.fontSizeMin = t.fontSize * 0.7f;
        return t;
    }

    /// 번역 라벨로 만든다: 이름 = 키, 글자 = 표의 영어, 칸을 넘으면 70%까지 줄인다(6-166).
    private static TextMeshProUGUI LocLabel(TextMeshProUGUI t, string key)
    {
        t.name = key;
        t.text = ACO_LocalizationSetup.English(key);
        LocFit(t, t.fontSize);
        return t;
    }

    /// 격납고 구획 제목 띠: 왼쪽 아이콘 + 왼쪽 정렬 글자.
    private static TextMeshProUGUI MakeHangarHeader(RectTransform canvas, string name, string icon, Vector2 pos, float width, TMP_FontAsset font, string text)
    {
        MakeUiBox(canvas, name + "Strip", pos, new Vector2(width, 90f), new Color(0.35f, 1f, 0.45f, 0.14f));
        MakeIcon(canvas, name + "Icon", LoadIcon(icon), pos + new Vector2(-width * 0.5f + 60f, 0f), 72f);
        TextMeshProUGUI t = MakeUiText(canvas, name, pos, new Vector2(width - 60f, 80f), 52f, font, text);
        t.alignment = TextAlignmentOptions.Left;
        t.margin = new Vector4(100f, 0f, 0f, 0f);
        return t;
    }

    /// 제목 띠 높이 · 아이콘 · 글자 크기를 줄인다(자리가 좁은 구획 — 지원).
    private static void FitHangarHeader(RectTransform canvas, string name, float height, float iconSize, float fontSize)
    {
        Transform strip = canvas.Find(name + "Strip");
        if (strip != null) { RectTransform r = (RectTransform)strip; r.sizeDelta = new Vector2(r.sizeDelta.x, height); }
        Transform icon = canvas.Find(name + "Icon");
        if (icon != null) { ((RectTransform)icon).sizeDelta = new Vector2(iconSize, iconSize); }
        foreach (TextMeshProUGUI t in canvas.GetComponentsInChildren<TextMeshProUGUI>(true))
        {
            if (t.name != "load.hdr.support") { continue; }
            t.rectTransform.sizeDelta = new Vector2(t.rectTransform.sizeDelta.x, height - 6f);
            t.fontSize = fontSize;
            LocFit(t, fontSize);
        }
    }

    /// 버튼 왼쪽에 아이콘을 붙이고 글자를 그만큼 오른쪽으로 민다.
    private static void AddButtonIcon(Image button, Sprite icon, float size, Color color)
    {
        float x = -button.rectTransform.sizeDelta.x * 0.5f + size * 0.5f + ButtonIconInset;
        MakeIcon(button.rectTransform, "Icon", icon, new Vector2(x, 0f), size).color = color;
        SetIconGap(button, size);
    }

    private static void MakeFlowStatus(RectTransform canvas, Vector2 pos, Vector2 size, float fontSize, TMP_FontAsset font, float marginLeft = 30f)
    {
        TextMeshProUGUI t = MakeUiText(canvas, FlowStatusName, pos, size, fontSize, font, "SORTIE ROSTER");
        t.alignment = TextAlignmentOptions.TopLeft;
        t.margin = new Vector4(marginLeft, 10f, 30f, 10f);
    }

    /// 기체 선택 창(6-375). Bake가 이 이름으로 찾아 ACO_GameFlow.AirframePickers/AirframePickTitles에 넣는다.
    public const string FlowAirframePickName = "ACO_FlowAirframePick";
    public const string FlowAirframePickTitleName = "ACO_FlowAirframePickTitle";
    private const int AirframePickCards = 4;   // 형식 카드 수(쓰지 않는 카드는 게임 진행이 숨긴다 — 가로 배치가 남은 카드를 가운데로 모은다)

    /// 명단 카드 자리를 덮는 기체 선택 창(처음엔 꺼 둔다 — 로컬, 연 사람 화면에만). 배경이 클릭을 막아 아래 명단 카드는 눌리지 않는다.
    /// 위 = 제목 + 닫기, 가운데 = 형식 카드(이름 · 좌석 수 · 특징, 지금 형식은 노란 배경 + CURRENT).
    private static void AddAirframePicker(RectTransform canvas, TMP_FontAsset font, Vector2 pos, Vector2 size)
    {
        Image bg = MakeUiBox(canvas, FlowAirframePickName, pos, size, new Color(0.03f, 0.06f, 0.05f, 1f));
        bg.raycastTarget = true;
        RectTransform rt = bg.rectTransform;
        MakeIcon(rt, "Icon", LoadIcon("tab_airframe"), new Vector2(-size.x * 0.5f + 70f, size.y * 0.5f - 60f), 62f).color = IconColor;
        TextMeshProUGUI title = MakeUiText(rt, FlowAirframePickTitleName, new Vector2(-90f, size.y * 0.5f - 60f), new Vector2(size.x - 500f, 80f), 44f, font, "AIRCRAFT 1 - SELECT TYPE");
        title.alignment = TextAlignmentOptions.Left;
        LocFit(title, 44f);
        Image close = MakeFlowButton(rt, "Close", new Vector2(size.x * 0.5f - 150f, size.y * 0.5f - 60f), new Vector2(240f, 90f), font, "CLOSE", ACO_GameFlow.ACTION_AIRFRAME_CLOSE, 40f);
        close.GetComponentInChildren<TextMeshProUGUI>().enableAutoSizing = true;

        var row = new GameObject("Cards", typeof(RectTransform));
        row.layer = 0;
        var rowRt = (RectTransform)row.transform;
        rowRt.SetParent(rt, false);
        rowRt.anchoredPosition = new Vector2(0f, -50f);
        rowRt.sizeDelta = new Vector2(size.x - 40f, 660f);
        HorizontalLayoutGroup h = row.AddComponent<HorizontalLayoutGroup>();
        h.childAlignment = TextAnchor.MiddleCenter;
        h.spacing = 24f;
        h.childControlWidth = false; h.childControlHeight = false;
        h.childForceExpandWidth = false; h.childForceExpandHeight = false;
        float cardW = (size.x - 40f - h.spacing * (AirframePickCards - 1)) / AirframePickCards;
        for (int t = 0; t < AirframePickCards; t++)
        {
            Image card = MakeFlowButton(rowRt, $"Type_{t}", Vector2.zero, new Vector2(cardW, 640f), font, "F/A-18E", ACO_GameFlow.ACTION_AIRFRAME_PICK, 60f);
            card.GetComponent<ACO_FlowButton>().Slot = t;
            MakeIcon(card.rectTransform, "Icon", LoadIcon("tab_airframe"), new Vector2(0f, 200f), 130f).color = IconColor;
            TextMeshProUGUI l = card.GetComponentInChildren<TextMeshProUGUI>();
            l.margin = new Vector4(12f, 270f, 12f, 20f);   // 아이콘 아래
            l.alignment = TextAlignmentOptions.Top;
            l.enableWordWrapping = true;
            l.lineSpacing = -6f;
            l.enableAutoSizing = true;
            l.fontSizeMax = 60f;
            l.fontSizeMin = 22f;
        }
        bg.gameObject.SetActive(false);
    }

    /// 출격 카운트다운 판. Bake가 상태 글자가 있는 패널마다 만들고 ACO_GameFlow.CountdownOverlays/CountdownTexts에 넣는다.
    public const string FlowCountdownName = "ACO_FlowCountdown";

    /// 패널 전체를 덮는 반투명 판 + 가운데 큰 글자(처음엔 꺼 둔다, 클릭은 막지 않는다 — 아래 버튼이 거절 안내를 띄운다).
    /// 패널의 마지막 자식이어야 맨 위에 그려진다. 프리팹을 만들 때만 부른다.
    private static GameObject AddFlowCountdown(RectTransform canvas)
    {
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null) { return null; }

        var go = new GameObject(FlowCountdownName, typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(go, "ACO countdown overlay");
        go.layer = canvas.gameObject.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(canvas, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        Image img = go.AddComponent<Image>();
        img.color = new Color(0f, 0.04f, 0.02f, 0.72f);
        img.raycastTarget = false;

        TextMeshProUGUI t = MakeUiText(rt, "Text", Vector2.zero, Vector2.zero, 400f, font, "10");
        var trt = (RectTransform)t.transform;
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(40f, 40f);
        trt.offsetMax = new Vector2(-40f, -40f);
        t.alignment = TextAlignmentOptions.Center;
        t.enableAutoSizing = true;
        t.fontSizeMin = 40f;
        t.fontSizeMax = 600f;
        t.color = new Color(0.45f, 1f, 0.55f, 1f);
        rt.SetAsLastSibling();
        go.SetActive(false);
        return go;
    }

    /// 게임 진행 버튼(JOIN/READY/LAUNCH 등). 게임 진행은 씬 오브젝트라 Bake가 연결한다.
    private static Image MakeFlowButton(RectTransform canvas, string name, Vector2 pos, Vector2 size, TMP_FontAsset font, string label, int action, float fontSize = 56f)
    {
        Image img = MakeUiButton(canvas, name, pos, size, font, label, fontSize);
        ACO_FlowButton fb = img.gameObject.AddUdonSharpComponent<ACO_FlowButton>();
        fb.Action = action;
        fb.Label = img.GetComponentInChildren<TextMeshProUGUI>();
        fb.Background = img;
        WireClick(img.GetComponent<Button>(), fb);
        return img;
    }

    /// 디버그 패널 프리팹(ACO_DebugPanel): 1페이즈 강제(페이즈 모듈마다 P1), 에이스·베테랑·보너스 페이즈 확률(−/+), 내 크레딧(−100K/−10K/+10K/+100K).
    /// 판 1.8m x 2.0m(월드 공간 Canvas), 앞면은 루트 +Z 쪽. 모듈 줄은 ModuleRowCount개(남는 줄은 게임 중 숨긴다). 관리자·생성기·진행도는 Bake가 연결한다.
    public const int DebugModuleRows = 30;
    public const float DebugRowPitch = 50f;   // 줄 간격(처음 14줄 판은 72) — 줄이 늘어도 판이 너무 길어지지 않게
    public static void CreateDebugPanelPrefab()
    {
        EnsureFolder("Assets/ACO_Addon", "Prefabs");
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null)
        {
            Debug.LogError($"[ACO] TMP 폰트를 찾지 못했습니다: {FontPath} — Window → TextMeshPro → Import TMP Essential Resources를 먼저 실행하세요.");
            return;
        }

        GameObject root = new GameObject("ACO_DebugPanel");
        ACO_DebugPanel panel = root.AddUdonSharpComponent<ACO_DebugPanel>();
        // 처음 판(14줄 × 72, 높이 2400)보다 줄 영역이 길면 판을 위아래로 같이 늘린다(grow = 늘어난 길이의 절반)
        // + 140: 아래 지급 줄(2026-11-26) — 판이 위아래로 140씩 늘고 내용은 위로 140 올라가 아래에 280이 생긴다
        float grow = Mathf.Max(DebugModuleRows * DebugRowPitch - 14 * 72f, 0f) * 0.5f + 140f;
        RectTransform canvas = MakeUiPanel(root.transform, 1800f, 2600f + grow * 2f);   // 2400 → 2600: 프레스티지 줄(2026-11-26)
        MakeUiText(canvas, "Title", new Vector2(0f, 1120f + grow), new Vector2(1700f, 100f), 70f, font, "DEBUG PANEL");

        // 1페이즈 강제
        MakeUiLabel(canvas, "WeightHeader", new Vector2(0f, 1040f + grow), new Vector2(1700f, 60f), 40f, font, "FORCE PHASE 1  (P1 = this mission comes first, press again to clear)");
        var rows = new GameObject[DebugModuleRows];
        var texts = new TextMeshProUGUI[DebugModuleRows];
        for (int k = 0; k < DebugModuleRows; k++)
        {
            float y = 970f + grow - k * DebugRowPitch;
            var row = new GameObject($"Module_{k}", typeof(RectTransform));
            row.layer = 0;
            RectTransform rr = row.GetComponent<RectTransform>();
            rr.SetParent(canvas, false);
            rr.anchoredPosition = new Vector2(0f, y);
            rr.sizeDelta = new Vector2(1700f, DebugRowPitch - 4f);
            TextMeshProUGUI t = MakeUiText(rr, "Text", new Vector2(-180f, 0f), new Vector2(1250f, DebugRowPitch - 6f), 30f, font, $"MODULE {k}");
            t.alignment = TextAlignmentOptions.Left;
            DebugButton(rr, panel, font, "P1", new Vector2(625f, 0f), new Vector2(240f, DebugRowPitch - 8f), ACO_DebugPanel.ACT_FIRST_PHASE, k, 0f);
            rows[k] = row;
            texts[k] = t;
        }

        // 출현 확률
        float y0 = 970f + grow - DebugModuleRows * DebugRowPitch - 30f;
        MakeUiLabel(canvas, "ChanceHeader", new Vector2(0f, y0), new Vector2(1700f, 60f), 40f, font, "SPAWN CHANCES");
        panel.AceText = DebugValueRow(canvas, panel, font, "Ace", y0 - 70f, ACO_DebugPanel.ACT_ACE, 0.05f);
        panel.VeteranText = DebugValueRow(canvas, panel, font, "Veteran", y0 - 140f, ACO_DebugPanel.ACT_VETERAN, 0.05f);
        panel.BonusText = DebugValueRow(canvas, panel, font, "Bonus", y0 - 210f, ACO_DebugPanel.ACT_BONUS, 0.1f);

        // 날씨·지형(< > = 고르기, 지형은 GENERATE로 만든다)
        float yw = y0 - 290f;
        MakeUiLabel(canvas, "WorldHeader", new Vector2(0f, yw), new Vector2(1700f, 60f), 40f, font, "WORLD  (WEATHER APPLIES NOW, TERRAIN ON GENERATE)");
        panel.WeatherText = DebugValueRow(canvas, panel, font, "Weather", yw - 70f, ACO_DebugPanel.ACT_WEATHER, 1f, "<", ">");
        panel.TerrainText = DebugValueRow(canvas, panel, font, "Terrain", yw - 140f, ACO_DebugPanel.ACT_TERRAIN_PICK, 1f, "<", ">");
        DebugButton(canvas, panel, font, "GENERATE TERRAIN", new Vector2(0f, yw - 225f), new Vector2(640f, 72f), ACO_DebugPanel.ACT_TERRAIN_GENERATE, 0, 0f);

        // 내 크레딧
        float y1 = yw - 320f;
        MakeUiLabel(canvas, "CreditsHeader", new Vector2(0f, y1), new Vector2(1700f, 60f), 40f, font, "MY CREDITS (LOCAL, SAVED)");
        TextMeshProUGUI credits = MakeUiText(canvas, "CreditsText", new Vector2(-180f, y1 - 70f), new Vector2(1250f, 64f), 36f, font, "MY CREDITS");
        credits.alignment = TextAlignmentOptions.Left;
        panel.CreditsText = credits;
        float[] amounts = { -100000f, -10000f, 10000f, 100000f };
        string[] labels = { "-100K", "-10K", "+10K", "+100K" };
        for (int i = 0; i < amounts.Length; i++)
        {
            DebugButton(canvas, panel, font, labels[i], new Vector2(-480f + i * 320f, y1 - 150f), new Vector2(280f, 70f), ACO_DebugPanel.ACT_CREDITS, 0, amounts[i]);
        }

        // 기체 도장(6-367 — 로컬, 저장): < > 가진 도장 중 장착, UNLOCK ALL
        float yp = y1 - 230f;
        MakeUiLabel(canvas, "PaintHeader", new Vector2(0f, yp), new Vector2(1700f, 60f), 40f, font, "MY AIRCRAFT PAINT (LOCAL, SAVED)");
        panel.PaintText = DebugValueRow(canvas, panel, font, "Paint", yp - 70f, ACO_DebugPanel.ACT_PAINT, 1f, "<", ">");
        DebugButton(canvas, panel, font, "UNLOCK ALL PAINTS", new Vector2(-630f, yp - 150f), new Vector2(400f, 70f), ACO_DebugPanel.ACT_PAINT_UNLOCK, 0, 0f);
        // 가챠 마일리지 +20(교환 시험 — 6-367)
        DebugButton(canvas, panel, font, "PAINT MILES +20", new Vector2(-210f, yp - 150f), new Vector2(400f, 70f), ACO_DebugPanel.ACT_PAINT_MILES, 0, 20f);
        // 기종 탭 시험(2026-11-28): F-35B 보유 켜기 / 끄기(로컬, 저장)
        DebugButton(canvas, panel, font, "F-35B/F-14: OWN", new Vector2(210f, yp - 150f), new Vector2(400f, 70f), ACO_DebugPanel.ACT_AIRCRAFT, 0, 1f);
        DebugButton(canvas, panel, font, "F-35B/F-14: LOCK", new Vector2(630f, yp - 150f), new Vector2(400f, 70f), ACO_DebugPanel.ACT_AIRCRAFT, 1, 0f);

        // 프레스티지 시험(2026-11-26): 모든 강화 최대 · 프레스티지 +1 / −1(로컬, 저장)
        DebugButton(canvas, panel, font, "MAX ALL UPGRADES", new Vector2(-450f, yp - 235f), new Vector2(560f, 70f), ACO_DebugPanel.ACT_MAX_UPGRADES, 0, 0f);
        DebugButton(canvas, panel, font, "PRESTIGE +1", new Vector2(150f, yp - 235f), new Vector2(380f, 70f), ACO_DebugPanel.ACT_PRESTIGE, 0, 1f);
        DebugButton(canvas, panel, font, "PRESTIGE -1", new Vector2(560f, yp - 235f), new Vector2(380f, 70f), ACO_DebugPanel.ACT_PRESTIGE, 1, -1f);
        // 지급(2026-11-26): < > 대상 고르기 · 크레딧 · 마일리지 — 받는 사람 저장에 들어간다(알림 없음)
        MakeUiLabel(canvas, "GiftHeader", new Vector2(0f, yp - 320f), new Vector2(1700f, 60f), 40f, font, "GIFT TO A PLAYER (SAVED TO THEIR DATA, NO NOTICE)");
        panel.GiftText = DebugValueRow(canvas, panel, font, "Gift", yp - 390f, ACO_DebugPanel.ACT_GIFT_PICK, 1f, "<", ">");
        float[] giftAmounts = { 10000f, 100000f, 10f, 40f };
        string[] giftLabels = { "+10K CR", "+100K CR", "+10 MILES", "+40 MILES" };
        for (int i = 0; i < giftAmounts.Length; i++)
        {
            int act = i < 2 ? ACO_DebugPanel.ACT_GIFT_CREDITS : ACO_DebugPanel.ACT_GIFT_MILES;
            DebugButton(canvas, panel, font, giftLabels[i], new Vector2(-540f + i * 360f, yp - 470f), new Vector2(330f, 70f), act, i, giftAmounts[i]);
        }
        panel.MessageText = MakeUiText(canvas, "Message", new Vector2(0f, yp - 560f), new Vector2(1700f, 60f), 34f, font, "CHANGES APPLY TO EVERYONE (PHASE 1 / CHANCES) OR ONLY YOU (CREDITS / PAINT)");
        panel.ModuleRows = rows;
        panel.ModuleTexts = texts;

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/ACO_DebugPanel.prefab");
        ACO_PrefabVersions.Stamp("ACO_DebugPanel");
        ACO_PrefabBuilder.DestroyAfterSetup(root);
        AssetDatabase.SaveAssets();
        Debug.Log($"[ACO] 디버그 패널 프리팹 생성 완료: {AssetDatabase.GetAssetPath(prefab)} — 씬에 두고 Bake하면 관리자·생성기·진행도에 연결됩니다. AllowedPlayers에 등록된 사람에게만 보입니다(6-223).");
        Selection.activeObject = prefab;
    }

    // ───────────── 데칼 스튜디오 ─────────────

    public const string DecalMaterialDir = "Assets/ACO_Addon/Generated/Decals";
    /// 데칼 프로젝터 틀(m) = orthographicSize × 2 — 데칼 최대 크기. 깊이(m).
    public const float DecalFrame = 6f;
    public const float DecalDepth = 0.6f;

    /// 데칼 프로젝터가 비추지 않는 레이어: 물(4)·UI(5)·PlayerLocal(10)·UiMenu(12)·MirrorReflection(18)·InternalUI(19)·FX(ACO_SceneBaker.FxLayer).
    public static int DecalIgnoreLayers()
    {
        return (1 << 4) | (1 << 5) | (1 << 10) | (1 << 12) | (1 << 18) | (1 << 19) | (1 << ACO_SceneBaker.FxLayer);
    }

    /// 데칼 프로젝터 하나(직교 정사각, 머티리얼은 프로젝터마다 따로 — 경로가 같으면 다시 쓴다).
    /// 데칼 머티리얼(Generated/Decals/<name>.mat) — 없으면 만든다. 셰이더가 없으면 null.
    public static Material LoadOrCreateDecalMaterial(string materialName)
    {
        EnsureFolder("Assets/ACO_Addon/Generated", "Decals");
        string path = $"{DecalMaterialDir}/{materialName}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat != null) { return mat; }
        Shader sh = Shader.Find("ACO/Decal");
        if (sh == null) { Debug.LogError("[ACO] 셰이더 ACO/Decal을 찾지 못했습니다 — 셰이더 컴파일 오류를 확인하세요."); return null; }
        mat = new Material(sh) { name = materialName };
        mat.SetFloat("_FrameSize", DecalFrame);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    public static Transform CreateDecalProjector(Transform parent, string name, string materialName, out Material mat)
    {
        mat = LoadOrCreateDecalMaterial(materialName);
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        Projector p = go.AddComponent<Projector>();
        p.orthographic = true;
        p.orthographicSize = DecalFrame * 0.5f;
        p.aspectRatio = 1f;
        p.nearClipPlane = 0.01f;
        p.farClipPlane = DecalDepth;
        p.material = mat;
        p.ignoreLayers = DecalIgnoreLayers();
        return go.transform;
    }

    /// 데칼 스튜디오(격납고): 패널(URL 입력 · LOAD, 데칼 1/2, SIZE ±, ROTATE ±, FLIP, MIRROR(고른 데칼의 대칭 사본 켬/끔), CLEAR, HIDE OTHERS, 상태) + 데칼 건(VRC Pickup, 들고 있을 때 미니 패널 — 크기 · 회전 · 좌우 · 상하 슬라이더) + 미리보기 프로젝터 4개(데칼 2 + 미러 사본 2).
    /// 씬에 두고 SampleRoot(격납고 샘플 기체 기준점)와 DecalKey를 넣은 뒤 Bake — 프로젝터를 샘플 아래로 옮기고 샘플에 콜라이더를 붙인다.
    public static void CreateDecalStudioPrefab()
    {
        EnsureFolder("Assets/ACO_Addon", "Prefabs");
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null) { Debug.LogError($"[ACO] TMP 폰트를 찾지 못했습니다: {FontPath}"); return; }
        Font legacy = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (legacy == null) { legacy = Resources.GetBuiltinResource<Font>("Arial.ttf"); }

        GameObject root = new GameObject("ACO_DecalStudio");
        ACO_DecalStudio studio = root.AddUdonSharpComponent<ACO_DecalStudio>();
        // 판을 위로만 StudioGrowTop만큼 키운다(2026-11-26 사용자 "페인트 옆 안내문이 잘린다 — 위로 조금 키우고 그 사이에"): 아래 자리는 그대로, 끝에서 판을 올리고 내용을 내린다
        RectTransform canvas = MakeUiPanel(root.transform, 1600f, 980f + StudioGrowTop);
        // 고정 글자 · 버튼 글자는 번역 표 키(6-166) — 버튼 오브젝트 이름(Btn_…_영어)은 그대로
        LocLabel(MakeUiText(canvas, "Title", new Vector2(40f, 488f), new Vector2(1400f, 80f), 56f, font, ""), "decal.title");
        MakeIcon(canvas, "TitleIcon", LoadIcon("decal"), new Vector2(-250f, 488f), 84f);
        // 탭(6-193): [데칼] [라운델] [도장](6-367) [표시](6-368) + 탭마다 다른 안내 한 줄(스크립트가 쓴다)
        var tabButtons = new Image[4];
        tabButtons[0] = LocButton(DecalButton(canvas, studio, font, "DECAL", new Vector2(-680f, 413f), new Vector2(200f, 56f), ACO_DecalStudio.ACT_TAB, ACO_DecalStudio.TAB_DECAL, 32f), "decal.tab.decal");
        tabButtons[1] = LocButton(DecalButton(canvas, studio, font, "ROUNDEL", new Vector2(-470f, 413f), new Vector2(200f, 56f), ACO_DecalStudio.ACT_TAB, ACO_DecalStudio.TAB_ROUNDEL, 32f), "decal.tab.roundel");
        // 탭 자리: [데칼] [라운델] [표시] [도장](사용자 "도장이랑 마킹이랑 위치 바꿔줘" — 탭 번호는 그대로, 버튼 자리만)
        tabButtons[2] = LocButton(DecalButton(canvas, studio, font, "PAINT", new Vector2(-50f, 413f), new Vector2(200f, 56f), ACO_DecalStudio.ACT_TAB, ACO_DecalStudio.TAB_PAINT, 32f), "decal.tab.paint");
        tabButtons[3] = LocButton(DecalButton(canvas, studio, font, "MARKINGS", new Vector2(-260f, 413f), new Vector2(200f, 56f), ACO_DecalStudio.ACT_TAB, ACO_DecalStudio.TAB_MARKS, 32f), "decal.tab.marks");
        studio.TabButtons = tabButtons;
        studio.TabHintText = MakeUiText(canvas, "TabHint", new Vector2(0f, 362f), new Vector2(1500f, 44f), 26f, font, "");   // 탭과 페이지 사이 한 줄 — 그 탭 페이지 설명(사용자 "탭이랑 페이지 사이에", 예전엔 탭 줄 오른쪽 380 폭이라 잘렸다)
        // 미리보기 기체 E/F(6-347): 탭 줄 오른쪽 끝 — 아래 LOAD 버튼과 같은 열(가운데 600 · 폭 260). 글자는 스크립트가 쓴다(F/A-18E · F/A-18F)
        Image af = DecalButton(canvas, studio, font, "F/A-18E", new Vector2(600f, 413f), new Vector2(260f, 56f), ACO_DecalStudio.ACT_AIRFRAME, 1, 30f);
        AddButtonIcon(af, LoadIcon("tab_airframe"), 40f, IconColor);
        studio.AirframeText = af.GetComponentInChildren<TextMeshProUGUI>();
        studio.TabHintText.alignment = TextAlignmentOptions.Center;
        studio.TabHintText.enableAutoSizing = true;   // 언어마다 길이가 달라 칸을 넘지 않게
        studio.TabHintText.fontSizeMin = 18f;
        studio.TabHintText.fontSizeMax = 26f;
        RectTransform decalPage = DecalTabPage(canvas, "DecalPage");
        RectTransform roundelPage = DecalTabPage(canvas, "RoundelPage");
        RectTransform paintPage = DecalTabPage(canvas, "PaintPage");
        RectTransform markPage = DecalTabPage(canvas, "MarkPage");
        studio.TabPages = new[] { decalPage.gameObject, roundelPage.gameObject, paintPage.gameObject, markPage.gameObject };

        // URL 입력 칸(VRCUrlInputField — VRChat 키보드)
        GameObject field = new GameObject("UrlInput", typeof(RectTransform));
        RectTransform fr = field.GetComponent<RectTransform>();
        fr.SetParent(canvas, false);
        fr.anchoredPosition = new Vector2(-170f, 280f);
        fr.sizeDelta = new Vector2(1160f, 100f);
        Image fbg = field.AddComponent<Image>();
        fbg.color = new Color(0.05f, 0.14f, 0.08f, 1f);
        var input = field.AddComponent<VRC.SDK3.Components.VRCUrlInputField>();
        input.lineType = VRC.SDK3.Components.VRCUrlInputField.LineType.SingleLine;
        // 키보드 이동(Navigation) 끔 — Automatic이면 입력을 마친 칸이 선택된 채 남아 WASD(UI 이동)로 옆 칸이 선택되고 켜져 걷는 키가 글자로 들어갔다(사용자 "헐넘버에 wasdwds")
        input.navigation = new Navigation { mode = Navigation.Mode.None };
        Text txt = NewLegacyText(fr, "Text", legacy, "", new Color(0.35f, 1f, 0.45f, 1f));
        txt.fontSize = 36;
        Text ph = NewLegacyText(fr, "Placeholder", legacy, "https://i.imgur.com/....png", new Color(0.35f, 0.55f, 0.4f, 1f));
        ph.fontSize = 36;
        ph.fontStyle = FontStyle.Italic;
        input.textComponent = txt;
        input.placeholder = ph;
        input.targetGraphic = fbg;
        var udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(studio);
        if (udon != null) { UnityEditor.Events.UnityEventTools.AddStringPersistentListener(input.onEndEdit, udon.SendCustomEvent, "OnUrlEntered"); }
        studio.UrlInput = input;
        AddButtonIcon(LocButton(DecalButton(canvas, studio, font, "LOAD", new Vector2(600f, 280f), new Vector2(260f, 100f), ACO_DecalStudio.ACT_LOAD, 1, 44f), "decal.btn.load"), LoadIcon("download"), 56f, IconColor);

        // 편집
        AddButtonIcon(LocButton(DecalButton(decalPage, studio, font, "DECAL 1 / 2", new Vector2(-560f, 140f), new Vector2(380f, 100f), ACO_DecalStudio.ACT_SELECT, 1, 40f), "decal.btn.select"), LoadIcon("swap"), 56f, IconColor);
        AddButtonIcon(LocButton(DecalButton(decalPage, studio, font, "RESET GUN", new Vector2(590f, 140f), new Vector2(340f, 100f), ACO_DecalStudio.ACT_RESET_GUN, 1, 38f), "decal.btn.resetgun"), LoadIcon("gun_reset"), 60f, IconColor);
        studio.SelectText = MakeUiText(decalPage, "SelectText", new Vector2(-20f, 140f), new Vector2(680f, 80f), 34f, font, "EDITING: DECAL 1");
        studio.SelectText.alignment = TextAlignmentOptions.Left;
        AddButtonIcon(LocButton(DecalButton(decalPage, studio, font, "SIZE -", new Vector2(-620f, 10f), new Vector2(240f, 100f), ACO_DecalStudio.ACT_SIZE, -1, 38f), "decal.btn.sizedown"), LoadIcon("size"), 48f, IconColor);
        AddButtonIcon(LocButton(DecalButton(decalPage, studio, font, "SIZE +", new Vector2(-360f, 10f), new Vector2(240f, 100f), ACO_DecalStudio.ACT_SIZE, 1, 38f), "decal.btn.sizeup"), LoadIcon("size"), 48f, IconColor);
        AddButtonIcon(LocButton(DecalButton(decalPage, studio, font, "ROT <", new Vector2(-80f, 10f), new Vector2(240f, 100f), ACO_DecalStudio.ACT_ROTATE, -1, 38f), "decal.btn.rotl"), LoadIcon("rotate"), 48f, IconColor);
        AddButtonIcon(LocButton(DecalButton(decalPage, studio, font, "ROT >", new Vector2(180f, 10f), new Vector2(240f, 100f), ACO_DecalStudio.ACT_ROTATE, 1, 38f), "decal.btn.rotr"), LoadIcon("rotate"), 48f, IconColor);
        AddButtonIcon(LocButton(DecalButton(decalPage, studio, font, "FLIP", new Vector2(460f, 10f), new Vector2(240f, 100f), ACO_DecalStudio.ACT_FLIP, 1, 38f), "decal.btn.flip"), LoadIcon("flip"), 48f, IconColor);
        studio.SizeText = MakeUiText(decalPage, "SizeText", new Vector2(0f, -90f), new Vector2(1500f, 60f), 34f, font, "SIZE -");
        // [미러 켬/끔](2026-11-27 — 고른 데칼의 대칭 사본, 슬롯을 따로 쓰지 않는다). 글자는 스크립트가 쓴다(상태)
        Image mirrorBtn = DecalButton(decalPage, studio, font, "MIRROR: OFF", new Vector2(-450f, -190f), new Vector2(460f, 100f), ACO_DecalStudio.ACT_MIRROR, 1, 38f);
        AddButtonIcon(mirrorBtn, LoadIcon("mirror"), 60f, IconColor);
        studio.MirrorText = mirrorBtn.GetComponentInChildren<TextMeshProUGUI>(true);
        AddButtonIcon(LocButton(DecalButton(decalPage, studio, font, "CLEAR", new Vector2(80f, -190f), new Vector2(300f, 100f), ACO_DecalStudio.ACT_CLEAR, 1, 40f), "decal.btn.clear"), LoadIcon("clear"), 60f, IconColor);
        AddButtonIcon(LocButton(DecalButton(decalPage, studio, font, "HIDE OTHERS", new Vector2(520f, -190f), new Vector2(420f, 100f), ACO_DecalStudio.ACT_HIDE_OTHERS, 1, 40f), "decal.btn.hide"), LoadIcon("hide"), 60f, IconColor);
        // 라운델 탭: 고정 자리 안내 · 상태 · 지우기 · 남의 것 숨기기(데칼 탭과 같은 기능)
        LocLabel(MakeUiLabel(roundelPage, "RoundelSpots", new Vector2(0f, 140f), new Vector2(1500f, 60f), 34f, font, ""), "decal.roundelspots");
        studio.RoundelStateText = MakeUiText(roundelPage, "RoundelState", new Vector2(0f, 30f), new Vector2(1500f, 70f), 40f, font, "ROUNDEL: NONE");
        studio.RoundelStateText.enableAutoSizing = true;   // 실패 문구가 길다
        studio.RoundelStateText.fontSizeMin = 24f;
        studio.RoundelStateText.fontSizeMax = 40f;
        AddButtonIcon(LocButton(DecalButton(roundelPage, studio, font, "CLEAR ROUNDEL", new Vector2(40f, -190f), new Vector2(400f, 100f), ACO_DecalStudio.ACT_ROUNDEL_CLEAR, 1, 40f), "decal.btn.roundelclear"), LoadIcon("clear"), 60f, IconColor);
        AddButtonIcon(LocButton(DecalButton(roundelPage, studio, font, "HIDE OTHERS", new Vector2(520f, -190f), new Vector2(420f, 100f), ACO_DecalStudio.ACT_HIDE_OTHERS, 1, 40f), "decal.btn.hide"), LoadIcon("hide"), 60f, IconColor);
        roundelPage.gameObject.SetActive(false);   // 처음엔 데칼 탭
        // 도장 탭(6-367): 고르기 스크립트 · 카드 스크롤 · 선택한 도장 칸
        studio.Picker = BuildPaintPage(root.transform, paintPage, font);
        paintPage.gameObject.SetActive(false);
        // 표시 탭(6-368): 자리 켜기 · 색
        studio.MarkPicker = BuildMarkPage(root.transform, markPage, font, studio);
        markPage.gameObject.SetActive(false);

        studio.HideText = MakeUiText(canvas, "HideText", new Vector2(-180f, -300f), new Vector2(1140f, 60f), 32f, font, "OTHERS' DECALS: SHOWN");
        studio.StatusText = MakeUiText(canvas, "StatusText", new Vector2(-180f, -405f), new Vector2(1140f, 130f), 32f, font, "");

        // 불러온 이미지 창(오른쪽 아래)
        LocLabel(MakeUiLabel(canvas, "LoadedTitle", new Vector2(610f, -262f), new Vector2(300f, 36f), 24f, font, ""), "decal.loadedtitle");
        MakeUiBox(canvas, "LoadedFrame", new Vector2(610f, -378f), new Vector2(208f, 208f), new Color(0.35f, 1f, 0.45f, 0.5f));
        MakeUiBox(canvas, "LoadedBack", new Vector2(610f, -378f), new Vector2(204f, 204f), new Color(0.02f, 0.05f, 0.04f, 1f));
        // 이 오브젝트는 켜고 끄므로(LoadedEmpty) 이름을 키로 바꾸지 않고 안의 글자를 키 이름 자식으로 둔다 — 아래 LocLabel이 이름을 바꾼다(스크립트는 오브젝트 참조라 상관없다)
        TextMeshProUGUI loadedEmpty = LocLabel(MakeUiLabel(canvas, "LoadedEmpty", new Vector2(610f, -378f), new Vector2(190f, 60f), 26f, font, ""), "decal.noimage");
        GameObject loadedGo = new GameObject("LoadedImage", typeof(RectTransform));
        RectTransform loadedRect = loadedGo.GetComponent<RectTransform>();
        loadedRect.SetParent(canvas, false);
        loadedRect.anchoredPosition = new Vector2(610f, -378f);
        loadedRect.sizeDelta = new Vector2(200f, 200f);
        RawImage loadedImage = loadedGo.AddComponent<RawImage>();
        loadedImage.raycastTarget = false;
        loadedImage.enabled = false;
        studio.LoadedImage = loadedImage;
        studio.LoadedEmpty = loadedEmpty.gameObject;
        // 데칼 · 라운델 탭에서만 보이는 것(도장 탭에서 숨긴다 — 6-367)
        var decalOnly = new System.Collections.Generic.List<GameObject> { field, studio.HideText.gameObject, studio.StatusText.gameObject, loadedEmpty.gameObject, loadedGo };
        foreach (string n in new[] { "Btn_0_1_LOAD", "decal.loadedtitle", "LoadedFrame", "LoadedBack" })
        {
            Transform t = canvas.Find(n);
            if (t != null) { decalOnly.Add(t.gameObject); }
            else { Debug.LogWarning($"[ACO] 데칼 스튜디오: 도장 탭에서 숨길 '{n}'을 찾지 못했습니다."); }
        }
        studio.DecalOnlyObjects = decalOnly.ToArray();

        // 미리보기 프로젝터(Bake가 샘플 기체 아래로 옮긴다) — 0 · 1 데칼, 2 · 3 그 미러 사본(2026-11-27)
        var projectors = new Transform[4];
        var mats = new Material[4];
        for (int i = 0; i < 4; i++)
        {
            Material m;
            projectors[i] = CreateDecalProjector(root.transform, "PreviewDecal_" + (i + 1), "ACO_Decal_Preview_" + i, out m);
            mats[i] = m;
        }
        studio.PreviewProjectors = projectors;
        studio.PreviewMaterials = mats;

        // 데칼 건(VRC Pickup — 로컬 도구): 스프레이건 모델(Tools/aco_decal_gun_model.py — 원점 = 몸통 가운데, 노즐 +Z, 손잡이 아래 뒤).
        // 놓인 높이는 예전 상자의 밑면(-0.395)에 손잡이 끝을 맞춘다
        var gun = new GameObject("DecalGun");
        gun.layer = 13;   // Pickup
        gun.transform.SetParent(root.transform, false);
        gun.transform.localPosition = new Vector3(1.0f, -0.24f, 0.25f);
        Mesh gunMesh = ACO_DecoBuilder.BakeFbxChild(DecalGunFbx, "ACO_DecalGun", $"{GeneratedDir}/ACO_DecalGun_Mesh.asset", "Tools/aco_decal_gun_model.py");
        gun.AddComponent<MeshFilter>().sharedMesh = gunMesh;
        MeshRenderer gr = gun.AddComponent<MeshRenderer>();
        gr.sharedMaterial = DecalGunMaterial();
        BoxCollider gunCol = gun.AddComponent<BoxCollider>();
        gunCol.center = gunMesh.bounds.center;
        gunCol.size = gunMesh.bounds.size;
        Rigidbody rb = gun.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        var pickup = gun.AddComponent<VRC.SDK3.Components.VRCPickup>();
        pickup.AutoHold = VRC.SDKBase.VRC_Pickup.AutoHoldMode.Yes;
        pickup.orientation = VRC.SDKBase.VRC_Pickup.PickupOrientation.Gun;   // 잡는 자세와 상관없이 총구가 앞을 본다
        pickup.ExactGun = NewChild(gun.transform, "Grip", new Vector3(0f, -0.07f, -0.045f));   // 손잡이 가운데
        // ExactGun의 +X가 총구 방향, +Z가 총의 위쪽이다(SAV 그래플링 훅과 같은 규칙) — 그대로 두면 총구가 위를 본다
        pickup.ExactGun.localRotation = Quaternion.Euler(-90f, -90f, 0f);
        pickup.InteractionText = "DECAL GUN";
        pickup.UseText = "STAMP DECAL";
        Transform muzzle = NewChild(gun.transform, "Muzzle", new Vector3(0f, 0f, 0.125f));   // 노즐 끝
        ACO_DecalGun g = gun.AddUdonSharpComponent<ACO_DecalGun>();
        g.Studio = studio;
        g.Muzzle = muzzle;
        g.Pickup = pickup;
        studio.Gun = g;
        // 찍는 소리(스프레이) — 로컬, 건 자리에서
        AudioSource stamp = gun.AddComponent<AudioSource>();
        stamp.clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/ACO_Addon/Audio/Generated/ACO_Decal_Spray.wav");
        stamp.playOnAwake = false;
        stamp.spatialBlend = 1f;
        stamp.dopplerLevel = 0f;
        stamp.minDistance = 0.5f;
        stamp.maxDistance = 8f;
        g.StampSound = stamp;
        g.Mist = CreateSprayMist(muzzle);
        GameObject beamGo = new GameObject("Beam");
        beamGo.transform.SetParent(gun.transform, false);
        LineRenderer beam = beamGo.AddComponent<LineRenderer>();
        beam.positionCount = 2;
        beam.useWorldSpace = true;
        beam.startWidth = 0.004f;
        beam.endWidth = 0.004f;
        beam.sharedMaterial = LoadOrSaveMaterial(Shader.Find("Unlit/Color"), new Color(0.35f, 1f, 0.45f, 1f), "ACO_DecalBeam");
        beam.shadowCastingMode = ShadowCastingMode.Off;
        beam.receiveShadows = false;
        beam.enabled = false;
        g.Beam = beam;
        BuildDecalGunPanel(gun.transform, studio, g, font);
        BuildDecalGunMarker(root.transform, g);

        // 위로만 키우기: 판 중심을 절반만큼 올리고 내용(바탕 제외)을 그만큼 내린다 — 기존 줄 · 페이지는 월드 자리 그대로, 새 공간은 위에
        canvas.localPosition += new Vector3(0f, StudioGrowTop * 0.5f * canvas.localScale.y, 0f);
        foreach (RectTransform ch in canvas)
        {
            if (ch.name == "Background") { continue; }
            ch.anchoredPosition -= new Vector2(0f, StudioGrowTop * 0.5f);
        }
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/ACO_DecalStudio.prefab");
        ACO_PrefabVersions.Stamp("ACO_DecalStudio");
        ACO_PrefabBuilder.DestroyAfterSetup(root);
        AssetDatabase.SaveAssets();
        Debug.Log($"[ACO] 데칼 스튜디오 프리팹 생성 완료: {AssetDatabase.GetAssetPath(prefab)} — 격납고에 두고 SampleRoot(샘플 기체 기준점)·DecalKey를 넣은 뒤 Bake하세요.");
        Selection.activeObject = prefab;
    }

    /// 데칼 건 미니 패널(2026-11-27 — 사용자 "슬라이더는 데칼건에 작은 패널"): 건 뒤 위(쥔 사람 쪽을 보고 위로 35° 젖힘), 16 x 13 cm.
    /// 데칼 1/2 · 고른 데칼 정보, 크기(로그 눈금) · 회전 · 좌우 · 상하 슬라이더, [미러]. 들고 있을 때만 켠다(ACO_DecalGun.Panel).
    /// 콜라이더는 트리거(UI 레이저는 닿고, 건의 조준 레이캐스트 · 픽업 몸체와는 상관없다).
    private static void BuildDecalGunPanel(Transform gun, ACO_DecalStudio studio, ACO_DecalGun g, TMP_FontAsset font)
    {
        const float w = 640f, h = 520f;
        RectTransform canvas = MakeUiPanel(gun, w, h);
        canvas.name = "GunPanel";
        // MakeUiPanel은 부모 +Z 쪽에서 읽게 180° 돌린다 — 여기선 쥔 사람(건 뒤 = -Z) 쪽에서 읽게 돌리지 않고 위로 젖힌다
        canvas.localRotation = Quaternion.Euler(35f, 0f, 0f);
        // 2026-11-29 사용자 "크기가 선택 안 된다": (0, 0.11, -0.10)이면 맨 윗줄(크기 슬라이더)로 가는 레이저가 건 집기 콜라이더에 먼저 맞았다 —
        // 위 3 cm · 뒤 3 cm로(쥔 사람 눈 5곳 × 모든 버튼 · 슬라이더 3점 레이캐스트에서 막힘 0)
        canvas.localPosition = new Vector3(0f, 0.14f, -0.13f);
        canvas.localScale = Vector3.one * 0.00025f;
        BoxCollider col = canvas.gameObject.AddComponent<BoxCollider>();
        col.isTrigger = true;
        col.size = new Vector3(w, h, 1f);
        Transform bg = canvas.Find("Background");
        if (bg != null) { bg.GetComponent<Image>().color = new Color(0.02f, 0.06f, 0.04f, 0.94f); }
        MakeUiBox(canvas, "Frame_T", new Vector2(0f, h * 0.5f - 4f), new Vector2(w, 8f), new Color(0.35f, 1f, 0.45f, 0.6f));
        MakeUiBox(canvas, "Frame_B", new Vector2(0f, -h * 0.5f + 4f), new Vector2(w, 8f), new Color(0.35f, 1f, 0.45f, 0.6f));
        AddButtonIcon(DecalButton(canvas, studio, font, "1 / 2", new Vector2(-215f, 200f), new Vector2(170f, 80f), ACO_DecalStudio.ACT_SELECT, 1, 34f), LoadIcon("swap"), 44f, IconColor);
        studio.PanelInfo = MakeUiText(canvas, "PanelInfo", new Vector2(95f, 200f), new Vector2(420f, 70f), 34f, font, "DECAL 1");
        studio.PanelInfo.alignment = TextAlignmentOptions.Left;
        studio.PanelInfo.enableAutoSizing = true;
        studio.PanelInfo.fontSizeMin = 22f;
        studio.PanelInfo.fontSizeMax = 34f;
        var udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(studio);
        string[] keys = { "decal.gun.size", "decal.gun.rot", "decal.gun.x", "decal.gun.y" };
        string[] events = { "OnPanelSize", "OnPanelRot", "OnPanelX", "OnPanelY" };
        float[] mins = { 0f, -180f, -studio.OffsetRange, -studio.OffsetRange };
        float[] maxs = { 1f, 180f, studio.OffsetRange, studio.OffsetRange };
        float[] starts = { 0.39f, 0f, 0f, 0f };
        var sliders = new Slider[4];
        for (int i = 0; i < 4; i++)
        {
            float y = 108f - i * 84f;
            TextMeshProUGUI label = LocLabel(MakeUiLabel(canvas, "Label" + i, new Vector2(-235f, y), new Vector2(150f, 60f), 30f, font, ""), keys[i]);
            label.alignment = TextAlignmentOptions.Left;
            sliders[i] = MakeGunSlider(canvas, "Slider_" + events[i], new Vector2(80f, y), new Vector2(440f, 60f), mins[i], maxs[i], starts[i], udon, events[i]);
        }
        studio.PanelSize = sliders[0];
        studio.PanelRot = sliders[1];
        studio.PanelX = sliders[2];
        studio.PanelY = sliders[3];
        Image mirror = DecalButton(canvas, studio, font, "MIRROR: OFF", new Vector2(0f, -212f), new Vector2(400f, 68f), ACO_DecalStudio.ACT_MIRROR, 1, 30f);
        AddButtonIcon(mirror, LoadIcon("mirror"), 40f, IconColor);
        studio.PanelMirrorText = mirror.GetComponentInChildren<TextMeshProUGUI>(true);
        if (udon == null) { Debug.LogError("[ACO] 데칼 건 미니 패널: 스튜디오 UdonBehaviour를 찾지 못해 슬라이더를 연결하지 못했습니다.", studio); }
        canvas.gameObject.SetActive(false);
        g.Panel = canvas.gameObject;
    }

    /// 미니 패널 가로 슬라이더: 홈(가는 줄) + 손잡이, 줄 전체가 누름 판(투명). 값이 바뀌면 스튜디오의 evt를 부른다.
    private static Slider MakeGunSlider(RectTransform parent, string name, Vector2 pos, Vector2 size, float min, float max, float value, VRC.Udon.UdonBehaviour udon, string evt)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = 0;
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        Image hit = go.AddComponent<Image>();
        hit.color = new Color(1f, 1f, 1f, 0f);
        go.GetComponent<CanvasRenderer>().cullTransparentMesh = false;   // 투명해도 UI 레이캐스트를 받게
        MakeUiBox(rt, "Track", Vector2.zero, new Vector2(size.x, 12f), new Color(0.14f, 0.34f, 0.2f, 1f));
        if (min < 0f) { MakeUiBox(rt, "Center", Vector2.zero, new Vector2(3f, 26f), new Color(0.35f, 1f, 0.45f, 0.45f)); }   // 가운데 눈금은 ±값(회전 · 좌우 · 상하)만
        GameObject area = new GameObject("HandleArea", typeof(RectTransform));
        area.layer = 0;
        RectTransform ar = area.GetComponent<RectTransform>();
        ar.SetParent(rt, false);
        ar.anchorMin = Vector2.zero;
        ar.anchorMax = Vector2.one;
        ar.offsetMin = new Vector2(18f, 0f);
        ar.offsetMax = new Vector2(-18f, 0f);
        GameObject handle = new GameObject("Handle", typeof(RectTransform));
        handle.layer = 0;
        RectTransform hr = handle.GetComponent<RectTransform>();
        hr.SetParent(ar, false);
        hr.sizeDelta = new Vector2(36f, 0f);
        Image himg = handle.AddComponent<Image>();
        himg.color = new Color(0.45f, 1f, 0.55f, 1f);
        himg.raycastTarget = false;
        Slider s = go.AddComponent<Slider>();
        s.navigation = new Navigation { mode = Navigation.Mode.None };
        s.targetGraphic = himg;
        s.handleRect = hr;
        s.direction = Slider.Direction.LeftToRight;
        s.minValue = min;
        s.maxValue = max;
        s.wholeNumbers = false;
        s.SetValueWithoutNotify(value);
        if (udon != null) { UnityEditor.Events.UnityEventTools.AddStringPersistentListener(s.onValueChanged, udon.SendCustomEvent, evt); }
        return s;
    }

    /// 데칼 건 홀로그램 화살표: 튜토리얼 화살표와 같은 메시 · 재질(녹색 가산 두 겹 + 링 두 개)을 작게(길이 0.16m). 건의 자식이 아니라 스튜디오 루트 아래 — 스크립트가 건 위에 곧게 세운다.
    private static void BuildDecalGunMarker(Transform root, ACO_DecalGun gun)
    {
        const float len = 0.16f;
        Mesh arrow = SaveMesh(TutArrowMesh(len, len * 0.22f, len * 0.62f, len * 0.44f), "ACO_DecalArrow");
        Mesh ring = SaveMesh(TutRingMesh(len * 0.36f, len * 0.42f, 48), "ACO_DecalArrowRing");
        Material fill = TutHoloMaterial("ACO_TutHoloFill", new Color(0.08f, 0.5f, 0.18f, 0.45f));
        Material glow = TutHoloMaterial("ACO_TutHoloGlow", new Color(0.15f, 0.9f, 0.32f, 0.28f));
        var marker = new GameObject("GunMarker").transform;
        marker.SetParent(root, false);
        marker.position = gun.transform.position + Vector3.up * gun.MarkerHeight;
        for (int k = 0; k < 3; k++)
        {
            GameObject a = TutMeshObject(marker, k == 0 ? "ArrowCore" : $"ArrowGlow{k}", arrow, k == 0 ? fill : glow);
            a.transform.localPosition = Vector3.up * (-0.004f * k);
            a.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            a.transform.localScale = Vector3.one * (1f + 0.06f * k);
        }
        var rings = new Transform[2];
        for (int k = 0; k < 2; k++)
        {
            GameObject r = TutMeshObject(marker, $"Ring{k + 1}", ring, glow);
            r.transform.localPosition = Vector3.up * (len * 0.16f + len * 0.2f * k);
            r.transform.localScale = new Vector3(1f - 0.25f * k, 1f, 1f - 0.25f * k);
            rings[k] = r.transform;
        }
        gun.Marker = marker;
        gun.MarkerRings = rings;
    }

    /// 데칼 스튜디오 탭 내용 묶음(6-193) — 캔버스 전체를 덮어 자식 자리가 캔버스 좌표와 같다.
    private static RectTransform DecalTabPage(RectTransform canvas, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(canvas, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        return rt;
    }

    private static Image DecalButton(RectTransform parent, ACO_DecalStudio studio, TMP_FontAsset font, string label, Vector2 pos, Vector2 size, int action, int step, float fontSize)
    {
        Image img = MakeUiButton(parent, $"Btn_{action}_{step}_{label}", pos, size, font, label, fontSize);
        ACO_DecalButton b = img.gameObject.AddUdonSharpComponent<ACO_DecalButton>();
        b.Studio = studio;
        b.Action = action;
        b.Step = step;
        WireClick(img.GetComponent<Button>(), b);
        return img;
    }

    // ───────────── TAC 네임 패널 ─────────────

    /// TAC 네임(콜사인) 패널: 월드 UI 판 1.4 x 0.6m — 제목, 입력 칸(UI InputField — VRChat 키보드, 입력 끝나면 저장), SET · CLEAR, 지금 콜사인·안내 글자.
    /// 콜사인 패널 아래에 붙는 헐넘버 패널(같은 ACO_TacName이 맡는다).
    private static void AddHullPanel(GameObject root, ACO_TacName tac, TMP_FontAsset font, Font legacy)
    {
        RectTransform canvas = MakeUiPanel(root.transform, 1400f, 340f);
        canvas.gameObject.name = "HullPanel";
        canvas.localPosition += Vector3.down * 0.49f;
        LocLabel(MakeUiText(canvas, "Title", new Vector2(0f, 125f), new Vector2(1300f, 70f), 48f, font, ""), "tac.hull.title");
        GameObject field = new GameObject("HullInput", typeof(RectTransform));
        RectTransform fr = field.GetComponent<RectTransform>();
        fr.SetParent(canvas, false);
        fr.anchoredPosition = new Vector2(-150f, 20f);
        fr.sizeDelta = new Vector2(900f, 100f);
        Image bg = field.AddComponent<Image>();
        bg.color = new Color(0.05f, 0.14f, 0.08f, 1f);
        InputField input = field.AddComponent<InputField>();
        input.characterLimit = tac.HullMaxLength;
        // 키보드 이동(Navigation) 끔 — Automatic이면 입력을 마친 칸이 선택된 채 남아 WASD(UI 이동)로 옆 칸이 선택되고 켜져 걷는 키가 글자로 들어갔다(사용자 "헐넘버에 wasdwds")
        input.navigation = new Navigation { mode = Navigation.Mode.None };
        input.lineType = InputField.LineType.SingleLine;
        Text txt = NewLegacyText(fr, "Text", legacy, "", new Color(0.35f, 1f, 0.45f, 1f));
        Text ph = NewLegacyText(fr, "Placeholder", legacy, "A-Z 0-9  (MAX 6)", new Color(0.35f, 0.55f, 0.4f, 1f));
        ph.fontStyle = FontStyle.Italic;
        input.textComponent = txt;
        input.placeholder = ph;
        input.targetGraphic = bg;
        var udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(tac);
        if (udon != null) { UnityEditor.Events.UnityEventTools.AddStringPersistentListener(input.onEndEdit, udon.SendCustomEvent, "SubmitHull"); }
        Image set = LocButton(MakeUiButton(canvas, "SetHull", new Vector2(460f, 20f), new Vector2(240f, 100f), font, "SET", 46f), "tac.set");
        WireEvent(set.GetComponent<Button>(), tac, "SubmitHull");
        Image clear = LocButton(MakeUiButton(canvas, "ClearHull", new Vector2(460f, -100f), new Vector2(240f, 80f), font, "CLEAR", 36f), "tac.clear");
        WireEvent(clear.GetComponent<Button>(), tac, "ClearHull");
        tac.HullText = MakeUiText(canvas, "HullCurrent", new Vector2(-150f, -100f), new Vector2(900f, 70f), 34f, font, "YOUR HULL NUMBER: -");
        tac.HullText.alignment = TextAlignmentOptions.Left;
        tac.HullInput = input;
    }

    // ───────────── 기체 표시(헐넘버·이름·킬마크) ─────────────

    private const string MarkFontPath = "Assets/ACO_Addon/Fonts/ACO_MarkFont.asset";
    private const string MarkFontSource = "Assets/ACO_Addon/Fonts/BlackOpsOne-Regular.ttf";
    // 콜사인·헐넘버 입력 규칙과 같은 글자만 담은 고정 폰트 — 빌드에 폰트 파일이 들어가지 않는다
    // 밑줄은 쓰지 않지만 없으면 TextMeshPro가 경고를 낸다
    private const string MarkFontChars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_ ";
    private const string MarkMaterialPath = "Assets/ACO_Addon/Generated/ACO_MarkText.mat";
    private const string MarkIconPath = "Assets/ACO_Addon/Textures/Marks/ACO_KillMarks.png";
    private const string MarkIconMaterialPath = "Assets/ACO_Addon/Generated/ACO_MarkIcons.mat";

    private static TMP_FontAsset EnsureMarkFont()
    {
        TMP_FontAsset asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(MarkFontPath);
        if (asset != null)
        {
            if (!asset.HasCharacter('_'))
            {
                asset.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                asset.TryAddCharacters(MarkFontChars, out string _);
                asset.atlasPopulationMode = AtlasPopulationMode.Static;
                EditorUtility.SetDirty(asset);
            }
            return asset;
        }
        Font source = AssetDatabase.LoadAssetAtPath<Font>(MarkFontSource);
        if (source == null) { Debug.LogWarning($"[ACO] 기체 표시 폰트가 없습니다: {MarkFontSource}"); return null; }
        asset = TMP_FontAsset.CreateFontAsset(source, 64, 6, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 512, 512, AtlasPopulationMode.Dynamic, false);
        if (asset == null) { Debug.LogWarning("[ACO] 기체 표시 폰트를 만들지 못했습니다."); return null; }
        asset.name = "ACO_MarkFont";
        AssetDatabase.CreateAsset(asset, MarkFontPath);
        // 아틀라스와 머티리얼은 폰트 에셋 안에 넣어야 저장된다
        asset.atlasTexture.name = "ACO_MarkFont Atlas";
        AssetDatabase.AddObjectToAsset(asset.atlasTexture, asset);
        asset.material.name = "ACO_MarkFont Material";
        AssetDatabase.AddObjectToAsset(asset.material, asset);
        if (!asset.TryAddCharacters(MarkFontChars, out string missing)) { Debug.LogWarning($"[ACO] 기체 표시 폰트에 없는 글자: {missing}"); }
        asset.atlasPopulationMode = AtlasPopulationMode.Static;
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssets();
        return asset;
    }

    private static Material EnsureMarkIconMaterial(Shader shader)
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MarkIconMaterialPath);
        if (material != null) { return material; }
        if (AssetImporter.GetAtPath(MarkIconPath) is TextureImporter importer)
        {
            importer.sRGBTexture = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }
        material = new Material(shader) { name = "ACO_MarkIcons" };
        material.SetFloat("_FadeStart", 1500f);
        material.SetFloat("_FadeEnd", 1800f);
        material.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(MarkIconPath));
        AssetDatabase.CreateAsset(material, MarkIconMaterialPath);
        return material;
    }

    private static TextMeshPro MakeMark(Transform parent, string name, Vector3 pos, float yaw, Vector2 size, float fontSize, TMP_FontAsset font, Material material)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        TextMeshPro t = go.AddComponent<TextMeshPro>();
        t.font = font;
        t.fontSharedMaterial = material;
        t.fontSize = fontSize;
        t.alignment = TextAlignmentOptions.Center;
        t.enableWordWrapping = false;
        t.overflowMode = TextOverflowModes.Truncate;
        t.rectTransform.sizeDelta = size;
        t.text = "";
        go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return t;
    }

    private static MeshFilter MakeKillMark(Transform parent, string name, Vector3 pos, float yaw, Material material)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        MeshFilter filter = go.AddComponent<MeshFilter>();
        MeshRenderer r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return filter;
    }

    private const string KillPreviewPath = "Assets/ACO_Addon/Generated/ACO_KillMarkPreview.asset";
    private const int KillPreviewKills = 199;   // 평소 가장 넓은 모양: 100 하나, 10 아홉, 1 아홉

    /// 킬마크는 실행 중에 메시를 만들어 에디터에 보이지 않는다 — 자리를 잡도록 넓은 경우의 모양을 넣어 둔다.
    /// 실행하면 ACO_VehicleMarks가 실제 값으로 바꾼다. 크기·칸 수를 고쳤으면 Bake가 다시 만든다.
    private static bool ApplyKillPreview(ACO_VehicleMarks marks)
    {
        if (marks == null || marks.KillFilters == null) { return false; }
        int hundreds = KillPreviewKills / 100;
        int tens = KillPreviewKills / 10 % 10;
        int n = hundreds + tens + KillPreviewKills % 10;
        var v = new Vector3[n * 4];
        var uv = new Vector2[n * 4];
        var c = new Color[n * 4];
        var tris = new int[n * 6];
        int cols = Mathf.Max(marks.IconColumns, 1);
        int rows = (n + cols - 1) / cols;
        float size = marks.IconSize;
        const float cell = 1f / 3f;
        for (int i = 0; i < n; i++)
        {
            int kind = i < hundreds ? 2 : (i < hundreds + tens ? 1 : 0);
            int row = i / cols;
            int inRow = row < rows - 1 ? cols : n - row * cols;
            float x = (i % cols - inRow * 0.5f) * size;
            float y = (rows * 0.5f - row - 1f) * size;
            int b = i * 4;
            v[b] = new Vector3(x, y, 0f);
            v[b + 1] = new Vector3(x, y + size, 0f);
            v[b + 2] = new Vector3(x + size, y + size, 0f);
            v[b + 3] = new Vector3(x + size, y, 0f);
            float u = kind * cell;
            uv[b] = new Vector2(u, 0f);
            uv[b + 1] = new Vector2(u, 1f);
            uv[b + 2] = new Vector2(u + cell, 1f);
            uv[b + 3] = new Vector2(u + cell, 0f);
            for (int k = 0; k < 4; k++) { c[b + k] = marks.IconColor; }
            int t = i * 6;
            tris[t] = b;
            tris[t + 1] = b + 1;
            tris[t + 2] = b + 2;
            tris[t + 3] = b;
            tris[t + 4] = b + 2;
            tris[t + 5] = b + 3;
        }
        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(KillPreviewPath);
        if (mesh == null)
        {
            mesh = new Mesh { name = "ACO_KillMarkPreview" };
            AssetDatabase.CreateAsset(mesh, KillPreviewPath);
        }
        mesh.Clear();
        mesh.vertices = v;
        mesh.uv = uv;
        mesh.colors = c;
        mesh.triangles = tris;
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        bool changed = false;
        foreach (MeshFilter f in marks.KillFilters)
        {
            if (f == null || f.sharedMesh == mesh) { continue; }
            f.sharedMesh = mesh;
            changed = true;
        }
        return changed;
    }

    /// 기체 하나에 표시를 만든다. 자리는 FA-18 기준 어림값 — 프리팹에서 옮겨 맞춘다.
    private static void AddVehicleMarks(Transform vehicle, SaccFlightAndVehicles.SaccEntity entity)
    {
        TMP_FontAsset font = EnsureMarkFont();
        Shader shader = Shader.Find("ACO/MarkText");
        if (font == null || shader == null) { Debug.LogWarning("[ACO] 기체 표시: 폰트나 셰이더 ACO/MarkText를 찾지 못했습니다."); return; }
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MarkMaterialPath);
        if (material == null)
        {
            material = new Material(shader) { name = "ACO_MarkText" };
            material.SetTexture("_MainTex", font.atlasTexture);
            material.SetFloat("_FadeStart", 1500f);   // 관전 망원 최대 거리까지 글자를 남긴다
            material.SetFloat("_FadeEnd", 1800f);
            AssetDatabase.CreateAsset(material, MarkMaterialPath);
        }
        Material icons = EnsureMarkIconMaterial(shader);
        var go = new GameObject("ACO_Marks");
        go.transform.SetParent(vehicle, false);
        ACO_VehicleMarks marks = go.AddUdonSharpComponent<ACO_VehicleMarks>();
        var holder = new GameObject("Marks");
        holder.transform.SetParent(go.transform, false);
        var hull = new TextMeshPro[2];
        var names = new TextMeshPro[2];
        var kills = new MeshFilter[2];
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1f : 1f;
            string tag = i == 0 ? "_L" : "_R";
            float yaw = -side * 90f;   // 글자는 뒤(-Z)에서 읽힌다 — 바깥에서 보면 바로 읽히게
            hull[i] = MakeMark(holder.transform, "Hull" + tag, new Vector3(side * 1.75f, 2.2f, -6.4f), yaw, new Vector2(1.6f, 0.6f), 4f, font, material);
            names[i] = MakeMark(holder.transform, "Name" + tag, new Vector3(side * 0.66f, 1.1f, 4.3f), yaw, new Vector2(1.4f, 0.16f), 1f, font, material);
            kills[i] = MakeKillMark(holder.transform, "Kills" + tag, new Vector3(side * 0.66f, 0.9f, 4.3f), yaw, icons);
        }
        marks.EntityControl = entity;
        marks.Root = holder;
        marks.HullTexts = hull;
        marks.NameTexts = names;
        marks.KillFilters = kills;
        ApplyKillPreview(marks);
        EnsureFlapMarks(vehicle, marks);
        EnsureFinMarks(vehicle, marks);
        ACO_SyncModeFixer.FixHierarchy(go, false);
    }

    /// 글자는 RectTransform이라 자리가 anchoredPosition에 있다(localPosition은 비어 있을 수 있다). 바뀌었으면 true.
    private static bool CopyMarkPose(Transform from, Transform to)
    {
        bool changed = to.localRotation != from.localRotation || to.localScale != from.localScale;
        to.localRotation = from.localRotation;
        to.localScale = from.localScale;
        if (from is RectTransform a && to is RectTransform b)
        {
            changed |= b.anchoredPosition3D != a.anchoredPosition3D || b.sizeDelta != a.sizeDelta;
            b.anchoredPosition3D = a.anchoredPosition3D;
            b.sizeDelta = a.sizeDelta;
            TextMeshPro ta = from.GetComponent<TextMeshPro>();
            TextMeshPro tb = to.GetComponent<TextMeshPro>();
            if (ta != null && tb != null && tb.fontSize != ta.fontSize)
            {
                tb.fontSize = ta.fontSize;
                changed = true;
            }
            return changed;
        }
        changed |= to.localPosition != from.localPosition;
        to.localPosition = from.localPosition;
        return changed;
    }

    private static void CopyMarkPoses(Transform from, Transform to)
    {
        foreach (Transform source in from)
        {
            Transform copy = to.Find(source.name);
            if (copy == null) { continue; }
            Undo.RecordObject(copy, "ACO marks");
            if (!CopyMarkPose(source, copy)) { continue; }
            PrefabUtility.RecordPrefabInstancePropertyModifications(copy);
            EditorUtility.SetDirty(copy);
        }
    }

    // ───────────── 플랩 헐넘버(6-190) ─────────────

    /// 플랩 헐넘버 판 이름(플랩 본 바로 아래).
    public const string FlapMarkName = "ACO_FlapHull";
    /// 뒷전 플랩 본(FA-18 Armature). 없는 기체는 플랩 표시를 건너뛴다.
    private static readonly string[] FlapBones = { "Flap.L", "Flap.R" };
    // 본 좌표(FA-18 Flap 본: x = 윗면 쪽(오른쪽 본은 반대), y = 바깥쪽 날개 길이, z = 앞 — 경첩). 판 바깥 끝 = 본에서 2.0m(플랩 끝 2.15~2.3m),
    // 판 가운데 = 경첩 뒤 0.6m(바깥쪽 시위 약 0.9m), 윗면 위 0.11m(MarkText가 카메라 쪽으로 당겨 묻히지 않는다).
    private static readonly Vector3 FlapMarkPos = new Vector3(0.11f, 0.85f, -0.6f);
    private static readonly Vector2 FlapMarkSize = new Vector2(2.3f, 0.7f);
    private const float FlapMarkFontMax = 5f;
    private const float FlapMarkFontMin = 3f;

    private static Transform FindDeep(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) { if (t.name == name) { return t; } }
        return null;
    }

    /// 플랩 본 아래에 헐넘버 판을 만든다. 글자는 윗면에 눕고 위쪽이 경첩(앞)을 본다 — 플랩을 내리면 뒤 · 옆에서 바로 읽힌다(실기처럼).
    /// 바깥쪽 맞춤: 뒤에서 볼 때 왼쪽 플랩은 왼쪽 정렬, 오른쪽 플랩은 오른쪽 정렬. 길면 판에 맞게 줄어든다.
    private static TextMeshPro MakeFlapMark(Transform bone, Transform vehicle, ACO_VehicleMarks marks, TMP_FontAsset font, Material material)
    {
        float up = Vector3.Dot(bone.right, vehicle.up) >= 0f ? 1f : -1f;   // 오른쪽 플랩 본은 x가 아래
        bool left = vehicle.InverseTransformPoint(bone.position).x < 0f;
        TextMeshPro t = MakeMark(bone, FlapMarkName, Vector3.zero, 0f, FlapMarkSize, FlapMarkFontMax, font, material);
        t.rectTransform.localRotation = Quaternion.LookRotation(new Vector3(-up, 0f, 0f), Vector3.forward);   // 글자 앞면(-Z) = 윗면
        t.rectTransform.anchoredPosition3D = new Vector3(FlapMarkPos.x * up, FlapMarkPos.y, FlapMarkPos.z);
        t.alignment = left ? TextAlignmentOptions.Left : TextAlignmentOptions.Right;
        t.enableAutoSizing = true;
        t.fontSizeMax = FlapMarkFontMax;
        t.fontSizeMin = FlapMarkFontMin;
        TextMeshPro hull = marks.HullTexts != null && marks.HullTexts.Length > 0 ? marks.HullTexts[0] : null;
        if (hull != null) { t.color = hull.color; }
        return t;
    }

    /// 기체(또는 격납고 샘플)의 플랩 헐넘버 판을 갖추고 ACO_VehicleMarks.FlapTexts를 잇는다. 바꿨으면 true.
    public static bool EnsureFlapMarks(Transform vehicle, ACO_VehicleMarks marks)
    {
        if (vehicle == null || marks == null) { return false; }
        TMP_FontAsset font = EnsureMarkFont();
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MarkMaterialPath);
        if (font == null || material == null) { return false; }
        bool changed = false;
        var list = new List<TextMeshPro>();
        foreach (string boneName in FlapBones)
        {
            Transform bone = FindDeep(vehicle, boneName);
            if (bone == null) { continue; }
            Transform t = bone.Find(FlapMarkName);
            TextMeshPro tmp = t != null ? t.GetComponent<TextMeshPro>() : null;
            if (tmp == null)
            {
                tmp = MakeFlapMark(bone, vehicle, marks, font, material);
                changed = true;
            }
            list.Add(tmp);
        }
        // 다른 형식 판(F-35B 6-376 · F-14 6-413)은 남긴다 — F-14 판을 빼먹어 스튜디오 미리보기의 F-14 플랩 헐넘버가 글자를 못 받았다(2026-12-07)
        if (marks.FlapTexts != null) { foreach (TextMeshPro x in marks.FlapTexts) { if (x != null && (x.name.EndsWith(ACO_F35BMarks.Suffix) || x.name.EndsWith(ACO_F14Marks.Suffix))) { list.Add(x); } } }
        bool same = marks.FlapTexts != null && marks.FlapTexts.Length == list.Count;
        for (int i = 0; same && i < list.Count; i++) { same = marks.FlapTexts[i] == list[i]; }
        if (!same)
        {
            marks.FlapTexts = list.ToArray();
            EditorUtility.SetDirty(marks);
            changed = true;
        }
        return changed;
    }

    /// 격납고 샘플의 플랩 판을 기체 프리팹의 자리 · 크기에 맞춘다(프리팹에서 옮기면 Bake가 따라간다).
    private static void CopyFlapMarkPoses(Transform fromVehicle, Transform toVehicle)
    {
        foreach (string boneName in FlapBones)
        {
            Transform fb = FindDeep(fromVehicle, boneName);
            Transform tb = FindDeep(toVehicle, boneName);
            Transform from = fb != null ? fb.Find(FlapMarkName) : null;
            Transform to = tb != null ? tb.Find(FlapMarkName) : null;
            if (from == null || to == null) { continue; }
            Undo.RecordObject(to, "ACO marks");
            if (!CopyMarkPose(from, to)) { continue; }
            PrefabUtility.RecordPrefabInstancePropertyModifications(to);
            EditorUtility.SetDirty(to);
        }
    }

    /// flap-hull-1(6-190): 씬 플레이어 기체의 프리팹 · 격납고 샘플에 플랩 헐넘버를 넣는다(EnsureVehicleMarks가 빠진 것만 채운다).
    public static void InstallFlapMarks()
    {
        foreach (ACO_VehicleUpgrades up in Object.FindObjectsOfType<ACO_VehicleUpgrades>(true))
        {
            var entity = up.GetComponentInParent<SaccFlightAndVehicles.SaccEntity>(true);
            if (entity != null) { EnsureVehicleMarks(entity, null); }
        }
        ACO_DecalStudio studio = Object.FindObjectOfType<ACO_DecalStudio>(true);
        if (studio == null || studio.SampleRoot == null) { return; }
        foreach (ACO_VehicleUpgrades up in Object.FindObjectsOfType<ACO_VehicleUpgrades>(true))
        {
            var entity = up.GetComponentInParent<SaccFlightAndVehicles.SaccEntity>(true);
            if (entity != null) { EnsurePreviewMarks(studio.SampleRoot, entity); }
            break;
        }
    }

    /// 기체 표시 → 같은 기체의 데칼(ACO_Decals) 연결(6-194 — 자유 비행 빈 기체에 마지막 조종사 표시). 바꿨으면 true.
    public static bool LinkMarksDecal(Transform entity)
    {
        Transform m = entity != null ? entity.Find("ACO_Marks") : null;
        ACO_VehicleMarks marks = m != null ? m.GetComponent<ACO_VehicleMarks>() : null;
        ACO_VehicleDecal decal = entity != null ? entity.GetComponentInChildren<ACO_VehicleDecal>(true) : null;
        if (marks == null || decal == null || marks.Decal == decal) { return false; }
        Undo.RecordObject(marks, "ACO marks");
        marks.Decal = decal;
        EditorUtility.SetDirty(marks);
        PrefabUtility.RecordPrefabInstancePropertyModifications(marks);
        return true;
    }

    /// 기체 프리팹 하나만 고치면 모든 기체가 같은 자리에 표시된다. 프리팹이 아니면 씬의 기체에 넣는다.
    /// SaccEntity는 프리팹 루트가 아닐 수 있다(FA-18은 자식 F/A-18E) — 그 아래에 둔다.
    /// template: 처음 넣을 때 따를 자리(먼저 샘플 기체에서 잡은 자리).
    public static void EnsureVehicleMarks(SaccFlightAndVehicles.SaccEntity entity, Transform template)
    {
        EnsureMarkFont();
        string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(entity.gameObject);
        if (string.IsNullOrEmpty(path))
        {
            Transform here = entity.transform.Find("ACO_Marks");
            if (here != null)
            {
                ApplyKillPreview(here.GetComponent<ACO_VehicleMarks>());
                EnsureFlapMarks(entity.transform, here.GetComponent<ACO_VehicleMarks>());
                EnsureFinMarks(entity.transform, here.GetComponent<ACO_VehicleMarks>());
                LinkMarksDecal(entity.transform);
                return;
            }
            AddVehicleMarks(entity.transform, entity);
            Transform made = entity.transform.Find("ACO_Marks/Marks");
            if (template != null && made != null) { CopyMarkPoses(template, made); }
            return;
        }
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var e = root.GetComponentInChildren<SaccFlightAndVehicles.SaccEntity>(true);
            if (e == null)
            {
                Debug.LogWarning($"[ACO] 기체 표시: {path}에서 SaccEntity를 찾지 못했습니다.");
                return;
            }
            Transform existing = e.transform.Find("ACO_Marks");
            if (existing != null)
            {
                bool changed = ApplyKillPreview(existing.GetComponent<ACO_VehicleMarks>());
                changed |= LinkMarksDecal(e.transform);
                if (EnsureFlapMarks(e.transform, existing.GetComponent<ACO_VehicleMarks>()))
                {
                    changed = true;
                    Debug.Log($"[ACO] 플랩 헐넘버를 넣었습니다: {path} — 자리는 Armature/F-18/Flap.L · Flap.R 아래 {FlapMarkName}에서 옮기세요.");
                }
                if (EnsureFinMarks(e.transform, existing.GetComponent<ACO_VehicleMarks>()))
                {
                    changed = true;
                    Debug.Log($"[ACO] 꼬리 헐넘버를 넣었거나 크기 · 자리를 다시 맞췄습니다(6-368): {path} — 자리는 ACO_Marks/Marks/Fin_L · Fin_R.");
                }
                if (changed) { PrefabUtility.SaveAsPrefabAsset(root, path); }
                return;
            }
            AddVehicleMarks(e.transform, e);
            Transform marks = e.transform.Find("ACO_Marks/Marks");
            if (template != null && marks != null) { CopyMarkPoses(template, marks); }
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Debug.Log($"[ACO] 기체 표시를 넣었습니다: {path} — 글자 자리는 프리팹의 ACO_Marks/Marks 아래에서 옮기세요.");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    /// 격납고 샘플 기체에 내 표시를 얹고, 기체 프리팹에서 맞춘 자리를 그대로 복사한다 — 자리는 프리팹 한 곳만 고치면 된다.
    public static void EnsurePreviewMarks(Transform sample, SaccFlightAndVehicles.SaccEntity vehicle)
    {
        if (sample == null || vehicle == null) { return; }
        if (sample.Find("ACO_Marks") == null)
        {
            AddVehicleMarks(sample, null);
            Debug.Log("[ACO] 격납고 샘플 기체에 기체 표시를 넣었습니다.");
        }
        ApplyKillPreview(sample.Find("ACO_Marks").GetComponent<ACO_VehicleMarks>());
        EnsureFinMarks(sample, sample.Find("ACO_Marks").GetComponent<ACO_VehicleMarks>());
        Transform to = sample.Find("ACO_Marks/Marks");
        string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(vehicle.gameObject);
        GameObject asset = string.IsNullOrEmpty(path) ? vehicle.gameObject : AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var e = asset != null ? asset.GetComponentInChildren<SaccFlightAndVehicles.SaccEntity>(true) : null;
        Transform from = e != null ? e.transform.Find("ACO_Marks/Marks") : null;
        if (to != null && from != null) { CopyMarkPoses(from, to); }
        EnsureFlapMarks(sample, sample.Find("ACO_Marks").GetComponent<ACO_VehicleMarks>());
        if (e != null) { CopyFlapMarkPoses(e.transform, sample); }
    }

    public static void CreateTacNamePanelPrefab()
    {
        EnsureFolder("Assets/ACO_Addon", "Prefabs");
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null) { Debug.LogError($"[ACO] TMP 폰트를 찾지 못했습니다: {FontPath}"); return; }
        Font legacy = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (legacy == null) { legacy = Resources.GetBuiltinResource<Font>("Arial.ttf"); }

        GameObject root = new GameObject("ACO_TacNamePanel");
        ACO_TacName tac = root.AddUdonSharpComponent<ACO_TacName>();
        RectTransform canvas = MakeUiPanel(root.transform, 1400f, 600f);
        LocLabel(MakeUiText(canvas, "Title", new Vector2(0f, 235f), new Vector2(1300f, 80f), 56f, font, ""), "tac.title");
        LocLabel(MakeUiLabel(canvas, "Hint", new Vector2(0f, 170f), new Vector2(1300f, 50f), 30f, font, ""), "tac.hint");

        // 입력 칸: 배경 + InputField + 글자 + 자리표시
        GameObject field = new GameObject("Input", typeof(RectTransform));
        RectTransform fr = field.GetComponent<RectTransform>();
        fr.SetParent(canvas, false);
        fr.anchoredPosition = new Vector2(-150f, 60f);
        fr.sizeDelta = new Vector2(900f, 110f);
        Image fbg = field.AddComponent<Image>();
        fbg.color = new Color(0.05f, 0.14f, 0.08f, 1f);
        InputField input = field.AddComponent<InputField>();
        input.characterLimit = 12;
        // 키보드 이동(Navigation) 끔 — Automatic이면 입력을 마친 칸이 선택된 채 남아 WASD(UI 이동)로 옆 칸이 선택되고 켜져 걷는 키가 글자로 들어갔다(사용자 "헐넘버에 wasdwds")
        input.navigation = new Navigation { mode = Navigation.Mode.None };
        input.lineType = InputField.LineType.SingleLine;
        Text txt = NewLegacyText(fr, "Text", legacy, "", new Color(0.35f, 1f, 0.45f, 1f));
        Text ph = NewLegacyText(fr, "Placeholder", legacy, "ENTER CALLSIGN", new Color(0.35f, 0.55f, 0.4f, 1f));
        ph.fontStyle = FontStyle.Italic;
        input.textComponent = txt;
        input.placeholder = ph;
        input.targetGraphic = fbg;
        var udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(tac);
        if (udon != null) { UnityEditor.Events.UnityEventTools.AddStringPersistentListener(input.onEndEdit, udon.SendCustomEvent, "Submit"); }

        Image set = LocButton(MakeUiButton(canvas, "Set", new Vector2(460f, 60f), new Vector2(240f, 110f), font, "SET", 50f), "tac.set");
        WireEvent(set.GetComponent<Button>(), tac, "Submit");
        Image clear = LocButton(MakeUiButton(canvas, "Clear", new Vector2(460f, -75f), new Vector2(240f, 90f), font, "CLEAR", 40f), "tac.clear");
        WireEvent(clear.GetComponent<Button>(), tac, "ClearName");

        tac.CurrentText = MakeUiText(canvas, "Current", new Vector2(-150f, -75f), new Vector2(900f, 70f), 34f, font, "YOUR CALLSIGN: -");
        tac.CurrentText.alignment = TextAlignmentOptions.Left;
        tac.MessageText = MakeUiText(canvas, "Message", new Vector2(0f, -200f), new Vector2(1300f, 60f), 32f, font, "");
        tac.Input = input;
        AddHullPanel(root, tac, font, legacy);

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/ACO_TacNamePanel.prefab");
        ACO_PrefabVersions.Stamp("ACO_TacNamePanel");
        ACO_PrefabBuilder.DestroyAfterSetup(root);
        AssetDatabase.SaveAssets();
        Debug.Log($"[ACO] TAC 네임 패널 프리팹 생성 완료: {AssetDatabase.GetAssetPath(prefab)} — 격납고 등에 두고 Bake하면 표적 마커(아군기 콜사인)에 연결됩니다.");
        Selection.activeObject = prefab;
    }

    /// BGM 패널 프리팹(ACO_BgmPanel): 볼륨 −/+와 상황별 BGM 켜기/끄기. 씬에 두면 Bake가 ACO_Bgm·버튼 효과음을 잇는다.
    public static void CreateBgmPanelPrefab()
    {
        EnsureFolder("Assets/ACO_Addon", "Prefabs");
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null) { Debug.LogError($"[ACO] TMP 폰트를 찾지 못했습니다: {FontPath}"); return; }

        GameObject root = new GameObject("ACO_BgmPanel");
        ACO_BgmPanel panel = root.AddUdonSharpComponent<ACO_BgmPanel>();
        // 판 4(6-220): 브리핑실 모니터 화면(0.57 × 0.33m, 1.73:1)에 맞춰 1080 × 625 — 씬에선 캔버스 0.00053배(루트 0.528)
        RectTransform canvas = MakeUiPanel(root.transform, BgmPanelW, BgmPanelH);
        LocLabel(MakeUiText(canvas, "Title", new Vector2(0f, 252f), new Vector2(1040f, 70f), 52f, font, ""), "bgm.title");
        LocLabel(MakeUiLabel(canvas, "Hint", new Vector2(0f, 202f), new Vector2(1040f, 40f), 26f, font, ""), "bgm.hint");

        // 지금 곡: 두 줄(상태 / 곡 이름) — 긴 이름은 줄여서 …
        MakeUiBox(canvas, "NowPlayingBox", new Vector2(0f, 100f), new Vector2(1010f, 130f), new Color(0f, 0f, 0f, 0.35f));
        TextMeshProUGUI now = MakeUiText(canvas, "NowPlaying", new Vector2(0f, 100f), new Vector2(970f, 120f), 38f, font, "NO MUSIC");
        now.overflowMode = TextOverflowModes.Ellipsis;
        now.lineSpacing = -10f;
        panel.NowPlayingText = now;

        Image down = MakeUiButton(canvas, "VolumeDown", new Vector2(-400f, -60f), new Vector2(160f, 110f), font, "-", 70f);
        WireEvent(down.GetComponent<Button>(), panel, "VolumeDown");
        Image up = MakeUiButton(canvas, "VolumeUp", new Vector2(400f, -60f), new Vector2(160f, 110f), font, "+", 70f);
        WireEvent(up.GetComponent<Button>(), panel, "VolumeUp");
        panel.VolumeText = MakeUiText(canvas, "Volume", new Vector2(0f, -60f), new Vector2(560f, 110f), 50f, font, "VOLUME  20%");

        // 판 5(2026-12-02): 켜기/끄기 줄을 나눠 오른쪽에 다시 불러오기(멈췄을 때 수동 복구)
        Image toggle = MakeUiButton(canvas, "Toggle", new Vector2(-150f, -212f), new Vector2(660f, 110f), font, "DYNAMIC BGM  ON", 46f);
        WireEvent(toggle.GetComponent<Button>(), panel, "Toggle");
        Image reload = LocButton(MakeUiButton(canvas, "Reload", new Vector2(330f, -212f), new Vector2(280f, 110f), font, "", 40f), "bgm.reload");
        WireEvent(reload.GetComponent<Button>(), panel, "Reload");
        panel.ToggleImage = toggle;
        panel.ToggleText = toggle.GetComponentInChildren<TextMeshProUGUI>(true);
        panel.OnColor = ButtonGreen;

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/ACO_BgmPanel.prefab");
        ACO_PrefabVersions.Stamp("ACO_BgmPanel");
        ACO_PrefabBuilder.DestroyAfterSetup(root);
        AssetDatabase.SaveAssets();
        Debug.Log($"[ACO] BGM 패널 프리팹 생성 완료: {AssetDatabase.GetAssetPath(prefab)} — 로비 등에 두고 Bake하세요.");
        Selection.activeObject = prefab;
    }

    public const float BgmPanelW = 1080f;
    public const float BgmPanelH = 625f;
    public const string VideoAudioTogglePrefab = "ACO_VideoAudioToggle";
    public const float VideoToggleW = 400f;
    public const float VideoToggleH = 56f;

    /// 영상 소리 토글(6-220, 프리팹 ACO_VideoAudioToggle): 선원실 TV 아래 셋톱박스 앞면(0.48 × 0.07m)에 붙는 버튼 하나 — "VIDEO SOUND NEAR / GLOBAL".
    /// 캔버스 0.001배 = 0.40 × 0.056m. Bake가 YamaPlayer 소리 · 효과음 · 번역 장치를 잇는다.
    public static void CreateVideoAudioTogglePrefab()
    {
        EnsureFolder("Assets/ACO_Addon", "Prefabs");
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null) { Debug.LogError($"[ACO] TMP 폰트를 찾지 못했습니다: {FontPath}"); return; }
        GameObject root = new GameObject(VideoAudioTogglePrefab);
        ACO_VideoAudioToggle tog = root.AddUdonSharpComponent<ACO_VideoAudioToggle>();
        RectTransform canvas = MakeUiPanel(root.transform, VideoToggleW, VideoToggleH);
        Image button = MakeUiButton(canvas, "Toggle", Vector2.zero, new Vector2(VideoToggleW - 4f, VideoToggleH - 4f), font, "VIDEO SOUND: NEAR", 30f);
        WireEvent(button.GetComponent<Button>(), tog, "Toggle");
        tog.Background = button;
        tog.Label = button.GetComponentInChildren<TextMeshProUGUI>(true);
        tog.GlobalColor = ButtonGreen;
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{VideoAudioTogglePrefab}.prefab");
        ACO_PrefabVersions.Stamp(VideoAudioTogglePrefab);
        ACO_PrefabBuilder.DestroyAfterSetup(root);
        AssetDatabase.SaveAssets();
        Debug.Log($"[ACO] 영상 소리 토글 프리팹 생성 완료: {AssetDatabase.GetAssetPath(prefab)} — 선원실 셋톱박스 앞에 두고 Bake하세요.");
    }

    private static Text NewLegacyText(RectTransform parent, string name, Font font, string text, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(24f, 8f);
        rt.offsetMax = new Vector2(-24f, -8f);
        Text t = go.AddComponent<Text>();
        t.font = font;
        t.fontSize = 60;
        t.alignment = TextAnchor.MiddleLeft;
        t.color = color;
        t.text = text;
        t.supportRichText = false;
        return t;
    }

    /// 버튼을 누르면 그 U# 스크립트의 eventName이 불리게 한다(UdonBehaviour.SendCustomEvent).
    private static void WireEvent(Button button, UdonSharp.UdonSharpBehaviour target, string eventName)
    {
        var udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(target);
        if (udon == null) { Debug.LogError($"[ACO] '{target.name}'의 UdonBehaviour를 찾지 못해 버튼을 연결하지 못했습니다.", target); return; }
        UnityEditor.Events.UnityEventTools.AddStringPersistentListener(button.onClick, udon.SendCustomEvent, eventName);
    }

    // ───────────── 비행 HUD ─────────────

    private static readonly Color FlightGreen = new Color(0f, 1f, 0f, 1f);
    private const float FlightTextScale = 1.5f;

    // 값 상자는 테이프 숫자 바깥에 둔다 — 안쪽에 두면 흘러가는 숫자와 겹친다
    private const float FlightValueBoxX = 21.6f;
    private const float FlightValueTextX = 19.2f;
    private const float FlightThrottleX = -26f;
    private const float FlightThrottleMarkX = -0.75f;
    private static readonly Vector3 FlightEcmTextPos = new Vector3(0f, 9.2f, 0f);
    private static readonly Vector3 FlightJamTextPos = new Vector3(0f, 10.9f, 0f);
    private static readonly Vector3 FlightIffTextPos = new Vector3(0f, 7.4f, 0f);

    /// 막대를 가리키는 > 표시(끝이 원점).
    private static Mesh ThrottleMarkMesh()
    {
        return SaveMesh(LineMesh("ACO_FHud_ThrottleMark", 0.09f,
            new Vector2(-0.8f, 0.45f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(-0.8f, -0.45f)), "ACO_FHud_ThrottleMark");
    }

    /// 비행 HUD 프리팹(ACO_FlightHud + ACO_Units): Root(머리 + 기체 자세로 움직인다) → Canvas(1단위 = 1°). 모두 UI 레이어, 선은 ACO/MarkerOverlay(맨 위), 글자는 TMP 오버레이.
    /// 씬에 하나 두면 Bake가 플레이어 기체(무장·랜딩기어 등)를 연결하고 SAV HUD를 숨긴다.
    public static void CreateFlightHudPrefab()
    {
        EnsureFolder("Assets/ACO_Addon", "Generated");
        EnsureFolder("Assets/ACO_Addon", "Prefabs");
        // 글꼴: Electronic Highway Sign(TMP 예제 — 없으면 기본 글꼴). 머티리얼은 그 글꼴 아틀라스로 오버레이 셰이더(맨 위에 그린다 — 글꼴의 기본 머티리얼을
        // 그대로 쓰면 깊이 검사를 해서 조종석 구조물에 가려 안 보인다)
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FlightFontPath);
        if (font == null)
        {
            Debug.LogWarning($"[ACO] 비행 HUD: 글꼴 {FlightFontPath}이 없어 기본 글꼴을 씁니다(TextMesh Pro 예제를 가져오면 생긴다).");
            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        }
        Shader lineShader = Shader.Find("ACO/MarkerOverlay");
        Shader textShader = Shader.Find("TextMeshPro/Distance Field Overlay");
        if (font == null || lineShader == null || textShader == null)
        {
            Debug.LogError($"[ACO] 비행 HUD: TMP 폰트({FontPath}) 또는 셰이더(ACO/MarkerOverlay, TextMeshPro/Distance Field Overlay)를 찾지 못했습니다.");
            return;
        }
        // 예제 글꼴은 동적 아틀라스(글자 20개만 들어 있고 빌드 때 비운다) — 출력 가능한 ASCII를 미리 넣고 정적으로 굳힌다(VRChat에서 글자가 빠지지 않게)
        if (font.atlasPopulationMode == AtlasPopulationMode.Dynamic)
        {
            var ascii = new System.Text.StringBuilder();
            for (int ch = 32; ch < 127; ch++) { ascii.Append((char)ch); }
            font.TryAddCharacters(ascii.ToString(), out string missing);
            font.atlasPopulationMode = AtlasPopulationMode.Static;
            EditorUtility.SetDirty(font);
            if (font.atlasTextures != null) { foreach (Texture2D t in font.atlasTextures) { if (t != null) { EditorUtility.SetDirty(t); } } }
            AssetDatabase.SaveAssets();
            Debug.Log($"[ACO] 비행 HUD 글꼴 '{font.name}': ASCII 글자를 아틀라스에 넣고 정적으로 바꿨습니다" + (string.IsNullOrEmpty(missing) ? "." : $"(글꼴에 없는 글자: {missing})."), font);
        }
        Material lineMat = LoadOrSaveMaterial(lineShader, FlightGreen, "ACO_FlightHudLine");
        string textMatPath = $"{GeneratedDir}/ACO_FlightHudTextOverlay.mat";
        Material textMat = AssetDatabase.LoadAssetAtPath<Material>(textMatPath);
        if (textMat != null && textMat.mainTexture != font.material.mainTexture)
        {
            // 글꼴이 바뀌었다 — 그 글꼴 머티리얼 값(아틀라스 포함)을 다시 복사한다
            textMat.CopyPropertiesFromMaterial(font.material);
            textMat.shader = textShader;
            EditorUtility.SetDirty(textMat);
        }
        if (textMat == null) { textMat = SaveAsset(new Material(font.material) { shader = textShader, name = "ACO_FlightHudTextOverlay" }, textMatPath); }
        ApplyTextShadow(textMat);

        // 메시(1단위 = 1°)
        float th = 0.06f;
        Mesh tickDown = SaveMesh(LineMesh("ACO_FHud_TickDown", th, new Vector2(0f, 0f), new Vector2(0f, -0.9f)), "ACO_FHud_TickDown");
        Mesh tickRight = SaveMesh(LineMesh("ACO_FHud_TickRight", th, new Vector2(0f, 0f), new Vector2(0.8f, 0f)), "ACO_FHud_TickRight");
        Mesh tickLeft = SaveMesh(LineMesh("ACO_FHud_TickLeft", th, new Vector2(0f, 0f), new Vector2(-0.8f, 0f)), "ACO_FHud_TickLeft");
        Mesh rungUp = SaveMesh(LineMesh("ACO_FHud_RungUp", th,
            new Vector2(-6.5f, 0f), new Vector2(-1.8f, 0f), new Vector2(-6.5f, 0f), new Vector2(-6.5f, -0.6f),
            new Vector2(1.8f, 0f), new Vector2(6.5f, 0f), new Vector2(6.5f, 0f), new Vector2(6.5f, -0.6f)), "ACO_FHud_RungUp");
        Mesh rungDown = SaveMesh(LineMesh("ACO_FHud_RungDown", th,
            new Vector2(-6.5f, 0f), new Vector2(-5.4f, 0f), new Vector2(-4.7f, 0f), new Vector2(-3.6f, 0f), new Vector2(-2.9f, 0f), new Vector2(-1.8f, 0f),
            new Vector2(-6.5f, 0f), new Vector2(-6.5f, 0.6f),
            new Vector2(1.8f, 0f), new Vector2(2.9f, 0f), new Vector2(3.6f, 0f), new Vector2(4.7f, 0f), new Vector2(5.4f, 0f), new Vector2(6.5f, 0f),
            new Vector2(6.5f, 0f), new Vector2(6.5f, 0.6f)), "ACO_FHud_RungDown");
        Mesh horizon = SaveMesh(LineMesh("ACO_FHud_Horizon", th, new Vector2(-10f, 0f), new Vector2(-1.5f, 0f), new Vector2(1.5f, 0f), new Vector2(10f, 0f)), "ACO_FHud_Horizon");
        // 속도 벡터: SAV HUD와 같은 꼴(원 + 양 날개 + 위 꼬리)
        Mesh fpm = SaveMesh(Combine("ACO_FHud_Fpm", BuildThinRingMesh(24, 0.7f, 0.16f, "r"),
            LineMesh("w", th * 1.2f, new Vector2(0.7f, 0f), new Vector2(1.7f, 0f), new Vector2(-1.7f, 0f), new Vector2(-0.7f, 0f), new Vector2(0f, 0.7f), new Vector2(0f, 1.3f))), "ACO_FHud_Fpm");
        Mesh gunCross = SaveMesh(BuildCrossMesh(0.7f, 0.2f, 0.05f, "ACO_FHud_GunCross"), "ACO_FHud_GunCross");
        Mesh rocketCross = SaveMesh(BuildCrossMesh(1.6f, 0.45f, 0.06f, "ACO_FHud_RocketCross"), "ACO_FHud_RocketCross");
        Mesh wSight = SaveMesh(LineMesh("ACO_FHud_W", th * 1.2f,
            new Vector2(-2.2f, 0f), new Vector2(-1.2f, 0f), new Vector2(-1.2f, 0f), new Vector2(-0.6f, -0.7f), new Vector2(-0.6f, -0.7f), new Vector2(0f, 0f),
            new Vector2(0f, 0f), new Vector2(0.6f, -0.7f), new Vector2(0.6f, -0.7f), new Vector2(1.2f, 0f), new Vector2(1.2f, 0f), new Vector2(2.2f, 0f)), "ACO_FHud_W");
        Mesh pipper = SaveMesh(Combine("ACO_FHud_Pipper", BuildThinRingMesh(36, 1.3f, 0.1f, "r"), BuildThinRingMesh(12, 0.13f, 1f, "d")), "ACO_FHud_Pipper");
        Mesh valueBox = SaveMesh(BoxMesh("ACO_FHud_ValueBox", 5.6f, 2.3f, th), "ACO_FHud_ValueBox");
        Mesh headingBox = SaveMesh(BoxMesh("ACO_FHud_HeadingBox", 4.4f, 2f, th), "ACO_FHud_HeadingBox");
        Mesh throttleFrame = SaveMesh(OffsetBox("ACO_FHud_ThrottleFrame", new Vector2(-0.35f, 0f), new Vector2(0.35f, 8f), th), "ACO_FHud_ThrottleFrame");
        Mesh throttleFill = SaveMesh(FillRect("ACO_FHud_ThrottleFill", new Vector2(-0.25f, 0f), new Vector2(0.25f, 1f)), "ACO_FHud_ThrottleFill");
        Mesh abLine = SaveMesh(LineMesh("ACO_FHud_AbLine", th, new Vector2(-0.6f, 0f), new Vector2(0.6f, 0f)), "ACO_FHud_AbLine");
        Mesh hpFrame = SaveMesh(OffsetBox("ACO_FHud_HpFrame", new Vector2(0f, 0f), new Vector2(6f, 0.5f), th), "ACO_FHud_HpFrame");
        Mesh hpFill = SaveMesh(FillRect("ACO_FHud_HpFill", new Vector2(0.1f, 0.1f), new Vector2(5.9f, 0.4f)), "ACO_FHud_HpFill");
        // 장전 막대: 세로로 얇은 직사각형(아래 끝 기준 — 채움은 아래 → 위, 스크립트가 y 크기를 바꾼다)
        Mesh slotFrame = SaveMesh(OffsetBox("ACO_FHud_SlotFrame", new Vector2(-0.17f, 0f), new Vector2(0.17f, 2.6f), th * 0.8f), "ACO_FHud_SlotFrame");
        Mesh slotFill = SaveMesh(FillRect("ACO_FHud_SlotFill", new Vector2(-0.1f, 0f), new Vector2(0.1f, 2.48f)), "ACO_FHud_SlotFill");

        GameObject prefabRoot = new GameObject("ACO_FlightHud");
        ACO_FlightHud hud = prefabRoot.AddUdonSharpComponent<ACO_FlightHud>();
        ACO_Units units = prefabRoot.AddUdonSharpComponent<ACO_Units>();
        hud.Units = units;
        var root = new GameObject("Root").transform;
        root.SetParent(prefabRoot.transform, false);
        var canvas = new GameObject("Canvas").transform;
        canvas.SetParent(root, false);
        canvas.localPosition = new Vector3(0f, 0f, 20f);
        canvas.localScale = Vector3.one * (20f * 0.017455065f);
        var lines = new List<MeshRenderer>();
        var texts = new List<TextMeshPro>();
        System.Func<Transform, string, Vector3, Mesh, MeshRenderer> line = (p, n, pos, mesh) =>
        {
            MeshRenderer r = MakeQuad(p, n, pos, Vector3.one, mesh, lineMat);
            lines.Add(r);
            return r;
        };
        // 글자 크기는 아래 숫자 × FlightTextScale(1.5 — 처음 크기는 작아서 읽기 힘들었다). 배치는 키운 크기에 맞췄다
        System.Func<Transform, string, Vector3, float, TextAlignmentOptions, Vector2, string, TextMeshPro> text = (p, n, pos, size, align, pivot, s) =>
        {
            TextMeshPro t = MakeText(p, n, pos, size * FlightTextScale, FlightGreen, align, new Vector2(14f, 2.6f), pivot, font, textMat, s);
            texts.Add(t);
            return t;
        };

        // 헤딩 테이프(위): 5° 눈금 13개 — 눈금이 아래로 처지고 숫자는 위
        Transform heading = NewChild(canvas, "HeadingTape", new Vector3(0f, 12f, 0f));
        var hTicks = new Transform[13];
        var hLabels = new TextMeshPro[13];
        for (int i = 0; i < 13; i++)
        {
            hTicks[i] = line(heading, "Tick_" + i, Vector3.zero, tickDown).transform;
            hLabels[i] = text(hTicks[i], "Label", new Vector3(0f, 1f, 0f), 6f, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), "00");
        }
        hud.HeadingTicks = hTicks;
        hud.HeadingLabels = hLabels;
        line(canvas, "HeadingBox", new Vector3(0f, 14.9f, 0f), headingBox);
        hud.HeadingText = text(canvas, "HeadingText", new Vector3(0f, 14.9f, 0f), 10f, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), "000");

        // 속도 테이프(왼쪽): 10kt 눈금 13개 — 눈금이 가운데 쪽으로, 숫자는 바깥(왼쪽)
        Transform speed = NewChild(canvas, "SpeedTape", new Vector3(-13f, 0f, 0f));
        var sTicks = new Transform[13];
        var sLabels = new TextMeshPro[13];
        for (int i = 0; i < 13; i++)
        {
            sTicks[i] = line(speed, "Tick_" + i, Vector3.zero, tickRight).transform;
            sLabels[i] = text(sTicks[i], "Label", new Vector3(-0.35f, 0f, 0f), 6f, TextAlignmentOptions.Right, new Vector2(1f, 0.5f), "0");
        }
        hud.SpeedTicks = sTicks;
        hud.SpeedLabels = sLabels;
        line(canvas, "SpeedBox", new Vector3(-FlightValueBoxX, 0f, 0f), valueBox);
        hud.SpeedText = text(canvas, "SpeedText", new Vector3(-FlightValueTextX, 0f, 0f), 10f, TextAlignmentOptions.Right, new Vector2(1f, 0.5f), "0");

        // 스로틀(속도 테이프 옆): 틀 + 채움(추력) + 애프터버너 선, 아래 글자
        Transform thr = NewChild(canvas, "Throttle", new Vector3(FlightThrottleX, -4f, 0f));
        line(thr, "Frame", Vector3.zero, throttleFrame);
        hud.ThrottleFill = line(thr, "Fill", Vector3.zero, throttleFill).transform;
        hud.ThrottleAbLine = line(thr, "AbLine", new Vector3(0f, 6.4f, 0f), abLine).transform;
        hud.ThrottleTarget = line(thr, "TargetMark", new Vector3(FlightThrottleMarkX, 0f, 0f), ThrottleMarkMesh()).transform;
        hud.ThrottleText = text(canvas, "ThrottleText", new Vector3(FlightThrottleX, -5.3f, 0f), 6f, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), "THR 0");

        // 고도 테이프(오른쪽): 100ft 눈금 13개 — 눈금이 가운데 쪽으로, 숫자는 바깥(오른쪽)
        Transform alt = NewChild(canvas, "AltTape", new Vector3(13f, 0f, 0f));
        var aTicks = new Transform[13];
        var aLabels = new TextMeshPro[13];
        for (int i = 0; i < 13; i++)
        {
            aTicks[i] = line(alt, "Tick_" + i, Vector3.zero, tickLeft).transform;
            aLabels[i] = text(aTicks[i], "Label", new Vector3(0.35f, 0f, 0f), 6f, TextAlignmentOptions.Left, new Vector2(0f, 0.5f), "0");
        }
        hud.AltTicks = aTicks;
        hud.AltLabels = aLabels;
        line(canvas, "AltBox", new Vector3(FlightValueBoxX, 0f, 0f), valueBox);
        hud.AltText = text(canvas, "AltText", new Vector3(FlightValueTextX, 0f, 0f), 10f, TextAlignmentOptions.Left, new Vector2(0f, 0.5f), "0");
        hud.RadarAltText = text(canvas, "RadarAltText", new Vector3(FlightValueTextX, -2.5f, 0f), 8f, TextAlignmentOptions.Left, new Vector2(0f, 0.5f), "R 0");

        // 피치 래더: −90° ~ +90°(5°마다 — 6-391 실제 각도라 창이 위아래 약 ±5~10°, ±90 = 천정·천저, 루프로 넘어갈 때 빈 구간을 메운다), 0° = 수평선. 숫자는 양쪽 끝에
        var rungs = new List<Transform>();
        var angles = new List<float>();
        Transform ladder = NewChild(canvas, "Ladder", Vector3.zero);
        for (int a = -90; a <= 90; a += 5)
        {
            Mesh m = a == 0 ? horizon : (a > 0 ? rungUp : rungDown);
            Transform r = line(ladder, "Rung_" + a, Vector3.zero, m).transform;
            if (a != 0)
            {
                string label = Mathf.Abs(a).ToString();
                text(r, "LabelL", new Vector3(-7.2f, 0f, 0f), 6f, TextAlignmentOptions.Right, new Vector2(1f, 0.5f), label);
                text(r, "LabelR", new Vector3(7.2f, 0f, 0f), 6f, TextAlignmentOptions.Left, new Vector2(0f, 0.5f), label);
            }
            rungs.Add(r);
            angles.Add(a);
        }
        hud.Rungs = rungs.ToArray();
        hud.RungAngles = angles.ToArray();

        // 속도 벡터·조준 표시(가운데 = 기수 방향)·기총 피퍼
        hud.VelocityMarker = line(canvas, "VelocityMarker", Vector3.zero, fpm).transform;
        hud.GunCross = line(canvas, "GunCross", Vector3.zero, gunCross).gameObject;
        hud.WSight = line(canvas, "WSight", Vector3.zero, wSight).gameObject;
        hud.RocketCross = line(canvas, "RocketCross", Vector3.zero, rocketCross).gameObject;
        hud.Pipper = line(canvas, "Pipper", Vector3.zero, pipper).transform;
        hud.PipperRangeText = text(hud.Pipper, "Range", new Vector3(1.7f, -1.9f, 0f), 6f, TextAlignmentOptions.Left, new Vector2(0f, 0.5f), "");
        hud.WSight.SetActive(false);
        hud.RocketCross.SetActive(false);
        hud.Pipper.gameObject.SetActive(false);

        // ILS(항모 ICLS, 6-201): HUD 가운데에 세로(접근 축) · 가로(글라이드 슬로프) 바 — 스크립트가 ±IlsTravel(4) 안에서 옮긴다. 십자로 겹치면 경로 위.
        // 아래 가운데 "ICLS 거리"(래더 창 ±10.5 · 속도 벡터 아래). 기어를 내리고 항모 뒤 접근 구역일 때만 켜진다
        Mesh ilsLoc = SaveMesh(LineMesh("ACO_FHud_IlsLoc", th * 2.4f, new Vector2(0f, -4f), new Vector2(0f, 4f)), "ACO_FHud_IlsLoc");
        Mesh ilsGs = SaveMesh(LineMesh("ACO_FHud_IlsGs", th * 2.4f, new Vector2(-4f, 0f), new Vector2(4f, 0f)), "ACO_FHud_IlsGs");
        // 가운데 마름모(사용자 요청 — 중앙을 알기 쉽게): 꼭짓점까지 3.6, 얇은 선. 경로 위면 두 바가 꼭짓점을 잇는 십자, 끝까지 벗어나면 바가 마름모 밖
        Mesh ilsDiamond = SaveMesh(LineMesh("ACO_FHud_IlsDiamond", th * 1.2f,
            new Vector2(0f, 3.6f), new Vector2(3.6f, 0f), new Vector2(3.6f, 0f), new Vector2(0f, -3.6f),
            new Vector2(0f, -3.6f), new Vector2(-3.6f, 0f), new Vector2(-3.6f, 0f), new Vector2(0f, 3.6f)), "ACO_FHud_IlsDiamond");
        Transform ils = NewChild(canvas, "Ils", Vector3.zero);
        hud.IlsGroup = ils.gameObject;
        line(ils, "Diamond", Vector3.zero, ilsDiamond);
        hud.IlsLoc = line(ils, "Localizer", Vector3.zero, ilsLoc).transform;
        hud.IlsGs = line(ils, "GlideSlope", Vector3.zero, ilsGs).transform;
        ils.gameObject.SetActive(false);
        hud.IlsText = text(canvas, "IlsText", new Vector3(0f, -12.8f, 0f), 7f, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), "ICLS");
        hud.IlsText.gameObject.SetActive(false);
        // 그 위: F-35B 저속 모드(6-372) — 노란색으로 크게, 들어가고 나오는 중에는 깜빡인다(2026-11-27 사용자). HUD 색 설정을 따르지 않게 AllTexts에서 뺀다
        hud.StovlText = text(canvas, "StovlText", new Vector3(0f, -11.0f, 0f), 10f, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), "STOVL");
        hud.StovlText.color = new Color(1f, 0.86f, 0.1f, 1f);
        hud.StovlText.fontStyle = FontStyles.Bold;
        texts.Remove(hud.StovlText);
        hud.StovlText.gameObject.SetActive(false);

        // 가운데 위: 아군 ECM 구역 안에서만 보인다
        hud.EcmText = text(canvas, "EcmText", FlightEcmTextPos, 8f, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), "ECM SUPPORT");
        hud.EcmText.gameObject.SetActive(false);
        // 그 위: 적 재머 구역 안에서 깜빡인다(6-332)
        hud.JamText = text(canvas, "JamText", FlightJamTextPos, 8f, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), "JAMMED");
        hud.JamText.gameObject.SetActive(false);
        // ECM SUPPORT 아래: 8294SQ 정체 공개 직후 깜빡이는 IFF MISMATCH(6-387 — JAMMED 위는 방위 눈금과 겹쳤다) — 빨강 · 굵게, HUD 색 설정을 따르지 않게 AllTexts에서 뺀다
        hud.IffText = text(canvas, "IffText", FlightIffTextPos, 9f, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), "IFF MISMATCH");
        hud.IffText.color = new Color(1f, 0.22f, 0.18f, 1f);
        hud.IffText.fontStyle = FontStyles.Bold;
        texts.Remove(hud.IffText);
        hud.IffText.gameObject.SetActive(false);

        // 왼쪽 아래: G, 받음각(랜딩기어를 내렸을 때), 상태(GEAR·FLAP·HOOK·AIRBRAKE)
        hud.GText = text(canvas, "GText", new Vector3(-21.5f, -6.8f, 0f), 8f, TextAlignmentOptions.Left, new Vector2(0f, 0.5f), "G 1.0");
        hud.AoaText = text(canvas, "AoaText", new Vector3(-21.5f, -8.5f, 0f), 7f, TextAlignmentOptions.Left, new Vector2(0f, 0.5f), "AOA 0.0");
        hud.StatusText = text(canvas, "StatusText", new Vector3(-21.5f, -9.6f, 0f), 7f, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), "GEAR UP");
        hud.StatusText.rectTransform.sizeDelta = new Vector2(14f, 9f);
        // 오른쪽 아래: 잔탄 — 세 칸(고른 무장 쉐브론 | 이름 | 수 — 오른쪽 맞춤)으로 줄을 맞춘다, HP
        hud.AmmoMarkText = text(canvas, "AmmoMark", new Vector3(13f, -6.2f, 0f), 10f, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), ">");
        hud.AmmoMarkText.rectTransform.sizeDelta = new Vector2(2f, 10f);
        hud.AmmoText = text(canvas, "AmmoText", new Vector3(14.8f, -6.2f, 0f), 10f, TextAlignmentOptions.TopLeft, new Vector2(0f, 1f), "GUN");
        hud.AmmoText.rectTransform.sizeDelta = new Vector2(8f, 10f);
        hud.AmmoCountText = text(canvas, "AmmoCount", new Vector3(28f, -6.2f, 0f), 10f, TextAlignmentOptions.TopRight, new Vector2(1f, 1f), "0");
        hud.AmmoCountText.rectTransform.sizeDelta = new Vector2(6f, 10f);
        hud.HpText = text(canvas, "HpText", new Vector3(13f, -14.6f, 0f), 9f, TextAlignmentOptions.Left, new Vector2(0f, 0.5f), "HP 100%");
        Transform hp = NewChild(canvas, "HpBar", new Vector3(13f, -16.4f, 0f));
        line(hp, "Frame", Vector3.zero, hpFrame);
        hud.HpFill = line(hp, "Fill", Vector3.zero, hpFill).transform;

        // 오른쪽 아래, 잔탄 왼쪽: 고른 ACO 무장의 장전 슬롯 막대(최대 16개 — 세로로 얇은 막대를 오른쪽 끝(12.4)부터 왼쪽으로 늘어놓는다, 스크립트가 슬롯 수에 맞춰 놓는다.
        // 8개를 넘으면(MMP · MSMC 16) 2행 8열 — 둘째 줄은 아래로 SlotRowSpacing)
        Transform slots = NewChild(canvas, "SlotBars", new Vector3(12.4f, -9.1f, 0f));
        var bars = new Transform[16];
        var fills = new Transform[16];
        for (int i = 0; i < 16; i++)
        {
            Transform b = NewChild(slots, "Slot_" + i, new Vector3(-i * 0.55f, 0f, 0f));
            line(b, "Frame", Vector3.zero, slotFrame);
            fills[i] = line(b, "Fill", new Vector3(0f, 0.06f, 0f), slotFill).transform;
            bars[i] = b;
        }
        hud.SlotGroup = slots.gameObject;
        hud.SlotBars = bars;
        hud.SlotFills = fills;

        hud.Root = root;
        hud.Canvas = canvas;
        // HUD 그늘(6-302): 선 · 글자 뒤(렌더 큐 3990), 깊이 무시. 메시는 스크립트가 크기별로 만든다. 진하기 0이면 꺼 둔다
        {
            Shader radar = Shader.Find("ACO/RadarVertexColor");
            string shadePath = $"{GeneratedDir}/ACO_FlightHudShade.mat";
            Material shadeMat = AssetDatabase.LoadAssetAtPath<Material>(shadePath);
            if (shadeMat == null && radar != null)
            {
                shadeMat = new Material(radar) { name = "ACO_FlightHudShade" };
                shadeMat.SetColor("_Color", new Color(0f, 0.02f, 0.03f, 0.7f));
                shadeMat.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
                shadeMat.renderQueue = 3990;
                shadeMat = SaveAsset(shadeMat, shadePath);
            }
            var shade = new GameObject("Shade");
            shade.transform.SetParent(canvas, false);
            shade.transform.localPosition = new Vector3(0.4f, -0.6f, 0.5f);
            hud.ShadeFilter = shade.AddComponent<MeshFilter>();
            hud.ShadeRenderer = shade.AddComponent<MeshRenderer>();
            hud.ShadeRenderer.sharedMaterial = shadeMat;
            hud.ShadeRenderer.shadowCastingMode = ShadowCastingMode.Off;
            hud.ShadeRenderer.receiveShadows = false;
            shade.SetActive(false);
        }
        // ECM 노이즈(6-385): HUD 선 · 글자 위에 겹치는 정전기 판(ACO/HudNoise, Overlay+20, 깊이 무시) — 가운데 약 ±26° × ±18°, 가장자리는 셰이더가 흐린다. 재밍 중에만 스크립트가 켠다
        {
            Shader noiseShader = Shader.Find("ACO/HudNoise");
            string noisePath = $"{GeneratedDir}/ACO_FlightHudNoise.mat";
            Material noiseMat = AssetDatabase.LoadAssetAtPath<Material>(noisePath);
            if (noiseMat == null && noiseShader != null) { noiseMat = SaveAsset(new Material(noiseShader) { name = "ACO_FlightHudNoise" }, noisePath); }
            if (noiseMat == null) { Debug.LogWarning("[ACO] 셰이더 ACO/HudNoise가 없어 ECM 노이즈 판을 만들지 않습니다."); }
            else
            {
                var noise = GameObject.CreatePrimitive(PrimitiveType.Quad);
                noise.name = "JamNoise";
                Object.DestroyImmediate(noise.GetComponent<Collider>());
                noise.transform.SetParent(canvas, false);
                noise.transform.localPosition = new Vector3(0.4f, -0.6f, -0.2f);
                noise.transform.localScale = new Vector3(52f, 36f, 1f);
                MeshRenderer nr = noise.GetComponent<MeshRenderer>();
                nr.sharedMaterial = noiseMat;
                nr.shadowCastingMode = ShadowCastingMode.Off;
                nr.receiveShadows = false;
                hud.JamNoise = nr;
                noise.SetActive(false);
            }
        }
        hud.LineRenderers = lines.ToArray();
        hud.AllTexts = texts.ToArray();
        foreach (Transform t in prefabRoot.GetComponentsInChildren<Transform>(true)) { t.gameObject.layer = 5; }
        root.gameObject.SetActive(false);

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(prefabRoot, $"{PrefabDir}/ACO_FlightHud.prefab");
        Object.DestroyImmediate(prefabRoot);
        AssetDatabase.SaveAssets();
        ACO_PrefabVersions.Stamp("ACO_FlightHud");
        Debug.Log($"[ACO] 비행 HUD 프리팹 생성 완료: {AssetDatabase.GetAssetPath(prefab)} — 씬에 하나 두고 Bake하면 플레이어 기체가 연결되고 SAV HUD가 숨겨집니다.");
        Selection.activeObject = prefab;
    }

    private static Transform NewChild(Transform parent, string name, Vector3 localPos)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = localPos;
        return t;
    }

    /// 선분들(두 점씩)을 두께 thick의 사각형으로. XY 평면.
    private static Mesh LineMesh(string name, float thick, params Vector2[] pts)
    {
        var v = new List<Vector3>();
        var t = new List<int>();
        for (int i = 0; i + 1 < pts.Length; i += 2)
        {
            Vector2 a = pts[i], b = pts[i + 1];
            Vector2 d = (b - a).normalized;
            Vector2 n = new Vector2(-d.y, d.x) * (thick * 0.5f);
            Vector2 e = d * (thick * 0.5f);   // 끝을 조금 늘려 꺾인 곳이 이어지게
            int s = v.Count;
            v.Add(a - e - n); v.Add(b + e - n); v.Add(b + e + n); v.Add(a - e + n);
            t.Add(s); t.Add(s + 2); t.Add(s + 1);
            t.Add(s); t.Add(s + 3); t.Add(s + 2);
        }
        var mesh = new Mesh { name = name };
        mesh.SetVertices(v);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    /// 가운데 기준 사각 테두리.
    private static Mesh BoxMesh(string name, float w, float h, float thick)
    {
        return OffsetBox(name, new Vector2(-w * 0.5f, -h * 0.5f), new Vector2(w * 0.5f, h * 0.5f), thick);
    }

    private static Mesh OffsetBox(string name, Vector2 min, Vector2 max, float thick)
    {
        return LineMesh(name, thick, new Vector2(min.x, min.y), new Vector2(max.x, min.y), new Vector2(max.x, min.y), new Vector2(max.x, max.y),
            new Vector2(max.x, max.y), new Vector2(min.x, max.y), new Vector2(min.x, max.y), new Vector2(min.x, min.y));
    }

    /// 채운 사각형(피벗 = 원점 — 스크립트가 한 축 스케일로 채운다).
    private static Mesh FillRect(string name, Vector2 min, Vector2 max)
    {
        var mesh = new Mesh { name = name };
        mesh.vertices = new[] { new Vector3(min.x, min.y, 0f), new Vector3(max.x, min.y, 0f), new Vector3(max.x, max.y, 0f), new Vector3(min.x, max.y, 0f) };
        mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh Combine(string name, params Mesh[] parts)
    {
        var v = new List<Vector3>();
        var t = new List<int>();
        foreach (Mesh m in parts)
        {
            int s = v.Count;
            v.AddRange(m.vertices);
            foreach (int i in m.triangles) { t.Add(s + i); }
        }
        var mesh = new Mesh { name = name };
        mesh.SetVertices(v);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    // ───────────── 관전 패널 ─────────────

    public const string SpectatorRtPath = "Assets/ACO_Addon/Generated/ACO_SpectatorRT.renderTexture";
    public const string SpectatorRtFhdPath = "Assets/ACO_Addon/Generated/ACO_SpectatorRT_FHD.renderTexture";
    private const string SpectatorFullscreenMatPath = "Assets/ACO_Addon/Generated/ACO_SpectatorFullscreen.mat";
    private const string FullscreenQuadPath = "Assets/ACO_Addon/Generated/ACO_FullscreenQuad.asset";
    private const string SpectatorScreenMatPath = "Assets/ACO_Addon/Generated/ACO_SpectatorScreen.mat";
    private const string SpectatorOffMatPath = "Assets/ACO_Addon/Generated/ACO_SpectatorOff.mat";
    private const string SkyFogMatPath = "Assets/ACO_Addon/Generated/ACO_SkyFog.mat";
    /// 관전 카메라 전용 레이어: MirrorReflection(18) — VRChat 메인 카메라는 그리지 않는다(관전 카메라 하늘 안개 돔).
    public const int SpectatorOnlyLayer = 18;

    /// 관전 카메라가 그리는 레이어: 모두에서 UI(5, HUD·마커)·PlayerLocal(10, 내 1인칭 아바타 — 대신 18의 거울용 전신을 그린다)·
    /// UiMenu(12)·InternalUI(19)·FX(ACO_SceneBaker.FxLayer — 내 머리를 따라다니는 효과)를 뺀다.
    public static int SpectatorCullingMask()
    {
        return ~((1 << 5) | (1 << 10) | (1 << 12) | (1 << 19) | (1 << ACO_SceneBaker.FxLayer));
    }

    /// 관전 카메라 전용 체적 구름. 정점 셰이더가 구를 카메라 둘레로 옮기므로 구는 범위 잡기용이다.
    private static Renderer AddSpectatorVolume(Transform cam)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "SpectatorCloudVolume";
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.layer = SpectatorOnlyLayer;
        go.transform.SetParent(cam, false);
        go.transform.localScale = Vector3.one * 100f;
        MeshRenderer r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = null;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off;
        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        r.enabled = false;
        return r;
    }

    /// 관전 카메라 전용 화이트아웃 구(스칼렛1 등장 연출 — 2026-12-05). 반지름 50m 안쪽 면, 카메라 자식이라 따라다닌다. 처음엔 꺼 둔다.
    private static Renderer AddSpectatorWhiteout(Transform cam)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "SpectatorWhiteout";
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.layer = SpectatorOnlyLayer;
        go.transform.SetParent(cam, false);
        go.transform.localPosition = Vector3.zero;
        go.transform.localScale = Vector3.one * 100f;
        MeshRenderer r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = ACO_PrefabBuilder.WhiteoutMaterial();
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off;
        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        r.enabled = false;
        return r;
    }

    /// 관전 카메라 전용 비. 하늘을 만든 뒤라야 메시·머티리얼이 있다.
    private static Renderer AddSpectatorRain(Transform cam)
    {
        Mesh mesh = ACO_SkyBuilder.RainMesh();
        Material mat = ACO_SkyBuilder.RainMaterial();
        if (mesh == null || mat == null)
        {
            Debug.LogWarning("[ACO] 관전 패널: 비 메시·머티리얼이 없어 관전 카메라 비를 넣지 않았습니다 — 하늘을 먼저 만드세요.");
            return null;
        }
        var go = new GameObject("SpectatorRain");
        go.layer = SpectatorOnlyLayer;
        go.transform.SetParent(cam, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off;
        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        r.enabled = false;
        return r;
    }

    /// 관전 패널: 큰 스크린(3.2 x 1.8m, 렌더 텍스처 HD 1280x720 / FHD 1920x1080) + 아래 조작 줄(POWER, HD/FHD, TARGET < >, SHOT < >, 상태) + 관전 카메라(꺼진 채)
    /// + 카메라 전용 하늘 안개 돔 + 스트림 카메라용 전체 화면(VRChat 카메라가 스크린 4m 안이면 그 화면 전체가 관전 화면).
    /// 씬에 두고 Bake하면 플레이어 기체·해수면·미사일 무장이 연결된다.
    public static void CreateSpectatorPanelPrefab()
    {
        EnsureFolder("Assets/ACO_Addon", "Prefabs");
        EnsureFolder("Assets/ACO_Addon", "Generated");
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null)
        {
            Debug.LogError($"[ACO] TMP 폰트를 찾지 못했습니다: {FontPath} — Window → TextMeshPro → Import TMP Essential Resources를 먼저 실행하세요.");
            return;
        }

        // 렌더 텍스처·스크린 머티리얼(있으면 그대로 — 해상도를 고친 값 유지)
        RenderTexture rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(SpectatorRtPath);
        if (rt == null)
        {
            rt = new RenderTexture(1280, 720, 24) { name = "ACO_SpectatorRT", antiAliasing = 2 };
            AssetDatabase.CreateAsset(rt, SpectatorRtPath);
        }
        RenderTexture rtFhd = AssetDatabase.LoadAssetAtPath<RenderTexture>(SpectatorRtFhdPath);
        if (rtFhd == null)
        {
            rtFhd = new RenderTexture(1920, 1080, 24) { name = "ACO_SpectatorRT_FHD", antiAliasing = 2 };
            AssetDatabase.CreateAsset(rtFhd, SpectatorRtFhdPath);
        }
        // 스트림 카메라용 전체 화면: 쿼드(-0.5~0.5)를 셰이더가 화면 전체로 펼친다 — 경계를 크게 구워 어느 쪽을 봐도 잘리지 않게
        Mesh fsQuad = AssetDatabase.LoadAssetAtPath<Mesh>(FullscreenQuadPath);
        if (fsQuad == null)
        {
            fsQuad = new Mesh { name = "ACO_FullscreenQuad" };
            fsQuad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f) };
            fsQuad.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
            fsQuad.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            fsQuad.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
            AssetDatabase.CreateAsset(fsQuad, FullscreenQuadPath);
        }
        Material fsMat = AssetDatabase.LoadAssetAtPath<Material>(SpectatorFullscreenMatPath);
        if (fsMat == null)
        {
            Shader fsShader = Shader.Find("ACO/SpectatorFullscreen");
            if (fsShader == null) { Debug.LogError("[ACO] 셰이더 ACO/SpectatorFullscreen을 찾지 못했습니다 — 셰이더 컴파일 오류를 확인하세요."); }
            else
            {
                fsMat = new Material(fsShader) { name = "ACO_SpectatorFullscreen", mainTexture = rt };
                AssetDatabase.CreateAsset(fsMat, SpectatorFullscreenMatPath);
            }
        }
        Material onMat = AssetDatabase.LoadAssetAtPath<Material>(SpectatorScreenMatPath);
        if (onMat == null)
        {
            onMat = new Material(Shader.Find("Unlit/Texture")) { name = "ACO_SpectatorScreen", mainTexture = rt };
            AssetDatabase.CreateAsset(onMat, SpectatorScreenMatPath);
        }
        Material offMat = AssetDatabase.LoadAssetAtPath<Material>(SpectatorOffMatPath);
        if (offMat == null)
        {
            offMat = new Material(Shader.Find("Unlit/Color")) { name = "ACO_SpectatorOff", color = new Color(0.02f, 0.03f, 0.03f, 1f) };
            AssetDatabase.CreateAsset(offMat, SpectatorOffMatPath);
        }

        GameObject root = new GameObject("ACO_SpectatorPanel");
        ACO_SpectatorCam spec = root.AddUdonSharpComponent<ACO_SpectatorCam>();

        // 스크린(쿼드는 -Z가 앞면 — 돌려서 루트 +Z 쪽에서 보이게, 패널 캔버스와 같은 방향)
        GameObject screen = GameObject.CreatePrimitive(PrimitiveType.Quad);
        screen.name = "Screen";
        Object.DestroyImmediate(screen.GetComponent<Collider>());
        screen.transform.SetParent(root.transform, false);
        screen.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        screen.transform.localScale = new Vector3(3.2f, 1.8f, 1f);
        MeshRenderer sr = screen.GetComponent<MeshRenderer>();
        sr.sharedMaterial = offMat;
        sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        sr.receiveShadows = false;

        // 스트림 카메라용 전체 화면(스크린 가운데 — 셰이더가 이 자리에서 카메라 거리를 잰다). FX 레이어 = 관전 카메라는 그리지 않는다
        GameObject fs = new GameObject("StreamCameraFullscreen");
        fs.transform.SetParent(root.transform, false);
        fs.layer = ACO_SceneBaker.FxLayer;
        fs.AddComponent<MeshFilter>().sharedMesh = fsQuad;
        MeshRenderer fsr = fs.AddComponent<MeshRenderer>();
        if (fsMat != null) { fsr.sharedMaterial = fsMat; }
        fsr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        fsr.receiveShadows = false;
        fsr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        fsr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        fs.SetActive(false);

        // 관전 카메라(꺼진 채 — 켜면 스크립트가 옮긴다)
        GameObject camGo = new GameObject("SpectatorCamera");
        camGo.transform.SetParent(root.transform, false);
        camGo.transform.localPosition = new Vector3(0f, 0f, 2f);
        Camera cam = camGo.AddComponent<Camera>();
        cam.targetTexture = rt;
        cam.fieldOfView = 55f;
        cam.nearClipPlane = 0.3f;
        cam.farClipPlane = 60000f;   // 50km 밖 레일건 착탄 빛까지
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.cullingMask = SpectatorCullingMask();
        cam.depth = -5f;
        cam.allowMSAA = true;
        cam.useOcclusionCulling = true;
        cam.enabled = false;

        // 관전 카메라 전용 하늘 안개 돔(메인 카메라는 레이어 18을 그리지 않는다)
        GameObject dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        dome.name = "SkyFogDome";
        Object.DestroyImmediate(dome.GetComponent<Collider>());
        dome.transform.SetParent(camGo.transform, false);
        dome.transform.localScale = Vector3.one * 100f;
        dome.layer = SpectatorOnlyLayer;
        MeshRenderer dr = dome.GetComponent<MeshRenderer>();
        Material skyFog = AssetDatabase.LoadAssetAtPath<Material>(SkyFogMatPath);
        if (skyFog != null) { dr.sharedMaterial = skyFog; }
        dr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        dr.receiveShadows = false;
        dr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        dr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        dome.SetActive(false);

        // 조작 줄(스크린 아래)
        RectTransform canvas = MakeUiPanel(root.transform, 3200f, 420f);
        canvas.localPosition = new Vector3(0f, -1.15f, 0f);
        AddButtonIcon(LocButton(SpectatorButton(canvas, spec, font, "POWER", new Vector2(-1430f, 50f), new Vector2(260f, 140f), ACO_SpectatorCam.ACT_POWER, 1, 44f), "spec.power"), LoadIcon("power"), 56f, IconColor);
        spec.PowerText = MakeUiText(canvas, "PowerText", new Vector2(-1430f, -100f), new Vector2(260f, 70f), 42f, font, "OFF");
        AddButtonIcon(SpectatorButton(canvas, spec, font, "HD / FHD", new Vector2(-1140f, 50f), new Vector2(270f, 140f), ACO_SpectatorCam.ACT_RESOLUTION, 1, 34f), LoadIcon("screen"), 56f, IconColor);
        spec.ResolutionText = MakeUiText(canvas, "ResolutionText", new Vector2(-1140f, -100f), new Vector2(270f, 70f), 36f, font, "HD 720p");

        LocLabel(MakeUiLabel(canvas, "TargetHeader", new Vector2(-300f, 145f), new Vector2(900f, 60f), 38f, font, ""), "spec.target");
        MakeIcon(canvas, "TargetIcon", LoadIcon("target"), new Vector2(-514f, 145f), 56f);
        SpectatorButton(canvas, spec, font, "<", new Vector2(-760f, 30f), new Vector2(130f, 130f), ACO_SpectatorCam.ACT_TARGET, -1, 64f);
        spec.TargetText = MakeUiText(canvas, "TargetText", new Vector2(-300f, 30f), new Vector2(760f, 120f), 46f, font, "AUTO");
        SpectatorButton(canvas, spec, font, ">", new Vector2(160f, 30f), new Vector2(130f, 130f), ACO_SpectatorCam.ACT_TARGET, 1, 64f);

        LocLabel(MakeUiLabel(canvas, "ShotHeader", new Vector2(900f, 145f), new Vector2(900f, 60f), 38f, font, ""), "spec.shot");
        MakeIcon(canvas, "ShotIcon", LoadIcon("camera"), new Vector2(779f, 145f), 56f);
        SpectatorButton(canvas, spec, font, "<", new Vector2(480f, 30f), new Vector2(130f, 130f), ACO_SpectatorCam.ACT_SHOT, -1, 64f);
        spec.ShotText = MakeUiText(canvas, "ShotText", new Vector2(900f, 30f), new Vector2(660f, 120f), 46f, font, "AUTO");
        SpectatorButton(canvas, spec, font, ">", new Vector2(1320f, 30f), new Vector2(130f, 130f), ACO_SpectatorCam.ACT_SHOT, 1, 64f);

        spec.StatusText = MakeUiText(canvas, "StatusText", new Vector2(300f, -140f), new Vector2(2400f, 70f), 36f, font, "SPECTATOR CAMERA OFF");

        spec.Cam = cam;
        spec.RainRenderer = AddSpectatorRain(cam.transform);
        spec.CloudVolume = AddSpectatorVolume(cam.transform);
        spec.WhiteoutSphere = AddSpectatorWhiteout(cam.transform);
        spec.Screen = sr;
        spec.OnMaterial = onMat;
        spec.OffMaterial = offMat;
        spec.SkyFogDome = dr;
        spec.TextureHD = rt;
        spec.TextureFHD = rtFhd;
        spec.FullscreenOverlay = fsr;

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/ACO_SpectatorPanel.prefab");
        ACO_PrefabVersions.Stamp("ACO_SpectatorPanel");
        ACO_PrefabBuilder.DestroyAfterSetup(root);
        AssetDatabase.SaveAssets();
        Debug.Log($"[ACO] 관전 패널 프리팹 생성 완료: {AssetDatabase.GetAssetPath(prefab)} — 로비 벽에 두고 Bake하면 플레이어 기체·미사일 무장이 연결됩니다. 스크린 해상도는 {SpectatorRtPath}.");
        Selection.activeObject = prefab;
    }

    private static Image SpectatorButton(RectTransform parent, ACO_SpectatorCam spec, TMP_FontAsset font, string label, Vector2 pos, Vector2 size, int action, int step, float fontSize)
    {
        Image img = MakeUiButton(parent, $"Btn_{action}_{step}_{label}", pos, size, font, label, fontSize);
        ACO_SpectatorButton b = img.gameObject.AddUdonSharpComponent<ACO_SpectatorButton>();
        b.Panel = spec;
        b.Action = action;
        b.Step = step;
        WireClick(img.GetComponent<Button>(), b);
        return img;
    }

    /// 값 줄(글자 + −/+ 버튼, 또는 < > 고르기). 글자를 돌려준다.
    private static TextMeshProUGUI DebugValueRow(RectTransform canvas, ACO_DebugPanel panel, TMP_FontAsset font, string name, float y, int action, float step,
        string minus = "-", string plus = "+")
    {
        TextMeshProUGUI t = MakeUiText(canvas, name + "Text", new Vector2(-180f, y), new Vector2(1250f, 64f), 36f, font, name.ToUpperInvariant());
        t.alignment = TextAlignmentOptions.Left;
        DebugButton(canvas, panel, font, minus, new Vector2(560f, y), new Vector2(110f, 60f), action, 0, -step);
        DebugButton(canvas, panel, font, plus, new Vector2(690f, y), new Vector2(110f, 60f), action, 0, step);
        return t;
    }

    private static void DebugButton(RectTransform parent, ACO_DebugPanel panel, TMP_FontAsset font, string label, Vector2 pos, Vector2 size, int action, int index, float amount)
    {
        Image img = MakeUiButton(parent, $"Btn_{action}_{index}_{label}", pos, size, font, label, 40f);
        ACO_DebugButton b = img.gameObject.AddUdonSharpComponent<ACO_DebugButton>();
        b.Panel = panel;
        b.Action = action;
        b.Index = index;
        b.Amount = amount;
        WireClick(img.GetComponent<Button>(), b);
    }

    private static readonly Color PanelBackground = new Color(0.02f, 0.05f, 0.04f, 0.92f);
    private static readonly Color ButtonGreen = new Color(0.08f, 0.3f, 0.14f, 1f);

    /// VRChat 월드 UI 패널: 월드 공간 Canvas(Default 레이어, 1단위 = 1mm) + VRCUiShape(레이저로 누를 수 있게) + 배경.
    /// Canvas는 -Z 쪽에서 보이므로 180° 돌려 루트 +Z 쪽이 앞면이 되게 한다(예전 콘솔과 같은 방향).
    private static RectTransform MakeUiPanel(Transform root, float width, float height)
    {
        GameObject go = new GameObject("Canvas", typeof(RectTransform));
        go.layer = 0;
        go.transform.SetParent(root, false);
        go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        Canvas c = go.AddComponent<Canvas>();
        c.renderMode = RenderMode.WorldSpace;
        go.AddComponent<CanvasScaler>();
        go.AddComponent<GraphicRaycaster>();
        go.AddComponent<VRC.SDK3.Components.VRCUiShape>();
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(width, height);
        rt.localScale = Vector3.one * 0.001f;

        GameObject bg = new GameObject("Background", typeof(RectTransform));
        bg.layer = 0;
        RectTransform bgr = bg.GetComponent<RectTransform>();
        bgr.SetParent(rt, false);
        bgr.anchorMin = Vector2.zero;
        bgr.anchorMax = Vector2.one;
        bgr.offsetMin = Vector2.zero;
        bgr.offsetMax = Vector2.zero;
        Image img = bg.AddComponent<Image>();
        img.color = PanelBackground;
        img.raycastTarget = false;
        return rt;
    }

    /// 카드 배경(누를 수 없는 단색 판).
    private static Image MakeUiBox(RectTransform parent, string name, Vector2 pos, Vector2 size, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = 0;
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        Image img = go.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    /// 카드 안 작은 제목(흐린 색).
    private static TextMeshProUGUI MakeUiLabel(RectTransform parent, string name, Vector2 pos, Vector2 size, float fontSize, TMP_FontAsset font, string text)
    {
        TextMeshProUGUI t = MakeUiText(parent, name, pos, size, fontSize, font, text);
        t.color = new Color(0.56f, 0.66f, 0.6f, 1f);
        return t;
    }

    private static TextMeshProUGUI MakeUiText(RectTransform parent, string name, Vector2 pos, Vector2 size, float fontSize, TMP_FontAsset font, string text)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = 0;
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
        t.font = font;
        t.fontSize = fontSize;
        t.color = TextGreen;
        t.alignment = TextAlignmentOptions.Center;
        t.enableWordWrapping = false;
        t.richText = true;
        t.raycastTarget = false;
        t.text = text;
        return t;
    }

    /// UI 버튼(배경 Image + Button + 글자). 반환: 배경 Image(선택 표시 색을 바꿀 때 쓴다).
    private static Image MakeUiButton(RectTransform parent, string name, Vector2 pos, Vector2 size, TMP_FontAsset font, string label, float fontSize)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = 0;
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        Image img = go.AddComponent<Image>();
        img.color = ButtonGreen;
        Button b = go.AddComponent<Button>();
        b.targetGraphic = img;
        var nav = b.navigation;
        nav.mode = Navigation.Mode.None;
        b.navigation = nav;

        TextMeshProUGUI t = MakeUiText(rt, "Label", Vector2.zero, size, fontSize, font, label);
        t.rectTransform.anchorMin = Vector2.zero;
        t.rectTransform.anchorMax = Vector2.one;
        t.rectTransform.offsetMin = Vector2.zero;
        t.rectTransform.offsetMax = Vector2.zero;
        return img;
    }

    /// 버튼을 누르면 그 U# 스크립트의 Click()이 불리게 한다(UdonBehaviour.SendCustomEvent("Click") — VRChat UI 이벤트 허용 목록에 있다).
    private static void WireClick(Button button, UdonSharp.UdonSharpBehaviour target)
    {
        var udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(target);
        if (udon == null) { Debug.LogError($"[ACO] '{target.name}'의 UdonBehaviour를 찾지 못해 버튼을 연결하지 못했습니다.", target); return; }
        UnityEditor.Events.UnityEventTools.AddStringPersistentListener(button.onClick, udon.SendCustomEvent, "Click");
    }

    /// 정n각형 테두리(링) 메시. XY 평면, 중심 원점. 두께는 변에서 안쪽으로 FrameThickness.
    private static Mesh BuildRingMesh(int sides, float outerRadius, float startAngleDeg, string name)
    {
        // 변까지의 거리(아포템) 기준으로 두께를 빼야 모든 변 두께가 같다.
        float apothem = outerRadius * Mathf.Cos(Mathf.PI / sides);
        float innerRadius = outerRadius * (apothem - FrameThickness) / apothem;

        var verts = new Vector3[sides * 2];
        var tris = new int[sides * 6];
        for (int i = 0; i < sides; i++)
        {
            float a = (startAngleDeg + i * 360f / sides) * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
            verts[i * 2] = dir * outerRadius;
            verts[i * 2 + 1] = dir * innerRadius;
        }
        for (int i = 0; i < sides; i++)
        {
            int o0 = i * 2;
            int i0 = i * 2 + 1;
            int o1 = ((i + 1) % sides) * 2;
            int i1 = ((i + 1) % sides) * 2 + 1;
            int t = i * 6;
            tris[t] = o0; tris[t + 1] = o1; tris[t + 2] = i0;
            tris[t + 3] = i0; tris[t + 4] = o1; tris[t + 5] = i1;
        }

        var mesh = new Mesh { name = name, vertices = verts, triangles = tris };
        mesh.RecalculateBounds();
        // 마커는 항상 화면 안쪽에 그려지지만 컬링으로 사라지지 않게 경계를 넉넉히 둔다.
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
        return mesh;
    }

    // 안내 글자 위치(결과 글자 기준, 점수 패널 단위 0.03m): 결과 글자 아래.
    private static readonly Vector3 NoticeOffset = new Vector3(0f, -7f, 0f);
    // 예전 HUD(결과·안내가 점수 패널 안)에서 결과 글자가 있던 자리.
    private static readonly Vector3 LegacyResultPos = new Vector3(9.3f, -3f, 0f);

    /// 짧은 안내 글자: 결과 글자 아래(시야 가운데보다 조금 아래). 처음엔 꺼 둔다.
    private static TextMeshPro MakeNoticeText(Transform parent, Vector3 localPos, TMP_FontAsset font, Material mat)
    {
        TextMeshPro t = MakeText(parent, "NoticeText", localPos, 9f, new Color(1f, 0.85f, 0.3f, 0.9f),
            TextAlignmentOptions.Center, new Vector2(60f, 10f), new Vector2(0.5f, 0.5f), font, mat, "SEAT RECENTERING");
        t.gameObject.SetActive(false);
        return t;
    }

    /// Bake용: 점수 HUD에 안내 글자가 없으면 만든다(예전 HUD 프리팹에는 없었다). 만들었으면 true.
    public static bool EnsureNoticeText(ACO_ScoreHUD hud)
    {
        if (hud.NoticeText != null || hud.Panel == null) { return false; }
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        Material mat = AssetDatabase.LoadAssetAtPath<Material>($"{GeneratedDir}/ACO_HUDTextOverlay.mat");
        if (font == null || mat == null) { return false; }
        // 묶음이 있으면 묶음에, 없으면 예전처럼 패널 안 결과 글자 아래에(실행 중 묶음으로 옮겨질 때 간격이 그대로 이어진다).
        hud.NoticeText = hud.ResultGroup != null
            ? MakeNoticeText(hud.ResultGroup, NoticeOffset, font, mat)
            : MakeNoticeText(hud.Panel, (hud.ResultText != null ? hud.ResultText.transform.localPosition : LegacyResultPos) + NoticeOffset, font, mat);
        EditorUtility.SetDirty(hud);
        return true;
    }

    /// Bake용: 점수 HUD에 결과·안내 묶음이 없으면 만든다(예전 HUD는 두 글자가 점수 패널 안에 있었다). 만들었으면 true.
    /// 씬의 HUD는 프리팹 인스턴스라 글자를 옮기지 못한다 — 빈 묶음만 만들고 ResultOffset을 지금 결과 글자 자리로 맞춘다(옮기기는 실행 중 ACO_ScoreHUD가).
    public static bool EnsureResultGroup(ACO_ScoreHUD hud)
    {
        if (hud.ResultGroup != null || hud.Panel == null || hud.ResultText == null) { return false; }
        Transform parent = hud.Panel.parent != null ? hud.Panel.parent : hud.transform;
        GameObject go = new GameObject("ResultGroup");
        Undo.RegisterCreatedObjectUndo(go, "ACO result group");
        go.transform.SetParent(parent, false);
        go.transform.localScale = hud.Panel.localScale;
        Undo.RecordObject(hud, "ACO result group");
        Vector3 p = hud.ResultText.transform.parent == hud.Panel ? hud.ResultText.transform.localPosition : LegacyResultPos;
        hud.ResultOffset = new Vector2(hud.HeadOffset.x + p.x * hud.Panel.localScale.x, hud.HeadOffset.y + p.y * hud.Panel.localScale.y);
        hud.ResultGroup = go.transform;
        PrefabUtility.RecordPrefabInstancePropertyModifications(hud);
        EditorUtility.SetDirty(hud);
        return true;
    }

    private static TextMeshPro MakeText(Transform parent, string name, Vector3 localPos, float fontSize, Color color,
        TextAlignmentOptions alignment, Vector2 size, Vector2 pivot, TMP_FontAsset font, Material mat, string text)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        TextMeshPro tmp = go.AddComponent<TextMeshPro>();
        tmp.font = font;
        tmp.fontSharedMaterial = mat;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = alignment;
        tmp.enableWordWrapping = false;
        tmp.richText = true;
        tmp.rectTransform.pivot = pivot;
        tmp.rectTransform.sizeDelta = size;
        tmp.rectTransform.localPosition = localPos;
        tmp.text = text;
        MeshRenderer r = go.GetComponent<MeshRenderer>();
        if (r)
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        return tmp;
    }

    private static Mesh SaveMesh(Mesh mesh, string name)
    {
        return SaveAsset(mesh, $"{GeneratedDir}/{name}.asset");
    }

    private static readonly Color FriendlyBlue = new Color(0.4f, 0.75f, 1f, 0.7f);
    private static readonly Color LockingGreen = new Color(0.45f, 1f, 0.5f, 0.85f);

    /// 폭탄 CCIP 표시(낙하 지점): 원 테두리 + 가운데 점. 한 변 1 크기(실행 중 ACO_DFUNC_Missile이 화면 크기에 맞춰 스케일한다).
    /// 그리기는 표적 마커와 같은 ACO/MarkerOverlay(무엇에도 가려지지 않는다). 처음엔 꺼 둔다.
    public static Transform CreateCcipReticle(Transform parent)
    {
        EnsureFolder("Assets/ACO_Addon", "Generated");
        Shader markerShader = Shader.Find("ACO/MarkerOverlay");
        if (markerShader == null)
        {
            Debug.LogError("[ACO] 셰이더를 찾지 못했습니다(ACO/MarkerOverlay) — CCIP 표시를 만들지 못했습니다.");
            return null;
        }
        Mesh ring = AssetDatabase.LoadAssetAtPath<Mesh>($"{GeneratedDir}/ACO_CcipRing.asset");
        if (ring == null) { ring = SaveMesh(BuildRingMesh(32, 0.5f, 0f, "ACO_CcipRing"), "ACO_CcipRing"); }
        Material mat = LoadOrSaveMaterial(markerShader, LockingGreen, "ACO_MarkerCcip");

        GameObject root = new GameObject("CCIP");
        Undo.RegisterCreatedObjectUndo(root, "ACO CCIP");
        root.transform.SetParent(parent, false);
        MeshFilter mf = root.AddComponent<MeshFilter>();
        mf.sharedMesh = ring;
        MeshRenderer r = root.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        MeshRenderer dot = MakeQuad(root.transform, "Dot", Vector3.zero, new Vector3(0.08f, 0.08f, 1f), Resources.GetBuiltinResource<Mesh>("Quad.fbx"), mat);
        root.layer = 5;   // UI 레이어: 관전 카메라에 찍히지 않는다
        dot.gameObject.layer = 5;
        root.SetActive(false);
        return root.transform;
    }
    private static readonly Color LockedRed = new Color(1f, 0.15f, 0.12f, 0.95f);

    /// Bake용: 락온 표시(마름모, 머티리얼)가 없으면 채운다(예전 HUD 프리팹에는 없었다). 바꿨으면 true.
    /// 크로스헤어(화면 가운데 작은 원)가 없으면 만든다: 지름 1의 얇은 원 테두리, 항상 맨 위(ACO/MarkerOverlay). 스크립트가 각도 크기에 맞춰 스케일한다.
    /// 마커 풀과 따로(HUD 루트 아래) 둔다. 만들었으면 true.
    public static bool EnsureCrosshair(ACO_TargetMarkers markers)
    {
        if (markers.Crosshair != null) { return false; }
        Shader markerShader = Shader.Find("ACO/MarkerOverlay");
        if (markerShader == null) { return false; }
        EnsureFolder("Assets/ACO_Addon", "Generated");
        Mesh ring = AssetDatabase.LoadAssetAtPath<Mesh>($"{GeneratedDir}/ACO_CrosshairRing.asset");
        if (ring == null) { ring = SaveMesh(BuildThinRingMesh(32, 0.5f, 0.12f, "ACO_CrosshairRing"), "ACO_CrosshairRing"); }

        var go = new GameObject("Crosshair");
        go.transform.SetParent(markers.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = ring;
        MeshRenderer r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = LoadOrSaveMaterial(markerShader, CrosshairGreen, "ACO_Crosshair");
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        go.SetActive(false);
        markers.Crosshair = go.transform;
        return true;
    }

    private static readonly Color RwrFar = new Color(0f, 1f, 0f, 1f);
    private static readonly Color RwrLock = new Color(0f, 1f, 0f, 0.85f);
    private static readonly Color CrosshairGreen = new Color(0f, 1f, 0f, 0.85f);

    /// HUD 글자 은은한 그림자(TMP 밑깔림 — 오른쪽 아래로 흐릿한 짙은 그림자, 외곽선 아님): 안개·하늘·구름 앞에서 글자가 묻히지 않게.
    public static void ApplyTextShadow(Material m)
    {
        if (m == null) { return; }
        m.EnableKeyword("UNDERLAY_ON");
        m.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.5f));
        m.SetFloat("_UnderlayOffsetX", 0.45f);
        m.SetFloat("_UnderlayOffsetY", -0.45f);
        m.SetFloat("_UnderlayDilate", 0.1f);
        m.SetFloat("_UnderlaySoftness", 0.45f);
        EditorUtility.SetDirty(m);
    }

    /// Setup Check hud-sky-1: 이미 만든 하늘 위 녹색 재질(비행 HUD 선·조준 고리·RWR·HUD 레이더 격자·마커)을 순녹색·불투명하게 맞추고,
    /// HUD 글자 재질에 은은한 그림자를 켠다. 마커 테두리 두께·글자 색은 프리팹 판(ACO_HUD 2, ACO_FlightHud 3)으로 다시 만든다. 씬의 RWR·HUD 레이더 색도(예전 기본값이면).
    public static void ApplySkyGreen()
    {
        var set = new System.Collections.Generic.Dictionary<string, Color>
        {
            { "ACO_FlightHudLine", FlightGreen },
            { "ACO_Crosshair", CrosshairGreen },
            { "ACO_RwrChevron", RwrFar },
            { "ACO_RwrLock", RwrLock },
            { "ACO_RadarHudLine", new Color(0f, 1f, 0f, 0.8f) },
            { "ACO_MarkerAir", HudGreen },
            { "ACO_MarkerGround", HudGreen },
        };
        int n = 0;
        foreach (var kv in set)
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>($"{GeneratedDir}/{kv.Key}.mat");
            if (m == null || !m.HasProperty("_Color")) { continue; }
            m.SetColor("_Color", kv.Value);
            EditorUtility.SetDirty(m);
            n++;
        }
        ApplyTextShadow(AssetDatabase.LoadAssetAtPath<Material>($"{GeneratedDir}/ACO_HUDTextOverlay.mat"));
        ApplyTextShadow(AssetDatabase.LoadAssetAtPath<Material>($"{GeneratedDir}/ACO_FlightHudTextOverlay.mat"));
        var old = new Color(0.35f, 1f, 0.45f);
        var old2 = new Color(0.12f, 1f, 0.22f);
        int c = 0;
        foreach (ACO_RWR rwr in Object.FindObjectsOfType<ACO_RWR>(true))
        {
            Undo.RecordObject(rwr, "ACO sky green");
            if (SameRgb(rwr.FarColor, old) || SameRgb(rwr.FarColor, old2)) { rwr.FarColor = RwrFar; c++; }
            if (SameRgb(rwr.LockColor, old) || SameRgb(rwr.LockColor, old2)) { rwr.LockColor = RwrLock; c++; }
            PrefabUtility.RecordPrefabInstancePropertyModifications(rwr);
            EditorUtility.SetDirty(rwr);
        }
        foreach (ACO_HudRadar radar in Object.FindObjectsOfType<ACO_HudRadar>(true))
        {
            if (!SameRgb(radar.NorthColor, old) && !SameRgb(radar.NorthColor, old2)) { continue; }
            Undo.RecordObject(radar, "ACO sky green");
            radar.NorthColor = SkyGreen;
            PrefabUtility.RecordPrefabInstancePropertyModifications(radar);
            EditorUtility.SetDirty(radar);
            c++;
        }
        AssetDatabase.SaveAssets();
        if (c > 0) { UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene()); }
        Debug.Log($"[ACO] HUD 색: 재질 {n}개, 씬 색 {c}칸을 순녹색으로 맞추고 HUD 글자에 그림자를 켰습니다. 프리팹 판 ACO_HUD·ACO_FlightHud·ACO_HudSettings를 다시 만들고 Bake 하세요.");
    }

    private static bool SameRgb(Color a, Color b)
    {
        return Mathf.Abs(a.r - b.r) < 0.01f && Mathf.Abs(a.g - b.g) < 0.01f && Mathf.Abs(a.b - b.b) < 0.01f;
    }

    /// RWR(크로스헤어 둘레 위협 링)이 없으면 만든다: 표적 마커 아래 'RWR'(ACO_RWR) → Ring(쉐브론 8개, 락온 호 6개, 항상 맨 위) + 경보음 2개(3D).
    /// 경보음은 사인파 WAV를 Generated에 만들어 쓴다(바꾸려면 AudioSource의 클립만 바꾼다). 만들었으면 true.
    public static bool EnsureRwr(ACO_TargetMarkers markers)
    {
        if (markers.GetComponentInChildren<ACO_RWR>(true) != null) { return false; }
        Shader markerShader = Shader.Find("ACO/MarkerOverlay");
        if (markerShader == null) { return false; }
        EnsureFolder("Assets/ACO_Addon", "Generated");
        Mesh chevron = AssetDatabase.LoadAssetAtPath<Mesh>($"{GeneratedDir}/ACO_RwrChevron.asset");
        if (chevron == null) { chevron = SaveMesh(BuildChevronMesh("ACO_RwrChevron"), "ACO_RwrChevron"); }
        Mesh arc = AssetDatabase.LoadAssetAtPath<Mesh>($"{GeneratedDir}/ACO_RwrArc.asset");
        if (arc == null) { arc = SaveMesh(BuildArcMesh(12, 12f, 0.05f, "ACO_RwrArc"), "ACO_RwrArc"); }
        Material chevronMat = LoadOrSaveMaterial(markerShader, RwrFar, "ACO_RwrChevron");
        Material lockMat = LoadOrSaveMaterial(markerShader, RwrLock, "ACO_RwrLock");

        var go = new GameObject("RWR");
        go.transform.SetParent(markers.transform, false);
        ACO_RWR rwr = go.AddUdonSharpComponent<ACO_RWR>();
        rwr.Markers = markers;

        var ring = new GameObject("Ring");
        ring.transform.SetParent(go.transform, false);
        rwr.Ring = ring.transform;
        var chevrons = new Transform[ACO_RWR.MAX_MISSILES];
        var chevronRenderers = new MeshRenderer[ACO_RWR.MAX_MISSILES];
        for (int i = 0; i < chevrons.Length; i++)
        {
            MeshRenderer r = MakeOverlayMesh(ring.transform, $"Missile_{i}", chevron, chevronMat);
            chevrons[i] = r.transform;
            chevronRenderers[i] = r;
            r.gameObject.SetActive(false);
        }
        var arcs = new Transform[ACO_RWR.MAX_LOCKS];
        for (int i = 0; i < arcs.Length; i++)
        {
            MeshRenderer r = MakeOverlayMesh(ring.transform, $"Lock_{i}", arc, lockMat);
            arcs[i] = r.transform;
            r.gameObject.SetActive(false);
        }
        rwr.Chevrons = chevrons;
        rwr.ChevronRenderers = chevronRenderers;
        rwr.LockArcs = arcs;
        ring.SetActive(false);

        // 경보음은 Ring 밖에 둔다(Ring이 꺼져도 소리는 난다).
        rwr.WarnSource = MakeRwrAudio(go.transform, "WarnSound", EnsureToneClip("ACO_RwrMissileBeep", 1350f, 0f, 0.07f), 0.55f);
        rwr.LockSource = MakeRwrAudio(go.transform, "LockSound", EnsureToneClip("ACO_RwrLockTone", 880f, 660f, 0.16f), 0.4f);
        EditorUtility.SetDirty(rwr);
        return true;
    }

    private static MeshRenderer MakeOverlayMesh(Transform parent, string name, Mesh mesh, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return r;
    }

    private static AudioSource MakeRwrAudio(Transform parent, string name, AudioClip clip, float volume)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        AudioSource a = go.AddComponent<AudioSource>();
        a.clip = clip;
        a.playOnAwake = false;
        a.loop = false;
        a.volume = volume;
        a.spatialBlend = 1f;
        a.dopplerLevel = 0f;
        a.rolloffMode = AudioRolloffMode.Linear;
        a.minDistance = 2f;
        a.maxDistance = 10f;
        return a;
    }

    /// 패널 버튼 효과음(씬에 하나)이 없으면 만든다: 'ACO_UiSound'(ACO_UiSound + 3D AudioSource) + 클릭·결정·거절 사인파 WAV. 만들었으면 true.
    public static ACO_UiSound EnsureUiSound(out bool created)
    {
        created = false;
        foreach (GameObject root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
        {
            ACO_UiSound found = root.GetComponentInChildren<ACO_UiSound>(true);
            if (found != null) { return found; }
        }
        EnsureFolder("Assets/ACO_Addon", "Generated");
        var go = new GameObject("ACO_UiSound");
        Undo.RegisterCreatedObjectUndo(go, "ACO UI sound");
        ACO_UiSound s = go.AddUdonSharpComponent<ACO_UiSound>();
        AudioSource a = go.AddComponent<AudioSource>();
        a.playOnAwake = false;
        a.loop = false;
        a.spatialBlend = 1f;
        a.dopplerLevel = 0f;
        a.rolloffMode = AudioRolloffMode.Linear;
        a.minDistance = 2f;
        a.maxDistance = 15f;
        s.Source = a;
        s.ClickClip = EnsureToneClip("ACO_UiClick", 1800f, 0f, 0.035f);
        s.ConfirmClip = EnsureToneClip("ACO_UiConfirm", 880f, 1320f, 0.14f);
        s.DenyClip = EnsureToneClip("ACO_UiDeny", 300f, 210f, 0.2f);
        EditorUtility.SetDirty(s);
        created = true;
        return s;
    }

    /// 짧은 사인파 경보음 WAV(16bit 모노). freq2 > 0이면 뒤 절반을 그 음으로(두 음). 이미 있으면 그대로 쓴다.
    public static AudioClip EnsureToneClip(string name, float freq, float freq2, float seconds)
    {
        string path = $"{GeneratedDir}/{name}.wav";
        AudioClip existing = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        if (existing != null) { return existing; }
        const int rate = 44100;
        int n = Mathf.Max(1, Mathf.RoundToInt(rate * seconds));
        using (var w = new System.IO.BinaryWriter(System.IO.File.Create(path)))
        {
            w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            w.Write(36 + n * 2);
            w.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
            w.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
            w.Write(16);
            w.Write((short)1);
            w.Write((short)1);
            w.Write(rate);
            w.Write(rate * 2);
            w.Write((short)2);
            w.Write((short)16);
            w.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            w.Write(n * 2);
            double phase = 0.0;
            for (int i = 0; i < n; i++)
            {
                float f = freq2 > 0f && i >= n / 2 ? freq2 : freq;
                phase += 2.0 * System.Math.PI * f / rate;
                // 앞뒤 5ms 페이드(딸깍 소리 방지)
                float env = Mathf.Min(1f, Mathf.Min(i / (rate * 0.005f), (n - i) / (rate * 0.005f)));
                w.Write((short)(System.Math.Sin(phase) * 0.7 * env * short.MaxValue));
            }
        }
        AssetDatabase.ImportAsset(path);
        return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
    }

    /// 화살촉(XY 평면, 크기 1): 꼭짓점 +Y(0, 0.5), 아래 가운데가 파인 모양 — 꼭짓점이 향하는 쪽이 진행 방향.
    private static Mesh BuildChevronMesh(string name)
    {
        var v = new Vector3[]
        {
            new Vector3(0f, 0.5f, 0f),
            new Vector3(0.45f, -0.45f, 0f),
            new Vector3(0f, -0.12f, 0f),
            new Vector3(-0.45f, -0.45f, 0f),
        };
        var t = new int[] { 0, 1, 2, 0, 2, 3 };
        var mesh = new Mesh { name = name, vertices = v, triangles = t };
        mesh.RecalculateBounds();
        return mesh;
    }

    /// 호(XY 평면, 반지름 1, +Y 쪽 가운데로 ±halfDeg, 두께 thickness).
    private static Mesh BuildArcMesh(int segments, float halfDeg, float thickness, string name)
    {
        var v = new Vector3[(segments + 1) * 2];
        var t = new int[segments * 6];
        float inner = 1f - thickness;
        for (int i = 0; i <= segments; i++)
        {
            float a = (90f - halfDeg + 2f * halfDeg * i / segments) * Mathf.Deg2Rad;
            v[i * 2] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
            v[i * 2 + 1] = new Vector3(Mathf.Cos(a) * inner, Mathf.Sin(a) * inner, 0f);
            if (i == segments) { continue; }
            int k = i * 6;
            t[k] = i * 2; t[k + 1] = i * 2 + 2; t[k + 2] = i * 2 + 1;
            t[k + 3] = i * 2 + 1; t[k + 4] = i * 2 + 2; t[k + 5] = i * 2 + 3;
        }
        var mesh = new Mesh { name = name, vertices = v, triangles = t };
        mesh.RecalculateBounds();
        return mesh;
    }

    /// 십자(+) 메시(XY 평면, 중심 원점): 가운데 gap을 비운 팔 4개(길이 = arm − gap, 두께 2 × halfThickness). 팔이 겹치지 않아
    /// 반투명 오버레이에서도 가운데만 진해지지 않는다.
    private static Mesh BuildCrossMesh(float arm, float gap, float halfThickness, string name)
    {
        var v = new Vector3[16];
        var t = new int[24];
        float h = halfThickness;
        // 오른쪽, 왼쪽, 위, 아래 팔
        Rect(v, t, 0, new Vector2(gap, -h), new Vector2(arm, h));
        Rect(v, t, 1, new Vector2(-arm, -h), new Vector2(-gap, h));
        Rect(v, t, 2, new Vector2(-h, gap), new Vector2(h, arm));
        Rect(v, t, 3, new Vector2(-h, -arm), new Vector2(h, -gap));
        var mesh = new Mesh { name = name, vertices = v, triangles = t };
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void Rect(Vector3[] v, int[] t, int i, Vector2 min, Vector2 max)
    {
        int b = i * 4;
        v[b] = new Vector3(min.x, min.y, 0f);
        v[b + 1] = new Vector3(max.x, min.y, 0f);
        v[b + 2] = new Vector3(max.x, max.y, 0f);
        v[b + 3] = new Vector3(min.x, max.y, 0f);
        int k = i * 6;
        t[k] = b; t[k + 1] = b + 2; t[k + 2] = b + 1;
        t[k + 3] = b; t[k + 4] = b + 3; t[k + 5] = b + 2;
    }

    /// 원 테두리 메시(XY 평면, 중심 원점, 바깥 반지름 r, 두께 = r × thicknessRatio).
    private static Mesh BuildThinRingMesh(int sides, float r, float thicknessRatio, string name)
    {
        float inner = r * (1f - thicknessRatio);
        var v = new Vector3[sides * 2];
        var t = new int[sides * 6];
        for (int i = 0; i < sides; i++)
        {
            float a = i * Mathf.PI * 2f / sides;
            v[i * 2] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f);
            v[i * 2 + 1] = new Vector3(Mathf.Cos(a) * inner, Mathf.Sin(a) * inner, 0f);
            int n = (i + 1) % sides;
            t[i * 6] = i * 2; t[i * 6 + 1] = n * 2; t[i * 6 + 2] = i * 2 + 1;
            t[i * 6 + 3] = i * 2 + 1; t[i * 6 + 4] = n * 2; t[i * 6 + 5] = n * 2 + 1;
        }
        var mesh = new Mesh { name = name, vertices = v, triangles = t };
        mesh.RecalculateBounds();
        return mesh;
    }

    private const string IconDir = "Assets/ACO_Addon/Textures/Icons";
    private static readonly Color IconColor = new Color(0.8f, 1f, 0.85f, 0.95f);

    /// Textures/Icons/aco_icon_{name}.png를 UI Sprite로 가져오게 설정하고 불러온다(흰색 선 + 알파 — Image 색으로 물든다). 없으면 null.
    /// 월드 공간 패널을 멀리서 보므로 밉맵을 켠다. 아이콘은 Tools/aco_icons.py로 다시 만들 수 있다.
    public static Sprite LoadIcon(string name)
    {
        string path = $"{IconDir}/aco_icon_{name}.png";
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null && System.IO.File.Exists(path))
        {
            AssetDatabase.ImportAsset(path);   // 방금 만든 파일이면 아직 가져오지 않았다
            importer = AssetImporter.GetAtPath(path) as TextureImporter;
        }
        if (importer == null) { Debug.LogWarning($"[ACO] 아이콘을 찾지 못했습니다: {path}"); return null; }
        if (importer.textureType != TextureImporterType.Sprite || !importer.mipmapEnabled || !importer.alphaIsTransparency)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Trilinear;
            importer.maxTextureSize = 256;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    /// 아이콘 Image(누르기는 뒤 버튼이 받는다 — raycastTarget 끔).
    private static Image MakeIcon(RectTransform parent, string name, Sprite sprite, Vector2 pos, float size)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = 0;
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(size, size);
        Image img = go.AddComponent<Image>();
        img.sprite = sprite;
        img.color = IconColor;
        img.preserveAspect = true;
        img.raycastTarget = false;
        img.enabled = sprite != null;
        return img;
    }

    /// 강화 ID → 아이콘 이름: 기체 5개는 항목별, 미사일/특수무장 계열은 능력치(STAT_*)별.
    public static Sprite[] BuildUpgradeIcons(ACO_PlayerProgress p)
    {
        var icons = new Sprite[ACO_PlayerProgress.UPGRADE_COUNT];
        string[] airframe = { "hull", "mobility", "engine", "fuel", "cm_pod", "damage", "gun_ammo" };
        int[] airIds = { ACO_PlayerProgress.UP_HULL, ACO_PlayerProgress.UP_MOBILITY, ACO_PlayerProgress.UP_ENGINE, ACO_PlayerProgress.UP_FUEL, ACO_PlayerProgress.UP_COUNTERMEASURE, ACO_PlayerProgress.UP_GUN, ACO_PlayerProgress.UP_GUN_AMMO };
        for (int i = 0; i < airIds.Length; i++) { if (airIds[i] < icons.Length) { icons[airIds[i]] = LoadIcon(airframe[i]); } }
        // STAT_* 순서
        string[] stats = { "damage", "ammo", "turn", "lock_speed", "lock_range", "seeker", "blast", "reload" };
        for (int f = ACO_PlayerProgress.FAMILY_MISSILE; f <= ACO_PlayerProgress.FAMILY_SP_BOMB; f++)
        {
            for (int s = 0; s < stats.Length; s++)
            {
                int id = p.GetFamilyUpgradeId(f, s);
                if (id >= 0 && id < icons.Length) { icons[id] = LoadIcon(stats[s]); }
            }
        }
        return icons;
    }

    // CAT_* 순서 + ITEMS. 5번은 SUPPORT 탭(예전 OTHER·기총 — 기총은 AIRFRAME으로)
    private static readonly string[] TabIconNames = { "tab_airframe", "tab_missile", "tab_sp_aam", "tab_sp_agm", "tab_sp_bomb", "sup_radio", "tab_supply" };

    /// 특수무장 ID → 아이콘: Textures/Icons/aco_icon_weapon_<id 소문자>.png, 없으면 일반 미사일 그림.
    public static Sprite SpecialIcon(string id)
    {
        string key = (id ?? "").ToLowerInvariant();
        if (key.Length > 0 && System.IO.File.Exists($"{IconDir}/aco_icon_weapon_{key}.png")) { return LoadIcon("weapon_" + key); }
        return LoadIcon("tab_missile");
    }

    // HUD 설정 패널: 분류 카드(제목 + 줄 — 항목 번호는 저장 ID 순서라 그대로 두고 보이는 묶음만 정한다). 열마다 카드를 위에서 아래로 쌓는다.
    private struct HudCategory
    {
        public int Column;
        public string Title;
        public int[] Items;
        public string[] Labels;
        public HudCategory(int column, string title, int[] items, string[] labels) { Column = column; Title = title; Items = items; Labels = labels; }
    }

    // 제목 · 줄 이름은 번역 표(Localization/ACO_Strings.tsv)의 키(6-166) — 라벨 오브젝트 이름 = 키, 기본 글자 = 영어. 언어는 번역 장치가 바꾼다.
    // 6-303 종류별: 왼쪽 = 비행 HUD · 조준, 가운데 = 머리를 따라오는 패널(+ RESET), 오른쪽 = 레이더 · 경보 · 일반 · 언어
    private static readonly HudCategory[] HudCategories =
    {
        new HudCategory(0, "set.cat.flighthud",
            new[] { ACO_HudSettings.ITEM_FLIGHT_HUD, ACO_HudSettings.ITEM_FLIGHT_HUD_SIZE, ACO_HudSettings.ITEM_FLIGHT_HUD_BRIGHT, ACO_HudSettings.ITEM_PIPPER_SIZE, ACO_HudSettings.ITEM_ECM_NOISE },
            new[] { "set.row.show", "set.row.size", "set.row.brightness", "set.row.pipper", "set.row.ecmnoise" }),
        new HudCategory(0, "set.cat.shade",
            new[] { ACO_HudSettings.ITEM_HUD_SHADE, ACO_HudSettings.ITEM_HUD_SHADE_SIZE },
            new[] { "set.row.darkness", "set.row.size" }),
        new HudCategory(0, "set.cat.color",
            new[] { ACO_HudSettings.ITEM_HUD_COLOR, ACO_HudSettings.ITEM_TEXT_SHADOW },
            new[] { "set.row.color", "set.row.shadow" }),
        new HudCategory(0, "set.cat.crosshair",
            new[] { ACO_HudSettings.ITEM_CROSSHAIR, ACO_HudSettings.ITEM_CROSSHAIR_SIZE, ACO_HudSettings.ITEM_CROSSHAIR_DISTANCE },
            new[] { "set.row.show", "set.row.size", "set.row.chdistance" }),
        new HudCategory(0, "set.cat.markers",
            new[] { ACO_HudSettings.ITEM_MARKER_SIZE, ACO_HudSettings.ITEM_INFO_ANGLE },
            new[] { "set.row.framesize", "set.row.infoangle" }),
        new HudCategory(1, "set.cat.score",
            new[] { ACO_HudSettings.ITEM_PANEL_X, ACO_HudSettings.ITEM_PANEL_Y, ACO_HudSettings.ITEM_PANEL_DISTANCE, ACO_HudSettings.ITEM_PANEL_SCALE, ACO_HudSettings.ITEM_HUD_FOLLOW },
            new[] { "set.row.leftright", "set.row.updown", "set.row.distance", "set.row.size", "set.row.follow" }),
        new HudCategory(1, "set.cat.result",
            new[] { ACO_HudSettings.ITEM_RESULT_X, ACO_HudSettings.ITEM_RESULT_Y, ACO_HudSettings.ITEM_RESULT_SCALE },
            new[] { "set.row.leftright", "set.row.updown", "set.row.size" }),
        new HudCategory(1, "set.cat.subtitle",
            new[] { ACO_HudSettings.ITEM_CHATTER_X, ACO_HudSettings.ITEM_CHATTER_Y, ACO_HudSettings.ITEM_CHATTER_SCALE },
            new[] { "set.row.leftright", "set.row.updown", "set.row.size" }),
        new HudCategory(2, "set.cat.radar",
            new[] { ACO_HudSettings.ITEM_RADAR, ACO_HudSettings.ITEM_RADAR_SIZE, ACO_HudSettings.ITEM_RADAR_X, ACO_HudSettings.ITEM_RADAR_Y, ACO_HudSettings.ITEM_RADAR_ALPHA, ACO_HudSettings.ITEM_RADAR_RANGE, ACO_HudSettings.ITEM_RADAR_BLIP },
            new[] { "set.row.show", "set.row.size", "set.row.leftright", "set.row.updown", "set.row.opacity", "set.row.range", "set.row.blip" }),
        new HudCategory(2, "set.cat.rwr",
            new[] { ACO_HudSettings.ITEM_RWR, ACO_HudSettings.ITEM_RWR_SIZE, ACO_HudSettings.ITEM_RWR_MISSILE_SIZE, ACO_HudSettings.ITEM_RWR_LOCK_SIZE },
            new[] { "set.row.show", "set.row.ringsize", "set.row.missilemark", "set.row.lockarc" }),
        // 일반(6-303): 거리 단위 · 갑판 요원(예전 분류 제목 키를 줄 이름으로) · 구름 품질
        new HudCategory(2, "set.cat.general",
            new[] { ACO_HudSettings.ITEM_DISTANCE_UNIT, ACO_HudSettings.ITEM_DECK_CREW, ACO_HudSettings.ITEM_CLOUD_QUALITY, ACO_HudSettings.ITEM_PILOT_TAGS },
            new[] { "set.row.unit", "set.cat.crew", "set.row.cloud", "set.row.pilottags" }),
        LanguageCategory,
    };

    private static HudCategory LanguageCategory => new HudCategory(2, "set.cat.language", new[] { ACO_HudSettings.ITEM_LANGUAGE }, new[] { "set.row.language" });

    private const float HudColWidth = 860f;
    private const float HudRowH = 80f;   // 판 10: 90 → 80(오른쪽 열 16줄이 판 밖으로 나가 언어 줄이 눌리지 않았다)
    private const float HudHeaderH = 76f;
    private const float HudCardGap = 30f;
    private static readonly Color HudAccent = new Color(1f, 0.85f, 0.35f, 1f);

    /// 분류 카드 하나. 반환값은 카드 높이.
    private static float MakeHudCard(RectTransform canvas, HudCategory cat, float cx, float y0, TextMeshProUGUI[] values, TMP_FontAsset font)
    {
        float h = HudHeaderH + cat.Items.Length * HudRowH + 16f;
        MakeUiBox(canvas, $"Card_{cat.Title}", new Vector2(cx, y0 - h * 0.5f), new Vector2(HudColWidth, h), new Color(0.04f, 0.09f, 0.06f, 1f));
        TextMeshProUGUI header = MakeUiText(canvas, cat.Title, new Vector2(cx, y0 - HudHeaderH * 0.5f), new Vector2(HudColWidth - 40f, HudHeaderH), 40f, font, ACO_LocalizationSetup.English(cat.Title));
        header.alignment = TextAlignmentOptions.Left;
        LocFit(header, 40f);
        header.color = HudAccent;
        for (int r = 0; r < cat.Items.Length; r++)
        {
            int i = cat.Items[r];
            float y = y0 - HudHeaderH - HudRowH * (r + 0.5f);
            TextMeshProUGUI l = MakeUiText(canvas, cat.Labels[r], new Vector2(cx - 215f, y), new Vector2(400f, HudRowH), 36f, font, ACO_LocalizationSetup.English(cat.Labels[r]));
            l.alignment = TextAlignmentOptions.Left;
            LocFit(l, 36f);
            MakeHudSettingButton(canvas, $"Minus_{i}", new Vector2(cx + 60f, y), font, "-", i, -1);
            values[i] = MakeUiText(canvas, $"Value_{i}", new Vector2(cx + 200f, y), new Vector2(160f, HudRowH), 36f, font, "-");
            LocFit(values[i], 36f);
            MakeHudSettingButton(canvas, $"Plus_{i}", new Vector2(cx + 340f, y), font, "+", i, 1);
        }
        return h;
    }

    /// HUD 설정 패널 프리팹(판 2.8m x 1.75m, 월드 공간 Canvas, 앞면은 루트 +Z 쪽): 3열에 분류 카드(점수 패널, 결과·안내 글자 / 무전 자막, 표적 마커, 레이더 /
    /// 크로스헤어, RWR) — 카드마다 제목 + 줄(이름 / − / 값 / +), 가운데 열 아래에 RESET. HUD(점수 패널·표적 마커·RWR·자막)는 씬 오브젝트라 Bake가 연결한다.
    public const string CreditsPath = "Assets/ACO_Addon/Credits/ACO_Credits.txt";

    /// 크레딧 보드 프리팹: 판 0.62m x 0.95m(사물함 폭 — 월드 공간 Canvas), 제목 + 스크롤 본문(텍스트 파일 Credits/ACO_Credits.txt — 실행할 때 ACO_CreditBoard가 읽는다).
    /// 6-228: 본문 글자 크기는 고정(34), 넘치면 끌기 · 스크롤바 · ▲▼ 버튼으로 본다. 선원실 가운데 사물함 앞에 기대 세운다(ACO_SceneBaker.CreateCreditBoard).
    public const float CreditW = 1240f;
    public const float CreditH = 1900f;
    public const float CreditUnit = 0.0005f;
    public static void CreateCreditBoardPrefab()
    {
        BuildTextBoard("ACO_CreditBoard", "credits.title", AssetDatabase.LoadAssetAtPath<TextAsset>(CreditsPath), null, FontPath);
    }

    /// 업데이트 노트 보드(6-251): 크레딧 보드와 같은 판 · 스크롤. 본문은 언어별 파일(Credits/ACO_Updates_ko · en · ja · zh_tw · zh_cn.txt — 설정 LANGUAGE를 따른다, 로컬. 파일이 없는 언어는 영어판).
    /// 한글 · 일본어가 있어 패널 글꼴(Pretendard + JP 폴백)을 쓴다. 내용은 텍스트 파일만 고치면 된다(실행할 때 읽는다).
    public const string UpdateBoardPrefabName = "ACO_UpdateBoard";
    public static readonly string[] UpdatesPaths = { "Assets/ACO_Addon/Credits/ACO_Updates_ko.txt", "Assets/ACO_Addon/Credits/ACO_Updates_en.txt", "Assets/ACO_Addon/Credits/ACO_Updates_ja.txt", "Assets/ACO_Addon/Credits/ACO_Updates_zh_tw.txt", "Assets/ACO_Addon/Credits/ACO_Updates_zh_cn.txt" };
    public static void CreateUpdateBoardPrefab()
    {
        var langs = new TextAsset[UpdatesPaths.Length];
        for (int i = 0; i < langs.Length; i++) { langs[i] = AssetDatabase.LoadAssetAtPath<TextAsset>(UpdatesPaths[i]); }
        if (!PanelFontsReady()) { EnsureTutorialFonts(); }
        BuildTextBoard(UpdateBoardPrefabName, "updates.title", langs[1], langs, PanelFontPath);
    }

    /// 크레딧 · 업데이트 노트 공용 판(6-228 · 6-251). langs가 있으면 언어별 본문(ACO_CreditBoard.LanguageSources), 없으면 source 하나.
    private static void BuildTextBoard(string prefabName, string titleKey, TextAsset source, TextAsset[] langs, string fontPath)
    {
        EnsureFolder("Assets/ACO_Addon", "Prefabs");
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(fontPath);
        if (font == null) { font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath); }
        if (font == null)   // 패널 글꼴도 기본 글꼴도 없다
        {
            Debug.LogError($"[ACO] TMP 폰트를 찾지 못했습니다: {FontPath} — Window → TextMeshPro → Import TMP Essential Resources를 먼저 실행하세요.");
            return;
        }

        // 판 3(6-228): 사물함 폭(0.62m) x 0.95m — 캔버스 1240 x 1900 단위 x 0.0005. 불투명 판 + 얇은 틀, 제목은 고정, 본문은 스크롤.
        GameObject root = new GameObject(prefabName);
        ACO_CreditBoard board = root.AddUdonSharpComponent<ACO_CreditBoard>();
        RectTransform canvas = MakeUiPanel(root.transform, CreditW, CreditH);
        canvas.localScale = Vector3.one * CreditUnit;
        canvas.Find("Background").GetComponent<Image>().color = new Color(0.02f, 0.05f, 0.04f, 1f);
        Color frame = new Color(0.32f, 0.36f, 0.34f, 1f);
        float t = 14f;
        MakeUiBox(canvas, "Frame_T", new Vector2(0f, CreditH * 0.5f - t * 0.5f), new Vector2(CreditW, t), frame);
        MakeUiBox(canvas, "Frame_B", new Vector2(0f, -CreditH * 0.5f + t * 0.5f), new Vector2(CreditW, t), frame);
        MakeUiBox(canvas, "Frame_L", new Vector2(-CreditW * 0.5f + t * 0.5f, 0f), new Vector2(t, CreditH), frame);
        MakeUiBox(canvas, "Frame_R", new Vector2(CreditW * 0.5f - t * 0.5f, 0f), new Vector2(t, CreditH), frame);
        LocLabel(MakeUiText(canvas, "Title", new Vector2(0f, 865f), new Vector2(1180f, 100f), 64f, font, ""), titleKey);

        // 스크롤 창: 위 810 ~ 아래 -750, 오른쪽 50은 스크롤바
        GameObject viewGo = new GameObject("ScrollView", typeof(RectTransform));
        RectTransform view = viewGo.GetComponent<RectTransform>();
        view.SetParent(canvas, false);
        view.anchoredPosition = new Vector2(0f, 30f);
        view.sizeDelta = new Vector2(1180f, 1560f);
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
        port.offsetMax = new Vector2(-50f, 0f);
        portGo.AddComponent<RectMask2D>();
        Image catcher = portGo.AddComponent<Image>();   // 빈 곳을 잡아도 끌린다
        catcher.color = new Color(0f, 0f, 0f, 0f);

        TextMeshProUGUI body = MakeUiText(port, "Body", Vector2.zero, new Vector2(1100f, 1500f), 34f, font, source != null ? source.text : "(" + prefabName + ")");
        RectTransform br = body.rectTransform;
        br.anchorMin = new Vector2(0f, 1f);
        br.anchorMax = new Vector2(1f, 1f);
        br.pivot = new Vector2(0.5f, 1f);
        br.offsetMin = new Vector2(16f, -1500f);
        br.offsetMax = new Vector2(-16f, -8f);
        body.alignment = TextAlignmentOptions.TopLeft;
        body.enableWordWrapping = true;
        body.enableAutoSizing = false;
        body.fontSize = 34f;
        body.color = new Color(0.85f, 0.95f, 0.88f, 1f);
        ContentSizeFitter fit = body.gameObject.AddComponent<ContentSizeFitter>();
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        fit.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

        // 스크롤바(오른쪽 30)
        Image track = MakeUiBox(view, "Scrollbar", new Vector2(575f, 0f), new Vector2(30f, 1560f), new Color(0.35f, 1f, 0.45f, 0.12f));
        track.raycastTarget = true;
        GameObject areaGo = new GameObject("Sliding Area", typeof(RectTransform));
        RectTransform area = areaGo.GetComponent<RectTransform>();
        area.SetParent(track.rectTransform, false);
        area.anchorMin = Vector2.zero;
        area.anchorMax = Vector2.one;
        area.offsetMin = new Vector2(0f, 6f);
        area.offsetMax = new Vector2(0f, -6f);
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

        scroll.content = br;
        scroll.viewport = port;
        scroll.verticalScrollbar = bar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

        // ▲ ▼ 버튼(반 화면씩)
        string[] icons = { "chevron_up", "chevron_down" };
        int[] steps = { -1, 1 };
        float[] xs = { -170f, 170f };
        var buttons = new Button[2];
        for (int i = 0; i < 2; i++)
        {
            Image img = MakeUiButton(canvas, i == 0 ? "Btn_Up" : "Btn_Down", new Vector2(xs[i], -845f), new Vector2(300f, 90f), font, "", 60f);
            MakeIcon(img.rectTransform, "Icon", LoadIcon(icons[i]), Vector2.zero, 70f);
            ACO_CreditScrollButton btn = img.gameObject.AddUdonSharpComponent<ACO_CreditScrollButton>();
            btn.Board = board;
            btn.Step = steps[i];
            buttons[i] = img.GetComponent<Button>();
            WireClick(buttons[i], btn);
        }

        board.Source = source;
        board.LanguageSources = langs;
        board.Body = body;
        board.Scroll = scroll;
        board.Viewport = port;
        board.ScrollControls = new GameObject[] { track.gameObject, buttons[0].gameObject, buttons[1].gameObject };
        board.UpButton = buttons[0];
        board.DownButton = buttons[1];

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{prefabName}.prefab");
        ACO_PrefabVersions.Stamp(prefabName);
        ACO_PrefabBuilder.DestroyAfterSetup(root);
        AssetDatabase.SaveAssets();
        Debug.Log($"[ACO] {prefabName} 프리팹 생성 완료: {AssetDatabase.GetAssetPath(prefab)} — 내용은 텍스트 파일을 고치면 된다(실행할 때 읽는다).");
    }

    public static void CreateHudSettingsPrefab()
    {
        EnsureFolder("Assets/ACO_Addon", "Prefabs");
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null)
        {
            Debug.LogError($"[ACO] TMP 폰트를 찾지 못했습니다: {FontPath} — Window → TextMeshPro → Import TMP Essential Resources를 먼저 실행하세요.");
            return;
        }

        GameObject root = new GameObject("ACO_HudSettings");
        ACO_HudSettings settings = root.AddUdonSharpComponent<ACO_HudSettings>();

        const float top = 820f;
        float[] colX = { -900f, 0f, 900f };
        float[] colY = { top, top, top };
        RectTransform canvas = MakeUiPanel(root.transform, 2800f, 1950f);
        MakeUiText(canvas, "set.title", new Vector2(0f, 905f), new Vector2(2700f, 100f), 70f, font, ACO_LocalizationSetup.English("set.title"));
        var values = new TextMeshProUGUI[ACO_HudSettings.ITEM_COUNT];
        foreach (HudCategory cat in HudCategories)
        {
            float h = MakeHudCard(canvas, cat, colX[cat.Column], colY[cat.Column], values, font);
            colY[cat.Column] -= h + HudCardGap;
        }
        // 가운데 열 아래: RESET + 안내
        float ry = colY[1] - 70f;
        Image reset = MakeUiButton(canvas, "Reset", new Vector2(colX[1], ry), new Vector2(500f, 110f), font, ACO_LocalizationSetup.English("set.reset"), 50f);
        TextMeshProUGUI resetLabel = reset.GetComponentInChildren<TextMeshProUGUI>();
        resetLabel.name = "set.reset";
        LocFit(resetLabel, 50f);
        ACO_HudSettingButton rb = reset.gameObject.AddUdonSharpComponent<ACO_HudSettingButton>();
        rb.Settings = settings;
        rb.Direction = 0;
        WireClick(reset.GetComponent<Button>(), rb);
        LocFit(MakeUiText(canvas, "set.hint", new Vector2(colX[1], ry - 120f), new Vector2(HudColWidth, 100f), 30f, font, ACO_LocalizationSetup.English("set.hint")), 30f);
        settings.ValueTexts = values;

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/ACO_HudSettings.prefab");
        ACO_PrefabVersions.Stamp("ACO_HudSettings");
        ACO_PrefabBuilder.DestroyAfterSetup(root);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[ACO] HUD 설정 패널 프리팹 생성 완료: {AssetDatabase.GetAssetPath(prefab)} — 씬(로비·격납고)에 두면 Bake가 HUD를 연결합니다.");
    }

    /// 번역 라벨: 언어마다 길이가 달라 칸을 넘으면 70%까지 줄인다(6-166).
    private static void LocFit(TextMeshProUGUI t, float size)
    {
        t.enableAutoSizing = true;
        t.fontSizeMax = size;
        t.fontSizeMin = size * 0.7f;
    }

    private static void MakeHudSettingButton(RectTransform canvas, string name, Vector2 pos, TMP_FontAsset font, string label, int item, int direction)
    {
        Image img = MakeUiButton(canvas, name, pos, new Vector2(120f, 76f), font, label, 56f);
        ACO_HudSettingButton b = img.gameObject.AddUdonSharpComponent<ACO_HudSettingButton>();
        b.Item = item;
        b.Direction = direction;
        WireClick(img.GetComponent<Button>(), b);
    }

    public static bool EnsureLockVisuals(ACO_TargetMarkers markers)
    {
        bool changed = false;
        Shader markerShader = Shader.Find("ACO/MarkerOverlay");
        if (markerShader == null) { return false; }
        if (markers.LockingMaterial == null) { markers.LockingMaterial = LoadOrSaveMaterial(markerShader, LockingGreen, "ACO_MarkerLocking"); changed = true; }
        if (markers.LockedMaterial == null) { markers.LockedMaterial = LoadOrSaveMaterial(markerShader, LockedRed, "ACO_MarkerLocked"); changed = true; }
        if (markers.LockCrossMesh == null)
        {
            EnsureFolder("Assets/ACO_Addon", "Generated");
            Mesh cross = AssetDatabase.LoadAssetAtPath<Mesh>($"{GeneratedDir}/ACO_LockCross.asset");
            if (cross == null) { cross = SaveMesh(BuildCrossMesh(0.5f, 0.1f, 0.035f, "ACO_LockCross"), "ACO_LockCross"); }
            markers.LockCrossMesh = cross;
            changed = true;
        }
        bool complete = markers.LockDiamonds != null && markers.LockDiamonds.Length >= ACO_TargetMarkers.MAX_LOCKS
            && markers.LockDiamondRenderers != null && markers.LockDiamondRenderers.Length >= ACO_TargetMarkers.MAX_LOCKS;
        if (complete)
        {
            foreach (Transform d in markers.LockDiamonds) { if (d == null) { complete = false; break; } }
        }
        if (!complete && markers.AirMesh != null)
        {
            MakeLockDiamonds(markers.transform, markers);
            changed = true;
        }
        if (EnsureCrewLockFrames(markers, markerShader)) { changed = true; }
        return changed;
    }

    private static readonly Color CrewOrange = new Color(1f, 0.6f, 0.12f, 0.9f);

    /// 동료 락온 테두리 풀(6-393): 칸마다 주황 사각 테두리 + 왼쪽 아래 글자(PLT/WSO — 런타임이 넣는다). 이미 있는 이름(CrewLock_k)은 재사용. 바꿨으면 true.
    private static bool EnsureCrewLockFrames(ACO_TargetMarkers markers, Shader markerShader)
    {
        int n = ACO_TargetMarkers.MAX_LOCKS;
        bool complete = markers.CrewFrames != null && markers.CrewFrames.Length >= n
            && markers.CrewFrameRenderers != null && markers.CrewFrameRenderers.Length >= n
            && markers.CrewLabels != null && markers.CrewLabels.Length >= n
            && markers.CrewLabelRenderers != null && markers.CrewLabelRenderers.Length >= n;
        if (complete)
        {
            for (int k = 0; k < n; k++)
            {
                if (markers.CrewFrames[k] == null || markers.CrewFrameRenderers[k] == null || markers.CrewLabels[k] == null || markers.CrewLabelRenderers[k] == null) { complete = false; break; }
            }
        }
        if (complete || markers.AirMesh == null) { return false; }
        TextMeshPro sample = markers.TgtLabels != null && markers.TgtLabels.Length > 0 ? markers.TgtLabels[0] : null;
        if (sample == null) { return false; }
        Material mat = LoadOrSaveMaterial(markerShader, CrewOrange, "ACO_MarkerCrew");
        var frames = new Transform[n];
        var frameRenderers = new MeshRenderer[n];
        var labels = new TextMeshPro[n];
        var labelRenderers = new MeshRenderer[n];
        for (int k = 0; k < n; k++)
        {
            Transform existing = markers.transform.Find("CrewLock_" + k);
            if (existing != null) { Undo.DestroyObjectImmediate(existing.gameObject); }
            GameObject f = new GameObject("CrewLock_" + k);
            f.transform.SetParent(markers.transform, false);
            Undo.RegisterCreatedObjectUndo(f, "ACO crew lock frame");
            f.AddComponent<MeshFilter>().sharedMesh = markers.AirMesh;
            MeshRenderer r = f.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            // 글자: 테두리 왼쪽 아래 바깥(위 TGT · 아래 이름표와 겹치지 않게), 오른쪽 아래 맞춤
            TextMeshPro t = MakeText(f.transform, "Label", new Vector3(-0.56f, -0.5f, 0f), 2.5f, CrewOrange,
                TextAlignmentOptions.BottomRight, new Vector2(3f, 1f), new Vector2(1f, 0f), sample.font, sample.fontSharedMaterial, "WSO");
            f.SetActive(false);
            frames[k] = f.transform;
            frameRenderers[k] = r;
            labels[k] = t;
            labelRenderers[k] = t.GetComponent<MeshRenderer>();
        }
        markers.CrewFrames = frames;
        markers.CrewFrameRenderers = frameRenderers;
        markers.CrewLabels = labels;
        markers.CrewLabelRenderers = labelRenderers;
        return true;
    }

    /// 락온 칸마다 하나씩 마름모 풀(ACO_TargetMarkers.MAX_LOCKS개)을 만든다. 이미 있는 이름(LockDiamond, LockDiamond_k)은 재사용한다
    /// (예전 단일 락온 버전이 만든 'LockDiamond'는 0번 칸이 된다).
    private static void MakeLockDiamonds(Transform parent, ACO_TargetMarkers markers)
    {
        int n = ACO_TargetMarkers.MAX_LOCKS;
        var diamonds = new Transform[n];
        var renderers = new MeshRenderer[n];
        for (int k = 0; k < n; k++)
        {
            Transform existing = parent.Find("LockDiamond_" + k);
            if (existing == null && k == 0) { existing = parent.Find("LockDiamond"); }
            GameObject d;
            if (existing != null)
            {
                d = existing.gameObject;
                d.name = "LockDiamond_" + k;
            }
            else
            {
                d = new GameObject("LockDiamond_" + k);
                d.transform.SetParent(parent, false);
                Undo.RegisterCreatedObjectUndo(d, "ACO lock diamond");
            }
            MeshFilter mf = d.GetComponent<MeshFilter>();
            if (mf == null) { mf = d.AddComponent<MeshFilter>(); }
            mf.sharedMesh = markers.AirMesh;
            MeshRenderer r = d.GetComponent<MeshRenderer>();
            if (r == null) { r = d.AddComponent<MeshRenderer>(); }
            r.sharedMaterial = markers.LockingMaterial;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            d.SetActive(false);
            diamonds[k] = d.transform;
            renderers[k] = r;
        }
        markers.LockDiamonds = diamonds;
        markers.LockDiamondRenderers = renderers;
    }
    private static readonly Color WaypointBlue = new Color(0.55f, 0.8f, 1f, 0.45f);
    private static readonly Color DestinationCyan = new Color(0.4f, 0.9f, 1f, 0.85f);
    public static readonly Color UnknownYellow = new Color(0.9f, 0.72f, 0.1f, 0.7f);   // 6-304 회색 → 짙은 노랑
    public static readonly Color CivilianBlue = new Color(0.4f, 0.75f, 1f, 0.7f);    // 6-304 초록 → 아군과 같은 하늘색

    /// Bake용: 표적 마커의 빈 아군/경유점/목적지 머티리얼을 채운다(예전 HUD 프리팹에는 이 칸이 없었다). 바꿨으면 true.
    public static bool FillMarkerMaterials(ACO_TargetMarkers markers)
    {
        if (markers.FriendlyMaterial != null && markers.WaypointMaterial != null && markers.DestinationMaterial != null
            && markers.UnknownMaterial != null && markers.CivilianMaterial != null) { return false; }
        Shader markerShader = Shader.Find("ACO/MarkerOverlay");
        if (markerShader == null) { return false; }
        if (markers.FriendlyMaterial == null) { markers.FriendlyMaterial = LoadOrSaveMaterial(markerShader, FriendlyBlue, "ACO_MarkerFriendly"); }
        if (markers.WaypointMaterial == null) { markers.WaypointMaterial = LoadOrSaveMaterial(markerShader, WaypointBlue, "ACO_MarkerWaypoint"); }
        if (markers.DestinationMaterial == null) { markers.DestinationMaterial = LoadOrSaveMaterial(markerShader, DestinationCyan, "ACO_MarkerDestination"); }
        // 시가지 정밀 타격(6-270): 미확인 짙은 노랑 · 민간 하늘색(6-304)
        if (markers.UnknownMaterial == null) { markers.UnknownMaterial = LoadOrSaveMaterial(markerShader, UnknownYellow, "ACO_MarkerUnknown"); }
        if (markers.CivilianMaterial == null) { markers.CivilianMaterial = LoadOrSaveMaterial(markerShader, CivilianBlue, "ACO_MarkerCivilian"); }
        return true;
    }

    /// 작전 테이블(ACO_TacticalMap)을 씬에 만든다: 둥근 테이블(윗면 = 해수면, 높이 0.9m) + 바다 원판 + 축소 지형 메시 자리 + 마커 원본(꺼 둔 자식).
    /// 마커 = 빈 루트(위치·방향) + Body(모양) + 선택: TGT 고리, Label(이름표), 루트의 꼬리 궤적. 생성기·게임 진행은 Bake가 연결한다.
    public static GameObject CreateTacticalMap() { return CreateTacticalMap(true, 1.4f); }

    /// withTable이 거짓이면 받침 없이 지도만 만든다. 루트가 테이블 윗면이 된다(CIC의 Int_PlotTable).
    public static GameObject CreateTacticalMap(bool withTable, float radius)
    {
        EnsureFolder("Assets/ACO_Addon", "Generated");
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        Shader unlit = Shader.Find("Unlit/Color");

        var root = new GameObject("ACO_TacticalMap");
        ACO_TacticalMap map = root.AddUdonSharpComponent<ACO_TacticalMap>();
        map.MapRadius = radius;
        float r = radius;
        float tableHeight = withTable ? 0.9f : 0f;
        if (withTable) { MakeMapTable(root.transform, r, tableHeight, unlit); }

        var mapRoot = new GameObject("MapRoot");
        mapRoot.transform.SetParent(root.transform, false);
        mapRoot.transform.localPosition = new Vector3(0f, tableHeight + 0.003f, 0f);

        GameObject sea = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        sea.name = "Sea";
        Object.DestroyImmediate(sea.GetComponent<Collider>());
        sea.transform.SetParent(mapRoot.transform, false);
        sea.transform.localPosition = new Vector3(0f, -0.002f, 0f);
        sea.transform.localScale = new Vector3(r * 2f, 0.001f, r * 2f);
        sea.GetComponent<MeshRenderer>().sharedMaterial = LoadOrSaveMaterial(unlit, new Color(0.06f, 0.16f, 0.30f), "ACO_MapSea");

        var terrain = new GameObject("Terrain");
        terrain.transform.SetParent(mapRoot.transform, false);
        MeshFilter terrainFilter = terrain.AddComponent<MeshFilter>();
        MeshRenderer terrainRenderer = terrain.AddComponent<MeshRenderer>();
        terrainRenderer.sharedMaterial = TableTerrainHoloMaterial();   // 6-319: 윗면 육각형만 · 반투명(홀로그램)
        terrainRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        Vector3 airShape = new Vector3(0.012f, 0.004f, 0.03f);
        map.MapRoot = mapRoot.transform;
        map.TerrainFilter = terrainFilter;
        map.PlayerMarker = MakeMapMarker(mapRoot.transform, "PlayerMarker", airShape, new Color(0.35f, 0.7f, 1f), true, false, font);
        map.EnemyAirMarker = MakeMapMarker(mapRoot.transform, "EnemyAirMarker", airShape, new Color(1f, 0.25f, 0.2f), true, false, null);
        map.GroundMarker = MakeMapMarker(mapRoot.transform, "GroundMarker", new Vector3(0.01f, 0.008f, 0.01f), new Color(1f, 0.55f, 0.15f), false, true, null);
        map.ObjectiveMarker = MakeMapMarker(mapRoot.transform, "ObjectiveMarker", new Vector3(0.018f, 0.014f, 0.018f), new Color(1f, 0.85f, 0.2f), false, false, null);
        map.FriendlyMarker = MakeMapMarker(mapRoot.transform, "FriendlyMarker", airShape, new Color(0.3f, 1f, 0.45f), true, false, null);
        EnsureMapVipMarker(map);
        map.BaseMarker = MakeMapMarker(mapRoot.transform, "BaseMarker", new Vector3(0.02f, 0.006f, 0.06f), new Color(0.35f, 0.7f, 1f), false, false, null);
        ACO_RadarBuilder.EnsureTacticalNorthMark(map);
        ACO_RadarBuilder.EnsureTacticalGrid(map);   // 좌표 격자(6-301)
        return root;
    }

    /// 작전 테이블의 아군 호위 대상(VIP) 마커 원본(6-285): FriendlyMarker와 같은 초록 + 이름표 "VIP". 이미 있으면 그대로. 바꿨으면 true.
    public static bool EnsureMapVipMarker(ACO_TacticalMap map)
    {
        if (map == null || map.MapRoot == null || map.VipMarker != null) { return false; }
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        GameObject vip = MakeMapMarker(map.MapRoot, "VipMarker", new Vector3(0.012f, 0.004f, 0.03f), new Color(0.3f, 1f, 0.45f), true, false, font);
        Transform label = vip.transform.Find("Label");
        if (label != null) { label.GetComponent<TextMeshPro>().text = "VIP"; }
        map.VipMarker = vip;
        EditorUtility.SetDirty(map);
        return true;
    }

    private static void MakeMapTable(Transform root, float r, float tableHeight, Shader unlit)
    {
        GameObject table = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        table.name = "Table";
        table.transform.SetParent(root, false);
        table.transform.localPosition = new Vector3(0f, tableHeight * 0.5f, 0f);
        table.transform.localScale = new Vector3(r * 2f + 0.2f, tableHeight * 0.5f, r * 2f + 0.2f);
        Material tableMat = LoadOrSaveMaterial(unlit, new Color(0.12f, 0.13f, 0.14f), "ACO_MapTable");
        // 예전에 이 머티리얼이 바다 너울 머티리얼의 Variant(부모 = ACO_OceanSwell)가 돼 탁자가 바다로 보였다 — 부모를 끊고 셰이더·색을 되돌린다
        if (tableMat.parent != null || tableMat.shader != unlit)
        {
            tableMat.parent = null;
            tableMat.shader = unlit;
            tableMat.SetColor("_Color", new Color(0.12f, 0.13f, 0.14f));
            EditorUtility.SetDirty(tableMat);
        }
        table.GetComponent<MeshRenderer>().sharedMaterial = tableMat;
    }

    private static GameObject MakeMapMarker(Transform parent, string name, Vector3 shape, Color color, bool trail, bool tgtRing, TMP_FontAsset labelFont)
    {
        Shader unlit = Shader.Find("Unlit/Color");
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Body";
        Object.DestroyImmediate(body.GetComponent<Collider>());
        body.transform.SetParent(go.transform, false);
        body.transform.localScale = shape;
        MeshRenderer br = body.GetComponent<MeshRenderer>();
        br.sharedMaterial = LoadOrSaveMaterial(unlit, color, "ACO_Map" + name);
        br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        if (trail)
        {
            TrailRenderer tr = go.AddComponent<TrailRenderer>();
            tr.time = 8f;
            tr.startWidth = 0.004f;
            tr.endWidth = 0f;
            tr.minVertexDistance = 0.002f;
            tr.autodestruct = false;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.sharedMaterial = LoadOrSaveMaterial(Shader.Find("Sprites/Default"), Color.white, "ACO_MapTrail");
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
                new[] { new GradientAlphaKey(0.8f, 0f), new GradientAlphaKey(0f, 1f) });
            tr.colorGradient = g;
        }

        if (tgtRing)
        {
            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "TGT";
            Object.DestroyImmediate(ring.GetComponent<Collider>());
            ring.transform.SetParent(go.transform, false);
            ring.transform.localScale = new Vector3(0.03f, 0.0005f, 0.03f);
            ring.GetComponent<MeshRenderer>().sharedMaterial = LoadOrSaveMaterial(unlit, new Color(1f, 0.85f, 0.2f), "ACO_MapTargetRing");
            ring.SetActive(false);
        }

        if (labelFont != null)
        {
            var label = new GameObject("Label", typeof(RectTransform));
            label.transform.SetParent(go.transform, false);
            label.transform.localPosition = new Vector3(0f, 0.035f, 0f);
            TextMeshPro t = label.AddComponent<TextMeshPro>();
            t.font = labelFont;
            t.fontSize = 0.25f;
            t.alignment = TextAlignmentOptions.Center;
            t.enableWordWrapping = false;
            t.color = color;
            t.rectTransform.sizeDelta = new Vector2(0.4f, 0.05f);
            t.text = "";
        }

        go.SetActive(false);
        return go;
    }

    /// 무전 채터(ACO_Chatter)를 씬에 만든다: 머리를 따라오는 자막 한 줄(가운데 정렬, 줄바꿈 허용) + 2D 음성 AudioSource.
    /// 글자는 HUD와 같은 '항상 맨 위' 머티리얼(Generated/ACO_HUDTextOverlay — HUD 프리팹을 만들 때 생긴다)을 쓴다.
    public const float SubtitleWrapWidth = 22f;

    public static GameObject CreateChatter()
    {
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null)
        {
            Debug.LogError($"[ACO] TMP 폰트를 찾지 못했습니다: {FontPath} — Window → TextMeshPro → Import TMP Essential Resources를 먼저 실행하세요.");
            return null;
        }
        Material textMat = AssetDatabase.LoadAssetAtPath<Material>($"{GeneratedDir}/ACO_HUDTextOverlay.mat");
        if (textMat == null) { textMat = font.material; }

        var root = new GameObject("ACO_Chatter");
        ACO_Chatter radio = root.AddUdonSharpComponent<ACO_Chatter>();

        // 한 단위 = 0.03m(점수 패널과 같다). 폭 SubtitleWrapWidth(22단위 ≈ 0.66m — 영어 약 80자 · 한글/일본어 약 40자)를 넘치면 줄바꿈.
        // 6-236: 예전 50단위(≈1.5m)는 영어 180자가 한 줄이라 긴 대사가 한 줄로 길게 늘어졌다.
        var panel = new GameObject("SubtitlePanel");
        panel.transform.SetParent(root.transform, false);
        panel.transform.localScale = Vector3.one * 0.03f;
        TextMeshPro text = MakeText(panel.transform, "Subtitle", Vector3.zero, 6f, Color.white,
            TextAlignmentOptions.Bottom, new Vector2(SubtitleWrapWidth, 8f), new Vector2(0.5f, 0f), font, textMat, "[AWACS] Chatter check.");
        text.enableWordWrapping = true;

        var voiceGo = new GameObject("Voice");
        voiceGo.transform.SetParent(root.transform, false);
        AudioSource voice = voiceGo.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 0f;

        radio.Panel = panel.transform;
        radio.SubtitleText = text;
        radio.Voice = voice;
        return root;
    }

    /// 화면 암전 구: 머리를 감싸는 검은 구(ACO/MarkerOverlay — 항상 맨 위, 양면, 알파). 다른 오버레이(마커·HUD)보다 나중에 그린다.
    public static Renderer CreateScreenFadeSphere(Transform parent)
    {
        EnsureFolder("Assets/ACO_Addon", "Generated");
        Material mat = AssetDatabase.LoadAssetAtPath<Material>($"{GeneratedDir}/ACO_ScreenFade.mat");
        if (mat == null) { mat = SaveMaterial(Shader.Find("ACO/MarkerOverlay"), new Color(0f, 0f, 0f, 0f), "ACO_ScreenFade", 4900); }

        var go = new GameObject("FadeSphere");
        go.transform.SetParent(parent, false);
        go.transform.localScale = Vector3.one * 0.3f;
        go.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
        MeshRenderer r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sortingOrder = ScreenFadeSortingOrder;
        r.enabled = false;
        return r;
    }

    /// 화면 암전 구의 그리기 순서(6-187): 반투명은 렌더 큐보다 sorting order를 먼저 본다 — 순서를 올린 캔버스(튜토리얼 버튼 1 · 팝업 2)·
    /// 애프터버너 불꽃(1)이 큐 4900의 암전 위로 비쳤다. 최댓값으로 둬 무엇이든 덮는다.
    public const int ScreenFadeSortingOrder = 32767;

    private const string DecalGunFbx = "Assets/ACO_Addon/Models/DecalGun/ACO_DecalGun.fbx";
    private const string DecalGunTexture = "Assets/ACO_Addon/Models/DecalGun/ACO_DecalGun_Albedo.png";
    private const string SprayMistTexture = "Assets/ACO_Addon/Models/DecalGun/ACO_SprayMist.png";

    /// 데칼 건 머티리얼: 텍스처 한 장(금속·고무·컵 라벨), 격납고 빛을 받는다(Standard). 있으면 그 자리에서 고친다.
    private static Material DecalGunMaterial()
    {
        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(DecalGunTexture);
        if (tex == null) { throw new System.InvalidOperationException($"[ACO] {DecalGunTexture}가 없습니다. Tools/aco_decal_gun_model.py를 실행하세요."); }
        string path = $"{GeneratedDir}/ACO_DecalGun_Model.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool created = m == null;
        if (created) { m = new Material(Shader.Find("Standard")) { name = "ACO_DecalGun_Model" }; }
        m.mainTexture = tex;
        m.color = Color.white;
        m.SetFloat("_Metallic", 0.25f);
        m.SetFloat("_Glossiness", 0.5f);
        if (created) { AssetDatabase.CreateAsset(m, path); } else { EditorUtility.SetDirty(m); }
        return m;
    }

    /// 데칼 건 도료 안개(간단한 파티클 — 기본 파티클 텍스처 대신 직접 만든 부드러운 점): 노즐 앞 6도 원뿔로 3~4m/s,
    /// 0.3~0.45초 동안 3cm → 약 10cm로 커지며 옅어진다. 월드 공간(총을 움직여도 뿜은 자리에), 방출은 스크립트가 Emit으로.
    private static ParticleSystem CreateSprayMist(Transform muzzle)
    {
        var importer = AssetImporter.GetAtPath(SprayMistTexture) as TextureImporter;
        if (importer != null && (!importer.alphaIsTransparency || importer.wrapMode != TextureWrapMode.Clamp))
        {
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
        }
        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(SprayMistTexture);
        string matPath = $"{GeneratedDir}/ACO_SprayMist.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        bool created = mat == null;
        if (created) { mat = new Material(Shader.Find("ACO/FxParticle")) { name = "ACO_SprayMist" }; }
        mat.mainTexture = tex;
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_Boost", 1f);
        if (created) { AssetDatabase.CreateAsset(mat, matPath); } else { EditorUtility.SetDirty(mat); }

        var go = new GameObject("SprayMist");
        go.transform.SetParent(muzzle, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.45f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 4f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.04f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new Color(0.92f, 0.92f, 0.9f, 0.45f);
        main.maxParticles = 100;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        ParticleSystem.EmissionModule emission = ps.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 6f;
        shape.radius = 0.003f;
        ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 3f));
        ParticleSystem.ColorOverLifetimeModule color = ps.colorOverLifetime;
        color.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.4f), new GradientAlphaKey(0f, 1f) });
        color.color = new ParticleSystem.MinMaxGradient(grad);
        ParticleSystem.VelocityOverLifetimeModule vel = ps.velocityOverLifetime;
        vel.enabled = false;
        ParticleSystem.LimitVelocityOverLifetimeModule limit = ps.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.limit = 0.5f;
        limit.dampen = 0.15f;   // 공기에 금방 느려진다
        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

    /// 작전 테이블 지형 홀로그램 재질(6-319, 사용자 "홀로그램 같아서 꽤 괜찮은데? 80%로 가자"): 정점 색 × 흰색 알파 0.8, 조명 없음, 깊이 쓰기 없음,
    /// 깊이 판정 LessEqual(벽 · 패널에 가려진다), 렌더 큐 2450 — 바다 격자(2440) 뒤라 섬 밑 격자가 비치고, CIC 패널 금속(2449)에 가려진다.
    public const float TableTerrainAlpha = 0.8f;
    public const int TableTerrainQueue = 2450;

    public static Material TableTerrainHoloMaterial()
    {
        const string name = "ACO_MapTerrainHolo";
        Material existing = AssetDatabase.LoadAssetAtPath<Material>($"{GeneratedDir}/{name}.mat");
        if (existing != null) { return existing; }
        var mat = new Material(Shader.Find("ACO/RadarVertexColor")) { name = name };
        mat.SetColor("_Color", new Color(1f, 1f, 1f, TableTerrainAlpha));
        mat.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
        mat.renderQueue = TableTerrainQueue;
        return SaveAsset(mat, $"{GeneratedDir}/{name}.mat");
    }

    /// 프리팹 수치 table-terrain-holo-1: 씬 작전 테이블 지형 렌더러를 홀로그램 재질로(예전 ACO_MapTerrain일 때만). 윗면만 그리기는 스크립트 기본값(TerrainSides 끔).
    public static void TuneTableTerrainHolo()
    {
        Material holo = TableTerrainHoloMaterial();
        foreach (ACO_TacticalMap map in Object.FindObjectsOfType<ACO_TacticalMap>(true))
        {
            if (map.TerrainFilter == null) { continue; }
            MeshRenderer r = map.TerrainFilter.GetComponent<MeshRenderer>();
            if (r == null || r.sharedMaterial == null || r.sharedMaterial.name != "ACO_MapTerrain") { continue; }
            Undo.RecordObject(r, "ACO table terrain");
            r.sharedMaterial = holo;
            EditorUtility.SetDirty(r);
        }
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
    }

    private static Material LoadOrSaveMaterial(Shader shader, Color color, string name)
    {
        Material existing = AssetDatabase.LoadAssetAtPath<Material>($"{GeneratedDir}/{name}.mat");
        return existing != null ? existing : SaveMaterial(shader, color, name);
    }

    private static Material SaveMaterial(Shader shader, Color color, string name, int renderQueue = -1)
    {
        var mat = new Material(shader) { name = name };
        mat.SetColor("_Color", color);
        if (renderQueue >= 0) { mat.renderQueue = renderQueue; }
        return SaveAsset(mat, $"{GeneratedDir}/{name}.mat");
    }

    private static MeshRenderer MakeQuad(Transform parent, string name, Vector3 localPos, Vector3 localScale, Mesh mesh, Material mat)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return r;
    }

    /// 같은 경로에 이미 있으면 내용을 덮어써서 기존 참조(GUID)를 유지한다.
    private static T SaveAsset<T>(T obj, string path) where T : Object
    {
        T existing = AssetDatabase.LoadAssetAtPath<T>(path);
        if (existing != null)
        {
            EditorUtility.CopySerialized(obj, existing);
            EditorUtility.SetDirty(existing);
            return existing;
        }
        AssetDatabase.CreateAsset(obj, path);
        return obj;
    }

    private static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder($"{parent}/{name}")) { AssetDatabase.CreateFolder(parent, name); }
    }
}
