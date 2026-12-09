using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ACO;

/// F-35B 도장(6-376 4a — 2026-11-28 승인): 도장 무늬는 F/A-18 기체 좌표(Main.E 로컬)로 계산하므로(ACO_PaintPatterns.cginc — 날개 끝 · 꼬리 · 기수 자리가 숫자로 박혀 있다)
/// F-35B 정점을 부위별로 "F/A-18의 같은 부위 좌표"로 옮겨 굽는다 — 셰이더 · 무늬는 그대로, 무늬 150여 종이 F-35B에 맞게 칠해진다.
///  - 부위: 수직꼬리(뿌리 → 끝 높이 비율 · 앞뒤 비율 · 꼬리 면에서의 거리) · 주날개 · 수평꼬리(날개폭 비율 · 앞뒤 비율) · 동체(길이는 기수 · 캐노피 앞 · 날개 뿌리 앞전 · 꼬리 끝 맞춤,
///    폭은 그 자리 동체 폭 비율, 높이 그대로). 치수는 2026-11-28 두 모델을 같은 좌표(Main.E 로컬)로 잰 값.
///  - 칠하는 곳: F-35B 모델 안에서 몸체 재질(本体) 칸이 있는 렌더러(몸체 · 조종면/무장창 문 · STOVL 문 · 사다리 덮개). 사다리 · 레이더 반사판은 빼고,
///    무장창 안 · 기어 베이 · 노즐 · 조종석 · 유리는 다른 재질이라 그대로. 흡입구 안처럼 가려진 면은 E와 같은 광선 검사(바깥으로 10% 넘게 빠져나가면 칠함)로 뺀다.
///  - HHI(유료 모델) 파생이라 마스크 메시 · 도장 머티리얼은 Assets/HHI/Generated 아래(git에서 빠짐). 바퀴 올림 자세에서 굽는다.
///  - ACO_PaintInstaller.Install이 E/F 다음에 부르고(같은 ACO_VehiclePaint 목록에 붙인다), F-35B 설치(모델을 새로 만든다)가 끝나면 도장 설치를 다시 돌린다.
public static class ACO_F35BPaint
{
    public const string Dir = "Assets/HHI/Generated/PaintMasks";
    public const string MatPath = "Assets/HHI/Generated/ACO_Paint_F35B.mat";
    private const string ProfileName = "Profile_F35B";
    private const string BodyMat = "本体";
    private static readonly string[] Skip = { "梯子", "レーダーリフレクター" };
    private const int RayCount = 160;
    private const float EscapeRatio = 0.10f;
    private const float RayLength = 60f;

    // ── 치수(Main.E 로컬, m — X 날개폭 · Y 길이(기수 −) · Z 위) ──
    // 동체 길이 맞춤점: 기수 끝 · 캐노피 앞(유리에서 잼) · 주날개 뿌리 앞전 · 꼬리 끝
    // 캐노피 앞은 동체 윗면이 솟기 시작하는 곳(유리 재질 'glass 2'는 캐노피가 아니라 잴 수 없었다 — 윗면 높이 단면으로 잼)
    private const float FNose = -6.87f, FCanopyFront = -4.4f, FWingLE = 1.74f, FTail = 8.27f;
    private const float ENose = -9.23f, ECanopyFront = -4.83f, EWingLE = 1.66f, ETail = 8.99f;
    // 주날개: 뿌리(동체 옆) · 끝의 폭과 앞전 · 뒷전
    private const float FWingRoot = 2.2f, FWingTip = 5.30f, FWingRootLE = 1.74f, FWingRootTE = 4.84f, FWingTipLE = 2.75f, FWingTipTE = 4.31f;
    private const float EWingRoot = 2.2f, EWingTip = 6.26f, EWingRootLE = 1.66f, EWingRootTE = 4.25f, EWingTipLE = 2.17f, EWingTipTE = 4.03f;
    private const float FWingMaxY = 5.3f;   // 이보다 뒤 · 옆은 수평꼬리
    // 수평꼬리
    private const float FHtRoot = 1.78f, FHtTip = 3.40f, FHtRootLE = 5.55f, FHtRootTE = 8.14f, FHtTipLE = 6.38f, FHtTipTE = 7.72f, FHtZ = -0.18f;
    // E 수평꼬리(셰이더 무늬 28 주석 — 높이 z 약 −0.74, 앞전 뿌리 (1.2, 5.2), 뒷전 약 8.4, 끝 3.54 · 7.69 ~ 8.69). 2026-11-28: 높이를 F-35B 그대로(−0.18) 두어 수평꼬리 무늬(z −1.0 ~ −0.4)가 빠졌다
    private const float EHtRoot = 1.2f, EHtTip = 3.54f, EHtRootLE = 5.2f, EHtRootTE = 8.4f, EHtTipLE = 7.69f, EHtTipTE = 8.69f, EHtZ = -0.74f;
    // 수직꼬리(두 기체 모두 바깥으로 기운 기울기 0.38 — 폭 = 뿌리 폭 + 0.38 × 높이)
    private const float FinSlope = 0.38f;
    // 꼬리 뿌리(2026-11-28 다시 잼 — 사용자 "꼬리 안쪽 · 뿌리 찌그러짐"): 꼬리 면은 z 0.03(어깨와 만나는 곳)까지 내려온다. 처음 쓴 0.53은 꼬리 중간 패널선 정점이라
    // 그 아래 1/4이 동체로 옮겨져 안쪽 아래가 톱니처럼 깨졌다. 앞전 · 뒷전은 같은 직선(앞전 기울기 1.014 · 뒷전 0.471)을 뿌리까지 늘인 값.
    private const float FFinRootZ = 0.03f, FFinTipZ = 1.91f, FFinRootX = 1.46f, FFinRootLE = 4.46f, FFinRootTE = 6.76f, FFinTipLE = 6.37f, FFinTipTE = 7.65f;
    private const float EFinRootZ = -0.10f, EFinTipZ = 2.35f, EFinRootX = 1.0f;   // 뿌리는 셰이더 꼬리 영역(z > -0.12) 안쪽으로
    // F/A-18 꼬리 앞전 · 뒷전(높이 z의 함수) — 셰이더 ACO_PaintPatterns.cginc 무늬 30(성조기)이 쓰는 식과 같게(2026-11-28: 처음엔 뿌리를 y > 4.5로 잘라 잰 값(5.13 ~ 6.43)을 써서
    // F-35B 꼬리가 E 꼬리 뒤쪽 좁은 띠에만 대응 — 성조기 별 칸이 위 앞 구석에 눌렸다)
    private static float EFinLE(float z) { return 3.6f + 0.894f * z; }
    private static float EFinTE(float z) { return 7.1f - 0.08f * z; }

