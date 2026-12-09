using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ACO;

/// F-14 도장(6-412 — 2026-12-06 승인 "A와 B 둘 다"): F-35B(6-376 4a)와 같은 방식 — 무늬는 F/A-18 기체 좌표(Main.E 로컬)로 계산하므로
/// F-14 정점을 부위별로 F/A-18의 같은 부위 좌표로 옮겨 마스크 메시에 굽는다(셰이더 무늬 200종 그대로).
///  - 칠하는 곳: F-14 모델에서 몸체 재질(body) 칸이 있는 렌더러(1.001 — 동체 · 가변익 · 글러브 · 꼬리 · 조종면 · 문 · 캐노피 틀). 사다리(1.002) · 소부품(komono) · 유리는 그대로.
///    가려진 면(흡입구 안 등)은 E와 같은 광선 검사. 바퀴 올림 · 캐노피 닫힘 · 날개 펼침 자세에서 굽는다.
///  - 부위(정점마다 — 조각 · 뼈로 정해서 경계가 조각 이음매 그대로): 가변익(wing2 아래 뼈 — 슬랫 · 플랩 · 스포일러 포함) · 수평꼬리(pitch 뼈) ·
///    수직꼬리(꼬리 자리의 떨어진 조각 + 방향타 yaw 뼈) · 그 밖 동체(글러브 포함 — F/A-18 LEX 자리로). 부위 좌표는 날개폭 · 앞뒤 비율 / 높이 · 앞뒤 비율로 옮긴다.
///    날개를 접어도 마스크가 정점에 붙어 있어 무늬가 날개와 같이 움직인다.
///  - 채널: UV2 = F/A-18 좌표, UV3 = 꼬리면 (앞전에서 뒤로 m, 끝단 아래 깊이, 3, 그 높이 시위) · 그 밖 (부위 1 가변익 · 2 수평꼬리 · 0 동체, 0, 4, 0), UV4 = 실제 좌표.
///  - 파일런(B): F-14 무장 모형의 E 파일런 복사본도 매달린 자리 좌표로 칠한다(ACO_PaintInstaller.BakePart가 PartToE를 부른다 — 날개 아래면 날개 좌표).
///  - 스튜디오(A): 꾸미기 스튜디오 샘플 아래 'F14(preview)'(꺼 둠)에 바퀴 내린 F-14 겉면을 기체 기준 정적 메시로 굽는다(도장 마스크 포함) — 도장 탭 미리보기.
///    데칼 · 표시는 아직 미지원(스튜디오가 막는다). 연결은 Bake(스튜디오 PreviewF14Objects · 고르기 SampleRenderers).
///  - 유료 모델(studio symphony) 파생이라 마스크 · 머티리얼 · 미리보기 메시는 Assets/studio_symphony/B-F14ADverRE1/ACO 아래(git에서 빠짐).
///  - ACO_PaintInstaller.Install이 F-35B 다음에 부르고, F-14 설치(모델을 새로 만든다)가 끝나면 도장 설치를 다시 돌린다.
public static class ACO_F14Paint
{
    private const string Root = "Assets/studio_symphony/B-F14ADverRE1/ACO";
    public const string Dir = Root + "/PaintMasks";
    public const string MatPath = Root + "/ACO_Paint_F14.mat";
    public const string MatKomonoPath = Root + "/ACO_Paint_F14_komono.mat";   // 소부품 텍스처용(파일런 · 받침대 · 피토관 — 2026-12-06)
    private const string StudioDir = Root + "/StudioPreview";
    public const string HolderName = "F14(preview)";
    public const string Prefix = "F14Preview_";
    private const string ProfileName = "Profile_F14";
    private const string BodyMat = "body", KomonoMat = "komono";
    // 2026-12-06 사용자 확인("캐노피 안쪽이랑 콕핏안쪽까지 도색 · 윗면 · 피토관 · 사다리쪽 · 파일런 안 칠해짐"):
    //  - 1.002는 사다리만이 아니라 사다리 문 · 발판 · 글러브 윗면 덮개 — 같이 칠한다(접힌 사다리 단은 광선 검사로 빠진다)
    //  - 소부품(2 · 2komono.002)의 글러브 파일런 · 배 밑 받침대 · 피토관 등도 칠한다(조각마다 원래 색이 진하거나 색 있는 것 — 등화 · 검은 안테나는 뺌)
    //  - 캐노피 유리(5)를 가림막에 넣는다 — 빼 두었더니 조종석 안이 유리 너머 바깥으로 잡혀 칠해졌다(조종석 안 정점 94%)
    private static readonly string[] KomonoPaint = { "2", "2komono.002" };
    private static readonly string[] Occluders = { "2ENGINE", "5" };   // 가림막(엔진 팬 · 캐노피 유리) — 칠하는 것은 따로 들어간다
    private const int RayCount = 160, KomonoRayCount = 64;
    private const float EscapeRatio = 0.10f;
    private const float RayLength = 60f;
    private const int PART_FUSE = 0, PART_WING = 1, PART_HT = 2, PART_FIN = 3;

