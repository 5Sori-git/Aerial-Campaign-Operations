using System.Collections.Generic;
using UnityEditor;
using UdonSharpEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using ACO;

/// 모항 방어 공용 부품(6-359 ①) ACO_CarrierDefense — 항모 화재 · 순양함 CIWS의 SLCM 붙잡기 · 항모 자리 계산.
///  - 만들기(Setup Check [고치기]): 미션 관리자 아래 "CarrierDefense" + 화재 연기 3단계(예전엔 잠수함 프리팹 안에 있었다 — 풀의 잠수함이 꺼져 있으면 다른 보스가 못 썼다).
///  - 잇기(Bake): 모항(HomeBase) · 아군 요격 CIWS(보스 자신의 포대 빼고) · 씬의 모든 SLCM · 보스(잠수함)의 Defense.
public static partial class ACO_PrefabBuilder
{
    public const string CarrierDefenseName = "CarrierDefense";
    /// 항모 화재 자리(모항 기준 m — 예전 잠수함 프리팹 값 그대로).
    private static readonly Vector3[] CarrierFireOffsets = { new Vector3(14f, 24f, 40f), new Vector3(-20f, 21f, -50f), new Vector3(6f, 12f, 120f) };

    public static ACO_CarrierDefense FindCarrierDefense()
    {
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            ACO_CarrierDefense d = root.GetComponentInChildren<ACO_CarrierDefense>(true);
            if (d != null) { return d; }
        }
        return null;
    }

    /// [고치기]: 미션 관리자 아래에 공용 부품을 만든다(이미 있으면 화재만 채운다).
    public static void EnsureCarrierDefense()
    {
        ACO_CarrierDefense d = FindCarrierDefense();
        if (d == null)
        {
            ACO_MissionManager manager = Object.FindObjectOfType<ACO_MissionManager>(true);
            if (manager == null) { Debug.LogWarning("[ACO] 모항 방어 부품: 미션 관리자(ACO_MissionManager)가 없습니다."); return; }
            var go = new GameObject(CarrierDefenseName);
            Undo.RegisterCreatedObjectUndo(go, "ACO carrier defense");
            go.transform.SetParent(manager.transform, false);
            d = go.AddUdonSharpComponent<ACO_CarrierDefense>();
        }
        if (d.CarrierFire == null || d.CarrierFire.Length != CarrierFireOffsets.Length || System.Array.IndexOf(d.CarrierFire, null) >= 0)
        {
            Transform holder = d.transform.Find("CarrierFire");
            if (holder != null) { Undo.DestroyObjectImmediate(holder.gameObject); }
            holder = new GameObject("CarrierFire").transform;
            Undo.RegisterCreatedObjectUndo(holder.gameObject, "ACO carrier fire");
            holder.SetParent(d.transform, false);
            var fires = new GameObject[CarrierFireOffsets.Length];
            for (int i = 0; i < fires.Length; i++)
            {
                fires[i] = CreateFortressSmoke(holder, "Fire_" + i, Vector3.zero, 9f, 60f);
                fires[i].SetActive(false);
            }
            d.CarrierFire = fires;
        }
        d.CarrierFireOffset = (Vector3[])CarrierFireOffsets.Clone();
        EditorUtility.SetDirty(d);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(d.gameObject.scene);
        Debug.Log("[ACO] 모항 방어 부품(CarrierDefense)을 맞췄습니다 — Bake로 모항 · CIWS · SLCM을 이으세요.", d);
    }
}

public partial class ACO_SceneBaker
{
    /// 모항 방어 부품 잇기: 모항 · 아군 요격 CIWS(보스 포대 빼고) · 씬의 모든 SLCM, 보스의 Defense.
    private static void BakeCarrierDefense()
    {
        ACO_CarrierDefense d = ACO_PrefabBuilder.FindCarrierDefense();
        if (d == null)
        {
            if (Object.FindObjectOfType<ACO_Submarine>(true) != null || Object.FindObjectOfType<ACO_PhaseHydra>(true) != null)
            {
                Debug.LogWarning("[ACO] 모항 방어 공용 부품(CarrierDefense)이 없습니다 — 잠수함 · HYDRA의 순양함 CIWS 요격 · 항모 화재가 빠집니다. Setup Check [고치기]로 만드세요.");
            }
            return;
        }
        Transform home = HomeBase();
        if (d.HomeBase != home) { d.HomeBase = home; MarkChanged(d); }
        var bossRoots = new List<Transform>();
        foreach (ACO_Submarine s in Object.FindObjectsOfType<ACO_Submarine>(true)) { bossRoots.Add(s.transform); }
        foreach (ACO_HydraBomber h in Object.FindObjectsOfType<ACO_HydraBomber>(true)) { bossRoots.Add(h.transform); }
        var sites = new List<ACO_AAGunSite>();
        var slcms = new List<ACO_Slcm>();
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (ACO_AAGunSite aa in root.GetComponentsInChildren<ACO_AAGunSite>(true))
            {
                if ((aa.InterceptProtectLayers.value & (1 << 26)) == 0) { continue; }
                bool onBoss = false;
                foreach (Transform b in bossRoots) { if (aa.transform.IsChildOf(b)) { onBoss = true; break; } }
                if (!onBoss) { sites.Add(aa); }
            }
            slcms.AddRange(root.GetComponentsInChildren<ACO_Slcm>(true));
        }
        ACO_AAGunSite[] siteList = sites.ToArray();
        if (!SameSites(d.InterceptSites, siteList))
        {
            d.InterceptSites = siteList;
            MarkChanged(d);
            Debug.Log($"[ACO] 모항 방어: 아군 요격 CIWS {siteList.Length}문을 SLCM 붙잡기에 연결했습니다.", d);
        }
        ACO_Slcm[] slcmList = slcms.ToArray();
        if (!SameArray(d.Slcms, slcmList))
        {
            d.Slcms = slcmList;
            MarkChanged(d);
            Debug.Log($"[ACO] 모항 방어: SLCM {slcmList.Length}발을 연결했습니다.", d);
        }
        foreach (ACO_Submarine s in Object.FindObjectsOfType<ACO_Submarine>(true))
        {
            if (s.Defense == d) { continue; }
            s.Defense = d;
            MarkChanged(s);
        }
    }

    private static bool SameArray<T>(T[] a, T[] b) where T : Object
    {
        if (a == null || b == null) { return a == b; }
        if (a.Length != b.Length) { return false; }
        for (int i = 0; i < a.Length; i++) { if (a[i] != b[i]) { return false; } }
        return true;
    }
}
