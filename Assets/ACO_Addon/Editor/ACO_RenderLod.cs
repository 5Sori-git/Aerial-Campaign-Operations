using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ACO;

/// 6-409 항모 주변 거리 숨김(사용자 2026-12-05 — VR에서 항모를 보면 끊긴다는 문의): 유니티 LODGroup 하나짜리(LOD0 + 컬링)로
/// 멀리서는 그리기만 끈다 — 오브젝트 · 콜라이더 · 스크립트 · 소리는 그대로, 카메라마다(관전 · 줌 카메라 포함) 엔진이 계산한다.
///  - 함내 격실(해저 250m): 격실 상자 안의 렌더러 전부(다른 루트의 격실 패널 포함) — 약 200m
///  - 갑판 요원(NPC_CatapultCrew · NPC_LaunchOperator 프리팹, 사람마다) — 약 500m
///  - 격납고 안(Hanger 루트의 바로 아래 묶음마다 — 꾸밈 · 미리보기 기체 · 전시 기체) — 약 300m
/// 거리는 화면 크기 기준이라 VR 세로 시야각 RefFov · VRChat LOD 배율 RefBias로 맞췄다 — 데스크톱(시야각 60°)은 약 2배 멀리서 숨는다.
/// 격납고 장비(SpawnEnv/DECO)는 원래 LODGroup이 있어 건드리지 않는다. Setup Check가 빠졌거나 낡은 것을 찾아 [고치기] = Apply.
public static class ACO_RenderLod
{
    public const float InteriorDistance = 200f;
    public const float CrewDistance = 500f;
    public const float HangarDistance = 300f;
    private const float RefFov = 100f;    // VR 세로 시야각(°)
    private const float RefBias = 2f;     // VRChat 품질(VRC High)의 LOD Bias
    private const float BoxMargin = 1f;   // 격실 상자 밖 이만큼(m)까지 격실 것으로 친다(벽에 붙은 패널)
    private const float MaxPartSize = 60f; // 이보다 큰 렌더러는 화면 덮개 · 따라다니는 효과로 보고 넣지 않는다
    private const string HangarRoot = "Hanger============";
    private static readonly string[] CrewPrefabs =
    {
        "Assets/ACO_Addon/Prefabs/NPC_CatapultCrew.prefab",
        "Assets/ACO_Addon/Prefabs/NPC_LaunchOperator.prefab",
    };

