using System.Collections.Generic;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using SaccFlightAndVehicles;
using ACO;

/// 보스 C.K.W(Circum-orbital Kinetic Weapon) 프리팹 NPC_CKW. 모델은 HZI "SOLG"(유료 — Assets/HZI는 gitignore, 이 모델에서 나온 메시 · 재질도 그 폴더 안에만 둔다).
/// 크기 ×20(포신 안 레일 사이 32m — F/A-18이 지나간다). 모델 +x(코어 쪽) = 앞(유니티 +z), 긴 포신 = 뒤.
/// 구조(공중 요새 · HYDRA와 같은 함선 규칙 — 본체 SaccTarget · Animator는 루트, 루트엔 콜라이더 없음):
///  - Hull(층 11, 자체 SaccTarget이 피해 흡수): 몸통 · 포신(메시 충돌 — 포신 안을 날 수 있다) · 죔쇠 · 앞뒤 셔터(틀 + 경첩 날개 4장)
///  - ArmSpin: 팔 4개(Arm_i — 메시 · 충돌 상자(자체 흡수) · 뿌리 부위 · 뒷면 포탑 6문: 기총 · VLS × 2 + L-APS 자리 2곳 — 마주 보는 팔 0 · 2의 허브 쪽 첫 자리만 L-APS(6-432 — 모두 2문), 나머지 6곳은 공격 레이저(6-433), HYDRA 포탑 모델 ×2)
///  - PanelSpin: 전지판 12장(부위 — 메시 · 판정 상자 · 충돌 상자(자체 흡수))
///  - Round: 포신 앞쪽에 장전된 탄두(V2 + 고리 C — 부위, 직격만)
public static partial class ACO_PrefabBuilder
{
    public const string CkwPrefab = "NPC_CKW";
    public const string CkwFbx = "Assets/HZI/SOLG/SOLG/SOLG.fbx";
    private const string CkwAssetDir = "Assets/HZI/SOLG/ACO_CKW";
    public const float CkwScale = 20f;
    public const float CkwPanelHealth = 300f;
    public const float CkwArmHealth = 1500f;
    public const float CkwRoundHealth = 400f;   // 6-431: 800 → 400(사용자 2026-12-07 "탄두 HP 지금의 절반으로")
    private const float CkwTurretScale = 1f;   // 히드라 포탑과 같은 크기(사용자 2026-12-06 — 멀리서 점처럼 보여도 같게, 예전 2배)
    private static readonly Quaternion CkwR = Quaternion.Euler(0f, -90f, 0f);

    // 모델 치수(모델 단위 — SOLG.fbx 노드에서 잰 값)
    private const float CkwFront = 2.0f, CkwRear = -26.07f, CkwArmRear = -2.01f, CkwArmFront = -1.20f;
    private static readonly Vector3 CkwRoundCenter = new Vector3(0f, 0f, -2.3f);   // 유니티(m)
    private static readonly Vector3 CkwRoundSize = new Vector3(18f, 18f, 70f);

    /// 모델 좌표(모델 단위) → 유니티 루트 좌표(m).
    private static Vector3 CkwP(Vector3 m) { return new Vector3(-m.z, m.y, m.x) * CkwScale; }

    private static Transform CkwNode(GameObject fbx, string node)
    {
        Transform t = fbx.transform.Find(node);
        if (t == null || t.GetComponent<MeshFilter>() == null) { throw new System.InvalidOperationException($"[ACO] {CkwFbx}에 {node}이 없습니다."); }
        return t;
    }

    /// FBX 노드 하나를 parent(루트 기준 자리 parentPos, 회전 없음) 아래 메시 오브젝트로. extra = 모델 좌표에서 더 옮기는 변환(탄두).
    private static GameObject CkwMesh(Transform parent, Vector3 parentPos, GameObject fbx, string node, string name, Material mat, int layer, Matrix4x4? extra = null, Quaternion? extraRot = null)
    {
        Transform src = CkwNode(fbx, node);
        Vector3 lp = src.localPosition;
        Quaternion lr = src.localRotation;
        if (extra.HasValue) { lp = extra.Value.MultiplyPoint3x4(lp); lr = extraRot.Value * lr; }
        var go = new GameObject(name);
        go.layer = layer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = CkwP(lp) - parentPos;
        go.transform.localRotation = CkwR * lr;
        go.transform.localScale = src.localScale * CkwScale;
        go.AddComponent<MeshFilter>().sharedMesh = src.GetComponent<MeshFilter>().sharedMesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }

