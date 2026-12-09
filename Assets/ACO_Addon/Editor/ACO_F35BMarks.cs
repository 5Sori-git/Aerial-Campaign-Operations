using System.Collections.Generic;
using System.Linq;
using TMPro;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ACO;

/// F-35B 표시(6-376 4b — 2026-11-28 승인): 헐넘버(기수 · 날개 · 꼬리 끝) · 콜사인 · 킬마크 · 라운델(동체 · 날개 위아래 · 꼬리)을 F-35B 표면에 맞춘 판 세트로 따로 둔다.
///  - E/F 판은 E 곡면에 맞춰 휘었거나(헐넘버 · 플랩) E 날개 · 플랩 뼈대에 붙어 있어 옮겨 쓸 수 없다 → E 판을 복제해 이름 끝에 .F35B를 붙이고 F-35B 자리로 옮긴다.
///  - 글자 판: ACO_Marks 아래 묶음 'Marks.F35B'(ACO_VehicleMarks.TypeRoots[2]) — 지금 형식 묶음만 켜진다. 날개 헐넘버는 F-35B 모델 아래(형식이 아니면 꺼진다 + FlapTypeMasks).
///  - 라운델: ACO_Decals 아래 Roundel_*.F35B — ACO_VehicleDecal.RoundelTypeMasks(E/F 판 = E · F 비트, F-35B 판 = F-35B 비트).
///  - 곡면: 미리보기 씬에서 F-35B만 켠 바퀴 올림 자세의 스킨 메시로 라운델 격자를 붙이고, 글자는 ACO_MarkSurfaceFit.FitPlate로 휜다.
///  - 파일: 라운델 메시 · 글자 맞춤 머티리얼은 HHI 파생이라 Assets/HHI/Generated/Marks(git에서 빠짐).
///  - F-35B 설치(모델을 새로 만든다)가 끝나면 다시 돌린다. 자리는 아래 표(Main.E 로컬 — X 날개폭 · Y 길이(기수 −) · Z 위)에서만 정한다.
public static class ACO_F35BMarks
{
    public const string Suffix = ".F35B";
    public const int EfMask = 3;    // E(0) · F(1)
    public const int F35Mask = 4;   // F-35B(2)
    private const string Dir = "Assets/HHI/Generated/Marks";
    private const string RootName = "Marks" + Suffix;

    private struct Spot
    {
        public string Name; public Vector3 P; public Vector3 N; public Vector3 Up; public float Size; public int Bit;
        public Spot(string n, Vector3 p, Vector3 nrm, Vector3 up, float size, int bit) { Name = n; P = p; N = nrm.normalized; Up = up; Size = size; Bit = bit; }
    }

    // 날개 앞전 뒤젖힘(뿌리 (2.2, 1.74) → 끝 (5.30, 2.75)) — 라운델 위쪽 = 앞전 쪽
    private static Vector3 WingUp(float s) { return new Vector3(s * 1.01f, -3.1f, 0f).normalized; }
    // 수직꼬리 바깥 법선(기울기 0.38)
    private static Vector3 FinN(float s) { return new Vector3(s * 0.935f, 0f, -0.355f); }

    private static Spot[] RoundelSpots()
    {
        return new[]
        {
            // 동체 = 날개 앞 아래 둥근 패널 자리 · 꼬리 = 같은 높이 앞전 쪽(2026-11-28 사용자 지정)
            new Spot("FuseL", new Vector3(-1.8f, -0.4f, -0.8f), new Vector3(-1f, 0f, -0.3f), Vector3.forward, 0.45f, ACO_VehicleMarks.M_RND_FUSE),
            new Spot("FuseR", new Vector3(1.8f, -0.4f, -0.8f), new Vector3(1f, 0f, -0.3f), Vector3.forward, 0.45f, ACO_VehicleMarks.M_RND_FUSE),
            new Spot("WingTopL", new Vector3(-3.9f, 3.4f, 0.6f), Vector3.forward, WingUp(-1f), 0.9f, ACO_VehicleMarks.M_RND_WTOP_L),
            new Spot("WingBotR", new Vector3(3.9f, 3.4f, -0.9f), Vector3.back, WingUp(1f), 0.9f, ACO_VehicleMarks.M_RND_WBOT_R),
            new Spot("WingTopR", new Vector3(3.9f, 3.4f, 0.6f), Vector3.forward, WingUp(1f), 0.9f, ACO_VehicleMarks.M_RND_WTOP_R),
            new Spot("WingBotL", new Vector3(-3.9f, 3.4f, -0.9f), Vector3.back, WingUp(-1f), 0.9f, ACO_VehicleMarks.M_RND_WBOT_L),
            // 2026-12-06: 꼬리 헐넘버를 러더 앞 고정부로 당기며(아래 TextSpot "Fin") 라운델과 맞붙어 아래 · 앞으로(z 1.36 → 1.15, y 6.42 → 6.35 — 러더 경첩선 앞)
            new Spot("FinL", new Vector3(-1.90f, 6.35f, 1.15f), FinN(-1f), Vector3.forward, 0.42f, ACO_VehicleMarks.M_RND_FIN),
            new Spot("FinR", new Vector3(1.90f, 6.35f, 1.15f), FinN(1f), Vector3.forward, 0.42f, ACO_VehicleMarks.M_RND_FIN),
        };
    }