    /// 프리팹에 F-35B 프로필이 있는가.
    public static Transform Profile(Transform root)
    {
        foreach (ACO_AirframeProfile p in root.GetComponentsInChildren<ACO_AirframeProfile>(true)) { if (p.name == ProfileName) { return p.transform; } }
        return null;
    }

    /// 칠하는 렌더러(몸체 재질 칸이 있는 것 — 사다리 · 반사판 · 조종석 안 화면 제외)와 그 칸.
    public static List<KeyValuePair<Renderer, int>> Targets(Transform profile)
    {
        var list = new List<KeyValuePair<Renderer, int>>();
        if (profile == null) { return list; }
        foreach (Renderer r in profile.GetComponentsInChildren<Renderer>(true))
        {
            if (ACO_PaintInstaller.InMeshKeep(r.transform) || Skip.Contains(r.name.Replace('　', ' ').Trim())) { continue; }
            if (InVehicleOnly(r.transform)) { continue; }
            int slot = System.Array.FindIndex(r.sharedMaterials, m => m != null && m.name == BodyMat);
            if (slot >= 0) { list.Add(new KeyValuePair<Renderer, int>(r, slot)); }
        }
        return list;
    }

    private static bool InVehicleOnly(Transform t)
    {
        for (; t != null; t = t.parent) { if (t.name == "InVehicleOnly") { return true; } }
        return false;
    }

    public static int ExpectedCount(GameObject asset)
    {
        return Targets(Profile(asset.transform)).Count;
    }

    // ───────────── 굽기 ─────────────

