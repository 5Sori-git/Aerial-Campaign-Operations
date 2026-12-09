using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using SaccFlightAndVehicles;

namespace ACO
{
    /// SAV_AAMController를 참고해 만든 경량 자체 미사일.
    /// SAV 미사일과 다른 핵심: 위치를 동기화하지 않고 각 클라이언트가 로컬에서 재현한다.
    /// 명중 판정: NPC가 쏜 미사일은 "피격 대상의 오너"(설계 3.5-4 victim-authoritative),
    /// 플레이어가 쏜 미사일은 "쏜 사람"(SAV와 같음 — 격추 점수가 SaccTarget.LastHitByPlayer=데미지를 보낸 사람으로 매겨진다).
    /// 발사하는 쪽(ACO_MissileLauncher / ACO_DFUNC_Missile)이 EnableWeapon 전에 Launch* 값을 넣는다.
    /// 유도는 최단거리 직접 추적. 대응책(플레어/채프)과 미사일 접근 경고는 SAV 미사일과
    /// 같은 변수를 같은 규칙으로 읽고 써서, SAV 기체의 대응탄/경고 UI가 그대로 동작한다.
    /// 이동은 Update에서 처리한다 — SAV 차량/NPC도 Update에서 움직이기 때문.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_Missile : UdonSharpBehaviour
    {
        [Header("비행")]
        public float LaunchSpeed = 80f;
        public float MaxSpeed = 420f;
        public float Acceleration = 300f;
        [Tooltip("초당 최대 선회 각도(도)")]
        public float TurnRate = 120f;
        [Tooltip("발사 직후 유도 없이 직진하는 시간(초)")]
        public float FlyStraightTime = 0.35f;
        public float MaxLifetime = 20f;

        [Header("유도 방식")]
        [Tooltip("0 = 직접 추적: 타겟의 현재 위치를 곧장 향한다(기본, 단순하고 예측 가능)\n1 = 예측 조준: 타겟 속도로 요격점을 계산해 그곳을 향한다\n2 = 비례항법: 시선(미사일→타겟) 회전율 x N 만큼 선회해 충돌 코스를 유지한다. 가로지르는 타겟에 강하다")]
        [Range(0, 2)] public int GuidanceMode = 0;
        [Tooltip("비례항법 항법 상수 N. 3~5가 일반적. 클수록 빨리 충돌 코스를 잡지만 타겟 위치 흔들림에 민감하다")]
        public float NavigationConstant = 3f;
        [Tooltip("비례항법: 기수가 시선에서 이 각도(도) 넘게 벗어나 있으면 먼저 직접 추적으로 기수를 돌린다(발사 직후, 콜드 런치 후). 비례항법은 대략 타겟을 향하고 있을 때만 제대로 동작한다")]
        public float PNPursuitAngle = 45f;
        [Tooltip("예측 조준: 이 시간(초)보다 먼 미래는 예측하지 않는다. 너무 멀리 예측하면 조준점이 엉뚱한 곳으로 튄다")]
        public float MaxLeadTime = 4f;

        [Header("콜드 런치 (수직 발사)")]
        [Tooltip("발사 후 이 시간(초) 동안 엔진을 켜지 않고 사출 속도로 날아간다. 0이면 끔(일반 발사). 수직 발사(VLS)는 런처의 LaunchPoint 앞쪽(파란 축)이 위를 향하게 둔다")]
        public float ColdLaunchTime = 0f;
        [Tooltip("콜드 런치 사출 속도(m/s). 모기체 속도가 더 빠르면 그 속도를 쓴다")]
        public float ColdLaunchSpeed = 30f;
        [Tooltip("콜드 런치 중 타겟 쪽으로 기수를 돌리는 속도(도/초). 0이면 사출 방향 그대로 날아간다")]
        public float ColdLaunchTurnRate = 0f;
        [Tooltip("콜드 런치 중 중력 배수(1 = Physics.gravity 그대로, 0 = 중력 없음). 사출된 미사일이 솟구쳤다 느려지며 처지는 궤적을 만든다")]
        public float ColdLaunchGravity = 1f;
        [Tooltip("콜드 런치 사출 속도에 더하는 속도(월드, m/s) — 포드 셀에서 아래로 밀어내기(MMP). 런처가 발사마다 넣는다. 0이면 없음")]
        public Vector3 ColdLaunchKick = Vector3.zero;
        [Tooltip("콜드 런치 중 표적을 잃으면(격추 · 사라짐) 기수를 이 방향(월드)으로 돌린다 — 셀 축(아래)을 본 채 점화해 땅에 박히지 않게. 런처가 발사마다 넣는다(쏜 기체 정면). 0이면 없음(2026-12-01 사용자)")]
        public Vector3 ColdFallbackForward = Vector3.zero;
        [Tooltip("켜면 콜드 런치 동안 후연 · 불꽃(TrailParticles · IgniteObjects)을 끄고 점화할 때 켠다 — 투하 뒤 잠시 뒤 점화(F-14 AIM-54, 6-411). 끄면 예전처럼 발사 순간부터(VLS · MMP)")]
        public bool IgniteEffectsAfterCold = false;
        [Tooltip("점화할 때 켤 오브젝트(엔진 불꽃 메시 · 빛 등 — IgniteEffectsAfterCold일 때만). 비워도 된다")]
        public GameObject[] IgniteObjects;

        [Header("탑 어택 (상공 진입 후 내리꽂기 — AGM용)")]
        [Tooltip("켜면 먼저 표적 바로 위 TopAttackAltitude 높이 지점을 향해 올라가며 날아가다가, 표적을 내려다보는 각도가 TopAttackDiveAngle 이상이 되면(또는 수평 거리가 TopAttackMinDistance 안) 표적으로 내리꽂는다. "
            + "올라가는 동안은 시커 각도 제한을 보지 않는다(표적이 옆·아래에 있어도 놓치지 않는다). 내리꽂기부터는 위 유도 방식 그대로")]
        public bool TopAttack = false;
        [Tooltip("표적 위 진입 높이(m)")]
        public float TopAttackAltitude = 500f;
        [Tooltip("표적을 내려다보는 각도(도)가 이 값 이상이면 내리꽂는다 — 클수록 더 가파르게(표적 가까이까지 높이 유지)")]
        [Range(10f, 85f)] public float TopAttackDiveAngle = 40f;
        [Tooltip("표적과 수평 거리가 이 안(m)이면 각도와 상관없이 내리꽂는다(높이를 못 올린 채 다가왔을 때)")]
        public float TopAttackMinDistance = 150f;
        [Tooltip("올라가는 동안의 선회 속도(도/초). TurnRate보다 크면 TurnRate")]
        public float TopAttackClimbTurnRate = 45f;

        [Header("시커 (SAV_AAMController와 같은 의미/기본값)")]
        [Tooltip("시커 범위(도): 기수와 타겟 방향이 이 각도보다 벌어지면 그 프레임은 추적하지 못한다. 타겟을 지나치면 자연히 여기에 걸린다. "
            + "플레이어 무장(ACO_DFUNC_Missile)이 쏘면 발사마다 '이 프리팹 값 × 강화 SEEKER CONE'(무장 LockAngle 이상)으로 덮어쓴다 — 락온 각도와는 다른 값")]
        public float MaxTrackingAngle = 90f;
        [Tooltip("추적 불가 상태가 이 시간(초) 연속되면 타겟을 영구히 놓친다")]
        public float UnlockTime = 0.1f;
        [Tooltip("발사 후 이 시간(초) 동안은 시커 범위를 벗어나거나 노칭을 당해도 표적을 놓치지 않는다. 플레어·채프는 막지 않는다(IgnoreCountermeasures). "
            + "0 = 끔. 플레이어 무장은 ACO_DFUNC_Missile.LockHoldTime이 0보다 크면 그 값으로 덮어쓴다")]
        public float LockHoldTime = 0f;

        // 플레어/채프: 표적이 켜면 100% 속는다 — NPC는 ACO_NPCFighterAI의 플레어, 플레이어는 SAV 대응탄(MissileType에 맞는 NumActiveChaff/Flares/OtherCM > 0).
        [Header("대응책")]
        [Tooltip("켜면(에이스컴뱃식) 표적 기체가 어떤 대응탄(채프/플레어/기타)이든 켜면 속는다. 끄면 SAV처럼 미사일 종류(MissileType)에 맞는 대응탄만 통한다 — "
            + "레이더 미사일은 채프, 열추적은 플레어")]
        public bool AnyCountermeasure = true;
        [Tooltip("노칭 판정 각도(도). 0이면 비활성(SAV 기본값)")]
        public float NotchAngle = 0f;
        public float NotchHorizon = 5f;

        [Header("미사일 접근 경고 (SAV 호환)")]
        [Tooltip("추적 중 타겟 기체의 MissilesIncoming* 카운터를 올려 조종석 경고를 울린다")]
        public bool SendMissileIncoming = true;
        [Tooltip("타겟 기체 Animator의 정수 파라미터 이름")]
        public string MissileIncomingName = "missilesincoming";

        [Header("비틀거림 (MMP — 0이면 끔)")]
        [Tooltip("유도가 노리는 방향을 표적 쪽에서 이 각도(도)까지 흔든다 — 미사일은 선회 한계(TurnRate)로 그 흔들리는 방향을 쫓아 술 취한 듯 구불구불 난다. 0 = 곧게")]
        public float WanderAngle = 0f;
        [Tooltip("흔들림 빠르기(Hz) — 클수록 잘게 떤다(선회 한계보다 빠르면 폭이 줄어든다)")]
        public float WanderFrequency = 1.2f;
        [Tooltip("표적까지 이 거리(m) 안에서 흔들림이 줄어 절반 거리에서 0 — 마지막엔 곧게 꽂혀 명중률은 그대로")]
        public float WanderFadeDistance = 400f;
        /// 흔들림 씨앗(쏜 무장이 발사마다 넣는다 — 슬롯·표적 번호라 모든 화면이 같은 궤적을 그린다).
        [System.NonSerialized] public float WanderSeed;

        [Header("명중 / 피해")]
        [Tooltip("근접 신관 반경(m)")]
        public float ProximityRadius = 9f;
        [Tooltip("산탄 탄두(SCM — 프리팹 자식). 넣으면 표적 Dispenser.BurstDistance 앞에서 터져 자탄을 뿌린다(ACO_Dispenser). 비우면 보통 미사일")]
        public ACO_Dispenser Dispenser;
        public float Damage = 50f;
        [Tooltip("SAV 무기 타입. 2 = 미사일 — SAV 기체는 이 값일 때 피격 시 무작위 회전력(MissilePushForce)을 스스로 넣는다")]
        public byte WeaponType = 2;
        [Tooltip("플레이어 기체(SAV)에 명중하면 그 기체에 보내는 SAV 확장 이벤트(비우면 없음). 레일건 탄 = SFEXT_G_MissileHit100 — SAV 소리 장치의 MissileHit 소리(타고 있는 사람에게)")]
        public string HitExtensionEvent = "";
        /// NPC 무기가 SaccTarget에 준 피해의 무기 종류에 더하는 값 — 작전판이 아군 유닛의 격추를 플레이어 격추와 가른다.
        public const byte NPC_WEAPON_OFFSET = 100;
        /// NPC 런처(ACO_MissileLauncher)가 쏜 미사일(발사할 때마다 런처가 넣는다).
        [System.NonSerialized] public bool FromNpc;
        [Tooltip("범위 피해를 받는 레이어(지상 유닛의 SaccTarget 콜라이더). 범위 반경은 플레이어 런처(ACO_DFUNC_Missile, MissileSplash)가 쏠 때 넣는다")]
        public LayerMask SplashLayers = 1 << 17;

        [Header("피격 충격 (플레이어 기체)")]
        [Tooltip("명중 시 기체를 미사일 진행 방향으로 미는 속도 변화(m/s). SAV 미사일은 실제 물리 충돌로 기체를 치지만 이 미사일은 근접 신관이라 직접 넣는다")]
        public float ImpactPush = 3f;
        [Tooltip("명중 시 기수를 튕기는 회전 속도(도/초). 폭발 지점 반대쪽으로 꺾인다")]
        public float ImpactSpin = 45f;
        [Tooltip("지형에 부딪히면 폭발한다")]
        public LayerMask GroundLayers = 2049;

        [Header("연출")]
        public GameObject ExplosionObject;
        [Tooltip("폭발음. 하나를 무작위로 골라 음높이를 조금씩 바꿔 재생한다(SAV 미사일과 같은 방식). ExplosionObject 안에 두면 오브젝트와 함께 켜진다")]
        public AudioSource[] ExplosionSounds;
        [Tooltip("폭발 후 미사일을 풀에 돌려놓기까지의 시간(초). 후연을 쓰면 후연 파티클 Start Lifetime 최댓값 이상으로 둔다 — 돌려놓는 순간 남은 연기가 사라진다")]
        public float ExplosionDuration = 2f;
        [Header("폭발 범위 표시 (선택)")]
        [Tooltip("터질 때 이 오브젝트의 크기를 범위 피해 반경(SplashRadius, 강화 반영)에 맞춘다 — 반투명 구 메시 등. ExplosionObject 안에 두면 함께 켜지고 꺼진다. 비우면 없음. 범위 피해가 없으면(반경 0) 건드리지 않는다")]
        public Transform SplashVisual;
        [Tooltip("SplashVisual이 스케일 1일 때의 반지름(m). Unity 기본 구(Sphere)는 0.5")]
        public float SplashVisualRadius = 0.5f;
        [Tooltip("0이면 터지는 순간 반경 크기, 0보다 크면 이 시간(초) 동안 작게 시작해 반경까지 커진다")]
        public float SplashVisualGrowTime = 0.25f;
        [Tooltip("비행 중에만 켜둘 오브젝트(모델/트레일 등)")]
        public GameObject[] DisableOnExplode;
        [Tooltip("후연 파티클. 발사 시 방출을 켜고 폭발 시 방출만 끈다 — 이미 뿌린 연기는 수명이 다할 때까지 남는다. "
            + "꺼진 오브젝트의 파티클은 바로 사라지므로 DisableOnExplode에 넣지 말고, Simulation Space는 World로 둔다(Local이면 연기가 미사일을 따라다닌다). "
            + "ExplosionDuration을 파티클 수명 이상으로 둔다")]
        public ParticleSystem[] TrailParticles;

        [Header("지면·수면 폭발 (선택 — ExplosionObject에 더해 켠다. 소리는 비우면 ExplosionSounds)")]
        [Tooltip("땅·건물(GroundLayers)에 부딪혀 터질 때 ExplosionObject에 더해 켤 오브젝트(흙먼지 등). 이 미사일의 자식으로 두면 위(+Y)가 닿은 면의 법선을 향하게 돌린다. 표적 명중·공중 폭발·요격은 ExplosionObject")]
        public GameObject GroundExplosionObject;
        [Tooltip("땅에 부딪힐 때 폭발음(비우면 ExplosionSounds)")]
        public AudioSource[] GroundExplosionSounds;
        [Tooltip("물(WaterLayers)에 부딪혀 터질 때 켤 오브젝트(물기둥 등). 위(+Y)가 수면 위를 향하게 돌린다")]
        public GameObject WaterExplosionObject;
        [Tooltip("물에 부딪힐 때 폭발음(비우면 ExplosionSounds)")]
        public AudioSource[] WaterExplosionSounds;
        [Tooltip("수면으로 볼 레이어(바다 콜라이더, 기본 Water 4). 이 레이어에 닿아도 터진다(물속으로 들어가지 않게)")]
        public LayerMask WaterLayers = 1 << 4;

        [Header("스쳐 지나가는 소리 (나를 노리고 빗나간 적 미사일)")]
        [Tooltip("나(내가 조종하는 기체)를 락온해 쏜 적 미사일이 표적을 놓친 순간(지나쳐 시커에서 벗어남·플레어) 내 머리 가까이면 하나를 골라 재생할 소리 — "
            + "이 미사일 자식의 3D AudioSource, 도플러 0(소리에 들어 있다). 음속보다 빨라 지나간 뒤에 들리므로 지나간 뒤 부분(충격음 → 멀어지는 굉음). 비우면 없음. "
            + "메뉴 ACO → Weapons → Add Missile Flyby Sounds가 Audio/Generated/ACO_Missile_Flyby_1·2로 붙인다")]
        public AudioSource[] FlybySounds;
        [Tooltip("놓친 순간 미사일이 내 머리에서 이 거리(m) 안이면 소리를 낸다(플레어에 멀리서 속은 미사일은 안 난다)")]
        public float FlybyRadius = 150f;

        /// 런처가 발사 직전에 주입한다. SaccEntity의 공격자 추적이 이 변수 이름을 읽으므로 바꾸면 안 된다.
        [System.NonSerialized] public SaccEntity EntityControl;
        // 발사하는 쪽이 EnableWeapon 전에 넣는다.
        [System.NonSerialized] public GameObject LaunchTarget;      // 락온 마커. null이면 무유도(직진)
        [System.NonSerialized] public int LaunchMissileType = 1;    // 0 레이더, 1 열추적, 2 기타 (대응책/경고 변수 선택)
        [System.NonSerialized] public float LaunchInheritSpeed;     // 모기체 속력. 발사 속력이 이보다 느리면 이 속력에서 출발한다
        [System.NonSerialized] public Vector3 LaunchInheritVelocity;  // 모기체 속도 벡터(HYDRA 발사기, 6-359 ③) — 콜드 런치 사출 속도에 더한다. 0이면 예전 그대로
        [System.NonSerialized] public Transform PoolParent;         // 회수 시 돌아갈 부모(NPC 런처)
        [System.NonSerialized] public ACO_DFUNC_Missile PoolOwner;  // 회수 시 돌아갈 플레이어 무장 풀(부모는 그대로 — 기체 계층을 바꾸지 않는다)
        [System.NonSerialized] public bool ShooterJudgesHit;        // true면 쏜 사람이, false면 피격 대상의 오너가 명중을 판정한다
        [System.NonSerialized] public bool IsShooter;               // 이 클라이언트가 쏜 사람인가
        // 범위 피해(대지 미사일). 0이면 없음. 쏜 사람만 넣는다 — 쏜 사람 화면에서 판정한다(폭탄/로켓과 같다).
        [System.NonSerialized] public float SplashRadius;
        // 폭발 범위 표시용 반경(모든 화면). 범위 피해(SplashRadius)는 쏜 사람 화면에만 넣으므로 표시는 따로 받는다.
        [System.NonSerialized] public float VisualSplashRadius;
        [System.NonSerialized] public float MinSplashFraction = 0.25f;
        // 함선 부위도 범위 피해를 그대로 준다(무장 FullPartSplash — LASM). 끄면 부위는 ACO_Warship.PartSplashScale만큼만 받는다.
        [System.NonSerialized] public bool FullPartSplash;
        // 무전 자막(런처가 넣는다): 내 미사일이 빗나감/플레어에 속음, 나를 노린 미사일 경보.
        [System.NonSerialized] public ACO_Chatter Chatter;
        // RWR(런처가 넣는다): 나를 노린 미사일이면 경고를 켤 때 등록해 방향·거리를 그린다.
        [System.NonSerialized] public ACO_RWR Rwr;
        // 특수 동작(플레이어 무장이 발사마다 넣는다 — NPC 미사일은 모두 끔):
        //  - IgnoreCountermeasures: 플레어/채프에 속지 않고 노칭에도 놓치지 않는다(대응책 대응 시커, CCAA).
        //  - ProximityAnyEnemy: 근접 신관이 표적이 아니어도 반경 안을 지나는 적 항공기(레이어 29 마커)에 터진다 — 범위 피해로 맞힌다(ADAM). 표적을 놓친 뒤에도 동작한다.
        //  - RetargetPool: 표적이 격추·소멸하면 이 마커들 중 RetargetRange 안의 가장 가까운 적으로 옮긴다(ADAM). 화면마다 따로 고르지만 피해는 쏜 사람 화면만.
        [System.NonSerialized] public bool IgnoreCountermeasures;
        //  - SnapAimAtLaunch: 발사 순간 기수를 표적의 예상 자리(지금 속도로 만나는 요격점)로 돌린다(레일건 RGP — 빠른 탄이 곧게 날아가 맞는다).
        [System.NonSerialized] public bool SnapAimAtLaunch;
        //  - SeekerFreeTime: 발사 뒤 이 시간(초) 동안은 표적이 시커 각도(MaxTrackingAngle) 밖이어도 놓치지 않고 그쪽으로 돈다 — 표적이 시커 안에 들어오면 그때부터 일반 시커(6-362 후방석 미사일, VLS 콜드 런치와 같은 규칙).
        [System.NonSerialized] public float SeekerFreeTime;
        [System.NonSerialized] public bool ProximityAnyEnemy;
        [System.NonSerialized] public GameObject[] RetargetPool;
        [System.NonSerialized] public float RetargetRange;
        // CIWS 미사일 요격(런처가 넣는다 — Bake가 런처에 씬의 요격 CIWS 목록을 굽는다): 0.1초마다 이 중 나를 덮는 CIWS를 고르고(ACO_AAGunSite.CanIntercept),
        // 매 프레임 맡은 CIWS 하나에 InterceptTick — 시간이 다 차면 피해 없이 터진다(Intercept). 표적을 놓친(플레어·빗나감) 미사일은 막지 않는다.
        [System.NonSerialized] public ACO_AAGunSite[] InterceptSites;
        // 요격 관리자(6-379 — 런처가 넣는다): 있으면 발사 때 등록하고 요격 판정은 관리자가 한다(HubSlot >= 0). 없거나 꽉 찼으면 예전처럼 직접(UpdateIntercept).
        [System.NonSerialized] public ACO_InterceptHub InterceptHub;
        [System.NonSerialized] public ACO_HitSyncWatch HitWatch;   // 유령 표적 복구(6-384 — 쏠 때 플레이어 무장이 넣는다)
        [System.NonSerialized] public int HubSlot = -1;
        // 플레이어 ECM(NPC 런처가 넣는다): 재밍 구역 안에 ECM_BREAK초 머물면 표적을 놓친다. 0.25초마다만 묻는다.
        [System.NonSerialized] public ACO_RadarContacts EcmHub;
        // 시스키밍(LASM, 런처가 넣는다): 표적이 함선(ACO_Warship)이면 해수면(함선 기준점 높이) + SkimAltitude로 낮게 깔려 가다가(완만하게 내려가고,
        // 앞쪽 지형이 높으면 넘는다) 수평 거리 SkimTerminalDistance 안에서 꽂힌다. 함선을 노리는 동안 CIWS 요격을 받지 않는다. 함선이 아니면 보통 유도.
        [System.NonSerialized] public bool SeaSkim;
        [System.NonSerialized] public float SkimAltitude = 8f;
        [System.NonSerialized] public float SkimTerminalDistance = 500f;
        // RIO 피닉스(6-415 — 무장이 발사마다 넣는다, null = 보통 미사일): 중간유도 동안은 표적이 쏜 기체 기수 원뿔(45°) 안에 있어야 하고(CarrierOk · InCone — 모든 화면이 같은 규칙, 원뿔 밖은 2초 유예 6-443b),
        // 벗어나면 그대로 놓친다(다른 표적으로 옮기지 않는다). 표적 쪽으로 높이 솟았다가(로프트) 내리꽂고, 표적 ActiveDistance 안에서 ACTIVE —
        // 크게 가속 · 빠른 선회 · 넓은 시커(대응책은 무장이 처음부터 무시). ACTIVE 뒤엔 쏜 기체 · RIO와 상관없이 끝까지 쫓는다.
        [System.NonSerialized] public ACO_PhoenixScope PhoenixGuide;
        private bool _phxActive;
        private bool _phxLost;
        private float _phxCheck;
        private float _phxOutAt = -1f;   // 표적이 원뿔 밖으로 나간 시각(-1 = 안) — CONE_GRACE 넘게 밖이면 놓친다
        private const float PHX_CHECK = 0.1f;

        // SAV_AAMController와 같은 이름/순서 — MissileType(0 레이더, 1 열추적, 2 기타)으로 인덱싱한다.
        private string[] MissileTypes = { "MissilesIncomingRadar", "MissilesIncomingHeat", "MissilesIncomingOther" };
        private string[] CMTypes = { "NumActiveChaff", "NumActiveFlares", "NumActiveOtherCM" };

        private Transform _target;
        private SaccEntity _targetEntity;
        private SaccTarget _targetStatic;
        private SaccAirVehicle _targetSAV;
        private Animator _targetAnimator;
        private int _missileType = 1;

        private float _speed;
        private float _lifeTimer;
        private float _wanderAge;   // 비틀거림 시각(발사부터 — 화면마다 같은 궤적)
        private float _lockHoldTimer;
        private float _straightTimer;
        private float _coldTimer;
        // 콜드 런치 중 속도 벡터. 기수(transform)가 돌아가도 이동은 이 벡터(사출 속도 + 중력)를 따른다.
        private Vector3 _coldVelocity;
        // 콜드 런치 동안 + 엔진 점화 후 타겟이 처음 시커 각도 안에 들어올 때까지는 각도로 락온을 잃지 않는다(360도).
        // 수직으로 솟은 기수에서 낮은 타겟은 90도 가까이 벗어나 있어, 점화 직후 기수를 돌리는 동안 놓치기 때문이다.
        private bool _seekerUnlimited;
        private float _acquireTimer;
        private float _acquireWindow;   // 시커 무제한이 끝나는 시간(콜드 런치 = 점화 뒤 COLD_ACQUIRE_WINDOW, 아니면 SeekerFreeTime)
        private const float COLD_ACQUIRE_WINDOW = 2f;
        private float _unlockTimer;
        private bool _flying;
        private bool _exploded;
        private bool _diving;          // 탑 어택: 내리꽂기 시작했다
        private Vector3 _splashVisualScale;
        private float _splashGrowStart;
        private bool _hadTarget;        // 락온한 채 발사됐다(무유도 발사는 빗나감을 알리지 않는다)
        private bool _outcomeReported;  // 빗나감/속음을 이미 알렸다(한 발에 한 번)
        private const int MAX_SPLASH_HITS = 32;
        private const int MAX_SPLASH_COLLIDERS = 256;   // 큰 반경이면 함선·지상 그룹 콜라이더가 많다 — 모자라면 일부 유닛이 빠진다
        private Collider[] _splashHits = new Collider[MAX_SPLASH_COLLIDERS];
        private SaccTarget[] _splashDamaged = new SaccTarget[MAX_SPLASH_HITS];
        private SaccTarget _directPart;   // 탄이 직접 닿은 표적(락온 표적 명중 또는 부딪힌 콜라이더) — 범위 피해 배율을 받지 않는다
        private bool _targetLost;
        private const float ECM_CHECK = 0.25f;
        private const float ECM_BREAK = 1f;
        private float _ecmCheck;
        private float _ecmHeld;
        private bool _missileIncoming;
        private const int PROXIMITY_LAYERS = 1 << 29;   // 적 항공기 락온 마커(ProximityAnyEnemy)
        private Collider[] _proxHits = new Collider[16];

        // CIWS 요격: 주변 CIWS(0.1초마다 고른다)와 지금 나를 쏘는 CIWS
        private const float IC_SCAN_INTERVAL = 0.1f;
        private const float IC_SCAN_RANGE_SQ = 1700f * 1700f;   // 이보다 먼 CIWS는 묻지도 않는다 — 가장 긴 요격 사거리(아군 호위 1.5km) + 200m(6-186)
        private ACO_AAGunSite[] _icNear = new ACO_AAGunSite[4];
        private int _icNearCount;
        private float _icScanTimer;
        private ACO_AAGunSite _icSite;
        private bool _intercepted;
        private bool _dispensed;       // 산탄: 공중에서 터져 자탄을 뿌렸다

        // 시스키밍
        private ACO_Warship _targetShip;
        private bool _skimTerminal;
        private float _skimFloor;
        private float _skimWater;
        private float _skimProbeTimer;
        // 물속 처리: 바다는 트리거 상자라 그 안에서 출발한 미사일은 선분 충돌로 수면을 못 본다 — 겹침으로 따로 본다.
        private Collider[] _waterHits = new Collider[2];
        private bool _surfacing;            // 물속에서 출발했다: 수면 위로 솟구칠 때까지 유도하지 않는다
        private float _waterCheckTimer;
        private const float WATER_CHECK = 0.1f;
        private const float SKIM_LOOKAHEAD = 600f;       // 이만큼 앞의 목표 고도를 겨눈다(고도 오차가 부드럽게 줄어든다)
        private const float SKIM_MAX_DIVE = 12f;         // 내려갈 때 최대 각도(도) — 해면에 꽂히지 않게
        private const float SKIM_MAX_CLIMB = 30f;        // 지형을 넘을 때 최대 각도(도)
        private const float SKIM_TERRAIN_CLEARANCE = 40f;

        private Vector3 _lastTargetPos;
        private Vector3 _targetMoveDir;
        private bool _hasLastTargetPos;

        private const int GUIDE_LEAD = 1;
        private const int GUIDE_PN = 2;
        private const float TARGET_VEL_SMOOTH_TIME = 0.25f;

        // 예측 조준용 타겟 속도. SAV 기체는 동기화된 속도, NPC는 비행 컨트롤러 값, 둘 다 아니면 위치 미분.
        private ACO_NPCFlightController _targetNPC;
        // NPC 전투기 표적: 플레어(대응책)를 쓰고, 날아오는 미사일을 알아야 하므로 등록한다.
        private ACO_NPCFighterAI _targetAI;
        // 다른 유닛(수송기·폭격기)의 플레어 장치 — NPC 전투기 AI 플레어와 같은 규칙.
        private ACO_FlareDispenser _targetFlares;
        private ACO_FlareDispenser _decoyFlares;
        // 플레어에 속았다: 표적을 놓치고, 그 플레어가 켜져 있는 동안 플레어 쪽으로 끌려간다.
        // NPC 표적은 그 AI가 플레어 지점을 알려 주고, 플레이어(SAV) 표적은 속은 순간의 기체 위치·속도로 떨어지는 점을 쓴다.
        private bool _decoyed;
        private SaccAirVehicle _decoySAV;
        private Vector3 _decoyPos;
        private Vector3 _decoyVel;
        private float _decoyStart;
        // 빗나가는 미끼(SHADE 코브라): 끌려간 점에서 터지지 않고 _decoyMiss(m)만큼 _decoyMissDir 쪽으로 비켜 지나간 뒤 곧게 난다
        private float _decoyMiss;
        private Vector3 _decoyMissDir;
        // 햇빛에 속았다(MR. S 태양 이탈 — 6-167): 표적을 놓치고 태양 쪽으로 곧게 솟아오른다(터지지 않는다 — 수명에서 끝난다)
        private bool _decoySun;
        private Vector3 _decoySunDir;
        private bool _decoyPassed;
        // SAV 플레어 지점: 기체 속도 일부를 이어받아 떨어진다(SAV 플레어는 리지드바디라 정확히 같진 않다 — 연출만).
        private const float SAV_FLARE_INHERIT = 0.8f;
        private const float SAV_FLARE_GRAVITY = 0.5f;
        private Vector3 _targetVel;
        private float _lastVelSampleTime;
        // 비례항법용 시선 방향과 시선 회전율(rad/s, 회전축 x 각속도)
        private Vector3 _prevLos;
        private float _prevLosTime;
        private bool _hasPrevLos;
        private Vector3 _losRate;
        private float _notchHorizonDot;
        private float _notchLimitDot;

        /// 런처가 SetActive(true) 직후 SendCustomEvent로 호출한다 (SAV 미사일과 같은 진입점 이름).
        public void EnableWeapon()
        {
            ResolveTarget();

            _missileType = Mathf.Clamp(LaunchMissileType, 0, 2);
            _notchHorizonDot = 1f - Mathf.Cos(NotchHorizon * Mathf.Deg2Rad);
            _notchLimitDot = 1f - Mathf.Cos(NotchAngle * Mathf.Deg2Rad);

            // 모기체가 빠르면 그 속도에서 출발해야 뒤로 처지지 않는다. SAM은 InheritVelocityFrom이 없어 LaunchSpeed로 발사된다.
            bool cold = ColdLaunchTime > 0f;
            _speed = cold ? ColdLaunchSpeed : LaunchSpeed;
            _speed = Mathf.Max(_speed, LaunchInheritSpeed);
            if (SnapAimAtLaunch && !cold && _target != null) { AimAtIntercept(_speed); }
            _lifeTimer = MaxLifetime;
            _wanderAge = 0f;
            _lockHoldTimer = LockHoldTime;
            _straightTimer = FlyStraightTime;
            _coldTimer = cold ? ColdLaunchTime : 0f;
            // 런처가 EnableWeapon 전에 발사 지점의 자세를 넣어 두므로 지금의 앞쪽이 사출 방향이다.
            _coldVelocity = transform.forward * _speed + (cold ? ColdLaunchKick : Vector3.zero);
            if (cold) { _coldVelocity += LaunchInheritVelocity; }
            _seekerUnlimited = cold || SeekerFreeTime > 0f;
            _acquireWindow = cold ? COLD_ACQUIRE_WINDOW : SeekerFreeTime;
            _acquireTimer = 0f;
            _unlockTimer = 0f;
            _flying = true;
            _exploded = false;
            _directPart = null;
            _diving = false;
            _targetLost = false;
            _ecmCheck = 0f;
            _ecmHeld = 0f;
            _decoyed = false;
            _decoyFlares = null;
            _decoySAV = null;
            _decoyMiss = 0f;
            _decoyPassed = false;
            _decoySun = false;
            _missileIncoming = false;
            _hasLastTargetPos = false;
            _targetMoveDir = Vector3.zero;
            _targetVel = Vector3.zero;
            _hasPrevLos = false;
            _losRate = Vector3.zero;
            _icNearCount = 0;
            _icScanTimer = 0f;
            _icSite = null;
            _intercepted = false;
            _skimTerminal = false;
            _phxActive = false;
            _phxLost = false;
            _phxCheck = 0f;
            _phxOutAt = -1f;
            _skimFloor = -100000f;
            _skimWater = -100000f;
            _skimProbeTimer = 0f;
            _waterCheckTimer = 0f;
            _surfacing = InWater(transform.position);
            HubLeave();   // 혹시 남아 있던 등록(회수 없이 다시 쏨)을 먼저 푼다
            if (InterceptHub != null && InterceptSites != null && InterceptSites.Length > 0) { HubSlot = InterceptHub.Register(this); }
            _lodTier = 0;   // 쏜 직후 LOD_CHECK 안에 다시 본다. 꽉 찬 프레임은 미사일마다 다르게(한 프레임에 몰리지 않게)
            _lodPending = false;
            _lodVel = _coldTimer > 0f ? _coldVelocity : (_surfacing ? Vector3.up * _speed : transform.forward * _speed);   // 첫 프레임이 건너뛰는 프레임이어도 바른 방향으로
            _lodCheck = Random.Range(0f, LOD_CHECK);
            _lodFrame = Random.Range(0, LOD_FRAMES);
            _fullRateUntil = 0f;
            _explodeSurface = SURFACE_AIR;
            _explodeNormal = Vector3.up;

            HideExplosions();
            for (int i = 0; i < DisableOnExplode.Length; i++)
            {
                if (DisableOnExplode[i]) { DisableOnExplode[i].SetActive(true); }
            }
            // 지난 발사의 연기가 남아 있으면 발사 지점으로 순간이동해 보이므로 지우고 시작한다.
            // 점화 뒤 불꽃(6-411): 콜드 런치 동안은 연기 · 불꽃 없이 떨어지고 점화 때 켠다
            _ignitePending = cold && IgniteEffectsAfterCold;
            SetTrailEmission(!_ignitePending, true);
            SetIgniteObjects(!_ignitePending);

            // SAV 미사일과 같이 발사 시점에 경고를 시작한다. NPC 표적은 날아오는 미사일로 등록한다(플레어 판단용).
            StartIncomingWarning();
            if (_targetFlares) { _targetFlares.RegisterIncoming(this); }   // NPC 전투기·수송기·폭격기의 플레어 장치
            _hadTarget = _target != null;
            _outcomeReported = false;
            // 나를 노린 미사일(NPC·SAM 미사일 — 표적 기체를 이 클라이언트가 조종 중)
            _targetIsMe = !ShooterJudgesHit && _targetEntity && _targetEntity.Piloting;
            if (Chatter && _targetIsMe) { Chatter.Report(ACO_Chatter.EV_MISSILE_INCOMING, ""); }
        }

        /// 발사 순간 기수를 요격점으로 — 표적 속도는 기체가 알려 주는 값(플레이어 SAV·NPC 비행), 모르면 0(지상·함선 — 느려서 보정으로 충분하다).
        /// 모든 클라이언트가 같은 표적·같은 발사 자세로 계산하므로 탄이 같은 방향으로 나간다(표적 속도는 화면마다 조금 다를 수 있다).
        private void AimAtIntercept(float speed)
        {
            Vector3 v = Vector3.zero;
            if (_targetSAV != null) { v = _targetSAV.CurrentVel; }
            else if (_targetNPC != null) { v = _targetNPC.transform.forward * _targetNPC.Speed; }
            Vector3 d = _target.position - transform.position;
            float t = InterceptTime(d, v, Mathf.Max(speed, 1f));
            Vector3 aim = d + v * t;
            if (aim.sqrMagnitude > 0.01f) { transform.rotation = Quaternion.LookRotation(aim.normalized, transform.up); }
        }

        /// 내 미사일의 결과를 무전으로 한 번 알린다(쏜 사람 화면에서만, 락온해 쏜 플레이어 미사일만).
        private byte StaticWeaponType() { return FromNpc ? (byte)(WeaponType + NPC_WEAPON_OFFSET) : WeaponType; }

        private void ReportOutcome(int ev)
        {
            if (_outcomeReported) { return; }
            _outcomeReported = true;
            if (Chatter && ShooterJudgesHit && IsShooter && _hadTarget) { Chatter.Report(ev, ""); }
        }

        private void ResolveTarget()
        {
            _target = null;
            _targetEntity = null;
            _targetStatic = null;
            _targetSAV = null;
            _targetAnimator = null;
            _targetNPC = null;
            _targetAI = null;
            _targetFlares = null;
            _targetShip = null;

            GameObject marker = LaunchTarget;
            if (!marker) { return; }
            _target = marker.transform;

            // NPC는 루트에 SaccEntity와 SaccTarget을 둘 다 가진다. 체력은 SaccTarget이 소유하므로(설계 0.2-1)
            // 둘 다 찾아두고 데미지는 SaccTarget을 우선한다. 플레이어 기체는 SaccTarget이 없어 SaccEntity로 간다.
            _targetStatic = marker.GetComponentInParent<SaccTarget>();
            _targetEntity = marker.GetComponentInParent<SaccEntity>();
            _targetNPC = marker.GetComponentInParent<ACO_NPCFlightController>();
            _targetAI = marker.GetComponentInParent<ACO_NPCFighterAI>();
            _targetFlares = marker.GetComponentInParent<ACO_FlareDispenser>();
            _targetShip = marker.GetComponentInParent<ACO_Warship>();   // 함선 부위(VLS·포·CIWS)를 노려도 함선

            // 대응책/경고 변수는 SaccAirVehicle(=플레이어 기체)에만 있다. NPC는 null이 되어 두 기능이 자연스럽게 꺼진다.
            if (_targetEntity)
            {
                _targetSAV = (SaccAirVehicle)_targetEntity.GetExtention(GetUdonTypeName<SaccAirVehicle>());
            }
        }

        /// 플레이어 미사일은 쏜 사람이, NPC 미사일은 피격 대상의 오너가 판정한다(플레이어 기체라면 그 플레이어 자신).
        /// 비행 중 오너십이 바뀔 수 있으므로 발사 시점이 아니라 명중 순간에 확인한다.
        private bool IJudgeThisHit()
        {
            if (ShooterJudgesHit) { return IsShooter; }
            if (_targetStatic) { return Networking.IsOwner(_targetStatic.gameObject); }
            if (_targetEntity) { return Networking.IsOwner(_targetEntity.gameObject); }
            return false;
        }

        void Update()
        {
            if (!_flying || _exploded) { return; }

            // 먼 화면 LOD(2026-11-30 — 미사일 100발이면 모든 화면에서 프레임당 약 6 ms): 이 화면이 판정하지 않고 · 내가 쏘거나 나를 노린 것도 아니고 ·
            // LOD_DISTANCE보다 먼 미사일은 유도 · 명중 검사를 LOD_FRAMES 프레임마다(쌓인 시간으로) 한다. 위치는 매 프레임 지금 속도로 움직여 궤적이 끊기지 않고,
            // 명중 검사는 건너뛴 구간 처음부터 본다(뚫고 지나가지 않는다). 피해 · 명중은 판정하는 화면이 매 프레임 계산하므로 그대로다.
            // LOD_FAR_DISTANCE보다 멀면(몸체가 점보다 작다) 건너뛴 프레임엔 위치도 그대로 두고 다음 계산 때 한 번에 옮긴다 — 연기는 파티클이 자리 사이를 이어 뿌려 끊기지 않는다.
            // 건너뛴 프레임은 할 일을 최소로(실측: 건너뛴 프레임에도 고정 비용이 커서 60발 매 프레임 +4.5 ms → 줄여도 +2.6 ms였다).
            float moveDt = Time.deltaTime;
            _lodCheck -= moveDt;
            if (_lodCheck <= 0f)
            {
                _lodCheck += LOD_CHECK;   // 남은 만큼 이어서 — 긴 프레임 한 번에 모든 미사일의 확인이 한 프레임에 맞춰지지 않게
                if (_lodCheck <= 0f) { _lodCheck = Random.Range(0f, LOD_CHECK); }
                _lodTier = LodTier();
            }
            if (_lodTier > 0)
            {
                _lodFrame++;
                if (_lodFrame % (_lodTier == 2 ? LOD_FRAMES_FAR : LOD_FRAMES) != 0)
                {
                    if (!_lodPending) { _lodPending = true; _lodFrom = transform.position; _lodDt = 0f; _lodMoveDt = 0f; }
                    _lodDt += moveDt;
                    if (_lodTier == 1) { transform.position += _lodVel * moveDt; }
                    else { _lodMoveDt += moveDt; }
                    return;
                }
            }
            float dt = moveDt;                       // 시뮬레이션 시간(건너뛴 프레임 포함)
            Vector3 from = transform.position;       // 명중 검사 구간의 처음(건너뛴 프레임이 있으면 그 처음 자리)
            if (_lodPending) { _lodPending = false; dt += _lodDt; from = _lodFrom; moveDt += _lodMoveDt; }

            _lifeTimer -= dt;
            _lockHoldTimer -= dt;
            if (_lifeTimer <= 0f)
            {
                Explode(false);
                return;
            }

            if (_straightTimer > 0f) { _straightTimer -= dt; }

            // 물속: 출발한 곳이 물속이면 수면 위로 곧게 솟구친 뒤 유도한다. 날다가 물속에 있으면(트리거 상자 안이라 선분이 못 본 경우) 물에 터진다
            _waterCheckTimer -= dt;
            if (_surfacing || _waterCheckTimer <= 0f)
            {
                _waterCheckTimer = WATER_CHECK;
                bool wet = InWater(transform.position);
                if (_surfacing && !wet) { _surfacing = false; _hasPrevLos = false; }
                else if (!_surfacing && wet)
                {
                    // 물기둥은 수면에서 — 물속 자리에서 위로 수면을 찾는다
                    RaycastHit top;
                    Vector3 p = transform.position;
                    if (Physics.Raycast(p + Vector3.up * 2000f, Vector3.down, out top, 4000f, WaterLayers.value, QueryTriggerInteraction.Collide)) { transform.position = top.point; }
                    _explodeSurface = SURFACE_WATER;
                    _explodeNormal = Vector3.up;
                    Explode(false);
                    return;
                }
            }
            if (_surfacing)
            {
                Quaternion upright = Quaternion.FromToRotation(transform.forward, Vector3.up) * transform.rotation;
                transform.rotation = Quaternion.RotateTowards(transform.rotation, upright, 360f * dt);
                _coldTimer = 0f;
                if (_ignitePending) { _ignitePending = false; SetTrailEmission(true, false); SetIgniteObjects(true); }
                _speed = Mathf.Min(_speed + Acceleration * dt, MaxSpeed);
                _lodVel = transform.forward * _speed;
                transform.position += _lodVel * moveDt;
                return;
            }

            if (_coldTimer > 0f)
            {
                // 콜드 런치: 엔진 없이 사출 속도 + 중력으로 날아간다(탄도). 선회는 기수만 돈다(옵션).
                _coldTimer -= dt;
                if (ColdLaunchTurnRate > 0f)
                {
                    Track(dt, ColdLaunchTurnRate);
                    // 표적을 잃었으면(플레어에 속은 건 빼고) 쏜 기체 정면으로 돈다 — MMP 셀 축(정면 아래 73°)을 본 채 점화하지 않게
                    if ((_targetLost || _target == null) && !_decoyed && ColdFallbackForward.sqrMagnitude > 0.01f)
                    {
                        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(ColdFallbackForward, Vector3.up), ColdLaunchTurnRate * dt);
                    }
                }
                _coldVelocity += Physics.gravity * (ColdLaunchGravity * dt);

                // 점화: 지금까지의 속력을 이어받아 기수 방향으로 날기 시작한다.
                // 모기체 속도를 물려받았으면(HYDRA 후방 VLS) 기수 쪽 성분만 — 뒤로 돈 기수로 모기체 속력을 그대로 가져가지 않게
                if (_coldTimer <= 0f)
                {
                    _speed = LaunchInheritVelocity.sqrMagnitude > 0.01f ? Mathf.Max(Vector3.Dot(_coldVelocity, transform.forward), LaunchSpeed) : _coldVelocity.magnitude;
                    if (_ignitePending) { _ignitePending = false; SetTrailEmission(true, false); SetIgniteObjects(true); }   // 점화 — 연기 · 불꽃 시작(6-411)
                }
            }
            else
            {
                // 점화 후 타겟을 시커 각도 안에 못 넣은 채 이 시간이 지나면 일반 시커로 돌아간다(무한 추적 방지).
                if (_seekerUnlimited)
                {
                    _acquireTimer += dt;
                    if (_acquireTimer >= _acquireWindow) { _seekerUnlimited = false; }
                }
                if (_straightTimer <= 0f) { Track(dt, TurnRate); }
                _speed = Mathf.Min(_speed + Acceleration * dt, MaxSpeed);
            }
            if (_exploded) { return; } // 플레어에 닿아 터졌다
            if (UpdateIntercept(dt)) { return; }
            if (Dispenser && TryDispense()) { return; }

            // 콜드 런치 중엔 기수와 무관하게 탄도 속도 벡터로 이동한다. 점화 후엔 기수 방향으로 난다(이번 프레임만큼 — 건너뛴 프레임은 이미 움직였다).
            _lodVel = _coldTimer > 0f ? _coldVelocity : transform.forward * _speed;   // 건너뛴 프레임에 이 속도로 움직인다
            Vector3 step = _lodVel * moveDt;
            Vector3 to = transform.position + step;

            if (CheckHit(from, to)) { return; }

            transform.position = to;
        }

