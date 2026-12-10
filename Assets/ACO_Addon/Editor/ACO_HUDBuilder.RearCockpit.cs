using System.Collections.Generic;
using ACO;
using SaccFlightAndVehicles;
using TMPro;
using UdonSharpEditor;
using UnityEngine;

/// F형 뒷좌석 화면(6-346): 설치 도구(ACO_AirframeInstaller)가 E형 프리팹의 기체(SaccEntity) 아래에 만든다 — F형 부품 묶음에 들어간다.
/// 화면 자리 = F형 조종석(cockpit.F) 뒷좌석 계기판 유리면(기체 좌표, 앞면 −Z = 뒷좌석 쪽 — 메시에서 잰 값). 글자 · 표시는 유리면 2~3mm 앞.
public partial class ACO_HUDBuilder
{
    public const string RearCockpitName = "ACO_RearCockpit";

    // 유리면 가운데 · 크기(m) — cockpit.F
    private static readonly Vector3 RearMainCenter = new Vector3(0f, 2.9095f, 3.335f);
    private static readonly Vector2 RearMainSize = new Vector2(0.19f, 0.279f);
    private static readonly Vector3 RearLeftCenter = new Vector3(-0.2135f, 2.8945f, 3.342f);
    private static readonly Vector3 RearRightCenter = new Vector3(0.2135f, 2.8945f, 3.342f);
    private static readonly Vector2 RearMpcdSize = new Vector2(0.097f, 0.119f);
    private static readonly Vector3 RearTopCenter = new Vector3(0f, 3.169f, 3.330f);
    private static readonly Vector2 RearTopSize = new Vector2(0.16f, 0.148f);
    private static readonly Vector3 RearLowCenter = new Vector3(-0.2f, 2.707f, 3.330f);
    private static readonly Vector2 RearLowSize = new Vector2(0.116f, 0.098f);
    private const float RearFront = 0.003f;   // 유리면 앞으로

    private static readonly Color RearGreen = new Color(0.35f, 1f, 0.45f, 1f);

