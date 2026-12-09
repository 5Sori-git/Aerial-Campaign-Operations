using System.Collections.Generic;
using System.Linq;
using SaccFlightAndVehicles;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using ACO;

/// F-14 RIO 피닉스(6-415) 설치 — ACO_F14Installer.Install이 F-14 모델 · 무장 모형을 만든 직후 부른다(프리팹 내용 안에서, 저장은 F-14 설치가).
///  - 무장 "RIO_PHX": 후방석 미사일(WSO_MSL)의 사본에 LAAM 값을 복사하고 피닉스 값으로(탄 16 · 슬롯 2 · 장전 10초 · 피해 200 · 락온 2초 · 30 km 고정 ·
///    특수 대공 강화 · AIM-54 콜드 런치 탄 · 대응책 무시 · ACTIVE 뒤 비례항법). 조종사 다이얼엔 넣지 않고 SaccEntity 확장 목록에만(보급 · 리셋 · 폭발).
///  - 장착 자리: F-14 무장 모형(WeaponVis_F14) 아래 PHX_Belly(동체 아래 AIM-54 4발 — 앞 2발이 슬롯) · PHX_Glove(글러브 파일런 2발). 어느 쪽을 보일지는 런타임 스코프가 특수무장으로 정한다.
///  - 스코프: 후방석 위 화면(RIO 가운데 화면) 칸 크기 그대로 사각형 한 장(ACO/PhoenixScope — 칸이 정사각형이 아니어도 그림은 안 늘어난다: _Aspect).
///    지도는 아래 화면으로 가고(F-14 설치), 그 형식일 때 전방 카메라 화면 · 카메라 · 지도 범례는 스코프가 끈다(2026-12-06 사용자 "하단은 전방카메라가 아니라 지도" · "지도 범례는 안보이게").
///  - 유도 원: 두 좌석 사이에서 기수 축 ConeAngle(45° — 2026-12-06 사용자, 처음엔 60°) 원뿔 위 띠(반지름 RingDistance m의 구면) — 메시는 Generated에 굽는다(유료 모델과 무관).
public static class ACO_PhoenixInstaller
{
    public const string ModuleName = "RIO_PHX";
    public const string ScopeName = "PhoenixScope";
    public const string RingName = "PhoenixRing";
    public const string BellyName = "PHX_Belly", GloveName = "PHX_Glove";
    private const string LpPrefix = "PHX_LP_";
    private const string ScopeMatPath = "Assets/ACO_Addon/Generated/ACO_PhoenixScope.mat";
    private const string RingMatPath = "Assets/ACO_Addon/Generated/ACO_PhoenixRing.mat";
    private const string RingMeshPath = "Assets/ACO_Addon/Generated/ACO_PhoenixRing.asset";
    private const string MissilePath = "Assets/ACO_Addon/Prefabs/ACO_Missile_AAM_AIM54.prefab";
    // 설계 값(6-415)
    public const int Ammo = 16, Slots = 2;
    public const float Reload = 10f, Damage = 200f, LockTime = 2f, Range = 30000f;
    // 속도(6-443, 2026-12-08 사용자 "종말에 빨라지는걸빼고 대신 최고속도 2000m/s까지 서서히"): 발사부터 가속 150으로 최고 2,000 m/s(약 12초 · 13 km에 도달) — 예전 1,300 · 250 + ACTIVE 2,400 · 1,500
    public const float MidSpeed = 2000f, MidAccel = 150f, MidTurn = 60f, Proximity = 20f, Lifetime = 45f;
    /// 중간유도 원뿔 · 스코프 부채꼴 반각(도), 커서 속도(스코프 반지름/초) — 스코프 스크립트 · 유도 원 메시 · 스코프 머티리얼이 모두 이 값.
    public const float ConeAngle = 45f, CursorSpeed = 0.85f, MinRange = 2000f;
    // 띠 반폭(도) · 색 불투명도(초록 / 노랑 / 빨강) — 2026-12-06 사용자 "조금 반투명하거나 얇아도": 폭 0.4° → 0.2°, 불투명도 0.85 / 0.9 / 0.95 → 아래 값(경고 색일수록 진하게)
    private const float RingDistance = 500f, RingHalfWidth = 0.1f;
    public const float RingAlphaGreen = 0.45f, RingAlphaYellow = 0.6f, RingAlphaRed = 0.75f;
    private const int RingSegments = 160;