        private const float LOD_DISTANCE = 2500f;
        private const float LOD_FAR_DISTANCE = 6000f;
        private const int LOD_FRAMES = 3;
        private const int LOD_FRAMES_FAR = 4;
        private const float LOD_CHECK = 0.25f;
        private float _lodCheck;
        private int _lodTier;          // 0 매 프레임, 1 먼(위치는 매 프레임), 2 아주 먼(위치도 계산 때만)
        private int _lodFrame;
        private bool _lodPending;
        private Vector3 _lodFrom;
        private float _lodDt;
        private float _lodMoveDt;      // 아주 먼 미사일이 건너뛴 프레임에 움직이지 않은 시간
        private Vector3 _lodVel;
        private float _fullRateUntil;

        /// 관전 카메라가 이 미사일을 찍는 동안(매 프레임 부른다) 매 프레임 계산한다 — 내가 멀리 있어도 화면에서 미사일 캠이 부드럽게.
        public void KeepFullRate() { _fullRateUntil = Time.time + 0.5f; _lodTier = 0; }

        /// 줄여 계산할 단계: 이 화면이 판정하지 않고, 내가 쏘거나 내가 탄 기체를 노린 것도 아니며, 내 자리에서 LOD_DISTANCE(1) · LOD_FAR_DISTANCE(2)보다 멀다.
        private int LodTier()
        {
            if (IsShooter || _targetIsMe || Time.time < _fullRateUntil) { return 0; }
            if (_targetFlares != null && Networking.IsOwner(_targetFlares.gameObject)) { return 0; }   // 내가 오너인 NPC의 플레어 판단이 이 미사일 위치를 본다(2026-11-30 검토)
            if (_targetEntity != null && _targetEntity.InVehicle) { return 0; }   // 내가 탄 기체(뒷자리 포함)를 노림
            if (IJudgeThisHit()) { return 0; }
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (!Utilities.IsValid(lp)) { return 0; }
            float sq = (lp.GetPosition() - transform.position).sqrMagnitude;
            if (sq > LOD_FAR_DISTANCE * LOD_FAR_DISTANCE) { return 2; }
            return sq > LOD_DISTANCE * LOD_DISTANCE ? 1 : 0;
        }

