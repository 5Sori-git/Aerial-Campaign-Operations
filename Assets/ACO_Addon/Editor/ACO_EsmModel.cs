using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SaccFlightAndVehicles;
using ACO;

/// ESM(전자 지원 포드 — 상점 15,000 CR, 6-472) 외형: ECM과 똑같다(2026-12-10 사용자 "외형은 ecm이랑 똑같이").
///  - 기체 프리팹의 특수무장 슬롯에서 ECM 외형 묶음(WeaponVis/ECM)을 그대로 복사해 WeaponVis/ESM을 만든다(같은 자리 · 같은 포드 · 같은 파일런).
///  - F-35B는 내장 장비(BuiltInGroups — ECM과 같다), F-14는 ECM처럼 글러브(설치가 묶음 이름으로 다룬다).
///  - 격납고 미리보기 기체에도 WeaponVis/ESM — 미리보기 ECM 묶음 복사.
///  - Setup Check [고치기](InstallEsmPods). 기체가 프리팹이면 프리팹 파일을 고친다. 그 뒤 F-35B · F-14 다시 설치 · Bake.
public static partial class ACO_PrefabBuilder
{
    public const string EsmId = "ESM";
    private const string EsmGroupName = "ESM";
    private const string EcmId = "ECM";

    private struct EsmSite
    {
        public ACO_DFUNC_Special Special;
        public ACO_DFUNC_Missile Module;
        public int Index;
        public int EcmIndex;
    }

    private static List<EsmSite> FindEsmSites(GameObject[] roots)
    {
        var sites = new List<EsmSite>();
        foreach (GameObject root in roots)
        {
            foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                if (special.ModuleIds == null || special.Modules == null) { continue; }
                int k = System.Array.IndexOf(special.ModuleIds, EsmId);
                if (k < 0 || k >= special.Modules.Length) { continue; }
                var module = special.Modules[k] as ACO_DFUNC_Missile;
                if (module == null) { continue; }
                sites.Add(new EsmSite { Special = special, Module = module, Index = k, EcmIndex = System.Array.IndexOf(special.ModuleIds, EcmId) });
            }
        }
        return sites;
    }

    private static bool EsmSiteOk(EsmSite s)
    {
        GameObject vis = s.Special.ModuleVisuals != null && s.Index < s.Special.ModuleVisuals.Length ? s.Special.ModuleVisuals[s.Index] : null;
        if (vis == null || vis.name != EsmGroupName) { return false; }
        if (!s.Module.EcmMode || !s.Module.AewsMode || !s.Module.EsmMode) { return false; }
        return vis.GetComponentsInChildren<MeshRenderer>(true).Length > 0;
    }

    /// 셋업 검사: 포드 외형(ECM 복사)이 아직 없는 ESM 모듈 수(씬).
    public static int EsmPodsMissing()
    {
        int n = 0;
        foreach (EsmSite s in FindEsmSites(SceneManager.GetActiveScene().GetRootGameObjects())) { if (!EsmSiteOk(s)) { n++; } }
        return n;
    }

    /// 격납고 미리보기 기체에 ESM 묶음이 없는가(ECM 묶음이 있는 미리보기만).
    public static bool EsmPreviewMissing()
    {
        foreach (Transform wv in PreviewWeaponVis()) { if (wv.Find(EcmId) != null && wv.Find(EsmGroupName) == null) { return true; } }
        return false;
    }

    /// [고치기]: 기체 프리팹마다 ECM 외형 묶음을 복사해 ESM 묶음으로 넣고, 격납고 미리보기 기체에도 복사한다.
    public static void InstallEsmPods()
    {
        var prefabs = new List<string>();
        foreach (EsmSite s in FindEsmSites(SceneManager.GetActiveScene().GetRootGameObjects()))
        {
            SaccEntity e = s.Special.GetComponentInParent<SaccEntity>(true);
            string path = e != null ? PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(e.gameObject) : null;
            if (string.IsNullOrEmpty(path)) { Debug.LogWarning($"[ACO] ESM 외형: '{(e != null ? e.name : s.Special.name)}'은 프리팹 기체가 아니라 건너뜁니다.", s.Special); continue; }
            if (!prefabs.Contains(path)) { prefabs.Add(path); }
        }
        foreach (string path in prefabs)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                int changed = 0;
                foreach (EsmSite s in FindEsmSites(new[] { root })) { if (FixEsmSite(s)) { changed++; } }
                if (changed > 0)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    Debug.Log($"[ACO] ESM 외형(ECM 포드 복사)을 기체 프리팹에 넣었습니다: {path}");
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        if (InstallEsmPreview()) { EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene()); }
    }

    private static bool FixEsmSite(EsmSite s)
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
        if (vis == null || vis.name != EsmGroupName || vis.GetComponentsInChildren<MeshRenderer>(true).Length == 0)
        {
            GameObject ecmVis = s.EcmIndex >= 0 && s.EcmIndex < special.ModuleVisuals.Length ? special.ModuleVisuals[s.EcmIndex] : null;
            if (ecmVis == null) { Debug.LogWarning("[ACO] ESM 외형: 같은 슬롯에 ECM 외형 묶음이 없어 복사할 수 없습니다.", special); return false; }
            Transform old = ecmVis.transform.parent.Find(EsmGroupName);
            if (old != null) { Object.DestroyImmediate(old.gameObject); }
            vis = Object.Instantiate(ecmVis, ecmVis.transform.parent);
            vis.name = EsmGroupName;
            vis.transform.SetSiblingIndex(ecmVis.transform.GetSiblingIndex() + 1);
            vis.transform.localPosition = ecmVis.transform.localPosition;
            vis.transform.localRotation = ecmVis.transform.localRotation;
            vis.transform.localScale = ecmVis.transform.localScale;
            vis.SetActive(ecmVis.activeSelf);
            special.ModuleVisuals[s.Index] = vis;
        }
        m.EcmMode = true;
        m.AewsMode = true;
        m.EsmMode = true;
        m.AewsGlows = new GameObject[0];
        EditorUtility.SetDirty(special);
        EditorUtility.SetDirty(m);
        return true;
    }

    /// 격납고 미리보기 기체의 WeaponVis/ESM — 미리보기 ECM 묶음 복사. 이미 있으면 그대로. 만들었으면 true.
    private static bool InstallEsmPreview()
    {
        bool changed = false;
        foreach (Transform wv in PreviewWeaponVis())
        {
            if (wv.Find(EsmGroupName) != null) { continue; }
            Transform ecm = wv.Find(EcmId);
            if (ecm == null) { Debug.LogWarning($"[ACO] ESM 미리보기: '{wv.name}' 아래에 ECM 묶음이 없어 건너뜁니다.", wv); continue; }
            GameObject vis = Object.Instantiate(ecm.gameObject, wv);
            vis.name = EsmGroupName;
            vis.transform.SetSiblingIndex(ecm.GetSiblingIndex() + 1);
            Undo.RegisterCreatedObjectUndo(vis, "ACO ESM preview");
            changed = true;
            Debug.Log($"[ACO] ESM 미리보기 묶음을 만들었습니다: {wv.parent?.name}/{wv.name}/{EsmGroupName}");
        }
        return changed;
    }
}
