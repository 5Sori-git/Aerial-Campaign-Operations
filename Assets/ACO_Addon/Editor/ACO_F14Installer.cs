using System.Collections.Generic;
using System.Linq;
using SaccFlightAndVehicles;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using ACO;

/// 기체 형식 3번 F-14(6-411): studio symphony B-F14AD verRE1(Assets/studio_symphony — 유료, gitignore)을 E 프리팹에 넣는다. 여러 번 눌러도 같은 결과.
///  - 모델 · 애니메이션만 쓴다(SSY SaccFlight 설정은 안 씀): B-F14ADRE · SSY COMBAT EFECT · SSY COMBAT EFECT2를 Profile_F14/Model에 복사, 애니메이터는
///    SSY 컨트롤러 복사본(가변익은 마하 클립 대신 aco sweep 층 — ACO_AnimatorMirror가 속도로 넣는다, 주기 자세는 aco park 층).
///  - 바퀴 접지면이 E와 같아(E 0.229 · F-14 0.228) 높이를 맞추지 않는다.
///  - 충돌체: SSY clider 볼록 메시들을 E VehicleMesh(FA-18F) 아래 F14_Colliders로(조종석에 앉으면 SAV가 탑승 층으로 바꾼다).
///  - 공용 부품: 좌석 · HUD · 스틱 표시 · 지도 · 계기 · 기총 · 무게중심 · 락온 표적 · 바퀴 · 캐터펄트 · 후크 · 날개 끝(날개를 따라감) · 일반 미사일(글러브 레일 AIM-9) · 뒷좌석 화면.
///  - 특수무장: 폭탄 · 4연장은 동체 아래 4자리(AIM-54 자리), 나머지는 글러브 파일런 한쪽 하나. Fox3(4AAM · LAAM · HVAA)은 AIM-54(콜드 런치 전용 프리팹). ADAM은 E와 같은 모형 · 탄(글러브 파일런).
public static class ACO_F14Installer
{
    public const string SrcPath = "Assets/studio_symphony/B-F14ADverRE1/prefab/B-F14AD verRE1.prefab";
    private const string CtrlSrc = "Assets/studio_symphony/B-F14ADverRE1/anime/B-F14RE.controller";
    private const string AnimParent = "Assets/studio_symphony/B-F14ADverRE1/anime";
    private const string AnimDir = AnimParent + "/ACO";   // 유료 모델 파생(컨트롤러 · 클립 복사본) — 같은 gitignore 폴더
    private const string CtrlDst = AnimDir + "/ACO_B-F14RE.controller";
    private const string MsetFbx = "Assets/studio_symphony/Aミサイルセット/Mset1/fbx/M1set.fbx";
    private const string MsetMat = "Assets/studio_symphony/Aミサイルセット/Mset1/matereal/mset1.mat";
    private const string PrefabDir = "Assets/ACO_Addon/Prefabs";   // AIM-54 탄 프리팹(ADAM 선례 — 유료 메시를 참조하는 변형)
    public const byte TypeF14 = 3;
    public const int Price = 500000;            // 기종 탭 가격(2026-12-06 사용자 "50만 프레스티지 불필요")
    public const string UnlockId = "f14";       // 보유 저장 키 aco_aircraft_f14(고정)
    // 성능(6-411 승인): 가속 · 최고 속도가 높고 기동이 둔하다 — 추력 16.5 · AB 1.55(E 15 · 1.425), 피치 · 롤 E × 0.85, 나머지 E
    public const float Thrust = 16.5f, AbMul = 1.55f, ManeuverMul = 0.85f;
    public const string SweepParam = "aco_sweep", ParkParam = "aco_park", ProbeParam = "aco_probe";
    private const string SweepLayer = "aco sweep", ParkLayer = "aco park", ProbeLayer = "aco probe";
    public const string WeaponVisName = "WeaponVis_F14";
    public const string LpPrefix = "F14_LP_";
    public const string CollidersName = "F14_Colliders";
    private const string ProfileName = "Profile_F14";
    private const float ProbeDrogueReach = 1.13f;   // ProbeTip = 노즐 끝 + 기체 앞쪽 1.13 m(E · F-35B와 같게)
    private const float ScreenGap = 0.003f;          // 화면 표면 → 지도 · 글자
    // 앞좌석 지도: 가운데 MFD 화면(SSY 7.001 — 메시에서 잰 값, 화면 x −0.045~0.045 · y 2.59~2.68, 앞면 z 3.917 — 계기판은 수직)
    // (2026-12-06 사용자 "전방지도는 중앙 디스플레이에" — 처음엔 HVD 화면에 3.2 cm로 붙였다)
    // 6-441(2026-12-08 사용자 "mfd랑 지도 살짝 삐뚠거같던데"): 세 화면 안쪽 면(z 3.917)을 메시에서 다시 잼 — 가운데 x −0.0373~0.0386, 오른쪽 0.0944~0.1703,
    // 왼쪽(복사본) −0.1696~−0.0937, 모두 y 2.5891~2.6787 → 지도 · 스틱 표시를 각 화면 가운데에(예전 지도 (0, 2.635) · 스틱 표시는 SSY 자리)
    private static readonly Vector3 FrontMapCenter = new Vector3(0.0007f, 2.6339f, 3.917f);
    private static readonly Vector2 MfdRScreen = new Vector2(0.13235f, 2.6339f), MfdLScreen = new Vector2(-0.13165f, 2.6339f);
    private const float FrontMapSide = 0.084f;
    // 앞 계기판 수정(2026-12-06 사용자 "왼쪽다이얼은 왼쪽계기를지우고, 오른쪽디스플레이와 같은걸 두자"): 7.001 · 글자 판(Plane) 복사본 메시
    //  - 왼쪽 다이얼(큰 것 2 · 작은 것 2×2 · 나사 · 그 사이 노브 · 이름표)을 지우고, 오른쪽 MFD(테두리 · 버튼 20 · 노브 2 · 글자 4)를 좌우 대칭 자리에 복사.
    //  - 조각 = 맞붙은 삼각형 묶음. 상자 안에 통째로 들어가는 조각만(계기판 · 위쪽 스위치 줄은 상자 밖이라 그대로).
    private const string MeshDir = "Assets/studio_symphony/B-F14ADverRE1/ACO";   // 유료 모델 파생 메시 — gitignore 폴더
    public const string PanelMeshName = "ACO_F14_Panel", LabelMeshName = "ACO_F14_PanelLabels";
    private const string PanelSmr = "7.001", LabelRenderer = "Plane";
    private static readonly Bounds MfdRBox = new Bounds(new Vector3(0.1325f, 2.642f, 3.9175f), new Vector3(0.117f, 0.148f, 0.035f));    // x 0.074~0.191 · y 2.568~2.716
    private static readonly Bounds DialBox = new Bounds(new Vector3(-0.1395f, 2.640f, 3.9175f), new Vector3(0.153f, 0.150f, 0.035f));   // x −0.216~−0.063 · y 2.565~2.715
    // HUD 양옆 계기(2026-12-07 사용자 "F-14 HUD 좌우에있는 계기 지우자 걸리적거리네" — 6-437): 7hud의 왼쪽 AOA 표시기 · WHEELS/BRAKE 경고등 줄,
    // 오른쪽 네모 계기 · SAN/AAA/CW/AI 경고등 줄(조각 5개)과 그 글자(Plane)를 지운다. HUD 기둥(x ±0.055~0.07)은 상자 밖이라 그대로
    public const string HudMeshName = "ACO_F14_Hud";
    private const string HudSmr = "7hud";
    private static readonly Bounds HudSideLBox = new Bounds(new Vector3(-0.125f, 2.803f, 3.911f), new Vector3(0.060f, 0.070f, 0.050f));   // x −0.155~−0.095 · y 2.768~2.838
    private static readonly Bounds HudSideRBox = new Bounds(new Vector3(0.110f, 2.828f, 3.908f), new Vector3(0.070f, 0.120f, 0.060f));    // x 0.075~0.145 · y 2.768~2.888
    private const float HudPieceMax = 0.1f;
    private const float DialPieceMax = 0.08f;                                // 이보다 큰 조각은 다이얼이 아니다(계기판 면)
    private static readonly Vector3 MfdLOffset = new Vector3(-0.264f, 0f, 0f);   // 오른쪽 MFD 가운데 x 0.132 → 왼쪽 −0.132
    // 후방석(RIO) 계기판(메시에서 잰 값, 앞면 −Z): 위 화면 · 아래 화면 · 오른쪽 사각 화면
    private static readonly Vector3 RearLower = new Vector3(0f, 2.589f, 2.657f);
    // 오른쪽 사각 화면 면: x 0.181~0.265 · y 2.567~2.665(렌더로 잰 값) — RWR 원(반지름 3.86 cm)을 화면 가운데보다 조금 아래에 0.94배로(위는 RWR 글자)
    // (2026-12-06 사용자 "rwr 조금 잘리는거같은데" — 처음엔 원 가운데 y 2.600이라 아래쪽이 화면 아래 테두리에 잘렸다)
    private static readonly Vector3 RearRight = new Vector3(0.223f, 2.612f, 2.659f);
    private const float RearRwrScale = 0.94f, RearRwrTextY = 2.655f;
    private const float RearMapSide = 0.095f, RearCamScale = 0.82f, RearTextScale = 0.75f;
    // 화면 칸(7.001 화면 면을 메시에서 잰 값 — 2026-12-06 사용자 "하단은 전방카메라가 아니라 지도를 넣어주고 상단 레이더스코프 화면칸에 맞게"):
    //  위 칸 x −0.0523~0.0535 · y 2.7161~2.8175(10.58 × 10.14 cm) — 레이더 스코프가 칸을 꽉 채운다(예전 9.5 cm 정사각형은 오른쪽 · 아래에 화면 면이 남았다)
    //  아래 칸 x −0.0627~0.0641 · y 2.5308~2.6558(12.68 × 12.50 cm, 모서리 깎임) — 지도(정사각형)를 세로에 맞춘다. 깎인 모서리 밖은 테두리 몸통 안이라 안 보인다
    private static readonly Vector3 RearScopeCenter = new Vector3(0.0006f, 2.7668f, 2.654f);
    private static readonly Vector2 RearScopeSize = new Vector2(0.1058f, 0.1014f);
    private static readonly Vector3 RearLowerMapCenter = new Vector3(0.0007f, 2.5933f, 2.657f);
    private const float RearLowerMapSide = 0.125f;
    // 임무 · 조종사 글자: 새 왼쪽 디스플레이(오른쪽 RWR 디스플레이 복사본) 화면 위 · 아래 반(화면 가운데 x −0.221 · y 2.616, 8.4 × 9.8 cm)
    // (처음엔 왼쪽 원형 계기 묶음 앞면에 ×0.7 — 위 화면 둘레 패널 면은 화면보다 5 mm 앞이라 그 뒤에 두면 묻힌다)
    private static readonly Vector3 RearMission = new Vector3(-0.221f, 2.640f, 2.659f);
    private static readonly Vector3 RearPilot = new Vector3(-0.221f, 2.591f, 2.659f);
    // 후방석 왼쪽 계기(2026-12-06 사용자 "후방석에도 왼쪽계기 지우고 오른쪽 디스플레이 대칭하는위치에 왼쪽 디스플레이를두자"): 바깥 두 열(x −0.252 · −0.186) 4개 —
    // 7.001의 링 · 면 · 나사 · 노브를 지운다(SSY 프리팹의 계기 몸통 hontai · Dials는 모델로 옮기는 B-F14ADRE 밖이라 F-14 모델에 없다). 안쪽 열(x −0.124) 2개는 남김. 오른쪽(RWR) 디스플레이를 x 대칭 자리로 복사
    private static readonly Bounds RearGaugeBox = new Bounds(new Vector3(-0.2175f, 2.615f, 2.6625f), new Vector3(0.135f, 0.160f, 0.055f));   // x −0.285~−0.150 · y 2.535~2.695
    private static readonly Bounds RearDispRBox = new Bounds(new Vector3(0.222f, 2.624f, 2.656f), new Vector3(0.126f, 0.162f, 0.040f));     // x 0.159~0.285 · y 2.543~2.705
    private static readonly Vector3 RearDispOffset = new Vector3(-0.444f, 0f, 0f);   // 가운데 x 0.222 → −0.222
    // 범례: 위 화면 아래 턱(앞면 z 2.639, y 2.69~2.70) · RWR 글자: RWR 위 면(z 2.656)
    private const float RearLegendY = 2.699f, RearLegendZ = 2.639f, RearRwrTextZ = 2.656f;
    // 앞 계기판 아래 엔진 · 연료 표시(6-440 — 2026-12-08 사용자 "왼쪽테이프는 rpm 오른쪽 방패모양에 연료"): 7.001 화면 면을 메시에서 잰 값(앞면 z 3.9437)
    //  - 왼쪽 테이프 세 칸 y 2.4582~2.5312, x −0.1388~−0.1249 · −0.1203~−0.0974 · −0.0935~−0.0793 → E RPM 막대(L · R)를 바깥 두 칸 가운데, 아래에서 4 mm 위에.
    //    막대 크기는 E 애니메이터(FA-18F_ThrottleSlider)가 직접 정해(폭 2.8 mm · 최대 4.3 cm) 앵커 배율이 먹지 않는다 — 자리만 옮긴다
    //  - 오른쪽 방패 화면 x 0.0909~0.1261 · y 2.4597~2.5341 → E 연료계(틀 + 막대 — 막대만 애니메이션이라 틀째 키운다)를 높이 5.6 cm로 가운데에
    private static readonly Vector3 RpmLBase = new Vector3(-0.13185f, 2.4622f, 3.9437f);
    private static readonly Vector3 RpmRBase = new Vector3(-0.0864f, 2.4622f, 3.9437f);
    private static readonly Vector3 FuelScreenCenter = new Vector3(0.1085f, 2.4969f, 3.9435f);
    private const float FuelGaugeHeight = 0.056f;
    private const float GaugeGap = 0.0015f;   // 화면 면 → 막대(테두리 앞면 z 3.9424보다 안쪽)

    // 특수무장 모듈 → F-14 전용 무장 모형(이름 = 모듈 오브젝트 이름)
    private static readonly Dictionary<string, string> CustomGroup = new Dictionary<string, string>
    {
        { "Module_4AAM", "AIM54_Belly" },
        { "Module_LAAM", "AIM54_Glove" }, { "Module_HVAA", "AIM54_Glove" },   // ADAM은 E 모형 그대로(2026-12-06 사용자 "ADAM은 기존이랑같은외형으로") — 글러브 파일런에 E 묶음 복사본
        { "Module_SASM", "AIM9_Glove" }, { "Module_QAAM", "AIM9_Glove" }, { "Module_CCAA", "AIM9_Glove" },
        { "Module_HPAA", "AIM120_Glove" },
    };
    // AIM-54 탄 프리팹으로 바꾸는 모듈(Fox3)
    private static readonly string[] Aim54Modules = { "Module_4AAM", "Module_LAAM", "Module_HVAA" };   // ADAM은 E 탄 그대로
    // 동체 아래(AIM-54 네 자리)에 다는 E 무장 묶음: 폭탄 · 4연장
    private static readonly HashSet<string> BellyGroups = new HashSet<string> { "UGB", "4AGM", "LGB" };

