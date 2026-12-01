using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SaccFlightAndVehicles;
using ACO;

/// MSMC(다용도 포화 미사일 캐니스터 — 프레스티지 ★2, MMP 강화판, 2026-12-01): 캐니스터 Models/MSMC/ACO_MSMC.fbx(Tools/aco_msmc_model.py — 본체 ACO_MSMC ·
/// 보관용 스키드 프레임 ACO_MSMC_Frame)와 미사일 탄체 ACO_Missile_MSMC(Models/MSMC/ACO_MSMC_Missile.fbx — Tools/aco_msmc_missile.py, 지름 10.4cm · 길이 42cm).
///  - 기체에는 본체 메시만 단다(스키드 프레임은 보관용 — 사용자 "무장설치할때 스키드프레임은 빼줘").
///  - 외형 묶음 WeaponVis/MSMC: MMP 묶음과 같은 파일런(pyronout.L/R) 복사 + 파일런마다 캐니스터 하나. 캐니스터 축 = 기체 축, 윗면 걸이 가운데를 파일런 바닥 가운데에 맞추고 2.8cm 겹친다(RGP-D 축전기와 같은 방식).
///  - 셀 발사 지점 MSMC_Launch_0~7(전방 2×2 · 하방 45° 2연장 앞뒤 — aco_msmc_model.py LP 줄과 같아야 한다). 앞 = 셀 축, 사출 방향 = 발사 지점 앞(모듈 EjectDirection (0,0,1)).
///    모듈 LaunchPoints = 두 캐니스터를 번갈아(L0, R0, L1, R1 … 16개) — 슬롯 16과 1:1.
///  - 격납고 미리보기 기체(씬 복사본 PreviewRoot/FA-18F(preview))에도 같은 묶음을 만든다(발사 지점 없이 — RGP-D 때처럼 InstallMsmcCanisters가 같이 한다).
///  - Setup Check [고치기](InstallMsmcCanisters). 기체가 프리팹이면 프리팹 파일을 고친다.
public static partial class ACO_PrefabBuilder
{
    public const string MsmcId = "MSMC";
    private const string MsmcGroupName = "MSMC";
    private const string MsmcFbx = "Assets/ACO_Addon/Models/MSMC/ACO_MSMC.fbx";
    private const string MsmcAlbedo = "Assets/ACO_Addon/Models/MSMC/ACO_MSMC_Albedo.png";
    private const string MsmcMeshName = "ACO_MSMC";
    private const string MsmcLaunchPrefix = "MSMC_Launch_";
    private const string MsmcMissileFbx = "Assets/ACO_Addon/Models/MSMC/ACO_MSMC_Missile.fbx";
    private const string MsmcMissileAlbedo = "Assets/ACO_Addon/Models/MSMC/ACO_MSMC_Missile_Albedo.png";
    private const string MsmcMissileName = "ACO_MSMC_Missile";
    private const float MsmcNozzleZ = -0.215f;   // 노즐 끝(탄체 로컬) — 엔진 불꽃 · 궤적 자리
    private const float MsmcFlameScale = 0.5f;   // SRAAM 엔진 불꽃 대비
    private const float MsmcPylonOverlap = 0.028f;

    // aco_msmc_model.py의 LP 1~8(캐니스터 로컬 — 원점 윗면 가운데, +z 앞, +y 위): 전방 2×2, 앞 45° 면 2, 바닥 홈 45° 면 2
    private static readonly Vector3[] MsmcLaunchPos =
    {
        new Vector3(0.068f, -0.082f, 0.95f), new Vector3(-0.068f, -0.082f, 0.95f),
        new Vector3(0.068f, -0.218f, 0.95f), new Vector3(-0.068f, -0.218f, 0.95f),
        new Vector3(0.068f, -0.36f, -0.01f), new Vector3(-0.068f, -0.36f, -0.01f),
        new Vector3(0.068f, -0.36f, -0.54f), new Vector3(-0.068f, -0.36f, -0.54f),
    };
    private static readonly Vector3 MsmcDiagDir = new Vector3(0f, -0.70710678f, 0.70710678f);

    private static Quaternion MsmcLaunchRotation(int i)
    {
        return i < 4 ? Quaternion.identity : Quaternion.LookRotation(MsmcDiagDir, new Vector3(0f, 0.70710678f, 0.70710678f));
    }

