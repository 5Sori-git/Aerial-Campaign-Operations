using System.Collections.Generic;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using SaccFlightAndVehicles;
using ACO;

/// 보스 HYDRA 폭격기 NPC_Hydra(6-359 ②). 모델은 Tools/aco_strat_bomber_model.py가 만든 Models/StratBomber(유니티 좌표 그대로 — z 앞, 길이 약 185m).
/// 구조(공중 요새와 같은 함선 규칙 — 본체 SaccTarget · Animator는 루트):
///  - 루트(층 17): 본체 SaccTarget(직접 맞지 않는다 — 루트엔 콜라이더가 없다. 엔진 둘이 다 부서지면 ACO_HydraBomber가 터뜨린다) + ACO_Warship(ExternalPose) + ACO_HydraBomber
///  - Model: 몸체 · 날개 끝 · 카나드 · 폭탄창 문 · 노즐 불꽃(좌 · 우)
///  - Hull(층 11): 동체 · 날개 · 카나드 · 꼬리 · 꺾인 날개 끝 상자 — 자체 SaccTarget이 피해를 흡수한다("엔진만"). 엔진 덕트 상자는 Hull에 넣지 않는다(엔진 히트박스가 덕트를 감싼다)
///  - Parts: 엔진 묶음 Engine_L · Engine_R(ACO_FortressPart — 늘 드러남, 락온 마커는 노즐 뒤)
/// 무장(레이저 CIWS · 기총 · 후방 VLS) · 디코이 · 물보라는 다음 단계(6-359 ③ · ④)에서 붙인다.
public static partial class ACO_PrefabBuilder
{
    public const string HydraPrefab = "NPC_Hydra";
    private const string HydraFbx = "Assets/ACO_Addon/Models/StratBomber/ACO_StratBomber.fbx";
    private const string HydraAlbedo = "Assets/ACO_Addon/Models/StratBomber/ACO_StratBomber_Albedo.png";
    /// 엔진 묶음(5기) 체력 — 공대공 직격 200 기준 24발(사용자 "보스급이니까 3배" — 예전 1,600).
    public const float HydraEngineHealth = 4800f;

    // 모델 치수(aco_strat_bomber_model.py와 같은 값)
    private const float HydraBoxW = 19.5f, HydraBoxTop = -0.5f, HydraBoxBot = -8.1f, HydraBoxFront = -12f, HydraBoxRear = -86f;
    private const float HydraNozzleY = -4.3f;

    private static Material HydraMaterial(string name, Texture2D albedo, Color color, float metallic, float smoothness, Color emission)
    {
        string path = $"{FortressMatDir}/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) { return m; }
        m = new Material(Shader.Find("Standard")) { name = name };
        m.SetColor("_Color", color);
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Glossiness", smoothness);
        if (albedo != null) { m.SetTexture("_MainTex", albedo); }
        if (emission.maxColorComponent > 0f)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    /// FBX 노드 하나를 새 오브젝트로(원점 = 노드 원점 — 날개 끝 · 카나드 · 폭탄창 문은 경첩).
    private static GameObject HydraPart(Transform parent, GameObject fbx, string node, string objName, Material mat)
    {
        Transform src = fbx.transform.Find("ACO_StratBomber_" + node);
        if (src == null) { throw new System.InvalidOperationException($"[ACO] {HydraFbx}에 ACO_StratBomber_{node}이 없습니다 — Tools/aco_strat_bomber_model.py를 다시 돌리세요."); }
        GameObject go = AddFortressMesh(parent, objName, src.GetComponent<MeshFilter>().sharedMesh, mat, src.localPosition);
        go.transform.localRotation = src.localRotation;
        return go;
    }

    private static BoxCollider HydraBox(GameObject on, Vector3 center, Vector3 size)
    {
        BoxCollider b = on.AddComponent<BoxCollider>();
        b.center = center;
        b.size = size;
        return b;
    }

    /// 선체 상자를 돌린 자식에(꺾인 날개 끝 — 경첩 기준 65° 아래).
    private static BoxCollider HydraTiltedBox(Transform hull, string name, Vector3 pivot, float rollZ, Vector3 center, Vector3 size)
    {
        var go = new GameObject(name);
        go.layer = LayerFortressHull;
        go.transform.SetParent(hull, false);
        go.transform.localPosition = pivot;
        go.transform.localRotation = Quaternion.Euler(0f, 0f, rollZ);
        return HydraBox(go, center, size);
    }

    /// 엔진 묶음 하나(5기): 덕트 상자 반쪽을 감싸는 히트박스(선체보다 조금 크게 — 먼저 맞는다) · 불꽃(Glow 반쪽) · 연기 · 노즐 뒤 락온 마커.
    // 애프터버너 화염(사용자 "미사일 노즐에 쓰는 화염 모델 … 애프터버너 쓰는 것처럼, 파괴되면 꺼지게"): 미사일 엔진 불꽃 메시(SAV SF-1 EngineFireL · Fire 재질)를 노즐마다
    private const string FlameMeshFbx = "Assets/SaccFlightAndVehicles/AssetFiles/SF-1/Models/SF-1.fbx";
    private const string FlameMaterialPath = "Assets/SaccFlightAndVehicles/AssetFiles/SF-1/Materials/Fire.mat";
    private static readonly Vector3 AfterburnerScale = new Vector3(3.3f, 1.5f, 3.3f);   // 메시 지름 약 0.8 → 노즐 안지름 약 2.6m, 길이 약 7.9 → 12m

    private static Mesh LoadFlameMesh()
    {
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(FlameMeshFbx)) { if (o is Mesh m && m.name == "EngineFireL") { return m; } }
        return null;
    }

