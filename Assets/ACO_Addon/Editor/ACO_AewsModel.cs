using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SaccFlightAndVehicles;
using ACO;

/// AEWS(발전형 전자전 시스템 — 프레스티지 ★4, 6-471) 외형: RGP와 같은 바깥 파일런 두 곳에 육각 전자전 포드(Models/AEWS/ACO_AEWS.fbx — Tools/aco_aews.py)를 하나씩.
///  - 기체 프리팹의 특수무장 슬롯에서 RGP 외형 묶음(WeaponVis/RGP)과 같은 자리 · 같은 구조로 WeaponVis/AEWS를 만든다(파일런 모델은 메시 · 재질만 복사).
///  - 포드마다 발광 띠(ACO_AEWS_Glow — 꺼 둔다). 모듈 AewsGlows = 기체 안의 모든 AEWS 발광 띠(E/F 묶음 + F-14 글러브 복사본) — 켜진 동안만 켠다(모든 화면).
///    F-35B는 내장 장비(ECM과 같이 — 2026-12-10 사용자 "내장으로")라 묶음 렌더러가 꺼져 있어 띠를 켜도 안 보인다.
///  - 발사 지점은 ECM처럼 기체 공용 지점 그대로(쏘는 것이 없다).
///  - 격납고 미리보기 기체(PreviewRoot 아래 씬 복사본)에도 WeaponVis/AEWS — 미리보기 RGP 묶음을 복사해 포드를 AEWS 포드로 바꾼다(띠는 꺼 둔 채).
///  - Setup Check [고치기](InstallAewsPods). 기체가 프리팹이면 프리팹 파일을 고친다. 그 뒤 기체 도장 [고치기] · F-35B · F-14 다시 설치 · Bake.
///    F-14 다시 설치가 띠를 복사하면 띠 목록이 달라져 다시 [고치기]가 뜬다(목록만 다시 모은다).
public static partial class ACO_PrefabBuilder
{
    public const string AewsId = "AEWS";
    private const string AewsGroupName = "AEWS";
    public const string AewsFbx = "Assets/ACO_Addon/Models/AEWS/ACO_AEWS.fbx";
    private const string AewsAlbedo = "Assets/ACO_Addon/Models/AEWS/ACO_AEWS_Albedo.png";
    private const string AewsMesh = "ACO_AEWS";
    private const string AewsGlowMesh = "ACO_AEWS_Glow";
    /// 파일런 아래 포드 자리(파일런 로컬 — 2026-12-10 사용자 "GPOD와 같이 뒤로" — 0.6 m 뒤로. 고리는 파일런 안에 묻혀도 된다. 이어서 "위로 붙여" — 몸통 윗면 −0.40 → −0.32로 0.08 m 올림)
    private static readonly Vector3 AewsPodOffset = new Vector3(0f, -0.6f, 0.08f);
    private static readonly Color AewsGlowColor = new Color(0.35f, 0.8f, 1f, 1f);