        // ───────────── 스쳐 지나가는 소리 (나를 노리고 빗나간 적 미사일) ─────────────

        // 발사할 때 표적이 내가 조종하는 기체였다(NPC 미사일만)
        private bool _targetIsMe;

        /// 나를 노린 미사일이 표적을 놓쳤다(지나쳐서 시커에서 벗어남·플레어): 그 순간 내 머리에서 FlybyRadius 안이면 한 번 소리를 낸다.
        /// 미사일은 음속보다 빨라 지나간 뒤에 들리므로 소리도 지나간 뒤 부분(충격음 → 멀어지는 굉음)이다. 매 프레임 계산이 없다 — 놓치는 순간 한 번만 본다.
        private void PlayFlybyIfNear()
        {
            if (!_targetIsMe || FlybySounds == null || FlybySounds.Length == 0) { return; }
            if (!TargetIsValid()) { return; }   // 내가 격추돼서 놓친 것 — 빗나간 게 아니다
            VRCPlayerApi local = Networking.LocalPlayer;
            if (!Utilities.IsValid(local)) { return; }
            Vector3 head = local.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position;
            if ((transform.position - head).sqrMagnitude > FlybyRadius * FlybyRadius) { return; }
            AudioSource s = FlybySounds[Random.Range(0, FlybySounds.Length)];
            if (s) { s.pitch = Random.Range(0.95f, 1.08f); s.Play(); }
        }