    /// 엔진 묶음 하나의 노즐 5개에 화염(메시 +y가 불꽃 끝 — 뒤로 눕힌다, 뿌리는 노즐 안쪽). 묶음 오브젝트 아래 "Afterburner".
    private static GameObject AddHydraAfterburner(Transform engineRoot, float cx)
    {
        var group = new GameObject("Afterburner");
        group.transform.SetParent(engineRoot, false);
        Mesh mesh = LoadFlameMesh();
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(FlameMaterialPath);
        if (mesh == null || mat == null) { Debug.LogWarning("[ACO] HYDRA: 미사일 화염 메시/재질(SF-1 EngineFireL · Fire)을 못 찾았습니다 — 애프터버너 없이 만듭니다."); return group; }
        for (int i = 0; i < 5; i++)
        {
            float x = -HydraBoxW + 1.95f + (cx < 0f ? i : i + 5) * 3.9f;
            var f = new GameObject("Flame_" + i);
            f.transform.SetParent(group.transform, false);
            f.transform.localPosition = new Vector3(x - cx, 0f, -1.2f);
            f.transform.localRotation = Quaternion.FromToRotation(Vector3.up, Vector3.back);
            f.transform.localScale = AfterburnerScale;
            f.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = f.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }
        return group;
    }

    /// 비행운(사용자 "엔진 뒤에 비행운" · "미사일이랑 비슷하게"): 대함 미사일(LASM) 연기 리본(Trail)을 사본해 흰색 · 수명 10초 · 처음 가늘고 퍼지게.
    /// 엔진 묶음 노즐 뒤(애프터버너 화염 끝 너머)에서 — 폭격기 스크립트가 뿜기를 켜고 끈다(엔진이 살아 있고 날 때만).
    private const float HydraContrailLife = 10f, HydraContrailWidth = 30f, HydraContrailBack = -16f;

