using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using VRC.SDKBase;
using VRC.SDK3.UdonNetworkCalling;
using VRC.Udon.Common.Interfaces;
using SaccFlightAndVehicles;

namespace ACO
{
    /// 발사 무전 코드(ACO_Chatter.LaunchTexts/LaunchClips 번호와 같다).
    public enum ACO_LaunchCall
    {
        None = 0,
        FoxTwo = 1,       // 단거리·적외선 대공
        FoxThree = 2,     // 장거리·능동 레이더 대공
        Rifle = 3,        // 대지 미사일
        Magnum = 4,
        Greyhound = 5,    // 순항 미사일
        Bruiser = 6,      // 대함 미사일
        Pickle = 7,       // 폭탄
        Rockets = 8,
        Spear = 9,        // 레일건(RGP)
        Music = 10,       // ECM
        Drive = 11        // 마이크로미사일 포드(MMP)
    }

    /// 플레이어 기체용 미사일 다이얼 기능(SAV DFUNC_AAM 대체). SaccEntity의 Dial_Functions_L/R에 넣는다.
    ///
    /// - 표적: TargetLayers에 있는 씬 오브젝트(락온 마커). 빌드 시 ACO_SceneBaker가 Targets에 굽는다 — SaccEntity의
    ///   AAMTargetsLayer와 무관하게 대공(29)/대지(30)를 이 무기만의 설정으로 고를 수 있다.
    /// - 장전(에이스컴뱃 방식): 슬롯 SlotCount개. 장전된 슬롯마다 한 발씩 쏠 수 있고, 쏜 슬롯은 SlotReloadTime 뒤 다시 장전된다.
    ///   장전할 잔탄(예비탄)이 없으면 그 슬롯은 비어 있는다. 잔탄 표시 = 예비탄 + 장전된 탄.
    /// - 성장 요소: 피해/속도/가속/선회/유도/근접 신관/락온 거리·각도·시간/슬롯 수/장전 시간/총탄수는 모두 public 필드다.
    ///   외부 스크립트가 값을 바꾸면 다음 발사부터 적용된다(SlotCount·MaxAmmo를 바꾸면 ResetAmmo 호출).
    ///   비행 성능은 발사 이벤트에 실어 보내므로 다른 클라이언트에서도 같은 궤적으로 보인다. 피해는 쏜 사람만 쓴다.
    /// - 명중 판정은 쏜 사람이 한다(SAV와 같음) — 격추 점수가 SaccTarget.LastHitByPlayer로 매겨지기 때문.
    /// - 탄체: ACO_Missile(유도 미사일) 또는 ACO_Ordnance(무유도 폭탄/로켓, 범위 피해). 폭탄/로켓은 TargetLayers를 비우고
    ///   (락온 안 함) AllowUnguidedFire를 켜고, 로켓은 HoldToFire로 연사한다. 장전 슬롯·강화·장전 막대는 같다.
    /// - 다중 락온(MaxLockTargets ≥ 2, 4AAM 류): 각도 안의 표적을 칸 수만큼 동시에 잡아 각각 따로 락온하고, 트리거 한 번에
    ///   장전된 슬롯을 모두 일제 발사해 락온한 표적들에 차례로 나눠 쏜다. 특수무장 슬롯(ACO_DFUNC_Special)의 모듈로 쓰면
    ///   격납고에서 고른 무장으로 바뀐다(SetEquipped).
    /// - 특수 동작(특수무장): 대기만 시커(IgnoreCountermeasures), 아무 적 항공기에 반응하는 근접 신관(ProximityAnyEnemy — 로켓도),
    ///   가장 가까운 적 자동 표적(AutoTargetNearest), 투하 후 점화(DropTime), 시커 범위·수명 덮어쓰기. 강화와 무관해 이벤트로 보내지 않고 받는 화면마다 자기 무장 값을 쓴다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
    public class ACO_DFUNC_Missile : UdonSharpBehaviour
    {
        [Header("참조")]
        [Tooltip("SaccAirVehicle. 지상 활주 중 발사 금지와 발사 속도 상속에 쓴다")]
        public UdonSharpBehaviour SAVControl;
        [Tooltip("HUD 컨트롤러(SAV HUDController). 표적 표시 위치 기준. 비우면 머리 위치")]
        public UdonSharpBehaviour HUDControl;
        [Tooltip("락온 기준 방향. 비우면 기체 정면")]
        public Transform TargetingTransform;
        [Tooltip("데스크톱 발사 키")]
        public KeyCode FireKey = KeyCode.Space;

        [Header("표적")]
        [Tooltip("락온할 수 있는 레이어. 적 항공기 29, 적 지상 30. 빌드 시 이 레이어의 오브젝트가 Targets에 구워진다")]
        public LayerMask TargetLayers = (1 << 29) | (1 << 30);
        [Tooltip("빌드 시 ACO_SceneBaker가 채운다. 수동: ACO → Bake NPC References")]
        public GameObject[] Targets;
        [Tooltip("시야를 가리는 레이어(지형 등). 이 레이어가 표적보다 앞에 있으면 락온이 풀린다")]
        public LayerMask ObstacleLayers = 2049;
        [Tooltip("수면으로 볼 레이어(바다 트리거 상자, 기본 Water 4). 기체가 이 안(물속)에 있으면 락온·발사를 막는다")]
        public LayerMask WaterLayers = 1 << 4;
        [Tooltip("지상 활주 중에도 락온/발사를 허용한다")]
        public bool AllowFiringWhenGrounded = false;

        [Header("락온 (거리·시간은 강화된다, 각도는 강화 안 됨)")]
        [Tooltip("락온 최대 거리(m). 강화 LOCK RANGE가 키운다")]
        public float LockRange = 6000f;
        [Tooltip("락온 각도(도): 기준 방향에서 이 각도 안에 있어야 락온된다(HUD 탐색 원). 강화하지 않는다 — "
            + "강화 SEEKER CONE은 발사된 미사일의 시커 범위(미사일 프리팹 ACO_Missile.MaxTrackingAngle)를 키운다")]
        public float LockAngle = 15f;
        [Tooltip("켜면 CCIP(폭탄이 떨어질 지점)가 보이는 동안 락온 탐색 원의 가운데를 기수가 아니라 CCIP를 보는 방향으로 — 유도 폭탄(LGB)이 떨어질 자리 둘레 표적을 잡는다. "
            + "CCIP가 없는 무장(미사일·로켓)이나 CCIP가 안 보일 때(지상·너무 높음)는 기수 방향")]
        public bool LockFromCcip = true;
        [Tooltip("표적을 이 시간(초) 동안 각도 안에 두면 락온 완료. 강화 LOCK SPEED가 줄인다")]
        public float LockTime = 1f;
        [Tooltip("동시에 락온할 수 있는 표적 수(1 = 일반 미사일). 2 이상이면 트리거 한 번에 장전된 슬롯을 모두 일제 발사해 락온한 표적들에 차례로 나눠 쏜다(다중 유도 미사일)")]
        public int MaxLockTargets = 1;
        [Tooltip("단일 락온(MaxLockTargets = 1)일 때: 다른 표적이 지금 표적보다 기준 방향(탐색 원 가운데)에 이 각도(도) 이상 더 가까우면 그쪽으로 옮겨 잡는다. "
            + "지금 표적 각도의 25%와 이 값 중 큰 쪽 — 두 표적 사이에서 깜빡이지 않게. 0이면 한번 잡은 표적을 각도 밖으로 나갈 때까지 유지")]
        public float CenterSwitchMargin = 1.5f;
        [Tooltip("다중 락온: 켜면 락온한 표적마다 한 발씩만 쏜다(표적이 2개면 2발, 나머지 슬롯은 남는다). 끄면 장전된 슬롯을 모두 쏴 표적들에 나눠 준다(표적이 1개면 전부 그 표적에)")]
        public bool OneMissilePerTarget = true;

        [Header("장전 (강화 가능)")]
        [Tooltip("미사일 슬롯 수. 장전된 슬롯 수만큼 연달아 쏠 수 있다. 바꾼 뒤 ResetAmmo를 부른다")]
        public int SlotCount = 2;
        [Tooltip("총 탄수(장전된 탄 포함). 바꾼 뒤 ResetAmmo를 부른다")]
        public int MaxAmmo = 60;
        [Tooltip("발사한 슬롯이 다시 장전되기까지의 시간(초)")]
        public float SlotReloadTime = 4f;
        [Tooltip("슬롯별 발사 지점. 슬롯 i는 LaunchPoints[i % 길이]를 쓴다(좌우 파일런을 번갈아)")]
        public Transform[] LaunchPoints;
        [Tooltip("켜면 탄을 발사 지점 방향이 아니라 기체 방향으로 낸다(자리만 발사 지점). 기체 형식 스위치가 형식마다 켜고 끈다 — F-35B 문에 붙어 같이 도는 무장(2026-11-28)")]
        public bool LaunchVehicleForward;
        [Tooltip("켜면 기체 형식 스위치가 LaunchVehicleForward를 켜도(F-35B) 발사 지점 방향 그대로 낸다 — 레일로 내려와 수평으로 매달린 MSMC 캐니스터의 대각 셀은 앞 · 아래 45°로(2026-12-01 사용자)")]
        public bool KeepLaunchPointDirection;

        [Header("미사일 성능 (강화 가능 — 발사 시 미사일에 넣는다)")]
        public float Damage = 100f;
        public float MaxSpeed = 420f;
        public float Acceleration = 300f;
        [Tooltip("초당 최대 선회 각도(도)")]
        public float TurnRate = 120f;
        [Tooltip("0 = 직접 추적, 1 = 예측 조준, 2 = 비례항법 (ACO_Missile 참고)")]
        [Range(0, 2)] public int GuidanceMode = 2;
        [Tooltip("비례항법 항법 상수 N")]
        public float NavigationConstant = 3f;
        [Tooltip("근접 신관 반경(m)")]
        public float ProximityRadius = 9f;
        [Tooltip("범위 피해 반경(m, 지름 아님). 쏠 때 탄 프리팹(ACO_Ordnance/ACO_Missile)의 값을 이 값(× 폭발 범위 강화)으로 덮어쓴다 — 반경은 여기서 정한다. "
            + "폭탄/로켓은 늘 쓰고, 유도 미사일은 MissileSplash를 켰을 때만 쓴다. 기본 Sphere로 범위를 보려면 스케일 = 반경 × 2")]
        public float SplashRadius = 25f;
        [Tooltip("범위 가장자리 피해 비율(0~1). 중심 피해는 Damage")]
        [Range(0f, 1f)] public float MinSplashFraction = 0.25f;
        [Tooltip("켜면 유도 미사일도 터진 자리에 범위 피해를 준다(대지 미사일). 대공 미사일은 끈다")]
        public bool MissileSplash = false;
        [Tooltip("켜면 함선 부위에도 범위 피해를 그대로 준다(LASM). 끄면 직접 닿지 않은 부위는 함선의 PartSplashScale(해상 유닛 0.2)만큼만 받는다")]
        public bool FullPartSplash = false;
        [Tooltip("빌드 시 ACO_SceneBaker가 씬의 무전 자막을 넣는다(내 미사일 빗나감/플레어에 속음 대사)")]
        [UnityEngine.Serialization.FormerlySerializedAs("Radio")]
        public ACO_Chatter Chatter;
        [Tooltip("빌드 시 ACO_SceneBaker가 씬의 RWR을 넣는다(다른 플레이어를 노린 미사일의 방향/거리 표시)")]
        public ACO_RWR Rwr;
        [Tooltip("빌드 시 ACO_SceneBaker가 씬의 관전 패널을 넣는다(쏜 미사일을 미사일·표적 캠으로)")]
        public ACO_SpectatorCam Spectator;
        [Tooltip("빌드 시 ACO_SceneBaker가 씬의 미사일 요격 CIWS(ACO_AAGunSite, InterceptProtectLayers가 있는 것)를 넣는다 — 발사한 미사일이 이 중 자기를 덮는 CIWS에 요격될 수 있다")]
        public ACO_AAGunSite[] InterceptSites;
        [Tooltip("이 무장이 달린 기체의 ACO_VehicleUpgrades(Bake가 넣는다). 기체가 안전지대 안이면 쏘지 못한다(6-458 — 적도 안전지대 안의 기체를 노리지 못한다)")]
        public ACO_VehicleUpgrades SafeZoneOf;
        [Tooltip("CIWS 요격 관리자(6-379) — Bake가 넣는다. 미사일에 넘긴다")]
        public ACO_InterceptHub InterceptHub;
        [Tooltip("유령 표적 복구(6-384 — Bake가 씬의 ACO_HitSyncWatch를 넣는다). 비면 안 한다")]
        public ACO_HitSyncWatch HitWatch;
        [Tooltip("락온 진행 표시를 마름모 대신 십자로 그린다(특수무장 — 특수무장 슬롯 안의 모듈이면 Bake가 켠다)")]
        public bool CrossLockIndicator = false;

        [Header("특수 동작 (특수무장 — 강화와 무관)")]
        [Tooltip("대기만 시커(CCAA): 표적의 플레어·채프에 속지 않고 노칭에도 표적을 놓치지 않는다")]
        public bool IgnoreCountermeasures = false;
        [Tooltip("근접 신관이 락온 표적이 아니어도 ProximityRadius 안을 지나는 적 항공기(레이어 29 락온 마커 중심)에 터진다 — 범위 피해로 맞힌다"
            + "(유도 미사일은 MissileSplash를 켠다, 폭탄/로켓은 늘 범위 피해). 무유도 로켓(FLAK)은 이걸 켜야 근접 신관이 생긴다. 미사일은 표적을 놓친 뒤에도 동작한다")]
        public bool ProximityAnyEnemy = false;
        [Tooltip("락온 없이 쏘면 LockRange 안에서 가장 가까운 적(방향 무관)을 표적으로 쏜다(락온했으면 락온 표적). 날아가는 중 표적이 격추되면 "
            + "그 자리에서 LockRange 안의 가장 가까운 적으로 옮긴다(ADAM). 뒤쪽 표적까지 쫓으려면 SeekerAngle을 180으로")]
        public bool AutoTargetNearest = false;
        [Tooltip("투하(초): 발사 후 이 시간 동안 엔진 없이 모기체 속도 + 중력으로 떨어진 뒤 점화한다. 0 = 바로 점화(일반 발사). 투하 중과 점화 뒤 2초까지는 시커 각도 제한이 없다")]
        public float DropTime = 0f;
        [Tooltip("투하 때 밀어내는 속도(m/s, 0 = 없음). 모기체 속도에 EjectDirection 쪽으로 더한다 — 포드 셀에서 아래로 사출(MMP)")]
        public float EjectSpeed = 0f;
        [Tooltip("사출 방향(발사 지점 로컬 — 앞 = 기수, 위 = 위). 기본은 아래로, 조금 앞으로")]
        public Vector3 EjectDirection = new Vector3(0f, -0.958f, 0.287f);
        [Tooltip("투하 중 표적 쪽으로 기수를 돌리는 속도(도/초). 0 = 기수 그대로 떨어진다")]
        public float DropTurnRate = 0f;
        [Tooltip("일제 발사 간격(초). 0 = 한 번에 다 쏜다. 다표적·전탄 발사(OneMissilePerTarget 끔)에서 슬롯을 이 간격으로 차례로 쏜다(MMP 연사)")]
        public float SalvoInterval = 0f;
        [Tooltip("락온한 표적이 있으면 발사 순간 탄의 기수를 표적의 예상 자리(리드)로 돌려 쏜다 — 레일건(RGP)처럼 빠른 탄이 곧게 날아가 맞게. 날아가는 동안 보정은 TurnRate만큼")]
        public bool SnapAimAtLaunch = false;
        [Tooltip("탄의 처음 속력(m/s). 0 = 미사일 프리팹 값(ACO_Missile.LaunchSpeed). 레일건 탄처럼 처음부터 최고 속력으로 나가게")]
        public float MuzzleSpeed = 0f;
        [Tooltip("발사 뒤 이 시간(초) 동안 시커 각도를 무시한다(표적이 시커 안에 들어오면 그때부터 일반 시커 — ACO_Missile.SeekerFreeTime). 0 = 끔")]
        public float SeekerFreeTime = 0f;

