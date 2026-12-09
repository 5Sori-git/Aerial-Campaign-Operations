using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// C.K.W 손상 외관(6-429 — 사용자 2026-12-07 "궤도에서 떨어진거니까 약간 손상된것처럼 … 가스가 새는것처럼 … 텍스쳐좀 디테일").
///  - 가스 누출: 허브 틈 1곳 · 선체 마디 홈 2곳(ACO_FxBuilder.BuildGasLeak — 파티클만, 동기화 없음).
///  - 손상 알베도(2048): SOLG.png(1024 아틀라스 — 섬이 겹치지 않는다)를 키우고, 메시 위치를 보고 재진입 그을음(아랫면 · 앞쪽, 길이 방향 줄무늬) ·
///    판 색 차이를 그려 넣는다(크레이터 같은 탄 자국은 사용자 요청으로 뺌).
///  - 디테일 맵(UV2 상자 투영 — 24m 한 칸에 둘레 4m × 길이 6 ~ 12m 판 · 이음선 · 리벳 · 긁힘 · 움푹 팬 곳): 가까이 가도 뭉개지지 않게. 접선도 UV2 기준.
/// 만든 메시 · 텍스처 · 재질은 모두 Assets/HZI/SOLG/ACO_CKW(유료 모델 파생 — gitignore). 원본 fbx · png는 그대로.
public static partial class ACO_PrefabBuilder
{
    private const string CkwSourcePng = "Assets/HZI/SOLG/SOLG/SOLG.png";
    private const int CkwWearSize = 2048, CkwDetailSize = 512;
    private const float CkwDetailTile = 24f;   // 디테일 한 칸(m)

    // ───────────── 가스 누출 ─────────────

    // z · 둘레 각도(도) · 크기 · 푸쉭 주기(0 = 없음) · 불티. 처음 14곳 → 사용자 "너무많은데 가스새는건 두세개정도만" → 3곳.
    private static readonly float[,] CkwLeakHull =
    {
        { -10f, 135f, 7f, 0f, 0f },      // 허브(두 테 사이 틈)
        { -151f, 200f, 6f, 4.5f, 0f },   // 선체 마디 홈(반지름 16m 구간 가운데) — 가끔 푸쉭
        { -329f, 65f, 6.5f, 0f, 1f },    // 선체 마디 홈 — 불티
    };

    private static void CkwLeaks(GameObject root, Transform hull, GameObject body)
    {
        Transform old = hull.Find("Leaks");
        if (old != null) { Object.DestroyImmediate(old.gameObject); }
        var group = new GameObject("Leaks").transform;
        group.SetParent(hull, false);
        List<Vector3> bodyTris = CkwTris(body, root.transform);
        int n = 0;
        for (int i = 0; i < CkwLeakHull.GetLength(0); i++)
        {
            float a = CkwLeakHull[i, 1] * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
            if (CkwLeakAt(root.transform, group, bodyTris, new Vector3(0f, 0f, CkwLeakHull[i, 0]), dir, "Leak_" + i,
                CkwLeakHull[i, 2], CkwLeakHull[i, 3], CkwLeakHull[i, 4] > 0.5f, (uint)(6429 + i * 7))) { n++; }
        }
        Debug.Log($"[ACO] C.K.W 가스 누출(6-429): {n}곳");
    }