    // ───────────── 미사일 탄체 ─────────────

    /// MSMC 탄체: SRAAM 프리팹을 복사해 모델을 원통 탄체로 바꾸고(SRAAM 메시는 끈다), 엔진 불꽃 · 궤적을 꼬리 노즐로 옮긴다.
    /// 비틀거림은 MMP와 같다(발사 방식 동일 — 사용자). 늘 SRAAM에서 새로 만든다(여러 번 불러도 같다).
    public static GameObject BuildMsmcMissile()
    {
        EnsurePrefabFolder();
        string source = PathOf("ACO_Missile_SRAAM");
        if (AssetDatabase.LoadAssetAtPath<GameObject>(source) == null)
        {
            Debug.LogError($"[ACO] MSMC 탄체: 원본 {source}가 없습니다.");
            return null;
        }
        GameObject root = PrefabUtility.LoadPrefabContents(source);
        try
        {
            if (root.GetComponent<ACO_Missile>() == null)
            {
                Debug.LogError($"[ACO] MSMC 탄체: {source} 루트에 ACO_Missile이 없습니다.");
                return null;
            }
            root.name = "ACO_Missile_MSMC";
            try { ApplyMsmcMissileModel(root); }
            catch (System.Exception e)
            {
                // 모델(FBX)이 없거나 축이 다르면 이 탄만 건너뛴다 — 예외가 새면 예제 만들기 전체가 멈춘다(2026-12-01 검토)
                Debug.LogError(e.Message.StartsWith("[ACO]") ? e.Message : "[ACO] MSMC 탄체: " + e.Message);
                return null;
            }
            ApplyMmpWander(root.GetComponent<ACO_Missile>());
            ACO_FxBuilder.StyleWeapon(root);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PathOf("ACO_Missile_MSMC"));
            Debug.Log($"[ACO] MSMC 탄체 프리팹 생성 완료: {PathOf("ACO_Missile_MSMC")}");
            return prefab;
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void ApplyMsmcMissileModel(GameObject root)
    {
        ConfigureModelImporter(MsmcMissileFbx);
        Mesh mesh = FbxMesh(MsmcMissileFbx, MsmcMissileName);
        Bounds b = mesh.bounds;
        if (Mathf.Abs(b.min.z + 0.214f) > 0.01f || Mathf.Abs(b.max.z - 0.21f) > 0.01f || b.size.x > 0.2f)
        {
            throw new System.InvalidOperationException($"[ACO] ACO_MSMC_Missile.fbx의 축이나 크기가 예상과 다릅니다(범위 {b.min} ~ {b.max}). 탄체 프리팹은 만들지 않았습니다.");
        }
        Transform model = root.transform.Find("Model");
        if (model == null) { throw new System.InvalidOperationException("[ACO] MSMC 탄체: SRAAM 프리팹에 Model이 없습니다."); }
        MeshRenderer old = model.GetComponent<MeshRenderer>();
        if (old != null) { old.enabled = false; }
        Transform body = model.Find(MsmcMissileName);
        if (body == null)
        {
            var go = new GameObject(MsmcMissileName);
            go.layer = root.layer;
            go.transform.SetParent(model, false);
            body = go.transform;
        }
        body.SetPositionAndRotation(root.transform.position, root.transform.rotation);
        Vector3 ms = model.lossyScale;
        body.localScale = new Vector3(1f / ms.x, 1f / ms.y, 1f / ms.z);
        MeshFilter mf = body.GetComponent<MeshFilter>();
        if (mf == null) { mf = body.gameObject.AddComponent<MeshFilter>(); }
        mf.sharedMesh = mesh;
        MeshRenderer r = body.GetComponent<MeshRenderer>();
        if (r == null) { r = body.gameObject.AddComponent<MeshRenderer>(); }
        r.sharedMaterial = MsmcTextureMaterial("ACO_MSMC_Missile", MsmcMissileAlbedo, 0.2f, 0.55f);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        // 원본(SRAAM) 미사일 메시(Model 캡슐 · Model/Mesh/AIM-9X 3m)는 지운다 — 불꽃(Effects 밑)은 그대로.
        // 메시만 있던 오브젝트는 통째로, 자식이 있거나 다른 컴포넌트가 있으면 메시 컴포넌트만(Model은 ACO_Missile.DisableOnExplode가 가리킨다)
        // (2026-12-01 검토: AIM-9X가 새 탄체와 겹쳐 보였다 → 사용자 "안 쓰는 메시는 삭제")
        foreach (MeshRenderer mr in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (mr.transform == body || UnderEffects(mr.transform, model)) { continue; }
            GameObject g = mr.gameObject;
            MeshFilter f = g.GetComponent<MeshFilter>();
            Object.DestroyImmediate(mr, true);
            if (f != null) { Object.DestroyImmediate(f, true); }
            if (g.transform != model && g.transform.childCount == 0 && g.GetComponents<Component>().Length == 1) { Object.DestroyImmediate(g, true); }
        }

        Vector3 nozzle = root.transform.TransformPoint(0f, 0f, MsmcNozzleZ);
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "Effects" || t.name == "Trail") { t.position = nozzle; }
            if (t.name == "EngineFire")
            {
                t.localPosition *= MsmcFlameScale;
                t.localScale *= MsmcFlameScale;
            }
        }
    }

    private static bool UnderEffects(Transform t, Transform stop)
    {
        for (; t != null && t != stop; t = t.parent) { if (t.name == "Effects") { return true; } }
        return false;
    }

    /// 텍스처 재질(Generated/<name>.mat) — 텍스처는 2048 그대로.
    private static Material MsmcTextureMaterial(string name, string albedo, float metallic, float smoothness)
    {
        var importer = AssetImporter.GetAtPath(albedo) as TextureImporter;
        if (importer != null && importer.maxTextureSize != 2048)
        {
            importer.maxTextureSize = 2048;
            importer.SaveAndReimport();
        }
        string path = $"{RailgunGeneratedDir}/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Standard")) { name = name };
            m.SetColor("_Color", Color.white);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Glossiness", smoothness);
            AssetDatabase.CreateAsset(m, path);
        }
        if (m.GetTexture("_MainTex") == null)
        {
            m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(albedo));
            EditorUtility.SetDirty(m);
        }
        return m;
    }

    private static Material MsmcMaterial() { return MsmcTextureMaterial("ACO_MSMC", MsmcAlbedo, 0.35f, 0.5f); }

    // ───────────── 기체 외형 · 발사 지점 ─────────────

    private struct MsmcSite
    {
        public ACO_DFUNC_Special Special;
        public ACO_DFUNC_Missile Module;
        public int Index;
        public int MmpIndex;
    }

    private static List<MsmcSite> FindMsmcSites(GameObject[] roots)
    {
        var sites = new List<MsmcSite>();
        foreach (GameObject root in roots)
        {
            foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                if (special.ModuleIds == null || special.Modules == null) { continue; }
                int k = System.Array.IndexOf(special.ModuleIds, MsmcId);
                if (k < 0 || k >= special.Modules.Length) { continue; }
                var module = special.Modules[k] as ACO_DFUNC_Missile;
                if (module == null) { continue; }
                sites.Add(new MsmcSite { Special = special, Module = module, Index = k, MmpIndex = System.Array.IndexOf(special.ModuleIds, MmpId) });
            }
        }
        return sites;
    }

    /// 캐니스터 둘(본체 메시 · 재질) · 발사 지점 16개가 모듈에 들어가 있는가.
    private static bool MsmcSiteOk(MsmcSite s)
    {
        GameObject vis = s.Special.ModuleVisuals != null && s.Index < s.Special.ModuleVisuals.Length ? s.Special.ModuleVisuals[s.Index] : null;
        if (vis == null) { return false; }
        var cans = new List<MeshFilter>();
        foreach (MeshFilter mf in vis.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null || mf.sharedMesh.name != MsmcMeshName) { continue; }
            MeshRenderer r = mf.GetComponent<MeshRenderer>();
            if (r == null || r.sharedMaterial == null) { return false; }
            cans.Add(mf);
        }
        if (cans.Count != 2) { return false; }
        Transform[] want = MsmcLaunchOrder(cans);
        return want != null && SameTransforms(s.Module.LaunchPoints, want) && MmpModuleLaunchOk(s.Module);
    }

    private static Transform[] MsmcLaunchOrder(List<MeshFilter> cans)
    {
        // 왼쪽 캐니스터 먼저(기체 좌표 x가 작은 쪽) — 연사가 좌우로 번갈아 나간다
        cans.Sort((a, b) => a.transform.parent.localPosition.x.CompareTo(b.transform.parent.localPosition.x));   // 파일런(pyronout.L x -3.4 · R x +3.4)
        var list = new List<Transform>();
        for (int i = 0; i < MsmcLaunchPos.Length; i++)
        {
            foreach (MeshFilter c in cans)
            {
                Transform t = c.transform.Find(MsmcLaunchPrefix + i);
                if (t == null) { return null; }
                list.Add(t);
            }
        }
        return list.ToArray();
    }

    /// 셋업 검사: 외형 · 발사 지점이 아직 없는 MSMC 모듈 수(씬).
    public static int MsmcCanistersMissing()
    {
        int n = 0;
        foreach (MsmcSite s in FindMsmcSites(SceneManager.GetActiveScene().GetRootGameObjects())) { if (!MsmcSiteOk(s)) { n++; } }
        return n;
    }

    /// [고치기]: 기체 프리팹마다 MSMC 외형 묶음(캐니스터 2 · 셀 발사 지점)을 넣고, 격납고 미리보기 기체에도 묶음을 만든다.
    public static void InstallMsmcCanisters()
    {
        ConfigureModelImporter(MsmcFbx);
        var prefabs = new List<string>();
        foreach (MsmcSite s in FindMsmcSites(SceneManager.GetActiveScene().GetRootGameObjects()))
        {
            SaccEntity e = s.Special.GetComponentInParent<SaccEntity>(true);
            string path = e != null ? PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(e.gameObject) : null;
            if (string.IsNullOrEmpty(path)) { Debug.LogWarning($"[ACO] MSMC 외형: '{(e != null ? e.name : s.Special.name)}'은 프리팹 기체가 아니라 건너뜁니다.", s.Special); continue; }
            if (!prefabs.Contains(path)) { prefabs.Add(path); }
        }
        foreach (string path in prefabs)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                int changed = 0;
                foreach (MsmcSite s in FindMsmcSites(new[] { root })) { if (FixMsmcSite(s)) { changed++; } }
                if (changed > 0)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    Debug.Log($"[ACO] MSMC 외형(캐니스터 2 · 셀 발사 지점 16)을 기체 프리팹에 넣었습니다: {path}");
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        if (InstallMsmcPreview()) { EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene()); }
    }

    private static bool FixMsmcSite(MsmcSite s)
    {
        ACO_DFUNC_Special special = s.Special;
        if (special.ModuleVisuals == null || special.ModuleVisuals.Length < special.Modules.Length)
        {
            var arr = new GameObject[special.Modules.Length];
            if (special.ModuleVisuals != null) { System.Array.Copy(special.ModuleVisuals, arr, special.ModuleVisuals.Length); }
            special.ModuleVisuals = arr;
        }
        GameObject mmpVis = s.MmpIndex >= 0 && s.MmpIndex < special.ModuleVisuals.Length ? special.ModuleVisuals[s.MmpIndex] : null;
        if (mmpVis == null) { Debug.LogWarning("[ACO] MSMC 외형: 같은 슬롯에 MMP 외형 묶음이 없어 자리를 정할 수 없습니다.", special); return false; }
        GameObject vis = special.ModuleVisuals[s.Index];
        bool created = false;
        if (vis == null)
        {
            Transform existing = mmpVis.transform.parent.Find(MsmcGroupName);
            created = existing == null;
            vis = existing != null ? existing.gameObject : new GameObject(MsmcGroupName);
        }
        var cans = BuildMsmcGroup(mmpVis.transform, vis, true);
        if (cans == null)
        {
            if (created) { Object.DestroyImmediate(vis); }   // 파일런이 없어 실패 — 빈 묶음을 씬에 남기지 않는다(2026-12-01 검토)
            return false;
        }
        special.ModuleVisuals[s.Index] = vis;
        s.Module.LaunchPoints = MsmcLaunchOrder(cans);
        ApplyMmpLaunch(s.Module);   // 셀 축으로 사출 · 탄은 셀 방향(대각 셀은 앞 · 아래 45°) · F-35B 레일에서도 · 사출 0.8초
        EditorUtility.SetDirty(special);
        EditorUtility.SetDirty(s.Module);
        return true;
    }

    /// MMP 묶음과 같은 자리 · 파일런으로 vis(MSMC 묶음)를 꾸민다 — 파일런마다 캐니스터 하나(본체 메시만). launchPoints면 셀 발사 지점도. 캐니스터 둘(실패면 null).
    private static List<MeshFilter> BuildMsmcGroup(Transform mmpVis, GameObject vis, bool launchPoints)
    {
        Transform mmpL = mmpVis.Find("Weapons/pyronout.L");
        Transform mmpR = mmpVis.Find("Weapons/pyronout.R");
        if (mmpL == null || mmpR == null) { Debug.LogWarning("[ACO] MSMC 외형: MMP 묶음에 Weapons/pyronout.L · R이 없습니다.", mmpVis); return null; }
        Transform g = vis.transform;
        g.SetParent(mmpVis.parent, false);
        g.localPosition = mmpVis.localPosition;
        g.localRotation = mmpVis.localRotation;
        g.localScale = mmpVis.localScale;
        vis.name = MsmcGroupName;
        vis.layer = mmpVis.gameObject.layer;
        vis.SetActive(mmpVis.gameObject.activeSelf);
        Transform weapons = Child(g, "Weapons", mmpL.parent);
        // MMP 묶음의 소리 · 애니메이터 등 다른 자식(장착 소리 Sounds)은 같은 이름으로 복사해 둔다(없을 때만)
        foreach (Transform c in mmpVis)
        {
            if (c.name == "Weapons" || g.Find(c.name) != null) { continue; }
            GameObject copy = Object.Instantiate(c.gameObject, g, false);
            copy.name = c.name;
        }
        Mesh mesh = FbxMesh(MsmcFbx, MsmcMeshName);
        Material mat = MsmcMaterial();
        var cans = new List<MeshFilter>();
        foreach (Transform src in new[] { mmpL, mmpR })
        {
            Transform pylon = Pylon(weapons, src);
            Transform can = pylon.Find(MsmcMeshName);
            if (can == null)
            {
                can = new GameObject(MsmcMeshName).transform;
                can.SetParent(pylon, false);
            }
            can.gameObject.layer = pylon.gameObject.layer;
            MeshFilter mf = can.GetComponent<MeshFilter>();
            if (mf == null) { mf = can.gameObject.AddComponent<MeshFilter>(); }
            mf.sharedMesh = mesh;
            MeshRenderer r = can.GetComponent<MeshRenderer>();
            if (r == null) { r = can.gameObject.AddComponent<MeshRenderer>(); }
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            FitMsmcUnderPylon(can, pylon, FindMesh(src, MmpMeshName));
            if (launchPoints)
            {
                for (int i = 0; i < MsmcLaunchPos.Length; i++)
                {
                    Transform t = can.Find(MsmcLaunchPrefix + i);
                    if (t == null)
                    {
                        t = new GameObject(MsmcLaunchPrefix + i).transform;
                        t.SetParent(can, false);
                    }
                    t.gameObject.layer = can.gameObject.layer;
                    t.localPosition = MsmcLaunchPos[i];
                    t.localRotation = MsmcLaunchRotation(i);
                    t.localScale = Vector3.one;
                }
            }
            cans.Add(mf);
        }
        return cans;
    }

    /// 캐니스터 축을 기체 축에 맞추고(앞 = 기체 앞), 윗면 걸이를 파일런 바닥에 MsmcPylonOverlap만큼 겹친다(높이).
    /// 앞뒤 · 좌우는 같은 파일런의 MMP 포드 가운데에 맞춘다(mmpPod — 없으면 걸이 가운데를 파일런 바닥 가운데에. 걸이 기준이면 파일런 앞으로 0.4m 나갔다).
    /// 기체 좌표로 재서 여러 번 불러도 같다.
    private static void FitMsmcUnderPylon(Transform can, Transform pylon, Transform mmpPod)
    {
        SaccEntity e = pylon.GetComponentInParent<SaccEntity>(true);
        Transform frame = e != null ? e.transform : FindVehicleFrame(pylon);
        can.rotation = frame.rotation;
        Vector3 ps = pylon.lossyScale, fs = frame.lossyScale;
        can.localScale = new Vector3(fs.x / Mathf.Max(ps.x, 1e-6f), fs.y / Mathf.Max(ps.y, 1e-6f), fs.z / Mathf.Max(ps.z, 1e-6f));
        can.position = pylon.position;
        MeshFilter pmf = pylon.GetComponent<MeshFilter>();
        MeshFilter cmf = can.GetComponent<MeshFilter>();
        if (pmf == null || pmf.sharedMesh == null || cmf == null || cmf.sharedMesh == null) { return; }
        Vector3 bottom = EdgeCenter(pmf, frame, false, out float pylonY);
        Vector3 top = EdgeCenter(cmf, frame, true, out float canY);
        Vector3 delta = new Vector3(bottom.x - top.x, pylonY + MsmcPylonOverlap - canY, bottom.z - top.z);
        MeshFilter podMf = mmpPod != null ? mmpPod.GetComponent<MeshFilter>() : null;
        if (podMf != null && podMf.sharedMesh != null)
        {
            Vector3 pc = FrameBounds(podMf, frame).center, cc = FrameBounds(cmf, frame).center;
            delta.x = pc.x - cc.x;
            delta.z = pc.z - cc.z;
        }
        can.position += frame.TransformVector(delta);
    }

    private static Bounds FrameBounds(MeshFilter mf, Transform frame)
    {
        Vector3[] v = mf.sharedMesh.vertices;
        var b = new Bounds(frame.InverseTransformPoint(mf.transform.TransformPoint(v[0])), Vector3.zero);
        for (int i = 1; i < v.Length; i++) { b.Encapsulate(frame.InverseTransformPoint(mf.transform.TransformPoint(v[i]))); }
        return b;
    }

    /// SaccEntity가 없는 기체(격납고 미리보기 — 씬 복사본): WeaponVis의 부모(기체 모델 루트)를 기체 좌표로 쓴다.
    private static Transform FindVehicleFrame(Transform t)
    {
        for (Transform p = t; p != null; p = p.parent)
        {
            if (p.name == "WeaponVis" && p.parent != null) { return p.parent; }
        }
        return t.root;
    }

    /// 격납고 미리보기 기체(PreviewRoot 아래 씬 복사본)의 WeaponVis/MSMC — 미리보기 MMP 묶음에서 만든다(발사 지점 없이). 바뀌었으면 true.
    private static bool InstallMsmcPreview()
    {
        bool changed = false;
        foreach (ACO_Loadout loadout in Object.FindObjectsOfType<ACO_Loadout>(true))
        {
            if (loadout.PreviewVisuals == null) { continue; }
            Transform wv = null;
            foreach (GameObject p in loadout.PreviewVisuals) { if (p != null && p.transform.parent != null) { wv = p.transform.parent; break; } }
            if (wv == null) { continue; }
            Transform mmp = wv.Find(MmpId);
            if (mmp == null) { Debug.LogWarning($"[ACO] MSMC 미리보기: '{wv.name}' 아래에 MMP 묶음이 없어 건너뜁니다.", wv); continue; }
            Transform existing = wv.Find(MsmcGroupName);
            GameObject vis = existing != null ? existing.gameObject : new GameObject(MsmcGroupName);
            bool built = false;
            try { built = BuildMsmcGroup(mmp, vis, false) != null; }
            catch (System.Exception e) { Debug.LogError("[ACO] MSMC 미리보기: " + e.Message, wv); }   // 모델이 없으면(FbxMesh 예외) 이 묶음만 건너뛴다
            if (built)
            {
                if (existing == null) { Undo.RegisterCreatedObjectUndo(vis, "ACO MSMC preview"); }   // 성공한 것만 되돌리기에 남긴다
                changed = true;
                Debug.Log($"[ACO] MSMC 미리보기 묶음을 만들었습니다: {wv.parent?.name}/{wv.name}/{MsmcGroupName}");
            }
            else if (existing == null) { Object.DestroyImmediate(vis); }   // 실패 — 빈(또는 반쯤 만든) 묶음을 남기지 않는다
        }
        return changed;
    }
}