    /// meshObj와 같은 자세의 상자(메시 바운드 + 사방 margin m).
    private static BoxCollider CkwBoundsBox(Transform parent, string name, GameObject meshObj, float margin, int layer)
    {
        var go = new GameObject(name);
        go.layer = layer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = meshObj.transform.localPosition;
        go.transform.localRotation = meshObj.transform.localRotation;
        go.transform.localScale = meshObj.transform.localScale;
        Bounds b = meshObj.GetComponent<MeshFilter>().sharedMesh.bounds;
        Vector3 s = go.transform.localScale;
        BoxCollider box = go.AddComponent<BoxCollider>();
        box.center = b.center;
        box.size = b.size + new Vector3(2f * margin / Mathf.Abs(s.x), 2f * margin / Mathf.Abs(s.y), 2f * margin / Mathf.Abs(s.z));
        return box;
    }

    /// 피해를 흡수하는 선체 표적(층 11 — 이 아래 콜라이더에 맞으면 여기서 끝난다. HYDRA Hull과 같다).
    private static void CkwArmor(GameObject go)
    {
        go.layer = LayerFortressHull;
        AddTargetAnimator(go);
        SaccTarget armor = go.AddUdonSharpComponent<SaccTarget>();
        armor.Health = 1000000f;
        armor.RespawnDelay = 0f;
        armor.DisableBulletHitEvent = true;
    }

    /// 부위 공통(전지판 · 팔 뿌리 · 탄두): SaccTarget + ACO_FortressPart, 락온 마커, Effects(SAV 애니메이터), 연기(부서지면).
    private static ACO_FortressPart CkwPart(GameObject go, float health, int score, string label, Collider hitbox, Vector3 markerPos, float markerRadius, float smokeSize)
    {
        GameObject marker = NewLockMarker(go.transform, PartMarkerName, LayerEnemyAir, markerRadius);
        marker.transform.localPosition = markerPos;
        var effects = new GameObject("Effects");
        effects.transform.SetParent(go.transform, false);
        effects.SetActive(false);
        var show = new List<GameObject>();
        if (smokeSize > 0f)
        {
            GameObject smoke = CreateFortressSmoke(go.transform, "Smoke", markerPos, smokeSize, 40f);
            smoke.SetActive(false);
            show.Add(smoke);
        }
        AddTargetAnimator(go);
        SaccTarget hp = go.AddUdonSharpComponent<SaccTarget>();
        ACO_FortressPart part = go.AddUdonSharpComponent<ACO_FortressPart>();
        hp.Health = health;
        hp.ArmorStrength = 1f;
        hp.RespawnDelay = 0f;
        hp.ExplodeOther = new UdonSharp.UdonSharpBehaviour[] { part };
        part.TargetHealth = hp;
        part.ScoreValue = score;
        part.MarkerLabel = label;
        part.LockMarkers = new[] { marker };
        part.Hitboxes = new[] { hitbox };
        part.HideOnDeath = new GameObject[0];
        part.ShowOnDeath = show.ToArray();
        return part;
    }

    // ───────────── 셔터(직접 만든 메시 — UV는 SOLG.png의 한 점) ─────────────

    private static readonly Vector2 CkwFrameUv = new Vector2(0.92f, 0.88f);
    private static readonly Vector2 CkwPetalUv = new Vector2(0.35f, 0.85f);
    private const float CkwBoreFlat = 0.84f, CkwBoreChamfer = 0.56f;

    /// 팔각형(단면 — 모델 (y, z)): 평평한 면이 축에서 flat, 모깎은 꼭짓점 (flat, chamfer). 반시계.
    private static List<Vector2> CkwOct(float flat, float chamfer)
    {
        return new List<Vector2>
        {
            new Vector2(flat, -chamfer), new Vector2(flat, chamfer), new Vector2(chamfer, flat), new Vector2(-chamfer, flat),
            new Vector2(-flat, chamfer), new Vector2(-flat, -chamfer), new Vector2(-chamfer, -flat), new Vector2(chamfer, -flat),
        };
    }

    /// 볼록 다각형을 dot(p, n) >= g 쪽만 남긴다.
    private static List<Vector2> CkwClip(List<Vector2> poly, Vector2 n, float g)
    {
        var o = new List<Vector2>();
        for (int i = 0; i < poly.Count; i++)
        {
            Vector2 a = poly[i], b = poly[(i + 1) % poly.Count];
            float da = Vector2.Dot(a, n) - g, db = Vector2.Dot(b, n) - g;
            if (da >= 0f) { o.Add(a); }
            if ((da >= 0f) != (db >= 0f)) { o.Add(Vector2.Lerp(a, b, da / (da - db))); }
        }
        return o;
    }

