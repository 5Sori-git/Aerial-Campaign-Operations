using System.Collections.Generic;
using System.Linq;
using ACO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// 격납고 보급 상자(6-367) 씬 설치:
///  - Place: 프리팹(없으면 만든다)을 데칼 스튜디오 왼쪽(보는 사람 기준) 바닥에 놓는다 — 스튜디오와 같은 방향(상자 앞 = 스튜디오 앞). 옮겨 둔 뒤에는 다시 놓지 않는다.
///  - InstallModel: 미니 기체(약 1/20) — E형(바퀴 올림 · 캐노피 닫힘)의 스킨 메시를 정지 메시로 구워 상자의 GachaModel 아래에 둔다.
///    몸통 · 캐노피는 도장 마스크 메시라 도장 머티리얼 칸이 그대로 칠해진다. 메시는 유료 모델 파생이라 MaskDir(git 제외).
public static class ACO_SupplyCrateInstaller
{
    private const string PrefabPath = "Assets/ACO_Addon/Prefabs/" + ACO_HUDBuilder.SupplyCratePrefabName + ".prefab";
    private const string ModelHolder = "Aircraft";
    private const float ModelScale = 0.048f;                                  // 18.3m → 약 0.88m — 돌 때 기수가 열린 뚜껑(경첩 앞 0.49m)과 상자 벽(0.47m) 안쪽
    private static readonly Vector3 AircraftCenter = new Vector3(3.34f, 1.8f, 9.5f);   // E 루트 로컬(도장 미리보기 도구와 같은 값)
    public const int ModelVersion = 2;

    public static ACO_SupplyCrate Find() { return Object.FindObjectOfType<ACO_SupplyCrate>(true); }

