using System.Collections.Generic;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SaccFlightAndVehicles;
using ACO;

/// GPOD(건 포드 — 상점 30,000 CR, 6-470) 외형 · 탄: RGP와 같은 바깥 파일런 두 곳에 건 포드(Models/GPOD/ACO_GPOD.fbx — Tools/aco_gpod.py)를 하나씩.
///  - 기체 프리팹의 특수무장 슬롯에서 RGP 외형 묶음(WeaponVis/RGP)과 같은 자리 · 같은 구조로 WeaponVis/GPOD를 만든다(파일런 모델은 메시 · 재질만 복사).
///  - 포드마다 총구 GPOD_Muzzle(몸통 메시 아래 — 포구 묶음 앞 끝). 모듈 LaunchPoints = [왼쪽, 오른쪽] — 기체 형식(F-35B 레일 · F-14 글러브)이 바꿔 낄 때도 이 이름으로 찾는다.
///  - 탄: 기총 탄 파티클(GunParticle_pilot · other · Smoke) 복사본을 포드마다 셋 — 모듈 자식(GPOD_Rounds_L_pilot …)에 두고, 실행 중 지금 형식의 총구 아래로 옮겨 붙는다(ACO_DFUNC_Missile.UpdateGunPod).
///    복사본의 ACO_GunDamageBonus는 지우고 Bake가 다시 붙인다(기총 피해 강화 · 유령 표적 복구 연결). 탄 피해('d:' 자식) · 충돌 · 수면 설정은 원본 그대로.
///  - 격납고 미리보기 기체(PreviewRoot 아래 씬 복사본)에도 WeaponVis/GPOD — 미리보기 RGP 묶음을 복사해 포드를 건 포드로 바꾼다.
///  - Setup Check [고치기](InstallGpodPods). 기체가 프리팹이면 프리팹 파일을 고친다. 그 뒤 기체 도장 [고치기] · F-35B · F-14 다시 설치 · Bake.
public static partial class ACO_PrefabBuilder
{
    public const string GpodId = "GPOD";
    private const string GpodGroupName = "GPOD";
    public const string GpodFbx = "Assets/ACO_Addon/Models/GPOD/ACO_GPOD.fbx";
    private const string GpodAlbedo = "Assets/ACO_Addon/Models/GPOD/ACO_GPOD_Albedo.png";
    private const string GpodMesh = "ACO_GPOD";
    private const string GpodBarrelMesh = "ACO_GPOD_Barrels";
    private const string GpodMuzzleName = "GPOD_Muzzle";
    /// 포구 앞 끝(포드 로컬 — aco_gpod.py가 찍는 MUZZLE 줄 (0, 2.58, -0.63)보다 2cm 앞).
    private static readonly Vector3 GpodMuzzle = new Vector3(0f, 2.60f, -0.63f);
    /// 파일런 아래 포드 자리(파일런 로컬 — 2026-12-10 사용자 "너무 앞에 달린 느낌, 뒤로" — 포드 가운데를 파일런 가운데 쪽으로 0.85 m 뒤로. 고리는 파일런 안에 묻혀도 된다. 이어서 "위로 붙여" — 몸통 윗면 −0.43 → −0.32로 0.11 m 올려 파일런 밑면에 닿게)
    private static readonly Vector3 GpodPodOffset = new Vector3(0f, -0.85f, 0.11f);
    private static readonly string[] GpodSourceNames = { "GunParticle_pilot", "GunParticle_other", "GunParticle_Smoke" };