    // ── 치수(Main.E 로컬, m — X 날개폭 · Y 길이(기수 −) · Z 위). 2026-12-06 F-14 모델을 날개 펼친 자세로 잼 ──
    // 동체 길이 맞춤점: 기수 끝 · 캐노피 앞(앞유리 아래 — 윗면이 솟기 시작) · 날개 뿌리 앞전 · 꼬리 끝
    private const float FNose = -7.37f, FCanopyFront = -4.6f, FWingLE = 1.74f, FTail = 9.32f;
    private const float ENose = -9.23f, ECanopyFront = -4.83f, EWingLE = 1.66f, ETail = 8.99f;
    // 가변익(펼침 — 뿌리 = 글러브 안 날개 축 x 1.95)
    private const float FWingRoot = 1.95f, FWingTip = 8.45f, FWingRootLE = 1.74f, FWingRootTE = 4.62f, FWingTipLE = 4.14f, FWingTipTE = 4.98f;
    private const float EWingRoot = 2.2f, EWingTip = 6.26f, EWingRootLE = 1.66f, EWingRootTE = 4.25f, EWingTipLE = 2.17f, EWingTipTE = 4.03f;
    // 수평꼬리
    private const float FHtRoot = 1.94f, FHtTip = 4.49f, FHtRootLE = 5.60f, FHtRootTE = 8.94f, FHtTipLE = 8.55f, FHtTipTE = 9.15f, FHtZ = -0.93f;
    private const float EHtRoot = 1.2f, EHtTip = 3.54f, EHtRootLE = 5.2f, EHtRootTE = 8.4f, EHtTipLE = 7.69f, EHtTipTE = 8.69f, EHtZ = -0.74f;
    // 수직꼬리: 거의 수직(바깥으로 0.035) · 뿌리 z −0.40(엔진 덮개 위) · 끝 1.92, 앞전 6.10 + 1.10z, 뒷전 8.72 + 0.35z(셰이더 무늬 30 · 36 · 37의 F-14 값과 같게)
    private const float FFinRootZ = -0.40f, FFinTipZ = 1.92f, FFinRootX = 1.31f, FFinSlope = 0.035f;
    private static float FFinLE(float z) { return 6.10f + 1.10f * z; }
    private static float FFinTE(float z) { return 8.72f + 0.35f * z; }
    private const float EFinRootZ = -0.10f, EFinTipZ = 2.35f, EFinRootX = 1.0f, EFinSlope = 0.38f, EFinCapZ = 2.08f;
    private static float EFinLE(float z) { return 3.6f + 0.894f * z; }
    private static float EFinTE(float z) { return 7.1f - 0.08f * z; }
    /// 파일런이 이보다 바깥에 매달려 있으면 날개 아래(날개 좌표로 칠함), 안쪽이면 글러브 · 동체 아래.
    public const float WingSideX = 2.9f;

    // 동체 폭(굽는 동안 — 파일런도 쓴다). ACO_F35BPaint.Sample과 같은 칸(y −10 ~ 10m, 0.25m)
    private const float WMin = -10f, WStep = 0.25f;
    private const int WN = 81;
    private static float[] _fW, _eW;

    public static Transform Profile(Transform root)
    {
        if (root == null) { return null; }
        foreach (ACO_AirframeProfile p in root.GetComponentsInChildren<ACO_AirframeProfile>(true)) { if (p.name == ProfileName) { return p.transform; } }
        return null;
    }

    /// t가 F-14 프로필 아래인가(파일런 — ACO_PaintInstaller.BakePart).
    public static bool UnderProfile(Transform t)
    {
        for (; t != null; t = t.parent)
        {
            ACO_AirframeProfile p = t.GetComponent<ACO_AirframeProfile>();
            if (p != null) { return p.name == ProfileName; }
        }
        return false;
    }

    /// 이번 도장 설치에서 F-14를 구워 파일런 좌표를 옮길 수 있는가.
    public static bool Ready() { return _fW != null && _eW != null; }

    /// 칠하는 렌더러(몸체 재질 칸 + 소부품 2 · 2komono.002의 소부품 재질 칸 — 조종석 안 · 무장 모형 제외)와 그 칸.
    public static List<KeyValuePair<Renderer, int>> Targets(Transform profile)
    {
        var list = new List<KeyValuePair<Renderer, int>>();
        if (profile == null) { return list; }
        foreach (Renderer r in profile.GetComponentsInChildren<Renderer>(true))
        {
            if (!(r is SkinnedMeshRenderer || r is MeshRenderer)) { continue; }
            if (ACO_PaintInstaller.InMeshKeep(r.transform) || Under(r.transform, profile, "InVehicleOnly") || Under(r.transform, profile, "WeaponVis_F14")) { continue; }
            int slot = System.Array.FindIndex(r.sharedMaterials, m => m != null && m.name == BodyMat);
            if (slot < 0 && KomonoPaint.Contains(r.name)) { slot = System.Array.FindIndex(r.sharedMaterials, m => m != null && m.name == KomonoMat); }
            if (slot >= 0) { list.Add(new KeyValuePair<Renderer, int>(r, slot)); }
        }
        return list;
    }

    private static bool IsKomono(Renderer r, int slot) { Material m = r.sharedMaterials[slot]; return m != null && m.name == KomonoMat; }

    /// 소부품 조각(삼각형으로 이은 정점 묶음)마다 칠할지: 원래 텍스처 평균색이 색 있는 것(등화 · 표식) · 아주 어두운 것(검은 안테나 · 고무)은 원래대로.
    /// 착륙장치(gear* 뼈에 붙은 조각 — 바퀴 · 다리)도 원래대로: 바퀴 올린 자세로 구워도 바퀴통 · 다리 반쯤이 바깥으로 잡혔다(2026-12-06 렌더).
    private static bool[] KomonoKeep(Mesh baked, Material mat, Renderer r, Mesh src)
    {
        int n = baked.vertexCount;
        var keep = new bool[n];
        Texture tex = mat != null ? mat.mainTexture : null;
        var uv = new List<Vector2>(); baked.GetUVs(0, uv);
        if (tex == null || uv.Count != n) { for (int i = 0; i < n; i++) { keep[i] = true; } return keep; }
        Texture2D rd = ReadableCopy(tex);
        try
        {
            int[] par = Enumerable.Range(0, n).ToArray();
            int[] tris = baked.triangles;
            for (int t = 0; t < tris.Length; t += 3) { Union(par, tris[t], tris[t + 1]); Union(par, tris[t], tris[t + 2]); }
            var smr = r as SkinnedMeshRenderer;
            BoneWeight[] bw = src != null ? src.boneWeights : null;
            bool[] gearBone = smr != null ? smr.bones.Select(b => b != null && b.name.StartsWith("gear")).ToArray() : null;
            foreach (var g in Enumerable.Range(0, n).GroupBy(i => Find(par, i)))
            {
                if (gearBone != null && bw != null && bw.Length == n && g.Any(i => gearBone[bw[i].boneIndex0])) { foreach (int i in g) { keep[i] = false; } continue; }
                Color c = Color.black; int k = 0;
                foreach (int i in g) { c += rd.GetPixelBilinear(uv[i].x, uv[i].y); k++; }
                c /= Mathf.Max(k, 1);
                float mx = Mathf.Max(c.r, c.g, c.b), mn = Mathf.Min(c.r, c.g, c.b), lum = (c.r + c.g + c.b) / 3f;
                bool ok = mx - mn <= 0.08f && lum >= 0.25f;
                foreach (int i in g) { keep[i] = ok; }
            }
        }
        finally { Object.DestroyImmediate(rd); }
        return keep;
    }

