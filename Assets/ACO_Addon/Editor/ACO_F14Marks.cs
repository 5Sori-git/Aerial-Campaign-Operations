using System.Collections.Generic;
using System.Linq;
using TMPro;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ACO;

/// F-14 표시(6-413 — 2026-12-06 승인 "꼬리라운델도 넣어줘"): 헐넘버(기수 · 날개 · 꼬리 끝) · 콜사인 · 킬마크 · 라운델(동체 · 날개 위아래 · 꼬리)을
/// F-14 표면에 맞춘 판 세트로 따로 둔다 — F-35B 4b(ACO_F35BMarks)와 같은 방식, 이름 끝 .F14.
///  - 글자 판: ACO_Marks 아래 묶음 'Marks.F14'(ACO_VehicleMarks.TypeRoots[3]). 날개 헐넘버는 안쪽 플랩(flap.L/R 뼈) · 날개 라운델은 가변익 뼈(wing2.L/R) 아래 받침 — 날개를 펴고 접거나 플랩을 내리면 같이 움직인다.
///  - 라운델: ACO_Decals 아래 Roundel_*.F14(날개 것은 뼈 받침 아래) — ACO_VehicleDecal.RoundelTypeMasks = F-14 비트(8).
///  - 곡면: 미리보기 씬에서 F-14만 켠 바퀴 올림 · 날개 편 자세의 몸체 메시(1.001 · 1.002)로. 스킨 메시는 부모 축척(1.2)까지 곱한 세계 좌표로 굽는다(ACO_F35BPaint.BakedWorld — 6-412).
///  - 파일: 라운델 메시 · 글자 맞춤 머티리얼은 SSY 폴더(…/ACO/Marks — git 제외).
///  - F-14 설치(모델을 새로 만든다) · F-35B 표시 설치가 끝나면 다시 돈다. 자리는 아래 표(Main.E 로컬 — X 날개폭 · Y 길이(기수 −) · Z 위)에서만 정한다.
public static class ACO_F14Marks
{
    public const string Suffix = ".F14";
    public const int F14Type = 3;
    public const int F14Mask = 1 << F14Type;
    private const string Dir = "Assets/studio_symphony/B-F14ADverRE1/ACO/Marks";
    public const string RootName = "Marks" + Suffix;
    private const string WingMountName = "ACO_WingMarkMount", FlapMountName = "ACO_FlapMarkMount";
    private static readonly string[] SurfaceRenderers = { "1.001", "1.002" };

    private struct Spot
    {
        public string Name; public Vector3 P; public Vector3 N; public Vector3 Up; public float Size; public int Bit; public bool Wing;
        public Spot(string n, Vector3 p, Vector3 nrm, Vector3 up, float size, int bit, bool wing) { Name = n; P = p; N = nrm.normalized; Up = up; Size = size; Bit = bit; Wing = wing; }
    }

    // 날개(편 자세) 앞전 뿌리 (1.95, 1.72) → 끝 (8.45, 약 3.6) — 라운델 위쪽 = 앞전 쪽
    private static Vector3 WingUp(float s) { return new Vector3(s * 0.29f, -1f, 0f).normalized; }
    // 뒷전(뿌리 (2.0, 4.64) → 끝 (8.45, 5.0)) — 날개 헐넘버 글자 줄이 뒷전을 따른다
    private static Vector3 WingTextUp(float s) { return new Vector3(s * 0.056f, -1f, 0f).normalized; }