    // 헐넘버 · 킬마크 크기(E 판 대비 — 2026-11-28 사용자 "사진처럼 35의 헐넘버랑 킬마크는 조금 작게")
    private const float HullScale = 0.55f, KillScale = 0.65f;
    // 6-406: 날개 헐넘버는 플래퍼론(움직이는 면) 안에 다 들어가게 E 판의 80%
    private const float FlapScale = 0.8f;

    // 콜사인 · 킬마크 글자 위쪽: 캐노피 아래 사선 · 기수 옆 각진 선을 따라 기수 쪽으로 9° 내려가게(2026-11-28 사용자) — 양쪽 같은 벡터(읽는 방향이 달라 기울기는 둘 다 기수 쪽 아래)
    private static readonly Vector3 SillUp = new Vector3(0f, -0.156f, 0.988f);

    // 글자 판 자리(쪽 s = −1 왼쪽 · +1 오른쪽). Up이 비면 글자 위쪽은 E 판 그대로
    private static Spot TextSpot(string kind, float s)
    {
        switch (kind)
        {
            case "Hull": return new Spot(kind, new Vector3(s * 0.9f, -4.80f, -0.20f), new Vector3(s, 0f, 0f), Vector3.zero, 0f, 0);      // 앞 유리 바로 아래 기수 옆(2026-11-28 사용자 사진 — 작게, 캐노피 앞 아래)
            case "Name": return new Spot(kind, new Vector3(s * 0.9f, -3.5f, 0.06f), new Vector3(s, 0f, 0.2f), SillUp, 0f, 0);    // 캐노피 아래 선(2026-11-28 사용자 지정 — 킬마크 칸 뒤 위)
            case "Kills": return new Spot(kind, new Vector3(s * 0.9f, -4.10f, -0.22f), new Vector3(s, 0f, 0.05f), SillUp, 0f, 0); // 캐노피 앞 아래 패널(헐넘버 뒤 — 사용자 지정, 뒤 끝에서 기수 쪽으로 늘어난다)
            // Fin — 꼬리 끝 바깥면 고정부. 2026-12-06 사용자 "러더 움직이면 숫자가 뜨던데, 고정된 꼬리날개쪽으로 당겨줘": y 6.95 · z 1.70이면 글자 뒤쪽이
            // 러더(경첩선 y ≈ 6.44 + (z − 0.6) × 0.5) 위에 걸쳤다 → 앞으로 40cm · 아래로 8cm(앞전 y ≈ 4.97 + (z − 0.6)과 경첩선 사이 가운데)
            case "Fin": return new Spot(kind, new Vector3(s * 2.06f, 6.55f, 1.62f), FinN(s), Vector3.zero, 0f, 0);
            // Flap — 날개 윗면 뒤 안쪽, 글자 줄이 뒷전 기울기를 따른다(2026-11-28 사용자). 6-406: 4.4 → 4.5(뒤로 10cm) + FlapScale — 글자(높이 63cm)가
            // 그 자리 플래퍼론 폭(약 53cm)보다 커서 앞쪽이 경첩 앞 고정 날개에 걸쳐 있었다 → 플랩 뼈를 따라가면 그 부분이 날개에서 뜬다. 플래퍼론 가운데에 맞춘다
            default: return new Spot(kind, new Vector3(s * 3.0f, 4.5f, 0.6f), Vector3.forward, new Vector3(-s * 0.53f, -3.1f, 0f), 0f, 0);
        }
    }

