using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using ACO;

/// 항모 착함 등화(6-396): 경사갑판 중심선(하늘색) · 가장자리(노란색) · LRLS(장거리 정렬 장치 — 선미 끝, 좌우 벗어남에 따라 주황 · 빨강 · 초록 · 깜빡임).
/// 선미 드롭 등(빨간 세로줄)은 사용자 요청으로 뺐다(6-396 같은 날).
/// 비행 HUD의 ILS 기준(Bake가 채운 IlsAim · IlsDir — 착함 와이어)으로 축을 잡고, 갑판 · 함체는 레이캐스트로 찾는다.
/// 씬 루트 "ACO_DeckLights"(메시 하나 · 셰이더 ACO/DeckLights, 월드 좌표 그대로 — 항모는 움직이지 않는다). 다시 만들면 메시만 새로.
/// 밝기는 날씨가 정한다(ACO_Weather.DeckLights · DeckLightLevel — Bake가 잇는다). LRLS 축은 머티리얼에 넣는다(_LrlsAim · _LrlsDir — ILS가 바뀌면 다시 만든다).
public static class ACO_DeckLightsBuilder
{
    public const string ObjectName = "ACO_DeckLights";
    private const string MaterialPath = "Assets/ACO_Addon/Generated/ACO_DeckLights.mat";
    private const string MeshPath = "Assets/ACO_Addon/Generated/ACO_DeckLightsMesh.asset";

    private const float Spacing = 15f;        // 중심선 · 가장자리 간격(m)
    private const float EdgeOffset = 12f;     // 가장자리 등: 중심선 좌우(m) — 칠해진 갑판선 모델이 없을 때
    private const float DeckLift = 0.08f;     // 갑판 위 높이(m)

    private const float LrlsAbove = 1.2f;     // LRLS: 선미 끝 갑판 위(m)
    private const float LrlsSize = 0.8f;      // LRLS 가까이서 크기(m)

    // 중심선은 하늘색 — 흰 등은 흰 안개 위에서 안 보인다(6-396 확인)
    private static readonly Color CenterColor = new Color(0.35f, 0.85f, 1f);
    private static readonly Color EdgeColor = new Color(1f, 0.72f, 0.25f);


    // 항모 모델 HZI_CVN-30의 칠해진 경사갑판(위에서 찍은 사진의 노란 선 · 흰 이중선 픽셀로 쟀다, 6-396) — 모델 로컬 단위(스케일 4.5배로 놓여 있다)
    //  - 노란 중심선: 방향 = 모델 축에서 166°(선체 축에서 14°), 로컬 z = 0에서 x = 5.092
    //  - 가장자리 흰 이중선 가운데: 노란 선에서 왼쪽 2.4733 · 오른쪽 2.5489(대칭이 아니다 — 월드 11.13m · 11.47m)
    public const string PaintedDeckModel = "HZI_CVN-30";
    private const float PaintedDeckLocalYaw = 166f;
    private const float PaintedLineLocalX0 = 5.092f;
    private const float PaintedEdgeLeft = 2.4733f;
    private const float PaintedEdgeRight = 2.5489f;

    /// 씬 루트의 HZI_CVN-30 항모 모델(켜진 것), 없으면 null.
    public static Transform PaintedDeckModelRoot()
    {
        foreach (GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (root.activeInHierarchy && root.name.StartsWith(PaintedDeckModel)) { return root.transform; }
        }
        return null;
    }

    /// 칠해진 경사갑판선 방향(수평, 단위 벡터) — 모델이 없으면 zero. Bake LinkIls가 ILS 착함 방향으로 쓴다.
    public static Vector3 PaintedDeckDir()
    {
        Transform m = PaintedDeckModelRoot();
        if (m == null) { return Vector3.zero; }
        Vector3 d = m.rotation * (Quaternion.Euler(0f, PaintedDeckLocalYaw, 0f) * Vector3.forward);
        d.y = 0f;
        return d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.zero;
    }

    /// 등화 축: 목표점(와이어)을 칠해진 노란 선 위로 옆으로 옮긴 점(모델이 없으면 목표점 그대로) + 가장자리 등 좌우 거리(m).
    public static Vector3 AxisPoint(Vector3 aim, Vector3 dir, out float edgeLeft, out float edgeRight)
    {
        edgeLeft = EdgeOffset;
        edgeRight = EdgeOffset;
        Transform m = PaintedDeckModelRoot();
        if (m == null) { return aim; }
        float scale = m.lossyScale.x;
        Vector3 linePoint = m.TransformPoint(new Vector3(PaintedLineLocalX0, 0f, 0f));
        Vector3 right = Vector3.Cross(Vector3.up, dir);
        Vector3 d = linePoint - aim;
        d.y = 0f;
        edgeLeft = PaintedEdgeLeft * scale;
        edgeRight = PaintedEdgeRight * scale;
        return aim + right * Vector3.Dot(d, right);
    }

