using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ACO;

/// 6-410 VLS · SAM 미사일 수명(사용자 2026-12-06 — "락온 거리까지 수명의 50%" → "프리팹 수명으로, DFUNC처럼 런처에서 넘겨주는 방식"):
/// 발사대(ACO_MissileLauncher.MissileLifetime)에 수명을 적어 두고 쏠 때 탄에 넣는다.
///  - 적 SAM 사이트의 발사대(플레이어 기체 25 · 아군 함선 26 레이어를 노림 — 전함 대함 발사대 포함, 사용자 "대함발사대도 거리랑 맞춰줘"): 락온 거리(DetectRange)까지 직선으로 가는 시간 ÷ LifeFraction(0.1초 단위)
///  - 아군 SAM 사이트 발사대(아군 기함 · 아군 항모 방공 — 적 레이어를 노림)와 스칼렛1 VLS(MMP): 지금 쓰는 탄의 수명 그대로
/// 시간은 멈춘 발사대 기준(콜드 런치 사출 · 중력, 가속, 최고 속도) — 선회 · 모기체 속도는 넣지 않는다.
/// Setup Check가 빠졌거나 맞지 않는 발사대(빌더로 다시 만들었거나 락온 거리 · 탄을 바꿈)를 찾아 [고치기] = Apply.
public static class ACO_VlsLifetime
{
    public const float LifeFraction = 0.5f;
    private const int EnemyTargetMask = (1 << 25) | (1 << 26);   // 플레이어 기체 · 아군 함선 — 이걸 노리면 적 발사대
    private const string ScarletVlsMissile = "ACO_Missile_ScarletMMP";
    private const string PrefabDir = "Assets/ACO_Addon/Prefabs";

