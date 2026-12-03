using System.Collections.Generic;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using SaccFlightAndVehicles;

/// 항모 무전 구역(6-398): LSO 발판(좌현 선미 쪽, 바람막이 있는 발판)과 함교(아일랜드 윗부분)에 SAV 무전 구역(SaccRadioZone — 구) 하나씩.
/// 구라서 둘레로 조금 삐져나간다(사용자 "좀 삐져나가도 괜찮으니까 각 하나의 구로"). 자리 · 반지름은 항모 모델 HZI_CVN-30 로컬 값이라 모델을 옮겨도 따라간다.
/// 씬 루트 "ACO_CarrierRadio" 아래 RadioZone_LSO · RadioZone_Bridge. SAV 무전 기지(SaccRadioBase.RadioZones)에 잇는 건 Bake(BakeInterior).
public static class ACO_CarrierRadioBuilder
{
    public const string RootName = "ACO_CarrierRadio";

    // 모델 로컬(4.5배로 놓여 있다 — 월드 = 로컬 × 4.5): 자리, 반지름
    private static readonly Vector3 LsoLocal = new Vector3(6.444f, 2.949f, 22.778f);       // 월드 (-29, 20, -102.5) — LSO 발판
    private const float LsoRadiusLocal = 1.778f;                                            // 월드 8m
    private static readonly Vector3 BridgeLocal = new Vector3(-6.667f, 7.393f, 7.778f);    // 월드 (30, 40, -35) — 아일랜드 윗부분(지붕 40 ~ 48m)
    private const float BridgeRadiusLocal = 4f;                                             // 월드 18m — 갑판(21.4m)에 선 사람은 안 닿는다

    public static GameObject Find()
    {
        foreach (GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (root.name == RootName) { return root; }
        }
        return null;
    }

    /// 이 루트 아래 무전 구역(Bake가 SAV 무전 기지에 잇는다).
    public static SaccRadioZone[] Zones()
    {
        GameObject root = Find();
        return root != null ? root.GetComponentsInChildren<SaccRadioZone>(true) : new SaccRadioZone[0];
    }

    /// Setup Check: 항모 모델과 SAV 무전 기지가 있는데 구역이 없으면 true.
    public static bool Missing()
    {
        return ACO_DeckLightsBuilder.PaintedDeckModelRoot() != null && Object.FindObjectOfType<SaccRadioBase>(true) != null && Zones().Length < 2;
    }

    [MenuItem("ACO/Environment/Build Carrier Radio Zones")]
    public static void Build()
    {
        Transform model = ACO_DeckLightsBuilder.PaintedDeckModelRoot();
        if (model == null) { Debug.LogWarning("[ACO] 항모 무전 구역: 항모 모델(HZI_CVN-30)이 씬에 없습니다."); return; }
        GameObject root = Find();
        if (root == null)
        {
            root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "ACO carrier radio");
        }
        float scale = model.lossyScale.x;
        Place(root.transform, "RadioZone_LSO", model.TransformPoint(LsoLocal), LsoRadiusLocal * scale);
        Place(root.transform, "RadioZone_Bridge", model.TransformPoint(BridgeLocal), BridgeRadiusLocal * scale);
        EditorSceneManager.MarkSceneDirty(root.scene);
        Debug.Log($"[ACO] 항모 무전 구역: LSO 반지름 {LsoRadiusLocal * scale:0}m · 함교 반지름 {BridgeRadiusLocal * scale:0}m. SAV 무전 기지 연결은 Bake.", root);
    }

    private static void Place(Transform parent, string name, Vector3 world, float radius)
    {
        Transform t = parent.Find(name);
        if (t == null)
        {
            t = new GameObject(name).transform;
            t.SetParent(parent, false);
            Undo.RegisterCreatedObjectUndo(t.gameObject, "ACO carrier radio");
        }
        t.position = world;
        SaccRadioZone zone = t.GetComponent<SaccRadioZone>();
        if (zone == null) { zone = t.gameObject.AddUdonSharpComponent<SaccRadioZone>(); }
        if (zone.ZoneRadius != radius) { zone.ZoneRadius = radius; EditorUtility.SetDirty(zone); }
    }
}