    private static Spot[] RoundelSpots()
    {
        return new[]
        {
            // 동체 = 뒤 조종석 뒤 앞 동체 옆면, 흡입구 바로 앞(2026-12-07 사용자 참고 그림 — 기수 끝에서 실기 약 6.15m. 처음 자리는 흡입구 옆면 y 0.7 · z −1.12)
            new Spot("FuseL", new Vector3(-0.75f, -2.0f, -0.62f), Vector3.left, Vector3.forward, 0.5f, ACO_VehicleMarks.M_RND_FUSE, false),
            new Spot("FuseR", new Vector3(0.75f, -2.0f, -0.62f), Vector3.right, Vector3.forward, 0.5f, ACO_VehicleMarks.M_RND_FUSE, false),
            new Spot("WingTopL", new Vector3(-6.3f, 3.7f, -0.35f), Vector3.forward, WingUp(-1f), 0.9f, ACO_VehicleMarks.M_RND_WTOP_L, true),
            new Spot("WingBotR", new Vector3(6.3f, 3.7f, -0.40f), Vector3.back, WingUp(1f), 0.9f, ACO_VehicleMarks.M_RND_WBOT_R, true),
            new Spot("WingTopR", new Vector3(6.3f, 3.7f, -0.35f), Vector3.forward, WingUp(1f), 0.9f, ACO_VehicleMarks.M_RND_WTOP_R, true),
            new Spot("WingBotL", new Vector3(-6.3f, 3.7f, -0.40f), Vector3.back, WingUp(-1f), 0.9f, ACO_VehicleMarks.M_RND_WBOT_L, true),
            new Spot("FinL", new Vector3(-1.37f, 7.75f, 0.95f), Vector3.left, Vector3.forward, 0.5f, ACO_VehicleMarks.M_RND_FIN, false),
            new Spot("FinR", new Vector3(1.37f, 7.75f, 0.95f), Vector3.right, Vector3.forward, 0.5f, ACO_VehicleMarks.M_RND_FIN, false),
        };
    }

    // 크기(E 판 대비)
    private const float HullScale = 0.5f, KillScale = 0.65f;   // 6-450: 0.8 · 0.8 → 기수 헐넘버 글자 높이 0.14m(6자 VFA-41 폭 0.75m · 3자 약 0.37m), 킬마크 0.065m 칸(10칸 0.65m)
    // 플랩 헐넘버는 플랩의 드러난 띠(덮개판 뒤 끝 ~ 뒷전, 0.39 ~ 0.49m) 안에 들어가게 줄인다 — 글자 높이 0.34m(처음 0.8 = 0.50m는 덮개판에 걸쳤다)
    private const float FlapScale = 0.54f;
    // 꼬리 헐넘버는 벤트럴 핀(높이 약 0.45m)에 들어가게 줄인다
    private const float FinScale = 0.8f;

