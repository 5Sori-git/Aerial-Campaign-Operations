using System.Collections.Generic;
using System.Linq;
using SaccFlightAndVehicles;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using ACO;

/// 기체 형식 2단계(6-374): E 프리팹에 형식 2번 F-35B(HHI HF-35B — Assets/HHI, gitignore)를 넣는다. 여러 번 눌러도 같은 결과.
///  - 모델: HF 비행 프리팹의 SF-1Mesh · vtolbrast를 복사해 Profile_F35B/Model에 넣고 스크립트 · 콜라이더 · 소리를 지운다. 애니메이터(HHI AtoAG 컨트롤러)는
///    Model에 달고 SAV 애니메이터 값을 ACO_AnimatorMirror가 옮긴다(애니메이션 경로가 SF-1 기준이라 Model이 SF-1 자리).
///  - 바퀴 접지면이 E와 같아(E 0.23 · HF 0.233) 높이를 맞추지 않는다 — HF 기체 기준 위치를 그대로 E 기체 기준으로 쓴다.
///  - 공용 부품(좌석 · HUD · 스틱 표시 · 지도 · 계기 · 기총 · 무게중심 · 락온 표적 · 캐터펄트 · 후크 · 바퀴 · 날개 끝 효과 · 애프터버너 · 발사 지점)을 앵커로 옮긴다.
///    일반 미사일은 F-35B 날개 파일런의 AIM-9X(HF 모델 — 원래 이름이 밈이라 Pylons로 바꿈), 나머지는 무장창(발사기 포드는 고르면 밀려 나온다).
///  - E/F 전용으로 숨길 것: 충돌체 묶음 · 파일런 · 표적 포드 · 무장 모형(WeaponVis) · E 계기 · 날개 끝 레일/미사일 · 오른쪽 애프터버너.
///  - 성능: 비행 값(추력 · 조종 세기 · 양력 · 저항 · VTOL)은 HF, 체력 · 연료 · MaxGs는 E(게임 균형 · 리미터 그대로), 관성은 E 그대로(HasInertia 끔 — SAV가 고정해 둔 값).
public static class ACO_F35BInstaller
{
    public const string HFPath = "Assets/HHI/HF-35B/HF-35B fliable prefab/HF-35B A to AG.prefab";
    private const string CtrlPath = "Assets/HHI/HF-35B/f-35B anim/HF-35B AtoAG.controller";
    // 문을 빠르게 연 복사본(2026-11-27 사용자 — 양쪽 문 열림이 느리다). 원본은 그대로 두고 HHI 폴더 안(gitignore — 유료 모델 파생)에 만든다
    private const string FastCtrlPath = "Assets/HHI/HF-35B/f-35B anim/ACO_HF-35B AtoAG FastDoors.controller";
    // 기종 탭 균형(2026-11-28 승인): F-35B는 날렵한 대신 약하다 — 피치 · 롤 세기 E × 1.08, 체력 E × 0.85(추력 · 애프터버너는 그대로)
    private const float ManeuverMul = 1.08f;
    private const float HealthMul = 0.85f;
    // 애프터버너 배수(2026-11-29 사용자 "최대속도는 18과 비슷하지만 가속은 더 좋게"): HF 1.1 → 1.46. 최대 추력 17 × 1.46 = 24.8(E 21.4의 116%),
    // 공기 저항 0.00058은 그대로라 AB 최고 속도 √(24.8 ÷ 0.00058) ≈ E √(21.4 ÷ 0.0005). 비AB 추력 17(호버 · 저속 모드)은 그대로
    public const float AbMul = 1.46f;
    // 좌석을 HF 눈 기준점보다 뒤로(2026-11-29 사용자 "앉는 위치를 약간 뒤로"). 머리 위치 HUD도 같이 옮긴다
    public const float SeatBack = 0.05f;
    // 저속 모드 감속 때 기수를 더 드는 최대 각도(° — 2026-11-29 사용자 "감속할 때 피치 올리는 거 좀 약하게": 12 → 6)
    public const float DecelPitch = 6f;
    // 무장창 안쪽 문이 열리는 노즐 값(vtolangle 0~1 — HF 0.93). 저속 모드 최소 노즐(ACO_StovlControl.StovlMinNozzle 3°)보다 작게
    public const float StovlDoorOpen = 0.02f;
    // 무게중심 높이를 E와 같게(2026-11-29 사용자 — 롤 축이 높아 축이 틀어지는 느낌). false면 HF 높이(모델 올림만 뺌)
    public const bool ComMatchE = true;
    public const int Price = 1000000;          // 로드아웃 기종 탭 구매 가격(CR — 2026-11-28 ★1 조건을 걸며 150만 → 100만)
    public const int PrestigeRequired = 1;     // 살 수 있는 프레스티지 횟수(2026-11-28)
    public const string UnlockId = "f35b";     // 보유 저장 키 aco_aircraft_f35b(프레스티지에도 남는다)
    private const float DoorSpeed = 2.5f;
    private const float EngineBootSpeed = 4f;   // HF 시동 순서(SACC SYSTEM 글자 → 화면 · 계기판 켜짐) 20초 → 5초
    // HF 계기판에서 가져올 묶음(InVehicleOnly 아래): 노즐 표시 · 엔진 계기 · 연료 막대
    private static readonly string[] InstrumentGroups = { "STOVL UI", "MFD ENGINE", "fuelguage" };   // 문 상태 재생 배속(AAM 1.83초 → 0.73초, AGM 2.0초 → 0.8초)
    public const byte TypeF35B = 2;
    // 바퀴 높이(2026-11-28 사용자 "기어 일부가 지면에 묻힘"): HF 바퀴 콜라이더 접지점은 E와 같은데(기체 기준 약 0.23) 바퀴 메시 아랫면이
    // 갑판(격납고 샘플 기준 0.10)보다 주 바퀴 12cm · 앞바퀴 16cm 아래였다 — 프로필(모델 · 충돌체 · 앵커)을 통째로 ModelLift 올리고,
    // 바퀴(접지) · 무게중심 앵커는 제자리로 되돌린다. 앞바퀴는 NoseWheelDrop만큼 더 내려 앞바퀴도 닿게(기수 약 0.4° 들림).
    // 도장 · 표시 · 스튜디오는 프로필의 올린 양(Profile_F35B 로컬 위치)을 빼서 예전 치수 그대로 쓴다(ACO_F35BPaint.LiftWorld).
    public const float ModelLift = 0.12f, NoseWheelDrop = 0.04f;
    // 무장창 열린 칸 앞뒤 끝(문 안쪽 면 z −2.87 ~ 1.28, 3cm 여유) — 무장은 이 안에(2026-11-28)
    private const float BayOpenZMin = -2.84f, BayOpenZMax = 1.25f;

    // 문 안쪽 자리(문이 닫혔을 때 무장 가운데 — 2026-11-27 실측: 안쪽 문 (±0.67, 1.55) → 열림 (±0.55, 0.89), 바깥쪽 문 (±0.90, 1.50) → 열림 (±1.34, 1.00))
    private const float DoorInnerX = 0.67f, DoorInnerY = 1.55f, DoorOuterX = 0.90f, DoorOuterY = 1.50f, BayZ = -0.70f;
    // 스윙 레일(2026-11-27 사용자 — 나이트호크식, 큰 발사기만). 2026-11-27 실측: 동체 아랫면 ≈1.20~1.30, 무장창 천장 ≈1.86,
    // 열린 안쪽 문 x ≈ ±0.3(아래로 0.6까지) · 바깥쪽 문 x ≈ ±1.3(1.0 위) → 그 사이 x ±0.85로 내린다
    private const string RailPrefix = "F35B_Rail";
    private const string LpPrefix = "F35B_LP_";   // F-35B 전용 발사 지점(무장 모형 아래 — 2026-11-28)
    // LGB(대형 레이저 유도 폭탄)도 문에 붙이기엔 커서 레일로(2026-11-28 사용자).
    private static readonly HashSet<string> RailGroups = new HashSet<string> { "RGP", "RGPD", "TLP", "TLPD", "GPOD", "MMP", "MSMC", "Rocket", "LGB", "SCM", "LASM", "LAGM", "ADAM" };   // SCM · LASM · LAGM · ADAM — 2026-11-28 사용자 "큰 건 레일 형식이 낫겠다"(문짝에서 날개가 걸렸다)
    // 내장 장비(기능은 그대로 · 겉으로만 안 보임: 무장창에 아무것도 없고 골라도 문이 안 열림 — 2026-11-27 사용자: ECM은 내장 설정)
    private static readonly HashSet<string> BuiltInGroups = new HashSet<string> { "ECM", "AEWS", "ESM" };   // ESM(6-472)도   // AEWS(6-471)도 내장 — 2026-12-10 사용자 "내장으로"
    private const float RailX = 0.85f, BayCeilingY = 1.86f, RailDeployTopY = 1.10f, RailMaxAngle = 70f;
    // 레일 모델 치수(Tools/aco_f35b_rail_model.py와 같은 값): 팔 기준 길이 · 천장 → 경첩 핀 · 무장 윗면 → 캐리어 핀 · 스웨이 브레이스 · 작동기 고정점 · 로드 눈 자리
    private const float RailL0 = 0.75f, RailPinDrop = 0.025f, RailPinUp = 0.025f, RailSwayX = 0.10f, RailSwayH = 0.05f;
    private const float RailActUp = 0.16f, RailActBack = 0.107f, RailRodAt = 0.5f;
    private const float RailStowTopY = BayCeilingY - RailPinDrop - RailPinUp;   // 접혔을 때 무장 윗면
    // 앞 경첩 z 상한(2026-11-29 사용자 "레일 윗부분이 인테이크 쪽으로 삐져나온다"): 무장창 천장은 z ≈ 0.55까지 — 받침판 반폭(약 9cm)을 빼 0.45
    private const float RailHingeMaxZ = 0.45f;
    private const float RailBeamH = 0.05f;   // 캐리어 빔 높이(Tools/aco_f35b_rail_model.py BEAM_H — 원점 = 밑면)
    private const string RailMatPath = "Assets/ACO_Addon/Generated/ACO_F35B_Rail.mat";
    private const string RailFbx = "Assets/ACO_Addon/Models/F35BRail/ACO_F35BRail.fbx";
    private const string RailTex = "Assets/ACO_Addon/Models/F35BRail/ACO_F35BRail_Albedo.png";
    // 지도: 계기판 가운데(좌우 스틱 표시 사이), 화면보다 2cm 앞
    // HF 메인 디스플레이를 못 찾았을 때만 쓰는 지도 자리
    private static readonly Vector3 MapPos = new Vector3(0f, 2.65f, 4.30f);
    // HF 화면 텍스처(f-35-master_ディスプレイ 2048 — 엔진이 켜지면 보이는 칸 그림)의 가운데 줄 가운데 두 칸을 합친 칸(x 540~1516, 위에서 224~827 픽셀).
    // 두 칸 사이 세로선(x ≈1027~1032)을 지운 복사본을 쓴다(2026-11-27 사용자 — "줄을 옮기거나 해서 지도를 크게")
    private static readonly Rect MapCellUV = Rect.MinMaxRect(540f / 2048f, 1f - 827f / 2048f, 1516f / 2048f, 1f - 224f / 2048f);
    private const string DisplayTexPath = "Assets/HHI/HF-35B/HF-35B MAT/F-35B/f-35-master_ディスプレイ_AlbedoTransparency 1.png";
    private const string DisplayTexPrefix = "f-35-master_ディスプレイ_";   // 칸 그림이 든 HF 화면 텍스처(색 · 발광)
    private const string MergedTexName = "ACO_Display_MergedCenter";      // 복사본: 원본과 같은 HHI 폴더(유료 모델 파생 — gitignore)에 _MainTex · _EmissionMap 등
    private const string MergedMatPath = "Assets/HHI/HF-35B/HF-35B MAT/F-35B/ACO_Display_MergedCenter.mat";
    private static readonly RectInt CenterLineErase = new RectInt(1012, 228, 36, 596);   // x 1012~1047, 위에서 228~823(가로선 바로 안쪽까지)
    private static readonly RectInt TanboErase = new RectInt(84, 36, 74, 34);   // 왼쪽 위 칸 'TANBO' 글자(2026-11-28 사용자 "TANBO 없애고") — x 84~157, 위에서 36~69
    private const float MapCellMargin = 0.006f;   // 칸 선과 지도 사이
    private const float MapFitMargin = 0.007f;    // F-35B: 테두리 없는 지도 화면과 칸 선 사이(2026-11-28 사용자 "조종석에서 보면 지도가 흰 선을 빠져나간다" — 3.5 → 7 mm)
    private const float MapParallaxUp = 0.003f;   // 지도는 화면보다 몇 mm 앞이라 내려다보는 조종석 눈(약 40° 아래)에서 아래로 밀려 보인다 — 그만큼 올린다
    // 같은 텍스처의 L FUNC · R FUNC 칸 가운데 u(15~265 · 765~1012 / 1024)
    private static readonly Vector2 FuncCellCenterU = new Vector2(140f / 1024f, 888.5f / 1024f);
    private const float DisplayGap = 0.003f;      // 화면 표면 → 스틱 표시 · 지도(HF 계기와 같은 정도)

    public static bool ModelAvailable() { return AssetDatabase.LoadAssetAtPath<GameObject>(HFPath) != null; }

    [MenuItem("ACO/Airframe Variant/Install F-35B Profile")]
    public static void Install()
    {
        GameObject hfAsset = AssetDatabase.LoadAssetAtPath<GameObject>(HFPath);
        if (hfAsset == null || AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(CtrlPath) == null) { Debug.LogError($"[ACO] F-35B: HHI 모델이 없습니다: {HFPath}"); return; }
        RuntimeAnimatorController ctrl = FastDoorController();
        GameObject root = PrefabUtility.LoadPrefabContents(ACO_AirframeInstaller.EPath);
        GameObject hf = Object.Instantiate(hfAsset);
        hf.hideFlags = HideFlags.HideAndDontSave;
        var log = new List<string>();
        try
        {
            ACO_AirframeVariant v = root.GetComponentInChildren<ACO_AirframeVariant>(true);
            if (v == null) { Debug.LogError("[ACO] F-35B: 기체 형식 스위치가 없습니다 — 먼저 기체 형식 설치."); return; }
            ACO_AirframeInstaller.EnsureProfiles(root, v, null, null);
            ACO_AirframeInstaller.RemoveAtG(root);   // 대지 카메라 화면은 쓰지 않는다(2026-12-06)
            Transform eV = root.GetComponentInChildren<Rigidbody>(true).transform;
            Transform hV = hf.GetComponentInChildren<Rigidbody>(true).transform;
            SaccAirVehicle eSav = root.GetComponentInChildren<SaccAirVehicle>(true);
            SaccAirVehicle hSav = hV.GetComponentInChildren<SaccAirVehicle>(true);

            // ── 프로필 · 모델 ──
            Transform pt = v.transform.Find("Profile_F35B");
            if (pt == null) { pt = new GameObject("Profile_F35B").transform; pt.SetParent(v.transform, false); }
            pt.localPosition = Vector3.zero; pt.localRotation = Quaternion.identity; pt.localScale = Vector3.one;
            ACO_AirframeProfile p = pt.GetComponent<ACO_AirframeProfile>();
            if (p == null) { p = pt.gameObject.AddUdonSharpComponent<ACO_AirframeProfile>(); }
            foreach (string old in new[] { "Model", "Colliders", "Anchors" }) { Transform o = pt.Find(old); if (o != null) { Object.DestroyImmediate(o.gameObject); } }
            // HF 바퀴는 모델(SF-1Mesh) 안에 있어 모델을 떼기 전에 잰다
            var hWheelPos = new List<Vector3>(); var hWheelR = new List<float>();
            foreach (WheelCollider hw in hV.GetComponentsInChildren<WheelCollider>(true)) { hWheelPos.Add(Center(hw, hV)); hWheelR.Add(hw.radius); }
            if (hWheelPos.Count == 0) { Debug.LogError("[ACO] F-35B: HF 바퀴를 찾지 못했습니다."); return; }
            GameObject model = BuildModel(pt, eV, hV, ctrl, log);
            GameObject cols = BuildColliders(pt, eV, model, log);
            // 리프트 팬 아래바람 먼지(vtolbrast — 안 보이는 입자가 닿은 곳에 먼지를 낸다)는 내 기체 충돌체를 무시한다(2026-11-28 사용자 "리프트팬 파티클 위치가 이상"):
            // 발사점이 동체 상자 안이라 상자 바닥(배)에 바로 닿아 먼지가 지면이 아니라 배 밑에 생겼다
            foreach (ParticleSystem lps in model.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (!lps.name.StartsWith("vtolbrast")) { continue; }
                var lc = lps.collision;
                if (lc.enabled) { lc.collidesWith = lc.collidesWith & ~(1 << cols.layer); }
                // 먼지(충돌 서브 이미터 vtolbrast2)의 원뿔 축이 기체 앞뒤로 누워 먼지가 세로 부채꼴로 퍼졌다(2026-11-28 사용자 "vtolbrast2가 90도 돌아가 있다") —
                // ClientSim에서 회전 0/±90을 재 보니 X 90°일 때 수평 원판(높이 폭 11 → 0.8 m, 살짝 위로)
                if (lps.name == "vtolbrast2") { var lsh = lps.shape; lsh.rotation = new Vector3(90f, 0f, 0f); }
            }
            Transform anchors = new GameObject("Anchors").transform;
            anchors.SetParent(pt, false);

            // ── E/F만의 것(F-35B일 때 숨김) ──
            var efObjs = new List<GameObject>();
            var efInactive = new List<GameObject>();   // 원래 꺼진 것 — E/F 프로필 Objects에서 뺀다(예전 설치가 넣은 것 정리)
            var efRends = new List<Renderer>();
            Transform eModel = eV.Find("FA-18F");
            foreach (string path in new[] { "FA-18F/FA-18F_corrider", "FA-18F/pyron", "FA-18F/AN ASQ-228", "InVehicleOnly/RPM.L", "InVehicleOnly/RPM.R" })
            {
                Transform t = eV.Find(path);
                // 원래 꺼져 있는 것(pyron — 모델 기본 무장 외형, WeaponVis가 대신함)은 넣지 않는다: 프로필 Objects는 그 형식일 때 '켜는' 목록이라
                // E/F로 적용할 때 켜져 기본 무장이 보였다(2026-11-28 사용자)
                if (t != null) { if (t.gameObject.activeSelf) { efObjs.Add(t.gameObject); } else { efInactive.Add(t.gameObject); } } else { log.Add("숨길 오브젝트 없음: " + path); }
            }
            foreach (Renderer r in eModel.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.StartsWith("LAU-127") || r.name == "AIM-9X") { efRends.Add(r); }   // E 날개 끝 레일 · 미사일
                if (r.name.StartsWith("AB.") || r.name.StartsWith("HazeParticle")) { efRends.Add(r); }   // E 엔진 불꽃 · 열기 — 좌우 모두(2026-11-28 사용자 "HazeParticle이 켜진 채" — .L이 빠져 있었다)
            }
            // 특수무장 모형(6-374 — 2026-11-27 사용자: 호넷 WeaponVis를 참고해 배치): 특수무장이 쓰는 모형 묶음(ACO_DFUNC_Special.ModuleVisuals)의
            // 파일런을 파일런째 무장창 안에 넣어 두고, 고르면(문이 열리면) 파일런 윗부분을 무장창 안에 남긴 채 아래로 내린다 — 떠 보이지 않게.
            // 소모품(연료탱크 · 장갑판 · 대응탄 포드 · 추가 파일런)과 Base는 F-35B에서 숨긴다(스텔스).
            Transform wv = eV.Find("DialFunctions/WeaponVis");
            var pods = new List<Transform>();
            var mountGroups = new HashSet<Transform>();
            ACO_DFUNC_Special special = root.GetComponentInChildren<ACO_DFUNC_Special>(true);
            if (special != null && special.ModuleVisuals != null) { foreach (GameObject g in special.ModuleVisuals) { if (g != null) { mountGroups.Add(g.transform); } } }
            List<Transform> PodsOf(Transform g)
            {
                Transform holder = g.Find("Weapons") ?? g;
                return holder.Cast<Transform>().Where(py => py.name.StartsWith("pyron") || py.name.StartsWith("CenterPyron")).ToList();
            }
            // 지난 설치가 E 무장 모형 안에 넣은 것(스윙 레일 부품 · F-35B 발사 지점 — 6-380 전 판)을 지운다. E 모형은 이제 F-35B가 쓰지 않는다
            foreach (Transform g in mountGroups)
            {
                foreach (Transform c in g.GetComponentsInChildren<Transform>(true).Where(c => c != g && (c.name.StartsWith(RailPrefix) || c.name.StartsWith(LpPrefix))).ToList()) { if (c != null) { Object.DestroyImmediate(c.gameObject); } }
            }
            var origPods = mountGroups.SelectMany(PodsOf).ToList();   // E 원본 파일런(발사 지점이 무장 안인지 가를 때)
            // F-35B 전용 무장 모형(6-380 개정 — 2026-11-30 사용자 "무장을 가져오지 말고 35만의 WeaponVis — 나중에 기종별로 모델 다른 거 쓸 수도"):
            // E 묶음을 Model/WeaponVis_F35B로 복사해(메시 · 재질은 같은 것) 아래 맞추기 · 문 · 레일 · 발사 지점을 모두 복사본에 한다. E 원본은 그대로 두고 F-35B에서 숨긴다.
            // 형식이 바뀌면 ACO_AirframeVariant가 특수무장 묶음 · 발사 지점 · 발사 불꽃 · 소리 · 레이저 빛 · 잔탄 표시를 이 형식 것으로 바꿔 낀다(프로필 SpecialVisuals · Fx*).
            Transform wvF = new GameObject(WeaponVisName).transform;
            wvF.SetParent(model.transform, false);
            var cloneOf = new Dictionary<Transform, Transform>();      // E 원본 → 복사본(같은 구조)
            var origOfGroup = new Dictionary<Transform, Transform>();  // 복사본 묶음 → E 원본 묶음
            var cloneGroups = new HashSet<Transform>();
            int cloneUdon = 0;
            foreach (Transform g in mountGroups)
            {
                GameObject cg = Object.Instantiate(g.gameObject, wvF, true);
                cg.name = g.name;
                cg.SetActive(false);   // 장착한 무장일 때만 켠다(ACO_DFUNC_Special)
                Transform[] src = g.GetComponentsInChildren<Transform>(true), dst = cg.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < src.Length && i < dst.Length; i++) { cloneOf[src[i]] = dst[i]; }
                origOfGroup[cg.transform] = g;
                cloneGroups.Add(cg.transform);
                cloneUdon += cg.GetComponentsInChildren<VRC.Udon.UdonBehaviour>(true).Length;
            }
            if (cloneUdon > 0) { log.Add($"F-35B 무장 모형: 복사본에 UdonBehaviour {cloneUdon}개 — 확인 필요"); }
            mountGroups = cloneGroups;
            foreach (Transform g in mountGroups) { pods.AddRange(PodsOf(g)); }
            // E 무장 모형은 F-35B에서 모두 숨긴다. 복사본의 Base · 소모품 등 무장창에 안 쓰는 것도(아래에서 복사본 것은 끈 채로 둔다)
            if (wv != null) { foreach (Renderer r in wv.GetComponentsInChildren<Renderer>(true)) { efRends.Add(r); } }
            foreach (Transform g in mountGroups)
            {
                foreach (Renderer r in g.GetComponentsInChildren<Renderer>(true))
                {
                    if (pods.Any(pd => r.transform == pd || r.transform.IsChildOf(pd))) { continue; }
                    efRends.Add(r);
                }
            }