        /// SAV와 같은 규칙: 시커가 무력화된 프레임에는 직진하고, 그 상태가 UnlockTime 연속되면 타겟을 영구히 놓친다.
        private void Track(float dt, float turnRate)
        {
            // 에이스컴뱃처럼 플레어는 100% 통한다: 표적이 플레어를 켜면(켜진 동안 새로 쏜 미사일 포함) 표적을 놓치고 끌려간다.
            //  - NPC 전투기·수송기·폭격기: 플레어 장치(ACO_FlareDispenser.NetFlare)
            //  - 플레이어 기체: SAV 대응탄 — 이 미사일 종류(MissileType)에 맞는 NumActiveChaff/Flares/OtherCM이 0보다 크다.
            //    SAV는 대응탄 투하를 모두에게 보내고 각자 FlareActiveTime 동안 개수를 올려 두므로 어느 화면에서나 같은 시각에 켜진다.
            if (!_decoyed && !_targetLost && !IgnoreCountermeasures)
            {
                if (_targetFlares != null && _targetFlares.IsSunLureActive())
                {
                    // 햇빛: 표적(MR. S)이 태양 쪽으로 곧게 내빼는 중 — 방향과 상관없이 표적을 놓치고 태양으로 끌려간다(6-177).
                    // 일반 "플레어에 속음" 무전은 내지 않는다(플레어가 아니다 — 에이스 전용 햇빛 대사가 맡는다). 뒤의 빗나감 무전도 없게 결과는 알린 것으로 둔다
                    _outcomeReported = true;
                    _decoyed = true;
                    _decoySun = true;
                    _decoySunDir = _targetFlares.GetSunDir();
                    _targetFlares.ReportSunGlare();
                    LoseTarget();
                }
                else if (_targetFlares != null && _targetFlares.IsFlareActive())
                {
                    ReportOutcome(ACO_Chatter.EV_MISSILE_DECOYED);
                    _decoyed = true;
                    _decoyFlares = _targetFlares;
                    _decoyMiss = _targetFlares.GetLureMiss();
                    _decoyPassed = false;
                    if (_decoyMiss > 0f)
                    {
                        // 비켜 갈 쪽: 지금 미사일이 표적에서 벗어나 있는 쪽(진행 방향에 수직) — 기체를 가로지르지 않게. 거의 정면 축 위면 위로
                        Vector3 side = Vector3.ProjectOnPlane(transform.position - _target.position, transform.forward);
                        _decoyMissDir = side.sqrMagnitude > 1f ? side.normalized : Vector3.up;
                    }
                    LoseTarget();
                }
                else if (_targetSAV && SavCountermeasuresActive(_targetSAV))
                {
                    ReportOutcome(ACO_Chatter.EV_MISSILE_DECOYED);
                    _decoyed = true;
                    _decoySAV = _targetSAV;
                    _decoyPos = _target.position;
                    _decoyVel = _targetSAV.CurrentVel * SAV_FLARE_INHERIT;
                    _decoyStart = Time.time;
                    LoseTarget();
                }
            }
            if (_decoyed) { TrackDecoy(dt, turnRate); return; }
            if (_targetLost) { return; }
            if (EcmHub != null)
            {
                _ecmCheck -= dt;
                if (_ecmCheck <= 0f)
                {
                    _ecmCheck = ECM_CHECK;
                    _ecmHeld = EcmHub.IsJammed(transform.position) ? _ecmHeld + ECM_CHECK : 0f;
                    if (_ecmHeld >= ECM_BREAK)
                    {
                        LoseTarget();
                        return;
                    }
                }
            }

            if (!TargetIsValid() || _unlockTimer >= UnlockTime)
            {
                // 표적이 살아 있는데 시커가 놓쳤다(시커 범위 밖 등) = 빗나감. 표적이 사라진 경우(격추)는 격추 대사가 맡는다.
                if (TargetIsValid()) { ReportOutcome(ACO_Chatter.EV_MISSILE_MISS); }
                else if (Retarget()) { return; }
                LoseTarget();
                return;
            }

            Vector3 targetPos = _target.position;
            if (_hasLastTargetPos) { _targetMoveDir = targetPos - _lastTargetPos; }
            _lastTargetPos = targetPos;
            _hasLastTargetPos = true;
            // 이동량과 같은 구간으로 재야 하므로 시커 판정보다 먼저 갱신한다.
            UpdateTargetVelocity(targetPos);

            Vector3 toTarget = targetPos - transform.position;
            if (toTarget.sqrMagnitude < 0.000001f) { return; }
            Vector3 dirToTarget = toTarget.normalized;

            // RIO 피닉스(6-415): 중간유도(기수 원뿔 확인 + 로프트) → ACTIVE
            if (PhoenixGuide != null && !_phxActive)
            {
                if (PhoenixMidcourse(toTarget, turnRate, dt)) { return; }
            }

            // 시스키밍: 함선이면 해면 가까이 깔려 가다가 종말 거리에서 아래 유도로 꽂힌다(깔려 가는 동안 시커 각도 제한 없음)
            if (SeaSkim && _targetShip && !_skimTerminal)
            {
                if (SkimTowards(toTarget, turnRate, dt)) { _unlockTimer = 0f; return; }
            }

            // 탑 어택: 표적 위 진입 높이로 올라가며 날아가다가, 충분히 내려다보이면 내리꽂는다(그때부터 아래 유도 그대로)
            if (TopAttack && !_diving)
            {
                float horiz = new Vector2(toTarget.x, toTarget.z).magnitude;
                float above = transform.position.y - targetPos.y;
                float lookDown = Mathf.Atan2(above, Mathf.Max(horiz, 0.01f)) * Mathf.Rad2Deg;
                if (lookDown >= TopAttackDiveAngle || horiz <= TopAttackMinDistance)
                {
                    _diving = true;
                    _hasPrevLos = false;   // 비례항법 시선 기준을 새로 잡는다
                }
                else
                {
                    Vector3 aim = new Vector3(targetPos.x, targetPos.y + TopAttackAltitude, targetPos.z) - transform.position;
                    if (aim.sqrMagnitude > 0.000001f)
                    {
                        Quaternion climb = Quaternion.LookRotation(aim.normalized, Vector3.up);
                        transform.rotation = Quaternion.RotateTowards(transform.rotation, climb, Mathf.Min(turnRate, TopAttackClimbTurnRate) * dt);
                    }
                    _unlockTimer = 0f;
                    return;
                }
            }

            if (IsSeekerDefeated(dirToTarget))
            {
                _unlockTimer += dt;
                return;
            }
            _unlockTimer = 0f;

            if (GuidanceMode == GUIDE_PN)
            {
                if (SteerProportional(dirToTarget, turnRate, dt)) { return; }
                // 시선에서 크게 벗어나 있으면 아래 직접 추적으로 먼저 기수를 돌린다.
            }

            Vector3 desired = dirToTarget;
            if (GuidanceMode == GUIDE_LEAD)
            {
                // 예측 조준: 지금 속력으로 타겟과 만나는 요격점을 향한다.
                float t = InterceptTime(toTarget, _targetVel, Mathf.Max(_speed, 1f));
                Vector3 lead = targetPos + _targetVel * t - transform.position;
                if (lead.sqrMagnitude > 0.000001f) { desired = lead.normalized; }
            }

            if (WanderAngle > 0f) { desired = Wander(desired, toTarget.magnitude, dt); }
            Quaternion want = Quaternion.LookRotation(desired, transform.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turnRate * dt);
        }