    /// 면 하나(볼록, 점 순서대로)를 넣는다 — 법선이 want 쪽이 되게 감는 방향을 고른다(평면 셰이딩: 면마다 점을 따로).
    private static void CkwFace(List<Vector3> v, List<int> t, List<Vector2> uv, Vector2 uvPoint, Vector3[] pts, Vector3 want)
    {
        Vector3 n = Vector3.Cross(pts[1] - pts[0], pts[2] - pts[0]);
        bool flip = Vector3.Dot(n, want) < 0f;
        int b = v.Count;
        for (int i = 0; i < pts.Length; i++) { v.Add(pts[i]); uv.Add(uvPoint); }
        for (int i = 1; i + 1 < pts.Length; i++)
        {
            if (flip) { t.Add(b); t.Add(b + i + 1); t.Add(b + i); }
            else { t.Add(b); t.Add(b + i); t.Add(b + i + 1); }
        }
    }

    private static Mesh CkwSaveMesh(string name, List<Vector3> v, List<int> t, List<Vector2> uv)
    {
        var m = new Mesh { name = name };
        m.SetVertices(v);
        m.SetUVs(0, uv);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        string path = $"{CkwAssetDir}/{name}.asset";
        Mesh old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old != null) { EditorUtility.CopySerialized(m, old); return old; }
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    /// 모델 축 위치 x(모델 단위) · 단면 점 p(모델 y, z) → 유니티 루트 좌표(m).
    private static Vector3 CkwSec(float x, Vector2 p) { return CkwP(new Vector3(x, p.x, p.y)); }