    /// 미리보기 씬에서 F-35B 마스크 메시를 굽는다(렌더러 이름 → 메시). F-35B가 없으면 빈 표.
    public static Dictionary<string, Mesh> Bake(GameObject asset, List<string> log)
    {
        var result = new Dictionary<string, Mesh>();
        if (Profile(asset.transform) == null) { return result; }
        ACO_PaintInstaller.EnsureFolderPublic(Dir);
        var scene = EditorSceneManager.NewPreviewScene();
        bool hb = Physics.queriesHitBackfaces;
        var temp = new List<Mesh>();
        try
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
            var v = go.GetComponentInChildren<ACO_AirframeVariant>(true);
            Transform prof = Profile(go.transform);
            ACO_PaintInstaller.ShowAirframe(v, 2);
            Pose(prof);
            // 기체 자체 충돌체(F-35B 날개 상자 등)가 광선을 막아 날개 윗면이 '안쪽'으로 나왔다(2026-11-28) — 가림막은 아래에서 만든 메시만
            foreach (Collider col in go.GetComponentsInChildren<Collider>(true)) { col.enabled = false; }
            SkinnedMeshRenderer eMainSmr = go.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(s => s.name == "Main.E");
            if (eMainSmr == null) { Debug.LogError("[ACO] F-35B 도장: Main.E를 찾지 못했습니다."); return result; }
            Transform eMain = eMainSmr.transform;
            var targets = Targets(prof);
            Vector3 liftW = LiftWorld(prof);   // 바퀴 높이 맞춤으로 올린 양(F35BInstaller.ModelLift) — 치수는 올리기 전 기준
            // 원래 메시로 되돌리고(이미 마스크면 적어 둔 원래 메시) 꺼진 대상(STOVL 문 등)도 켠다
            var source = new Dictionary<Renderer, Mesh>();
            foreach (var kv in targets)
            {
                Mesh cur = ACO_PaintInstaller.MeshOfPublic(kv.Key);
                Mesh src = SourceOf(cur);
                if (src == null) { Debug.LogError($"[ACO] F-35B 도장: '{kv.Key.name}'의 원래 메시를 찾지 못했습니다 — F-35B 설치를 다시 하세요."); return result; }
                SetMesh(kv.Key, src);
                source[kv.Key] = src;
                kv.Key.gameObject.SetActive(true);
            }
            // 가림막: 칠하는 것 + 조종석 · 내부 · 엔진 · 노즐(바퀴 · 작은 내부 부품 · 무장은 뺀다)
            var occ = new List<Renderer>(targets.Select(kv => kv.Key));
            foreach (Renderer r in prof.GetComponentsInChildren<Renderer>(false))
            {
                string n = r.name.Replace('　', ' ');
                if (n == "コックピット" || n == "内部" || n == "エンジン" || n == "可変ノズル") { occ.Add(r); }
            }
            var baked = new Dictionary<Renderer, Mesh>();
            foreach (Renderer r in occ.Distinct())
            {
                Mesh m = BakedWorld(r);
                if (m == null) { continue; }
                temp.Add(m);
                baked[r] = m;
                var c = new GameObject("occ_" + r.name);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(c, scene);
                c.AddComponent<MeshCollider>().sharedMesh = m;   // 이미 월드 좌표
            }
            Physics.SyncTransforms();
            Physics.queriesHitBackfaces = true;
            PhysicsScene ps = scene.GetPhysicsScene();
            Vector3[] dirs = Dirs(RayCount);
            float canopyFront = FCanopyFront;
            var bodyPts = new List<Vector3>();
            foreach (var kv in targets) { if (baked.TryGetValue(kv.Key, out Mesh bm)) { foreach (Vector3 w in bm.vertices) { bodyPts.Add(eMain.InverseTransformPoint(w - liftW)); } } }
            var fWidth = WidthProfile(bodyPts, false);
            var eWidth = EWidthProfile(eMainSmr, eMain);
            int parts = 0;
            foreach (var kv in targets)
            {
                Renderer r = kv.Key;
                if (!baked.TryGetValue(r, out Mesh m)) { continue; }
                Vector3[] vw = m.vertices;   // 월드
                Vector3[] nw = m.normals;    // 월드
                int nv = vw.Length;
                // 정점 마스크 = 붙은 면들의 면적 가중 평균(2026-11-28: F-35B 날개 윗면은 큰 삼각형 몇 개가 안쪽 면 여러 개와 정점을 나눠 써서
                // 단순 평균이면 0.5 아래로 떨어져 넓은 면이 통째로 안 칠해졌다)
                var sum = new float[nv];
                var cnt = new float[nv];
                int ext = 0, inn = 0;
                int bodySub = kv.Value;
                for (int sub = 0; sub < m.subMeshCount; sub++)
                {
                    int[] tris = m.GetTriangles(sub);
                    for (int t = 0; t < tris.Length; t += 3)
                    {
                        bool e = false;
                        float area = 0f;
                        if (sub == bodySub)
                        {
                            Vector3 a = vw[tris[t]], b = vw[tris[t + 1]], c = vw[tris[t + 2]];
                            Vector3 fn = Vector3.Cross(b - a, c - a);
                            if (fn.sqrMagnitude < 1e-12f) { continue; }
                            area = fn.magnitude * 0.5f;
                            fn.Normalize();
                            Vector3 o = (a + b + c) / 3f + fn * 0.02f;
                            int esc = 0, tot = 0;
                            foreach (Vector3 d in dirs)
                            {
                                if (Vector3.Dot(d, fn) < 0.05f) { continue; }
                                tot++;
                                if (!ps.Raycast(o, d, RayLength)) { esc++; }
                            }
                            e = tot > 0 && (float)esc / tot >= EscapeRatio;
                            if (e) { ext++; } else { inn++; }
                        }
                        float wgt = sub == bodySub ? Mathf.Max(area, 1e-6f) : 1e-6f;
                        for (int k = 0; k < 3; k++) { sum[tris[t + k]] += e ? wgt : 0f; cnt[tris[t + k]] += wgt; }
                    }
                }
                var cols = new Color[nv];
                var pos = new List<Vector3>(nv);
                var finUv = new List<Vector4>(nv);   // 꼬리 실제 미터 좌표(성조기 별 격자 — 셰이더 무늬 30)
                var real = new List<Vector3>(nv);    // 실제 좌표(반복 무늬 모양 — 셰이더 pr, 6-376)
                for (int i = 0; i < nv; i++)
                {
                    float mask = cnt[i] > 0 ? sum[i] / cnt[i] : 0f;
                    Vector3 lp = eMain.InverseTransformPoint(vw[i] - liftW);
                    Vector3 ln = eMain.InverseTransformDirection(nw != null && i < nw.Length ? nw[i] : Vector3.up).normalized;
                    cols[i] = new Color(mask, ln.x * 0.5f + 0.5f, ln.y * 0.5f + 0.5f, ln.z * 0.5f + 0.5f);
                    bool outerN = OuterFacing(lp, ln);
                    pos.Add(ToE(lp, outerN, canopyFront, fWidth, eWidth));
                    finUv.Add(FinLocal(lp, outerN));
                    real.Add(lp);
                }
                Mesh copy = Object.Instantiate(source[r]);
                string key = Key(r);
                copy.name = "PaintMask_F35B_" + key;
                copy.colors = cols;
                copy.SetUVs(2, pos);
                copy.SetUVs(3, finUv);
                copy.SetUVs(4, real);
                result[r.name] = Save(copy, source[r], key);
                parts++;
                log.Add($"F-35B {r.name}: 칠함 {ext}면 · 안쪽 {inn}면");
            }
            log.Add($"F-35B 도장: 렌더러 {parts}개, 캐노피 앞 y {canopyFront:F2} → {ECanopyFront}");
            return result;
        }
        finally
        {
            foreach (Mesh m in temp) { Object.DestroyImmediate(m); }
            Physics.queriesHitBackfaces = hb;
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    /// 프리팹(편집 중인 내용)에 마스크 메시를 넣고 도장 목록에 붙인다. 붙인 수.
    public static int Attach(Transform root, Dictionary<string, Mesh> masks, Shader shader, List<Renderer> rs, List<int> slots, List<Material> mats)
    {
        Transform prof = Profile(root);
        if (prof == null || masks == null || masks.Count == 0) { return 0; }
        Material paint = null;
        int n = 0;
        foreach (var kv in Targets(prof))
        {
            if (!masks.TryGetValue(kv.Key.name, out Mesh mask) || mask == null) { continue; }
            if (paint == null) { paint = ACO_PaintInstaller.PaintMaterialPublic(MatPath, shader, kv.Key.sharedMaterials[kv.Value]); DetailRef(paint); Matte(paint); }
            SetMesh(kv.Key, mask);
            rs.Add(kv.Key);
            slots.Add(kv.Value);
            mats.Add(paint);
            n++;
        }
        return n;
    }

    // ───────────── 좌표 옮기기 ─────────────

    internal static float Lerp01(float a, float b, float t) { return a + (b - a) * t; }
    internal static float Inv(float a, float b, float v) { return Mathf.Abs(b - a) < 1e-5f ? 0f : (v - a) / (b - a); }

    /// 조각 직선(xs 오름차순 → ys).
    internal static float Pl(float v, float[] xs, float[] ys)
    {
        if (v <= xs[0]) { return ys[0] + (v - xs[0]) * (ys[1] - ys[0]) / Mathf.Max(xs[1] - xs[0], 1e-5f); }
        for (int i = 1; i < xs.Length; i++)
        {
            if (v <= xs[i]) { return Lerp01(ys[i - 1], ys[i], Inv(xs[i - 1], xs[i], v)); }
        }
        int k = xs.Length - 1;
        return ys[k] + (v - xs[k]) * (ys[k] - ys[k - 1]) / Mathf.Max(xs[k] - xs[k - 1], 1e-5f);
    }

    /// 꼬리 정점이면 (앞전에서 뒤로 m, 꼭대기 띠(셰이더 ACO_FIN_CAP_Z에 대응하는 높이) 아래로 m, 1, 0), 아니면 0 — 별 격자를 찌그러짐 없이 반복(6-376).
    private const float EFinCapZ = 2.08f;
    private static Vector4 FinLocal(Vector3 p, bool outer)
    {
        if (!IsFin(p, outer)) { return new Vector4(0f, 0f, 2f, 0f); }   // F-35B 그 밖(셰이더가 F-35B임을 안다 — 다크라인 옆면 폭)
        float h = Inv(FFinRootZ, FFinTipZ, p.z);
        float le = Lerp01(FFinRootLE, FFinTipLE, h);
        float capZ = FFinRootZ + Inv(EFinRootZ, EFinTipZ, EFinCapZ) * (FFinTipZ - FFinRootZ);
        float chord = Lerp01(FFinRootTE, FFinTipTE, h) - le;   // 그 높이 꼬리 앞뒤 폭(성조기 별 칸 뒤 경계 — 셰이더가 x / 폭 < 0.5)
        return new Vector4(p.y - le, capZ - p.z, 1f, chord);
    }

    /// 바깥을 보는 면(법선이 기체 바깥쪽) — 꼬리 바깥면은 뒤쪽에서 꼬리 붐 옆면으로 z −0.22까지 같은 면으로 이어진다.
    private static bool OuterFacing(Vector3 p, Vector3 n) { return n.x * (p.x < 0 ? -1f : 1f) > 0.8f; }

    /// 뿌리 아래 바깥 옆벽: 꼬리 면보다 더 서 있어 아래로 갈수록 꼬리 면에서 멀어진다(z −0.30에서 약 0.27m) — 허용 폭을 아래로 갈수록 넓힌다.
    private static float FinThick(Vector3 p, bool outer) { return outer && p.z < FFinRootZ ? 0.12f + (FFinRootZ - p.z) * 0.6f : 0.12f; }

    private static bool IsFin(Vector3 p) { return IsFin(p, false); }

    private static bool IsFin(Vector3 p, bool outer)
    {
        float ax = Mathf.Abs(p.x);
        // 바깥면은 z −0.27까지(사용자 2026-11-28 "꼬리 바깥 아래가 파먹은 것처럼" — 뒤쪽 뿌리 아래 꼬리 붐 옆면이 몸색이라 계단처럼 파였다)
        if (p.z < FFinRootZ - (outer ? 0.34f : 0.10f)) { return false; }   // 바깥 옆벽은 동체 · 수평꼬리와 꺾이는 곳(z −0.31)까지   // 뿌리 정점 몇 개가 z −0.06까지 내려간다(러더 힌지 홈 — 안쪽 뿌리에 홈이 남았다). 그 아래(뒤쪽 z −0.2)는 꼬리 붐 동체 — 꼬리로 잡으면 안쪽 갑판에 계단이 생겼다
        float h = Inv(FFinRootZ, FFinTipZ, p.z);
        if (p.y < Lerp01(FFinRootLE, FFinTipLE, h) - 0.10f || p.y > Lerp01(FFinRootTE, FFinTipTE, h) + 0.40f) { return false; }   // 그 높이 꼬리 앞뒤 안(러더 아래 끝은 뒷전 선보다 뒤로 나온다 — 바깥 뿌리 뒤에 조각이 남았다)
        float plane = FFinRootX + FinSlope * (p.z - FFinRootZ);
        return Mathf.Abs(ax - plane) < FinThick(p, outer);   // 꼬리 두께 ±0.06(뿌리 아래 바깥 옆벽은 더 넓게) — 어깨 동체가 꼬리로 잡히지 않게
    }

    /// 프로필을 바퀴 높이에 맞춰 올린 양(월드 — ACO_F35BInstaller.ModelLift, 프로필 로컬 위치). 옛 설치(0)도 그대로 맞는다.
    public static Vector3 LiftWorld(Transform prof)
    {
        if (prof == null || prof.parent == null) { return Vector3.zero; }
        return prof.position - prof.parent.position;
    }

    /// F-35B 좌표(Main.E 로컬) → F/A-18 같은 부위 좌표.
    /// 2026-11-28 사용자 "꼬리 안쪽 · 뿌리, 한쪽 날개 뿌리 찌그러짐": 부위를 딱 잘라 옮기면 뿌리에서 꼬리 좌표(뿌리 z −0.10)와 동체 좌표(높이 그대로 0.5)가
    /// 0.6m 어긋나 뿌리 삼각형이 늘어나며 무늬 경계가 톱니처럼 깨졌다 — 부위 좌표를 뿌리 근처 띠에서 부드럽게 섞어 이어지게 한다(각 부위 식은 뿌리 밖으로 연장).
    private static Vector3 ToE(Vector3 p, bool outer, float canopyFront, float[] fW, float[] eW)
    {
        Vector3 r = FuseE(p, canopyFront, fW, eW);
        r = Vector3.Lerp(r, WingE(p), WingW(p));
        r = Vector3.Lerp(r, HtE(p), HtW(p));
        r = Vector3.Lerp(r, FinE(p), FinW(p, outer));
        return r;
    }

    internal static float Smooth(float a, float b, float v) { return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((v - a) / (b - a))); }