    /// 프리팹 내용(root)에 피닉스를 넣는다. bellyIds = 동체 아래를 쓰는 특수무장 ID. 실패하면 로그만 남기고 false.
    public static bool Build(GameObject root, ACO_AirframeVariant v, Transform model, Transform weaponVis, Transform gBelly, Transform gGlove54,
        Transform eV, Transform rear, Vector3 scopeCenter, Vector2 scopeSize, Vector3 ringCenter, string[] bellyIds, List<string> log)
    {
        SaccEntity entity = root.GetComponentInChildren<SaccEntity>(true);
        ACO_DFUNC_Missile[] all = root.GetComponentsInChildren<ACO_DFUNC_Missile>(true);
        ACO_DFUNC_Missile wso = all.FirstOrDefault(m => m.name == ACO_WsoInstaller.ModuleName);
        ACO_DFUNC_Missile laam = all.FirstOrDefault(m => m.name == "Module_LAAM");
        ACO_DFUNC_Special special = root.GetComponentInChildren<ACO_DFUNC_Special>(true);
        ACO_WsoWeapon wsoW = rear != null ? rear.GetComponentInChildren<ACO_WsoWeapon>(true) : null;
        GameObject missile = AssetDatabase.LoadAssetAtPath<GameObject>(MissilePath);
        if (entity == null || wso == null || laam == null || special == null || wsoW == null || missile == null || gBelly == null || gGlove54 == null)
        {
            log.Add($"피닉스: 필요한 것이 없습니다(기체 {entity != null} · WSO_MSL {wso != null} · LAAM {laam != null} · 특수무장 {special != null} · WSO_Weapon {wsoW != null} · AIM-54 탄 {missile != null}) — 설치하지 않았습니다");
            return false;
        }

        // ── 무장 ──
        ACO_DFUNC_Missile phx = all.FirstOrDefault(m => m.name == ModuleName);
        if (phx != null && (!ACO_WsoInstaller.BackingsSeparate(phx, wso) || !ACO_WsoInstaller.BackingsSeparate(phx, laam)))
        {
            Object.DestroyImmediate(phx.gameObject);
            phx = null;
        }
        if (phx == null)
        {
            GameObject copy = Object.Instantiate(wso.gameObject, wso.transform.parent);
            copy.name = ModuleName;
            copy.transform.SetSiblingIndex(wso.transform.GetSiblingIndex() + 1);   // WSO_MSL 뒤(Bake가 첫 후방석 모듈을 WSO_MSL로 본다)
            phx = copy.GetComponent<ACO_DFUNC_Missile>();
        }
        CopyFields(laam, phx);
        phx.HeadAim = true;
        phx.RadarDesignate = true;
        phx.Missile = missile;
        phx.MaxAmmo = Ammo; phx.SlotCount = Slots; phx.SlotReloadTime = Reload;
        phx.Damage = Damage; phx.LockTime = LockTime; phx.LockRange = Range;
        phx.MaxSpeed = MidSpeed; phx.Acceleration = MidAccel; phx.TurnRate = MidTurn; phx.ProximityRadius = Proximity;
        phx.MissileLifetime = Lifetime;
        phx.UpgradeFamily = laam.UpgradeFamily;   // 특수 대공
        phx.MaxLockTargets = 1;
        phx.AllowUnguidedFire = false;
        phx.AutoTargetNearest = false;
        phx.IgnoreCountermeasures = true;          // 중간유도 = 레이더(플레어 무관), ACTIVE 뒤도(설계 — 사실상 플레어 면역)
        phx.GuidanceMode = 2;                      // ACTIVE 뒤 비례항법(중간유도는 로프트 — ACO_Missile)
        phx.NavigationConstant = 4f;
        phx.SeekerFreeTime = 0f;
        phx.LockHoldTime = 0f;
        phx.DropTime = 0f;                         // 콜드 런치는 AIM-54 탄 프리팹 값
        phx.LaunchVehicleForward = true;
        phx.FireKey = KeyCode.Space;
        phx.HUDControl = null; phx.TargetIndicator = null; phx.SlotBarTemplate = null;
        phx.SelectedObjects = null; phx.CcipReticle = null;
        phx.AmmoText = null; phx.AmmoTextTMP = null; phx.AmmoTextTMPUGUI = null;
        phx.WeaponAnimator = null;
        phx.LaunchFlash = null; phx.LaunchFlashes = null;

        // ── 장착 자리 ──
        foreach (string n in new[] { BellyName, GloveName }) { Transform o = weaponVis.Find(n); if (o != null) { Object.DestroyImmediate(o.gameObject); } }
        Transform belly = Object.Instantiate(gBelly.gameObject, weaponVis, true).transform;
        belly.name = BellyName;
        Transform glove = Object.Instantiate(gGlove54.gameObject, weaponVis, true).transform;
        glove.name = GloveName;
        var bellyUnits = belly.Cast<Transform>().ToList();   // 앞 R, 앞 L, 뒤 R, 뒤 L(F-14 설치 순서)
        var gloveUnits = glove.Cast<Transform>().OrderByDescending(u => UnitCenter(u, eV).x).ToList();   // R, L
        if (bellyUnits.Count < 2 || gloveUnits.Count < 2) { log.Add($"피닉스: AIM-54 자리가 모자랍니다(동체 아래 {bellyUnits.Count} · 글러브 {gloveUnits.Count})"); return false; }
        Transform[] bellyLp = new Transform[Slots], gloveLp = new Transform[Slots];
        GameObject[] bellyInd = new GameObject[Slots], gloveInd = new GameObject[Slots];
        for (int i = 0; i < Slots; i++)
        {
            bellyLp[i] = MakeLaunchPoint(bellyUnits[i], eV, i);
            gloveLp[i] = MakeLaunchPoint(gloveUnits[i], eV, i);
            bellyInd[i] = bellyUnits[i].gameObject;
            gloveInd[i] = gloveUnits[i].gameObject;
        }
        belly.gameObject.SetActive(false);
        glove.gameObject.SetActive(false);
        phx.LaunchPoints = bellyLp;
        phx.SlotReadyIndicators = bellyInd;

        // ── 스코프 ──
        Transform oldScope = model.Find(ScopeName);
        if (oldScope != null) { Object.DestroyImmediate(oldScope.gameObject); }
        Transform scopeT = new GameObject(ScopeName).transform;
        scopeT.SetParent(model, false);
        scopeT.SetPositionAndRotation(eV.TransformPoint(scopeCenter), eV.rotation);
        SetWorldScale(scopeT, 1f);
        GameObject screen = new GameObject("Screen");
        screen.transform.SetParent(scopeT, false);
        screen.transform.localScale = new Vector3(scopeSize.x, scopeSize.y, 1f);
        screen.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
        MeshRenderer sr = screen.AddComponent<MeshRenderer>();
        Material scopeMat = EnsureMaterial(ScopeMatPath, "ACO/PhoenixScope");
        scopeMat.SetFloat("_FanAngle", ConeAngle);   // 런타임엔 스크립트가 넣는다 — 편집 모드에서 보이는 모양도 같게
        scopeMat.SetFloat("_MinRange", MinRange / Range);
        scopeMat.SetFloat("_Aspect", scopeSize.x / Mathf.Max(scopeSize.y, 1e-4f));   // 화면 칸 가로/세로 — 그림은 정사각형 그대로 가운데, 남는 쪽은 바탕색
        EditorUtility.SetDirty(scopeMat);
        sr.sharedMaterial = scopeMat;
        NoShadows(sr);
        ACO_PhoenixScope scope = scopeT.gameObject.AddUdonSharpComponent<ACO_PhoenixScope>();

        // ── 유도 원 ──
        Transform ringT = new GameObject(RingName).transform;
        ringT.SetParent(scopeT, true);
        ringT.SetPositionAndRotation(eV.TransformPoint(ringCenter), eV.rotation);
        SetWorldScale(ringT, 1f);
        ringT.gameObject.AddComponent<MeshFilter>().sharedMesh = EnsureRingMesh();
        MeshRenderer rr = ringT.gameObject.AddComponent<MeshRenderer>();
        rr.sharedMaterial = EnsureMaterial(RingMatPath, "ACO/PhoenixRing");
        NoShadows(rr);
        rr.enabled = false;

        // ── 연결 ──
        scope.Entity = entity;
        scope.Airframe = v;
        scope.Module = phx;
        scope.Special = special;
        scope.ScopeRenderer = sr;
        scope.Ring = rr;
        var hide = new List<GameObject>();
        // 전방 카메라 화면 · 카메라(오브젝트째 — ACO_RearCockpit이 매 프레임 enabled를 켜도 그리지 않는다) · 지도 범례(2026-12-06 사용자 "F-14에서 지도 범례는 안보이게"). 지도는 아래 화면에 보인다
        Transform fwdScreen = rear.Find(ForwardScreenPath), fwdCam = rear.Find(ForwardCameraName), legend = rear.Find(LegendPath);
        if (fwdScreen != null) { hide.Add(fwdScreen.gameObject); }
        if (fwdCam != null) { hide.Add(fwdCam.gameObject); }
        if (legend != null) { hide.Add(legend.gameObject); }
        scope.HideWhileActive = hide.ToArray();
        scope.BellyModuleIds = bellyIds;
        scope.BellyGroup = belly.gameObject; scope.GloveGroup = glove.gameObject;
        scope.BellyPoints = bellyLp; scope.GlovePoints = gloveLp;
        scope.BellyIndicators = bellyInd; scope.GloveIndicators = gloveInd;
        scope.Range = Range; scope.MinRange = MinRange;
        scope.ConeAngle = ConeAngle; scope.FanAngle = ConeAngle; scope.CursorSpeed = CursorSpeed;
        scope.RingGreen = WithAlpha(scope.RingGreen, RingAlphaGreen); scope.RingYellow = WithAlpha(scope.RingYellow, RingAlphaYellow); scope.RingRed = WithAlpha(scope.RingRed, RingAlphaRed);
        phx.PhoenixGuide = scope;
        wsoW.PhoenixModule = phx;

        var ext = new List<UdonSharpBehaviour>(entity.ExtensionUdonBehaviours ?? new UdonSharpBehaviour[0]);
        ext.RemoveAll(x => x == null);
        if (!ext.Contains(phx)) { ext.Add(phx); }
        entity.ExtensionUdonBehaviours = ext.ToArray();
        if (entity.Dial_Functions_R != null && entity.Dial_Functions_R.Contains(phx)) { entity.Dial_Functions_R = entity.Dial_Functions_R.Where(x => x != phx).ToArray(); }
        if (entity.Dial_Functions_L != null && entity.Dial_Functions_L.Contains(phx)) { entity.Dial_Functions_L = entity.Dial_Functions_L.Where(x => x != phx).ToArray(); }

        UdonSharpEditorUtility.CopyProxyToUdon(phx);
        UdonSharpEditorUtility.CopyProxyToUdon(scope);
        UdonSharpEditorUtility.CopyProxyToUdon(wsoW);
        UdonSharpEditorUtility.CopyProxyToUdon(entity);
        ACO_SyncModeFixer.FixHierarchy(root, false);
        log.Add($"피닉스: {ModuleName}(탄 {Ammo} · 슬롯 {Slots}) · 동체 아래 {bellyUnits.Count}발 / 글러브 {gloveUnits.Count}발 · 동체 아래 특수무장 [{string.Join(",", bellyIds)}] · 전방 카메라 · 범례 숨김 {hide.Count}");
        return true;
    }

