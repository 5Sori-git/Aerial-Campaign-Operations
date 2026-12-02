using System;
using System.Collections.Generic;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using ACO;
using Object = UnityEngine.Object;

/// HYDRA(6-359) 씬 설치 · 잇기.
///  - 모듈 부품(Setup Check [고치기] — ACO_PhaseModuleSetup.EnsureHydra): Phase_Hydra 아래 대함 미사일 풀 "Slcms"(4발 — LASM 탄체, 공중 발사) · 폭발 "Fx"(LASM 폭발 사본 · 파편).
///  - Bake(BakeHydra): 모듈 ↔ 모항 방어 · 게임 진행 · 무전, 생성기 ↔ 미사일 풀(표적 마커 · 레이더), 폭격기 · 미사일 ↔ 지형.
public static partial class ACO_PrefabBuilder
{
    public const int HydraSlcmCount = 4;
    public const string HydraSyncName = "Phase_Hydra_Sync";
    /// HYDRA 대함 미사일 감속 끝 속도(m/s) — 사용자 "미사일 속도를 좀 빠르게"(280 → 450, 순양함 CIWS에 덜 막히게).
    public const float HydraMissileSpeed = 450f;
    /// HYDRA 대함 미사일 마커 약어 — 공중 발사 대함 미사일(사용자 "SLCM이 아니라 ASM"). 잠수함 SLCM은 기본값 "SLCM" 그대로.
    public const string HydraMissileLabel = "ASM";
    /// HYDRA 대함 미사일 지면 표 간격(m) — 육각 기둥 모서리를 짧게 스치는 칸도 잡게(ACO_Slcm.AirGroundStep 기본값과 같다).
    public const float HydraMissileGroundStep = 50f;

    /// 모듈 아래 미사일 풀 · 폭발이 없으면 만든다(있으면 그대로).
    public static void EnsureHydraModuleParts(ACO_PhaseHydra m)
    {
        if (m == null) { return; }
        EnsureSubmarinePrograms();   // ACO_Slcm 프로그램
        bool changed = false;
        Transform pool = m.transform.Find("Slcms");
        if (pool == null || m.Slcms == null || m.Slcms.Length < HydraSlcmCount)
        {
            if (pool != null) { Undo.DestroyObjectImmediate(pool.gameObject); }
            pool = new GameObject("Slcms").transform;
            pool.SetParent(m.transform, false);
            Undo.RegisterCreatedObjectUndo(pool.gameObject, "ACO hydra slcms");
            var slcms = new ACO_Slcm[HydraSlcmCount];
            for (int i = 0; i < slcms.Length; i++)
            {
                slcms[i] = BuildSlcm(pool, i, false);
            }
            m.Slcms = slcms;
            changed = true;
        }
        // 풀 칸 설정(새로 만들 때 + 이미 있는 풀 — 값이 다르면 맞춘다)
        foreach (ACO_Slcm s in m.Slcms)
        {
            if (s == null) { continue; }
            if (s.FxOwner == m && s.ScoreValue == 300 && Mathf.Approximately(s.AirSpeed, HydraMissileSpeed) && s.MarkerLabel == HydraMissileLabel
                && Mathf.Approximately(s.AirGroundStep, HydraMissileGroundStep)) { continue; }
            Undo.RecordObject(s, "ACO hydra slcm");
            s.FxOwner = m;
            s.ScoreValue = 300;
            s.AirSpeed = HydraMissileSpeed;
            s.MarkerLabel = HydraMissileLabel;
            s.AirGroundStep = HydraMissileGroundStep;
            EditorUtility.SetDirty(s);
            changed = true;
        }
        // 동기화 값 보관함(ACO_HydraSync — 모듈 옆, 상속 · 자식 없음): 모듈 자체 [UdonSynced]는 다른 화면에서 값이 들어가지 않았다(2026-11-24)
        if (m.Sync == null && m.transform.parent != null)
        {
            Transform hs = m.transform.parent.Find(HydraSyncName);
            if (hs == null)
            {
                var go = new GameObject(HydraSyncName);
                go.transform.SetParent(m.transform.parent, false);
                Undo.RegisterCreatedObjectUndo(go, "ACO hydra sync");
                hs = go.transform;
            }
            ACO_HydraSync sync = hs.GetComponent<ACO_HydraSync>();
            if (sync == null) { sync = hs.gameObject.AddUdonSharpComponent<ACO_HydraSync>(); }
            var hub = UdonSharpEditorUtility.GetBackingUdonBehaviour(sync);
            if (hub != null && hub.SyncMethod != VRC.SDKBase.Networking.SyncType.Manual) { hub.SyncMethod = VRC.SDKBase.Networking.SyncType.Manual; EditorUtility.SetDirty(hub); }   // AddUdonSharpComponent는 Continuous로 붙는다
            sync.Module = m;
            m.Sync = sync;
            EditorUtility.SetDirty(sync);
            changed = true;
        }
        Transform fx = m.transform.Find("Fx");
        if (fx == null || m.FxBlasts == null || m.FxBlasts.Length == 0)
        {
            if (fx != null) { Undo.DestroyObjectImmediate(fx.gameObject); }
            fx = new GameObject("Fx").transform;
            fx.SetParent(m.transform, false);
            Undo.RegisterCreatedObjectUndo(fx.gameObject, "ACO hydra fx");
            GameObject lasm = AssetDatabase.LoadAssetAtPath<GameObject>(PathOf("ACO_Missile_LASM"));
            if (lasm == null) { throw new InvalidOperationException("[ACO] ACO_Missile_LASM 프리팹이 없습니다 — HYDRA 대함 미사일 폭발에 씁니다."); }
            m.FxBlasts = SubFxCopies(fx, lasm.transform.Find("Explosion"), "Blast", 6);
            var wrecks = new List<ParticleSystem>();
            GameObject wreckPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PathOf("ACO_WreckFx_Missile"));
            for (int i = 0; i < 4 && wreckPrefab != null; i++)
            {
                var w = (GameObject)PrefabUtility.InstantiatePrefab(wreckPrefab, fx);
                w.name = "Wreck_" + i;
                wrecks.Add(w.GetComponent<ParticleSystem>());
            }
            m.FxWrecks = wrecks.ToArray();
            changed = true;
        }
        if (!changed) { return; }
        ACO_SyncModeFixer.FixHierarchy(m.gameObject, false);
        EditorUtility.SetDirty(m);
        Debug.Log("[ACO] HYDRA 모듈: 대함 미사일 풀 · 폭발을 만들었습니다.", m);
    }
}