    private static Texture2D ReadableCopy(Texture t)
    {
        var rt = RenderTexture.GetTemporary(t.width, t.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(t, rt);
        RenderTexture prev = RenderTexture.active;
        RenderTexture.active = rt;
        var o = new Texture2D(t.width, t.height, TextureFormat.RGBA32, false);
        o.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0);
        o.Apply();
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        return o;
    }

    public static int ExpectedCount(GameObject asset)
    {
        Transform prof = asset != null ? Profile(asset.transform) : null;
        ACO_AirframeProfile p = prof != null ? prof.GetComponent<ACO_AirframeProfile>() : null;
        return p != null && p.PaintSupported ? Targets(prof).Count : 0;
    }

    private static bool Under(Transform t, Transform stop, string name)
    {
        for (; t != null && t != stop; t = t.parent) { if (t.name == name) { return true; } }
        return false;
    }

    /// 굽기 · 전시 자세: 캐노피 닫힘 · 사다리 · 발판 문 닫힘(시동 끝) · 급유 프로브 넣음 · 날개 펼침 · 조종면 가운데, 바퀴는 gearDown.
    public static void Pose(Transform prof, bool gearDown)
    {
        if (prof == null) { return; }
        Animator an = prof.GetComponentsInChildren<Animator>(true).FirstOrDefault(a => a.runtimeAnimatorController != null);
        if (an == null) { Debug.LogWarning("[ACO] F-14 도장: 애니메이터가 없어 지금 자세로 굽습니다."); return; }
        foreach (AnimationClip c in an.runtimeAnimatorController.animationClips.Distinct())
        {
            float t;
            switch (c.name)
            {
                case "GearUp 3": t = gearDown ? 0f : c.length; break;
                case "ENGINE": t = c.length; break;
                case "ACO_CanopyOpen": case "prob": case "ACO_sweep": case "ACO_park": case "FlapsOn 5": case "Brake 5": case "TailHook 5": t = 0f; break;
                case "Pitch 5": case "Roll 5": case "Yaw 3": t = c.length * 0.5f; break;
                default: continue;
            }
            c.SampleAnimation(an.gameObject, t);
        }
    }

    // ───────────── 굽기 ─────────────