    /// 뒷좌석 화면 묶음을 entity 아래에 만든다(이미 있으면 지우고 다시). 돌려준 오브젝트를 F형 부품 묶음에 넣는다.
    public static GameObject BuildRearCockpit(Transform entityT, SaccEntity entity, SaccAirVehicle air, ACO_AirframeVariant variant)
    {
        Transform old = entityT.Find(RearCockpitName);
        if (old != null) { Object.DestroyImmediate(old.gameObject); }
        TMP_FontAsset font = TutorialFont();

        var root = new GameObject(RearCockpitName);
        root.transform.SetParent(entityT, false);
        ACO_RearCockpit rc = root.AddUdonSharpComponent<ACO_RearCockpit>();
        rc.Entity = entity;
        rc.Airframe = variant;

        // ① 지도: 화면 위쪽 정사각형(좌석 필터 = 뒷자리 — 지도가 스스로 켜고 끈다)
        float mapSize = 0.172f;
        float mapTop = RearMainCenter.y + RearMainSize.y * 0.5f - 0.006f;
        Vector3 mapPos = new Vector3(RearMainCenter.x, mapTop - mapSize * 0.54f, RearMainCenter.z - RearFront);
        ACO_CockpitMap map = ACO_RadarBuilder.BuildPanelMap(root.transform, "Map", mapPos, mapSize);
        if (map != null)
        {
            map.EntityControl = entity;
            map.SeatFilter = ACO_CockpitMap.SEAT_PASSENGER;
        }

        var screens = new GameObject("Screens");
        screens.transform.SetParent(root.transform, false);
        rc.Screens = screens;

        // ① 아래 범례(번역 라벨 — 이름 = 키)
        float legendTop = mapPos.y - mapSize * 0.54f - 0.004f;
        float legendBottom = RearMainCenter.y - RearMainSize.y * 0.5f + 0.004f;
        Vector3 legendPos = new Vector3(RearMainCenter.x, (legendTop + legendBottom) * 0.5f, RearMainCenter.z - RearFront);
        TextMeshPro legend = RearText(screens.transform, "rear.legend", legendPos, new Vector2(RearMainSize.x - 0.012f, legendTop - legendBottom), 0.16f, font, TextAlignmentOptions.Center, "");
        LocLabel3D(legend, "rear.legend");
        RearFixSize(legend, Langs("rear.legend", "{0}", "", ""));

        // ② RWR: 고리 두 개 + 가운데 내 기체 + 미사일 · 락온 표시
        var rwr = new GameObject("Rwr");
        rwr.transform.SetParent(screens.transform, false);
        rwr.transform.localPosition = new Vector3(RearLeftCenter.x, RearLeftCenter.y - 0.008f, RearLeftCenter.z - RearFront);
        float outer = 0.038f;
        rc.RwrOuter = outer;
        rc.RwrInner = 0.009f;
        Material ringMat = RearMat("ACO_RearRing", new Color(0.35f, 1f, 0.45f, 0.8f));
        RearRenderer(rwr.transform, "RingOuter", RearRingMesh("ACO_RearRingOuter", outer, 0.0012f), ringMat, Vector3.zero);
        RearRenderer(rwr.transform, "RingInner", RearRingMesh("ACO_RearRingInner", outer * 0.5f, 0.0008f), ringMat, Vector3.zero);
        RearRenderer(rwr.transform, "Self", RearTriangleMesh("ACO_RearSelf", 0.008f), RearMat("ACO_RearSelf", Color.white), new Vector3(0f, 0f, -0.0005f));
        Mesh chevron = RearTriangleMesh("ACO_RearChevron", 0.009f);
        Material missileMat = RearMat("ACO_RearMissile", new Color(1f, 0.2f, 0.15f, 1f));
        var missiles = new Transform[ACO_RWR.MAX_MISSILES];
        for (int i = 0; i < missiles.Length; i++)
        {
            missiles[i] = RearRenderer(rwr.transform, "Missile" + i, chevron, missileMat, new Vector3(0f, 0f, -0.001f)).transform;
            missiles[i].gameObject.SetActive(false);
        }
        Mesh bar = RearQuadMesh("ACO_RearLockBar", 0.012f, 0.0025f);
        Material lockMat = RearMat("ACO_RearLock", new Color(1f, 0.82f, 0.2f, 1f));
        var locks = new Transform[ACO_RWR.MAX_LOCKS];
        for (int i = 0; i < locks.Length; i++)
        {
            locks[i] = RearRenderer(rwr.transform, "Lock" + i, bar, lockMat, new Vector3(0f, 0f, -0.001f)).transform;
            locks[i].gameObject.SetActive(false);
        }
        rc.MissileMarks = missiles;
        rc.LockMarks = locks;
        Vector3 rwrTextPos = new Vector3(RearLeftCenter.x, RearLeftCenter.y + RearMpcdSize.y * 0.5f - 0.009f, RearLeftCenter.z - RearFront);
        rc.RwrText = RearText(screens.transform, "RwrText", rwrTextPos, new Vector2(RearMpcdSize.x - 0.006f, 0.014f), 0.1f, font, TextAlignmentOptions.Center, "RWR");
        // 가장 긴 경우(ACO_RearCockpit.UpdateRwr와 같은 꼴): 미사일 8발 · 99,999m / LOCKED / CLEAR — 세 언어
        var rwrSamples = new List<string>();
        rwrSamples.AddRange(Langs("rear.msl", "RWR  <color=#FF4433>{0}</color>  <size=80%>99,999m</size>", "8", ""));
        rwrSamples.AddRange(Langs("rear.lock", "RWR  <color=#FFD133>{0}</color>", "", ""));
        rwrSamples.AddRange(Langs("rear.clear", "RWR  <color=#59FF73>{0}</color>", "", ""));
        RearFixSize(rc.RwrText, rwrSamples);

        // ③ 미션 상황 · ④ 비행 정보 · ⑤ 조종사
        rc.MissionText = RearText(screens.transform, "MissionText", new Vector3(RearRightCenter.x, RearRightCenter.y, RearRightCenter.z - RearFront),
            RearMpcdSize - new Vector2(0.008f, 0.01f), 0.14f, font, TextAlignmentOptions.MidlineLeft, "");
        // 미션 상황 4줄(UpdateMission과 같은 꼴) — 페이즈 · 표적 · 시간 · 격추 자릿수는 넉넉히
        var missionSamples = new List<string>();
        string[] ph = Langs("rear.phase", "{0}", "26", "26"), tg = Langs("rear.targets", "{0}", "888", "888"), tm = Langs("rear.time", "{0}", "59:59", ""), kl = Langs("rear.kills", "{0}", "8888", "");
        for (int i = 0; i < ph.Length; i++) { missionSamples.Add(ph[i] + "\n" + tg[i] + "\n" + tm[i] + "\n" + kl[i]); }
        missionSamples.AddRange(Langs("rear.freeflight", "{0}", "", ""));
        missionSamples.AddRange(Langs("rear.nomission", "{0}", "", ""));
        RearFixSize(rc.MissionText, missionSamples);
        // ④ 위 작은 화면: 전방 카메라(6-363 — 비행 정보 글자 대신. 비행 정보는 뒷자리 시선 HUD가 보여 준다). 카메라는 뒷자리에 앉은 화면에서만 켠다(ACO_RearCockpit)
        rc.ForwardCamera = BuildRearForwardCamera(root.transform, screens.transform);
        rc.PilotText = RearText(screens.transform, "PilotText", new Vector3(RearLowCenter.x, RearLowCenter.y, RearLowCenter.z - RearFront),
            RearLowSize - new Vector2(0.008f, 0.008f), 0.12f, font, TextAlignmentOptions.MidlineLeft, "");
        // 조종사 칸 5줄(UpdatePilot · GameFlow.LoadoutLines와 같은 꼴): 보통 길이 TAC 네임 · VRChat 이름 · 무장 · 지원 — 더 긴 이름은 끝이 잘린다
        var pilotSamples = new List<string>();
        string[] slot = Langs("flow.slot.num", "{0}", "4", ""), sp = Langs("flow.slot.special", "{0}", "MSMC", ""), sup = Langs("flow.slot.support", "{0}", "GUARDIAN DRONE x3", "");
        for (int i = 0; i < slot.Length; i++)
        {
            pilotSamples.Add(slot[i] + "  <color=#9FD8FF>F/A-18F</color>\n<color=#9FD8FF>CALLSIGN0000</color>\nPlayerName0000\n<size=95%>" + sp[i] + "\n" + sup[i] + "</size>");
        }
        RearFixSize(rc.PilotText, pilotSamples);

        screens.SetActive(false);
        ACO_SyncModeFixer.FixHierarchy(root, true);
        return root;
    }