    private static float FinPlane(float z) { return FFinRootX + FinSlope * (z - FFinRootZ); }

    /// 꼬리 무게: 꼬리 면에서 0.1m 안 · 뿌리 아래 0.2m부터 · 그 높이 앞전 앞 0.35m · 뒷전 뒤 0.35m까지.
    private static float FinW(Vector3 p, bool outer)
    {
        float d = Mathf.Abs(Mathf.Abs(p.x) - FinPlane(p.z));
        float h = Inv(FFinRootZ, FFinTipZ, Mathf.Max(p.z, FFinRootZ));
        float le = Lerp01(FFinRootLE, FFinTipLE, h), te = Lerp01(FFinRootTE, FFinTipTE, h);
        float t = FinThick(p, outer);
        return (1f - Smooth(t - 0.02f, t + 0.13f, d)) * (outer ? Smooth(FFinRootZ - 0.50f, FFinRootZ - 0.36f, p.z) : Smooth(FFinRootZ - 0.20f, FFinRootZ + 0.02f, p.z)) * Smooth(le - 0.35f, le - 0.05f, p.y) * (1f - Smooth(te + 0.40f, te + 0.65f, p.y));
    }

    private static Vector3 FinE(Vector3 p)
    {
        float ax = Mathf.Abs(p.x), sx = p.x < 0 ? -1f : 1f;
        float h = Inv(FFinRootZ, FFinTipZ, p.z);
        float hc = Mathf.Max(h, 0f);
        float le = Lerp01(FFinRootLE, FFinTipLE, hc), te = Lerp01(FFinRootTE, FFinTipTE, hc);
        float c = Inv(le, te, p.y);
        // 뿌리 위는 꼬리 높이 비율, 뿌리 아래는 같은 길이로(동체 쪽으로 이어진다)
        float zE = h >= 0f ? Lerp01(EFinRootZ, EFinTipZ, h) : EFinRootZ + (p.z - FFinRootZ);
        float hE = Inv(EFinRootZ, EFinTipZ, zE);
        float d = ax - FinPlane(p.z);
        float axE = EFinRootX + FinSlope * (zE - EFinRootZ) + d;
        float zc = Mathf.Max(zE, EFinRootZ);
        return new Vector3(sx * axE, Lerp01(EFinLE(zc), EFinTE(zc), c), zE);
    }