    /// 미리보기 씬에서 F-14 마스크 메시를 굽는다(렌더러 이름 → 메시). F-14가 없거나 도장 미지원이면 빈 표.
    public static Dictionary<string, Mesh> Bake(GameObject asset, List<string> log)
    {
        _fW = null; _eW = null;
        var result = new Dictionary<string, Mesh>();
        if (ExpectedCount(asset) == 0) { return result; }
        ACO_PaintInstaller.EnsureFolderPublic(Dir);
        var scene = EditorSceneManager.NewPreviewScene();
        bool hb = Physics.queriesHitBackfaces;
        var temp = new List<Mesh>();
        try
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
            var v = go.GetComponentInChildren<ACO_AirframeVariant>(true);
            Transform prof = Profile(go.transform);
            ACO_PaintInstaller.ShowAirframe(v, 3);
            Pose(prof, false);
            foreach (Collider col in go.GetComponentsInChildren<Collider>(true)) { col.enabled = false; }   // 기체 충돌체가 광선을 막지 않게(6-376)
            SkinnedMeshRenderer eMainSmr = go.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(s => s.name == "Main.E");
            if (eMainSmr == null) { Debug.LogError("[ACO] F-14 도장: Main.E를 찾지 못했습니다."); return result; }
            Transform eMain = eMainSmr.transform;
            var targets = Targets(prof);
            var source = new Dictionary<Renderer, Mesh>();
            foreach (var kv in targets)
            {
                Mesh src = SourceOf(ACO_PaintInstaller.MeshOfPublic(kv.Key));
                if (src == null) { Debug.LogError($"[ACO] F-14 도장: '{kv.Key.name}'의 원래 메시를 찾지 못했습니다 — F-14 설치를 다시 하세요."); return result; }
                ACO_F35BPaint.SetMesh(kv.Key, src);
                source[kv.Key] = src;
                kv.Key.gameObject.SetActive(true);
            }
            // 가림막: 칠하는 것 + 소부품 · 엔진 팬
            var occ = new List<Renderer>(targets.Select(kv => kv.Key));
            foreach (Renderer r in prof.GetComponentsInChildren<Renderer>(false)) { if (Occluders.Contains(r.name)) { occ.Add(r); } }
            var baked = new Dictionary<Renderer, Mesh>();
            foreach (Renderer r in occ.Distinct())
            {
                Mesh m = ACO_F35BPaint.BakedWorld(r);
                if (m == null) { continue; }
                temp.Add(m);
                baked[r] = m;
                var c = new GameObject("occ_" + r.name);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(c, scene);
                c.AddComponent<MeshCollider>().sharedMesh = m;
            }
            Physics.SyncTransforms();
            Physics.queriesHitBackfaces = true;
            PhysicsScene ps = scene.GetPhysicsScene();
            Vector3[] dirs = ACO_F35BPaint.Dirs(RayCount);
            Vector3[] dirsK = ACO_F35BPaint.Dirs(KomonoRayCount);

            // 부위 · 실제 좌표(렌더러마다)
            var local = new Dictionary<Renderer, Vector3[]>();
            var parts = new Dictionary<Renderer, int[]>();
            var bodyPts = new List<Vector3>();
            foreach (var kv in targets)
            {
                if (!baked.TryGetValue(kv.Key, out Mesh bm)) { continue; }
                Vector3[] lp = bm.vertices.Select(w => eMain.InverseTransformPoint(w)).ToArray();
                int[] part = Parts(kv.Key, source[kv.Key], bm, lp);
                local[kv.Key] = lp;
                parts[kv.Key] = part;
                if (!IsKomono(kv.Key, kv.Value) && kv.Key.name == "1.001") { for (int i = 0; i < lp.Length; i++) { if (part[i] == PART_FUSE) { bodyPts.Add(lp[i]); } } }   // 폭은 몸체만(파일런이 넓히지 않게)
            }
            _fW = WidthProfile(bodyPts);
            _eW = ACO_F35BPaint.EWidthProfile(eMainSmr, eMain);

            int done = 0;
            foreach (var kv in targets)
            {
                Renderer r = kv.Key;
                if (!baked.TryGetValue(r, out Mesh m) || !local.ContainsKey(r)) { continue; }
                Vector3[] vw = m.vertices;
                Vector3[] nw = m.normals;
                int nv = vw.Length;
                var sum = new float[nv];
                var cnt = new float[nv];
                int ext = 0, inn = 0, duct = 0;
                bool komono = IsKomono(r, kv.Value);
                bool[] keepK = komono ? KomonoKeep(m, r.sharedMaterials[kv.Value], r, source[r]) : null;
                Vector3[] rays = komono ? dirsK : dirs;
                for (int sub = 0; sub < m.subMeshCount; sub++)
                {
                    int[] tris = m.GetTriangles(sub);
                    for (int t = 0; t < tris.Length; t += 3)
                    {
                        bool e = false;
                        float area = 0f;
                        if (sub == kv.Value && (keepK == null || (keepK[tris[t]] && keepK[tris[t + 1]] && keepK[tris[t + 2]])))
                        {
                            Vector3 a = vw[tris[t]], b = vw[tris[t + 1]], c = vw[tris[t + 2]];
                            Vector3 fn = Vector3.Cross(b - a, c - a);
                            if (fn.sqrMagnitude < 1e-12f) { continue; }
                            area = fn.magnitude * 0.5f;
                            fn.Normalize();
                            Vector3 o = (a + b + c) / 3f + fn * 0.02f;
                            int esc = 0, tot = 0;
                            foreach (Vector3 d in rays)
                            {
                                if (Vector3.Dot(d, fn) < 0.05f) { continue; }
                                tot++;
                                if (!ps.Raycast(o, d, RayLength)) { esc++; }
                            }
                            e = tot > 0 && (float)esc / tot >= EscapeRatio;
                            if (e && IntakeInside(ps, eMain, o)) { e = false; duct++; }   // 흡입구 안쪽은 칠하지 않는다(2026-12-07)
                            if (e) { ext++; } else { inn++; }
                        }
                        float wgt = sub == kv.Value && area > 0f ? Mathf.Max(area, 1e-6f) : 1e-6f;   // 면적 가중 평균(6-376)
                        for (int k = 0; k < 3; k++) { sum[tris[t + k]] += e ? wgt : 0f; cnt[tris[t + k]] += wgt; }
                    }
                }
                Vector3[] lps = local[r];
                int[] part = parts[r];
                var cols = new Color[nv];
                var pos = new List<Vector3>(nv);
                var uv3 = new List<Vector4>(nv);
                var real = new List<Vector3>(nv);
                var counts = new int[4];
                for (int i = 0; i < nv; i++)
                {
                    float mask = cnt[i] > 0 ? sum[i] / cnt[i] : 0f;
                    Vector3 ln = eMain.InverseTransformDirection(nw != null && i < nw.Length ? nw[i] : Vector3.up).normalized;
                    cols[i] = new Color(mask, ln.x * 0.5f + 0.5f, ln.y * 0.5f + 0.5f, ln.z * 0.5f + 0.5f);
                    pos.Add(ToE(lps[i], part[i]));
                    uv3.Add(part[i] == PART_FIN ? FinLocal(lps[i]) : new Vector4(part[i], 0f, 4f, 0f));
                    real.Add(lps[i]);
                    counts[part[i]]++;
                }
                Mesh copy = Object.Instantiate(source[r]);
                if (!komono && r.name == "1.001") { StitchSeams(copy, lps, kv.Value, log); }
                string key = Key(r);
                copy.name = "PaintMask_F14_" + key;
                copy.colors = cols;
                copy.SetUVs(2, pos);
                copy.SetUVs(3, uv3);
                copy.SetUVs(4, real);
                result[r.name] = Save(copy, source[r], key);
                done++;
                log.Add($"F-14 {r.name}: 칠함 {ext}면 · 안쪽 {inn}면(흡입구 안 {duct}면), 정점 동체 {counts[PART_FUSE]} · 가변익 {counts[PART_WING]} · 수평꼬리 {counts[PART_HT]} · 수직꼬리 {counts[PART_FIN]}");
            }
            log.Add($"F-14 도장: 렌더러 {done}개");
            return result;
        }
        finally
        {
            foreach (Mesh m in temp) { Object.DestroyImmediate(m); }
            Physics.queriesHitBackfaces = hb;
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    /// 흡입구 안(덕트)인가 — 2026-12-07 사용자 "인테이크 안쪽은 도장 안 칠하게". 입구가 비스듬히 깎여(윗입술이 앞) 입구 근처 안벽 · 경사판은 하늘이 많이 보여
    /// 탈출 비율로는 바깥으로 잡혔다. 덕트 자리(|x| 0.8 ~ 1.95 · y −1.2 ~ 6 · z −1.7 ~ −0.15, Main.E 로컬)에서 좌우 벽과 위(지붕)가 가까이 막혀 있고
    /// 좌우 벽 사이가 덕트 폭(재서 얻음 0.6 ~ 0.72m)이면 안쪽. 동체와 흡입구 안벽 사이 틈(0.13 ~ 0.2m) · 엔진 사이 통로(1.6m)는 폭으로 빠진다.
    private static bool IntakeInside(PhysicsScene ps, Transform eMain, Vector3 o)
    {
        Vector3 l = eMain.InverseTransformPoint(o);
        float ax = Mathf.Abs(l.x);
        if (ax < 0.8f || ax > 1.95f || l.y < -1.2f || l.y > 6.0f || l.z < -1.7f || l.z > -0.15f) { return false; }
        Vector3 outD = eMain.TransformDirection(new Vector3(Mathf.Sign(l.x), 0f, 0f)).normalized;
        Vector3 up = eMain.TransformDirection(Vector3.forward).normalized;
        if (!ps.Raycast(o, outD, out RaycastHit ho, 0.9f) || !ps.Raycast(o, -outD, out RaycastHit hi, 0.9f) || !ps.Raycast(o, up, 1.3f)) { return false; }
        float w = ho.distance + hi.distance;
        return w > 0.45f && w < 0.95f;
    }

    /// 엔진 덮개 윗모서리(등판과 옆판 사이, 글러브 뒤 ~ 수직꼬리 아래)의 벌어진 이음매를 메운다 — SSY 메시는 두 판의 가장자리가 0.4 ~ 2.7cm 떨어져 있어
    /// 뒤 옆 아래에서 보면 가는 틈으로 안이 보였다(2026-12-07 사용자 "기체 뒤쪽 옆에서 봤을 때 … 버텍스가 없음 매워줘").
    /// 자리 상자(|x| 1.6 ~ 2.0 · y 1.3 ~ 8.5 · z −0.85 ~ −0.40) 안의 열린 모서리를 사슬로 묶고, 처음부터 끝까지 6cm 안에서 나란히 가는 두 사슬을
    /// 기존 정점끼리 삼각형으로 잇는다(양면). 정점은 늘리지 않는다 — UV · 스킨 · 마스크 채널 그대로. lp = 굽은 자세의 Main.E 로컬 좌표(정점 순서 = 원래 메시).
    private static void StitchSeams(Mesh mesh, Vector3[] lp, int sub, List<string> log)
    {
        int[] tris = mesh.GetTriangles(sub);
        var weld = new Dictionary<Vector3Int, int>();
        var id = new int[lp.Length];
        for (int i = 0; i < lp.Length; i++)
        {
            var k = new Vector3Int(Mathf.RoundToInt(lp[i].x * 5000f), Mathf.RoundToInt(lp[i].y * 5000f), Mathf.RoundToInt(lp[i].z * 5000f));
            if (!weld.TryGetValue(k, out int j)) { j = i; weld[k] = i; }
            id[i] = j;
        }
        var cnt = new Dictionary<long, int>();
        var real = new Dictionary<long, long>();
        for (int t = 0; t < tris.Length; t += 3)
        {
            for (int e = 0; e < 3; e++)
            {
                int ia = tris[t + e], ib = tris[t + (e + 1) % 3];
                int a = id[ia], b = id[ib];
                if (a == b) { continue; }
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                cnt.TryGetValue(key, out int c);
                cnt[key] = c + 1;
                real[key] = a < b ? ((long)ia << 32) | (uint)ib : ((long)ib << 32) | (uint)ia;
            }
        }
        var added = new List<int>();
        int seams = 0;
        foreach (int side in new[] { -1, 1 })
        {
            var ea = new List<int>(); var eb = new List<int>(); var ra = new List<int>(); var rb = new List<int>();
            foreach (var kv in cnt)
            {
                if (kv.Value != 1) { continue; }
                int a = (int)(kv.Key >> 32), b = (int)(kv.Key & 0xffffffff);
                if (!InSeamBox(lp[a], side) || !InSeamBox(lp[b], side)) { continue; }
                long rk = real[kv.Key];
                ea.Add(a); eb.Add(b); ra.Add((int)(rk >> 32)); rb.Add((int)(rk & 0xffffffff));
            }
            // 사슬: 열린 모서리 둘만 만나는 정점에서 잇는다(셋 이상 만나는 갈림 정점에서 사슬이 끊긴다)
            var at = new Dictionary<int, List<int>>();
            for (int i = 0; i < ea.Count; i++)
            {
                foreach (int q in new[] { ea[i], eb[i] })
                {
                    if (!at.TryGetValue(q, out List<int> l)) { l = new List<int>(); at[q] = l; }
                    l.Add(i);
                }
            }
            int[] par = Enumerable.Range(0, ea.Count).ToArray();
            foreach (var kv in at) { if (kv.Value.Count == 2) { Union(par, kv.Value[0], kv.Value[1]); } }
            var chains = new List<List<int>>();
            foreach (var g in Enumerable.Range(0, ea.Count).GroupBy(i => Find(par, i)))
            {
                var vertOf = new Dictionary<int, int>();   // 묶은 정점 → 그 모서리가 쓰는 실제 정점
                foreach (int i in g) { vertOf[ea[i]] = ra[i]; vertOf[eb[i]] = rb[i]; }
                List<int> list = vertOf.Values.OrderBy(q => lp[q].y).ToList();
                if (list.Count >= 3 && lp[list[list.Count - 1]].y - lp[list[0]].y > 0.5f) { chains.Add(list); }
            }
            for (int i = 0; i < chains.Count; i++)
            {
                for (int j = i + 1; j < chains.Count; j++)
                {
                    List<int> A = chains[i], B = chains[j];
                    if (ChainGap(lp, A, B) > 0.06f || ChainGap(lp, B, A) > 0.06f) { continue; }   // 글러브 뒤 턱(y 3.6 ~ 3.9)에서 5cm까지 벌어진다
                    int ia = 0, ib = 0;
                    while (ia < A.Count - 1 || ib < B.Count - 1)
                    {
                        bool stepA = ib >= B.Count - 1 || (ia < A.Count - 1 && lp[A[ia + 1]].y <= lp[B[ib + 1]].y);
                        int p0 = A[ia], p1 = B[ib], p2 = stepA ? A[ia + 1] : B[ib + 1];
                        if (stepA) { ia++; } else { ib++; }
                        if (id[p0] == id[p1] || id[p1] == id[p2] || id[p0] == id[p2]) { continue; }
                        added.Add(p0); added.Add(p1); added.Add(p2);
                        added.Add(p0); added.Add(p2); added.Add(p1);
                    }
                    seams++;
                }
            }
        }
        if (added.Count == 0) { log.Add("F-14 이음매: 메울 자리를 찾지 못했습니다(메시가 바뀌었나)"); return; }
        mesh.SetTriangles(tris.Concat(added).ToArray(), sub);
        log.Add($"F-14 이음매: {seams}구간 · 삼각형 {added.Count / 3}개(양면)로 메움");
    }

    private static bool InSeamBox(Vector3 p, int side)
    {
        float ax = p.x * side;
        return ax >= 1.6f && ax <= 2.0f && p.y >= 1.3f && p.y <= 8.5f && p.z >= -0.85f && p.z <= -0.40f;
    }

    /// 사슬 a의 정점에서 사슬 b 꺾은선까지 거리 중 가장 먼 것.
    private static float ChainGap(Vector3[] lp, List<int> a, List<int> b)
    {
        float worst = 0f;
        foreach (int q in a)
        {
            float best = float.PositiveInfinity;
            for (int i = 0; i + 1 < b.Count; i++)
            {
                Vector3 s0 = lp[b[i]], d = lp[b[i + 1]] - s0;
                float t = Mathf.Clamp01(Vector3.Dot(lp[q] - s0, d) / Mathf.Max(d.sqrMagnitude, 1e-9f));
                best = Mathf.Min(best, (lp[q] - (s0 + d * t)).magnitude);
            }
            worst = Mathf.Max(worst, best);
        }
        return worst;
    }

    /// 정점마다 부위: 가변익(wing2 아래 뼈) · 수평꼬리(pitch 뼈) · 수직꼬리(방향타 yaw 뼈 + 꼬리 자리의 떨어진 조각) · 그 밖 동체.
    private static int[] Parts(Renderer r, Mesh src, Mesh baked, Vector3[] lp)
    {
        int n = lp.Length;
        var part = new int[n];
        var smr = r as SkinnedMeshRenderer;
        BoneWeight[] bw = smr != null ? src.boneWeights : null;
        if (bw != null && bw.Length == n)
        {
            for (int i = 0; i < n; i++)
            {
                Transform b = smr.bones[bw[i].boneIndex0];
                if (b == null) { continue; }
                if (UnderName(b, "wing2.L") || UnderName(b, "wing2.R")) { part[i] = PART_WING; }
                else if (b.name.StartsWith("pitch")) { part[i] = PART_HT; }
                else if (b.name.StartsWith("yaw")) { part[i] = PART_FIN; }
            }
        }
        // 수직꼬리 고정부: 조각(용접한 정점 + 삼각형으로 이은 것) 전체가 꼬리 자리(|x| 1.15 ~ 1.55 · y > 5.4 · z > −0.45)이고 위로 1m 넘게 올라간 것
        int[] par = Enumerable.Range(0, n).ToArray();
        var weld = new Dictionary<Vector3Int, int>();
        for (int i = 0; i < n; i++)
        {
            var k = new Vector3Int(Mathf.RoundToInt(lp[i].x * 2000f), Mathf.RoundToInt(lp[i].y * 2000f), Mathf.RoundToInt(lp[i].z * 2000f));
            if (weld.TryGetValue(k, out int j)) { Union(par, i, j); } else { weld[k] = i; }
        }
        int[] tris = baked.triangles;
        for (int t = 0; t < tris.Length; t += 3) { Union(par, tris[t], tris[t + 1]); Union(par, tris[t], tris[t + 2]); }
        foreach (var g in Enumerable.Range(0, n).GroupBy(i => Find(par, i)))
        {
            bool inside = true;
            float maxZ = float.MinValue;
            foreach (int i in g)
            {
                Vector3 p = lp[i];
                float ax = Mathf.Abs(p.x);
                if (ax < 1.15f || ax > 1.55f || p.y < 5.4f || p.z < -0.45f) { inside = false; break; }
                maxZ = Mathf.Max(maxZ, p.z);
            }
            if (inside && maxZ > 1.0f) { foreach (int i in g) { part[i] = PART_FIN; } }
        }
        return part;
    }

    private static int Find(int[] par, int a) { while (par[a] != a) { par[a] = par[par[a]]; a = par[a]; } return a; }
    private static void Union(int[] par, int a, int b) { a = Find(par, a); b = Find(par, b); if (a != b) { par[b] = a; } }

    private static bool UnderName(Transform t, string name)
    {
        for (; t != null; t = t.parent) { if (t.name == name) { return true; } }
        return false;
    }

    /// 프리팹(편집 중인 내용)에 마스크 메시를 넣고 도장 목록에 붙인다. 붙인 수.
    public static int Attach(Transform root, Dictionary<string, Mesh> masks, Shader shader, List<Renderer> rs, List<int> slots, List<Material> mats)
    {
        Transform prof = Profile(root);
        if (prof == null || masks == null || masks.Count == 0) { return 0; }
        Material paintBody = null, paintKomono = null;
        int n = 0;
        foreach (var kv in Targets(prof))
        {
            if (!masks.TryGetValue(kv.Key.name, out Mesh mask) || mask == null) { continue; }
            bool komono = IsKomono(kv.Key, kv.Value);
            Material paint = komono ? paintKomono : paintBody;
            if (paint == null)
            {
                paint = ACO_PaintInstaller.PaintMaterialPublic(komono ? MatKomonoPath : MatPath, shader, kv.Key.sharedMaterials[kv.Value]);
                ACO_F35BPaint.DetailRef(paint);
                ACO_F35BPaint.Matte(paint);   // E 도장과 같은 광택(원래 금속 맵이 하늘을 비춰 색이 바래지 않게 — 6-376)
                if (komono) { paintKomono = paint; } else { paintBody = paint; }
            }
            ACO_F35BPaint.SetMesh(kv.Key, mask);
            rs.Add(kv.Key);
            slots.Add(kv.Value);
            mats.Add(paint);
            n++;
        }
        return n;
    }

    // ───────────── 좌표 옮기기 ─────────────

    private static Vector3 ToE(Vector3 p, int part)
    {
        switch (part)
        {
            case PART_WING: return WingE(p);
            case PART_HT: return HtE(p);
            case PART_FIN: return FinE(p);
            default: return FuseE(p);
        }
    }

    /// 파일런 정점(실제 좌표) → F/A-18 좌표. wing = 날개 아래에 매달린 것.
    public static Vector3 PartToE(Vector3 p, bool wing) { return wing ? WingE(p) : FuseE(p); }

    private static Vector3 FuseE(Vector3 p)
    {
        float yb = ACO_F35BPaint.Pl(p.y, new[] { FNose, FCanopyFront, FWingLE, FTail }, new[] { ENose, ECanopyFront, EWingLE, ETail });
        float wf = _fW != null ? ACO_F35BPaint.Sample(_fW, p.y) : 0f, we = _eW != null ? ACO_F35BPaint.Sample(_eW, yb) : 0f;
        float k = wf > 0.05f && we > 0.05f ? Mathf.Clamp(we / wf, 0.5f, 1.6f) : 1f;
        return new Vector3(p.x * k, yb, p.z);
    }

    private static Vector3 WingE(Vector3 p)
    {
        float ax = Mathf.Abs(p.x), sx = p.x < 0 ? -1f : 1f;
        float s = ACO_F35BPaint.Inv(FWingRoot, FWingTip, ax);
        float sc = Mathf.Clamp01(s);
        float c = ACO_F35BPaint.Inv(ACO_F35BPaint.Lerp01(FWingRootLE, FWingTipLE, sc), ACO_F35BPaint.Lerp01(FWingRootTE, FWingTipTE, sc), p.y);
        float axE = s >= 0f ? ACO_F35BPaint.Lerp01(EWingRoot, EWingTip, s) : EWingRoot + (ax - FWingRoot);
        float yE = ACO_F35BPaint.Lerp01(ACO_F35BPaint.Lerp01(EWingRootLE, EWingTipLE, sc), ACO_F35BPaint.Lerp01(EWingRootTE, EWingTipTE, sc), c);
        return new Vector3(sx * axE, yE, p.z);
    }

    private static Vector3 HtE(Vector3 p)
    {
        float ax = Mathf.Abs(p.x), sx = p.x < 0 ? -1f : 1f;
        float s = ACO_F35BPaint.Inv(FHtRoot, FHtTip, ax);
        float sc = Mathf.Clamp01(s);
        float c = ACO_F35BPaint.Inv(ACO_F35BPaint.Lerp01(FHtRootLE, FHtTipLE, sc), ACO_F35BPaint.Lerp01(FHtRootTE, FHtTipTE, sc), p.y);
        float axE = s >= 0f ? ACO_F35BPaint.Lerp01(EHtRoot, EHtTip, s) : EHtRoot + (ax - FHtRoot);
        float yE = ACO_F35BPaint.Lerp01(ACO_F35BPaint.Lerp01(EHtRootLE, EHtTipLE, sc), ACO_F35BPaint.Lerp01(EHtRootTE, EHtTipTE, sc), c);
        return new Vector3(sx * axE, yE, EHtZ + (p.z - FHtZ));
    }

    private static Vector3 FinE(Vector3 p)
    {
        float ax = Mathf.Abs(p.x), sx = p.x < 0 ? -1f : 1f;
        float h = ACO_F35BPaint.Inv(FFinRootZ, FFinTipZ, p.z);
        float c = ACO_F35BPaint.Inv(FFinLE(p.z), FFinTE(p.z), p.y);
        float zE = h >= 0f ? ACO_F35BPaint.Lerp01(EFinRootZ, EFinTipZ, h) : EFinRootZ + (p.z - FFinRootZ);
        float d = ax - (FFinRootX + FFinSlope * (p.z - FFinRootZ));   // 꼬리 면에서 바깥(+) · 안쪽(−) 거리
        float axE = EFinRootX + EFinSlope * (zE - EFinRootZ) + d;
        float zc = Mathf.Max(zE, EFinRootZ);
        return new Vector3(sx * axE, ACO_F35BPaint.Lerp01(EFinLE(zc), EFinTE(zc), c), zE);
    }

    /// 꼬리 실제 미터 좌표(앞전에서 뒤로, 끝단(셰이더 ACO_FIN_CAP_Z에 대응하는 높이) 아래 깊이, 3, 그 높이 시위) — 성조기 별 격자 · 윤곽선(6-376 방식).
    private static Vector4 FinLocal(Vector3 p)
    {
        float le = FFinLE(p.z);
        float capZ = FFinRootZ + ACO_F35BPaint.Inv(EFinRootZ, EFinTipZ, EFinCapZ) * (FFinTipZ - FFinRootZ);
        return new Vector4(p.y - le, capZ - p.z, 3f, FFinTE(p.z) - le);
    }

    private static float[] WidthProfile(List<Vector3> pts)
    {
        var w = new float[WN];
        foreach (Vector3 p in pts)
        {
            int i = Mathf.Clamp(Mathf.RoundToInt((p.y - WMin) / WStep), 0, WN - 1);
            w[i] = Mathf.Max(w[i], Mathf.Abs(p.x));
        }
        for (int i = 1; i < WN; i++) { if (w[i] <= 0f) { w[i] = w[i - 1]; } }
        var o = new float[WN];
        for (int i = 0; i < WN; i++) { float s = 0; int c = 0; for (int j = i - 1; j <= i + 1; j++) { if (j >= 0 && j < WN) { s += w[j]; c++; } } o[i] = s / c; }
        return o;
    }

    // ───────────── 저장 ─────────────

    private static string Key(Renderer r) { return r.name.Replace('　', '_').Replace(' ', '_').Replace('.', '_'); }

    private static Mesh SourceOf(Mesh m)
    {
        if (m == null) { return null; }
        string path = AssetDatabase.GetAssetPath(m);
        if (!path.StartsWith(Dir)) { return m; }
        string src = ACO_PaintInstaller.ReadUserDataPublic(path, "src");
        if (string.IsNullOrEmpty(src) || !GlobalObjectId.TryParse(src, out GlobalObjectId id)) { return null; }
        return GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) as Mesh;
    }