    public static void Place()
    {
        if (Find() != null) { return; }
        if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null) { ACO_HUDBuilder.CreateSupplyCratePrefab(); }
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (asset == null) { Debug.LogError("[ACO] 보급 상자: 프리팹을 만들지 못했습니다."); return; }
        ACO_DecalStudio studio = Object.FindObjectOfType<ACO_DecalStudio>(true);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, SceneManagerActive());
        Undo.RegisterCreatedObjectUndo(go, "ACO supply crate");
        if (studio != null)
        {
            Transform t = studio.transform;
            Quaternion yaw = Quaternion.Euler(0f, t.eulerAngles.y, 0f);
            Vector3 p = t.position + yaw * new Vector3(2.8f, 0f, 0.3f);   // 스튜디오 +X(보는 사람 왼쪽) 2.8m, 앞 0.3m
            if (t.parent != null) { go.transform.SetParent(t.parent, true); }
            go.transform.SetPositionAndRotation(new Vector3(p.x, Floor(p, t.position.y), p.z), yaw);
        }
        else { Debug.LogWarning("[ACO] 보급 상자: 데칼 스튜디오가 없어 원점에 놓았습니다 — 격납고로 옮기세요.", go); }
        EditorSceneManager.MarkSceneDirty(go.scene);
        Debug.Log("[ACO] 보급 상자를 데칼 스튜디오 옆에 놓았습니다 — 자리는 씬에서 옮겨도 됩니다.", go);
    }

    private static UnityEngine.SceneManagement.Scene SceneManagerActive() { return UnityEngine.SceneManagement.SceneManager.GetActiveScene(); }

    private static float Floor(Vector3 p, float near)
    {
        RaycastHit[] hits = Physics.RaycastAll(new Vector3(p.x, near + 2f, p.z), Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.NaN;
        foreach (RaycastHit h in hits) { if (float.IsNaN(best) || h.point.y > best) { best = h.point.y; } }
        return float.IsNaN(best) ? near - 1f : best;
    }

    /// 미니 기체가 지금 판으로 들어 있나(상자가 없으면 해당 없음).
    public static bool ModelCurrent()
    {
        ACO_SupplyCrate c = Find();
        if (c == null || c.ModelRoot == null) { return true; }
        Transform h = c.ModelRoot.Find(ModelHolder);
        if (h == null || c.ModelRenderers == null || c.ModelRenderers.Length == 0) { return false; }
        if (c.ModelRenderers.Any(r => r == null)) { return false; }
        foreach (MeshFilter mf in h.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) { return false; }
            string path = AssetDatabase.GetAssetPath(mf.sharedMesh);
            if (!path.StartsWith(ACO_PaintInstaller.MaskDir)) { return false; }
            AssetImporter imp = AssetImporter.GetAtPath(path);
            if (imp == null || imp.userData != "gacha=" + ModelVersion) { return false; }
        }
        return true;
    }

    public static void InstallModel()
    {
        ACO_SupplyCrate crate = Find();
        if (crate == null || crate.ModelRoot == null) { return; }
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        if (asset == null) { Debug.LogError("[ACO] 보급 상자: E형 프리팹이 없습니다."); return; }
        var scene = EditorSceneManager.NewPreviewScene();
        var parts = new List<(string name, Mesh mesh, Vector3 pos, Quaternion rot, Material[] mats, bool painted)>();
        try
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
            var v = go.GetComponentInChildren<ACO_AirframeVariant>(true);
            ACO_PaintInstaller.ShowAirframe(v, ACO_AirframeVariant.TYPE_E);
            Animator an = go.GetComponentsInChildren<Animator>(true).FirstOrDefault(a => a.runtimeAnimatorController != null);
            if (an != null)
            {
                foreach (AnimationClip c in an.runtimeAnimatorController.animationClips)
                {
                    if (c.name == "FA-18F_GearUp") { c.SampleAnimation(an.gameObject, c.length); }
                    if (c.name == "FA-18F_CanopyOpen" || c.name == "FA-18F_TailHook" || c.name == "FA-18F_PROBE") { c.SampleAnimation(an.gameObject, 0f); }
                }
            }
            ACO_VehiclePaint vp = go.GetComponentInChildren<ACO_VehiclePaint>(true);
            Transform root = go.transform;
            foreach (SkinnedMeshRenderer s in go.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (s.sharedMesh == null || s.name.ToLower().Contains("gear")) { continue; }
                var m = new Mesh { name = "Gacha_" + s.name };
                s.BakeMesh(m, true);
                Material[] mats = s.sharedMaterials;
                bool isPainted = false;
                int k = vp != null && vp.Renderers != null ? System.Array.IndexOf(vp.Renderers, s) : -1;
                if (k >= 0 && vp.Slots[k] >= 0 && vp.Slots[k] < mats.Length && vp.PaintMaterials[k] != null)
                {
                    mats = (Material[])mats.Clone();
                    mats[vp.Slots[k]] = vp.PaintMaterials[k];
                    isPainted = true;
                }
                parts.Add((s.name, m, root.InverseTransformPoint(s.transform.position), Quaternion.Inverse(root.rotation) * s.transform.rotation, mats, isPainted));
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }

        Transform old = crate.ModelRoot.Find(ModelHolder);
        if (old != null) { Undo.DestroyObjectImmediate(old.gameObject); }
        var holder = new GameObject(ModelHolder);
        Undo.RegisterCreatedObjectUndo(holder, "ACO gacha model");
        holder.transform.SetParent(crate.ModelRoot, false);
        holder.transform.localScale = Vector3.one * ModelScale;
        holder.transform.localPosition = -AircraftCenter * ModelScale;
        var painted = new List<Renderer>();
        foreach (var p in parts)
        {
            Mesh saved = SaveMesh(p.mesh, "Gacha_" + p.name.Replace('.', '_'));
            var g = new GameObject(p.name);
            g.transform.SetParent(holder.transform, false);
            g.transform.localPosition = p.pos;
            g.transform.localRotation = p.rot;
            g.AddComponent<MeshFilter>().sharedMesh = saved;
            var mr = g.AddComponent<MeshRenderer>();
            mr.sharedMaterials = p.mats;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (p.painted) { painted.Add(mr); }
        }
        Undo.RecordObject(crate, "ACO gacha model");
        crate.ModelRenderers = painted.ToArray();
        UdonSharpEditor.UdonSharpEditorUtility.CopyProxyToUdon(crate);
        PrefabUtility.RecordPrefabInstancePropertyModifications(crate);
        EditorUtility.SetDirty(crate);
        EditorSceneManager.MarkSceneDirty(crate.gameObject.scene);
        Debug.Log($"[ACO] 보급 상자 미니 기체: 메시 {parts.Count}개(칠하는 렌더러 {painted.Count}개)를 넣었습니다.", crate);
    }

    /// MaskDir에 저장(있으면 내용만 바꿔 GUID 유지). userData = 판 번호.
    private static Mesh SaveMesh(Mesh m, string name)
    {
        string path = $"{ACO_PaintInstaller.MaskDir}/{name}.asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
        {
            EditorUtility.CopySerialized(m, existing);
            existing.name = name;
            EditorUtility.SetDirty(existing);
            m = existing;
        }
        else
        {
            m.name = name;
            AssetDatabase.CreateAsset(m, path);
        }
        AssetDatabase.SaveAssets();
        AssetImporter imp = AssetImporter.GetAtPath(path);
        if (imp != null && imp.userData != "gacha=" + ModelVersion) { imp.userData = "gacha=" + ModelVersion; imp.SaveAndReimport(); }
        return AssetDatabase.LoadAssetAtPath<Mesh>(path);
    }
}