    private static List<TlpSite> FindAewsSites(GameObject[] roots)
    {
        var sites = new List<TlpSite>();
        foreach (GameObject root in roots)
        {
            foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                if (special.ModuleIds == null || special.Modules == null) { continue; }
                int k = System.Array.IndexOf(special.ModuleIds, AewsId);
                if (k < 0 || k >= special.Modules.Length) { continue; }
                var module = special.Modules[k] as ACO_DFUNC_Missile;
                if (module == null) { continue; }
                sites.Add(new TlpSite { Special = special, Module = module, Index = k, RgpIndex = System.Array.IndexOf(special.ModuleIds, RgpId) });
            }
        }
        return sites;
    }

    /// 기체(SaccEntity) 안의 모든 AEWS 발광 띠 — 미리보기 기체는 씬 다른 곳이라 들어오지 않는다.
    private static List<GameObject> AewsGlowsIn(ACO_DFUNC_Special special)
    {
        var list = new List<GameObject>();
        SaccEntity e = special.GetComponentInParent<SaccEntity>(true);
        Transform root = e != null ? e.transform : special.transform.root;
        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh != null && mf.sharedMesh.name == AewsGlowMesh) { list.Add(mf.gameObject); }
        }
        return list;
    }

    private static bool AewsSiteOk(TlpSite s)
    {
        GameObject vis = s.Special.ModuleVisuals != null && s.Index < s.Special.ModuleVisuals.Length ? s.Special.ModuleVisuals[s.Index] : null;
        if (vis == null) { return false; }
        ACO_DFUNC_Missile m = s.Module;
        if (!m.EcmMode || !m.AewsMode) { return false; }
        int pods = 0;
        foreach (MeshRenderer r in vis.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (r.sharedMaterial == null) { return false; }
            MeshFilter mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null && mf.sharedMesh.name == AewsMesh) { pods++; }
        }
        if (pods != 2 || !PodOffsetsOk(vis.transform, AewsMesh, AewsPodOffset)) { return false; }
        List<GameObject> glows = AewsGlowsIn(s.Special);
        if (glows.Count < 2 || m.AewsGlows == null || m.AewsGlows.Length != glows.Count) { return false; }
        foreach (GameObject g in m.AewsGlows) { if (g == null || !glows.Contains(g)) { return false; } }
        return true;
    }

    /// 셋업 검사: 포드 외형 · 발광 띠 목록이 아직 없는(또는 어긋난) AEWS 모듈 수(씬).
    public static int AewsPodsMissing()
    {
        int n = 0;
        foreach (TlpSite s in FindAewsSites(SceneManager.GetActiveScene().GetRootGameObjects())) { if (!AewsSiteOk(s)) { n++; } }
        return n;
    }

    /// 격납고 미리보기 기체에 AEWS 묶음이 없는가.
    public static bool AewsPreviewMissing()
    {
        foreach (Transform wv in PreviewWeaponVis()) { Transform g = wv.Find(AewsGroupName); if (g == null || !PodOffsetsOk(g, AewsMesh, AewsPodOffset)) { return true; } }
        return false;
    }

    /// [고치기]: 기체 프리팹마다 AEWS 외형 묶음(포드 둘) · 발광 띠 목록을 넣고, 격납고 미리보기 기체에도 포드를 단다.
    public static void InstallAewsPods()
    {
        ConfigureModelImporter(AewsFbx);
        var prefabs = new List<string>();
        foreach (TlpSite s in FindAewsSites(SceneManager.GetActiveScene().GetRootGameObjects()))
        {
            SaccEntity e = s.Special.GetComponentInParent<SaccEntity>(true);
            string path = e != null ? PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(e.gameObject) : null;
            if (string.IsNullOrEmpty(path)) { Debug.LogWarning($"[ACO] AEWS 외형: '{(e != null ? e.name : s.Special.name)}'은 프리팹 기체가 아니라 건너뜁니다.", s.Special); continue; }
            if (!prefabs.Contains(path)) { prefabs.Add(path); }
        }
        foreach (string path in prefabs)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                int changed = 0;
                foreach (TlpSite s in FindAewsSites(new[] { root })) { if (FixAewsSite(s)) { changed++; } }
                if (changed > 0)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    Debug.Log($"[ACO] AEWS 외형(포드 둘 · 발광 띠)을 기체 프리팹에 넣었습니다: {path}");
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        if (InstallAewsPreview()) { EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene()); }
    }

    private static void AewsPaint(GameObject vis)
    {
        Material body = TlpBodyMaterial("ACO_AEWS_Body", AewsAlbedo);
        Material glow = TlpGlowMaterial("ACO_AEWS_Glow", AewsGlowColor, 1.4f);
        foreach (MeshRenderer r in vis.GetComponentsInChildren<MeshRenderer>(true))
        {
            MeshFilter mf = r.GetComponent<MeshFilter>();
            string mesh = mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "";
            if (mesh == AewsMesh) { r.sharedMaterial = body; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; }
            else if (mesh == AewsGlowMesh)
            {
                r.sharedMaterial = glow;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.gameObject.SetActive(false);   // 켜진 동안만(모듈이 켠다)
            }
        }
    }

    private static bool FixAewsSite(TlpSite s)
    {
        ACO_DFUNC_Special special = s.Special;
        ACO_DFUNC_Missile m = s.Module;
        if (special.ModuleVisuals == null || special.ModuleVisuals.Length < special.Modules.Length)
        {
            var arr = new GameObject[special.Modules.Length];
            if (special.ModuleVisuals != null) { System.Array.Copy(special.ModuleVisuals, arr, special.ModuleVisuals.Length); }
            special.ModuleVisuals = arr;
        }
        GameObject vis = special.ModuleVisuals[s.Index];
        bool podsOk = false;
        if (vis != null)
        {
            int pods = vis.GetComponentsInChildren<MeshFilter>(true).Count(mf => mf.sharedMesh != null && mf.sharedMesh.name == AewsMesh);
            podsOk = pods == 2;
        }
        if (!podsOk)
        {
            GameObject rgpVis = s.RgpIndex >= 0 && s.RgpIndex < special.ModuleVisuals.Length ? special.ModuleVisuals[s.RgpIndex] : null;
            if (rgpVis == null) { Debug.LogWarning("[ACO] AEWS 외형: 같은 슬롯에 RGP 외형 묶음이 없어 자리를 정할 수 없습니다.", special); return false; }
            Transform rgpL = rgpVis.transform.Find("Weapons/pyronout.L");
            Transform rgpR = rgpVis.transform.Find("Weapons/pyronout.R");
            if (rgpL == null || rgpR == null) { Debug.LogWarning("[ACO] AEWS 외형: RGP 묶음에 Weapons/pyronout.L · R이 없습니다.", rgpVis); return false; }
            if (vis == null)
            {
                Transform existing = rgpVis.transform.parent.Find(AewsGroupName);
                vis = existing != null ? existing.gameObject : new GameObject(AewsGroupName);
            }
            Transform g = vis.transform;
            g.SetParent(rgpVis.transform.parent, false);
            g.localPosition = rgpVis.transform.localPosition;
            g.localRotation = rgpVis.transform.localRotation;
            g.localScale = rgpVis.transform.localScale;
            vis.layer = rgpVis.layer;
            vis.SetActive(rgpVis.activeSelf);
            Transform weapons = Child(g, "Weapons", rgpL.parent);
            PodModel(Pylon(weapons, rgpL), AewsFbx, AewsMesh, AewsPodOffset);
            PodModel(Pylon(weapons, rgpR), AewsFbx, AewsMesh, AewsPodOffset);
            AewsPaint(vis);
            special.ModuleVisuals[s.Index] = vis;
        }
        else { SetPodOffsets(vis.transform, AewsMesh, AewsPodOffset); }
        List<GameObject> glows = AewsGlowsIn(special);
        if (glows.Count < 2) { Debug.LogWarning("[ACO] AEWS 외형: 포드 FBX에 발광 띠(ACO_AEWS_Glow)가 없습니다 — Tools/aco_aews.py를 다시 실행하세요.", vis); }
        m.EcmMode = true;
        m.AewsMode = true;
        m.AewsGlows = glows.ToArray();
        EditorUtility.SetDirty(special);
        EditorUtility.SetDirty(m);
        return true;
    }

    /// 격납고 미리보기 기체의 WeaponVis/AEWS — 미리보기 RGP 묶음을 복사하고 파일런 아래 포드를 AEWS 포드로 바꾼다(띠는 꺼 둔 채). 이미 있으면 그대로. 만들었으면 true.
    private static bool InstallAewsPreview()
    {
        bool changed = false;
        foreach (Transform wv in PreviewWeaponVis())
        {
            Transform have = wv.Find(AewsGroupName);
            if (have != null) { if (SetPodOffsets(have, AewsMesh, AewsPodOffset)) { changed = true; } continue; }
            Transform rgp = wv.Find(RgpId);
            if (rgp == null) { Debug.LogWarning($"[ACO] AEWS 미리보기: '{wv.name}' 아래에 RGP 묶음이 없어 건너뜁니다.", wv); continue; }
            GameObject vis = Object.Instantiate(rgp.gameObject, wv);
            vis.name = AewsGroupName;
            vis.transform.SetSiblingIndex(rgp.GetSiblingIndex() + 1);
            int pods = 0;
            foreach (string pyl in new[] { "pyronout.L", "pyronout.R" })
            {
                Transform pylon = null;
                foreach (Transform t in vis.GetComponentsInChildren<Transform>(true)) { if (t.name == pyl) { pylon = t; break; } }
                if (pylon == null) { continue; }
                for (int i = pylon.childCount - 1; i >= 0; i--) { Object.DestroyImmediate(pylon.GetChild(i).gameObject); }
                PodModel(pylon, AewsFbx, AewsMesh, AewsPodOffset);
                pods++;
            }
            if (pods != 2) { Debug.LogWarning("[ACO] AEWS 미리보기: 복사한 RGP 묶음에서 파일런 둘(pyronout.L · R)을 찾지 못했습니다.", vis); Object.DestroyImmediate(vis); continue; }
            AewsPaint(vis);
            Undo.RegisterCreatedObjectUndo(vis, "ACO AEWS preview");
            changed = true;
            Debug.Log($"[ACO] AEWS 미리보기 묶음을 만들었습니다: {wv.parent?.name}/{wv.name}/{AewsGroupName}");
        }
        return changed;
    }
}