    /// 주날개 무게: 뿌리 안쪽 0.3m부터 · 높이 0.25 ~ 0.45에서 · 수평꼬리 쪽 경계 앞뒤 0.3m에서.
    private static float WingW(Vector3 p)
    {
        return Smooth(FWingRoot - 0.30f, FWingRoot + 0.02f, Mathf.Abs(p.x)) * (1f - Smooth(0.25f, 0.45f, p.z)) * (1f - Smooth(FWingMaxY - 0.25f, FWingMaxY + 0.05f, p.y));
    }

    private static Vector3 WingE(Vector3 p)
    {
        float ax = Mathf.Abs(p.x), sx = p.x < 0 ? -1f : 1f;
        float s = Inv(FWingRoot, FWingTip, ax);
        float sc = Mathf.Max(s, 0f);
        float c = Inv(Lerp01(FWingRootLE, FWingTipLE, sc), Lerp01(FWingRootTE, FWingTipTE, sc), p.y);
        float axE = s >= 0f ? Lerp01(EWingRoot, EWingTip, s) : EWingRoot + (ax - FWingRoot);   // 뿌리 안쪽은 같은 길이로
        float yE = Lerp01(Lerp01(EWingRootLE, EWingTipLE, sc), Lerp01(EWingRootTE, EWingTipTE, sc), c);
        return new Vector3(sx * axE, yE, p.z);
    }

    /// 수평꼬리 무게: 뿌리 안쪽 0.25m부터 · 높이 −0.55 ~ 0.12 띠 · 주날개 쪽 경계 뒤.
    private static float HtW(Vector3 p)
    {
        return Smooth(FHtRoot - 0.25f, FHtRoot + 0.02f, Mathf.Abs(p.x)) * Smooth(-0.60f, -0.45f, p.z) * (1f - Smooth(0.0f, 0.15f, p.z)) * Smooth(FWingMaxY - 0.05f, FWingMaxY + 0.25f, p.y);
    }

    private static Vector3 HtE(Vector3 p)
    {
        float ax = Mathf.Abs(p.x), sx = p.x < 0 ? -1f : 1f;
        float s = Inv(FHtRoot, FHtTip, ax);
        float sc = Mathf.Max(s, 0f);
        float c = Inv(Lerp01(FHtRootLE, FHtTipLE, sc), Lerp01(FHtRootTE, FHtTipTE, sc), p.y);
        float axE = s >= 0f ? Lerp01(EHtRoot, EHtTip, s) : EHtRoot + (ax - FHtRoot);
        float yE = Lerp01(Lerp01(EHtRootLE, EHtTipLE, sc), Lerp01(EHtRootTE, EHtTipTE, sc), c);
        return new Vector3(sx * axE, yE, EHtZ + (p.z - FHtZ));
    }