    private static List<TlpSite> FindGpodSites(GameObject[] roots)
    {
        var sites = new List<TlpSite>();
        foreach (GameObject root in roots)
        {
            foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                if (special.ModuleIds == null || special.Modules == null) { continue; }
                int k = System.Array.IndexOf(special.ModuleIds, GpodId);
                if (k < 0 || k >= special.Modules.Length) { continue; }
                var module = special.Modules[k] as ACO_DFUNC_Missile;
                if (module == null) { continue; }
                sites.Add(new TlpSite { Special = special, Module = module, Index = k, RgpIndex = System.Array.IndexOf(special.ModuleIds, RgpId) });
            }
        }
        return sites;
    }

    /// 기총(조종사 탄 파티클이 있는 것)과 탄 파티클 셋(조종사 · 다른 화면 · 연기). 못 찾으면 null.
    private static DFUNC_Gun GpodGun(ACO_DFUNC_Special special, out ParticleSystem[] sources)
    {
        sources = null;
        SaccEntity e = special.GetComponentInParent<SaccEntity>(true);
        if (e == null) { return null; }
        foreach (DFUNC_Gun gun in e.GetComponentsInChildren<DFUNC_Gun>(true))
        {
            if (gun.GunDamageParticle == null || gun.GunDamageParticle.parent == null) { continue; }
            Transform fx = gun.GunDamageParticle.parent;
            var list = new ParticleSystem[GpodSourceNames.Length];
            bool ok = true;
            for (int i = 0; i < list.Length; i++)
            {
                Transform t = i == 0 ? gun.GunDamageParticle : fx.Find(GpodSourceNames[i]);
                list[i] = t != null ? t.GetComponent<ParticleSystem>() : null;
                if (list[i] == null) { ok = false; }
            }
            if (!ok) { continue; }
            sources = list;
            return gun;
        }
        return null;
    }

    private static bool GpodSiteOk(TlpSite s)
    {
        GameObject vis = s.Special.ModuleVisuals != null && s.Index < s.Special.ModuleVisuals.Length ? s.Special.ModuleVisuals[s.Index] : null;
        if (vis == null) { return false; }
        ACO_DFUNC_Missile m = s.Module;
        if (!m.GunPodMode || m.PodGun == null) { return false; }
        if (m.LaunchPoints == null || m.LaunchPoints.Length != 2) { return false; }
        foreach (Transform p in m.LaunchPoints) { if (p == null || p.name != GpodMuzzleName) { return false; } }
        int ns = m.PodGunSources != null ? m.PodGunSources.Length : 0;
        if (ns != GpodSourceNames.Length) { return false; }
        foreach (ParticleSystem p in m.PodGunSources) { if (p == null) { return false; } }
        if (m.PodParticles == null || m.PodParticles.Length != ns * 2) { return false; }
        foreach (ParticleSystem p in m.PodParticles)
        {
            if (p == null || !p.transform.IsChildOf(m.transform)) { return false; }
            if (p.collision.enabled && p.collision.sendCollisionMessages && p.GetComponent<ACO_GunDamageBonus>() == null) { return false; }   // 기총 피해 강화
        }
        int pods = 0;
        foreach (MeshRenderer r in vis.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (r.sharedMaterial == null) { return false; }
            MeshFilter mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null && mf.sharedMesh.name == GpodMesh) { pods++; }
        }
        return pods == 2 && PodOffsetsOk(vis.transform, GpodMesh, GpodPodOffset);
    }

    /// 셋업 검사: 포드 외형 · 총구 둘 · 탄 복사본이 아직 없는 GPOD 모듈 수(씬).
    public static int GpodPodsMissing()
    {
        int n = 0;
        foreach (TlpSite s in FindGpodSites(SceneManager.GetActiveScene().GetRootGameObjects())) { if (!GpodSiteOk(s)) { n++; } }
        return n;
    }

    /// 격납고 미리보기 기체에 GPOD 묶음이 없는가.
    public static bool GpodPreviewMissing()
    {
        foreach (Transform wv in PreviewWeaponVis()) { Transform g = wv.Find(GpodGroupName); if (g == null || !PodOffsetsOk(g, GpodMesh, GpodPodOffset)) { return true; } }
        return false;
    }

    /// [고치기]: 기체 프리팹마다 GPOD 외형 묶음(건 포드 둘) · 총구 둘 · 탄 복사본을 넣고, 격납고 미리보기 기체에도 포드를 단다.
    public static void InstallGpodPods()
    {
        ConfigureModelImporter(GpodFbx);
        var prefabs = new List<string>();
        foreach (TlpSite s in FindGpodSites(SceneManager.GetActiveScene().GetRootGameObjects()))
        {
            SaccEntity e = s.Special.GetComponentInParent<SaccEntity>(true);
            string path = e != null ? PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(e.gameObject) : null;
            if (string.IsNullOrEmpty(path)) { Debug.LogWarning($"[ACO] GPOD 외형: '{(e != null ? e.name : s.Special.name)}'은 프리팹 기체가 아니라 건너뜁니다.", s.Special); continue; }
            if (!prefabs.Contains(path)) { prefabs.Add(path); }
        }
        foreach (string path in prefabs)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                int changed = 0;
                foreach (TlpSite s in FindGpodSites(new[] { root })) { if (FixGpodSite(s)) { changed++; } }
                if (changed > 0)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    Debug.Log($"[ACO] GPOD 외형(건 포드 둘 · 총구 둘 · 기총 탄 복사본)을 기체 프리팹에 넣었습니다: {path}");
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        if (InstallGpodPreview()) { EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene()); }
    }

    private static Material GpodMaterial() { return TlpBodyMaterial("ACO_GPOD_Body", GpodAlbedo); }

    private static void GpodPaint(GameObject vis)
    {
        Material mat = GpodMaterial();
        foreach (MeshRenderer r in vis.GetComponentsInChildren<MeshRenderer>(true))
        {
            MeshFilter mf = r.GetComponent<MeshFilter>();
            string mesh = mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "";
            if (mesh == GpodMesh || mesh == GpodBarrelMesh) { r.sharedMaterial = mat; }
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }
    }

    private static bool FixGpodSite(TlpSite s)
    {
        ACO_DFUNC_Special special = s.Special;
        if (special.ModuleVisuals == null || special.ModuleVisuals.Length < special.Modules.Length)
        {
            var arr = new GameObject[special.Modules.Length];
            if (special.ModuleVisuals != null) { System.Array.Copy(special.ModuleVisuals, arr, special.ModuleVisuals.Length); }
            special.ModuleVisuals = arr;
        }
        GameObject rgpVis = s.RgpIndex >= 0 && s.RgpIndex < special.ModuleVisuals.Length ? special.ModuleVisuals[s.RgpIndex] : null;
        if (rgpVis == null) { Debug.LogWarning("[ACO] GPOD 외형: 같은 슬롯에 RGP 외형 묶음이 없어 자리를 정할 수 없습니다.", special); return false; }
        Transform rgpL = rgpVis.transform.Find("Weapons/pyronout.L");
        Transform rgpR = rgpVis.transform.Find("Weapons/pyronout.R");
        if (rgpL == null || rgpR == null) { Debug.LogWarning("[ACO] GPOD 외형: RGP 묶음에 Weapons/pyronout.L · R이 없습니다.", rgpVis); return false; }
        DFUNC_Gun gun = GpodGun(special, out ParticleSystem[] sources);
        if (gun == null) { Debug.LogWarning("[ACO] GPOD: 기체에서 기총(DFUNC_Gun)과 탄 파티클 셋(GunParticle_pilot · other · Smoke)을 찾지 못했습니다.", special); return false; }

        GameObject vis = special.ModuleVisuals[s.Index];
        if (vis == null)
        {
            Transform existing = rgpVis.transform.parent.Find(GpodGroupName);
            vis = existing != null ? existing.gameObject : new GameObject(GpodGroupName);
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
        GameObject podL = PodModel(pylonL, GpodFbx, GpodMesh, GpodPodOffset);
        GameObject podR = PodModel(pylonR, GpodFbx, GpodMesh, GpodPodOffset);
        GpodPaint(vis);
        Transform mzL = GpodMuzzleOf(podL);
        Transform mzR = GpodMuzzleOf(podR);
        if (mzL == null || mzR == null) { return false; }

        // 탄 복사본(포드마다 원본 셋) — 모듈 자식. 실행 중 총구 아래로 옮긴다
        ACO_DFUNC_Missile m = s.Module;
        var rounds = new List<ParticleSystem>();
        string[] side = { "L", "R" };
        Transform[] mz = { mzL, mzR };
        for (int p = 0; p < 2; p++)
        {
            for (int k = 0; k < sources.Length; k++)
            {
                string name = $"GPOD_Rounds_{side[p]}_{GpodSourceNames[k].Substring("GunParticle_".Length)}";
                Transform old = m.transform.Find(name);
                if (old != null) { Object.DestroyImmediate(old.gameObject); }
                GameObject copy = Object.Instantiate(sources[k].gameObject, m.transform);
                copy.name = name;
                // 기총 피해 강화: 복사본은 지우고 새로 붙인다(U# 복사본 연결이 원본을 가리키지 않게) — 충돌 메시지를 보내는 탄(조종사 탄)만. Bake가 강화 · 유령 표적 복구에 잇는다
                foreach (ACO_GunDamageBonus b in copy.GetComponentsInChildren<ACO_GunDamageBonus>(true)) { UdonSharpUndo.DestroyImmediate(b); }
                ParticleSystem.CollisionModule col = copy.GetComponent<ParticleSystem>().collision;
                if (col.enabled && col.sendCollisionMessages) { copy.AddUdonSharpComponent<ACO_GunDamageBonus>(); }
                foreach (UdonSharp.UdonSharpBehaviour u in copy.GetComponentsInChildren<UdonSharp.UdonSharpBehaviour>(true))
                {
                    if (u is ACO_GunDamageBonus) { continue; }
                    Debug.LogWarning($"[ACO] GPOD 탄 복사본 '{name}'에 다른 Udon 동작({u.GetType().Name})이 있습니다 — 원본을 확인하세요.", copy);
                }
                copy.transform.position = mz[p].position;
                copy.transform.rotation = sources[k].transform.rotation;
                ParticleSystem ps = copy.GetComponent<ParticleSystem>();
                ParticleSystem.EmissionModule em = ps.emission;
                em.enabled = false;   // 기총이 쏠 때만(모듈이 켠다)
                rounds.Add(ps);
            }
        }

        special.ModuleVisuals[s.Index] = vis;
        m.GunPodMode = true;
        m.PodGun = gun;
        m.PodGunSources = sources;
        m.PodParticles = rounds.ToArray();
        m.LaunchPoints = new[] { mzL, mzR };
        EditorUtility.SetDirty(special);
        EditorUtility.SetDirty(m);
        return true;
    }

    /// 건 포드 하나의 총구(몸통 메시 아래 GPOD_Muzzle — 앞 = 포드 +y(기수), 위 = 포드 +z).
    private static Transform GpodMuzzleOf(GameObject pod)
    {
        Transform body = FindMesh(pod.transform, GpodMesh);
        Transform barrels = FindMesh(pod.transform, GpodBarrelMesh);
        if (body == null || barrels == null) { Debug.LogWarning("[ACO] GPOD 외형: 포드 FBX에 몸통 · 포신 메시가 없습니다 — Tools/aco_gpod.py를 다시 실행하세요.", pod); return null; }
        if (barrels.parent != body.parent) { Debug.LogWarning("[ACO] GPOD 외형: 포신 묶음이 몸통과 같은 부모 아래에 없습니다(실행 중 포신을 못 찾습니다).", pod); }
        Transform mz = body.Find(GpodMuzzleName);
        if (mz == null)
        {
            mz = new GameObject(GpodMuzzleName).transform;
            mz.SetParent(body, false);
        }
        mz.gameObject.layer = body.gameObject.layer;
        mz.localPosition = GpodMuzzle;
        mz.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);
        mz.localScale = Vector3.one;
        return mz;
    }

    /// 씬의 격납고 미리보기 기체 WeaponVis(무장 고르기의 미리보기 묶음 부모)들.
    private static List<Transform> PreviewWeaponVis()
    {
        var list = new List<Transform>();
        foreach (ACO_Loadout loadout in Object.FindObjectsOfType<ACO_Loadout>(true))
        {
            if (loadout.PreviewVisuals == null) { continue; }
            foreach (GameObject p in loadout.PreviewVisuals)
            {
                if (p == null || p.transform.parent == null) { continue; }
                if (!list.Contains(p.transform.parent)) { list.Add(p.transform.parent); }
                break;
            }
        }
        return list;
    }

    /// 격납고 미리보기 기체의 WeaponVis/GPOD — 미리보기 RGP 묶음을 복사하고 파일런 아래 포드를 건 포드로 바꾼다(총구 · 탄 없이). 이미 있으면 그대로. 만들었으면 true.
    private static bool InstallGpodPreview()
    {
        bool changed = false;
        foreach (Transform wv in PreviewWeaponVis())
        {
            Transform have = wv.Find(GpodGroupName);
            if (have != null) { if (SetPodOffsets(have, GpodMesh, GpodPodOffset)) { changed = true; } continue; }
            Transform rgp = wv.Find(RgpId);
            if (rgp == null) { Debug.LogWarning($"[ACO] GPOD 미리보기: '{wv.name}' 아래에 RGP 묶음이 없어 건너뜁니다.", wv); continue; }
            GameObject vis = Object.Instantiate(rgp.gameObject, wv);
            vis.name = GpodGroupName;
            vis.transform.SetSiblingIndex(rgp.GetSiblingIndex() + 1);
            int pods = 0;
            foreach (string pyl in new[] { "pyronout.L", "pyronout.R" })
            {
                Transform pylon = null;
                foreach (Transform t in vis.GetComponentsInChildren<Transform>(true)) { if (t.name == pyl) { pylon = t; break; } }
                if (pylon == null) { continue; }
                // 파일런 아래 RGP 포드(자식 전부) → 지우고 건 포드
                for (int i = pylon.childCount - 1; i >= 0; i--) { Object.DestroyImmediate(pylon.GetChild(i).gameObject); }
                PodModel(pylon, GpodFbx, GpodMesh, GpodPodOffset);
                pods++;
            }
            if (pods != 2) { Debug.LogWarning("[ACO] GPOD 미리보기: 복사한 RGP 묶음에서 파일런 둘(pyronout.L · R)을 찾지 못했습니다.", vis); Object.DestroyImmediate(vis); continue; }
            GpodPaint(vis);
            Undo.RegisterCreatedObjectUndo(vis, "ACO GPOD preview");
            changed = true;
            Debug.Log($"[ACO] GPOD 미리보기 묶음을 만들었습니다: {wv.parent?.name}/{wv.name}/{GpodGroupName}");
        }
        return changed;
    }
}