    private static Mesh Save(Mesh copy, Mesh source, string key)
    {
        string path = $"{Dir}/PaintMask_F14_{key}.asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
        {
            EditorUtility.CopySerialized(copy, existing);
            existing.name = "PaintMask_F14_" + key;
            // CopySerialized는 GPU 쪽 정점 데이터를 다시 올리지 않는다(6-376) — 칠 데이터를 다시 대입
            existing.colors = copy.colors;
            var uv2 = new List<Vector3>(); copy.GetUVs(2, uv2); existing.SetUVs(2, uv2);
            var uv3 = new List<Vector4>(); copy.GetUVs(3, uv3); if (uv3.Count == uv2.Count) { existing.SetUVs(3, uv3); }
            var uv4 = new List<Vector3>(); copy.GetUVs(4, uv4); if (uv4.Count == uv2.Count) { existing.SetUVs(4, uv4); }
            for (int i = 0; i < copy.subMeshCount; i++) { existing.SetTriangles(copy.GetTriangles(i), i); }   // 이음매를 메워 삼각형이 늘 수 있다(2026-12-07) — 색인도 다시 대입
            EditorUtility.SetDirty(existing);
            AssetDatabase.SaveAssetIfDirty(existing);
            Object.DestroyImmediate(copy);
        }
        else { AssetDatabase.CreateAsset(copy, path); }
        AssetImporter imp = AssetImporter.GetAtPath(path);
        string ud = "src=" + GlobalObjectId.GetGlobalObjectIdSlow(source) + ";v=" + ACO_PaintInstaller.MaskVersion;
        if (imp != null && imp.userData != ud) { imp.userData = ud; imp.SaveAndReimport(); }
        return AssetDatabase.LoadAssetAtPath<Mesh>(path);
    }

