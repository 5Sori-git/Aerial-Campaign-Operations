using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using SaccFlightAndVehicles;
using UdonSharpEditor;
using ACO;

/// 붉은 폭풍 에이스 스칼렛1(NPC_Scarlet) — 설계 6-407.
/// 모델: Models/PJW2/ACO_PJW2.fbx(Tools/aco_pjw2_model.py — PJ.W MK2: XF-W 동체 + 나셀 위 VLS(노란 띠 · 검은 점 22개) + 짧은 에어로스파이크, 텍스처 4096).
///  - NPC_Scarlet: 일반 NPC 전투기 + 체력 3000(배율 없음)·플레어 8번 + 자식 ACO_ScarletAce.
///  - AI의 미사일 런처가 레일건이다(LUNA와 같다 — 곧게 나는 초고속 탄, 3연사). 탄은 붉은 ACO_Missile_ScarletRail.
///    런처가 쏠 때마다 ACO_ScarletAce._OnLauncherShot이 붉은 궤적(RailBeam 6개)을 탄에 붙인다.
///  - VLS: 런처 4개(표적마다 하나 — 연사 상태가 런처마다 하나라서), 발사 지점은 나셀 위 점 22개(위를 본다), 6발씩 콜드 런치(ACO_Missile_ScarletMMP).
///  - 마지막 발악: 검붉은 연기(동체 + 노즐 둘), 화구 껍질 10개(ACO/ZoneShell 붉은 재질), 화구 불꽃(월드 — 스크립트가 Emit), 화구 소리.
public static partial class ACO_PrefabBuilder
{
    public const string ScarletPrefab = "NPC_Scarlet";
    public const string ScarletRailPrefab = "ACO_Missile_ScarletRail";
    public const string ScarletMicroPrefab = "ACO_Missile_ScarletMMP";   // 이름에 MMP — 무장 폭발 일괄 적용(ApplyToWeapons)이 작은 궤적 · 폭발로 둔다
    public const string ScarletFbx = "Assets/ACO_Addon/Models/PJW2/ACO_PJW2.fbx";
    private const string ScarletAlbedo = "Assets/ACO_Addon/Models/PJW2/ACO_PJW2_Albedo.png";
    private const string ScarletShellMatPath = "Assets/ACO_Addon/Generated/ACO_ScarletFireShell.mat";
    // 모델 자리(유니티 좌표, 앞 +Z — 메시에서 잰 값): 배 밑 레일 끝(z 4.94) 두 레일 사이, 노즐 두 개
    private static readonly Vector3 ScarletMuzzle = new Vector3(0f, -1.19f, 5.0f);
    private static readonly Vector3[] ScarletNozzles = { new Vector3(1.46f, 0.16f, -10.3f), new Vector3(-1.46f, 0.16f, -10.3f) };
    // VLS 점(설계 좌표 — aco_pjw2_model.py VLS_*): 앞뒤 fwd = -1.9 - 0.26·i(i 0..10), 좌우 |x| = 짝수 1.28 · 홀수 1.60(지그재그), 크기 1.05
    private const int ScarletVlsRows = 11;
    private const float ScarletModelScale = 1.05f;
    private const int ScarletVlsLaunchers = 4;
    private const int ScarletBeamCount = 6;
    private const int ScarletFireballCount = 10;   // 껍질 수 = 한 회차 5개 × 두 조(회차가 겹쳐도 끊기지 않게 — 6-407 발악 뒤 8초마다)
    private static readonly Color ScarletRed = new Color(1f, 0.16f, 0.12f, 1f);
    private static readonly Color ScarletHot = new Color(1f, 0.55f, 0.4f, 1f);

