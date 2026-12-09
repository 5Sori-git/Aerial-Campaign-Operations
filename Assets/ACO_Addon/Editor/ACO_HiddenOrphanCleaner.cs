using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRC.SDKBase;
using VRC.SDKBase.Editor.BuildPipeline;
using VRC.Udon;

/// 숨은 빌드 고아 정리(6-360). 프리팹 빌더의 임시 루트(HideAndDontSave)는 delayCall에 지워지는데, 그 전에 재컴파일이 끼면 지우기를 잃는다.
/// 잃은 루트는 메모리에 숨은 채 남고, 리로드 뒤 안의 부품은 DontSaveInEditor가 빠져(플래그 57) 씬을 저장하면 씬 맨 위 고아로 저장된다
/// (2026-11-24: HYDRA 포탑 7종 x 4세트). 둘 다 하이어라키에 안 보이고 빌드에서 빠지는데, SAV 빌드 단계(SetEntityTargets)와 Bake는
/// 이들을 표적 목록에 넣어 VRChat에서 빈 칸(null)이 된다 — DFUNC_Gun이 그 칸을 읽다 멈춰 기총이 선택되지 않았다.
///  - 대상: 씬 맨 위 루트(또는 어느 씬에도 없는 에셋 아닌 루트) 중 HideInHierarchy + DontSaveInBuild이고 아래에 UdonBehaviour가 있는 것.
///    지금 delayCall을 기다리는 임시 루트(DestroyAfterSetup이 MarkPending으로 알린 것)는 뺀다 — 바로 지우면 U# 예외.
///  - 지우기 전에 씬 디스크립터 네트워크 ID 목록에서 그 오브젝트들과 이미 없어진 오브젝트 칸을 뺀다.
///  - SAV 조준 목록(10)보다 먼저(9) 빌드 때 돌고, Bake · Setup Check · 메뉴에서도 부른다.
public class ACO_HiddenOrphanCleaner : IVRCSDKBuildRequestedCallback
{
    public int callbackOrder => 9;

    private static readonly HashSet<int> Pending = new HashSet<int>();

    /// 프리팹 빌더 임시 루트 — 지워지기 전까지 건드리지 않는다.
    public static void MarkPending(int instanceId) { Pending.Add(instanceId); }
    public static void ClearPending(int instanceId) { Pending.Remove(instanceId); }

    public bool OnBuildRequested(VRCSDKRequestedBuildType requestedBuildType)
    {
        if (Clean() > 0) { EditorSceneManager.SaveScene(SceneManager.GetActiveScene()); }
        return true;
    }

    [MenuItem("ACO/Remove Hidden Build Orphans")]
    public static void CleanMenu()
    {
        int n = Clean();
        Debug.Log(n > 0 ? $"[ACO] 숨은 빌드 고아 {n}개를 지웠습니다. Bake 후 씬을 저장하세요." : "[ACO] 숨은 빌드 고아가 없습니다.");
    }

    /// 지금 씬의 숨은 고아 루트.
    public static List<GameObject> FindOrphans()
    {
        var list = new List<GameObject>();
        // 플레이 중에는 찾지 않는다 — ClientSim 등 다른 도구의 숨은 Udon 오브젝트까지 걸릴 수 있다(고아는 편집 중에만 생긴다)
        if (EditorApplication.isPlayingOrWillChangePlaymode) { return list; }
        Scene scene = SceneManager.GetActiveScene();
        foreach (GameObject g in Resources.FindObjectsOfTypeAll<GameObject>())
        {
            if (g == null || g.transform.parent != null || EditorUtility.IsPersistent(g)) { continue; }
            // 이 씬의 루트, 또는 어느 씬에도 없는 루트(리로드를 넘긴 HideAndDontSave 임시 루트는 씬 밖에 남는데 SAV SetEntityTargets는 씬을 따지지 않고 모은다)
            if (g.scene != scene && g.scene.IsValid()) { continue; }
            HideFlags f = g.hideFlags;
            if ((f & HideFlags.HideInHierarchy) == 0 || (f & HideFlags.DontSaveInBuild) == 0) { continue; }
            if (Pending.Contains(g.GetInstanceID())) { continue; }
            if (g.GetComponentInChildren<UdonBehaviour>(true) == null) { continue; }
            list.Add(g);
        }
        return list;
    }

    /// 고아를 지운다(네트워크 ID 목록에서도 뺀다). 지운 루트 수.
    public static int Clean()
    {
        List<GameObject> orphans = FindOrphans();
        var doomed = new HashSet<GameObject>();
        foreach (GameObject o in orphans)
        {
            foreach (Transform t in o.GetComponentsInChildren<Transform>(true)) { doomed.Add(t.gameObject); }
        }
        VRC_SceneDescriptor descriptor = Object.FindObjectOfType<VRC_SceneDescriptor>();
        if (descriptor != null && descriptor.NetworkIDCollection != null)
        {
            int before = descriptor.NetworkIDCollection.Count;
            descriptor.NetworkIDCollection = descriptor.NetworkIDCollection.Where(p => p.gameObject != null && !doomed.Contains(p.gameObject)).ToList();
            if (descriptor.NetworkIDCollection.Count != before)
            {
                Debug.Log($"[ACO] 숨은 빌드 고아: 네트워크 ID {before - descriptor.NetworkIDCollection.Count}개(고아 · 없어진 오브젝트)를 뺐습니다.", descriptor);
                EditorUtility.SetDirty(descriptor);
                if (PrefabUtility.IsPartOfPrefabInstance(descriptor)) { PrefabUtility.RecordPrefabInstancePropertyModifications(descriptor); }
                EditorSceneManager.MarkSceneDirty(descriptor.gameObject.scene);
            }
        }
        if (orphans.Count == 0) { return 0; }
        foreach (GameObject o in orphans)
        {
            Debug.Log($"[ACO] 숨은 빌드 고아를 지웁니다: '{o.name}' (위치 {o.transform.position}, 플래그 {o.hideFlags}).");
            Object.DestroyImmediate(o);
        }
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        return orphans.Count;
    }
}