    /// 동체: 길이는 맞춤점 사이 직선, 폭은 그 자리 동체 폭 비율, 높이 그대로.
    private static Vector3 FuseE(Vector3 p, float canopyFront, float[] fW, float[] eW)
    {
        float yb = Pl(p.y, new[] { FNose, canopyFront, FWingLE, FTail }, new[] { ENose, ECanopyFront, EWingLE, ETail });
        float wf = Sample(fW, p.y), we = Sample(eW, yb);
        float k = wf > 0.05f && we > 0.05f ? Mathf.Clamp(we / wf, 0.5f, 1.6f) : 1f;
        return new Vector3(p.x * k, yb, p.z);
    }

    // 동체 폭(y −10 ~ 10m, 0.25m 칸 — 칸마다 최대 |x|, 이웃과 평균)
    private const float WMin = -10f, WStep = 0.25f;
    private const int WN = 81;

    private static float[] WidthProfile(List<Vector3> pts, bool isE)
    {
        var w = new float[WN];
        foreach (Vector3 p in pts)
        {
            float ax = Mathf.Abs(p.x);
            bool part = isE ? EPart(p) : (IsFin(p) || (p.z < 0.3f && ax > FWingRoot && p.y < FWingMaxY) || (p.z < 0.0f && p.z > -0.45f && ax > FHtRoot - 0.03f && p.y >= FWingMaxY));
            if (part) { continue; }
            int i = Mathf.Clamp(Mathf.RoundToInt((p.y - WMin) / WStep), 0, WN - 1);
            w[i] = Mathf.Max(w[i], ax);
        }
        // 빈 칸은 이웃으로, 그다음 3칸 평균
        for (int i = 1; i < WN; i++) { if (w[i] <= 0f) { w[i] = w[i - 1]; } }
        var o = new float[WN];
        for (int i = 0; i < WN; i++) { float s = 0; int c = 0; for (int j = i - 1; j <= i + 1; j++) { if (j >= 0 && j < WN) { s += w[j]; c++; } } o[i] = s / c; }
        return o;
    }

    /// F/A-18 동체가 아닌 곳(주날개 · 수평꼬리 · 수직꼬리 — 셰이더와 비슷한 기준).
    private static bool EPart(Vector3 p)
    {
        float ax = Mathf.Abs(p.x);
        if (p.z < 0.3f && ax > EWingRoot && p.y < 6f) { return true; }
        if (p.z < 0.3f && ax > EHtRoot && p.y >= 6.5f) { return true; }
        return p.y > 3.55f && p.y < 7.1f && p.z > -0.12f && ax > 0.88f + 0.38f * p.z;
    }

    internal static float[] EWidthProfile(SkinnedMeshRenderer eMainSmr, Transform eMain)
    {
        var m = new Mesh();
        eMainSmr.BakeMesh(m, true);
        var pts = m.vertices.Select(v => eMain.InverseTransformPoint(eMainSmr.transform.TransformPoint(v))).ToList();
        Object.DestroyImmediate(m);
        return WidthProfile(pts, true);
    }

    internal static float Sample(float[] w, float y)
    {
        float f = (y - WMin) / WStep;
        int i = Mathf.Clamp(Mathf.FloorToInt(f), 0, WN - 2);
        return Mathf.Lerp(w[i], w[i + 1], Mathf.Clamp01(f - i));
    }

    // ───────────── 검토 렌더(무늬 모음 한 장) ─────────────