    /// origin에서 dir로 쏜 반직선이 메시와 만나는 가장 바깥 점에 누출을 단다(표면 법선 + 조금 뒤로).
    private static bool CkwLeakAt(Transform root, Transform parent, List<Vector3> tris, Vector3 origin, Vector3 dir, string name, float size, float puff, bool sparks, uint seed)
    {
        float best = -1f;
        Vector3 bestN = dir;
        for (int k = 0; k + 2 < tris.Count; k += 3)
        {
            Vector3 a = tris[k], b = tris[k + 1], c = tris[k + 2];
            Vector3 e1 = b - a, e2 = c - a;
            Vector3 p = Vector3.Cross(dir, e2);
            float det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-6f) { continue; }
            Vector3 s = origin - a;
            float u = Vector3.Dot(s, p) / det;
            if (u < 0f || u > 1f) { continue; }
            Vector3 q = Vector3.Cross(s, e1);
            float v = Vector3.Dot(dir, q) / det;
            if (v < 0f || u + v > 1f) { continue; }
            float t = Vector3.Dot(e2, q) / det;
            if (t > best) { best = t; bestN = Vector3.Cross(e1, e2).normalized; }
        }
        if (best <= 0f)
        {
            Debug.LogWarning($"[ACO] C.K.W 가스 누출 {parent.name}/{name}: 표면을 찾지 못해 건너뜁니다.");
            return false;
        }
        if (Vector3.Dot(bestN, dir) < 0f) { bestN = -bestN; }
        Vector3 pos = origin + dir * best + bestN * 0.5f;
        Vector3 outward = (bestN + new Vector3(0f, 0f, -0.25f)).normalized;
        Vector3 lp = parent.InverseTransformPoint(root.TransformPoint(pos));
        Vector3 ld = parent.InverseTransformDirection(root.TransformDirection(outward));
        Vector3 drift = parent.InverseTransformDirection(root.TransformDirection(new Vector3(0f, 0f, -8f)));   // C.K.W 뒤쪽으로 흐른다
        ACO_FxBuilder.BuildGasLeak(parent, name, lp, ld, drift, size, puff, sparks, seed);
        return true;
    }

    /// 메시 삼각형(root 좌표 — 세 점씩).
    private static List<Vector3> CkwTris(GameObject go, Transform root)
    {
        var o = new List<Vector3>();
        Mesh m = go.GetComponent<MeshFilter>().sharedMesh;
        Matrix4x4 M = root.worldToLocalMatrix * go.transform.localToWorldMatrix;
        Vector3[] v = m.vertices;
        int[] t = m.triangles;
        for (int i = 0; i < t.Length; i++) { o.Add(M.MultiplyPoint3x4(v[t[i]])); }
        return o;
    }

    // ───────────── 손상 외관(텍스처 · 재질 · UV2 메시) ─────────────

    /// mat(SOLG)을 쓰는 렌더러 전부: 메시 → UV2 · 접선을 넣은 복사본, 재질 → 손상 알베도 + 디테일 재질(ACO_CKW_Hull). 충돌 메시는 그대로.
    private static void CkwWear(GameObject root, Material mat)
    {
        var rends = new List<MeshRenderer>();
        foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            MeshFilter mf = r.GetComponent<MeshFilter>();
            if (r.sharedMaterial == mat && mf != null && mf.sharedMesh != null) { rends.Add(r); }
        }
        Matrix4x4 toRoot = root.transform.worldToLocalMatrix;
        Texture2D albedo = CkwBakeAlbedo(rends, toRoot);
        CkwDetailMaps(out Texture2D detailAlbedo, out Texture2D detailNormal);
        Texture2D flat = CkwSaveTexture("ACO_CKW_FlatNormal.png", CkwFlatPixels(), 4, true, 32);
        Material wear = CkwWearMaterial(mat, albedo, detailAlbedo, detailNormal, flat);
        var used = new HashSet<string>();
        foreach (MeshRenderer r in rends)
        {
            MeshFilter mf = r.GetComponent<MeshFilter>();
            string name = "ACO_CKW_W_" + mf.sharedMesh.name.Replace(' ', '_');
            string unique = name;
            for (int k = 2; !used.Add(unique); k++) { unique = name + "_" + k; }
            mf.sharedMesh = CkwWearMesh(mf.sharedMesh, toRoot * r.transform.localToWorldMatrix, unique);
            r.sharedMaterial = wear;
        }
        Debug.Log($"[ACO] C.K.W 손상 외관(6-429): 렌더러 {rends.Count}개 — 손상 알베도 {CkwWearSize} · 디테일 {CkwDetailTile}m 한 칸");
    }

    private static Material CkwWearMaterial(Material baseMat, Texture2D albedo, Texture2D detailAlbedo, Texture2D detailNormal, Texture2D flat)
    {
        var m = new Material(baseMat) { name = "ACO_CKW_Hull" };
        m.SetTexture("_MainTex", albedo);
        m.SetTexture("_BumpMap", flat);   // Standard는 _NORMALMAP이 켜져야 디테일 노멀을 쓴다
        m.SetFloat("_BumpScale", 1f);
        m.EnableKeyword("_NORMALMAP");
        m.SetTexture("_DetailAlbedoMap", detailAlbedo);
        m.SetTexture("_DetailNormalMap", detailNormal);
        m.SetFloat("_DetailNormalMapScale", 1f);
        m.SetTextureScale("_DetailAlbedoMap", Vector2.one);
        m.SetFloat("_UVSec", 1f);   // 디테일은 UV2(상자 투영)
        m.EnableKeyword("_DETAIL_MULX2");
        string path = $"{CkwAssetDir}/ACO_CKW_Hull.mat";
        Material old = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (old != null)
        {
            old.shader = m.shader;
            old.CopyPropertiesFromMaterial(m);
            old.shaderKeywords = m.shaderKeywords;
            EditorUtility.SetDirty(old);
            Object.DestroyImmediate(m);
            return old;
        }
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    /// 삼각형마다 점을 따로(UV2가 면마다 끊긴다). UV2 = 면 평면에 투영한 root 좌표 / 24m — 긴 축(몸통 z, 팔은 팔 방향)을 v로. 접선도 그 축.
    private static Mesh CkwWearMesh(Mesh src, Matrix4x4 toRoot, string name)
    {
        Vector3[] v = src.vertices;
        Vector3[] nrm = src.normals;
        if (nrm == null || nrm.Length != v.Length)
        {
            var tmp = Object.Instantiate(src);
            tmp.RecalculateNormals();
            nrm = tmp.normals;
            Object.DestroyImmediate(tmp);
        }
        Vector2[] uv = src.uv;
        int[] t = src.triangles;
        var b = new Bounds(toRoot.MultiplyPoint3x4(v[0]), Vector3.zero);
        foreach (Vector3 p in v) { b.Encapsulate(toRoot.MultiplyPoint3x4(p)); }
        Vector3 size = b.size;
        Vector3 axis = Vector3.forward;
        float[] e = { size.x, size.y, size.z };
        int big = e[0] >= e[1] && e[0] >= e[2] ? 0 : (e[1] >= e[2] ? 1 : 2);
        float second = Mathf.Max(e[(big + 1) % 3], e[(big + 2) % 3]);
        if (e[big] > second * 1.5f) { axis = big == 0 ? Vector3.right : (big == 1 ? Vector3.up : Vector3.forward); }
        Matrix4x4 toMesh = toRoot.inverse;

        int n = t.Length;
        var nv = new Vector3[n]; var nn = new Vector3[n]; var nu = new Vector2[n]; var nu2 = new Vector2[n]; var nt = new Vector4[n]; var ni = new int[n];
        for (int i = 0; i + 2 < n; i += 3)
        {
            Vector3 p0 = toRoot.MultiplyPoint3x4(v[t[i]]), p1 = toRoot.MultiplyPoint3x4(v[t[i + 1]]), p2 = toRoot.MultiplyPoint3x4(v[t[i + 2]]);
            Vector3 fn = Vector3.Cross(p1 - p0, p2 - p0);
            fn = fn.sqrMagnitude > 1e-12f ? fn.normalized : CkwPerp(axis);
            Vector3 B, T;
            if (Mathf.Abs(Vector3.Dot(fn, axis)) > 0.7f)
            {
                T = CkwPerp(axis);
                B = Vector3.Cross(fn, T).normalized;
                T = Vector3.Cross(B, fn).normalized;
            }
            else
            {
                B = (axis - fn * Vector3.Dot(fn, axis)).normalized;
                T = Vector3.Cross(B, fn).normalized;
            }
            Vector3 tL = toMesh.MultiplyVector(T).normalized, bL = toMesh.MultiplyVector(B).normalized;
            for (int k = 0; k < 3; k++)
            {
                int s = t[i + k];
                Vector3 P = toRoot.MultiplyPoint3x4(v[s]);
                nv[i + k] = v[s];
                Vector3 nL = nrm[s];
                nn[i + k] = nL;
                nu[i + k] = uv != null && uv.Length == v.Length ? uv[s] : Vector2.zero;
                nu2[i + k] = new Vector2(Vector3.Dot(P, T), Vector3.Dot(P, B)) / CkwDetailTile;
                Vector3 tt = tL - nL * Vector3.Dot(nL, tL);
                tt = tt.sqrMagnitude > 1e-8f ? tt.normalized : tL;
                float w = Vector3.Dot(Vector3.Cross(nL, tt), bL) >= 0f ? 1f : -1f;
                nt[i + k] = new Vector4(tt.x, tt.y, tt.z, w);
                ni[i + k] = i + k;
            }
        }
        var m = new Mesh { name = name };
        if (n > 65000) { m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32; }
        m.vertices = nv;
        m.normals = nn;
        m.uv = nu;
        m.uv2 = nu2;
        m.tangents = nt;
        m.triangles = ni;
        m.RecalculateBounds();
        string path = $"{CkwAssetDir}/{name}.asset";
        Mesh old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old != null) { EditorUtility.CopySerialized(m, old); Object.DestroyImmediate(m); return old; }
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    private static Vector3 CkwPerp(Vector3 a)
    {
        return (Mathf.Abs(a.y) < 0.9f ? Vector3.Cross(a, Vector3.up) : Vector3.Cross(a, Vector3.right)).normalized;
    }

    // ── 손상 알베도 ──

    private static Texture2D CkwBakeAlbedo(List<MeshRenderer> rends, Matrix4x4 toRoot)
    {
        int S = CkwWearSize;
        var src = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
        src.LoadImage(File.ReadAllBytes(CkwSourcePng));
        src.filterMode = FilterMode.Bilinear;
        src.wrapMode = TextureWrapMode.Clamp;
        var px = new Color[S * S];
        for (int y = 0; y < S; y++)
        {
            for (int x = 0; x < S; x++) { px[y * S + x] = src.GetPixelBilinear((x + 0.5f) / S, (y + 0.5f) / S); }
        }
        Object.DestroyImmediate(src);
        var keep = (Color[])px.Clone();
        var mask = new byte[S * S];   // 2 = 삼각형 안, 1 = 가장자리 1.5픽셀 덧칠


        foreach (MeshRenderer r in rends)
        {
            Mesh m = r.GetComponent<MeshFilter>().sharedMesh;
            if (m.name.StartsWith("ACO_CKW")) { continue; }   // 셔터 틀 · 날개는 UV가 한 점 — 디테일만
            string nm = m.name;
            float k = nm.StartsWith("TGT FA") ? 0.9f : (nm.StartsWith("TGT ") && nm != "TGT X1" ? 0.55f : (nm == "SOLG V2" || nm == "C" ? 0.4f : 1f));
            Matrix4x4 M = toRoot * r.transform.localToWorldMatrix;
            Vector3[] v = m.vertices;
            Vector3[] nrm = m.normals;
            Vector2[] uv = m.uv;
            int[] t = m.triangles;
            if (uv == null || uv.Length != v.Length) { continue; }
            var P = new Vector3[v.Length];
            var N = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                P[i] = M.MultiplyPoint3x4(v[i]);
                N[i] = nrm != null && nrm.Length == v.Length ? M.MultiplyVector(nrm[i]).normalized : Vector3.up;
            }
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                int i0 = t[i], i1 = t[i + 1], i2 = t[i + 2];
                Vector2 a = uv[i0] * S, b = uv[i1] * S, c = uv[i2] * S;
                float area = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                if (Mathf.Abs(area) < 1e-4f) { continue; }
                float la = (c - b).magnitude, lb = (a - c).magnitude, lc = (b - a).magnitude;
                float ha = Mathf.Abs(area) / Mathf.Max(la, 1e-4f), hb = Mathf.Abs(area) / Mathf.Max(lb, 1e-4f), hc = Mathf.Abs(area) / Mathf.Max(lc, 1e-4f);
                int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - 2f));
                int x1 = Mathf.Min(S - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) + 2f));
                int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y)) - 2f));
                int y1 = Mathf.Min(S - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y)) + 2f));
                for (int y = y0; y <= y1; y++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        var p = new Vector2(x + 0.5f, y + 0.5f);
                        float wa = ((b.x - p.x) * (c.y - p.y) - (b.y - p.y) * (c.x - p.x)) / area;
                        float wb = ((c.x - p.x) * (a.y - p.y) - (c.y - p.y) * (a.x - p.x)) / area;
                        float wc = 1f - wa - wb;
                        bool inside = wa >= 0f && wb >= 0f && wc >= 0f;
                        if (!inside && (-wa * ha > 1.5f || -wb * hb > 1.5f || -wc * hc > 1.5f)) { continue; }
                        int idx = y * S + x;
                        if (!inside && mask[idx] != 0) { continue; }
                        if (inside && mask[idx] == 2) { continue; }
                        mask[idx] = (byte)(inside ? 2 : 1);
                        wa = Mathf.Max(wa, 0f); wb = Mathf.Max(wb, 0f); wc = Mathf.Max(wc, 0f);
                        float ws = wa + wb + wc;
                        Vector3 pos = (P[i0] * wa + P[i1] * wb + P[i2] * wc) / ws;
                        Vector3 nor = (N[i0] * wa + N[i1] * wb + N[i2] * wc).normalized;
                        px[idx] = CkwDamage(keep[idx], pos, nor, k);
                    }
                }
            }
        }
        // 셔터 틀 · 날개가 쓰는 한 점은 원래 색으로(그 주변 5×5)
        foreach (Vector2 q in new[] { CkwFrameUv, CkwPetalUv })
        {
            int cx = Mathf.FloorToInt(q.x * S), cy = Mathf.FloorToInt(q.y * S);
            for (int y = cy - 2; y <= cy + 2; y++)
            {
                for (int x = cx - 2; x <= cx + 2; x++) { if (x >= 0 && y >= 0 && x < S && y < S) { px[y * S + x] = keep[y * S + x]; } }
            }
        }
        return CkwSaveTexture("ACO_CKW_Wear_Albedo.png", px, S, false, CkwWearSize);
    }

    /// root 좌표 p · 법선 n에서의 손상(그을음 · 열 변색 · 판 색 차이). k = 부위 세기(전지판 · 탄두는 약하게).
    private static Color CkwDamage(Color c, Vector3 p, Vector3 n, float k)
    {
        float arc = Mathf.Atan2(p.y, p.x) * 20f;   // 둘레 길이(반지름 20m 기준)
        // 판 색 차이(14 × 9m 판마다 ±7%) + 잔 얼룩
        int ci = Mathf.FloorToInt(arc / 14f), cj = Mathf.FloorToInt(p.z / 9f);
        float tone = 0.93f + 0.14f * CkwHash(ci, cj, 11) + (Mathf.PerlinNoise(arc * 0.6f + 50f, p.z * 0.6f + 50f) - 0.5f) * 0.1f;
        tone = Mathf.Lerp(1f, tone, Mathf.Clamp01(k * 1.2f));
        Color o = new Color(c.r * tone, c.g * tone, c.b * tone, c.a);
        // 재진입 열: 아랫면 · 앞을 향한 면 · 앞쪽이 세게, 길이 방향 줄무늬
        float heat = Mathf.Clamp01(-n.y) * 0.45f + Mathf.Clamp01(n.z) * 0.3f + Mathf.Clamp01((p.z + 200f) / 240f) * 0.3f + 0.1f;
        float s1 = Mathf.PerlinNoise(arc * 0.09f + 13.1f, p.z * 0.005f + 7.7f);
        float s2 = Mathf.PerlinNoise(arc * 0.31f + 3.3f, p.z * 0.018f + 1.9f);
        float streak = Mathf.Clamp01((s1 * 0.6f + s2 * 0.4f - 0.36f) * 2.2f);
        float soot = Mathf.Min(Mathf.Clamp01(heat * (0.15f + streak)) * 0.75f, 0.6f) * k;
        float band = Mathf.Clamp01(1f - Mathf.Abs(soot - 0.3f) / 0.2f);   // 덜 탄 가장자리는 청동빛 열 변색
        o = Color.Lerp(o, new Color(o.r * 1.1f, o.g * 0.9f, o.b * 0.72f, o.a), band * 0.7f);
        o = Color.Lerp(o, new Color(0.07f, 0.065f, 0.06f, o.a), soot);
        return o;
    }

    private static float CkwHash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 144665 + 1013904223);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xffff) / 65535f;
        }
    }

    /// 주기 period로 이어지는 값 노이즈(0 ~ 1) — 디테일 타일이 이음매 없이 반복되게.
    private static float CkwTileNoise(float u, float v, int period, int seed)
    {
        float x = u * period, y = v * period;
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        int ax = ((x0 % period) + period) % period, ay = ((y0 % period) + period) % period;
        int bx = (ax + 1) % period, by = (ay + 1) % period;
        float a = Mathf.Lerp(CkwHash(ax, ay, seed), CkwHash(bx, ay, seed), fx);
        float b = Mathf.Lerp(CkwHash(ax, by, seed), CkwHash(bx, by, seed), fx);
        return Mathf.Lerp(a, b, fy);
    }

    // ── 디테일 맵(24m 한 칸 — 판은 길이 방향으로 길고 줄마다 엇갈린다) ──

    private static void CkwDetailMaps(out Texture2D albedo, out Texture2D normal)
    {
        int S = CkwDetailSize;
        // 판은 긴 축(v — 몸통 길이 · 팔 방향)으로 길다: 둘레(u) 6줄 × 4m, 줄마다 길이 6 ~ 12m(2 ~ 4칸)로 엇갈려 끊긴다
        const int cols = 6, maxSegs = 4;
        var rnd = new System.Random(6430);
        var segs = new int[cols];
        var shift = new float[cols];
        var tone = new float[cols * maxSegs];
        for (int c = 0; c < cols; c++) { segs[c] = 2 + rnd.Next(3); shift[c] = (float)rnd.NextDouble(); }
        for (int i = 0; i < tone.Length; i++) { tone[i] = 0.92f + 0.16f * (float)rnd.NextDouble(); }
        float plateW = (float)S / cols;
        var h = new float[S * S];
        var a = new float[S * S];
        for (int y = 0; y < S; y++)
        {
            for (int x = 0; x < S; x++)
            {
                float u = (x + 0.5f) / S, v = (y + 0.5f) / S;
                int col = Mathf.Min(cols - 1, Mathf.FloorToInt(u * cols));
                float fu = u * cols - col;
                float vv = v * segs[col] + shift[col] * segs[col];
                int seg = ((Mathf.FloorToInt(vv) % segs[col]) + segs[col]) % segs[col];
                float fv = vv - Mathf.Floor(vv);
                float plateH = (float)S / segs[col];
                float du = Mathf.Min(fu, 1f - fu) * plateW, dv = Mathf.Min(fv, 1f - fv) * plateH;
                float d = Mathf.Min(du, dv);
                float groove = d < 1.2f ? 1f : (d < 4f ? 1f - (d - 1.2f) / 2.8f : 0f);
                // 리벳: 이음선에서 6px 안쪽, 12px 간격
                float rivet = 0f;
                if (dv < 10f)
                {
                    float rx = (Mathf.Repeat(x, 12f) - 6f), ry = dv - 6f;
                    rivet = Mathf.Max(rivet, Mathf.Exp(-(rx * rx + ry * ry) / 2.2f));
                }
                if (du < 10f)
                {
                    float rx = du - 6f, ry = (Mathf.Repeat(y, 12f) - 6f);
                    rivet = Mathf.Max(rivet, Mathf.Exp(-(rx * rx + ry * ry) / 2.2f));
                }
                float g = CkwTileNoise(u, v, 8, 1) * 0.6f + CkwTileNoise(u, v, 32, 2) * 0.4f;
                float fine = CkwTileNoise(u, v, 128, 3);
                int i = y * S + x;
                // 판 안쪽 가장자리가 더 더럽다(이음선 쪽 그을음)
                float edgeDirt = Mathf.Clamp01(1f - d / 14f) * 0.05f;
                a[i] = 0.53f * tone[col * maxSegs + seg] + (g - 0.5f) * 0.12f + (fine - 0.5f) * 0.05f - groove * 0.12f - edgeDirt + rivet * 0.05f;
                h[i] = -groove * 0.8f + rivet * 0.6f + (g - 0.5f) * 0.2f + (fine - 0.5f) * 0.06f;
            }
        }
        // 움푹 팬 곳 5군데(반지름 25 ~ 60px)
        for (int k = 0; k < 5; k++)
        {
            float cx = (float)rnd.NextDouble() * S, cy = (float)rnd.NextDouble() * S, rad = 25f + (float)rnd.NextDouble() * 35f;
            int ir = Mathf.CeilToInt(rad);
            for (int y = -ir; y <= ir; y++)
            {
                for (int x = -ir; x <= ir; x++)
                {
                    float q = (x * x + y * y) / (rad * rad);
                    if (q >= 1f) { continue; }
                    int px = ((Mathf.FloorToInt(cx) + x) % S + S) % S, py = ((Mathf.FloorToInt(cy) + y) % S + S) % S;
                    float f = (1f - q) * (1f - q);
                    h[py * S + px] -= 1.1f * f;
                    a[py * S + px] -= 0.04f * f;
                }
            }
        }
        // 긁힘 16줄
        for (int k = 0; k < 16; k++)
        {
            float sx = (float)rnd.NextDouble() * S, sy = (float)rnd.NextDouble() * S;
            float ang = (float)rnd.NextDouble() * Mathf.PI * 2f, len = 40f + (float)rnd.NextDouble() * 120f;
            Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            for (float s = 0f; s < len; s += 0.5f)
            {
                int px = ((Mathf.FloorToInt(sx + dir.x * s)) % S + S) % S, py = ((Mathf.FloorToInt(sy + dir.y * s)) % S + S) % S;
                float fade = 1f - Mathf.Abs(s / len - 0.5f) * 2f;
                a[py * S + px] = Mathf.Max(a[py * S + px], 0.5f + 0.14f * fade);
                h[py * S + px] -= 0.08f * fade;
            }
        }
        var ap = new Color[S * S];
        var np = new Color[S * S];
        const float strength = 2.2f;
        for (int y = 0; y < S; y++)
        {
            for (int x = 0; x < S; x++)
            {
                int i = y * S + x;
                float av = Mathf.Clamp01(a[i]);
                ap[i] = new Color(av, av, av, 1f);
                float dx = h[y * S + (x + 1) % S] - h[y * S + (x - 1 + S) % S];
                float dy = h[((y + 1) % S) * S + x] - h[((y - 1 + S) % S) * S + x];
                Vector3 nv = new Vector3(-dx * strength, -dy * strength, 1f).normalized;
                np[i] = new Color(nv.x * 0.5f + 0.5f, nv.y * 0.5f + 0.5f, nv.z * 0.5f + 0.5f, 1f);
            }
        }
        albedo = CkwSaveTexture("ACO_CKW_Detail_Albedo.png", ap, S, false, S);
        normal = CkwSaveTexture("ACO_CKW_Detail_Normal.png", np, S, true, S);
    }

    private static Color[] CkwFlatPixels()
    {
        var p = new Color[16];
        for (int i = 0; i < p.Length; i++) { p[i] = new Color(0.5f, 0.5f, 1f, 1f); }
        return p;
    }

    /// PNG로 쓰고 가져오기 설정(노멀 · sRGB · 크기 · 밉맵 · 반복)을 맞춘다.
    private static Texture2D CkwSaveTexture(string file, Color[] px, int size, bool normalMap, int maxSize)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, normalMap);
        tex.SetPixels(px);
        tex.Apply(false);
        string path = $"{CkwAssetDir}/{file}";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        if (AssetImporter.GetAtPath(path) is TextureImporter imp)
        {
            imp.textureType = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = !normalMap;
            imp.mipmapEnabled = true;
            imp.wrapMode = file.StartsWith("ACO_CKW_Detail") ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            imp.maxTextureSize = maxSize;
            imp.anisoLevel = 4;
            imp.textureCompression = TextureImporterCompression.Compressed;
            imp.alphaSource = file.StartsWith("ACO_CKW_Wear") ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
