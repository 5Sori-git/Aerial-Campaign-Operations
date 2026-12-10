using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SaccFlightAndVehicles;
using ACO;

/// TLP(전술 레이저 포드, 6-358) 외형: RGP와 같은 바깥 파일런 두 곳 — 오른쪽 레이저 발사 포드 Models/TLP/ACO_TLP_Emitter.fbx, 왼쪽 전원 · 냉각 포드 ACO_TLP_Power.fbx(Tools/aco_tlp_pod.py).
///  - 기체 프리팹의 특수무장 슬롯에서 RGP 외형 묶음(WeaponVis/RGP — 파일런 모델 pyronout.L/R 포함)과 같은 자리 · 같은 구조로 WeaponVis/TLP를 만들고(파일런 모델은 메시 · 재질만 복사),
///    파일런 아래 Transform 0에 포드 모델을 놓는다. 슬롯의 ModuleVisuals[TLP]에 그 묶음을 넣는다(TLP를 장착했을 때만 보인다).
///  - 렌즈 가운데에 발사 지점 TLP_Lens(빔 시작점 — 모듈 LaunchPoints)를 만들고, 렌즈 앞 발광판(_Fire)을 모듈 LaserGlow에 넣는다(빔이 켜진 동안만 켜진다).
///  - 재질: 몸통 = 두 포드가 같이 쓰는 알베도 한 장(ACO_TLP_Albedo 2048² → ACO_TLP_Body), 렌즈 = 어두운 유리, 충전 표시창 = 늘 켜진 빛, 발광판 = 밝은 빛.
///  - 빔 소리: 모듈 자식 LaserSound(Audio/SFX/ACO_TLP_Beam_Loop.wav — 고주파 팬 소리 + 거리 필터, 4초 루프)를 렌즈 자리에 두고 모듈 LaserSound에 넣는다.
///    외형 묶음이 아니라 모듈 아래라 쏜 뒤 무장을 바꿔도 5초 끝까지 들린다.
///  - Setup Check [고치기](InstallTlpPods)가 부른다. 기체가 프리팹이면 프리팹 파일을 고친다(씬 기체 인스턴스를 고치지 않는다).
public static partial class ACO_PrefabBuilder
{
    public const string TlpEmitterFbx = "Assets/ACO_Addon/Models/TLP/ACO_TLP_Emitter.fbx";
    public const string TlpPowerFbx = "Assets/ACO_Addon/Models/TLP/ACO_TLP_Power.fbx";
    /// 두 포드가 같이 쓰는 텍스처 한 장(2048²).
    private const string TlpAlbedo = "Assets/ACO_Addon/Models/TLP/ACO_TLP_Albedo.png";
    private const string TlpEmitterMesh = "ACO_TLP_Emitter";
    private const string TlpPowerMesh = "ACO_TLP_Power";
    private const string TlpLensName = "TLP_Lens";
    private const string TlpGroupName = "TLP";
    public const string TlpId = "TLP";
    private const string TlpGeneratedDir = "Assets/ACO_Addon/Generated";
    /// 렌즈 가운데(발사 포드 로컬 — aco_tlp_pod.py가 찍는 LENS 줄과 같아야 한다).
    private static readonly Vector3 TlpLens = new Vector3(0f, 1.5818f, -0.64f);
    private static readonly Color TlpGlowColor = new Color(0.55f, 0.9f, 1f, 1f);
    private static readonly Color TlpFireColor = new Color(0.8f, 0.97f, 1f, 1f);
    private const string TlpSoundClip = "Assets/ACO_Addon/Audio/SFX/ACO_TLP_Beam_Loop.wav";
    private const string TlpSoundName = "LaserSound";

    // ───────────── 재질 ─────────────