            // ── 날개 끝 ──
            Vector3 eTipL = WingTip(eModel.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Main.E"), eV, -1);
            Vector3 fTipL = WingTip(model.GetComponentsInChildren<Renderer>(true), eV, -1);
            Vector3 eTipR = new Vector3(-eTipL.x, eTipL.y, eTipL.z), fTipR = new Vector3(-fTipL.x, fTipL.y, fTipL.z);
            log.Add($"날개 끝: E {eTipL:F2} → F-35B {fTipL:F2}");
            // 일반 미사일: F-35B 날개 파일런의 AIM-9X 자리(HF 모델 Pylons/パイロン2/AIM-9X.001 · .002)
            Transform aimL = model.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == "AIM-9X.001");
            Transform aimR = model.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == "AIM-9X.002");
            if (aimL == null || aimR == null) { log.Add("HF 날개 파일런 AIM-9X를 찾지 못했습니다 — 날개 끝 정점 자리로"); }

            // ── 공용 부품 → 앵커 ──
            var parts = new List<Transform>();   // 설치할 때마다 새로(E/F는 앵커 없음 — 처음 자리)
            var anchorFor = new Dictionary<Transform, Transform>();
            void Add(Transform part, Vector3 localPos, Quaternion localRot, Vector3 scale)
            {
                if (part == null) { return; }
                if (!parts.Contains(part)) { parts.Add(part); }
                Transform a = new GameObject("A_" + part.name).transform;
                a.SetParent(anchors, false);
                a.position = eV.TransformPoint(localPos);
                a.rotation = eV.rotation * localRot;
                a.localScale = scale;
                anchorFor[part] = a;
            }
            Vector3 LP(Transform t, Transform veh) { return veh.InverseTransformPoint(t.position); }
            Quaternion LR(Transform t, Transform veh) { return Quaternion.Inverse(veh.rotation) * t.rotation; }
            Transform E(string path) { Transform t = eV.Find(path); if (t == null) { log.Add("E 부품 없음: " + path); } return t; }
            Transform H(string path) { Transform t = hV.Find(path); if (t == null) { log.Add("HF 부품 없음: " + path); } return t; }
            Transform FindIn(Transform r, string n) { return r.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == n); }

            // 좌석: SaccVehicleSeat가 플레이어 눈을 TargetEyePosition에 맞추므로 눈 기준점끼리 맞춘다(2026-11-27 사용자 — 좌석이 안 맞음:
            // 루트끼리 맞추면 E 좌석의 눈 기준점이 HF보다 0.68 m 높고 0.18 m 뒤 — HF 루트는 눈 아래 0.81, E 루트는 눈 아래 1.49로 구성이 다르다)
            Transform eSeat = E("PilotSeat"), hSeat = H("PilotSeat");
            Transform eEye = E("PilotSeat/TargetEyePosition"), hEye = H("PilotSeat/TargetEyePosition");
            Vector3 seatDelta = ((eEye && hEye) ? LP(hEye, hV) - LP(eEye, eV) : LP(hSeat, hV) - LP(eSeat, eV)) + Vector3.back * SeatBack;
            Add(eSeat, LP(eSeat, eV) + seatDelta, LR(hSeat, hV), Vector3.one);
            Transform eHud = E("InVehicleOnly/HUDController");
            Add(eHud, LP(eHud, eV) + seatDelta, LR(eHud, eV), Vector3.one);
            // 스틱 표시(MFD 글자 포함): HF 좌우 표시의 가운데에, HF 크기로
            Transform eSdc = E("InVehicleOnly/StickDisplayCanvas"), hSdc = H("InVehicleOnly/StickDisplayCanvas");
            Transform hL = hSdc ? hSdc.Find("StickDisplayL") : null, hR = hSdc ? hSdc.Find("StickDisplayR") : null;
            // 화면 표면(HF 메인 디스플레이 — 세로 평면): 스틱 표시 · 지도를 여기에 붙인다(2026-11-27 사용자 — "붕 뜬 것 같아": 스틱 표시 1.1 cm · 지도 3.1 cm 떠 있었다. HF 계기는 0.2~0.3 cm)
            bool hasDisp = DisplayRect(model, eV, out Rect dispXY, out Rect dispUV, out float dispZ);
            // 켜진 화면(ディスプレイ　メイン (1) — 칸 그림)을 가운데 두 칸을 합친 복사본 재질로
            Renderer dispOn = model.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "ディスプレイ　メイン (1)");
            if (dispOn != null)
            {
                Material[] dm = dispOn.sharedMaterials;
                for (int i = 0; i < dm.Length; i++)
                {
                    if (dm[i] == null || dm[i].mainTexture == null || AssetDatabase.GetAssetPath(dm[i].mainTexture) != DisplayTexPath) { continue; }
                    Material mergedMat = MergedDisplayMaterial(dm[i], log);
                    if (mergedMat != null) { dm[i] = mergedMat; }
                }
                dispOn.sharedMaterials = dm;
            }
            if (!hasDisp) { log.Add("HF 메인 디스플레이를 못 찾아 스틱 표시 · 지도를 예전 자리에"); }
            if (eSdc && hL && hR)
            {
                Vector3 sdcPos = (LP(hL, hV) + LP(hR, hV)) * 0.5f;
                float sdcScale = hL.lossyScale.x / eSdc.Find("StickDisplayL").lossyScale.x;
                Renderer eLd = eSdc.Find("StickDisplayL") ? eSdc.Find("StickDisplayL").GetComponent<Renderer>() : null;
                Renderer eRd = eSdc.Find("StickDisplayR") ? eSdc.Find("StickDisplayR").GetComponent<Renderer>() : null;
                if (hasDisp && eLd && eRd)
                {
                    // 좌우 다이얼 가운데를 화면 텍스처의 L FUNC · R FUNC 칸 가운데에(다이얼 간격으로 크기를 정한다 — 전에는 1 cm 바깥이라 R FUNC 글자가 화면 밖으로 잘렸다)
                    float eL = eV.InverseTransformPoint(eLd.bounds.center).x, eR = eV.InverseTransformPoint(eRd.bounds.center).x;
                    float eSdcX = eV.InverseTransformPoint(eSdc.position).x;
                    float cL = UvToXY(new Vector2(FuncCellCenterU.x, 0.5f), dispXY, dispUV).x, cR = UvToXY(new Vector2(FuncCellCenterU.y, 0.5f), dispXY, dispUV).x;
                    sdcScale = (cR - cL) / Mathf.Max(eR - eL, 0.001f);
                    sdcPos.x = (cL + cR) * 0.5f - ((eL + eR) * 0.5f - eSdcX) * sdcScale;
                }
                if (hasDisp) { sdcPos.z = dispZ - DisplayGap; }
                Add(eSdc, sdcPos, LR(hSdc, hV), Vector3.one * sdcScale);
            }
            // 지도: 화면 텍스처의 가운데 줄 오른쪽 칸(R FUNC 왼쪽 — 사용자 "지도는 오른쪽 칸에")에 칸 크기로
            Transform eMap = E("InVehicleOnly/ACO_CockpitMap");
            if (eMap && hasDisp)
            {
                Vector2 c0 = UvToXY(new Vector2(MapCellUV.xMin, MapCellUV.yMin), dispXY, dispUV), c1 = UvToXY(new Vector2(MapCellUV.xMax, MapCellUV.yMax), dispXY, dispUV);
                float cellW = Mathf.Abs(c1.x - c0.x), cellH = Mathf.Abs(c1.y - c0.y);
                // 검은 테두리(Bezel)는 F-35B에서 숨기고 화면(Sea) 크기로 칸 높이에 맞춘다(2026-11-28 사용자 "지도 검은 테두리 지우고 사이즈 맞춰줘")
                Transform bezelT = eMap.Find("Bezel"), seaT = eMap.Find("Screen/Sea");
                Renderer bezel = bezelT != null ? bezelT.GetComponent<Renderer>() : null;
                if (bezel != null) { efRends.Add(bezel); }
                Renderer[] fitRends = seaT != null && seaT.GetComponent<Renderer>() != null ? new[] { seaT.GetComponent<Renderer>() } : eMap.GetComponentsInChildren<Renderer>(true);
                Bounds mb = VertexBounds(fitRends, eV);
                float mapSize = Mathf.Max(mb.size.y, 0.01f);
                float k = (cellH - MapFitMargin * 2f) / mapSize;
                // 칸 왼쪽에 붙인다(2026-11-28 사용자 "지도를 왼쪽으로 붙이고 오른쪽 빈칸에 수치") — 오른쪽 빈자리는 비행 수치(AddDisplayFill)
                float mapW = mb.size.x * k, leftX = Mathf.Min(c0.x, c1.x) + MapFitMargin + mapW * 0.5f;
                Vector3 pivotOff = (LP(eMap, eV) - mb.center) * k;   // 화면 가운데를 맞추고 원점은 그만큼 떨어진 자리(크기 비율로)
                Add(eMap, new Vector3(leftX + pivotOff.x, (c0.y + c1.y) * 0.5f + MapParallaxUp + pivotOff.y, dispZ - DisplayGap - 0.001f), Quaternion.identity, Vector3.one * k);
                log.Add($"지도: 가운데 칸 왼쪽 ({leftX:F3}, {(c0.y + c1.y) * 0.5f:F3}) 칸 {cellW:F3}×{cellH:F3} m, 크기 ×{k:F2}");
            }
            else { Add(eMap, MapPos, Quaternion.identity, Vector3.one); }
            // 연료 막대: E 것을 옮기던 것을 그만두고 HF 계기판의 연료 게이지를 그대로 쓴다(2026-11-27 사용자 — 위치 조정) → E 것은 F-35B에서 숨김
            Transform eFuel = E("InVehicleOnly/fuelguage");
            if (eFuel) { foreach (Renderer fr in eFuel.GetComponentsInChildren<Renderer>(true)) { efRends.Add(fr); } }
            // 기총: 동체 아래 가운데 건포드(ガンポッド)의 앞 끝에서 나간다(2026-11-28 사용자 "기총 하부의 건포드에서 나가게") — HF 프리팹 자리(기수 위)는 쓰지 않는다.
            // 총구 = 건포드 메시의 가장 앞 정점들(앞 끝 3cm 안) 가운데에서 5cm 앞. 건포드가 없으면 예전처럼 HF 자리
            Transform hGun = H("EffectsController/GunParticle_pilot");
            Vector3? muzzle = null;
            Transform podT = FindIn(model.transform, "ガンポッド");
            Renderer podR = podT ? podT.GetComponent<Renderer>() : null;
            Vector3[] podV = podR ? WorldVerts(podR) : null;
            if (podV != null && podV.Length > 0)
            {
                // 맨 위 25cm는 동체에 붙는 페어링(앞으로 뾰족하게 더 나옴)이라 빼고 포드 몸통 코끝의 총열 돌출부에서(렌더로 확인)
                var lpAllPod = podV.Select(x => eV.InverseTransformPoint(x)).ToList();
                float yTop = lpAllPod.Max(x => x.y);
                var lp = lpAllPod.Where(x => x.y < yTop - 0.25f).ToList();
                float zMax = lp.Max(x => x.z);
                var tip = lp.Where(x => x.z > zMax - 0.03f).ToList();
                muzzle = new Vector3(tip.Average(x => x.x), tip.Average(x => x.y), zMax + 0.05f);
                log.Add($"기총: 건포드 앞 끝 {muzzle.Value:F2}");
                SplitBodyForGun(cols, muzzle.Value, log);   // 총구가 동체 상자 안이라 내 탄이 내 콜라이더에 맞았다(2026-11-28 사용자)
            }
            foreach (string g in new[] { "EffectsController/GunParticle_pilot", "EffectsController/GunParticle_other", "EffectsController/GunParticle_Smoke", "SoundController/AttachedSounds/PlaneGun" })
            {
                Transform e = E(g);
                if (e && muzzle.HasValue) { Add(e, muzzle.Value, LR(e, eV), Vector3.one); }
                else if (e && hGun) { Add(e, LP(hGun, hV), LR(e, eV), Vector3.one); }
            }
            foreach (string g in new[] { "SaccAirVehicle/CenterOfMass", "SaccAirVehicle/AAMTarget" })
            {
                Transform e = E(g), h = H(g); if (e && h) { Add(e, LP(h, hV), LR(e, eV), Vector3.one); }
            }
            // 바퀴: E 바퀴 축 중심이 HF 바퀴 축 중심에 오게(콜라이더 center 포함), 반지름은 HF
            WheelCollider[] eWheels = eV.GetComponentsInChildren<WheelCollider>(true);
            var radius = new List<float>();
            foreach (WheelCollider ew in eWheels)
            {
                Vector3 ec = LP(ew.transform, eV) + Quaternion.Inverse(eV.rotation) * (ew.transform.rotation * Vector3.Scale(ew.center, ew.transform.lossyScale));
                int hi = Enumerable.Range(0, hWheelPos.Count).OrderBy(k => Vector3.Distance(hWheelPos[k], ec)).First();
                Vector3 hc = hWheelPos[hi];
                Vector3 off = Quaternion.Inverse(eV.rotation) * (ew.transform.rotation * Vector3.Scale(ew.center, ew.transform.lossyScale));
                Add(ew.transform, hc - off, LR(ew.transform, eV), Vector3.one);
                radius.Add(hWheelR[hi]);
                if (ec.z > 1f) { // 앞바퀴: 캐터펄트 지점은 앞바퀴를 따라간다
                    Transform cat = E("DialFunctions/Automated/DFUNC_Catapult");
                    if (cat) { Add(cat, LP(cat, eV) + new Vector3(0f, hc.y - ec.y, hc.z - ec.z), LR(cat, eV), Vector3.one); }
                }
                else if (ec.x < 0f) { // 주 바퀴(왼쪽): 후크는 주 바퀴와의 앞뒤 거리를 지킨다
                    Transform hook = E("DialFunctions/Automated/DFUNC_Hook/HookDetector");
                    if (hook) { Add(hook, LP(hook, eV) + new Vector3(0f, hc.y - ec.y, hc.z - ec.z), LR(hook, eV), Vector3.one); }
                }
            }
            // 날개 끝 효과 · 일반 미사일 발사 지점
            foreach (Transform t in E("EffectsController").GetComponentsInChildren<Transform>(true))
            {
                bool left = t.name == "WingTipTrail_L" || t.name.StartsWith("NavLightL");
                bool right = t.name == "WingTipTrail_R" || t.name.StartsWith("NavLightR");
                if (!left && !right) { continue; }
                Vector3 e = LP(t, eV); Vector3 eTip = left ? eTipL : eTipR, fTip = left ? fTipL : fTipR;
                Add(t, fTip + (e - eTip), LR(t, eV), Vector3.one);
            }
            Transform wl = E("DialFunctions/R/LaunchPoint/Wingtip/AAMLaunchPointL"), wr = E("DialFunctions/R/LaunchPoint/Wingtip/AAMLaunchPointR");
            Vector3 MissileCenter(Transform aim, Vector3 fallback)
            {
                if (aim == null) { return fallback; }
                Renderer ar = aim.GetComponent<Renderer>();
                return ar != null ? eV.InverseTransformPoint(ar.bounds.center) : LP(aim, eV);
            }
            if (wl) { Add(wl, MissileCenter(aimL, fTipL + (LP(wl, eV) - eTipL)), LR(wl, eV), Vector3.one); }
            if (wr) { Add(wr, MissileCenter(aimR, fTipR + (LP(wr, eV) - eTipR)), LR(wr, eV), Vector3.one); }
            // 애프터버너: 왼쪽 것만 F-35B 노즐 끝으로(오른쪽은 숨김)
            Transform nozzle = FindIn(model.transform, "可変ノズル.002");
            foreach (string g in new[] { "FA-18F/AB.L", "FA-18F/HazeParticle.L" })
            {
                Transform e = E(g); if (e && nozzle) { Add(e, LP(nozzle, eV), LR(e, eV), Vector3.one); }
            }
            // ── 특수무장: 무장창 문 안쪽에 붙는다(2026-11-27 사용자 — 파일런 없이, 문이 열리면 같이 나온다) ──
            // 묶음마다 한쪽 무장이 1개면 안쪽 문, 2개면 바깥 것은 바깥쪽 문 · 안쪽 것은 안쪽 문. 가운데 파일런 · 3개째부터는 숨긴다.
            // 파일런 · 발사 레일 · 어댑터 · 가운데 연료탱크 렌더러는 F-35B에서 숨긴다(E/F 전용). 무장은 문 지점의 위치만 따라가고 자세는 기체 앞쪽 그대로.
            Transform doorInL = FindIn(model.transform, "ウェポンベイ内側.L"), doorInR = FindIn(model.transform, "ウェポンベイ内側.R");
            Transform doorOutL = FindIn(model.transform, "ウェポンベイ外側.L"), doorOutR = FindIn(model.transform, "ウェポンベイ外側.R");
            if (!doorInL || !doorInR || !doorOutL || !doorOutR) { log.Add("무장창 문 뼈를 찾지 못했습니다"); }
            var followers = new List<Transform>(); var followDoors = new List<Transform>(); var followOffset = new List<Vector3>(); var followRot = new List<Quaternion>(); var followPivot = new List<Vector3>(); var followRigid = new List<bool>();
            // closedPos = 부품 원점의 닫힘 자리, closedCenter = 문에 붙는 점(무장 가운데). 문을 따라가는 것은 무장 가운데이고 원점은 그 점에서 기체 기준으로 떨어진 만큼
            void Follow(Transform part, Transform door, Vector3 closedPos, Quaternion rot, Vector3 closedCenter, float scale = 1f, bool rigid = false)
            {
                Add(part, closedPos, rot, Vector3.one * scale);   // 형식을 바꿀 때 놓는 자리(문 닫힘)
                if (door == null) { return; }
                followers.Add(part); followDoors.Add(door);
                followOffset.Add(door.InverseTransformPoint(eV.TransformPoint(closedCenter)));   // 문 뼈 기준(지금 문 뼈는 닫힌 기본 자세)
                if (rigid)
                {
                    // 문에 고정: 자세 · 원점 거리를 문 뼈 기준으로(문 뼈는 지금 닫힌 기본 자세)
                    Quaternion inv = Quaternion.Inverse(door.rotation);
                    followRot.Add(inv * (eV.rotation * rot));
                    followPivot.Add(inv * (eV.rotation * (closedPos - closedCenter)));
                }
                else
                {
                    followRot.Add(rot);
                    followPivot.Add(closedPos - closedCenter);
                }
                followRigid.Add(rigid);
            }
            Transform mt = model.transform;
            Material railMat = RailMaterial();
            var railW = new List<Transform>(); var railStow = new List<Vector3>(); var railRot = new List<Quaternion>(); var railVec = new List<Vector3>();
            var railParts = new List<Transform>(); var railRole = new List<int>(); var railOf = new List<int>();
            var railP = new List<Vector3>(); var railQ = new List<Vector3>(); var railPRot = new List<Quaternion>(); var railLog = new List<string>();
            var f35Rends = new List<Renderer>();   // F-35B 전용 렌더러(레일 팔 · 받침대 — E/F일 때 꺼짐)
            var lpAll = root.GetComponentsInChildren<ACO_DFUNC_Missile>(true).Where(mm => mm.LaunchPoints != null).SelectMany(mm => mm.LaunchPoints).Where(t => t != null)
                .Select(t => cloneOf.TryGetValue(t, out Transform tc) ? tc : t).ToList();   // 모든 무장 발사 지점(보조 포드 판정 — 무장 안 지점은 복사본 쪽)
            // 파일런 · 런처 · 어댑터: 오브젝트 이름 또는 메시 이름으로(어댑터 오브젝트 이름이 'AGM-88 (2)'처럼 무장 이름인 것이 있다 — 메시는 AGM-88_adpt)
            bool IsMountHardware(Renderer rr)
            {
                string n = rr.name;
                Mesh hm = rr is SkinnedMeshRenderer hs ? hs.sharedMesh : (rr.TryGetComponent(out MeshFilter hf) ? hf.sharedMesh : null);
                string mn = hm != null ? hm.name : "";
                return n.StartsWith("pyron") || n.StartsWith("CenterPyron") || n.StartsWith("LAU-") || n.Contains("_adpt") || n == "Tank"
                    || mn.StartsWith("LAU-") || mn.Contains("_adpt");
            }
            // 파일런 아래 무장 한 발씩: 무장 렌더러 중 다른 무장 렌더러 아래에 있지 않은 것(장식 · 표시줄 같은 자식은 그 무장에 딸림)
            List<Transform> WeaponUnits(Transform pd)
            {
                var wr = pd.GetComponentsInChildren<Renderer>(true).Where(x => !(x is ParticleSystemRenderer) && !IsMountHardware(x) && !x.name.StartsWith(RailPrefix)).Select(x => x.transform).Distinct().ToList();
                return wr.Where(x => !wr.Any(o => o != x && x.IsChildOf(o))).ToList();
            }
            Renderer[] UnitRends(Transform unit) { return unit.GetComponentsInChildren<Renderer>(true).Where(x => !(x is ParticleSystemRenderer) && !IsMountHardware(x)).ToArray(); }
            // 닫힌 무장창에 안 들어가는 무장은 F-35B에서만 줄인다(2026-11-28 사용자 승인 — TLP 전원 포드 · RGP 캐패시터 포드 · ADAM이 문 밖으로 나왔다).
            // 닫힌 문 · 몸체 바깥 면(세로줄의 가장 낮은 면)보다 1cm 위에 모든 정점이 오도록 pivot 기준 배율을 1%씩 내려 찾는다. 내려오는 레일 무장은 레일 팔이 안에 있어 줄이지 않는다.
            var skin = new SkinGrid(model.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "本体" || r.name == "ウェポンベイ　動翼"), eV);
            log.Add($"무장창 바깥 면: 칸 {skin.Filled}개");
            // 문 안쪽 면(닫힘 — 문 재질 '内部'의 가장 낮은 면)과 문짝마다 폭(뼈 가중치로) — 문에 붙는 무장은 아랫면을 그 문짝 가운데 안쪽 면에 얹는다
            SkinnedMeshRenderer doorSmr = model.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name == "ウェポンベイ　動翼");
            var doorFace = new SkinGrid(doorSmr != null ? new Renderer[] { doorSmr } : new Renderer[0], eV, "内部");
            var doorMidX = new Dictionary<Transform, float>();
            var doorSpan = new Dictionary<Transform, Vector2>();   // 문짝마다 닫힘 x 범위(톱니 겹침 포함)
            var doorTop = new Dictionary<Transform, SkinGrid>();   // 문짝마다 닫힘 자세의 가장 높은 면(열린 문 뚫음 검사)
            foreach (var (din, dout) in new[] { (doorInL, doorOutL), (doorInR, doorOutR) })
            {
                if (din == null || dout == null || doorSmr == null) { continue; }
                // 안쪽 · 바깥쪽 문은 톱니 가장자리로 맞물려 x 범위가 겹친다 — 겹친 곳 가운데를 경계로 문짝 가운데를 잡는다
                Vector2 si = DoorSpanX(doorSmr, din, eV), so = DoorSpanX(doorSmr, dout, eV);
                if (si.y <= si.x || so.y <= so.x) { continue; }
                doorSpan[din] = si; doorSpan[dout] = so;
                foreach (Transform dd in new[] { din, dout })
                {
                    int bi = System.Array.IndexOf(doorSmr.bones, dd);
                    BoneWeight[] bwts = doorSmr.sharedMesh.boneWeights;
                    doorTop[dd] = new SkinGrid(new Renderer[] { doorSmr }, eV, null, true, vi => vi < bwts.Length && BoneW(bwts[vi], bi) > 0.5f);
                }
                float sgn = Mathf.Sign(si.x + si.y);
                float aIn = Mathf.Min(Mathf.Abs(si.x), Mathf.Abs(si.y)), bIn = Mathf.Max(Mathf.Abs(si.x), Mathf.Abs(si.y));
                float aOut = Mathf.Min(Mathf.Abs(so.x), Mathf.Abs(so.y)), bOut = Mathf.Max(Mathf.Abs(so.x), Mathf.Abs(so.y));
                float seam = (bIn + aOut) * 0.5f;
                doorMidX[din] = sgn * (aIn + seam) * 0.5f;
                doorMidX[dout] = sgn * (seam + bOut) * 0.5f;
                log.Add($"문 경계 {sgn * seam:F2}: 안쪽 문 가운데 {doorMidX[din]:F2}, 바깥 문 가운데 {doorMidX[dout]:F2}");
            }
            // 문 열린 자세(문 클립 끝)를 잠깐 샘플해 문 뼈 행렬을 적고 되돌린다 — 문에 붙는 무장을 굴릴 각을 고를 때 쓴다
            // (무장은 기체 방향 그대로라 열린 문 면을 X자 꼬리날개가 뚫고 반대쪽으로 나오는 것이 있었다 — 2026-11-28 사용자 "기울여서 넣자")
            var doorClosedM = new Dictionary<Transform, Matrix4x4>(); var doorOpenM = new Dictionary<Transform, Matrix4x4>();
            {
                Animator modelAn = model.GetComponent<Animator>();
                var saved = model.GetComponentsInChildren<Transform>(true).Select(x => (x, x.localPosition, x.localRotation, x.localScale)).ToList();
                foreach (Transform d in new[] { doorInL, doorInR, doorOutL, doorOutR }) { if (d) { doorClosedM[d] = d.localToWorldMatrix; } }
                if (modelAn != null && modelAn.runtimeAnimatorController != null)
                {
                    foreach (AnimationClip c in modelAn.runtimeAnimatorController.animationClips) { if (c.name == "AAM ON f35 B" || c.name == "AGM ON f35 B") { c.SampleAnimation(model, c.length); } }
                }
                foreach (Transform d in new[] { doorInL, doorInR, doorOutL, doorOutR }) { if (d) { doorOpenM[d] = d.localToWorldMatrix; } }
                foreach (var sv in saved) { sv.x.localPosition = sv.localPosition; sv.x.localRotation = sv.localRotation; sv.x.localScale = sv.localScale; }
                foreach (Transform d in new[] { doorInR, doorOutR }) { if (d && doorOpenM.ContainsKey(d)) { log.Add($"문 {d.name} 열림 회전 {Quaternion.Angle(doorClosedM[d].rotation, doorOpenM[d].rotation):F0}°"); } }
            }
            var fitLog = new List<string>();
            // 무장창 바닥(문 바깥 면)은 가운데(z ≈ 0)가 깊고 앞뒤로 올라간다 — 긴 무장은 끝이 걸려 먼저 앞뒤로 옮겨 보고(최대 ±0.50 m, 5cm씩), 그래도 안 되면 줄인다(줄임이 우선 최소, 그다음 옮김 최소).
            // 반환: 배율, dz = 앞뒤 옮김. allowScale이 false(내려오는 레일 무장 — 레일 팔이 안에 있다)면 옮김만.
            float Fit(Renderer[] rs, Vector3 offset, Vector3 pivot, bool allowScale, bool allowRaise, string label, out float dz, out float dy, Quaternion roll = default, Vector3 rollAt = default, DoorCheck dc = null)
            {
                var pts = new List<Vector3>();
                foreach (Renderer r in rs)
                {
                    Vector3[] vs = WorldVerts(r);
                    if (vs == null) { continue; }
                    int step = Mathf.Max(1, vs.Length / 1500);
                    bool rolled = roll.w != 0f || roll.x != 0f || roll.y != 0f || roll.z != 0f;
                    for (int i = 0; i < vs.Length; i += step) { Vector3 lp0 = eV.InverseTransformPoint(vs[i]); if (rolled) { lp0 = rollAt + roll * (lp0 - rollAt); } pts.Add(lp0 + offset); }
                }
                bool Fits(float s, float d, float u)
                {
                    foreach (Vector3 p in pts)
                    {
                        Vector3 q = pivot + s * (p - pivot) + new Vector3(0f, u, d);
                        if (q.z < BayOpenZMin || q.z > BayOpenZMax) { return false; }   // 무장창 앞뒤 끝 밖(문이 열리면 몸체에 박힌다)
                        float sy = skin.At(q.x, q.z);
                        if (!float.IsNaN(sy) && q.y < sy + 0.03f) { return false; }   // 3cm 여유(문 틈 · 같은 높이 겹침으로 비치지 않게)
                        if (dc != null)
                        {
                            // 문에 고정(같이 돈다)이라 닫힌 자세에서 문짝을 안 뚫으면 열려도 안 뚫는다 — 그 문짝의 가장 높은 면(안쪽 면 · 갈빗대 · 가장자리 턱)보다 1cm 위
                            float fy = dc.Top.At(q.x, q.z);
                            if (!float.IsNaN(fy) && q.y < fy + 0.01f) { return false; }
                        }
                    }
                    return true;
                }
                // 우선: 배율 큰 것 → 옮김(앞뒤 + 위) 적은 것. 위로 올림은 문에 붙는 무장만(굵은 무장은 가운데를 문 점에 맞추면 아래 절반이 문 밖이다 — 윗부분은 닫혔을 때 몸체 안이라 안 보인다)
                float bestS = -1f, bestD = 0f, bestU = 0f, bestCost = float.MaxValue;
                for (int ui = 0; ui <= (allowRaise ? 4 : 0); ui++)
                {
                    float u = ui * 0.025f;   // 문 면에서 띄움 최대 10cm(문이 열렸을 때도 그만큼 — 더 띄우면 떠 보인다)
                    for (int n = 0; n <= 20; n++)
                    {
                        float d = (n + 1) / 2 * 0.05f * (n % 2 == 1 ? 1f : -1f);   // 0, +5, −5, +10, −10 … cm
                        float cost = Mathf.Abs(d) + u;
                        for (int k = 0; k <= (allowScale ? 40 : 0); k++)
                        {
                            float s = 1f - k * 0.01f;
                            if (s < bestS - 1e-4f || (Mathf.Abs(s - bestS) < 1e-4f && cost >= bestCost)) { break; }
                            if (Fits(s, d, u)) { bestS = s; bestD = d; bestU = u; bestCost = cost; break; }
                        }
                    }
                }
                if (bestS < 0f)
                {
                    dz = 0f; dy = 0f;
                    if (label != null) { fitLog.Add($"{label} 안 들어감(그대로)"); }
                    return label != null ? 1f : -1f;
                }
                dz = bestD; dy = bestU;
                if (label != null && (bestS < 1f || bestD != 0f || bestU != 0f)) { fitLog.Add($"{label} {bestS * 100f:F0}%{(bestD != 0f ? $" 앞뒤 {bestD * 100f:+0;-0}cm" : "")}{(bestU != 0f ? $" 위 {bestU * 100f:F0}cm" : "")}"); }
                return bestS;
            }
            var pdScale = new Dictionary<Transform, float>();
            foreach (Transform g in mountGroups)
            {
                Transform holder = g.Find("Weapons") ?? g;
                var mine = pods.Where(pd => pd.parent == holder).ToList();
                foreach (Transform pd in mine) { foreach (Renderer hw in pd.GetComponentsInChildren<Renderer>(true)) { if (IsMountHardware(hw)) { efRends.Add(hw); } } }
                if (BuiltInGroups.Contains(g.name.Trim()))
                {
                    // 내장 장비(2026-11-27 사용자 — ECM은 내장 설정): 무장창에 아무것도 넣지 않는다 — F-35B에서 모형 전부 숨김(문도 안 열림 — 아래 무장창 모듈 목록에서 뺀다)
                    foreach (Transform pd in mine) { foreach (Renderer hr in pd.GetComponentsInChildren<Renderer>(true)) { efRends.Add(hr); } }
                    continue;
                }
                var left = mine.Where(pd => LP(pd, eV).x < -0.5f).OrderBy(pd => LP(pd, eV).x).ToList();          // 바깥(더 왼쪽)부터
                var right = mine.Where(pd => LP(pd, eV).x > 0.5f).OrderByDescending(pd => LP(pd, eV).x).ToList();
                // 문에 붙이는 단위 = 무장 한 발(파일런이 아니라). 호넷 듀얼 런처(LAU-115 — 4AAM · QAAM 등)는 파일런 하나에 미사일 2발이라
                // 파일런째 재면 가운데가 두 발 사이로 잡혀 한 발은 문 밖에 떠 있었다(2026-11-28 사용자 "듀얼 런처를 무장 하나로 묶은 것 아냐?").
                // 첫 발은 파일런째 옮겨 그 발을 문 자리에 맞추고, 같은 파일런의 다른 발을 다른 문에 붙일 때는 그 발만 따로 옮긴다(파일런 다음 순서라 부모가 먼저 놓인다).
                var placedPd = new HashSet<Transform>();
                void Mount(Transform pd, Transform unit, float side, bool outer)
                {
                    Renderer[] ws = unit.GetComponentsInChildren<Renderer>(true).Where(x => !(x is ParticleSystemRenderer) && !IsMountHardware(x)).ToArray();
                    if (ws.Length == 0) { return; }
                    Bounds b = VertexBounds(ws, eV);   // 그 무장만(파일런 · 런처 · 어댑터 · 같은 파일런의 다른 발 제외)
                    Transform door = outer ? (side < 0 ? doorOutL : doorOutR) : (side < 0 ? doorInL : doorInR);
                    // 닿는 점 = 그 문짝 가운데의 안쪽 면(2026-11-28 사용자 "4개짜리 무장은 양쪽 도어에 나눠서" — 예전 고정 자리는 문 면에서 15~30cm 떠 있어 열리면 두 발이 가운데 허공에 몰려 보였다)
                    float mid = door != null && doorMidX.TryGetValue(door, out float mx) ? mx : side * (outer ? DoorOuterX : DoorInnerX);
                    // 굴림 각(무장 길이 축 = 기체 앞뒤 축) 0 ~ 75°(15° 단위) × 문짝 안 좌우 자리마다 맞춰 보고 크기가 가장 큰 것(같으면 덜 굴리고 덜 옮긴 것).
                    // 맞춤 조건에 '열린 문을 뚫지 않음'이 들어간다(2026-11-28 사용자 "꼬리날개 핀이 반대쪽으로 튀어나오는 미사일 — 기울여서 넣자": 무장은 기체 방향 그대로라 X자 날개가 휜 문짝을 뚫었다)
                    var raw = new List<Vector3>();
                    foreach (Renderer r in ws) { Vector3[] vs = WorldVerts(r); if (vs == null) { continue; } int st = Mathf.Max(1, vs.Length / 1500); for (int i = 0; i < vs.Length; i += st) { raw.Add(eV.InverseTransformPoint(vs[i]) - b.center); } }
                    DoorCheck dck = door != null && doorTop.ContainsKey(door) ? new DoorCheck { Top = doorTop[door] } : null;
                    // 문 면 기울기에 맞춰 기울인다(좌우 = 그 자리 안쪽 면 기울기, 앞뒤 = 무장 길이 80% 구간 양 끝 높이 차) — 무장 '위'가 문 면 법선을 향하게
                    Quaternion TiltAt(float x)
                    {
                        float hx = 0.12f, hz = Mathf.Max(0.3f, b.size.z * 0.4f);
                        float fl = doorFace.At(x - hx, BayZ), fr = doorFace.At(x + hx, BayZ), ff = doorFace.At(x, BayZ + hz), fb = doorFace.At(x, BayZ - hz);
                        float sx = float.IsNaN(fl) || float.IsNaN(fr) ? 0f : (fr - fl) / (2f * hx);
                        float sz = float.IsNaN(ff) || float.IsNaN(fb) ? 0f : (ff - fb) / (2f * hz);
                        Vector3 n = new Vector3(-Mathf.Clamp(sx, -0.6f, 0.6f), 1f, -Mathf.Clamp(sz, -0.3f, 0.3f)).normalized;
                        return Quaternion.FromToRotation(Vector3.up, n);
                    }
                    Vector3 ContactAt(float x)
                    {
                        float fy = doorFace.At(x, BayZ), sy0 = skin.At(x, BayZ);
                        float y = float.IsNaN(fy) ? (outer ? DoorOuterY : DoorInnerY) - 0.2f : fy;
                        if (!float.IsNaN(sy0)) { y = Mathf.Max(y, sy0 + 0.035f); }   // 바깥 면 검사 여유(3cm)보다 조금 위
                        return new Vector3(x, y, BayZ);
                    }
                    float HBOf(Quaternion qq) { float lo = 0f; foreach (Vector3 pr in raw) { lo = Mathf.Min(lo, (qq * pr).y); } return raw.Count > 0 ? -lo : b.center.y - b.min.y; }
                    Quaternion bestQ = Quaternion.identity;
                    float bestX = mid, bestSc = -1f, bestCost = float.MaxValue; int bestRoll = 0;
                    for (int ra = 0; ra < 90; ra += 15)
                    {
                        foreach (float dxu in new[] { 0f, -0.05f, 0.05f, -0.10f, 0.10f, -0.15f, -0.20f })
                        {
                            float x = mid + side * dxu;   // dxu < 0 = 기체 가운데 쪽
                            Quaternion qr = TiltAt(x) * Quaternion.AngleAxis(ra, Vector3.forward);
                            float hb = HBOf(qr);
                            Vector3 bc = new Vector3(b.center.x, b.center.y - hb, b.center.z);
                            Vector3 cc = ContactAt(x);
                            float s1 = Fit(ws, cc - bc, cc, true, true, null, out float dz1, out float dy1, qr, b.center, dck);
                            if (s1 < 0f) { continue; }
                            float cst = Mathf.Abs(dxu) + Mathf.Abs(dz1) + dy1 + ra * 0.002f;
                            if (s1 > bestSc + 1e-4f || (Mathf.Abs(s1 - bestSc) < 1e-4f && cst < bestCost)) { bestSc = s1; bestX = x; bestCost = cst; bestRoll = ra; bestQ = qr; }
                        }
                        if (bestSc >= 1f && ra == 0) { break; }   // 안 굴려도 원래 크기면 끝
                    }
                    Quaternion roll = bestSc >= 0f ? bestQ : TiltAt(mid);
                    float hB = HBOf(roll);
                    Vector3 bottomC = new Vector3(b.center.x, b.center.y - hB, b.center.z);
                    Vector3 contact = ContactAt(bestX);
                    Transform t = placedPd.Add(pd) ? pd : unit;
                    float sc = Fit(ws, contact - bottomC, contact, true, true, $"{g.name.Trim()}{(side < 0 ? "L" : "R")}{(outer ? " 바깥" : "")}{(Mathf.Abs(bestX - mid) > 1e-3f ? $" 좌우 {Mathf.Abs(bestX) - Mathf.Abs(mid):+0.00;-0.00}" : "")}{(bestRoll != 0 ? $" 굴림 {bestRoll}°" : "")}", out float dzs, out float dys, roll, b.center, dck);   // 아랫면 가운데 기준
                    contact.z += dzs; contact.y += dys;
                    float parentSc = t == pd ? 1f : (pdScale.TryGetValue(pd, out float ps) ? ps : 1f);
                    if (t == pd) { pdScale[pd] = sc; }
                    // 문을 따라가는 점 = 무장 가운데(문 면에서 반높이 위 — 문 뼈 기준이라 문이 열려도 면에서 같은 거리), 원점은 거기서 기체 기준으로 떨어진 만큼
                    Vector3 center = contact + new Vector3(0f, sc * hB, 0f);
                    Follow(t, door, center + sc * (roll * (LP(t, eV) - b.center)), roll * LR(t, eV), center, sc / parentSc, true);   // 문에 고정
                }
                if (RailGroups.Contains(g.name.Trim()))
                {
                    // 큰 발사기: 한쪽에 하나만 보이게 스윙 레일에 싣는다(안쪽 것). 같은 쪽 나머지는 렌더러를 숨기고 같은 레일을 따라가 발사 지점만 쓴다.
                    // 보조 포드(2026-11-27 사용자 — 캐패시터 포드처럼 쏘지 않는 것): 같은 묶음에 발사 지점이 든 포드가 있는데 이 포드엔 없으면
                    // 접힌 레일에 걸린 채 무장창 안에 고정(내려오지 않는다). 로켓처럼 묶음 전체에 발사 지점이 없으면(발사 지점이 포드 밖) 모두 내려온다.
                    bool HasLP(Transform pd) { return lpAll.Any(t => t.IsChildOf(pd)); }
                    bool groupFires = mine.Any(HasLP);
                    foreach (var (sideList, side) in new[] { (left, -1f), (right, 1f) })
                    {
                        if (sideList.Count == 0) { continue; }
                        Transform main = sideList[sideList.Count - 1];
                        bool support = groupFires && !HasLP(main);
                        Renderer[] ws = main.GetComponentsInChildren<Renderer>(true).Where(x => !(x is ParticleSystemRenderer) && !IsMountHardware(x)).ToArray();
                        if (ws.Length == 0) { continue; }
                        Bounds b = VertexBounds(ws, eV);
                        float h = b.size.y, len = b.size.z;
                        // 접힌 자리(무장 가운데): 무장 윗면을 늘 같은 높이(천장 − 경첩 핀 − 캐리어 핀)에 — 경첩 받침이 천장에 붙고 팔 길이가 무장마다 같아진다
                        Vector3 cs = new Vector3(side * RailX, RailStowTopY - h * 0.5f, BayZ);
                        float drop = RailStowTopY - RailDeployTopY;
                        float armLen = Mathf.Max(0.2f, drop / Mathf.Sin(RailMaxAngle * Mathf.Deg2Rad));
                        float a = Mathf.Min(len * 0.25f, 0.6f);   // 캐리어 핀 = 무장 가운데(+ po) ± a
                        // 닫힌 문 안에 들어가게: 앞뒤 옮김 · 줄임(천장에 붙은 윗면 가운데 기준). 레일 부품은 무장 모형 안이라 같이 줄어드는 만큼 거꾸로 키워 크기 · 핀 자리를 그대로 둔다
                        float mainSc = Fit(ws, cs - b.center, new Vector3(cs.x, RailStowTopY, cs.z), true, false, $"{g.name.Trim()}{(side < 0 ? "L" : "R")}{(support ? " 보조" : " 레일")}", out float dzr, out _);
                        cs.z += dzr;
                        // 레일만 뒤로(2026-11-29 사용자 "무장 위치는 그대로 두고 레일만 뒤로"): 앞 경첩(핀 + 팔 길이)이 무장창 천장 앞끝(RailHingeMaxZ)을 넘으면
                        // 캐리어 핀 두 개를 무장 안에서 뒤로 민다(po) — 경첩 · 받침 · 작동기가 같이 뒤로 간다. 평행 팔이라 내려오는 동작 · 무장 자리는 그대로.
                        // 뒤 핀이 무장 뒤끝(5cm 안쪽)을 넘으면 핀 간격(a)을 줄인다(최소 0.15)
                        float po = 0f;
                        if (!support && cs.z + a + armLen > RailHingeMaxZ)
                        {
                            float half = len * mainSc * 0.5f - 0.05f;
                            float f = RailHingeMaxZ - armLen - cs.z;              // 앞 핀 자리(무장 가운데 기준) 상한
                            a = Mathf.Max(0.15f, Mathf.Min(a, (f + half) * 0.5f));  // 뒤 핀(f − 2a)이 무장 뒤끝 안쪽
                            po = f - a;
                            railLog.Add($"{g.name.Trim()}{(side < 0 ? "L" : "R")} 핀 뒤로 {-po:F2}m");
                        }
                        int ri = railW.Count;
                        foreach (Transform pd in sideList)
                        {
                            Renderer[] pw = pd.GetComponentsInChildren<Renderer>(true).Where(x => !(x is ParticleSystemRenderer) && !IsMountHardware(x)).ToArray();
                            Bounds pb = pw.Length > 0 ? VertexBounds(pw, eV) : b;
                            Vector3 stow = LP(pd, eV) + (cs - pb.center);
                            float sc = 1f;
                            if (pd == main)
                            {
                                Vector3 piv = new Vector3(cs.x, RailStowTopY, cs.z);
                                sc = mainSc;
                                stow = piv + sc * (stow - piv);
                            }
                            Add(pd, stow, LR(pd, eV), Vector3.one * sc);   // 형식을 바꿀 때 놓는 자리(접힘)
                            if (pd != main) { foreach (Renderer hr in pd.GetComponentsInChildren<Renderer>(true)) { efRends.Add(hr); } }   // 같은 쪽 두 번째 · 세 번째는 숨김
                            if (support) { continue; }   // 보조 포드: 접힌 자리에 고정(앵커만)
                            railW.Add(pd);
                            railStow.Add(mt.InverseTransformPoint(eV.TransformPoint(stow)));
                            railRot.Add(Quaternion.Inverse(mt.rotation) * (eV.rotation * LR(pd, eV)));
                            railVec.Add(mt.InverseTransformVector(eV.TransformVector(new Vector3(0f, 0f, -armLen))));
                        }
                        // 레일 부품(Tools/aco_f35b_rail_model.py). 모두 무장 모형 안에 넣어 그 무장을 장착했을 때만 보이고, F-35B 전용 렌더러라 E/F에서는 꺼진다.
                        //  - 캐리어 빔 · 핀 받침 · 스웨이 브레이스: 무장에 고정(지금 E 자세 기준으로 놓으면 무장과 같이 움직인다)
                        //  - 천장 받침 · 팔 · 작동기: ACO_AnimatorMirror가 매 프레임 Model 기준으로 놓는다
                        float k = armLen / RailL0;
                        Quaternion vr = eV.rotation;
                        Vector3 topC = new Vector3(b.center.x, b.max.y, b.center.z);   // E 자세 무장 윗면 가운데
                        // 무장을 mainSc배(윗면 가운데 topC 기준) 하면 그 안의 부품도 같이 줄어든다 — 줄지 않아야 할 부품은 자리 · 크기를 1/mainSc로 미리 벌려 둔다
                        Vector3 Comp(Vector3 pE) { return topC + (pE - topC) / mainSc; }
                        void Fixed(string part, string nm, Vector3 posE, Vector3 scale, bool comp = true)
                        {
                            GameObject o = RailPart(main, RailPrefix + nm, RailMesh(part), comp ? scale / mainSc : scale, railMat);
                            o.transform.SetPositionAndRotation(eV.TransformPoint(comp ? Comp(posE) : posE), vr);
                            f35Rends.Add(o.GetComponent<Renderer>());
                        }
                        // 캐리어 빔을 몸통까지 내린다(2026-11-29 사용자 "레일에 다는 미사일 몸체가 레일에 붙지 않는다"): 빔 윗면은 무장 윗면(날개 · 핀 끝 포함 — 핀 · 팔 높이 기준) 그대로,
                        // 빔 중심선 아래 몸통 윗면까지의 틈만큼 빔을 아래로 늘인다(어댑터처럼 깊게). 몸통은 면으로 잰다(E 자세 — 실제 틈 = E 틈 × mainSc)
                        float[] beamZs = Enumerable.Range(0, 9).Select(q => topC.z + (po + (q / 4f - 1f) * (a + 0.08f)) / mainSc).ToArray();
                        float bodyTop = BodyTopUnder(ws, eV, topC.x, beamZs);
                        float gapReal = float.IsNaN(bodyTop) ? 0f : Mathf.Clamp((topC.y - bodyTop) * mainSc, 0f, 0.4f);
                        Fixed("Beam", "Beam", topC + new Vector3(0f, -gapReal, po), new Vector3(1f, 1f + gapReal / RailBeamH, 2f * a + 0.16f));
                        if (gapReal > 0.005f) { railLog.Add($"{g.name.Trim()}{(side < 0 ? "L" : "R")} 빔 {gapReal * 100f:F0}cm 내림"); }
                        foreach (float dz in new[] { a, -a }) { Fixed("Lug", dz > 0 ? "LugF" : "LugR", topC + new Vector3(0f, RailPinUp, po + dz), Vector3.one); }
                        foreach (float sx in new[] { 1f, -1f })
                        {
                            foreach (float sz in new[] { 1f, -1f })
                            {
                                Vector3 foot = topC + new Vector3(sx * RailSwayX, 0f, po / mainSc + sz * Mathf.Max(0.08f, a - 0.12f));
                                // 발이 무장 표면에 닿게(원통 무장은 아래로 늘인다). 면으로 잰다(2026-11-29 사용자 "뒤쪽 잡는 부분이 떠 있다" — 정점으로 재면
                                // 긴 원통엔 발 근처 정점이 없어 윗면 높이 · 12cm 상한에 걸려 최대 22cm 떴다). 발판 넓이만큼 몇 점 재서 가장 높은 면에 — 파고들지 않게
                                float swTop = float.NegativeInfinity;
                                foreach (float ox in new[] { -0.015f, 0f, 0.015f })
                                {
                                    float swY = BodyTopUnder(ws, eV, foot.x + ox, new[] { foot.z - 0.015f, foot.z, foot.z + 0.015f });
                                    if (!float.IsNaN(swY) && swY > swTop) { swTop = swY; }
                                }
                                foot.y = float.IsNegativeInfinity(swTop) ? b.max.y : Mathf.Clamp(swTop, b.max.y - 0.4f, b.max.y);
                                float sh = (RailSwayH + (b.max.y - foot.y)) / RailSwayH;
                                Fixed("Sway", $"Sway{(sx > 0 ? "R" : "L")}{(sz > 0 ? "F" : "B")}", foot, new Vector3(-sx, sh, 1f), false);   // 무장 표면에 붙은 것 — 무장과 같이 줄어든다   // 모델은 +X로 뻗는다 → 안쪽으로
                            }
                        }
                        // 움직이는 부품
                        Vector3 pinY = new Vector3(0f, RailStowTopY + RailPinUp - cs.y, 0f);   // 무장 가운데 → 캐리어 핀 높이
                        Vector3 hingeF = cs + pinY + new Vector3(0f, 0f, po + a + armLen);       // 접혔을 때 팔은 경첩에서 뒤로 눕는다
                        Vector3 hingeR = cs + pinY + new Vector3(0f, 0f, po - a + armLen);
                        Vector3 act = hingeF + new Vector3(0f, RailActUp * armLen, -RailActBack * armLen);   // 작동기 고정점(천장 안)
                        Vector3 ML(Vector3 pE) { return mt.InverseTransformPoint(eV.TransformPoint(pE)); }
                        Vector3 toWeaponE = b.center - cs;   // F-35B 접힌 자리(기체 기준) → 지금 무장(E 자세) 기준 — 보조 포드의 고정 부품 자리
                        Vector3 rodEye = hingeF + new Vector3(0f, 0f, -armLen * RailRodAt);   // 접혔을 때 앞 팔 로드 자리
                        void Moving(string part, string nm, int role, Vector3 pE, Vector3 qE, Vector3 scale)
                        {
                            GameObject o = RailPart(main, RailPrefix + nm, RailMesh(part), scale / mainSc, railMat);
                            f35Rends.Add(o.GetComponent<Renderer>());
                            if (support)
                            {
                                // 접힌 자세 그대로 무장 모형 안에 고정(무장과 함께 접힌 자리에 놓인다)
                                Vector3 sFrom = role == 3 ? rodEye : pE;
                                Vector3 sTo = role == 1 ? pE + new Vector3(0f, 0f, -1f) : role == 2 ? rodEye : role == 3 ? qE : pE;
                                Quaternion sRot = vr;
                                if (role != 0)
                                {
                                    Vector3 sDir = eV.rotation * (sTo - sFrom).normalized;
                                    sRot = Quaternion.LookRotation(sDir, Vector3.Cross(sDir, eV.right));
                                }
                                o.transform.SetPositionAndRotation(eV.TransformPoint(Comp(sFrom + toWeaponE)), sRot);
                                return;
                            }
                            o.transform.localPosition = Vector3.zero;   // 자리는 F-35B일 때 매 프레임 ACO_AnimatorMirror가 잡는다
                            railParts.Add(o.transform); railRole.Add(role); railOf.Add(ri);
                            railP.Add(ML(pE)); railQ.Add(ML(qE)); railPRot.Add(Quaternion.Inverse(mt.rotation) * vr);
                        }
                        Moving("Bracket", "BracketF", 0, hingeF, hingeF, Vector3.one);
                        Moving("Bracket", "BracketR", 0, hingeR, hingeR, Vector3.one);
                        Moving("Arm", "ArmF", 1, hingeF, hingeF, new Vector3(1f, 1f, k));
                        Moving("Arm", "ArmR", 1, hingeR, hingeR, new Vector3(1f, 1f, k));
                        Moving("Cylinder", "Cylinder", 2, act, hingeF, new Vector3(1f, 1f, k));
                        Moving("Rod", "Rod", 3, hingeF, act, new Vector3(1f, 1f, k));
                        railLog.Add($"{g.name.Trim()}{(side < 0 ? "L" : "R")}{(support ? " 보조(고정)" : "")} 팔 {armLen:F2}m 핀 ±{a:F2}");
                    }
                }
                var extraHidden = new List<Transform>();
                if (!RailGroups.Contains(g.name.Trim()))
                {
                    // 무장창에는 2발만 — 한 번에 4발을 장전하는 무장(SlotCount ≥ 4 — 4AGM · 4AAM)만 바깥쪽 문까지 4발(2026-11-27 사용자).
                    // 숨긴 것(한쪽 바깥 것)의 발사 지점은 아래 '나머지 발사 지점'으로 안쪽 문 자리를 따라간다
                    bool four = GroupSlots(special, origOfGroup[g]) >= 4;
                    foreach (var (sideList, side) in new[] { (left, -1f), (right, 1f) })
                    {
                        if (sideList.Count == 0) { continue; }
                        // 한쪽의 무장 한 발씩(바깥부터)
                        var units = new List<(Transform pd, Transform unit)>();
                        foreach (Transform pd in sideList) { foreach (Transform u in WeaponUnits(pd)) { units.Add((pd, u)); } }
                        units = units.OrderByDescending(u => Mathf.Abs(VertexBounds(UnitRends(u.unit), eV).center.x)).ToList();
                        if (units.Count == 0) { continue; }
                        var mounted = new List<(Transform pd, Transform unit)>();
                        if (units.Count >= 2 && four) { mounted.Add(units[1]); Mount(units[1].pd, units[1].unit, side, false); mounted.Add(units[0]); Mount(units[0].pd, units[0].unit, side, true); }   // 안쪽 먼저(파일런째 옮김)
                        else { mounted.Add(units[units.Count - 1]); Mount(units[units.Count - 1].pd, units[units.Count - 1].unit, side, false); }   // 안쪽 것 하나
                        foreach (var u in units)
                        {
                            if (mounted.Contains(u)) { continue; }
                            if (mounted.Any(mu => mu.pd == u.pd)) { foreach (Renderer hr in UnitRends(u.unit)) { efRends.Add(hr); } }   // 붙인 발과 같은 파일런의 다른 발 — 그 발만 숨김
                            else if (!extraHidden.Contains(u.pd)) { extraHidden.Add(u.pd); }
                        }
                    }
                }
                foreach (Transform hide in mine.Where(pd => Mathf.Abs(LP(pd, eV).x) <= 0.5f).Concat(extraHidden))
                {
                    foreach (Renderer hr in hide.GetComponentsInChildren<Renderer>(true)) { efRends.Add(hr); }   // 가운데 · 넘치는 것은 숨김
                }
            }
            pods = pods.Where(pd => anchorFor.ContainsKey(pd)).ToList();

            // 나머지 발사 지점(무장 모형 안에 없는 것): 안쪽 문 지점을 따라간다 — 문이 열리면 무장이 나오는 자리에서 쏜다
            var bayPts = new HashSet<Transform>();
            foreach (ACO_DFUNC_Missile m in root.GetComponentsInChildren<ACO_DFUNC_Missile>(true))
            {
                if (m.LaunchPoints == null) { continue; }
                foreach (Transform lp in m.LaunchPoints) { if (lp != null && lp != wl && lp != wr && !origPods.Any(pd => lp.IsChildOf(pd))) { bayPts.Add(lp); } }   // 무장 안 발사 지점은 복사본 무장 안 지점으로 바꿔 낀다
            }
            // (공용 지점은 옮기지 않는다 — F-35B 전용 지점을 못 만든 무장은 E 자리에서 쏜다. 2026-11-30 사용자 "발사 지점이 없으면 옮기지 말고 거기서 나오게")
            // F-35B 전용 발사 지점(2026-11-28 사용자 승인): 위 공용 지점은 여러 무장이 같이 써서 한쪽에 하나뿐이라 문마다 나눠 단 무장 · 레일 무장과 어긋났다.
            // 무장 모듈 · 슬롯마다 그 칸 무장 모형(F-35B에서 보이는 것) 아래에 지점을 만든다 — 문 · 레일을 따라 같이 움직인다. 형식을 바꾸면 ACO_AirframeVariant가 모듈 LaunchPoints를 바꿔 낀다.
            //  - 슬롯 i의 사라지는 모형(SlotReadyIndicators[i] — 4AAM)이 있으면 그 모형, 없으면 E 발사 지점 쪽(좌우)의 보이는 무장을 안쪽부터 돌아가며
            //  - 자리: 그 무장 가운데. 방향: E 지점 방향(무장 기준 — 문 · 레일과 같이 돈다)
            var lpMods = new List<ACO_DFUNC_Missile>(); var lpStart = new List<int>(); var lpCount = new List<int>(); var lpFlat = new List<Transform>();
            var lpLog = new List<string>();
            var efSet = new HashSet<Renderer>(efRends);
            if (special != null && special.Modules != null && special.ModuleVisuals != null)
            {
                for (int mi = 0; mi < special.Modules.Length && mi < special.ModuleVisuals.Length; mi++)
                {
                    var m = special.Modules[mi] as ACO_DFUNC_Missile;
                    GameObject vis = special.ModuleVisuals[mi];
                    if (m == null || vis == null || lpMods.Contains(m) || m.LaunchPoints == null || m.LaunchPoints.Length == 0) { continue; }
                    bool anyBay = m.LaunchPoints.Any(t => t != null && bayPts.Contains(t));
                    if (!anyBay && !m.LaunchPoints.Any(t => t != null && cloneOf.ContainsKey(t))) { continue; }
                    Transform visT = cloneOf.TryGetValue(vis.transform, out Transform vtc) ? vtc : vis.transform;   // 복사본 묶음
                    Transform holder = visT.Find("Weapons") ?? visT;
                    var units = new List<(Transform u, Bounds b)>();
                    foreach (Transform pd in pods.Where(pd => pd.parent == holder))
                    {
                        foreach (Transform u in WeaponUnits(pd))
                        {
                            Renderer[] ur = UnitRends(u);
                            if (ur.Length == 0 || ur.All(r => efSet.Contains(r))) { continue; }   // F-35B에서 숨긴 발
                            units.Add((u, VertexBounds(ur, eV)));
                        }
                    }
                    if (units.Count == 0 && anyBay) { lpLog.Add($"{m.name}: 보이는 무장 없음(공용 지점)"); }
                    int len = m.LaunchPoints.Length, n = Mathf.Max(len, m.SlotCount);
                    var arr = new Transform[n];
                    var sideUsed = new Dictionary<int, int>();
                    var desc = new List<string>();
                    for (int i = 0; i < n; i++)
                    {
                        Transform lpE = m.LaunchPoints[i % len];
                        if (lpE == null || !bayPts.Contains(lpE) || units.Count == 0) { arr[i] = lpE != null && cloneOf.TryGetValue(lpE, out Transform lpc) ? lpc : lpE; desc.Add(lpE != null && cloneOf.ContainsKey(lpE) ? "복사본" : "="); continue; }   // 무장 안 지점 → 복사본 것(없으면 E 자리에서)
                        (Transform u, Bounds b) pick = default;
                        GameObject ind = m.SlotReadyIndicators != null && i < m.SlotReadyIndicators.Length ? m.SlotReadyIndicators[i] : null;
                        Transform indT = ind != null && cloneOf.TryGetValue(ind.transform, out Transform itc) ? itc : null;   // 복사본의 잔탄 표시
                        if (indT != null) { pick = units.FirstOrDefault(x => x.u == indT || x.u.IsChildOf(indT) || indT.IsChildOf(x.u)); }
                        if (pick.u == null)
                        {
                            int side = LP(lpE, eV).x < 0f ? -1 : 1;
                            var same = units.Where(x => Mathf.Sign(x.b.center.x) == side).OrderBy(x => Mathf.Abs(x.b.center.x)).ToList();
                            if (same.Count == 0) { same = units.OrderBy(x => Vector3.Distance(x.b.center, LP(lpE, eV))).ToList(); }
                            sideUsed.TryGetValue(side, out int k);
                            sideUsed[side] = k + 1;
                            pick = same[k % same.Count];
                        }
                        Vector3 posE = pick.b.center;   // 무장 가운데(같은 무장을 여러 슬롯이 써도 같은 자리)
                        var go = new GameObject($"{LpPrefix}{m.name}_{i}");
                        go.transform.SetParent(pick.u, false);
                        go.transform.SetPositionAndRotation(eV.TransformPoint(posE), lpE.rotation);
                        go.transform.localScale = Vector3.one;
                        arr[i] = go.transform;
                        desc.Add($"{pick.u.name}({posE.x:F2},{posE.z:F2})");
                    }
                    lpMods.Add(m); lpStart.Add(lpFlat.Count); lpCount.Add(n); lpFlat.AddRange(arr);
                    lpLog.Add($"{m.name}: " + string.Join(" ", desc));
                }
            }
            p.LaunchModules = lpMods.ToArray(); p.LaunchStart = lpStart.ToArray(); p.LaunchCount = lpCount.ToArray(); p.LaunchPointsFlat = lpFlat.ToArray();
            p.LaunchVehicleForward = true;   // 문에 고정된 무장은 문과 같이 기울어(앞 3~5° · 굴림) 탄은 기체 방향으로 낸다 — 자리만 무장 가운데
            log.Add($"F-35B 발사 지점: 모듈 {lpMods.Count}개 — " + string.Join(" / ", lpLog));

            // ── 무장 모형 자리 잡기 · 레일 애니메이션(6-380): 복사본(F-35B 전용 무장 모형)을 정한 자리에 놓고 문에 고정된 무장은 문 뼈 밑에, 레일 무장은 레일 받침(Model/F35B_Rails — 애니메이터가 움직인다) 밑에
            //    그대로 둔다(형식 전환 때 옮기지 않는다). 레일 팔 · 받침 · 작동기도 F35B_Rails 아래 — 레일 층 클립이 움직인다(매 프레임 스크립트로 놓던 대당 0.16~0.7 ms를 없앴다).
            Transform railRoot = new GameObject(RailRootName).transform;
            railRoot.SetParent(mt, false);
            var attachTo = new Dictionary<Transform, Transform>();
            var attachLocal = new Dictionary<Transform, (Vector3 p, Quaternion r, Vector3 s)>();
            var attachedObjs = new List<GameObject>(); var attachedOf = new List<int>();
            Transform GroupOf(Transform x) { return mountGroups.FirstOrDefault(g => x == g || x.IsChildOf(g)); }
            void AddAttached(GameObject o, Transform g)
            {
                // g = 복사본 묶음 → 그 E 원본 묶음을 쓰는 모듈 번호(같은 묶음을 여러 모듈이 쓰면 모두)
                if (special == null || special.ModuleVisuals == null || g == null || !origOfGroup.TryGetValue(g, out Transform og)) { return; }
                for (int mi = 0; mi < special.ModuleVisuals.Length; mi++) { if (special.ModuleVisuals[mi] != null && special.ModuleVisuals[mi].transform == og) { attachedObjs.Add(o); attachedOf.Add(mi); } }
            }
            var wvParts = parts.Where(x => x.IsChildOf(wvF)).ToList();
            var wvGroup = wvParts.ToDictionary(x => x, GroupOf);
            // 1) 정한 자리로(앵커 자리 · 배율 — 파일런 다음에 그 안의 무장 한 발)
            foreach (Transform x in wvParts)
            {
                Transform a = anchorFor[x];
                Vector3 home = x.localScale;
                x.SetPositionAndRotation(a.position, a.rotation);
                x.localScale = Vector3.Scale(home, a.localScale);
            }
            // 2) 문에 고정된 무장 → 문 뼈(문이 닫힌 기본 자세에서 앵커 자리 = 문 고정 자리)
            for (int i = 0; i < followers.Count; i++) { if (followRigid[i] && followDoors[i] != null) { attachTo[followers[i]] = followDoors[i]; } }
            // 3) 레일 무장 → 레일마다 받침(접힌 자리 · 자세 — Model 기준, F35B_Rails는 Model과 같은 자리)
            var carriers = new List<Transform>();
            for (int i = 0; i < railW.Count; i++)
            {
                Transform c = new GameObject($"{RailPrefix}Carrier{i}_{railW[i].name}").transform;
                c.SetParent(railRoot, false);
                c.localPosition = railStow[i]; c.localRotation = railRot[i]; c.localScale = Vector3.one;
                carriers.Add(c);
                attachTo[railW[i]] = c;
            }
            // 4) 움직이는 레일 부품 → F35B_Rails(접힌 자세로 놓고 옮긴다 — 크기는 무장 모형 안에서 정한 그대로)
            Vector3 axisM = mt.InverseTransformDirection(eV.right).normalized;
            Vector3 rightW = mt.TransformDirection(axisM).normalized;
            bool PartPose(int j, Quaternion q, out Vector3 pos, out Quaternion rot)
            {
                pos = railP[j]; rot = railPRot[j];
                if (railRole[j] == 0) { return true; }
                Vector3 vec = q * railVec[railOf[j]];
                Vector3 from, to;
                if (railRole[j] == 1) { from = railP[j]; to = railP[j] + vec; }
                else if (railRole[j] == 2) { from = railP[j]; to = railQ[j] + vec * RailRodAt; }
                else { from = railP[j] + vec * RailRodAt; to = railQ[j]; }
                Vector3 d = to - from;
                if (d.sqrMagnitude < 1e-8f) { return false; }
                pos = from;
                rot = Quaternion.LookRotation(d, Vector3.Cross(d, axisM));   // Model 기준(F35B_Rails 로컬) — 옆(x)이 늘 회전축
                return true;
            }
            for (int j = 0; j < railParts.Count; j++)
            {
                Transform part = railParts[j];
                Transform g = GroupOf(part);
                PartPose(j, Quaternion.identity, out Vector3 pp, out Quaternion pr);
                part.SetPositionAndRotation(mt.TransformPoint(pp), mt.rotation * pr);
                part.SetParent(railRoot, true);
                part.name = $"{part.name}_{railOf[j]:00}_{j:000}";   // 한 묶음 아래 같은 이름(ArmF …)이 겹치면 클립 경로가 하나로 합쳐진다 — 레일 · 부품 번호를 붙인다(새로 만드는 부품)
                part.gameObject.SetActive(false);   // 장착한 무장일 때만 켠다(ACO_DFUNC_Special.ModuleAttached — 묶음 안에 있을 때처럼 기본은 안 보임)
                AddAttached(part.gameObject, g);
            }
            // 5) 문 뼈 · 레일 받침 밑으로(파일런 먼저 — 그 안의 무장 한 발은 파일런을 따라 움직인 뒤 따로 붙는다). 묶음 밖이라 장착 무장일 때만 켜게 따로 적는다(기본은 꺼 둠)
            //    붙일 때 빈 받침(…_Mount)을 끼운다: 장착 무장 켜고 끄기(ModuleAttached)는 받침이, 무장 자신의 켜짐은 잔탄 표시(SlotReadyIndicators)가 맡는다.
            //    (2026-11-30 디버깅: 무장을 바로 붙이면 둘이 같은 activeSelf를 써서, 안 고른 무장이라 끈 상태가 잔탄 '빈 칸'으로 E에 옮겨 E 날개 AIM-120D가 사라졌다)
            var mounts = new List<Transform>();
            foreach (Transform x in wvParts)
            {
                if (!attachTo.TryGetValue(x, out Transform to)) { continue; }
                Transform mount = new GameObject(x.name + "_Mount").transform;
                mount.SetParent(to, false);
                mount.SetPositionAndRotation(x.position, x.rotation);
                mount.localScale = Vector3.one;
                x.SetParent(mount, true);
                attachLocal[x] = (x.localPosition, x.localRotation, x.localScale);
                AddAttached(mount.gameObject, wvGroup[x]);
                mounts.Add(mount);
            }
            foreach (Transform m in mounts) { m.gameObject.SetActive(false); }
            // 6) 복사본은 형식 전환 때 옮기지 않는다 — 공용 부품 목록 · 앵커에서 뺀다
            foreach (Transform x in wvParts)
            {
                parts.Remove(x);
                if (anchorFor.TryGetValue(x, out Transform ax) && ax != null) { Object.DestroyImmediate(ax.gameObject); }
                anchorFor.Remove(x);
            }
            // 7) 이 형식의 특수무장 묶음 · 묶음 밖 조각(형식 전환 때 ACO_AirframeVariant가 ACO_DFUNC_Special에 바꿔 낀다). E 묶음 쪽은 비운다(지난 판 값 정리)
            if (special != null)
            {
                p.SpecialVisuals = special.ModuleVisuals.Select(g => g != null && cloneOf.TryGetValue(g.transform, out Transform cgt) ? cgt.gameObject : null).ToArray();
                p.SpecialExtra = attachedObjs.ToArray(); p.SpecialExtraOf = attachedOf.ToArray();
                p.SpecialVisualsSig = special.ModuleVisuals.Select(g => g != null ? GroupSig(g.transform) : "").ToArray();
                special.ModuleAttached = new GameObject[0]; special.ModuleAttachedOf = new int[0];
                UdonSharpEditorUtility.CopyProxyToUdon(special);
                v.Special = special;
            }
            // 8) 무장 모형에 딸린 효과(발사 불꽃 · 발사 소리 · 레이저 빛 · 잔탄 표시)를 복사본 것으로 — 형식 전환 때 바꿔 낀다
            {
                T Map<T>(T c) where T : Component { return c != null && cloneOf.TryGetValue(c.transform, out Transform ct) ? ct.GetComponent<T>() : null; }
                GameObject MapGo(GameObject o) { return o != null && cloneOf.TryGetValue(o.transform, out Transform ot) ? ot.gameObject : null; }
                var fxMods = new List<ACO_DFUNC_Missile>(); var fxFlash = new List<ParticleSystem>(); var fxSound = new List<AudioSource>(); var fxGlow = new List<GameObject>();
                var fxFlStart = new List<int>(); var fxFlCount = new List<int>(); var fxFlFlat = new List<ParticleSystem>();
                var fxIndStart = new List<int>(); var fxIndCount = new List<int>(); var fxIndFlat = new List<GameObject>();
                var fxLog = new List<string>();
                foreach (ACO_DFUNC_Missile m in root.GetComponentsInChildren<ACO_DFUNC_Missile>(true))
                {
                    ParticleSystem fl = Map(m.LaunchFlash); AudioSource so = Map(m.LaunchSound); GameObject gl = MapGo(m.LaserGlow);
                    ParticleSystem[] fls = m.LaunchFlashes != null && m.LaunchFlashes.Any(x => Map(x) != null) ? m.LaunchFlashes.Select(x => Map(x) ?? x).ToArray() : null;
                    GameObject[] ind = m.SlotReadyIndicators != null && m.SlotReadyIndicators.Any(x => MapGo(x) != null) ? m.SlotReadyIndicators.Select(x => MapGo(x) ?? x).ToArray() : null;
                    if (fl == null && so == null && gl == null && fls == null && ind == null) { continue; }
                    fxMods.Add(m); fxFlash.Add(fl); fxSound.Add(so); fxGlow.Add(gl);
                    fxFlStart.Add(fxFlFlat.Count); fxFlCount.Add(fls != null ? fls.Length : 0); if (fls != null) { fxFlFlat.AddRange(fls); }
                    fxIndStart.Add(fxIndFlat.Count); fxIndCount.Add(ind != null ? ind.Length : 0); if (ind != null) { fxIndFlat.AddRange(ind); }
                    fxLog.Add($"{m.name}({(fl ? "불꽃 " : "")}{(fls != null ? $"불꽃{fls.Length} " : "")}{(so ? "소리 " : "")}{(gl ? "레이저 " : "")}{(ind != null ? $"잔탄{ind.Length}" : "")})".Replace(" )", ")"));
                }
                p.FxModules = fxMods.ToArray(); p.FxLaunchFlash = fxFlash.ToArray(); p.FxLaunchSound = fxSound.ToArray(); p.FxLaserGlow = fxGlow.ToArray();
                p.FxFlashStart = fxFlStart.ToArray(); p.FxFlashCount = fxFlCount.ToArray(); p.FxFlashesFlat = fxFlFlat.ToArray();
                p.FxIndStart = fxIndStart.ToArray(); p.FxIndCount = fxIndCount.ToArray(); p.FxIndFlat = fxIndFlat.ToArray();
                log.Add("F-35B 무장 효과: " + (fxLog.Count > 0 ? string.Join(", ", fxLog) : "없음"));
            }
            if (Mathf.Abs(mt.lossyScale.x - mt.lossyScale.y) > 1e-4f || Mathf.Abs(mt.lossyScale.x - mt.lossyScale.z) > 1e-4f) { log.Add($"레일: 모델 크기가 고르지 않습니다({mt.lossyScale}) — 레일 팔 방향이 틀어질 수 있습니다"); }
            // 7) 레일 층 클립(0 접힘 ~ 1 다 내림 — ACO_AnimatorMirror가 RailParam으로 재생 위치를 넣는다). 팔 각도 = 최대 각 × SmoothStep(예전 스크립트와 같은 움직임)
            {
                var clip = RailDeployClip();
                var posKeys = new Dictionary<Transform, Vector3[]>(); var rotKeys = new Dictionary<Transform, Quaternion[]>();
                for (int i = 0; i < carriers.Count; i++) { posKeys[carriers[i]] = new Vector3[RailKeys + 1]; }
                for (int j = 0; j < railParts.Count; j++) { if (railRole[j] != 0) { posKeys[railParts[j]] = new Vector3[RailKeys + 1]; rotKeys[railParts[j]] = new Quaternion[RailKeys + 1]; } }
                for (int k = 0; k <= RailKeys; k++)
                {
                    float a = RailMaxAngle * Mathf.SmoothStep(0f, 1f, k / (float)RailKeys);
                    Quaternion q = Quaternion.AngleAxis(-a, axisM);
                    for (int i = 0; i < carriers.Count; i++) { Vector3 v0 = railVec[i]; posKeys[carriers[i]][k] = railStow[i] + (q * v0 - v0); }
                    for (int j = 0; j < railParts.Count; j++)
                    {
                        if (railRole[j] == 0) { continue; }
                        Transform part = railParts[j];
                        if (!PartPose(j, q, out Vector3 pp, out Quaternion pr)) { pp = k > 0 ? posKeys[part][k - 1] : part.localPosition; pr = k > 0 ? rotKeys[part][k - 1] : part.localRotation; }
                        posKeys[part][k] = pp; rotKeys[part][k] = pr;
                    }
                }
                foreach (var kv in posKeys) { SetRailCurves(clip, AnimationUtility.CalculateTransformPath(kv.Key, mt), kv.Value, rotKeys.TryGetValue(kv.Key, out Quaternion[] rq) ? rq : null); }
                EditorUtility.SetDirty(clip);
                BuildRailLayer((UnityEditor.Animations.AnimatorController)ctrl, clip);
                log.Add($"레일 애니메이션: 받침 {carriers.Count} · 부품 {railParts.Count(x => x != null)} · 붙임 {attachLocal.Count}(문 {attachLocal.Count - carriers.Count})");
            }
            // 복사본의 숨길 것(파일런 · 런처 · Base · 소모품 · 무장창에 안 넣는 발)은 렌더러를 꺼 둔 채 둔다 — 형식 목록(E/F 렌더러)에는 E 원본만
            int cloneOff = 0;
            foreach (Renderer r in efRends.Where(r => r != null && r.transform.IsChildOf(model.transform)).ToList()) { r.enabled = false; cloneOff++; }
            efRends = efRends.Where(r => r != null && !r.transform.IsChildOf(model.transform)).ToList();
            log.Add($"F-35B 무장 모형: 묶음 {cloneGroups.Count} · 문 · 레일에 붙임 {attachLocal.Count} · 숨긴 렌더러 {cloneOff}");

            foreach (ACO_AirframeProfile ef in new[] { v.Profiles[0], v.Profiles[1] })
            {
                ef.Objects = (ef.Objects ?? new GameObject[0]).Where(o => o != null && (wv == null || o != wv.gameObject) && !efInactive.Contains(o)).ToArray();
                ef.Objects = Merge(ef.Objects, efObjs);
                ef.Renderers = efRends.Distinct().ToArray();
                UdonSharpEditorUtility.CopyProxyToUdon(ef);
            }

            // ── 모델 높이(바퀴가 갑판에 닿게 — 위 ModelLift) ──
            pt.position += eV.up * ModelLift;
            foreach (WheelCollider ew in eWheels)
            {
                if (!anchorFor.TryGetValue(ew.transform, out Transform wa)) { continue; }
                bool noseWheel = LP(ew.transform, eV).z > 1f;
                wa.position -= eV.up * (ModelLift + (noseWheel ? NoseWheelDrop : 0f));
            }
            Transform comPart = E("SaccAirVehicle/CenterOfMass");
            if (comPart && anchorFor.TryGetValue(comPart, out Transform comA))
            {
                // 무게중심 높이는 E와 같게(2026-11-29 사용자 "35 무게중심을 낮춰줘" — HF 값은 E보다 0.68 m 높아 조종사 눈 바로 0.9 m 아래에서 롤 축이 돌았다).
                // 앞뒤 · 좌우는 HF 그대로. comPart는 E 자리(프리팹은 E 상태로 저장)
                Vector3 lc = eV.InverseTransformPoint(comA.position);
                lc.y = ComMatchE ? eV.InverseTransformPoint(comPart.position).y : lc.y - ModelLift;
                comA.position = eV.TransformPoint(lc);
            }

            // ── 앵커 배열 정리(공용 부품 순서) ──
            // 다른 형식(F-14 등)이 쓰는 공용 부품 · 앵커는 그대로 두고 합친다(6-411 — 예전엔 목록을 통째로 바꿔 뒤 형식 앵커가 어긋났다)
            ACO_AirframeInstaller.SetProfileAnchors(v, p, parts, anchorFor);
            foreach (ACO_AirframeProfile ef in new[] { v.Profiles[0], v.Profiles[1] }) { ef.Anchors = new Transform[0]; ef.ProbeTip = null; ef.LaserOrigin = null; ef.SpecialVisuals = new GameObject[0]; ef.SpecialExtra = new GameObject[0]; ef.SpecialExtraOf = new int[0]; ef.FxModules = new ACO_DFUNC_Missile[0]; ACO_AirframeInstaller.ApplyTraits(ef, ef.TypeId); UdonSharpEditorUtility.CopyProxyToUdon(ef); }
            v.Wheels = eWheels;
            p.WheelRadius = radius.ToArray();

            // ── 프로필 값 ──
            p.TypeId = TypeF35B;
            p.NameKey = "flow.airframe.f35b"; p.NameFallback = "F-35B";
            p.SeatKey = "flow.btn.airframe.e"; p.SeatFallback = "1-SEAT";
            p.TraitKey = "flow.airframe.f35b.trait"; p.TraitFallback = "VTOL · AGILE BUT THIN ARMOR";   // 기체 선택 창 특징(6-375)
            ACO_AirframeInstaller.ApplyTraits(p, TypeF35B);   // 기종 탭 특성란(2026-11-28)
            p.TwoSeat = false;
            p.Objects = new[] { model, cols };
            p.Renderers = f35Rends.ToArray();
            p.InheritSav = false;
            p.ThrottleStrength = hSav.ThrottleStrength; p.AfterburnerThrustMulti = AbMul;
            p.AccelerationResponse = hSav.AccelerationResponse; p.EngineSpoolDownSpeedMulti = hSav.EngineSpoolDownSpeedMulti;
            // 회전(조종 세기 · 일반 비행 추력편향)은 E와 같게(2026-11-27 사용자 — 롤이 강하고 피치가 약함): SAV는 시작할 때 E 충돌체로 관성을 정해 두고
            // 다시 계산하지 않아 F-35B도 E 관성을 쓰는데, HF 세기(피치 4 · 롤 160)는 HF 관성용이라 E 대비 피치 40% · 롤 2.7배였다. 저속 모드 추력편향(VTOL…)은 HF 그대로
            p.PitchStrength = eSav.PitchStrength; p.YawStrength = eSav.YawStrength; p.RollStrength = eSav.RollStrength;
            p.PitchStrength *= ManeuverMul; p.RollStrength *= ManeuverMul;   // 기종 탭 균형(2026-11-28): 피치 · 롤 E × 1.08(예전 롤 × 0.9를 바꿈)
            p.PitchThrustVecMulti = eSav.PitchThrustVecMulti; p.YawThrustVecMulti = eSav.YawThrustVecMulti; p.RollThrustVecMulti = eSav.RollThrustVecMulti;
            // 양력은 E와 같게(2026-11-28 사용자 "35 스톨이 너무 쉽게 걸린다 — 양력도 올려줘"): HF 값(Lift 0.000075 · MaxLift 6)은 E(0.00016 · 16)의 절반이라
            // 같은 속도 · G에 받음각이 훨씬 커져 실속각(25°)에 금방 닿았다. 속도 양력은 둘 중 큰 것, 공기 저항은 HF 그대로
            ACO_AirframeProfile pE = v.Profiles[0];
            bool eOk = pE != null && !pE.InheritSav;
            p.Lift = eOk ? pE.Lift : eSav.Lift; p.MaxLift = eOk ? pE.MaxLift : eSav.MaxLift;
            p.VelLift = Mathf.Max(hSav.VelLift, eOk ? pE.VelLift : eSav.VelLift); p.VelLiftMax = Mathf.Max(hSav.VelLiftMax, eOk ? pE.VelLiftMax : eSav.VelLiftMax);
            p.AirFriction = hSav.AirFriction;
            p.MaxGs = eSav.MaxGs;                       // 리미터(ACO 40G 아케이드)는 E와 같게
            p.FullFuel = eSav.Fuel; p.FuelConsumption = eSav.FuelConsumption;   // 연료 표시 E와 같게
            p.FullHealth = (v.Profiles[0] != null && v.Profiles[0].FullHealth > 0f ? v.Profiles[0].FullHealth : eSav.Health) * HealthMul;   // 체력 E × 0.85(2026-11-28)
            p.Price = Price; p.UnlockId = UnlockId;   // 기종 탭: 사야 고를 수 있다
            p.PrestigeRequired = PrestigeRequired;      // ★1부터 살 수 있다(보유하면 조건 없음)
            p.VTOLEnabled = true;                       // 저속 모드(3단계 — ACO_StovlControl이 노즐을 돌린다)
            p.VTOLAllowAfterburner = false;             // 노즐이 아래로 돌면 애프터버너 없음(6-372)
            p.VTOLThrottleStrengthMulti = hSav.VTOLThrottleStrengthMulti;
            p.VTOLPitchThrustVecMulti = hSav.VTOLPitchThrustVecMulti; p.VTOLYawThrustVecMulti = hSav.VTOLYawThrustVecMulti; p.VTOLRollThrustVecMulti = hSav.VTOLRollThrustVecMulti;
            p.VTOLMaxAngle = hSav.VTOLMaxAngle; p.VTOLLoseControlSpeed = hSav.VTOLLoseControlSpeed;
            p.HasInertia = false;
            p.ModelAnimator = model.GetComponent<Animator>();
            p.HasCatapult = false; p.HasHook = false; p.Stovl = true;   // 3단계(2026-11-27 승인): 캐터펄트 · 후크 없음 — 수직 · 짧은 이륙, 수직 착륙
            p.PaintSupported = true; p.DecalSupported = false; p.MarksSupported = false;
            // E의 LEX 위치등(NavLight? (1))은 날개 끝과 같은 만큼 옮겨져 F-35B 동체 속(x ±0.13)에 묻혀 있었다 — F-35B에는 LEX가 없어 끈다(6-419)
            var hideF35 = new List<Renderer>();
            foreach (string n in new[] { "EffectsController/AttachedEffects/NavLightL (1)", "EffectsController/AttachedEffects/NavLightR (1)" })
            {
                Transform t = E(n); Renderer r = t != null ? t.GetComponent<Renderer>() : null;
                if (r != null) { hideF35.Add(r); }
            }
            p.HideShared = hideF35.ToArray();
            // 급유 프로브 끝: HF 프로브 노즐 끝 표시점(probe enpty — 프로브 애니메이션을 따라 나온다) 아래. 형식 전환 때 ACO_DFUNC_Support.ProbeTip을 이것으로.
            // ProbeTip은 드로그 맨 앞(끝 뼈 — 호스 연결부)이 오는 점이라 노즐보다 ProbeDrogueReach 앞(다 편 자세의 기체 앞쪽) — 노즐이 바스켓 안 연결부에 들어간다
            // (2026-11-30 사용자 "드로그를 갖다 대서 위치 확인": 노즐 끝에 두면 드로그 몸통을 1 m 넘게 뚫었다. E 호넷도 노즐 8.41 → ProbeTip 9.54로 1.13 m 앞)
            Transform hfTip = model.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == ProbeTipBone);
            if (hfTip != null)
            {
                Transform pt2 = new GameObject(ProbeTipName).transform;
                pt2.SetParent(hfTip, false);
                Animator pan = model.GetComponent<Animator>();
                AnimationClip probeClip = pan != null && pan.runtimeAnimatorController != null ? pan.runtimeAnimatorController.animationClips.FirstOrDefault(c => c.name == "probe") : null;
                var savedP = model.GetComponentsInChildren<Transform>(true).Select(x => (x, x.localPosition, x.localRotation, x.localScale)).ToList();
                if (probeClip != null) { probeClip.SampleAnimation(model, probeClip.length); }   // 다 편 자세에서
                pt2.position = hfTip.position + eV.forward * ProbeDrogueReach;
                Vector3 tipLocal = pt2.localPosition;
                foreach (var sv in savedP) { sv.x.localPosition = sv.localPosition; sv.x.localRotation = sv.localRotation; sv.x.localScale = sv.localScale; }
                pt2.localPosition = tipLocal; pt2.localRotation = Quaternion.identity;
                p.ProbeTip = pt2;
                if (probeClip == null) { log.Add("급유 프로브 클립(probe)이 없어 접힌 자세 기준으로 프로브 끝을 놓았습니다"); }
            }
            else { p.ProbeTip = null; log.Add($"급유 프로브 끝({ProbeTipBone})을 찾지 못했습니다 — 급유 호스가 E 프로브 자리에 붙습니다"); }
            // 조준 레이저(지원 다이얼): E 타게팅 포드는 F-35B에서 숨기므로 기수 아래 EOTS 창(EOTS 뼈 끝)에서 나간다(2026-11-30 사용자 "35B의 EOTS 자리로 레이저를")
            Transform eots = model.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == EotsBone);
            Transform eotsEnd = eots != null ? eots.Find(EotsBone + "_end") : null;
            if (eots != null)
            {
                Transform lo = new GameObject(LaserOriginName).transform;
                lo.SetParent(eots, false);
                lo.position = eotsEnd != null ? eotsEnd.position : eots.position;
                lo.rotation = eV.rotation;
                p.LaserOrigin = lo;
            }
            else { p.LaserOrigin = null; log.Add($"EOTS 뼈({EotsBone})를 찾지 못했습니다 — 조준 레이저가 E 타게팅 포드 자리에서 나갑니다"); }
            v.Support = root.GetComponentInChildren<ACO_DFUNC_Support>(true);   // 4단계: 도장 4a(6-376) · 표시 4b · 데칼 4c

            // ── 애니메이터 복사 · 무장창 문 ──
            ACO_AnimatorMirror mir = model.GetComponent<ACO_AnimatorMirror>();
            if (mir == null) { mir = model.AddUdonSharpComponent<ACO_AnimatorMirror>(); }
            mir.Source = eV.GetComponent<Animator>();
            mir.Target = model.GetComponent<Animator>();
            // 꺼질 때 기본 자세로(2026-12-03 — 기어를 올린 채 모델이 꺼졌다 켜지면(리스폰 · 재출격) 애니메이터가 올린 자세를 기본값으로 다시 잡아
            // 기어 레이어 instantgeardown(빈 상태 · Write Defaults)이 올린 자세를 써 넣었다 — 기어를 내려도 올라간 채로 보였다)
            if (mir.Target != null) { mir.Target.writeDefaultValuesOnDisable = true; }
            mir.ForceFalse = new[] { "hashigo" };   // 사다리는 접어 둔다
            // HF 시동 순서 · 화면 배경 · 계기판 켜짐(E 애니메이터엔 EngineStarting이 없다), 급유 프로브(급유기가 SAV 애니메이터 PROBE를 켠다 → HF probe — 2026-11-30 사용자 "35용 급유 프로브")
            mir.AliasFrom = new[] { "EngineOn", "PROBE" }; mir.AliasTo = new[] { "EngineStarting", "probe" };
            // 계기판 숫자(HF AnimatorFloatToTMP와 같은 값): 노즐 각도 두 곳(vtolangle 0~1 → 0~90°) · 엔진 출력(throttle 0~1 → 0~100%)
            var ftTexts = new List<TMPro.TextMeshPro>(); var ftParams = new List<string>(); var ftScale = new List<float>(); var ftOffset = new List<float>();
            foreach (var (path, prm, sc) in new[] { ("InVehicleOnly/STOVL UI/inpt/vtol inpt", "vtolangle", 90f), ("InVehicleOnly/STOVL UI/inpt/vtol inpt (1)", "vtolangle", 90f), ("InVehicleOnly/MFD ENGINE/engine inpt", "engineoutput", 100f) })   // ENGINE PW = 실제 엔진 출력(HUD THR은 조종사 입력)
            {
                Transform tt = model.transform.Find(path);
                TMPro.TextMeshPro tm = tt != null ? tt.GetComponent<TMPro.TextMeshPro>() : null;
                if (tm == null) { log.Add("계기판 글자 없음: " + path); continue; }
                ftTexts.Add(tm); ftParams.Add(prm); ftScale.Add(sc); ftOffset.Add(0f);
            }
            var flTexts = new List<TMPro.TextMeshPro>(); var flKinds = new List<int>();
            AddDisplayFill(model, eV, ftTexts, ftParams, ftScale, ftOffset, flTexts, flKinds, log);   // TANBO 자리 · 빈 칸 · 지도 오른쪽에 계기 수치(2026-11-28)
            mir.Air = eSav; mir.FlightTexts = flTexts.ToArray(); mir.FlightTextKinds = flKinds.ToArray();
            mir.FloatTexts = ftTexts.ToArray(); mir.FloatTextParams = ftParams.ToArray(); mir.FloatTextScale = ftScale.ToArray(); mir.FloatTextOffset = ftOffset.ToArray();
            var bay = new List<ACO_DFUNC_Missile>(); var kinds = new List<int>();
            var builtInMods = new HashSet<UdonSharpBehaviour>();   // 내장 장비 모듈(ECM) — 골라도 무장창을 열지 않는다
            if (special != null && special.Modules != null && special.ModuleVisuals != null)
            {
                for (int i = 0; i < special.Modules.Length && i < special.ModuleVisuals.Length; i++)
                {
                    if (special.Modules[i] != null && special.ModuleVisuals[i] != null && BuiltInGroups.Contains(special.ModuleVisuals[i].name.Trim())) { builtInMods.Add(special.Modules[i]); }
                }
            }
            foreach (ACO_DFUNC_Missile m in root.GetComponentsInChildren<ACO_DFUNC_Missile>(true))
            {
                if (m.HeadAim || m.name == "DFUNC_MSL") { continue; }
                if (builtInMods.Contains(m)) { if (m.SyncSelected) { m.SyncSelected = false; UdonSharpEditorUtility.CopyProxyToUdon(m); } continue; }
                bay.Add(m); kinds.Add((int)m.UpgradeFamily == ACO_PlayerProgress.FAMILY_SP_AAM ? 0 : 1);
            }
            mir.BayModules = bay.ToArray(); mir.BayDoorKind = kinds.ToArray();
            mir.Vehicle = eV;
            mir.Paint = root.GetComponentInChildren<ACO_VehiclePaint>(true);   // 모델이 다시 켜질 때 도장을 다시 칠한다(애니메이터가 프로퍼티 블록을 덮는다)
            mir.RailWeapons = railW.ToArray();   // 장착한 레일 무장이 바뀌면 접힌 채로 다시(움직임은 레일 층)
            mir.RailParam = RailParamName;
            mir.RailDelay = 0.45f; mir.RailTime = 0.6f;   // 문(DoorSpeed 배속 — 약 0.75초에 열림)이 60%쯤 열렸을 때 내려오기 시작
            // 문 묶음 맞춰 바꾸기(2026-11-29): 대표 문 뼈(왼쪽) · 닫힌 자세 — 일반 안쪽(AAM 층) · 일반 바깥쪽(AGM 층) · STOVL 안쪽("vtol on" 층)
            Transform[] bones = model.GetComponentsInChildren<Transform>(true);
            Transform FindBone(string n) { return bones.FirstOrDefault(b => b.name == n); }
            mir.BayNormalInner = FindBone("ウェポンベイ内側.L");
            mir.BayNormalOuter = FindBone("ウェポンベイ外側.L");
            mir.BayStovlInner = FindBone("ウェポンベイ内側.L.STOVL");
            mir.BayNormalInnerClosed = DoorClosedRot("AAM ON f35 B", "ウェポンベイ内側.L", mir.BayNormalInner != null ? mir.BayNormalInner.localRotation : Quaternion.identity);
            mir.BayNormalOuterClosed = DoorClosedRot("AGM ON f35 B", "ウェポンベイ外側.L", mir.BayNormalOuter != null ? mir.BayNormalOuter.localRotation : Quaternion.identity);
            mir.BayStovlInnerClosed = DoorClosedRot("vtol on", "ウェポンベイ内側.L.STOVL", mir.BayStovlInner != null ? mir.BayStovlInner.localRotation : Quaternion.identity);
            if (mir.BayNormalInner == null || mir.BayNormalOuter == null || mir.BayStovlInner == null) { log.Add("무장창 문 뼈를 못 찾아 문 묶음을 바로 바꿉니다(맞춰 바꾸기 없음)"); }
            if (railLog.Count > 0) { log.Add("스윙 레일: " + string.Join(", ", railLog)); }
            log.Add("무장창에 맞춰 줄임(F-35B만): " + (fitLog.Count > 0 ? string.Join(", ", fitLog) : "없음"));
            // 고른 상태 동기화는 무장 모듈 자체 기능(2026-11-27 사용자 — 따로 스크립트 만들지 않음): 무장창 무장 모듈만 켠다
            Transform oldSync = pt.Find("BaySync");
            if (oldSync != null) { Object.DestroyImmediate(oldSync.gameObject); }
            foreach (ACO_DFUNC_Missile m in root.GetComponentsInChildren<ACO_DFUNC_Missile>(true))
            {
                // 고른 상태가 바뀌면 애니메이터 복사에 알린다(매 프레임 묻지 않게 — 6-380). 무장창 모듈만
                ACO_AnimatorMirror want = bay.Contains(m) ? mir : null;
                if (bay.Contains(m)) { m.SyncSelected = true; }
                if (m.BayMirror != want || bay.Contains(m)) { m.BayMirror = want; UdonSharpEditorUtility.CopyProxyToUdon(m); }
            }
            UdonSharpEditorUtility.CopyProxyToUdon(mir);

            // ── 저속 모드(STOVL — 6-372 3단계) ──
            // 프로필 바로 아래(늘 켜짐 — 모델처럼 형식마다 꺼지지 않게: 노즐 동기화를 받아야 한다). 이미 있으면 그대로 쓴다(네트워크 ID 유지).
            Transform st = pt.Find("ACO_Stovl");
            if (st == null) { st = new GameObject("ACO_Stovl").transform; st.SetParent(pt, false); }
            ACO_StovlControl stovl = st.GetComponent<ACO_StovlControl>();
            if (stovl == null) { stovl = st.gameObject.AddUdonSharpComponent<ACO_StovlControl>(); }
            stovl.SAV = eSav;
            stovl.Airframe = v;
            stovl.Gear = root.GetComponentInChildren<DFUNC_Gear>(true);
            stovl.Hook = root.GetComponentInChildren<DFUNC_Hook>(true);
            stovl.Catapult = root.GetComponentInChildren<ACO_DFUNC_Catapult>(true);
            stovl.SurfaceMask = eSav.GroundDetectorLayers.value | (1 << 4);   // SAV 지면 감지 층 + 물
            stovl.BodyColliders = cols.GetComponents<Collider>().Where(c => !c.isTrigger).ToArray();   // 조종석에 앉으면 탑승 층으로(E 충돌체처럼 — 내 탄이 막히지 않게)
            stovl.Wheels = eWheels;   // 출격 순간이동 뒤 바퀴를 갑판에 맞춘다
            stovl.MaxDecelPitch = DecelPitch;
            ACO_VehicleAutomation auto = root.GetComponentInChildren<ACO_VehicleAutomation>(true);
            if (auto != null)
            {
                auto.Stovl = stovl; auto.Paint = root.GetComponentInChildren<ACO_VehiclePaint>(true);
                // 폭발 때 숨길 겉모양(E 폭발 클립은 FA-18F 모델만 끈다 — F-35B 모델(전용 무장 모형 포함) · E 무장 모형은 남았다, 2026-11-30 디버깅)
                Transform eWv = eV.Find("DialFunctions/WeaponVis");
                // 다른 형식 모델(F-14 등 — 6-411)은 남기고 합친다. 예전 F-35B 모델(방금 지워 빈칸)은 빠진다
                auto.HideOnExplode = (auto.HideOnExplode ?? new GameObject[0]).Concat(new[] { model, eWv != null ? eWv.gameObject : null }).Where(g => g != null).Distinct().ToArray();
                UdonSharpEditorUtility.CopyProxyToUdon(auto);
            }   // Paint: 리스폰 다시 바인딩 뒤 도장 다시 칠함   // F-35B일 때 갑판 이동 속도 제한 끔(STO)
            UdonSharpEditorUtility.CopyProxyToUdon(stovl);
            var stovlUb = UdonSharpEditorUtility.GetBackingUdonBehaviour(stovl);
            if (stovlUb != null) { stovlUb.SyncMethod = VRC.SDKBase.Networking.SyncType.Manual; }   // 노즐 각도만 가끔 보낸다(코드 속성과 같게 — 프로그램보다 먼저 붙으면 Continuous로 남았다)
            SaccEntity entity = root.GetComponentInChildren<SaccEntity>(true);
            if (entity != null && (entity.ExtensionUdonBehaviours == null || !entity.ExtensionUdonBehaviours.Contains(stovl)))
            {
                entity.ExtensionUdonBehaviours = (entity.ExtensionUdonBehaviours ?? new UdonSharpBehaviour[0]).Concat(new UdonSharpBehaviour[] { stovl }).ToArray();
                UdonSharpEditorUtility.CopyProxyToUdon(entity);
            }
            if (stovl.Gear == null || stovl.Catapult == null) { log.Add("저속 모드: 착륙장치 · 캐터펄트 기능을 못 찾았습니다"); }

            // ── 스위치 · 데칼 · 마킹 연결 ──
            var list = new List<ACO_AirframeProfile>(v.Profiles.Take(2)) { p };
            list.AddRange(v.Profiles.Skip(3));   // 뒤 형식(3번 F-14 …)은 그대로(6-411)
            v.Profiles = list.ToArray();
            v.Decal = root.GetComponentInChildren<ACO_VehicleDecal>(true);
            v.Marks = root.GetComponentInChildren<ACO_VehicleMarks>(true);
            if (v.Decal) { v.Decal.Airframe = v; UdonSharpEditorUtility.CopyProxyToUdon(v.Decal); }
            if (v.Marks) { v.Marks.Airframe = v; UdonSharpEditorUtility.CopyProxyToUdon(v.Marks); }
            // F-35B 부품은 꺼 둔 채 저장한다 — 켜져 있으면 시작 첫 프레임에 애니메이터 복사가 돌아 E 기체의 포드를 무장창으로 옮겼다(2026-11-27 실증)
            model.SetActive(false);
            cols.SetActive(false);
            UdonSharpEditorUtility.CopyProxyToUdon(p);
            UdonSharpEditorUtility.CopyProxyToUdon(v);
            PrefabUtility.SaveAsPrefabAsset(root, ACO_AirframeInstaller.EPath);
            Debug.Log($"[ACO] F-35B 프로필을 넣었습니다: 공용 부품 {parts.Count}개(무장창 발사 지점 {bayPts.Count} · 포드 {pods.Count}) · 바퀴 {eWheels.Length} · 무장창 문 모듈 {bay.Count}. Bake 하세요." + (log.Count > 0 ? "\n- " + string.Join("\n- ", log) : ""));
        }
        finally
        {
            Object.DestroyImmediate(hf);
            PrefabUtility.UnloadPrefabContents(root);
        }
        AssetDatabase.SaveAssets();
        // 모델을 새로 만들어 도장 마스크 메시가 원래 메시로 돌아갔다 — 도장 설치를 다시(E/F + F-35B, 6-376)
        ACO_F35BRoundelErase.Apply();   // 몸체 텍스처의 자위대 라운델을 지운 복사본 — 도장 머티리얼이 몸체 재질 텍스처를 복사하므로 먼저
        ACO_F35BMarks.Install();  // 표시 판도 모델 아래에 있다(6-376 4b)
        ACO_PaintInstaller.Install();
        // 데칼 스튜디오 미리보기(6-376 4c)는 도장 마스크를 옮겨 굽으므로 도장 다음에, 그 뒤 샘플 빌드 지킴이를 다시
        ACO_F35BStudio.Install();
        ACO_PaintInstaller.RefreshSampleKeep();
        ACO_AircraftSilhouette.Build();   // 기종 탭 실루엣(2026-11-28)
    }

    /// 렌더러들의 정점을 기체 기준으로 감싼 상자(무장 모형은 움직이지 않는다).
    internal static Bounds VertexBounds(Renderer[] rends, Transform eV)
    {
        bool any = false; Bounds b = new Bounds();
        foreach (Renderer r in rends)
        {
            Vector3[] vs = WorldVerts(r);
            if (vs == null || vs.Length == 0)
            {
                Vector3 c = eV.InverseTransformPoint(r.bounds.center);
                if (!any) { b = new Bounds(c, Vector3.zero); any = true; } else { b.Encapsulate(c); }
                continue;
            }
            int step = Mathf.Max(1, vs.Length / 2000);
            for (int i = 0; i < vs.Length; i += step)
            {
                Vector3 p = eV.InverseTransformPoint(vs[i]);
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else { b.Encapsulate(p); }
            }
        }
        return b;
    }

    /// 열린 문 뚫음 검사(Fit): 문 이동 행렬(기체 기준 닫힘 → 열림) · 역행렬 · 무장 가운데의 아랫면 위 높이 · 그 문짝 x 범위.
    private sealed class DoorCheck { public SkinGrid Top; }

    private static float BoneW(BoneWeight w, int bi)
    {
        return w.boneIndex0 == bi ? w.weight0 : w.boneIndex1 == bi ? w.weight1 : w.boneIndex2 == bi ? w.weight2 : w.boneIndex3 == bi ? w.weight3 : 0f;
    }

    /// 문짝 하나의 닫힘 자세 x 범위(기체 기준): 그 뼈에 절반 넘게 묶인 정점들.
    private static Vector2 DoorSpanX(SkinnedMeshRenderer smr, Transform bone, Transform eV)
    {
        int bi = System.Array.IndexOf(smr.bones, bone);
        if (bi < 0 || smr.sharedMesh == null) { return Vector2.zero; }
        Vector3[] vs = WorldVerts(smr);
        BoneWeight[] bw = smr.sharedMesh.boneWeights;
        float lo = float.MaxValue, hi = float.MinValue;
        for (int i = 0; vs != null && i < vs.Length && i < bw.Length; i++)
        {
            BoneWeight w = bw[i];
            float wt = w.boneIndex0 == bi ? w.weight0 : w.boneIndex1 == bi ? w.weight1 : w.boneIndex2 == bi ? w.weight2 : w.boneIndex3 == bi ? w.weight3 : 0f;
            if (wt < 0.5f) { continue; }
            float x = eV.InverseTransformPoint(vs[i]).x;
            lo = Mathf.Min(lo, x); hi = Mathf.Max(hi, x);
        }
        return lo <= hi ? new Vector2(lo, hi) : Vector2.zero;
    }

    /// 무장창 둘레 바깥 면 높이(기체 기준, 2cm 칸): 세로줄에서 가장 낮은 면 = 바깥 껍질(닫힌 문 · 몸체 아랫면). 그보다 아래 정점은 밖에서 보인다.
    private sealed class SkinGrid
    {
        private const float Cell = 0.02f, X0 = -2.2f, X1 = 2.2f, Z0 = -4.5f, Z1 = 3f, YMax = 2.4f;
        private readonly int _nx, _nz;
        private readonly float[] _y;
        public int Filled;

        private readonly float _sign = 1f;   // -1 = 가장 높은 면(문짝 갈빗대 · 턱 포함)

        public SkinGrid(IEnumerable<Renderer> rends, Transform eV, string matName = null, bool highest = false, System.Func<int, bool> vertOk = null)
        {
            _sign = highest ? -1f : 1f;
            _nx = Mathf.CeilToInt((X1 - X0) / Cell); _nz = Mathf.CeilToInt((Z1 - Z0) / Cell);
            _y = Enumerable.Repeat(float.PositiveInfinity, _nx * _nz).ToArray();
            foreach (Renderer r in rends)
            {
                Vector3[] vs = WorldVerts(r);
                Mesh m = r is SkinnedMeshRenderer s ? s.sharedMesh : (r.TryGetComponent(out MeshFilter mf) ? mf.sharedMesh : null);
                if (vs == null || m == null) { continue; }
                for (int i = 0; i < vs.Length; i++) { vs[i] = eV.InverseTransformPoint(vs[i]); }
                for (int sm = 0; sm < m.subMeshCount; sm++)
                {
                    if (m.GetTopology(sm) != MeshTopology.Triangles) { continue; }
                    if (matName != null && (sm >= r.sharedMaterials.Length || r.sharedMaterials[sm] == null || r.sharedMaterials[sm].name != matName)) { continue; }
                    int[] tri = m.GetTriangles(sm);
                    for (int t = 0; t + 2 < tri.Length; t += 3)
                    {
                        if (vertOk != null && !(vertOk(tri[t]) && vertOk(tri[t + 1]) && vertOk(tri[t + 2]))) { continue; }
                        Raster(vs[tri[t]], vs[tri[t + 1]], vs[tri[t + 2]]);
                    }
                }
            }
            // 문 사이 틈(메시가 비어 세로줄에 면이 없음)은 둘레 4칸(8cm) 안의 가장 낮은 면으로 메운다 — 비워 두면 그 줄은 검사를 건너뛰어 틈으로 무장이 비쳤다
            var filled = (float[])_y.Clone();
            for (int j = 0; j < _nz; j++)
            {
                for (int i = 0; i < _nx; i++)
                {
                    if (!float.IsPositiveInfinity(_y[j * _nx + i])) { continue; }
                    float best = float.PositiveInfinity;
                    for (int dj = -4; dj <= 4; dj++)
                    {
                        for (int di = -4; di <= 4; di++)
                        {
                            int ii = i + di, jj = j + dj;
                            if (ii < 0 || jj < 0 || ii >= _nx || jj >= _nz) { continue; }
                            best = Mathf.Min(best, _y[jj * _nx + ii]);
                        }
                    }
                    filled[j * _nx + i] = best;
                }
            }
            System.Array.Copy(filled, _y, _y.Length);
            Filled = _y.Count(v => !float.IsPositiveInfinity(v));
        }

        private void Raster(Vector3 a, Vector3 b, Vector3 c)
        {
            if (a.y > YMax && b.y > YMax && c.y > YMax) { return; }   // (가장 높은 면도 YMax 위는 버린다 — 문짝은 그 아래)
            float minX = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), maxX = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
            float minZ = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), maxZ = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
            if (maxX < X0 || minX > X1 || maxZ < Z0 || minZ > Z1) { return; }
            float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            if (Mathf.Abs(den) < 1e-9f) { return; }   // 세로로 선 면(위에서 보면 선)
            int i0 = Mathf.Max(0, Mathf.FloorToInt((minX - X0) / Cell)), i1 = Mathf.Min(_nx - 1, Mathf.FloorToInt((maxX - X0) / Cell));
            int j0 = Mathf.Max(0, Mathf.FloorToInt((minZ - Z0) / Cell)), j1 = Mathf.Min(_nz - 1, Mathf.FloorToInt((maxZ - Z0) / Cell));
            for (int j = j0; j <= j1; j++)
            {
                float z = Z0 + (j + 0.5f) * Cell;
                for (int i = i0; i <= i1; i++)
                {
                    float x = X0 + (i + 0.5f) * Cell;
                    float w0 = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / den;
                    float w1 = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / den;
                    float w2 = 1f - w0 - w1;
                    if (w0 < -1e-4f || w1 < -1e-4f || w2 < -1e-4f) { continue; }
                    float y = (w0 * a.y + w1 * b.y + w2 * c.y) * _sign;
                    int k = j * _nx + i;
                    if (y < _y[k]) { _y[k] = y; }
                }
            }
        }

        /// (x, z)의 바깥 면 높이. 면이 없으면 NaN(무장창 둘레 밖 — 검사 안 함)
        public float At(float x, float z)
        {
            int i = Mathf.FloorToInt((x - X0) / Cell), j = Mathf.FloorToInt((z - Z0) / Cell);
            if (i < 0 || j < 0 || i >= _nx || j >= _nz) { return float.NaN; }
            float v = _y[j * _nx + i];
            return float.IsPositiveInfinity(v) ? float.NaN : v * _sign;
        }
    }

    /// 렌더러가 그리는 정점(월드). 스킨 메시는 지금 뼈 자세로 구워서 — sharedMesh를 렌더러 transform으로 옮기면 뼈 축이 다른 모델(GBU-24)은
    /// 눕혀진 채 재져 높이가 두 배로 나왔다(레일 빔과 폭탄 사이가 30cm 뜸 — 2026-11-28 사용자 "LGB 스윙런처 위치 안 맞음").
    /// 무장 몸통 윗면 높이(기체 기준): 세로줄 (x, z)를 지나는 삼각형 중 가장 높은 면의 y — 여러 z 중 가장 높은 값. 없으면 NaN.
    /// 정점이 아니라 면으로 잰다(낮은 다각형 원통은 윗선 위에 정점이 없을 수 있다 — AGM-88 · GBU-24).
    internal static float BodyTopUnder(Renderer[] rends, Transform eV, float x, float[] zs)
    {
        float best = float.NegativeInfinity;
        foreach (Renderer r in rends)
        {
            Mesh mesh = null;
            bool baked = false;
            try
            {
                if (r is SkinnedMeshRenderer s) { if (s.sharedMesh == null) { continue; } mesh = new Mesh(); s.BakeMesh(mesh); baked = true; }
                else if (r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null) { mesh = mf.sharedMesh; }
            }
            catch { continue; }
            if (mesh == null) { continue; }
            Vector3[] vs;
            int[] tris;
            try { vs = mesh.vertices; tris = mesh.triangles; } catch { if (baked) { Object.DestroyImmediate(mesh); } continue; }
            if (baked) { Object.DestroyImmediate(mesh); }
            Matrix4x4 m = r.transform.localToWorldMatrix;
            for (int i = 0; i < vs.Length; i++) { vs[i] = eV.InverseTransformPoint(m.MultiplyPoint3x4(vs[i])); }
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                Vector3 a = vs[tris[t]], b = vs[tris[t + 1]], c = vs[tris[t + 2]];
                if (x < Mathf.Min(a.x, Mathf.Min(b.x, c.x)) || x > Mathf.Max(a.x, Mathf.Max(b.x, c.x))) { continue; }
                foreach (float z in zs)
                {
                    if (z < Mathf.Min(a.z, Mathf.Min(b.z, c.z)) || z > Mathf.Max(a.z, Mathf.Max(b.z, c.z))) { continue; }
                    // xz 무게중심 좌표
                    float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                    if (Mathf.Abs(d) < 1e-9f) { continue; }
                    float w0 = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d;
                    float w1 = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d;
                    float w2 = 1f - w0 - w1;
                    if (w0 < -1e-4f || w1 < -1e-4f || w2 < -1e-4f) { continue; }
                    float y = w0 * a.y + w1 * b.y + w2 * c.y;
                    if (y > best) { best = y; }
                }
            }
        }
        return float.IsNegativeInfinity(best) ? float.NaN : best;
    }

    internal static Vector3[] WorldVerts(Renderer r)
    {
        Vector3[] vs = null;
        try
        {
            if (r is SkinnedMeshRenderer s)
            {
                if (s.sharedMesh == null) { return null; }
                var baked = new Mesh();
                s.BakeMesh(baked);
                vs = baked.vertices;
                Object.DestroyImmediate(baked);
            }
            else if (r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null) { vs = mf.sharedMesh.vertices; }
        }
        catch { return null; }
        if (vs == null) { return null; }
        Matrix4x4 m = r.transform.localToWorldMatrix;
        for (int i = 0; i < vs.Length; i++) { vs[i] = m.MultiplyPoint3x4(vs[i]); }
        return vs;
    }

    /// HF 컨트롤러 복사본에서 무장창 문 층(AAMSelected · AGMSelected)의 상태를 DoorSpeed 배속으로, 전환은 바로(종료 시간 없이 · 0.1초 섞기).
    /// 원본 AGM 층은 "75% 지나야 전환"이라 열고 닫을 때 더 늦게 반응했다. 여러 번 눌러도 같은 결과(값을 덮어씀).
    private static RuntimeAnimatorController FastDoorController()
    {
        if (AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(FastCtrlPath) == null) { AssetDatabase.CopyAsset(CtrlPath, FastCtrlPath); }
        var ac = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(FastCtrlPath);
        // 무장창 문 세트(2026-11-29 사용자 "무장이랑 STOVL 중 더 열리는 기준 · 자연스럽게"): 어느 문 묶음을 보일지는 애니메이터 미러가 정한다(BayStovlParam —
        // 두 묶음이 같은 모양일 때만 바꾼다). "stovl on" 층에서 문 묶음 바꾸기만 떼어 새 층(BaySwapLayer)으로 — 리프트팬 · 흡입구 · 롤포스트는 그대로.
        // STOVL 문(안쪽 45°, "vtol on" 층)은 무장과 상관없이 노즐만 따른다(숨어서도 45°로 있어야 일반 안쪽 문 45°와 맞춰 바꿀 수 있다)
        RemoveParamUses(ac, OldBayParam);
        if (!ac.parameters.Any(p => p.name == BayStovlParam)) { ac.AddParameter(BayStovlParam, AnimatorControllerParameterType.Bool); }
        foreach (var layer in ac.layers)
        {
            if (layer.name == "stovl on")
            {
                AnimationClip noBay = StovlNoBayClip();
                if (noBay != null) { foreach (var cs in layer.stateMachine.states) { if (cs.state.motion is AnimationClip) { cs.state.motion = noBay; } } }
                continue;
            }
            if (layer.name == "EngineStarting")
            {
                // 시동 순서(engine st — 20초)를 EngineBootSpeed 배속으로. 종료 시간 전환(98%)은 그대로라 끝나면 실행 상태로 넘어간다
                // 화면 · 계기판 부팅은 건너뛴다(2026-11-28 사용자 "탔을 때 디스플레이 부팅 애니메이션 생략하고 바로 보이게"): 시동 클립 복사본에서 소리 · 효과 · 엔진 모양 말고는 끝 값으로 고정
                foreach (var cs in layer.stateMachine.states)
                {
                    if (cs.state.motion == null || !cs.state.motion.name.StartsWith("engine st") && !cs.state.motion.name.StartsWith(BootClipPrefix)) { continue; }
                    cs.state.speed = EngineBootSpeed;
                    AnimationClip boot = InstantDisplayBootClip(cs.state.motion as AnimationClip);
                    if (boot != null) { cs.state.motion = boot; }
                }
                continue;
            }
            if (layer.name == "throttleslider")
            {
                // ENGINE PW 바늘: 입력 스로틀(throttle — 저속 모드에서는 제어가 쓰는 호버 값)이 아니라 실제 엔진 출력(engineoutput)으로(2026-11-27 사용자)
                foreach (var cs in layer.stateMachine.states) { if (cs.state.timeParameterActive && cs.state.timeParameter == "throttle") { cs.state.timeParameter = "engineoutput"; } }
                continue;
            }
            if (layer.name == "vtol on")
            {
                // 무장창 안쪽 문(ウェポンベイ内側 .STOVL): HF는 노즐이 거의 다 내려가야(vtolangle 0.93) 열렸다 → 조금만 내려가도 열리게(2026-11-29 사용자 "STOVL 모드에선 항상 열리게").
                // 저속 모드는 노즐을 StovlMinNozzle(3°) 아래로 두지 않고, 일반 비행 · 내림은 노즐 0 → 닫힘
                foreach (var cs in layer.stateMachine.states)
                {
                    foreach (var tr in cs.state.transitions)
                    {
                        var conds = tr.conditions;
                        bool changed = false;
                        for (int i = 0; i < conds.Length; i++)
                        {
                            if (conds[i].parameter != "vtolangle") { continue; }
                            if (conds[i].mode == UnityEditor.Animations.AnimatorConditionMode.Greater) { conds[i].threshold = StovlDoorOpen; changed = true; }
                            else if (conds[i].mode == UnityEditor.Animations.AnimatorConditionMode.Less) { conds[i].threshold = StovlDoorOpen - 0.00001f; changed = true; }
                        }
                        if (changed) { tr.conditions = conds; }
                    }
                }
                continue;
            }
            if (layer.name == "probe")
            {
                // 급유 프로브(2026-11-30 사용자 "35용 급유 프로브 애니메이션"): HF 전환은 종료 시간을 기다려 켠 뒤 몇 초씩 늦게 펴졌다 → 바로(3초에 다 펴짐 = 급유 ExtendTime)
                foreach (var cs in layer.stateMachine.states) { foreach (var tr in cs.state.transitions) { tr.hasExitTime = false; tr.duration = 0.1f; } }
                continue;
            }
            if (layer.name != "AAMSelected" && layer.name != "AGMSelected") { continue; }
            foreach (var cs in layer.stateMachine.states)
            {
                var st = cs.state;
                st.speed = (st.speed < 0f ? -1f : 1f) * DoorSpeed;
                foreach (var tr in st.transitions) { tr.hasExitTime = false; tr.duration = 0.1f; }
            }
        }
        BuildBaySwapLayer(ac);
        EditorUtility.SetDirty(ac);
        AssetDatabase.SaveAssets();
        return ac;
    }

    public const string BayStovlParam = "baystovl";   // ACO_AnimatorMirror.BayStovlParam과 같게
    private const string OldBayParam = "weaponbay";    // 첫 판(2026-11-29) — 다시 설치하면 지운다
    private const string BaySwapLayer = "ACO bay swap";
    private const string StovlClipName = "stovl on";

    /// 문 묶음 보이기 키(m_IsActive — ウェポンベイ　動翼 = 일반 문, ウェポンベイ　動翼.STOVL = STOVL 문)인가.
    private static bool IsBaySetBinding(EditorCurveBinding b)
    {
        if (b.propertyName != "m_IsActive") { return false; }
        string last = b.path.Substring(b.path.LastIndexOf('/') + 1);
        return last.StartsWith("ウェポンベイ") && last.Contains("動翼");
    }

    private static string AnimDir() { return System.IO.Path.GetDirectoryName(FastCtrlPath).Replace('\\', '/'); }

    /// 문 묶음 클립 경로(6-406 — 표시 설치가 날개 헐넘버 받침 켜고 끄기 키를 더한다. 이 설치가 클립을 비우면 표시 설치가 다시 넣는다).
    public static string BayClipPath(bool stovl) { return AnimDir() + "/" + (stovl ? "ACO_bay set stovl.anim" : "ACO_bay set normal.anim"); }

    /// HF "stovl on" 클립 복사본에서 문 묶음 바꾸기 키만 뺀다(그 일은 BaySwapLayer가). 다시 만들어도 같은 파일.
    private static AnimationClip StovlNoBayClip()
    {
        AnimationClip src = AssetDatabase.LoadAssetAtPath<AnimationClip>(AnimDir() + "/" + StovlClipName + ".anim");
        if (src == null) { Debug.LogWarning("[ACO] F-35B: 'stovl on' 클립을 못 찾아 문 세트 처리를 건너뜁니다"); return null; }
        string path = AnimDir() + "/ACO_stovl on no bay.anim";
        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null) { clip = new AnimationClip(); AssetDatabase.CreateAsset(clip, path); }
        clip.ClearCurves();
        clip.frameRate = src.frameRate;
        AnimationUtility.SetAnimationClipSettings(clip, AnimationUtility.GetAnimationClipSettings(src));
        foreach (EditorCurveBinding bd in AnimationUtility.GetCurveBindings(src))
        {
            if (IsBaySetBinding(bd)) { continue; }
            AnimationUtility.SetEditorCurve(clip, bd, AnimationUtility.GetEditorCurve(src, bd));
        }
        foreach (EditorCurveBinding bd in AnimationUtility.GetObjectReferenceCurveBindings(src)) { AnimationUtility.SetObjectReferenceCurve(clip, bd, AnimationUtility.GetObjectReferenceCurve(src, bd)); }
        EditorUtility.SetDirty(clip);
        return clip;
    }

    /// 문 묶음 한 가지를 보이는 클립(일반 문 또는 STOVL 문 — 나머지는 숨김).
    private static AnimationClip BaySetClip(string file, EditorCurveBinding[] set, bool stovl)
    {
        string path = AnimDir() + "/" + file;
        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null) { clip = new AnimationClip(); AssetDatabase.CreateAsset(clip, path); }
        clip.ClearCurves();
        foreach (EditorCurveBinding bd in set)
        {
            bool isStovl = bd.path.EndsWith(".STOVL");
            float v = isStovl == stovl ? 1f : 0f;
            AnimationUtility.SetEditorCurve(clip, bd, new AnimationCurve(new Keyframe(0f, v), new Keyframe(1f / 60f, v)));
        }
        EditorUtility.SetDirty(clip);
        return clip;
    }

    /// 문 묶음 층(맨 뒤, 덮어쓰기): 일반 문 ↔ 노즐이 내려가 있고(vtolangle > 0) 무장창이 닫혀 있으면 STOVL 문. 무장창이 열리거나 노즐이 올라가면 바로 일반 문.
    private static void BuildBaySwapLayer(UnityEditor.Animations.AnimatorController ac)
    {
        AnimationClip src = AssetDatabase.LoadAssetAtPath<AnimationClip>(AnimDir() + "/" + StovlClipName + ".anim");
        if (src == null) { return; }
        EditorCurveBinding[] set = AnimationUtility.GetCurveBindings(src).Where(IsBaySetBinding).ToArray();
        if (set.Length == 0) { Debug.LogWarning("[ACO] F-35B: 'stovl on' 클립에 문 묶음 키가 없습니다"); return; }
        var layers = ac.layers;
        for (int i = layers.Length - 1; i >= 0; i--) { if (layers[i].name == BaySwapLayer) { ac.RemoveLayer(i); } }
        ac.AddLayer(BaySwapLayer);
        layers = ac.layers;
        var L = layers[layers.Length - 1];
        L.defaultWeight = 1f;
        L.blendingMode = UnityEditor.Animations.AnimatorLayerBlendingMode.Override;
        ac.layers = layers;
        var sm = L.stateMachine;
        var normal = sm.AddState("BayNormal");
        normal.motion = BaySetClip("ACO_bay set normal.anim", set, false);
        normal.writeDefaultValues = false;
        var stovl = sm.AddState("BayStovl");
        stovl.motion = BaySetClip("ACO_bay set stovl.anim", set, true);
        stovl.writeDefaultValues = false;
        sm.defaultState = normal;
        var toStovl = normal.AddTransition(stovl);
        toStovl.hasExitTime = false; toStovl.duration = 0f;
        toStovl.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0f, BayStovlParam);
        var back = stovl.AddTransition(normal);
        back.hasExitTime = false; back.duration = 0f;
        back.AddCondition(UnityEditor.Animations.AnimatorConditionMode.IfNot, 0f, BayStovlParam);
    }

    private const string ProbeTipBone = "probe enpty";      // HF 급유 프로브 노즐 끝 표시점(원래 이름 그대로)
    private const string ProbeTipName = "ACO_ProbeTip";
    private const float ProbeDrogueReach = 1.13f;           // 노즐 끝 → 드로그 끝 뼈(드로그 바스켓 안 연결부까지 — E 호넷과 같은 값)
    private const string EotsBone = "EOTS";                 // HF 기수 아래 전자광학 조준 장비 뼈(끝 = 창)
    private const string LaserOriginName = "ACO_LaserOrigin";
    public const string WeaponVisName = "WeaponVis_F35B";   // Model 아래 F-35B 전용 무장 모형(E WeaponVis 특수무장 묶음 복사본 — 6-380)
    public const string RailRootName = "F35B_Rails";        // Model 아래 레일 받침 · 팔 묶음(레일 층 클립 경로의 시작)
    public const string RailParamName = "aco_raildeploy";   // ACO_AnimatorMirror.RailParam과 같게
    private const string RailLayer = "ACO rails";
    public const string RailClipFile = "ACO_F35B_RailDeploy.anim";
    private const int RailKeys = 40;

    /// 레일 층 클립(HHI 폴더 — 경로가 HF 모델 아래라 유료 모델 파생으로 둔다). 다시 설치하면 같은 파일을 비우고 다시 쓴다.
    private static AnimationClip RailDeployClip()
    {
        string path = AnimDir() + "/" + RailClipFile;
        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null) { clip = new AnimationClip(); AssetDatabase.CreateAsset(clip, path); }
        clip.ClearCurves();
        clip.frameRate = 60f;
        AnimationClipSettings st = AnimationUtility.GetAnimationClipSettings(clip);
        st.loopTime = false;
        AnimationUtility.SetAnimationClipSettings(clip, st);
        return clip;
    }

    /// 한 부품의 위치(와 자세) 곡선 — 키 k는 시간 k / RailKeys(클립 길이 1초 = 재생 위치 0~1). 직선 보간(키가 촘촘해 부드럽다).
    private static void SetRailCurves(AnimationClip clip, string path, Vector3[] pos, Quaternion[] rot)
    {
        void Put(string prop, System.Func<int, float> val)
        {
            var c = new AnimationCurve();
            for (int k = 0; k <= RailKeys; k++) { c.AddKey(new Keyframe(k / (float)RailKeys, val(k))); }
            for (int k = 0; k < c.length; k++) { AnimationUtility.SetKeyLeftTangentMode(c, k, AnimationUtility.TangentMode.Linear); AnimationUtility.SetKeyRightTangentMode(c, k, AnimationUtility.TangentMode.Linear); }
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), prop), c);
        }
        Put("m_LocalPosition.x", k => pos[k].x); Put("m_LocalPosition.y", k => pos[k].y); Put("m_LocalPosition.z", k => pos[k].z);
        if (rot == null) { return; }
        // 이웃 키끼리 같은 쪽 사원수로(부호가 뒤집히면 보간이 반대로 한 바퀴 돈다)
        for (int k = 1; k < rot.Length; k++) { if (Quaternion.Dot(rot[k - 1], rot[k]) < 0f) { rot[k] = new Quaternion(-rot[k].x, -rot[k].y, -rot[k].z, -rot[k].w); } }
        Put("m_LocalRotation.x", k => rot[k].x); Put("m_LocalRotation.y", k => rot[k].y); Put("m_LocalRotation.z", k => rot[k].z); Put("m_LocalRotation.w", k => rot[k].w);
    }

    /// 레일 층(맨 뒤, 덮어쓰기): 상태 하나가 RailParamName 값을 재생 위치로 클립을 놓는다(0 접힘 ~ 1 다 내림). 기본값 0 = 접힘.
    private static void BuildRailLayer(UnityEditor.Animations.AnimatorController ac, AnimationClip clip)
    {
        if (ac == null || clip == null) { return; }
        if (!ac.parameters.Any(pp => pp.name == RailParamName)) { ac.AddParameter(RailParamName, AnimatorControllerParameterType.Float); }
        var layers = ac.layers;
        for (int i = layers.Length - 1; i >= 0; i--) { if (layers[i].name == RailLayer) { ac.RemoveLayer(i); } }
        ac.AddLayer(RailLayer);
        layers = ac.layers;
        var L = layers[layers.Length - 1];
        L.defaultWeight = 1f;
        L.blendingMode = UnityEditor.Animations.AnimatorLayerBlendingMode.Override;
        ac.layers = layers;
        var s = L.stateMachine.AddState("Rails");
        s.motion = clip;
        s.writeDefaultValues = false;
        s.timeParameterActive = true;
        s.timeParameter = RailParamName;
        L.stateMachine.defaultState = s;
        EditorUtility.SetDirty(ac);
    }

    /// 예전 값(첫 판 weaponbay)을 쓰던 조건 · 그 값만 보던 전환 · 값 자체를 지운다(다시 설치해도 같다).
    private static void RemoveParamUses(UnityEditor.Animations.AnimatorController ac, string param)
    {
        foreach (var layer in ac.layers)
        {
            foreach (var cs in layer.stateMachine.states)
            {
                var st = cs.state;
                foreach (var tr in st.transitions.ToArray())
                {
                    var conds = tr.conditions;
                    if (!conds.Any(c => c.parameter == param)) { continue; }
                    var keep = conds.Where(c => c.parameter != param).ToArray();
                    if (keep.Length == 0) { st.RemoveTransition(tr); }
                    else { tr.conditions = keep; }
                }
            }
        }
        var ps = ac.parameters;
        for (int i = ps.Length - 1; i >= 0; i--) { if (ps[i].name == param) { ac.RemoveParameter(i); } }
    }

    /// 무장창 문 뼈의 닫힌 자세(문 클립의 첫 키 — 일반 문은 쿼터니언, STOVL 문은 오일러). 못 찾으면 fallback.
    private static Quaternion DoorClosedRot(string clipName, string boneName, Quaternion fallback)
    {
        var ac = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(FastCtrlPath);
        AnimationClip clip = ac != null ? ac.animationClips.FirstOrDefault(c => c != null && c.name == clipName) : null;
        if (clip == null) { return fallback; }
        float[] q = new float[4];
        float[] e = new float[3];
        bool hasQ = false, hasE = false;
        foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(clip))
        {
            if (b.path.Substring(b.path.LastIndexOf('/') + 1) != boneName) { continue; }
            float v = AnimationUtility.GetEditorCurve(clip, b).Evaluate(0f);
            switch (b.propertyName)
            {
                case "m_LocalRotation.x": q[0] = v; hasQ = true; break;
                case "m_LocalRotation.y": q[1] = v; hasQ = true; break;
                case "m_LocalRotation.z": q[2] = v; hasQ = true; break;
                case "m_LocalRotation.w": q[3] = v; hasQ = true; break;
                case "localEulerAnglesRaw.x": e[0] = v; hasE = true; break;
                case "localEulerAnglesRaw.y": e[1] = v; hasE = true; break;
                case "localEulerAnglesRaw.z": e[2] = v; hasE = true; break;
            }
        }
        if (hasQ) { return new Quaternion(q[0], q[1], q[2], q[3]).normalized; }
        if (hasE) { return Quaternion.Euler(e[0], e[1], e[2]); }
        return fallback;
    }

    /// 무장 모형 묶음을 쓰는 특수무장 모듈들의 최대 장전 슬롯 수(ACO_DFUNC_Special.Modules ↔ ModuleVisuals 같은 칸). 못 찾으면 2.
    private static int GroupSlots(ACO_DFUNC_Special special, Transform group)
    {
        int best = 0;
        if (special != null && special.Modules != null && special.ModuleVisuals != null)
        {
            for (int i = 0; i < special.Modules.Length && i < special.ModuleVisuals.Length; i++)
            {
                if (special.ModuleVisuals[i] == null || special.ModuleVisuals[i].transform != group) { continue; }
                var m = special.Modules[i] as ACO_DFUNC_Missile;
                if (m != null) { best = Mathf.Max(best, m.SlotCount); }
            }
        }
        return best > 0 ? best : 2;
    }

    // 화면 빈 칸 채우기(2026-11-28 사용자 "TANBO 없애고 그럴듯한 수치로 빈칸을 메워줘"): 화면 텍스처 2048 기준 칸 가운데(위에서 픽셀) · 글자 · 실시간 값.
    // 값이 있는 줄은 ACO_AnimatorMirror 계기판 숫자(모델 애니메이터 값 0~1 × 배율 + 더함), 없는 줄은 고정 글자. 엔진이 켜질 때 켜지는 MFD ENGINE 아래에 둔다(꺼진 화면엔 안 보임).
    private struct FillLine { public float X, Y; public string Text; public string Param; public float Scale, Offset; public bool Value; public bool Flight; public int Kind; }
    private static FillLine FL(float x, float y, string text) { return new FillLine { X = x, Y = y, Text = text }; }
    private static FillLine FV(float x, float y, string param, float scale, float offset, string sample) { return new FillLine { X = x, Y = y, Text = sample, Param = param, Scale = scale, Offset = offset, Value = true }; }
    private static FillLine FF(float x, float y, int kind, string sample) { return new FillLine { X = x, Y = y, Text = sample, Value = true, Flight = true, Kind = kind }; }
    private static readonly FillLine[] DisplayFill =
    {
        // 왼쪽 위 칸(TANBO 자리): 기내 연료
        FL(103f, 70f, "FUEL"), FV(103f, 122f, "fuel", 13300f, 0f, "13300"), FL(103f, 170f, "LB"),
        // 2×2 칸: 엔진
        FL(216f, 56f, "N2 %"), FV(216f, 96f, "engineoutput", 38f, 62f, "100"),
        FL(315f, 56f, "EGT C"), FV(315f, 96f, "engineoutput", 520f, 380f, "900"),
        FL(216f, 151f, "FF PPH"), FV(216f, 191f, "engineoutput", 21000f, 900f, "21900"),
        FL(315f, 151f, "OIL PSI"), FV(315f, 191f, "engineoutput", 22f, 38f, "60"),
        // 위 오른쪽 넓은 칸: 무게 · 연료 기준 · 유압
        FL(1150f, 80f, "GW LB"), FV(1150f, 150f, "fuel", 13300f, 32300f, "45600"),
        FL(1390f, 80f, "BINGO"), FL(1390f, 150f, "3000"),
        FL(1630f, 80f, "HYD A"), FV(1630f, 150f, "health", 4000f, 0f, "4000"),
        FL(1870f, 80f, "HYD B"), FV(1870f, 150f, "health", 4000f, 0f, "4000"),
        // 아래 왼쪽 칸: 전기
        FL(279f, 880f, "ELEC"), FL(279f, 950f, "GEN  270 VDC"), FL(279f, 1020f, "BATT  28.4 V"),
        // 아래 가운데 오른쪽 칸: 리프트 팬(노즐이 내려가면 돈다)
        FL(1277f, 880f, "LIFT FAN"), FV(1277f, 955f, "vtolangle", 100f, 0f, "100"), FL(1277f, 1025f, "RPM %"),
        // 아래 오른쪽 칸: 환경 제어
        FL(1777f, 880f, "ECS"), FL(1777f, 950f, "CAB ALT  8000"), FL(1777f, 1020f, "OBOGS  93 %"),
        // 가운데 칸 지도 오른쪽(지도를 왼쪽에 붙인 빈자리 — 2026-11-28 사용자): 비행 수치(ACO_AnimatorMirror.FlightTexts — SAV 값)
        FL(1340f, 270f, "FLT DATA"),
        FL(1240f, 345f, "KCAS"), FF(1440f, 345f, 0, "350"),
        FL(1240f, 420f, "ALT"), FF(1440f, 420f, 1, "12000"),
        FL(1240f, 495f, "HDG"), FF(1440f, 495f, 2, "270"),
        FL(1240f, 570f, "VVI"), FF(1440f, 570f, 3, "0"),
        FL(1240f, 645f, "G"), FF(1440f, 645f, 4, "1.0"),
        FL(1240f, 720f, "MACH"), FF(1440f, 720f, 5, "0.55"),
    };
    private const string DisplayFillName = "ACO_DisplayFill";
    private const float FillLabelH = 0.0050f, FillValueH = 0.0064f;   // 글자 높이(m — 칸 2~3 cm)

    private static void AddDisplayFill(GameObject model, Transform eV, List<TMPro.TextMeshPro> ftTexts, List<string> ftParams, List<float> ftScale, List<float> ftOffset, List<TMPro.TextMeshPro> flTexts, List<int> flKinds, List<string> log)
    {
        Transform host = model.transform.Find("InVehicleOnly/MFD ENGINE");
        Transform labelTpl = host != null ? host.Find("Text (TMP) (3)") : null, valueTpl = host != null ? host.Find("engine inpt") : null;
        Transform old = host != null ? host.Find(DisplayFillName) : null;
        if (old != null) { Object.DestroyImmediate(old.gameObject); }
        if (host == null || labelTpl == null || valueTpl == null || !DisplayRect(model, eV, out Rect xy, out Rect uv, out float z)) { log.Add("화면 빈 칸 채우기: HF 화면 · 글자를 못 찾음"); return; }
        var root = new GameObject(DisplayFillName).transform;
        root.SetParent(host, false);
        int values = 0;
        foreach (FillLine f in DisplayFill)
        {
            Transform tpl = f.Value ? valueTpl : labelTpl;
            GameObject go = Object.Instantiate(tpl.gameObject, root);
            go.name = f.Flight ? "Flight " + f.Kind : f.Value ? "Value " + f.Param : "Label " + f.Text;
            var tm = go.GetComponent<TMPro.TextMeshPro>();
            tm.text = f.Text;
            tm.alignment = TMPro.TextAlignmentOptions.Center;
            tm.enableWordWrapping = false;
            tm.overflowMode = TMPro.TextOverflowModes.Overflow;
            Vector2 p = UvToXY(new Vector2(f.X / 2048f, 1f - f.Y / 2048f), xy, uv);
            go.transform.SetPositionAndRotation(eV.TransformPoint(new Vector3(p.x, p.y, z - DisplayGap)), eV.rotation);
            // 글자 높이를 맞춘다('0' 높이로 잰다)
            string keep = tm.text; tm.text = "0"; tm.ForceMeshUpdate();
            float hWorld = tm.textBounds.size.y * go.transform.lossyScale.y;
            float want = f.Value ? FillValueH : FillLabelH;
            if (hWorld > 1e-6f) { tm.fontSize *= want / hWorld; }
            tm.text = keep;
            var rt = go.GetComponent<RectTransform>();
            if (rt != null) { rt.sizeDelta = new Vector2(rt.sizeDelta.x * 4f, rt.sizeDelta.y); }
            if (f.Flight) { flTexts.Add(tm); flKinds.Add(f.Kind); values++; }
            else if (f.Value) { ftTexts.Add(tm); ftParams.Add(f.Param); ftScale.Add(f.Scale); ftOffset.Add(f.Offset); values++; }
        }
        log.Add($"화면 빈 칸 채우기: 글자 {DisplayFill.Length}줄(실시간 값 {values})");
    }

    /// HF 메인 디스플레이(ディスプレイ　メイン — 세로 평면)의 기체 기준 xy 범위 · uv 범위 · 표면 z(조종사 쪽 면).
    private static bool DisplayRect(GameObject model, Transform eV, out Rect xy, out Rect uv, out float z)
    {
        xy = new Rect(); uv = new Rect(); z = 0f;
        Renderer d = model.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "ディスプレイ　メイン");
        MeshFilter mf = d != null ? d.GetComponent<MeshFilter>() : null;
        if (mf == null || mf.sharedMesh == null) { return false; }
        Vector3[] vs = mf.sharedMesh.vertices; Vector2[] uvs = mf.sharedMesh.uv;
        if (vs.Length == 0 || uvs.Length != vs.Length) { return false; }
        Vector3 mn = Vector3.positiveInfinity, mx = Vector3.negativeInfinity;
        foreach (Vector3 v in vs) { Vector3 p = eV.InverseTransformPoint(d.transform.TransformPoint(v)); mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p); }
        Vector2 umn = Vector2.positiveInfinity, umx = Vector2.negativeInfinity;
        foreach (Vector2 u in uvs) { umn = Vector2.Min(umn, u); umx = Vector2.Max(umx, u); }
        xy = Rect.MinMaxRect(mn.x, mn.y, mx.x, mx.y); uv = Rect.MinMaxRect(umn.x, umn.y, umx.x, umx.y); z = mn.z;
        return true;
    }

    private const string BootClipPrefix = "ACO_engine st";
    /// HF 시동 클립(engine st f35 B — 20초) 복사본: 소리(SoundController) · 효과(EffectsController) · 엔진 모양(エンジン)은 그대로, 나머지(화면 · 계기판 · HUD · 글자)는
    /// 클립 끝 값으로 고정 — 시동을 걸면 화면이 바로 켜진 모습. 원본 클립은 그대로, 복사본은 컨트롤러 옆(HHI — gitignore). 다시 만들어도 같은 파일(GUID 유지).
    private static AnimationClip InstantDisplayBootClip(AnimationClip src)
    {
        if (src == null) { return null; }
        if (src.name.StartsWith(BootClipPrefix)) { return src; }   // 이미 복사본
        string path = System.IO.Path.GetDirectoryName(FastCtrlPath).Replace('\\', '/') + "/" + BootClipPrefix + " instant display.anim";
        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null) { clip = new AnimationClip(); AssetDatabase.CreateAsset(clip, path); }
        clip.ClearCurves();
        clip.frameRate = src.frameRate;
        AnimationUtility.SetAnimationClipSettings(clip, AnimationUtility.GetAnimationClipSettings(src));
        float end = src.length;
        foreach (EditorCurveBinding bd in AnimationUtility.GetCurveBindings(src))
        {
            AnimationCurve c = AnimationUtility.GetEditorCurve(src, bd);
            if (c == null) { continue; }
            bool keep = bd.path.StartsWith("SoundController") || bd.path.StartsWith("EffectsController") || bd.path.EndsWith("エンジン");
            if (!keep)
            {
                float v = c.Evaluate(end);
                c = new AnimationCurve(new Keyframe(0f, v), new Keyframe(end, v));
                for (int k = 0; k < c.length; k++) { AnimationUtility.SetKeyLeftTangentMode(c, k, AnimationUtility.TangentMode.Constant); AnimationUtility.SetKeyRightTangentMode(c, k, AnimationUtility.TangentMode.Constant); }
            }
            AnimationUtility.SetEditorCurve(clip, bd, c);
        }
        foreach (EditorCurveBinding bd in AnimationUtility.GetObjectReferenceCurveBindings(src)) { AnimationUtility.SetObjectReferenceCurve(clip, bd, AnimationUtility.GetObjectReferenceCurve(src, bd)); }
        EditorUtility.SetDirty(clip);
        return clip;
    }

    /// HF 화면 재질의 복사본: 가운데 줄 가운데 두 칸 사이 세로선을 배경색으로 지운 텍스처(밝은 픽셀만 — 비스듬한 선 · 가장자리 번짐까지).
    /// 원본 텍스처 · 재질은 그대로. 만든 파일은 HHI 폴더(gitignore). 실패하면 null(원래 재질 그대로).
    private static Material MergedDisplayMaterial(Material orig, List<string> log)
    {
        if (orig == null) { return null; }
        Material m = AssetDatabase.LoadAssetAtPath<Material>(MergedMatPath);
        if (m == null) { m = new Material(orig); AssetDatabase.CreateAsset(m, MergedMatPath); }
        else { m.shader = orig.shader; m.CopyPropertiesFromMaterial(orig); }
        // 칸 그림이 든 HF 화면 텍스처는 모두(색 · 발광 — 발광 맵에도 같은 선이 있어 색만 지우면 흐린 선이 남았다, 2026-11-27 사용자 "세로선 남아있는데?")
        var parts = new List<string>();
        foreach (string prop in orig.GetTexturePropertyNames())
        {
            var src = orig.GetTexture(prop) as Texture2D;
            string path = src != null ? AssetDatabase.GetAssetPath(src) : null;
            if (path == null || !System.IO.Path.GetFileName(path).StartsWith(DisplayTexPrefix)) { continue; }
            string outPath = System.IO.Path.GetDirectoryName(path).Replace('\\', '/') + "/" + MergedTexName + "_" + prop.TrimStart('_') + ".png";
            int painted = EraseCenterLine(src, path, outPath);
            if (painted < 0) { log.Add("화면 텍스처를 못 읽음: " + path); continue; }
            m.SetTexture(prop, AssetDatabase.LoadAssetAtPath<Texture2D>(outPath));
            parts.Add(prop.TrimStart('_') + " " + painted + "픽셀");
        }
        EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssets();
        if (parts.Count == 0) { log.Add("화면 텍스처를 못 찾아 칸 합치기를 건너뜀"); return null; }
        log.Add("화면 텍스처: 가운데 세로선을 지워 가운데 두 칸을 합침(" + string.Join(", ", parts) + ")");
        return m;
    }

    /// 텍스처 복사본에서 가운데 세로선(CenterLineErase — 2048 기준)의 밝은 픽셀을 그 칸 배경색으로. 칠한 픽셀 수, 실패면 -1.
    private static int EraseCenterLine(Texture2D src, string srcPath, string outPath)
    {
        var srcImp = AssetImporter.GetAtPath(srcPath) as TextureImporter;
        bool srgb = srcImp == null || srcImp.sRGBTexture;
        int w = src.width, h = src.height;
        var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
        Graphics.Blit(src, rt);
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, !srgb);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
        RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
        Color32[] px = tex.GetPixels32();
        float sx = w / 2048f, sy = h / 2048f;
        int x0 = Mathf.RoundToInt(CenterLineErase.xMin * sx), x1 = Mathf.RoundToInt(CenterLineErase.xMax * sx);
        int r0 = Mathf.RoundToInt(CenterLineErase.yMin * sy), r1 = Mathf.RoundToInt(CenterLineErase.yMax * sy);
        Color32 bg = px[(h - 1 - Mathf.RoundToInt(600 * sy)) * w + Mathf.RoundToInt(1100 * sx)];   // 칸 안 배경
        int painted = 0;
        for (int r = r0; r < r1; r++)
        {
            int row = (h - 1 - r) * w;
            for (int x = x0; x < x1; x++)
            {
                Color32 c = px[row + x];
                if (c.r + c.g + c.b > (bg.r + bg.g + bg.b) + 12) { px[row + x] = bg; painted++; }
            }
        }
        // 'TANBO' 글자도 그 칸 배경색으로
        Color32 bg2 = px[(h - 1 - Mathf.RoundToInt(150 * sy)) * w + Mathf.RoundToInt(100 * sx)];
        int tx0 = Mathf.RoundToInt(TanboErase.xMin * sx), tx1 = Mathf.RoundToInt(TanboErase.xMax * sx);
        int tr0 = Mathf.RoundToInt(TanboErase.yMin * sy), tr1 = Mathf.RoundToInt(TanboErase.yMax * sy);
        for (int r = tr0; r < tr1; r++)
        {
            int row = (h - 1 - r) * w;
            for (int x = tx0; x < tx1; x++)
            {
                Color32 c = px[row + x];
                if (c.r + c.g + c.b > (bg2.r + bg2.g + bg2.b) + 12) { px[row + x] = bg2; painted++; }
            }
        }
        tex.SetPixels32(px); tex.Apply();
        System.IO.File.WriteAllBytes(outPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(outPath);
        var imp = AssetImporter.GetAtPath(outPath) as TextureImporter;
        if (srcImp != null && imp != null) { imp.maxTextureSize = srcImp.maxTextureSize; imp.sRGBTexture = srcImp.sRGBTexture; imp.alphaIsTransparency = srcImp.alphaIsTransparency; imp.mipmapEnabled = srcImp.mipmapEnabled; imp.textureType = srcImp.textureType; imp.SaveAndReimport(); }
        return painted;
    }

    /// 화면 uv → 기체 기준 xy(텍스처 왼쪽 위 = 화면 왼쪽 위 — HF 렌더로 확인: TANBO가 왼쪽 위).
    private static Vector2 UvToXY(Vector2 u, Rect xy, Rect uv)
    {
        return new Vector2(Mathf.Lerp(xy.xMin, xy.xMax, Mathf.InverseLerp(uv.xMin, uv.xMax, u.x)), Mathf.Lerp(xy.yMin, xy.yMax, Mathf.InverseLerp(uv.yMin, uv.yMax, u.y)));
    }

    /// 레일 부품 하나(충돌체 없음). 부모 크기가 균일하다고 보고 크기를 나눈다(팔은 실행 중 돌아가므로).
    private static GameObject RailPart(Transform parent, string name, Mesh mesh, Vector3 scale, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        float s = Mathf.Max(1e-6f, parent.lossyScale.x);
        if (Mathf.Abs(parent.lossyScale.y - s) > s * 0.01f || Mathf.Abs(parent.lossyScale.z - s) > s * 0.01f) { Debug.LogWarning($"[ACO] F-35B 레일: '{parent.name}' 크기가 균일하지 않습니다 {parent.lossyScale}"); }
        go.transform.localScale = scale / s;
        return go;
    }

    /// 레일 모델 부품 메시(FBX — Blender에서 축 · 단위를 메시에 구워 내보냄: 원점 · +Z 방향이 부품 기준).
    private static Mesh RailMesh(string part)
    {
        Mesh m = AssetDatabase.LoadAllAssetsAtPath(RailFbx).OfType<Mesh>().FirstOrDefault(x => x.name == "ACO_F35BRail_" + part);
        if (m == null) { Debug.LogError($"[ACO] F-35B 레일: 모델 부품이 없습니다 — {RailFbx} / {part} (Tools/aco_f35b_rail_model.py로 다시 만드세요)"); }
        return m;
    }

    /// 무장 표면 높이(기체 기준): (x, z) 가까이의 정점 중 가장 높은 것 — 스웨이 브레이스 발이 닿을 곳. 없으면 fallback(무장 윗면).
    private static Material RailMaterial()
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(RailMatPath);
        if (m == null)
        {
            m = new Material(Shader.Find("Standard")) { name = "ACO_F35B_Rail" };
            AssetDatabase.CreateAsset(m, RailMatPath);
        }
        // 색 칸 텍스처(Blender 모델과 같이 만든 것) — 짙은 · 중간 회색 금속, 강철 핀 · 로드, 작동기 노란 띠
        m.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(RailTex);
        m.color = Color.white;
        m.SetFloat("_Metallic", 0.55f);
        m.SetFloat("_Glossiness", 0.5f);
        EditorUtility.SetDirty(m);
        return m;
    }

    internal static Vector3 Center(WheelCollider w, Transform veh)
    {
        return veh.InverseTransformPoint(w.transform.position) + Quaternion.Inverse(veh.rotation) * (w.transform.rotation * Vector3.Scale(w.center, w.transform.lossyScale));
    }

    internal static GameObject[] Merge(GameObject[] a, List<GameObject> add)
    {
        var l = new List<GameObject>(a ?? new GameObject[0]);
        foreach (GameObject g in add) { if (g != null && !l.Contains(g)) { l.Add(g); } }
        return l.ToArray();
    }

    /// HF 비행 프리팹 복사본에서 모델(SF-1Mesh · vtolbrast)을 떼어 Profile_F35B/Model로. 스크립트 · 콜라이더 · 소리 · 카메라를 지운다.
    private static GameObject BuildModel(Transform pt, Transform eV, Transform hV, RuntimeAnimatorController ctrl, List<string> log)
    {
        var model = new GameObject("Model");
        model.transform.SetParent(pt, false);
        model.transform.SetPositionAndRotation(eV.position, eV.rotation);
        model.transform.localScale = Vector3.one;
        foreach (string n in new[] { "SF-1Mesh", "vtolbrast (1)" })
        {
            Transform t = hV.Find(n);
            if (t == null) { log.Add("HF 모델 부품 없음: " + n); continue; }
            Vector3 lp = hV.InverseTransformPoint(t.position); Quaternion lr = Quaternion.Inverse(hV.rotation) * t.rotation;
            t.SetParent(model.transform, false);
            t.localPosition = lp; t.localRotation = lr;
            t.gameObject.hideFlags = HideFlags.None;
            foreach (Transform c in t.GetComponentsInChildren<Transform>(true)) { c.gameObject.hideFlags = HideFlags.None; }
        }
        // HF 계기판(2026-11-27 사용자 — "프리펩 것을 참고해 노즐 방향 같은 것도 표기"): InVehicleOnly 아래 묶음 몇 개를 같은 경로(Model/InVehicleOnly/…)로 옮긴다 —
        // HF 애니메이터 층이 그대로 움직인다(nozzle: 노즐 화살표 · STOVL/VTOL MODE, throttleslider: 엔진 바늘, Fuel: 연료 막대, EngineStarting: 켜고 끄기).
        // 숫자 글자는 HHI 스크립트(AnimatorFloatToTMP — 유료 폴더라 참조하지 않음) 대신 ACO_AnimatorMirror.FloatTexts가 쓴다.
        // 나침반(가운데 = ACO 지도) · ALT/AIRSPEED(ACO HUD) · 무장 그림(HF 무장 구성) · 다이얼 글자(ACO 스틱 표시)는 가져오지 않는다.
        Transform hIvo = hV.Find("InVehicleOnly");
        if (hIvo != null)
        {
            var mIvo = new GameObject("InVehicleOnly").transform;
            mIvo.SetParent(model.transform, false);
            mIvo.localPosition = hV.InverseTransformPoint(hIvo.position);
            mIvo.localRotation = Quaternion.Inverse(hV.rotation) * hIvo.rotation;
            foreach (string n in InstrumentGroups)
            {
                Transform g = hIvo.Find(n);
                if (g == null) { log.Add("HF 계기판 묶음 없음: " + n); continue; }
                g.SetParent(mIvo, false);   // 로컬 자세 그대로(InVehicleOnly 기준)
                foreach (Transform c in g.GetComponentsInChildren<Transform>(true)) { c.gameObject.hideFlags = HideFlags.None; }
            }
        }
        // 무장창 문 안쪽에 붙은 AIM-120(문이 열리면 같이 나온다)은 지운다(2026-11-27 사용자 — 특수무장 모형이 무장창에서 내려오므로)
        // 바깥쪽 문에 붙은 GBU-12 2발(GBU-12.005 · .006)도 지운다(2026-11-27 사용자 — 레일 옆에 초록 폭탄이 보였다)
        foreach (Transform t in model.GetComponentsInChildren<Transform>(true).Where(x => x != null && (x.name.StartsWith("AIM-120") || x.name.StartsWith("GBU-"))).ToArray()) { if (t != null) { Object.DestroyImmediate(t.gameObject); } }
        // HF 날개 파일런 묶음(AIM-9X 파일런 — 원본 이름이 밈이라 이름만 바꾼다, 2026-11-27 사용자: 일반 미사일 파일런 = 이것)
        foreach (Transform t in model.GetComponentsInChildren<Transform>(true).Where(x => x != null && x.name.Contains("野獣")).ToArray()) { t.name = "Pylons"; }
        int removed = 0;
        // 의존 관계(RequireComponent) 때문에 한 번에 안 지워지는 것이 있어 몇 번 돈다
        for (int pass = 0; pass < 4; pass++)
        {
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
            {
                removed += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
                foreach (UdonSharpBehaviour u in t.GetComponents<UdonSharpBehaviour>()) { if (u != null) { Object.DestroyImmediate(u); removed++; } }
                foreach (Component c in t.GetComponents<Component>())
                {
                    if (c == null || c is Transform || c is Renderer || c is MeshFilter || c is ParticleSystem || c is Light || c is LODGroup || c is TMPro.TMP_Text) { continue; }   // 계기판 글자는 남긴다
                    if (c is CanvasRenderer && t.GetComponents<Component>().Any(x => x is UnityEngine.UI.Graphic)) { continue; }
                    try { Object.DestroyImmediate(c); removed++; } catch { }
                }
            }
        }
        Animator an = model.AddComponent<Animator>();
        an.runtimeAnimatorController = ctrl;
        // 항상 움직인다 — CullUpdateTransforms면 보이는데도 안 보인다고 판단해 무장창 문이 열리지 않았다(2026-11-27 실증). 다른 형식일 때는 모델째 꺼져 비용 없음
        an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        log.Add($"모델: 컴포넌트 {removed}개 지움, 렌더러 {model.GetComponentsInChildren<Renderer>(true).Length}개");
        return model;
    }

    private const float GunSlotX = 0.30f;    // 총구 줄 좌우로 비우는 반폭(m) — 옆미끄럼 · 탄 반지름 여유
    private const float GunSlotUp = 1.60f;   // 총구 위로 비우는 높이(m) — 받음각이 클 때 탄이 생기는 자리(아래 설명). 날개 상자(총구 + 1.75~)에 닿기 전까지

    /// 동체 상자를 총구 줄 둘레를 비워 나눈다(2026-11-28 "기총을 쏠 때 자기 콜라이더에 부딪힌다" → 11-29 "비행 중 안 나간다 · 전방도 여유 있게"
    /// → 11-29 "피치를 올리며 쏘면 안 나간다" · "충돌체를 좀 더 깎자"). 탄 파티클은 기체 층(17)과 충돌한다 — 조종사 본인은 탑승 층으로 바꿔 무시하지만
    /// (ACO_StovlControl.BodyColliders) 다른 사람 화면(GunParticle_other)에선 17 그대로다. 월드 공간 이미터는 프레임 사이 총구가 지나온 자리에서 탄을 만들고
    /// 남은 시간만큼 앞으로 보낸다 — 기체 기준으로 총구 · 총구 뒤 비행 경로 반대쪽 끝(V·dt, 받음각 α만큼 위) · 총구 앞 m·dt를 꼭짓점으로 하는 세로 삼각형을
    /// 탄이 지난다. 높이는 최대 V·dt·sin α(200 m/s · 60fps · 20°에서 1.1 m) → 동체 길이 전체에서 총구 줄 좌우 GunSlotX, 바닥부터 총구 + GunSlotUp까지를 비운다:
    ///  - 위 상자: 총구 + GunSlotUp ~ 동체 위, 전체 폭(날개 상자는 그보다 위라 그대로)
    ///  - 옆 상자 둘: 바닥 ~ 총구 + GunSlotUp, 총구 줄 좌우 GunSlotX 밖
    /// 동체 아래 가운데 폭 0.6 m 홈이라 다른 무장 · 충돌 판정엔 거의 차이가 없다(아래에서 가운데로 쏜 것도 위 상자에 맞는다).
    private static void SplitBodyForGun(GameObject cols, Vector3 muzzle, List<string> log)
    {
        BoxCollider body = cols.GetComponents<BoxCollider>().Where(b => b.size.x < 4f).OrderByDescending(b => b.size.z).FirstOrDefault();
        if (body == null) { return; }
        float bottom = body.center.y - body.size.y * 0.5f, top = body.center.y + body.size.y * 0.5f;
        float cut = muzzle.y + GunSlotUp;
        if (top <= cut + 0.2f || bottom >= cut) { log.Add("충돌체: 총구 줄 비움 없음(동체 상자 높이가 맞지 않음)"); return; }
        float x0 = body.center.x - body.size.x * 0.5f, x1 = body.center.x + body.size.x * 0.5f;
        float zc = body.center.z, zs = body.size.z;
        // 위 상자(원래 상자를 고쳐 쓴다)
        body.center = new Vector3(body.center.x, (cut + top) * 0.5f, zc);
        body.size = new Vector3(body.size.x, top - cut, zs);
        foreach (var (lo0, hi0) in new[] { (x0, muzzle.x - GunSlotX), (muzzle.x + GunSlotX, x1) })
        {
            float lo = Mathf.Max(lo0, x0), hi = Mathf.Min(hi0, x1);   // 총구가 동체 상자 밖이어도 원래 상자보다 넓어지지 않게(2026-11-30 검토)
            if (hi - lo < 0.1f) { continue; }
            var side = cols.AddComponent<BoxCollider>();
            side.center = new Vector3((lo + hi) * 0.5f, (bottom + cut) * 0.5f, zc);
            side.size = new Vector3(hi - lo, cut - bottom, zs);
        }
        log.Add($"충돌체: 총구 줄 비움 — 좌우 ±{GunSlotX:F2}, 높이 {bottom:F2}~{cut:F2}(동체 전체 길이)");
        // 날개 상자(좌우 전체 폭 — 가운데를 지난다)가 홈 높이로 내려와 있으면 홈 위로 올린다(모델 정점에 따라 날개 상자 중심이 낮아질 수 있다 — 2026-11-30 검토)
        foreach (BoxCollider w in cols.GetComponents<BoxCollider>().Where(b => b.size.x >= 4f))
        {
            float wb = w.center.y - w.size.y * 0.5f, wt = w.center.y + w.size.y * 0.5f;
            bool overSlot = w.center.x - w.size.x * 0.5f < muzzle.x + GunSlotX && w.center.x + w.size.x * 0.5f > muzzle.x - GunSlotX;
            if (!overSlot || wb >= cut) { continue; }
            if (wt <= cut + 0.1f) { log.Add($"충돌체: 날개 상자가 총구 홈 아래({wb:F2}~{wt:F2})라 그대로 둠 — 확인 필요"); continue; }
            w.center = new Vector3(w.center.x, (cut + wt) * 0.5f, w.center.z);
            w.size = new Vector3(w.size.x, wt - cut, w.size.z);
            log.Add($"충돌체: 날개 상자 바닥 {wb:F2} → {cut:F2}(총구 홈 위로)");
        }
    }

    /// F-35B 충돌체: 모델 정점으로 동체 상자 · 날개 상자 두 개(레이어는 E 충돌체와 같게).
    private static GameObject BuildColliders(Transform pt, Transform eV, GameObject model, List<string> log)
    {
        var go = new GameObject("Colliders");
        go.transform.SetParent(pt, false);
        go.transform.SetPositionAndRotation(eV.position, eV.rotation);
        Transform eCol = eV.Find("FA-18F/FA-18F_corrider/main");
        go.layer = eCol != null ? eCol.gameObject.layer : 17;
        bool hasBody = false, hasWing = false;
        Bounds body = new Bounds(), wing = new Bounds();
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
        {
            Mesh m = r is SkinnedMeshRenderer s ? s.sharedMesh : (r.TryGetComponent(out MeshFilter mf) ? mf.sharedMesh : null);
            if (m == null || r.bounds.size.magnitude > 30f) { continue; }
            Vector3[] vs;
            try { vs = m.vertices; } catch { continue; }
            for (int i = 0; i < vs.Length; i += 7)
            {
                Vector3 p = eV.InverseTransformPoint(r.transform.TransformPoint(vs[i]));
                if (p.y < 0.9f) { continue; }   // 착륙장치 아래쪽 제외
                if (Mathf.Abs(p.x) < 1.4f) { if (!hasBody) { body = new Bounds(p, Vector3.zero); hasBody = true; } else { body.Encapsulate(p); } }
                else if (p.z > -6.5f && p.z < 1.5f) { if (!hasWing) { wing = new Bounds(p, Vector3.zero); hasWing = true; } else { wing.Encapsulate(p); } }
            }
        }
        if (hasBody) { var b = go.AddComponent<BoxCollider>(); b.center = body.center; b.size = body.size; }
        if (hasWing) { var b = go.AddComponent<BoxCollider>(); b.center = wing.center; b.size = new Vector3(wing.size.x, Mathf.Min(wing.size.y, 0.6f), wing.size.z); }
        log.Add($"충돌체: 동체 {body.size:F1} · 날개 {wing.size:F1}");
        return go;
    }

    /// 렌더러들의 정점 중 가장 바깥(side −1 왼쪽 · +1 오른쪽) 점(기체 기준).
    internal static Vector3 WingTip(IEnumerable<Renderer> rends, Transform eV, int side)
    {
        Vector3 best = Vector3.zero; float bx = 0f;
        foreach (Renderer r in rends)
        {
            Mesh m = r is SkinnedMeshRenderer s ? s.sharedMesh : (r.TryGetComponent(out MeshFilter mf) ? mf.sharedMesh : null);
            if (m == null || r.bounds.size.magnitude > 30f) { continue; }
            Vector3[] vs;
            try { vs = m.vertices; } catch { continue; }
            foreach (Vector3 v in vs)
            {
                Vector3 p = eV.InverseTransformPoint(r.transform.TransformPoint(v));
                if (p.y < 0.9f) { continue; }
                if (p.x * side > bx) { bx = p.x * side; best = p; }
            }
        }
        return best;
    }

    /// Setup Check: F-35B 프로필이 있는가(모델 파일이 없으면 해당 없음).
    /// f35b-gear-reset-1(2026-12-03): F-35B 모델 애니메이터가 꺼질 때 기본 자세로 돌아가게 한다(E 프리팹). 기어를 올린 채 모델이 꺼졌다 켜지면
    /// 올린 자세가 새 기본값이 되어 재출격 때 기어가 올라간 채로 보이던 것. 설치를 다시 하지 않고 이 값만 넣는다(설치 도구도 넣는다).
    public static void ApplyGearResetOnDisable()
    {
        if (!ModelAvailable()) { Debug.Log("[ACO] F-35B 모델이 없어 건너뜁니다"); return; }
        GameObject root = PrefabUtility.LoadPrefabContents(ACO_AirframeInstaller.EPath);
        int n = 0;
        try
        {
            foreach (ACO_AnimatorMirror mir in root.GetComponentsInChildren<ACO_AnimatorMirror>(true))
            {
                if (mir.Target == null || mir.Target.writeDefaultValuesOnDisable) { continue; }
                mir.Target.writeDefaultValuesOnDisable = true;
                n++;
            }
            if (n > 0) { PrefabUtility.SaveAsPrefabAsset(root, ACO_AirframeInstaller.EPath); }
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        Debug.Log($"[ACO] F-35B 모델 애니메이터 '꺼질 때 기본 자세' 켬: {n}개");
    }

    public static bool Installed()
    {
        if (!ModelAvailable()) { return true; }
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        ACO_AirframeVariant v = asset != null ? asset.GetComponentInChildren<ACO_AirframeVariant>(true) : null;
        return v == null || (v.ProfileCount() > TypeF35B && v.Profiles[TypeF35B] != null && v.ProfileAvailable(TypeF35B));
    }

    /// E 특수무장 묶음의 모양 표시(이름 · 자리 · 메시 · 재질 — 설치 도구가 넣는 F-35B 것은 뺀다). 무장 모형 스크립트가 묶음을 다시 만들면 바뀐다.
    internal static string GroupSig(Transform g)
    {
        uint h = 2166136261;
        void Mix(string s) { foreach (char ch in s) { h = (h ^ ch) * 16777619; } h = (h ^ '|') * 16777619; }
        foreach (Transform t in g.GetComponentsInChildren<Transform>(true))
        {
            if (t.name.StartsWith(RailPrefix) || t.name.StartsWith(LpPrefix)) { continue; }
            Mix(AnimationUtility.CalculateTransformPath(t, g));
            Vector3 lp = t.localPosition, ls = t.localScale; Quaternion lr = t.localRotation;
            Mix($"{lp.x:F3},{lp.y:F3},{lp.z:F3},{lr.x:F3},{lr.y:F3},{lr.z:F3},{lr.w:F3},{ls.x:F3},{ls.y:F3},{ls.z:F3},{t.gameObject.activeSelf}");
            MeshFilter mf = t.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) { Mix(mf.sharedMesh.name); }
            Renderer r = t.GetComponent<Renderer>();
            if (r != null) { foreach (Material m in r.sharedMaterials) { Mix(m != null ? m.name : "-"); } }
        }
        return h.ToString("x8");
    }

    /// F-35B 전용 무장 모형(6-380 — E 특수무장 묶음 복사본)이 지금 E 묶음과 같은가. E 무장 모형을 다시 만들면(MMP · RGP · TLP 등 모델 스크립트) 다시 설치해야 한다.
    public static bool WeaponVisCurrent()
    {
        if (!ModelAvailable() || !Installed()) { return true; }
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        ACO_AirframeVariant v = asset != null ? asset.GetComponentInChildren<ACO_AirframeVariant>(true) : null;
        ACO_DFUNC_Special special = asset != null ? asset.GetComponentInChildren<ACO_DFUNC_Special>(true) : null;
        if (v == null || special == null || special.ModuleVisuals == null || v.ProfileCount() <= TypeF35B || v.Profiles[TypeF35B] == null) { return true; }
        ACO_AirframeProfile p = v.Profiles[TypeF35B];
        if (p.SpecialVisuals == null || p.SpecialVisualsSig == null || p.SpecialVisuals.Length != special.ModuleVisuals.Length || p.SpecialVisualsSig.Length != special.ModuleVisuals.Length) { return false; }
        for (int i = 0; i < special.ModuleVisuals.Length; i++)
        {
            GameObject g = special.ModuleVisuals[i];
            if (g == null) { continue; }
            if (p.SpecialVisuals[i] == null || p.SpecialVisualsSig[i] != GroupSig(g.transform)) { return false; }
        }
        return true;
    }

    /// F-35B 전용 발사 지점(무장 모형 아래 — 2026-11-28)이 다 있는가. 무장 모형을 다시 만들면 지워진다(실행 중에는 E 지점으로 대신 쏜다).
    public static bool LaunchPointsOk()
    {
        if (!ModelAvailable() || !Installed()) { return true; }
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        ACO_AirframeVariant v = asset != null ? asset.GetComponentInChildren<ACO_AirframeVariant>(true) : null;
        if (v == null || v.ProfileCount() <= TypeF35B || v.Profiles[TypeF35B] == null) { return true; }
        ACO_AirframeProfile p = v.Profiles[TypeF35B];
        var mods = p.LaunchModules ?? new ACO_DFUNC_Missile[0];
        var flat = p.LaunchPointsFlat ?? new Transform[0];
        if (p.LaunchStart == null || p.LaunchCount == null || p.LaunchStart.Length < mods.Length || p.LaunchCount.Length < mods.Length) { return false; }
        // 적힌 모듈: 지금 슬롯 · 원래 지점 수와 같은가, 원래 지점이 있는 칸의 F-35B 지점이 지워지지 않았는가(2026-11-28 검토 — 원래 칸이 비어 있으면 F-35B 칸도 비어도 된다)
        for (int j = 0; j < mods.Length; j++)
        {
            ACO_DFUNC_Missile m = mods[j];
            if (m == null || m.LaunchPoints == null || m.LaunchPoints.Length == 0) { return false; }
            int len = m.LaunchPoints.Length;
            if (p.LaunchCount[j] != Mathf.Max(len, m.SlotCount) || p.LaunchStart[j] + p.LaunchCount[j] > flat.Length) { return false; }
            for (int i = 0; i < p.LaunchCount[j]; i++) { if (flat[p.LaunchStart[j] + i] == null && m.LaunchPoints[i % len] != null) { return false; } }
        }
        // 빠진 모듈: 특수무장 중 발사 지점이 무장 모형 밖(무장창 공용 지점)인데 F-35B 목록에 없는 것(새 무장을 넣은 뒤 설치를 안 함). 날개 끝 지점(ECM 등)은 빼고
        ACO_DFUNC_Special special = asset.GetComponentInChildren<ACO_DFUNC_Special>(true);
        if (special != null && special.Modules != null && special.ModuleVisuals != null)
        {
            for (int k = 0; k < special.Modules.Length && k < special.ModuleVisuals.Length; k++)
            {
                var m = special.Modules[k] as ACO_DFUNC_Missile;
                GameObject vis = special.ModuleVisuals[k];
                if (m == null || vis == null || mods.Contains(m) || m.LaunchPoints == null || BuiltInGroups.Contains(vis.name.Trim())) { continue; }
                if (m.LaunchPoints.Any(t => t != null && !t.IsChildOf(vis.transform) && (t.parent == null || t.parent.name != "Wingtip"))) { return false; }
            }
        }
        return true;
    }
}
