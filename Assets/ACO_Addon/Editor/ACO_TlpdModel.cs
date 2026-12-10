using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SaccFlightAndVehicles;
using ACO;

/// TLP-D(듀얼 전술 레이저 포드 — 프레스티지 ★3, 6-469) 외형: TLP와 같은 바깥 파일런 두 곳(RGP 자리)에 TLP 발사 포드(ACO_TLP_Emitter.fbx)를 하나씩.
///  - 기체 프리팹의 특수무장 슬롯에서 RGP 외형 묶음(WeaponVis/RGP)과 같은 자리 · 같은 구조로 WeaponVis/TLPD를 만든다(파일런 모델은 메시 · 재질만 복사).
///  - 포드마다 렌즈 발사 지점 TLP_Lens · 발광판(_Fire). 모듈 LaunchPoints = [왼쪽, 오른쪽] — 왼쪽 빔(LaserBeam) = 칸 0, 오른쪽 빔(LaserBeam2) = 칸 1.
///    LaserGlow = 왼쪽, LaserGlow2 = 오른쪽 발광판. 빔 소리는 오른쪽 렌즈 자리 하나(두 렌즈 거리 약 7m — 따로 둘 만큼 차이가 없다, RGP-D 발사음과 같다).
///  - 격납고 미리보기 기체(PreviewRoot 아래 씬 복사본)에도 WeaponVis/TLPD — 미리보기 TLP 묶음을 복사해 전원 포드를 발사 포드로 바꾼다(발사 지점 없이).
///  - Setup Check [고치기](InstallTlpdPods). 기체가 프리팹이면 프리팹 파일을 고친다. 그 뒤 기체 도장 [고치기] · F-35B 다시 설치 · Bake.
public static partial class ACO_PrefabBuilder
{
    public const string TlpdId = "TLPD";
    private const string TlpdGroupName = "TLPD";