    [MenuItem("ACO/Airframe Variant/Install F-35B Marks")]
    public static void Install()
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        if (asset == null || ACO_F35BPaint.Profile(asset.transform) == null) { Debug.LogWarning("[ACO] F-35B 표시: F-35B 프로필이 없습니다 — 먼저 F-35B 설치."); return; }
        ACO_PaintInstaller.EnsureFolderPublic(Dir);
        var log = new List<string>();
        // 1) 미리보기 씬에서 F-35B 표면(기체 기준점 좌표)과 자리 계산
        List<Vector3> tris;
        Matrix4x4 eToV;   // Main.E 로컬 → 기체 기준점
        if (!Survey(asset, out tris, out eToV)) { return; }
        Material baseMat = AssetDatabase.LoadAssetAtPath<Material>(ACO_MarkSurfaceFit.BaseMaterialPath);
        GameObject root = PrefabUtility.LoadPrefabContents(ACO_AirframeInstaller.EPath);
        try
        {
            var entity = root.GetComponentInChildren<SaccFlightAndVehicles.SaccEntity>(true);
            Transform veh = entity.transform;
            ACO_VehicleMarks marks = root.GetComponentInChildren<ACO_VehicleMarks>(true);
            ACO_VehicleDecal decal = root.GetComponentInChildren<ACO_VehicleDecal>(true);
            ACO_AirframeVariant v = root.GetComponentInChildren<ACO_AirframeVariant>(true);
            Transform prof = ACO_F35BPaint.Profile(root.transform);
            Transform model = prof.Find("Model");
            if (marks == null || decal == null || marks.Root == null || model == null) { Debug.LogError("[ACO] F-35B 표시: 기체 표시(ACO_Marks) · 데칼(ACO_Decals) · F-35B 모델을 찾지 못했습니다."); return; }
            // 지난 설치의 F-35B 판 지우기
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true).Where(t => t != null && t.name.EndsWith(Suffix)).ToList())
            {
                if (t != null) { Object.DestroyImmediate(t.gameObject); }
            }
            var f35Root = new GameObject(RootName).transform;
            f35Root.SetParent(marks.Root.transform.parent, false);
            f35Root.localPosition = marks.Root.transform.localPosition; f35Root.localRotation = marks.Root.transform.localRotation; f35Root.localScale = marks.Root.transform.localScale;
            bool modelWas = model.gameObject.activeSelf;
            model.gameObject.SetActive(true);   // 글자 크기를 재려면 켜져 있어야 한다 — 끝나면 되돌린다

            // 2) 글자 판(E 판 복제 → F-35B 자리)
            TextMeshPro[] hull = CloneTexts(marks.HullTexts, "Hull", f35Root, veh, tris, eToV, baseMat, log);
            TextMeshPro[] names = CloneTexts(marks.NameTexts, "Name", f35Root, veh, tris, eToV, baseMat, log);
            TextMeshPro[] fins = CloneTexts(marks.FinTexts, "Fin", f35Root, veh, tris, eToV, baseMat, log);
            TextMeshPro[] flaps = CloneTexts(marks.FlapTexts, "Flap", model, veh, tris, eToV, baseMat, log);
            flaps = MountFlaps(flaps, model, veh, eToV, log);   // 6-406: 플랩 뼈를 따라가게(플랩을 펴면 떠 보였다)
            var kills = new List<MeshFilter>();
            foreach (MeshFilter k in Own(marks.KillFilters))
            {
                float s = Side(k.transform, veh, eToV);
                Spot sp = TextSpot("Kills", s);
                Vector3 hit, n;
                if (!Hit(tris, sp, eToV, out hit, out n)) { log.Add("킬마크 자리에서 표면을 못 찾음: " + k.name); continue; }
                MeshFilter c = Object.Instantiate(k, f35Root);
                c.name = k.name + Suffix;
                Vector3 upV = veh.InverseTransformDirection(k.transform.up);
                c.transform.SetPositionAndRotation(veh.TransformPoint(hit + n * 0.004f), veh.rotation * Quaternion.LookRotation(-n, Vector3.ProjectOnPlane(upV, n)));
                c.transform.localScale = k.transform.localScale * KillScale;
                c.gameObject.SetActive(k.gameObject.activeSelf);
                kills.Add(c);
            }
            marks.HullTexts = Own(marks.HullTexts).Concat(hull).ToArray();
            marks.NameTexts = Own(marks.NameTexts).Concat(names).ToArray();
            marks.FinTexts = Own(marks.FinTexts).Concat(fins).ToArray();
            marks.KillFilters = Own(marks.KillFilters).Concat(kills).ToArray();
            TextMeshPro[] eFlaps = Own(marks.FlapTexts).ToArray();
            marks.FlapTexts = eFlaps.Concat(flaps).ToArray();
            marks.FlapTypeMasks = eFlaps.Select(_ => EfMask).Concat(flaps.Select(_ => F35Mask)).ToArray();
            int n0 = Mathf.Max(v.ProfileCount(), 3);
            marks.TypeRoots = new GameObject[n0];
            for (int i = 0; i < n0; i++) { marks.TypeRoots[i] = i == 2 ? f35Root.gameObject : marks.Root; }

            // 3) 라운델(F-35B 표면에 맞춘 격자 판)
            Material rmat = ACO_RoundelBuilder.RoundelMaterial();
            var rR = new List<Renderer>(); var rB = new List<int>();
            foreach (Spot sp in RoundelSpots())
            {
                Vector3 c = eToV.MultiplyPoint3x4(sp.P), nrm = eToV.MultiplyVector(sp.N).normalized, up = eToV.MultiplyVector(sp.Up).normalized;
                Pose pose;
                Mesh mesh = ACO_RoundelBuilder.BuildPlate(tris, "ACO_Roundel_F35B_" + sp.Name, c, nrm, up, sp.Size, Dir, out pose);
                if (mesh == null) { log.Add("라운델 자리에서 표면을 못 찾음: " + sp.Name); continue; }
                var go = new GameObject("Roundel_" + sp.Name + Suffix);
                go.transform.SetParent(decal.transform, false);
                go.transform.SetPositionAndRotation(veh.TransformPoint(pose.position), veh.rotation * pose.rotation);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = rmat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                mr.enabled = false;
                rR.Add(mr); rB.Add(sp.Bit);
            }
            var eR = new List<Renderer>(); var eB = new List<int>();
            for (int i = 0; decal.Roundels != null && i < decal.Roundels.Length; i++)
            {
                if (decal.Roundels[i] == null || decal.Roundels[i].name.EndsWith(Suffix) || decal.Roundels[i].name.EndsWith(ACO_F14Marks.Suffix)) { continue; }   // F-14 판은 F-14 표시 설치가 다시 넣는다(6-413)
                eR.Add(decal.Roundels[i]);
                eB.Add(decal.RoundelBits != null && i < decal.RoundelBits.Length ? decal.RoundelBits[i] : 0);
            }
            decal.Roundels = eR.Concat(rR).ToArray();
            decal.RoundelBits = eB.Concat(rB).ToArray();
            decal.RoundelTypeMasks = eR.Select(_ => EfMask).Concat(rR.Select(_ => F35Mask)).ToArray();

            f35Root.gameObject.SetActive(false);
            model.gameObject.SetActive(modelWas);
            ACO_AirframeProfile p = prof.GetComponent<ACO_AirframeProfile>();
            p.MarksSupported = true;
            UdonSharpEditorUtility.CopyProxyToUdon(marks);
            UdonSharpEditorUtility.CopyProxyToUdon(decal);
            UdonSharpEditorUtility.CopyProxyToUdon(p);
            PrefabUtility.SaveAsPrefabAsset(root, ACO_AirframeInstaller.EPath);
            Debug.Log($"[ACO] F-35B 표시를 넣었습니다: 헐넘버 {hull.Length} · 콜사인 {names.Length} · 꼬리 {fins.Length} · 날개 {flaps.Length} · 킬마크 {kills.Count} · 라운델 {rR.Count}. Bake 하세요." + (log.Count > 0 ? "\n- " + string.Join("\n- ", log) : ""));
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        AssetDatabase.SaveAssets();
        // F-14 판(.F14)은 위에서 E/F 목록 · 형식 묶음에서 빠졌다 — F-14 표시를 다시 넣는다(6-413)
        if (ACO_F14Marks.Available()) { ACO_F14Marks.Install(); }
    }

    /// 검토 렌더(type 0 E · 2 F-35B): 판을 모두 켜고 예시 글자 · 시험 라운델로 왼쪽 · 오른쪽 · 위 · 아래 · 꼬리 확대를 한 장(PNG)으로.
    public static string RenderReview(int type, string outPath)
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        var scene = EditorSceneManager.NewPreviewScene();
        const int tw = 900, th = 450;
        var rt = new RenderTexture(tw, th, 24) { antiAliasing = 4 };
        var sheet = new Texture2D(tw * 2, th * 4, TextureFormat.RGB24, false);
        var tex = new Texture2D(128, 128, TextureFormat.RGBA32, false);
        Material rm = null;
        try
        {
            for (int y = 0; y < 128; y++) for (int x = 0; x < 128; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(63.5f, 63.5f)) / 63.5f;
                Color c = d > 1f ? Color.clear : d > 0.66f ? new Color(0.1f, 0.2f, 0.6f) : d > 0.33f ? Color.white : new Color(0.8f, 0.1f, 0.1f);
                tex.SetPixel(x, y, c);
            }
            tex.Apply();
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
            var v = go.GetComponentInChildren<ACO_AirframeVariant>(true);
            ACO_PaintInstaller.ShowAirframe(v, type);
            for (int i = 0; i < v.ProfileCount(); i++)
            {
                ACO_AirframeProfile pr = v.ProfileAt(i);
                if (i == type || pr == null || pr.Renderers == null) { continue; }
                foreach (Renderer rr in pr.Renderers) { if (rr != null) { rr.enabled = false; } }
            }
            if (type == 2) { ACO_F35BPaint.PoseGearUp(ACO_F35BPaint.Profile(go.transform)); }
            ACO_VehicleMarks marks = go.GetComponentInChildren<ACO_VehicleMarks>(true);
            ACO_VehicleDecal decal = go.GetComponentInChildren<ACO_VehicleDecal>(true);
            int bit = 1 << type;
            // 글자 묶음 · 판
            if (marks.TypeRoots != null) { foreach (GameObject g in marks.TypeRoots) { if (g) { g.SetActive(false); } } }
            GameObject cur = marks.TypeRoots != null && type < marks.TypeRoots.Length && marks.TypeRoots[type] ? marks.TypeRoots[type] : marks.Root;
            cur.SetActive(true);
            System.Action<TextMeshPro[], string> show = (arr, txt) =>
            {
                if (arr == null) { return; }
                foreach (TextMeshPro t in arr) { if (t == null) { continue; } bool mine = t.transform.IsChildOf(cur.transform) || t.name.EndsWith(Suffix) == (type == 2); t.gameObject.SetActive(mine); t.text = txt; t.ForceMeshUpdate(); }
            };
            show(marks.HullTexts, "07");
            show(marks.NameTexts, "ACO");
            show(marks.FinTexts, "07");
            show(marks.FlapTexts, "07");
            if (marks.KillFilters != null) { foreach (MeshFilter k in marks.KillFilters) { if (k) { k.gameObject.SetActive(true); } } }
            for (int i = 0; decal.Roundels != null && i < decal.Roundels.Length; i++)
            {
                Renderer r = decal.Roundels[i];
                if (r == null) { continue; }
                int m = decal.RoundelTypeMasks != null && i < decal.RoundelTypeMasks.Length ? decal.RoundelTypeMasks[i] : 0;
                if (rm == null) { rm = new Material(r.sharedMaterial); rm.SetTexture("_MainTex", tex); }
                r.sharedMaterial = rm;
                r.enabled = m == 0 || (m & bit) != 0;
            }
            var lg = new GameObject("l"); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lg, scene);
            var l = lg.AddComponent<Light>(); l.type = LightType.Directional; l.intensity = 1.0f;
            var lg2 = new GameObject("l2"); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lg2, scene);
            var l2 = lg2.AddComponent<Light>(); l2.type = LightType.Directional; l2.intensity = 0.7f;
            var cg = new GameObject("c"); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cg, scene);
            var cam = cg.AddComponent<Camera>(); cam.scene = scene; cam.orthographic = true; cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.6f, 0.65f); cam.targetTexture = rt; cam.nearClipPlane = 0.1f; cam.farClipPlane = 100f;
            Transform eMain = go.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(s => s.name == "Main.E").transform;
            Vector3 up = eMain.TransformDirection(Vector3.forward), fwd = eMain.TransformDirection(Vector3.down), right = eMain.TransformDirection(Vector3.right);
            Vector3 c0 = eMain.TransformPoint(new Vector3(0f, 0.3f, 0f));
            // (보는 방향(기체 밖 → 안), 화면 위, 크기, 중심)
            var views = new[]
            {
                new { d = -right, u = up, s = 3.6f, c = c0 },                       // 왼쪽 옆
                new { d = right, u = up, s = 3.6f, c = c0 },                        // 오른쪽 옆
                new { d = -up, u = fwd, s = 7.5f, c = c0 },                         // 위
                new { d = -up, u = fwd, s = 1.6f, c = eMain.TransformPoint(new Vector3(3.6f, 3.9f, 0f)) },  // 오른쪽 날개 위 확대
                new { d = (-right * 0.8f - up * 0.3f + fwd * 0.2f).normalized, u = up, s = 1.6f, c = eMain.TransformPoint(new Vector3(-1.8f, 6.5f, 1.2f)) },   // 꼬리(한쪽)
                new { d = (-right * 0.9f - up * 0.25f - fwd * 0.3f).normalized, u = up, s = 1.5f, c = eMain.TransformPoint(new Vector3(0.8f, -4.2f, 0.0f)) },  // 오른쪽 기수 · 조종석
                new { d = (right * 0.9f - up * 0.25f - fwd * 0.3f).normalized, u = up, s = 1.5f, c = eMain.TransformPoint(new Vector3(-0.8f, -4.2f, 0.0f)) },  // 왼쪽 기수 · 조종석
                new { d = (right * 0.8f - up * 0.3f + fwd * 0.2f).normalized, u = up, s = 1.6f, c = eMain.TransformPoint(new Vector3(1.8f, 6.5f, 1.2f)) },    // 오른쪽 꼬리
            };
            for (int k = 0; k < views.Length; k++)
            {
                cam.transform.position = views[k].c - views[k].d * 40f;
                cam.transform.rotation = Quaternion.LookRotation(views[k].d, views[k].u);
                cam.orthographicSize = views[k].s;
                lg.transform.rotation = Quaternion.LookRotation((views[k].d + (-up) * 0.6f).normalized);
                lg2.transform.rotation = Quaternion.LookRotation((views[k].d - (-up) * 0.3f).normalized);
                cam.Render();
                RenderTexture.active = rt;
                var tile = new Texture2D(tw, th, TextureFormat.RGB24, false);
                tile.ReadPixels(new Rect(0, 0, tw, th), 0, 0);
                tile.Apply();
                RenderTexture.active = null;
                sheet.SetPixels((k % 2) * tw, (3 - k / 2) * th, tw, th, tile.GetPixels());
                Object.DestroyImmediate(tile);
            }
            cam.targetTexture = null;
            sheet.Apply();
            System.IO.File.WriteAllBytes(outPath, sheet.EncodeToPNG());
            return outPath;
        }
        finally
        {
            Object.DestroyImmediate(sheet);
            Object.DestroyImmediate(tex);
            if (rm != null) { Object.DestroyImmediate(rm); }
            rt.Release();
            Object.DestroyImmediate(rt);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    // 6-406 날개 헐넘버 받침: F-35B 플래퍼론은 동익 메시가 두 벌이다 — 일반(ウェポンベイ　動翼 — 뼈 フラップ軸 → エルロン軸: 플랩 · 롤)과
    // STOVL(ウェポンベイ　動翼.STOVL — 뼈 フラッペロン　L/R.STOVL: 호버 처짐). 문 묶음 층(ACO bay swap)이 둘 중 하나만 켠다.
    // 판을 두 뼈에 하나씩 달고, 같은 층 클립(ACO_bay set normal/stovl)에 받침 켜고 끄기 키를 더해 보이는 메시의 뼈를 따라가게 한다.
    private const string FlapMountName = "ACO_FlapHullMount";
    private static string AileronBone(string side) { return "フラッペロン　エルロン軸." + side; }
    private static string StovlFlapBone(string side) { return "フラッペロン　" + side + ".STOVL"; }

    private static TextMeshPro[] MountFlaps(TextMeshPro[] flaps, Transform model, Transform veh, Matrix4x4 eToV, List<string> log)
    {
        Animator an = model.GetComponent<Animator>();
        AnimationClip normalClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(ACO_F35BInstaller.BayClipPath(false));
        AnimationClip stovlClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(ACO_F35BInstaller.BayClipPath(true));
        if (an == null || normalClip == null || stovlClip == null) { log.Add("날개 헐넘버: 모델 애니메이터 · 문 묶음 클립을 못 찾아 모델에 그대로 둠(플랩을 펴면 떠 보인다)"); return flaps; }
        // 지난 설치의 받침 키 지우기
        foreach (AnimationClip clip in new[] { normalClip, stovlClip })
        {
            foreach (EditorCurveBinding bd in AnimationUtility.GetCurveBindings(clip))
            {
                if (bd.path.Contains(FlapMountName)) { AnimationUtility.SetEditorCurve(clip, bd, null); }
            }
        }
        Transform[] all = model.GetComponentsInChildren<Transform>(true);
        var list = new List<TextMeshPro>();
        foreach (TextMeshPro t in flaps)
        {
            string side = Side(t.transform, veh, eToV) < 0f ? "L" : "R";
            Transform bone = all.FirstOrDefault(x => x.name == AileronBone(side));
            Transform sbone = all.FirstOrDefault(x => x.name == StovlFlapBone(side));
            if (bone == null || sbone == null) { log.Add("날개 헐넘버: 플래퍼론 뼈를 못 찾아 모델에 그대로 둠 — " + side); list.Add(t); continue; }
            Transform mount = NewMount(bone, FlapMountName + "." + side + Suffix, true);
            Transform smount = NewMount(sbone, FlapMountName + "." + side + ".STOVL" + Suffix, false);
            t.transform.SetParent(mount, true);
            TextMeshPro c = Object.Instantiate(t, smount, true);   // 같은 자리 · 같은 곡면 머티리얼
            c.name = t.name.Replace(Suffix, ".STOVL" + Suffix);
            list.Add(t);
            list.Add(c);
            SetMountKey(normalClip, an.transform, mount, 1f);
            SetMountKey(normalClip, an.transform, smount, 0f);
            SetMountKey(stovlClip, an.transform, mount, 0f);
            SetMountKey(stovlClip, an.transform, smount, 1f);
        }
        EditorUtility.SetDirty(normalClip);
        EditorUtility.SetDirty(stovlClip);
        return list.ToArray();
    }

    private static Transform NewMount(Transform bone, string name, bool active)
    {
        var go = new GameObject(name);
        go.transform.SetParent(bone, false);
        go.SetActive(active);
        return go.transform;
    }

    private static void SetMountKey(AnimationClip clip, Transform animRoot, Transform mount, float v)
    {
        var bd = EditorCurveBinding.FloatCurve(AnimationUtility.CalculateTransformPath(mount, animRoot), typeof(GameObject), "m_IsActive");
        AnimationUtility.SetEditorCurve(clip, bd, new AnimationCurve(new Keyframe(0f, v), new Keyframe(1f / 60f, v)));
    }

    /// E/F 판만(.F35B · .F14가 아닌 것 — F-14 판은 끝에서 F-14 표시 설치가 다시 넣는다, 6-413).
    private static IEnumerable<T> Own<T>(T[] list) where T : Component
    {
        if (list == null) { yield break; }
        foreach (T x in list) { if (x != null && !x.name.EndsWith(Suffix) && !x.name.EndsWith(ACO_F14Marks.Suffix)) { yield return x; } }
    }

    /// 판이 기체 왼쪽(−1)인가 오른쪽(+1)인가.
    private static float Side(Transform t, Transform veh, Matrix4x4 eToV)
    {
        Vector3 pv = veh.InverseTransformPoint(t.position);
        Vector3 pe = eToV.inverse.MultiplyPoint3x4(pv);
        return pe.x < 0f ? -1f : 1f;
    }

    private static TextMeshPro[] CloneTexts(TextMeshPro[] src, string kind, Transform parent, Transform veh, List<Vector3> tris, Matrix4x4 eToV, Material baseMat, List<string> log)
    {
        var list = new List<TextMeshPro>();
        foreach (TextMeshPro t in Own(src))
        {
            float s = Side(t.transform, veh, eToV);
            Spot sp = TextSpot(kind, s);
            Vector3 hit, n;
            if (!Hit(tris, sp, eToV, out hit, out n)) { log.Add($"{kind} 자리에서 표면을 못 찾음: {t.name}"); continue; }
            TextMeshPro c = Object.Instantiate(t, parent);
            c.name = t.name + Suffix;
            Vector3 upV = veh.InverseTransformDirection(t.transform.up);
            if (sp.Up.sqrMagnitude > 0f)
            {
                // 자리 표가 글자 위쪽을 정했으면(날개 헐넘버 — 뒷전 기울기) 그 방향, 읽는 쪽은 E 판과 같게
                Vector3 want = eToV.MultiplyVector(sp.Up).normalized;
                upV = Vector3.Dot(want, upV) < 0f ? -want : want;
            }
            Vector3 upP = Vector3.ProjectOnPlane(upV, n);
            if (upP.sqrMagnitude < 1e-4f) { upP = Vector3.ProjectOnPlane(eToV.MultiplyVector(Vector3.forward), n); }
            // 글자 앞면(-Z) = 바깥 — 판 +Z는 표면 안쪽
            c.transform.SetPositionAndRotation(veh.TransformPoint(hit), veh.rotation * Quaternion.LookRotation(-n, upP.normalized));
            if (kind == "Hull") { c.transform.localScale = t.transform.localScale * HullScale; }
            else if (kind == "Flap") { c.transform.localScale = t.transform.localScale * FlapScale; }
            c.gameObject.SetActive(t.gameObject.activeSelf);
            if (baseMat != null) { ACO_MarkSurfaceFit.FitPlate(veh, tris, "F35B_" + c.name.Replace(Suffix, "").Replace('.', '_') + (kind == "Flap" ? (s < 0 ? "_L" : "_R") : ""), c, baseMat, Dir); }
            list.Add(c);
        }
        return list.ToArray();
    }

    /// 자리 앞에서 표면 쪽으로 광선 — 표면 점과 바깥 법선(기체 기준점 좌표).
    private static bool Hit(List<Vector3> tris, Spot sp, Matrix4x4 eToV, out Vector3 hit, out Vector3 normal)
    {
        Vector3 c = eToV.MultiplyPoint3x4(sp.P), nrm = eToV.MultiplyVector(sp.N).normalized;
        var near = new List<int>();
        for (int i = 0; i < tris.Count; i += 3)
        {
            Vector3 m = (tris[i] + tris[i + 1] + tris[i + 2]) / 3f;
            if ((m - c).sqrMagnitude < 4f) { near.Add(i); }
        }
        return ACO_RoundelBuilder.Ray(tris, near, c + nrm * 1.5f, -nrm, 3f, out hit, out normal);
    }

    /// F-35B만 켠 미리보기에서 표면 삼각형(기체 기준점 좌표)과 Main.E 로컬 → 기준점 변환.
    private static bool Survey(GameObject asset, out List<Vector3> tris, out Matrix4x4 eToV)
    {
        tris = null;
        eToV = Matrix4x4.identity;
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
            var v = go.GetComponentInChildren<ACO_AirframeVariant>(true);
            ACO_PaintInstaller.ShowAirframe(v, 2);
            for (int i = 0; i < v.ProfileCount(); i++)
            {
                ACO_AirframeProfile pr = v.ProfileAt(i);
                if (i == 2 || pr == null || pr.Renderers == null) { continue; }
                foreach (Renderer rr in pr.Renderers) { if (rr != null) { rr.enabled = false; } }
            }
            Transform prof = ACO_F35BPaint.Profile(go.transform);
            ACO_F35BPaint.PoseGearUp(prof);
            // 표면에서 뺄 것: 사다리(펼친 자세면 옆면을 가린다) · 조종사 아바타(조종석 밖 F-35B 모델이 아닌 스킨 메시)
            foreach (SkinnedMeshRenderer s in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                bool f35 = s.transform.IsChildOf(prof);
                if (!f35 || s.name.Replace('　', ' ').Trim() == "梯子") { s.enabled = false; }
            }
            var entity = go.GetComponentInChildren<SaccFlightAndVehicles.SaccEntity>(true);
            Transform veh = entity.transform;
            Transform eMain = go.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(s => s.name == "Main.E").transform;
            eToV = veh.worldToLocalMatrix * Matrix4x4.Translate(ACO_F35BPaint.LiftWorld(prof)) * eMain.localToWorldMatrix;   // 자리 치수는 바퀴 높이 맞춤(ModelLift) 전 기준
            tris = ACO_RoundelBuilder.SurfaceTriangles(veh, veh);
            if (tris.Count == 0) { Debug.LogError("[ACO] F-35B 표시: F-35B 표면을 찾지 못했습니다."); return false; }
            return true;
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
}