        [Header("후방석 미사일 (6-362)")]
        [Tooltip("F형 뒷자리(WSO) 전용 모듈: 조종사 다이얼 · 조종사 탑승 이벤트와 무관하고, 뒷자리에 앉은 내 화면에서 ACO_WsoWeapon이 SetWso로 켠다. "
            + "락온 기준 = 이 화면 머리 위치 · 시선 방향(HUD · 기수 대신). 발사 이벤트를 보낸 사람(뒷자리)이 명중을 판정한다")]
        public bool HeadAim = false;
        [Tooltip("RIO 피닉스(6-415): 이 무장은 스스로 표적을 찾지 않는다 — 락온은 레이더 스코프(PhoenixGuide)가 Designate로 넣는다. "
            + "락온 거리는 강화와 무관하게 고정. 쏜 미사일은 스코프의 중간유도(기수 45° 원뿔) · 로프트 · ACTIVE 규칙으로 난다")]
        public bool RadarDesignate = false;
        [Tooltip("RIO 피닉스 스코프(설치 도구가 넣는다) — RadarDesignate일 때 미사일에 넘긴다")]
        public ACO_PhoenixScope PhoenixGuide;
        [Tooltip("발사마다 재생하는 포구 섬광(선택 — 모든 클라이언트)")]
        public ParticleSystem LaunchFlash;
        [Tooltip("발사 지점마다 포구 섬광(LaunchPoints와 같은 순서 — 듀얼 레일건처럼 좌우 포구가 다를 때). 비우면 LaunchFlash 하나")]
        public ParticleSystem[] LaunchFlashes;
        [Tooltip("시커 범위 기본값(도). 0 = 미사일 프리팹 값(ACO_Missile.MaxTrackingAngle). 강화 SEEKER CONE이 이 값을 키운다(최대 180 = 전방위)")]
        public float SeekerAngle = 0f;
        [Tooltip("발사 후 락 유지(초): 이 시간 동안 미사일이 시커 범위를 벗어나거나 노칭을 당해도 표적을 놓치지 않는다. 플레어·채프는 막지 않는다. "
            + "0 = 미사일 프리팹 값(ACO_Missile.LockHoldTime). 유도 미사일만")]
        public float LockHoldTime = 0f;
        [Tooltip("미사일 수명(초). 0 = 미사일 프리팹 값. 느린 미사일은 늘린다")]
        public float MissileLifetime = 0f;
        [Tooltip("시스키밍(LASM): 표적이 함선이면 해수면 위 SkimAltitude로 낮게 깔려 날아가고(완만하게 내려간다, 앞쪽 지형이 높으면 넘는다) "
            + "수평 거리 SkimTerminalDistance 안에서 꽂힌다. 함선을 노리는 동안 CIWS 요격을 받지 않는다. 함선이 아니면 보통 미사일")]
        public bool SeaSkim = false;
        [Tooltip("시스키밍 고도(m, 해수면 위)")]
        public float SkimAltitude = 8f;
        [Tooltip("시스키밍을 끝내고 표적으로 꽂히는 수평 거리(m)")]
        public float SkimTerminalDistance = 500f;

        [Header("전자전 (ECM — 켜면 미사일 대신 재밍 포드가 된다)")]
        [Tooltip("켜면 트리거로 재밍을 켠다: EcmDuration초 동안 ACO_RadarContacts.EcmRange 안의 적 미사일이 표적을 놓치고, NPC가 락온하지 못하고, 적 대공포가 흔들린다. 슬롯·다이얼·격납고는 무장과 같다")]
        public bool EcmMode = false;
        [Tooltip("재밍 지속 시간(초). 끝난 뒤 SlotReloadTime초 재충전한다")]
        public float EcmDuration = 20f;
        [Tooltip("빌드 시 ACO_SceneBaker가 넣는다 — 재밍 상태를 모은다")]
        public ACO_RadarContacts EcmHub;
        [Tooltip("AEWS(발전형 전자전, 6-471): EcmMode와 같이 켠다. 켜진 동안 구역 안의 아군 플레이어 기체에 적 ECM 중화 · 유도 · 시커 · 장전 지원(배율은 EcmHub)")]
        public bool AewsMode = false;
        [Tooltip("ESM(전자 지원 포드, 6-472): AewsMode와 같이 켠다 — 아군 지원만 하고 재밍은 하지 않는다(ACO_RadarContacts.IsJammed가 건너뛴다)")]
        public bool EsmMode = false;
        [Tooltip("AEWS 포드의 발광 띠(켜진 동안만 — 모든 화면). 설치(InstallAewsPods)가 넣는다")]
        public GameObject[] AewsGlows;

        [Header("레이저 (6-357 — 켜면 미사일 대신 전술 레이저 포드)")]
        [Tooltip("켜면 트리거 한 번에 탄 하나를 쓰고 LaserDuration초 동안 기수 정면으로 빔을 쏜다(끌 수 없다). 끝난 뒤 SlotReloadTime초 재충전. "
            + "조준 보정: 락온(LockAngle · LockTime 0 = 즉시)으로 잡은 표적이 기수 LockAngle 안이면 빔이 그 표적을 향한다. 피해는 쏜 사람 화면에서만")]
        public bool LaserMode = false;
        [Tooltip("한 번 쓰면 켜져 있는 시간(초)")]
        public float LaserDuration = 5f;
        [Tooltip("초당 피해 — 틱(LaserTick)마다 LaserDps × LaserTick씩")]
        public float LaserDps = 150f;
        [Tooltip("피해 판정 간격(초). 피해 네트워크 전송은 SAV가 0.2초마다 묶어 보낸다")]
        public float LaserTick = 0.1f;
        [Tooltip("빔 길이 · 사거리(m)")]
        public float LaserRange = 6000f;
        [Tooltip("빔 판정 굵기(반지름 m) — 빔 선에서 이만큼 안에 든 적이 맞는다")]
        public float LaserRadius = 4f;
        [Tooltip("빔이 맞힐 수 있는 층(적 항공기 · 지상 락온 마커 29 · 30, 지상 유닛 SaccTarget 17). 지형(ObstacleLayers)에서는 끊긴다")]
        public LayerMask LaserHitLayers = (1 << 29) | (1 << 30) | (1 << 17);
        [Tooltip("빔 연출(ACO_NPCLaser — 이 오브젝트의 정면으로 그린다, 무장 정의가 만든다). 길이는 판정마다 닿은 거리로 맞춘다")]
        public ACO_NPCLaser LaserBeam;
        [Tooltip("빔이 켜져 있는 동안 도는 소리(선택 — 비우면 소리 없음)")]
        public AudioSource LaserSound;
        [Tooltip("빔이 켜져 있는 동안만 켜는 렌즈 발광판(6-358 — 포드 외형 설치가 넣는다, 선택)")]
        public GameObject LaserGlow;
        [Tooltip("두 번째 빔(6-469 TLP-D — 비우면 빔 하나). 있으면 LaserBeam = 왼쪽(LaunchPoints[0]) · LaserBeam2 = 오른쪽(LaunchPoints[1])이 "
            + "락온 칸 0 · 1의 표적을 따로 겨눈다(MaxLockTargets 2). 한 칸만 잡히면 두 빔 모두 그 표적, 둘 다 없으면 기수 정면")]
        public ACO_NPCLaser LaserBeam2;
        [Tooltip("두 번째 빔 렌즈 발광판(선택)")]
        public GameObject LaserGlow2;

        [Header("건 포드 (GPOD — 켜면 미사일 대신 기총과 같이 쏘는 포드)")]
        [Tooltip("켜면 다이얼에서 골라도 쏘지 않는다(HUD LINK). 기총(PodGun)이 쏘는 동안 포드 총구(LaunchPoints — 포드마다 하나)에서 기총 탄 파티클 복사본(PodParticles)이 같이 나간다. "
            + "탄 · 피해 · 강화 · 탄약은 기총과 같다(기총 사격 시간을 같이 쓴다). 쏘는 상태는 SAV 기총의 동기화 값(_firing)을 모든 화면이 따라간다. "
            + "F-35B(BayMirror가 켜진 형식): 기총을 고르면 무장창 문 · 레일이 열리고(조종사 화면이 모든 화면에 알린다), 레일이 다 내려온 뒤에만 쏜다")]
        public bool GunPodMode = false;
        [Tooltip("같이 쏠 기총(설치 도구가 넣는다)")]
        public DFUNC_Gun PodGun;
        [Tooltip("기총 탄 파티클(GunParticle_pilot · other · Smoke) — 복사본이 켜짐 · 방향을 따라간다")]
        public ParticleSystem[] PodGunSources;
        [Tooltip("포드 탄 파티클 복사본: 포드 p의 k번째 = [p × PodGunSources 수 + k]. 실행 중 지금 형식의 총구(LaunchPoints[p]) 아래로 옮겨 붙는다")]
        public ParticleSystem[] PodParticles;
        [Tooltip("포신 묶음 이름(총구와 같은 포드 FBX 안 — 쏘는 동안 앞뒤 축으로 돈다)")]
        public string PodBarrelName = "ACO_GPOD_Barrels";
        [Tooltip("포신 묶음 로컬 회전축(포드 앞뒤 축)")]
        public Vector3 PodBarrelAxis = Vector3.up;
        [Tooltip("포신 최고 회전 속도(도/초) · 올라가고 내려가는 시간(초)")]
        public float PodSpinSpeed = 2400f;
        public float PodSpinTime = 0.4f;

        [Header("강화 계열")]
        [Tooltip("격납고 강화 중 어느 탭의 효과를 받는가. Missile = 일반 미사일, SpecialAAM = 특수 대공, SpecialAGM = 특수 대지, "
            + "SpecialBomb = 특수 폭탄/로켓, None = 강화 없음. 대공 탭은 피해/탄수/선회/락온 속도·거리·범위, 대지·폭탄 탭은 피해/탄수/폭발 반경")]
        public ACO_UpgradeFamily UpgradeFamily = ACO_UpgradeFamily.Missile;
        [Tooltip("강화 계열 밖(None — OTHER 무장 MMP · RGP · TLP)이어도 EXTRA AMMO 소모품의 탄수 배수를 받는다. 특수 대공·대지·폭탄 계열은 이것 없이도 받는다")]
        public bool TakesExtraAmmo = false;

        [Header("발사 무전")]
        [Tooltip("쏠 때(발사 입력 한 번에 한 번, 같은 코드 쿨타임) 쏜 사람 화면에 무전 — 자막 [내 콜사인] 코드, 음성은 관제기가 코드만. "
            + "다른 무전이 나오고 있으면 버린다. 글자·음성은 ACO_Chatter의 LaunchTexts/LaunchClips")]
        public ACO_LaunchCall LaunchCall = ACO_LaunchCall.None;

        [Header("발사 입력")]
        [Tooltip("켜면 트리거를 누르고 있는 동안 FireInterval마다 계속 쏜다(로켓·폭탄 연속 투하). 끄면 한 번 당길 때마다 한 번")]
        public bool HoldToFire = false;
        [Tooltip("누르고 있을 때 발사 간격(초)")]
        public float FireInterval = 0.12f;

        [Header("미사일")]
        [Tooltip("ACO_Missile이 붙은 미사일 프리팹")]
        public GameObject Missile;
        [Tooltip("시작 시 미리 만들어 둘 미사일 수")]
        public int NumPreInstantiated = 4;
        [Tooltip("0 = 레이더, 1 = 열추적, 2 = 기타. 표적 기체의 대응책/접근 경고 변수를 고른다")]
        [Range(0, 2)] public int MissileType = 1;
        [Tooltip("락온 없이도 발사한다(직진). 끄면 락온해야만 쏜다")]
        public bool AllowUnguidedFire = true;
        [Tooltip("모기체 속도를 이어받아 출발한다")]
        public bool InheritVelocity = true;
        [Tooltip("발사된 미사일의 부모. 움직이는 원점 시스템을 쓸 때만 지정")]
        public Transform WorldParent;

        [Header("소리")]
        public AudioSource LaunchSound;
        [Tooltip("선택 중, 표적 없음(오브젝트를 켜고 끈다)")]
        public AudioSource IdleSound;
        [Tooltip("락온 중(오브젝트를 켜고 끈다)")]
        public AudioSource LockingSound;
        [Tooltip("락온 완료(오브젝트를 켜고 끈다)")]
        public AudioSource LockedSound;

        [Header("CCIP (폭탄 낙하 지점)")]
        [Tooltip("폭탄(추진 없는 ACO_Ordnance)을 고르면 지금 투하했을 때 떨어질 지점에 이 표시를 띄운다. 비우면 안 띄운다")]
        public Transform CcipReticle;
        [Tooltip("표시의 화면 크기(도)")]
        public float CcipAngle = 3f;
        [Tooltip("표시를 그릴 가상 거리(m). 화면 크기에는 영향이 없다(표적 마커와 같은 방식)")]
        public float CcipDisplayDistance = 30f;
        [Tooltip("낙하 지점을 다시 계산하는 주기(초)")]
        public float CcipInterval = 0.05f;
        [Tooltip("탄 수명(MaxLifetime)이 없을 때 이 시간(초)까지만 낙하를 예측한다. 수명이 있으면 수명까지(6-349)")]
        public float CcipMaxTime = 40f;

        [Header("HUD")]
        [Tooltip("현재 표적을 가리키는 HUD 요소. 락온되면 뒤집어진다(SAV DFUNC_AAM과 같은 방식)")]
        public Transform TargetIndicator;
        [Tooltip("이 무장을 선택했을 때만 켜고, 선택을 풀거나 내리면(특수무장 교체 포함) 끄는 오브젝트")]
        public GameObject[] SelectedObjects;
        [Tooltip("켜면 슬롯 장전 막대(SlotBarTemplate로 만든 막대)를 이 무장을 선택했을 때만 보인다")]
        public bool SlotBarsOnlyWhenSelected = true;
        [Tooltip("슬롯 막대 원본. 슬롯 수만큼 복제해 SlotBarSpacing 간격으로 늘어놓는다(강화로 슬롯 수가 바뀌면 다시 만든다). 원본은 꺼 둔다. "
            + "구성: 자식 'Fill' = 장전 진행도만큼 X로 늘어나는 막대(피벗이 왼쪽 끝이어야 왼쪽부터 찬다 — 빈 오브젝트 'Fill'을 왼쪽 끝에 두고 그 아래에 막대를 +X로 반 칸 옮겨 둔다), "
            + "자식 'Ready'(선택) = 장전 완료 시 켜진다. 'Fill'이 없으면 막대 자체가 늘어난다")]
        public Transform SlotBarTemplate;
        [Tooltip("막대 사이 간격(원본의 로컬 좌표 기준). 슬롯 i는 원본 위치 + 간격 × i")]
        public Vector3 SlotBarSpacing = new Vector3(0.02f, 0f, 0f);
        [Tooltip("켜면 'Fill'이 아래에서 위로(Y 스케일), 끄면 왼쪽에서 오른쪽으로(X 스케일) 찬다. 'Fill'의 피벗이 차기 시작하는 쪽 끝에 있어야 한다")]
        public bool SlotBarVertical = true;
        [Tooltip("(고정 배치용) 슬롯별 장전 표시. 장전된 슬롯만 켜진다")]
        public GameObject[] SlotReadyIndicators;
        public Text AmmoText;
        public TextMeshPro AmmoTextTMP;
        public TextMeshProUGUI AmmoTextTMPUGUI;

        [Header("애니메이터 (선택)")]
        public Animator WeaponAnimator;
        [Tooltip("남은 탄 비율(0~1) float")]
        public string AnimFloatName = "AAMs";
        [Tooltip("발사 시 trigger")]
        public string AnimFiredTriggerName = "aamlaunched";

        // SaccEntity가 주입한다(DFUNC 규약).
        [System.NonSerialized] public SaccEntity EntityControl;
        [System.NonSerialized] public bool LeftDial = false;
        [System.NonSerialized] public int DialPosition = -999;

        private const float TARGET_SCAN_INTERVAL = 0.1f;
        // 시야 판정: 장애물이 표적보다 이만큼(m) 이상 앞에 있으면 가려진 것으로 본다(표적 주변 지형 오차 허용).
        private const float LOS_TOLERANCE = 30f;
        // 가려진 상태가 이 시간(초) 넘게 이어지면 표적을 놓는다(SAV와 같은 0.25초).
        private const float OBSCURED_GRACE = 0.25f;
        private const ushort NO_TARGET = 65535;
        // 가려진 표적은 이 시간(초) 동안 후보에서 뺀다 — 같은 방향에 겹친 표적(거대 함선의 반대쪽 부위)이 앞의 표적을 가로채지 않게.
        private const float HIDDEN_SKIP = 0.6f;
        // 한 프레임에 시야를 확인해 보는 후보 수(가려졌으면 다음 후보)
        private const int PICK_TRIES = 4;
        // 후방석 표적 전환(6-436): 왼쪽 트리거(데스크톱 F)로 손으로 고른 표적이면 자동 가운데 옮기기를 멈춘다 — 그 표적을 놓치면(격추 · 각도 밖 · 가려짐) 풀린다(ClearSlot)
        private bool _manualPick;
        private bool _switchLast;

        private bool _initialized;
        private bool _pilot;
        // 일제 발사 연사(SalvoInterval): 쏠 슬롯·표적을 미리 골라 두고 차례로 보낸다
        private int[] _salvoSlot;
        private int[] _salvoTarget;
        private int _salvoCount;
        private int _launchCount;   // 쏜 횟수(발사 무전 — 이번 입력에 실제로 쐈는가)
        private int _salvoNext;
        private bool _selected;
        private bool _triggerLastFrame;
        private VRCPlayerApi _localPlayer;
        private Transform _vehicleTransform;
        private Rigidbody _vehicleRigid;
        private float _distanceFromHead = 1.333f;