    /// 전방 카메라(6-363): 캔버스 바로 앞 기수 위(조종석 안이면 조종사 아바타가 가린다), 시야 40°, 384 × 352 렌더 텍스처(화면 비율), UI 등 표시 레이어는 찍지 않는다.
    /// 화면 = 위 작은 화면 자리의 사각형(텍스처 무조명). 카메라는 꺼 둔다 — 뒷자리에 앉은 화면에서만 켠다.
    public static readonly Vector3 RearCamPos = new Vector3(0f, 3.35f, 6.1f);
    public const int RearCamWidth = 384;
    public const int RearCamHeight = 352;
    /// 깊이 24비트 · 가까운 1 m · 먼 60 km(6-363 — 16비트 · 0.4 m에선 먼 지형 · 바다가 서로 뚫고 깜빡였다)
    public const int RearCamDepthBits = 24;
    public const float RearCamNear = 1f;
    public const float RearCamFar = 60000f;
    /// 뒷자리 눈앞 표시 레이어: UI(5) · PlayerLocal(10) · UiMenu(12) · MirrorReflection(18) · InternalUI(19). 머리에 붙는 연출(FX 레이어 — 안개 돔 · 구름 · 비)은 찍는다:
    /// 이 카메라는 뒷자리에 앉은 내 화면에서만 켜지고 머리 몇 m 앞이라 안개 속에 함께 있다(관전 카메라처럼 멀리 있지 않다)
    public const int RearCamCullingMask = ~((1 << 5) | (1 << 10) | (1 << 12) | (1 << 18) | (1 << 19));