    /// 도장 목록의 [start, start+count) 무늬를 형식 type(0 E · 2 F-35B)에 칠해 칸마다 위 · 옆 두 모습으로 찍어 한 장(PNG)으로 저장한다.
    public static string RenderSheet(int type, int start, int count, string outPath, int cols = 6, bool fin = false, bool nose = false)
    {
        ACO_PaintCatalog cat = Object.FindObjectOfType<ACO_PaintCatalog>(true);
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        if (cat == null || asset == null) { return "catalog/prefab missing"; }
        int total = cat.Count();
        count = Mathf.Min(count, total - start);
        const int tw = 360, th = 300;
        int rows = Mathf.CeilToInt(count / (float)cols);
        var sheet = new Texture2D(cols * tw, rows * th, TextureFormat.RGB24, false);
        var scene = EditorSceneManager.NewPreviewScene();
        var rt = new RenderTexture(tw, th / 2, 24) { antiAliasing = 4 };
        try
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
            var v = go.GetComponentInChildren<ACO_AirframeVariant>(true);
            ACO_PaintInstaller.ShowAirframe(v, type);
            // 다른 형식만의 렌더러(뼈대에 붙은 E 조종면 등 — 게임에서는 ACO_AirframeVariant가 끈다)
            for (int i = 0; i < v.ProfileCount(); i++)
            {
                ACO_AirframeProfile pr = v.ProfileAt(i);
                if (i == type || pr == null || pr.Renderers == null) { continue; }
                foreach (Renderer rr in pr.Renderers) { if (rr != null) { rr.enabled = false; } }
            }
            if (type == 2) { Pose(Profile(go.transform)); }
            if (type == 3) { ACO_F14Paint.Pose(ACO_F14Paint.Profile(go.transform), false); }   // F-14(6-412)
            var vp = go.GetComponentInChildren<ACO_VehiclePaint>(true);
            var lightGo = new GameObject("sun");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lightGo, scene);
            var sun = lightGo.AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.1f; sun.shadows = LightShadows.None;
            var fillGo = new GameObject("fill");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(fillGo, scene);
            var fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Directional; fill.intensity = 0.8f; fill.shadows = LightShadows.None;
            var camGo = new GameObject("cam");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(camGo, scene);
            var cam = camGo.AddComponent<Camera>();
            cam.scene = scene;
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.6f, 0.65f);
            cam.targetTexture = rt;
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 100f;
            // 기체 기준(Main.E — X 날개폭, Y 길이(기수 −), Z 위)
            Transform eMain = go.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(s => s.name == "Main.E").transform;
            Vector3 c = eMain.TransformPoint(new Vector3(0f, type == 3 ? 1.0f : 0.3f, 0f));
            Vector3 up = eMain.TransformDirection(Vector3.forward);      // 기체 위(Z)
            Vector3 fwd = eMain.TransformDirection(Vector3.down);        // 기수(−Y)
            Vector3 right = eMain.TransformDirection(Vector3.right);
            lightGo.transform.rotation = Quaternion.LookRotation(-(up * 1.0f - fwd * 0.4f + right * 0.3f).normalized);
            fillGo.transform.rotation = Quaternion.LookRotation(-(right * 1.0f + up * 0.2f).normalized);
            var mpb = new MaterialPropertyBlock();
            var origMats = vp.Renderers.Select(r => r != null ? r.sharedMaterials : null).ToArray();
            var light = Color.black;
            for (int k = 0; k < count; k++)
            {
                int idx = start + k;
                for (int i = 0; i < vp.Renderers.Length; i++)
                {
                    Renderer r = vp.Renderers[i];
                    if (r == null || origMats[i] == null) { continue; }
                    var mats = (Material[])origMats[i].Clone();
                    mats[vp.Slots[i]] = vp.PaintMaterials[i];
                    r.sharedMaterials = mats;
                    r.GetPropertyBlock(mpb);
                    mpb.SetFloat("_Mode", cat.GetMode(idx)); mpb.SetFloat("_PatScale", cat.GetScale(idx));
                    mpb.SetColor("_ColA", cat.GetColorA(idx)); mpb.SetColor("_ColB", cat.GetColorB(idx)); mpb.SetColor("_ColC", cat.GetColorC(idx));
                    r.SetPropertyBlock(mpb);
                }
                for (int view = 0; view < 2; view++)
                {
                    if (nose)
                    {
                        // 기수 확대: 0 = 오른쪽 옆, 1 = 위
                        Vector3 nc = eMain.TransformPoint(new Vector3(0f, type == 2 ? -4.6f : (type == 3 ? -5.4f : -6.6f), -0.1f));
                        Vector3 dir = view == 0 ? right : up;
                        cam.transform.position = nc + dir * 40f;
                        cam.transform.rotation = Quaternion.LookRotation(-dir, view == 0 ? up : fwd);
                        cam.orthographicSize = 1.5f;
                    }
                    else if (fin)
                    {
                        // 꼬리 확대: 0 = +X 꼬리 바깥면(면에 수직), 1 = 위 · 뒤에서 두 꼬리 안쪽 면
                        Vector3 fc = eMain.TransformPoint(type == 2 ? new Vector3(1.9f, 6.75f, 1.2f) : (type == 3 ? new Vector3(1.4f, 7.7f, 0.8f) : new Vector3(1.45f, 6.0f, 1.1f)));
                        Vector3 dir = view == 0 ? (type == 3 ? right : (right * 1.0f - up * 0.38f).normalized) : (up * 1.0f - fwd * 0.35f).normalized;
                        Vector3 cc = view == 0 ? fc : eMain.TransformPoint(new Vector3(0f, type == 2 ? 6.75f : (type == 3 ? 7.7f : 6.0f), 1.0f));
                        cam.transform.position = cc + dir * 40f;
                        cam.transform.rotation = Quaternion.LookRotation(-dir, view == 0 ? up : fwd);
                        cam.orthographicSize = view == 0 ? 1.4f : 2.4f;
                    }
                    else if (view == 0)
                    {
                        // 위 · 왼쪽 앞에서 비스듬히
                        Vector3 dir = (up * 1.0f - fwd * 0.55f + right * 0.45f).normalized;
                        cam.transform.position = c + dir * 40f;
                        cam.transform.rotation = Quaternion.LookRotation(-dir, fwd);
                        cam.orthographicSize = type == 3 ? 6.6f : 6.2f;
                    }
                    else
                    {
                        // 왼쪽 옆(조금 아래에서 — 배 · 꼬리 바깥면)
                        Vector3 dir = (right * 1.0f - up * 0.15f).normalized;
                        cam.transform.position = c + dir * 40f;
                        cam.transform.rotation = Quaternion.LookRotation(-dir, up);
                        cam.orthographicSize = type == 3 ? 3.6f : 3.4f;
                    }
                    cam.Render();
                    RenderTexture.active = rt;
                    var tile = new Texture2D(tw, th / 2, TextureFormat.RGB24, false);
                    tile.ReadPixels(new Rect(0, 0, tw, th / 2), 0, 0);
                    tile.Apply();
                    RenderTexture.active = null;
                    int cx = (k % cols) * tw, cy = (rows - 1 - k / cols) * th + (view == 0 ? th / 2 : 0);
                    sheet.SetPixels(cx, cy, tw, th / 2, tile.GetPixels());
                    Object.DestroyImmediate(tile);
                }
            }
            cam.targetTexture = null;
            sheet.Apply();
            System.IO.File.WriteAllBytes(outPath, sheet.EncodeToPNG());
            return $"{outPath} ({count} schemes from {start}, total {total})";
        }
        finally
        {
            Object.DestroyImmediate(sheet);
            rt.Release();
            Object.DestroyImmediate(rt);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    // ───────────── 도우미 ─────────────

    public static void PoseGearUp(Transform prof) { Pose(prof); }

    /// 바퀴 올림 · 캐노피 닫힘 · 사다리 · STOVL 문 닫힘(F-35B 애니메이터 클립을 직접 샘플).
    private static void Pose(Transform prof)
    {
        Animator an = prof.GetComponentsInChildren<Animator>(true).FirstOrDefault(a => a.runtimeAnimatorController != null);
        if (an == null) { Debug.LogWarning("[ACO] F-35B 도장: 애니메이터가 없어 지금 자세로 굽습니다."); return; }
        foreach (AnimationClip c in an.runtimeAnimatorController.animationClips)
        {
            if (c.name == "GearUp f35 B") { c.SampleAnimation(an.gameObject, c.length); }
            if (c.name == "CanopyOpen f35 B" || c.name == "hashigo B" || c.name == "stovl on") { c.SampleAnimation(an.gameObject, 0f); }
        }
    }

    /// 렌더러의 지금 모양(스킨 포함)을 월드 좌표 메시로.
    internal static Mesh BakedWorld(Renderer r)
    {
        Mesh m;
        if (r is SkinnedMeshRenderer s)
        {
            if (s.sharedMesh == null) { return null; }
            m = new Mesh();
            s.BakeMesh(m, true);
        }
        else
        {
            MeshFilter mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) { return null; }
            m = Object.Instantiate(mf.sharedMesh);
        }
        // BakeMesh(useScale: true)는 렌더러 로컬(축척 제외) 좌표 — 부모 축척(F-14 모델 1.2)까지 localToWorldMatrix로 곱한다
        Matrix4x4 tr = r.transform.localToWorldMatrix;
        Vector3[] v = m.vertices;
        Vector3[] n = m.normals;
        for (int i = 0; i < v.Length; i++) { v[i] = tr.MultiplyPoint3x4(v[i]); }
        if (n != null) { for (int i = 0; i < n.Length; i++) { n[i] = tr.MultiplyVector(n[i]).normalized; } }
        m.vertices = v;
        if (n != null && n.Length == v.Length) { m.normals = n; }
        m.RecalculateBounds();
        return m;
    }

    internal static void SetMesh(Renderer r, Mesh m)
    {
        if (r is SkinnedMeshRenderer s) { s.sharedMesh = m; }
        else { MeshFilter mf = r.GetComponent<MeshFilter>(); if (mf != null) { mf.sharedMesh = m; } }
    }

    private static string Key(Renderer r)
    {
        string n = r.name.Replace('　', '_').Replace(' ', '_').Replace('.', '_');
        return n;
    }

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
        string path = $"{Dir}/PaintMask_F35B_{key}.asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
        {
            EditorUtility.CopySerialized(copy, existing);
            existing.name = "PaintMask_F35B_" + key;
            // CopySerialized는 GPU 쪽 정점 데이터를 다시 올리지 않는다 — 에디터에서 다시 구운 마스크가 안 보이고 옛 마스크로 그려졌다(2026-11-28).
            // 색 · UV2를 다시 대입하면 올라간다
            existing.colors = copy.colors;
            var uv2 = new List<Vector3>();
            copy.GetUVs(2, uv2);
            existing.SetUVs(2, uv2);
            var uv4 = new List<Vector3>();
            copy.GetUVs(4, uv4);
            if (uv4.Count == uv2.Count) { existing.SetUVs(4, uv4); }
            var uv3 = new List<Vector4>();
            copy.GetUVs(3, uv3);
            if (uv3.Count == uv2.Count) { existing.SetUVs(3, uv3); }
            EditorUtility.SetDirty(existing);
            AssetDatabase.SaveAssetIfDirty(existing);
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

    /// 세부 밝기 기준(_DetailRef): E 텍스처 평균 밝기 대비 F-35B 텍스처 평균 밝기로 맞춘다(E 0.42 — 같은 색이 비슷한 밝기로 나오게).
    internal static void DetailRef(Material paint)
    {
        Material e = AssetDatabase.LoadAssetAtPath<Material>(ACO_PaintInstaller.PaintMatE);
        float le = MeanLum(e != null ? e.GetTexture("_MainTex") : null);
        float lf = MeanLum(paint.GetTexture("_MainTex"));
        float refE = e != null && e.HasProperty("_DetailRef") ? e.GetFloat("_DetailRef") : 0.42f;
        float v = le > 0.01f && lf > 0.01f ? refE * lf / le : refE;
        paint.SetFloat("_DetailRef", v);
        EditorUtility.SetDirty(paint);
        AssetDatabase.SaveAssetIfDirty(paint);
    }

    /// F-35B 몸체 재질은 금속성 · 광택 맵이 강해 위에서 보면 하늘이 비쳐 칠한 색이 지워졌다(2026-11-28) — 도장 머티리얼은 맵 대신 금속성 0 · 광택 0.3(E 도장과 비슷하게).
    internal static void Matte(Material paint)
    {
        paint.SetFloat("_UseMetallicMap", 0f);
        paint.SetFloat("_Metallic", 0f);
        paint.SetFloat("_Glossiness", 0.3f);
        EditorUtility.SetDirty(paint);
        AssetDatabase.SaveAssetIfDirty(paint);
    }

    private static float MeanLum(Texture t)
    {
        if (t == null) { return 0f; }
        var rt = RenderTexture.GetTemporary(64, 64, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        Graphics.Blit(t, rt);
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(64, 64, TextureFormat.RGBA32, false, true);
        tex.ReadPixels(new Rect(0, 0, 64, 64), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        float s = 0;
        int n = 0;
        foreach (Color c in tex.GetPixels()) { if (c.a < 0.5f) { continue; } s += 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b; n++; }
        Object.DestroyImmediate(tex);
        return n > 0 ? s / n : 0f;
    }

    internal static Vector3[] Dirs(int n)
    {
        var d = new Vector3[n];
        float ga = Mathf.PI * (3f - Mathf.Sqrt(5f));
        for (int i = 0; i < n; i++)
        {
            float y = 1f - (i + 0.5f) * 2f / n;
            float r = Mathf.Sqrt(1f - y * y);
            float t = ga * i;
            d[i] = new Vector3(Mathf.Cos(t) * r, y, Mathf.Sin(t) * r);
        }
        return d;
    }
}