        /// 피닉스 중간유도. true = 이번 프레임 유도를 끝냈다(로프트로 돌렸거나 놓쳤다), false = ACTIVE가 되어 아래 일반 유도로.
        private bool PhoenixMidcourse(Vector3 toTarget, float turnRate, float dt)
        {
            ACO_PhoenixScope g = PhoenixGuide;
            float dist = toTarget.magnitude;
            if (dist <= g.ActiveDistance)
            {
                _phxActive = true;
                // 속도는 바꾸지 않는다(6-443 — 종말 급가속 없음, 발사부터 최고 속도까지 서서히). 선회 · 시커만 ACTIVE 값으로
                TurnRate = Mathf.Max(TurnRate, g.ActiveTurnRate);
                MaxTrackingAngle = Mathf.Max(MaxTrackingAngle, g.ActiveSeekerAngle);
                IgnoreCountermeasures = true;
                _seekerUnlimited = false;
                _lockHoldTimer = Mathf.Max(_lockHoldTimer, 1f);   // 로프트에서 내려오며 기수가 덜 돌았어도 바로 놓치지 않게
                _hasPrevLos = false;
                return false;
            }
            _phxCheck -= dt;
            if (_phxCheck <= 0f)
            {
                _phxCheck = PHX_CHECK;
                // 원뿔 밖은 CONE_GRACE 동안 봐준다(동기화로 기수가 튀어도 — 6-443b). 그 사이에도 로프트 유도는 계속
                bool lost = !g.CarrierOk();
                if (!lost)
                {
                    if (g.InCone(_target.position)) { _phxOutAt = -1f; }
                    else if (_phxOutAt < 0f) { _phxOutAt = Time.time; }
                    else if (Time.time - _phxOutAt >= ACO_PhoenixScope.CONE_GRACE) { lost = true; }
                }
                if (lost)
                {
                    _phxLost = true;
                    ReportOutcome(ACO_Chatter.EV_MISSILE_MISS);
                    LoseTarget();
                    return true;
                }
            }
            // 로프트: 요격점 위로 남은 거리에 비례한 높이를 겨눈다 — 멀리선 솟고, ACTIVE 거리에 가까워지면 높이가 0으로 줄어 내리꽂는다
            float t = InterceptTime(toTarget, _targetVel, Mathf.Max(_speed, 1f));
            Vector3 aim = toTarget + _targetVel * t;
            float fade = Mathf.Clamp01((dist - g.ActiveDistance) / Mathf.Max(g.LoftFade, 1f));
            aim.y += Mathf.Min(dist * g.LoftRatio, g.LoftMax) * fade;
            if (aim.sqrMagnitude > 0.000001f)
            {
                Quaternion want = Quaternion.LookRotation(aim.normalized, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turnRate * dt);
            }
            _unlockTimer = 0f;
            return true;
        }

        /// 피닉스 상태(스코프 표시): 0 = 중간유도, 1 = ACTIVE, 2 = LOST(중간유도 중 원뿔 밖 · 표적 놓침), 3 = 끝(터짐 · 피닉스 아님).
        public int GetPhoenixState()
        {
            if (!_flying || _exploded || PhoenixGuide == null) { return 3; }
            if (_phxLost || (_targetLost && !_phxActive)) { return 2; }
            if (_targetLost) { return 3; }
            return _phxActive ? 1 : 0;
        }

        /// 지금 속력(m/s) — 스코프의 TTI.
        public float GetSpeed() { return _speed; }

        /// 비틀거림(MMP): 유도가 노리는 방향을 노이즈 각도(최대 WanderAngle)만큼 비튼다 — 미사일은 선회 한계로 그 방향을 쫓아 구불구불 난다
        /// (예전엔 유도 뒤에 기수를 조금 더 돌렸는데, 유도 선회(140)가 흔들림보다 빨라 매 프레임 바로잡혀 거의 곧았다). 표적 가까이에선 줄여 곧게 꽂는다.
        /// 노이즈는 발사 뒤 시각과 WanderSeed(슬롯·표적)로만 정해져 모든 화면이 같다.
        private Vector3 Wander(Vector3 desired, float dist, float dt)
        {
            _wanderAge += dt;
            float fade = 1f;
            if (WanderFadeDistance > 0f) { fade = Mathf.Clamp01((dist - WanderFadeDistance * 0.5f) / (WanderFadeDistance * 0.5f)); }
            if (fade <= 0f) { return desired; }
            float t = _wanderAge * WanderFrequency;
            // 펄린 노이즈는 0.5 근처에 몰려 있어 2.5배 해서 거의 끝까지 쓴다
            float yaw = Mathf.Clamp((Mathf.PerlinNoise(WanderSeed, t) - 0.5f) * 2.5f, -1f, 1f);
            float pitch = Mathf.Clamp((Mathf.PerlinNoise(WanderSeed + 37.1f, t + 11.3f) - 0.5f) * 2.5f, -1f, 1f);
            float a = WanderAngle * fade;
            Vector3 up = Mathf.Abs(desired.y) > 0.95f ? transform.up : Vector3.up;
            return Quaternion.LookRotation(desired, up) * (Quaternion.Euler(pitch * a, yaw * a, 0f) * Vector3.forward);
        }