    private static Material TlpMaterial(string name, System.Action<Material> init)
    {
        string path = $"{TlpGeneratedDir}/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Standard")) { name = name };
            init(m);
            AssetDatabase.CreateAsset(m, path);
        }
        return m;
    }

    private static Material TlpBodyMaterial(string name, string albedo)
    {
        var importer = AssetImporter.GetAtPath(albedo) as TextureImporter;
        if (importer != null && importer.maxTextureSize != 2048)
        {
            importer.maxTextureSize = 2048;
            importer.SaveAndReimport();
        }
        Material m = TlpMaterial(name, x => { x.SetColor("_Color", Color.white); x.SetFloat("_Metallic", 0.15f); x.SetFloat("_Glossiness", 0.5f); });
        if (m.GetTexture("_MainTex") == null)
        {
            m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(albedo));
            EditorUtility.SetDirty(m);
        }
        return m;
    }

    private static Material TlpGlowMaterial(string name, Color c, float emission)
    {
        return TlpMaterial(name, x =>
        {
            x.SetColor("_Color", c);
            x.SetFloat("_Metallic", 0f);
            x.SetFloat("_Glossiness", 0.6f);
            x.EnableKeyword("_EMISSION");
            x.SetColor("_EmissionColor", c * emission);
            x.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        });
    }

    /// 메시 이름으로 TLP 렌더러 재질. TLP 메시가 아니면 null.
    private static Material TlpMaterialFor(string mesh)
    {
        if (mesh == null || !mesh.StartsWith("ACO_TLP_")) { return null; }
        if (mesh.EndsWith("_Fire")) { return TlpGlowMaterial("ACO_TLP_Fire", TlpFireColor, 6f); }
        if (mesh.Contains("_Bar")) { return TlpGlowMaterial("ACO_TLP_Glow", TlpGlowColor, 2.5f); }
        if (mesh.EndsWith("_Lens"))
        {
            return TlpMaterial("ACO_TLP_Lens", x =>
            {
                x.SetColor("_Color", new Color(0.05f, 0.13f, 0.16f, 1f));
                x.SetFloat("_Metallic", 0.6f);
                x.SetFloat("_Glossiness", 0.95f);
            });
        }
        if (mesh == TlpEmitterMesh || mesh == TlpPowerMesh) { return TlpBodyMaterial("ACO_TLP_Body", TlpAlbedo); }
        return null;
    }

    // ───────────── 설치 ─────────────

    private struct TlpSite
    {
        public ACO_DFUNC_Special Special;
        public ACO_DFUNC_Missile Module;
        public int Index;
        public int RgpIndex;
    }

    private static List<TlpSite> FindTlpSites(GameObject[] roots)
    {
        var sites = new List<TlpSite>();
        foreach (GameObject root in roots)
        {
            foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                if (special.ModuleIds == null || special.Modules == null) { continue; }
                int k = System.Array.IndexOf(special.ModuleIds, TlpId);
                if (k < 0 || k >= special.Modules.Length) { continue; }
                var module = special.Modules[k] as ACO_DFUNC_Missile;
                if (module == null) { continue; }
                sites.Add(new TlpSite { Special = special, Module = module, Index = k, RgpIndex = System.Array.IndexOf(special.ModuleIds, RgpId) });
            }
        }
        return sites;
    }

    private static bool TlpSiteOk(TlpSite s)
    {
        GameObject vis = s.Special.ModuleVisuals != null && s.Index < s.Special.ModuleVisuals.Length ? s.Special.ModuleVisuals[s.Index] : null;
        if (vis == null) { return false; }
        if (s.Module.LaunchPoints == null || s.Module.LaunchPoints.Length != 1 || s.Module.LaunchPoints[0] == null || s.Module.LaunchPoints[0].name != TlpLensName) { return false; }
        if (s.Module.LaserGlow == null) { return false; }
        AudioSource snd = s.Module.LaserSound;
        if (snd == null || snd.clip == null || !snd.loop || !snd.transform.IsChildOf(s.Module.transform)) { return false; }
        foreach (MeshRenderer r in vis.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (r.sharedMaterial == null) { return false; }
            // 몸통은 두 포드 공용 재질(텍스처 한 장 — 예전 포드별 재질이면 다시 맞춘다)
            MeshFilter mf = r.GetComponent<MeshFilter>();
            string mesh = mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "";
            if ((mesh == TlpEmitterMesh || mesh == TlpPowerMesh) && r.sharedMaterial.name != "ACO_TLP_Body") { return false; }
        }
        return true;
    }

    /// 셋업 검사: 포드 외형 · 렌즈 발사 지점 · 발광판이 아직 없는 TLP 모듈 수(씬).
    public static int TlpPodsMissing()
    {
        int n = 0;
        foreach (TlpSite s in FindTlpSites(SceneManager.GetActiveScene().GetRootGameObjects())) { if (!TlpSiteOk(s)) { n++; } }
        return n;
    }

    /// [고치기]: 기체 프리팹마다 TLP 외형 묶음 · 렌즈 발사 지점 · 발광판을 넣는다.
    public static void InstallTlpPods()
    {
        ConfigureModelImporter(TlpEmitterFbx);
        ConfigureModelImporter(TlpPowerFbx);
        var prefabs = new List<string>();
        foreach (TlpSite s in FindTlpSites(SceneManager.GetActiveScene().GetRootGameObjects()))
        {
            SaccEntity e = s.Special.GetComponentInParent<SaccEntity>(true);
            string path = e != null ? PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(e.gameObject) : null;
            if (string.IsNullOrEmpty(path)) { Debug.LogWarning($"[ACO] TLP 외형: '{(e != null ? e.name : s.Special.name)}'은 프리팹 기체가 아니라 건너뜁니다.", s.Special); continue; }
            if (!prefabs.Contains(path)) { prefabs.Add(path); }
        }
        foreach (string path in prefabs)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                int changed = 0;
                foreach (TlpSite s in FindTlpSites(new[] { root })) { if (FixTlpSite(s)) { changed++; } }
                if (changed > 0)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    Debug.Log($"[ACO] TLP 외형(포드 둘 · 렌즈 발사 지점 · 발광판)을 기체 프리팹에 넣었습니다: {path}");
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }

    private static bool FixTlpSite(TlpSite s)
    {
        ACO_DFUNC_Special special = s.Special;
        if (special.ModuleVisuals == null || special.ModuleVisuals.Length < special.Modules.Length)
        {
            var arr = new GameObject[special.Modules.Length];
            if (special.ModuleVisuals != null) { System.Array.Copy(special.ModuleVisuals, arr, special.ModuleVisuals.Length); }
            special.ModuleVisuals = arr;
        }
        GameObject rgpVis = s.RgpIndex >= 0 && s.RgpIndex < special.ModuleVisuals.Length ? special.ModuleVisuals[s.RgpIndex] : null;
        if (rgpVis == null) { Debug.LogWarning("[ACO] TLP 외형: 같은 슬롯에 RGP 외형 묶음이 없어 자리를 정할 수 없습니다.", special); return false; }
        Transform rgpL = rgpVis.transform.Find("Weapons/pyronout.L");
        Transform rgpR = rgpVis.transform.Find("Weapons/pyronout.R");
        if (rgpL == null || rgpR == null) { Debug.LogWarning("[ACO] TLP 외형: RGP 묶음에 Weapons/pyronout.L · R이 없습니다.", rgpVis); return false; }

        // 묶음: RGP와 같은 부모 · 같은 자리. 이미 있으면 다시 맞춘다
        GameObject vis = special.ModuleVisuals[s.Index];
        if (vis == null)
        {
            Transform existing = rgpVis.transform.parent.Find(TlpGroupName);
            vis = existing != null ? existing.gameObject : new GameObject(TlpGroupName);
        }
        Transform g = vis.transform;
        g.SetParent(rgpVis.transform.parent, false);
        g.localPosition = rgpVis.transform.localPosition;
        g.localRotation = rgpVis.transform.localRotation;
        g.localScale = rgpVis.transform.localScale;
        vis.layer = rgpVis.layer;
        vis.SetActive(rgpVis.activeSelf);
        Transform weapons = Child(g, "Weapons", rgpL.parent);
        Transform pylonL = Pylon(weapons, rgpL);
        Transform pylonR = Pylon(weapons, rgpR);

        GameObject emitter = PodModel(pylonR, TlpEmitterFbx, TlpEmitterMesh);
        PodModel(pylonL, TlpPowerFbx, TlpPowerMesh);
        foreach (MeshRenderer r in vis.GetComponentsInChildren<MeshRenderer>(true))
        {
            MeshFilter mf = r.GetComponent<MeshFilter>();
            Material m = mf != null && mf.sharedMesh != null ? TlpMaterialFor(mf.sharedMesh.name) : null;
            if (m != null) { r.sharedMaterial = m; }
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }

        // 렌즈 발사 지점(발사 포드 몸통 메시 아래) · 발광판
        Transform body = FindMesh(emitter.transform, TlpEmitterMesh);
        Transform fire = FindMesh(emitter.transform, TlpEmitterMesh + "_Fire");
        if (body == null || fire == null) { Debug.LogWarning("[ACO] TLP 외형: 발사 포드 FBX에 몸통 · 발광판 메시가 없습니다 — Tools/aco_tlp_pod.py를 다시 실행하세요.", emitter); return false; }
        Transform lens = body.Find(TlpLensName);
        if (lens == null)
        {
            lens = new GameObject(TlpLensName).transform;
            lens.SetParent(body, false);
        }
        lens.gameObject.layer = body.gameObject.layer;
        lens.localPosition = TlpLens;
        lens.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);   // 앞 = 포드 +y(기수), 위 = 포드 +z
        lens.localScale = Vector3.one;
        fire.gameObject.SetActive(false);

        special.ModuleVisuals[s.Index] = vis;
        s.Module.LaunchPoints = new[] { lens };
        s.Module.LaserGlow = fire.gameObject;
        s.Module.LaserSound = TlpSound(s.Module.transform, lens);
        EditorUtility.SetDirty(special);
        EditorUtility.SetDirty(s.Module);
        return true;
    }

    /// 빔 소리(모듈 자식, 렌즈 자리): 고주파 팬 루프 — 빔이 켜지면 Play, 꺼지면 Stop(ACO_DFUNC_Missile). 3D, 조종석에선 최대 음량, 1.5km까지 줄어든다.
    private static AudioSource TlpSound(Transform module, Transform lens)
    {
        Transform t = module.Find(TlpSoundName);
        if (t == null)
        {
            t = new GameObject(TlpSoundName).transform;
            t.SetParent(module, false);
        }
        t.position = lens.position;
        t.gameObject.layer = module.gameObject.layer;
        AudioSource a = t.GetComponent<AudioSource>();
        if (a == null) { a = t.gameObject.AddComponent<AudioSource>(); }
        // 루프 이음매가 튀지 않게 ADPCM(Vorbis는 루프 끝에 짧은 틈이 생길 수 있다), 3D 소리라 모노
        var imp = AssetImporter.GetAtPath(TlpSoundClip) as AudioImporter;
        if (imp != null)
        {
            AudioImporterSampleSettings ss = imp.defaultSampleSettings;
            if (ss.compressionFormat != AudioCompressionFormat.ADPCM || !imp.forceToMono)
            {
                ss.compressionFormat = AudioCompressionFormat.ADPCM;
                ss.loadType = AudioClipLoadType.DecompressOnLoad;
                imp.defaultSampleSettings = ss;
                imp.forceToMono = true;
                imp.SaveAndReimport();
            }
        }
        a.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(TlpSoundClip);
        if (a.clip == null) { Debug.LogWarning($"[ACO] TLP 빔 소리: {TlpSoundClip}이 없습니다."); }
        a.playOnAwake = false;
        a.loop = true;
        a.volume = 0.8f;
        a.spatialBlend = 1f;
        a.dopplerLevel = 0f;
        a.rolloffMode = AudioRolloffMode.Linear;
        a.minDistance = 30f;
        a.maxDistance = 1500f;
        a.priority = 64;
        EditorUtility.SetDirty(a);
        return a;
    }

    private static Transform Child(Transform parent, string name, Transform like)
    {
        Transform t = parent.Find(name);
        if (t == null)
        {
            t = new GameObject(name).transform;
            t.SetParent(parent, false);
        }
        t.localPosition = like.localPosition;
        t.localRotation = like.localRotation;
        t.localScale = like.localScale;
        t.gameObject.layer = like.gameObject.layer;
        return t;
    }

    /// 파일런 모델 복사(메시 · 재질만 — RGP 포드는 따라오지 않는다).
    private static Transform Pylon(Transform weapons, Transform like)
    {
        Transform t = Child(weapons, like.name, like);
        MeshFilter src = like.GetComponent<MeshFilter>();
        MeshRenderer srcR = like.GetComponent<MeshRenderer>();
        if (src != null)
        {
            MeshFilter mf = t.GetComponent<MeshFilter>();
            if (mf == null) { mf = t.gameObject.AddComponent<MeshFilter>(); }
            mf.sharedMesh = src.sharedMesh;
        }
        if (srcR != null)
        {
            MeshRenderer r = t.GetComponent<MeshRenderer>();
            if (r == null) { r = t.gameObject.AddComponent<MeshRenderer>(); }
            r.sharedMaterials = srcR.sharedMaterials;
            r.shadowCastingMode = srcR.shadowCastingMode;
        }
        return t;
    }

    /// 파일런 아래 Transform 0에 포드 모델(FBX 프리팹 인스턴스). 이미 있으면 그대로.
    private static GameObject PodModel(Transform pylon, string fbx, string name)
    {
        Transform existing = pylon.Find(name);
        if (existing != null) { return existing.gameObject; }
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, pylon);
        go.name = name;
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) { t.gameObject.layer = pylon.gameObject.layer; }
        return go;
    }

    /// 파일런 아래 포드를 앞뒤로 민 자리(파일런 로컬 — +y = 기수). 포드 모델을 만들고(없으면) 자리를 맞춘다.
    private static GameObject PodModel(Transform pylon, string fbx, string name, Vector3 offset)
    {
        GameObject go = PodModel(pylon, fbx, name);
        go.transform.localPosition = offset;
        return go;
    }

    /// 묶음 안 파일런 둘(pyronout.L · R) 아래 포드(name)가 모두 offset 자리에 있는가.
    private static bool PodOffsetsOk(Transform vis, string name, Vector3 offset)
    {
        int n = 0;
        foreach (Transform t in vis.GetComponentsInChildren<Transform>(true))
        {
            if (t.name != name || t.parent == null || !t.parent.name.StartsWith("pyronout.")) { continue; }
            if ((t.localPosition - offset).sqrMagnitude > 1e-6f) { return false; }
            n++;
        }
        return n > 0;
    }

    /// 묶음 안 파일런 아래 포드(name)를 offset 자리로. 옮긴 게 있으면 true.
    private static bool SetPodOffsets(Transform vis, string name, Vector3 offset)
    {
        bool changed = false;
        foreach (Transform t in vis.GetComponentsInChildren<Transform>(true))
        {
            if (t.name != name || t.parent == null || !t.parent.name.StartsWith("pyronout.")) { continue; }
            if ((t.localPosition - offset).sqrMagnitude <= 1e-6f) { continue; }
            Undo.RecordObject(t, "ACO pod offset");
            t.localPosition = offset;
            changed = true;
        }
        return changed;
    }

    private static Transform FindMesh(Transform root, string mesh)
    {
        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh != null && mf.sharedMesh.name == mesh) { return mf.transform; }
        }
        return null;
    }
}