    /// 셔터 하나(앞 front = true: 끝면 x 2.0 · 바깥 +x, 뒤: x -26.07 · 바깥 -x). 틀(고리 — 메시 충돌) + 경첩 날개 4장(볼록 메시 충돌). 날개 경첩 원점 · 로컬 x축으로 + 회전이 바깥으로 열린다.
    private static Transform[] CkwShutter(Transform hull, Material mat, bool front, List<Collider> cols)
    {
        float face = front ? CkwFront : CkwRear;
        float s = front ? 1f : -1f;
        string tag = front ? "Front" : "Rear";
        var root = new GameObject("Shutter" + tag);
        root.layer = LayerFortressHull;
        root.transform.SetParent(hull, false);
        Vector3 outward = CkwP(new Vector3(s, 0f, 0f)).normalized;

        // 틀: 바깥 팔각형 ↔ 안 팔각형, 끝면에서 바깥으로 0.10
        List<Vector2> outer = front ? CkwOct(0.95f, 0.66f) : CkwOct(1.07f, 0.73f);
        List<Vector2> inner = CkwOct(CkwBoreFlat, CkwBoreChamfer);
        float x0 = face, x1 = face + s * 0.10f;
        var v = new List<Vector3>(); var t = new List<int>(); var uv = new List<Vector2>();
        for (int i = 0; i < 8; i++)
        {
            int j = (i + 1) % 8;
            Vector2 mo = (outer[i] + outer[j]) * 0.5f, mi = (inner[i] + inner[j]) * 0.5f;
            Vector3 radialOut = (CkwSec(x0, mo) - CkwSec(x0, Vector2.zero)).normalized;
            CkwFace(v, t, uv, CkwFrameUv, new[] { CkwSec(x0, outer[i]), CkwSec(x0, outer[j]), CkwSec(x1, outer[j]), CkwSec(x1, outer[i]) }, radialOut);
            Vector3 radialIn = -(CkwSec(x0, mi) - CkwSec(x0, Vector2.zero)).normalized;
            CkwFace(v, t, uv, CkwFrameUv, new[] { CkwSec(x0, inner[i]), CkwSec(x0, inner[j]), CkwSec(x1, inner[j]), CkwSec(x1, inner[i]) }, radialIn);
            CkwFace(v, t, uv, CkwFrameUv, new[] { CkwSec(x1, outer[i]), CkwSec(x1, outer[j]), CkwSec(x1, inner[j]), CkwSec(x1, inner[i]) }, outward);
            CkwFace(v, t, uv, CkwFrameUv, new[] { CkwSec(x0, outer[i]), CkwSec(x0, outer[j]), CkwSec(x0, inner[j]), CkwSec(x0, inner[i]) }, -outward);
        }
        Mesh frameMesh = CkwSaveMesh("ACO_CKW_ShutterFrame_" + tag, v, t, uv);
        var frame = new GameObject("Frame");
        frame.layer = LayerFortressHull;
        frame.transform.SetParent(root.transform, false);
        frame.AddComponent<MeshFilter>().sharedMesh = frameMesh;
        frame.AddComponent<MeshRenderer>().sharedMaterial = mat;
        MeshCollider fc = frame.AddComponent<MeshCollider>();
        fc.sharedMesh = frameMesh;
        cols.Add(fc);

        // 날개 4장: 안 팔각형을 대각선으로 나눈 조각, 끝면 바깥 0.06 ~ 0.10. 경첩 = 그 쪽 평평한 면(0.84), 축 = 면을 따라.
        var petals = new Transform[4];
        Vector2[] qs = { new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(-1f, 0f), new Vector2(0f, -1f) };
        string[] names = { "Up", "Left", "Down", "Right" };   // 모델 +y = 유니티 위, 모델 +z = 유니티 -x(왼쪽)
        float pa = face + s * 0.06f, pb = face + s * 0.10f;
        for (int k = 0; k < 4; k++)
        {
            Vector2 q = qs[k];
            Vector2 side = new Vector2(-q.y, q.x);
            List<Vector2> poly = CkwClip(CkwClip(inner, (q - side).normalized, 0.006f), (q + side).normalized, 0.006f);
            Vector3 hinge = CkwSec(face + s * 0.08f, q * CkwBoreFlat);
            Vector3 radial = (CkwSec(face, q) - CkwSec(face, Vector2.zero)).normalized;
            Vector3 axis = (CkwSec(face, side) - CkwSec(face, Vector2.zero)).normalized;
            Quaternion rot = Quaternion.LookRotation(Vector3.Cross(axis, radial), radial);
            // + 회전이 바깥으로 열리는지(날개 가운데가 바깥쪽으로 가는지) 보고 아니면 축을 뒤집는다
            Vector3 c = Vector3.zero;
            foreach (Vector2 p in poly) { c += CkwSec((pa + pb) * 0.5f, p); }
            c /= poly.Count;
            Vector3 cl = Quaternion.Inverse(rot) * (c - hinge);
            if (Vector3.Dot(rot * (Quaternion.Euler(10f, 0f, 0f) * cl), outward) < Vector3.Dot(rot * cl, outward))
            {
                axis = -axis;
                rot = Quaternion.LookRotation(Vector3.Cross(axis, radial), radial);
            }
            Quaternion inv = Quaternion.Inverse(rot);
            v = new List<Vector3>(); t = new List<int>(); uv = new List<Vector2>();
            int n = poly.Count;
            var top = new Vector3[n]; var bot = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                top[i] = inv * (CkwSec(pb, poly[i]) - hinge);
                bot[i] = inv * (CkwSec(pa, poly[i]) - hinge);
            }
            Vector3 outL = inv * outward;
            CkwFace(v, t, uv, CkwPetalUv, top, outL);
            CkwFace(v, t, uv, CkwPetalUv, bot, -outL);
            Vector3 cen = Vector3.zero;
            for (int i = 0; i < n; i++) { cen += (top[i] + bot[i]) * 0.5f; }
            cen /= n;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Vector3 mid = (top[i] + top[j] + bot[i] + bot[j]) * 0.25f;
                CkwFace(v, t, uv, CkwPetalUv, new[] { bot[i], bot[j], top[j], top[i] }, mid - cen);
            }
            Mesh pm = CkwSaveMesh("ACO_CKW_Petal_" + tag + "_" + names[k], v, t, uv);
            var pivot = new GameObject("Petal_" + names[k]);
            pivot.layer = LayerFortressHull;
            pivot.transform.SetParent(root.transform, false);
            pivot.transform.localPosition = hinge;
            pivot.transform.localRotation = rot;
            var mesh = new GameObject("Mesh");
            mesh.layer = LayerFortressHull;
            mesh.transform.SetParent(pivot.transform, false);
            mesh.AddComponent<MeshFilter>().sharedMesh = pm;
            mesh.AddComponent<MeshRenderer>().sharedMaterial = mat;
            MeshCollider pc = mesh.AddComponent<MeshCollider>();
            pc.sharedMesh = pm;
            pc.convex = true;
            cols.Add(pc);
            petals[k] = pivot.transform;
        }
        return petals;
    }

    // ───────────── 팔 · 포탑 ─────────────

    private static readonly string[] CkwArmNodes = { "TGT FA1", "TGT FA2", "TGT FA3", "TGT FA4" };
    private static readonly string[] CkwTurretRow = { "LAPS", "GUN", "VLS", "LAPS", "GUN", "VLS" };
    private static readonly float[] CkwTurretRadius = { 34f, 54f, 74f, 94f, 114f, 134f };

    private static void CkwTurrets(Transform arm, Vector3 armPos, Vector3 dir, int armIndex, ACO_Ckw ckw, Material bodyMat, Material lensMat, Material lensHotMat,
        List<ACO_AAGunSite> guns, List<int> gunArm, List<ACO_SAMSite> launchers, List<int> launcherArm)
    {
        float rearZ = CkwArmRear * CkwScale;
        Quaternion mount = Quaternion.LookRotation(dir, Vector3.back);   // 위 = 뒤(팔 뒷면), 앞 = 팔 바깥쪽
        for (int k = 0; k < CkwTurretRow.Length; k++)
        {
            Vector3 pos = dir * CkwTurretRadius[k] + new Vector3(0f, 0f, rearZ) - armPos;
            // L-APS는 마주 보는 팔 0 · 2의 허브 쪽 첫 자리에만(6-432 — 사용자 2026-12-07 "L-APS 2기만", 예전 팔마다 2문 = 8문).
            // 나머지 L-APS 자리 6곳은 공격 레이저(6-433 — 사용자 "비운자리에 요격용이아닌 공격용 레이저").
            if (CkwTurretRow[k] == "LAPS" && !(k == 0 && armIndex % 2 == 0))
            {
                ACO_AAGunSite las = AddCkwLaser(arm, $"LASER_{k}", dir * CkwTurretRadius[k] + new Vector3(0f, 0f, rearZ) - armPos, bodyMat, lensMat, lensHotMat, mount, ckw);
                guns.Add(las);
                gunArm.Add(armIndex);
                continue;
            }
            string name = $"{CkwTurretRow[k]}_{k}";
            if (CkwTurretRow[k] == "VLS")
            {
                ACO_SAMSite sam = AddHydraVlsPanel(arm, name, pos, 0f, false, null, bodyMat, mount, CkwTurretScale, ckw);
                sam.DetectRange = 4000f;
                sam.LoseTargetRange = 4500f;
                sam.RadarConeAngle = 180f;
                sam.PostFireDelay = 18f;
                ACO_MissileLauncher ml = sam.MissileLauncher;
                if (ml != null) { ml.BurstCount = 2; ml.FireInterval = 18f; ml.ReloadTime = 18f; }
                launchers.Add(sam);
                launcherArm.Add(armIndex);
                continue;
            }
            ACO_AAGunSite aa = CkwTurretRow[k] == "LAPS"
                ? AddHydraLaserCiws(arm, name, pos, false, null, bodyMat, lensMat, lensHotMat, mount, CkwTurretScale, ckw)
                : AddHydraGun(arm, name, pos, false, null, bodyMat, mount, CkwTurretScale, ckw);
            aa.MinPitch = -5f;
            if (CkwTurretRow[k] == "LAPS") { aa.DefenseRadius = 220f; }   // 팔 끝(154m) · 전지판 · 탄두를 덮는다
            guns.Add(aa);
            gunArm.Add(armIndex);
        }
    }

    /// 공격 레이저(6-433): L-APS와 같은 레이저 포탑 모델 · 붉은 빔, 기총처럼 플레이어 기체를 노린다(마커 LASER).
    /// 빛이라 탄속 없이 빔이 기체 1.2° 안이면 바로 맞는다 — 0.25초마다 3(초당 12, 사용자 "레이저 에이스의 절반"), 2초 쏘고 4초 쉰다, 사거리 3km(6-434 — 락온 제한을 없앤 대신, 예전 2km), 초당 60° 회전.
    private static ACO_AAGunSite AddCkwLaser(Transform arm, string name, Vector3 pos, Material bodyMat, Material lensMat, Material lensHotMat, Quaternion mount, ACO_Ckw ckw)
    {
        ACO_AAGunSite aa = HydraGunBase(arm, name, pos, false, true, null, bodyMat, lensMat, lensHotMat, mount, CkwTurretScale, ckw);
        aa.MarkerLabel = "LASER";
        aa.InterceptProtectLayers = 0;
        aa.DetectRange = 3300f;
        aa.YawRate = 60f;
        aa.PitchRate = 60f;
        aa.MinPitch = -5f;
        aa.ScoreValue = 200;
        ACO_NPCGun gun = aa.Gun;
        if (gun != null)
        {
            gun.InheritShooterVelocity = false;
            gun.MaxRange = 3000f;
            gun.MuzzleVelocity = 1000000f;
            gun.FireStartAngle = 8f;
            gun.EffectiveAngle = 1.2f;
            gun.DwellTime = 0.2f;
            gun.BurstDuration = 2f;
            gun.BurstCooldown = 4f;
            gun.DamagePerTick = 3f;
            gun.MinDamageInterval = 0.25f;
            gun.MaxDamageInterval = 0.25f;
            gun.ShellHitRadius = 0f;
            gun.Spread = 0f;
            AudioSource hum = CreateRailgunSound(gun.transform, "LaserSound", "ACO_Railgun_Charge_Loop", 60f, 2500f, true);
            hum.pitch = 1.5f;
            hum.volume = 0.8f;
            gun.FireSound = hum;
            if (gun.Laser != null) { gun.Laser.Length = 3200f; }   // 빔이 표적보다 길게(L-APS 2,200m)
        }
        return aa;
    }

    public static GameObject BuildCkw()
    {
        EnsurePrefabFolder();
        string path = $"{PrefabDir}/{CkwPrefab}.prefab";
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(CkwFbx);
        if (fbx == null)
        {
            Debug.LogError($"[ACO] C.K.W: 모델을 찾지 못했습니다({CkwFbx} — HZI SOLG). 있는 프리팹을 그대로 둡니다.");
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }
        if (!AssetDatabase.IsValidFolder(CkwAssetDir)) { AssetDatabase.CreateFolder("Assets/HZI/SOLG", "ACO_CKW"); }
        Material mat = CkwNode(fbx, "MEIN1").GetComponent<MeshRenderer>().sharedMaterial;
        Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(HydraAlbedo);
        Material turretMat = HydraMaterial("ACO_Hydra_Body", albedo, Color.white, 0.35f, 0.42f, Color.black);
        Material lensMat = HydraMaterial("ACO_Hydra_Lens", null, new Color(1f, 0.35f, 0.2f), 0.1f, 0.9f, new Color(2.2f, 0.45f, 0.2f));
        Material lensHotMat = HydraMaterial("ACO_Hydra_LensHot", null, new Color(1f, 0.6f, 0.4f), 0f, 0.9f, new Color(8f, 2.2f, 0.9f));

        var root = new GameObject(CkwPrefab);
        root.layer = LayerHitbox;
        AddTargetAnimator(root);
        ACO_Ckw ckw = root.AddUdonSharpComponent<ACO_Ckw>();

        // 선체(몸통 · 포신 · 죔쇠 · 셔터) — 자체 SaccTarget이 피해를 흡수한다
        var hull = new GameObject("Hull");
        hull.transform.SetParent(root.transform, false);
        CkwArmor(hull);
        var bodyCols = new List<Collider>();
        GameObject body = CkwMesh(hull.transform, Vector3.zero, fbx, "MEIN1", "Body", mat, LayerFortressHull);
        MeshCollider bc = body.AddComponent<MeshCollider>();
        bc.sharedMesh = body.GetComponent<MeshFilter>().sharedMesh;
        bodyCols.Add(bc);
        CkwMesh(hull.transform, Vector3.zero, fbx, "TGT X1", "Clamps", mat, LayerFortressHull);
        ckw.FrontPetals = CkwShutter(hull.transform, mat, true, bodyCols);
        ckw.RearPetals = CkwShutter(hull.transform, mat, false, bodyCols);
        ckw.BodyColliders = bodyCols.ToArray();

        // 팔
        var armSpin = new GameObject("ArmSpin").transform;
        armSpin.SetParent(root.transform, false);
        var arms = new Transform[4];
        var armRoots = new ACO_FortressPart[4];
        var armHulls = new Collider[4];
        var guns = new List<ACO_AAGunSite>(); var gunArm = new List<int>();
        var launchers = new List<ACO_SAMSite>(); var launcherArm = new List<int>();
        Vector3[] dirs = { Vector3.up, Vector3.left, Vector3.down, Vector3.right };   // FA1 +y, FA2 모델 +z, FA3 -y, FA4 모델 -z
        for (int i = 0; i < 4; i++)
        {
            Vector3 d = dirs[i];
            Vector3 center = d * 85f + new Vector3(0f, 0f, (CkwArmRear + CkwArmFront) * 0.5f * CkwScale);
            var arm = new GameObject("Arm_" + i);
            arm.transform.SetParent(armSpin, false);
            arm.transform.localPosition = center;
            GameObject mesh = CkwMesh(arm.transform, center, fbx, CkwArmNodes[i], "Mesh", mat, LayerHitbox);
            BoxCollider armHull = CkwBoundsBox(arm.transform, "Hull", mesh, 0f, LayerFortressHull);
            CkwArmor(armHull.gameObject);
            armHulls[i] = armHull;
            // 뿌리(반지름 17 ~ 31m): 그 팔 포탑이 다 부서지면 드러난다
            var rootPart = new GameObject("Root");
            rootPart.layer = LayerHitbox;
            rootPart.transform.SetParent(arm.transform, false);
            rootPart.transform.localPosition = d * 24f + new Vector3(0f, 0f, (CkwArmRear + CkwArmFront) * 0.5f * CkwScale) - center;
            BoxCollider rb = rootPart.AddComponent<BoxCollider>();
            rb.size = new Vector3(Mathf.Abs(d.x) > 0.5f ? 14f : 19f, Mathf.Abs(d.y) > 0.5f ? 14f : 19f, 19f);
            armRoots[i] = CkwPart(rootPart, CkwArmHealth, 800, "ARM", rb, Vector3.zero, 10f, 18f);
            CkwTurrets(arm.transform, center, d, i, ckw, turretMat, lensMat, lensHotMat, guns, gunArm, launchers, launcherArm);
            arms[i] = arm.transform;
        }

        // 전지판(팔 뒤 — 대각선)
        var panelSpin = new GameObject("PanelSpin").transform;
        panelSpin.SetParent(root.transform, false);
        string[] panelNodes = { "TGT A1", "TGT A2", "TGT A3", "TGT B1", "TGT B2", "TGT B3", "TGT C1", "TGT C2", "TGT C3", "TGT D1", "TGT D2", "TGT D3" };
        var panels = new ACO_FortressPart[panelNodes.Length];
        var panelHulls = new Collider[panelNodes.Length];
        for (int i = 0; i < panelNodes.Length; i++)
        {
            Transform src = CkwNode(fbx, panelNodes[i]);
            Mesh pm = src.GetComponent<MeshFilter>().sharedMesh;
            Vector3 c = CkwP(src.TransformPoint(pm.bounds.center) - fbx.transform.position);   // 모델 루트가 원점 · 회전 없음
            var go = new GameObject("Panel_" + panelNodes[i].Substring(4));
            go.layer = LayerHitbox;
            go.transform.SetParent(panelSpin, false);
            go.transform.localPosition = c;
            GameObject mesh = CkwMesh(go.transform, c, fbx, panelNodes[i], "Mesh", mat, LayerHitbox);
            BoxCollider hit = CkwBoundsBox(go.transform, "Hitbox", mesh, 1.5f, LayerHitbox);
            BoxCollider ph = CkwBoundsBox(go.transform, "Hull", mesh, 0f, LayerFortressHull);
            CkwArmor(ph.gameObject);
            panelHulls[i] = ph;
            panels[i] = CkwPart(go, CkwPanelHealth, 200, "PNL", hit, Vector3.zero, 12f, 10f);
        }

        // 탄두(포신 앞쪽 — 레일에 맞는 고리 C 두 개, 코가 앞 x 1.6)
        Quaternion rz = Quaternion.Euler(0f, 0f, -90f);
        Matrix4x4 move = Matrix4x4.Translate(new Vector3(2.0f - 0.4f - 3.26f, 0f, 0f)) * Matrix4x4.Rotate(rz) * Matrix4x4.Translate(new Vector3(-14.52f, 0f, 0f));
        var roundGo = new GameObject("Round");
        roundGo.layer = LayerHitbox;
        roundGo.transform.SetParent(root.transform, false);
        roundGo.transform.localPosition = CkwRoundCenter;
        var roundModel = new GameObject("Model");
        roundModel.layer = LayerHitbox;
        roundModel.transform.SetParent(roundGo.transform, false);
        CkwMesh(roundModel.transform, CkwRoundCenter, fbx, "SOLG V2", "Warhead", mat, LayerHitbox, move, rz);
        CkwMesh(roundModel.transform, CkwRoundCenter, fbx, "C", "Rings", mat, LayerHitbox, move, rz);
        BoxCollider roundBox = roundGo.AddComponent<BoxCollider>();
        roundBox.size = CkwRoundSize;
        ACO_FortressPart round = CkwPart(roundGo, CkwRoundHealth, 1500, "WARHEAD", roundBox, Vector3.zero, 10f, 0f);
        round.SplashScale = 0f;   // 직격만
        round.HideOnDeath = new[] { roundModel };

        // 연출
        var effects = new GameObject("Effects");
        effects.transform.SetParent(root.transform, false);
        effects.SetActive(false);
        GameObject muzzle = CreateFortressSmoke(root.transform, "MuzzleFire", new Vector3(0f, 0f, CkwFront * CkwScale + 6f), 30f, 60f);
        muzzle.SetActive(false);

        SaccTarget core = root.AddUdonSharpComponent<SaccTarget>();
        ACO_Warship ship = root.AddUdonSharpComponent<ACO_Warship>();
        ACO_LockGate gate = root.AddUdonSharpComponent<ACO_LockGate>();
        gate.Active = true;
        gate.Mode = ACO_LockGate.MODE_BLOCK;
        gate.MaxRange = 3000f;

        core.Health = 100f;   // 직접 맞지 않는다 — 탄두가 부서지면 함선 부위 피해 100%
        core.ArmorStrength = 1f;
        core.RespawnDelay = 0f;
        core.ExplodeOther = new UdonSharp.UdonSharpBehaviour[] { ship, ckw };

        var partList = new List<UdonSharp.UdonSharpBehaviour>();
        partList.AddRange(panels);
        partList.AddRange(armRoots);
        partList.AddRange(guns);
        partList.AddRange(launchers);
        partList.Add(round);
        ship.TargetHealth = core;
        ship.Parts = partList.ToArray();
        var hullDamages = new float[partList.Count];
        hullDamages[partList.Count - 1] = 1f;
        ship.PartHullDamages = hullDamages;
        ship.PartHullDamage = 0f;
        ship.TargetName = "C.K.W";
        ship.MarkerLabel = "C.K.W";
        ship.ScoreValue = 5000;
        ship.HighValue = true;
        ship.CoreSplashImmune = true;
        ship.CruiseSpeed = 0f;
        ship.BobAngle = 0f;
        ship.ExternalPose = true;
        ship.PoseOwner = ckw;
        ship.ShowOnDeath = new GameObject[0];
        ship.HideOnDeath = new GameObject[0];
        ship.DisableCollidersOnDeath = new Collider[0];

        ckw.Warship = ship;
        ckw.TargetHealth = core;
        ckw.Gate = gate;
        ckw.ArmSpin = armSpin;
        ckw.PanelSpin = panelSpin;
        ckw.Arms = arms;
        ckw.ArmRoots = armRoots;
        ckw.ArmHulls = armHulls;
        ckw.Panels = panels;
        ckw.PanelHulls = panelHulls;
        ckw.Guns = guns.ToArray();
        ckw.GunArm = gunArm.ToArray();
        ckw.Launchers = launchers.ToArray();
        ckw.LauncherArm = launcherArm.ToArray();
        ckw.Round = round;
        ckw.RoundModel = roundModel;
        ckw.ShowOnRoundDown = new[] { muzzle };
        ckw.Blast = CreateFortressBlast(root.transform);

        // 손상 외관(6-429): 가스 누출 3곳 + 손상 알베도 · 디테일 재질(ACO_CkwWear.cs)
        CkwLeaks(root, hull.transform, body);
        CkwWear(root, mat);

        GameObject prefab = SaveAndCleanup(root, path);
        ACO_PrefabVersions.Stamp(CkwPrefab);
        return prefab;
    }
}

