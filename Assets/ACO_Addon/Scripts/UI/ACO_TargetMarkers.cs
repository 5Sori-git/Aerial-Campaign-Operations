using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using TMPro;
using SaccFlightAndVehicles;

namespace ACO
{
    /// 표적 마커(로컬 전용, 동기화 없음). 미션 생성기 풀의 살아 있는 유닛마다 테두리를 그린다.
    ///  - 항공기 = 사각형, 지상 유닛 = 육각형, 지금 페이즈 목표 = 빨간 테두리 + "TGT", 호위 대상(아군) = 파란 테두리 + 이름(VIP)
    ///    (목표와 아군은 ObjectiveMaxDistance까지 보인다)
    ///  - MaxDistance(10km) 안의 유닛만, 거리와 무관하게 항상 같은 화면 크기로, 지형/구름 뒤에서도 보이게 그린다
    ///  - 지원 호출 유닛(지원 폭격기·급유 드론·가디언 드론 — ACO_SupportManager 풀)도 나와 있는 동안 아군 테두리 + 이름(SupportMinDistance보다 가까우면 그리지 않는다 — 급유·호위 중 시야를 가리지 않게)
    ///  - 호위 페이즈(공중/지상)에는 호위 대상 항로의 남은 경유점(옅은 파란 마름모 + WP 번호)과 목적지(큰 마름모 + DEST + 거리)를 그린다
    ///  - 시선 방향(머리 정면)에서 LookAngle 안에 있는 유닛 중 가장 가운데 것 하나에 종류와 거리를 띄운다
    ///    (전투기: 종류 + 숙련도 "FTR ACE"·"ATK VET" 등, 지상: SAM/AAG, 고가치 표적: FAC/BNK 등 — 각 유닛의 MarkerLabel)
    ///  - 락온(내가 조종 중인 기체의 ACO_DFUNC_Missile): 락온 대상이 되면 그 테두리가 깜빡이고 이름표(종류/거리/체력)가 그 표적에 고정된다.
    ///    조준하는 동안 마름모가 무작위 방향에서 다가오고(락온 진행도), 락온되면 테두리에 겹쳐지며 테두리와 함께 빨갛게 바뀐다.
    ///    다중 락온 무기(4AAM 류)는 락온 칸마다 따로 그린다(마름모 풀 LockDiamonds, 최대 MAX_LOCKS개).
    ///
    /// 같은 화면 크기: 마커를 실제 위치가 아니라 머리에서 그 방향으로 DisplayDistance(30m)만큼 떨어진 곳에 고정 크기로 놓는다.
    /// 그리기는 ZTest Always 셰이더(ACO/MarkerOverlay, TMP Distance Field Overlay)라 무엇에도 가려지지 않는다.
    /// 머리 위치는 매 프레임 PostLateUpdate에서 새로 읽으므로 고속으로 날아도 마커가 뒤처지지 않는다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_TargetMarkers : UdonSharpBehaviour
    {
        [Header("참조")]
        [Tooltip("빌드 시 ACO_SceneBaker가 씬의 미션 생성기를 자동으로 넣는다")]
        public ACO_MissionGenerator Generator;
        [Tooltip("빌드 시 ACO_SceneBaker가 넣는다. 있으면 지금 페이즈 목표(태그)만 빨간 TGT로, 없으면 고가치 표적을 목표로 표시")]
        public ACO_MissionManager Manager;
        [Tooltip("함내 구역. Bake가 넣는다. 안에 있으면 마커와 크로스헤어를 그리지 않는다(벽 너머로 비치지 않게)")]
        public ACO_InteriorZone Interior;

        [Header("표시")]
        [Tooltip("이 거리(m) 안의 유닛만 표시한다")]
        public float MaxDistance = 10000f;
        [Tooltip("지금 목표는 이 거리(m)까지 표시한다(목표를 찾아갈 수 있게)")]
        public float ObjectiveMaxDistance = 60000f;
        [Tooltip("목표 여부를 다시 확인하는 주기(초)")]
        public float ObjectiveRefreshInterval = 0.5f;
        [Tooltip("가까운 마커의 화면상 크기(도). NearDistance까지는 이 크기로 보인다")]
        public float MarkerAngle = 2.5f;
        [Tooltip("이 거리(m)까지는 MarkerAngle 크기 그대로, 그보다 멀면 점점 작아진다")]
        public float NearDistance = 1000f;
        [Tooltip("MaxDistance에서의 크기 배율. 그 사이는 거리의 로그에 비례해 줄어든다(가까이선 빠르게, 멀리선 완만하게 — 원근감)")]
        [Range(0.1f, 1f)] public float FarScale = 0.45f;
        [Tooltip("주요 목표 마커는 이 배율만큼 크게")]
        public float ObjectiveScale = 1.3f;
        [Tooltip("시선에서 이 각도(도) 안의 유닛에 종류/거리를 띄운다")]
        public float LookAngle = 4f;
        [Tooltip("마커를 그릴 가상 거리(m). 화면 크기에는 영향이 없고, 너무 가까우면 조종석 기물과 겹쳐 보일 수 있다")]
        public float DisplayDistance = 30f;

        [Header("크로스헤어 (화면 가운데 작은 원 — 시선 정보 보기의 기준)")]
        [Tooltip("시선 방향(VR이면 두 눈 사이 정면) DisplayDistance에 그리는 작은 원. 프리팹 빌더/Bake가 만든다")]
        public Transform Crosshair;
        [Tooltip("HUD 색을 따라갈 CCIP(폭탄 낙하 지점) 표시 렌더러 — 폭탄 무장 모듈마다 고리 · 점. Bake가 채운다(6-457)")]
        public MeshRenderer[] CcipRenderers;
        [Tooltip("미션 중에 크로스헤어를 보여 준다(HUD 설정 패널에서 켜고 끈다)")]
        public bool ShowCrosshair = true;
        [Tooltip("크로스헤어 지름(도)")]
        public float CrosshairAngle = 1.2f;
        [Tooltip("크로스헤어·RWR 링을 그릴 가상 거리(m). 화면 크기는 그대로(각도 기준)이고 VR에서 보이는 깊이만 바뀐다. HUD 설정 패널이 바꾼다")]
        public float CrosshairDistance = 30f;

        [Header("모양/색 (프리팹 빌더가 채운다)")]
        public Mesh AirMesh;
        public Mesh GroundMesh;
        public Material AirMaterial;
        public Material GroundMaterial;
        public Material ObjectiveMaterial;
        [Tooltip("아군(호위 대상) 테두리. 비우면 항공기/지상 머티리얼")]
        public Material FriendlyMaterial;
        [Tooltip("목표 위 TGT 글자 색 / 아군 위 이름(VIP 등) 글자 색")]
        public Color ObjectiveLabelColor = new Color(1f, 0.25f, 0.2f, 0.9f);
        public Color FriendlyLabelColor = new Color(0.4f, 0.75f, 1f, 0.9f);
        [Tooltip("시가지 정밀 타격(6-270): 미확인 도시 차량(짙은 노랑 ? — 6-304) · 식별된 민간 차량(아군과 같은 하늘색 CIV — 6-304) 테두리. 비우면 지상 · 아군 머티리얼")]
        public Material UnknownMaterial;
        public Material CivilianMaterial;
        public Color UnknownLabelColor = new Color(0.9f, 0.72f, 0.1f, 0.9f);   // 6-304 회색 → 짙은 노랑
        public Color CivilianLabelColor = new Color(0.4f, 0.75f, 1f, 0.9f);   // 6-304 초록 → 아군과 같은 하늘색

        [Header("아군기 (플레이어)")]
        [Tooltip("빌드 시 Bake가 게임 진행을 넣는다 — 참가자 기체(칸)를 읽어 다른 플레이어가 탄 기체에 파란 테두리 + WINGMAN 칸 번호를 그린다")]
        public ACO_GameFlow Flow;
        public bool ShowWingmen = true;
        [Tooltip("테두리 위 글자 앞부분(뒤에 칸 번호)")]
        public string WingmanLabel = "WINGMAN ";
        [Tooltip("TAC 네임(콜사인) — Bake가 씬의 ACO_TacName을 넣는다. 아군기 테두리 위에 조종사 콜사인(없으면 WingmanLabel + 칸 번호)")]
        public ACO_TacName TacNames;

        [Header("지원 유닛 (아군)")]
        [Tooltip("Bake가 씬의 ACO_SupportManager를 넣는다 — 지원 폭격기·급유 드론·가디언 드론에 아군 테두리")]
        public ACO_SupportManager Support;
        public bool ShowSupport = true;
        [Tooltip("이 거리(m)보다 가까운 지원 유닛은 그리지 않는다(급유 중인 드론·옆에 붙은 가디언 드론이 시야를 가리지 않게)")]
        public float SupportMinDistance = 150f;
        public string SupportBomberLabel = "SUPPORT BOMBER";
        public string SupportTankerLabel = "TANKER DRONE";
        public string SupportGuardianLabel = "GUARDIAN DRONE";
        public string SupportWingmanLabel = "WINGMAN";

        [Header("항모 (아군 기지, 고정 위치)")]
        [Tooltip("Bake가 작전 테이블의 HomeBase(항모)를 넣는다. 비우면 그리지 않는다")]
        public Transform HomeBase;
        [Tooltip("항모 마커 위 글자(뒤에 거리)")]
        public string HomeLabel = "CVN";
        [Tooltip("CIC 도구(6-275): 웨이포인트(목적지 마름모 + CIC WP + 거리), CIC 지역 편대 구역 중심(경유점 마름모 + CIC CAP + 거리). Bake가 넣는다")]
        public ACO_CicConsole Cic;
        [Header("ECM 노이즈 (6-385)")]
        [Tooltip("적 재밍 세기(LocalJamStrength) · 켜짐(JamNoiseEnabled)을 읽는다. Bake가 넣는다. 비면 노이즈 없음")]
        public ACO_RadarContacts Contacts;
        // 재밍 세기 1에서 표적 마커가 흔들리는 최대 각(도, 0.1초마다 새로) · 0.1초 끊길 확률 = 세기 × JamDropChance(락온 중인 표적은 끊기지 않는다).
        // 사용자 2026-12-02 "인지될 정도로만" — 0.4° · 15% → 0.2° · 5%. 코드가 값을 정한다
        [System.NonSerialized] public float JamJitterDegrees = 0.2f;
        [System.NonSerialized] public float RevealJitterDegrees = 0.6f;   // 정체 공개 지지직 흔들림(6-387, 처음 최대 — 줄어든다)
        [System.NonSerialized] public float JamDropChance = 0.05f;
        private float _jam;
        private int _jamBucket;
        [Tooltip("CIC 고글(6-286) — 쓰고 보는 동안 마커를 고글 카메라 기준으로 그린다. Bake가 넣는다")]
        public ACO_CicGoggles[] Goggles;
        public string CicWaypointLabel = "CIC WP";
        public string CicAreaLabel = "CIC CAP";
        [Tooltip("교전 공역 마커 글자(6-333 브레이킹 포인트)")]
        public string ZoneLabel = "ZONE";
        public string CicUavLabel = "RECON UAV";
        [Tooltip("CIC 순항미사일 마커 이름(LACM — 대지 순항미사일)")]
        public string CicLacmLabel = "LACM";
        [Tooltip("이 거리(m)보다 가까우면 그리지 않는다(갑판 위 · 착함 직전에 시야를 가리지 않게)")]
        public float HomeMinDistance = 1500f;
        [Tooltip("마커를 기지 기준점에서 이만큼(m) 위에 그린다(갑판 높이)")]
        public float HomeHeight = 20f;

        [Header("호위 항로")]
        [Tooltip("호위 페이즈에 호위 대상의 남은 경유점과 목적지를 표시한다")]
        public bool ShowEscortRoute = true;
        [Tooltip("경유점/목적지 마름모 머티리얼(비우면 아군 머티리얼 — Bake가 채운다)")]
        public Material WaypointMaterial;
        public Material DestinationMaterial;
        public Color WaypointLabelColor = new Color(0.55f, 0.8f, 1f, 0.75f);
        public Color DestinationLabelColor = new Color(0.4f, 0.9f, 1f, 0.95f);
        [Tooltip("경유점 마커 크기 배율(목적지는 ObjectiveScale)")]
        public float WaypointScale = 0.7f;
        [Tooltip("목적지에서 이 거리(m) 안의 경유점은 그리지 않는다(착륙 접지점 등이 목적지와 겹치지 않게)")]
        public float WaypointMinGap = 1500f;

        [Header("마커 풀 (프리팹 빌더가 채운다)")]
        public Transform[] Markers;
        public MeshFilter[] Frames;
        public MeshRenderer[] FrameRenderers;
        public TextMeshPro[] TgtLabels;
        public TextMeshPro[] InfoLabels;

        [Header("락온 표시 (플레이어 미사일)")]
        [Tooltip("빌드 시 ACO_SceneBaker가 씬의 ACO_DFUNC_Missile을 넣는다. 내가 조종 중이고 고른 무기의 락온 상태를 그린다")]
        public ACO_DFUNC_Missile[] Weapons;
        [Tooltip("빌드 시 ACO_SceneBaker가 넣는다: Weapons를 기체별로 묶은 것 — 묶음 g = Weapons[WeaponStart[g] .. + WeaponCount[g]], 그 기체 = WeaponVehicles[g]. "
            + "내가 탄 기체의 무기만 찾는다(2026-12-01 — 예전엔 매 프레임 씬의 무기 약 100개를 모두 물었다). 비면 예전처럼 전부")]
        public SaccEntity[] WeaponVehicles;
        public int[] WeaponStart;
        public int[] WeaponCount;
        [Tooltip("락온 진행 마름모 풀(사각 테두리 메시를 45° 돌려 쓴다). 락온 칸마다 하나. 빌드 시 모자라면 ACO_SceneBaker가 채운다")]
        public Transform[] LockDiamonds;
        public MeshRenderer[] LockDiamondRenderers;
        [Tooltip("조준 중(락온 전) 마름모")]
        public Material LockingMaterial;
        [Tooltip("락온 완료: 마름모와 표적 테두리")]
        public Material LockedMaterial;
        [Tooltip("락온을 시도하는 동안(표적이 잡혔고 아직 락온 전) 테두리 깜빡임 횟수(초당). 락온되면 멈추고 빨갛게 켜진다")]
        public float LockBlinkRate = 8f;
        [Tooltip("마름모가 출발하는 거리(마커 크기 배수). 락온 진행도에 따라 표적 중심으로 다가온다")]
        public float DiamondStartDistance = 2.5f;
        [Tooltip("락온 중인 표적의 테두리를 다른 마커보다 이 비율만큼 가까이(표시 거리 × 이 값) — 겹친 마커와 그리는 순서가 깜빡이지(z-fighting) 않게. 크기도 같은 비율이라 화면에선 그대로")]
        [Range(0.8f, 1f)] public float LockedFrameNear = 0.97f;
        [Tooltip("지금 페이즈 목표(빨간 TGT 테두리)도 다른 마커보다 이 비율만큼 가까이 — 보스 부위 마커와 겹쳐도 깜빡이지 않게. 락온 테두리(LockedFrameNear)보다는 뒤")]
        [Range(0.8f, 1f)] public float ObjectiveFrameNear = 0.985f;
        [Tooltip("락온 마름모·십자는 그보다도 가까이 — 늘 테두리 위에")]
        [Range(0.8f, 1f)] public float LockMarkNear = 0.94f;
        [Tooltip("마름모 크기(마커 크기 배수). 0.71이면 꼭짓점이 테두리 변의 가운데에 닿는다 — 조금 크게 해서 테두리와 겹치게 한다")]
        public float DiamondScale = 0.8f;
        [Tooltip("특수무장(ACO_DFUNC_Missile.CrossLockIndicator)의 락온 진행 표시 — 십자 메시(빌더/Bake가 만든다). 같은 표시 오브젝트의 메시만 바꿔 쓴다")]
        public Mesh LockCrossMesh;
        [Tooltip("십자 크기(마커 크기 배수)")]
        public float CrossScale = 1f;

        [Header("동료 락온 표시 (6-393 — 2인승 조종사 ↔ 후방석)")]
        [Tooltip("Bake가 넣는다: WeaponVehicles와 같은 순서로 그 기체의 ACO_VehicleUpgrades(동료 락온을 주고받는다). 비거나 길이가 다르면 동료 락온을 쓰지 않는다")]
        public ACO_VehicleUpgrades[] WeaponVehicleUpgrades;
        [Tooltip("동료 락온 테두리 풀(주황 사각 + 왼쪽 아래 글자 PLT/WSO, 칸마다 하나). 프리팹 빌더가 만든다")]
        public Transform[] CrewFrames;
        public MeshRenderer[] CrewFrameRenderers;
        public TextMeshPro[] CrewLabels;
        public MeshRenderer[] CrewLabelRenderers;
        [Tooltip("동료 락온 테두리 크기(그 표적 마커 크기 배수)")]
        public float CrewFrameScale = 1.3f;
        [Tooltip("동료 락온 테두리 깊이(표시 거리 × 이 값) — 내 락온 테두리(LockedFrameNear)보다 앞, 마름모(LockMarkNear)보다 뒤")]
        [Range(0.8f, 1f)] public float CrewFrameNear = 0.955f;
        [Tooltip("동료가 락온을 시도하는 동안 깜빡임(초당). 락온되면 켜진 채로")]
        public float CrewBlinkRate = 4f;
        [Tooltip("후방석 화면에서 조종사 락온 글자 / 조종석 화면에서 후방석 락온 글자")]
        public string CrewPilotLabel = "PLT";
        public string CrewWsoLabel = "WSO";
        [Tooltip("F-14 RIO 피닉스 락온(6-415)일 때 조종사 화면 글자")]
        public string CrewPhoenixLabel = "PH";
        [Tooltip("F-14 RIO 화면(6-442): 피닉스가 유도 중인 표적의 이름표 글자 — {0} = 유도 중인 발 수(레이더 용어 — 언어와 무관)")]
        public string GuidedLabel = "PHX×{0}";

        [Header("체력 바 (프리팹 빌더가 채운다)")]
        [Tooltip("시선 정보 아래에 남은 체력을 바로 보여 준다")]
        public bool ShowHealthBar = true;
        [Tooltip("체력 비율이 이 값 이하면 중간 색(노랑)")]
        [Range(0f, 1f)] public float HealthMidThreshold = 0.5f;
        [Tooltip("체력 비율이 이 값 이하면 낮은 색(빨강)")]
        [Range(0f, 1f)] public float HealthLowThreshold = 0.25f;
        public Material HealthHighMaterial;
        public Material HealthMidMaterial;
        public Material HealthLowMaterial;
        [Tooltip("마커별 체력 바 루트(배경 포함)")]
        public Transform[] HealthBars;
        [Tooltip("채움 막대의 왼쪽 끝 기준점 — X 스케일 = 체력 비율")]
        public Transform[] HealthFills;
        public MeshRenderer[] HealthFillRenderers;

        private const int KIND_AIR = 0;
        private const int KIND_GROUND = 1;
        private const int KIND_OBJECTIVE = 2;
        private const int KIND_OBJECTIVE_AIR = 3;
        private const int KIND_FRIENDLY_AIR = 4;
        private const int KIND_FRIENDLY_GROUND = 5;
        private const int KIND_WAYPOINT = 6;
        private const int KIND_DESTINATION = 7;
        private const int KIND_HOME = 8;      // 항모: 아군 색 마름모 + CVN 거리
        private const int KIND_UNKNOWN = 9;   // 미확인 도시 차량(6-270): 짙은 노랑 테두리 + ?(6-304)
        private const int KIND_CIVILIAN = 10; // 식별된 민간 차량: 하늘색(아군과 같음) 테두리 + CIV(6-304)

        // 시작 시 생성기 풀에서 만든 유닛 목록(캐시)
        private Transform[] _unitTransform;
        private ACO_Warship[] _unitWarship;
        private SaccTarget[] _unitHealth;
        private int[] _unitKind;
        private string[] _unitLabel;
        private ACO_NPCFighterAI[] _unitFighter;
        private ACO_AceBase[] _unitAce;   // 보스 에이스(위장 — 8294SQ 6-382가 아군으로 보이게)
        private int[] _unitCat;
        private int[] _unitIdx;
        private bool[] _unitObjective;
        private bool[] _unitHidden;      // 격침된 함선과 같이 가라앉는 부위
        private bool[] _unitFriendly;    // 호위 대상(아군) — 파란 테두리 + 이름, 목표처럼 멀리서도 보인다
        private ACO_CityVehicle[] _unitCity;   // 도시 차량(6-270) — 식별 전 회색 ?, 식별된 민간 초록 CIV(목표처럼 멀리서도 보인다)
        private ACO_FortressPart[] _unitPart;   // 막힘 표시가 있는 부위(레이저 탑 환풍구 JAMMED, 6-331) — 글자가 단계에 따라 바뀐다
        private int _unitCount;
        // 프레임 비용(2026-11-30 — 미션 중 프레임 드랍): 목표 갱신은 매 프레임 조금씩, 거리 글자는 DIST_TEXT_INTERVAL마다, 머리 뒤 유닛은 마커를 놓지 않는다
        private const float DIST_TEXT_INTERVAL = 0.2f;
        private const float BEHIND_DOT = -0.17f;   // 시선과 100°보다 더 뒤 — 고개를 돌려도 다음 프레임에 다시 그린다(락온 표적은 늘 그린다)
        private int _objCursor;
        private float _dtNext;
        // 활성 무기 찾기(2026-12-01): 지난번 것부터, 내가 탄 기체 묶음만, 못 찾으면 0.1초마다
        private ACO_DFUNC_Missile _activeWeapon;
        private float _weaponScanAt;
        private bool _weaponsReady;
        private int _weaponTotal;
        private int _weaponGroups;
        private const float WEAPON_RESCAN = 0.1f;
        // 켜진 유닛 목록(6-390 — 유닛 416개를 매 프레임 모두 확인해 2.4ms): 매 프레임엔 켜진 유닛만 본다(꺼지면 그 자리에서 뺀다).
        // 새로 켜진 유닛은 전체를 ACTIVE_SCAN_TIME에 한 바퀴씩 나눠 훑어 찾고, 배치 번호가 바뀌면 UNIT_WAKE_WINDOW 동안 매 프레임 전부 훑는다
        // (비오너는 번호가 먼저 오고 유닛은 몇 프레임에 걸쳐 켜진다). 목록에 넣을 때 그 유닛의 목표 · 숨김 · 이름을 먼저 맞춘다
        private int[] _activeUnit;
        private bool[] _unitListed;
        private int _activeCount;
        private int _scanCursor;
        private int _idleDeploy = -1;
        private float _idleWakeUntil;
        private const float ACTIVE_SCAN_TIME = 0.25f;
        private const float UNIT_WAKE_WINDOW = 2f;
        private bool _dtTick;
        private string[] _dtKey = new string[8];
        private string[] _dtText = new string[8];
        private string[] _infoText;
        private int[] _infoShownUnit;
        private ACO_TelUnit[] _unitTel;

        // 마커별 현재 상태(바뀔 때만 SetActive/머티리얼을 건드린다)
        private bool[] _markerOn;
        private int[] _markerKind;
        private bool[] _markerInfoOn;
        private bool[] _markerBarOn;
        private int[] _markerBarLevel;
        private int _usedLastFrame;
        private bool _inInterior;
        private bool _clearedInside;
        private string[] _markerText;    // 위 글자 캐시(같은 글이면 TMP를 건드리지 않는다)
        private ACO_EscortUnit _routeUnit;
        private float _routeTimer;

        // 락온 표시(락온 칸별). 칸 k = 무기의 락온 칸 k.
        public const int MAX_LOCKS = 8;
        private GameObject[] _lockObj = new GameObject[MAX_LOCKS];   // 그 칸의 표적(락온 마커)
        private int[] _lockUnit = new int[MAX_LOCKS];                // 표적이 속한 유닛(없으면 -1 — 마름모만 그린다)
        private float[] _lockProgress = new float[MAX_LOCKS];
        private bool[] _lockLocked = new bool[MAX_LOCKS];
        private float[] _blinkStart = new float[MAX_LOCKS];
        private bool[] _diamondArmed = new bool[MAX_LOCKS];          // 이번 조준에서 마름모가 출발했는가(진행도가 0으로 떨어지면 새 방향에서 다시)
        private Vector2[] _diamondFrom = new Vector2[MAX_LOCKS];
        private bool[] _diamondLockedLook = new bool[MAX_LOCKS];
        private bool[] _diamondOn = new bool[MAX_LOCKS];
        private int[] _lockMarker = new int[MAX_LOCKS];              // 이번 프레임 그 칸 표적이 쓴 마커(-1 = 화면에 없음)
        private float[] _lockDist = new float[MAX_LOCKS];
        private float[] _lockSize = new float[MAX_LOCKS];
        private int[] _hiddenFrames = new int[MAX_LOCKS];            // 깜빡임으로 꺼 둔 테두리(다음 프레임에 되돌린다)
        private int _hiddenCount;
        private bool _lockStateReady;

        // 동료 락온(6-393). 보내기: 내 락온 칸 코드(유닛 + 1, 락온 비트). 받기: 지금 탄 기체의 ACO_VehicleUpgrades에서 칸별로 읽는다.
        private int[] _crewOut = new int[MAX_LOCKS];
        private ACO_VehicleUpgrades _crewUp;          // 지금 탄 기체(뒷자리 포함) — CREW_RESCAN마다 다시 찾는다
        private float _crewScanAt;
        private const float CREW_RESCAN = 0.25f;
        private bool _crewAny;
        private int[] _crewUnit = new int[MAX_LOCKS];     // 칸의 표적 유닛(-1 = 없음)
        private bool[] _crewLocked = new bool[MAX_LOCKS];
        private int[] _crewMarker = new int[MAX_LOCKS];   // 이번 프레임 그 칸 표적의 마커(-1 = 화면에 없음)
        private Vector3[] _crewDir = new Vector3[MAX_LOCKS];
        private float[] _crewSize = new float[MAX_LOCKS];
        private bool[] _crewOn = new bool[MAX_LOCKS];
        private bool[] _crewShown = new bool[MAX_LOCKS];  // 깜빡임으로 렌더러가 켜져 있는가
        private string _crewText;
        // RIO 피닉스 중간유도 표적(보내는 쪽 — 락온 칸 뒤쪽 GUIDED_SLOTS칸에 싣는다. 피닉스 무장의 락온 칸은 0번뿐)
        private const int GUIDED_SLOTS = ACO_DFUNC_Missile.MAX_FLIGHTS;
        private Transform[] _guidedTarget = new Transform[GUIDED_SLOTS];
        private int[] _guidedUnit = new int[GUIDED_SLOTS];
        private bool[] _guidedMid = new bool[GUIDED_SLOTS];   // 중간유도(조종사에게 보내는 것) — ACTIVE는 RIO 화면 수에만 센다
        private float _guidedScanAt;
        // RIO 화면 유도 수(6-442): 내가 RIO(피닉스 무장)일 때만. 마커별 그 표적을 쫓는 피닉스 수, 이번 프레임 유도 중 표적 마커(이름표가 없으면 짧은 글자만)
        private bool _guidedOn;
        private bool _guidedAny;
        private int[] _guidedFor;
        private int[] _infoShownGuided;
        private int[] _gMarker = new int[GUIDED_SLOTS];
        private int[] _gUnit = new int[GUIDED_SLOTS];
        private int _gCount;

        // 정보 글자: 이번 프레임에 띄울 마커별 유닛/거리(-1 = 끔)
        private int[] _infoUnitFor;
        private float[] _infoDistFor;

        void Start()
        {
            BuildUnitList();
            if (Generator != null) { RefreshObjectives(); }   // 첫 바퀴는 한 번에(매 프레임 나눠 하기 전 — 물속 잠수함 · 숨은 부위가 잠깐 보이지 않게)
            int n = Markers != null ? Markers.Length : 0;
            _markerOn = new bool[n];
            _markerKind = new int[n];
            _markerInfoOn = new bool[n];
            _markerBarOn = new bool[n];
            _markerBarLevel = new int[n];
            _markerText = new string[n];
            _infoUnitFor = new int[n];
            _infoDistFor = new float[n];
            _infoText = new string[n];
            _infoShownUnit = new int[n];
            _infoShownGuided = new int[n];
            _guidedFor = new int[n];
            for (int i = 0; i < n; i++)
            {
                _infoShownUnit[i] = -1;
                _markerKind[i] = -1;
                _markerBarLevel[i] = -1;
                if (Markers[i]) { Markers[i].gameObject.SetActive(false); }
                if (InfoLabels != null && i < InfoLabels.Length && InfoLabels[i]) { InfoLabels[i].gameObject.SetActive(false); }
                if (HealthBars != null && i < HealthBars.Length && HealthBars[i]) { HealthBars[i].gameObject.SetActive(false); }
            }
            for (int k = 0; k < MAX_LOCKS; k++)
            {
                _crewUnit[k] = -1;
                _crewMarker[k] = -1;
                if (CrewFrames != null && k < CrewFrames.Length && CrewFrames[k]) { CrewFrames[k].gameObject.SetActive(false); }
            }
        }

        private void BuildUnitList()
        {
            int fighters = (Generator != null && Generator.Fighters != null) ? Generator.Fighters.Length : 0;
            int ground = (Generator != null && Generator.GroundUnits != null) ? Generator.GroundUnits.Length : 0;
            int hvts = (Generator != null && Generator.HighValueTargets != null) ? Generator.HighValueTargets.Length : 0;
            int parts = Generator != null ? Generator.GetUnitCount(ACO_MissionGenerator.CAT_PART) : 0;
            int escorts = (Generator != null && Generator.EscortUnits != null) ? Generator.EscortUnits.Length : 0;
            // 보스 에이스의 딸린 표적(ACO_AceBase.GetSubUnits — 형제 분신, LUNA UAV): 켜져 있을 때만 보인다.
            int decoys = 0;
            for (int i = 0; i < fighters; i++)
            {
                ACO_NPCFighterAI f = Generator.Fighters[i];
                if (f == null || f.Ace == null) { continue; }
                Transform[] subs = f.Ace.GetSubUnits();
                if (subs != null) { decoys += subs.Length; }
            }
            // 잠수함 보스의 SLCM(공중 표적)과 소나 원 가운데(SONAR) — 날고 있을 때 · 보일 때만 켜져 있다
            ACO_Submarine sub = Generator != null ? Generator.Submarine : null;
            int subExtra = sub != null ? (sub.Slcms != null ? sub.Slcms.Length : 0) + 1 : 0;
            // HYDRA 대함 미사일(6-359 — 모듈 풀, 날 때만 마커가 켜진다)
            ACO_Slcm[] hydraSlcms = Generator != null ? Generator.HydraSlcms : null;
            int hydraExtra = hydraSlcms != null ? hydraSlcms.Length : 0;
            int total = fighters + ground + hvts + parts + escorts + decoys + subExtra + hydraExtra;

            _unitTransform = new Transform[total];
            _unitWarship = new ACO_Warship[total];
            _unitHealth = new SaccTarget[total];
            _unitKind = new int[total];
            _unitLabel = new string[total];
            _unitFighter = new ACO_NPCFighterAI[total];
            _unitAce = new ACO_AceBase[total];
            _unitCat = new int[total];
            _unitIdx = new int[total];
            _unitObjective = new bool[total];
            _unitHidden = new bool[total];
            _unitFriendly = new bool[total];
            _unitCity = new ACO_CityVehicle[total];
            _unitPart = new ACO_FortressPart[total];
            _unitTel = new ACO_TelUnit[total];
            _activeUnit = new int[total];
            _unitListed = new bool[total];
            _activeCount = 0;
            _scanCursor = 0;
            _unitCount = 0;
            _objCursor = 0;

            for (int i = 0; i < fighters; i++)
            {
                ACO_NPCFighterAI f = Generator.Fighters[i];
                if (f == null) { continue; }
                AddUnit(f.transform, f.TargetHealth, KIND_AIR, "FTR", f, ACO_MissionGenerator.CAT_FIGHTER, i);
                if (f.Ace == null) { continue; }
                Transform[] subs = f.Ace.GetSubUnits();
                if (subs == null) { continue; }
                for (int k = 0; k < subs.Length; k++)
                {
                    if (subs[k] == null) { continue; }
                    // 체력이 따로 있으면(UAV) 자기 체력·이름으로, 없으면(분신) 본체와 같은 마커로 — 목표 색은 본체(같은 태그)를 따른다
                    SaccTarget subHealth = f.Ace.GetSubUnitHealth(k);
                    if (subHealth != null) { AddUnit(subs[k], subHealth, KIND_AIR, f.Ace.GetSubUnitLabel(), null, ACO_MissionGenerator.CAT_FIGHTER, i); }
                    else { AddUnit(subs[k], f.TargetHealth, KIND_AIR, "FTR", f, ACO_MissionGenerator.CAT_FIGHTER, i); }
                }
            }
            for (int i = 0; i < ground; i++)
            {
                UdonSharpBehaviour g = Generator.GroundUnits[i];
                if (g == null) { continue; }
                // 지상 풀의 헬리콥터(ACO_MobileUnit KIND_HELICOPTER)는 항공기 모양 마커
                ACO_MobileUnit tank = g.GetComponent<ACO_MobileUnit>();
                int kind = tank != null && tank.Kind == ACO_MobileUnit.KIND_HELICOPTER ? KIND_AIR : KIND_GROUND;
                AddUnit(g.transform, g.GetComponent<SaccTarget>(), kind, ReadLabel(g, "GND"), null, ACO_MissionGenerator.CAT_GROUND, i);
                _unitTel[_unitCount - 1] = g.GetComponent<ACO_TelUnit>();   // 목표 갱신마다 찾지 않게
            }
            for (int i = 0; i < hvts; i++)
            {
                UdonSharpBehaviour h = Generator.HighValueTargets[i];
                if (h == null) { continue; }
                int hvtKind = Generator.IsFortressTarget(ACO_MissionGenerator.CAT_HVT, i) ? KIND_AIR : KIND_GROUND;
                AddUnit(h.transform, h.GetComponent<SaccTarget>(), hvtKind, ReadLabel(h, "TGT"), null, ACO_MissionGenerator.CAT_HVT, i);
                _unitWarship[_unitCount - 1] = h.GetComponent<ACO_Warship>();   // 보스 코어 단계면 마커를 코어 자리(MarkerAnchor)에
                if (hydraSlcms != null && Generator.Hydras != null && Generator.Hydras.Length > 0 && Generator.Hydras[0] != null && h == (UdonSharpBehaviour)Generator.Hydras[0].Warship)
                {
                    // HYDRA 대함 미사일: 목표 색은 편대장(같은 태그)을 따른다
                    for (int k = 0; k < hydraSlcms.Length; k++)
                    {
                        ACO_Slcm m = hydraSlcms[k];
                        if (m != null && m.LockMarker != null) { AddUnit(m.LockMarker.transform, m.TargetHealth, KIND_AIR, m.MarkerLabel, null, ACO_MissionGenerator.CAT_HVT, i); }
                    }
                }
                if (sub == null || h != (UdonSharpBehaviour)sub.Warship) { continue; }
                // 잠수함: SLCM(락온 마커 자리 — 날 때만 켜진다)과 소나 원 가운데. 목표 색은 잠수함(같은 태그)을 따른다
                if (sub.Slcms != null)
                {
                    for (int k = 0; k < sub.Slcms.Length; k++)
                    {
                        ACO_Slcm m = sub.Slcms[k];
                        if (m != null && m.LockMarker != null) { AddUnit(m.LockMarker.transform, m.TargetHealth, KIND_AIR, m.MarkerLabel, null, ACO_MissionGenerator.CAT_HVT, i); }
                    }
                }
                if (sub.SonarMarker != null) { AddUnit(sub.SonarMarker.transform, null, KIND_GROUND, "SONAR", null, ACO_MissionGenerator.CAT_HVT, i); }
            }
            // 함선 부위(VLS/함포/CIWS)는 각자 따로 표시된다.
            for (int i = 0; i < parts; i++)
            {
                UdonSharpBehaviour pt = Generator.GetUnitBehaviour(ACO_MissionGenerator.CAT_PART, i);
                if (pt == null) { continue; }
                ACO_FortressPart fp = pt.GetComponent<ACO_FortressPart>();
                // 공중 요새 부위, 또는 락온 마커가 적 공중 층(29)인 부위(칼리번 반사판 비행선)는 항공기 모양
                bool airPart = fp != null && fp.LockMarkers != null && fp.LockMarkers.Length > 0 && fp.LockMarkers[0] != null && fp.LockMarkers[0].layer == 29;
                int partKind = Generator.IsFortressTarget(ACO_MissionGenerator.CAT_PART, i) || airPart ? KIND_AIR : KIND_GROUND;
                AddUnit(pt.transform, pt.GetComponent<SaccTarget>(), partKind, ReadLabel(pt, "PRT"), null, ACO_MissionGenerator.CAT_PART, i);
                if (fp != null && !string.IsNullOrEmpty(fp.JammedLabel)) { _unitPart[_unitCount - 1] = fp; }
            }
            for (int i = 0; i < escorts; i++)
            {
                ACO_EscortUnit e = Generator.EscortUnits[i];
                if (e == null) { continue; }
                _unitFriendly[_unitCount] = !e.Hostile;   // 적 폭격기는 적 마커(목표면 빨강)
                int baseKind = e.MoveMode == ACO_EscortUnit.MOVE_AIR ? KIND_AIR : KIND_GROUND;
                AddUnit(e.transform, e.TargetHealth, baseKind, string.IsNullOrEmpty(e.MarkerLabel) ? (e.Hostile ? "BMR" : "VIP") : e.MarkerLabel, null, ACO_MissionGenerator.CAT_ESCORT, i);
            }
        }

        private void AddUnit(Transform t, SaccTarget health, int kind, string label, ACO_NPCFighterAI fighter, int category, int index)
        {
            _unitTransform[_unitCount] = t;
            _unitWarship[_unitCount] = null;
            _unitHealth[_unitCount] = health;
            _unitKind[_unitCount] = kind;
            _unitLabel[_unitCount] = label;
            _unitFighter[_unitCount] = fighter;
            _unitAce[_unitCount] = fighter != null ? fighter.Ace : null;
            _unitCat[_unitCount] = category;
            _unitIdx[_unitCount] = index;
            _unitCity[_unitCount] = category == ACO_MissionGenerator.CAT_GROUND ? Generator.GetCityVehicle(index) : null;
            _unitPart[_unitCount] = null;
            _unitTel[_unitCount] = null;
            _unitCount++;
        }

        /// 목표 여부: 관리자가 있으면 지금 목표 태그와 같은 유닛, 없으면 고가치 표적 전부.
        private void RefreshObjectives() { RefreshObjectiveRange(0, _unitCount); }

        /// from ≤ u < to만 갱신한다(PostLateUpdate가 ObjectiveRefreshInterval에 한 바퀴 돌도록 매 프레임 조금씩 부른다).
        private void RefreshObjectiveRange(int from, int to)
        {
            int tag = Manager != null ? Manager.GetActiveObjectiveTag() : 0;
            for (int u = from; u < to; u++) { RefreshObjectiveUnit(u, tag); }
        }

        /// 켜진 유닛 목록을 ObjectiveRefreshInterval에 한 바퀴 돌도록 이번 프레임 몫만 갱신한다.
        private void RefreshActiveObjectives()
        {
            if (_activeCount <= 0) { return; }
            int tag = Manager != null ? Manager.GetActiveObjectiveTag() : 0;
            int step = Mathf.Clamp(Mathf.CeilToInt(_activeCount * Time.deltaTime / Mathf.Max(ObjectiveRefreshInterval, 0.05f)), 1, _activeCount);
            for (int s = 0; s < step; s++)
            {
                if (_objCursor >= _activeCount) { _objCursor = 0; }
                RefreshObjectiveUnit(_activeUnit[_objCursor], tag);
                _objCursor++;
            }
        }

        /// 새로 켜진 유닛을 목록에 넣는다(배치 번호가 바뀐 직후엔 전부, 아니면 이번 프레임 몫만 훑는다).
        private void ScanUnits()
        {
            if (_unitCount <= 0 || _activeUnit == null) { return; }
            int dep = Generator != null ? Generator.GetDeployCount() : 0;
            if (dep != _idleDeploy) { _idleDeploy = dep; _idleWakeUntil = Time.time + UNIT_WAKE_WINDOW; }
            int from = 0;
            int to = _unitCount;
            if (Time.time >= _idleWakeUntil)
            {
                int step = Mathf.Clamp(Mathf.CeilToInt(_unitCount * Time.deltaTime / ACTIVE_SCAN_TIME), 1, _unitCount);
                from = _scanCursor;
                to = Mathf.Min(from + step, _unitCount);
                _scanCursor = to >= _unitCount ? 0 : to;
            }
            int tag = -1;
            for (int u = from; u < to; u++)
            {
                if (_unitListed[u]) { continue; }
                Transform t = _unitTransform[u];
                if (t == null || !t.gameObject.activeInHierarchy) { continue; }
                _unitListed[u] = true;
                _activeUnit[_activeCount] = u;
                _activeCount++;
                // 그리기 전에 목표 · 숨김 · 이름을 맞춘다(지난 미션 값으로 한 프레임 그려지지 않게)
                if (tag < 0) { tag = Manager != null ? Manager.GetActiveObjectiveTag() : 0; }
                RefreshObjectiveUnit(u, tag);
            }
        }

        private void RefreshObjectiveUnit(int u, int tag)
        {
            _unitHidden[u] = _unitCat[u] == ACO_MissionGenerator.CAT_PART && Generator.IsUnitSuppressed(_unitCat[u], _unitIdx[u]);
            // 물속의 잠수함 선체(같은 번호의 SLCM · 소나는 따로 켜지고 꺼진다)
            if (_unitCat[u] == ACO_MissionGenerator.CAT_HVT && Generator.IsHvtHidden(_unitIdx[u]) && _unitTransform[u] == Generator.HighValueTargets[_unitIdx[u]].transform) { _unitHidden[u] = true; }
            // TEL: 탄도탄이 뜨면 공중 표적으로 그린다
            if (_unitCat[u] == ACO_MissionGenerator.CAT_GROUND && Generator.IsTelUnit(_unitIdx[u]))
            {
                bool airborne = Generator.IsTelAirborne(_unitIdx[u]);
                _unitKind[u] = airborne ? KIND_AIR : KIND_GROUND;
                ACO_TelUnit tel = _unitTel[u];
                if (tel != null) { _unitLabel[u] = airborne ? tel.MissileLabel : tel.MarkerLabel; }
            }
            // 도시 차량: 식별 전에는 이름을 숨긴다(초점 · 락온 정보 줄도 ?)
            ACO_CityVehicle city = _unitCity[u];
            if (city != null) { _unitLabel[u] = city.Identified ? city.MarkerLabel : "?"; }
            // 막힘 표시 부위: 드러나기 전엔 JAMMED
            ACO_FortressPart jp = _unitPart[u];
            if (jp != null) { _unitLabel[u] = jp.GetMarkerText(); }
            if (_unitFriendly[u]) { _unitObjective[u] = false; }
            else if (Manager == null) { _unitObjective[u] = _unitCat[u] == ACO_MissionGenerator.CAT_HVT; }
            else { _unitObjective[u] = tag != 0 && Generator.GetUnitTag(_unitCat[u], _unitIdx[u]) == tag; }
        }

        private string ReadLabel(UdonSharpBehaviour unit, string fallback)
        {
            object value = unit.GetProgramVariable("MarkerLabel");
            if (value == null) { return fallback; }
            string s = (string)value;
            return string.IsNullOrEmpty(s) ? fallback : s;
        }

        private float _previewUntil;   // HUD 설정 패널에서 조정하는 동안 미션 전에도 크로스헤어를 보여 준다

        /// HUD 설정 패널(ACO_HudSettings)이 부른다: seconds 동안 미션 전에도 크로스헤어를 보여 준다.
        public void Preview(float seconds) { _previewUntil = Time.time + seconds; }

        public override void PostLateUpdate()
        {
            VRCPlayerApi local = Networking.LocalPlayer;
            if (local == null) { return; }
            VRCPlayerApi.TrackingData head = local.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
            UpdateCrosshair(head.position, head.rotation);
            if (Markers == null) { return; }

            Vector3 headPos = head.position;
            Quaternion headRot = head.rotation;
            // CIC 고글(6-286): 쓰고 UAV · 조종사 시점이 보이는 동안은 그 카메라가 머리 — 갑판에서 보이는 마커가 고글 화면에 그대로
            if (Goggles != null)
            {
                for (int g = 0; g < Goggles.Length; g++)
                {
                    if (Goggles[g] != null && Goggles[g].GetView()) { headPos = Goggles[g].GetViewPosition(); headRot = Goggles[g].GetViewRotation(); break; }
                }
            }
            _inInterior = Interior != null && Interior.Contains(headPos);
            Vector3 headFwd = headRot * Vector3.forward;
            Vector3 headUp = headRot * Vector3.up;
            _jam = Contacts != null && Contacts.JamNoiseEnabled ? Contacts.LocalJamStrength : 0f;   // ECM 노이즈(6-385)
            _jamBucket = Mathf.FloorToInt(Time.time * 10f);

            if (_inInterior)
            {
                if (!_clearedInside) { ClearForInterior(headPos, headUp); }
                return;
            }
            _clearedInside = false;

            // 켜진 유닛 목록(6-390): 새로 켜진 유닛을 찾아 넣고(넣을 때 목표 · 숨김 · 이름을 맞춘다), 목표 갱신은 켜진 유닛만 ObjectiveRefreshInterval에 한 바퀴
            if (Generator != null)
            {
                ScanUnits();
                RefreshActiveObjectives();
            }
            _dtTick = Time.time >= _dtNext;
            if (_dtTick) { _dtNext = Time.time + DIST_TEXT_INTERVAL; }

            float maxSq = MaxDistance * MaxDistance;
            float objectiveMaxSq = Mathf.Max(ObjectiveMaxDistance, MaxDistance);
            objectiveMaxSq *= objectiveMaxSq;
            float baseSize = 2f * DisplayDistance * Mathf.Tan(MarkerAngle * 0.5f * Mathf.Deg2Rad);
            float nearDist = Mathf.Max(NearDistance, 1f);
            float logRange = Mathf.Log(Mathf.Max(MaxDistance / nearDist, 1.0001f));

            // 락온 상태: 내가 조종 중이고 고른 무기에서 칸별로 읽는다.
            ACO_DFUNC_Missile weapon = FindActiveWeapon();
            _lockCross = weapon != null && weapon.CrossLockIndicator;
            ReadLockState(weapon);
            for (int h = 0; h < _hiddenCount; h++)
            {
                int f = _hiddenFrames[h];
                if (FrameRenderers != null && f < FrameRenderers.Length && FrameRenderers[f]) { FrameRenderers[f].enabled = true; }
            }
            _hiddenCount = 0;
            for (int k = 0; k < MAX_LOCKS; k++) { _lockMarker[k] = -1; _lockSize[k] = baseSize; _crewMarker[k] = -1; }
            UpdateGuided(weapon);
            _gCount = 0;
            ReadCrew();

            int used = 0;
            // 항모를 먼저(마커 풀이 꽉 차도 빠지지 않게)
            used = DrawHome(used, headPos, headUp, baseSize, objectiveMaxSq);
            int focusMarker = -1;
            int focusUnit = -1;
            float focusAngle = LookAngle;
            float focusDist = 0f;

            for (int ai = 0; ai < _activeCount && used < Markers.Length; ai++)
            {
                int u = _activeUnit[ai];
                Transform t = _unitTransform[u];
                if (t == null || !t.gameObject.activeInHierarchy)
                {
                    // 꺼졌다(풀로 돌아감) — 목록에서 빼고 마지막 것을 이 자리로
                    _unitListed[u] = false;
                    _activeCount--;
                    _activeUnit[ai] = _activeUnit[_activeCount];
                    ai--;
                    continue;
                }
                SaccTarget health = _unitHealth[u];
                if (health != null && health.Health <= 0f) { continue; }
                if (_unitHidden[u]) { continue; }

                bool objective = _unitObjective[u];
                bool friendly = _unitFriendly[u];
                // IFF 위장(6-382 8294SQ): 정체를 드러내기 전엔 아군 마커 · 아군 이름(목표 색도 숨긴다)
                ACO_AceBase ace = _unitAce[u];
                bool disguised = ace != null && ace.IsDisguised();
                if (disguised) { friendly = true; objective = false; }
                // 정체 공개 지지직(6-387): 공개 직후 잠깐 아군(위장 이름 · 파랑)과 적을 초당 약 8번 번갈아 보이며 흔들린다
                float flick = ace != null && !disguised ? ace.RevealFlicker : 0f;
                bool flickAlly = flick > 0f && (Mathf.FloorToInt(Time.time * 16f) & 1) == 0;
                if (flickAlly) { friendly = true; objective = false; }
                ACO_CityVehicle city = _unitCity[u];
                bool unknown = city != null && !city.Identified;
                bool civilian = city != null && city.Identified && !city.IsEnemy;
                if (unknown || civilian) { objective = false; }
                // 락온 중인 표적: 테두리를 락온 지점(락온 표적 오브젝트 — 마름모가 쫓는 자리)에 그린다(유닛 기준점과 달라 위에서 보면 어긋났다)
                int lockK = -1;
                for (int k = 0; k < MAX_LOCKS; k++) { if (_lockUnit[k] == u) { lockK = k; break; } }
                // 동료(다른 좌석)가 락온을 시도하는 표적(6-393): 내 락온처럼 머리 뒤 · 재밍에도 빠지지 않는다
                int crewK = -1;
                if (_crewAny) { for (int k = 0; k < MAX_LOCKS; k++) { if (_crewUnit[k] == u) { crewK = k; break; } } }
                // RIO 화면(6-442): 이 표적을 쫓는 피닉스 수 — 유도 중 표적도 락온처럼 거리 · 재밍에 빠지지 않는다(피닉스 30 km)
                int guided = 0;
                if (_guidedAny) { for (int j = 0; j < GUIDED_SLOTS; j++) { if (_guidedUnit[j] == u) { guided++; } } }
                bool keep = lockK >= 0 || crewK >= 0 || guided > 0;
                Vector3 point = t.position;
                ACO_Warship anchorShip = _unitWarship[u];
                if (anchorShip != null && anchorShip.MarkerAnchor != null) { point = anchorShip.MarkerAnchor.position; }
                if (lockK >= 0 && _lockObj[lockK] != null && _lockObj[lockK].activeInHierarchy) { point = _lockObj[lockK].transform.position; }
                Vector3 d = point - headPos;
                float sq = d.sqrMagnitude;
                // 내 락온 · 동료 락온 표적은 마커 표시 거리 밖에서도 그린다(6-415 피닉스는 30 km — 조종사가 기수 안에 붙잡아 둘 적을, RIO도 자기 락온 표적을 봐야 한다. 예전엔 10 km 밖이면 테두리가 없었다)
                if ((!keep && sq >((objective || friendly || city != null) ? objectiveMaxSq : maxSq)) || sq < 1f) { continue; }

                float dist = Mathf.Sqrt(sq);
                Vector3 dir = d / dist;
                if (!keep && Vector3.Dot(headFwd, dir) < BEHIND_DOT) { continue; }   // 머리 뒤 — 보이지 않는다
                if (flick > 0f)
                {
                    float fa = RevealJitterDegrees * Mathf.Deg2Rad * flick;
                    Vector3 fr = Vector3.Cross(headUp, dir);
                    dir = (dir + fr * ((JamHash(u, 5) - 0.5f) * 2f * fa) + headUp * ((JamHash(u, 6) - 0.5f) * 2f * fa)).normalized;
                }
                if (_jam > 0f)
                {
                    // ECM 노이즈(6-385): 0.1초마다 유닛별로 살짝 흔들리고 가끔 끊긴다(락온 중인 표적은 끊기지 않는다)
                    if (!keep && JamHash(u, 3) < _jam * JamDropChance) { continue; }
                    float a = JamJitterDegrees * Mathf.Deg2Rad * _jam;
                    Vector3 right = Vector3.Cross(headUp, dir);
                    dir = (dir + right * ((JamHash(u, 1) - 0.5f) * 2f * a) + headUp * ((JamHash(u, 2) - 0.5f) * 2f * a)).normalized;
                }
                int kind = _unitKind[u];
                if (friendly) { kind = kind == KIND_AIR ? KIND_FRIENDLY_AIR : KIND_FRIENDLY_GROUND; }
                else if (unknown) { kind = KIND_UNKNOWN; }
                else if (civilian) { kind = KIND_CIVILIAN; }
                else if (objective) { kind = kind == KIND_AIR ? KIND_OBJECTIVE_AIR : KIND_OBJECTIVE; }

                Transform m = Markers[used];
                if (!_markerOn[used]) { m.gameObject.SetActive(true); _markerOn[used] = true; }
                // 락온 중인 표적은 다른 마커보다 조금 앞(LockedFrameNear)에 — 겹친 마커와 그리는 순서가 깜빡이지 않게(크기는 같은 비율로 줄여 화면 크기는 그대로)
                float near = lockK >= 0 ? LockedFrameNear : (objective ? ObjectiveFrameNear : 1f);
                m.SetPositionAndRotation(headPos + dir * (DisplayDistance * near), Quaternion.LookRotation(dir, headUp));
                // 원근감: NearDistance까지 1배, MaxDistance에서 FarScale배, 사이는 log(거리)에 비례.
                float farT = dist <= nearDist ? 0f : Mathf.Clamp01(Mathf.Log(dist / nearDist) / logRange);
                float size = baseSize * Mathf.Lerp(1f, FarScale, farT);
                if (kind >= KIND_OBJECTIVE) { size *= ObjectiveScale; }
                float shown = size * near;
                m.localScale = new Vector3(shown, shown, shown);

                if (_markerKind[used] != kind) { SetMarkerKind(used, kind); }
                // 아군 위 이름은 유닛마다 다를 수 있다.
                if (friendly) { SetTopText(used, disguised ? ace.GetAceName() : (flickAlly ? ace.GetDisguiseName() : _unitLabel[u])); }

                if (lockK >= 0)
                {
                    _lockMarker[lockK] = used;
                    _lockDist[lockK] = dist;
                    _lockSize[lockK] = size;
                    StyleLockMarker(used, lockK);
                }
                _guidedFor[used] = guided;
                if (guided > 0 && _gCount < GUIDED_SLOTS) { _gMarker[_gCount] = used; _gUnit[_gCount] = u; _gCount++; }
                if (crewK >= 0)
                {
                    _crewMarker[crewK] = used;
                    _crewDir[crewK] = dir;
                    _crewSize[crewK] = size;
                }

                float angle = Vector3.Angle(headFwd, dir);
                if (angle < focusAngle)
                {
                    focusAngle = angle;
                    focusMarker = used;
                    focusUnit = u;
                    focusDist = dist;
                }
                used++;
            }

            // 아군기: 다른 플레이어가 탄 참가자 기체 — 파란 테두리 + WINGMAN 칸 번호(목표처럼 멀리서도 보인다)
            if (ShowWingmen && Flow != null && Flow.Aircraft != null)
            {
                for (int k = 0; k < Flow.Aircraft.Length && used < Markers.Length; k++)
                {
                    SaccEntity e = Flow.Aircraft[k];
                    if (!e || !e.Occupied || e.Piloting || e.dead || !e.gameObject.activeInHierarchy) { continue; }
                    Vector3 d = e.transform.position - headPos;
                    float sq = d.sqrMagnitude;
                    if (sq > objectiveMaxSq || sq < 1f) { continue; }
                    float dist = Mathf.Sqrt(sq);
                    Vector3 dir = d / dist;
                    Transform m = Markers[used];
                    if (!_markerOn[used]) { m.gameObject.SetActive(true); _markerOn[used] = true; }
                    m.SetPositionAndRotation(headPos + dir * DisplayDistance, Quaternion.LookRotation(dir, headUp));
                    float farT = dist <= nearDist ? 0f : Mathf.Clamp01(Mathf.Log(dist / nearDist) / logRange);
                    float size = baseSize * Mathf.Lerp(1f, FarScale, farT);
                    m.localScale = new Vector3(size, size, size);
                    if (_markerKind[used] != KIND_FRIENDLY_AIR) { SetMarkerKind(used, KIND_FRIENDLY_AIR); }
                    // 조종사의 TAC 네임(콜사인 — 중복이면 뒤에 숫자), 없으면 WINGMAN 칸 번호
                    string tac = TacNames != null ? TacNames.GetLabel(Networking.GetOwner(e.gameObject)) : "";
                    SetTopText(used, tac.Length > 0 ? tac : WingmanLabel + (k + 1));
                    used++;
                }
            }

            // 지원 유닛: 나와 있는 폭격기·급유 드론·가디언 드론 — 아군 테두리 + 이름
            if (ShowSupport && Support != null)
            {
                float minSq = SupportMinDistance * SupportMinDistance;
                Transform[] bombers = Support.Bombers;
                if (bombers != null)
                {
                    for (int k = 0; k < bombers.Length && used < Markers.Length; k++)
                    {
                        if (bombers[k] && bombers[k].gameObject.activeInHierarchy) { used = DrawSupport(used, bombers[k].position, SupportBomberLabel, headPos, headUp, baseSize, nearDist, logRange, objectiveMaxSq, minSq); }
                    }
                }
                ACO_TankerDrone[] drones = Support.Drones;
                if (drones != null)
                {
                    for (int k = 0; k < drones.Length && used < Markers.Length; k++)
                    {
                        if (drones[k] && drones[k].gameObject.activeInHierarchy) { used = DrawSupport(used, drones[k].transform.position, SupportTankerLabel, headPos, headUp, baseSize, nearDist, logRange, objectiveMaxSq, minSq); }
                    }
                }
                ACO_AAGunSite[] guardians = Support.Guardians;
                if (guardians != null)
                {
                    for (int k = 0; k < guardians.Length && used < Markers.Length; k++)
                    {
                        if (guardians[k] && guardians[k].gameObject.activeInHierarchy) { used = DrawSupport(used, guardians[k].transform.position, SupportGuardianLabel, headPos, headUp, baseSize, nearDist, logRange, objectiveMaxSq, minSq); }
                    }
                }
                ACO_Wingman[] wingmen = Support.Wingmen;   // 아군 편대(6-273)
                if (wingmen != null)
                {
                    for (int k = 0; k < wingmen.Length && used < Markers.Length; k++)
                    {
                        ACO_Wingman w = wingmen[k];
                        if (w && w.gameObject.activeInHierarchy && !w.IsDead()) { used = DrawSupport(used, w.transform.position, SupportWingmanLabel, headPos, headUp, baseSize, nearDist, logRange, objectiveMaxSq, minSq); }
                    }
                }
                // CIC 정찰 UAV(6-275): 아군 테두리 + 이름
                if (Cic != null && Cic.IsDroneActive() && used < Markers.Length) { used = DrawSupport(used, Cic.GetDronePosition(), CicUavLabel, headPos, headUp, baseSize, nearDist, logRange, objectiveMaxSq, minSq); }
                // CIC 순항미사일(6-276): 아군 테두리 + 이름(나는 동안)
                ACO_CicStrike strike = Cic != null ? Cic.Strike : null;
                if (strike != null)
                {
                    int cn = strike.GetMissileCount();
                    for (int k = 0; k < cn && used < Markers.Length; k++)
                    {
                        if (strike.IsMissileFlying(k)) { used = DrawSupport(used, strike.GetMissilePosition(k), CicLacmLabel, headPos, headUp, baseSize, nearDist, logRange, objectiveMaxSq, minSq); }
                    }
                }
            }

            // CIC 도구(6-275): 웨이포인트 · 지역 편대 구역 — 거리 제한 없이(공역 어디든)
            if (Cic != null && used < Markers.Length && Cic.IsWaypointActive())
            {
                used = DrawPoint(used, Cic.GetWaypoint() + Vector3.up * 30f, KIND_DESTINATION, CicWaypointLabel, ObjectiveScale, headPos, headUp, baseSize);
            }
            if (Support != null && used < Markers.Length && Support.GetCicFlight() >= 0)
            {
                used = DrawPoint(used, Support.GetCicCenter(), KIND_WAYPOINT, CicAreaLabel, WaypointScale, headPos, headUp, baseSize);
            }
            // 교전 공역(6-333 브레이킹 포인트)
            if (Manager != null && used < Markers.Length)
            {
                ACO_PhaseModule zm = Manager.GetActiveModule();
                if (zm != null && zm.HasZone()) { used = DrawPoint(used, zm.GetZoneCenter(), KIND_WAYPOINT, ZoneLabel, WaypointScale, headPos, headUp, baseSize); }
            }

            // 호위 항로: 남은 경유점 + 목적지
            if (ShowEscortRoute && Manager != null)
            {
                _routeTimer -= Time.deltaTime;
                if (_routeTimer <= 0f)
                {
                    _routeTimer = ObjectiveRefreshInterval;
                    _routeUnit = Manager.GetRouteEscort();
                }
                if (_routeUnit != null && _routeUnit.gameObject.activeInHierarchy)
                {
                    used = DrawRoute(used, headPos, headUp, baseSize, objectiveMaxSq);
                }
            }

            // 이번 프레임에 안 쓴 마커는 끈다.
            for (int i = used; i < _usedLastFrame; i++)
            {
                if (_markerOn[i]) { Markers[i].gameObject.SetActive(false); _markerOn[i] = false; }
            }
            _usedLastFrame = used;

            // 이름표(종류·거리·체력)는 락온 대상에 고정한다. 주 표적(첫 칸)이 체력 바를 갖고, 나머지 락온 표적엔 이름표만.
            // 락온 중에도 크로스헤어(시선 정면)에 있는 유닛엔 이름표를 띄운다(사용자 "식별하기 쉽게") — 체력 바는 주 표적에.
            int crossMarker = focusMarker;
            int crossUnit = focusUnit;
            float crossDist = focusDist;
            int primary = -1;
            for (int k = 0; k < MAX_LOCKS; k++) { if (_lockMarker[k] >= 0) { primary = k; break; } }
            if (primary >= 0)
            {
                focusMarker = _lockMarker[primary];
                focusUnit = _lockUnit[primary];
                focusDist = _lockDist[primary];
            }
            for (int i = 0; i < _infoUnitFor.Length; i++) { _infoUnitFor[i] = -1; }
            if (focusMarker >= 0 && focusMarker < _infoUnitFor.Length) { _infoUnitFor[focusMarker] = focusUnit; _infoDistFor[focusMarker] = focusDist; }
            for (int k = 0; k < MAX_LOCKS; k++)
            {
                int m = _lockMarker[k];
                if (m < 0 || m >= _infoUnitFor.Length) { continue; }
                _infoUnitFor[m] = _lockUnit[k];
                _infoDistFor[m] = _lockDist[k];
            }
            if (crossMarker >= 0 && crossMarker < _infoUnitFor.Length && _infoUnitFor[crossMarker] < 0) { _infoUnitFor[crossMarker] = crossUnit; _infoDistFor[crossMarker] = crossDist; }
            // RIO 화면(6-442): 이름표가 없는 유도 중 표적엔 짧은 글자(PHX×N)만 — 거리 -1이 짧은 글자 표시
            for (int j = 0; j < _gCount; j++)
            {
                int gm = _gMarker[j];
                if (gm < _infoUnitFor.Length && _infoUnitFor[gm] < 0) { _infoUnitFor[gm] = _gUnit[j]; _infoDistFor[gm] = -1f; }
            }
            UpdateInfo(focusMarker, focusUnit);
            UpdateDiamonds(headPos, headUp);
            UpdateCrew(headPos, headUp);
        }

        /// 지원 유닛 하나: 아군기처럼 파란 사각 테두리 + 이름(같은 화면 크기, 원근 축소). 그렸으면 used + 1.
        private int DrawSupport(int used, Vector3 pos, string label, Vector3 headPos, Vector3 headUp, float baseSize, float nearDist, float logRange, float maxSq, float minSq)
        {
            Vector3 d = pos - headPos;
            float sq = d.sqrMagnitude;
            if (sq > maxSq || sq < minSq || sq < 1f) { return used; }
            float dist = Mathf.Sqrt(sq);
            Vector3 dir = d / dist;
            Transform m = Markers[used];
            if (!_markerOn[used]) { m.gameObject.SetActive(true); _markerOn[used] = true; }
            m.SetPositionAndRotation(headPos + dir * DisplayDistance, Quaternion.LookRotation(dir, headUp));
            float farT = dist <= nearDist ? 0f : Mathf.Clamp01(Mathf.Log(dist / nearDist) / logRange);
            float size = baseSize * Mathf.Lerp(1f, FarScale, farT);
            m.localScale = new Vector3(size, size, size);
            if (_markerKind[used] != KIND_FRIENDLY_AIR) { SetMarkerKind(used, KIND_FRIENDLY_AIR); }
            SetTopText(used, label);
            return used + 1;
        }

        /// 격실에 들어온 순간 한 번: 켜진 마커, 이름표, 락온 표시를 모두 끈다. 나가면 다음 프레임에 다시 그린다.
        private void ClearForInterior(Vector3 headPos, Vector3 headUp)
        {
            _clearedInside = true;
            for (int i = 0; i < _usedLastFrame; i++)
            {
                if (_markerOn[i]) { Markers[i].gameObject.SetActive(false); _markerOn[i] = false; }
            }
            _usedLastFrame = 0;
            ReadLockState(null);
            for (int k = 0; k < MAX_LOCKS; k++) { _lockMarker[k] = -1; }
            for (int i = 0; i < _infoUnitFor.Length; i++) { _infoUnitFor[i] = -1; }
            UpdateInfo(-1, -1);
            UpdateDiamonds(headPos, headUp);
            for (int k = 0; k < MAX_LOCKS; k++) { _crewMarker[k] = -1; }
            UpdateCrew(headPos, headUp);
        }

        /// 동료 락온(6-393): 지금 탄 기체를 찾아(CREW_RESCAN마다) 내 락온 칸 코드를 넘기고(보낼지는 기체 쪽이 정한다), 동료 것을 읽는다.
        private bool _crewReady;
        private bool _crewGroupsOk;
        private void ReadCrew()
        {
            if (!_crewReady)
            {
                _crewReady = true;
                // 배열 null 비교 · 복사는 길이만큼 비싸 처음 한 번만(6-390 교훈)
                int n = WeaponVehicleUpgrades != null ? WeaponVehicleUpgrades.Length : 0;
                _crewGroupsOk = n > 0 && n == _weaponGroups;
            }
            if (!_crewGroupsOk) { return; }
            if (Time.time >= _crewScanAt)
            {
                _crewScanAt = Time.time + CREW_RESCAN;
                _crewUp = null;
                for (int g = 0; g < _weaponGroups; g++)
                {
                    SaccEntity v = WeaponVehicles[g];
                    if (v != null && v.InVehicle) { _crewUp = WeaponVehicleUpgrades[g]; break; }
                }
            }
            if (_crewUp == null)
            {
                if (_crewAny) { _crewAny = false; for (int k = 0; k < MAX_LOCKS; k++) { _crewUnit[k] = -1; } }
                return;
            }
            // 보내기: 칸 = 유닛 + 1(못 찾은 표적은 0), 락온되면 위 비트
            for (int k = 0; k < MAX_LOCKS; k++)
            {
                int unit = _lockObj[k] != null ? _lockUnit[k] : -1;
                _crewOut[k] = unit >= 0 && unit < ACO_VehicleUpgrades.CREW_UNIT_MASK ? (unit + 1) | (_lockLocked[k] ? ACO_VehicleUpgrades.CREW_LOCKED : 0) : 0;
            }
            // RIO 피닉스(6-415): 중간유도 중인 미사일의 표적도 뒤 칸에 '락온'으로 싣는다 — RIO가 락온을 다른 적으로 옮긴 뒤에도 조종사가 붙잡아 둘 적을 본다.
            // 같은 적이 이미 앞 칸에 있으면(락온 중 · 다른 미사일) 그 칸을 락온으로 켜고 이 칸은 비운다(테두리 하나)
            if (_guidedOn)
            {
                for (int j = 0; j < GUIDED_SLOTS; j++)
                {
                    int gu = _guidedMid[j] ? _guidedUnit[j] : -1;
                    if (gu < 0 || gu >= ACO_VehicleUpgrades.CREW_UNIT_MASK) { continue; }
                    bool dup = false;
                    for (int k = 0; k < MAX_LOCKS; k++)
                    {
                        if ((_crewOut[k] & ACO_VehicleUpgrades.CREW_UNIT_MASK) == gu + 1) { _crewOut[k] |= ACO_VehicleUpgrades.CREW_LOCKED; dup = true; break; }
                    }
                    if (!dup) { _crewOut[MAX_LOCKS - 1 - j] = (gu + 1) | ACO_VehicleUpgrades.CREW_LOCKED; }
                }
            }
            _crewUp.CrewPublish(_crewOut);
            // 받기
            bool any = _crewUp.HasCrewLocks();
            if (any)
            {
                int[] codes = _crewUp.GetCrewCodes();
                for (int k = 0; k < MAX_LOCKS; k++)
                {
                    int c = codes[k];
                    int unit = (c & ACO_VehicleUpgrades.CREW_UNIT_MASK) - 1;
                    _crewUnit[k] = unit >= 0 && unit < _unitCount ? unit : -1;
                    _crewLocked[k] = (c & ACO_VehicleUpgrades.CREW_LOCKED) != 0;
                }
                string text = _crewUp.CrewFromPilot() ? CrewPilotLabel : (_crewUp.CrewPhoenix() ? CrewPhoenixLabel : CrewWsoLabel);
                if (text != _crewText)
                {
                    _crewText = text;
                    for (int k = 0; k < MAX_LOCKS; k++) { if (CrewLabels != null && k < CrewLabels.Length && CrewLabels[k]) { CrewLabels[k].text = text; } }
                }
            }
            else if (_crewAny) { for (int k = 0; k < MAX_LOCKS; k++) { _crewUnit[k] = -1; } }
            _crewAny = any;
        }

        /// RIO 피닉스 유도 표적(6-415 동료 락온 · 6-442 RIO 화면 수): 내 활성 무기가 피닉스(RadarDesignate — RIO만 고른 상태)일 때만.
        /// 막 켜지면 바로, 그 뒤엔 CREW_RESCAN마다 비행 기록을 다시 읽는다.
        private void UpdateGuided(ACO_DFUNC_Missile w)
        {
            if (w == null || !w.RadarDesignate)
            {
                _guidedOn = false;
                _guidedAny = false;
                return;
            }
            if (!_guidedOn || Time.time >= _guidedScanAt) { _guidedScanAt = Time.time + CREW_RESCAN; ScanGuided(w); }
            _guidedOn = true;
        }

        /// 피닉스가 쫓는 표적 유닛(표적이 바뀔 때만 유닛을 다시 찾는다). 중간유도 · ACTIVE를 넣고, LOST · 끝난 미사일은 뺀다.
        /// 조종사에게 보내는 것(ReadCrew)은 중간유도만(_guidedMid) — 예전 그대로.
        private void ScanGuided(ACO_DFUNC_Missile w)
        {
            _guidedAny = false;
            for (int j = 0; j < GUIDED_SLOTS; j++)
            {
                ACO_Missile m = w.GetFlight(j);
                int st = m != null ? m.GetPhoenixState() : 3;
                Transform tt = st == 0 || st == 1 ? m.GetTargetTransform() : null;
                _guidedMid[j] = st == 0;
                if (tt != _guidedTarget[j])
                {
                    _guidedTarget[j] = tt;
                    _guidedUnit[j] = tt != null ? FindUnitOf(tt.gameObject) : -1;
                }
                if (_guidedUnit[j] >= 0) { _guidedAny = true; }
            }
        }

        /// 동료 락온 테두리: 그 표적 마커와 같은 방향 · CrewFrameScale배 크기, 시도 중엔 깜빡이고(렌더러만 껐다 켠다) 락온되면 켜진 채로.
        private void UpdateCrew(Vector3 headPos, Vector3 headUp)
        {
            if (CrewFrames == null) { return; }
            int n = Mathf.Min(CrewFrames.Length, MAX_LOCKS);
            bool blinkOn = Mathf.FloorToInt(Time.time * CrewBlinkRate * 2f) % 2 == 0;
            for (int k = 0; k < n; k++)
            {
                Transform f = CrewFrames[k];
                bool show = f != null && _crewMarker[k] >= 0;
                if (show != _crewOn[k])
                {
                    _crewOn[k] = show;
                    if (f != null) { f.gameObject.SetActive(show); }
                }
                if (!show) { continue; }
                Vector3 dir = _crewDir[k];
                float near = CrewFrameNear;
                f.SetPositionAndRotation(headPos + dir * (DisplayDistance * near), Quaternion.LookRotation(dir, headUp));
                float sc = _crewSize[k] * CrewFrameScale * near;
                f.localScale = new Vector3(sc, sc, sc);
                bool visible = _crewLocked[k] || blinkOn;
                if (visible != _crewShown[k])
                {
                    _crewShown[k] = visible;
                    if (CrewFrameRenderers != null && k < CrewFrameRenderers.Length && CrewFrameRenderers[k]) { CrewFrameRenderers[k].enabled = visible; }
                    if (CrewLabelRenderers != null && k < CrewLabelRenderers.Length && CrewLabelRenderers[k]) { CrewLabelRenderers[k].enabled = visible; }
                }
            }
        }

        /// 무기의 락온 칸들을 읽어 칸별 표시 상태를 맞춘다. 칸의 표적이 바뀌면 깜빡임을 다시 시작하고 마름모를 새로 출발시킨다.
        private void ReadLockState(ACO_DFUNC_Missile weapon)
        {
            int count = weapon != null ? Mathf.Min(weapon.GetLockSlotCount(), MAX_LOCKS) : 0;
            for (int k = 0; k < MAX_LOCKS; k++)
            {
                GameObject obj = k < count ? weapon.GetLockObject(k) : null;
                float progress = obj != null ? weapon.GetLockProgressAt(k) : 0f;
                bool locked = obj != null && weapon.IsLockedAt(k);
                if (!_lockStateReady || obj != _lockObj[k])
                {
                    _lockObj[k] = obj;
                    _lockUnit[k] = FindUnitOf(obj);
                    _blinkStart[k] = Time.time;
                    _diamondArmed[k] = false;
                }
                _lockProgress[k] = progress;
                _lockLocked[k] = locked;

                if (obj == null || (progress <= 0f && !locked)) { _diamondArmed[k] = false; }
                else if (!_diamondArmed[k])
                {
                    // 조준을 새로 시작할 때마다 다른 방향에서 다가온다.
                    _diamondArmed[k] = true;
                    float a = Random.Range(0f, Mathf.PI * 2f);
                    _diamondFrom[k] = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                }
            }
            _lockStateReady = true;
        }

        /// 내가 조종 중이고 고른 무기(락온 표시를 그릴 것). 지난번 것이 아직 켜져 있으면 그것(대부분 프레임은 한 번 묻고 끝),
        /// 아니면 내가 탄 기체(뒷자리 포함)의 무기만 찾는다 — 못 찾으면 WEAPON_RESCAN마다만 다시(2026-12-01: 예전엔 매 프레임 씬의 무기 전부를 물었다).
        private ACO_DFUNC_Missile FindActiveWeapon()
        {
            if (_activeWeapon != null && _activeWeapon.IsHudActive()) { return _activeWeapon; }
            _activeWeapon = null;
            if (!_weaponsReady)
            {
                _weaponsReady = true;
                _weaponTotal = Weapons != null ? Weapons.Length : 0;   // 배열 null 비교는 길이만큼 비싸 처음 한 번만
                int g = WeaponVehicles != null ? WeaponVehicles.Length : 0;
                _weaponGroups = WeaponStart != null && WeaponCount != null && WeaponStart.Length == g && WeaponCount.Length == g ? g : 0;
                // 묶음이 무기 목록과 맞는가(범위 · 합) — 안 맞으면(부분 되돌림 · 손상) 예전처럼 전부 찾는다
                int sum = 0;
                for (int k = 0; k < _weaponGroups; k++)
                {
                    if (WeaponStart[k] < 0 || WeaponCount[k] < 0 || WeaponStart[k] + WeaponCount[k] > _weaponTotal) { _weaponGroups = 0; break; }
                    sum += WeaponCount[k];
                }
                if (_weaponGroups > 0 && sum != _weaponTotal) { _weaponGroups = 0; }
            }
            if (_weaponTotal == 0 || Time.time < _weaponScanAt) { return null; }
            _weaponScanAt = Time.time + WEAPON_RESCAN;
            if (_weaponGroups == 0)
            {
                // 예전 Bake(묶음 없음): 전부
                for (int i = 0; i < _weaponTotal; i++)
                {
                    ACO_DFUNC_Missile w = Weapons[i];
                    if (w != null && w.IsHudActive()) { _activeWeapon = w; return w; }
                }
                return null;
            }
            for (int g = 0; g < _weaponGroups; g++)
            {
                SaccEntity v = WeaponVehicles[g];
                if (v == null || !v.InVehicle) { continue; }
                int end = Mathf.Min(WeaponStart[g] + WeaponCount[g], _weaponTotal);
                for (int i = WeaponStart[g]; i < end; i++)
                {
                    ACO_DFUNC_Missile w = Weapons[i];
                    if (w != null && w.IsHudActive()) { _activeWeapon = w; return w; }
                }
                // 탄 기체는 보통 하나지만, 다른 기체의 탑승 표시가 잘못 남았을 수 있어 나머지도 본다
            }
            return null;
        }

        /// 락온 마커가 속한 유닛 번호. 표적이 바뀔 때만 찾는다. 부위는 함선·요새의 자식이기도 하므로 가장 가까운 조상을 고른다 —
        /// 안 그러면 본체 마커가 락온한 부위 자리로 옮겨 가고 부위 마커는 락온 표시가 안 된다.
        private int FindUnitOf(GameObject marker)
        {
            if (marker == null) { return -1; }
            Transform t = marker.transform;
            int best = -1;
            Transform bestRoot = null;
            for (int u = 0; u < _unitCount; u++)
            {
                Transform root = _unitTransform[u];
                if (root == null || !t.IsChildOf(root)) { continue; }
                if (bestRoot == null || root.IsChildOf(bestRoot))
                {
                    best = u;
                    bestRoot = root;
                }
            }
            return best;
        }

        /// 락온 대상 테두리: 락온을 시도하는 동안 일정한 속도로 깜빡이고, 락온되면 빨간색으로 켜진다. k = 락온 칸.
        private void StyleLockMarker(int i, int k)
        {
            bool locked = _lockLocked[k];
            if (FrameRenderers == null || i >= FrameRenderers.Length || !FrameRenderers[i]) { return; }
            MeshRenderer r = FrameRenderers[i];
            if (locked)
            {
                if (LockedMaterial != null)
                {
                    r.sharedMaterial = LockedMaterial;
                    _markerKind[i] = -1; // 락온이 풀리거나 다른 유닛이 이 마커를 쓰면 원래 머티리얼로 되돌린다
                }
                return;
            }

            // 표적이 잡힌 순간부터 켜진 상태로 시작해 반 주기마다 꺼졌다 켜진다.
            float t = Time.time - _blinkStart[k];
            if (Mathf.FloorToInt(t * LockBlinkRate * 2f) % 2 == 1 && _hiddenCount < MAX_LOCKS)
            {
                r.enabled = false;
                _hiddenFrames[_hiddenCount] = i;
                _hiddenCount++;
            }
        }

        // 락온 표시 모양: 고른 무기가 특수무장이면 십자, 아니면 마름모(사각 테두리를 45° 돌린 것).
        private bool _lockCross;
        private bool _shapeCross;
        private Mesh _diamondMesh;
        private MeshFilter[] _lockFilters;

        private void SetLockShape(bool cross)
        {
            if (_lockFilters == null)
            {
                _lockFilters = new MeshFilter[LockDiamonds.Length];
                for (int k = 0; k < LockDiamonds.Length; k++)
                {
                    if (LockDiamonds[k]) { _lockFilters[k] = LockDiamonds[k].GetComponent<MeshFilter>(); }
                    if (_diamondMesh == null && _lockFilters[k]) { _diamondMesh = _lockFilters[k].sharedMesh; }
                }
            }
            if (cross == _shapeCross) { return; }
            _shapeCross = cross;
            Mesh mesh = cross ? LockCrossMesh : _diamondMesh;
            for (int k = 0; k < _lockFilters.Length; k++) { if (_lockFilters[k]) { _lockFilters[k].sharedMesh = mesh; } }
        }

        /// 락온 진행 마름모(칸별, 특수무장은 십자): 진행도만큼 출발점에서 표적 중심으로 다가오고, 락온되면 테두리에 겹쳐 빨갛게.
        private void UpdateDiamonds(Vector3 headPos, Vector3 headUp)
        {
            if (LockDiamonds == null) { return; }
            SetLockShape(_lockCross && LockCrossMesh != null);
            float baseSize = 2f * DisplayDistance * Mathf.Tan(MarkerAngle * 0.5f * Mathf.Deg2Rad);
            for (int k = 0; k < MAX_LOCKS; k++)
            {
                Transform diamond = k < LockDiamonds.Length ? LockDiamonds[k] : null;
                GameObject obj = _lockObj[k];
                bool show = diamond != null && obj != null && obj.activeInHierarchy && _diamondArmed[k];
                Vector3 d = show ? obj.transform.position - headPos : Vector3.zero;
                if (show && d.sqrMagnitude < 1f) { show = false; }
                bool wasOn = _diamondOn[k];
                if (wasOn != show)
                {
                    _diamondOn[k] = show;
                    if (diamond != null) { diamond.gameObject.SetActive(show); }
                }
                if (!show) { continue; }

                // 화면 밖이라 마커가 없으면 기본 크기로 그린다.
                float size = _lockMarker[k] >= 0 ? _lockSize[k] : baseSize;
                bool locked = _lockLocked[k];
                Vector3 dir = d.normalized;
                Quaternion rot = Quaternion.LookRotation(dir, headUp);
                // 빨리 다가오다 천천히 붙는다(조준 막바지에 겹쳐지는 순간이 잘 보이게).
                float p = locked ? 1f : Mathf.Clamp01(_lockProgress[k]);
                float remain = (1f - p) * (1f - p);
                Vector2 from = _diamondFrom[k];
                // 락온 테두리보다도 앞(LockMarkNear) — 테두리·다른 마커와 겹쳐도 늘 위에. 거리·출발 거리·크기를 같은 비율로 줄여 화면에선 그대로
                float near = LockMarkNear;
                Vector3 offset = rot * new Vector3(from.x, from.y, 0f) * (size * DiamondStartDistance * remain * near);
                diamond.SetPositionAndRotation(headPos + dir * (DisplayDistance * near) + offset, _shapeCross ? rot : rot * Quaternion.Euler(0f, 0f, 45f));
                float sc = size * (_shapeCross ? CrossScale : DiamondScale) * near;
                diamond.localScale = new Vector3(sc, sc, sc);

                if (_diamondLockedLook[k] != locked || !wasOn)
                {
                    _diamondLockedLook[k] = locked;
                    MeshRenderer r = LockDiamondRenderers != null && k < LockDiamondRenderers.Length ? LockDiamondRenderers[k] : null;
                    Material m = locked ? LockedMaterial : LockingMaterial;
                    if (r != null && m != null) { r.sharedMaterial = m; }
                }
            }
        }

        /// 항모(고정 위치): 아군 색 마름모 + "CVN 12.3km". HomeMinDistance 안 · 공역 밖이면 그리지 않는다. 그렸으면 used + 1.
        private int DrawHome(int used, Vector3 headPos, Vector3 headUp, float baseSize, float maxSq)
        {
            if (HomeBase == null || Markers == null || used >= Markers.Length) { return used; }
            Vector3 d = HomeBase.position + Vector3.up * HomeHeight - headPos;
            float sq = d.sqrMagnitude;
            if (sq > maxSq || sq < HomeMinDistance * HomeMinDistance) { return used; }
            float dist = Mathf.Sqrt(sq);
            Vector3 dir = d / dist;
            Transform m = Markers[used];
            if (!_markerOn[used]) { m.gameObject.SetActive(true); _markerOn[used] = true; }
            m.SetPositionAndRotation(headPos + dir * DisplayDistance, Quaternion.LookRotation(dir, headUp));
            float size = baseSize * ObjectiveScale;
            m.localScale = new Vector3(size, size, size);
            if (_markerKind[used] != KIND_HOME) { SetMarkerKind(used, KIND_HOME); }
            SetTopText(used, DistText(HomeLabel, dist));
            return used + 1;
        }

        /// 호위 대상이 아직 지나지 않은 경유점(마름모, WP n)과 목적지(큰 마름모, DEST + 거리)를 마커 풀 used부터 놓는다. 반환: 다음 빈 마커.
        private int DrawRoute(int used, Vector3 headPos, Vector3 headUp, float baseSize, float maxSq)
        {
            int n = _routeUnit.GetWaypointCount();
            if (n < 2) { return used; }
            float travelled = _routeUnit.GetDistanceTravelled();
            Vector3 dest = _routeUnit.GetWaypoint(n - 1);
            float gapSq = WaypointMinGap * WaypointMinGap;
            for (int k = 1; k < n && used < Markers.Length; k++)
            {
                bool isDest = k == n - 1;
                if (!isDest && _routeUnit.GetWaypointDistance(k) <= travelled) { continue; } // 지난 경유점
                Vector3 p = _routeUnit.GetWaypoint(k);
                if (!isDest && (p - dest).sqrMagnitude < gapSq) { continue; }
                Vector3 d = p - headPos;
                float sq = d.sqrMagnitude;
                if (sq > maxSq || sq < 1f) { continue; }
                float dist = Mathf.Sqrt(sq);
                Vector3 dir = d / dist;
                int kind = isDest ? KIND_DESTINATION : KIND_WAYPOINT;

                Transform m = Markers[used];
                if (!_markerOn[used]) { m.gameObject.SetActive(true); _markerOn[used] = true; }
                // 마름모는 테두리 메시만 45° 돌린다(SetMarkerKind) — 글자는 그대로 위에
                m.SetPositionAndRotation(headPos + dir * DisplayDistance, Quaternion.LookRotation(dir, headUp));
                float size = baseSize * (isDest ? ObjectiveScale : WaypointScale);
                m.localScale = new Vector3(size, size, size);
                if (_markerKind[used] != kind) { SetMarkerKind(used, kind); }
                SetTopText(used, isDest ? DistText("DEST", dist) : "WP" + k);
                used++;
            }
            return used;
        }

        /// 한 점(마름모 + 이름 + 거리)을 마커 풀 used에 놓는다. 반환: 다음 빈 마커.
        private int DrawPoint(int used, Vector3 p, int kind, string label, float scale, Vector3 headPos, Vector3 headUp, float baseSize)
        {
            Vector3 d = p - headPos;
            float sq = d.sqrMagnitude;
            if (sq < 1f) { return used; }
            float dist = Mathf.Sqrt(sq);
            Vector3 dir = d / dist;
            Transform m = Markers[used];
            if (!_markerOn[used]) { m.gameObject.SetActive(true); _markerOn[used] = true; }
            m.SetPositionAndRotation(headPos + dir * DisplayDistance, Quaternion.LookRotation(dir, headUp));
            float size = baseSize * scale;
            m.localScale = new Vector3(size, size, size);
            if (_markerKind[used] != kind) { SetMarkerKind(used, kind); }
            SetTopText(used, DistText(label, dist));
            return used + 1;
        }

        /// 마커 위 글자(TGT/아군 이름/항로) — 바뀔 때만 TMP에 넣는다.
        /// "이름 거리" 글자 — DIST_TEXT_INTERVAL마다만 다시 만든다(거리가 매 프레임 바뀌어 TMP가 매 프레임 다시 그려졌다). 이름별로 기억(최대 8개).
        private string DistText(string label, float dist)
        {
            int slot = -1;
            for (int i = 0; i < _dtKey.Length; i++) { if (_dtKey[i] == label) { slot = i; break; } }
            if (slot < 0)
            {
                for (int i = 0; i < _dtKey.Length; i++) { if (_dtKey[i] == null) { slot = i; _dtKey[i] = label; _dtText[i] = null; break; } }
            }
            if (slot < 0) { return label + " " + FormatDistance(dist); }
            if (_dtTick || _dtText[slot] == null) { _dtText[slot] = label + " " + FormatDistance(dist); }
            return _dtText[slot];
        }

        private void SetTopText(int i, string text)
        {
            if (TgtLabels == null || i >= TgtLabels.Length || !TgtLabels[i]) { return; }
            if (_markerText[i] == text) { return; }
            _markerText[i] = text;
            TgtLabels[i].text = text;
        }

        /// 마커 모양/색/TGT 표시를 종류에 맞게 바꾼다(종류가 바뀔 때만).
        private bool _tintInit;
        private Color _airBase;
        private Color _groundBase;
        private Color _infoBase;
        private Material _crossMat;
        private Color _crossBase;
        private Material _ccipMat;
        private Color _ccipBase;

        /// HUD 설정 패널이 부른다: 적 마커(공중·지상 테두리)·정보 글자·조준 고리를 이 색으로(알파는 그대로). 목표·아군·경유점은 그대로.
        /// 공용 재질은 처음에 이 화면 전용 사본으로 바꿔 쓴다(렌더러 .material — 에디터 재생에서 에셋이 바뀌지 않게).
        public void SetHudColor(Color c)
        {
            if (!_tintInit)
            {
                _tintInit = true;
                if (FrameRenderers != null && FrameRenderers.Length > 1 && FrameRenderers[0] && FrameRenderers[1])
                {
                    if (AirMaterial) { FrameRenderers[0].sharedMaterial = AirMaterial; AirMaterial = FrameRenderers[0].material; }
                    if (GroundMaterial) { FrameRenderers[1].sharedMaterial = GroundMaterial; GroundMaterial = FrameRenderers[1].material; }
                }
                _airBase = AirMaterial ? AirMaterial.GetColor("_Color") : c;
                _groundBase = GroundMaterial ? GroundMaterial.GetColor("_Color") : c;
                _infoBase = InfoLabels != null && InfoLabels.Length > 0 && InfoLabels[0] ? InfoLabels[0].color : c;
                if (Crosshair)
                {
                    MeshRenderer r = Crosshair.GetComponent<MeshRenderer>();
                    if (r) { _crossMat = r.material; _crossBase = _crossMat.GetColor("_Color"); }
                }
                // CCIP(6-457): 공유 재질 에셋을 바꾸지 않게 첫 렌더러에서 사본을 하나 만들어 모든 CCIP 렌더러에 같이 쓴다
                if (CcipRenderers != null)
                {
                    for (int i = 0; i < CcipRenderers.Length; i++)
                    {
                        MeshRenderer r = CcipRenderers[i];
                        if (!r) { continue; }
                        if (_ccipMat == null) { _ccipMat = r.material; _ccipBase = _ccipMat.GetColor("_Color"); }
                        else { r.sharedMaterial = _ccipMat; }
                    }
                }
                // 사본을 만든 두 칸은 다음에 그릴 때 종류에 맞는 재질을 다시 넣는다
                if (_markerKind != null && _markerKind.Length > 1) { _markerKind[0] = -1; _markerKind[1] = -1; }
            }
            if (AirMaterial) { AirMaterial.SetColor("_Color", new Color(c.r, c.g, c.b, _airBase.a)); }
            if (GroundMaterial) { GroundMaterial.SetColor("_Color", new Color(c.r, c.g, c.b, _groundBase.a)); }
            if (_crossMat) { _crossMat.SetColor("_Color", new Color(c.r, c.g, c.b, _crossBase.a)); }
            if (_ccipMat) { _ccipMat.SetColor("_Color", new Color(c.r, c.g, c.b, _ccipBase.a)); }
            if (InfoLabels != null)
            {
                Color ic = new Color(c.r, c.g, c.b, _infoBase.a);
                for (int i = 0; i < InfoLabels.Length; i++) { if (InfoLabels[i]) { InfoLabels[i].color = ic; } }
            }
        }

        private void SetMarkerKind(int i, int kind)
        {
            _markerKind[i] = kind;
            if (Frames != null && i < Frames.Length && Frames[i])
            {
                bool diamond = kind >= KIND_WAYPOINT && kind <= KIND_HOME;
                Frames[i].sharedMesh = (kind == KIND_AIR || kind == KIND_OBJECTIVE_AIR || kind == KIND_FRIENDLY_AIR || diamond) ? AirMesh : GroundMesh;
                // 경유점/목적지: 사각형 테두리만 45° 돌려 마름모로(마커 루트를 돌리면 위 글자까지 기운다)
                Frames[i].transform.localRotation = diamond ? Quaternion.Euler(0f, 0f, 45f) : Quaternion.identity;
            }
            if (FrameRenderers != null && i < FrameRenderers.Length && FrameRenderers[i])
            {
                Material mat = GroundMaterial;
                if (kind == KIND_AIR) { mat = AirMaterial; }
                else if (kind == KIND_OBJECTIVE || kind == KIND_OBJECTIVE_AIR) { mat = ObjectiveMaterial; }
                else if (kind == KIND_FRIENDLY_AIR || kind == KIND_FRIENDLY_GROUND)
                {
                    mat = FriendlyMaterial != null ? FriendlyMaterial : (kind == KIND_FRIENDLY_AIR ? AirMaterial : GroundMaterial);
                }
                else if (kind == KIND_WAYPOINT) { mat = WaypointMaterial != null ? WaypointMaterial : (FriendlyMaterial != null ? FriendlyMaterial : AirMaterial); }
                else if (kind == KIND_DESTINATION) { mat = DestinationMaterial != null ? DestinationMaterial : (FriendlyMaterial != null ? FriendlyMaterial : AirMaterial); }
                else if (kind == KIND_HOME) { mat = FriendlyMaterial != null ? FriendlyMaterial : AirMaterial; }
                else if (kind == KIND_UNKNOWN) { mat = UnknownMaterial != null ? UnknownMaterial : GroundMaterial; }
                else if (kind == KIND_CIVILIAN) { mat = CivilianMaterial != null ? CivilianMaterial : (FriendlyMaterial != null ? FriendlyMaterial : GroundMaterial); }
                FrameRenderers[i].sharedMaterial = mat;
            }
            if (TgtLabels != null && i < TgtLabels.Length && TgtLabels[i])
            {
                bool friendly = kind == KIND_FRIENDLY_AIR || kind == KIND_FRIENDLY_GROUND || kind == KIND_HOME;
                bool objective = kind == KIND_OBJECTIVE || kind == KIND_OBJECTIVE_AIR;
                bool route = kind == KIND_WAYPOINT || kind == KIND_DESTINATION;
                // 도시 차량(미확인 ? · 민간 CIV)은 글자 없이 테두리 색만(6-305 — 수십 대가 한꺼번에 떠서 눈이 아팠다). 목표는 TGT
                TgtLabels[i].gameObject.SetActive(friendly || objective || route);
                if (objective) { SetTopText(i, "TGT"); TgtLabels[i].color = ObjectiveLabelColor; }
                else if (friendly) { TgtLabels[i].color = FriendlyLabelColor; }
                else if (kind == KIND_WAYPOINT) { TgtLabels[i].color = WaypointLabelColor; }
                else if (kind == KIND_DESTINATION) { TgtLabels[i].color = DestinationLabelColor; }
            }
        }

        /// 크로스헤어: 미션 중(함내 밖) 또는 미리보기 중(함내 포함)에만, 시선 정면 CrosshairDistance에 CrosshairAngle 크기로.
        private void UpdateCrosshair(Vector3 headPos, Quaternion headRot)
        {
            if (!Crosshair) { return; }
            // 미리보기는 함내에서도 보인다(6-323 — HUD 설정 패널이 함내에 있어 조절할 때 늘 꺼져 있었다). 미션 중 표시는 함내에서 숨긴다(예전과 같다)
            bool running = Manager != null && Manager.GetState() == ACO_MissionManager.STATE_RUNNING;
            bool show = ShowCrosshair && (Time.time < _previewUntil || (running && !_inInterior));
            if (Crosshair.gameObject.activeSelf != show) { Crosshair.gameObject.SetActive(show); }
            if (!show) { return; }
            float d = Mathf.Max(CrosshairDistance, 0.1f);
            Crosshair.SetPositionAndRotation(headPos + headRot * Vector3.forward * d, headRot);
            float size = 2f * d * Mathf.Tan(CrosshairAngle * 0.5f * Mathf.Deg2Rad);
            Crosshair.localScale = new Vector3(size, size, size);
        }

        /// "종류 거리"를 띄운다: 시선이 향한 유닛(락온 중이면 주 표적) + 나머지 락온 표적. 체력 바는 focusMarker에만.
        private void UpdateInfo(int focusMarker, int focusUnit)
        {
            if (InfoLabels == null) { return; }
            for (int i = 0; i < _markerInfoOn.Length; i++)
            {
                int u = _infoUnitFor[i];
                bool on = u >= 0;
                if (_markerInfoOn[i] != on)
                {
                    _markerInfoOn[i] = on;
                    if (i < InfoLabels.Length && InfoLabels[i]) { InfoLabels[i].gameObject.SetActive(on); }
                }
                if (!on) { _infoShownUnit[i] = -1; continue; }
                // 거리는 DIST_TEXT_INTERVAL마다, 유닛 · 유도 수가 바뀌면 바로 — 같은 글자면 TMP에 넣지 않는다
                int g = _guidedFor[i];
                // 짧은 글자(거리 -1) ↔ 이름표가 바뀌는 것도 바로(같은 유닛 · 같은 수라도 — 시선이 닿거나 떠날 때 0.2초 늦던 것, 6-442 점검)
                int gKey = g * 2 + (_infoDistFor[i] < 0f ? 1 : 0);
                if (i < InfoLabels.Length && InfoLabels[i] && (_dtTick || _infoShownUnit[i] != u || _infoShownGuided[i] != gKey))
                {
                    _infoShownUnit[i] = u;
                    _infoShownGuided[i] = gKey;
                    // RIO 화면(6-442): 유도 중인 피닉스 수 — 이름표 끝에, 이름표가 없던 표적(거리 -1)엔 그 글자만
                    string gt = g > 0 ? GuidedLabel.Replace("{0}", g.ToString()) : "";
                    string s = _infoDistFor[i] < 0f ? gt : UnitLabel(u) + "  " + FormatDistance(_infoDistFor[i]) + (g > 0 ? "  " + gt : "");
                    if (s != _infoText[i]) { _infoText[i] = s; InfoLabels[i].text = s; }
                }
            }
            UpdateHealthBar(focusMarker, focusUnit);
        }

        /// 시선 정보가 뜬 유닛에만 체력 바를 켜고, 채움 길이/색을 남은 체력 비율에 맞춘다.
        private void UpdateHealthBar(int focusMarker, int focusUnit)
        {
            if (HealthBars == null) { return; }
            float ratio = -1f;
            if (ShowHealthBar && focusUnit >= 0)
            {
                SaccTarget health = _unitHealth[focusUnit];
                // FullHealth는 SaccTarget.Start에서 채워진다 — 그 전이면 표시하지 않는다.
                if (health != null && health.FullHealth > 0f) { ratio = Mathf.Clamp01(health.Health / health.FullHealth); }
            }

            for (int i = 0; i < _markerBarOn.Length && i < HealthBars.Length; i++)
            {
                bool on = i == focusMarker && ratio >= 0f;
                if (_markerBarOn[i] == on) { continue; }
                _markerBarOn[i] = on;
                if (HealthBars[i]) { HealthBars[i].gameObject.SetActive(on); }
            }
            if (ratio < 0f || focusMarker >= HealthBars.Length) { return; }

            if (HealthFills != null && focusMarker < HealthFills.Length && HealthFills[focusMarker])
            {
                HealthFills[focusMarker].localScale = new Vector3(Mathf.Max(ratio, 0.001f), 1f, 1f);
            }
            int level = ratio <= HealthLowThreshold ? 2 : (ratio <= HealthMidThreshold ? 1 : 0);
            if (_markerBarLevel[focusMarker] != level && HealthFillRenderers != null
                && focusMarker < HealthFillRenderers.Length && HealthFillRenderers[focusMarker])
            {
                _markerBarLevel[focusMarker] = level;
                Material mat = HealthHighMaterial;
                if (level == 1) { mat = HealthMidMaterial; }
                else if (level == 2) { mat = HealthLowMaterial; }
                HealthFillRenderers[focusMarker].sharedMaterial = mat;
            }
        }

        /// ECM 노이즈용 0~1 난수 — 유닛 · 0.1초 구간 · 용도마다 같은 값(프레임마다 바뀌지 않게).
        private float JamHash(int i, int salt)
        {
            float x = Mathf.Sin(i * 12.9898f + _jamBucket * 78.233f + salt * 37.719f) * 43758.5453f;
            return x - Mathf.Floor(x);
        }

        private string UnitLabel(int u)
        {
            ACO_NPCFighterAI fighter = _unitFighter[u];
            if (fighter != null)
            {
                if (fighter.Ace != null) { return fighter.Ace.GetAceName(); }
                return fighter.GetDisplayLabel(fighter.GetSkillTier());   // "FTR ACE", "ATK VET"
            }
            return _unitLabel[u];
        }

        [Tooltip("거리 단위(HUD 설정 DISTANCE UNIT) — Bake가 넣는다")]
        public ACO_Units Units;

        private string FormatDistance(float meters)
        {
            if (Units != null) { return Units.Distance(meters); }
            if (meters < 1000f) { return Mathf.RoundToInt(meters) + "m"; }
            return (meters * 0.001f).ToString("0.0") + "km";
        }
    }
}
