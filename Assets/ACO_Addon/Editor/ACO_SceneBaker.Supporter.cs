using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ACO;

/// 후원 자판기(6-451) — 화면 프리팹 놓기(Setup Check) · 연결(Bake).
public partial class ACO_SceneBaker
{
    // 자판기 자리(함내 격실 레이아웃 좌표 — Tools/aco_interior_models.py corridor_room: put("Int_Vending", bay(5), Y0 + 0.02, 0)).
    // 함내 로컬 = (레이아웃 x, 높이, 레이아웃 y), 자판기 앞 = 함내 +Z(복도 남쪽 벽에서 북쪽으로).
    public static readonly Vector3 VendingLocal = new Vector3(14.9f, 0f, 1.12f);

    /// Setup Check [고치기]: 자판기 화면(없으면 프리팹을 만든다)을 함내 복도 자판기 자리에 놓는다. 함내(ACO_Interior)가 없으면 아무것도 하지 않는다.
    public static void CreateSupporterBoard()
    {
        string path = $"Assets/ACO_Addon/Prefabs/{ACO_HUDBuilder.SupporterBoardPrefabName}.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) { ACO_HUDBuilder.CreateSupporterBoardPrefab(); }
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        Transform interior = FindInterior();
        if (prefab == null || interior == null) { Debug.LogWarning("[ACO] 후원 자판기: 프리팹이나 함내(ACO_Interior)가 없습니다."); return; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, interior.parent);
        Undo.RegisterCreatedObjectUndo(go, "ACO supporter board");
        PlaceSupporterBoard(go.transform, interior);
        EditorSceneManager.MarkSceneDirty(go.scene);
        Debug.Log("[ACO] 후원 자판기 화면을 복도 자판기에 놓았습니다. Bake 하고 씬을 저장하세요.", go);
    }

    /// 화면 루트를 자판기 원점에 맞춘다(함내 크기 · 방향을 따른다).
    public static void PlaceSupporterBoard(Transform t, Transform interior)
    {
        Undo.RecordObject(t, "ACO supporter board place");
        t.SetPositionAndRotation(interior.TransformPoint(VendingLocal), interior.rotation);
        Vector3 s = interior.lossyScale;
        Vector3 parent = t.parent != null ? t.parent.lossyScale : Vector3.one;
        t.localScale = new Vector3(s.x / parent.x, s.y / parent.y, s.z / parent.z);
    }

    /// 화면이 자판기 자리에서 벗어났나(함내를 옮겼거나 레이아웃이 바뀜).
    public static bool SupporterBoardMisplaced(ACO_SupporterBoard b)
    {
        Transform interior = FindInterior();
        if (b == null || interior == null) { return false; }
        return (b.transform.position - interior.TransformPoint(VendingLocal)).sqrMagnitude > 0.0001f
            || Quaternion.Angle(b.transform.rotation, interior.rotation) > 0.1f;
    }

    private static Transform FindInterior()
    {
        foreach (GameObject r in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (Transform t in r.GetComponentsInChildren<Transform>(true)) { if (t.name == ACO_InteriorBuilder.PrefabName) { return t; } }
        }
        return null;
    }

    /// 후원 자판기 ↔ 진행도(다른 사람 칭호 확인) · 조종사 기록판(칭호 해금) · 이름표(다시 그리기).
    private static void BakeSupporter()
    {
        ACO_SupporterBoard board = Object.FindObjectOfType<ACO_SupporterBoard>(true);
        ACO_PlayerProgress progress = Object.FindObjectOfType<ACO_PlayerProgress>(true);
        ACO_PilotRecord rec = Object.FindObjectOfType<ACO_PilotRecord>(true);
        ACO_PilotTag tags = Object.FindObjectOfType<ACO_PilotTag>(true);
        if (progress != null && progress.Supporter != board) { progress.Supporter = board; MarkChanged(progress); }
        foreach (ACO_PilotRecord r in Object.FindObjectsOfType<ACO_PilotRecord>(true)) { if (r.Supporter != board) { r.Supporter = board; MarkChanged(r); } }
        if (board == null) { return; }
        if (board.Progress != progress || board.Record != rec || board.Tags != tags)
        {
            board.Progress = progress;
            board.Record = rec;
            board.Tags = tags;
            MarkChanged(board);
        }
        foreach (ACO_SupporterButton b in board.GetComponentsInChildren<ACO_SupporterButton>(true)) { if (b.Board != board) { b.Board = board; MarkChanged(b); } }
        // 음료(6-452): 보드 · 진행도(크레딧 · 조종석 여부). 캔 → 자판기는 프리팹이 잇는다
        foreach (ACO_VendingDrinks d in board.transform.root.GetComponentsInChildren<ACO_VendingDrinks>(true))
        {
            if (d.Board != board || d.Progress != progress) { d.Board = board; d.Progress = progress; MarkChanged(d); }
            if (board.Drinks != d) { board.Drinks = d; MarkChanged(board); }
        }
        if (board.Product == null) { Debug.LogWarning("[ACO] 후원 자판기: 상품(UdonProduct)이 비어 있어 \"준비 중\"으로 보입니다.", board); }
    }
}