    private static List<TlpSite> FindTlpdSites(GameObject[] roots)
    {
        var sites = new List<TlpSite>();
        foreach (GameObject root in roots)
        {
            foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                if (special.ModuleIds == null || special.Modules == null) { continue; }
                int k = System.Array.IndexOf(special.ModuleIds, TlpdId);
                if (k < 0 || k >= special.Modules.Length) { continue; }
                var module = special.Modules[k] as ACO_DFUNC_Missile;
                if (module == null) { continue; }
                sites.Add(new TlpSite { Special = special, Module = module, Index = k, RgpIndex = System.Array.IndexOf(special.ModuleIds, RgpId) });
            }
        }
        return sites;
    }

    private static bool TlpdSiteOk(TlpSite s)
    {
        GameObject vis = s.Special.ModuleVisuals != null && s.Index < s.Special.ModuleVisuals.Length ? s.Special.ModuleVisuals[s.Index] : null;
        if (vis == null) { return false; }
        ACO_DFUNC_Missile m = s.Module;
        if (m.LaunchPoints == null || m.LaunchPoints.Length != 2) { return false; }
        foreach (Transform p in m.LaunchPoints) { if (p == null || p.name != TlpLensName) { return false; } }
        if (m.LaserBeam == null || m.LaserBeam2 == null || m.LaserGlow == null || m.LaserGlow2 == null) { return false; }
        AudioSource snd = m.LaserSound;
        if (snd == null || snd.clip == null || !snd.loop || !snd.transform.IsChildOf(m.transform)) { return false; }
        int emitters = 0;
        foreach (MeshRenderer r in vis.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (r.sharedMaterial == null) { return false; }
            MeshFilter mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null && mf.sharedMesh.name == TlpEmitterMesh)
            {
                emitters++;
                if (r.sharedMaterial.name != "ACO_TLP_Body") { return false; }
            }
        }
        return emitters == 2;
    }

    /// 셋업 검사: 포드 외형 · 렌즈 발사 지점 둘 · 발광판 · 두 번째 빔이 아직 없는 TLP-D 모듈 수(씬).
    public static int TlpdPodsMissing()
    {
        int n = 0;
        foreach (TlpSite s in FindTlpdSites(SceneManager.GetActiveScene().GetRootGameObjects())) { if (!TlpdSiteOk(s)) { n++; } }
        return n;
    }

    /// [고치기]: 기체 프리팹마다 TLP-D 외형 묶음(발사 포드 둘) · 렌즈 발사 지점 둘 · 발광판 둘 · 두 번째 빔을 넣는다.
    public static void InstallTlpdPods()
    {
        ConfigureModelImporter(TlpEmitterFbx);
        var prefabs = new List<string>();
        foreach (TlpSite s in FindTlpdSites(SceneManager.GetActiveScene().GetRootGameObjects()))
        {
            SaccEntity e = s.Special.GetComponentInParent<SaccEntity>(true);
            string path = e != null ? PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(e.gameObject) : null;
            if (string.IsNullOrEmpty(path)) { Debug.LogWarning($"[ACO] TLP-D 외형: '{(e != null ? e.name : s.Special.name)}'은 프리팹 기체가 아니라 건너뜁니다.", s.Special); continue; }
            if (!prefabs.Contains(path)) { prefabs.Add(path); }
        }
        foreach (string path in prefabs)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                int changed = 0;
                foreach (TlpSite s in FindTlpdSites(new[] { root })) { if (FixTlpdSite(s)) { changed++; } }
                if (changed > 0)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    Debug.Log($"[ACO] TLP-D 외형(발사 포드 둘 · 렌즈 발사 지점 둘 · 발광판 둘)을 기체 프리팹에 넣었습니다: {path}");
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        if (InstallTlpdPreview()) { EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene()); }
    }

    /// 격납고 미리보기 기체의 WeaponVis/TLPD — 미리보기 TLP 묶음을 복사하고 왼쪽 전원 포드를 발사 포드로 바꾼다. 이미 있으면 그대로. 만들었으면 true.
    private static bool InstallTlpdPreview()
    {
        bool changed = false;
        var done = new HashSet<Transform>();
        foreach (ACO_Loadout loadout in Object.FindObjectsOfType<ACO_Loadout>(true))
        {
            if (loadout.PreviewVisuals == null) { continue; }
            Transform wv = null;
            foreach (GameObject p in loadout.PreviewVisuals) { if (p != null && p.transform.parent != null) { wv = p.transform.parent; break; } }
            if (wv == null || !done.Add(wv) || wv.Find(TlpdGroupName) != null) { continue; }
            Transform tlp = wv.Find(TlpId);
            if (tlp == null) { Debug.LogWarning($"[ACO] TLP-D 미리보기: '{wv.name}' 아래에 TLP 묶음이 없어 건너뜁니다.", wv); continue; }
            GameObject vis = Object.Instantiate(tlp.gameObject, wv);
            vis.name = TlpdGroupName;
            vis.transform.SetSiblingIndex(tlp.GetSiblingIndex() + 1);
            Transform power = null;
            foreach (MeshFilter mf in vis.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh != null && mf.sharedMesh.name == TlpPowerMesh) { power = mf.transform; break; }
            }
            // 전원 포드 FBX 인스턴스 뿌리(파일런 바로 아래) → 지우고 같은 파일런에 발사 포드
            while (power != null && power.parent != null && power.parent.name != "pyronout.L" && power.parent.name != "pyronout.R") { power = power.parent; }
            if (power == null || power.parent == null) { Debug.LogWarning("[ACO] TLP-D 미리보기: 복사한 묶음에서 전원 포드를 찾지 못했습니다.", vis); Object.DestroyImmediate(vis); continue; }
            Transform pylon = power.parent;
            Object.DestroyImmediate(power.gameObject);
            GameObject emitter = PodModel(pylon, TlpEmitterFbx, TlpEmitterMesh);
            foreach (MeshRenderer r in emitter.GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshFilter mf = r.GetComponent<MeshFilter>();
                Material mat = mf != null && mf.sharedMesh != null ? TlpMaterialFor(mf.sharedMesh.name) : null;
                if (mat != null) { r.sharedMaterial = mat; }
                if (mf != null && mf.sharedMesh != null && mf.sharedMesh.name.EndsWith("_Fire")) { r.gameObject.SetActive(false); }
            }
            Undo.RegisterCreatedObjectUndo(vis, "ACO TLP-D preview");
            changed = true;
            Debug.Log($"[ACO] TLP-D 미리보기 묶음을 만들었습니다: {wv.parent?.name}/{wv.name}/{TlpdGroupName}");
        }
        return changed;
    }

    private static bool FixTlpdSite(TlpSite s)
    {
        ACO_DFUNC_Special special = s.Special;
        if (special.ModuleVisuals == null || special.ModuleVisuals.Length < special.Modules.Length)
        {
            var arr = new GameObject[special.Modules.Length];
            if (special.ModuleVisuals != null) { System.Array.Copy(special.ModuleVisuals, arr, special.ModuleVisuals.Length); }
            special.ModuleVisuals = arr;
        }
        GameObject rgpVis = s.RgpIndex >= 0 && s.RgpIndex < special.ModuleVisuals.Length ? special.ModuleVisuals[s.RgpIndex] : null;
        if (rgpVis == null) { Debug.LogWarning("[ACO] TLP-D 외형: 같은 슬롯에 RGP 외형 묶음이 없어 자리를 정할 수 없습니다.", special); return false; }
        Transform rgpL = rgpVis.transform.Find("Weapons/pyronout.L");
        Transform rgpR = rgpVis.transform.Find("Weapons/pyronout.R");
        if (rgpL == null || rgpR == null) { Debug.LogWarning("[ACO] TLP-D 외형: RGP 묶음에 Weapons/pyronout.L · R이 없습니다.", rgpVis); return false; }

        GameObject vis = special.ModuleVisuals[s.Index];
        if (vis == null)
        {
            Transform existing = rgpVis.transform.parent.Find(TlpdGroupName);
            vis = existing != null ? existing.gameObject : new GameObject(TlpdGroupName);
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

        GameObject emitterL = PodModel(pylonL, TlpEmitterFbx, TlpEmitterMesh);
        GameObject emitterR = PodModel(pylonR, TlpEmitterFbx, TlpEmitterMesh);
        foreach (MeshRenderer r in vis.GetComponentsInChildren<MeshRenderer>(true))
        {
            MeshFilter mf = r.GetComponent<MeshFilter>();
            Material mat = mf != null && mf.sharedMesh != null ? TlpMaterialFor(mf.sharedMesh.name) : null;
            if (mat != null) { r.sharedMaterial = mat; }
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }

        Transform lensL = TlpdLens(emitterL, out GameObject fireL);
        Transform lensR = TlpdLens(emitterR, out GameObject fireR);
        if (lensL == null || lensR == null) { return false; }

        special.ModuleVisuals[s.Index] = vis;
        ACO_DFUNC_Missile m = s.Module;
        m.LaunchPoints = new[] { lensL, lensR };
        m.LaserGlow = fireL;
        m.LaserGlow2 = fireR;
        if (m.LaserBeam == null) { m.LaserBeam = ACO_SpecialWeaponCatalog.BuildLaserBeam(m.transform, m.ObstacleLayers.value); }
        if (m.LaserBeam2 == null) { m.LaserBeam2 = ACO_SpecialWeaponCatalog.BuildLaserBeam(m.transform, m.ObstacleLayers.value, "LaserBeam2"); }
        m.LaserSound = TlpSound(m.transform, lensR);
        EditorUtility.SetDirty(special);
        EditorUtility.SetDirty(m);
        return true;
    }

    /// 발사 포드 하나의 렌즈 발사 지점(몸통 메시 아래 TLP_Lens) · 발광판(꺼 둔다). TLP와 같은 자리 · 방향.
    private static Transform TlpdLens(GameObject emitter, out GameObject fire)
    {
        fire = null;
        Transform body = FindMesh(emitter.transform, TlpEmitterMesh);
        Transform f = FindMesh(emitter.transform, TlpEmitterMesh + "_Fire");
        if (body == null || f == null) { Debug.LogWarning("[ACO] TLP-D 외형: 발사 포드 FBX에 몸통 · 발광판 메시가 없습니다 — Tools/aco_tlp_pod.py를 다시 실행하세요.", emitter); return null; }
        Transform lens = body.Find(TlpLensName);
        if (lens == null)
        {
            lens = new GameObject(TlpLensName).transform;
            lens.SetParent(body, false);
        }
        lens.gameObject.layer = body.gameObject.layer;
        lens.localPosition = TlpLens;
        lens.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);
        lens.localScale = Vector3.one;
        f.gameObject.SetActive(false);
        fire = f.gameObject;
        return lens;
    }
}