        /// 시스키밍 한 프레임. 종말 거리에 들면 false(아래 보통 유도로 꽂힌다). 목표 고도 = 해수면 + SkimAltitude, 앞쪽(SKIM_LOOKAHEAD) 지형이 높으면 그 위로.
        /// 앞쪽 목표 고도 점을 겨누되 내려가는 각도는 SKIM_MAX_DIVE, 올라가는 각도는 SKIM_MAX_CLIMB까지 — 고도 오차가 줄수록 완만해져 해면에 꽂히지 않는다.
        private bool SkimTowards(Vector3 toTarget, float turnRate, float dt)
        {
            Vector3 flat = new Vector3(toTarget.x, 0f, toTarget.z);
            float horiz = flat.magnitude;
            if (horiz <= SkimTerminalDistance || horiz < 1f)
            {
                _skimTerminal = true;
                _hasPrevLos = false;   // 비례항법 시선 기준을 새로 잡는다
                return false;
            }
            Vector3 dir = flat / horiz;
            Vector3 pos = transform.position;
            float look = Mathf.Min(SKIM_LOOKAHEAD, horiz);

            _skimProbeTimer -= dt;
            if (_skimProbeTimer <= 0f)
            {
                _skimProbeTimer = 0.2f;
                _skimFloor = -100000f;
                _skimWater = -100000f;
                RaycastHit ground;
                Vector3 ahead = pos + dir * look;
                if (Physics.Raycast(new Vector3(ahead.x, pos.y + 1000f, ahead.z), Vector3.down, out ground, 4000f, GroundLayers, QueryTriggerInteraction.Ignore))
                {
                    _skimFloor = ground.point.y + SKIM_TERRAIN_CLEARANCE;
                }
                // 해수면은 표적 기준점이 아니라 실제 수면 — 물에 잠겨 가는 함선(육상전함)은 기준점이 수면보다 낮다
                RaycastHit sea;
                if (WaterLayers.value != 0 && Physics.Raycast(new Vector3(ahead.x, pos.y + 1000f, ahead.z), Vector3.down, out sea, 4000f, WaterLayers.value, QueryTriggerInteraction.Collide))
                {
                    _skimWater = sea.point.y;
                }
            }
            float alt = Mathf.Max(Mathf.Max(_targetShip.transform.position.y, _skimWater) + SkimAltitude, _skimFloor);
            float pitch = Mathf.Atan2(alt - pos.y, look) * Mathf.Rad2Deg;
            pitch = Mathf.Clamp(pitch, -SKIM_MAX_DIVE, SKIM_MAX_CLIMB);
            Vector3 want = Quaternion.AngleAxis(-pitch, Vector3.Cross(Vector3.up, dir).normalized) * dir;
            if (want.sqrMagnitude < 0.000001f) { return true; }
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(want, Vector3.up), turnRate * dt);
            return true;
        }

        /// 속은 미사일: 플레어가 켜져 있는 동안 떨어지는 플레어를 직접 추적하고, 닿으면 피해 없이 터진다. 꺼지면 그대로 직진.
        private void TrackDecoy(float dt, float turnRate)
        {
            if (_decoySun)
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(_decoySunDir, transform.up), turnRate * dt);
                return;
            }
            Vector3 flare;
            if (_decoyFlares != null)
            {
                if (!_decoyFlares.IsFlareActive()) { return; }
                flare = _decoyFlares.GetFlarePosition();
            }
            else if (_decoySAV != null)
            {
                if (!SavCountermeasuresActive(_decoySAV)) { return; }
                float t = Time.time - _decoyStart;
                flare = _decoyPos + _decoyVel * t + Physics.gravity * (0.5f * SAV_FLARE_GRAVITY * t * t);
            }
            else { return; }
            if (_decoyMiss > 0f)
            {
                // 빗나가는 미끼: 끌려간 점 옆(_decoyMiss)을 노리고, 그 점을 지나치면 곧게 — 터지지 않는다(수명·지형에서 끝난다)
                if (_decoyPassed) { return; }
                Vector3 aim = flare + _decoyMissDir * _decoyMiss - transform.position;
                if (Vector3.Dot(aim, transform.forward) <= 0f) { _decoyPassed = true; return; }
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(aim.normalized, transform.up), turnRate * dt);
                return;
            }
            Vector3 to = flare - transform.position;
            if (to.sqrMagnitude <= ProximityRadius * ProximityRadius)
            {
                Explode(false);
                return;
            }
            Quaternion want = Quaternion.LookRotation(to.normalized, transform.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turnRate * dt);
        }

        private bool SavCountermeasuresActive(SaccAirVehicle sav)
        {
            if (!AnyCountermeasure) { return (int)sav.GetProgramVariable(CMTypes[_missileType]) > 0; }
            for (int i = 0; i < CMTypes.Length; i++)
            {
                if ((int)sav.GetProgramVariable(CMTypes[i]) > 0) { return true; }
            }
            return false;
        }

        /// 비례항법: 기수 회전율 = N x 시선 회전율. 시선이 돌지 않으면(충돌 코스) 직진하고, 돌면 그보다 N배 빨리 앞질러 돈다.
        /// 기수가 시선에서 PNPursuitAngle 넘게 벗어나 있으면 false를 돌려 직접 추적에 맡긴다.
        private bool SteerProportional(Vector3 dirToTarget, float turnRate, float dt)
        {
            float now = Time.time;
            float elapsed = now - _prevLosTime;
            if (_hasPrevLos && elapsed > 0f && elapsed < 0.2f)
            {
                // |a x b| = sin(사잇각), 방향 = 회전축 → 작은 각에서 각속도 벡터가 된다. 타겟 위치 흔들림을 줄이려 평활한다.
                Vector3 rate = Vector3.Cross(_prevLos, dirToTarget) / elapsed;
                _losRate = Vector3.Lerp(_losRate, rate, 0.5f);
            }
            else
            {
                _losRate = Vector3.zero;
            }
            _prevLos = dirToTarget;
            _prevLosTime = now;
            _hasPrevLos = true;

            if (Vector3.Angle(transform.forward, dirToTarget) > PNPursuitAngle) { return false; }

            Vector3 cmd = _losRate * NavigationConstant;
            float cmdRate = cmd.magnitude * Mathf.Rad2Deg;
            if (cmdRate > 0.0001f)
            {
                float step = Mathf.Min(cmdRate, turnRate) * dt;
                transform.rotation = Quaternion.AngleAxis(step, cmd / cmd.magnitude) * transform.rotation;
            }
            return true;
        }

        /// |D + V·t| = s·t 를 t에 대해 푼다(D = 타겟-미사일, V = 타겟 속도, s = 미사일 속력). 해가 없으면 0(직접 추적).
        private float InterceptTime(Vector3 d, Vector3 v, float s)
        {
            float a = Vector3.Dot(v, v) - s * s;
            float b = 2f * Vector3.Dot(d, v);
            float c = Vector3.Dot(d, d);

            float t = 0f;
            if (Mathf.Abs(a) < 0.0001f)
            {
                if (b < 0f) { t = -c / b; }
            }
            else
            {
                float disc = b * b - 4f * a * c;
                if (disc < 0f) { return 0f; }
                float root = Mathf.Sqrt(disc);
                float t1 = (-b - root) / (2f * a);
                float t2 = (-b + root) / (2f * a);
                if (t1 > 0f && t2 > 0f) { t = Mathf.Min(t1, t2); }
                else if (t1 > 0f) { t = t1; }
                else if (t2 > 0f) { t = t2; }
            }
            return Mathf.Clamp(t, 0f, MaxLeadTime);
        }

        /// 타겟 속도. 원격 기체 위치는 네트워크 보간으로 흔들리므로 가능하면 직접 받는다(NPC AI와 같은 규칙).
        private void UpdateTargetVelocity(Vector3 targetPos)
        {
            float now = Time.time;
            float elapsed = now - _lastVelSampleTime;
            _lastVelSampleTime = now;

            if (_targetSAV != null) { _targetVel = _targetSAV.CurrentVel; return; }
            if (_targetNPC != null) { _targetVel = _targetNPC.transform.forward * _targetNPC.Speed; return; }

            // 위치 미분(_targetMoveDir는 Track이 매 프레임 갱신하는 이동량).
            if (elapsed > 0f && elapsed < 0.2f)
            {
                Vector3 raw = _targetMoveDir / elapsed;
                _targetVel = Vector3.Lerp(_targetVel, raw, 1f - Mathf.Exp(-elapsed / TARGET_VEL_SMOOTH_TIME));
            }
        }

        private bool IsSeekerDefeated(Vector3 dirToTarget)
        {
            if (_lockHoldTimer > 0f) { return false; }
            float angle = Vector3.Angle(dirToTarget, transform.forward);
            if (_seekerUnlimited)
            {
                // 점화 후 타겟이 처음 시커 각도 안에 들어오면 그때부터 일반 시커로 돌아간다.
                if (_coldTimer <= 0f && angle <= MaxTrackingAngle) { _seekerUnlimited = false; }
            }
            else if (angle > MaxTrackingAngle)
            {
                return true;
            }

            // NPC 전투기의 플레어는 Track에서 처리한다(켜져 있으면 100% 속는다). 노칭/SAV 대응탄 변수는 NPC에 없다.
            if (_targetAI != null || _targetFlares != null) { return false; }

            // 대응책과 노칭은 SAV 기체에만 적용된다(변수가 거기에만 있다).
            if (!_targetSAV) { return false; }

            // 대응탄(플레어/채프)은 Track에서 처리한다 — 켜져 있으면 100% 속는다(에이스컴뱃식).

            // 노칭: 타겟이 시선과 직각으로 움직이며 지평선 근처에 있을 때 (SAV L417과 동일, NotchAngle 0이면 비활성). 대기만 시커는 무시한다.
            if (!IgnoreCountermeasures && _targetMoveDir.sqrMagnitude > 0.000001f
                && Vector3.Dot(Vector3.up, dirToTarget) < _notchHorizonDot
                && Mathf.Abs(Vector3.Dot(_targetMoveDir.normalized, dirToTarget)) < _notchLimitDot)
            {
                return true;
            }

            return false;
        }

        // ───────────── CIWS 요격 ─────────────

        /// 이 미사일의 속도(CIWS 리드 조준용).
        public Vector3 GetVelocity() { return _coldTimer > 0f ? _coldVelocity : transform.forward * _speed; }

        /// 격추되지 않는가: 시스키밍으로 함선을 노리는 중. CIWS는 그래도 쏜다(붙잡혀 있는 동안 다른 미사일을 못 막는다).
        private bool InterceptImmune() { return SeaSkim && _targetShip; }

        /// 0.1초마다 나를 덮는 CIWS를 고르고, 매 프레임 맡은 CIWS 하나에 틱한다(그 CIWS가 다른 미사일을 쏘는 중이면 다음 CIWS).
        /// 요격되면 true(터졌다). 표적이 있는 동안만 — 놓친 미사일은 위협이 아니라 막지 않는다.
        private bool UpdateIntercept(float dt)
        {
            if (InterceptSites == null || InterceptSites.Length == 0) { return false; }
            if (HubSlot >= 0) { return false; }   // 요격 관리자가 판정한다(HubIntercepted로 알려 준다)
            if (_targetLost || _decoyed || !TargetIsValid()) { _icSite = null; return false; }

            _icScanTimer -= dt;
            if (_icScanTimer <= 0f)
            {
                _icScanTimer = IC_SCAN_INTERVAL;
                _icNearCount = 0;
                Vector3 p = transform.position;
                for (int i = 0; i < InterceptSites.Length && _icNearCount < _icNear.Length; i++)
                {
                    ACO_AAGunSite site = InterceptSites[i];
                    if (!site || (site.transform.position - p).sqrMagnitude > IC_SCAN_RANGE_SQ) { continue; }
                    if (!site.CanIntercept(p, _target)) { continue; }
                    _icNear[_icNearCount] = site;
                    _icNearCount++;
                }
            }
            if (_icNearCount == 0) { _icSite = null; return false; }

            bool noKill = InterceptImmune();
            int result = -1;
            if (_icSite)
            {
                result = _icSite.InterceptTick(this, _target, dt, noKill);
                if (result < 0) { _icSite = null; }
            }
            for (int k = 0; result < 0 && k < _icNearCount; k++)
            {
                ACO_AAGunSite site = _icNear[k];
                if (!site) { continue; }
                result = site.InterceptTick(this, _target, dt, noKill);
                if (result >= 0) { _icSite = site; }
            }
            if (result != 1) { return false; }
            Intercept();
            return true;
        }

        // ───────────── 요격 관리자(6-379) ─────────────

        /// 요격 대상이 될 수 있는가(날고 있고 표적을 쫓는 중 — 놓치거나 플레어에 속은 미사일은 막지 않는다).
        public bool HubTracking() { return _flying && !_exploded && !_targetLost && !_decoyed && TargetIsValid(); }

        /// 격추되지 않는가(시스키밍 — CIWS가 쏘기만 하고 붙잡혀 있다).
        public bool HubNoKill() { return InterceptImmune(); }

        /// 관리자가 요격을 알린다(그 CIWS로 — 무음 요격 판단).
        public void HubIntercepted(ACO_AAGunSite site)
        {
            if (!_flying || _exploded) { return; }
            _icSite = site;
            Intercept();
        }

        private void HubLeave()
        {
            if (HubSlot < 0) { return; }
            int slot = HubSlot;
            HubSlot = -1;
            if (InterceptHub != null) { InterceptHub.Unregister(slot, this); }
        }

        /// CIWS에 요격됐다: 피해·범위 피해 없이 그 자리에서 터진다. 쏜 사람에게 "요격됨", 나를 노린 미사일이면 "아군 CIWS가 막음" 무전.
        private void Intercept()
        {
            _intercepted = true;
            bool silent = _icSite != null && _icSite.SilentIntercept;   // 가디언 드론·LUNA UAV는 요격 무전을 내지 않는다
            if (silent) { _outcomeReported = true; }   // 결과는 났다 — 뒤에 빗나감 무전도 내지 않게
            else { ReportOutcome(ACO_Chatter.EV_MISSILE_INTERCEPTED); }
            if (Chatter && !silent && !ShooterJudgesHit && _targetEntity && _targetEntity.Piloting) { Chatter.Report(ACO_Chatter.EV_CIWS_SAVE, ""); }
            Explode(false);
        }

        /// 표적이 격추·소멸했다: RetargetPool에서 RetargetRange 안의 가장 가까운 살아 있는 적으로 옮긴다. 옮겼으면 true.
        private bool Retarget()
        {
            if (RetargetPool == null || RetargetPool.Length == 0) { return false; }
            Vector3 p = transform.position;
            GameObject best = null;
            float bestSq = RetargetRange * RetargetRange;
            for (int i = 0; i < RetargetPool.Length; i++)
            {
                GameObject g = RetargetPool[i];
                if (!g || !g.activeInHierarchy || g == LaunchTarget) { continue; }
                float d = (g.transform.position - p).sqrMagnitude;
                if (d >= bestSq) { continue; }
                SaccEntity e = g.GetComponentInParent<SaccEntity>();
                if (e && (e.dead || e == EntityControl)) { continue; }
                bestSq = d;
                best = g;
            }
            if (!best) { return false; }

            StopIncomingWarning();
            if (_targetFlares) { _targetFlares.UnregisterIncoming(this); }
            LaunchTarget = best;
            ResolveTarget();
            _unlockTimer = 0f;
            _hasLastTargetPos = false;
            _targetMoveDir = Vector3.zero;
            _targetVel = Vector3.zero;
            _hasPrevLos = false;
            _losRate = Vector3.zero;
            StartIncomingWarning();
            if (_targetFlares) { _targetFlares.RegisterIncoming(this); }
            return true;
        }

        private void LoseTarget()
        {
            if (_targetLost) { return; }
            _targetLost = true;
            PlayFlybyIfNear();
            StopIncomingWarning();
            if (_targetFlares) { _targetFlares.UnregisterIncoming(this); }
        }

        /// 아직 표적을 쫓고 있는가(NPC가 플레어를 뿌릴지 판단할 때 읽는다).
        public bool IsTracking() { return _flying && !_exploded && !_targetLost; }

        /// 지금 쫓는 표적 마커(없으면 null) — 관전 카메라의 표적 캠.
        public Transform GetTargetTransform() { return _target; }

        /// 날고 있는가(레이더 표시 — 표적을 놓쳐도 터지기 전까지는 true).
        public bool IsFlying() { return _flying && !_exploded; }

        private bool TargetIsValid()
        {
            if (!_target || !_target.gameObject.activeInHierarchy) { return false; }
            if (_targetEntity && _targetEntity.dead) { return false; }
            return true;
        }

        /// 이 자리가 바다(WaterLayers — 트리거 상자) 안인가.
        private bool InWater(Vector3 p)
        {
            if (WaterLayers.value == 0) { return false; }
            return Physics.OverlapSphereNonAlloc(p, 0.25f, _waterHits, WaterLayers.value, QueryTriggerInteraction.Collide) > 0;
        }

        /// 고속 미사일이 타겟을 지나쳐 버리는(터널링) 문제를 막기 위해 이번 프레임 이동 구간과의 최단 거리로 판정한다.
        /// 대응책에 무력화된(타겟을 놓친) 미사일은 근접 신관이 동작하지 않는다 — ProximityAnyEnemy(아무 적 항공기에 반응)만 그때도 동작한다.
        private bool CheckHit(Vector3 from, Vector3 to)
        {
            if (!_targetLost && TargetIsValid())
            {
                Vector3 targetPos = _target.position;
                Vector3 step = to - from;
                float stepLenSq = step.sqrMagnitude;

                float closest;
                if (stepLenSq < 0.000001f)
                {
                    closest = Vector3.Distance(from, targetPos);
                }
                else
                {
                    float t = Mathf.Clamp01(Vector3.Dot(targetPos - from, step) / stepLenSq);
                    closest = Vector3.Distance(from + step * t, targetPos);
                }

                if (closest <= ProximityRadius)
                {
                    Explode(true);
                    return true;
                }
            }

            Vector3 burst;
            if (ProximityAnyEnemy && FindEnemyNear(from, to, out burst))
            {
                transform.position = burst;
                Explode(false);
                return true;
            }

            // 땅은 트리거를 빼고, 물은 일반 콜라이더와 트리거를 모두(SAV 바다는 기체가 뜨도록 트리거 상자다) 따로 본다 —
            // 물 레이어엔 바다만 있어 락온 마커 같은 다른 트리거는 안 걸린다. 둘 다 맞으면 가까운 쪽(위에서 떨어지면 수면이 먼저).
            RaycastHit ground;
            RaycastHit water;
            bool hitGround = Physics.Linecast(from, to, out ground, GroundLayers.value & ~WaterLayers.value, QueryTriggerInteraction.Ignore);
            bool hitWater = Physics.Linecast(from, to, out water, WaterLayers.value, QueryTriggerInteraction.Collide);
            if (hitWater && (!hitGround || water.distance <= ground.distance))
            {
                transform.position = water.point;
                _explodeSurface = SURFACE_WATER;
                _explodeNormal = Vector3.up;
                Explode(false);
                return true;
            }
            if (hitGround)
            {
                // 유닛 히트박스(17)에 닿았을 때만 직접 맞은 표적 — 선체(Environment) 같은 큰 콜라이더는 본체로 이어져 코어가 "직접" 맞은 걸로 잘못 친다
                _directPart = ground.collider && ground.collider.gameObject.layer == 17 ? ground.collider.GetComponentInParent<SaccTarget>() : null;
                transform.position = ground.point;
                _explodeSurface = SURFACE_GROUND;
                _explodeNormal = ground.normal;
                Explode(false);
                return true;
            }

            return false;
        }

        // 터진 자리(연출): 공중·표적·요격 = ExplosionObject, 땅 = GroundExplosionObject, 물 = WaterExplosionObject(비었으면 ExplosionObject)
        private const int SURFACE_AIR = 0;
        private const int SURFACE_GROUND = 1;
        private const int SURFACE_WATER = 2;
        private int _explodeSurface;
        private Vector3 _explodeNormal = Vector3.up;

        /// 폭발 오브젝트는 어디서 터지든 켜고, 땅·물이면 그 면의 오브젝트를 더 켠다. 땅·물 연출은 위(+Y)를 닿은 면의 법선으로 돌린다(물기둥·흙먼지가 똑바로 서게).
        private void ShowExplosion()
        {
            if (ExplosionObject) { ExplosionObject.SetActive(true); }
            GameObject extra = null;
            if (_explodeSurface == SURFACE_GROUND) { extra = GroundExplosionObject; }
            else if (_explodeSurface == SURFACE_WATER) { extra = WaterExplosionObject; }
            if (!extra) { return; }
            extra.transform.rotation = Quaternion.FromToRotation(Vector3.up, _explodeNormal.sqrMagnitude > 0.0001f ? _explodeNormal : Vector3.up);
            extra.SetActive(true);
        }

        private void HideExplosions()
        {
            if (ExplosionObject) { ExplosionObject.SetActive(false); }
            if (GroundExplosionObject) { GroundExplosionObject.SetActive(false); }
            if (WaterExplosionObject) { WaterExplosionObject.SetActive(false); }
        }

        /// ProximityAnyEnemy: 이동 구간에서 적 항공기 마커 중심이 ProximityRadius 안에 드는 가장 이른 점(ACO_Ordnance와 같은 규칙).
        private bool FindEnemyNear(Vector3 from, Vector3 to, out Vector3 point)
        {
            point = to;
            Vector3 step = to - from;
            float lenSq = step.sqrMagnitude;
            float r = ProximityRadius;
            int n = Physics.OverlapSphereNonAlloc(from + step * 0.5f, r + Mathf.Sqrt(lenSq) * 0.5f, _proxHits, PROXIMITY_LAYERS, QueryTriggerInteraction.Collide);
            float bestT = 2f;
            for (int i = 0; i < n; i++)
            {
                Collider c = _proxHits[i];
                if (!c) { continue; }
                if (EntityControl && c.transform.IsChildOf(EntityControl.transform)) { continue; }
                SaccTarget target = c.GetComponentInParent<SaccTarget>();
                if (!target || target.Health <= 0f) { continue; }
                ACO_EscortUnit escort = c.GetComponentInParent<ACO_EscortUnit>();
                if (escort != null && !escort.Hostile) { continue; }
                if (c.GetComponentInParent<ACO_Wingman>() != null) { continue; }   // 아군 편대(6-273)
                Vector3 p = c.transform.position;
                float t = lenSq > 0.000001f ? Mathf.Clamp01(Vector3.Dot(p - from, step) / lenSq) : 0f;
                Vector3 q = from + step * t;
                if ((p - q).sqrMagnitude > r * r || t >= bestT) { continue; }
                bestT = t;
                point = q;
            }
            return bestT <= 1f;
        }

        private void Explode(bool hitTarget)
        {
            if (_exploded) { return; }
            _exploded = true;
            _flying = false;
            HubLeave();

            StopIncomingWarning();
            if (_targetFlares) { _targetFlares.UnregisterIncoming(this); }
            // 결과 대사: 맞혔으면 격추 대사(작전판), 놓친 건 표적을 잃는 순간(시커 이탈·플레어)에 이미 알렸다 — 터질 때는 따로 알리지 않는다.
            _outcomeReported = true;

            // 데미지는 피격 대상의 오너에서만 적용한다.
            // SaccTarget/SaccEntity가 내부적으로 로컬 적용 + 다른 클라이언트 전파를 처리한다.
            if (hitTarget && IJudgeThisHit())
            {
                if (_targetStatic)
                {
                    NoteHit(_targetStatic);
                    _targetStatic.WeaponDamageTarget(Damage, gameObject, StaticWeaponType());
                }
                else if (_targetEntity)
                {
                    _targetEntity.WeaponDamageVehicle(Damage, gameObject, WeaponType);
                    if (HitExtensionEvent.Length > 0) { _targetEntity.SendEventToExtensions(HitExtensionEvent); }   // 판정 화면 = 맞은 조종사 화면
                    ApplyImpact();
                }
            }

            // 범위 피해: 명중이든 지형 충돌이든 터진 자리에서. 정통으로 맞은 표적은 이미 받았으므로 뺀다.
            // 산탄(SCM)은 공중에서 터지므로 여기선 없다 — 자탄이 떨어지는 자리마다 SubmunitionHit으로 들어간다.
            if (SplashRadius > 0f && ShooterJudgesHit && IsShooter && !_intercepted && !_dispensed)
            {
                if (hitTarget) { _directPart = _targetStatic; }
                ApplySplash(transform.position, hitTarget ? _targetStatic : null, _directPart);
            }

            for (int i = 0; i < DisableOnExplode.Length; i++)
            {
                if (DisableOnExplode[i]) { DisableOnExplode[i].SetActive(false); }
            }

            ShowExplosion();
            if (!_dispensed) { ShowSplashVisual(); }
            PlayExplosionSound();
            SetTrailEmission(false, false);

            // 산탄은 자탄이 다 떨어지고 파티클이 사라질 때까지 기다린다(자식이라 먼저 끄면 같이 사라진다)
            float wait = _dispensed ? Mathf.Max(ExplosionDuration, Dispenser.GetDuration()) : ExplosionDuration;
            SendCustomEventDelayedSeconds(nameof(MoveBackToPool), wait);
        }

        /// 산탄(SCM): 살아 있는 표적까지 BurstDistance 안이면 표적 쪽으로 자탄을 뿌리고 탄체는 터진다. 표적을 놓쳤으면 뿌리지 않고 보통 탄처럼 날아간다.
        private bool TryDispense()
        {
            if (_coldTimer > 0f || _straightTimer > 0f) { return false; }
            Vector3 d;
            if (_targetLost || _decoyed || !TargetIsValid())
            {
                // 표적을 놓쳤다: 앞쪽 땅이나 바다가 BurstDistance 안에 들어오면 그쪽으로 뿌린다 — 공중에 뿌리면 어디에도 안 닿는다
                d = transform.forward;
                if (!Dispenser.HasGroundAhead(transform.position, d)) { return false; }
            }
            else
            {
                d = _target.position - transform.position;
                float r = Dispenser.BurstDistance;
                if (d.sqrMagnitude > r * r) { return false; }
            }
            _dispensed = true;
            Dispenser.Burst(transform.position, d.normalized);
            Explode(false);
            return true;
        }

        /// 자탄 하나가 떨어졌다(ACO_Dispenser): 그 자리에 범위 피해 한 번 — 무장 Damage·SplashRadius(강화 반영), 쏜 사람 화면에서만.
        public void SubmunitionHit(Vector3 point, SaccTarget direct)
        {
            if (SplashRadius > 0f && ShooterJudgesHit && IsShooter) { ApplySplash(point, null, direct); }
        }

        /// 폭발 범위 표시: SplashVisual을 반경에 맞춘다(부모 크기를 나눠 월드 반지름 = SplashRadius). GrowTime이 있으면 프레임마다 키운다.
        private void ShowSplashVisual()
        {
            float radius = SplashRadius > 0f ? SplashRadius : VisualSplashRadius;
            if (!SplashVisual || radius <= 0f) { return; }
            Transform parent = SplashVisual.parent;
            float parentScale = parent != null ? Mathf.Max(Mathf.Abs(parent.lossyScale.x), 0.0001f) : 1f;
            _splashVisualScale = Vector3.one * (radius / Mathf.Max(SplashVisualRadius, 0.0001f) / parentScale);
            if (SplashVisualGrowTime <= 0f)
            {
                SplashVisual.localScale = _splashVisualScale;
                return;
            }
            _splashGrowStart = Time.time;
            SplashVisual.localScale = _splashVisualScale * 0.05f;
            SendCustomEventDelayedFrames(nameof(_GrowSplashVisual), 1);
        }

        public void _GrowSplashVisual()
        {
            if (!SplashVisual) { return; }
            float t = Mathf.Clamp01((Time.time - _splashGrowStart) / Mathf.Max(SplashVisualGrowTime, 0.0001f));
            float k = 1f - (1f - t) * (1f - t);   // 처음엔 빠르게, 끝에서 천천히
            SplashVisual.localScale = _splashVisualScale * Mathf.Lerp(0.05f, 1f, k);
            if (t < 1f) { SendCustomEventDelayedFrames(nameof(_GrowSplashVisual), 1); }
        }


        /// ACO_Ordnance와 같은 규칙: 반경 안의 SaccTarget마다 가장 가까운 콜라이더 거리로 한 번, 중심 Damage → 가장자리 MinSplashFraction.
        /// 쏜 기체와 아군(호위 대상)은 빼고, skip(정통으로 맞은 표적)도 뺀다. 함선 부위는 direct(직접 닿은 부위)가 아니면 PartSplashScale을 곱한다(FullPartSplash면 그대로).
        /// 장갑 표적(전차 · 벙커 — 6-351)의 범위 피해 배율. 장갑이 없으면 1.
        private float ArmorSplash(SaccTarget target, float distance)
        {
            ACO_MobileUnit mu = target.GetComponentInParent<ACO_MobileUnit>();
            if (mu != null) { return mu.GetSplashScale(distance); }
            ACO_StaticTarget st = target.GetComponentInParent<ACO_StaticTarget>();
            return st != null ? st.GetSplashScale(distance) : 1f;
        }

        private void ApplySplash(Vector3 center, SaccTarget skip, SaccTarget direct)
        {
            int n = Physics.OverlapSphereNonAlloc(center, SplashRadius, _splashHits, SplashLayers);
            int damagedCount = 0;
            for (int i = 0; i < n; i++)
            {
                Collider c = _splashHits[i];
                if (!c) { continue; }
                SaccTarget target = c.GetComponentInParent<SaccTarget>();
                if (!target || target == skip || target.Health <= 0f) { continue; }
                if (EntityControl && c.transform.IsChildOf(EntityControl.transform)) { continue; }
                ACO_EscortUnit escort = c.GetComponentInParent<ACO_EscortUnit>();
                if (escort != null && !escort.Hostile) { continue; }
                if (c.GetComponentInParent<ACO_Wingman>() != null) { continue; }   // 아군 편대(6-273)

                bool done = false;
                for (int k = 0; k < damagedCount; k++) { if (_splashDamaged[k] == target) { done = true; break; } }
                if (done) { continue; }
                if (ACO_TerrainFeatures.SplashBlockedByTunnel(center, c.bounds.center)) { continue; }   // 터널 바위 너머(6-271)

                float best = float.MaxValue;
                for (int j = i; j < n; j++)
                {
                    Collider cj = _splashHits[j];
                    if (!cj || cj.GetComponentInParent<SaccTarget>() != target) { continue; }
                    float d = Vector3.Distance(center, cj.bounds.ClosestPoint(center));
                    if (d < best) { best = d; }
                }
                float t = Mathf.Clamp01(best / SplashRadius);
                float scale = 1f;
                if (target != direct)
                {
                    ACO_Warship ship = target.GetComponentInParent<ACO_Warship>();
                    if (ship != null)
                    {
                        if (ship.IsSplashImmune(target)) { continue; }   // 코어는 직접 맞혀야만(예외 무기도)
                        if (!FullPartSplash) { scale = ship.GetSplashScale(target); }
                    }
                    scale *= ArmorSplash(target, best);   // 전차 · 벙커(6-351)
                }
                NoteHit(target);
                target.WeaponDamageTarget(Damage * Mathf.Lerp(1f, MinSplashFraction, t) * scale, gameObject, StaticWeaponType());
                if (damagedCount < MAX_SPLASH_HITS) { _splashDamaged[damagedCount] = target; damagedCount++; }
            }
        }

        /// 피해를 넣기 전에 공격자를 직접 적는다. SaccTarget은 오너가 아닌 쏜 사람 화면에서 격추를 미리 판정해(PredictExplode) 자기 피해 이벤트를 버리므로
        /// 한 방에 부순 표적은 LastHitByPlayer가 비어 작전판에 UNKNOWN으로 뜨고 개인 점수도 빠진다(SAV 파일은 고치지 않는다).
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

        private void NoteHit(SaccTarget target)
        {
            FixStaleDead(target);
            target.LastHitByPlayer = Networking.LocalPlayer;
            target.LastHitWeaponType = StaticWeaponType();
        }

        /// 피격 기체를 밀고 기수를 튕긴다. 명중 판정을 하는 클라이언트(=그 기체의 오너, 플레이어 기체면 조종사)에서만 불리므로
        /// 기체 물리가 실제로 돌고 있는 곳에 힘이 들어간다. 키네마틱(NPC 등)이면 건너뛴다.
        private void ApplyImpact()
        {
            Rigidbody rb = _targetEntity.VehicleRigidbody;
            if (!rb || rb.isKinematic) { return; }

            Vector3 dir = transform.forward;
            if (ImpactPush > 0f) { rb.AddForce(dir * ImpactPush, ForceMode.VelocityChange); }

            if (ImpactSpin > 0f)
            {
                // 무게중심에서 비켜 맞은 만큼 그 반대쪽으로 돈다(미사일 진행 방향 × 무게중심까지의 거리). 정통으로 맞으면 무작위 축.
                Vector3 axis = Vector3.Cross(dir, rb.worldCenterOfMass - transform.position);
                if (axis.sqrMagnitude < 0.01f) { axis = Random.onUnitSphere; }
                rb.AddTorque(axis.normalized * (ImpactSpin * Mathf.Deg2Rad), ForceMode.VelocityChange);
            }
        }

        /// 폭발음: 면에 맞는 소리 묶음(비었으면 ExplosionSounds)에서 하나.
        private void PlayExplosionSound()
        {
            AudioSource[] sounds = ExplosionSounds;
            if (_explodeSurface == SURFACE_GROUND && GroundExplosionSounds != null && GroundExplosionSounds.Length > 0) { sounds = GroundExplosionSounds; }
            else if (_explodeSurface == SURFACE_WATER && WaterExplosionSounds != null && WaterExplosionSounds.Length > 0) { sounds = WaterExplosionSounds; }
            if (sounds == null || sounds.Length == 0) { return; }
            AudioSource sound = sounds[Random.Range(0, sounds.Length)];
            if (!sound) { return; }
            sound.pitch = Random.Range(0.94f, 1.2f);
            sound.Play();
        }

        private bool _ignitePending;

        /// 점화 불꽃 오브젝트(IgniteEffectsAfterCold일 때만 — 다른 미사일은 비어 있다).
        private void SetIgniteObjects(bool on)
        {
            if (!IgniteEffectsAfterCold || IgniteObjects == null) { return; }
            for (int i = 0; i < IgniteObjects.Length; i++) { if (IgniteObjects[i] && IgniteObjects[i].activeSelf != on) { IgniteObjects[i].SetActive(on); } }
        }

        /// 후연 방출을 켜거나 끈다. 끌 때는 이미 뿌린 파티클을 그대로 둔다(clear는 발사 시에만).
        private void SetTrailEmission(bool on, bool clear)
        {
            if (TrailParticles == null) { return; }
            for (int i = 0; i < TrailParticles.Length; i++)
            {
                ParticleSystem ps = TrailParticles[i];
                if (!ps) { continue; }
                if (clear) { ps.Clear(); }
                ParticleSystem.EmissionModule em = ps.emission;
                em.enabled = on;
                if (on && !ps.isPlaying) { ps.Play(); }
            }
        }

        /// 모든 클라이언트가 같은 미사일을 재현하므로 각자 자기 화면의 타겟 기체 카운터를 올린다.
        /// 카운터는 동기화되지 않는 로컬 값이라(SAV도 동일) 조종 중인 플레이어 자신의 클라이언트 값만 의미가 있다.
        private void StartIncomingWarning()
        {
            if (!SendMissileIncoming || !_targetSAV || _missileIncoming) { return; }

            _targetAnimator = (Animator)_targetSAV.GetProgramVariable("VehicleAnimator");
            if (!IsTargetOccupied()) { return; }

            string key = MissileTypes[_missileType];
            _targetSAV.SetProgramVariable(key, (int)_targetSAV.GetProgramVariable(key) + 1);
            _missileIncoming = true;
            UpdateIncomingAnimator();
            if (Rwr) { Rwr.AddMissile(transform, _targetEntity); }
        }

        /// 타겟을 놓치거나 폭발하면 경고를 내린다. 비어 있는 기체는 SAV가 하차 시 카운터를 0으로 리셋하므로 감소시키지 않는다.
        private void StopIncomingWarning()
        {
            if (!_missileIncoming) { return; }
            _missileIncoming = false;
            if (Rwr) { Rwr.RemoveMissile(transform); }
            if (!_targetSAV) { return; }

            if (IsTargetOccupied())
            {
                string key = MissileTypes[_missileType];
                int count = (int)_targetSAV.GetProgramVariable(key) - 1;
                if (count < 0) { count = 0; }
                _targetSAV.SetProgramVariable(key, count);
            }
            UpdateIncomingAnimator();
        }

        private bool IsTargetOccupied()
        {
            return (bool)_targetSAV.GetProgramVariable("Piloting") || (bool)_targetSAV.GetProgramVariable("Passenger");
        }

        private void UpdateIncomingAnimator()
        {
            if (!_targetAnimator) { return; }
            _targetAnimator.SetInteger(MissileIncomingName, (int)_targetSAV.GetProgramVariable(MissileTypes[_missileType]));
        }

        public void MoveBackToPool()
        {
            HubLeave();
            // 폭발 경로를 거치지 않고 회수되는 경우에도 경고가 남지 않게 한다.
            StopIncomingWarning();
            if (_targetFlares) { _targetFlares.UnregisterIncoming(this); }

            HideExplosions();
            for (int i = 0; i < DisableOnExplode.Length; i++)
            {
                if (DisableOnExplode[i]) { DisableOnExplode[i].SetActive(true); }
            }
            SetTrailEmission(false, false);

            _flying = false;
            _exploded = false;
            _dispensed = false;
            _target = null;
            _targetEntity = null;
            _targetStatic = null;
            _targetSAV = null;
            _targetAnimator = null;
            _targetAI = null;
            _targetFlares = null;
            _targetShip = null;
            _icSite = null;
            _decoyed = false;
            _decoyFlares = null;
            _decoySAV = null;
            _decoyMiss = 0f;
            _decoyPassed = false;
            _decoySun = false;

            if (PoolOwner)
            {
                PoolOwner.ReturnToPool(gameObject);
                return;
            }
            if (PoolParent) { transform.SetParent(PoolParent); }
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            gameObject.SetActive(false);
        }
    }
}