    /// 설치돼 있는가(Setup Check): F-14 프로필이 피닉스이고 무장 · 스코프 · 후방석 입력이 이어져 있다.
    public static bool Installed()
    {
        if (!ACO_F14Installer.ModelAvailable()) { return true; }
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        ACO_AirframeVariant v = asset != null ? asset.GetComponentInChildren<ACO_AirframeVariant>(true) : null;
        if (v == null || v.ProfileCount() <= ACO_F14Installer.TypeF14 || v.Profiles[ACO_F14Installer.TypeF14] == null) { return true; }
        ACO_AirframeProfile p = v.Profiles[ACO_F14Installer.TypeF14];
        ACO_DFUNC_Missile phx = asset.GetComponentsInChildren<ACO_DFUNC_Missile>(true).FirstOrDefault(m => m.name == ModuleName);
        ACO_PhoenixScope scope = asset.GetComponentInChildren<ACO_PhoenixScope>(true);
        ACO_WsoWeapon w = asset.GetComponentInChildren<ACO_WsoWeapon>(true);
        return p.RearPhoenix && !p.NoRearWeapon && phx != null && phx.RadarDesignate && phx.HeadAim && phx.PhoenixGuide == scope && scope != null
            && scope.Module == phx && scope.ScopeRenderer != null && scope.Ring != null && w != null && w.PhoenixModule == phx
            && Mathf.Approximately(scope.ConeAngle, ConeAngle) && Mathf.Approximately(scope.FanAngle, ConeAngle) && Mathf.Approximately(scope.CursorSpeed, CursorSpeed)
            && HidesForwardCamera(scope) && Mathf.Approximately(scope.RingGreen.a, RingAlphaGreen)   // 유도 원 불투명도 = 띠 폭과 같이 바뀐 값(메시는 설치 때 다시 굽는다)
            && Mathf.Approximately(phx.MaxSpeed, MidSpeed) && Mathf.Approximately(phx.Acceleration, MidAccel);   // 6-443 속도
    }

