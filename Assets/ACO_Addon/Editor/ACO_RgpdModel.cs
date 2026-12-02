using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SaccFlightAndVehicles;
using ACO;

/// RGP-D(듀얼 레일건 — 프레스티지 ★1, 2026-11-26) 외형: 가운데 파일런(pyronout) 양쪽에 레일건 포드, 바깥 작은 파일런(pyron.short) 양쪽에 축전기 포드.
///  - 기체 프리팹의 특수무장 슬롯에서 RGP 외형 묶음(WeaponVis/RGP)과 같은 자리 · 같은 구조로 WeaponVis/RGPD를 만든다(파일런 모델은 메시 · 재질만 복사 — 도장 사본 그대로).
///    바깥 작은 파일런은 같은 WeaponVis의 다른 묶음(pyron.short.L/R)에서 메시 · 월드 자리를 가져온다. 슬롯의 ModuleVisuals[RGPD]에 묶음을 넣는다.
///  - 레일건 포드마다 포구 RGP_Muzzle(RGP와 같은 자리) · 섬광 RGP_Flash. 모듈 LaunchPoints = [왼쪽, 오른쪽](슬롯 0 · 1이 번갈아), LaunchFlashes도 같은 순서.
///    발사음은 오른쪽 포구 AudioSource 하나(두 포구 거리 약 7m — 따로 둘 만큼 차이가 없다).
///  - Setup Check [고치기](InstallRgpdPods). 기체가 프리팹이면 프리팹 파일을 고친다.
public static partial class ACO_PrefabBuilder
{
    public const string RgpdId = "RGPD";
    private const string RgpdGroupName = "RGPD";

    private struct RgpdSite
    {
        public ACO_DFUNC_Special Special;
        public ACO_DFUNC_Missile Module;
        public int Index;
        public int RgpIndex;
    }

