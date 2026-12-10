using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// 후원 자판기(6-451) 옆면 두 번째 포스터 — HF-35B(HHI 그림). 커밋하지 않는 그림이라 함내 메시 · 아틀라스에 넣지 않고
/// gitignore 폴더(Assets/HHI/Generated/Vend)의 텍스처 · 재질 · 메시로 씬에 따로 붙인다(씬도 gitignore). 텍스처가 없으면 아무것도 하지 않는다.
/// 자리: Tools/aco_interior_models.py vending() 옆면 -x 첫 포스터(HIZISO, z 1.25 −6°) 아래 z 0.86, +4°, 위 두 귀를 흰 테이프로.
/// 여러 번 눌러도 같은 결과(있던 것을 지우고 다시 만든다).
public static class ACO_VendHhiPoster
{
    private const string Dir = "Assets/HHI/Generated/Vend";
    private const string TexPath = Dir + "/ACO_Vend_HF35B.png";
    private const string MatPath = Dir + "/ACO_Vend_HF35B.mat";
    private const string MeshPath = Dir + "/ACO_Vend_HF35B_Mesh.asset";
    private const string VendMatPath = "Assets/ACO_Addon/Generated/Interior/ACO_IntMat_vend.mat";
    private const string WhiteMatPath = "Assets/ACO_Addon/Generated/Interior/ACO_IntMat_white.mat";
    public const string ObjectName = "ACO_VendPoster_HHI";

    // 자판기 모델 좌표(Blender: x 오른쪽, y 앞, z 위) — Unity 자판기 원점 로컬 = (x, z, y)
    private const float W = 0.43f;          // 몸통 반폭(옆면 x = -W)
    private const float T = 0.0015f;        // 포스터 두께
    private const float CY = 0.25f, CZ = 0.86f, PW = 0.21f, PH = 0.28f, Ang = 4f;