        // 장전 상태
        private bool[] _slotLoaded;
        private float[] _slotReadyAt;
        private int _reserve;
        private int _lastSlot = -1;
        private int _ammoDebt;   // 강화 해제로 빼야 했지만 탄이 모자라 못 뺀 수(ApplyUpgrades)

        // 강화 기준값(ApplyUpgrades를 처음 부를 때의 값)
        private bool _upgradeBaseSet;
        private float _baseDamage;
        private int _baseMaxAmmo;
        private float _baseTurnRate;
        private float _baseLockTime;
        private float _baseLockRange;
        // 시커 범위(미사일 프리팹의 MaxTrackingAngle) — 강화 STAT_SEEKER(SEEKER CONE)는 이 값을 키운다. 발사할 때 락온 각도보다 좁지 않게 보낸다.
        private float _baseSeeker = 90f;
        private float _seekerFactor = 1f;
        private float _baseSplashRadius;
        private float _baseReloadTime;

        // 표적. 락온 칸 MaxLockTargets개 — 칸마다 표적 번호/락온 시간/완료/가려진 시간. 비어 있으면 -1.
        // 주 표적 = 처음으로 채워진 칸(HUD 표적 표시와 단일 조회가 쓴다). 칸을 옮기지 않으므로 마커 연출이 끊기지 않는다.
        private SaccEntity[] _targetEntities;
        private ACO_LockGate[] _targetGates;   // 표적의 락온 제한(ACO_LockGate — 마커에서 부모 쪽으로 찾는다. 없으면 null)
        private bool[] _targetLooked;          // 표적의 SaccEntity·락온 제한을 찾았는가 — 켜져 있을 때만 찾는다(부모 찾기는 꺼진 오브젝트를 건너뛴다)
        private float[] _hiddenUntil;
        private int[] _lockIdx;
        private float[] _lockTimer;
        private bool[] _lockDone;
        private float[] _lockObscured;
        // 같은 함선 부위끼리는 락온 진행도를 잇는다: 표적 i가 속한 함선(없으면 null, 처음 볼 때 부모를 거슬러 찾는다),
        // 칸을 비운 순간의 함선·진행도 — 곧(CARRY_TIME 안에) 같은 함선의 다른 부위로 채우면 그 진행도로 시작한다
        private ACO_Warship[] _targetShip;
        private bool[] _targetShipKnown;
        private ACO_Warship[] _carryShip;
        private float[] _carryTimer;
        private bool[] _carryDone;
        private float[] _carryAt;
        private const float CARRY_TIME = 1f;
        private float _scanTimer;
        private float _nextHoldFire;

        // 폭탄/로켓(ACO_Ordnance) 탄체의 비행 값(풀의 첫 탄에서 읽는다 — 모두 같은 프리팹). null이면 미사일.
        private ACO_Ordnance _ordTemplate;
        private float _ccipTimer;
        private bool _ccipValid;
        private Vector3 _ccipPoint;
        private bool _ccipShown;
        private Vector3 _targetDir;   // 주 표적 방향(HUD 표시용)

        // 특수무장 슬롯에서 지금 장착된 모듈인가(아니면 입력·HUD·막대를 모두 쉰다)
        private bool _equipped = true;

        // 미사일 풀(기체 밖 — WorldParent 또는 씬 루트에 꺼 둔 채). 기체 계층에 자식을 넣고 빼면 기체 애니메이터가 다시 바인딩하면서
        // 그 순간의 모습(격추 중이면 모델·좌석·콜라이더가 꺼진 모습)을 기본값으로 잡아, Write Defaults 상태(Respawn)가 그 모습으로 되돌린다
        // — 재출격하면 모델·콜라이더 없는 기체에 앉게 된다. 그래서 풀은 기체 밖에 두고, 장전 막대도 처음 한 번만 만든다.
        private GameObject[] _pool = new GameObject[0];
        private int _poolCount;

        // 슬롯 막대(원본 복제본)
        private Transform[] _barFills;
        private GameObject[] _barReady;
        private GameObject[] _bars;
        private float _barFillScale = 1f;

        // ───────────── SAV DFUNC 규약 ─────────────

        public void SFEXT_L_EntityStart()
        {
            Init();
        }

        private void Init()
        {
            if (_initialized) { return; }
            _initialized = true;

            _localPlayer = Networking.LocalPlayer;
            if (EntityControl)
            {
                _vehicleTransform = EntityControl.transform;
                _vehicleRigid = EntityControl.VehicleRigidbody;
            }
            if (!_vehicleTransform) { _vehicleTransform = transform; }
            if (!TargetingTransform) { TargetingTransform = _vehicleTransform; }
            if (HUDControl) { _distanceFromHead = (float)HUDControl.GetProgramVariable("distance_from_head"); }

            if (Targets == null) { Targets = new GameObject[0]; }
            EnsureLockSlots();
            _targetEntities = new SaccEntity[Targets.Length];
            _targetGates = new ACO_LockGate[Targets.Length];
            _targetLooked = new bool[Targets.Length];
            _hiddenUntil = new float[Targets.Length];
            _candIdx = new int[Targets.Length];
            _candAng = new float[Targets.Length];
            for (int i = 0; i < Targets.Length; i++) { LookUpTarget(i); }

            if (Missile && !EcmMode && !LaserMode)
            {
                for (int i = 0; i < Mathf.Max(NumPreInstantiated, 1); i++) { ReturnToPool(InstantiateMissile()); }
                _ordTemplate = _pool[0].GetComponent<ACO_Ordnance>();
                ACO_Missile seekerTemplate = _pool[0].GetComponent<ACO_Missile>();
                if (seekerTemplate) { _baseSeeker = seekerTemplate.MaxTrackingAngle; }
            }
            if (SeekerAngle > 0f) { _baseSeeker = SeekerAngle; }
            if (CcipReticle) { CcipReticle.gameObject.SetActive(false); }

            ResetAmmo();
            RefreshSelectionVisuals();
        }

        public void SFEXT_O_PilotEnter()
        {
            if (HeadAim) { return; }   // 후방석 모듈은 조종사가 쓰지 않는다(SetWso)
            _pilot = true;
            UpdateAmmoVisuals();
        }

        public void SFEXT_O_PilotExit()
        {
            if (HeadAim) { return; }
            _pilot = false;
            _salvoCount = 0;
            _salvoNext = 0;
            Deselect();
        }

        public void SFEXT_G_PilotEnter() { gameObject.SetActive(true); }
        public void SFEXT_G_PilotExit()
        {
            _ecmUntilMs = 0;
            SetAewsGlow(false);
            StopLaser();
            // 후방석 모듈: 조종사가 내리면 모듈이 꺼진다 — 락온 · 락온음(조종석 공용 소리)을 먼저 끈다. 조종사가 다시 타면 ACO_WsoWeapon이 다시 켠다
            if (HeadAim && (_pilot || _selected)) { _pilot = false; _salvoCount = 0; _salvoNext = 0; Deselect(); }
            // 조종사가 내리면 모든 화면에서 고른 상태를 끈다(문 · 포드가 열린 채 남지 않게)
            _selSent = false;
            SetSelGlobal(false);
            StopGunPod();   // 모듈이 꺼지면 Update가 멈추므로 포드 탄을 먼저 끈다
            gameObject.SetActive(false);
        }

        public void DFUNC_Selected()
        {
            _selected = true;
            if (!GunPodMode) { SendSel(true); }   // 건 포드: 무장창 문은 기총 선택을 따른다(UpdateGunPod)
            // 선택하는 순간 쥐고 있던 트리거로 바로 발사하지 않는다.
            _triggerLastFrame = true;
            if (TargetIndicator) { TargetIndicator.gameObject.SetActive(true); }
            RefreshSelectionVisuals();
        }

        public void DFUNC_Deselected() { Deselect(); }

        private void Deselect()
        {
            _selected = false;
            if (!GunPodMode) { SendSel(false); }   // 건 포드: 문은 기총 선택을 따른다(하차 때는 SFEXT_G_PilotExit가 모든 화면에서 닫는다)
            ClearLock();
            SetSounds(false, false, false);
            _ccipValid = false;
            ShowCcip(false);
            if (TargetIndicator)
            {
                TargetIndicator.localRotation = Quaternion.identity;
                TargetIndicator.localScale = Vector3.one;
                TargetIndicator.gameObject.SetActive(false);
            }
            RefreshSelectionVisuals();
        }

        /// 선택 상태에 따라 SelectedObjects와 슬롯 막대를 켜고 끈다(막대는 장착된 모듈만).
        private void RefreshSelectionVisuals()
        {
            bool selected = _selected && _equipped;
            if (SelectedObjects != null)
            {
                for (int i = 0; i < SelectedObjects.Length; i++)
                {
                    GameObject g = SelectedObjects[i];
                    if (g && g.activeSelf != selected) { g.SetActive(selected); }
                }
            }
            if (_bars != null)
            {
                bool bars = _equipped && (!SlotBarsOnlyWhenSelected || _selected);
                for (int i = 0; i < _bars.Length; i++) { if (_bars[i] && _bars[i].activeSelf != bars) { _bars[i].SetActive(bars); } }
            }
        }

        /// 특수무장 슬롯이 이 모듈을 장착하거나 내린다. 내리면 락온·소리·HUD 막대를 끈다(잔탄 텍스트는 장착된 모듈이 쓴다).
        public void SetEquipped(bool on)
        {
            Init();
            _equipped = on;
            if (!on) { Deselect(); StopGunPod(); SetAewsGlow(false); }
            RefreshSelectionVisuals();
            if (on) { UpdateAmmoVisuals(); }
        }

        /// 후방석 모듈이 지금 켜져 있는가(격추 · 조종사 하차로 꺼졌으면 ACO_WsoWeapon이 다시 켠다).
        public bool IsWsoActive() { return _pilot && _selected; }
        /// 이 화면의 조종사가 이 무장을 골라 둔 상태인가(F-35B 무장창 문 — ACO_AnimatorMirror, 6-374).
        public bool IsSelectedLocal() { return _selected; }

        // ── 선택 동기화(6-374, 2026-11-27 사용자): 고르고 놓을 때 모든 화면에 알리고, 적어 둔 애니메이터 bool을 켜고 끈다 — 무장창 문 · 포드 등 어디서나 ──
        [Header("선택 동기화")]
        [Tooltip("켜면 고르고 놓을 때 모든 화면에 알린다(IsSelectedGlobal). 늦게 들어온 사람에게는 조종사 화면이 다시 보낸다")]
        public bool SyncSelected;
        [Tooltip("고른 동안 모든 화면에서 켤 애니메이터 bool(애니메이터 · 이름을 비우면 안 씀)")]
        public Animator SelectedAnimator;
        public string SelectedBool = "";
        [Tooltip("고른 상태가 바뀌면 알릴 F-35B 애니메이터 복사(무장창 문 — 매 프레임 묻지 않게, 6-380). 설치 도구가 넣는다")]
        public ACO_AnimatorMirror BayMirror;
        private bool _selGlobal;
        private bool _selSent;

        /// 모든 화면에서: 조종사가 이 무장을 골라 둔 상태인가(SyncSelected일 때만 갱신).
        public bool IsSelectedGlobal() { return _selGlobal; }

        public void NetSelOn() { if (FromPilot()) { SetSelGlobal(true); } }
        public void NetSelOff() { if (FromPilot()) { SetSelGlobal(false); } }

        /// 무장창 선택 이벤트는 그 기체 조종사(또는 기체 오너)가 보낸 것만 받는다 — 아무나 모든 화면의 문을 여닫지 못하게(2026-11-29 검토).
        private bool FromPilot()
        {
            if (!NetworkCalling.InNetworkCall) { return true; }
            VRCPlayerApi c = NetworkCalling.CallingPlayer;
            if (!Utilities.IsValid(c) || EntityControl == null) { return false; }
            if (Networking.IsOwner(c, EntityControl.gameObject)) { return true; }
            int[] seated = EntityControl.SeatedPlayers;
            int ps = EntityControl.PilotSeat;
            return seated != null && ps >= 0 && ps < seated.Length && seated[ps] == c.playerId;
        }

        private void SetSelGlobal(bool on)
        {
            _selGlobal = on;
            if (SelectedAnimator != null && !string.IsNullOrEmpty(SelectedBool)) { SelectedAnimator.SetBool(SelectedBool, on); }
            if (BayMirror != null) { BayMirror._BayDirty(); }
        }

        /// 조종사 화면: 바뀔 때만 모든 화면에 보낸다(후방석 모듈은 보내지 않는다).
        private void SendSel(bool on)
        {
            if (!SyncSelected || HeadAim || on == _selSent) { return; }
            _selSent = on;
            SendCustomNetworkEvent(NetworkEventTarget.All, on ? nameof(NetSelOn) : nameof(NetSelOff));
        }

