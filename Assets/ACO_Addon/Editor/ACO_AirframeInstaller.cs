using System.Collections.Generic;
using System.Linq;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using ACO;

/// 기체 형식 스위치 설치(6-343): ACO E형 프리팹(FA-18E Main_ACO) 안에 F형 부품을 더하고 ACO_AirframeVariant를 단다. 여러 번 눌러도 같은 결과.
///  - F 부품 = E 부품(동체 · 캐노피 · 조종석 · 주 착륙장치 · 앞 착륙장치 · 좌석 — 모두 자식 · 스크립트 참조 없음) 옆의 복사본 "X.F"(F 메시 · FA-18F 재질, 처음엔 꺼짐).
///    동체 · 캐노피는 E처럼 가늘게 · 볼트를 박은 F 메시(Generated/Canopy/Main_ACOThin · Canopy_ACOThin — ACO_CanopyThin.ApplyF가 만든다). 스킨 메시는 같은 뼈대.
///  - 뒷자리 좌석 모델(F 원본의 PasengerSeat)을 꺼 둔 채 넣고, 승객석(PassengerSeat)을 F 뒷자리 위치로. 승객석 오브젝트는 기체 애니메이터(Respawn 상태)가
///    매 프레임 켜 두므로 켜고 끄지 않고, 상호작용 콜라이더만 꺼 둔다(형식이 F일 때만 켠다).
///  - 기체 확장(ACO_VehicleUpgrades)의 Airframe에 잇는다(폭발 때 뒷자리 승객을 브리핑실로). 게임 진행 · Flow 연결은 Bake.
public static class ACO_AirframeInstaller
{
    public const string EPath = "Assets/Pit-bool/FA-18E Main_ACO.prefab";
    private const string FSourcePath = "Assets/Pit-bool/FA-18/prefab/FA-18F Main.prefab";
    private const string EBodyMat = "Assets/Pit-bool/FA-18/material/E/FA-18E.mat";
    private const string FBodyMat = "Assets/Pit-bool/FA-18/material/F/FA-18F.mat";
    private const string ThinDir = "Assets/ACO_Addon/Generated/Canopy";
    private const string AcoFBodyMat = "Assets/ACO_Addon/Generated/ACO_FA-18F.mat";
    // 모델 루트(E 프리팹 = 기체 아래 FA-18F, 데칼 스튜디오 미리보기 = FA-18F(preview)) 기준 경로
    private static readonly string[] Parts = { "Main.E", "Canopy.E", "cockpit.E", "MainGear", "Nosegear", "Armature/Seat" };