public partial class ACO_SceneBaker
{
    /// HYDRA 잇기(Bake): 모듈 ↔ 모항 방어 · 게임 진행 · 무전, 생성기 ↔ 미사일 풀, 폭격기 ↔ 지형.
    private static void BakeHydra()
    {
        ACO_PhaseHydra phase = Object.FindObjectOfType<ACO_PhaseHydra>(true);
        ACO_HydraBomber[] bombers = Object.FindObjectsOfType<ACO_HydraBomber>(true);
        if (phase == null && bombers.Length == 0) { return; }
        ACO_HexTerrain terrain = Object.FindObjectOfType<ACO_HexTerrain>(true);
        foreach (ACO_HydraBomber b in bombers)
        {
            if (b.Terrain == terrain) { continue; }
            b.Terrain = terrain;
            MarkChanged(b);
        }
        if (phase == null) { Debug.LogWarning("[ACO] HYDRA: 페이즈 모듈(ACO_PhaseHydra)이 없습니다 — Setup Check 보스 모듈 [고치기]."); return; }
        ACO_CarrierDefense defense = ACO_PrefabBuilder.FindCarrierDefense();
        ACO_GameFlow flow = Object.FindObjectOfType<ACO_GameFlow>(true);
        ACO_Chatter chatter = Object.FindObjectOfType<ACO_Chatter>(true);
        ACO_HydraSync hsync = Object.FindObjectOfType<ACO_HydraSync>(true);
        if (hsync != null && (phase.Sync != hsync || hsync.Module != phase))
        {
            phase.Sync = hsync;
            hsync.Module = phase;
            MarkChanged(phase);
            MarkChanged(hsync);
        }
        if (hsync == null) { Debug.LogWarning("[ACO] HYDRA: 동기화 값 보관함(Phase_Hydra_Sync · ACO_HydraSync)이 없습니다 — Setup Check 보스 모듈 [고치기]. 없으면 다른 사람 화면에서 폭격기가 움직이지 않습니다."); }
        if (phase.Defense != defense || phase.Flow != flow || phase.Chatter != chatter)
        {
            phase.Defense = defense;
            phase.Flow = flow;
            phase.Chatter = chatter;
            MarkChanged(phase);
        }
        if (phase.Slcms != null)
        {
            foreach (ACO_Slcm s in phase.Slcms)
            {
                if (s == null || (s.FxOwner == phase && s.Terrain == terrain)) { continue; }
                s.FxOwner = phase;
                s.Terrain = terrain;   // 공중 발사 미사일이 뭍 위로 지형을 따라 난다
                MarkChanged(s);
            }
        }
        foreach (ACO_MissionGenerator gen in Object.FindObjectsOfType<ACO_MissionGenerator>(true))
        {
            if (SameArray(gen.HydraSlcms, phase.Slcms)) { continue; }
            gen.HydraSlcms = phase.Slcms;
            MarkChanged(gen);
        }
        if (defense == null) { Debug.LogWarning("[ACO] HYDRA: 모항 방어 공용 부품(CarrierDefense)이 없습니다 — Setup Check [고치기]."); }
    }
}