    // ───────────── 꾸미기 스튜디오 미리보기(A) ─────────────

    /// 꾸미기 스튜디오 샘플 아래 F-14 미리보기(꺼 둠)를 새로 굽는다 — 바퀴 내린 전시 자세의 F-14 모델 전부(조종석 안 화면 · 글자 · 무장 · 파티클 제외)를
    /// 기체 기준 정적 메시로(도장 마스크 포함). F-14가 없거나 도장 미지원이면 있던 것을 지운다. 연결은 Bake.
    public static string InstallStudio()
    {
        ACO_DecalStudio studio = Object.FindObjectOfType<ACO_DecalStudio>(true);
        if (studio == null || studio.SampleRoot == null) { return "스튜디오 없음"; }
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        Transform old = studio.SampleRoot.Find(HolderName);
        if (old != null) { Undo.DestroyObjectImmediate(old.gameObject); }
        if (ExpectedCount(asset) == 0)
        {
            EditorSceneManager.MarkSceneDirty(studio.gameObject.scene);
            return "F-14 없음(미리보기 지움)";
        }
        ACO_PaintInstaller.EnsureFolderPublic(StudioDir);
        var parts = new List<KeyValuePair<Mesh, Material[]>>();
        var names = new List<string>();
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
            var v = go.GetComponentInChildren<ACO_AirframeVariant>(true);
            ACO_PaintInstaller.ShowAirframe(v, 3);
            Transform prof = Profile(go.transform);
            Pose(prof, true);
            Transform veh = go.GetComponentInChildren<SaccFlightAndVehicles.SaccEntity>(true).transform;
            var used = new HashSet<string>();
            foreach (Renderer r in prof.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer)) { continue; }
                if (r.GetComponent<TMP_Text>() != null || Under(r.transform, prof, "InVehicleOnly") || ACO_PaintInstaller.InMeshKeep(r.transform)) { continue; }
                string nm = Key(r);
                for (int k = 2; used.Contains(nm); k++) { nm = Key(r) + "_" + k; }
                Mesh m = ACO_F35BStudio.BakeRenderer(r, veh, Prefix + nm);
                if (m == null) { continue; }
                used.Add(nm);
                parts.Add(new KeyValuePair<Mesh, Material[]>(SaveStudio(m), r.sharedMaterials));
                names.Add(nm);
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }

        var holder = new GameObject(HolderName);
        Undo.RegisterCreatedObjectUndo(holder, "ACO F-14 preview");
        holder.transform.SetParent(studio.SampleRoot, false);
        int tris = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            var g = new GameObject(Prefix + names[i]);
            g.transform.SetParent(holder.transform, false);
            g.AddComponent<MeshFilter>().sharedMesh = parts[i].Key;
            g.AddComponent<MeshRenderer>().sharedMaterials = parts[i].Value;
            tris += parts[i].Key.triangles.Length / 3;
        }
        holder.SetActive(false);
        EditorSceneManager.MarkSceneDirty(studio.gameObject.scene);
        return $"F-14 스튜디오 미리보기: 부품 {parts.Count}개 · {tris}삼각형 · " + ACO_F14Studio.InstallExtras();   // 데칼 조준면 · 키 · 표시 미리보기(6-413)
    }

    private static Mesh SaveStudio(Mesh mesh)
    {
        string path = $"{StudioDir}/{mesh.name}.asset";
        Mesh old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
        EditorUtility.CopySerialized(mesh, old);
        old.vertices = mesh.vertices;   // GPU 쪽도 다시 올린다(6-376)
        if (mesh.colors != null && mesh.colors.Length == mesh.vertexCount) { old.colors = mesh.colors; }
        var u2 = new List<Vector3>(); mesh.GetUVs(2, u2); if (u2.Count == mesh.vertexCount) { old.SetUVs(2, u2); }
        var u3 = new List<Vector4>(); mesh.GetUVs(3, u3); if (u3.Count == mesh.vertexCount) { old.SetUVs(3, u3); }
        var u4 = new List<Vector3>(); mesh.GetUVs(4, u4); if (u4.Count == mesh.vertexCount) { old.SetUVs(4, u4); }
        old.RecalculateBounds();
        Object.DestroyImmediate(mesh);
        EditorUtility.SetDirty(old);
        AssetDatabase.SaveAssetIfDirty(old);
        return old;
    }

    /// 샘플의 F-14 미리보기에서 도장하는 렌더러(몸체 재질 칸 · 마스크 있음) — 도장 고르기(Bake) · 빌드 지킴이가 쓴다.
    public static void SampleTargets(Transform sampleRoot, List<Renderer> rs, List<int> slots, List<Material> mats)
    {
        Material paint = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        Material paintK = AssetDatabase.LoadAssetAtPath<Material>(MatKomonoPath);
        Transform holder = sampleRoot != null ? sampleRoot.Find(HolderName) : null;
        if (holder == null || paint == null) { return; }
        Transform weap = holder.Find(ACO_F14Studio.WeaponsName);
        foreach (MeshRenderer mr in holder.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (weap != null && mr.transform.IsChildOf(weap)) { continue; }   // 무장 미리보기는 칠하지 않는다(6-413)
            MeshFilter mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null || mf.sharedMesh.colors == null || mf.sharedMesh.colors.Length == 0) { continue; }
            int slot = System.Array.FindIndex(mr.sharedMaterials, m => m != null && m.name == BodyMat);
            Material pm = paint;
            if (slot < 0 && paintK != null && KomonoPaint.Any(k => mr.name == Prefix + k.Replace('.', '_'))) { slot = System.Array.FindIndex(mr.sharedMaterials, m => m != null && m.name == KomonoMat); pm = paintK; }
            if (slot < 0) { continue; }
            rs.Add(mr);
            if (slots != null) { slots.Add(slot); }
            mats.Add(pm);
        }
    }

    /// 스튜디오 미리보기가 맞는가(Setup Check — 도장 IsCurrent): F-14 도장이 있으면 샘플 아래 미리보기에 칠하는 렌더러가 있어야 한다.
    public static bool StudioCurrent(Transform sampleRoot)
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        if (ExpectedCount(asset) == 0) { return sampleRoot == null || sampleRoot.Find(HolderName) == null; }
        var rs = new List<Renderer>();
        SampleTargets(sampleRoot, rs, null, new List<Material>());
        return rs.Count > 0;
    }

    /// 스튜디오 미리보기 묶음(Bake가 스튜디오 PreviewF14Objects에 넣는다). 없으면 null.
    public static GameObject StudioHolder(Transform sampleRoot)
    {
        Transform h = sampleRoot != null ? sampleRoot.Find(HolderName) : null;
        return h != null ? h.gameObject : null;
    }
}