    [MenuItem("ACO/Interior/Install Vending HHI Poster")]
    public static void Install()
    {
        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexPath);
        if (tex == null) { Debug.LogWarning($"[ACO] 자판기 HHI 포스터: {TexPath}가 없어 붙이지 않습니다."); return; }
        Transform interior = FindInterior();
        if (interior == null) { Debug.LogWarning("[ACO] 자판기 HHI 포스터: 함내(ACO_Interior)가 씬에 없습니다."); return; }
        var imp = (TextureImporter)AssetImporter.GetAtPath(TexPath);
        if (imp.maxTextureSize != 1024 || imp.wrapMode != TextureWrapMode.Clamp)
        {
            imp.maxTextureSize = 1024;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.SaveAndReimport();
            tex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexPath);
        }

        Material src = AssetDatabase.LoadAssetAtPath<Material>(VendMatPath);
        Material white = AssetDatabase.LoadAssetAtPath<Material>(WhiteMatPath);
        if (src == null || white == null) { Debug.LogWarning("[ACO] 자판기 HHI 포스터: 함내 재질(vend · white)이 없습니다. 함내를 먼저 만드세요."); return; }
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (mat == null) { mat = new Material(src) { name = "ACO_Vend_HF35B" }; AssetDatabase.CreateAsset(mat, MatPath); }
        else { mat.shader = src.shader; mat.CopyPropertiesFromMaterial(src); }
        mat.SetTexture("_MainTex", tex);
        mat.mainTextureScale = Vector2.one;
        mat.mainTextureOffset = Vector2.zero;
        EditorUtility.SetDirty(mat);

        Mesh mesh = BuildMesh();
        Mesh old = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
        if (old == null) { AssetDatabase.CreateAsset(mesh, MeshPath); }
        else { EditorUtility.CopySerialized(mesh, old); mesh = old; EditorUtility.SetDirty(old); }
        AssetDatabase.SaveAssets();

        foreach (GameObject r in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (Transform t in r.GetComponentsInChildren<Transform>(true))
            {
                if (t != null && t.name == ObjectName) { Undo.DestroyObjectImmediate(t.gameObject); }
            }
        }
        var go = new GameObject(ObjectName);
        Undo.RegisterCreatedObjectUndo(go, "ACO vending HHI poster");
        go.transform.SetParent(interior.parent, false);
        ACO_SceneBaker.PlaceSupporterBoard(go.transform, interior);
        go.isStatic = interior.gameObject.isStatic;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = new[] { mat, white };
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        EditorSceneManager.MarkSceneDirty(go.scene);
        Debug.Log("[ACO] 자판기 옆면에 HF-35B 포스터를 붙였습니다(씬 전용 · gitignore 에셋). 씬을 저장하세요.", go);
    }

    private static Transform FindInterior()
    {
        foreach (GameObject r in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (Transform t in r.GetComponentsInChildren<Transform>(true)) { if (t.name == ACO_InteriorBuilder.PrefabName) { return t; } }
        }
        return null;
    }

    /// Blender 자판기 좌표 → Unity 자판기 원점 로컬.
    private static Vector3 U(float x, float y, float z) => new Vector3(x, z, y);

    private static Mesh BuildMesh()
    {
        var v = new List<Vector3>();
        var uv = new List<Vector2>();
        var poster = new List<int>();
        var tape = new List<int>();
        float c = Mathf.Cos(Ang * Mathf.Deg2Rad), s = Mathf.Sin(Ang * Mathf.Deg2Rad);
        // 포스터 판(옆면 -x에 붙음, 바깥 = -x). 판 로컬 (a 오른쪽, b 위) — 옆에서 보면 a가 자판기 뒤(-y)로 간다(Blender sticker와 같다)
        Vector3 P(float a, float b, float x)
        {
            float ra = a * c - b * s, rb = a * s + b * c;
            return U(x, CY - ra, CZ + rb);
        }
        float x0 = -W, x1 = -(W + T);
        float[] ac = { -PW / 2, PW / 2, PW / 2, -PW / 2 };
        float[] bc = { -PH / 2, -PH / 2, PH / 2, PH / 2 };
        var front = new Vector3[4];
        for (int k = 0; k < 4; k++)
        {
            front[k] = P(ac[k], bc[k], x1);
            v.Add(front[k]);
            uv.Add(new Vector2(ac[k] / PW + 0.5f, bc[k] / PH + 0.5f));
        }
        Quad(v, poster, 0, 1, 2, 3, Vector3.left);
        for (int k = 0; k < 4; k++)   // 두께 가장자리(텍스처 가장자리 색)
        {
            int n = (k + 1) % 4;
            int i = v.Count;
            v.Add(P(ac[k], bc[k], x0)); v.Add(P(ac[n], bc[n], x0)); v.Add(front[n]); v.Add(front[k]);
            Vector2 e = new Vector2(ac[k] / PW + 0.5f, bc[k] / PH + 0.5f), f = new Vector2(ac[n] / PW + 0.5f, bc[n] / PH + 0.5f);
            uv.Add(e); uv.Add(f); uv.Add(f); uv.Add(e);
            Vector3 mid = (P(ac[k], bc[k], x1) + P(ac[n], bc[n], x1)) * 0.5f, cen = P(0f, 0f, x1);
            Quad(v, poster, i, i + 1, i + 2, i + 3, (mid - cen).normalized);
        }
        // 흰 테이프 둘(위 두 귀) — Blender: box("white", (-(W + T + T/2), CY - a, CZ + b), (T, 0.055, 0.018), 회전 X -(tr + Ang))
        foreach (var (ta, tb, tr) in new[] { (-0.095f, 0.13f, 33f), (0.095f, 0.13f, -38f) })
        {
            float ra = ta * c - tb * s, rb = ta * s + tb * c;
            Vector3 cen = U(-(W + T + T / 2), CY - ra, CZ + rb);
            float r = -(tr + Ang) * Mathf.Deg2Rad;
            float cr = Mathf.Cos(r), sr = Mathf.Sin(r);
            Vector3 B(float hx, float hy, float hz)   // Blender X축 회전(y-z 평면)
            {
                float y = hy * cr - hz * sr, z = hy * sr + hz * cr;
                return cen + U(hx, y, z);
            }
            float X = T / 2, Y = 0.0275f, Z = 0.009f;
            var outer = new[] { B(-X, -Y, -Z), B(-X, Y, -Z), B(-X, Y, Z), B(-X, -Y, Z) };
            int i0 = v.Count;
            foreach (Vector3 p in outer) { v.Add(p); uv.Add(Vector2.zero); }
            Quad(v, tape, i0, i0 + 1, i0 + 2, i0 + 3, Vector3.left);
            var inner = new[] { B(X, -Y, -Z), B(X, Y, -Z), B(X, Y, Z), B(X, -Y, Z) };
            Vector3 tc = (outer[0] + outer[2]) * 0.5f;
            for (int k = 0; k < 4; k++)
            {
                int n = (k + 1) % 4;
                int i = v.Count;
                v.Add(inner[k]); v.Add(inner[n]); v.Add(outer[n]); v.Add(outer[k]);
                for (int q = 0; q < 4; q++) { uv.Add(Vector2.zero); }
                Quad(v, tape, i, i + 1, i + 2, i + 3, ((outer[k] + outer[n]) * 0.5f - tc).normalized);
            }
        }
        var m = new Mesh { name = "ACO_Vend_HF35B" };
        m.SetVertices(v);
        m.SetUVs(0, uv);
        m.subMeshCount = 2;
        m.SetTriangles(poster, 0);
        m.SetTriangles(tape, 1);
        m.RecalculateNormals();
        m.RecalculateTangents();
        m.RecalculateBounds();
        return m;
    }

    /// 사각형 둘(삼각형) — 법선이 out 쪽을 보게 감기를 맞춘다(Unity: cross(b - a, c - a)가 앞면).
    private static void Quad(List<Vector3> v, List<int> tris, int a, int b, int c, int d, Vector3 outDir)
    {
        if (Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), outDir) < 0) { (b, d) = (d, b); }
        tris.AddRange(new[] { a, b, c, a, c, d });
    }
}