    private static Camera BuildRearForwardCamera(Transform root, Transform screens)
    {
        string rtPath = $"{GeneratedDir}/ACO_RearForwardCam.renderTexture";
        RenderTexture rt = UnityEditor.AssetDatabase.LoadAssetAtPath<RenderTexture>(rtPath);
        if (rt != null && rt.width == RearCamWidth && rt.height == RearCamHeight && rt.depth < RearCamDepthBits)
        {
            rt.Release();
            rt.depth = RearCamDepthBits;   // 같은 에셋을 고친다(화면 머티리얼 연결 유지). DX11은 24를 32(D32 + 스텐실)로 만든다
            UnityEditor.EditorUtility.SetDirty(rt);
        }
        if (rt == null || rt.width != RearCamWidth || rt.height != RearCamHeight)
        {
            if (rt != null) { UnityEditor.AssetDatabase.DeleteAsset(rtPath); }
            rt = new RenderTexture(RearCamWidth, RearCamHeight, RearCamDepthBits, RenderTextureFormat.ARGB32) { name = "ACO_RearForwardCam", antiAliasing = 1, useMipMap = false };
            UnityEditor.AssetDatabase.CreateAsset(rt, rtPath);
        }
        var camGo = new GameObject("ForwardCamera");
        camGo.transform.SetParent(root, false);
        camGo.transform.localPosition = RearCamPos;
        camGo.transform.localRotation = Quaternion.identity;
        Camera cam = camGo.AddComponent<Camera>();
        cam.targetTexture = rt;
        cam.fieldOfView = 40f;
        cam.nearClipPlane = RearCamNear;
        cam.farClipPlane = RearCamFar;
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.allowHDR = false;
        cam.allowMSAA = false;
        cam.depth = -2f;
        cam.cullingMask = RearCamCullingMask;   // 깊이 텍스처는 ACO_RearCockpit.Start가 켠다(체적 구름 · 바다 경계)
        cam.enabled = false;

        Mesh quad = RearUvQuadMesh("ACO_RearCamScreen", RearTopSize.x - 0.008f, RearTopSize.y - 0.008f);
        string matPath = $"{GeneratedDir}/ACO_RearForwardCam.mat";
        Material mat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null) { mat = SaveAsset(new Material(Shader.Find("Unlit/Texture")) { name = "ACO_RearForwardCam" }, matPath); }
        mat.mainTexture = rt;
        UnityEditor.EditorUtility.SetDirty(mat);
        RearRenderer(screens, "ForwardScreen", quad, mat, new Vector3(RearTopCenter.x, RearTopCenter.y, RearTopCenter.z - RearFront));
        return cam;
    }

    /// 텍스처 좌표가 있는 사각형(앞면 −Z — 뒷좌석에서 +Z를 볼 때 왼쪽 아래 = (0,0)).
    private static Mesh RearUvQuadMesh(string name, float w, float h)
    {
        var m = new Mesh { name = name };
        m.SetVertices(new List<Vector3> { new Vector3(-w * 0.5f, -h * 0.5f, 0f), new Vector3(-w * 0.5f, h * 0.5f, 0f), new Vector3(w * 0.5f, h * 0.5f, 0f), new Vector3(w * 0.5f, -h * 0.5f, 0f) });
        m.SetUVs(0, new List<Vector2> { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) });
        m.SetTriangles(new List<int> { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 }, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return SaveMesh(m, name);
    }

    private static TextMeshPro RearText(Transform parent, string name, Vector3 pos, Vector2 size, float maxSize, TMP_FontAsset font, TextAlignmentOptions align, string text)
    {
        TextMeshPro t = MakeText(parent, name, pos, maxSize, RearGreen, align, size, new Vector2(0.5f, 0.5f), font, font.material, text);
        // 고정 크기(2026-12-03 사용자 — 자동 크기 맞춤이면 0.15초마다 바뀌는 숫자 폭을 따라 글자가 커졌다 작아졌다 했다). 크기는 RearFixSize가 가장 긴 경우에 맞춘다
        t.enableAutoSizing = false;
        t.fontSizeMax = maxSize;
        t.fontSizeMin = maxSize * 0.35f;
        t.overflowMode = TextOverflowModes.Truncate;
        return t;
    }

    /// 표본 글자(가장 긴 경우 — 세 언어)가 모두 칸에 들어가는 가장 큰 고정 크기(최대 fontSizeMax, 최소 fontSizeMin). 더 긴 실제 글자는 끝이 잘린다.
    private static void RearFixSize(TextMeshPro t, IList<string> samples)
    {
        float max = t.fontSizeMax;
        t.enableAutoSizing = false;
        t.fontSize = max;
        Vector2 box = t.rectTransform.rect.size;
        float k = 1f;
        foreach (string s in samples)
        {
            if (string.IsNullOrEmpty(s)) { continue; }
            Vector2 pv = t.GetPreferredValues(s);
            if (pv.x > 0.0001f) { k = Mathf.Min(k, box.x / pv.x); }
            if (pv.y > 0.0001f) { k = Mathf.Min(k, box.y / pv.y); }
        }
        t.fontSize = Mathf.Max(max * k * 0.97f, t.fontSizeMin);
    }

    /// 번역 표 키의 한 · 영 · 일 문장을 wrap의 {0}에 넣는다(문장 안 {0} · {1}은 a · b). 표에 없으면 영어 키 이름 대신 빈 목록.
    private static string[] Langs(string key, string wrap, string a, string b)
    {
        ACO_LocalizationSetup.Table table = ACO_LocalizationSetup.Load();
        if (!table.Index.TryGetValue(key, out int i)) { Debug.LogWarning($"[ACO] 뒷좌석 화면 글자 크기: 번역 표에 {key}가 없습니다."); return new string[0]; }
        string[] src = { table.Ko[i], table.En[i], table.Ja[i], table.Zht[i], table.Zhs[i] };
        var list = new List<string>();
        foreach (string s in src)
        {
            if (string.IsNullOrEmpty(s)) { continue; }
            list.Add(wrap.Replace("{0}", s.Replace("{0}", a).Replace("{1}", b)));
        }
        return list.ToArray();
    }

    private static MeshRenderer RearRenderer(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return r;
    }

    private static Material RearMat(string name, Color c)
    {
        string path = $"{GeneratedDir}/{name}.mat";
        Material m = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = SaveAsset(new Material(Shader.Find("Unlit/Color")) { name = name }, path); }
        m.color = c;
        UnityEditor.EditorUtility.SetDirty(m);
        return m;
    }

    /// 앞면 −Z(뒷좌석 쪽) 고리.
    private static Mesh RearRingMesh(string name, float radius, float width)
    {
        const int seg = 64;
        var v = new List<Vector3>();
        var tri = new List<int>();
        for (int i = 0; i <= seg; i++)
        {
            float a = i * Mathf.PI * 2f / seg;
            Vector3 d = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f);
            v.Add(d * (radius - width * 0.5f));
            v.Add(d * (radius + width * 0.5f));
        }
        for (int i = 0; i < seg; i++)
        {
            int k = i * 2;
            tri.AddRange(new[] { k, k + 1, k + 2, k + 1, k + 3, k + 2 });
        }
        return RearSaveMesh(name, v, tri);
    }

    /// 꼭짓점 +Y 삼각형(앞면 −Z).
    private static Mesh RearTriangleMesh(string name, float size)
    {
        var v = new List<Vector3> { new Vector3(0f, size * 0.6f, 0f), new Vector3(size * 0.45f, -size * 0.4f, 0f), new Vector3(-size * 0.45f, -size * 0.4f, 0f) };
        return RearSaveMesh(name, v, new List<int> { 0, 1, 2 });
    }

    private static Mesh RearQuadMesh(string name, float w, float h)
    {
        var v = new List<Vector3> { new Vector3(-w * 0.5f, -h * 0.5f, 0f), new Vector3(-w * 0.5f, h * 0.5f, 0f), new Vector3(w * 0.5f, h * 0.5f, 0f), new Vector3(w * 0.5f, -h * 0.5f, 0f) };
        return RearSaveMesh(name, v, new List<int> { 0, 1, 2, 0, 2, 3 });
    }

    private static Mesh RearSaveMesh(string name, List<Vector3> v, List<int> tri)
    {
        var m = new Mesh { name = name };
        m.SetVertices(v);
        m.SetTriangles(tri, 0);
        // 양면(앞뒤 어느 쪽에서도 보이게 — 감기 방향을 신경 쓰지 않는다)
        var both = new List<int>(tri);
        for (int i = 0; i < tri.Count; i += 3) { both.Add(tri[i]); both.Add(tri[i + 2]); both.Add(tri[i + 1]); }
        m.SetTriangles(both, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return SaveMesh(m, name);
    }
}