    private static ParticleSystem AddHydraContrail(Transform engineRoot)
    {
        GameObject lasm = AssetDatabase.LoadAssetAtPath<GameObject>(PathOf("ACO_Missile_LASM"));
        Transform src = lasm != null ? lasm.transform.Find("Trail") : null;
        if (src == null || src.GetComponent<ParticleSystem>() == null) { Debug.LogWarning("[ACO] HYDRA: ACO_Missile_LASM의 Trail(연기 리본)을 못 찾았습니다 — 비행운 없이 만듭니다."); return null; }
        GameObject go = Object.Instantiate(src.gameObject, engineRoot, false);
        go.name = "Contrail";
        go.layer = 0;
        go.transform.localPosition = new Vector3(0f, 0f, HydraContrailBack);
        go.transform.localRotation = Quaternion.LookRotation(Vector3.back);
        go.transform.localScale = Vector3.one;
        ParticleSystem ps = go.GetComponent<ParticleSystem>();
        ParticleSystem.MainModule main = ps.main;
        main.startLifetime = HydraContrailLife;
        main.startSize = HydraContrailWidth;
        main.startColor = Color.white;
        main.gravityModifier = 0f;
        main.playOnAwake = false;
        main.maxParticles = 600;
        ParticleSystem.EmissionModule em = ps.emission;
        em.enabled = false;   // 폭격기 스크립트가 켠다
        ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.25f), new Keyframe(1f, 1f)));
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.75f, 0.03f), new GradientAlphaKey(0.5f, 0.4f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);
        ParticleSystem.NoiseModule noise = ps.noise;
        noise.strengthMultiplier = noise.strengthMultiplier * 0.3f;   // 비행운은 곧게 남게
        return ps;
    }

    private const float HydraEngineSplash = 0.25f;

    private static ACO_FortressPart AddHydraEngine(Transform parts, string name, float side, GameObject glow, List<GameObject> crashHide)
    {
        float cx = side * HydraBoxW * 0.5f;
        var root = new GameObject(name);
        root.layer = LayerHitbox;
        root.transform.SetParent(parts, false);
        root.transform.localPosition = new Vector3(cx, HydraNozzleY, HydraBoxRear);
        BoxCollider box = root.AddComponent<BoxCollider>();
        float len = HydraBoxFront - HydraBoxRear;
        box.size = new Vector3(HydraBoxW + 0.6f, HydraBoxTop - HydraBoxBot + 0.8f, len + 5f);
        box.center = new Vector3(0f, (HydraBoxTop + HydraBoxBot) * 0.5f - HydraNozzleY, len * 0.5f - 2.5f);

        GameObject smoke = CreateFortressSmoke(root.transform, "Smoke", new Vector3(0f, 0f, -6f), 10f, 50f);
        smoke.SetActive(false);
        GameObject burner = AddHydraAfterburner(root.transform, cx);
        crashHide.Add(burner);
        AddHydraContrail(root.transform);   // 숨기지 않는다(끄면 남은 비행운까지 사라진다) — 폭격기 스크립트가 뿜기만 멈춘다
        GameObject marker = NewLockMarker(root.transform, PartMarkerName, LayerEnemyAir, 10f);
        marker.transform.localPosition = new Vector3(0f, 0f, -3f);
        GameObject effects = new GameObject("Effects");
        effects.transform.SetParent(root.transform, false);
        effects.SetActive(false);

        AddTargetAnimator(root);
        SaccTarget health = root.AddUdonSharpComponent<SaccTarget>();
        ACO_FortressPart part = root.AddUdonSharpComponent<ACO_FortressPart>();
        health.Health = HydraEngineHealth;
        health.ArmorStrength = 1f;
        health.RespawnDelay = 0f;
        health.ExplodeOther = new UdonSharp.UdonSharpBehaviour[] { part };
        part.TargetHealth = health;
        part.ScoreValue = 800;
        part.MarkerLabel = "ENG";
        // 범위 피해 25%(사용자): 좌 · 우 판정 상자가 붙어 있어 한쪽 엔진을 맞힌 미사일의 범위 피해가 옆 엔진에도 거의 그대로 들어갔다(한 발에 두 엔진).
        // 직격은 그대로, 디코이 · 포탑은 그대로(FLAK으로 디코이 깨기 유지) — 엔진만.
        part.SplashScale = HydraEngineSplash;
        part.LockMarkers = new[] { marker };
        part.Hitboxes = new Collider[] { box };
        part.HideOnDeath = new[] { glow, burner };   // 부서지면 노즐 불빛 · 화염이 꺼진다
        part.ShowOnDeath = new[] { smoke };
        return part;
    }

    // ───────────── 포대 모델(Tools/aco_hydra_turrets_model.py — 사용자 "폭격기에 달 ciws랑 런처 모델링 새로", 지금 크기) ─────────────
    private const string HydraTurretFbx = "Assets/ACO_Addon/Models/StratBomber/ACO_HydraTurrets.fbx";
    // 회전 축 자리(생성 스크립트와 같은 값)
    private static readonly Vector3 LcwYawPos = new Vector3(0f, 0.5f, 0f);
    private static readonly Vector3 LcwPitchPos = new Vector3(0f, 1.6f, 0.25f);   // 회전부 기준
    private static readonly Vector3 LcwMuzzle = new Vector3(0f, 0f, 1.05f);
    private static readonly Vector3 GunYawPos = new Vector3(0f, 0.35f, 0f);
    private static readonly Vector3 GunPitchPos = new Vector3(0f, 0.75f, 0.55f);
    private static readonly Vector3 GunMuzzle = new Vector3(0f, 0f, 3.5f);
    private const float VlsTop = 0.25f, VlsCellX = 0.98f, VlsCellZ = 1.45f, VlsHatchW = 1.72f;

    private static Mesh HydraTurretMesh(string node)
    {
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(HydraTurretFbx);
        Transform t = fbx != null ? fbx.transform.Find("ACO_HydraTurrets_" + node) : null;
        if (t == null) { throw new System.InvalidOperationException($"[ACO] {HydraTurretFbx}에 ACO_HydraTurrets_{node}이 없습니다 — Tools/aco_hydra_turrets_model.py를 돌리세요."); }
        return t.GetComponent<MeshFilter>().sharedMesh;
    }

    private static GameObject HydraTurretPiece(Transform parent, string node, Material mat)
    {
        var go = new GameObject("Hydra_" + node);
        go.layer = LayerHitbox;
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = HydraTurretMesh(node);
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }

    /// 포대 프리팹의 원래 겉모양을 끈다(중첩 프리팹 — 지우지 않고 렌더러만). 파티클(예광탄 · 파괴 연출)은 그대로.
    private static void HideTurretLook(GameObject part)
    {
        foreach (MeshRenderer r in part.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (r.gameObject.name.StartsWith("Hydra_")) { continue; }
            r.enabled = false;
            Record(r);
        }
    }

    private static void Record(Object o) { PrefabUtility.RecordPrefabInstancePropertyModifications(o); }

    /// 무장 공통: 공중 표적(락온 마커 29층) · 움직이는 받침에 맞춘 조준 · 요격 기본값을 Bake가 덮지 않게. 배 쪽은 z축으로 뒤집는다(앞은 그대로 앞).
    /// 겉모양은 새 모델(받침 · 회전부 · 상하부 — 회전 축 자리를 모델에 맞춘다), 판정 상자도 모델 크기로. 레이저면 예광탄 대신 붉은 빔 · 쏘는 동안 밝은 렌즈.
    /// C.K.W(ACO_CkwBuilder)도 쓴다: mount = 장착 자세(null이면 belly로), scale = 크기, ckw = 탄이 물려받을 속도.
    private static ACO_AAGunSite HydraGunBase(Transform parts, string name, Vector3 pos, bool belly, bool laser, ACO_HydraBomber bomber, Material bodyMat, Material lensMat, Material lensHotMat, Quaternion? mount = null, float scale = 1f, ACO_Ckw ckw = null)
    {
        GameObject part = NewTurret(TurretCiws, name, parts, pos, mount ?? (belly ? Quaternion.Euler(0f, 0f, 180f) : Quaternion.identity), scale);
        SetAirTarget(part);
        ACO_AAGunSite aa = part.GetComponent<ACO_AAGunSite>();
        aa.MountRelativeAim = true;
        aa.YawArc = 360f;
        aa.MinPitch = -5f;
        aa.MaxPitch = 85f;
        aa.MinTargetAltitude = -100000f;
        aa.SleepMargin = 0f;
        aa.InterceptDefaultsApplied = true;
        ACO_NPCGun gun = aa.Gun;
        if (gun != null) { gun.ShooterPlatform = bomber; gun.ShooterCkw = ckw; }

        HideTurretLook(part);
        string k = laser ? "LCW" : "GUN";
        aa.TurretYaw.localPosition = laser ? LcwYawPos : GunYawPos;
        aa.TurretPitch.localPosition = laser ? LcwPitchPos : GunPitchPos;
        aa.TurretPitch.localRotation = Quaternion.identity;
        Record(aa.TurretYaw);
        Record(aa.TurretPitch);
        if (gun != null) { gun.transform.localPosition = laser ? LcwMuzzle : GunMuzzle; Record(gun.transform); }
        var looks = new List<GameObject>
        {
            HydraTurretPiece(part.transform, k + "_Base", bodyMat),
            HydraTurretPiece(aa.TurretYaw, k + "_Yaw", bodyMat),
            HydraTurretPiece(aa.TurretPitch, k + "_Pitch", bodyMat),
        };
        if (laser && gun != null)
        {
            // 예광탄 대신 붉은 빔(중첩 프리팹 — 지우지 않고 끈다)
            if (gun.VisualParticle != null) { gun.VisualParticle.gameObject.SetActive(false); gun.VisualParticle = null; }
            ACO_NPCLaser beam = AttachLaserModule(gun, new Color(1f, 0.85f, 0.7f), new Color(1f, 0.3f, 0.15f), 1.2f, 2200f, 0, false);
            looks.Add(HydraTurretPiece(aa.TurretPitch, "LCW_Lens", lensMat));
            // 쏘는 동안 더 밝은 렌즈(조금 크게 · 앞으로) — ACO_NPCLaser.FiringGlow
            GameObject hot = HydraTurretPiece(aa.TurretPitch, "LCW_Lens", lensHotMat);
            hot.name = "Hydra_LCW_LensHot";
            hot.transform.localPosition = new Vector3(0f, 0f, 0.012f);
            hot.transform.localScale = new Vector3(1.06f, 1.06f, 1f);
            hot.SetActive(false);
            beam.FiringGlow = hot;
        }
        aa.HideOnDeath = looks.ToArray();
        BoxCollider box = part.GetComponent<BoxCollider>();
        box.size = laser ? new Vector3(5.4f, 3.2f, 5.6f) : new Vector3(4f, 2.2f, 4f);
        box.center = laser ? new Vector3(0f, 1.3f, 0f) : new Vector3(0f, 0.8f, 0.3f);
        Record(box);
        Transform marker = part.transform.Find("AAMTarget");
        if (marker != null) { marker.localPosition = new Vector3(0f, laser ? 1.6f : 1f, 0f); Record(marker); }
        return aa;
    }

    /// 방어 기총(1.5km): 플레이어를 노린다 — 리드 계산은 폭격기 속도를 물려받은 탄 기준(예광탄 파티클도 Inherit Velocity 1).
    private static ACO_AAGunSite AddHydraGun(Transform parts, string name, Vector3 pos, bool belly, ACO_HydraBomber bomber, Material bodyMat, Quaternion? mount = null, float scale = 1f, ACO_Ckw ckw = null)
    {
        ACO_AAGunSite aa = HydraGunBase(parts, name, pos, belly, false, bomber, bodyMat, null, null, mount, scale, ckw);
        aa.MarkerLabel = "GUN";
        aa.InterceptProtectLayers = 0;
        aa.DetectRange = 1700f;
        if (aa.Gun != null) { aa.Gun.MaxRange = 1500f; }
        aa.ScoreValue = 200;
        return aa;
    }

    /// 레이저 CIWS(6-359): LUNA UAV 요격과 같은 방식 — 2km 안에서 폭격기 부위(29층 마커)를 노린 미사일 하나를 약 1.5초(반응 0.4 + 격추 1.1) 빔으로 붙잡아 떨어뜨린다.
    /// 비행기는 노리지 않는다(TargetLayers 0, 피해 0 — 빔은 연출). 쏜 뒤 6초 쉰다(6-432 — 예전 1.5초). 따로 부술 수 있다(체력은 포대 그대로).
    private static ACO_AAGunSite AddHydraLaserCiws(Transform parts, string name, Vector3 pos, bool belly, ACO_HydraBomber bomber, Material bodyMat, Material lensMat, Material lensHotMat, Quaternion? mount = null, float scale = 1f, ACO_Ckw ckw = null)
    {
        ACO_AAGunSite aa = HydraGunBase(parts, name, pos, belly, true, bomber, bodyMat, lensMat, lensHotMat, mount, scale, ckw);
        aa.MarkerLabel = "L-APS";   // 레이저 능동 방어 체계(사용자 이름 — 함선 기관포 CIWS와 구별)
        aa.TargetLayers = 0;
        aa.RequireLineOfSight = false;
        aa.YawRate = 160f;
        aa.PitchRate = 160f;
        aa.SilentIntercept = true;
        aa.InterceptProtectLayers = 1 << LayerEnemyAir;
        aa.InterceptRange = 2000f;
        aa.DefenseRadius = 160f;   // 몸체(길이 185m — 가운데에서 끝까지 약 95m) · 엔진은 덮고 디코이(300m 뒤)는 못 덮는다
        aa.InterceptReactionTime = 0.4f;
        aa.InterceptKillTime = 1.1f;
        aa.InterceptCooldown = 6f;   // 6-432: 1.5 → 6(사용자 2026-12-07 "L-aps도 ciws처럼 쿨타임 설정을 좀 길게" → "쿨타임을 6초로")
        aa.OtherDefenseFactor = 1f;
        aa.InterceptTuneVersion = ACO_SceneBaker.CiwsTuneVersion;
        // 위 · 아래 두 문이 겹치지 않게(사용자 "두 문이 안 겹치게" · "가까이 붙으면 사각으로 봐주자"): 아래 한계를 폭격기 중심 높이(루트 y = 0)에서
        // 요격 사거리 끝(2km)으로 잇는 각도로 — 두 경계가 2km에서 중심 높이로 만나고, 그보다 가까우면 두 경계 사이(최대 장착면 사이 약 17m)가 사각.
        float pivotY = parts.InverseTransformPoint(aa.TurretPitch != null ? aa.TurretPitch.position : aa.transform.position).y;
        aa.MinPitch = -Mathf.Atan(Mathf.Abs(pivotY) / Mathf.Max(aa.InterceptRange, 1f)) * Mathf.Rad2Deg;
        ACO_NPCGun gun = aa.Gun;
        if (gun != null)
        {
            gun.DamagePerTick = 0f;
            AudioSource hum = CreateRailgunSound(gun.transform, "LaserSound", "ACO_Railgun_Charge_Loop", 60f, 2500f, true);
            hum.pitch = 1.8f;
            hum.volume = 0.6f;
            gun.FireSound = hum;
        }
        return aa;
    }

    /// VLS(6-359): 동체 · 날개에 묻히는 판(새 모델) — 포대 프리팹의 덮개 · 발사 칸 자리를 판의 2 × 2 칸에 맞춘다(덮개는 바깥 경첩, 왼쪽 칸은 y 180°).
    ///  fixedLauncher = 날개 런처(사용자 "파괴 안 되는 걸로"): 판정 상자 · 락온 마커를 끄고(표적 마커 · 레이더에 안 나온다) 함선 부위 목록에도 넣지 않는다 — 폭격기가 스폰 · 추락 때 직접 켜고 끈다.
    private static ACO_SAMSite AddHydraVlsPanel(Transform parts, string name, Vector3 pos, float yaw, bool fixedLauncher, ACO_HydraBomber bomber, Material bodyMat, Quaternion? mount = null, float scale = 1f, ACO_Ckw ckw = null)
    {
        GameObject part = NewTurret(TurretVls, name, parts, pos, mount ?? Quaternion.Euler(0f, yaw, 0f), scale);
        ACO_SAMSite sam = part.GetComponent<ACO_SAMSite>();
        HideTurretLook(part);
        var looks = new List<GameObject> { HydraTurretPiece(part.transform, "VLS_Panel", bodyMat) };
        ACO_MissileLauncher ml = sam.MissileLauncher;
        // 칸 순서는 프리팹과 같다: 0 (-x, +z), 1 (+x, +z), 2 (-x, -z), 3 (+x, -z)
        float[] sx = { -1f, 1f, -1f, 1f };
        float[] sz = { 1f, 1f, -1f, -1f };
        for (int i = 0; i < 4; i++)
        {
            if (ml != null && ml.Hatches != null && i < ml.Hatches.Length && ml.Hatches[i] != null)
            {
                Transform h = ml.Hatches[i];
                h.localPosition = new Vector3(sx[i] * (VlsCellX + VlsHatchW * 0.5f), VlsTop, sz[i] * VlsCellZ);
                h.localRotation = Quaternion.Euler(0f, sx[i] < 0f ? 180f : 0f, 0f);
                h.localScale = Vector3.one;
                Record(h);
                looks.Add(HydraTurretPiece(h, "VLS_Hatch", bodyMat));
            }
            if (ml != null && ml.LaunchPoints != null && i < ml.LaunchPoints.Length && ml.LaunchPoints[i] != null)
            {
                Transform c = ml.LaunchPoints[i];
                c.localPosition = new Vector3(sx[i] * VlsCellX, VlsTop + 0.4f, sz[i] * VlsCellZ);
                c.localRotation = Quaternion.Euler(270f, 0f, 0f);
                Record(c);
            }
        }
        BoxCollider box = part.GetComponent<BoxCollider>();
        box.size = new Vector3(4.4f, 1.3f, 6.4f);
        box.center = new Vector3(0f, -0.3f, 0f);
        Transform marker = part.transform.Find("AAMTarget");
        if (marker != null) { marker.localPosition = new Vector3(0f, 0.6f, 0f); Record(marker); }
        sam.MinTargetAltitude = -100000f;
        sam.SleepMargin = 0f;
        sam.RequireLineOfSight = false;   // 수직 발사 — 자기 동체 · 날개에 시선이 걸리지 않게
        if (ml != null) { ml.InheritPlatform = bomber; ml.InheritCkw = ckw; ml.LockTime = 2f; ml.BurstGap = 0.4f; }
        if (fixedLauncher)
        {
            box.enabled = false;
            sam.DisableCollidersOnDeath = new Collider[0];
            sam.HideOnDeath = new GameObject[0];
            if (marker != null) { marker.gameObject.SetActive(false); Record(marker.gameObject); }
            SaccTarget hp = part.GetComponent<SaccTarget>();
            if (hp != null) { hp.Health = 1000000f; Record(hp); }
        }
        else
        {
            SetAirTarget(part);
            sam.HideOnDeath = looks.ToArray();
        }
        Record(box);
        return sam;
    }

    /// 후방 VLS: 뒤쪽 4km(꼬리 쪽 원뿔 70°) 안의 표적에 2발씩, 12초마다. 발사 순간 폭격기 속도를 미사일에 물려준다. 부술 수 있다.
    private static ACO_SAMSite AddHydraVls(Transform parts, string name, Vector3 pos, ACO_HydraBomber bomber, Material bodyMat)
    {
        ACO_SAMSite sam = AddHydraVlsPanel(parts, name, pos, 180f, false, bomber, bodyMat);
        sam.DetectRange = 4000f;
        sam.LoseTargetRange = 4500f;
        sam.RadarConeAngle = 70f;
        sam.PostFireDelay = 12f;
        ACO_MissileLauncher ml = sam.MissileLauncher;
        if (ml != null) { ml.BurstCount = 2; ml.FireInterval = 12f; ml.ReloadTime = 12f; }
        return sam;
    }

    /// 날개 런처 2개(사용자 "런처 2개를 더 추가해줘 파괴 안 되는 걸로", "모든 방향"): 모든 방향 4km 안의 표적에 2발씩, 15초마다. 부술 수 없다.
    private static ACO_SAMSite AddHydraWingVls(Transform parts, string name, Vector3 pos, ACO_HydraBomber bomber, Material bodyMat)
    {
        ACO_SAMSite sam = AddHydraVlsPanel(parts, name, pos, 0f, true, bomber, bodyMat);
        sam.DetectRange = 4000f;
        sam.LoseTargetRange = 4500f;
        sam.RadarConeAngle = 180f;
        sam.PostFireDelay = 15f;
        ACO_MissileLauncher ml = sam.MissileLauncher;
        if (ml != null) { ml.BurstCount = 2; ml.FireInterval = 15f; ml.ReloadTime = 15f; }
        return sam;
    }

    /// 저공 물보라(6-359 "물보라 효과도"): 기체용 물보라 프리팹(ACO_WaterSpray)의 인스턴스를 폭격기 크기로 — 해면 60m 순항에서 몸통 아래 · 꺾인 날개 끝(약 35m) 아래에 크게.
    private static void AddHydraSpray(Transform root, string name, Vector3 pos, float scale)
    {
        GameObject go = ACO_WaterFxBuilder.AddAircraftSpray(root);
        go.name = name;
        go.transform.localPosition = pos;
        ACO_WaterFx fx = go.GetComponent<ACO_WaterFx>();
        fx.MaxHeight = 110f;
        fx.MinSpeed = 150f;
        fx.FullSpeed = 680f;
        fx.MaxRate = 500f * scale;
        PrefabUtility.RecordPrefabInstancePropertyModifications(fx);
        ParticleSystem ps = go.GetComponentInChildren<ParticleSystem>(true);
        if (ps == null) { return; }
        ParticleSystem.MainModule main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(12f * scale, 34f * scale);
        main.startSize = new ParticleSystem.MinMaxCurve(9f * scale, 22f * scale);
        main.maxParticles = 1200;
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.radius = 14f * scale;
        PrefabUtility.RecordPrefabInstancePropertyModifications(ps);
    }

    /// 토잉 디코이(6-359 ④): 부위(체력 200 — 공대공 1발 · 마커 HYDRA — 폭격기와 같은 글자, 쌍둥이처럼 잘못 잠글 수 있다) + 적 재머(반경 4km, 락온 ×0.5 = 2배 느림 · JAMMED).
    /// 자리는 ACO_HydraBomber가 경로 300m 뒤로 옮긴다. 줄은 월드 좌표 LineRenderer.
    private static ACO_FortressPart AddHydraDecoy(Transform parts, Transform root, ACO_HydraBomber bomber, Material bodyMat)
    {
        var go = new GameObject("Decoy");
        go.layer = LayerHitbox;
        go.transform.SetParent(parts, false);
        go.transform.localPosition = new Vector3(0f, -25f, -390f);
        BoxCollider box = go.AddComponent<BoxCollider>();
        box.size = new Vector3(3.2f, 3.2f, 11f);
        box.center = new Vector3(0f, 0f, 0.4f);

        var model = new GameObject("Model");
        model.layer = LayerHitbox;
        model.transform.SetParent(go.transform, false);
        // 전용 모델(Tools/aco_hydra_turrets_model.py DECOY_*): 원통 몸체 · 레이돔 · 십자 꼬리날개 · 붉은 · 흰 띠, 옆 표시등(재밍 중 깜빡 — ACO_HydraBomber)
        HydraTurretPiece(model.transform, "DECOY_Body", bodyMat);
        GameObject light = HydraTurretPiece(model.transform, "DECOY_Light", HydraMaterial("ACO_Hydra_DecoyLight", null, new Color(1f, 0.2f, 0.15f), 0f, 0.6f, new Color(6f, 0.6f, 0.4f)));
        bomber.DecoyLight = light;
        GameObject smoke = CreateFortressSmoke(go.transform, "Smoke", Vector3.zero, 4f, 30f);
        smoke.SetActive(false);
        GameObject marker = NewLockMarker(go.transform, PartMarkerName, LayerEnemyAir, 6f);
        marker.SetActive(false);
        var effects = new GameObject("Effects");
        effects.transform.SetParent(go.transform, false);
        effects.SetActive(false);

        AddTargetAnimator(go);
        SaccTarget health = go.AddUdonSharpComponent<SaccTarget>();
        ACO_FortressPart part = go.AddUdonSharpComponent<ACO_FortressPart>();
        health.Health = 200f;
        health.ArmorStrength = 1f;
        health.RespawnDelay = 0f;
        health.ExplodeOther = new UdonSharp.UdonSharpBehaviour[] { part };
        part.TargetHealth = health;
        part.ScoreValue = 100;
        part.MarkerLabel = "HYDRA";
        part.LockMarkers = new[] { marker };
        part.Hitboxes = new Collider[] { box };
        part.HideOnDeath = new[] { model };
        part.ShowOnDeath = new[] { smoke };
        ACO_EnemyJammer jam = go.AddUdonSharpComponent<ACO_EnemyJammer>();
        jam.Radius = 4000f;
        jam.LockSpeedFactor = 0.5f;
        jam.Health = health;

        var ropeGo = new GameObject("DecoyRope");
        ropeGo.transform.SetParent(root, false);
        LineRenderer rope = ropeGo.AddComponent<LineRenderer>();
        rope.useWorldSpace = true;
        rope.positionCount = 2;
        rope.widthMultiplier = 0.35f;
        rope.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rope.receiveShadows = false;
        rope.sharedMaterial = HydraMaterial("ACO_Hydra_Rope", null, new Color(0.12f, 0.12f, 0.13f), 0.2f, 0.3f, Color.black);
        rope.enabled = false;
        var tow = new GameObject("DecoyTow").transform;
        tow.SetParent(root, false);
        tow.localPosition = new Vector3(0f, 0f, -92f);

        bomber.Decoy = part;
        bomber.DecoyRope = rope;
        bomber.DecoyTowPoint = tow;
        return part;
    }

    public static GameObject BuildHydra()
    {
        EnsurePrefabFolder();
        string path = $"{PrefabDir}/{HydraPrefab}.prefab";
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(HydraFbx);
        if (fbx == null)
        {
            Debug.LogError($"[ACO] HYDRA: 모델을 찾지 못했습니다({HydraFbx}). 있는 프리팹을 그대로 둡니다.");
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }
        Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(HydraAlbedo);
        Material bodyMat = HydraMaterial("ACO_Hydra_Body", albedo, Color.white, 0.35f, 0.42f, Color.black);
        Material glowMat = HydraMaterial("ACO_Hydra_Glow", null, new Color(1f, 0.55f, 0.25f), 0f, 0f, new Color(3.2f, 1.5f, 0.6f));
        Material lensMat = HydraMaterial("ACO_Hydra_Lens", null, new Color(1f, 0.35f, 0.2f), 0.1f, 0.9f, new Color(2.2f, 0.45f, 0.2f));
        Material lensHotMat = HydraMaterial("ACO_Hydra_LensHot", null, new Color(1f, 0.6f, 0.4f), 0f, 0.9f, new Color(8f, 2.2f, 0.9f));

        var root = new GameObject(HydraPrefab);
        root.layer = LayerHitbox;

        // 모델
        var model = new GameObject("Model");
        model.layer = LayerHitbox;
        model.transform.SetParent(root.transform, false);
        HydraPart(model.transform, fbx, "Body", "Body", bodyMat);
        GameObject glowL = HydraPart(model.transform, fbx, "GlowL", "GlowL", glowMat);
        GameObject glowR = HydraPart(model.transform, fbx, "GlowR", "GlowR", glowMat);
        HydraPart(model.transform, fbx, "TipL", "TipL", bodyMat);
        HydraPart(model.transform, fbx, "TipR", "TipR", bodyMat);
        HydraPart(model.transform, fbx, "CanardL", "CanardL", bodyMat);
        HydraPart(model.transform, fbx, "CanardR", "CanardR", bodyMat);
        GameObject bayL = HydraPart(model.transform, fbx, "BayL", "BayL", bodyMat);
        GameObject bayR = HydraPart(model.transform, fbx, "BayR", "BayR", bodyMat);

        // 선체: 피해 흡수(엔진만 맞는다). 날개는 앞전이 사선이라 4토막 계단
        var hull = new GameObject("Hull");
        hull.layer = LayerFortressHull;
        hull.transform.SetParent(root.transform, false);
        var hullCols = new List<Collider>();
        hullCols.Add(HydraBox(hull, new Vector3(0f, 0.3f, 2.5f), new Vector3(9.6f, 9.4f, 185f)));
        for (int s = -1; s <= 1; s += 2)
        {
            for (int k = 0; k < 4; k++)
            {
                float x0 = 4.8f + k * 10.05f, x1 = x0 + 10.05f;
                float le = 18f - 1.2946f * ((x0 + x1) * 0.5f - 4.8f);   // 앞전 z(뿌리 18 → x 72에서 -69)
                hullCols.Add(HydraBox(hull, new Vector3(s * (x0 + x1) * 0.5f, -0.6f, (le - 84f) * 0.5f), new Vector3(10.05f, 1.6f, le + 84f)));
            }
            // 카나드(뿌리 x 4, 길이 14, 시위 약 16)
            hullCols.Add(HydraBox(hull, new Vector3(s * 11f, 0.9f, 45.75f), new Vector3(14f, 0.8f, 16.5f)));
            // 꼬리(x ±12, 날개 위 ~18m)
            hullCols.Add(HydraBox(hull, new Vector3(s * 12f, 8.7f, -76f), new Vector3(1.2f, 18.6f, 25f)));
            // 꺾인 날개 끝(경첩 x ±45, 65° 아래로 — 길이 약 27m)
            hullCols.Add(HydraTiltedBox(hull.transform, s < 0 ? "Tip_L" : "Tip_R", new Vector3(s * 45f, -0.6f, -59.02f), s * -65f, new Vector3(s * 13.5f, 0f, 0f), new Vector3(27f, 1.4f, 46f)));
        }
        AddTargetAnimator(hull);
        SaccTarget armor = hull.AddUdonSharpComponent<SaccTarget>();
        armor.Health = 1000000f;
        armor.RespawnDelay = 0f;
        armor.DisableBulletHitEvent = true;

        // 엔진 묶음
        var parts = new GameObject("Parts").transform;
        parts.SetParent(root.transform, false);
        var crashHide = new List<GameObject>();   // 추락하면 끌 것(노즐 불빛 · 애프터버너)
        var engines = new[]
        {
            AddHydraEngine(parts, "Engine_L", -1f, glowL, crashHide),
            AddHydraEngine(parts, "Engine_R", 1f, glowR, crashHide),
        };
        AddTargetAnimator(root);
        ACO_HydraBomber bomber = root.AddUdonSharpComponent<ACO_HydraBomber>();
        // 무장(표면 높이는 몸체 메시에서 잰 값): 레이저 CIWS 등 앞 · 배 뒤, 기총 등 뒤 · 배 앞, 후방 VLS 꼬리 위
        var weapons = new List<UdonSharp.UdonSharpBehaviour>
        {
            AddHydraLaserCiws(parts, "LaserCiws_Top", new Vector3(0f, 5.05f, 40f), false, bomber, bodyMat, lensMat, lensHotMat),
            AddHydraLaserCiws(parts, "LaserCiws_Belly", new Vector3(0f, -8.1f, -64f), true, bomber, bodyMat, lensMat, lensHotMat),
            AddHydraGun(parts, "Gun_Top", new Vector3(0f, 4.45f, -40f), false, bomber, bodyMat),
            AddHydraGun(parts, "Gun_Belly", new Vector3(0f, -3.8f, 55f), true, bomber, bodyMat),
            AddHydraVls(parts, "Vls_Rear", new Vector3(0f, 3.75f, -72f), bomber, bodyMat),
            AddHydraDecoy(parts, root.transform, bomber, bodyMat),
        };
        // 재무장(6-359): 다른 기체가 떨어지면 되살릴 포탑 — 레이저 CIWS · 기총 · 후방 VLS(디코이 · 날개 런처 · 엔진 빼고)
        var rearmGuns = new List<ACO_AAGunSite>();
        var rearmLaunchers = new List<ACO_SAMSite>();
        foreach (UdonSharp.UdonSharpBehaviour w in weapons)
        {
            if (w is ACO_AAGunSite g) { rearmGuns.Add(g); }
            else if (w is ACO_SAMSite l) { rearmLaunchers.Add(l); }
        }
        bomber.RearmGuns = rearmGuns.ToArray();
        bomber.RearmLaunchers = rearmLaunchers.ToArray();

        // SAV 격침 애니메이션이 "Effects"를 켠다. 그 밖의 연출은 DeathEffects(추락 중 동체 불)
        var effects = new GameObject("Effects");
        effects.transform.SetParent(root.transform, false);
        effects.SetActive(false);
        var deathFx = new GameObject("DeathEffects");
        deathFx.transform.SetParent(root.transform, false);
        CreateFortressSmoke(deathFx.transform, "Fire_Body", new Vector3(0f, 2f, -20f), 14f, 80f);
        CreateFortressSmoke(deathFx.transform, "Fire_L", new Vector3(-30f, 0f, -55f), 12f, 60f);
        CreateFortressSmoke(deathFx.transform, "Fire_R", new Vector3(30f, 0f, -55f), 12f, 60f);
        deathFx.SetActive(false);

        SaccTarget core = root.AddUdonSharpComponent<SaccTarget>();
        ACO_Warship ship = root.AddUdonSharpComponent<ACO_Warship>();
        // 락온은 3km 안에서만(6-359 ⑤ — 엔진 · 무장 · 디코이 모두 마커에서 부모 쪽으로 이 문을 찾는다). 늘 켜 둔다
        ACO_LockGate gate = root.AddUdonSharpComponent<ACO_LockGate>();
        gate.Active = true;
        gate.Mode = ACO_LockGate.MODE_RANGE;
        gate.MaxRange = 3000f;

        core.Health = 100f;   // 직접 맞지 않는다(루트에 콜라이더 없음) — 엔진 묶음이 부서질 때마다 함선 부위 피해로 50%씩
        core.ArmorStrength = 1f;
        core.RespawnDelay = 0f;
        core.ExplodeOther = new UdonSharp.UdonSharpBehaviour[] { ship, bomber };

        ship.TargetHealth = core;
        var partList = new List<UdonSharp.UdonSharpBehaviour> { engines[0], engines[1] };
        partList.AddRange(weapons);
        ship.Parts = partList.ToArray();
        ship.TargetName = "HYDRA";
        ship.MarkerLabel = "HYDRA";
        ship.ScoreValue = 3000;
        ship.HighValue = true;
        ship.PartHullDamage = 0f;
        // 본체는 엔진으로만 깎인다(엔진 묶음 하나 50% — 둘 다 부서지면 추락, 함선 부위 피해 경로: 풀에서 다시 써도 안전 · 격추자 기록). 포탑 · 디코이는 0
        var hullDamages = new float[partList.Count];
        for (int i = 0; i < hullDamages.Length; i++) { hullDamages[i] = partList[i] is ACO_FortressPart && i < engines.Length ? 0.5f : 0f; }
        ship.PartHullDamages = hullDamages;
        ship.CoreSplashImmune = true;
        ship.CruiseSpeed = 0f;
        ship.BobAngle = 0f;
        ship.ExternalPose = true;
        ship.PoseOwner = bomber;
        ship.ShowOnDeath = new[] { deathFx };
        ship.HideOnDeath = new GameObject[0];
        ship.DisableCollidersOnDeath = hullCols.ToArray();   // 추락 중 선체가 다른 것에 걸리지 않게

        bomber.Warship = ship;
        bomber.TargetHealth = core;
        bomber.Engines = engines;
        bomber.Contrails = new ParticleSystem[engines.Length];
        for (int i = 0; i < engines.Length; i++)
        {
            Transform c = engines[i] != null ? engines[i].transform.Find("Contrail") : null;
            bomber.Contrails[i] = c != null ? c.GetComponent<ParticleSystem>() : null;
        }
        crashHide.Add(glowL);
        crashHide.Add(glowR);
        bomber.HideOnCrash = crashHide.ToArray();
        bomber.Blast = CreateFortressBlast(root.transform);
        // 날개 런처 2개(부술 수 없다 — 부위 목록 밖, 폭격기가 켜고 끈다)
        bomber.FixedWeapons = new UdonSharp.UdonSharpBehaviour[]
        {
            AddHydraWingVls(parts, "Vls_WingL", new Vector3(-20f, 0.22f, -32f), bomber, bodyMat),
            AddHydraWingVls(parts, "Vls_WingR", new Vector3(20f, 0.22f, -32f), bomber, bodyMat),
        };
        bomber.BayDoors = new[] { bayL.transform, bayR.transform };
        var droneLaunch = new GameObject("DroneLaunch").transform;
        droneLaunch.SetParent(root.transform, false);
        droneLaunch.localPosition = new Vector3(0f, -14f, -45f);   // 폭탄창(z -58 ~ -32) 가운데 아래
        bomber.DroneLaunchPoint = droneLaunch;
        AddHydraSpray(root.transform, "Spray_Body", new Vector3(0f, 0f, -30f), 1f);
        AddHydraSpray(root.transform, "Spray_TipL", new Vector3(-56f, -24f, -60f), 0.7f);
        AddHydraSpray(root.transform, "Spray_TipR", new Vector3(56f, -24f, -60f), 0.7f);

        GameObject prefab = SaveAndCleanup(root, path);
        ACO_PrefabVersions.Stamp(HydraPrefab);
        return prefab;
    }
}