    private static List<RgpdSite> FindRgpdSites(GameObject[] roots)
    {
        var sites = new List<RgpdSite>();
        foreach (GameObject root in roots)
        {
            foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                if (special.ModuleIds == null || special.Modules == null) { continue; }
                int k = System.Array.IndexOf(special.ModuleIds, RgpdId);
                if (k < 0 || k >= special.Modules.Length) { continue; }
                var module = special.Modules[k] as ACO_DFUNC_Missile;
                if (module == null) { continue; }
                sites.Add(new RgpdSite { Special = special, Module = module, Index = k, RgpIndex = System.Array.IndexOf(special.ModuleIds, RgpId) });
            }
        }
        return sites;
    }

    private static bool RgpdSiteOk(RgpdSite s)
    {
        GameObject vis = s.Special.ModuleVisuals != null && s.Index < s.Special.ModuleVisuals.Length ? s.Special.ModuleVisuals[s.Index] : null;
        if (vis == null) { return false; }
        if (s.Module.LaunchPoints == null || s.Module.LaunchPoints.Length != 2 || s.Module.LaunchPoints[0] == null || s.Module.LaunchPoints[1] == null) { return false; }
        if (s.Module.LaunchFlashes == null || s.Module.LaunchFlashes.Length != 2 || s.Module.LaunchSound == null) { return false; }
        int rails = 0, caps = 0;
        foreach (MeshFilter mf in vis.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) { continue; }
            if (mf.sharedMesh.name == RgpRailMesh) { rails++; }
            if (mf.sharedMesh.name == RgpCapMesh) { caps++; }
            MeshRenderer r = mf.GetComponent<MeshRenderer>();
            if (r != null && r.sharedMaterial == null) { return false; }
        }
        return rails == 2 && caps == 2;
    }

    /// 셋업 검사: 포드 외형 · 포구가 아직 없는 RGP-D 모듈 수(씬).
    public static int RgpdPodsMissing()
    {
        int n = 0;
        foreach (RgpdSite s in FindRgpdSites(SceneManager.GetActiveScene().GetRootGameObjects())) { if (!RgpdSiteOk(s)) { n++; } }
        return n;
    }

    /// [고치기]: 기체 프리팹마다 RGP-D 외형 묶음(레일건 2 · 축전기 2) · 포구 둘을 넣는다.
    public static void InstallRgpdPods()
    {
        ConfigureModelImporter(RgpRailFbx);
        ConfigureModelImporter(RgpCapFbx);
        var prefabs = new List<string>();
        foreach (RgpdSite s in FindRgpdSites(SceneManager.GetActiveScene().GetRootGameObjects()))
        {
            SaccEntity e = s.Special.GetComponentInParent<SaccEntity>(true);
            string path = e != null ? PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(e.gameObject) : null;
            if (string.IsNullOrEmpty(path)) { Debug.LogWarning($"[ACO] RGP-D 외형: '{(e != null ? e.name : s.Special.name)}'은 프리팹 기체가 아니라 건너뜁니다.", s.Special); continue; }
            if (!prefabs.Contains(path)) { prefabs.Add(path); }
        }
        foreach (string path in prefabs)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                int changed = 0;
                foreach (RgpdSite s in FindRgpdSites(new[] { root })) { if (FixRgpdSite(s)) { changed++; } }
                if (changed > 0)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    Debug.Log($"[ACO] RGP-D 외형(레일건 2 · 축전기 2 · 포구 둘)을 기체 프리팹에 넣었습니다: {path}");
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }

    private static bool FixRgpdSite(RgpdSite s)
    {
        ACO_DFUNC_Special special = s.Special;
        if (special.ModuleVisuals == null || special.ModuleVisuals.Length < special.Modules.Length)
        {
            var arr = new GameObject[special.Modules.Length];
            if (special.ModuleVisuals != null) { System.Array.Copy(special.ModuleVisuals, arr, special.ModuleVisuals.Length); }
            special.ModuleVisuals = arr;
        }
        GameObject rgpVis = s.RgpIndex >= 0 && s.RgpIndex < special.ModuleVisuals.Length ? special.ModuleVisuals[s.RgpIndex] : null;
        if (rgpVis == null) { Debug.LogWarning("[ACO] RGP-D 외형: 같은 슬롯에 RGP 외형 묶음이 없어 자리를 정할 수 없습니다.", special); return false; }
        Transform rgpL = rgpVis.transform.Find("Weapons/pyronout.L");
        Transform rgpR = rgpVis.transform.Find("Weapons/pyronout.R");
        if (rgpL == null || rgpR == null) { Debug.LogWarning("[ACO] RGP-D 외형: RGP 묶음에 Weapons/pyronout.L · R이 없습니다.", rgpVis); return false; }
        // 바깥 작은 파일런: 같은 WeaponVis의 다른 묶음에서(메시가 있는 것)
        Transform shortL = FindPylon(rgpVis.transform.parent, "pyron.short.L");
        Transform shortR = FindPylon(rgpVis.transform.parent, "pyron.short.R");
        if (shortL == null || shortR == null) { Debug.LogWarning("[ACO] RGP-D 외형: 바깥 작은 파일런(pyron.short.L · R) 모델을 찾지 못했습니다.", rgpVis); return false; }

        GameObject vis = special.ModuleVisuals[s.Index];
        if (vis == null)
        {
            Transform existing = rgpVis.transform.parent.Find(RgpdGroupName);
            vis = existing != null ? existing.gameObject : new GameObject(RgpdGroupName);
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
        Transform outerL = PylonAt(weapons, shortL);
        Transform outerR = PylonAt(weapons, shortR);

        GameObject railL = PodModel(pylonL, RgpRailFbx, RgpRailMesh);
        GameObject railR = PodModel(pylonR, RgpRailFbx, RgpRailMesh);
        FitUnderPylon(PodModel(outerL, RgpCapFbx, RgpCapMesh), outerL);
        FitUnderPylon(PodModel(outerR, RgpCapFbx, RgpCapMesh), outerR);
        foreach (MeshRenderer r in vis.GetComponentsInChildren<MeshRenderer>(true))
        {
            MeshFilter mf = r.GetComponent<MeshFilter>();
            string mesh = mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "";
            if (!mesh.StartsWith("ACO_RGP_")) { continue; }
            Material m = RgpMaterialFor(mesh);
            if (m != null) { r.sharedMaterial = m; }
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }

        Transform muzzleL = RgpdMuzzle(railL);
        Transform muzzleR = RgpdMuzzle(railR);
        if (muzzleL == null || muzzleR == null) { Debug.LogWarning("[ACO] RGP-D 외형: 레일건 포드 FBX에 몸통 메시가 없습니다 — Tools/aco_rgp_pod.py를 확인하세요.", vis); return false; }
        ParticleSystem flashL = ACO_FxBuilder.BuildRailMuzzleFlash(muzzleL);
        ParticleSystem flashR = ACO_FxBuilder.BuildRailMuzzleFlash(muzzleR);
        AudioSource audio = muzzleR.GetComponent<AudioSource>();
        if (audio == null) { audio = muzzleR.gameObject.AddComponent<AudioSource>(); }
        audio.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(RgpFireClip);
        audio.playOnAwake = false;
        audio.loop = false;
        audio.spatialBlend = 1f;
        audio.rolloffMode = AudioRolloffMode.Logarithmic;
        audio.minDistance = 40f;
        audio.maxDistance = 4000f;
        audio.dopplerLevel = 0f;
        audio.volume = 1f;

        special.ModuleVisuals[s.Index] = vis;
        s.Module.LaunchPoints = new[] { muzzleL, muzzleR };
        s.Module.LaunchFlashes = new[] { flashL, flashR };
        s.Module.LaunchFlash = flashR;
        s.Module.LaunchSound = audio;
        EditorUtility.SetDirty(special);
        EditorUtility.SetDirty(s.Module);
        return true;
    }

    /// 축전기 포드 FBX는 가운데 파일런(pyronout) 기준으로 만들어져, 작은 파일런(pyron.short — 더 짧고 바닥이 0.11m 높다)에 그대로 달면
    /// 8cm 떠 있고 0.6m 앞으로 나간다. 포드 윗면 걸이(맨 위 2cm 면)를 파일런 바닥(맨 아래 2cm 면) 가운데에 맞추고 RGP처럼 0.028m 겹친다.
    /// 기체 좌표(SaccEntity 또는 프리팹 루트)로 재서 기체가 돌아 있어도 맞다. 매번 0에서 다시 맞추므로 여러 번 불러도 같다.
    private const float CapPylonOverlap = 0.028f;

    private static void FitUnderPylon(GameObject pod, Transform pylon)
    {
        if (pod == null || pylon == null) { return; }
        pod.transform.localPosition = Vector3.zero;
        MeshFilter pmf = pylon.GetComponent<MeshFilter>();
        Transform body = FindMesh(pod.transform, RgpCapMesh);
        MeshFilter cmf = body != null ? body.GetComponent<MeshFilter>() : null;
        if (pmf == null || pmf.sharedMesh == null || cmf == null || cmf.sharedMesh == null) { return; }
        SaccEntity e = pylon.GetComponentInParent<SaccEntity>(true);
        Transform frame = e != null ? e.transform : pylon.root;
        Vector3 bottom = EdgeCenter(pmf, frame, false, out float pylonY);
        Vector3 top = EdgeCenter(cmf, frame, true, out float capY);
        Vector3 delta = new Vector3(bottom.x - top.x, pylonY + CapPylonOverlap - capY, bottom.z - top.z);
        pod.transform.position += frame.TransformVector(delta);
    }

    /// 메시의 맨 아래(또는 맨 위) 2cm 안 꼭짓점들의 가운데(기체 좌표 x · z)와 그 높이.
    private static Vector3 EdgeCenter(MeshFilter mf, Transform frame, bool top, out float edgeY)
    {
        Vector3[] v = mf.sharedMesh.vertices;
        var w = new Vector3[v.Length];
        edgeY = top ? float.MinValue : float.MaxValue;
        for (int i = 0; i < v.Length; i++)
        {
            w[i] = frame.InverseTransformPoint(mf.transform.TransformPoint(v[i]));
            edgeY = top ? Mathf.Max(edgeY, w[i].y) : Mathf.Min(edgeY, w[i].y);
        }
        Vector3 min = new Vector3(float.MaxValue, 0f, float.MaxValue), max = new Vector3(float.MinValue, 0f, float.MinValue);
        for (int i = 0; i < w.Length; i++)
        {
            if (Mathf.Abs(w[i].y - edgeY) > 0.02f) { continue; }
            min = Vector3.Min(min, w[i]);
            max = Vector3.Max(max, w[i]);
        }
        return new Vector3((min.x + max.x) * 0.5f, edgeY, (min.z + max.z) * 0.5f);
    }

    /// 레일건 포드 몸통 아래 포구(RGP와 같은 자리 · 방향).
    private static Transform RgpdMuzzle(GameObject rail)
    {
        Transform body = FindMesh(rail.transform, RgpRailMesh);
        if (body == null) { return null; }
        Transform muzzle = body.Find(RgpMuzzleName);
        if (muzzle == null)
        {
            muzzle = new GameObject(RgpMuzzleName).transform;
            muzzle.SetParent(body, false);
        }
        muzzle.gameObject.layer = body.gameObject.layer;
        muzzle.localPosition = RgpMuzzle;
        muzzle.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);   // 앞 = 포드 +y(기수), 위 = 포드 +z
        muzzle.localScale = Vector3.one;
        return muzzle;
    }

    /// WeaponVis 아래에서 이름이 같고 메시가 있는 파일런(첫 번째).
    private static Transform FindPylon(Transform weaponVis, string name)
    {
        foreach (MeshFilter mf in weaponVis.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.name == name && mf.sharedMesh != null) { return mf.transform; }
        }
        return null;
    }

    /// 파일런 모델 복사(메시 · 재질) — 부모가 다른 묶음에서 가져오므로 월드 자리 · 크기를 맞춘다.
    private static Transform PylonAt(Transform weapons, Transform like)
    {
        Transform t = weapons.Find(like.name);
        if (t == null)
        {
            t = new GameObject(like.name).transform;
            t.SetParent(weapons, false);
        }
        t.SetPositionAndRotation(like.position, like.rotation);
        Vector3 ls = like.lossyScale, ps = weapons.lossyScale;
        t.localScale = new Vector3(ls.x / Mathf.Max(ps.x, 1e-6f), ls.y / Mathf.Max(ps.y, 1e-6f), ls.z / Mathf.Max(ps.z, 1e-6f));
        t.gameObject.layer = like.gameObject.layer;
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
}