    public static GameObject Find()
    {
        foreach (GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (root.name == ObjectName) { return root; }
        }
        return null;
    }

    public static Material LoadMaterial() { return AssetDatabase.LoadAssetAtPath<Material>(MaterialPath); }

    /// Setup Check: 착함 와이어(ILS 목표점)가 있는데 등화가 없으면 true.
    public static bool Missing()
    {
        ACO_FlightHud hud = Object.FindObjectOfType<ACO_FlightHud>(true);
        return hud != null && hud.IlsAim != null && Find() == null;
    }

    /// Setup Check: 등화는 있는데 LRLS 축(머티리얼)이 지금 ILS와 다르면 true — Bake로 ILS가 바뀐 뒤 다시 만들어야 한다.
    public static bool Stale()
    {
        ACO_FlightHud hud = Object.FindObjectOfType<ACO_FlightHud>(true);
        Material mat = LoadMaterial();
        if (hud == null || hud.IlsAim == null || Find() == null || mat == null || !mat.HasProperty("_LrlsDir")) { return false; }
        Vector3 dir = hud.IlsDir;
        dir.y = 0f;
        if (dir.sqrMagnitude < 1e-4f) { return false; }
        dir.Normalize();
        Vector3 axis = AxisPoint(hud.IlsAim.position, dir, out _, out _);
        Vector4 md = mat.GetVector("_LrlsDir");
        Vector4 ma = mat.GetVector("_LrlsAim");
        return Vector3.Angle(dir, new Vector3(md.x, 0f, md.z)) > 0.05f || (new Vector3(ma.x, ma.y, ma.z) - axis).sqrMagnitude > 0.01f;
    }

    [MenuItem("ACO/Environment/Build Carrier Deck Lights")]
    public static void Build()
    {
        ACO_FlightHud hud = Object.FindObjectOfType<ACO_FlightHud>(true);
        if (hud == null || hud.IlsAim == null)
        {
            Debug.LogWarning("[ACO] 착함 등화: 비행 HUD의 ILS 목표점(착함 와이어)이 없습니다 — Bake를 먼저 하세요.");
            return;
        }
        Vector3 dir = hud.IlsDir;
        dir.y = 0f;
        if (dir.sqrMagnitude < 1e-4f) { Debug.LogWarning("[ACO] 착함 등화: ILS 착함 방향이 비어 있습니다 — Bake를 먼저 하세요."); return; }
        dir.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, dir);
        // 축 = 칠해진 노란 선(와이어 가운데에서 옆으로 0.24m), 가장자리 = 흰 이중선 가운데
        Vector3 aim = AxisPoint(hud.IlsAim.position, dir, out float edgeLeft, out float edgeRight);

        // 갑판: 목표점 바로 위에서 내려 쏜 첫 면
        if (!Physics.Raycast(new Vector3(aim.x, aim.y + 60f, aim.z), Vector3.down, out RaycastHit deckHit, 120f, ~0, QueryTriggerInteraction.Ignore))
        {
            Debug.LogWarning("[ACO] 착함 등화: 목표점 아래에서 갑판을 찾지 못했습니다.");
            return;
        }
        float deckY = deckHit.point.y;
        int mask = 1 << deckHit.collider.gameObject.layer;

        // 경사갑판 범위(목표점에서 착함 방향 거리 s): 목표점에서 앞뒤로 갑판이 이어진 곳까지
        float sMin = 0f, sMax = 0f;
        for (float s = 0f; s >= -300f; s -= 2.5f) { if (OnDeck(aim + dir * s, deckY, mask)) { sMin = s; } else { break; } }
        for (float s = 0f; s <= 400f; s += 2.5f) { if (OnDeck(aim + dir * s, deckY, mask)) { sMax = s; } else { break; } }

        var verts = new List<Vector3>();
        var colors = new List<Color>();
        var uv0 = new List<Vector2>();
        var uv1 = new List<Vector2>();
        var tris = new List<int>();
        int center = 0, edge = 0;