    public static GameObject BuildScarlet()
    {
        EnsurePrefabFolder();
        GameObject slug = BuildScarletRail();
        GameObject micro = BuildScarletMicro();
        GameObject root = CreateFighterObject(ScarletPrefab, slug != null ? slug : LoadOrBuildMissile());
        ACO_NPCFighterAI ai = root.GetComponent<ACO_NPCFighterAI>();
        SaccTarget health = root.GetComponent<SaccTarget>();
        SaccEntity entity = root.GetComponent<SaccEntity>();
        health.Health = 7000f;
        ai.BaseHealth = 7000f;   // 숙련도 배율을 받지 않는다(사용자 2026-12-04: 3000 → 7000 — LUNA 5000보다 단단하게, scarlet-health-7000-1)
        ai.Flares.FlareSalvos = 8;
        ai.AceFlareChance = 0.6f;   // 6-423(사용자 2026-12-07): 보스 0.6 통일
        ai.DetectRange = 8000f;      // 사용자 2026-12-04: 나오자마자 플레이어를 잡게(나오는 거리 6~7km — scarlet-detect-8km-1)
        ai.LoseTargetRange = 10000f;
        if (ai.Flight != null) { ai.Flight.MaxBoost = 1.8f; }   // 저격 이탈 급가속(SnipeBoost) 상한

        // 레일건 = AI 미사일 런처(LUNA와 같다): 배 밑 레일 끝 포구, 좁은 원뿔 · 충전(락온) 1.5초 · 3연사
        ai.MissileFireConeAngle = 8f;
        ai.MissileMaxRange = 5000f;
        ai.MissileMinRange = 400f;
        ACO_MissileLauncher rail = ai.MissileLauncher;
        Transform launcherT = rail.transform;
        for (int i = launcherT.childCount - 1; i >= 0; i--) { Object.DestroyImmediate(launcherT.GetChild(i).gameObject); }
        Transform muzzle = NewChild(launcherT.gameObject, "RailMuzzle", launcherT.InverseTransformPoint(root.transform.TransformPoint(ScarletMuzzle)));
        rail.LaunchPoints = new Transform[] { muzzle };
        rail.LockTime = 1.5f;
        rail.NumMissiles = 6;
        rail.NumPreInstantiated = 2;
        rail.FireInterval = 3f;
        rail.ReloadTime = 12f;
        TuneLunaRailBurst(rail);
        rail.LaunchSound = CreateRailgunSound(launcherT, "RailSound", "ACO_Railgun_MiniFire", 150f, 6000f, false);
        AudioSource charge = CreateRailgunSound(muzzle, "ChargeSound", "ACO_Railgun_Charge_Loop", 40f, 2500f, true);
        charge.pitch = 1.3f;
        charge.volume = 0.85f;
        ParticleSystem chargeFx = BuildRailChargeFx(muzzle);
        TintCharge(chargeFx);

        // 기체 모델(메시 하나 · 재질 두 칸: 몸체 · 유리)
        Transform model = root.transform.Find("Model");
        bool hasFbx = AssetDatabase.LoadAssetAtPath<GameObject>(ScarletFbx) != null;
        if (!hasFbx) { Debug.LogError($"[ACO] {ScarletFbx}가 없습니다 — Tools/aco_pjw2_model.py를 실행하세요. 상자 모델로 만듭니다."); }
        Mesh mesh = null;
        if (model != null && hasFbx)
        {
            ConfigureModelImporter(ScarletFbx);
            model.localScale = Vector3.one;
            model.localPosition = Vector3.zero;
            model.localRotation = Quaternion.identity;
            mesh = FbxMesh(ScarletFbx, "ACO_PJW2");
            model.GetComponent<MeshFilter>().sharedMesh = mesh;
            model.GetComponent<MeshRenderer>().sharedMaterials = new[] { ScarletBodyMaterial(), ScarletGlassMaterial() };
        }
        if (hasFbx)
        {
            // 판정: 동체 상자 + 주익 상자(길이 약 20.8m, 폭 14.7m)
            BoxCollider bodyBox = root.GetComponent<BoxCollider>();
            bodyBox.size = new Vector3(4.6f, 2.9f, 20.4f);
            bodyBox.center = new Vector3(0f, 0.1f, 0.1f);
            BoxCollider wingBox = root.AddComponent<BoxCollider>();
            wingBox.size = new Vector3(14.7f, 0.8f, 6.5f);
            wingBox.center = new Vector3(0f, 0.4f, -3.5f);
            ai.DisableCollidersOnDeath = new Collider[] { bodyBox, wingBox };
            Transform gun = root.transform.Find("Gun");
            if (gun != null) { gun.localPosition = new Vector3(0.9f, 0.45f, 6.0f); }
            Transform marker = root.transform.Find("AAMTarget");
            if (marker != null)
            {
                SphereCollider mc = marker.GetComponent<SphereCollider>();
                if (mc != null) { mc.radius = 6f; }
            }
        }
        CopyAceFlareStyle(ai, new Vector3(0f, -0.6f, -4f));

        var aceGo = new GameObject("ACO_ScarletAce");
        aceGo.transform.SetParent(root.transform, false);
        ACO_ScarletAce ace = aceGo.AddUdonSharpComponent<ACO_ScarletAce>();
        ace.AI = ai;
        ace.TargetHealth = health;
        ace.Muzzle = muzzle;
        ace.ChargeFx = chargeFx;
        ace.ChargeSound = charge;
        ace.RailRange = ai.MissileMaxRange;
        ai.Ace = ace;
        rail.ShotListener = ace;   // 쏠 때마다 궤적을 붙인다

        // 레일건 궤적(붉은 빛줄기 — 탄을 따라가다 1.5초 남는다)
        var beams = new LineRenderer[ScarletBeamCount];
        for (int k = 0; k < beams.Length; k++) { beams[k] = LunaBeam(aceGo.transform, $"RailBeam_{k}", ScarletHot, ScarletRed, ace.BeamWidth); }
        ace.Beams = beams;

        // VLS: 런처 4개(한 번에 한 표적) — 24발을 사람 수로 나눠 몫이 탄창 8발보다 크면 런처 여럿이 한 사람을 쏜다(6-407), 나셀 위 점 22개를 번갈아 나눠 쓴다
        List<Transform>[] cells = new List<Transform>[ScarletVlsLaunchers];
        var vls = new ACO_MissileLauncher[ScarletVlsLaunchers];
        for (int k = 0; k < vls.Length; k++)
        {
            var go = new GameObject($"VlsLauncher_{k}");
            go.transform.SetParent(root.transform, false);
            cells[k] = new List<Transform>();
            vls[k] = go.AddUdonSharpComponent<ACO_MissileLauncher>();
        }
        int cell = 0;
        for (int side = 0; side < 2; side++)
        {
            for (int i = 0; i < ScarletVlsRows; i++)
            {
                float x = (i % 2 == 0 ? 1.28f : 1.60f) * (side == 0 ? 1f : -1f) * ScarletModelScale;
                float z = (-1.9f - 0.26f * i) * ScarletModelScale;
                float y = NacelleTop(mesh, x, z) + 0.05f;
                int k = cell % ScarletVlsLaunchers;
                Transform p = NewChild(vls[k].gameObject, $"Cell_{side}_{i}", new Vector3(x, y, z));
                p.localRotation = Quaternion.Euler(-90f, 0f, 0f);   // 앞(파란 축)이 위 — 콜드 런치 사출 방향
                cells[k].Add(p);
                cell++;
            }
        }
        for (int k = 0; k < vls.Length; k++)
        {
            ACO_MissileLauncher l = vls[k];
            l.EntityControl = entity;
            l.AAM = micro != null ? micro : LoadOrBuildMissile();
            l.LaunchPoints = cells[k].ToArray();
            l.InheritVelocityFrom = null;   // 콜드 런치는 모기체 속력을 사출 속력으로 써서 위로 튀어 버린다 — 사출은 제 속력으로(뒤로 처지며 점화)
            l.NumMissiles = 8;   // 탄창 8 × 4 = 32 ≥ 24 — 1명 8+8+8 · 2명 6+6 · 3명 8 · 4명 6(사용자 2026-12-04, scarlet-vls-split-1)
            l.NumPreInstantiated = 8;
            l.FireInterval = 0f;
            l.ReloadTime = 10f;
            l.LockTime = 0f;
            l.SendLockWarning = false;   // 경보는 에이스가 쏘기 전에 보낸다(WarnTarget)
            l.BurstCount = 6;
            l.BurstGap = 0.24f;   // 실제 간격은 에이스가 이벤트에 싣는다(순차 0.06 × 쓰는 런처 수)
            l.WanderSeedBase = 2.3f + k * 13.7f;   // 런처마다 다른 비틀거림
            EditorUtility.SetDirty(l);
        }
        ace.VlsLaunchers = vls;
        ace.VlsTotal = 24;

        // 마지막 발악: 검붉은 연기(동체 + 노즐 — 자식은 함께 켜지고 꺼진다)
        ParticleSystem smoke = BuildScarletSmoke(root.transform, "LastStandSmoke", new Vector3(0f, 0.8f, -2f), 2.5f, 14f);
        foreach (Vector3 n in ScarletNozzles) { BuildScarletSmoke(smoke.transform, "NozzleSmoke", smoke.transform.InverseTransformPoint(root.transform.TransformPoint(n)), 0.8f, 10f); }
        BuildScarletEmbers(root.transform);
        ace.Smoke = smoke;

        // 화구: 껍질 10개 = 회차 5개 × 두 조(월드 자리는 스크립트가 매 프레임 넣는다) + 불꽃 + 소리
        var holder = new GameObject("Fireballs");
        holder.transform.SetParent(aceGo.transform, false);
        Mesh sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
        Material shellMat = ScarletShellMaterial();
        var shells = new Transform[ScarletFireballCount];
        for (int k = 0; k < shells.Length; k++)
        {
            var s = new GameObject($"Fireball_{k}");
            s.transform.SetParent(holder.transform, false);
            s.AddComponent<MeshFilter>().sharedMesh = sphere;
            MeshRenderer r = s.AddComponent<MeshRenderer>();
            r.sharedMaterial = shellMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            s.SetActive(false);
            shells[k] = s.transform;
        }
        ace.Fireballs = shells;
        ace.FireballCount = ScarletFireballCount / 2;
        ace.FireballInterval = 8f;
        ace.FireballDistMax = 1000f;
        ace.FireballFlyRadius = 30f;
        ace.FireballRadius = 150f;
        ace.ShellMeshRadius = sphere != null ? sphere.bounds.extents.x : 1f;
        ace.FireParticle = BuildScarletFire(holder.transform);
        AudioSource fbSound = CreateRailgunSound(holder.transform, "FireballSound", "ACO_Explosion_Big", 300f, 12000f, false);
        fbSound.volume = 0.9f;
        ace.FireballSound = fbSound;

        ACO_AceWreck.Build(root, ScarletPrefab);   // 격추 추락(6-145)
        GameObject saved = SaveAndCleanup(root, $"{PrefabDir}/{ScarletPrefab}.prefab");
        ACO_EngineSounds.EnsureOnPrefab(saved);
        return saved;
    }