    private static Spot TextSpot(string kind, float s)
    {
        switch (kind)
        {
            // 2026-12-07 사용자 참고 그림(F-14A 옆모습에 표시 — 왼쪽부터 헐넘버 · 킬마크 · 콜사인 · 라운델)에 맞춘 자리. 실기 길이 19.1m → 모델 16.69라 0.874배
            // 6-448(2026-12-08 사용자 "노즈쪽 헐넘버는 편대등을 가린다 · 킬마크는 띠 무늬에 겹치니 앞으로"): 헐넘버 z −0.58은 앞 편대등 띠(y −4.5 ~ −5.04, z ≈ −0.61) 한가운데라
            //   실기처럼 띠 바로 위로(z −0.40). 킬마크는 가운데 정렬 줄이라 y −3.8 → −4.0(앞유리 아래 사선 띠 도장에서 0.2m 기수 쪽)
            // 6-450(같은 날 사용자 "킬마크랑 노즈 헐넘버 끝부분 걸친 거 프로브 덮개 아냐? 크기 조정하고 약간 아래로"): 오른쪽 급유 프로브 덮개 = y −4.35 ~ −4.92 · z −0.22 ~ −0.41,
            //   띠 틀 위 끝 z −0.567(왼쪽은 같은 자리에 덮개 없음 — 작은 창 y −4.10 ~ −4.31). 덮개 아래 칸은 16cm라 빠듯해 헐넘버는 0.5배로 줄여 덮개 앞(6자 기준 y −4.96 ~ −5.70 — 덮개와 4cm,
            //   0.6배 · y −5.26에선 6자 첫 글자가 덮개 앞 아래 모서리에 4cm 걸쳤다)으로 빼고 z −0.46(글자 −0.39 ~ −0.53, 띠와 약 4cm). 킬마크는 0.65배 — 10칸이 차도 앞 끝 y −4.33(덮개 앞 2cm), z −0.38(아래 안테나 z −0.46 위)
            //   → 같은 날 스트라이프 도장 렌더에서 맨 앞 칸이 사선 띠 노란 테두리에 닿아 z −0.40(띠가 아래로 갈수록 뒤로 빠져 그만큼 틈 — 안테나와는 약 2cm)
            case "Hull": return new Spot(kind, new Vector3(s * 0.55f, -5.33f, -0.46f), new Vector3(s, 0f, 0f), Vector3.zero, 0f, 0, false);    // 레이돔 이음 뒤 · 앞유리 앞 아래 옆면(그림은 기수 끝에서 실기 2.4m — y −5.25로 재면 첫 글자가 레이돔 이음에 닿아 0.2 뒤로)
            case "Name": return new Spot(kind, new Vector3(s * 0.7f, -3.45f, -0.07f), new Vector3(s, 0f, 0.15f), Vector3.zero, 0f, 0, false);  // 앞 캐노피 바로 아래 턱 밑(그림은 캐노피 틀 — 틀은 캐노피와 같이 열려서 턱 밑 동체에)
            case "Kills": return new Spot(kind, new Vector3(s * 0.68f, -4.0f, -0.40f), new Vector3(s, 0f, 0f), Vector3.zero, 0f, 0, false);   // 앞 조종석 아래 — 줄마다 가운데 정렬(아이콘 0.08m × 최대 10칸)
            // 꼬리 헐넘버 = 벤트럴 핀 바깥면 앞쪽(2026-12-07 사용자 "꼬리쪽 헐넘버는 벤트럴핀쪽에" — 처음 자리는 수직꼬리 끝 바깥면). 핀: y 4.6 ~ 7.2 · z −1.75 ~ −2.22(앞이 깊다)
            case "Fin": return new Spot(kind, new Vector3(s * 1.36f, 5.45f, -1.95f), new Vector3(s, 0f, 0f), Vector3.zero, 0f, 0, false);
            // Flap — 안쪽 플랩의 드러난 띠 가운데(2026-12-06 사용자 "주익 헐넘버는 플랩안쪽부분에"). 판은 플랩 뼈를 따라간다.
            // 플랩 윗면 앞 0.3m(y 3.9 ~ 4.3)는 날개에 붙은 덮개판(roll 뼈 — 스포일러) 아래에 있고, 플랩을 내리면 그 밑에서 빠져나온다. 처음 자리(y 4.28 · 높이 0.5m)는
            // 글자 위 절반이 덮개판 위에 걸쳐, 플랩을 내리면 판만 플랩을 따라 내려가 덮개판 밑 3 ~ 9cm에 묻혔다(2026-12-07 사용자 "가까이서 사선으로 보면 묻힌 걸로 보여" — 6-417).
            // 드러난 띠(왼쪽, Main.E 좌표): 덮개판 뒤 끝 y = 4.20 + 0.117(|x| − 2.9) ~ 뒷전 y = 4.70 + 0.061(|x| − 2.9), 플랩 안쪽 끝 |x| 2.9
            default: return new Spot(kind, new Vector3(s * 3.6f, 4.52f, -0.35f), Vector3.forward, WingTextUp(s), 0f, 0, true);
        }
    }