    [MenuItem("ACO/Units/Apply VLS Missile Lifetime")]
    public static void Apply()
    {
        int prefabs = 0, launchers = 0;
        foreach (string path in PrefabPaths())
        {
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null || !HasMismatch(asset)) { continue; }
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                int c = 0;
                foreach (ACO_MissileLauncher ml in root.GetComponentsInChildren<ACO_MissileLauncher>(true))
                {
                    float want = Expected(ml, root);
                    if (want < 0f || Mathf.Abs(ml.MissileLifetime - want) <= 0.05f) { continue; }
                    ml.MissileLifetime = want;
                    c++;
                }
                if (c > 0) { PrefabUtility.SaveAsPrefabAsset(root, path); prefabs++; launchers += c; }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        int scene = 0;
        foreach (ACO_MissileLauncher ml in Object.FindObjectsOfType<ACO_MissileLauncher>(true))
        {
            if (!ml.gameObject.scene.IsValid()) { continue; }
            float want = Expected(ml, ml.transform.root.gameObject);
            if (want < 0f || Mathf.Abs(ml.MissileLifetime - want) <= 0.05f) { continue; }
            Undo.RecordObject(ml, "ACO VLS missile lifetime");
            ml.MissileLifetime = want;
            EditorUtility.SetDirty(ml);
            if (PrefabUtility.IsPartOfPrefabInstance(ml)) { PrefabUtility.RecordPrefabInstancePropertyModifications(ml); }
            scene++;
        }
        if (scene > 0) { EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene()); }
        Debug.Log($"[ACO] VLS 미사일 수명(6-410): 프리팹 {prefabs}개의 발사대 {launchers}곳, 씬 발사대 {scene}곳을 맞췄습니다(적 VLS = 락온 거리까지 수명의 {LifeFraction * 100f:0}%).");
    }

    /// 빠졌거나 맞지 않는 발사대가 있으면 설명을, 없으면 null.
    public static string Problem()
    {
        var bad = new List<string>();
        foreach (string path in PrefabPaths())
        {
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset != null && HasMismatch(asset)) { bad.Add(asset.name); }
        }
        var seen = new HashSet<string>();
        foreach (ACO_MissileLauncher ml in Object.FindObjectsOfType<ACO_MissileLauncher>(true))
        {
            if (!ml.gameObject.scene.IsValid()) { continue; }
            float want = Expected(ml, ml.transform.root.gameObject);
            if (want < 0f || Mathf.Abs(ml.MissileLifetime - want) <= 0.05f) { continue; }
            GameObject owner = PrefabUtility.GetOutermostPrefabInstanceRoot(ml.gameObject);
            string name = "씬 " + (owner != null ? owner.name : ml.transform.root.name);
            if (seen.Add(name)) { bad.Add(name); }
        }
        if (bad.Count == 0) { return null; }
        return string.Join(", ", bad.Count > 6 ? bad.GetRange(0, 6) : bad) + (bad.Count > 6 ? $" 외 {bad.Count - 6}개" : "");
    }

    private static IEnumerable<string> PrefabPaths()
    {
        foreach (string guid in AssetDatabase.FindAssets("NPC_ t:Prefab", new[] { PrefabDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (System.IO.Path.GetFileName(path).StartsWith("NPC_")) { yield return path; }
        }
    }

    private static bool HasMismatch(GameObject root)
    {
        foreach (ACO_MissileLauncher ml in root.GetComponentsInChildren<ACO_MissileLauncher>(true))
        {
            float want = Expected(ml, root);
            if (want >= 0f && Mathf.Abs(ml.MissileLifetime - want) > 0.05f) { return true; }
        }
        return false;
    }

    /// 이 발사대에 넣을 수명(초). 대상이 아니면 −1(전투기 · 윙맨 미사일 등 — 0 그대로 두고 탄 수명을 쓴다).
    public static float Expected(ACO_MissileLauncher ml, GameObject root)
    {
        if (ml == null || ml.AAM == null) { return -1f; }
        ACO_Missile m = ml.AAM.GetComponent<ACO_Missile>();
        if (m == null) { return -1f; }
        ACO_SAMSite sam = SiteOf(ml, root);
        if (sam == null) { return ml.AAM.name == ScarletVlsMissile ? Round(m.MaxLifetime) : -1f; }
        if ((sam.TargetLayers.value & EnemyTargetMask) == 0) { return Round(m.MaxLifetime); }
        Transform lp = ml.LaunchPoints != null && ml.LaunchPoints.Length > 0 && ml.LaunchPoints[0] != null ? ml.LaunchPoints[0] : ml.transform;
        return Round(TimeToDistance(m, lp.forward, sam.DetectRange) / LifeFraction);
    }

    private static ACO_SAMSite SiteOf(ACO_MissileLauncher ml, GameObject root)
    {
        foreach (ACO_SAMSite s in root.GetComponentsInChildren<ACO_SAMSite>(true))
        {
            if (s.MissileLauncher == ml) { return s; }
            // 비워 두면 시작할 때 자식에서 찾는다(ACO_SAMSite.Init)
            if (s.MissileLauncher == null && s.GetComponentInChildren<ACO_MissileLauncher>(true) == ml) { return s; }
        }
        return null;
    }

    private static float Round(float seconds) { return Mathf.Round(seconds * 10f) / 10f; }

    /// 멈춘 발사대에서 forward로 쏜 탄이 직선으로 distance(m)를 가는 시간(초) — ACO_Missile의 콜드 런치 · 점화 · 가속과 같은 규칙.
    public static float TimeToDistance(ACO_Missile m, Vector3 forward, float distance)
    {
        float t = 0f;
        float v = m.LaunchSpeed;
        if (m.ColdLaunchTime > 0f)
        {
            Vector3 cv = forward.normalized * m.ColdLaunchSpeed + m.ColdLaunchKick + Physics.gravity * (m.ColdLaunchGravity * m.ColdLaunchTime);
            v = cv.magnitude;
            t = m.ColdLaunchTime;
        }
        float vMax = Mathf.Max(m.MaxSpeed, v);
        if (m.Acceleration <= 0f || v >= vMax) { return t + distance / Mathf.Max(v, 1f); }
        float accelTime = (vMax - v) / m.Acceleration;
        float accelDist = (v + vMax) * 0.5f * accelTime;
        if (distance <= accelDist) { return t + (Mathf.Sqrt(v * v + 2f * m.Acceleration * distance) - v) / m.Acceleration; }
        return t + accelTime + (distance - accelDist) / vMax;
    }
}