    // 글러브 파일런에 맞닿게 다는 E 무장 묶음(포드류 — 2026-12-07): 몸통 윗면 높이로 맞추면 상자 · 레일 · 접이 날개가 파일런을 파고들고(RGP 레일 0.19m · SCM 0.1m · TLP 0.06m)
    // 옆 레일의 AIM-9 날개가 포드를 뚫었다(사용자 "레일건 마운트 위치 이상함 / LGR은 날개가 안 삐져나오게 살짝 아래에 띄워서 / TLP · SCM도 마운트를 파고듦").
    // 미사일류(ADAM · LAGM · LASM …)는 X자 날개가 파일런을 끼고 앉는 게 맞아 그대로 둔다
    private static readonly HashSet<string> GloveContact = new HashSet<string> { "Rocket", "RGP", "RGPD", "TLP", "TLPD", "GPOD", "AEWS", "SCM", "MMP", "MSMC" };
    private const float GlovePylonHalf = 0.05f;   // 파일런 기둥 반폭(재서 얻음 — 아랫면 y 1.71, 폭 0.16 미만)
    private const float GloveFinClear = 0.02f;    // AIM-9 날개와 띄우는 틈
    private const float GloveFinClearRocket = 0.06f;   // 로켓 포드(RKT · LGR)는 눈에 보이게 띄운다(사용자 "살짝 아래에 띄워서") — 2cm면 보는 각도에 따라 날개가 닿아 보였다
    // 글러브 옆 위치등(E의 LEX 등 'NavLight? (1)' 자리 — 기체 기준). 가변익을 따라가지 않는다(처음엔 날개 끝 등과 같은 만큼 옮겨 날개 앞 2.7m 허공에 떠 있었다)
    private static readonly Vector3 GloveLight = new Vector3(2.45f, 2.27f, -1.0f);
    // 충돌방지등(흰 별 섬광 — SSY 원본처럼 두 수직꼬리 꼭대기, 6-419). 기체 기준(왼쪽 · 오른쪽은 x 부호만)
    private static readonly Vector3 StrobeFinTop = new Vector3(1.39f, 4.53f, -9.0f);
    public const string StrobesName = "ACO_F14_Strobes";

    public static bool ModelAvailable()
    {
        return AssetDatabase.LoadAssetAtPath<GameObject>(SrcPath) != null && AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(CtrlSrc) != null;
    }