    private static Color WithAlpha(Color c, float a) { c.a = a; return c; }

    private const string ForwardScreenPath = "Screens/ForwardScreen", ForwardCameraName = "ForwardCamera", LegendPath = "Screens/rear.legend";

    /// 스코프가 끄는 것이 전방 카메라 화면 · 카메라 · 범례인가(예전 설치는 지도 · 범례를 껐다 — 지도가 들어 있으면 예전 것, 전방 카메라 화면이 빠져 있어도 예전 것).
    private static bool HidesForwardCamera(ACO_PhoenixScope scope)
    {
        GameObject[] h = scope.HideWhileActive;
        if (h == null || h.Any(g => g == null || g.name == "Map")) { return false; }
        Transform rear = scope.transform.root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == ACO_HUDBuilder.RearCockpitName);
        if (rear == null) { return true; }
        foreach (string path in new[] { ForwardScreenPath, ForwardCameraName, LegendPath })
        {
            Transform t = rear.Find(path);
            if (t != null && !h.Contains(t.gameObject)) { return false; }
        }
        return true;
    }

    /// 무장 필드만 복사(Unity 내장 m_* · U# 숨은 필드 제외 — ACO_WsoInstaller와 같은 규칙).
    private static void CopyFields(ACO_DFUNC_Missile src, ACO_DFUNC_Missile dst)
    {
        var s = new SerializedObject(src);
        var d = new SerializedObject(dst);
        SerializedProperty it = s.GetIterator();
        bool enter = true;
        while (it.Next(enter))
        {
            enter = false;
            if (it.name.StartsWith("m_") || it.name.StartsWith("_udonSharp")) { continue; }
            d.CopyFromSerializedProperty(it);
        }
        d.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Vector3 UnitCenter(Transform u, Transform eV)
    {
        Renderer[] rs = u.GetComponentsInChildren<Renderer>(true).Where(r => !(r is ParticleSystemRenderer)).ToArray();
        return rs.Length > 0 ? ACO_F35BInstaller.VertexBounds(rs, eV).center : eV.InverseTransformPoint(u.position);
    }

    private static Transform MakeLaunchPoint(Transform unit, Transform eV, int i)
    {
        var go = new GameObject(LpPrefix + i);
        go.transform.SetParent(unit, false);
        go.transform.SetPositionAndRotation(eV.TransformPoint(UnitCenter(unit, eV)), eV.rotation);
        return go.transform;
    }

    private static void SetWorldScale(Transform t, float s)
    {
        Vector3 ps = t.parent != null ? t.parent.lossyScale : Vector3.one;
        t.localScale = new Vector3(s / Mathf.Max(ps.x, 1e-6f), s / Mathf.Max(ps.y, 1e-6f), s / Mathf.Max(ps.z, 1e-6f));
    }

    private static void NoShadows(MeshRenderer r)
    {
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
    }

    private static Material EnsureMaterial(string path, string shaderName)
    {
        Shader sh = Shader.Find(shaderName);
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(sh) { name = System.IO.Path.GetFileNameWithoutExtension(path) };
            AssetDatabase.CreateAsset(m, path);
        }
        else if (m.shader != sh) { m.shader = sh; EditorUtility.SetDirty(m); }
        m.enableInstancing = true;
        return m;
    }

    /// 유도 원뿔 위 띠: 반지름 RingDistance 구면에서 극각 ConeAngle ± RingHalfWidth — 보는 방향과 수직이라 옆을 봐도 띠 폭이 그대로 보인다. uv.y = 띠 안쪽 0 → 바깥 1.
    private static Mesh EnsureRingMesh()
    {
        var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
        float a0 = (ConeAngle - RingHalfWidth) * Mathf.Deg2Rad, a1 = (ConeAngle + RingHalfWidth) * Mathf.Deg2Rad;
        for (int i = 0; i <= RingSegments; i++)
        {
            float phi = i * Mathf.PI * 2f / RingSegments;
            foreach (float a in new[] { a0, a1 })
            {
                verts.Add(new Vector3(Mathf.Sin(a) * Mathf.Cos(phi), Mathf.Sin(a) * Mathf.Sin(phi), Mathf.Cos(a)) * RingDistance);
                uvs.Add(new Vector2((float)i / RingSegments, a == a0 ? 0f : 1f));
            }
            if (i == RingSegments) { continue; }
            int b = i * 2;
            tris.AddRange(new[] { b, b + 2, b + 1, b + 1, b + 2, b + 3 });
        }
        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(RingMeshPath);
        bool create = mesh == null;
        if (create) { mesh = new Mesh { name = "ACO_PhoenixRing" }; }
        mesh.Clear();
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        if (create) { AssetDatabase.CreateAsset(mesh, RingMeshPath); }
        else { EditorUtility.SetDirty(mesh); }
        return mesh;
    }
}