    public static bool Available()
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        return asset != null && ACO_F14Paint.Profile(asset.transform) != null;
    }

    [MenuItem("ACO/Airframe Variant/Install F-14 Marks")]
    public static void Install()
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        if (asset == null || ACO_F14Paint.Profile(asset.transform) == null) { Debug.LogWarning("[ACO] F-14 표시: F-14 프로필이 없습니다 — 먼저 F-14 설치."); return; }
        ACO_PaintInstaller.EnsureFolderPublic(Dir);
        var log = new List<string>();
        List<Vector3> tris;
        Matrix4x4 eToV;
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
            Transform prof = ACO_F14Paint.Profile(root.transform);
            if (marks == null || decal == null || marks.Root == null || prof == null) { Debug.LogError("[ACO] F-14 표시: 기체 표시(ACO_Marks) · 데칼(ACO_Decals) · F-14 프로필을 찾지 못했습니다."); return; }
            Transform[] profAll = prof.GetComponentsInChildren<Transform>(true);
            Transform wingL = profAll.FirstOrDefault(t => t.name == "wing2.L"), wingR = profAll.FirstOrDefault(t => t.name == "wing2.R");
            Transform flapL = profAll.FirstOrDefault(t => t.name == "flap.L"), flapR = profAll.FirstOrDefault(t => t.name == "flap.R");
            if (wingL == null || wingR == null || flapL == null || flapR == null) { Debug.LogError("[ACO] F-14 표시: 가변익 · 플랩 뼈(wing2 · flap .L/R)를 찾지 못했습니다."); return; }
            // 지난 설치의 F-14 판 지우기
            int removed = 0;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true).Where(t => t != null && t.name.EndsWith(Suffix)).ToList())
            {
                if (t != null) { Object.DestroyImmediate(t.gameObject); removed++; }
            }
            var f14Root = new GameObject(RootName).transform;
            f14Root.SetParent(marks.Root.transform.parent, false);
            f14Root.localPosition = marks.Root.transform.localPosition; f14Root.localRotation = marks.Root.transform.localRotation; f14Root.localScale = marks.Root.transform.localScale;
            Transform mountL = NewMount(wingL, WingMountName + ".L" + Suffix), mountR = NewMount(wingR, WingMountName + ".R" + Suffix);
            System.Func<float, Transform> wingMount = s => s < 0f ? mountL : mountR;
            Transform fMountL = NewMount(flapL, FlapMountName + ".L" + Suffix), fMountR = NewMount(flapR, FlapMountName + ".R" + Suffix);
            System.Func<float, Transform> flapMount = s => s < 0f ? fMountL : fMountR;

            // 글자 판(E 판 복제 → F-14 자리)
            TextMeshPro[] hull = CloneTexts(marks.HullTexts, "Hull", f14Root, null, veh, tris, eToV, baseMat, log);
            TextMeshPro[] names = CloneTexts(marks.NameTexts, "Name", f14Root, null, veh, tris, eToV, baseMat, log);
            TextMeshPro[] fins = CloneTexts(marks.FinTexts, "Fin", f14Root, null, veh, tris, eToV, baseMat, log);
            TextMeshPro[] flaps = CloneTexts(marks.FlapTexts, "Flap", f14Root, flapMount, veh, tris, eToV, baseMat, log);
            var kills = new List<MeshFilter>();
            foreach (MeshFilter k in EfOnly(marks.KillFilters))
            {
                float s = Side(k.transform, veh, eToV);
                Spot sp = TextSpot("Kills", s);
                Vector3 hit, n;
                if (!Hit(tris, sp, eToV, out hit, out n)) { log.Add("킬마크 자리에서 표면을 못 찾음: " + k.name); continue; }
                Vector3 world = k.transform.lossyScale * KillScale;
                MeshFilter c = Object.Instantiate(k, f14Root);
                c.name = k.name + Suffix;
                Vector3 upV = veh.InverseTransformDirection(k.transform.up);
                c.transform.SetPositionAndRotation(veh.TransformPoint(hit + n * 0.004f), veh.rotation * Quaternion.LookRotation(-n, Vector3.ProjectOnPlane(upV, n)));
                SetWorldScale(c.transform, world);
                c.gameObject.SetActive(k.gameObject.activeSelf);
                kills.Add(c);
            }
            marks.HullTexts = Others(marks.HullTexts).Concat(hull).ToArray();
            marks.NameTexts = Others(marks.NameTexts).Concat(names).ToArray();
            marks.FinTexts = Others(marks.FinTexts).Concat(fins).ToArray();
            marks.KillFilters = Others(marks.KillFilters).Concat(kills).ToArray();
            var fKeep = new List<TextMeshPro>(); var fMask = new List<int>();
            for (int i = 0; marks.FlapTexts != null && i < marks.FlapTexts.Length; i++)
            {
                TextMeshPro t = marks.FlapTexts[i];
                if (t == null || t.name.EndsWith(Suffix)) { continue; }
                fKeep.Add(t);
                fMask.Add(marks.FlapTypeMasks != null && i < marks.FlapTypeMasks.Length ? marks.FlapTypeMasks[i] : 0);
            }
            marks.FlapTexts = fKeep.Concat(flaps).ToArray();
            marks.FlapTypeMasks = fMask.Concat(flaps.Select(_ => F14Mask)).ToArray();
            int n0 = Mathf.Max(v.ProfileCount(), F14Type + 1);
            var roots = new GameObject[n0];
            for (int i = 0; i < n0; i++) { roots[i] = marks.TypeRoots != null && i < marks.TypeRoots.Length && marks.TypeRoots[i] ? marks.TypeRoots[i] : marks.Root; }
            roots[F14Type] = f14Root.gameObject;
            marks.TypeRoots = roots;

            // 라운델(F-14 표면에 맞춘 격자 판 — 날개 것은 가변익 뼈 받침 아래)
            Material rmat = ACO_RoundelBuilder.RoundelMaterial();
            var rR = new List<Renderer>(); var rB = new List<int>();
            foreach (Spot sp in RoundelSpots())
            {
                Vector3 hit, hn;
                if (!Hit(tris, sp, eToV, out hit, out hn)) { log.Add("라운델 자리에서 표면을 못 찾음: " + sp.Name); continue; }
                Vector3 up = eToV.MultiplyVector(sp.Up).normalized;
                Pose pose;
                Mesh mesh = ACO_RoundelBuilder.BuildPlate(tris, "ACO_Roundel_F14_" + sp.Name, hit, hn, up, sp.Size, Dir, out pose);
                if (mesh == null) { log.Add("라운델 판을 만들지 못함: " + sp.Name); continue; }
                var go = new GameObject("Roundel_" + sp.Name + Suffix);
                go.transform.SetParent(decal.transform, false);
                go.transform.SetPositionAndRotation(veh.TransformPoint(pose.position), veh.rotation * pose.rotation);
                if (sp.Wing) { go.transform.SetParent(wingMount(sp.P.x), true); }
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
            var eR = new List<Renderer>(); var eB = new List<int>(); var eM = new List<int>();
            for (int i = 0; decal.Roundels != null && i < decal.Roundels.Length; i++)
            {
                if (decal.Roundels[i] == null || decal.Roundels[i].name.EndsWith(Suffix)) { continue; }
                eR.Add(decal.Roundels[i]);
                eB.Add(decal.RoundelBits != null && i < decal.RoundelBits.Length ? decal.RoundelBits[i] : 0);
                eM.Add(decal.RoundelTypeMasks != null && i < decal.RoundelTypeMasks.Length ? decal.RoundelTypeMasks[i] : 0);
            }
            decal.Roundels = eR.Concat(rR).ToArray();
            decal.RoundelBits = eB.Concat(rB).ToArray();
            decal.RoundelTypeMasks = eM.Concat(rR.Select(_ => F14Mask)).ToArray();

            f14Root.gameObject.SetActive(false);
            ACO_AirframeProfile p = prof.GetComponent<ACO_AirframeProfile>();
            p.MarksSupported = true;
            UdonSharpEditorUtility.CopyProxyToUdon(marks);
            UdonSharpEditorUtility.CopyProxyToUdon(decal);
            UdonSharpEditorUtility.CopyProxyToUdon(p);
            PrefabUtility.SaveAsPrefabAsset(root, ACO_AirframeInstaller.EPath);
            Debug.Log($"[ACO] F-14 표시를 넣었습니다(지난 판 {removed}개 지움): 헐넘버 {hull.Length} · 콜사인 {names.Length} · 꼬리 {fins.Length} · 날개 {flaps.Length} · 킬마크 {kills.Count} · 라운델 {rR.Count}. Bake 하세요."
                + (log.Count > 0 ? "\n- " + string.Join("\n- ", log) : ""));
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        AssetDatabase.SaveAssets();
    }

    private static Transform NewMount(Transform bone, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(bone, false);
        return go.transform;
    }

    private static void SetWorldScale(Transform t, Vector3 world)
    {
        Vector3 ps = t.parent != null ? t.parent.lossyScale : Vector3.one;
        t.localScale = new Vector3(world.x / ps.x, world.y / ps.y, world.z / ps.z);
    }

    /// F-14 판이 아닌 것(E/F · F-35B).
    private static IEnumerable<T> Others<T>(T[] list) where T : Component
    {
        if (list == null) { yield break; }
        foreach (T x in list) { if (x != null && !x.name.EndsWith(Suffix)) { yield return x; } }
    }

    /// E/F 판만(F-35B · F-14 판 제외 — 복제 원본).
    private static IEnumerable<T> EfOnly<T>(T[] list) where T : Component
    {
        if (list == null) { yield break; }
        foreach (T x in list) { if (x != null && !x.name.EndsWith(Suffix) && !x.name.EndsWith(ACO_F35BMarks.Suffix) && !x.name.Contains(".STOVL")) { yield return x; } }
    }

    private static float Side(Transform t, Transform veh, Matrix4x4 eToV)
    {
        Vector3 pv = veh.InverseTransformPoint(t.position);
        Vector3 pe = eToV.inverse.MultiplyPoint3x4(pv);
        return pe.x < 0f ? -1f : 1f;
    }

    private static TextMeshPro[] CloneTexts(TextMeshPro[] src, string kind, Transform parent, System.Func<float, Transform> mount, Transform veh, List<Vector3> tris, Matrix4x4 eToV, Material baseMat, List<string> log)
    {
        var list = new List<TextMeshPro>();
        foreach (TextMeshPro t in EfOnly(src))
        {
            float s = Side(t.transform, veh, eToV);
            Spot sp = TextSpot(kind, s);
            Vector3 hit, n;
            if (!Hit(tris, sp, eToV, out hit, out n)) { log.Add($"{kind} 자리에서 표면을 못 찾음: {t.name}"); continue; }
            float k = kind == "Hull" ? HullScale : kind == "Flap" ? FlapScale : kind == "Fin" ? FinScale : 1f;
            Vector3 world = t.transform.lossyScale * k;
            TextMeshPro c = Object.Instantiate(t, parent);
            c.name = t.name + Suffix;
            Vector3 upV = veh.InverseTransformDirection(t.transform.up);
            if (sp.Up.sqrMagnitude > 0f)
            {
                Vector3 want = eToV.MultiplyVector(sp.Up).normalized;
                upV = Vector3.Dot(want, upV) < 0f ? -want : want;
            }
            Vector3 upP = Vector3.ProjectOnPlane(upV, n);
            if (upP.sqrMagnitude < 1e-4f) { upP = Vector3.ProjectOnPlane(eToV.MultiplyVector(Vector3.forward), n); }
            c.transform.SetPositionAndRotation(veh.TransformPoint(hit), veh.rotation * Quaternion.LookRotation(-n, upP.normalized));
            SetWorldScale(c.transform, world);
            c.gameObject.SetActive(t.gameObject.activeSelf);
            if (baseMat != null) { ACO_MarkSurfaceFit.FitPlate(veh, tris, "F14_" + c.name.Replace(Suffix, "").Replace('.', '_') + (kind == "Flap" ? (s < 0 ? "_L" : "_R") : ""), c, baseMat, Dir); }
            if (mount != null) { c.transform.SetParent(mount(s), true); }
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

    /// F-14만 켠 미리보기(바퀴 올림 · 날개 편 자세)에서 몸체 표면 삼각형(기체 기준점 좌표)과 Main.E 로컬 → 기준점 변환.
    private static bool Survey(GameObject asset, out List<Vector3> tris, out Matrix4x4 eToV)
    {
        tris = new List<Vector3>();
        eToV = Matrix4x4.identity;
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
            var v = go.GetComponentInChildren<ACO_AirframeVariant>(true);
            ACO_PaintInstaller.ShowAirframe(v, F14Type);
            Transform prof = ACO_F14Paint.Profile(go.transform);
            ACO_F14Paint.Pose(prof, false);
            Transform veh = go.GetComponentInChildren<SaccFlightAndVehicles.SaccEntity>(true).transform;
            Transform eMain = go.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(s => s.name == "Main.E").transform;
            eToV = veh.worldToLocalMatrix * eMain.localToWorldMatrix;
            foreach (Renderer r in prof.GetComponentsInChildren<Renderer>(true))
            {
                if (!SurfaceRenderers.Contains(r.name)) { continue; }
                Mesh m = ACO_F35BPaint.BakedWorld(r);
                if (m == null) { continue; }
                Vector3[] vw = m.vertices;
                int[] idx = m.triangles;
                for (int i = 0; i < idx.Length; i++) { tris.Add(veh.InverseTransformPoint(vw[idx[i]])); }
                Object.DestroyImmediate(m);
            }
            if (tris.Count == 0) { Debug.LogError("[ACO] F-14 표시: F-14 몸체 표면을 찾지 못했습니다."); return false; }
            return true;
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    /// 검토 렌더: F-14 판을 모두 켜고 예시 글자 · 시험 라운델로 왼쪽 · 오른쪽 · 위 · 아래 · 기수 · 꼬리 · 날개 접음(위)을 한 장(PNG)으로.
    public static string RenderReview(string outPath)
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        var scene = EditorSceneManager.NewPreviewScene();
        const int tw = 900, th = 450;
        var rt = new RenderTexture(tw, th, 24) { antiAliasing = 4 };
        var sheet = new Texture2D(tw * 2, th * 5, TextureFormat.RGB24, false);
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
            ACO_PaintInstaller.ShowAirframe(v, F14Type);
            for (int i = 0; i < v.ProfileCount(); i++)
            {
                ACO_AirframeProfile pr = v.ProfileAt(i);
                if (i == F14Type || pr == null || pr.Renderers == null) { continue; }
                foreach (Renderer rr in pr.Renderers) { if (rr != null) { rr.enabled = false; } }
            }
            Transform prof = ACO_F14Paint.Profile(go.transform);
            ACO_F14Paint.Pose(prof, false);
            string err = null;
            void Prep(GameObject g)
            {
            ACO_VehicleMarks marks = g.GetComponentInChildren<ACO_VehicleMarks>(true);
            ACO_VehicleDecal decal = g.GetComponentInChildren<ACO_VehicleDecal>(true);
            if (marks.TypeRoots != null) { foreach (GameObject tr in marks.TypeRoots) { if (tr) { tr.SetActive(false); } } }
            Transform f14Root = marks.TypeRoots != null && marks.TypeRoots.Length > F14Type && marks.TypeRoots[F14Type] ? marks.TypeRoots[F14Type].transform : null;
            if (f14Root == null) { { err = "Marks.F14 없음 — 먼저 설치"; return; } }
            f14Root.gameObject.SetActive(true);
            System.Action<TextMeshPro[], string> show = (arr, txt) =>
            {
                if (arr == null) { return; }
                foreach (TextMeshPro t in arr) { if (t == null) { continue; } bool mine = t.name.EndsWith(Suffix); t.gameObject.SetActive(mine); t.text = txt; t.ForceMeshUpdate(); }
            };
            show(marks.HullTexts, "107");
            show(marks.NameTexts, "MAVERICK");
            show(marks.FinTexts, "107");
            show(marks.FlapTexts, "107");
            if (marks.KillFilters != null) { foreach (MeshFilter k in marks.KillFilters) { if (k) { k.gameObject.SetActive(k.name.EndsWith(Suffix)); } } }
            for (int i = 0; decal.Roundels != null && i < decal.Roundels.Length; i++)
            {
                Renderer r = decal.Roundels[i];
                if (r == null) { continue; }
                if (rm == null) { rm = new Material(r.sharedMaterial); rm.SetTexture("_MainTex", tex); }
                r.sharedMaterial = rm;
                r.enabled = r.name.EndsWith(Suffix);
            }
            }
            Prep(go);
            if (err != null) { return err; }
            var lg = new GameObject("l"); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lg, scene);
            var l = lg.AddComponent<Light>(); l.type = LightType.Directional; l.intensity = 1.0f;
            var lg2 = new GameObject("l2"); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lg2, scene);
            var l2 = lg2.AddComponent<Light>(); l2.type = LightType.Directional; l2.intensity = 0.7f;
            var cg = new GameObject("c"); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cg, scene);
            var cam = cg.AddComponent<Camera>(); cam.scene = scene; cam.orthographic = true; cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.6f, 0.65f); cam.targetTexture = rt; cam.nearClipPlane = 0.1f; cam.farClipPlane = 100f;
            Transform eMain = go.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(s => s.name == "Main.E").transform;
            System.Func<Vector3, Vector3> P = lp => eMain.TransformPoint(lp);
            Vector3 up = eMain.TransformDirection(Vector3.forward), fwd = eMain.TransformDirection(Vector3.down), right = eMain.TransformDirection(Vector3.right);
            Vector3 c0 = P(new Vector3(0f, 1.0f, 0f));
            var views = new List<(Vector3 d, Vector3 u, float s, Vector3 c)>
            {
                (-right, up, 4.6f, c0),                                                              // 왼쪽 옆
                (right, up, 4.6f, c0),                                                               // 오른쪽 옆
                (-up, fwd, 9.0f, c0),                                                                // 위
                (up, fwd, 9.0f, c0),                                                                 // 아래
                ((-right * 0.9f - up * 0.25f - fwd * 0.3f).normalized, up, 1.8f, P(new Vector3(0.6f, -4.2f, -0.4f))),   // 오른쪽 기수 · 조종석
                ((right * 0.9f - up * 0.25f - fwd * 0.3f).normalized, up, 1.8f, P(new Vector3(-0.6f, -4.2f, -0.4f))),   // 왼쪽 기수 · 조종석
                ((-right * 0.8f - up * 0.3f + fwd * 0.2f).normalized, up, 1.8f, P(new Vector3(1.4f, 8.0f, 0.8f))),      // 오른쪽 꼬리
                ((right * 0.8f - up * 0.3f + fwd * 0.2f).normalized, up, 1.8f, P(new Vector3(-1.4f, 8.0f, 0.8f))),      // 왼쪽 꼬리
            };
            for (int k = 0; k < views.Count + 2; k++)
            {
                if (k == views.Count)
                {
                    // 날개 접음(위 · 아래) — 받침이 가변익 뼈를 따라가는지. 에디터 렌더는 한 번 그린 스킨 메시를 다시 굽지 않아(메모리 skinned-render-check)
                    // 접은 자세로 새 기체를 놓고 처음 그릴 때 본다
                    Object.DestroyImmediate(go);
                    go = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
                    v = go.GetComponentInChildren<ACO_AirframeVariant>(true);
                    ACO_PaintInstaller.ShowAirframe(v, F14Type);
                    for (int i = 0; i < v.ProfileCount(); i++)
                    {
                        ACO_AirframeProfile pr = v.ProfileAt(i);
                        if (i == F14Type || pr == null || pr.Renderers == null) { continue; }
                        foreach (Renderer rr in pr.Renderers) { if (rr != null) { rr.enabled = false; } }
                    }
                    prof = ACO_F14Paint.Profile(go.transform);
                    ACO_F14Paint.Pose(prof, false);
                    Animator an = prof.GetComponentsInChildren<Animator>(true).First(a => a.runtimeAnimatorController != null);
                    AnimationClip sw = an.runtimeAnimatorController.animationClips.First(x => x.name == "ACO_sweep");
                    sw.SampleAnimation(an.gameObject, sw.length * 0.5f);   // 반쯤 접음 + 플랩 내림 — 받침이 가변익 · 플랩 뼈를 따라가는지
                    AnimationClip fl = an.runtimeAnimatorController.animationClips.FirstOrDefault(x => x.name == "FlapsOn 5");
                    if (fl != null) { fl.SampleAnimation(an.gameObject, fl.length); }
                    Prep(go);
                    eMain = go.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(s => s.name == "Main.E").transform;
                    c0 = eMain.TransformPoint(new Vector3(0f, 1.0f, 0f));
                }
                (Vector3 d, Vector3 u, float s, Vector3 c) vw = k < views.Count ? views[k] : (k == views.Count ? (-up, fwd, 9.0f, c0) : ((-up * 0.6f + fwd * 0.75f + right * 0.3f).normalized, up, 2.0f, P(new Vector3(3.3f, 4.4f, -0.4f))));
                cam.transform.position = vw.c - vw.d * 40f;
                cam.transform.rotation = Quaternion.LookRotation(vw.d, vw.u);
                cam.orthographicSize = vw.s;
                lg.transform.rotation = Quaternion.LookRotation((vw.d + (-up) * 0.6f).normalized);
                lg2.transform.rotation = Quaternion.LookRotation((vw.d - (-up) * 0.3f).normalized);
                cam.Render();
                RenderTexture.active = rt;
                var tile = new Texture2D(tw, th, TextureFormat.RGB24, false);
                tile.ReadPixels(new Rect(0, 0, tw, th), 0, 0);
                tile.Apply();
                RenderTexture.active = null;
                sheet.SetPixels((k % 2) * tw, (4 - k / 2) * th, tw, th, tile.GetPixels());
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
}