    [MenuItem("ACO/Environment/Apply Carrier Distance LOD")]
    public static void Apply()
    {
        int crew = 0, scene = 0;
        foreach (string path in CrewPrefabs)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) { continue; }
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                int c = 0;
                foreach (Animator a in root.GetComponentsInChildren<Animator>(true))
                {
                    if (SetGroup(a.gameObject, a.GetComponentsInChildren<Renderer>(true), CrewDistance)) { c++; }
                }
                if (c > 0) { PrefabUtility.SaveAsPrefabAsset(root, path); crew += c; }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        foreach (Target t in SceneTargets())
        {
            if (SetGroup(t.Host, t.Renderers.ToArray(), t.Distance)) { scene++; }
        }
        if (scene > 0) { EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene()); }
        Debug.Log($"[ACO] 항모 주변 거리 숨김(LOD): 갑판 요원 {crew}명 · 씬 묶음 {scene}개를 고쳤습니다(격실 {InteriorDistance:0}m · 요원 {CrewDistance:0}m · 격납고 {HangarDistance:0}m — VR 기준).");
    }

    /// 빠졌거나 낡은(렌더러 목록 · 거리가 다른) 묶음이 있으면 설명을, 없으면 null.
    public static string Problem()
    {
        var bad = new List<string>();
        foreach (string path in CrewPrefabs)
        {
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null) { continue; }
            foreach (Animator a in asset.GetComponentsInChildren<Animator>(true))
            {
                if (!Matches(a.gameObject, a.GetComponentsInChildren<Renderer>(true), CrewDistance)) { bad.Add(asset.name + "/" + a.name); }
            }
        }
        foreach (Target t in SceneTargets())
        {
            if (!Matches(t.Host, t.Renderers.ToArray(), t.Distance)) { bad.Add(t.Host.name); }
        }
        if (bad.Count == 0) { return null; }
        return string.Join(", ", bad.Count > 6 ? bad.GetRange(0, 6) : bad) + (bad.Count > 6 ? $" 외 {bad.Count - 6}개" : "");
    }

    private class Target
    {
        public GameObject Host;
        public List<Renderer> Renderers = new List<Renderer>();
        public float Distance;
    }

    private static List<Target> SceneTargets()
    {
        var list = new List<Target>();
        // 함내 격실: 격실 상자 안(벽 패널 여유 BoxMargin)에 있는 렌더러 — 들고 다니는 것(Rigidbody 아래)은 뺀다
        ACO_InteriorZone zone = Object.FindObjectOfType<ACO_InteriorZone>(true);
        GameObject interior = zone != null ? FindRoot(zone.transform) : null;
        if (interior != null && zone.Boxes != null)
        {
            var t = new Target { Host = interior, Distance = InteriorDistance };
            foreach (Renderer r in Object.FindObjectsOfType<Renderer>(true))
            {
                if (!r.gameObject.scene.IsValid() || Moving(r) || OtherGroup(r, interior)) { continue; }
                Vector3 p = r.bounds.size == Vector3.zero ? r.transform.position : r.bounds.center;
                if (InBoxes(zone.Boxes, p)) { t.Renderers.Add(r); }
            }
            if (t.Renderers.Count > 0) { list.Add(t); }
        }
        // 격납고 안: Hanger 루트 바로 아래 묶음마다
        GameObject hangar = GameObject.Find(HangarRoot);
        if (hangar != null)
        {
            foreach (Transform c in hangar.transform)
            {
                var t = new Target { Host = c.gameObject, Distance = HangarDistance };
                foreach (Renderer r in c.GetComponentsInChildren<Renderer>(true))
                {
                    if (Moving(r) || OtherGroup(r, c.gameObject)) { continue; }
                    t.Renderers.Add(r);
                }
                if (t.Renderers.Count > 0) { list.Add(t); }
            }
        }
        return list;
    }

    /// 다른 곳으로 옮겨 다니거나 화면 전체에 그리는 것 — 묶음의 기준점에서 거리를 재면 엉뚱하게 숨는다:
    /// 들고 다니는 것(Rigidbody 아래), 카메라에 붙은 효과(관전 카메라의 하늘 돔 · 비 · 구름), 화면 전체 덮개(bounds가 아주 큰 것 — 고글 · 스트림 화면).
    private static bool Moving(Renderer r)
    {
        if (r.GetComponentInParent<Rigidbody>(true) != null || r.GetComponentInParent<Camera>(true) != null) { return true; }
        Vector3 s = r.bounds.size;
        return Mathf.Max(s.x, s.y, s.z) > MaxPartSize;
    }

    private static GameObject FindRoot(Transform zone)
    {
        Transform t = zone;
        while (t.parent != null) { t = t.parent; }
        return t.gameObject;
    }

    private static bool InBoxes(Transform[] boxes, Vector3 p)
    {
        foreach (Transform b in boxes)
        {
            if (!b) { continue; }
            Vector3 l = b.InverseTransformPoint(p);
            Vector3 s = b.lossyScale;
            if (Mathf.Abs(l.x * s.x) <= Mathf.Abs(s.x) * 0.5f + BoxMargin
                && Mathf.Abs(l.y * s.y) <= Mathf.Abs(s.y) * 0.5f + BoxMargin
                && Mathf.Abs(l.z * s.z) <= Mathf.Abs(s.z) * 0.5f + BoxMargin) { return true; }
        }
        return false;
    }

    /// 다른 LODGroup(우리 묶음이 아닌 것)에 이미 든 렌더러 — 원래 있던 LOD를 덮어쓰지 않는다.
    private static bool OtherGroup(Renderer r, GameObject host)
    {
        LODGroup g = r.GetComponentInParent<LODGroup>(true);
        if (g == null || g.gameObject == host) { return false; }
        foreach (LOD lod in g.GetLODs())
        {
            foreach (Renderer x in lod.renderers) { if (x == r) { return true; } }
        }
        return false;
    }

    private static float Height(LODGroup g, float distance)
    {
        Vector3 s = g.transform.lossyScale;
        float size = g.size * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
        float h = size * 0.5f * RefBias / (distance * Mathf.Tan(RefFov * 0.5f * Mathf.Deg2Rad));
        return Mathf.Clamp(h, 0.0001f, 0.99f);
    }

    private static bool Matches(GameObject host, Renderer[] renderers, float distance)
    {
        LODGroup g = host.GetComponent<LODGroup>();
        if (g == null) { return false; }
        LOD[] lods = g.GetLODs();
        if (lods.Length != 1) { return false; }
        var have = new HashSet<Renderer>();
        foreach (Renderer r in lods[0].renderers) { if (r != null) { have.Add(r); } }
        if (!have.SetEquals(renderers)) { return false; }
        return Mathf.Abs(lods[0].screenRelativeTransitionHeight - Height(g, distance)) <= Height(g, distance) * 0.02f;
    }

    private static bool SetGroup(GameObject host, Renderer[] renderers, float distance)
    {
        if (Matches(host, renderers, distance)) { return false; }
        LODGroup g = host.GetComponent<LODGroup>();
        if (g == null) { g = host.scene.IsValid() && !EditorSceneManager.IsPreviewScene(host.scene) ? Undo.AddComponent<LODGroup>(host) : host.AddComponent<LODGroup>(); }
        else if (host.scene.IsValid() && !EditorSceneManager.IsPreviewScene(host.scene)) { Undo.RecordObject(g, "ACO distance LOD"); }
        g.fadeMode = LODFadeMode.None;
        g.animateCrossFading = false;
        g.SetLODs(new[] { new LOD(0.01f, renderers) });
        FitBounds(g, host, renderers);
        g.SetLODs(new[] { new LOD(Height(g, distance), renderers) });
        FitBounds(g, host, renderers);   // SetLODs가 범위를 다시 잰다(꺼진 렌더러 · 화면 덮개까지) — 켜진 렌더러 범위로 되돌린다
        EditorUtility.SetDirty(g);
        if (PrefabUtility.IsPartOfPrefabInstance(g)) { PrefabUtility.RecordPrefabInstancePropertyModifications(g); }
        return true;
    }

    private static void FitBounds(LODGroup g, GameObject host, Renderer[] renderers)
    {
        // 범위는 켜진 렌더러로만 잰다 — 꺼진 렌더러의 bounds는 원점의 빈 상자라 RecalculateBounds가 원점까지 늘린다
        bool any = false;
        Bounds b = default;
        foreach (Renderer r in renderers)
        {
            if (r == null || r.bounds.size == Vector3.zero) { continue; }
            if (!any) { b = r.bounds; any = true; } else { b.Encapsulate(r.bounds); }
        }
        if (any)
        {
            Vector3 s = host.transform.lossyScale;
            float scale = Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z), 0.0001f);
            g.localReferencePoint = host.transform.InverseTransformPoint(b.center);
            g.size = Mathf.Max(b.size.x, b.size.y, b.size.z) / scale;
        }
        else { g.RecalculateBounds(); }
    }
}