    /// E 프리팹에 F-14 프로필이 이미 있는가(다른 설치 도구가 끝에 다시 부를지).
    public static bool HasProfile()
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        ACO_AirframeVariant v = asset != null ? asset.GetComponentInChildren<ACO_AirframeVariant>(true) : null;
        return v != null && v.ProfileCount() > TypeF14 && v.Profiles[TypeF14] != null;
    }

    public static bool Installed()
    {
        if (!ModelAvailable()) { return true; }
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        ACO_AirframeVariant v = asset != null ? asset.GetComponentInChildren<ACO_AirframeVariant>(true) : null;
        return v == null || (v.ProfileCount() > TypeF14 && v.Profiles[TypeF14] != null && v.ProfileAvailable(TypeF14));
    }

    [MenuItem("ACO/Airframe Variant/Install F-14 Profile")]
    public static void Install()
    {
        if (EditorApplication.isPlaying) { Debug.LogError("[ACO] F-14: 플레이 중에는 설치하지 않습니다."); return; }
        GameObject srcAsset = AssetDatabase.LoadAssetAtPath<GameObject>(SrcPath);
        if (!ModelAvailable()) { Debug.LogError($"[ACO] F-14: studio symphony 모델이 없습니다: {SrcPath}"); return; }
        var log = new List<string>();
        RuntimeAnimatorController ctrl = BuildController(log);
        if (ctrl == null) { return; }
        var aim54Of = new Dictionary<GameObject, GameObject>();   // 원래 탄 프리팹 → AIM-54 변형

        GameObject root = PrefabUtility.LoadPrefabContents(ACO_AirframeInstaller.EPath);
        GameObject src = Object.Instantiate(srcAsset);
        src.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            ACO_AirframeVariant v = root.GetComponentInChildren<ACO_AirframeVariant>(true);
            if (v == null) { Debug.LogError("[ACO] F-14: 기체 형식 스위치가 없습니다 — 먼저 기체 형식 설치."); return; }
            if (v.ProfileCount() < 3 || v.Profiles[2] == null) { Debug.LogError("[ACO] F-14: 형식 2번(F-35B)이 없습니다 — F-14는 3번이라 F-35B를 먼저 설치하세요."); return; }
            Transform eV = root.GetComponentInChildren<Rigidbody>(true).transform;
            Transform hV = src.GetComponentInChildren<Rigidbody>(true).transform;
            SaccAirVehicle eSav = root.GetComponentInChildren<SaccAirVehicle>(true);
            ACO_AirframeProfile pE = v.Profiles[0];
            ACO_AirframeInstaller.RemoveAtG(root);   // 대지 카메라 화면은 쓰지 않는다(2026-12-06)

            // ── AIM-54 탄 프리팹(콜드 런치) ──
            Transform a54Src = FindIn(hV, "a54");
            if (a54Src == null) { Debug.LogError("[ACO] F-14: SSY 모델에 a54가 없습니다."); return; }
            Quaternion a54Rel = Quaternion.Inverse(hV.rotation) * a54Src.rotation;
            float a54Scale = a54Src.lossyScale.x / Mathf.Max(hV.lossyScale.x, 1e-6f);
            foreach (ACO_DFUNC_Missile m in root.GetComponentsInChildren<ACO_DFUNC_Missile>(true))
            {
                if (!Aim54Modules.Contains(m.name) || m.Missile == null || aim54Of.ContainsKey(m.Missile)) { continue; }
                GameObject variant = EnsureAim54Prefab(m.Missile, a54Rel, a54Scale, log);
                if (variant != null) { aim54Of[m.Missile] = variant; }
            }

            // ── 프로필 · 모델 ──
            Transform pt = v.transform.Find(ProfileName);
            if (pt == null) { pt = new GameObject(ProfileName).transform; pt.SetParent(v.transform, false); }
            pt.localPosition = Vector3.zero; pt.localRotation = Quaternion.identity; pt.localScale = Vector3.one;
            ACO_AirframeProfile p = pt.GetComponent<ACO_AirframeProfile>();
            if (p == null) { p = pt.gameObject.AddUdonSharpComponent<ACO_AirframeProfile>(); }
            foreach (string old in new[] { "Model", "Anchors" }) { Transform o = pt.Find(old); if (o != null) { Object.DestroyImmediate(o.gameObject); } }
            Transform eMesh = eV.Find("FA-18F");
            Transform oldCols = eMesh != null ? eMesh.Find(CollidersName) : null;
            if (oldCols != null) { Object.DestroyImmediate(oldCols.gameObject); }

            // SSY 바퀴는 모델과 같은 묶음(cliderANDgear)이라 먼저 잰다
            var hWheelPos = new List<Vector3>(); var hWheelR = new List<float>();
            foreach (WheelCollider hw in hV.GetComponentsInChildren<WheelCollider>(true)) { hWheelPos.Add(ACO_F35BInstaller.Center(hw, hV)); hWheelR.Add(hw.radius); }
            if (hWheelPos.Count == 0) { Debug.LogError("[ACO] F-14: SSY 바퀴를 찾지 못했습니다."); return; }
            // SSY 자리(모델을 떼기 전)
            Transform H(string path) { Transform t = hV.Find(path); if (t == null) { log.Add("SSY 부품 없음: " + path); } return t; }
            Vector3 LP(Transform t, Transform veh) { return veh.InverseTransformPoint(t.position); }
            Quaternion LR(Transform t, Transform veh) { return Quaternion.Inverse(veh.rotation) * t.rotation; }
            Transform hEye = H("PilotSeat/TargetEyePosition"), hEyeR = H("PassengerSeat/TargetEyePosition");
            Transform hL = H("InVehicleOnly/StickDisplayL"), hR = H("InVehicleOnly/StickDisplayR");
            Transform hGun = H("EffectsController/GunParticle_pilot");
            Transform hPlaneGun = FindIn(hV, "PlaneGun");
            Transform hHook = FindIn(hV, "HookDetector");
            Transform hCom = H("SaccAirVehicle/CenterOfMass"), hAamT = H("SaccAirVehicle/AAMTarget");
            Vector3 eyeF = hEye ? LP(hEye, hV) : new Vector3(0f, 2.840f, 3.550f), eyeR = hEyeR ? LP(hEyeR, hV) : new Vector3(0f, 2.932f, 2.320f);
            // 왼쪽 스틱 화면은 새 왼쪽 MFD(오른쪽 MFD 복사본)에 — SSY 왼쪽 자리(가운데 MFD)는 지도 자리
            // 화면 가운데(메시에서 잰 값 — 6-441): SSY 자리는 오른쪽 화면 가운데보다 1.7 mm 오른쪽 · 4.6 mm 위라 삐뚤어 보였다. 깊이(z)만 SSY
            float stickZ = hR ? LP(hR, hV).z : 3.910f;
            Vector3 stickR = new Vector3(MfdRScreen.x, MfdRScreen.y, stickZ), stickL = new Vector3(MfdLScreen.x, MfdLScreen.y, stickZ);
            Quaternion stickRot = hL ? LR(hL, hV) : Quaternion.identity;
            float stickLossy = hL ? hL.lossyScale.x : 0.074f;
            Vector3 gunPos = hGun ? LP(hGun, hV) : new Vector3(-0.54f, 1.709f, 10.27f);
            Vector3 hookPos = hHook ? LP(hHook, hV) : new Vector3(0f, 0.153f, -6.471f);

            GameObject model = BuildModel(pt, eV, hV, ctrl, log);
            BuildPanel(model, eV, log);
            GameObject cols = BuildColliders(eMesh != null ? eMesh : eV, eV, hV, log);
            Transform anchors = new GameObject("Anchors").transform;
            anchors.SetParent(pt, false);
            Transform mt = model.transform;
            Renderer[] modelRends = model.GetComponentsInChildren<Renderer>(true);

            // ── 공용 부품 → 앵커 ──
            var parts = new List<Transform>();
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
            Transform E(string path) { Transform t = eV.Find(path); if (t == null) { log.Add("E 부품 없음: " + path); } return t; }

            // 좌석: 눈 기준점끼리 맞춘다(F-35B와 같은 방식)
            Transform eSeat = E("PilotSeat"), eEye = E("PilotSeat/TargetEyePosition");
            Transform eSeatR = E("PassengerSeat"), eEyeR = E("PassengerSeat/TargetEyePosition");
            Vector3 dF = eEye ? eyeF - LP(eEye, eV) : Vector3.zero, dR = eEyeR ? eyeR - LP(eEyeR, eV) : Vector3.zero;
            log.Add($"좌석 이동: 앞 {dF:F3} · 뒤 {dR:F3}");
            Add(eSeat, LP(eSeat, eV) + dF, LR(eSeat, eV), Vector3.one);
            Add(eSeatR, LP(eSeatR, eV) + dR, LR(eSeatR, eV), Vector3.one);
            Transform eHud = E("InVehicleOnly/HUDController");
            if (eHud) { Add(eHud, LP(eHud, eV) + dF, LR(eHud, eV), Vector3.one); }
            // 스틱 표시: 캔버스는 SSY 좌우 표시 가운데, 좌우 표시는 SSY 자리 각각(크기 = SSY 사각형)
            Transform eSdc = E("InVehicleOnly/StickDisplayCanvas");
            Transform eSl = eSdc ? eSdc.Find("StickDisplayL") : null, eSr = eSdc ? eSdc.Find("StickDisplayR") : null;
            if (eSdc && eSl && eSr)
            {
                float k = stickLossy / Mathf.Max(eSl.lossyScale.x, 1e-6f);
                Add(eSdc, (stickL + stickR) * 0.5f, stickRot, Vector3.one * k);
                Add(eSl, stickL + stickRot * Vector3.back * 0.001f, stickRot, Vector3.one);
                Add(eSr, stickR + stickRot * Vector3.back * 0.001f, stickRot, Vector3.one);
            }
            // 지도: 가운데 MFD 화면에(검은 테두리는 E/F 렌더러 목록이라 숨김)
            Transform eMap = E("InVehicleOnly/ACO_CockpitMap");
            if (eMap)
            {
                FitMap(eMap, eV, FrontMapCenter + Vector3.back * ScreenGap, FrontMapSide, Quaternion.identity, Add);
            }
            // 엔진 RPM · 연료계(6-440): 계기판 아래 왼쪽 테이프 · 오른쪽 방패 화면에
            Transform eRpmL = E("InVehicleOnly/RPM.L"), eRpmR = E("InVehicleOnly/RPM.R"), eFuel = E("InVehicleOnly/fuelguage");
            if (eRpmL) { Add(eRpmL, RpmLBase + Vector3.back * GaugeGap, LR(eRpmL, eV), Vector3.one); }
            if (eRpmR) { Add(eRpmR, RpmRBase + Vector3.back * GaugeGap, LR(eRpmR, eV), Vector3.one); }
            Renderer[] fuelRends = eFuel ? eFuel.GetComponentsInChildren<Renderer>(true) : new Renderer[0];
            Renderer fuelFrame = eFuel ? eFuel.GetComponent<Renderer>() : null;
            if (eFuel && fuelFrame)
            {
                Bounds fb = ACO_F35BInstaller.VertexBounds(new[] { fuelFrame }, eV);
                float kf = FuelGaugeHeight / Mathf.Max(fb.size.y, 1e-4f);
                Vector3 off = fb.center - LP(eFuel, eV);   // 틀 가운데 − 기준점(회전은 그대로라 배율만 곱한다)
                Vector3 c = FuelScreenCenter + Vector3.back * GaugeGap;
                Add(eFuel, new Vector3(c.x - off.x * kf, c.y - off.y * kf, c.z), LR(eFuel, eV), Vector3.one * kf);
                log.Add($"연료계: 틀 {fb.size.x * kf * 100f:F1} × {fb.size.y * kf * 100f:F1} cm (배율 {kf:F2})");
            }
            // 기총: SSY 자리(기수 앞 — SSY가 자기 충돌체에 안 맞게 둔 자리)
            foreach (string g in new[] { "EffectsController/GunParticle_pilot", "EffectsController/GunParticle_other", "EffectsController/GunParticle_Smoke" })
            {
                Transform e = E(g); if (e) { Add(e, gunPos, LR(e, eV), Vector3.one); }
            }
            Transform ePlaneGun = E("SoundController/AttachedSounds/PlaneGun");
            if (ePlaneGun) { Add(ePlaneGun, hPlaneGun ? LP(hPlaneGun, hV) : gunPos, LR(ePlaneGun, eV), Vector3.one); }
            // 무게중심: 앞뒤 · 좌우는 SSY, 높이는 E(F-35B 교훈 — 롤 축이 높으면 축이 틀어진 느낌)
            Transform eCom = E("SaccAirVehicle/CenterOfMass");
            if (eCom && hCom) { Vector3 c = LP(hCom, hV); c.y = LP(eCom, eV).y; Add(eCom, c, LR(eCom, eV), Vector3.one); }
            Transform eAamT = E("SaccAirVehicle/AAMTarget");
            if (eAamT && hAamT) { Add(eAamT, LP(hAamT, hV), LR(eAamT, eV), Vector3.one); }
            // 바퀴: E 바퀴 축 중심이 SSY 바퀴 축 중심에, 반지름은 SSY
            WheelCollider[] eWheels = v.Wheels != null && v.Wheels.Length > 0 ? v.Wheels : eV.GetComponentsInChildren<WheelCollider>(true);
            var radius = new List<float>();
            foreach (WheelCollider ew in eWheels)
            {
                if (ew == null) { radius.Add(0f); continue; }
                Vector3 ec = ACO_F35BInstaller.Center(ew, eV);
                int hi = Enumerable.Range(0, hWheelPos.Count).OrderBy(i => Vector3.Distance(hWheelPos[i], ec)).First();
                Vector3 hc = hWheelPos[hi];
                Vector3 off = Quaternion.Inverse(eV.rotation) * (ew.transform.rotation * Vector3.Scale(ew.center, ew.transform.lossyScale));
                Add(ew.transform, hc - off, LR(ew.transform, eV), Vector3.one);
                radius.Add(hWheelR[hi]);
                if (ec.z > 1f)
                {
                    // 캐터펄트 지점은 앞바퀴를 따라간다(F-35B 방식)
                    Transform cat = E("DialFunctions/Automated/DFUNC_Catapult");
                    if (cat) { Add(cat, LP(cat, eV) + new Vector3(0f, hc.y - ec.y, hc.z - ec.z), LR(cat, eV), Vector3.one); }
                }
            }
            Transform eHook = E("DialFunctions/Automated/DFUNC_Hook/HookDetector");
            if (eHook) { Add(eHook, hookPos, LR(eHook, eV), Vector3.one); }

            // 날개 끝 효과: 다 편 자세(모델 기본) 날개 끝 기준, 날개를 따라간다(가변익 — ACO_AnimatorMirror.WingFollowers)
            Transform eModel = eV.Find("FA-18F");
            Vector3 eTipL = Tip(eModel.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Main.E"), eV, -1);
            Vector3 fTipL = Tip(modelRends, eV, -1), fTipR = Tip(modelRends, eV, 1);
            Vector3 eTipR = new Vector3(-eTipL.x, eTipL.y, eTipL.z);
            log.Add($"날개 끝: E {eTipL:F2} → F-14 {fTipL:F2} / {fTipR:F2}");
            Transform wing2L = FindIn(mt, "wing2.L"), wing2R = FindIn(mt, "wing2.R");
            if (!wing2L || !wing2R) { log.Add("가변익 뼈(wing2.L/R)를 찾지 못했습니다 — 날개 끝 효과가 날개를 따라가지 않습니다"); }
            var follow = new List<Transform>(); var followBone = new List<Transform>();
            foreach (Transform t in E("EffectsController").GetComponentsInChildren<Transform>(true))
            {
                bool left = t.name == "WingTipTrail_L" || t.name.StartsWith("NavLightL");
                bool right = t.name == "WingTipTrail_R" || t.name.StartsWith("NavLightR");
                if (!left && !right) { continue; }
                Vector3 e = LP(t, eV);
                if (t.name.EndsWith("(1)"))
                {
                    // E의 LEX 위치등 → 글러브 옆(고정 — 2026-12-07)
                    Add(t, new Vector3(left ? -GloveLight.x : GloveLight.x, GloveLight.y, GloveLight.z), LR(t, eV), Vector3.one);
                    continue;
                }
                // 날개 끝 바로 그 자리(6-418): 처음엔 E 등과 E 날개 끝의 차이를 더했는데, E 날개 끝 정점은 끝 레일 뒤쪽이라 등이 1.5 m 앞에 있어
                // F-14에서는 날개 앞 허공에 떴다. 위치등은 끝에서 3 cm 바깥, 비행운은 끝 그대로
                Vector3 tip = left ? fTipL : fTipR;
                Add(t, t.name.StartsWith("NavLight") ? tip + new Vector3(left ? -0.03f : 0.03f, 0f, 0f) : tip, LR(t, eV), Vector3.one);
                Transform bone = left ? wing2L : wing2R;
                if (bone) { follow.Add(t); followBone.Add(bone); }
            }
            // 일반 미사일: 글러브 레일의 AIM-9(a9 — 늘 보인다) 가운데에서
            Renderer a9L = modelRends.FirstOrDefault(r => r.name == "a9"), a9R = modelRends.FirstOrDefault(r => r.name == "a9 (1)");
            if (a9L && a9R && eV.InverseTransformPoint(a9L.bounds.center).x > 0f) { Renderer tmp = a9L; a9L = a9R; a9R = tmp; }
            Transform wl = E("DialFunctions/R/LaunchPoint/Wingtip/AAMLaunchPointL"), wr = E("DialFunctions/R/LaunchPoint/Wingtip/AAMLaunchPointR");
            if (wl && a9L) { Add(wl, ACO_F35BInstaller.VertexBounds(new[] { a9L }, eV).center, LR(wl, eV), Vector3.one); }
            if (wr && a9R) { Add(wr, ACO_F35BInstaller.VertexBounds(new[] { a9R }, eV).center, LR(wr, eV), Vector3.one); }
            if (!a9L || !a9R) { log.Add("글러브 AIM-9(a9)를 찾지 못해 일반 미사일 발사 지점을 옮기지 않았습니다"); }
            // 애프터버너 · 열기: 왼쪽 노즐로(렌더러는 E/F 목록이라 숨김 — 빛 · 소리 자리만)
            Transform abL = FindIn(mt, "ABpartvol2");
            foreach (string g in new[] { "FA-18F/AB.L", "FA-18F/HazeParticle.L" })
            {
                Transform e = E(g); if (e && abL) { Add(e, LP(abL, eV), LR(e, eV), Vector3.one); }
            }

            // ── 후방석 화면(F형 ACO_RearCockpit을 F-14 RIO 계기판으로) ──
            Transform rear = eV.Find(ACO_HUDBuilder.RearCockpitName);
            if (rear != null)
            {
                Transform rMap = rear.Find("Map"), rScr = rear.Find("Screens");
                Transform rCam = rear.Find("ForwardCamera");
                Transform S(string n) { Transform t = rScr != null ? rScr.Find(n) : null; if (t == null) { log.Add("후방석 화면 부품 없음: " + n); } return t; }
                float km = 1f;
                if (rMap)
                {
                    // 지도는 아래 화면 칸에(위 칸은 레이더 스코프 — ACO_PhoenixInstaller)
                    km = FitMap(rMap, eV, RearLowerMapCenter + Vector3.back * ScreenGap, RearLowerMapSide, LR(rMap, eV), Add);
                }
                Transform legend = S("rear.legend");
                if (legend && rMap)
                {
                    // 범례는 두 화면 사이 턱 그대로(지도 바로 위) — 크기는 예전 지도(RearMapSide) 때 배율로 둔다(턱 폭에 맞춘 값)
                    float kl = km * RearMapSide / RearLowerMapSide;
                    Vector3 offE = LP(legend, eV) - LP(rMap, eV);
                    Add(legend, new Vector3(RearLowerMapCenter.x + offE.x * kl, RearLegendY, RearLegendZ - ScreenGap), LR(legend, eV), Vector3.one * kl);
                }
                Transform fwd = S("ForwardScreen");
                if (fwd) { Add(fwd, RearLower + Vector3.back * ScreenGap, LR(fwd, eV), Vector3.one * RearCamScale); }
                Transform rwr = S("Rwr"), rwrText = S("RwrText");
                if (rwr) { Add(rwr, RearRight + Vector3.back * ScreenGap, LR(rwr, eV), Vector3.one * RearRwrScale); }
                if (rwrText) { Add(rwrText, new Vector3(RearRight.x, RearRwrTextY, RearRwrTextZ - ScreenGap), LR(rwrText, eV), Vector3.one); }
                Transform mis = S("MissionText"), pil = S("PilotText");
                if (mis) { Add(mis, RearMission + Vector3.back * ScreenGap, LR(mis, eV), Vector3.one * RearTextScale); }
                if (pil) { Add(pil, RearPilot + Vector3.back * ScreenGap, LR(pil, eV), Vector3.one * RearTextScale); }
                if (rCam) { Add(rCam, LP(rCam, eV) + dF, LR(rCam, eV), Vector3.one); }
            }
            else { log.Add("후방석 화면(ACO_RearCockpit)이 없습니다 — 기체 형식 설치를 먼저"); }

            // ── 특수무장 모형(WeaponVis_F14) ──
            ACO_DFUNC_Special special = root.GetComponentInChildren<ACO_DFUNC_Special>(true);
            Transform wvF = new GameObject(WeaponVisName).transform;
            wvF.SetParent(mt, false);
            var hiddenRends = new List<Renderer>();
            // SSY 고정 무장(a54 ×4 · a120 ×2)의 자리: 동체 아래 네 자리 · 글러브 파일런 좌우
            var a54s = modelRends.Where(r => r.name.StartsWith("a54")).ToList();
            var a120s = modelRends.Where(r => r.name.StartsWith("a120")).ToList();
            var belly = a54s.Select(r => (r, b: ACO_F35BInstaller.VertexBounds(new[] { r }, eV))).ToList();
            var bellySt = new List<Station>();   // 순서: 앞 R, 앞 L, 뒤 R, 뒤 L
            foreach (var (r, b) in belly.OrderByDescending(x => x.b.center.z).ThenByDescending(x => x.b.center.x))
            {
                bellySt.Add(new Station { Center = b.center, Top = BodyTop(new[] { r }, eV, b), Side = b.center.x < 0f ? -1 : 1, Front = b.center.z > belly.Average(x => x.b.center.z), Src = r.transform });
            }
            var glove = new Dictionary<int, Station>();
            foreach (Renderer r in a120s)
            {
                Bounds b = ACO_F35BInstaller.VertexBounds(new[] { r }, eV);
                int side = b.center.x < 0f ? -1 : 1;
                glove[side] = new Station { Center = b.center, Top = BodyTop(new[] { r }, eV, b), Side = side, Src = r.transform };
            }
            if (bellySt.Count != 4 || glove.Count != 2) { Debug.LogError($"[ACO] F-14: 무장 자리를 못 찾았습니다(동체 아래 {bellySt.Count} · 글러브 {glove.Count})."); return; }
            // 전용 묶음
            var groups = new Dictionary<string, Transform>();
            Transform NewGroup(string n) { Transform g = new GameObject(n).transform; g.SetParent(wvF, false); groups[n] = g; return g; }
            // 동체 아래 AIM-54 ×4: 모델의 a54를 그대로 옮긴다(장착했을 때만 보인다 — 쏘면 그 칸이 사라진다)
            Transform gBelly = NewGroup("AIM54_Belly");
            var bellyUnits = new List<Transform>();
            foreach (Station s in bellySt) { s.Src.SetParent(gBelly, true); bellyUnits.Add(s.Src); }
            // 글러브 AIM-54 · AIM-9 · AIM-120(모델의 a120은 그대로 옮기고, 나머지는 메시 복사본을 a120 자리에)
            Transform gG54 = NewGroup("AIM54_Glove"), gG9 = NewGroup("AIM9_Glove"), gG120 = NewGroup("AIM120_Glove");
            foreach (Renderer r in a120s) { r.transform.SetParent(gG120, true); }
            Renderer a9Any = a9L != null ? a9L : modelRends.FirstOrDefault(r => r.name.StartsWith("a9"));
            Renderer a54Any = a54s.FirstOrDefault();
            foreach (var kv in glove)
            {
                foreach (var (proto, grp) in new[] { (a54Any, gG54), (a9Any, gG9) })
                {
                    if (proto == null) { continue; }
                    GameObject c = Object.Instantiate(proto.gameObject, grp, true);
                    c.name = proto.name.Split(' ')[0] + (kv.Key < 0 ? "_L" : "_R");
                    Renderer cr = c.GetComponent<Renderer>();
                    cr.enabled = true;
                    Bounds cb = ACO_F35BInstaller.VertexBounds(new[] { cr }, eV);
                    float top = BodyTop(new[] { cr }, eV, cb);
                    Vector3 d = new Vector3(kv.Value.Center.x - cb.center.x, kv.Value.Top - top, kv.Value.Center.z - cb.center.z);
                    c.transform.position += eV.TransformVector(d);
                }
            }
            foreach (Transform g in groups.Values) { g.gameObject.SetActive(false); }
            // ── RIO 피닉스(6-415): 특수무장이 비운 자리의 AIM-54(동체 아래 특수무장 → 글러브 2발, 아니면 동체 아래 4발) · 스코프 · 유도 원 ──
            {
                var bellyIds = new List<string>();
                for (int mi = 0; special != null && special.Modules != null && special.ModuleIds != null && mi < special.Modules.Length && mi < special.ModuleIds.Length; mi++)
                {
                    UdonSharpBehaviour mod = special.Modules[mi];
                    GameObject vis = special.ModuleVisuals != null && mi < special.ModuleVisuals.Length ? special.ModuleVisuals[mi] : null;
                    if (mod == null) { continue; }
                    bool onBelly = (CustomGroup.TryGetValue(mod.name, out string cg) && cg == "AIM54_Belly") || (vis != null && BellyGroups.Contains(vis.name.Trim()));
                    if (onBelly) { bellyIds.Add(special.ModuleIds[mi]); }
                }
                ACO_PhoenixInstaller.Build(root, v, mt, wvF, gBelly, gG54, eV, rear, RearScopeCenter + Vector3.back * ScreenGap, RearScopeSize, (eyeF + eyeR) * 0.5f, bellyIds.ToArray(), log);
            }

            // E 묶음 복사본(나머지 특수무장): 글러브는 한쪽 하나, 폭탄 · 4연장은 동체 아래 네 자리
            var cloneOf = new Dictionary<Transform, Transform>();
            var cloneGroupOf = new Dictionary<Transform, Transform>();   // E 묶음 → 복사본 묶음
            var hiddenPods = new HashSet<Transform>();
            var sideUnits = new Dictionary<Transform, List<(Transform u, Bounds b)>>();   // 복사본 묶음 → 보이는 무장 한 발씩
            if (special != null && special.Modules != null && special.ModuleVisuals != null)
            {
                for (int mi = 0; mi < special.Modules.Length && mi < special.ModuleVisuals.Length; mi++)
                {
                    UdonSharpBehaviour mod = special.Modules[mi];
                    GameObject vis = special.ModuleVisuals[mi];
                    if (mod == null || vis == null || CustomGroup.ContainsKey(mod.name) || cloneGroupOf.ContainsKey(vis.transform)) { continue; }
                    GameObject cg = Object.Instantiate(vis, wvF, true);
                    cg.name = vis.name.Trim();
                    cg.SetActive(false);
                    Transform[] s0 = vis.GetComponentsInChildren<Transform>(true), s1 = cg.GetComponentsInChildren<Transform>(true);
                    for (int i = 0; i < s0.Length && i < s1.Length; i++) { cloneOf[s0[i]] = s1[i]; }
                    cloneGroupOf[vis.transform] = cg.transform;
                    // 지난 설치 · F-35B가 넣은 것(발사 지점 · 레일)은 E 묶음에 없다 — 복사본도 깨끗
                    Transform holder = cg.transform.Find("Weapons") ?? cg.transform;
                    var pods = holder.Cast<Transform>().Where(x => x.name.StartsWith("pyron") || x.name.StartsWith("CenterPyron")).ToList();
                    foreach (Renderer hw in cg.GetComponentsInChildren<Renderer>(true)) { if (IsMountHardware(hw)) { hiddenRends.Add(hw); } }
                    var units = new List<(Transform u, Bounds b)>();
                    if (BellyGroups.Contains(cg.name))
                    {
                        var all = new List<Transform>();
                        foreach (Transform pd in pods.Where(x => Mathf.Abs(LP(x, eV).x) > 0.5f)) { all.AddRange(WeaponUnits(pd)); }
                        foreach (Transform pd in pods.Where(x => Mathf.Abs(LP(x, eV).x) <= 0.5f)) { hiddenPods.Add(pd); }
                        // 4발이 안 되면(LGB 2발) 복제해 4발로(2026-12-06 사용자 "lgb도 동체아래는 4개로")
                        var src4 = all.OrderBy(u => UnitBounds(u, eV).center.x).ToList();
                        while (all.Count < 4 && src4.Count > 0)
                        {
                            Transform proto = src4[all.Count % src4.Count];
                            GameObject dup = Object.Instantiate(proto.gameObject, proto.parent, true);
                            dup.name = proto.name + "_F14dup";
                            all.Add(dup.transform);
                        }
                        // 자리: 왼쪽 것은 왼쪽 앞 · 뒤, 오른쪽 것은 오른쪽 앞 · 뒤
                        var left = all.Where(u => UnitBounds(u, eV).center.x < 0f).ToList();
                        var right = all.Where(u => UnitBounds(u, eV).center.x >= 0f).ToList();
                        while (left.Count < 2 && right.Count > 2) { left.Add(right[right.Count - 1]); right.RemoveAt(right.Count - 1); }
                        while (right.Count < 2 && left.Count > 2) { right.Add(left[left.Count - 1]); left.RemoveAt(left.Count - 1); }
                        float lenMax = all.Count > 0 ? all.Max(u => UnitBounds(u, eV).size.z) : 0f;
                        foreach (var (list, side) in new[] { (left, -1), (right, 1) })
                        {
                            var st = bellySt.Where(s => s.Side == side).OrderByDescending(s => s.Center.z).ToList();
                            for (int i = 0; i < list.Count; i++)
                            {
                                if (i >= st.Count) { foreach (Renderer hr in UnitRends(list[i])) { hiddenRends.Add(hr); } continue; }
                                // 앞뒤 자리 사이(약 3.96 m)보다 길면 앞은 앞으로 · 뒤는 뒤로 밀어 겹치지 않게
                                float gap = st.Count > 1 ? st[0].Center.z - st[1].Center.z : 10f;
                                float push = Mathf.Max(0f, (lenMax + 0.1f - gap) * 0.5f) * (st[i].Front ? 1f : -1f);
                                PlaceUnit(list[i], st[i], eV, push);
                                units.Add((list[i], UnitBounds(list[i], eV)));
                            }
                        }
                    }
                    else
                    {
                        // 글러브: 한쪽에 무장이 든 포드 하나(가장 안쪽 — pyronout)만, 나머지 포드는 숨김
                        var dropMain = new List<Transform>(); var dropBy = new List<float>();
                        foreach (int side in new[] { -1, 1 })
                        {
                            var sp = pods.Where(x => Mathf.Sign(LP(x, eV).x) == side && Mathf.Abs(LP(x, eV).x) > 0.5f && UnitRends(x).Length > 0).OrderBy(x => Mathf.Abs(LP(x, eV).x)).ToList();
                            if (sp.Count == 0) { continue; }
                            Transform main = sp[0];
                            foreach (Transform o in sp.Skip(1)) { hiddenPods.Add(o); }
                            Renderer[] ws = UnitRends(main);
                            Bounds b = ACO_F35BInstaller.VertexBounds(ws, eV);
                            float top = BodyTop(ws, eV, b);
                            Station g = glove[side];
                            Vector3 d = new Vector3(g.Center.x - b.center.x, g.Top - top, g.Center.z - b.center.z);
                            main.position += eV.TransformVector(d);
                            if (GloveContact.Contains(cg.name))
                            {
                                dropMain.Add(main);
                                dropBy.Add(GloveDrop(UnitRends(main), modelRends.Where(r => r != null && !r.transform.IsChildOf(wvF)).ToArray(), eV, g.Center.x, cg.name == "Rocket" ? GloveFinClearRocket : GloveFinClear));
                            }
                            else { units.Add((main, ACO_F35BInstaller.VertexBounds(UnitRends(main), eV))); }
                        }
                        // 좌우가 같은 모양이면(차이 5cm 안) 큰 쪽에 맞춰 높이를 같게 — RGP처럼 좌우가 다른 것(축전기 · 레일)은 따로
                        if (dropBy.Count == 2 && Mathf.Abs(dropBy[0] - dropBy[1]) < 0.05f) { dropBy[0] = dropBy[1] = Mathf.Max(dropBy[0], dropBy[1]); }
                        for (int di = 0; di < dropMain.Count; di++)
                        {
                            if (dropBy[di] > 0f) { dropMain[di].position += eV.TransformVector(Vector3.down * dropBy[di]); }
                            units.Add((dropMain[di], ACO_F35BInstaller.VertexBounds(UnitRends(dropMain[di]), eV)));
                        }
                        if (dropMain.Count > 0) { log.Add($"글러브 {cg.name}: 파일런 · AIM-9 날개에 맞춰 {string.Join(" · ", dropBy.Select(x => x.ToString("F3")))}m 내림"); }
                        foreach (Transform pd in pods.Where(x => Mathf.Abs(LP(x, eV).x) <= 0.5f)) { hiddenPods.Add(pd); }
                    }
                    foreach (Transform pd in hiddenPods.Where(x => x.IsChildOf(cg.transform))) { foreach (Renderer hr in pd.GetComponentsInChildren<Renderer>(true)) { hiddenRends.Add(hr); } }
                    sideUnits[cg.transform] = units;
                    groups[cg.name] = cg.transform;
                }
            }
            foreach (Renderer r in hiddenRends.Where(r => r != null).Distinct()) { r.enabled = false; }
            // 전용 묶음의 무장 한 발씩
            foreach (string n in new[] { "AIM54_Belly", "AIM54_Glove", "AIM9_Glove", "AIM120_Glove" })
            {
                sideUnits[groups[n]] = groups[n].Cast<Transform>().Select(u => (u, UnitBounds(u, eV))).ToList();
            }

            // ── 모듈별 무장 모형 · 발사 지점 · 효과 ──
            var lpMods = new List<ACO_DFUNC_Missile>(); var lpStart = new List<int>(); var lpCount = new List<int>(); var lpFlat = new List<Transform>();
            var lpLog = new List<string>();
            var visOut = new GameObject[special != null && special.ModuleVisuals != null ? special.ModuleVisuals.Length : 0];
            var sigOut = new string[visOut.Length];
            var customInd = new Dictionary<ACO_DFUNC_Missile, GameObject[]>();
            for (int mi = 0; special != null && mi < special.Modules.Length && mi < visOut.Length; mi++)
            {
                var m = special.Modules[mi] as ACO_DFUNC_Missile;
                GameObject vis = special.ModuleVisuals[mi];
                if (special.Modules[mi] == null || vis == null) { continue; }
                Transform grp;
                bool custom = CustomGroup.TryGetValue(special.Modules[mi].name, out string gname);
                if (custom) { grp = groups[gname]; sigOut[mi] = "custom"; }
                else if (cloneGroupOf.TryGetValue(vis.transform, out grp)) { sigOut[mi] = ACO_F35BInstaller.GroupSig(vis.transform); }
                else { continue; }
                visOut[mi] = grp.gameObject;
                if (m == null || m.LaunchPoints == null || m.LaunchPoints.Length == 0 || lpMods.Contains(m)) { continue; }
                var units = sideUnits.TryGetValue(grp, out var uu) ? uu : new List<(Transform u, Bounds b)>();
                int len = m.LaunchPoints.Length, n = Mathf.Max(len, m.SlotCount);
                var arr = new Transform[n];
                var used = new Dictionary<int, int>();
                var desc = new List<string>();
                // 4AAM: 칸 i의 잔탄 표시 = 그 칸을 쏘는 AIM-54(같은 쪽 앞 → 뒤)
                bool bellyInd = gname == "AIM54_Belly" && m.SlotReadyIndicators != null && m.SlotReadyIndicators.Length > 0;
                var ind = bellyInd ? new GameObject[m.SlotReadyIndicators.Length] : null;
                for (int i = 0; i < n; i++)
                {
                    Transform lpE = m.LaunchPoints[i % len];
                    if (lpE == null) { desc.Add("-"); continue; }
                    if (!custom && cloneOf.TryGetValue(lpE, out Transform lpc) && !hiddenPods.Any(hp => lpc.IsChildOf(hp))) { arr[i] = lpc; desc.Add("복사본"); continue; }   // 포드 안 지점(MMP · MSMC · RGP …)
                    if (lpE.parent != null && lpE.parent.name == "Wingtip") { arr[i] = lpE; desc.Add("글러브 레일"); continue; }   // ECM — 공용 지점(글러브 AIM-9 자리로 옮겨 감)
                    if (units.Count == 0) { arr[i] = lpE; desc.Add("="); continue; }
                    int side = LP(lpE, eV).x < 0f ? -1 : 1;
                    var same = units.Where(x => (x.b.center.x < 0f ? -1 : 1) == side).OrderBy(x => Mathf.Round(Mathf.Abs(x.b.center.x) * 10f)).ThenByDescending(x => x.b.center.z).ToList();   // 10cm 단위로 안쪽부터, 같으면 앞부터
                    if (same.Count == 0) { same = units.OrderBy(x => Vector3.Distance(x.b.center, LP(lpE, eV))).ToList(); }
                    used.TryGetValue(side, out int k);
                    used[side] = k + 1;
                    var pick = same[k % same.Count];
                    var go = new GameObject($"{LpPrefix}{m.name}_{i}");
                    go.transform.SetParent(pick.u, false);
                    go.transform.SetPositionAndRotation(eV.TransformPoint(pick.b.center), eV.rotation);
                    go.transform.localScale = Vector3.one;
                    arr[i] = go.transform;
                    if (ind != null && i < ind.Length) { ind[i] = pick.u.gameObject; }
                    desc.Add($"{pick.u.name}({pick.b.center.x:F2},{pick.b.center.z:F2})");
                }
                if (ind != null) { customInd[m] = ind; }
                lpMods.Add(m); lpStart.Add(lpFlat.Count); lpCount.Add(n); lpFlat.AddRange(arr);
                lpLog.Add($"{m.name}: " + string.Join(" ", desc));
            }
            p.LaunchModules = lpMods.ToArray(); p.LaunchStart = lpStart.ToArray(); p.LaunchCount = lpCount.ToArray(); p.LaunchPointsFlat = lpFlat.ToArray();
            p.LaunchVehicleForward = true;
            p.SpecialVisuals = visOut; p.SpecialVisualsSig = sigOut;
            p.SpecialExtra = new GameObject[0]; p.SpecialExtraOf = new int[0];
            log.Add("F-14 발사 지점: " + string.Join(" / ", lpLog));
            // 효과(발사 불꽃 · 소리 · 레이저 빛 · 잔탄 표시) — 복사본 것, 4AAM 잔탄은 AIM-54
            {
                T Map<T>(T c) where T : Component { return c != null && cloneOf.TryGetValue(c.transform, out Transform ct) ? ct.GetComponent<T>() : null; }
                GameObject MapGo(GameObject o) { return o != null && cloneOf.TryGetValue(o.transform, out Transform ot) ? ot.gameObject : null; }
                var fxMods = new List<ACO_DFUNC_Missile>(); var fxFlash = new List<ParticleSystem>(); var fxSound = new List<AudioSource>(); var fxGlow = new List<GameObject>();
                var fxFlStart = new List<int>(); var fxFlCount = new List<int>(); var fxFlFlat = new List<ParticleSystem>();
                var fxIndStart = new List<int>(); var fxIndCount = new List<int>(); var fxIndFlat = new List<GameObject>();
                foreach (ACO_DFUNC_Missile m in root.GetComponentsInChildren<ACO_DFUNC_Missile>(true))
                {
                    bool cust = CustomGroup.ContainsKey(m.name);
                    ParticleSystem fl = cust ? null : Map(m.LaunchFlash); AudioSource so = cust ? null : Map(m.LaunchSound); GameObject gl = cust ? null : MapGo(m.LaserGlow);
                    ParticleSystem[] fls = !cust && m.LaunchFlashes != null && m.LaunchFlashes.Any(x => Map(x) != null) ? m.LaunchFlashes.Select(x => Map(x) ?? x).ToArray() : null;
                    GameObject[] ind = customInd.TryGetValue(m, out GameObject[] ci) ? ci
                        : (!cust && m.SlotReadyIndicators != null && m.SlotReadyIndicators.Any(x => MapGo(x) != null) ? m.SlotReadyIndicators.Select(x => MapGo(x) ?? x).ToArray() : null);
                    if (fl == null && so == null && gl == null && fls == null && ind == null) { continue; }
                    fxMods.Add(m); fxFlash.Add(fl); fxSound.Add(so); fxGlow.Add(gl);
                    fxFlStart.Add(fxFlFlat.Count); fxFlCount.Add(fls != null ? fls.Length : 0); if (fls != null) { fxFlFlat.AddRange(fls); }
                    fxIndStart.Add(fxIndFlat.Count); fxIndCount.Add(ind != null ? ind.Length : 0); if (ind != null) { fxIndFlat.AddRange(ind); }
                }
                p.FxModules = fxMods.ToArray(); p.FxLaunchFlash = fxFlash.ToArray(); p.FxLaunchSound = fxSound.ToArray(); p.FxLaserGlow = fxGlow.ToArray();
                p.FxFlashStart = fxFlStart.ToArray(); p.FxFlashCount = fxFlCount.ToArray(); p.FxFlashesFlat = fxFlFlat.ToArray();
                p.FxIndStart = fxIndStart.ToArray(); p.FxIndCount = fxIndCount.ToArray(); p.FxIndFlat = fxIndFlat.ToArray();
                log.Add($"F-14 무장 효과: 모듈 {fxMods.Count}개");
            }
            // AIM-54 탄 프리팹
            var mm = new List<ACO_DFUNC_Missile>(); var mt54 = new List<GameObject>();
            foreach (ACO_DFUNC_Missile m in root.GetComponentsInChildren<ACO_DFUNC_Missile>(true))
            {
                if (!Aim54Modules.Contains(m.name) || m.Missile == null || !aim54Of.TryGetValue(m.Missile, out GameObject vt)) { continue; }
                mm.Add(m); mt54.Add(vt);
            }
            p.MissileModules = mm.ToArray(); p.MissileTemplates = mt54.ToArray();
            log.Add("AIM-54 탄: " + string.Join(", ", mm.Select((m, i) => m.name + "→" + mt54[i].name)));

            // ── 앵커 배열(다른 형식 것은 그대로 두고 합친다) ──
            ACO_AirframeInstaller.SetProfileAnchors(v, p, parts, anchorFor);
            p.WheelRadius = radius.ToArray();

            // ── 프로필 값 ──
            p.TypeId = TypeF14;
            p.NameKey = "flow.airframe.f14"; p.NameFallback = "F-14";
            p.SeatKey = "flow.btn.airframe.f"; p.SeatFallback = "2-SEAT";
            p.TraitKey = "flow.airframe.f14.trait"; p.TraitFallback = "REAR-SEAT PHOENIX · FAST BUT SLUGGISH";   // 6-435
            ACO_AirframeInstaller.ApplyTraits(p, TypeF14);
            p.TwoSeat = true;
            p.NoRearWeapon = false;
            p.RearPhoenix = true;    // 후방석 = RIO 피닉스(6-415 — 장거리 레이더 스코프로 지정해 쏘는 AIM-54)
            var objs = new List<GameObject> { model, cols };
            if (rear != null) { objs.Add(rear.gameObject); }
            // 엔진 RPM 막대(6-449): E/F 부품 목록(Objects)에 들어 있어 F-14로 바꾸면 형식 적용이 꺼 버렸다(6-440 확인 렌더는 손으로 켜고 찍어 놓침) → F-14 목록에도 넣어 켠다
            objs.AddRange(RpmBars(root.transform));
            p.Objects = objs.ToArray();
            p.Renderers = fuelRends;   // E 연료계는 E/F 목록(F-35B 설치가 넣음)이라 F-14에서 다시 보이게(6-440)
            p.InheritSav = false;
            if (pE != null && !pE.InheritSav)
            {
                p.ThrottleStrength = pE.ThrottleStrength; p.AfterburnerThrustMulti = pE.AfterburnerThrustMulti;
                p.AccelerationResponse = pE.AccelerationResponse; p.EngineSpoolDownSpeedMulti = pE.EngineSpoolDownSpeedMulti;
                p.PitchStrength = pE.PitchStrength; p.YawStrength = pE.YawStrength; p.RollStrength = pE.RollStrength;
                p.PitchThrustVecMulti = pE.PitchThrustVecMulti; p.YawThrustVecMulti = pE.YawThrustVecMulti; p.RollThrustVecMulti = pE.RollThrustVecMulti;
                p.Lift = pE.Lift; p.MaxLift = pE.MaxLift; p.VelLift = pE.VelLift; p.VelLiftMax = pE.VelLiftMax; p.AirFriction = pE.AirFriction; p.MaxGs = pE.MaxGs;
                p.FullHealth = pE.FullHealth; p.FullFuel = pE.FullFuel; p.FuelConsumption = pE.FuelConsumption;
                p.VTOLEnabled = false; p.VTOLAllowAfterburner = pE.VTOLAllowAfterburner;
                p.VTOLThrottleStrengthMulti = pE.VTOLThrottleStrengthMulti; p.VTOLPitchThrustVecMulti = pE.VTOLPitchThrustVecMulti; p.VTOLYawThrustVecMulti = pE.VTOLYawThrustVecMulti;
                p.VTOLRollThrustVecMulti = pE.VTOLRollThrustVecMulti; p.VTOLMaxAngle = pE.VTOLMaxAngle; p.VTOLLoseControlSpeed = pE.VTOLLoseControlSpeed;
            }
            else { ACO_AirframeInstaller.FillPerfFromSav(p, eSav, 1f, 1f); }
            p.ThrottleStrength = Thrust; p.AfterburnerThrustMulti = AbMul;
            p.PitchStrength *= ManeuverMul; p.RollStrength *= ManeuverMul;
            p.HasInertia = false;
            p.Price = Price; p.UnlockId = UnlockId; p.PrestigeRequired = 0;
            p.ModelAnimator = model.GetComponent<Animator>();
            p.HasCatapult = true; p.HasHook = true; p.Stovl = false;
            p.PaintSupported = true; p.DecalSupported = false; p.MarksSupported = false;   // 도장만(6-412 — ACO_F14Paint), 데칼 · 표시는 다음 단계
            p.ProbeTip = BuildProbeTip(model, eV, log);
            // 충돌방지등(2026-12-07): E 것은 E 꼬리 사이(0, 5.0, −5.7) 4m 선 위 아무 데서나 번쩍여 F-14에서는 꼬리 3m 앞 허공이었다 — F-14일 때 끄고 제 것을 모델 아래에
            Transform navFlash = E("EffectsController/AttachedEffects/NavLightFlashing");
            Renderer navFlashR = navFlash != null ? navFlash.GetComponent<Renderer>() : null;
            p.HideShared = navFlashR != null ? new[] { navFlashR } : new Renderer[0];
            ACO_AirframeInstaller.UnifyNavLights(eV);   // 공용 등을 star 재질로 맞춘 뒤 본뜬다(6-419)
            if (navFlash != null) { BuildStrobes(model, eV, navFlash.gameObject, log); }
            p.LaserOrigin = BuildLaserOrigin(model, eV, log);

            // ── 애니메이터 복사 · 가변익 ──
            ACO_AnimatorMirror mir = model.GetComponent<ACO_AnimatorMirror>();
            if (mir == null) { mir = model.AddUdonSharpComponent<ACO_AnimatorMirror>(); }
            mir.Source = eV.GetComponent<Animator>();
            mir.Target = model.GetComponent<Animator>();
            if (mir.Target != null) { mir.Target.writeDefaultValuesOnDisable = true; }   // 리스폰 · 재출격 때 처음 자세로
            mir.ForceFalse = new string[0];
            mir.AliasFrom = new[] { "EngineOn" }; mir.AliasTo = new[] { "EngineStarting" };
            // 급유 프로브(6-421): 원본 bool 상태(전이 종료 시간 0.75 — 켜고 끈 뒤 최대 1초 늦게 움직였다) 대신 재생 위치 층 — SAV PROBE를 따라 0 ↔ 1을 클립 길이에 걸쳐 바로 움직인다
            AnimationClip probClip = ProbeClip(mir.Target != null ? mir.Target.runtimeAnimatorController : null);
            mir.ProbeParam = probClip != null ? ProbeParam : ""; mir.ProbeSourceBool = "PROBE"; mir.ProbeTime = probClip != null ? probClip.length : 1f;
            mir.AamDoorParam = ""; mir.AgmDoorParam = "";   // 무장창 없음
            mir.BayModules = new ACO_DFUNC_Missile[0]; mir.BayDoorKind = new int[0];
            mir.RailWeapons = new Transform[0];
            mir.FloatTexts = new TMPro.TextMeshPro[0]; mir.FloatTextParams = new string[0]; mir.FloatTextScale = new float[0]; mir.FloatTextOffset = new float[0];
            mir.FlightTexts = new TMPro.TextMeshPro[0]; mir.FlightTextKinds = new int[0];
            mir.Air = eSav; mir.Vehicle = eV; mir.Paint = null;
            mir.SweepParam = SweepParam; mir.SweepLowKnots = 250f; mir.SweepHighKnots = 500f; mir.SweepTime = 2f;
            mir.ParkParam = ParkParam; mir.ParkTime = 3f;
            mir.WingFollowers = follow.ToArray(); mir.WingFollowBones = followBone.ToArray();
            mir.WingFollowPos = follow.Select((t, i) => followBone[i].InverseTransformPoint(anchorFor[t].position)).ToArray();
            mir.WingFollowRot = follow.Select((t, i) => Quaternion.Inverse(followBone[i].rotation) * anchorFor[t].rotation).ToArray();
            UdonSharpEditorUtility.CopyProxyToUdon(mir);

            // 폭발 때 숨길 겉모양에 F-14 모델을 더한다
            ACO_VehicleAutomation auto = root.GetComponentInChildren<ACO_VehicleAutomation>(true);
            if (auto != null)
            {
                auto.HideOnExplode = (auto.HideOnExplode ?? new GameObject[0]).Concat(new[] { model }).Where(g => g != null).Distinct().ToArray();
                UdonSharpEditorUtility.CopyProxyToUdon(auto);
            }

            // ── 스위치 ──
            var plist = new List<ACO_AirframeProfile>(v.Profiles.Take(3)) { p };
            plist.AddRange(v.Profiles.Skip(4));
            v.Profiles = plist.ToArray();
            model.SetActive(false);
            cols.SetActive(false);
            UdonSharpEditorUtility.CopyProxyToUdon(p);
            UdonSharpEditorUtility.CopyProxyToUdon(v);
            PrefabUtility.SaveAsPrefabAsset(root, ACO_AirframeInstaller.EPath);
            Debug.Log($"[ACO] F-14 프로필을 넣었습니다: 공용 부품 {parts.Count}개 · 바퀴 {eWheels.Length} · 무장 모형 묶음 {groups.Count}. Bake 하세요." + (log.Count > 0 ? "\n- " + string.Join("\n- ", log) : ""));
        }
        finally
        {
            Object.DestroyImmediate(src);
            PrefabUtility.UnloadPrefabContents(root);
        }
        AssetDatabase.SaveAssets();
        // 표시 판(날개 것은 모델 뼈 아래 — 6-413)도 모델을 새로 만들면 사라진다
        ACO_F14Marks.Install();
        // 모델을 새로 만들어 도장 마스크 메시가 원래 메시로 돌아갔다 — 도장 설치를 다시(E/F · F-35B · F-14 마스크 · 파일런 · 스튜디오 F-14 미리보기, 6-412)
        ACO_PaintInstaller.Install();
        ACO_AircraftSilhouette.Build();   // 기종 탭 실루엣
    }

    private sealed class Station { public Vector3 Center; public float Top; public int Side; public bool Front; public Transform Src; }

    private static Transform FindIn(Transform r, string n) { return r.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == n); }

    /// 파일런 · 런처 · 어댑터(F-35B와 같은 판정).
    private static bool IsMountHardware(Renderer rr)
    {
        string n = rr.name;
        Mesh hm = rr is SkinnedMeshRenderer hs ? hs.sharedMesh : (rr.TryGetComponent(out MeshFilter hf) ? hf.sharedMesh : null);
        string mn = hm != null ? hm.name : "";
        return n.StartsWith("pyron") || n.StartsWith("CenterPyron") || n.StartsWith("LAU-") || n.Contains("_adpt") || n == "Tank" || mn.StartsWith("LAU-") || mn.Contains("_adpt");
    }

    private static Renderer[] UnitRends(Transform unit) { return unit.GetComponentsInChildren<Renderer>(true).Where(x => !(x is ParticleSystemRenderer) && !IsMountHardware(x) && x.enabled).ToArray(); }

    private static Bounds UnitBounds(Transform unit, Transform eV) { return ACO_F35BInstaller.VertexBounds(UnitRends(unit), eV); }

    /// 파일런 아래 무장 한 발씩(다른 무장 렌더러 아래에 있지 않은 것).
    private static List<Transform> WeaponUnits(Transform pd)
    {
        var wr = pd.GetComponentsInChildren<Renderer>(true).Where(x => !(x is ParticleSystemRenderer) && !IsMountHardware(x)).Select(x => x.transform).Distinct().ToList();
        return wr.Where(x => !wr.Any(o => o != x && x.IsChildOf(o))).ToList();
    }

    /// 몸통 윗면 높이: 길이 가운데 60%에서 잰 면 높이 중 가장 낮은 것(날개 · 핀은 앞뒤 끝이라 빠진다). 못 재면 상자 위.
    private static float BodyTop(Renderer[] rs, Transform eV, Bounds b)
    {
        float best = float.PositiveInfinity;
        for (int k = 0; k <= 6; k++)
        {
            float z = b.center.z + (k / 6f - 0.5f) * b.size.z * 0.6f;
            float y = ACO_F35BInstaller.BodyTopUnder(rs, eV, b.center.x, new[] { z });
            if (!float.IsNaN(y) && y < best) { best = y; }
        }
        return float.IsPositiveInfinity(best) ? b.max.y : best;
    }

    /// 무장 한 발을 동체 아래 자리로: 가운데 x · z를 맞추고 몸통 윗면을 AIM-54 몸통 윗면 높이에(push = 앞뒤로 더 민 거리).
    private static void PlaceUnit(Transform unit, Station s, Transform eV, float push)
    {
        Renderer[] ws = UnitRends(unit);
        if (ws.Length == 0) { return; }
        Bounds b = ACO_F35BInstaller.VertexBounds(ws, eV);
        float top = BodyTop(ws, eV, b);
        Vector3 d = new Vector3(s.Center.x - b.center.x, s.Top - top, s.Center.z + push - b.center.z);
        unit.position += eV.TransformVector(d);
    }

    /// 충돌방지 섬광 둘(두 수직꼬리 꼭대기 — 6-419): 공용 NavLightFlashing(star · 흰색 · 크기 4 · 2초마다 0.1초)을 본떠 선 대신 점 하나씩, 둘이 함께 번쩍인다.
    /// SSY 원본은 꼬리 위 5m 선(반지름 2.53) 위 아무 데서나 두 점이라 꼬리 사이 허공에서도 번쩍였다 — 자리만 꼬리 끝으로 고정
    private static void BuildStrobes(GameObject model, Transform eV, GameObject proto, List<string> log)
    {
        Transform root = new GameObject(StrobesName).transform;
        root.SetParent(model.transform, false);
        for (int k = 0; k < 2; k++)
        {
            Vector3 pos = new Vector3(k == 0 ? -StrobeFinTop.x : StrobeFinTop.x, StrobeFinTop.y, StrobeFinTop.z);
            GameObject g = Object.Instantiate(proto, root);
            g.name = k == 0 ? "StrobeL" : "StrobeR";
            g.SetActive(true);
            g.transform.SetPositionAndRotation(eV.TransformPoint(pos), eV.rotation);
            Vector3 ps0 = root.lossyScale;
            g.transform.localScale = new Vector3(1f / Mathf.Max(ps0.x, 1e-6f), 1f / Mathf.Max(ps0.y, 1e-6f), 1f / Mathf.Max(ps0.z, 1e-6f));
            ParticleSystem ps = g.GetComponent<ParticleSystem>();
            if (ps == null) { log.Add("충돌방지등 원본에 파티클이 없습니다"); continue; }
            ParticleSystem.MainModule main = ps.main;
            main.loop = true; main.playOnAwake = true; main.startSpeed = 0f;
            main.startSize = ACO_AirframeInstaller.NavFlashSize;
            main.maxParticles = 2;
            ParticleSystem.ShapeModule sh = ps.shape;
            sh.enabled = false;
            ParticleSystem.EmissionModule em = ps.emission;
            em.enabled = true; em.rateOverTime = 0f;
            float interval = ps.main.duration;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1, 0, interval) });
            Renderer r = g.GetComponent<Renderer>();
            if (r != null) { r.enabled = true; }
        }
        log.Add($"충돌방지등: 두 수직꼬리 꼭대기 ±{StrobeFinTop.x:F2}, {StrobeFinTop.y:F2}, {StrobeFinTop.z:F2}");
    }

    // ── 글러브 파일런 맞닿음(2026-12-07) ──

    /// 렌더러 정점의 세계 좌표 — 스킨 메시는 축척을 뺀 로컬로 구워(useScale) 변환 행렬을 곱한다(부모 축척 1.2가 두 번 곱해지지 않게 — 6-412 교훈).
    private static Vector3[] WorldVertsScaled(Renderer r)
    {
        Vector3[] vs;
        if (r is SkinnedMeshRenderer s)
        {
            if (s.sharedMesh == null) { return null; }
            var baked = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            s.BakeMesh(baked, true);
            vs = baked.vertices;
            Object.DestroyImmediate(baked);
        }
        else if (r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null) { vs = mf.sharedMesh.vertices; }
        else { return null; }
        Matrix4x4 m = r.transform.localToWorldMatrix;
        for (int i = 0; i < vs.Length; i++) { vs[i] = m.MultiplyPoint3x4(vs[i]); }
        return vs;
    }

    /// 렌더러 삼각형(기체 기준 좌표, 세 점씩) 중 x가 [x0, x1]에 걸친 것. 스킨 메시는 지금 자세로 굽는다.
    private static List<Vector3> TrisNear(IEnumerable<Renderer> rs, Transform eV, float x0, float x1)
    {
        var o = new List<Vector3>();
        foreach (Renderer r in rs)
        {
            if (r == null || r is ParticleSystemRenderer || !r.enabled) { continue; }
            Vector3[] vw = WorldVertsScaled(r);
            Mesh m = r is SkinnedMeshRenderer s ? s.sharedMesh : (r.TryGetComponent(out MeshFilter mf) ? mf.sharedMesh : null);
            if (vw == null || m == null) { continue; }
            int[] t;
            try { t = m.triangles; } catch { continue; }
            var v = new Vector3[vw.Length];
            for (int i = 0; i < vw.Length; i++) { v[i] = eV.InverseTransformPoint(vw[i]); }
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                if (Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < x0 || Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > x1) { continue; }
                o.Add(a); o.Add(b); o.Add(c);
            }
        }
        return o;
    }

    /// (x, z)의 세로 광선이 만나는 면 높이 중 yMin보다 위에서 가장 낮은(low) / 전체에서 가장 높은 것. 없으면 NaN.
    private static float HeightAt(List<Vector3> T, float x, float z, bool low, float yMin)
    {
        float best = float.NaN;
        for (int k = 0; k + 2 < T.Count; k += 3)
        {
            Vector3 a = T[k], b = T[k + 1], c = T[k + 2];
            if ((a.x < x && b.x < x && c.x < x) || (a.x > x && b.x > x && c.x > x) || (a.z < z && b.z < z && c.z < z) || (a.z > z && b.z > z && c.z > z)) { continue; }
            float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            if (Mathf.Abs(d) < 1e-10f) { continue; }
            float u = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d, w = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d, q = 1f - u - w;
            if (u < 0f || w < 0f || q < 0f) { continue; }
            float y = u * a.y + w * b.y + q * c.y;
            if (low) { if (y > yMin && (float.IsNaN(best) || y < best)) { best = y; } }
            else if (float.IsNaN(best) || y > best) { best = y; }
        }
        return best;
    }

    /// 글러브 포드를 얼마나 내려야 하나: 파일런 기둥(가운데 ±GlovePylonHalf) 아랫면을 파고든 깊이와, 옆 레일 AIM-9(a9) 정점이 포드 윗면 아래로 들어온 깊이 + 틈 중 큰 쪽.
    private static float GloveDrop(Renderer[] weapon, Renderer[] model, Transform eV, float cx, float finClear)
    {
        if (weapon.Length == 0) { return 0f; }
        List<Vector3> wt = TrisNear(weapon, eV, cx - 0.7f, cx + 0.7f);
        if (wt.Count == 0) { return 0f; }
        Bounds wb = new Bounds(wt[0], Vector3.zero);
        foreach (Vector3 q in wt) { wb.Encapsulate(q); }
        List<Vector3> body = TrisNear(model.Where(r => !r.name.StartsWith("a9")), eV, cx - GlovePylonHalf - 0.01f, cx + GlovePylonHalf + 0.01f);
        float pen = 0f;
        for (float x = cx - GlovePylonHalf; x <= cx + GlovePylonHalf + 1e-4f; x += 0.01f)
        {
            for (float z = wb.min.z; z <= wb.max.z; z += 0.02f)
            {
                float top = HeightAt(wt, x, z, false, 0f);
                if (float.IsNaN(top)) { continue; }
                float bottom = HeightAt(body, x, z, true, wb.center.y);
                if (!float.IsNaN(bottom) && top - bottom > pen) { pen = top - bottom; }
            }
        }
        float fin = float.NegativeInfinity;
        foreach (Renderer r in model)
        {
            if (!r.name.StartsWith("a9") || !r.enabled) { continue; }
            Vector3[] vw = WorldVertsScaled(r);
            if (vw == null) { continue; }
            foreach (Vector3 w in vw)
            {
                Vector3 v = eV.InverseTransformPoint(w);
                if (v.x < wb.min.x || v.x > wb.max.x || v.z < wb.min.z || v.z > wb.max.z || v.y < wb.min.y) { continue; }
                float top = HeightAt(wt, v.x, v.z, false, 0f);
                if (!float.IsNaN(top) && top - v.y > fin) { fin = top - v.y; }
            }
        }
        return Mathf.Max(0f, Mathf.Max(pen, fin + finClear));
    }

    /// 렌더러 정점 중 가장 바깥(side −1 왼쪽 · +1 오른쪽) 점 — 스킨 메시는 지금 자세로 구워서.
    /// 2026-12-07(6-418): 처음엔 ACO_F35BInstaller.WorldVerts로 재서 SSY 부모 축척 1.2가 두 번 곱해졌다 — 날개 끝이 x 8.45가 아니라 10.14로 나와
    /// 위치등 · 날개 끝 비행운이 날개를 펴면 날개 끝 1.7 m 바깥 허공에 떴다(사용자 "충돌방지등 위치가 이상한데"). 프로브 끝 · 조준 레이저도 같은 함수였다.
    private static Vector3 Tip(IEnumerable<Renderer> rends, Transform eV, int side)
    {
        // 끝 부분(가장 바깥에서 20 cm 안 정점들)의 가운데 — F-14 날개 끝은 비스듬히 잘려 가장 바깥 한 점이 뒤 모서리(z −5.01)라, 끝 시위 가운데(z −4.7)에 놓이게
        var pts = new List<Vector3>(); float bx = 0f;
        foreach (Renderer r in rends)
        {
            if (r is ParticleSystemRenderer || r.bounds.size.magnitude > 40f) { continue; }
            Vector3[] vs = WorldVertsScaled(r);
            if (vs == null) { continue; }
            foreach (Vector3 w in vs)
            {
                Vector3 p = eV.InverseTransformPoint(w);
                if (p.y < 0.9f) { continue; }
                pts.Add(p);
                if (p.x * side > bx) { bx = p.x * side; }
            }
        }
        Vector3 sum = Vector3.zero; int n = 0;
        foreach (Vector3 p in pts) { if (p.x * side > bx - 0.2f) { sum += p; n++; } }
        return n > 0 ? sum / n : Vector3.zero;
    }

    /// 지도(ACO_CockpitMap — 정사각 Sea)를 center에 side 크기로, 자세 rot(기체 기준)로 놓는 앵커. 돌려주는 값 = 크기 배율.
    private static float FitMap(Transform map, Transform eV, Vector3 center, float side, Quaternion rot, System.Action<Transform, Vector3, Quaternion, Vector3> add)
    {
        Transform seaT = map.Find("Screen/Sea");
        Renderer sea = seaT != null ? seaT.GetComponent<Renderer>() : null;
        float cur = sea != null ? Mathf.Max(sea.bounds.size.x, 1e-4f) : Mathf.Max(map.lossyScale.x, 1e-4f);
        float k = side / cur;
        Vector3 offW = sea != null ? sea.bounds.center - map.position : Vector3.zero;   // 원점 → 화면 가운데(월드)
        Quaternion newW = eV.rotation * rot;
        Vector3 offNew = newW * (Quaternion.Inverse(map.rotation) * offW) * k;
        add(map, eV.InverseTransformPoint(eV.TransformPoint(center) - offNew), rot, Vector3.one * k);
        return k;
    }

    /// SSY 프리팹 복사본에서 모델 부품을 떼어 Profile_F14/Model로(Model = SSY 기체 자리 — 애니메이션 경로가 기체 기준). 스크립트 · 콜라이더 · 소리를 지운다.
    private static GameObject BuildModel(Transform pt, Transform eV, Transform hV, RuntimeAnimatorController ctrl, List<string> log)
    {
        var model = new GameObject("Model");
        model.transform.SetParent(pt, false);
        model.transform.SetPositionAndRotation(eV.position, eV.rotation);
        model.transform.localScale = Vector3.one;
        foreach (string n in new[] { "B-F14ADRE", "SSY COMBAT EFECT", "SSY COMBAT EFECT2" })
        {
            Transform t = hV.Find(n);
            if (t == null) { log.Add("SSY 모델 부품 없음: " + n); continue; }
            Vector3 lp = hV.InverseTransformPoint(t.position); Quaternion lr = Quaternion.Inverse(hV.rotation) * t.rotation;
            t.SetParent(model.transform, false);
            t.localPosition = lp; t.localRotation = lr;
            foreach (Transform c in t.GetComponentsInChildren<Transform>(true)) { c.gameObject.hideFlags = HideFlags.None; }
        }
        int removed = 0;
        for (int pass = 0; pass < 4; pass++)
        {
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
            {
                removed += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
                foreach (UdonSharpBehaviour u in t.GetComponents<UdonSharpBehaviour>()) { if (u != null) { Object.DestroyImmediate(u); removed++; } }
                foreach (Component c in t.GetComponents<Component>())
                {
                    if (c == null || c is Transform || c is Renderer || c is MeshFilter || c is ParticleSystem || c is Light || c is LODGroup) { continue; }
                    try { Object.DestroyImmediate(c); removed++; } catch { }
                }
            }
        }
        Animator an = model.AddComponent<Animator>();
        an.runtimeAnimatorController = ctrl;
        Animator hAn = hV.GetComponent<Animator>();
        if (hAn != null) { an.avatar = hAn.avatar; }
        an.applyRootMotion = false;
        an.cullingMode = AnimatorCullingMode.AlwaysAnimate;   // 다른 형식이면 모델째 꺼져 비용 없음
        log.Add($"모델: 컴포넌트 {removed}개 지움, 렌더러 {model.GetComponentsInChildren<Renderer>(true).Length}개");
        return model;
    }

    /// 계기판 수정(2026-12-06): 앞뒤 계기판 7.001 · 앞 글자 판(Plane)의 복사본 메시를 만들어(유료 모델 파생 — MeshDir) 모델에 단다. 매번 SSY 원본에서 다시 만든다.
    private static void BuildPanel(GameObject model, Transform eV, List<string> log)
    {
        if (!AssetDatabase.IsValidFolder(MeshDir)) { AssetDatabase.CreateFolder(System.IO.Path.GetDirectoryName(MeshDir).Replace('\\', '/'), System.IO.Path.GetFileName(MeshDir)); }
        // 7.001: 앞 왼쪽 다이얼 · 뒤 왼쪽 계기를 지우고, 앞 오른쪽 MFD · 뒤 오른쪽 디스플레이를 대칭 자리로 복사
        EditSkinned(model, eV, PanelSmr, PanelMeshName,
            new[] { (DialBox, DialPieceMax), (RearGaugeBox, DialPieceMax) },
            new[] { (MfdRBox, MfdLOffset), (RearDispRBox, RearDispOffset) }, log);
        // 7hud: HUD 양옆 계기를 지운다(6-437)
        EditSkinned(model, eV, HudSmr, HudMeshName, new[] { (HudSideLBox, HudPieceMax), (HudSideRBox, HudPieceMax) }, new (Bounds, Vector3)[0], log);

        MeshRenderer label = FindLabel(model.transform);
        if (label == null) { log.Add("앞 계기판 글자 판(Plane)을 찾지 못했습니다 — 글자는 그대로"); return; }
        MeshFilter mf = label.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) { return; }
        Matrix4x4 l2e = eV.worldToLocalMatrix * label.transform.localToWorldMatrix;
        Vector3[] lp = mf.sharedMesh.vertices.Select(x => l2e.MultiplyPoint3x4(x)).ToArray();
        Mesh labels = EditPanelMesh(mf.sharedMesh, lp, new[] { (DialBox, DialPieceMax), (HudSideLBox, HudPieceMax), (HudSideRBox, HudPieceMax) }, new[] { (MfdRBox, l2e.inverse.MultiplyVector(MfdLOffset)) }, vi => true, LabelMeshName, false, log);
        if (labels != null) { mf.sharedMesh = labels; }
    }

    private static MeshRenderer FindLabel(Transform root)
    {
        return root.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.name == LabelRenderer && r.transform.parent != null && r.transform.parent.name == "B-F14ADRE");
    }

    /// 스킨 메시 rendName을 고친 복사본(meshName)으로. 정점을 기체 기준 자리로 놓고(뼈 행렬 × 바인드 포즈 — BakeMesh는 자리가 어긋났다) 상자로 고른다.
    private static void EditSkinned(GameObject model, Transform eV, string rendName, string meshName, (Bounds box, float max)[] dels, (Bounds box, Vector3 offset)[] copies, List<string> log)
    {
        SkinnedMeshRenderer smr = model.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name == rendName);
        if (smr == null || smr.sharedMesh == null) { log.Add($"계기판 메시({rendName})를 찾지 못해 고치지 않았습니다"); return; }
        Mesh src = smr.sharedMesh;
        Vector3[] vs = src.vertices; BoneWeight[] bw = src.boneWeights; Matrix4x4[] bp = src.bindposes; Transform[] bones = smr.bones;
        var P = new Vector3[vs.Length];
        int rootBone = 0;
        Matrix4x4 rootM;
        if (bones.Length > 0 && bw.Length == vs.Length)
        {
            var skin = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length; i++) { skin[i] = eV.worldToLocalMatrix * bones[i].localToWorldMatrix * bp[i]; }
            for (int i = 0; i < vs.Length; i++)
            {
                BoneWeight w = bw[i];
                P[i] = skin[w.boneIndex0].MultiplyPoint3x4(vs[i]) * w.weight0 + skin[w.boneIndex1].MultiplyPoint3x4(vs[i]) * w.weight1
                     + skin[w.boneIndex2].MultiplyPoint3x4(vs[i]) * w.weight2 + skin[w.boneIndex3].MultiplyPoint3x4(vs[i]) * w.weight3;
            }
            rootBone = System.Array.FindIndex(bones, b => b == smr.rootBone);
            if (rootBone < 0) { rootBone = 0; }
            rootM = skin[rootBone];
        }
        else
        {
            rootM = eV.worldToLocalMatrix * smr.transform.localToWorldMatrix;
            for (int i = 0; i < vs.Length; i++) { P[i] = rootM.MultiplyPoint3x4(vs[i]); }
        }
        // 복사하는 조각은 모두 한 뼈(root)에 100%여야 한다 — 그 뼈 행렬로 기체 기준 이동을 메시 기준 이동으로
        bool OneBone(int vi) { return bw.Length != vs.Length || (bw[vi].boneIndex0 == rootBone && bw[vi].weight0 > 0.999f); }
        var cps = copies.Select(c => (c.box, rootM.inverse.MultiplyVector(c.offset))).ToArray();
        Mesh m = EditPanelMesh(src, P, dels, cps, OneBone, meshName, true, log);
        if (m != null) { smr.sharedMesh = m; }
    }

    private static int RootOf(int[] p, int x) { while (p[x] != x) { p[x] = p[p[x]]; x = p[x]; } return x; }

    /// src에서 dels 상자 안(크기 max 미만)의 조각을 지우고 copies 상자 안의 조각을 delta(메시 기준)만큼 옮긴 복사본을 더한 메시(MeshDir/name.asset). P = 정점의 기체 기준 자리.
    private static Mesh EditPanelMesh(Mesh src, Vector3[] P, (Bounds box, float max)[] dels, (Bounds box, Vector3 delta)[] copies, System.Func<int, bool> copyable, string name, bool skinned, List<string> log)
    {
        Vector3[] vs = src.vertices;
        int[] tris = src.triangles;
        int n = vs.Length;
        // 조각: 같은 자리(0.5 mm) 정점을 잇고 삼각형으로 묶는다
        int[] par = Enumerable.Range(0, n).ToArray();
        var weld = new Dictionary<Vector3Int, int>();
        for (int i = 0; i < n; i++)
        {
            var k = new Vector3Int(Mathf.RoundToInt(vs[i].x * 2000f), Mathf.RoundToInt(vs[i].y * 2000f), Mathf.RoundToInt(vs[i].z * 2000f));
            if (weld.TryGetValue(k, out int j)) { par[RootOf(par, i)] = RootOf(par, j); } else { weld[k] = i; }
        }
        for (int t = 0; t < tris.Length; t += 3)
        {
            int a = RootOf(par, tris[t]), b = RootOf(par, tris[t + 1]), c = RootOf(par, tris[t + 2]);
            par[b] = a; par[RootOf(par, c)] = a;
        }
        var bounds = new Dictionary<int, Bounds>();
        var ok = new Dictionary<int, bool>();
        for (int t = 0; t < tris.Length; t += 3)
        {
            int r = RootOf(par, tris[t]);
            for (int q = 0; q < 3; q++)
            {
                int vi = tris[t + q];
                if (bounds.TryGetValue(r, out Bounds bb)) { bb.Encapsulate(P[vi]); bounds[r] = bb; } else { bounds[r] = new Bounds(P[vi], Vector3.zero); }
                ok[r] = (!ok.TryGetValue(r, out bool o) || o) && copyable(vi);
            }
        }
        bool Inside(Bounds box, Bounds b) { return box.Contains(b.min) && box.Contains(b.max); }
        var del = new HashSet<int>(bounds.Where(kv => dels.Any(d => Inside(d.box, kv.Value) && kv.Value.size.x < d.max && kv.Value.size.y < d.max)).Select(kv => kv.Key));
        var cp = new Dictionary<int, int>();   // 조각 → copies 번호
        foreach (var kv in bounds)
        {
            int ci = System.Array.FindIndex(copies, c => Inside(c.box, kv.Value));
            if (ci >= 0) { cp[kv.Key] = ci; }
        }
        int skipped = cp.Keys.Count(r => !ok[r]);
        foreach (int r in cp.Keys.Where(r => !ok[r]).ToList()) { cp.Remove(r); }

        // 새 정점 목록: 남는 삼각형이 쓰는 정점 + 복사 조각의 정점(복사본)
        var keepTris = new List<int>(); var copyTris = new List<int>();
        for (int t = 0; t < tris.Length; t += 3)
        {
            int r = RootOf(par, tris[t]);
            if (!del.Contains(r)) { keepTris.Add(t); }
            if (cp.ContainsKey(r)) { copyTris.Add(t); }
        }
        var map = new Dictionary<int, int>(); var copyMap = new Dictionary<int, int>();
        var order = new List<(int src, int copy)>();   // copy = copies 번호(원본이면 −1)
        foreach (int t in keepTris) { for (int q = 0; q < 3; q++) { int vi = tris[t + q]; if (!map.ContainsKey(vi)) { map[vi] = order.Count; order.Add((vi, -1)); } } }
        foreach (int t in copyTris)
        {
            int ci = cp[RootOf(par, tris[t])];
            for (int q = 0; q < 3; q++) { int vi = tris[t + q]; if (!copyMap.ContainsKey(vi)) { copyMap[vi] = order.Count; order.Add((vi, ci)); } }
        }

        string path = MeshDir + "/" + name + ".asset";
        Mesh m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        bool isNew = m == null;
        if (isNew) { m = new Mesh(); }
        m.Clear();
        m.name = name;
        m.indexFormat = order.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        m.SetVertices(order.Select(o => o.copy >= 0 ? vs[o.src] + copies[o.copy].delta : vs[o.src]).ToList());
        if (src.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal)) { Vector3[] a = src.normals; m.SetNormals(order.Select(o => a[o.src]).ToList()); }
        if (src.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Tangent)) { Vector4[] a = src.tangents; m.SetTangents(order.Select(o => a[o.src]).ToList()); }
        if (src.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color)) { Color[] a = src.colors; m.SetColors(order.Select(o => a[o.src]).ToList()); }
        for (int ch = 0; ch < 8; ch++)
        {
            if (!src.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0 + ch)) { continue; }
            var uv = new List<Vector2>(); src.GetUVs(ch, uv);
            m.SetUVs(ch, order.Select(o => uv[o.src]).ToList());
        }
        if (skinned && src.boneWeights.Length == n)
        {
            BoneWeight[] bw = src.boneWeights;
            m.boneWeights = order.Select(o => bw[o.src]).ToArray();
            m.bindposes = src.bindposes;
        }
        // 서브메시: 원래 순서 그대로(복사본은 원래 조각과 같은 서브메시)
        m.subMeshCount = src.subMeshCount;
        for (int sm = 0; sm < src.subMeshCount; sm++)
        {
            int[] st = src.GetTriangles(sm);
            var outTris = new List<int>();
            for (int t = 0; t < st.Length; t += 3)
            {
                int r = RootOf(par, st[t]);
                if (!del.Contains(r)) { for (int q = 0; q < 3; q++) { outTris.Add(map[st[t + q]]); } }
                if (cp.ContainsKey(r)) { for (int q = 0; q < 3; q++) { outTris.Add(copyMap[st[t + q]]); } }
            }
            m.SetTriangles(outTris, sm, false);
        }
        m.RecalculateBounds();
        if (isNew) { AssetDatabase.CreateAsset(m, path); } else { EditorUtility.SetDirty(m); }
        log.Add($"{name}: 조각 지움 {del.Count} · 복사 {cp.Count}" + (skipped > 0 ? $"(여러 뼈라 못 옮긴 조각 {skipped})" : "") + $", 정점 {n} → {order.Count}");
        return m;
    }

    /// F-14 모델이 고친 계기판 메시(앞뒤 7.001 · HUD 양옆 7hud · 앞 글자 판)를 쓰는가(Setup Check). F-14가 없으면 해당 없음(true).
    public static bool PanelOk()
    {
        if (!ModelAvailable() || !HasProfile()) { return true; }
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        Transform pt = asset.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == ProfileName);
        if (pt == null) { return true; }
        bool Uses(string rend, string mesh)
        {
            SkinnedMeshRenderer s = pt.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name == rend);
            return s == null || (s.sharedMesh != null && s.sharedMesh.name == mesh);
        }
        if (pt.GetComponentsInChildren<SkinnedMeshRenderer>(true).All(r => r.name != PanelSmr) || !Uses(PanelSmr, PanelMeshName) || !Uses(HudSmr, HudMeshName)) { return false; }
        MeshRenderer label = FindLabel(pt);
        MeshFilter mf = label != null ? label.GetComponent<MeshFilter>() : null;
        return mf == null || (mf.sharedMesh != null && mf.sharedMesh.name == LabelMeshName);
    }

    /// SSY 충돌체(cliderANDgear의 볼록 메시)를 E VehicleMesh 아래 F14_Colliders로 — 레이어는 E 충돌체와 같게.
    private static GameObject BuildColliders(Transform parent, Transform eV, Transform hV, List<string> log)
    {
        var go = new GameObject(CollidersName);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(eV.position, eV.rotation);
        go.transform.localScale = Vector3.one;
        Transform eCol = eV.Find("FA-18F/FA-18F_corrider/main");
        int layer = eCol != null ? eCol.gameObject.layer : 17;
        go.layer = layer;
        int n = 0;
        foreach (MeshCollider mc in hV.GetComponentsInChildren<MeshCollider>(true))
        {
            if (mc.isTrigger || mc.sharedMesh == null) { continue; }
            var c = new GameObject("clider_" + n);
            c.layer = layer;
            c.transform.SetParent(go.transform, false);
            c.transform.localPosition = hV.InverseTransformPoint(mc.transform.position);
            c.transform.localRotation = Quaternion.Inverse(hV.rotation) * mc.transform.rotation;
            Vector3 ls = mc.transform.lossyScale, ps = hV.lossyScale;
            c.transform.localScale = new Vector3(ls.x / ps.x, ls.y / ps.y, ls.z / ps.z);
            var col = c.AddComponent<MeshCollider>();
            col.sharedMesh = mc.sharedMesh;
            col.convex = true;
            col.sharedMaterial = mc.sharedMaterial;
            n++;
        }
        log.Add($"충돌체: SSY 볼록 메시 {n}개");
        return go;
    }

    /// 급유 프로브 끝: 프로브 클립 끝 자세에서 proob 뼈에 묶인 가장 앞 정점 + 기체 앞쪽 1.13 m(드로그 연결부), proob 뼈 아래.
    private static Transform BuildProbeTip(GameObject model, Transform eV, List<string> log)
    {
        Transform bone = model.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == "proob");
        if (bone == null) { log.Add("급유 프로브 뼈(proob)를 못 찾았습니다 — 급유 호스가 E 프로브 자리에 붙습니다"); return null; }
        Animator an = model.GetComponent<Animator>();
        AnimationClip clip = an != null && an.runtimeAnimatorController != null
            ? an.runtimeAnimatorController.animationClips.FirstOrDefault(c => AnimationUtility.GetCurveBindings(c).Any(b => b.path.EndsWith("proob"))) : null;
        var saved = model.GetComponentsInChildren<Transform>(true).Select(x => (x, x.localPosition, x.localRotation, x.localScale)).ToList();
        if (clip != null) { clip.SampleAnimation(model, clip.length); }
        float bestZ = float.NegativeInfinity; Vector3 best = bone.position;
        foreach (SkinnedMeshRenderer smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            int bi = System.Array.IndexOf(smr.bones, bone);
            if (bi < 0 || smr.sharedMesh == null) { continue; }
            BoneWeight[] bw = smr.sharedMesh.boneWeights;
            Vector3[] vs = WorldVertsScaled(smr);
            for (int i = 0; vs != null && i < vs.Length && i < bw.Length; i++)
            {
                BoneWeight w = bw[i];
                float wt = w.boneIndex0 == bi ? w.weight0 : w.boneIndex1 == bi ? w.weight1 : w.boneIndex2 == bi ? w.weight2 : w.boneIndex3 == bi ? w.weight3 : 0f;
                if (wt < 0.5f) { continue; }
                float z = eV.InverseTransformPoint(vs[i]).z;
                if (z > bestZ) { bestZ = z; best = vs[i]; }
            }
        }
        var tip = new GameObject("ACO_ProbeTip").transform;
        tip.SetParent(bone, false);
        tip.position = best + eV.forward * ProbeDrogueReach;
        Vector3 local = tip.localPosition;
        foreach (var sv in saved) { sv.x.localPosition = sv.localPosition; sv.x.localRotation = sv.localRotation; sv.x.localScale = sv.localScale; }
        tip.localPosition = local; tip.localRotation = Quaternion.identity;
        if (clip == null) { log.Add("프로브 클립을 못 찾아 접힌 자세 기준으로 프로브 끝을 놓았습니다"); }
        else { log.Add($"급유 프로브 끝: 클립 {clip.name}, 노즐 z {bestZ:F2}"); }
        return tip;
    }

    /// 조준 레이저(지원 다이얼): 기수 아래(턱 — z 5.5 ~ 7.0, 가운데 ±0.3 m)의 가장 낮은 면에서 5cm 아래. 모델 아래.
    private static Transform BuildLaserOrigin(GameObject model, Transform eV, List<string> log)
    {
        float lowY = float.PositiveInfinity; Vector3 low = Vector3.zero;
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer || r.name.StartsWith("a9") || r.name.StartsWith("a54") || r.name.StartsWith("a120")) { continue; }
            Vector3[] vs = WorldVertsScaled(r);
            if (vs == null) { continue; }
            foreach (Vector3 w in vs)
            {
                Vector3 p = eV.InverseTransformPoint(w);
                if (Mathf.Abs(p.x) > 0.3f || p.z < 5.5f || p.z > 7.0f || p.y < 0.9f) { continue; }
                if (p.y < lowY) { lowY = p.y; low = p; }
            }
        }
        if (float.IsPositiveInfinity(lowY)) { log.Add("기수 아랫면을 못 찾아 조준 레이저가 E 타게팅 포드 자리에서 나갑니다"); return null; }
        var lo = new GameObject("ACO_LaserOrigin").transform;
        lo.SetParent(model.transform, false);
        lo.position = eV.TransformPoint(new Vector3(0f, low.y - 0.05f, low.z));
        lo.rotation = eV.rotation;
        log.Add($"조준 레이저: 기수 아래 ({low.y - 0.05f:F2}, {low.z:F2})");
        return lo;
    }

    // ── 컨트롤러 복사본: 가변익 · 주기 자세를 ACO 층으로 ──

    private static bool IsSweepBinding(EditorCurveBinding b) { return b.path.EndsWith("/wing2.L") || b.path.EndsWith("/wing2.R") || b.path.EndsWith("/canad.L") || b.path.EndsWith("/canad.R"); }
    private static bool IsParkBinding(EditorCurveBinding b) { return b.path.EndsWith("root/wing.L") || b.path.EndsWith("root/wing.R"); }

    /// SSY 컨트롤러를 ACO 폴더에 복사하고: 마하 클립에서 가변익(wing2 · canad)을, 캐노피 클립에서 날개 접기(wing.L/R)를 뺀 복사본으로 바꾸고,
    /// 그 곡선으로 만든 0~1 클립을 맨 뒤 층(aco sweep · aco park — float 값을 재생 위치로)에 단다. 여러 번 눌러도 같은 결과(매번 새로 복사).
    private static RuntimeAnimatorController BuildController(List<string> log)
    {
        if (!AssetDatabase.IsValidFolder(AnimDir)) { AssetDatabase.CreateFolder(AnimParent, "ACO"); }
        if (AssetDatabase.LoadAssetAtPath<Object>(CtrlDst) != null) { AssetDatabase.DeleteAsset(CtrlDst); }
        if (!AssetDatabase.CopyAsset(CtrlSrc, CtrlDst)) { Debug.LogError("[ACO] F-14: 컨트롤러를 복사하지 못했습니다."); return null; }
        var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(CtrlDst);
        AnimationClip mach = ac.animationClips.FirstOrDefault(c => c != null && AnimationUtility.GetCurveBindings(c).Any(IsSweepBinding));
        AnimationClip canopy = ac.animationClips.FirstOrDefault(c => c != null && AnimationUtility.GetCurveBindings(c).Any(IsParkBinding));
        if (mach == null || canopy == null) { Debug.LogError("[ACO] F-14: 가변익 · 캐노피 클립을 찾지 못했습니다."); return null; }
        AnimationClip machC = StripClip(mach, AnimDir + "/ACO_mach.anim", IsSweepBinding);
        AnimationClip canC = StripClip(canopy, AnimDir + "/ACO_CanopyOpen.anim", IsParkBinding);
        int rm = ReplaceMotion(ac, mach, machC) + ReplaceMotion(ac, canopy, canC);
        AnimationClip sweep = RangeClip(mach, AnimDir + "/ACO_sweep.anim", IsSweepBinding);
        AnimationClip park = RangeClip(canopy, AnimDir + "/ACO_park.anim", IsParkBinding);
        AddParamLayer(ac, SweepParam, SweepLayer, sweep);
        AddParamLayer(ac, ParkParam, ParkLayer, park);
        // 급유 프로브(6-421): 원본 층의 상태 둘(prob 거꾸로 · prob 0 — bool prob, 종료 시간 0.75)은 동작을 비우고 맨 위 재생 위치 층으로
        AnimationClip prob = ProbeClip(ac);
        if (prob != null) { ReplaceMotion(ac, prob, null); AddParamLayer(ac, ProbeParam, ProbeLayer, prob); }
        else { log.Add("프로브 클립(prob)을 찾지 못했습니다 — 급유 프로브가 원본 상태(늦은 반응)로 움직입니다"); }
        if (!FixGearDefault(ac)) { log.Add("컨트롤러에 기어 상태 없음: " + GearInstantState + " — 모델이 켜질 때 기어가 접힌 자세에서 내려옵니다"); }
        foreach (string need in new[] { "EngineStarting", "prob", "mach10" }) { if (!ac.parameters.Any(x => x.name == need)) { log.Add("컨트롤러에 값 없음: " + need); } }
        EditorUtility.SetDirty(ac);
        AssetDatabase.SaveAssets();
        log.Add($"컨트롤러: {mach.name} · {canopy.name} → ACO 복사본(상태 {rm}개), 가변익 · 주기 층");
        return ac;
    }

    /// 급유 프로브 클립: proob 뼈를 움직이는 클립(SSY 원본 prob.anim — 사용자가 고친 것, 6-420)
    private static AnimationClip ProbeClip(RuntimeAnimatorController rc)
    {
        if (rc == null) { return null; }
        return rc.animationClips.FirstOrDefault(c => c != null && AnimationUtility.GetCurveBindings(c).Any(b => b.path.EndsWith("proob")));
    }

    /// Setup Check: 급유 프로브가 재생 위치 층(6-421)으로 움직이는가.
    public static bool ProbeLayerOk()
    {
        var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(CtrlDst);
        if (ac == null || ProbeClip(ac) == null) { return true; }
        if (!ac.layers.Any(l => l.name == ProbeLayer) || !ac.parameters.Any(x => x.name == ProbeParam)) { return false; }
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        ACO_AirframeVariant v = asset != null ? asset.GetComponentInChildren<ACO_AirframeVariant>(true) : null;
        if (v == null || v.ProfileCount() <= TypeF14 || v.Profiles[TypeF14] == null) { return true; }
        ACO_AnimatorMirror mir = v.Profiles[TypeF14].GetComponentInChildren<ACO_AnimatorMirror>(true);
        return mir != null && mir.ProbeParam == ProbeParam;
    }

    private const string GearInstantState = "instantgeardown";

    private static AnimatorStateMachine GearMachine(AnimatorController ac, out AnimatorState instant)
    {
        instant = null;
        foreach (AnimatorControllerLayer l in ac.layers)
        {
            AnimatorState st = l.stateMachine.states.Select(c => c.state).FirstOrDefault(x => x != null && x.name == GearInstantState);
            if (st != null) { instant = st; return l.stateMachine; }
        }
        return null;
    }

    /// 기어 층의 처음 상태를 instantgeardown(바로 내린 자세)으로. SSY 원본은 GearDown(올리는 클립을 거꾸로 — 끝 = 다 접힌 자세에서 시작)이라
    /// 모델이 켜질 때마다(형식 전환 · 스폰 · 리스폰) 기어가 접힌 채로 나와 4초 동안 내려왔다(2026-12-06 사용자 "스폰할때 기어가 접혀있는것처럼"). F-35B 컨트롤러는 원래 이 상태가 처음이다.
    private static bool FixGearDefault(AnimatorController ac)
    {
        AnimatorStateMachine sm = GearMachine(ac, out AnimatorState instant);
        if (sm == null) { return false; }
        if (sm.defaultState != instant) { sm.defaultState = instant; EditorUtility.SetDirty(sm); }
        return true;
    }

    /// Setup Check: 컨트롤러 복사본의 기어 층이 내린 자세에서 시작하는가(복사본이 없으면 다른 검사가 잡는다).
    public static bool GearDefaultOk()
    {
        var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(CtrlDst);
        if (ac == null) { return true; }
        AnimatorStateMachine sm = GearMachine(ac, out AnimatorState instant);
        return sm == null || sm.defaultState == instant;
    }

    /// Setup Check: 엔진 RPM · 연료계(6-440)가 F-14 계기판으로 옮겨져 있는가(연료계 렌더러가 F-14 목록에 있다 = 그 뒤 설치).
    public static bool GaugesOk()
    {
        if (!ModelAvailable()) { return true; }
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        ACO_AirframeVariant v = asset != null ? asset.GetComponentInChildren<ACO_AirframeVariant>(true) : null;
        if (v == null || v.ProfileCount() <= TypeF14 || v.Profiles[TypeF14] == null) { return true; }
        ACO_AirframeProfile p = v.Profiles[TypeF14];
        if (p.Renderers == null || p.Renderers.Length == 0 || !p.Renderers.All(r => r != null && r.transform.IsChildOf(v.transform.root))) { return false; }
        // RPM 막대가 F-14 부품 목록에 있다(6-449 — 없으면 E/F 목록이 F-14에서 꺼 버린다)
        GameObject[] bars = RpmBars(asset.transform);
        return bars.Length == 2 && p.Objects != null && bars.All(b => p.Objects.Contains(b));
    }

    /// E 계기판 RPM 막대 둘(공용 InVehicleOnly 아래 — 형식 프로필 모델 안의 것은 뺀다).
    private static GameObject[] RpmBars(Transform root)
    {
        return root.GetComponentsInChildren<Transform>(true)
            .Where(t => (t.name == "RPM.L" || t.name == "RPM.R") && t.parent != null && t.parent.name == "InVehicleOnly" && t.GetComponentInParent<ACO_AirframeProfile>(true) == null)
            .Select(t => t.gameObject).ToArray();
    }

    /// Setup Check: 충돌방지등(6-416 · 6-419 — E 자리 공용 섬광등을 끄는 목록 + F-14 두 꼬리 끝 흰 별 섬광)이 들어 있는가.
    public static bool LightsOk()
    {
        if (!ModelAvailable()) { return true; }
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        ACO_AirframeVariant v = asset != null ? asset.GetComponentInChildren<ACO_AirframeVariant>(true) : null;
        if (v == null || v.ProfileCount() <= TypeF14 || v.Profiles[TypeF14] == null) { return true; }
        ACO_AirframeProfile p = v.Profiles[TypeF14];
        if (p.HideShared == null || p.HideShared.Length == 0 || p.HideShared[0] == null) { return false; }
        Material star = AssetDatabase.LoadAssetAtPath<Material>(ACO_AirframeInstaller.StarMat);
        foreach (Transform t in p.GetComponentsInChildren<Transform>(true))
        {
            if (t.name != StrobesName) { continue; }
            if (t.Find("StrobeL") == null || t.Find("StrobeR") == null) { return false; }   // 6-416 붉은 섬광(위 · 아래)은 예전 판
            Renderer r = t.Find("StrobeL").GetComponent<Renderer>();
            return star == null || (r != null && r.sharedMaterial == star);
        }
        return false;
    }

    private static AnimationClip StripClip(AnimationClip src, string path, System.Func<EditorCurveBinding, bool> drop)
    {
        if (AssetDatabase.LoadAssetAtPath<Object>(path) != null) { AssetDatabase.DeleteAsset(path); }
        AnimationClip c = Object.Instantiate(src);
        c.name = System.IO.Path.GetFileNameWithoutExtension(path);
        foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(c).Where(drop).ToArray()) { AnimationUtility.SetEditorCurve(c, b, null); }
        AssetDatabase.CreateAsset(c, path);
        return c;
    }

    /// 고른 곡선만, 원래 클립에서 움직이는 구간(가장 이른 키 ~ 가장 늦은 키)을 0~1초로(직선 11키).
    private static AnimationClip RangeClip(AnimationClip src, string path, System.Func<EditorCurveBinding, bool> pick)
    {
        if (AssetDatabase.LoadAssetAtPath<Object>(path) != null) { AssetDatabase.DeleteAsset(path); }
        var c = new AnimationClip { name = System.IO.Path.GetFileNameWithoutExtension(path), frameRate = 60f };
        EditorCurveBinding[] bs = AnimationUtility.GetCurveBindings(src).Where(pick).ToArray();
        float t0 = float.MaxValue, t1 = float.MinValue;
        foreach (EditorCurveBinding b in bs) { foreach (Keyframe k in AnimationUtility.GetEditorCurve(src, b).keys) { t0 = Mathf.Min(t0, k.time); t1 = Mathf.Max(t1, k.time); } }
        if (t1 <= t0) { t1 = t0 + 1f; }
        const int N = 10;
        foreach (EditorCurveBinding b in bs)
        {
            AnimationCurve o = AnimationUtility.GetEditorCurve(src, b);
            var n = new AnimationCurve();
            for (int k = 0; k <= N; k++) { n.AddKey(new Keyframe(k / (float)N, o.Evaluate(Mathf.Lerp(t0, t1, k / (float)N)))); }
            for (int k = 0; k < n.length; k++) { AnimationUtility.SetKeyLeftTangentMode(n, k, AnimationUtility.TangentMode.Linear); AnimationUtility.SetKeyRightTangentMode(n, k, AnimationUtility.TangentMode.Linear); }
            AnimationUtility.SetEditorCurve(c, b, n);
        }
        AnimationClipSettings st = AnimationUtility.GetAnimationClipSettings(c);
        st.loopTime = false;
        AnimationUtility.SetAnimationClipSettings(c, st);
        AssetDatabase.CreateAsset(c, path);
        return c;
    }

    private static int ReplaceMotion(AnimatorController ac, Motion from, Motion to)
    {
        int n = 0;
        void InMachine(AnimatorStateMachine sm)
        {
            foreach (ChildAnimatorState cs in sm.states)
            {
                if (cs.state.motion == from) { cs.state.motion = to; n++; }
                else if (cs.state.motion is BlendTree bt) { InTree(bt); }
            }
            foreach (ChildAnimatorStateMachine c in sm.stateMachines) { InMachine(c.stateMachine); }
        }
        void InTree(BlendTree bt)
        {
            ChildMotion[] ch = bt.children;
            bool changed = false;
            for (int i = 0; i < ch.Length; i++)
            {
                if (ch[i].motion == from) { ch[i].motion = to; changed = true; n++; }
                else if (ch[i].motion is BlendTree sub) { InTree(sub); }
            }
            if (changed) { bt.children = ch; }
        }
        foreach (AnimatorControllerLayer l in ac.layers) { InMachine(l.stateMachine); }
        return n;
    }

    /// 맨 뒤 덮어쓰기 층: 상태 하나가 param 값을 재생 위치로 clip을 놓는다(기본값 0).
    private static void AddParamLayer(AnimatorController ac, string param, string layer, AnimationClip clip)
    {
        if (!ac.parameters.Any(x => x.name == param)) { ac.AddParameter(param, AnimatorControllerParameterType.Float); }
        var layers = ac.layers;
        for (int i = layers.Length - 1; i >= 0; i--) { if (layers[i].name == layer) { ac.RemoveLayer(i); } }
        ac.AddLayer(layer);
        layers = ac.layers;
        var L = layers[layers.Length - 1];
        L.defaultWeight = 1f;
        L.blendingMode = AnimatorLayerBlendingMode.Override;
        ac.layers = layers;
        var s = L.stateMachine.AddState(layer);
        s.motion = clip;
        s.writeDefaultValues = false;
        s.timeParameterActive = true;
        s.timeParameter = param;
        L.stateMachine.defaultState = s;
    }

    // ── AIM-54 탄 프리팹(6-411: 투하 뒤 잠시 뒤 점화 — 콜드 런치) ──

    /// 원래 탄 프리팹의 변형(ACO_Missile_X_AIM54)을 만들거나 다시 맞춘다: 원래 메시를 끄고 AIM-54 메시(SSY a54, 모델과 같은 자세 · 크기)를 꼬리를 맞춰 넣고,
    /// 콜드 런치 0.8초(사출 속도 0 = 모기체 속도 · 중력 1 · 아래로 2 m/s) · 점화할 때 불꽃(Effects)을 켠다.
    private static GameObject EnsureAim54Prefab(GameObject src, Quaternion relRot, float relScale, List<string> log)
    {
        Mesh a54 = AssetDatabase.LoadAllAssetsAtPath(MsetFbx).OfType<Mesh>().FirstOrDefault(m => m.name == "a54");
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MsetMat);
        if (a54 == null || mat == null) { log.Add("AIM-54 메시 · 재질이 없어 탄 프리팹을 만들지 못했습니다"); return null; }
        string path = $"{PrefabDir}/{src.name}_AIM54.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(src, scene);
                PrefabUtility.SaveAsPrefabAsset(inst, path);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            Transform meshT = root.transform.Find("Model/Mesh");
            if (meshT == null) { log.Add($"{src.name}: Model/Mesh가 없어 AIM-54를 넣지 못했습니다"); return null; }
            Transform effects = meshT.Find("Effects");
            Transform old = meshT.Find("ACO_AIM54");
            if (old != null) { Object.DestroyImmediate(old.gameObject); }
            var origs = meshT.GetComponentsInChildren<MeshRenderer>(true).Where(r => effects == null || !r.transform.IsChildOf(effects)).ToList();
            if (origs.Count == 0) { log.Add($"{src.name}: 원래 미사일 메시를 못 찾았습니다"); return null; }
            // 원래 메시 자리(탄 기준): 꼬리 = 가운데 − 길이/2 (켜 둔 상태로 재고 끈다)
            foreach (MeshRenderer r in origs) { r.gameObject.SetActive(true); }
            Bounds ob = origs[0].bounds;
            foreach (MeshRenderer r in origs.Skip(1)) { ob.Encapsulate(r.bounds); }
            Vector3 oc = root.transform.InverseTransformPoint(ob.center);
            Vector3 osz = root.transform.InverseTransformVector(ob.size);
            float tail = oc.z - Mathf.Abs(osz.z) * 0.5f;
            foreach (MeshRenderer r in origs) { r.gameObject.SetActive(false); }
            var go = new GameObject("ACO_AIM54");
            go.transform.SetParent(meshT, false);
            go.AddComponent<MeshFilter>().sharedMesh = a54;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = origs[0].shadowCastingMode;
            go.transform.rotation = root.transform.rotation * relRot;
            float ps = Mathf.Max(meshT.lossyScale.x, 1e-6f);
            go.transform.localScale = Vector3.one * (relScale / ps);
            // 메시 긴 축(로컬 y) 길이 → 꼬리를 맞춘 가운데
            float len = a54.bounds.size.y * relScale;
            Vector3 want = root.transform.TransformPoint(new Vector3(oc.x, oc.y, tail + len * 0.5f));
            go.transform.position = want - go.transform.rotation * (a54.bounds.center * relScale);
            ACO_Missile ms = root.GetComponent<ACO_Missile>();
            if (ms == null) { log.Add($"{src.name}: ACO_Missile이 없습니다"); return null; }
            ms.ColdLaunchTime = 0.8f;
            ms.ColdLaunchSpeed = 0f;
            ms.ColdLaunchTurnRate = 0f;
            ms.ColdLaunchGravity = 1f;
            ms.ColdLaunchKick = new Vector3(0f, -2f, 0f);
            ms.IgniteEffectsAfterCold = true;
            ms.IgniteObjects = effects != null ? new[] { effects.gameObject } : new GameObject[0];
            UdonSharpEditorUtility.CopyProxyToUdon(ms);
            PrefabUtility.SaveAsPrefabAsset(root, path);
            log.Add($"AIM-54 탄: {System.IO.Path.GetFileName(path)}(꼬리 z {tail:F2}, 길이 {len:F2})");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        return AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }

    // ── Setup Check ──

    /// F-14 무장 모형 복사본(E 특수무장 묶음 복사)이 지금 E 묶음과 같은가.
    public static bool WeaponVisCurrent()
    {
        if (!ModelAvailable() || !HasProfile()) { return true; }
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        ACO_AirframeVariant v = asset.GetComponentInChildren<ACO_AirframeVariant>(true);
        ACO_DFUNC_Special special = asset.GetComponentInChildren<ACO_DFUNC_Special>(true);
        if (v == null || special == null || special.ModuleVisuals == null) { return true; }
        ACO_AirframeProfile p = v.Profiles[TypeF14];
        if (p.SpecialVisuals == null || p.SpecialVisualsSig == null || p.SpecialVisuals.Length != special.ModuleVisuals.Length || p.SpecialVisualsSig.Length != special.ModuleVisuals.Length) { return false; }
        for (int i = 0; i < special.ModuleVisuals.Length; i++)
        {
            GameObject g = special.ModuleVisuals[i];
            if (g == null) { continue; }
            if (p.SpecialVisuals[i] == null) { return false; }
            if (p.SpecialVisualsSig[i] != "custom" && p.SpecialVisualsSig[i] != ACO_F35BInstaller.GroupSig(g.transform)) { return false; }
        }
        return true;
    }

    /// F-14 발사 지점이 다 있는가(무장 모형을 다시 만들면 지워진다 — 실행 중에는 E 지점으로 대신 쏜다).
    public static bool LaunchPointsOk()
    {
        if (!ModelAvailable() || !HasProfile()) { return true; }
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        ACO_AirframeVariant v = asset.GetComponentInChildren<ACO_AirframeVariant>(true);
        ACO_AirframeProfile p = v != null ? v.Profiles[TypeF14] : null;
        if (p == null) { return true; }
        var mods = p.LaunchModules ?? new ACO_DFUNC_Missile[0];
        var flat = p.LaunchPointsFlat ?? new Transform[0];
        if (p.LaunchStart == null || p.LaunchCount == null || p.LaunchStart.Length < mods.Length || p.LaunchCount.Length < mods.Length) { return false; }
        for (int j = 0; j < mods.Length; j++)
        {
            ACO_DFUNC_Missile m = mods[j];
            if (m == null || m.LaunchPoints == null || m.LaunchPoints.Length == 0) { return false; }
            int len = m.LaunchPoints.Length;
            if (p.LaunchCount[j] != Mathf.Max(len, m.SlotCount) || p.LaunchStart[j] + p.LaunchCount[j] > flat.Length) { return false; }
            for (int i = 0; i < p.LaunchCount[j]; i++) { if (flat[p.LaunchStart[j] + i] == null && m.LaunchPoints[i % len] != null) { return false; } }
        }
        return true;
    }

    /// AIM-54 탄 프리팹이 있고 콜드 런치 설정인가.
    public static bool MissilesOk()
    {
        if (!ModelAvailable() || !HasProfile()) { return true; }
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        ACO_AirframeVariant v = asset.GetComponentInChildren<ACO_AirframeVariant>(true);
        ACO_AirframeProfile p = v != null ? v.Profiles[TypeF14] : null;
        if (p == null || p.MissileModules == null || p.MissileTemplates == null || p.MissileModules.Length != Aim54Modules.Length || p.MissileTemplates.Length != p.MissileModules.Length) { return false; }
        foreach (GameObject t in p.MissileTemplates)
        {
            ACO_Missile m = t != null ? t.GetComponent<ACO_Missile>() : null;
            if (m == null || m.ColdLaunchTime <= 0f || !m.IgniteEffectsAfterCold || t.transform.Find("Model/Mesh/ACO_AIM54") == null) { return false; }
        }
        return true;
    }
}