        public override void OnPlayerJoined(VRCPlayerApi player)
        {
            // 늦게 들어온 사람: 지금 골라 둔 상태를 다시 보낸다(조종사 화면만)
            if (SyncSelected && _selSent && _pilot && !HeadAim) { SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetSelOn)); }
        }

        /// 후방석(HeadAim) 모듈: 이 화면의 내가 뒷자리에 앉으면 켜고(락온 · 발사 · 락온 표시), 내리면 끈다 — ACO_WsoWeapon이 부른다(로컬).
        public void SetWso(bool on)
        {
            Init();
            if (!HeadAim) { return; }
            if (on)
            {
                if (_pilot && _selected) { return; }
                _pilot = true;
                _selected = true;
                _triggerLastFrame = true;   // 앉는 순간 쥐고 있던 트리거로 바로 쏘지 않는다
                _switchLast = true;         // 표적 전환(왼쪽 트리거 · F)도 같다
                RefreshSelectionVisuals();
                UpdateAmmoVisuals();
                return;
            }
            if (!_pilot && !_selected) { return; }
            _pilot = false;
            _salvoCount = 0;
            _salvoNext = 0;
            Deselect();
        }

        // 특수무장 슬롯(ACO_DFUNC_Special)이 SendCustomEvent로 부른다.
        public void _ACO_Equip() { SetEquipped(true); }
        public void _ACO_Unequip() { SetEquipped(false); }

        /// 데스크톱 키로 이 기능을 선택한다(SaccEntity가 부른다).
        public void KeyboardInput()
        {
            if (EntityControl) { EntityControl.ToggleStickSelection(this); }
        }

        public void SFEXT_G_Explode()
        {
            _ecmUntilMs = 0;
            SetAewsGlow(false);
            StopLaser();
            StopGunPod();
            _salvoCount = 0;
            _salvoNext = 0;
            ResetAmmo();
            if (_selected) { Deselect(); }
        }

        public void SFEXT_G_RespawnButton() { StopLaser(); ResetAmmo(); }

        /// 보급 지점: 한 번에 총 탄수의 10%(최소 1발)씩 채운다. 빈 슬롯부터 즉시 장전된다.
        public void SFEXT_G_ReSupply()
        {
            Init();
            int total = GetAmmo();
            if (total >= MaxAmmo) { return; }
            if (EntityControl) { EntityControl.SetProgramVariable("ReSupplied", (int)EntityControl.GetProgramVariable("ReSupplied") + 1); }

            int add = Mathf.Min(Mathf.Max(Mathf.CeilToInt(MaxAmmo * 0.1f), 1), MaxAmmo - total);
            for (int i = 0; i < _slotLoaded.Length && add > 0; i++)
            {
                if (_slotLoaded[i]) { continue; }
                _slotLoaded[i] = true;
                _slotReadyAt[i] = 0f;
                add--;
            }
            _reserve += add;
            UpdateAmmoVisuals();
        }

        public void SFEXT_G_ReArm() { SFEXT_G_ReSupply(); }

        // ───────────── 강화 (ACO_VehicleUpgrades) ─────────────

        /// 플레이어 강화를 적용한다. 배수는 처음 부를 때의 값(인스펙터 값)이 기준이고, 모두 1을 넣으면 원래대로 돌아간다.
        /// 탑승할 때 내 강화로, 내릴 때 1로 부른다(기체는 여럿이 같이 쓰므로). 쏜 사람 값만 쓰이므로 조종사 화면에서만 부른다.
        /// 잔탄: 늘어난(줄어든) 총 탄수만큼만 더하고 뺀다 — 다시 가득 채우지 않는다. 뺄 탄이 모자라면 빚으로 남겨 다음에 더할 때 먼저 갚는다
        /// (다 쏘고 내렸다 다시 타서 공짜로 채우는 일이 없게).
        /// lockSpeed는 락온 시간을 그만큼 줄인다(2 = 절반), blast는 폭탄/로켓 범위 반경.
        /// seeker = 시커 범위 배수(미사일 추적 각도 MaxTrackingAngle을 키운다 — 락온 각도 LockAngle은 강화하지 않는다).
        public void ApplyUpgrades(float damage, float ammo, float turnRate, float lockSpeed, float lockRange, float seeker, float blast, float reload)
        {
            Init();
            if (!_upgradeBaseSet)
            {
                _upgradeBaseSet = true;
                _baseDamage = Damage;
                _baseMaxAmmo = MaxAmmo;
                _baseTurnRate = TurnRate;
                _baseLockTime = LockTime;
                _baseLockRange = LockRange;
                _baseSplashRadius = SplashRadius;
                _baseReloadTime = SlotReloadTime;
            }
            Damage = _baseDamage * damage;
            TurnRate = _baseTurnRate * turnRate;
            LockTime = _baseLockTime / Mathf.Max(lockSpeed, 0.01f);
            LockRange = RadarDesignate ? _baseLockRange : _baseLockRange * lockRange;   // 피닉스: 30 km 고정(6-415)
            _seekerFactor = seeker;
            SplashRadius = _baseSplashRadius * blast;
            SlotReloadTime = _baseReloadTime / Mathf.Max(reload, 0.01f);   // 이미 장전 중인 슬롯은 다음 장전부터

            int newMax = Mathf.Max(Mathf.RoundToInt(_baseMaxAmmo * ammo), 0);
            int delta = newMax - MaxAmmo;
            MaxAmmo = newMax;
            if (delta > 0)
            {
                int pay = Mathf.Min(delta, _ammoDebt);
                _ammoDebt -= pay;
                _reserve += delta - pay;
                // 빈 슬롯이 있으면 바로 장전을 시작한다.
                for (int i = 0; i < _slotLoaded.Length && _reserve > 0; i++)
                {
                    if (_slotLoaded[i]) { continue; }
                    _reserve--;
                    _slotLoaded[i] = true;
                    _slotReadyAt[i] = Time.time + SlotReloadTime;
                }
            }
            else if (delta < 0)
            {
                int remove = -delta;
                int fromReserve = Mathf.Min(remove, _reserve);
                _reserve -= fromReserve;
                remove -= fromReserve;
                for (int i = _slotLoaded.Length - 1; i >= 0 && remove > 0; i--)
                {
                    if (!_slotLoaded[i]) { continue; }
                    _slotLoaded[i] = false;
                    remove--;
                }
                _ammoDebt += remove;
            }
            UpdateAmmoVisuals();
        }

        // ───────────── 장전 ─────────────

        /// 탄을 가득 채운다. SlotCount/MaxAmmo를 바꾼 뒤에도 부른다(강화 적용).
        public void ResetAmmo()
        {
            int slots = Mathf.Max(SlotCount, 1);
            _slotLoaded = new bool[slots];
            _slotReadyAt = new float[slots];
            int loaded = Mathf.Min(slots, Mathf.Max(MaxAmmo, 0));
            for (int i = 0; i < slots; i++) { _slotLoaded[i] = i < loaded; }
            _reserve = Mathf.Max(MaxAmmo, 0) - loaded;
            _ammoDebt = 0;
            _lastSlot = -1;
            BuildSlotBars(slots);
            UpdateAmmoVisuals();
        }

        /// 슬롯 수만큼 막대를 만든다. 슬롯 수가 같으면 그대로 둔다(격추·리스폰마다 기체 계층을 바꾸지 않게 — 위 풀 설명 참고).
        private void BuildSlotBars(int slots)
        {
            if (!SlotBarTemplate) { return; }
            if (_bars != null && _bars.Length == slots) { return; }
            if (_bars != null)
            {
                for (int i = 0; i < _bars.Length; i++) { if (_bars[i]) { Object.Destroy(_bars[i]); } }
            }

            Transform templateFill = SlotBarTemplate.Find("Fill");
            Transform templateReady = SlotBarTemplate.Find("Ready");
            // SAV HUDText 셰이더는 한 번 그린 픽셀의 스텐실을 지워(StencilOp Zero) 겹친 자리엔 먼저 그린 것만 남는다.
            // 그래서 밝은 것부터 그린다: Ready → Fill → 나머지(배경). 배경이 먼저면 Fill/Ready가 전혀 안 보인다.
            if (templateFill) { templateFill.SetAsFirstSibling(); }
            if (templateReady) { templateReady.SetAsFirstSibling(); }
            if (!templateFill) { templateFill = SlotBarTemplate; }
            _barFillScale = SlotBarVertical ? templateFill.localScale.y : templateFill.localScale.x;
            SlotBarTemplate.gameObject.SetActive(false);

            _bars = new GameObject[slots];
            _barFills = new Transform[slots];
            _barReady = new GameObject[slots];
            for (int i = 0; i < slots; i++)
            {
                GameObject bar = Object.Instantiate(SlotBarTemplate.gameObject);
                Transform t = bar.transform;
                t.SetParent(SlotBarTemplate.parent, false);
                t.localPosition = SlotBarTemplate.localPosition + SlotBarSpacing * i;
                t.localRotation = SlotBarTemplate.localRotation;
                t.localScale = SlotBarTemplate.localScale;
                bar.name = "SlotBar_" + i;
                bar.SetActive(true);

                Transform fill = t.Find("Fill");
                _barFills[i] = fill ? fill : t;
                Transform ready = t.Find("Ready");
                _barReady[i] = ready ? ready.gameObject : null;
                _bars[i] = bar;
            }
            RefreshSelectionVisuals();
            Debug.Log("[ACO] " + gameObject.name + ": HUD 슬롯 막대 " + slots + "개를 만들었습니다(" + SlotBarTemplate.parent.name + ")");
        }

        /// 남은 탄(예비탄 + 장전 중이거나 장전된 탄).
        public int GetAmmo()
        {
            if (_slotLoaded == null) { return 0; }
            int n = _reserve;
            for (int i = 0; i < _slotLoaded.Length; i++) { if (_slotLoaded[i]) { n++; } }
            return n;
        }

        /// 지난번에 쏜 슬롯 다음부터 찾는다 — 좌우 파일런을 번갈아 쏜다.
        private int FindReadySlot()
        {
            if (_slotLoaded == null) { return -1; }
            int n = _slotLoaded.Length;
            float now = Time.time;
            for (int k = 1; k <= n; k++)
            {
                int i = (_lastSlot + k + n) % n;
                if (_slotLoaded[i] && now >= _slotReadyAt[i]) { return i; }
            }
            return -1;
        }

        /// 발사한 슬롯을 비우고, 예비탄이 있으면 장전을 시작한다(모든 클라이언트에서 같은 순서로 실행).
        private void ConsumeSlot(int slot)
        {
            if (_slotLoaded == null || slot < 0 || slot >= _slotLoaded.Length) { return; }
            _lastSlot = slot;
            if (_reserve > 0)
            {
                _reserve--;
                _slotLoaded[slot] = true;
                _slotReadyAt[slot] = Time.time + SlotReloadTime;
            }
            else
            {
                _slotLoaded[slot] = false;
            }
        }

        // ───────────── 매 프레임 ─────────────

        void Update()
        {
            // 레이저 빔은 장착 · 선택과 상관없이 켜진 동안 모든 화면에서 그린다(쏜 뒤 무장을 바꿔도 끝까지)
            if (_initialized && _laserUntilMs != 0) { UpdateLaser(); }
            if (!_initialized || !_equipped) { return; }
            if (AewsMode) { SetAewsGlow(IsEcmActive(Networking.GetServerTimeInMilliseconds())); }
            else if (!EcmMode && !GunPodMode) { UpdateAewsReload(); }
            if (GunPodMode) { UpdateSlotIndicators(); UpdateGunPod(); return; }   // 다이얼에서 골라도 쏘지 않는다(기총과 같이 쏜다)
            UpdateSlotIndicators();
            if (!_pilot || !_selected) { return; }

            bool grounded = !AllowFiringWhenGrounded && SAVControl && (bool)SAVControl.GetProgramVariable("Taxiing");
            // 물에 잠긴 기체는 쏘지 못한다(바다에 떨어져 가라앉는 중·수면 아래 활주)
            grounded |= Submerged();

            if (RadarDesignate) { }   // 락온은 스코프가 넣는다(Designate) — 지상에서도 지정만은 된다(쏘지는 못한다)
            else
            {
                _scanTimer -= Time.deltaTime;
                if (_scanTimer <= 0f)
                {
                    _scanTimer = TARGET_SCAN_INTERVAL;
                    if (grounded) { ClearLock(); }
                    else { ScanTargets(); }
                }
                UpdateLock(Time.deltaTime, grounded);
                if (HeadAim) { UpdateWsoSwitch(grounded); }
            }

            float trigger = Input.GetAxisRaw(LeftDial ? "Oculus_CrossPlatform_PrimaryIndexTrigger" : "Oculus_CrossPlatform_SecondaryIndexTrigger");
            bool pressed = trigger > 0.75f || Input.GetKey(FireKey);
            bool fire = pressed && !grounded && (!_triggerLastFrame || (HoldToFire && Time.time >= _nextHoldFire));
            // 안전지대 안 발사 금지(6-458): 항모 위 호버링으로 보급 · 무적을 받으며 쏘는 것 막기. 락온은 그대로, 이미 쏜 탄 · 연사 나머지는 그대로
            if (fire && SafeZoneOf && SafeZoneOf.IsInSafeZone()) { fire = false; }
            if (fire)
            {
                int launchedBefore = _launchCount;
                TryFire();
                _nextHoldFire = Time.time + FireInterval;
                // 발사 무전: 새로 누른 입력에서 실제로 쐈을 때만(누르고 있는 연사·연사 다음 발은 아님)
                if (!_triggerLastFrame && _launchCount != launchedBefore && Chatter != null && LaunchCall != ACO_LaunchCall.None) { Chatter.CallLaunch((int)LaunchCall); }
            }
            _triggerLastFrame = pressed;

            bool hasAmmo = GetAmmo() > 0;
            bool hasTarget = PrimarySlot() >= 0;
            bool anyLocked = CountLocked() > 0;
            SetSounds(hasAmmo && !hasTarget, hasAmmo && hasTarget && !anyLocked, anyLocked);
            UpdateHud();

            if (CcipReticle && _ordTemplate && _ordTemplate.Acceleration <= 0f)
            {
                _ccipTimer -= Time.deltaTime;
                if (_ccipTimer <= 0f)
                {
                    _ccipTimer = CcipInterval;
                    _ccipValid = !grounded && ComputeCcip();
                }
            }
        }

        /// 락온 칸 배열을 MaxLockTargets에 맞춘다(강화로 칸 수가 바뀌면 다시 만든다).
        private void EnsureLockSlots()
        {
            int n = Mathf.Max(MaxLockTargets, 1);
            if (_lockIdx != null && _lockIdx.Length == n) { return; }
            _lockIdx = new int[n];
            _lockTimer = new float[n];
            _lockDone = new bool[n];
            _lockObscured = new float[n];
            _carryShip = new ACO_Warship[n];
            _carryTimer = new float[n];
            _carryDone = new bool[n];
            _carryAt = new float[n];
            for (int k = 0; k < n; k++) { _lockIdx[k] = -1; }
        }

        /// 표적 i(락온 마커)가 속한 함선 — 함선 부위(포대·스커트·궤도·코어 등)면 그 ACO_Warship, 아니면 null. 한 번 찾으면 기억한다.
        /// 마커가 꺼져 있어도 찾도록 부모를 직접 거슬러 올라간다.
        private ACO_Warship ShipOf(int i)
        {
            if (Targets == null || i < 0 || i >= Targets.Length) { return null; }
            if (_targetShip == null || _targetShip.Length != Targets.Length)
            {
                _targetShip = new ACO_Warship[Targets.Length];
                _targetShipKnown = new bool[Targets.Length];
            }
            if (!_targetShipKnown[i])
            {
                _targetShipKnown[i] = true;
                Transform tr = Targets[i] != null ? Targets[i].transform : null;
                while (tr != null)
                {
                    // 잠수함 SLCM(6-202)은 잠수함 아래에 있지만 따로 나는 미사일 — 함선 부위로 보면 SLCM끼리 락온 진행도가 이어졌다
                    if (tr.GetComponent<ACO_Slcm>() != null) { break; }
                    ACO_Warship w = tr.GetComponent<ACO_Warship>();
                    if (w != null)
                    {
                        // 함선이 아닌 지상 포대(랜스 포대 · 칼리번)는 부위끼리 락온 진행도를 잇지 않는다(사용자 — 부위가 수백 m씩 떨어져 있다)
                        if (w.GetComponent<ACO_Railgun>() == null && w.GetComponent<ACO_LaserTower>() == null) { _targetShip[i] = w; }
                        break;
                    }
                    tr = tr.parent;
                }
            }
            return _targetShip[i];
        }

        /// 칸 k에 표적 i를 새로 넣는다: 같은 함선의 부위에서 막 옮겨 온 거면(CARRY_TIME 안) 락온 진행도를 잇고, 아니면 처음부터.
        private void FillSlot(int k, int i)
        {
            _lockIdx[k] = i;
            _lockObscured[k] = 0f;
            ACO_Warship ship = ShipOf(i);
            if (ship != null && _carryShip[k] == ship && Time.time - _carryAt[k] <= CARRY_TIME)
            {
                _lockTimer[k] = _carryTimer[k];
                _lockDone[k] = _carryDone[k];
            }
            else
            {
                _lockTimer[k] = 0f;
                _lockDone[k] = false;
            }
            _carryShip[k] = null;
        }

        /// 칸마다: 잡고 있는 표적이 아직 각도 안이면 유지하고(락온이 흔들리지 않게), 빈 칸은 아직 안 잡은 표적 중
        /// 기준 방향에 가장 가까운 것으로 채운다. 칸이 하나(일반 미사일)면 가운데에 더 가까운 표적이 생길 때 그쪽으로 옮긴다(CenterSwitchMargin).
        // 후보 목록(2026-11-30 — 미션 중 프레임 드랍): 예전엔 빈 칸마다 · 다시 고를 때마다(PICK_TRIES) 표적 131~395개 전부를 다시 훑었다.
        // 이제 한 번 훑어 후보(켜짐 · 살아 있음 · 사거리 안)와 각도를 모아 두고 칸 채우기 · 가운데 옮기기는 후보만 본다.
        private int[] _candIdx;
        private float[] _candAng;
        private int _candCount;
        private const int LOOKUP_PER_SCAN = 24;   // 처음 켜진 표적의 부모 찾기(GetComponentInParent 두 번)를 한 번 훑을 때 이만큼만 — 미션 시작 때 한 프레임에 몰리지 않게

        private void CollectCandidates(Vector3 origin, Vector3 fwd, float rangeSq)
        {
            _candCount = 0;
            if (_candIdx == null || _candIdx.Length != Targets.Length) { _candIdx = new int[Targets.Length]; _candAng = new float[Targets.Length]; }
            int lookups = 0;
            for (int i = 0; i < Targets.Length; i++)
            {
                GameObject g = Targets[i];
                if (!g || !g.activeInHierarchy) { continue; }
                if (!_targetLooked[i])
                {
                    if (lookups >= LOOKUP_PER_SCAN) { continue; }   // 다음 훑기에서
                    lookups++;
                    LookUpTarget(i);
                }
                SaccEntity e = _targetEntities[i];
                if (e && (e.dead || e == EntityControl)) { continue; }
                ACO_LockGate gate = _targetGates[i];
                if (gate != null && gate.Active && gate.Mode == ACO_LockGate.MODE_BLOCK) { continue; }
                Vector3 d = g.transform.position - origin;
                if (d.sqrMagnitude > rangeSq) { continue; }
                _candIdx[_candCount] = i;
                _candAng[_candCount] = Vector3.Angle(fwd, d);
                _candCount++;
            }
        }

        private void ScanTargets()
        {
            EnsureLockSlots();
            Vector3 origin = GetEyePosition();
            Vector3 fwd = LockForward(origin);
            float rangeSq = LockRange * LockRange;
            CollectCandidates(origin, fwd, rangeSq);

            for (int k = 0; k < _lockIdx.Length; k++)
            {
                int i = _lockIdx[k];
                if (i < 0) { continue; }
                if (!IsCandidate(i, origin, rangeSq) || Vector3.Angle(fwd, Targets[i].transform.position - origin) > LockAngle) { ClearSlot(k); }
            }

            // 단일 락온: 탐색 원 가운데에 확실히 더 가까운 표적이 있으면 그쪽으로 옮긴다(락온 시간은 새로 잰다)
            if (_lockIdx.Length == 1 && _lockIdx[0] >= 0 && CenterSwitchMargin > 0f && !_manualPick)
            {
                int cur = _lockIdx[0];
                float curAngle = Vector3.Angle(fwd, Targets[cur].transform.position - origin);
                float margin = Mathf.Max(CenterSwitchMargin, curAngle * 0.25f);
                int better = -1;
                float betterAngle = curAngle - margin;
                for (int c = 0; c < _candCount; c++)
                {
                    int i = _candIdx[c];
                    float angle = _candAng[c];
                    if (i == cur || angle >= betterAngle || IsSkipped(i)) { continue; }
                    betterAngle = angle;
                    better = i;
                }
                if (better >= 0 && IsHidden(better, origin))
                {
                    MarkHidden(better);
                    better = -1;
                }
                if (better >= 0)
                {
                    // 같은 함선의 부위끼리는 진행도를 그대로 잇는다(부위가 촘촘한 함선에서 표시가 옮겨 다녀도 락온이 다시 시작되지 않게)
                    _carryShip[0] = ShipOf(cur);
                    _carryTimer[0] = _lockTimer[0];
                    _carryDone[0] = _lockDone[0];
                    _carryAt[0] = Time.time;
                    FillSlot(0, better);
                }
            }

            for (int k = 0; k < _lockIdx.Length; k++)
            {
                if (_lockIdx[k] >= 0) { continue; }
                int best = -1;
                for (int attempt = 0; attempt < PICK_TRIES; attempt++)
                {
                    best = -1;
                    float bestAngle = LockAngle;
                    for (int c = 0; c < _candCount; c++)
                    {
                        float angle = _candAng[c];
                        if (angle > bestAngle) { continue; }
                        int i = _candIdx[c];
                        if (IsHeld(i) || IsSkipped(i)) { continue; }
                        bestAngle = angle;
                        best = i;
                    }
                    if (best < 0 || !IsHidden(best, origin)) { break; }
                    MarkHidden(best);
                    best = -1;
                }
                if (best < 0) { break; }
                FillSlot(k, best);
            }
        }

        /// 후방석 표적 전환(6-436 — 사용자 2026-12-07 "왼쪽트리거로 락온 조준점에서 가장가까운 다른타겟으로 전환, 키보드는F"): 누를 때 한 번.
        private void UpdateWsoSwitch(bool grounded)
        {
            bool sw = Input.GetAxisRaw("Oculus_CrossPlatform_PrimaryIndexTrigger") > 0.75f || Input.GetKey(KeyCode.F);
            if (sw && !_switchLast && !grounded) { ManualSwitch(); }
            _switchLast = sw;
        }

        /// 락온 각도 안에서 시선 가운데(조준점)에 가장 가까운, 지금 표적이 아닌 적으로 옮긴다(락온 시간은 처음부터). 다른 적이 없으면 그대로.
        /// 지금 표적이 있었으면 그 표적을 놓칠 때까지 자동 가운데 옮기기를 멈춘다 — 없었으면 자동으로 잡은 것과 같다.
        private void ManualSwitch()
        {
            EnsureLockSlots();
            if (_lockIdx.Length != 1) { return; }
            Vector3 origin = GetEyePosition();
            Vector3 fwd = LockForward(origin);
            CollectCandidates(origin, fwd, LockRange * LockRange);
            int cur = _lockIdx[0];
            int best = -1;
            for (int attempt = 0; attempt < PICK_TRIES; attempt++)
            {
                best = -1;
                float bestAngle = LockAngle;
                for (int c = 0; c < _candCount; c++)
                {
                    float angle = _candAng[c];
                    if (angle > bestAngle) { continue; }
                    int i = _candIdx[c];
                    if (i == cur || IsSkipped(i)) { continue; }
                    bestAngle = angle;
                    best = i;
                }
                if (best < 0 || !IsHidden(best, origin)) { break; }
                MarkHidden(best);
                best = -1;
            }
            if (best < 0) { return; }
            _carryShip[0] = null;   // 같은 함선 부위라도 진행도를 잇지 않는다
            FillSlot(0, best);
            _manualPick = cur >= 0;
        }

        /// 락온 탐색 원의 가운데 방향: CCIP가 보이는 폭탄(LockFromCcip)이면 눈 → CCIP 지점, 아니면 기수(TargetingTransform) 방향.
        private Vector3 LockForward(Vector3 origin)
        {
            if (HeadAim && Utilities.IsValid(_localPlayer)) { return _localPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).rotation * Vector3.forward; }   // 후방석: 시선 방향
            if (LockFromCcip && CcipReticle && _ccipValid)
            {
                Vector3 d = _ccipPoint - origin;
                if (d.sqrMagnitude > 1f) { return d.normalized; }
            }
            return TargetingTransform.forward;
        }

        private bool IsHeld(int i)
        {
            for (int k = 0; k < _lockIdx.Length; k++) { if (_lockIdx[k] == i) { return true; } }
            return false;
        }

        /// 표적 i가 장애물에 가렸는가(UpdateLock과 같은 판정).
        private bool IsHidden(int i, Vector3 origin)
        {
            Vector3 dir = Targets[i].transform.position - origin;
            float dist = dir.magnitude;
            RaycastHit hit;
            return Physics.Raycast(origin, dir, out hit, dist, ObstacleLayers, QueryTriggerInteraction.Ignore) && hit.distance < dist - LOS_TOLERANCE;
        }

        /// 최근에 가려져 있던 표적 — 잠시 후보에서 뺀다.
        private bool IsSkipped(int i)
        {
            return _hiddenUntil != null && i < _hiddenUntil.Length && Time.time < _hiddenUntil[i];
        }

        private void MarkHidden(int i)
        {
            if (_hiddenUntil != null && i >= 0 && i < _hiddenUntil.Length) { _hiddenUntil[i] = Time.time + HIDDEN_SKIP; }
        }

        private bool IsCandidate(int i, Vector3 origin, float rangeSq)
        {
            GameObject g = Targets[i];
            if (!g || !g.activeInHierarchy) { return false; }
            if (!_targetLooked[i]) { LookUpTarget(i); }
            SaccEntity e = _targetEntities[i];
            if (e && (e.dead || e == EntityControl)) { return false; }
            // 어디서도 락온되지 않는 표적(식별된 민간 차량 — 6-270)은 후보에서 뺀다: 칸을 차지하면 테두리만 뜨고 옆의 적으로 넘어가지 않는다.
            // 방향에 따라 풀리는 원뿔 제한(BORDERLESS ECM)은 그대로 후보로 두고 락온 시간만 막는다(UpdateLock).
            ACO_LockGate gate = _targetGates[i];
            if (gate != null && gate.Active && gate.Mode == ACO_LockGate.MODE_BLOCK) { return false; }
            return (g.transform.position - origin).sqrMagnitude <= rangeSq;
        }

        /// 표적 i의 SaccEntity·락온 제한(ACO_LockGate)을 찾는다. 마커가 켜져 있을 때만 — 풀에 꺼져 있던 적(예: 레이저 에이스)은
        /// 시작 때 부모 찾기에 걸리지 않아 ECM이 빠졌다. 처음 켜진 뒤(후보로 볼 때) 한 번 찾는다.
        private void LookUpTarget(int i)
        {
            GameObject g = Targets[i];
            if (!g || !g.activeInHierarchy) { return; }
            _targetLooked[i] = true;
            _targetEntities[i] = g.GetComponentInParent<SaccEntity>();
            _targetGates[i] = g.GetComponentInParent<ACO_LockGate>();
        }

        /// 칸마다 락온 시간을 잰다. 지형에 가리면 잠깐(OBSCURED_GRACE)은 봐주고, 그보다 길면 그 칸을 비운다.
        private void UpdateLock(float dt, bool grounded)
        {
            EnsureLockSlots();
            if (grounded) { ClearLock(); return; }

            Vector3 origin = GetEyePosition();
            Vector3 fwd = LockForward(origin);
            float rangeSq = LockRange * LockRange;
            int primary = PrimarySlot();
            for (int k = 0; k < _lockIdx.Length; k++)
            {
                int i = _lockIdx[k];
                if (i < 0) { continue; }
                if (!IsCandidate(i, origin, rangeSq)) { ClearSlot(k); continue; }

                Vector3 dir = Targets[i].transform.position - origin;
                float dist = dir.magnitude;
                RaycastHit hit;
                bool blocked = Physics.Raycast(origin, dir, out hit, dist, ObstacleLayers, QueryTriggerInteraction.Ignore)
                    && hit.distance < dist - LOS_TOLERANCE;
                _lockObscured[k] = blocked ? _lockObscured[k] + dt : 0f;
                if (_lockObscured[k] > OBSCURED_GRACE)
                {
                    MarkHidden(i);
                    ClearSlot(k);
                    continue;
                }
                if (k == primary) { _targetDir = dir; }

                if (Vector3.Angle(fwd, dir) <= LockAngle && !blocked && (_targetGates[i] == null || _targetGates[i].CanBeLockedFrom(origin)))
                {
                    _lockTimer[k] += dt * (EcmHub != null ? EcmHub.LocalLockFactor : 1f);   // 적 재머 구역 안이면 느리게(6-332)
                    if (_lockTimer[k] >= LockTime) { _lockDone[k] = true; }
                }
                else if (blocked && ShipOf(i) != null) { }   // 함선 부위가 잠깐 가렸다: 진행도를 멈춰 둔다(OBSCURED_GRACE 넘으면 칸을 비우고 진행도는 같은 함선 다른 부위로 넘어간다)
                else
                {
                    _lockTimer[k] = 0f;
                    _lockDone[k] = false;
                }
            }
        }

        private void ClearSlot(int k)
        {
            int i = _lockIdx[k];
            _carryShip[k] = i >= 0 ? ShipOf(i) : null;
            _carryTimer[k] = _lockTimer[k];
            _carryDone[k] = _lockDone[k];
            _carryAt[k] = Time.time;
            _lockIdx[k] = -1;
            _lockTimer[k] = 0f;
            _lockDone[k] = false;
            _lockObscured[k] = 0f;
            if (k == 0) { _manualPick = false; }   // 손으로 고른 표적을 놓쳤다 — 다시 자동(6-436)
        }

        private void ClearLock()
        {
            EnsureLockSlots();
            for (int k = 0; k < _lockIdx.Length; k++)
            {
                ClearSlot(k);
                _carryShip[k] = null;   // 무장을 바꾸거나 다 놓았다 — 진행도를 넘기지 않는다
            }
        }

        /// 주 표적 칸 = 처음으로 채워진 칸. 없으면 -1.
        private int PrimarySlot()
        {
            if (_lockIdx == null) { return -1; }
            for (int k = 0; k < _lockIdx.Length; k++) { if (_lockIdx[k] >= 0) { return k; } }
            return -1;
        }

        private int CountLocked()
        {
            if (_lockIdx == null) { return 0; }
            int n = 0;
            for (int k = 0; k < _lockIdx.Length; k++) { if (_lockIdx[k] >= 0 && _lockDone[k]) { n++; } }
            return n;
        }

        /// 락온 완료된 n번째 표적 번호.
        private int LockedTargetAt(int n)
        {
            for (int k = 0; k < _lockIdx.Length; k++)
            {
                if (_lockIdx[k] < 0 || !_lockDone[k]) { continue; }
                if (n == 0) { return _lockIdx[k]; }
                n--;
            }
            return -1;
        }

        // ───────────── 발사 ─────────────

        // ───────────── 전자전 ─────────────

        private int _ecmUntilMs;   // 재밍이 끝나는 서버 시각(0 = 꺼짐)

        /// 조종사: 준비됐으면 모두에게 재밍을 켠다 — 판정(미사일·락온·포대)이 클라이언트마다 다르므로 모두 알아야 한다.
        private void TryEcm()
        {
            if (FindReadySlot() < 0) { return; }
            _launchCount++;
            SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetEcm));
        }

        public void NetEcm()
        {
            Init();
            _ecmUntilMs = Networking.GetServerTimeInMilliseconds() + Mathf.RoundToInt(EcmDuration * 1000f);
            if (_slotReadyAt != null && _slotReadyAt.Length > 0) { _slotReadyAt[0] = Time.time + EcmDuration + SlotReloadTime; }
            if (EcmHub != null)
            {
                EcmHub.NotifyEcm(_ecmUntilMs);
                if (AewsMode) { EcmHub.NotifyAews(_ecmUntilMs); }
            }
        }

        // ───────────── AEWS (6-471) ─────────────
        private bool _aewsGlowOn;
        private bool _aewsBoost;
        private float _aewsCheck;

        /// AEWS 발광 띠: 켜진 동안만(바뀔 때만 SetActive).
        private void SetAewsGlow(bool on)
        {
            if (on == _aewsGlowOn || AewsGlows == null) { return; }
            _aewsGlowOn = on;
            for (int i = 0; i < AewsGlows.Length; i++) { if (AewsGlows[i] && AewsGlows[i].activeSelf != on) { AewsGlows[i].SetActive(on); } }
        }

        /// 지금 이 기체가 켜진 아군 AEWS 구역 안인가(켜진 AEWS가 없으면 거리를 재지 않는다).
        private bool InAewsNow()
        {
            return EcmHub != null && EcmHub.AnyAews() && _vehicleTransform != null && EcmHub.InAews(_vehicleTransform.position);
        }

        /// 아군 AEWS 구역 안에 있는 동안 장전 중인 슬롯이 AewsReloadSpeed배로 찬다(모든 화면 — 장전 표시 · 포드 모형이 같게).
        /// 남은 시간이 SlotReloadTime 안일 때만(레이저 빔이 켜진 시간은 그대로). ECM · AEWS 자신은 부르지 않는다.
        private void UpdateAewsReload()
        {
            if (EcmHub == null || _slotLoaded == null || _slotReadyAt == null) { return; }
            if (!EcmHub.AnyAews()) { _aewsBoost = false; return; }
            _aewsCheck -= Time.deltaTime;
            if (_aewsCheck <= 0f)
            {
                _aewsCheck = 0.25f;
                _aewsBoost = _vehicleTransform != null && EcmHub.InAews(_vehicleTransform.position);
            }
            if (!_aewsBoost) { return; }
            float now = Time.time;
            float extra = Time.deltaTime * (EcmHub.AewsReloadSpeed - 1f);
            if (extra <= 0f) { return; }
            for (int i = 0; i < _slotLoaded.Length; i++)
            {
                if (!_slotLoaded[i]) { continue; }
                float left = _slotReadyAt[i] - now;
                if (left > 0f && left <= SlotReloadTime) { _slotReadyAt[i] -= Mathf.Min(extra, left); }
            }
        }

        public bool IsEcmActive(int now) { return _ecmUntilMs != 0 && _ecmUntilMs - now > 0; }

        // ───────────── 레이저 (6-357) ─────────────

        private const byte LASER_WEAPON_TYPE = 2;   // 플레이어 무기(< NPC_WEAPON_OFFSET) — 작전판 격추 집계는 미사일과 같다
        private int _laserUntilMs;    // 빔이 꺼지는 서버 시각(0 = 꺼짐)
        private int _laserAim = -1;   // 조준 보정 표적(Targets 번호, -1 = 없음) — 쏜 사람이 바뀔 때마다 알린다
        private int _laserSentAim = -2;
        private int _laserAim2 = -1;  // 두 번째 빔(LaserBeam2)의 조준 보정 표적
        private int _laserSentAim2 = -2;
        private float _laserTickTimer;

        /// 조종사: 준비된 탄이 있고 빔이 꺼져 있으면 모두에게 켠다(연출은 모든 화면, 피해는 쏜 사람 화면).
        private void TryLaser()
        {
            if (_laserUntilMs != 0 && _laserUntilMs - Networking.GetServerTimeInMilliseconds() > 0) { return; }
            if (FindReadySlot() < 0) { return; }
            _launchCount++;
            SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetLaser));
        }

        public void NetLaser()
        {
            Init();
            _laserUntilMs = Networking.GetServerTimeInMilliseconds() + Mathf.RoundToInt(LaserDuration * 1000f);
            if (_laserUntilMs == 0) { _laserUntilMs = 1; }
            ConsumeSlot(0);
            // 다음 사용 = 빔이 끝난 뒤 재충전(남은 탄이 있으면)
            if (_slotLoaded != null && _slotLoaded.Length > 0 && _slotLoaded[0]) { _slotReadyAt[0] = Time.time + LaserDuration + SlotReloadTime; }
            _laserAim = -1;
            _laserSentAim = -2;
            _laserAim2 = -1;
            _laserSentAim2 = -2;
            _laserTickTimer = 0f;
            if (LaserBeam) { LaserBeam.Length = LaserRange; LaserBeam.SetFiring(true); }
            if (LaserBeam2) { LaserBeam2.Length = LaserRange; LaserBeam2.SetFiring(true); }
            if (LaserSound) { LaserSound.Play(); }
            if (LaserGlow) { LaserGlow.SetActive(true); }
            if (LaserGlow2) { LaserGlow2.SetActive(true); }
            UpdateAmmoVisuals();
        }

        /// 쏜 사람이 조준 보정 표적이 바뀌었을 때 보낸다 — 다른 화면의 빔도 같은 쪽으로 꺾여 보이게.
        [NetworkCallable(10)]
        public void NetLaserAim(ushort target)
        {
            _laserAim = target == NO_TARGET ? -1 : target;
        }

        /// 두 번째 빔(TLP-D)의 조준 보정 표적 — NetLaserAim과 같다.
        [NetworkCallable(10)]
        public void NetLaserAim2(ushort target)
        {
            _laserAim2 = target == NO_TARGET ? -1 : target;
        }

        // ───────────── 건 포드 (GPOD) ─────────────

        private Transform[] _podMz;        // 포드 탄을 붙여 둔 총구(형식이 바뀌면 LaunchPoints가 바뀐다)
        private Transform[] _podBarrel;    // 총구와 같은 포드의 포신 묶음
        private int _podFire = -1;         // 지금 넣어 둔 방출 상태(-1 = 아직)
        private bool[] _podActive;         // 넣어 둔 켜짐 상태(원본 파티클 — 조종사 탄은 조종사 화면에서만 켜진다)
        private float _podSpin;            // 포신 회전 속도 비율(0~1)

        /// 장착된 동안 모든 화면: 총구 따라가기 · 원본 파티클 켜짐 따라가기 · 기총이 쏘는 동안 방출 · 포신 회전.
        /// 바뀔 때만 파티클을 건드린다(프레임마다 비교 몇 번).
        private void UpdateGunPod()
        {
            int ns = PodGunSources != null ? PodGunSources.Length : 0;
            if (PodGun == null || ns == 0 || PodParticles == null || LaunchPoints == null) { return; }
            int np = Mathf.Min(PodParticles.Length / ns, LaunchPoints.Length);
            if (_podMz == null || _podMz.Length != np) { _podMz = new Transform[np]; _podBarrel = new Transform[np]; _podFire = -1; }
            if (_podActive == null || _podActive.Length != ns) { _podActive = new bool[ns]; _podFire = -1; }

            // F-35B: 기총을 고른 동안 무장창 문 · 레일(조종사 화면이 바뀔 때만 모든 화면에 알린다 — 늦게 온 사람은 OnPlayerJoined)
            if (_pilot && SyncSelected && !HeadAim) { object gs = PodGun.GetProgramVariable("Selected"); SendSel(gs != null && (bool)gs); }

            // 총구가 바뀌었으면(처음 · 형식 전환) 탄을 그 아래로 옮기고 기총과 같은 방향(평행)으로
            bool moved = false;
            for (int p = 0; p < np; p++)
            {
                Transform mz = LaunchPoints[p];
                if (mz == _podMz[p]) { continue; }
                _podMz[p] = mz;
                _podBarrel[p] = null;
                if (mz == null) { continue; }
                Transform body = mz.parent;
                if (body != null && body.parent != null) { _podBarrel[p] = body.parent.Find(PodBarrelName); }
                for (int k = 0; k < ns; k++)
                {
                    ParticleSystem ps = PodParticles[p * ns + k];
                    ParticleSystem src = PodGunSources[k];
                    if (ps == null) { continue; }
                    Transform t = ps.transform;
                    t.SetParent(mz, false);
                    t.localPosition = Vector3.zero;
                    t.rotation = src != null ? src.transform.rotation : mz.rotation;
                }
                moved = true;
            }

            // 원본 파티클 켜짐(조종사 탄은 SAV가 조종사 화면에서만 켠다)
            bool activeChanged = false;
            for (int k = 0; k < ns; k++)
            {
                ParticleSystem src = PodGunSources[k];
                bool a = src != null && src.gameObject.activeSelf;
                if (a != _podActive[k]) { _podActive[k] = a; activeChanged = true; }
            }

            bool railOk = BayMirror == null || !BayMirror.gameObject.activeInHierarchy || BayMirror.GetRailDeploy() >= 0.999f;
            bool fire = PodGun._firing && railOk;
            int f = fire ? 1 : 0;
            if (f != _podFire || moved || activeChanged)
            {
                _podFire = f;
                for (int p = 0; p < np; p++)
                {
                    for (int k = 0; k < ns; k++)
                    {
                        ParticleSystem ps = PodParticles[p * ns + k];
                        if (ps == null) { continue; }
                        GameObject go = ps.gameObject;
                        if (go.activeSelf != _podActive[k]) { go.SetActive(_podActive[k]); }
                        // 쏘기 시작할 때 기총과 다시 평행으로(F-35B 레일은 내려오며 포드 각도가 바뀐다)
                        if (fire && PodGunSources[k] != null) { ps.transform.rotation = PodGunSources[k].transform.rotation; }
                        ParticleSystem.EmissionModule em = ps.emission;
                        em.enabled = fire;
                    }
                }
            }

            // 포신: 쏘는 동안 PodSpinTime에 걸쳐 최고 속도로, 멈추면 같은 시간에 걸쳐 선다
            float dt = Time.deltaTime;
            float step = dt / Mathf.Max(PodSpinTime, 0.05f);
            _podSpin = fire ? Mathf.Min(1f, _podSpin + step) : Mathf.Max(0f, _podSpin - step);
            if (_podSpin > 0f)
            {
                float deg = PodSpinSpeed * _podSpin * dt;
                for (int p = 0; p < np; p++) { if (_podBarrel[p] != null) { _podBarrel[p].Rotate(PodBarrelAxis, deg, Space.Self); } }
            }
        }

        /// 포드 탄 방출을 끈다(하차 · 격추 · 장착 해제 — Update가 멈추기 전에).
        private void StopGunPod()
        {
            _podSpin = 0f;
            if (!GunPodMode || PodParticles == null) { return; }
            _podFire = -1;
            for (int i = 0; i < PodParticles.Length; i++)
            {
                ParticleSystem ps = PodParticles[i];
                if (ps == null) { continue; }
                ParticleSystem.EmissionModule em = ps.emission;
                em.enabled = false;
            }
        }

        private void StopLaser()
        {
            if (LaserGlow && LaserGlow.activeSelf) { LaserGlow.SetActive(false); }
            if (LaserGlow2 && LaserGlow2.activeSelf) { LaserGlow2.SetActive(false); }
            if (_laserUntilMs == 0) { return; }
            _laserUntilMs = 0;
            _laserAim = -1;
            _laserAim2 = -1;
            if (LaserBeam) { LaserBeam.SetFiring(false); }
            if (LaserBeam2) { LaserBeam2.SetFiring(false); }
            if (LaserSound) { LaserSound.Stop(); }
        }

        /// 빔이 켜진 동안 매 프레임(모든 화면): 방향(기수 + 조준 보정) · 연출 위치, 틱마다 닿은 곳(연출 길이) — 쏜 사람은 피해도.
        private void UpdateLaser()
        {
            if (_laserUntilMs - Networking.GetServerTimeInMilliseconds() <= 0 || (EntityControl && EntityControl.dead)) { StopLaser(); return; }

            // 쏜 사람: 락온(즉시)으로 잡은 표적이 조준 보정 표적 — 바뀌면 알린다
            bool dual = LaserBeam2 != null;
            if (_pilot)
            {
                int aim = -1, aim2 = -1;
                if (_selected && _lockIdx != null)
                {
                    if (dual)
                    {
                        // 두 빔(TLP-D): 칸 0 → 왼쪽, 칸 1 → 오른쪽. 한 칸만 잡혔으면 두 빔 모두 그 표적
                        int a0 = _lockIdx.Length > 0 && _lockIdx[0] >= 0 && _lockDone[0] ? _lockIdx[0] : -1;
                        int a1 = _lockIdx.Length > 1 && _lockIdx[1] >= 0 && _lockDone[1] ? _lockIdx[1] : -1;
                        aim = a0 >= 0 ? a0 : a1;
                        aim2 = a1 >= 0 ? a1 : a0;
                    }
                    else
                    {
                        int p = PrimarySlot();
                        if (p >= 0 && _lockDone[p]) { aim = _lockIdx[p]; }
                    }
                }
                _laserAim = aim;
                if (aim != _laserSentAim)
                {
                    _laserSentAim = aim;
                    SendCustomNetworkEvent(NetworkEventTarget.Others, nameof(NetLaserAim), aim < 0 ? NO_TARGET : (ushort)aim);
                }
                if (dual)
                {
                    _laserAim2 = aim2;
                    if (aim2 != _laserSentAim2)
                    {
                        _laserSentAim2 = aim2;
                        SendCustomNetworkEvent(NetworkEventTarget.Others, nameof(NetLaserAim2), aim2 < 0 ? NO_TARGET : (ushort)aim2);
                    }
                }
            }

            Vector3 fwd = TargetingTransform ? TargetingTransform.forward : _vehicleTransform.forward;
            Vector3 from = GetLaunchPoint(0).position;
            Vector3 dir = LaserDir(from, fwd, _laserAim);
            if (LaserBeam) { LaserBeam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(dir, _vehicleTransform.up)); }
            Vector3 from2 = from, dir2 = dir;
            if (dual)
            {
                from2 = GetLaunchPoint(1).position;
                dir2 = LaserDir(from2, fwd, _laserAim2);
                LaserBeam2.transform.SetPositionAndRotation(from2, Quaternion.LookRotation(dir2, _vehicleTransform.up));
            }

            _laserTickTimer -= Time.deltaTime;
            if (_laserTickTimer > 0f) { return; }
            _laserTickTimer += Mathf.Max(LaserTick, 0.02f);
            if (_laserTickTimer < 0f) { _laserTickTimer = 0f; }
            LaserTrace(from, dir, LaserBeam);
            if (dual) { LaserTrace(from2, dir2, LaserBeam2); }
        }

        /// 빔 방향: 조준 보정 표적(Targets 번호)이 기수 LockAngle(+0.5° 여유) · 사거리 안이면 그쪽, 아니면 기수 정면.
        private Vector3 LaserDir(Vector3 from, Vector3 fwd, int aim)
        {
            if (aim >= 0 && Targets != null && aim < Targets.Length && Targets[aim] && Targets[aim].activeInHierarchy)
            {
                Vector3 d = Targets[aim].transform.position - from;
                float dist = d.magnitude;
                // 락온은 눈 기준 — 발사 지점과의 차이만큼 조금 넉넉하게
                if (dist > 1f && dist <= LaserRange && Vector3.Angle(fwd, d) <= LockAngle + 0.5f) { return d / dist; }
            }
            return fwd;
        }

        /// 빔 선을 따라 첫 적(SaccTarget)을 찾는다: 지형에서 끊기고, 내 기체 · 아군 호위 대상 · 아군 편대는 지나간다.
        /// 모든 화면이 연출 길이를 맞추고, 쏜 사람 화면만 피해를 넣는다.
        private void LaserTrace(Vector3 from, Vector3 dir, ACO_NPCLaser beam)
        {
            float maxDist = LaserRange;
            RaycastHit block;
            bool terrain = Physics.Raycast(from, dir, out block, LaserRange, ObstacleLayers, QueryTriggerInteraction.Ignore);
            if (terrain) { maxDist = block.distance; }

            RaycastHit[] hits = Physics.SphereCastAll(from, LaserRadius, dir, maxDist, LaserHitLayers, QueryTriggerInteraction.Collide);
            SaccTarget best = null;
            float bestDist = maxDist;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider c = hits[i].collider;
                if (!c) { continue; }
                float d = hits[i].distance;
                if (d >= bestDist) { continue; }
                if (EntityControl && c.transform.IsChildOf(EntityControl.transform)) { continue; }
                SaccTarget t = c.GetComponentInParent<SaccTarget>();
                if (!t || t.Health <= 0f) { continue; }
                ACO_EscortUnit escort = c.GetComponentInParent<ACO_EscortUnit>();
                if (escort != null && !escort.Hostile) { continue; }
                if (c.GetComponentInParent<ACO_Wingman>() != null) { continue; }   // 아군 편대(6-273)
                best = t;
                bestDist = d;
            }

            if (beam)
            {
                beam.Length = Mathf.Max(bestDist, 1f);
                if (best != null && beam.Sparks)
                {
                    var emit = new ParticleSystem.EmitParams();
                    emit.position = from + dir * bestDist;
                    emit.applyShapeToPosition = true;
                    beam.Sparks.Emit(emit, 3);
                }
            }

            if (best == null || !_pilot) { return; }
            FixStaleDead(best);
            best.LastHitByPlayer = _localPlayer;
            best.LastHitWeaponType = LASER_WEAPON_TYPE;
            best.WeaponDamageTarget(LaserDps * Mathf.Max(LaserTick, 0.02f), gameObject, LASER_WEAPON_TYPE);
        }

        /// 비행 HUD의 잔탄 칸: 일반 무장은 잔탄, ECM은 켜진 시간·재충전 시간·준비 완료.
        public string GetHudCount()
        {
            if (GunPodMode) { return "LINK"; }   // 잔량 = 기총 사격 시간(기총 칸)
            if (LaserMode)
            {
                // 켜져 있으면 남은 초, 재충전 중이면 +초, 아니면 남은 탄
                int on = _laserUntilMs - Networking.GetServerTimeInMilliseconds();
                if (_laserUntilMs != 0 && on > 0) { return "ON " + Mathf.CeilToInt(on * 0.001f); }
                int ammo = GetAmmo();
                float cool = ammo > 0 && _slotReadyAt != null && _slotReadyAt.Length > 0 ? _slotReadyAt[0] - Time.time : 0f;
                return cool > 0f ? "+" + Mathf.CeilToInt(cool) : ammo.ToString();
            }
            if (!EcmMode) { return GetAmmo().ToString(); }
            int left = _ecmUntilMs - Networking.GetServerTimeInMilliseconds();
            if (_ecmUntilMs != 0 && left > 0) { return "ON " + Mathf.CeilToInt(left * 0.001f); }
            float wait = _slotReadyAt != null && _slotReadyAt.Length > 0 ? _slotReadyAt[0] - Time.time : 0f;
            return wait > 0f ? "+" + Mathf.CeilToInt(wait) : "RDY";
        }

        private Collider[] _waterHits = new Collider[2];
        private float _waterTimer;
        private bool _submerged;

        /// 기체(발사 지점)가 바다 트리거 상자 안인가 — 0.2초마다 잰다.
        private bool Submerged()
        {
            _waterTimer -= Time.deltaTime;
            if (_waterTimer > 0f) { return _submerged; }
            _waterTimer = 0.2f;
            if (WaterLayers.value == 0) { _submerged = false; return false; }
            Vector3 p = GetLaunchPoint(0).position;
            _submerged = Physics.OverlapSphereNonAlloc(p, 0.5f, _waterHits, WaterLayers.value, QueryTriggerInteraction.Collide) > 0;
            return _submerged;
        }

        private void TryFire()
        {
            if (EcmMode) { TryEcm(); return; }
            if (LaserMode) { TryLaser(); return; }
            if (_salvoNext < _salvoCount) { return; }   // 연사 중
            EnsureLockSlots();
            int lockedCount = CountLocked();
            if (lockedCount == 0 && !AllowUnguidedFire && !AutoTargetNearest) { return; }

            if (MaxLockTargets <= 1)
            {
                int slot = FindReadySlot();
                if (slot < 0) { return; }
                int primary = PrimarySlot();
                int target = primary >= 0 && _lockDone[primary] ? _lockIdx[primary] : -1;
                if (target < 0 && AutoTargetNearest) { target = NearestTarget(); }
                if (target < 0 && !AllowUnguidedFire) { return; }
                SendLaunch(target >= 0 ? (ushort)target : NO_TARGET, slot);
            }
            else
            {
                // 일제 발사: 표적마다 한 발(OneMissilePerTarget) 또는 장전된 슬롯 전부를 락온한 표적들에 차례로 나눠 준다.
                // 락온이 없으면(무유도 허용 시) 한 발 또는 전부를 직진으로.
                int limit = OneMissilePerTarget ? Mathf.Max(lockedCount, 1) : _slotLoaded.Length;
                int fired = 0;
                float now = Time.time;
                bool ripple = SalvoInterval > 0f && !OneMissilePerTarget;
                if (ripple && (_salvoSlot == null || _salvoSlot.Length < _slotLoaded.Length))
                {
                    _salvoSlot = new int[_slotLoaded.Length];
                    _salvoTarget = new int[_slotLoaded.Length];
                }
                for (int slot = 0; slot < _slotLoaded.Length && fired < limit; slot++)
                {
                    if (!_slotLoaded[slot] || now < _slotReadyAt[slot]) { continue; }
                    int target = lockedCount > 0 ? LockedTargetAt(fired % lockedCount) : -1;
                    if (ripple)
                    {
                        _salvoSlot[fired] = slot;
                        _salvoTarget[fired] = target;
                    }
                    else { SendLaunch(target >= 0 ? (ushort)target : NO_TARGET, slot); }
                    fired++;
                }
                if (fired == 0) { return; }
                if (ripple)
                {
                    // 첫 발은 지금, 나머지는 SalvoInterval마다(_SalvoStep)
                    _salvoCount = fired;
                    _salvoNext = 0;
                    _SalvoStep();
                }
            }
            if (EntityControl && !HeadAim) { EntityControl.SendEventToExtensions("SFEXT_O_AAMLaunch"); }   // 후방석은 기체 오너가 아니다(조종사 쪽 확장 이벤트를 부르지 않는다)
        }

        /// 연사 한 발: 미리 고른 슬롯이 아직 장전돼 있으면 쏘고, 남았으면 SalvoInterval 뒤에 다시. 내리거나 격추되면 멈춘다(위에서 0으로).
        public void _SalvoStep()
        {
            if (_salvoNext >= _salvoCount) { return; }
            int slot = _salvoSlot[_salvoNext];
            int target = _salvoTarget[_salvoNext];
            _salvoNext++;
            if (_pilot && slot < _slotLoaded.Length && _slotLoaded[slot]) { SendLaunch(target >= 0 ? (ushort)target : NO_TARGET, slot); }
            if (_salvoNext < _salvoCount) { SendCustomEventDelayedSeconds(nameof(_SalvoStep), SalvoInterval); }
            else
            {
                _salvoCount = 0;
                _salvoNext = 0;
            }
        }

        /// AutoTargetNearest: LockRange 안에서 가장 가까운 표적(방향·시야 무관). 없으면 -1.
        private int NearestTarget()
        {
            Vector3 origin = GetEyePosition();
            float rangeSq = LockRange * LockRange;
            int best = -1;
            float bestSq = rangeSq;
            for (int i = 0; i < Targets.Length; i++)
            {
                if (!IsCandidate(i, origin, rangeSq)) { continue; }
                float d = (Targets[i].transform.position - origin).sqrMagnitude;
                if (d >= bestSq) { continue; }
                bestSq = d;
                best = i;
            }
            return best;
        }

        /// 비행 성능과 폭발 반경은 이벤트에 실어 보낸다 — 강화 값이 다른 클라이언트에 없어도 같은 궤적·같은 폭발 범위 표시로 보인다.
        /// 유도 방식·비례항법 상수는 강화로 바뀌지 않으므로 보내지 않고 받는 쪽이 자기 무장 값을 쓴다.
        private void SendLaunch(ushort target, int slot)
        {
            _launchCount++;
            bool aews = InAewsNow();
            float turn = aews ? TurnRate * EcmHub.AewsTurnFactor : TurnRate;
            float seeker = aews ? Mathf.Min(GetSeekerAngle() * EcmHub.AewsSeekerFactor, 180f) : GetSeekerAngle();
            if (_ordTemplate)
            {
                // 폭탄/로켓: SAV처럼 슬롯과 비행 성능만 보낸다. 받은 쪽은 자기 화면의 기체 발사 지점과 동기화 속도(CurrentVel)에서
                // 쏜다 — 이벤트가 오는 동안 기체가 앞으로 간 만큼 궤적이 조금 어긋나지만(연출만), 피해는 쏜 사람 화면 기준이라 판정엔 영향이 없다.
                // 유도 로켓·폭탄(TargetLayers가 있는 무장)은 락온한 표적 번호와 선회율·시커 범위도 보낸다. 무유도면 표적 없음.
                SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetLaunchOrdnance), (byte)slot, MaxSpeed, Acceleration, SplashRadius,
                    target, turn, seeker);
                return;
            }
            SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetLaunch),
                target, (byte)slot, MaxSpeed, Acceleration, turn, ProximityRadius, MissileSplash ? SplashRadius : 0f, seeker);
        }

        /// 이번 발사의 시커 범위(도): 미사일 기본 MaxTrackingAngle × 시커 범위 강화, 단 락온 각도(LockAngle)보다 좁지 않게(락온한 표적을 쏘자마자 놓치지 않게), 최대 180.
        public float GetSeekerAngle()
        {
            return Mathf.Min(Mathf.Max(_baseSeeker * _seekerFactor, LockAngle), 180f);
        }

        // 로켓 연사는 초당 10발 이상이므로 한도를 넉넉히 둔다(최대 100).
        [NetworkCallable(60)]
        public void NetLaunchOrdnance(byte slot, float maxSpeed, float acceleration, float splash, ushort target, float turnRate, float seeker)
        {
            Init();
            ConsumeSlot(slot);
            UpdateAmmoVisuals();

            if (LaunchSound && LaunchSound.clip) { LaunchSound.PlayOneShot(LaunchSound.clip); }
            PlayLaunchFlash(slot);
            if (WeaponAnimator && AnimFiredTriggerName != string.Empty) { WeaponAnimator.SetTrigger(AnimFiredTriggerName); }
            if (!Missile) { return; }

            Transform launchPoint = GetLaunchPoint(slot);
            GameObject m = TakeFromPool();
            if (WorldParent) { m.transform.SetParent(WorldParent); }
            else { m.transform.SetParent(null); }
            m.transform.SetPositionAndRotation(launchPoint.position, LaunchVehicleForward && _vehicleTransform ? _vehicleTransform.rotation : launchPoint.rotation);

            ACO_Ordnance ordnance = m.GetComponent<ACO_Ordnance>();
            if (!ordnance) { m.SetActive(false); return; }
            bool isShooter = NetworkCalling.CallingPlayer != null && NetworkCalling.CallingPlayer.isLocal;
            ordnance.EntityControl = EntityControl;
            ordnance.LaunchVelocity = InheritedVelocity(ordnance);
            ordnance.PoolParent = null;
            ordnance.PoolOwner = this;
            ordnance.IsShooter = isShooter;
            ordnance.HitWatch = HitWatch;
            ordnance.MaxSpeed = maxSpeed;
            ordnance.Acceleration = acceleration;
            ordnance.ProximityRadius = ProximityAnyEnemy ? ProximityRadius : 0f;   // 강화되지 않아 받는 쪽 무장 값
            // 유도(LGR·LGB): 락온한 표적을 쫓는다. 표적 근접 폭발 반경은 무장 ProximityRadius(강화되지 않아 받는 쪽 값)
            ordnance.GuideTarget = target != NO_TARGET && target < Targets.Length && Targets[target] ? Targets[target].transform : null;
            ordnance.GuideTurnRate = turnRate;
            ordnance.GuideSeekerAngle = seeker;
            ordnance.GuideProximity = ProximityAnyEnemy ? 0f : ProximityRadius;
            // 반경은 쏜 사람 값(강화 반영)을 모든 화면에 — 폭발 범위 표시용. 범위 피해 자체는 쏜 사람 화면에서만 준다(IsShooter).
            ordnance.SplashRadius = splash;
            // 피해는 쏜 사람의 값만 쓰인다.
            if (isShooter)
            {
                ordnance.Damage = Damage;
                ordnance.MinSplashFraction = MinSplashFraction;
                ordnance.FullPartSplash = FullPartSplash;
            }

            m.SetActive(true);
            ordnance.EnableWeapon();
            // 관전 폭탄 컷(6-405): 추진 없는 탄(UGB · LGB — CCIP와 같은 기준)만. 로켓은 뺀다. 관전이 꺼져 있으면 바로 돌아온다
            if (Spectator && acceleration <= 0f) { Spectator.NotifyBomb(ordnance); }
        }

        /// 지금 투하하면 떨어질 지점. 폭탄과 같은 식(중력 → 공기 저항 → 이동)으로 앞으로 굴려 지형/물에 닿는 곳을 찾는다.
        /// 유닛 히트박스(17)는 빼고 지형만 본다 — 내 기체에 걸리지 않게, 그리고 지면에 떨어지는 지점이 기준이다.
        private bool ComputeCcip()
        {
            int slot = FindReadySlot();
            Transform lp = GetLaunchPoint(slot >= 0 ? slot : 0);
            Vector3 pos = lp.position;
            Vector3 vel = InheritedVelocity(_ordTemplate) + lp.forward * _ordTemplate.LaunchSpeed;
            // 물(바다)은 트리거 상자라 트리거까지 따로 본다(폭탄 ACO_Ordnance와 같은 규칙) — 바다 위에선 해저가 아니라 수면이 낙하 지점
            int water = _ordTemplate.WaterLayers.value;
            int mask = _ordTemplate.HitLayers.value & ~(1 << 17) & ~water;
            // 폭탄(ACO_Ordnance)과 같은 고정 간격 h의 궤적: v(n+1) = a·(v(n) + G), x(n+1) = x(n) + h·v(n+1)  (G = 중력·h, a = 1 − 공기저항·h).
            // n번째 위치를 수식으로 바로 구해 표본점 사이를 선으로 검사한다 — 실제 폭탄과 같은 궤적이고 반복 수는 적다.
            float h = ACO_Ordnance.FLIGHT_STEP;
            Vector3 gStep = Physics.gravity * (_ordTemplate.GravityScale * h);
            float a = _ordTemplate.Drag > 0f ? Mathf.Max(1f - _ordTemplate.Drag * h, 0f) : 1f;
            Vector3 prev = pos;
            int n = 0;
            // 폭탄 수명까지만 예측한다 — 그 뒤엔 공중에서 터지므로 조준점이 있으면 안 된다(6-349)
            float maxTime = _ordTemplate.MaxLifetime > 0f ? _ordTemplate.MaxLifetime : CcipMaxTime;
            int maxSteps = Mathf.CeilToInt(maxTime / h);
            while (n < maxSteps)
            {
                // 처음엔 잘게(가까운 지면), 나중엔 크게 — 높은 고도에서도 선 검사 수를 줄인다.
                n += n * h < 3f ? 5 : (n * h < 15f ? 12 : 24);
                Vector3 next = TrajectoryPoint(pos, vel, gStep, a, h, n);
                RaycastHit hit;
                RaycastHit sea;
                bool hitGround = Physics.Linecast(prev, next, out hit, mask, QueryTriggerInteraction.Ignore);
                bool hitSea = Physics.Linecast(prev, next, out sea, water, QueryTriggerInteraction.Collide);
                if (hitSea && (!hitGround || sea.distance <= hit.distance))
                {
                    _ccipPoint = sea.point;
                    return true;
                }
                if (hitGround)
                {
                    _ccipPoint = hit.point;
                    return true;
                }
                prev = next;
            }
            return false;
        }

        /// 고정 간격 궤적의 n번째 위치(위 점화식의 닫힌 꼴).
        private Vector3 TrajectoryPoint(Vector3 x0, Vector3 v0, Vector3 gStep, float a, float h, int n)
        {
            if (a >= 0.999999f) { return x0 + h * (n * v0 + gStep * (n * (n + 1) * 0.5f)); }
            Vector3 vInf = gStep * (a / (1f - a));
            float an = Mathf.Pow(a, n);
            return x0 + h * (n * vInf + (v0 - vInf) * (a * (1f - an) / (1f - a)));
        }

        /// 표적 마커와 같은 방식: 머리에서 낙하 지점 방향으로 CcipDisplayDistance에 고정 화면 크기로 그린다(머리가 확정된 뒤).
        public override void PostLateUpdate()
        {
            if (!CcipReticle) { return; }
            bool show = _ccipValid && _equipped && _pilot && _selected && Utilities.IsValid(_localPlayer);
            ShowCcip(show);
            if (!show) { return; }

            VRCPlayerApi.TrackingData head = _localPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
            Vector3 d = _ccipPoint - head.position;
            if (d.sqrMagnitude < 1f) { return; }
            Vector3 dir = d.normalized;
            float size = 2f * CcipDisplayDistance * Mathf.Tan(CcipAngle * 0.5f * Mathf.Deg2Rad);
            CcipReticle.SetPositionAndRotation(head.position + dir * CcipDisplayDistance, Quaternion.LookRotation(dir, head.rotation * Vector3.up));
            CcipReticle.localScale = new Vector3(size, size, size);
        }

        private void ShowCcip(bool on)
        {
            if (!CcipReticle || _ccipShown == on) { return; }
            _ccipShown = on;
            CcipReticle.gameObject.SetActive(on);
        }

        // 일제 발사는 한 프레임에 슬롯 수만큼 보내므로 기본 한도(초당 5회)보다 넉넉히 둔다.
        [NetworkCallable(20)]
        public void NetLaunch(ushort target, byte slot, float maxSpeed, float acceleration, float turnRate, float proximity, float splash, float seeker)
        {
            Init();
            ConsumeSlot(slot);
            UpdateAmmoVisuals();

            if (LaunchSound && LaunchSound.clip) { LaunchSound.PlayOneShot(LaunchSound.clip); }
            PlayLaunchFlash(slot);
            if (WeaponAnimator && AnimFiredTriggerName != string.Empty) { WeaponAnimator.SetTrigger(AnimFiredTriggerName); }
            if (!Missile) { return; }

            Transform launchPoint = GetLaunchPoint(slot);
            GameObject m = TakeFromPool();
            if (WorldParent) { m.transform.SetParent(WorldParent); }
            else { m.transform.SetParent(null); }
            m.transform.SetPositionAndRotation(launchPoint.position, LaunchVehicleForward && _vehicleTransform ? _vehicleTransform.rotation : launchPoint.rotation);

            ACO_Missile missile = m.GetComponent<ACO_Missile>();
            if (missile)
            {
                bool isShooter = NetworkCalling.CallingPlayer != null && NetworkCalling.CallingPlayer.isLocal;
                missile.EntityControl = EntityControl;
                missile.LaunchTarget = target != NO_TARGET && target < Targets.Length ? Targets[target] : null;
                missile.LaunchMissileType = MissileType;
                missile.Chatter = Chatter;
                missile.Rwr = Rwr;
                missile.LaunchInheritSpeed = InheritVelocity ? GetVehicleSpeed() : 0f;
                missile.LaunchInheritVelocity = Vector3.zero;   // 풀에서 돌려쓰므로 발사마다
                missile.PoolParent = null;
                missile.PoolOwner = this;
                missile.FromNpc = false;
                missile.ShooterJudgesHit = true;
                missile.IsShooter = isShooter;

                missile.MaxSpeed = maxSpeed;
                missile.Acceleration = acceleration;
                missile.TurnRate = turnRate;
                missile.WanderSeed = 3.7f + slot * 5.31f + (target != NO_TARGET ? target : 0) * 1.73f;   // 비틀거림(MMP) — 모든 화면이 같은 값
                missile.GuidanceMode = GuidanceMode;              // 강화로 바뀌지 않아 받는 쪽 무장 값
                missile.NavigationConstant = NavigationConstant;
                missile.ProximityRadius = proximity;
                missile.MaxTrackingAngle = seeker;               // 시커 범위(쏜 사람의 강화 반영 — 풀에서 돌려쓰므로 발사마다 넣는다)
                // 특수 동작: 강화로 바뀌지 않아 받는 쪽 무장 값. 풀은 이 무장 것이라 0이면 프리팹 값이 그대로 남는다.
                missile.IgnoreCountermeasures = IgnoreCountermeasures;
                missile.ProximityAnyEnemy = ProximityAnyEnemy;
                missile.RetargetPool = AutoTargetNearest ? Targets : null;
                missile.RetargetRange = LockRange;
                missile.InterceptSites = InterceptSites;
                missile.InterceptHub = InterceptHub;
                missile.HitWatch = HitWatch;
                missile.SeaSkim = SeaSkim;
                missile.SkimAltitude = SkimAltitude;
                missile.SkimTerminalDistance = SkimTerminalDistance;
                missile.SnapAimAtLaunch = SnapAimAtLaunch;
                missile.SeekerFreeTime = SeekerFreeTime;   // 받는 쪽 무장 값(강화와 무관) — 풀은 이 무장 것이라 발사마다 넣는다
                if (MuzzleSpeed > 0f) { missile.LaunchSpeed = MuzzleSpeed; }
                missile.ColdFallbackForward = DropTime > 0f && DropTurnRate > 0f ? _vehicleTransform.forward : Vector3.zero;   // 사출 중 표적을 잃으면 기체 정면으로(풀에서 돌려쓰므로 발사마다)
                if (DropTime > 0f)
                {
                    // 콜드 런치로 투하한다: 사출 속도 0(모기체 속도를 이어받는다), 중력 그대로. 사출(EjectSpeed)이 있으면 발사 지점 기준 EjectDirection으로 밀어낸다.
                    // 기수는 그대로이거나(DropTurnRate 0) 떨어지는 동안 표적 쪽으로 돈다.
                    missile.ColdLaunchTime = DropTime;
                    missile.ColdLaunchSpeed = 0f;
                    missile.ColdLaunchTurnRate = DropTurnRate;
                    missile.ColdLaunchGravity = 1f;
                    Vector3 eject = EjectDirection.normalized;
                    missile.ColdLaunchKick = EjectSpeed > 0f ? launchPoint.TransformDirection(eject) * EjectSpeed : Vector3.zero;
                    // 모기체 속도는 속도 벡터 그대로 이어받는다(SAV DFUNC_AAM처럼) — 속력만 넘기면 미사일 기수(셀 축 — MMP 정면 아래 73°, MSMC 대각 셀 45°) 방향으로
                    // 들어가 날면서 쏘면 사출 중 아래로 곤두박질쳤다(2026-12-01 검토). 점화 때는 기수 쪽 성분을 속력으로 쓴다(ACO_Missile)
                    if (InheritVelocity)
                    {
                        missile.LaunchInheritVelocity = GetVehicleVelocity();
                        missile.LaunchInheritSpeed = 0f;
                    }
                }
                if (MissileLifetime > 0f) { missile.MaxLifetime = MissileLifetime; }
                if (LockHoldTime > 0f) { missile.LockHoldTime = LockHoldTime; }
                // 피해는 명중을 판정하는 쏜 사람의 값만 쓰인다(범위 피해도 쏜 사람만 준다).
                if (isShooter) { missile.Damage = Damage; }
                missile.SplashRadius = isShooter ? splash : 0f;
                missile.VisualSplashRadius = splash;   // 폭발 범위 표시는 모든 화면(쏜 사람의 강화 반영 반경)
                missile.MinSplashFraction = MinSplashFraction;
                missile.FullPartSplash = FullPartSplash;
                missile.PhoenixGuide = RadarDesignate ? PhoenixGuide : null;   // 풀에서 돌려쓰므로 발사마다(6-415)
                if (RadarDesignate) { RecordFlight(missile); }
            }

            m.SetActive(true);
            if (missile)
            {
                missile.EnableWeapon();
                if (Spectator) { Spectator.NotifyMissile(missile); }   // 관전 패널(꺼져 있으면 바로 돌아온다)
            }
        }

        /// 포구 섬광: 발사 지점마다 섬광이 있으면 그 슬롯 자리의 것, 없으면 LaunchFlash 하나.
        private void PlayLaunchFlash(int slot)
        {
            if (LaunchFlashes != null && LaunchFlashes.Length > 0)
            {
                ParticleSystem f = LaunchFlashes[slot % LaunchFlashes.Length];
                if (f) { f.Play(); return; }
            }
            if (LaunchFlash) { LaunchFlash.Play(); }
        }

        private Transform GetLaunchPoint(int slot)
        {
            if (LaunchPoints == null || LaunchPoints.Length == 0) { return transform; }
            Transform p = LaunchPoints[slot % LaunchPoints.Length];
            return p ? p : transform;
        }

        /// 탄이 물려받는 기체 속도 — 탄의 MaxInheritSpeed(폭탄 510m/s, 6-349)보다 크면 방향은 그대로 크기만 줄인다. 모든 화면이 같은 규칙.
        private Vector3 InheritedVelocity(ACO_Ordnance o)
        {
            if (!InheritVelocity) { return Vector3.zero; }
            Vector3 v = GetVehicleVelocity();
            if (o != null && o.MaxInheritSpeed > 0f)
            {
                float s = v.magnitude;
                if (s > o.MaxInheritSpeed) { v = v * (o.MaxInheritSpeed / s); }
            }
            return v;
        }

        private Vector3 GetVehicleVelocity()
        {
            if (SAVControl) { return (Vector3)SAVControl.GetProgramVariable("CurrentVel"); }
            if (_vehicleRigid) { return _vehicleRigid.velocity; }
            return Vector3.zero;
        }

        private float GetVehicleSpeed()
        {
            if (SAVControl) { return ((Vector3)SAVControl.GetProgramVariable("CurrentVel")).magnitude; }
            if (_vehicleRigid) { return _vehicleRigid.velocity.magnitude; }
            return 0f;
        }

        /// 기체 밖(WorldParent 또는 씬 루트)에 만든다 — 기체 계층을 바꾸지 않는다.
        private GameObject InstantiateMissile()
        {
            GameObject m = Object.Instantiate(Missile);
            m.name = Missile.name;   // 돌아올 때 지금 탄 프리팹 것인지 가른다(SetMissileTemplate — 6-411)
            if (WorldParent) { m.transform.SetParent(WorldParent); }
            else { m.transform.SetParent(null); }
            m.SetActive(false);
            return m;
        }

        /// 탄 프리팹을 바꾼다(기종별 미사일 모양 — F-14 AIM-54, 6-411. ACO_AirframeVariant가 형식을 적용할 때 모든 화면에서 부른다).
        /// 풀에 쉬고 있는 옛 탄은 지우고 새 프리팹으로 다시 채운다. 날고 있는 옛 탄은 돌아올 때 지운다(ReturnToPool).
        public void SetMissileTemplate(GameObject t)
        {
            if (!t || t == Missile) { return; }
            Missile = t;
            if (!_initialized || EcmMode || LaserMode) { return; }   // 아직 풀을 안 만들었으면 Init이 새 프리팹으로 만든다
            for (int i = 0; i < _poolCount; i++) { if (_pool[i]) { Object.Destroy(_pool[i]); } _pool[i] = null; }
            _poolCount = 0;
            for (int i = 0; i < Mathf.Max(NumPreInstantiated, 1); i++) { ReturnToPool(InstantiateMissile()); }
            _ordTemplate = _pool[0].GetComponent<ACO_Ordnance>();
            ACO_Missile seekerTemplate = _pool[0].GetComponent<ACO_Missile>();
            if (seekerTemplate && SeekerAngle <= 0f) { _baseSeeker = seekerTemplate.MaxTrackingAngle; }
        }

        private GameObject TakeFromPool()
        {
            while (_poolCount > 0)
            {
                _poolCount--;
                GameObject m = _pool[_poolCount];
                _pool[_poolCount] = null;
                if (m) { return m; }
            }
            return InstantiateMissile();
        }

        /// 터진 미사일·폭탄이 돌아온다(ACO_Missile/ACO_Ordnance.MoveBackToPool). 꺼서 풀에 넣는다 — 부모는 바꾸지 않는다.
        public void ReturnToPool(GameObject m)
        {
            if (!m) { return; }
            m.SetActive(false);
            if (Missile && m.name != Missile.name) { Object.Destroy(m); return; }   // 기종이 바뀌기 전 탄 프리팹으로 쏜 것 — 풀에 넣지 않는다(6-411)
            for (int i = 0; i < _poolCount; i++) { if (_pool[i] == m) { return; } }
            if (_poolCount >= _pool.Length)
            {
                GameObject[] grown = new GameObject[Mathf.Max(_pool.Length * 2, 8)];
                for (int i = 0; i < _poolCount; i++) { grown[i] = _pool[i]; }
                _pool = grown;
            }
            _pool[_poolCount] = m;
            _poolCount++;
        }

        // ───────────── 표시 ─────────────

        private Vector3 GetEyePosition()
        {
            if (HeadAim && Utilities.IsValid(_localPlayer)) { return _localPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position; }   // 후방석: 이 화면 머리
            if (HUDControl) { return HUDControl.transform.position; }
            if (Utilities.IsValid(_localPlayer)) { return _localPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position; }
            return TargetingTransform.position;
        }

        private void SetSounds(bool idle, bool locking, bool locked)
        {
            if (IdleSound && IdleSound.gameObject.activeSelf != idle) { IdleSound.gameObject.SetActive(idle); }
            if (LockingSound && LockingSound.gameObject.activeSelf != locking) { LockingSound.gameObject.SetActive(locking); }
            if (LockedSound && LockedSound.gameObject.activeSelf != locked) { LockedSound.gameObject.SetActive(locked); }
        }

        /// SAV DFUNC_AAM과 같은 방식: 표적 방향의 HUD 거리 위치에 두고, 락온되면 뒤집는다.
        private void UpdateHud()
        {
            if (!TargetIndicator) { return; }
            int primary = PrimarySlot();
            if (primary < 0) { TargetIndicator.localScale = Vector3.zero; return; }
            bool locked = _lockDone[primary];

            Vector3 eye = GetEyePosition();
            TargetIndicator.localScale = Vector3.one;
            TargetIndicator.position = eye + _targetDir;
            TargetIndicator.localPosition = TargetIndicator.localPosition.normalized * _distanceFromHead;
            Vector3 look = TargetIndicator.position - eye;
            TargetIndicator.rotation = Quaternion.LookRotation(locked ? -look : look, _vehicleTransform.up);
        }

        private void UpdateSlotIndicators()
        {
            if (_slotLoaded == null || !_equipped) { return; }
            UpdateSlotBars();
            if (SlotReadyIndicators == null) { return; }
            float now = Time.time;
            for (int i = 0; i < SlotReadyIndicators.Length; i++)
            {
                GameObject g = SlotReadyIndicators[i];
                if (!g) { continue; }
                bool ready = i < _slotLoaded.Length && _slotLoaded[i] && now >= _slotReadyAt[i];
                if (g.activeSelf != ready) { g.SetActive(ready); }
            }
        }

        /// 막대 길이 = 장전 진행도(빈 슬롯은 0, 장전 완료는 가득). 장전 완료면 'Ready'를 켠다.
        private void UpdateSlotBars()
        {
            if (_barFills == null) { return; }
            for (int i = 0; i < _barFills.Length; i++)
            {
                Transform fill = _barFills[i];
                if (!fill) { continue; }
                float progress = GetSlotProgress(i);
                Vector3 scale = fill.localScale;
                if (SlotBarVertical) { scale.y = _barFillScale * progress; }
                else { scale.x = _barFillScale * progress; }
                fill.localScale = scale;

                GameObject ready = _barReady[i];
                bool isReady = progress >= 1f;
                if (ready && ready.activeSelf != isReady) { ready.SetActive(isReady); }
            }
        }

        private void UpdateAmmoVisuals()
        {
            // 특수무장 슬롯의 모듈들은 잔탄 텍스트를 함께 쓴다 — 장착된 모듈만 쓴다.
            if (!_equipped) { return; }
            int ammo = GetAmmo();
            string text = GunPodMode ? "LINK" : ammo.ToString();
            if (AmmoText) { AmmoText.text = text; }
            if (AmmoTextTMP) { AmmoTextTMP.text = text; }
            if (AmmoTextTMPUGUI) { AmmoTextTMPUGUI.text = text; }
            if (WeaponAnimator && AnimFloatName != string.Empty)
            {
                WeaponAnimator.SetFloat(AnimFloatName, MaxAmmo > 0 ? (float)ammo / MaxAmmo : 0f);
            }
        }

        // ───────────── 외부 조회 (HUD/강화 시스템용) ─────────────

        /// 이 클라이언트가 조종 중이고 이 무기를 고른 상태인가(표적 마커가 락온 표시를 그릴지).
        public bool IsHudActive() { return _initialized && _equipped && _pilot && _selected && gameObject.activeInHierarchy; }

        // 주 표적(처음으로 채워진 칸)
        public bool IsLocked() { return IsLockedAt(PrimarySlot()); }

        // 칸별(다중 락온 표시용). 칸 수 = GetLockSlotCount(), 빈 칸은 null / 0 / false.
        public int GetLockSlotCount() { return _lockIdx != null ? _lockIdx.Length : 0; }
        public GameObject GetLockObject(int k)
        {
            if (_lockIdx == null || k < 0 || k >= _lockIdx.Length) { return null; }
            int i = _lockIdx[k];
            if (i < 0 || Targets == null || i >= Targets.Length) { return null; }
            return Targets[i];
        }
        public bool IsLockedAt(int k) { return _lockIdx != null && k >= 0 && k < _lockIdx.Length && _lockIdx[k] >= 0 && _lockDone[k]; }
        public float GetLockProgressAt(int k)
        {
            if (_lockIdx == null || k < 0 || k >= _lockIdx.Length || _lockIdx[k] < 0) { return 0f; }
            if (_lockDone[k]) { return 1f; }
            return LockTime > 0f ? Mathf.Clamp01(_lockTimer[k] / LockTime) : 0f;
        }
        // ───────────── RIO 피닉스(6-415 — RadarDesignate) ─────────────

        /// 스코프가 락온 칸 0을 직접 채운다: i = 표적 번호(-1 = 비움), progress = 락온 진행도(0~1), done = 락온 완료.
        /// 표적 마커(후방석 화면) · 동료 락온 표시(조종사 화면)가 일반 락온처럼 읽는다.
        public void Designate(int i, float progress, bool done)
        {
            Init();
            EnsureLockSlots();
            if (i < 0 || Targets == null || i >= Targets.Length) { ClearLock(); return; }
            _lockIdx[0] = i;
            _lockDone[0] = done;
            _lockTimer[0] = Mathf.Clamp01(progress) * LockTime;
            _lockObscured[0] = 0f;
            Vector3 eye = GetEyePosition();
            if (Targets[i]) { _targetDir = Targets[i].transform.position - eye; }
        }

        /// 지금 락온 칸 0의 표적 번호(-1 = 없음) · 락온 완료인가.
        public int GetDesignated() { return _lockIdx != null && _lockIdx.Length > 0 ? _lockIdx[0] : -1; }
        public bool IsDesignatedLocked() { return _lockIdx != null && _lockIdx.Length > 0 && _lockIdx[0] >= 0 && _lockDone[0]; }

        // 날고 있는 피닉스(스코프의 TTI · ACTIVE · LOST 표시와 유도 원 — 모든 화면이 자기 화면의 미사일을 본다)
        public const int MAX_FLIGHTS = 4;
        private ACO_Missile[] _flights = new ACO_Missile[MAX_FLIGHTS];
        private int _flightNext;
        private void RecordFlight(ACO_Missile m)
        {
            for (int k = 0; k < MAX_FLIGHTS; k++) { if (_flights[k] == m) { return; } }   // 풀에서 다시 나온 같은 미사일
            // 빈 칸(이미 끝난 미사일) 먼저, 다음은 중간유도가 끝난 미사일(ACTIVE · LOST — 날고는 있다), 없으면 가장 오래된 칸
            for (int k = 0; k < MAX_FLIGHTS; k++)
            {
                ACO_Missile f = _flights[k];
                if (f == null || !f.IsFlying()) { _flights[k] = m; return; }
            }
            for (int k = 0; k < MAX_FLIGHTS; k++)
            {
                if (_flights[k].GetPhoenixState() != 0) { _flights[k] = m; return; }
            }
            _flights[_flightNext] = m;
            _flightNext = (_flightNext + 1) % MAX_FLIGHTS;
        }
        public ACO_Missile GetFlight(int k) { return k >= 0 && k < MAX_FLIGHTS ? _flights[k] : null; }

        /// 장전된 슬롯 비트 · 남은 탄 — 늦게 들어온 화면이 같은 모형(남은 미사일)을 보게(스코프가 동기화한다).
        public int GetLoadedMask()
        {
            if (_slotLoaded == null) { return 0; }
            int mask = 0;
            for (int i = 0; i < _slotLoaded.Length && i < 8; i++) { if (_slotLoaded[i]) { mask |= 1 << i; } }
            return mask;
        }
        public void RestoreAmmo(int mask, int ammo)
        {
            Init();
            if (_slotLoaded == null) { return; }
            int loaded = 0;
            for (int i = 0; i < _slotLoaded.Length; i++)
            {
                bool on = i < 8 && (mask & (1 << i)) != 0;
                _slotLoaded[i] = on;
                _slotReadyAt[i] = 0f;
                if (on) { loaded++; }
            }
            _reserve = Mathf.Max(ammo - loaded, 0);
            UpdateAmmoVisuals();
        }

        /// 슬롯 수(장전 막대 수) — 비행 HUD가 막대를 그린다.
        public int GetSlotCount() { return _slotLoaded != null ? _slotLoaded.Length : Mathf.Max(SlotCount, 1); }

        /// 비행 HUD 조준 표시: 0 = W(미사일·폭탄·유도 로켓), 1 = 십자(무유도 로켓 — 추진하는 탄체이고 락온 표시가 없다).
        /// 풀의 사본만 본다 — 프리팹 원본(Missile)의 Udon은 초기화 전이라 GetComponent하면 예외로 이 무장이 멈춘다.
        public int GetSightKind()
        {
            if (_ordTemplate == null) { return 0; }
            return _ordTemplate.LaunchSpeed > 0f && !CrossLockIndicator ? 1 : 0;
        }

        /// 슬롯 i의 장전 진행도(0~1). 비어 있으면 0.
        public float GetSlotProgress(int i)
        {
            if (_slotLoaded == null || i < 0 || i >= _slotLoaded.Length || !_slotLoaded[i]) { return 0f; }
            if (SlotReloadTime <= 0f) { return 1f; }
            return Mathf.Clamp01(1f - (_slotReadyAt[i] - Time.time) / SlotReloadTime);
        }

        /// 무적 의심 복구(2026-12-02): 맞은 표적이 이 화면에서 '죽음'으로 잘못 남아 있으면(SaccTarget.dead인데 체력 > 0 — 지난 미션의 격침 상태를 소유자 동기화로 못 지움)
        /// SAV가 이 화면의 피해를 버린다(배는 떠 있는데 내 탄만 안 먹음). 죽음 표시를 풀어(체력 그대로 다시 읽기) 피해가 들어가게 한다. 체력 0이면 진짜 격침 — 그대로.
        private void FixStaleDead(SaccTarget t)
        {
            if (t == null || t.Health <= 0f) { return; }
            object d = t.GetProgramVariable("dead");
            if (d != null && (bool)d)
            {
                t.SendCustomEvent("_onDeserialization");
                VRCPlayerApi o = Networking.GetOwner(t.gameObject);
                Debug.Log("[ACO_SYNC] 무적 의심 복구: " + t.gameObject.name + " 체력 " + t.Health.ToString("F0") + "/" + t.FullHealth.ToString("F0") + ", 오너 " + (Utilities.IsValid(o) ? o.displayName : "?"));
            }
            if (HitWatch != null) { HitWatch.Note(t); }   // 유령 표적 확인(6-384) — 맞힌 뒤 소유자 동기화가 안 오면 다시 보내기 요청
        }
    }
}