        // 중심선 · 가장자리(갑판이 있는 곳만)
        for (float s = sMin + 2f; s <= sMax - 2f + 0.01f; s += Spacing)
        {
            Vector3 c = aim + dir * s;
            if (OnDeck(c, deckY, mask)) { AddLight(c + Vector3.up * DeckLift, CenterColor, 0f, 0.35f, verts, colors, uv0, uv1, tris); center++; }
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 e = c + right * (side < 0 ? -edgeLeft : edgeRight);
                if (OnDeck(e, deckY, mask)) { AddLight(e + Vector3.up * DeckLift, EdgeColor, 0f, 0.35f, verts, colors, uv0, uv1, tris); edge++; }
            }
        }

        // LRLS: 선미 끝 중심선 위 — 색은 셰이더가 보는 사람 위치로 정한다
        Vector3 sternTop = aim + dir * sMin;
        AddLight(new Vector3(sternTop.x, deckY + LrlsAbove, sternTop.z), Color.white, 1f, LrlsSize, verts, colors, uv0, uv1, tris);

        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
        bool newMesh = mesh == null;
        if (newMesh) { mesh = new Mesh(); }
        mesh.Clear();
        mesh.name = "ACO_DeckLightsMesh";
        mesh.indexFormat = IndexFormat.UInt16;
        mesh.SetVertices(verts);
        mesh.SetColors(colors);
        mesh.SetUVs(0, uv0);
        mesh.SetUVs(1, uv1);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        Bounds b = mesh.bounds;
        b.Expand(200f);   // 멀리서 점이 커지므로 넉넉히
        mesh.bounds = b;
        if (newMesh) { AssetDatabase.CreateAsset(mesh, MeshPath); } else { EditorUtility.SetDirty(mesh); }

        Material mat = LoadMaterial();
        if (mat == null)
        {
            Shader shader = Shader.Find("ACO/DeckLights");
            if (shader == null) { Debug.LogError("[ACO] 셰이더 ACO/DeckLights를 찾지 못했습니다 — 셰이더 컴파일 오류를 확인하세요."); return; }
            mat = new Material(shader) { name = "ACO_DeckLights" };
            AssetDatabase.CreateAsset(mat, MaterialPath);
        }
        mat.SetVector("_LrlsAim", aim);
        mat.SetVector("_LrlsDir", dir);
        EditorUtility.SetDirty(mat);

        GameObject go = Find();
        if (go == null)
        {
            go = new GameObject(ObjectName);
            Undo.RegisterCreatedObjectUndo(go, "ACO deck lights");
        }
        go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        go.transform.localScale = Vector3.one;
        MeshFilter mf = go.GetComponent<MeshFilter>();
        if (mf == null) { mf = go.AddComponent<MeshFilter>(); }
        mf.sharedMesh = mesh;
        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        if (mr == null) { mr = go.AddComponent<MeshRenderer>(); }
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        mr.lightProbeUsage = LightProbeUsage.Off;
        mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        mr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        EditorUtility.SetDirty(go);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(go.scene);
        Debug.Log($"[ACO] 착함 등화: 경사갑판 {sMax - sMin:0}m(목표점 기준 {sMin:0} ~ {sMax:0}m) — 중심선 {center} · 가장자리 {edge} · LRLS 1(방위 {Mathf.Repeat(Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, 360f):0.0}°). 날씨 연결은 Bake.", go);
    }

    private static bool OnDeck(Vector3 p, float deckY, int mask)
    {
        return Physics.Raycast(new Vector3(p.x, deckY + 40f, p.z), Vector3.down, out RaycastHit h, 80f, mask, QueryTriggerInteraction.Ignore)
            && Mathf.Abs(h.point.y - deckY) < 1.5f;
    }

    private static readonly Vector2[] Corners = { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) };

    private static void AddLight(Vector3 p, Color c, float kind, float size, List<Vector3> v, List<Color> col, List<Vector2> u0, List<Vector2> u1, List<int> t)
    {
        int b = v.Count;
        for (int i = 0; i < 4; i++)
        {
            v.Add(p);
            col.Add(c);
            u0.Add(Corners[i]);
            u1.Add(new Vector2(kind, size));   // kind 0 = 늘 켜진 등, 1 = LRLS
        }
        t.Add(b); t.Add(b + 1); t.Add(b + 2);
        t.Add(b); t.Add(b + 2); t.Add(b + 3);
    }
}