    [MenuItem("ACO/Airframe Variant/Install In E Prefab")]
    public static void Install()
    {
        GameObject fSrc = AssetDatabase.LoadAssetAtPath<GameObject>(FSourcePath);
        if (fSrc == null) { Debug.LogError($"[ACO] 기체 형식: F 원본이 없습니다: {FSourcePath}"); return; }
        // 가늘게 만든 F 메시를 매번 다시 만든다(캐노피 프레임 값을 고친 뒤 다시 설치하면 F도 따라가게)
        {
            GameObject tmp = Object.Instantiate(fSrc);
            tmp.hideFlags = HideFlags.HideAndDontSave;
            try { ACO_CanopyThin.ApplyF(tmp); } finally { Object.DestroyImmediate(tmp); }
        }
        Mesh mainF = AssetDatabase.LoadAssetAtPath<Mesh>($"{ThinDir}/Main_ACOThin.asset");
        Mesh canopyF = AssetDatabase.LoadAssetAtPath<Mesh>($"{ThinDir}/Canopy_ACOThin.asset");
        Material eMat = AssetDatabase.LoadAssetAtPath<Material>(EBodyMat), fMat = FBodyMaterial(eMat);

        GameObject root = PrefabUtility.LoadPrefabContents(EPath);
        GameObject f = Object.Instantiate(fSrc);
        f.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            var entity = root.GetComponentInChildren<SaccFlightAndVehicles.SaccEntity>(true);
            var fEntity = f.GetComponentInChildren<SaccFlightAndVehicles.SaccEntity>(true);
            if (entity == null || fEntity == null) { Debug.LogError("[ACO] 기체 형식: SaccEntity를 찾지 못했습니다."); return; }
            Transform eRoot = entity.transform, fRoot = fEntity.transform;
            var eObjs = new List<GameObject>();
            var fObjs = new List<GameObject>();
            CopyFParts(eRoot.Find("FA-18F"), fRoot.Find("FA-18F"), mainF, canopyF, eMat, fMat, eObjs, fObjs, true);
            // 승객석: F 뒷자리 위치. 오브젝트는 켜 둔다(기체 애니메이터의 Respawn 상태가 어차피 켠다) — 상호작용 콜라이더만 꺼 두고 형식이 F일 때 켠다
            Transform ps = eRoot.Find("PassengerSeat"), psF = fRoot.Find("PassengerSeat");
            Collider psCol = null;
            if (ps != null && psF != null)
            {
                ps.localPosition = psF.localPosition; ps.localRotation = psF.localRotation; ps.gameObject.SetActive(true);
                psCol = ps.GetComponent<Collider>();
                if (psCol != null) { psCol.enabled = false; }
            }
            // 스위치
            Transform holder = eRoot.Find("ACO_Airframe");
            if (holder == null) { holder = new GameObject("ACO_Airframe").transform; holder.SetParent(eRoot, false); }
            ACO_AirframeVariant v = holder.GetComponent<ACO_AirframeVariant>();
            if (v == null) { v = holder.gameObject.AddUdonSharpComponent<ACO_AirframeVariant>(); }
            v.Entity = entity;
            // 뒷좌석 화면(6-346): F형 부품 묶음에 넣는다(E형이면 통째로 꺼짐). 앞좌석 지도는 조종석에서만 켠다
            GameObject rearScreens = ACO_HUDBuilder.BuildRearCockpit(eRoot, entity, root.GetComponentInChildren<SaccFlightAndVehicles.SaccAirVehicle>(true), v);
            rearScreens.SetActive(false);
            fObjs.Add(rearScreens);
            foreach (ACO_CockpitMap m in root.GetComponentsInChildren<ACO_CockpitMap>(true))
            {
                if (!m.transform.IsChildOf(rearScreens.transform)) { m.SeatFilter = ACO_CockpitMap.SEAT_PILOT; }
            }
            EnsureProfiles(root, v, eObjs.ToArray(), fObjs.ToArray());
            v.PassengerSeat = ps != null ? ps.gameObject : null;
            v.PassengerCollider = psCol;
            foreach (ACO_VehicleUpgrades up in root.GetComponentsInChildren<ACO_VehicleUpgrades>(true)) { up.Airframe = v; }
            UnifyNavLights(eRoot);   // 위치등 · 섬광등 모양을 SSY F-14 원본(SAV star)으로 통일(6-419)
            ACO_WsoInstaller.Ensure(root);   // 후방석 미사일(6-362) — 뒷좌석 화면을 다시 만들었으니 입력도 다시 단다
            PrefabUtility.SaveAsPrefabAsset(root, EPath);
            Debug.Log($"[ACO] 기체 형식 스위치를 E형 프리팹에 넣었습니다: F 부품 {fObjs.Count}개(동체 · 캐노피 · 조종석 · 착륙장치 · 좌석 · 뒷자리 좌석 · 뒷좌석 화면), 승객석 F 위치. Bake 하세요.");
        }
        finally
        {
            Object.DestroyImmediate(f);
            PrefabUtility.UnloadPrefabContents(root);
        }
        AssetDatabase.SaveAssets();
        // 도장(6-367)이 설치돼 있었으면 다시 굽는다 — F 몸통 · 캐노피 메시를 방금 새로 넣어 마스크가 빠졌다
        GameObject installed = AssetDatabase.LoadAssetAtPath<GameObject>(EPath);
        if (installed != null && installed.GetComponentInChildren<ACO_VehiclePaint>(true) != null) { ACO_PaintInstaller.Install(); }
        // 뒷좌석 화면을 새로 만들었다 — F-14(6-411) 앵커가 옛 화면을 가리키므로 다시 설치
        if (ACO_F14Installer.ModelAvailable() && ACO_F14Installer.HasProfile()) { ACO_F14Installer.Install(); }
    }

    // 위치등 · 충돌방지 섬광 모양 통일(6-419 — 사용자 "위치등 텍스쳐가 저게 아니었던 것 같은데 / 다른 기체 파티클도 통일"): Pit-bool E는 Default-Particle(둥근 번짐) 크기 1 · 2,
    // SSY F-14 원본은 SAV star(별 빛살) 크기 2 · 4. 모든 형식이 같은 공용 등을 쓰므로 재질 · 크기만 SSY 값으로 맞춘다(자리 · 색 · 시간은 그대로)
    public const string StarMat = "Assets/SaccFlightAndVehicles/AssetFiles/SF-1/Materials/star.mat";
    public const float NavLightSize = 2f, NavFlashSize = 4f;
    private static readonly string[] NavLightPaths = { "NavLightL", "NavLightR", "NavLightL (1)", "NavLightR (1)", "NavLightFlashing" };

    public static void UnifyNavLights(Transform eRoot)
    {
        Material star = AssetDatabase.LoadAssetAtPath<Material>(StarMat);
        if (star == null) { Debug.LogWarning($"[ACO] 위치등 재질이 없습니다: {StarMat}"); return; }
        Transform fx = eRoot.Find("EffectsController/AttachedEffects");
        if (fx == null) { Debug.LogWarning("[ACO] EffectsController/AttachedEffects를 찾지 못했습니다"); return; }
        foreach (string n in NavLightPaths)
        {
            Transform t = fx.Find(n);
            ParticleSystem ps = t != null ? t.GetComponent<ParticleSystem>() : null;
            if (ps == null) { continue; }
            ParticleSystem.MainModule m = ps.main;
            m.startSize = n == "NavLightFlashing" ? NavFlashSize : NavLightSize;
            ParticleSystemRenderer r = t.GetComponent<ParticleSystemRenderer>();
            if (r != null) { r.sharedMaterial = star; }
        }
    }

    /// Setup Check: 공용 위치등 · 섬광등이 star 재질 · 통일 크기인가(6-419)
    public static bool NavLightsUnified()
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(EPath);
        Material star = AssetDatabase.LoadAssetAtPath<Material>(StarMat);
        if (asset == null || star == null) { return true; }
        var entity = asset.GetComponentInChildren<SaccFlightAndVehicles.SaccEntity>(true);
        Transform fx = entity != null ? entity.transform.Find("EffectsController/AttachedEffects") : null;
        if (fx == null) { return true; }
        foreach (string n in NavLightPaths)
        {
            Transform t = fx.Find(n);
            if (t == null) { continue; }
            ParticleSystemRenderer r = t.GetComponent<ParticleSystemRenderer>();
            ParticleSystem ps = t.GetComponent<ParticleSystem>();
            if (r == null || ps == null) { continue; }
            float want = n == "NavLightFlashing" ? NavFlashSize : NavLightSize;
            if (r.sharedMaterial != star || Mathf.Abs(ps.main.startSize.constant - want) > 0.01f) { return false; }
        }
        return true;
    }

    /// 기체 형식 N종 틀(6-373): 스위치 아래 Profile_E · Profile_F(ACO_AirframeProfile)를 만들거나 다시 맞추고 부품 묶음을 넣는다. 옛 EObjects · FObjects는 비운다.
    /// eObjs · fObjs가 null이면 지금 묶음(프로필 또는 옛 배열)을 그대로 옮긴다. E · F는 원래 SAV 값을 쓴다(InheritSav). 여러 번 불러도 같은 결과.
    public static void EnsureProfiles(GameObject root, ACO_AirframeVariant v, GameObject[] eObjs, GameObject[] fObjs)
    {
        if (eObjs == null) { eObjs = v.ObjectsOf(ACO_AirframeVariant.TYPE_E) ?? new GameObject[0]; }
        if (fObjs == null) { fObjs = v.ObjectsOf(ACO_AirframeVariant.TYPE_F) ?? new GameObject[0]; }
        var sav = root.GetComponentInChildren<SaccFlightAndVehicles.SaccAirVehicle>(true);
        ACO_AirframeProfile pe = EnsureProfile(v.transform, "Profile_E", ACO_AirframeVariant.TYPE_E, "flow.airframe.e", "F/A-18E", "flow.btn.airframe.e", "1-SEAT", false, eObjs, sav, 1f, 1f);
        ACO_AirframeProfile pf = EnsureProfile(v.transform, "Profile_F", ACO_AirframeVariant.TYPE_F, "flow.airframe.f", "F/A-18F", "flow.btn.airframe.f", "2-SEAT", true, fObjs, sav, FThrustMul, FManeuverMul);
        // 이미 더 많은 형식(2단계 F-35B 등)이 있으면 뒤쪽은 그대로 둔다
        // 기종 탭 균형(2026-11-28 승인): F는 둔한 대신 단단하다 — 체력 E × 1.2(설치할 때마다 맞춘다). E · F는 무료
        if (pe.FullHealth > 0f) { pf.FullHealth = pe.FullHealth * FHealthMul; }
        pe.Price = 0; pe.UnlockId = ""; pf.Price = 0; pf.UnlockId = "";
        UdonSharpEditorUtility.CopyProxyToUdon(pe);
        UdonSharpEditorUtility.CopyProxyToUdon(pf);
        var list = new List<ACO_AirframeProfile> { pe, pf };
        if (v.Profiles != null) { for (int i = 2; i < v.Profiles.Length; i++) { if (v.Profiles[i] != null) { list.Add(v.Profiles[i]); } } }
        v.Profiles = list.ToArray();
        if (v.SharedParts == null) { v.SharedParts = new Transform[0]; }
        v.EObjects = new GameObject[0];
        v.FObjects = new GameObject[0];
        v.AirVehicle = root.GetComponentInChildren<SaccFlightAndVehicles.SaccAirVehicle>(true);
        v.Upgrades = root.GetComponentInChildren<ACO_VehicleUpgrades>(true);
        UdonSharpEditorUtility.CopyProxyToUdon(v);
    }

    // F형(2인승 — 뒷자리 화력의 대가, 2026-11-27 사용자 "기동성이랑 추력을 약간 낮추자"): E 값에 곱한다(처음 프로필로 옮길 때 한 번)
    public const float FThrustMul = 0.95f;     // 추력
    public const float FManeuverMul = 0.93f;   // 피치 · 요 · 롤 세기
    public const float FHealthMul = 1.2f;      // 체력(2026-11-28 기종 탭 — 둔한 대신 단단하게)

    /// 기종 탭 카드 특성란(2026-11-28): 형식 번호별 특성 키 · 글자 · 종류(0 기능, 1 장점, 2 단점). F-35B 설치 도구도 E · F 프로필에 다시 부른다.
    public static void ApplyTraits(ACO_AirframeProfile p, int id)
    {
        if (p == null) { return; }
        if (id == 1)
        {
            p.TraitKeys = new[] { "shop.aircraft.trait.rearseat", "shop.aircraft.trait.thickarmor", "shop.aircraft.trait.sluggish" };
            p.TraitFallbacks = new[] { "REAR-SEAT WEAPONS", "THICK ARMOR", "SLUGGISH HANDLING" };
            p.TraitKinds = new[] { 1, 1, 2 };
            p.TraitHelp = new[] { ACO_Shop.HELP_WSO, -1, -1 };   // 후방석 무장 줄 '?' = 후방석 미사일 도움말(6-435)
        }
        else if (id == 3)
        {
            // F-14(6-411): 후방석 장거리 미사일(피닉스 6-415 — 6-435에서 '2인승' 대신, '?' = 피닉스 도움말), 빠른 가속 · 높은 최고 속도, 둔한 기동
            p.TraitKeys = new[] { "shop.aircraft.trait.rearlrm", "shop.aircraft.trait.fastaccel", "shop.aircraft.trait.sluggish" };
            p.TraitFallbacks = new[] { "REAR-SEAT PHOENIX", "FAST ACCELERATION · HIGH TOP SPEED", "SLUGGISH HANDLING" };
            p.TraitKinds = new[] { 1, 1, 2 };
            p.TraitHelp = new[] { ACO_Shop.HELP_PHOENIX, -1, -1 };
        }
        else if (id == 2)
        {
            p.TraitKeys = new[] { "shop.aircraft.trait.vtol", "shop.aircraft.trait.agile", "shop.aircraft.trait.thinarmor" };
            p.TraitFallbacks = new[] { "VTOL", "AGILE HANDLING", "THIN ARMOR" };
            p.TraitKinds = new[] { 1, 1, 2 };
            p.TraitHelp = new[] { ACO_Shop.HELP_STOVL, -1, -1 };   // 수직 이착륙 줄 '?' = 저속 모드 도움말(2026-11-29)
        }
        else
        {
            p.TraitKeys = new[] { "shop.aircraft.trait.standard", "shop.aircraft.trait.balanced" };
            p.TraitFallbacks = new[] { "STANDARD AIRFRAME", "BALANCED PERFORMANCE" };
            p.TraitKinds = new[] { 0, 1 };
            p.TraitHelp = new[] { -1, -1 };
        }
    }

    // 대지 카메라 화면(SAV AtGScreen · AtGCam): ACO에는 이 카메라를 쓰는 대지 무장이 없다(2026-12-06 사용자 "sav카메라쓰는 대지무기는 안쓰니까 삭제해도돼" — E · F · F-35B · F-14 모두)
    private static readonly string[] AtGNames = { "AtGScreen", "AtGCam" };

    /// E 프리팹에 대지 카메라 화면이 남았는가(Setup Check).
    public static bool HasAtG()
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(EPath);
        return asset != null && asset.GetComponentsInChildren<Transform>(true).Any(t => AtGNames.Contains(t.name));
    }

    /// 대지 카메라 화면 · 카메라를 지우고 공용 부품 · 앵커 목록에서 뺀다(여러 번 불러도 같은 결과). 지운 개수.
    public static int RemoveAtG(GameObject root)
    {
        int n = 0;
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true).Where(x => AtGNames.Contains(x.name)).ToArray())
        {
            if (t == null) { continue; }   // 부모째 지워진 것
            Object.DestroyImmediate(t.gameObject);
            n++;
        }
        ACO_AirframeVariant v = root.GetComponentInChildren<ACO_AirframeVariant>(true);
        if (v != null) { PruneSharedParts(v); }
        return n;
    }

    /// 사라진 공용 부품을 목록에서 빼고, 모든 형식의 앵커 배열을 같은 순서로 줄인다(빠진 자리의 앵커 오브젝트도 지운다).
    public static void PruneSharedParts(ACO_AirframeVariant v)
    {
        Transform[] sp = v.SharedParts ?? new Transform[0];
        List<int> keep = Enumerable.Range(0, sp.Length).Where(i => sp[i] != null).ToList();
        if (keep.Count == sp.Length) { return; }
        foreach (ACO_AirframeProfile p in v.Profiles ?? new ACO_AirframeProfile[0])
        {
            if (p == null || p.Anchors == null || p.Anchors.Length != sp.Length) { continue; }
            for (int i = 0; i < sp.Length; i++) { if (!keep.Contains(i) && p.Anchors[i] != null) { Object.DestroyImmediate(p.Anchors[i].gameObject); } }
            p.Anchors = keep.Select(i => p.Anchors[i]).ToArray();
            UdonSharpEditorUtility.CopyProxyToUdon(p);
        }
        v.SharedParts = keep.Select(i => sp[i]).ToArray();
        UdonSharpEditorUtility.CopyProxyToUdon(v);
    }

    [MenuItem("ACO/Airframe Variant/Remove AtG Screen")]
    public static void RemoveAtGFromPrefab()
    {
        if (EditorApplication.isPlaying) { Debug.LogError("[ACO] 대지 카메라 화면: 플레이 중에는 고치지 않습니다."); return; }
        GameObject root = PrefabUtility.LoadPrefabContents(EPath);
        int n;
        try
        {
            n = RemoveAtG(root);
            if (n > 0) { PrefabUtility.SaveAsPrefabAsset(root, EPath); }
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        Debug.Log($"[ACO] 대지 카메라 화면(AtGScreen · AtGCam) {n}개를 E 프리팹에서 지웠습니다.");
    }

    /// 형식 p의 공용 부품 · 앵커를 넣는다(6-411): 다른 형식이 앵커를 둔 부품은 목록에 남기고, 모든 형식의 앵커 배열을 새 목록 순서로 다시 맞춘다
    /// (앵커가 하나도 없던 형식 — E · F — 는 빈 배열 그대로). parts는 p의 부품(부모가 자식보다 앞 — 형식 전환 때 그 순서로 옮긴다).
    public static void SetProfileAnchors(ACO_AirframeVariant v, ACO_AirframeProfile p, List<Transform> parts, Dictionary<Transform, Transform> anchorFor)
    {
        Transform[] old = v.SharedParts ?? new Transform[0];
        var others = new List<(ACO_AirframeProfile q, Dictionary<Transform, Transform> map)>();
        foreach (ACO_AirframeProfile q in v.Profiles ?? new ACO_AirframeProfile[0])
        {
            if (q == null || q == p) { continue; }
            var map = new Dictionary<Transform, Transform>();
            if (q.Anchors != null && q.Anchors.Length == old.Length)
            {
                for (int i = 0; i < old.Length; i++) { if (old[i] != null && q.Anchors[i] != null) { map[old[i]] = q.Anchors[i]; } }
            }
            others.Add((q, map));
        }
        var list = new List<Transform>(parts.Where(t => t != null).Distinct());
        foreach (Transform t in old) { if (t != null && !list.Contains(t) && others.Any(o => o.map.ContainsKey(t))) { list.Add(t); } }
        v.SharedParts = list.ToArray();
        p.Anchors = list.Select(t => anchorFor.TryGetValue(t, out Transform a) ? a : null).ToArray();
        foreach (var o in others)
        {
            o.q.Anchors = o.map.Count == 0 ? new Transform[0] : list.Select(t => o.map.TryGetValue(t, out Transform a) ? a : null).ToArray();
            UdonSharpEditorUtility.CopyProxyToUdon(o.q);
        }
    }

    private static ACO_AirframeProfile EnsureProfile(Transform holder, string objName, byte id, string nameKey, string nameFb, string seatKey, string seatFb, bool twoSeat, GameObject[] objs,
        SaccFlightAndVehicles.SaccAirVehicle sav, float thrustMul, float maneuverMul)
    {
        Transform t = holder.Find(objName);
        if (t == null) { t = new GameObject(objName).transform; t.SetParent(holder, false); }
        ACO_AirframeProfile p = t.GetComponent<ACO_AirframeProfile>();
        if (p == null) { p = t.gameObject.AddUdonSharpComponent<ACO_AirframeProfile>(); }
        p.TypeId = id;
        p.NameKey = nameKey; p.NameFallback = nameFb;
        p.SeatKey = seatKey; p.SeatFallback = seatFb;
        p.TraitKey = nameKey + ".trait"; p.TraitFallback = id == 1 ? "REAR-SEAT WEAPONS · SLOW BUT THICK ARMOR" : "STANDARD";   // 기체 선택 창 특징(6-375)
        ApplyTraits(p, id);
        p.TwoSeat = twoSeat;
        p.Objects = objs;
        if (p.Anchors == null) { p.Anchors = new Transform[0]; }
        // 성능 값도 프로필에(2026-11-27 사용자 — E · F도 F-35B처럼): 아직 SAV 값을 물려받는 중이면 지금 SAV(E 프리팹) 값을 한 번 옮긴다.
        // 이미 옮겼으면 그대로(프로필에서 맞춘 값을 덮어쓰지 않는다). 이후 E 성능은 SAV가 아니라 이 프로필에서 고친다(Setup Check가 차이를 알린다)
        if (p.InheritSav && sav != null)
        {
            FillPerfFromSav(p, sav, thrustMul, maneuverMul);
            p.InheritSav = false;
        }
        UdonSharpEditorUtility.CopyProxyToUdon(p);
        return p;
    }

    /// SAV 프리팹 값(시작값 — 런타임에 SAV가 계산하는 Full… · …Start와 같은 것)을 프로필 성능 칸에. 관성은 건드리지 않는다(SAV가 시작할 때 E 충돌체로 정해 두고 모든 형식이 같이 쓴다).
    public static void FillPerfFromSav(ACO_AirframeProfile p, SaccFlightAndVehicles.SaccAirVehicle s, float thrustMul, float maneuverMul)
    {
        p.ThrottleStrength = s.ThrottleStrength * thrustMul; p.AfterburnerThrustMulti = s.AfterburnerThrustMulti;
        p.AccelerationResponse = s.AccelerationResponse; p.EngineSpoolDownSpeedMulti = s.EngineSpoolDownSpeedMulti;
        p.PitchStrength = s.PitchStrength * maneuverMul; p.YawStrength = s.YawStrength * maneuverMul; p.RollStrength = s.RollStrength * maneuverMul;
        p.PitchThrustVecMulti = s.PitchThrustVecMulti; p.YawThrustVecMulti = s.YawThrustVecMulti; p.RollThrustVecMulti = s.RollThrustVecMulti;
        p.Lift = s.Lift; p.MaxLift = s.MaxLift; p.VelLift = s.VelLift; p.VelLiftMax = s.VelLiftMax; p.AirFriction = s.AirFriction; p.MaxGs = s.MaxGs;
        p.FullHealth = s.Health; p.FullFuel = s.Fuel; p.FuelConsumption = s.FuelConsumption;
        p.VTOLEnabled = s.VTOLOnly; p.VTOLAllowAfterburner = s.VTOLAllowAfterburner;
        p.VTOLThrottleStrengthMulti = s.VTOLThrottleStrengthMulti;
        p.VTOLPitchThrustVecMulti = s.VTOLPitchThrustVecMulti; p.VTOLYawThrustVecMulti = s.VTOLYawThrustVecMulti; p.VTOLRollThrustVecMulti = s.VTOLRollThrustVecMulti;
        p.VTOLMaxAngle = s.VTOLMaxAngle; p.VTOLLoseControlSpeed = s.VTOLLoseControlSpeed;
        p.HasInertia = false;
    }

    /// 아직 SAV 값을 물려받는(InheritSav) 프로필 수(Setup Check).
    public static int InheritingProfiles()
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(EPath);
        ACO_AirframeVariant v = asset != null ? asset.GetComponentInChildren<ACO_AirframeVariant>(true) : null;
        if (v == null || v.Profiles == null) { return 0; }
        int n = 0;
        foreach (ACO_AirframeProfile p in v.Profiles) { if (p != null && p.InheritSav) { n++; } }
        return n;
    }

    /// Setup Check 경고: E 프로필 성능이 SAV 프리팹 값과 다르다(SAV를 직접 고쳤다면 형식을 바꿀 때 프로필 값으로 덮인다 — 프로필에서 고쳐야 한다).
    public static List<string> PerfDriftWarnings()
    {
        var w = new List<string>();
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(EPath);
        ACO_AirframeVariant v = asset != null ? asset.GetComponentInChildren<ACO_AirframeVariant>(true) : null;
        var s = asset != null ? asset.GetComponentInChildren<SaccFlightAndVehicles.SaccAirVehicle>(true) : null;
        ACO_AirframeProfile pe = v != null ? v.ProfileAt(ACO_AirframeVariant.TYPE_E) : null;
        if (pe == null || s == null || pe.InheritSav) { return w; }
        float[] a = pe.PerfArray();
        // ACO_AirframeProfile.PerfArray와 같은 순서(FillPerfFromSav와 같은 값)
        float[] b = { s.ThrottleStrength, s.AfterburnerThrustMulti, s.AccelerationResponse, s.EngineSpoolDownSpeedMulti, s.PitchStrength, s.YawStrength, s.RollStrength,
            s.PitchThrustVecMulti, s.YawThrustVecMulti, s.RollThrustVecMulti, s.Lift, s.MaxLift, s.VelLift, s.VelLiftMax, s.AirFriction, s.MaxGs,
            s.Health, s.Fuel, s.FuelConsumption, s.VTOLThrottleStrengthMulti, s.VTOLPitchThrustVecMulti, s.VTOLYawThrustVecMulti, s.VTOLRollThrustVecMulti,
            s.VTOLMaxAngle, s.VTOLLoseControlSpeed, s.VTOLOnly ? 1f : 0f, s.VTOLAllowAfterburner ? 1f : 0f };
        string[] names = { "ThrottleStrength", "AfterburnerThrustMulti", "AccelerationResponse", "EngineSpoolDownSpeedMulti", "PitchStrength", "YawStrength", "RollStrength", "PitchThrustVecMulti", "YawThrustVecMulti", "RollThrustVecMulti", "Lift", "MaxLift", "VelLift", "VelLiftMax", "AirFriction", "MaxGs", "Health", "Fuel", "FuelConsumption", "VTOLThrottleStrengthMulti", "VTOLPitchThrustVecMulti", "VTOLYawThrustVecMulti", "VTOLRollThrustVecMulti", "VTOLMaxAngle", "VTOLLoseControlSpeed", "VTOL", "VTOLAllowAfterburner" };
        for (int i = 0; i < a.Length && i < b.Length; i++)
        {
            if (Mathf.Abs(a[i] - b[i]) > Mathf.Max(1e-6f, Mathf.Abs(b[i]) * 1e-4f)) { w.Add($"E 프로필 {names[i]} {a[i]} ≠ SAV {b[i]}"); }
        }
        return w;
    }

    /// E 프리팹의 기체 형식 스위치가 프로필(6-373)로 옮겨졌는가(Setup Check). 스위치가 없으면 해당 없음(true).
    public static bool ProfilesInstalled()
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(EPath);
        if (asset == null) { return true; }
        ACO_AirframeVariant v = asset.GetComponentInChildren<ACO_AirframeVariant>(true);
        if (v == null) { return true; }
        return v.ProfileCount() >= 2 && v.Upgrades != null && v.AirVehicle != null;
    }

    /// E 프리팹의 기체 형식 스위치를 프로필로 옮긴다(부품 묶음 그대로 — 겉으로 바뀌는 것 없음). 여러 번 눌러도 같은 결과.
    [MenuItem("ACO/Airframe Variant/Migrate To Profiles")]
    public static void MigrateToProfiles()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(EPath);
        try
        {
            ACO_AirframeVariant v = root.GetComponentInChildren<ACO_AirframeVariant>(true);
            if (v == null) { Debug.LogError("[ACO] 기체 형식 프로필: 스위치가 없습니다 — 먼저 기체 형식 설치(Install In E Prefab)."); return; }
            EnsureProfiles(root, v, null, null);
            PrefabUtility.SaveAsPrefabAsset(root, EPath);
            Debug.Log($"[ACO] 기체 형식을 프로필 {v.Profiles.Length}개로 옮겼습니다(E 부품 {v.Profiles[0].Objects.Length}개 · F 부품 {v.Profiles[1].Objects.Length}개). Bake 하세요.");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        AssetDatabase.SaveAssets();
    }

    /// 프로필 검사 문구(Setup Check — 빈 목록이면 이상 없음): 개수 · 번호 · 빈 묶음 · 겹친 부품 · 앵커 길이 · 성능 값.
    public static List<string> ProfileProblems()
    {
        var problems = new List<string>();
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(EPath);
        ACO_AirframeVariant v = asset != null ? asset.GetComponentInChildren<ACO_AirframeVariant>(true) : null;
        if (v == null || v.ProfileCount() == 0) { return problems; }

        int parts = v.SharedParts != null ? v.SharedParts.Length : 0;
        for (int i = 0; i < v.Profiles.Length; i++)
        {
            ACO_AirframeProfile p = v.Profiles[i];
            if (p == null) { problems.Add($"{i}번 프로필이 비어 있습니다."); continue; }
            if (p.TypeId != i) { problems.Add($"{p.name}: 형식 번호 {p.TypeId} ≠ 순서 {i}."); }
            if (p.Objects == null || p.Objects.Length == 0) { problems.Add($"{p.name}: 켜는 부품이 없습니다."); }
            else
            {
                foreach (GameObject g in p.Objects)
                {
                    if (g == null) { problems.Add($"{p.name}: 부품 목록에 빈칸이 있습니다."); continue; }
                    // 여러 형식이 함께 쓰는 부품(E · F의 충돌체 · 파일런 등)은 괜찮다(6-374)
                }
            }
            int anchors = p.Anchors != null ? p.Anchors.Length : 0;
            if (anchors != 0 && anchors != parts) { problems.Add($"{p.name}: 앵커 {anchors}개 ≠ 공용 부품 {parts}개."); }
            if (!p.InheritSav)
            {
                if (p.ThrottleStrength <= 0f || p.FullHealth <= 0f || p.FullFuel <= 0f) { problems.Add($"{p.name}: 추력 · 체력 · 연료 값이 0입니다."); }
                if (p.HasInertia && p.InertiaTensor.sqrMagnitude <= 0f) { problems.Add($"{p.name}: 관성이 0입니다."); }
            }
        }
        return problems;
    }

    /// 뒷좌석 화면만 다시 만든다(6-363 전방 카메라 등 — 기체 형식 전체 설치 없이). F형 부품 목록의 옛 화면을 새 것으로 바꾸고 후방석 미사일 입력도 다시 단다.
    [MenuItem("ACO/Airframe Variant/Rebuild Rear Cockpit In E Prefab")]
    public static void RebuildRearCockpit()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(EPath);
        try
        {
            var entity = root.GetComponentInChildren<SaccFlightAndVehicles.SaccEntity>(true);
            ACO_AirframeVariant v = root.GetComponentInChildren<ACO_AirframeVariant>(true);
            if (entity == null || v == null) { Debug.LogError("[ACO] 뒷좌석 화면: 기체 형식 스위치가 없습니다 — 먼저 기체 형식 설치(Install In E Prefab)."); return; }
            GameObject rear = ACO_HUDBuilder.BuildRearCockpit(entity.transform, entity, root.GetComponentInChildren<SaccFlightAndVehicles.SaccAirVehicle>(true), v);
            rear.SetActive(false);
            var fObjs = new List<GameObject>();
            GameObject[] oldF = v.ObjectsOf(ACO_AirframeVariant.TYPE_F);
            if (oldF != null) { foreach (GameObject g in oldF) { if (g != null && g != rear) { fObjs.Add(g); } } }   // 지운 옛 화면은 빈칸이 된다
            fObjs.Add(rear);
            ACO_AirframeProfile pf = v.ProfileAt(ACO_AirframeVariant.TYPE_F);
            if (pf != null) { pf.Objects = fObjs.ToArray(); UdonSharpEditorUtility.CopyProxyToUdon(pf); }
            else { v.FObjects = fObjs.ToArray(); }
            UdonSharpEditorUtility.CopyProxyToUdon(v);
            ACO_WsoInstaller.Ensure(root);
            PrefabUtility.SaveAsPrefabAsset(root, EPath);
            Debug.Log("[ACO] 뒷좌석 화면을 E형 프리팹에 다시 만들었습니다(지도 · RWR · 미션 · 조종사 · 전방 카메라 · 후방석 미사일 입력). Bake 하세요.");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        AssetDatabase.SaveAssets();
        // F-14(6-411)는 뒷좌석 화면 조각을 앵커로 옮긴다 — 화면을 새로 만들었으니 다시 설치(설치돼 있을 때만)
        if (ACO_F14Installer.ModelAvailable() && ACO_F14Installer.HasProfile()) { ACO_F14Installer.Install(); }
    }

    /// 뒷좌석 화면에 전방 카메라(6-363)가 있고 설정(깊이 · 거리 · 레이어)이 지금 것인가(Setup Check). 기체 형식이 없으면 해당 없음(true).
    public static bool RearCockpitCurrent()
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(EPath);
        if (asset == null) { return true; }
        ACO_RearCockpit rc = asset.GetComponentInChildren<ACO_RearCockpit>(true);
        if (rc == null) { return true; }
        Camera cam = rc.ForwardCamera;   // 예전 화면(위 비행 정보 글자)에는 전방 카메라가 없다
        if (cam == null) { return false; }
        // 글자 고정 크기(2026-12-03 — 예전 판은 자동 크기 맞춤이라 숫자가 바뀔 때마다 글자가 커졌다 작아졌다)
        foreach (TMPro.TMP_Text t in rc.GetComponentsInChildren<TMPro.TMP_Text>(true)) { if (t.enableAutoSizing) { return false; } }
        RenderTexture rt = cam.targetTexture;
        return rt != null && rt.depth >= ACO_HUDBuilder.RearCamDepthBits   // DX11은 24를 32로 보고한다
            && Mathf.Approximately(cam.nearClipPlane, ACO_HUDBuilder.RearCamNear) && Mathf.Approximately(cam.farClipPlane, ACO_HUDBuilder.RearCamFar)
            && cam.cullingMask == ACO_HUDBuilder.RearCamCullingMask;
    }

    /// 씬의 F형 변형 기체(예전 3 · 4번기)를 E형 프리팹으로 되돌린다(계층 이름으로 맞춤 — 참조 · 덮어쓰기 그대로). 형식은 스위치로 고른다.
    [MenuItem("ACO/Airframe Variant/Revert Scene F Variants To E")]
    public static int RevertSceneVariants()
    {
        GameObject eAsset = AssetDatabase.LoadAssetAtPath<GameObject>(EPath);
        var settings = new PrefabReplacingSettings { logInfo = false, objectMatchMode = ObjectMatchMode.ByHierarchy, prefabOverridesOptions = PrefabOverridesOptions.KeepAllPossibleOverrides };
        int n = 0;
        foreach (GameObject go in Object.FindObjectsOfType<GameObject>(true))
        {
            if (!PrefabUtility.IsAnyPrefabInstanceRoot(go)) { continue; }
            if (PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go) != ACO_FVariantBuilder.VariantPath) { continue; }
            PrefabUtility.ReplacePrefabAssetOfPrefabInstance(go, eAsset, settings, InteractionMode.UserAction);
            go.name = go.name.Replace("FA-18F", "FA-18E");
            n++;
        }
        if (n > 0) { UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene()); }
        Debug.Log($"[ACO] 기체 형식: 씬의 F형 변형 {n}대를 E형 프리팹으로 되돌렸습니다(형식은 로스터 스위치로).");
        return n;
    }

    /// 스킨 메시의 컬링 범위(뿌리 뼈 기준)를 지금 자세로 구운 정점 전체 + 원래 범위를 감싸게 넓힌다(여유 5cm).
    private static void FitSkinnedBounds(SkinnedMeshRenderer smr)
    {
        if (smr.sharedMesh == null || smr.rootBone == null) { return; }
        var baked = new Mesh();
        smr.BakeMesh(baked, true);
        Vector3[] v = baked.vertices;
        Object.DestroyImmediate(baked);
        if (v.Length == 0) { return; }
        Matrix4x4 toWorld = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
        Transform rb = smr.rootBone;
        Bounds b = smr.localBounds;
        foreach (Vector3 p in v) { b.Encapsulate(rb.InverseTransformPoint(toWorld.MultiplyPoint3x4(p))); }
        b.Expand(0.1f);
        smr.localBounds = b;
    }

    /// E 모델 루트(eModel) 안의 E 부품 옆에 F 복사본 "X.F"(F 메시 · F 재질, 꺼 둠)와 뒷자리 좌석 모델을 만든다(이미 있으면 다시 맞춘다).
    /// fModel = F 원본 모델 루트. eObjs · fObjs에 켜고 끌 묶음을 넣는다. fitBounds = 컬링 범위를 실제 메시에 맞춘다(뒷좌석에서 보일 때).
    private static void CopyFParts(Transform eModel, Transform fModel, Mesh mainF, Mesh canopyF, Material eMat, Material fMat, List<GameObject> eObjs, List<GameObject> fObjs, bool fitBounds)
    {
        if (eModel == null || fModel == null) { Debug.LogError("[ACO] 기체 형식: 모델 루트를 찾지 못했습니다."); return; }
        foreach (string path in Parts)
        {
            Transform te = eModel.Find(path), tf = fModel.Find(path);
            if (te == null || tf == null) { Debug.LogWarning($"[ACO] 기체 형식: 부품을 찾지 못했습니다: {eModel.name}/{path}"); continue; }
            string fName = te.name.Replace(".E", "") + ".F";
            Transform copy = te.parent.Find(fName);
            if (copy == null)
            {
                copy = Object.Instantiate(te.gameObject, te.parent, false).transform;
                copy.name = fName;
                copy.SetSiblingIndex(te.GetSiblingIndex() + 1);
                Undo.RegisterCreatedObjectUndo(copy.gameObject, "ACO airframe F part");
            }
            copy.localPosition = te.localPosition; copy.localRotation = te.localRotation; copy.localScale = te.localScale;
            Mesh fm = te.name == "Main.E" ? mainF : te.name == "Canopy.E" ? canopyF : MeshOf(tf);
            Renderer rc = copy.GetComponent<Renderer>();
            if (rc is SkinnedMeshRenderer smr)
            {
                smr.sharedMesh = fm;
                // 컬링 범위: F 원본은 동체 · 캐노피 · 조종석의 범위가 앞좌석까지만이라 뒷좌석에서 고개를 돌리면 통째로 사라졌다 — 실제 메시에 맞춰 넓힌다
                if (fitBounds && (te.name == "Main.E" || te.name == "Canopy.E" || te.name == "cockpit.E")) { FitSkinnedBounds(smr); }
            }
            else if (copy.TryGetComponent(out MeshFilter mf)) { mf.sharedMesh = fm; }
            // 재질: E 재질 칸을 그대로 두고 몸체만 F로(동체는 볼트 칸 포함 — 메시 submesh 수에 맞춘다)
            Material[] mats = te.GetComponent<Renderer>().sharedMaterials;
            int want = fm != null ? Mathf.Max(fm.subMeshCount, 1) : mats.Length;
            var nm = new Material[want];
            for (int i = 0; i < want; i++) { Material m = i < mats.Length ? mats[i] : mats[mats.Length - 1]; nm[i] = m == eMat ? fMat : m; }
            rc.sharedMaterials = nm;
            // 복사본에 딸려 온 충돌체는 지운다(E와 겹친다 — 데칼 건 · 물리는 E 쪽 그대로)
            foreach (Collider c in copy.GetComponentsInChildren<Collider>(true)) { Object.DestroyImmediate(c); }
            copy.gameObject.SetActive(false);
            eObjs.Add(te.gameObject);
            fObjs.Add(copy.gameObject);
        }
        // 뒷자리 좌석 모델
        Transform rearF = fModel.Find("Armature/PasengerSeat");
        Transform armE = eModel.Find("Armature");
        if (rearF != null && armE != null)
        {
            Transform rear = armE.Find("PasengerSeat");
            if (rear == null)
            {
                rear = Object.Instantiate(rearF.gameObject, armE, false).transform;
                rear.name = "PasengerSeat";
                rear.gameObject.hideFlags = HideFlags.None;
                Undo.RegisterCreatedObjectUndo(rear.gameObject, "ACO airframe rear seat");
            }
            rear.localPosition = rearF.localPosition; rear.localRotation = rearF.localRotation; rear.localScale = rearF.localScale;
            Renderer rr = rear.GetComponent<Renderer>();
            if (rr != null) { Material srcF = AssetDatabase.LoadAssetAtPath<Material>(FBodyMat); Material[] m = rr.sharedMaterials; for (int i = 0; i < m.Length; i++) { if (m[i] == eMat || m[i] == srcF) { m[i] = fMat; } } rr.sharedMaterials = m; }   // F 원본 재질도 ACO F 재질로
            rear.gameObject.SetActive(false);
            fObjs.Add(rear.gameObject);
        }
    }

    /// 데칼 스튜디오 미리보기 기체(씬 — SampleRoot 아래 Main.E가 있는 모델)에도 F 부품을 넣고 스튜디오의 E/F 묶음에 잇는다(6-347). 여러 번 눌러도 같은 결과.
    [MenuItem("ACO/Airframe Variant/Install In Decal Studio Preview")]
    public static void InstallPreview()
    {
        ACO_DecalStudio studio = Object.FindObjectOfType<ACO_DecalStudio>(true);
        if (studio == null || studio.SampleRoot == null) { Debug.LogError("[ACO] 기체 형식: 데칼 스튜디오 · SampleRoot가 없습니다."); return; }
        Transform model = null;
        foreach (Transform t in studio.SampleRoot) { if (t.Find("Main.E") != null) { model = t; break; } }
        GameObject fSrc = AssetDatabase.LoadAssetAtPath<GameObject>(FSourcePath);
        if (model == null || fSrc == null) { Debug.LogError("[ACO] 기체 형식: 미리보기 모델(Main.E) 또는 F 원본이 없습니다."); return; }
        Mesh mainF = AssetDatabase.LoadAssetAtPath<Mesh>($"{ThinDir}/Main_ACOThin.asset");
        Mesh canopyF = AssetDatabase.LoadAssetAtPath<Mesh>($"{ThinDir}/Canopy_ACOThin.asset");
        Material eMat = AssetDatabase.LoadAssetAtPath<Material>(EBodyMat), fMat = FBodyMaterial(eMat);
        GameObject f = Object.Instantiate(fSrc);
        f.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            var fEntity = f.GetComponentInChildren<SaccFlightAndVehicles.SaccEntity>(true);
            Transform fModel = fEntity != null ? fEntity.transform.Find("FA-18F") : null;
            var eObjs = new List<GameObject>();
            var fObjs = new List<GameObject>();
            Undo.RecordObject(studio, "ACO decal studio airframe");
            CopyFParts(model, fModel, mainF, canopyF, eMat, fMat, eObjs, fObjs, false);
            MatchPreviewCanopy(model);
            // 데칼 건이 맞힐 충돌체: 미리보기 E 좌석처럼 F 좌석 · 뒷자리 좌석(일반 메시)에도 붙인다(Setup Check 데칼 샘플 콜라이더)
            foreach (GameObject g in fObjs)
            {
                foreach (MeshFilter mf in g.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null || mf.GetComponent<Collider>() != null) { continue; }
                    Undo.AddComponent<MeshCollider>(mf.gameObject).sharedMesh = mf.sharedMesh;
                }
            }
            studio.PreviewEObjects = eObjs.ToArray();
            studio.PreviewFObjects = fObjs.ToArray();
            EditorUtility.SetDirty(studio);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(studio.gameObject.scene);
            Debug.Log($"[ACO] 데칼 스튜디오 미리보기에 F 부품 {fObjs.Count}개를 넣었습니다(처음엔 E). 씬을 저장하세요.");
        }
        finally { Object.DestroyImmediate(f); }
    }

    /// 미리보기 F 캐노피(뼈 canopy)를 E 캐노피(뼈 canopy.E)와 같은 만큼 연다 — 열림 비율을 FA-18F_CanopyOpen 클립의 두 뼈 범위로 옮긴다
    /// (E: x −89.98 → −53.744, F: x 89.98 → 50.545 · y −180). 실기체는 애니메이터가 두 뼈를 함께 움직인다.
    private static void MatchPreviewCanopy(Transform model)
    {
        Transform ce = null, cf = null;
        foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "canopy.E") { ce = t; }
            else if (t.name == "canopy") { cf = t; }
        }
        if (ce == null || cf == null) { return; }
        float ex = Mathf.DeltaAngle(0f, ce.localEulerAngles.x);
        float open = Mathf.Clamp01(Mathf.InverseLerp(-89.98f, -53.744f, ex));
        Undo.RecordObject(cf, "ACO preview canopy");
        cf.localRotation = Quaternion.Euler(Mathf.Lerp(89.98f, 50.545f, open), -180f, 0f);
        Debug.Log($"[ACO] 데칼 스튜디오 미리보기: F 캐노피를 E와 같이 {Mathf.RoundToInt(open * 100f)}% 열었습니다.");
    }

    /// F 동체 재질(ACO 전용 — 2026-11-21 사용자 "전부 E형과 같게"): E 재질을 통째로 복사하고 텍스처만 F 원본 재질의 F 텍스처로 바꾼다.
    /// F 원본(Pit-bool FA-18F.mat)은 노멀맵 세기 −2.3 · 발광 색이 달라 E와 다르게 보였다. 텍스처는 F 메시 UV에 맞아야 해서 F 것을 쓴다.
    private static Material FBodyMaterial(Material eMat)
    {
        Material src = AssetDatabase.LoadAssetAtPath<Material>(FBodyMat);
        if (eMat == null || src == null) { return src; }
        Material m = AssetDatabase.LoadAssetAtPath<Material>(AcoFBodyMat);
        if (m == null)
        {
            m = new Material(eMat) { name = "ACO_FA-18F" };
            AssetDatabase.CreateAsset(m, AcoFBodyMat);
        }
        else
        {
            m.shader = eMat.shader;
            m.CopyPropertiesFromMaterial(eMat);
        }
        m.shaderKeywords = eMat.shaderKeywords;
        foreach (string prop in eMat.GetTexturePropertyNames())
        {
            if (eMat.GetTexture(prop) == null || !src.HasProperty(prop)) { continue; }
            // 합성 텍스처(E 바탕 + F 전용 자리만 F — ACO_FTextureComposite)가 있으면 그것, 없으면 F 원본
            Texture ct = AssetDatabase.LoadAssetAtPath<Texture>(ACO_FTextureComposite.OutPath(prop));
            Texture ft = ct != null ? ct : src.GetTexture(prop);
            if (ft != null) { m.SetTexture(prop, ft); }
        }
        EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssetIfDirty(m);
        return m;
    }

    private static Mesh MeshOf(Transform t)
    {
        if (t.TryGetComponent(out SkinnedMeshRenderer s)) { return s.sharedMesh; }
        return t.TryGetComponent(out MeshFilter m) ? m.sharedMesh : null;
    }
}