public partial class ACO_SceneBaker
{
    /// C.K.W 잇기(Bake, 6-408): 페이즈 ↔ 무전 · 8294SQ 페이즈 · 편대 목록, 8294SQ 기체 ↔ C.K.W 페이즈(호위로 나올 때 위장 없음).
    private static void BakeCkw()
    {
        ACO_PhaseCkw phase = Object.FindObjectOfType<ACO_PhaseCkw>(true);
        ACO_Phase8294 sq = Object.FindObjectOfType<ACO_Phase8294>(true);
        ACO_Chatter chatter = Object.FindObjectOfType<ACO_Chatter>(true);
        foreach (ACO_Ace8294 ace in Object.FindObjectsOfType<ACO_Ace8294>(true))
        {
            if (ace.Ckw == phase) { continue; }
            ace.Ckw = phase;
            MarkChanged(ace);
        }
        if (phase == null) { return; }
        ACO_Ace8294[] squad = sq != null && sq.Squad != null ? sq.Squad : new ACO_Ace8294[0];
        bool same = phase.Squad != null && phase.Squad.Length == squad.Length;
        for (int i = 0; same && i < squad.Length; i++) { if (phase.Squad[i] != squad[i]) { same = false; } }
        if (!same || phase.Phase8294 != sq || phase.Chatter != chatter)
        {
            phase.Squad = (ACO_Ace8294[])squad.Clone();
            phase.Phase8294 = sq;
            phase.Chatter = chatter;
            MarkChanged(phase);
        }
        ACO_MissionGenerator gen = Object.FindObjectOfType<ACO_MissionGenerator>(true);
        if (gen != null && gen.Ckw == null && AssetDatabase.LoadAssetAtPath<GameObject>(ACO_PrefabBuilder.CkwFbx) != null)
        {
            Debug.LogWarning("[ACO] C.K.W: 생성기 풀에 NPC_CKW가 없습니다 — Setup Check [고치기](유닛 풀). 없으면 C.K.W 페이즈가 나오지 않습니다.");
        }
    }
}