    /// 나셀 윗면 높이: (x, z)를 지나는 세로선이 메시 삼각형과 만나는 가장 높은 y(꼬리날개 위 2m는 뺀다). 메시가 없으면 설계 값(0.9 ~ 1.12).
    private static float NacelleTop(Mesh mesh, float x, float z)
    {
        float best = float.NegativeInfinity;
        if (mesh != null)
        {
            Vector3[] v = mesh.vertices;
            int[] t = mesh.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(d) < 1e-8f) { continue; }
                float w0 = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d;
                float w1 = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d;
                float w2 = 1f - w0 - w1;
                if (w0 < 0f || w1 < 0f || w2 < 0f) { continue; }
                float y = w0 * a.y + w1 * b.y + w2 * c.y;
                if (y < 2f) { best = Mathf.Max(best, y); }
            }
        }
        if (float.IsNegativeInfinity(best)) { best = Mathf.Lerp(0.89f, 1.12f, Mathf.InverseLerp(-1.8f, -4.2f, z)); }
        return best;
    }

    /// 충전 빛을 붉게(MR. S 충전 빛을 그대로 만든 뒤 색만 바꾼다).
    private static void TintCharge(ParticleSystem ps)
    {
        ParticleSystem.MainModule main = ps.main;
        main.startColor = ScarletHot;
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(ScarletRed, 0f), new GradientColorKey(new Color(1f, 0.85f, 0.8f), 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.4f), new GradientAlphaKey(0.6f, 1f) });
        col.color = g;
    }

    /// 검붉은 연기(월드 — 지나간 자리에 남는다). 꺼 둔 채로 만들고 스크립트가 켠다.
    private static ParticleSystem BuildScarletSmoke(Transform parent, string name, Vector3 localPos, float radius, float size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.duration = 1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0f, 4f);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.42f, 0.06f, 0.05f, 0.85f), new Color(0.2f, 0.03f, 0.03f, 0.9f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = -0.01f;
        main.maxParticles = 220;
        ParticleSystem.EmissionModule em = ps.emission;
        em.rateOverTime = 0f;
        em.rateOverDistance = 0.12f;   // 초속 200m면 초당 약 24개
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = radius;
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.45f, 0.35f), 0f), new GradientColorKey(Color.white, 0.25f), new GradientColorKey(new Color(0.6f, 0.6f, 0.6f), 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.08f), new GradientAlphaKey(0.55f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        ParticleSystem.SizeOverLifetimeModule sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 2.2f)));
        ACO_FxBuilder.FlipbookSheet(ps);
        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = ACO_FxBuilder.SmokeMaterial();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sortMode = ParticleSystemSortMode.Distance;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.maxParticleSize = 4f;
        return ps;
    }

    /// 엔진 불씨(사용자 2026-12-04 "엔진 후연 · 애프터버너 대신 불씨 같은 걸 파티클로 뿌리면서"): 두 노즐에서 늘 뿜는 월드 파티클 —
    /// 노란 → 주황 → 붉게 식으며 1.2~2.2초, 뒤쪽으로 흩어지고 살짝 떠오르며 흔들린다(가산 불티). 시간당 방출이라 풀에서 순간이동해도 줄이 그어지지 않는다.
    /// 기체가 꺼지면(풀) 같이 꺼진다. 있으면 지우고 다시 만든다(scarlet-embers-1).
    public static void BuildScarletEmbers(Transform root)
    {
        Transform old = root.Find("Embers");
        if (old != null) { Object.DestroyImmediate(old.gameObject); }
        var holder = new GameObject("Embers");
        holder.transform.SetParent(root, false);
        for (int k = 0; k < ScarletNozzles.Length; k++)
        {
            var go = new GameObject("Embers_" + k);
            go.transform.SetParent(holder.transform, false);
            go.transform.localPosition = ScarletNozzles[k] + new Vector3(0f, 0f, -0.6f);
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);   // 뒤쪽
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 14f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 1.0f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.45f, 1f), new Color(1f, 0.55f, 0.2f, 1f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.03f;   // 살짝 떠오른다
            main.maxParticles = 160;
            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 55f;
            em.rateOverDistance = 0f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 28f;
            shape.radius = 0.5f;
            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.9f, 0.55f), 0f), new GradientColorKey(new Color(1f, 0.45f, 0.12f), 0.35f), new GradientColorKey(new Color(0.75f, 0.1f, 0.05f), 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            ParticleSystem.SizeOverLifetimeModule sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.3f)));
            ParticleSystem.NoiseModule noise = ps.noise;   // 불티가 흔들리며 흩어진다
            noise.enabled = true;
            noise.strength = 4f;
            noise.frequency = 0.6f;
            noise.scrollSpeed = 0.5f;
            noise.quality = ParticleSystemNoiseQuality.Low;
            ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = ACO_FxBuilder.SparkMaterial();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.minParticleSize = 0.0015f;   // 멀리서도 점으로 남게
            r.maxParticleSize = 0.5f;
            ps.Play();
        }
    }

    /// 화구 불꽃(월드 — 스크립트가 자리 · 크기를 넣어 Emit한다). 붉은 불덩이 플립북.
    private static ParticleSystem BuildScarletFire(Transform parent)
    {
        var go = new GameObject("FireballFlames");
        go.transform.SetParent(parent, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.duration = 1f;
        main.startLifetime = 0.8f;
        main.startSpeed = 0f;
        main.startSize = 100f;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new Color(1f, 0.5f, 0.4f, 1f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 200;
        ParticleSystem.EmissionModule em = ps.emission;
        em.rateOverTime = 0f;
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = false;
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.85f, 0.7f), 0f), new GradientColorKey(new Color(1f, 0.25f, 0.15f), 0.4f), new GradientColorKey(new Color(0.5f, 0.05f, 0.05f), 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.7f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        ParticleSystem.SizeOverLifetimeModule sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 1.15f)));
        ACO_FxBuilder.FlipbookSheet(ps);
        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = ACO_FxBuilder.FireMaterial();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sortMode = ParticleSystemSortMode.Distance;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.maxParticleSize = 8f;
        return ps;
    }

    /// 화구 껍질 재질(ACO/ZoneShell — 붉은 불막). 값은 언제나 이 함수가 정한다.
    private static Material ScarletShellMaterial()
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(ScarletShellMatPath);
        if (m == null)
        {
            Shader sh = Shader.Find("ACO/ZoneShell");
            if (sh == null) { throw new System.InvalidOperationException("[ACO] 셰이더 ACO/ZoneShell을 찾지 못했습니다 — 셰이더 컴파일 오류를 확인하세요."); }
            m = new Material(sh) { name = "ACO_ScarletFireShell" };
            AssetDatabase.CreateAsset(m, ScarletShellMatPath);
        }
        m.SetColor("_ColorEdge", new Color(1f, 0.3f, 0.18f, 1f));
        m.SetColor("_ColorCore", new Color(0.85f, 0.04f, 0.03f, 1f));
        m.SetFloat("_EdgePower", 2f);
        m.SetFloat("_BaseAlpha", 0.12f);
        m.SetFloat("_EdgeAlpha", 0.85f);
        m.SetFloat("_InsideAlpha", 0.4f);
        m.SetFloat("_NoiseScale", 3f);
        m.SetFloat("_NoiseSpeed", 0.8f);
        m.SetFloat("_Boost", 1.8f);
        EditorUtility.SetDirty(m);
        return m;
    }

    /// PJ.W MK2 몸체 재질(텍스처 4096).
    private static Material ScarletBodyMaterial()
    {
        var importer = AssetImporter.GetAtPath(ScarletAlbedo) as TextureImporter;
        if (importer != null && (importer.maxTextureSize < 4096 || importer.filterMode != FilterMode.Trilinear || importer.anisoLevel < 4))
        {
            importer.maxTextureSize = 4096;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 4;
            importer.SaveAndReimport();
        }
        Material m = MrSMaterial("ACO_PJW2Body");
        m.color = Color.white;
        m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(ScarletAlbedo));
        m.SetFloat("_Metallic", 0.25f);
        m.SetFloat("_Glossiness", 0.5f);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Material ScarletGlassMaterial()
    {
        Material m = MrSMaterial("ACO_PJW2Glass");
        m.color = Color.white;
        m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(ScarletAlbedo));
        m.SetFloat("_Metallic", 0.6f);
        m.SetFloat("_Glossiness", 0.92f);
        EditorUtility.SetDirty(m);
        return m;
    }

    /// 붉은 레일건 탄: LUNA 레일건 탄을 복사해 빛나는 탄체 · 빛줄기 · 고리 · 명중 섬광을 붉게. 늘 새로 만든다(여러 번 불러도 같다).
    public static GameObject BuildScarletRail()
    {
        EnsurePrefabFolder();
        GameObject source = LoadOrBuildLunaRail();
        if (source == null) { Debug.LogError("[ACO] 스칼렛1 레일건 탄: ACO_Missile_LunaRail을 만들 수 없습니다."); return null; }
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
        try
        {
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            instance.name = ScarletRailPrefab;
            string glowPath = "Assets/ACO_Addon/Generated/ACO_ScarletRailGlow.mat";
            Material glow = AssetDatabase.LoadAssetAtPath<Material>(glowPath);
            foreach (MeshRenderer r in instance.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name != "ACO_RGP_Slug" || r.sharedMaterial == null) { continue; }
                if (glow == null)
                {
                    glow = new Material(r.sharedMaterial) { name = "ACO_ScarletRailGlow" };
                    AssetDatabase.CreateAsset(glow, glowPath);
                }
                glow.color = new Color(1f, 0.45f, 0.4f, 1f);
                glow.EnableKeyword("_EMISSION");
                glow.SetColor("_EmissionColor", new Color(2.5f, 0.35f, 0.25f, 1f));
                EditorUtility.SetDirty(glow);
                r.sharedMaterial = glow;
            }
            foreach (ParticleSystem ps in instance.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (ps.name == "Trail" || ps.name == "Fx_RailRings" || ps.name == "Fx_Flash" || ps.name == "Fx_Sparks") { RecolorParticle(ps, ScarletRed); }
            }
            return PrefabUtility.SaveAsPrefabAsset(instance, PathOf(ScarletRailPrefab));
        }
        finally { Object.DestroyImmediate(instance); }
    }

    /// 색 바꾸기: 처음 흰색 → c(투명도 키는 그대로).
    private static void RecolorParticle(ParticleSystem ps, Color c)
    {
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        GradientAlphaKey[] alpha = col.enabled && col.color.gradient != null
            ? col.color.gradient.alphaKeys
            : new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) };
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(c, 0.2f), new GradientColorKey(c, 1f) }, alpha);
        col.color = new ParticleSystem.MinMaxGradient(g);
        EditorUtility.SetDirty(ps);
    }

    /// VLS 마이크로미사일: MMP 탄체를 복사 — 피해 15, 위로 0.3초 사출(초속 60)하며 표적 쪽으로 돌고 점화. 플레어에 속는다(MMP 그대로).
    /// 스칼렛1 VLS 탄 비틀거림(사용자 2026-12-04 "아주 가까울 때 아니면 계속 휘청거리며"): 노리는 방향을 최대 55° 흔들고(0.8Hz) 선회 90°/초로 쫓아 실제로 ±20° 남짓 출렁인다,
    /// 표적 100m 안에서 줄여 50m부터 곧게. 시커 90°(흔들리다 표적을 놓치지 않게), 근접 신관 15m. 예전 MMP 값(30° · 선회 25 · 400m)은 선회가 느려 거의 곧았다.
    public static void ApplyScarletMicroWander(ACO_Missile m)
    {
        m.WanderAngle = 55f;
        m.WanderFrequency = 0.8f;
        m.WanderFadeDistance = 100f;
        m.TurnRate = 90f;
        m.MaxTrackingAngle = 90f;
        m.ProximityRadius = 15f;   // 근접 신관 15m(사용자 2026-12-04 — 견제용, 흔들리다 50m 안에서야 곧게 들어와 직격만으로는 거의 빗나갔다)
        m.MaxLifetime = 15f;   // 수명 20 → 15초(사용자 2026-12-04 — 락온 6km를 초속 600m로 넉넉히 덮는다)
        m.Damage = 10f;   // 15 -> 10 (user 2026-12-05)
        EditorUtility.SetDirty(m);
    }

    public static GameObject BuildScarletMicro()
    {
        EnsurePrefabFolder();
        GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(PathOf("ACO_Missile_MMP"));
        if (source == null) { source = BuildMmpMissile(); }
        if (source == null) { Debug.LogError("[ACO] 스칼렛1 VLS 탄: ACO_Missile_MMP를 만들 수 없습니다."); return null; }
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
        try
        {
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            instance.name = ScarletMicroPrefab;
            ACO_Missile m = instance.GetComponent<ACO_Missile>();
            if (m != null)
            {
                m.Damage = 10f;
                m.ColdLaunchTime = 0.3f;
                m.ColdLaunchSpeed = 60f;
                m.ColdLaunchTurnRate = 240f;
                m.ColdLaunchGravity = 0.3f;
                m.ColdLaunchKick = Vector3.zero;
                m.ColdFallbackForward = Vector3.zero;
                ApplyScarletMicroWander(m);
                EditorUtility.SetDirty(m);
            }
            return PrefabUtility.SaveAsPrefabAsset(instance, PathOf(ScarletMicroPrefab));
        }
        finally { Object.DestroyImmediate(instance); }
    }

    // ───────────── 등장 연출(6-407 2단계) ─────────────

    private const string WhiteoutMatPath = "Assets/ACO_Addon/Generated/ACO_Whiteout.mat";

    /// 스칼렛1 페이즈 모듈 아래에 ScarletIntro를 만든다(있으면 지우고 다시): 운석 빛줄기 n개, 대폭발 3개, 화구 n개, 버섯구름, 화이트아웃 구, 내려오는 소리.
    public static ACO_ScarletIntro BuildScarletIntro(ACO_PhaseScarlet phase)
    {
        Transform parent = phase.transform;
        Transform old = parent.Find("ScarletIntro");
        if (old != null) { Undo.DestroyObjectImmediate(old.gameObject); }
        var root = new GameObject("ScarletIntro");
        Undo.RegisterCreatedObjectUndo(root, "ACO scarlet intro");
        root.transform.SetParent(parent, false);
        ACO_ScarletIntro intro = UdonSharpUndo.AddComponent<ACO_ScarletIntro>(root);

        int n = Mathf.Max(phase.MeteorCount, 1);
        var streakRoot = new GameObject("Meteors").transform;
        streakRoot.SetParent(root.transform, false);
        var streaks = new LineRenderer[n];
        for (int k = 0; k < n; k++)
        {
            streaks[k] = LunaBeam(streakRoot, "Meteor_" + k, new Color(1f, 0.92f, 0.75f), new Color(1f, 0.28f, 0.08f), intro.StreakWidth);
        }
        intro.Streaks = streaks;

        var blastRoot = new GameObject("Blasts").transform;
        blastRoot.SetParent(root.transform, false);
        var blasts = new ACO_FortressBlast[3];
        for (int k = 0; k < blasts.Length; k++)
        {
            blasts[k] = CreateFortressBlast(blastRoot);
            blasts[k].name = "Blast_" + k;
        }
        intro.Blasts = blasts;

        var white = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        white.name = "Whiteout";
        Object.DestroyImmediate(white.GetComponent<Collider>());
        white.transform.SetParent(root.transform, false);
        white.transform.localScale = Vector3.one * 100f;   // 반지름 50m — 빠른 비행기에서도 카메라가 구 안에 있다(위치는 PostLateUpdate)
        white.layer = ACO_SceneBaker.FxLayer;   // 효과 레이어 — 관전 카메라는 안 그린다(관전은 카메라 자식 구를 따로 — 2026-12-05)
        var mr = white.GetComponent<MeshRenderer>();
        mr.sharedMaterial = WhiteoutMaterial();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        mr.enabled = false;
        intro.Whiteout = mr;

        var fireRoot = new GameObject("Fireballs").transform;
        fireRoot.SetParent(root.transform, false);
        var fires = new Renderer[n];
        Material fireMat = FireballMaterial();
        for (int k = 0; k < n; k++)
        {
            var f = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            f.name = "Fireball_" + k;
            Object.DestroyImmediate(f.GetComponent<Collider>());
            f.transform.SetParent(fireRoot, false);
            f.transform.localScale = Vector3.zero;
            var fr = f.GetComponent<MeshRenderer>();
            fr.sharedMaterial = fireMat;
            fr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            fr.receiveShadows = false;
            fr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            fr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            fr.enabled = false;
            fires[k] = fr;
        }
        intro.Fireballs = fires;
        intro.Mushroom = BuildScarletMushroom(root.transform, intro, n);

        AudioSource fall = CreateRailgunSound(root.transform, "FallSound", "ACO_Railgun_Charge_Loop", 1f, 100f, false);
        ConfigureScarletFallSound(fall);
        intro.FallSound = fall;

        foreach (Transform child in root.transform) { Undo.RegisterCreatedObjectUndo(child.gameObject, "ACO scarlet intro"); }
        intro.Phase = phase;
        Undo.RecordObject(phase, "ACO scarlet intro");
        phase.Intro = intro;
        EditorUtility.SetDirty(intro);
        EditorUtility.SetDirty(phase);
        return intro;
    }

    /// 등장 연출이 온전한가(빛줄기 · 대폭발 · 화이트아웃이 있다).
    public static bool ScarletIntroComplete(ACO_PhaseScarlet phase)
    {
        ACO_ScarletIntro s = phase != null ? phase.Intro : null;
        if (s == null || s.Whiteout == null || s.Streaks == null || s.Blasts == null || s.Blasts.Length == 0) { return false; }
        if (s.Mushroom == null || s.Fireballs == null || s.Fireballs.Length < phase.MeteorCount) { return false; }
        foreach (Renderer f in s.Fireballs) { if (f == null) { return false; } }
        if (s.Streaks.Length < phase.MeteorCount) { return false; }
        foreach (LineRenderer l in s.Streaks) { if (l == null) { return false; } }
        foreach (ACO_FortressBlast b in s.Blasts) { if (b == null) { return false; } }
        return true;
    }

    public const string ScarletFallClipPath = "Assets/ACO_Addon/Audio/SFX/ACO_Scarlet_Fall.mp3";

    /// 운석이 떨어지는 소리(모든 화면 2D — 빛줄기가 하나라도 내려오는 동안): 대기권을 찢고 내려오는 굉음 7초 한 번(ElevenLabs 효과음, 2026-12-04 —
    /// 예전엔 레일건 충전 루프를 낮춰 썼다 · 사용자 "왜 레일건 차징 소리야"). 운석 12발 구간(약 6.4초)이 이 안에 든다. 마지막 착탄에서 멈춘다(대폭발이 덮는다).
    public static void ConfigureScarletFallSound(AudioSource fall)
    {
        AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(ScarletFallClipPath);
        if (clip != null) { fall.clip = clip; }
        fall.loop = false;
        fall.spatialBlend = 0f;
        fall.pitch = 1f;
        fall.volume = 0.8f;
        EditorUtility.SetDirty(fall);
    }

    private const string FireballMatPath = "Assets/ACO_Addon/Generated/ACO_Fireball.mat";

    /// 화구 재질(ACO/Fireball — 가산 반구). 화구마다 스크립트가 .material로 복사해 색을 바꾼다.
    private static Material FireballMaterial()
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(FireballMatPath);
        Shader sh = Shader.Find("ACO/Fireball");
        if (sh == null) { Debug.LogError("[ACO] 셰이더 ACO/Fireball이 없습니다."); return null; }
        if (m == null)
        {
            m = new Material(sh) { name = "ACO_Fireball" };
            AssetDatabase.CreateAsset(m, FireballMatPath);
        }
        m.shader = sh;
        m.SetColor("_Color", new Color(4f, 3.8f, 3.5f, 1f));
        m.SetFloat("_Mottle", 0.35f);
        EditorUtility.SetDirty(m);
        return m;
    }

    /// 버섯구름(월드 좌표, ACO_ScarletIntro.EmitMushroom이 자리 · 속도 · 크기 · 수명 · 색을 넣는다). 속도 곡선이 오르는 시간(MushroomRiseTime / MushroomLife)에 0이 된다.
    private static ParticleSystem BuildScarletMushroom(Transform parent, ACO_ScarletIntro intro, int meteors)
    {
        var go = new GameObject("Mushroom");
        go.transform.SetParent(parent, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.duration = 1f;
        main.startLifetime = intro.MushroomLife;
        main.startSpeed = 0f;
        main.startSize = 500f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;
        main.maxParticles = Mathf.Max(meteors, 1) * (intro.MushroomStem + intro.MushroomCap + intro.MushroomBase) + 20;
        ParticleSystem.EmissionModule em = ps.emission;
        em.enabled = false;
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = false;
        ParticleSystem.VelocityOverLifetimeModule vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(0f);
        vel.y = new ParticleSystem.MinMaxCurve(0f);
        vel.z = new ParticleSystem.MinMaxCurve(0f);
        float stop = Mathf.Clamp(intro.MushroomRiseTime / Mathf.Max(intro.MushroomLife, 0.1f), 0.05f, 1f);
        var speed = new AnimationCurve(new Keyframe(0f, 1f, 0f, -1f / stop), new Keyframe(stop, 0f, -1f / stop, 0f), new Keyframe(1f, 0f));
        AnimationUtility.SetKeyLeftTangentMode(speed, 0, AnimationUtility.TangentMode.Linear);
        AnimationUtility.SetKeyRightTangentMode(speed, 0, AnimationUtility.TangentMode.Linear);
        AnimationUtility.SetKeyLeftTangentMode(speed, 1, AnimationUtility.TangentMode.Linear);
        AnimationUtility.SetKeyRightTangentMode(speed, 1, AnimationUtility.TangentMode.Linear);
        AnimationUtility.SetKeyLeftTangentMode(speed, 2, AnimationUtility.TangentMode.Linear);
        vel.speedModifier = new ParticleSystem.MinMaxCurve(1f, speed);
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.85f, 0.65f), 0f), new GradientColorKey(Color.white, 0.2f), new GradientColorKey(new Color(0.8f, 0.75f, 0.75f), 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.92f, 0.02f), new GradientAlphaKey(0.85f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        ParticleSystem.SizeOverLifetimeModule sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f, 0f, 2f), new Keyframe(0.4f, 1f, 0.6f, 0.6f), new Keyframe(1f, 1.35f, 0.3f, 0f)));
        ParticleSystem.RotationOverLifetimeModule rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
        ACO_FxBuilder.FlipbookSheet(ps);
        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = ACO_FxBuilder.SmokeMaterial();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sortMode = ParticleSystemSortMode.Distance;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.maxParticleSize = 8f;
        return ps;
    }

    public static Material WhiteoutMaterial()
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(WhiteoutMatPath);
        if (m == null)
        {
            Shader sh = Shader.Find("ACO/Whiteout");
            if (sh == null) { Debug.LogError("[ACO] 셰이더 ACO/Whiteout이 없습니다."); sh = Shader.Find("Unlit/Color"); }
            m = new Material(sh) { name = "ACO_Whiteout" };
            AssetDatabase.CreateAsset(m, WhiteoutMatPath);
        }
        m.SetColor("_Color", new Color(1f, 0.97f, 0.93f, 0f));
        m.renderQueue = 4100;
        EditorUtility.SetDirty(m);
        return m;
    }
}
