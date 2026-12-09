using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using SaccFlightAndVehicles;

namespace ACO
{
    /// 고정형 대공포. 사거리 내 항공기를 탐지해 포탑을 리드 조준점으로 돌리고, ACO_NPCGun으로 사격한다.
    /// 탐지/포탑/격추/부활 구조는 ACO_SAMSite와 같고, 사격과 데미지 판정은 NPC 기총(조준 체류 방식, 타겟 오너가 판정)을 그대로 쓴다.
    ///
    /// 회피 설계: 포탑은 TrackingLag만큼 늦은 타겟 속도로 리드를 잡고, 기총의 명중 판정은 "현재" 속도로 잡은 리드와 비교한다.
    /// 직진/완만한 선회는 둘이 일치해 맞고, 급기동하면 둘이 벌어져 빗나간다 — 기동으로 피할 수 있는 대공포.
    ///
    /// 동기화는 타겟 인덱스뿐이다. 포탑 각도와 발포 여부는 각 클라이언트가 자기 화면의 타겟 위치로 계산하므로,
    /// 피격자(타겟 오너)는 자기 화면에서 포신이 자신을 향할 때만 맞는다.
    /// 원거리 잠재우기: 조종 중인 플레이어 기체가 (탐지 거리 + SleepMargin) 밖이면 탐지/조준/기총을 멈추고 SleepCheckInterval마다 깨울지만 본다.
    ///
    /// 미사일 요격(CIWS, InterceptProtectLayers가 0이 아닐 때): 판정은 미사일(ACO_Missile)이 한다 — 미사일이 0.1초마다 이 CIWS가 자기를 덮는지(CanIntercept)
    /// 확인하고 매 프레임 InterceptTick을 부른다. CIWS는 한 번에 한 발만 상대하고, (쉬다가 처음이면 반응 시간 +) 격추 시간이 차면 그 미사일이 요격된다.
    /// 미사일 궤적·함선 위치·생사가 모든 화면에서 같아 동기화 없이 같은 결과가 나오고, 피해 판정자(플레이어 미사일 = 쏜 사람, NPC 미사일 = 맞는 쪽) 화면이 결과다.
    /// 요격 중에는 비행기보다 미사일을 먼저 겨누고(연출 — 예광탄만, 피해 없음), 잠들어 있어도 깬다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class ACO_AAGunSite : UdonSharpBehaviour
    {
        [Header("참조")]
        public SaccEntity EntityControl;
        [Tooltip("체력/데미지/리스폰은 SaccTarget이 소유한다. ExplodeOther에 이 스크립트를 등록해야 격추 통지를 받는다")]
        public SaccTarget TargetHealth;
        [Tooltip("포신 끝의 기총. 사거리/발포각/체류 시간/데미지는 기총 쪽에서 설정한다")]
        public ACO_NPCGun Gun;
        [Tooltip("숙련도 체력 배율의 기준(베테랑) — Bake가 SaccTarget 체력을 넣는다")]
        public float BaseHealth = 0f;
        [Tooltip("파괴 시 팀 점수(ACO_MissionManager)")]
        public int ScoreValue = 100;
        [Tooltip("표적 마커에 표시할 약어(3~4글자)")]
        public string MarkerLabel = "AAG";

        [Header("탐지")]
        [Tooltip("적으로 간주할 레이어. 기본값은 아군 항공기(25)")]
        public LayerMask TargetLayers = 1 << 25;
        [Tooltip("이 거리 안의 타겟을 추적하기 시작한다(m). 기총 사거리(Gun.MaxRange)보다 길게 두면 미리 포신을 돌려 둔다")]
        public float DetectRange = 2500f;
        [Tooltip("이 거리를 넘으면 타겟을 놓는다")]
        public float LoseTargetRange = 3000f;
        [Tooltip("이 고도 미만의 타겟은 무시한다(지면 클러터, 착륙 중인 기체)")]
        public float MinTargetAltitude = 20f;
        public float ScanInterval = 0.5f;
        [Tooltip("타겟과의 시야가 막혀 있으면 추적/사격하지 않는다")]
        public bool RequireLineOfSight = true;
        public LayerMask LineOfSightBlockers = 2049;

        [Header("포탑")]
        public Transform TurretYaw;
        public Transform TurretPitch;
        [Tooltip("초당 최대 방위 회전(도). 가까이서 빠르게 가로지르는 기체는 포탑이 못 따라간다")]
        public float YawRate = 70f;
        [Tooltip("초당 최대 고각 회전(도)")]
        public float PitchRate = 50f;
        public float MinPitch = -5f;
        public float MaxPitch = 85f;
        [Tooltip("켜면 방위와 고각을 받침 기준으로 잰다. 경사면에 기울여 단 포대용이고, MinPitch·MaxPitch도 받침 기준이 된다")]
        public bool MountRelativeAim;
        [Tooltip("좌우 회전 한계(도) — 처음 자세의 정면을 가운데로 한 전체 폭. 360 = 제한 없음. 360보다 작으면 이 폭 밖으로 돌지 않고, "
            + "이 폭(MountRelativeAim이면 받침 기준 고각 MinPitch~MaxPitch도) 밖의 표적은 고르지 않으며 나가면 놓는다")]
        public float YawArc = 360f;
        [Tooltip("교전할 타겟이 없어진 뒤 이 시간(초)이 지나면 포탑을 처음 자세로 되돌린다. 잠깐 시야가 가려질 때마다 돌아가지 않게 둔다")]
        public float ReturnToRestDelay = 2f;

        [Header("조준 (회피 가능성)")]
        [Tooltip("포탑은 이 시간(초)만큼 늦게 따라가는 타겟 속도로 리드를 잡는다. 클수록 급기동에 약하다(피하기 쉽다). 0이면 완벽 추적")]
        public float TrackingLag = 0.6f;
        [Tooltip("기총이 없을 때(소형 레일건): 표적의 이 시간(초) 뒤 자리를 겨눈다")]
        public float AimLeadTime = 0f;
        [Tooltip("포신이 조준점 주위로 흔들리는 최대 각도(도). 기총의 EffectiveAngle보다 작아야 직진하는 타겟을 맞힌다")]
        public float AimError = 0.8f;
        [Tooltip("흔들림 속도(Hz 정도)")]
        public float AimErrorFrequency = 0.7f;

        [Header("미사일 요격 (CIWS)")]
        [Tooltip("이 레이어의 락온 마커를 노린 유도 미사일(ACO_Missile)을 쏘아 떨어뜨린다. 0 = 요격 안 함. "
            + "적 CIWS = 적 항공기·지상(29, 30 — 플레이어 미사일을 막는다), 아군 CIWS = 아군 항공기·지상(25, 26 — 적 미사일을 막는다). 폭탄·로켓은 막지 않는다")]
        public LayerMask InterceptProtectLayers = 0;
        [Tooltip("요격 사거리(m): 미사일이 이 CIWS에서 이 거리 안에 있어야 쏜다")]
        public float InterceptRange = 1200f;
        [Tooltip("방어 반경(m): 미사일의 표적이 이 CIWS에서 이 거리 안이어야 막는다(함대 방어 — 옆 함선·근처 아군기). 자기 유닛을 노린 미사일은 늘 막는다")]
        public float DefenseRadius = 600f;
        [Tooltip("쉬다가(1초 넘게 교전 없음) 처음 교전할 때 더 걸리는 시간(초)")]
        public float InterceptReactionTime = 0.5f;
        [Tooltip("미사일 한 발을 떨어뜨리는 데 걸리는 시간(초). 한 번에 한 발만 상대한다 — 일제 발사는 일부가 뚫는다")]
        public float InterceptKillTime = 0.5f;
        [Tooltip("자기 유닛이 아닌 표적(옆 함선·아군기)을 노린 미사일은 걸리는 시간에 이 배수를 곱한다")]
        public float OtherDefenseFactor = 2f;
        [Tooltip("빌드 시 ACO_SceneBaker가 적 대공포에 넣는다 — 플레이어 ECM 구역 안에서 조준이 흔들리고 요격이 느려진다. 아군 포는 비운다")]
        public ACO_RadarContacts EcmHub;
        [Tooltip("ECM 구역 안에서 조준 흔들림 배수")]
        public float EcmAimFactor = 3f;
        [Tooltip("ECM 구역 안에서 CIWS 요격 시간 배수")]
        public float EcmInterceptFactor = 1.5f;
        [Tooltip("미사일을 떨어뜨린 뒤 다음 미사일을 맡기까지 쉬는 시간(초). 0 = 바로 다음 발")]
        public float InterceptCooldown = 0f;
        [Tooltip("켜면 이 CIWS가 떨어뜨린 미사일은 무전을 내지 않는다 — \"아군 CIWS가 막음\"(가디언 드론 — 6-143)도, 쏜 사람의 \"요격됨\"(LUNA UAV — 에이스전엔 일반 요격 무전 없음)도")]
        public bool SilentIntercept = false;
        // Bake가 적 CIWS에 넣은 요격 수치의 판 번호(ACO_SceneBaker.CiwsTuneVersion). 판이 같으면 직접 바꾼 값을 건드리지 않는다
        [HideInInspector] public int InterceptTuneVersion;
        // Bake가 함선 CIWS·아군 함선 대공포에 요격 기본값을 한 번 넣었다(그 뒤로 직접 바꾼 값은 건드리지 않는다)
        [HideInInspector] public bool InterceptDefaultsApplied;

        [Header("원거리 잠재우기")]
        [Tooltip("조종 중인 플레이어 기체가 (탐지/추적 거리 + 이 거리)(m) 안에 하나도 없으면 잠든다 — 탐지/조준 계산을 건너뛴다. 0 이하면 잠재우지 않는다")]
        public float SleepMargin = 3000f;
        [Tooltip("잠든 동안 깨울지 확인하는 주기(초). 늦어도 이 시간 안에 깨어난다")]
        public float SleepCheckInterval = 1f;

        [Header("격추 연출")]
        [Tooltip("격추 시 숨길 오브젝트. SAV의 TargetExplode 애니메이션은 '루트'의 MeshRenderer/MeshCollider만 끄므로 자식에 있는 모델은 여기 넣어야 한다")]
        public GameObject[] HideOnDeath;
        [Tooltip("격추 시 켤 오브젝트(화재/연기/잔해 등 연출용). 비워도 된다")]
        public GameObject[] ShowOnDeath;
        [Tooltip("격추 시 끌 콜라이더. 루트가 BoxCollider면 애니메이션 대상(MeshCollider)이 아니라 꺼지지 않으므로 여기 넣는다")]
        public Collider[] DisableCollidersOnDeath;

        private const float TARGET_VEL_SMOOTH_TIME = 0.25f;

        [UdonSynced] private short _syncTargetIdx = -1;

        private int _targetIdx = -1;
        private Transform _target;
        private SaccEntity _targetEntity;
        private SaccAirVehicle _targetSAV;
        private ACO_NPCFlightController _targetNPC;

        // 현재 타겟 속도(명중 판정용)와 늦게 따라가는 속도(포탑 조준용)
        private Vector3 _targetVel;
        private Vector3 _aimVel;
        private Vector3 _lastTargetPos;
        private float _lastTargetSampleTime;
        private bool _hasLastTargetPos;

        private float _scanTimer;
        private bool _hasLineOfSight;
        private bool _isOwner;
        // 오너 여부 재확인(늦게 들어온 클라이언트는 네트워크가 자리 잡기 전 IsOwner가 틀릴 수 있고, 꺼져 있는 동안의 소유권 변경은 이벤트가 오지 않는다)
        private float _ownerCheckTimer;
        private bool _disabled;
        private bool _aimLocked;
        private Vector3 _aimLockPoint;
        private float _noiseSeed;

        // 기본 자세(시작 시 로컬 회전)와 타겟이 없어진 뒤 흐른 시간
        private Quaternion _restYaw = Quaternion.identity;
        private Quaternion _restPitch = Quaternion.identity;
        private float _mountUp = 1f;   // 뒤집어 단 포대(배 쪽)는 -1 — 방위축이 아래를 향한다
        private float _noTargetTime;

        // 원거리 잠재우기
        private bool _sleeping;
        private float[] _targetPriority;
        private bool[] _priorityResolved;
        private float _sleepTimer;
        private SaccEntity[] _aamEntities;
        private int _aamLen = -1;

        // 미사일 요격: 지키는 유닛(함선 본체·호위 유닛 — 이 아래를 노린 미사일은 '자기 유닛'), 지금 상대하는 미사일과 진행
        private Transform _defendedRoot;
        private ACO_Missile _icMissile;
        private float _icLastTick = -100f;
        private float _icProgress;
        private float _icBusyUntil;
        private float _ecmCheck;
        private bool _ecmJammed;
        private float _icNeed;
        // 상대하던 미사일이 이 시간(초) 넘게 틱하지 않으면(터졌거나 사거리 밖) 다른 미사일을 받는다
        private const float IC_HOLD = 0.15f;
        // 이 시간(초) 넘게 교전이 없었으면 다음 교전에 반응 시간이 붙는다
        private const float IC_IDLE = 1f;

        // 미션 생성기 계약(ACO_MissionGenerator가 SetProgramVariable로 넣고 MissionSpawn을 부른다)
        [System.NonSerialized] public Vector3 MissionSpawnPosition;
        [System.NonSerialized] public Quaternion MissionSpawnRotation = Quaternion.identity;
        [System.NonSerialized] public bool MissionRevive;
        /// 잠김(C.K.W 호위 단계 — 보스 스크립트가 켠다): 쏘지도 노리지도 않는다(판정 상자 · 마커는 보스 스크립트가 끈다).
        [System.NonSerialized] public bool Held;
        private bool _wasHeld;
        private bool _initialized;

        void Start()
        {
            Init();
        }

        private void Init()
        {
            if (_initialized) { return; }
            _initialized = true;

            if (TurretYaw) { _restYaw = TurretYaw.localRotation; }
            if (TurretPitch) { _restPitch = TurretPitch.localRotation; }
            _mountUp = transform.up.y < 0f ? -1f : 1f;

            if (!EntityControl) { EntityControl = GetComponentInParent<SaccEntity>(); }
            if (!TargetHealth) { TargetHealth = GetComponentInParent<SaccTarget>(); }
            if (!Gun) { Gun = GetComponentInChildren<ACO_NPCGun>(); }
            _isOwner = Networking.IsOwner(gameObject);

            ACO_Warship ship = GetComponentInParent<ACO_Warship>();
            ACO_EscortUnit escortUnit = GetComponentInParent<ACO_EscortUnit>();
            if (ship) { _defendedRoot = ship.transform; }
            else if (escortUnit) { _defendedRoot = escortUnit.transform; }
            else if (EntityControl) { _defendedRoot = EntityControl.transform; }
            else { _defendedRoot = transform; }

            // 포대마다 흔들림 위상이 달라야 여러 문이 같은 박자로 움직이지 않는다. 위치 해시라 모든 클라이언트가 같다.
            Vector3 p = transform.position;
            int h = Mathf.RoundToInt(p.x) * 73856093 ^ Mathf.RoundToInt(p.z) * 83492791;
            _noiseSeed = (h & 0xffff) * 0.01f;
            WakeUp();
        }

        void Update()
        {
            if (_disabled) { return; }
            if (Held)
            {
                if (!_wasHeld) { _wasHeld = true; if (Gun) { Gun.ForceStop(); } }
                return;
            }
            _wasHeld = false;
            float dt = Time.deltaTime;
            _ownerCheckTimer -= dt;
            if (_ownerCheckTimer <= 0f)
            {
                _ownerCheckTimer = 1f;
                _isOwner = Networking.IsOwner(gameObject);
            }

            bool intercepting = IsIntercepting();

            if (EcmHub != null)
            {
                _ecmCheck -= dt;
                if (_ecmCheck <= 0f)
                {
                    _ecmCheck = 0.25f;
                    _ecmJammed = EcmHub.IsJammed(transform.position);
                }
            }

            // 원거리 잠재우기: 잠든 동안엔 주기적으로 깨울지만 확인한다. 미사일을 요격하는 동안은 깨어 있고, 끝나면 포탑만 쉬는 자세로 돌린다.
            if (SleepMargin > 0f)
            {
                _sleepTimer -= dt;
                if (_sleepTimer <= 0f)
                {
                    _sleepTimer = SleepCheckInterval;
                    UpdateSleep();
                }
                if (_sleeping && !intercepting)
                {
                    if (!TurretAtRest()) { ReturnToRest(dt); }
                    if (Gun) { Gun.ForceStop(); }
                    return;
                }
            }
            else { _sleeping = false; }

            // 미사일 요격이 비행기보다 먼저다(조준·예광탄 연출만 — 요격 판정은 미사일이 InterceptTick으로 한다)
            if (intercepting)
            {
                _noTargetTime = 0f;
                Vector3 mpos = _icMissile.transform.position;
                Vector3 aimPoint = Gun != null ? Gun.LeadPoint(mpos, _icMissile.GetVelocity()) : mpos;
                Vector3 origin = TurretPitch != null ? TurretPitch.position : transform.position;
                RotateTurret(aimPoint - origin, dt);
                if (Gun) { Gun.InterceptFire(aimPoint); }
                return;
            }

            // 시야 확인은 비용이 있어 주기적으로만 한다. 타겟 선택은 오너만, 시야 갱신은 모든 클라이언트가 한다.
            _scanTimer -= dt;
            if (_scanTimer <= 0f)
            {
                _scanTimer = ScanInterval;
                if (_isOwner) { ScanForTarget(); }
                _hasLineOfSight = _target != null && HasLineOfSight(_target.position);
            }

            bool engageable = TargetIsEngageable();
            if (engageable) { UpdateTargetVelocity(dt); }

            // 먼 화면 LOD(2026-11-30 — 미션 중 프레임 드랍): 로컬 플레이어가 LOD_DISTANCE 밖이고 이 화면이 판정하지 않으면 포탑 조준만 LOD_FRAMES 프레임마다(쌓인 시간으로).
            // 명중 판정은 포신 방향(NPCGun.LeadAngle)을 쓰므로 판정하는 화면(표적 오너 — 방장이 오너인 아군 폭격기 등)에선 매 프레임 · 사격(GunTick)은 늘 매 프레임(2026-11-30 검토)
            _lodCheck -= dt;
            if (_lodCheck <= 0f)
            {
                _lodCheck = 0.5f + Random.Range(0f, 0.2f);
                VRCPlayerApi lp = Networking.LocalPlayer;
                _lodFar = lp != null && (lp.GetPosition() - transform.position).sqrMagnitude > LOD_DISTANCE * LOD_DISTANCE;
            }
            float aimDt = dt;
            bool aimNow = true;
            if (_lodFar && !(Gun != null && Gun.JudgesTarget()))
            {
                _lodDt += dt;
                _lodFrame++;
                aimNow = _lodFrame % LOD_FRAMES == 0;
                aimDt = _lodDt;
            }
            else if (_lodDt > 0f) { aimDt = _lodDt + dt; }   // 판정을 맡게 됐다 — 밀린 시간만큼 바로 따라잡는다
            if (aimNow)
            {
                _lodDt = 0f;
                AimTurret(engageable, aimDt);
            }

            // 발포(시각)는 모든 클라이언트가 로컬로, 데미지는 기총 안에서 타겟 오너만 계산한다.
            // 기총에는 "현재" 속도를 넘긴다 — 포탑은 늦은 속도로 조준하므로, 급기동하면 판정 리드와 포신이 어긋난다.
            if (Gun) { Gun.GunTick(engageable ? _targetIdx : -1, _targetVel, dt); }
        }

        private const float LOD_DISTANCE = 4500f;   // 탐지 2.5 km · 놓침 3 km보다 넉넉히
        private const int LOD_FRAMES = 4;
        private float _lodCheck;
        private bool _lodFar;
        private float _lodDt;
        private int _lodFrame;

        // ───────────── 소형 레일건이 읽는다 ─────────────

        /// 살아 있고, 깨어 있고, 표적을 쏠 수 있는가.
        public bool IsEngaged() { return !_disabled && !_sleeping && TargetIsEngageable(); }
        public Transform GetTargetTransform() { return _target; }
        public Vector3 GetTargetVelocity() { return _targetVel; }
        public bool IsAlive() { return !_disabled; }

        /// 소형 레일건: 정한 자리에 포신을 고정한다. 표적을 잃어도 풀 때까지 그 자리를 본다.
        public void LockAim(Vector3 point)
        {
            _aimLocked = true;
            _aimLockPoint = point;
        }

        public void UnlockAim() { _aimLocked = false; }

        // ───────────── 숙련도 ─────────────

        private bool _hasTierBase;
        private float _baseAimError;
        private float _baseDwell;
        private float _baseBurstCooldown;

        /// 지상 유닛 숙련도(생성기가 스폰할 때 — 모든 클라이언트). 배율은 프리팹 값 기준이라 여러 번 불러도 누적되지 않는다.
        public void ApplyTier(float aimMul, float dwellMul, float burstCooldownMul)
        {
            if (!_hasTierBase)
            {
                _hasTierBase = true;
                _baseAimError = AimError;
                if (Gun)
                {
                    _baseDwell = Gun.DwellTime;
                    _baseBurstCooldown = Gun.BurstCooldown;
                }
            }
            AimError = _baseAimError * aimMul;
            if (Gun)
            {
                Gun.DwellTime = _baseDwell * dwellMul;
                Gun.BurstCooldown = _baseBurstCooldown * burstCooldownMul;
            }
        }

        // ───────────── 탐지 ─────────────

        /// 표적 i의 우선순위(m): 마커 부모의 ACO_EscortUnit이 PriorityForSites면 AttackPriority, 아니면 0(NPC 전투기와 같은 방식 — 처음 활성으로 보일 때 한 번 찾는다). g는 활성이어야 한다.
        private float PriorityOf(int i, GameObject g, int count)
        {
            if (_targetPriority == null || _targetPriority.Length != count)
            {
                _targetPriority = new float[count];
                _priorityResolved = new bool[count];
            }
            if (!_priorityResolved[i])
            {
                _priorityResolved[i] = true;
                ACO_EscortUnit escort = g.GetComponentInParent<ACO_EscortUnit>();
                _targetPriority[i] = escort != null && escort.PriorityForSites ? Mathf.Max(escort.AttackPriority, 0f) : 0f;
                // CIC 순항미사일(6-276): 미끼 — 조종사보다 먼저 노린다
                ACO_CicCruiseMissile cruise = g.GetComponentInParent<ACO_CicCruiseMissile>();
                if (cruise != null) { _targetPriority[i] = Mathf.Max(cruise.DecoyPriority, 0f); }
            }
            return _targetPriority[i];
        }

        /// 지금 표적보다 먼저인 우선 표적이 탐지 거리 안에 있는가(우선순위만큼 가깝게 친 거리로) — 그러면 지금 표적을 유지하지 않고 다시 고른다.
        private bool PriorityBeats(GameObject[] targets)
        {
            if (_targetIdx < 0 || _targetIdx >= targets.Length) { return false; }
            Vector3 p = transform.position;
            float current = Vector3.Distance(p, _target.position) - PriorityOf(_targetIdx, targets[_targetIdx], targets.Length);
            int mask = TargetLayers;
            for (int i = 0; i < targets.Length; i++)
            {
                GameObject g = targets[i];
                if (i == _targetIdx || !g || !g.activeInHierarchy) { continue; }
                if (((1 << g.layer) & mask) == 0) { continue; }
                float priority = PriorityOf(i, g, targets.Length);
                if (priority <= 0f) { continue; }
                float d = Vector3.Distance(p, g.transform.position);
                if (d < DetectRange && d - priority < current) { return true; }
            }
            return false;
        }

        private void ScanForTarget()
        {
            if (!EntityControl) { return; }
            GameObject[] targets = EntityControl.AAMTargets;
            if (targets == null) { return; }

            // 기존 타겟이 아직 유효하면 유지한다(포탑을 이미 돌려 둔 상태를 버리지 않기 위해).
            if (_target != null && _target.gameObject.activeInHierarchy && !TargetDead() && !PriorityBeats(targets)
                && Vector3.Distance(transform.position, _target.position) <= LoseTargetRange
                && _target.position.y >= MinTargetAltitude && InArc(_target.position) && HasLineOfSight(_target.position))
            {
                return;
            }

            int mask = TargetLayers;
            int bestIdx = -1;
            float bestDist = DetectRange;

            for (int i = 0; i < targets.Length; i++)
            {
                GameObject g = targets[i];
                if (!g || !g.activeInHierarchy) { continue; }
                if (((1 << g.layer) & mask) == 0) { continue; }

                Vector3 tp = g.transform.position;
                if (tp.y < MinTargetAltitude) { continue; }

                float d = Vector3.Distance(transform.position, tp);
                if (d >= DetectRange) { continue; }
                d -= PriorityOf(i, g, targets.Length);
                if (d >= bestDist) { continue; }
                if (!InArc(tp)) { continue; }
                if (!HasLineOfSight(tp)) { continue; }

                bestDist = d;
                bestIdx = i;
            }

            if (bestIdx != _targetIdx) { SetTarget(bestIdx); }
        }

        private bool TargetIsEngageable()
        {
            if (_target == null || !_target.gameObject.activeInHierarchy) { return false; }
            if (TargetDead()) { return false; }
            if (_target.position.y < MinTargetAltitude) { return false; }
            if (RequireLineOfSight && !_hasLineOfSight) { return false; }
            if (!InArc(_target.position)) { return false; }
            return Vector3.Distance(transform.position, _target.position) <= LoseTargetRange;
        }

        /// 좌우 한계(YawArc < 360) 안인가: 처음 자세의 정면 기준 방위가 ±YawArc/2 안(MountRelativeAim이면 받침 기준 고각도 MinPitch~MaxPitch 안). 한계가 없으면 늘 참.
        private bool InArc(Vector3 worldPos)
        {
            bool fullYaw = YawArc >= 359.9f;
            // 좌우 360°여도 받침 기준 조준이면 높이각은 본다(6-354 — 기울여 단 공중 요새 CIWS가 선체 너머 반대편 미사일까지 요격하던 것)
            if (fullYaw && !MountRelativeAim) { return true; }
            Vector3 origin = TurretPitch != null ? TurretPitch.position : transform.position;
            Vector3 l = Quaternion.Inverse(_restYaw) * YawFrame().InverseTransformDirection(worldPos - origin);
            if (l.sqrMagnitude < 0.000001f) { return true; }
            if (!fullYaw && Mathf.Abs(Mathf.Atan2(l.x, l.z) * Mathf.Rad2Deg) > YawArc * 0.5f) { return false; }
            if (MountRelativeAim)
            {
                float p = Mathf.Asin(Mathf.Clamp(l.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
                if (p < MinPitch || p > MaxPitch) { return false; }
            }
            return true;
        }

        /// 방위 포탑의 부모 좌표계(방위 회전을 재는 기준).
        private Transform YawFrame() { return TurretYaw != null && TurretYaw.parent != null ? TurretYaw.parent : transform; }

        /// 좌우 한계가 있을 때의 방위 회전: 처음 자세 기준 각도로 ±YawArc/2 안에서만 돈다(짧은 쪽 회전이 한계 밖을 지나지 않게 각도로 움직인다).
        private void RotateYawArc(Vector3 aimDir, float dt)
        {
            Vector3 f = Quaternion.Inverse(_restYaw) * YawFrame().InverseTransformDirection(aimDir);
            if (f.x * f.x + f.z * f.z < 0.000001f) { return; }
            float half = YawArc * 0.5f;
            float want = Mathf.Clamp(Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, -half, half);
            Vector3 c = Quaternion.Inverse(_restYaw) * (TurretYaw.localRotation * Vector3.forward);
            float cur = Mathf.Atan2(c.x, c.z) * Mathf.Rad2Deg;
            TurretYaw.localRotation = _restYaw * Quaternion.Euler(0f, Mathf.MoveTowards(cur, want, YawRate * dt), 0f);
        }

        private bool TargetDead()
        {
            return _targetEntity != null && _targetEntity.dead;
        }

        private bool HasLineOfSight(Vector3 worldPos)
        {
            if (!RequireLineOfSight) { return true; }
            Vector3 origin = TurretPitch != null ? TurretPitch.position : transform.position;
            return !Physics.Linecast(origin, worldPos, LineOfSightBlockers, QueryTriggerInteraction.Ignore);
        }

        private void SetTarget(int idx)
        {
            BindTarget(idx);
            if (_isOwner)
            {
                _syncTargetIdx = (short)idx;
                RequestSerialization();
            }
        }

        private void BindTarget(int idx)
        {
            _targetIdx = idx;
            _target = null;
            _targetEntity = null;
            _targetSAV = null;
            _targetNPC = null;
            _hasLastTargetPos = false;
            _targetVel = Vector3.zero;
            _aimVel = Vector3.zero;
            _hasLineOfSight = false;
            _scanTimer = 0f; // 새 타겟의 시야를 바로 확인한다

            if (idx < 0 || !EntityControl) { return; }
            GameObject[] targets = EntityControl.AAMTargets;
            if (targets == null || idx >= targets.Length) { return; }

            GameObject g = targets[idx];
            if (!g) { return; }
            _target = g.transform;
            _targetEntity = g.GetComponentInParent<SaccEntity>();
            if (_targetEntity != null) { _targetSAV = _targetEntity.GetComponentInChildren<SaccAirVehicle>(true); }
            _targetNPC = g.GetComponentInParent<ACO_NPCFlightController>();
        }

        // ───────────── 조준 ─────────────

        /// 타겟 속도. 원격 기체 위치는 네트워크 보간으로 흔들리므로 가능하면 직접 받는다(ACO_NPCFighterAI와 같은 규칙).
        private void UpdateTargetVelocity(float dt)
        {
            float now = Time.time;
            float elapsed = now - _lastTargetSampleTime;
            Vector3 pos = _target.position;

            Vector3 raw;
            bool hasRaw = true;
            if (_targetSAV != null) { raw = _targetSAV.CurrentVel; }
            else if (_targetNPC != null) { raw = _targetNPC.transform.forward * _targetNPC.Speed; }
            else if (_hasLastTargetPos && elapsed > 0f && elapsed < 0.2f) { raw = (pos - _lastTargetPos) / elapsed; }
            else { raw = Vector3.zero; hasRaw = false; }

            if (!hasRaw) { _targetVel = Vector3.zero; }
            else if (!_hasLastTargetPos || elapsed <= 0f || elapsed >= 0.2f) { _targetVel = raw; _aimVel = raw; }
            else { _targetVel = Vector3.Lerp(_targetVel, raw, 1f - Mathf.Exp(-elapsed / TARGET_VEL_SMOOTH_TIME)); }

            // 포탑용 속도는 TrackingLag만큼 늦게 따라간다 — 이 차이가 급기동 회피의 근거다.
            if (TrackingLag > 0f) { _aimVel = Vector3.Lerp(_aimVel, _targetVel, 1f - Mathf.Exp(-dt / TrackingLag)); }
            else { _aimVel = _targetVel; }

            _lastTargetPos = pos;
            _lastTargetSampleTime = now;
            _hasLastTargetPos = true;
        }

        private void AimTurret(bool engageable, float dt)
        {
            if (!TurretYaw && !TurretPitch) { return; }

            if (_aimLocked)
            {
                _noTargetTime = 0f;
                RotateTurret(_aimLockPoint - (TurretPitch != null ? TurretPitch.position : transform.position), dt);
                return;
            }

            if (!engageable)
            {
                _noTargetTime += dt;
                if (_noTargetTime >= ReturnToRestDelay) { ReturnToRest(dt); }
                return;
            }
            _noTargetTime = 0f;

            Vector3 origin = TurretPitch != null ? TurretPitch.position : transform.position;
            Vector3 aimPoint = Gun != null ? Gun.LeadPoint(_target.position, _aimVel) : _target.position + _aimVel * AimLeadTime;
            Vector3 aimDir = aimPoint - origin;
            if (aimDir.sqrMagnitude < 0.000001f) { return; }

            // 조준 흔들림: 조준 방향 기준으로 좌우/상하를 부드러운 노이즈만큼 비튼다.
            if (AimError > 0f)
            {
                float t = Time.time * AimErrorFrequency;
                float error = _ecmJammed ? AimError * EcmAimFactor : AimError;
                float nx = (Mathf.PerlinNoise(t, _noiseSeed) - 0.5f) * 2f * error;
                float ny = (Mathf.PerlinNoise(_noiseSeed, t) - 0.5f) * 2f * error;
                aimDir = Quaternion.LookRotation(aimDir.normalized, Vector3.up) * Quaternion.Euler(nx, ny, 0f) * Vector3.forward;
            }
            RotateTurret(aimDir, dt);
        }

        /// 포탑을 조준 방향으로 돌린다(방위·고각 회전 속도 한계).
        private void RotateTurret(Vector3 aimDir, float dt)
        {
            if (aimDir.sqrMagnitude < 0.000001f) { return; }
            if (MountRelativeAim) { RotateOnMount(aimDir, dt); return; }
            if (TurretYaw && YawArc < 359.9f) { RotateYawArc(aimDir, dt); }
            else if (TurretYaw)
            {
                Vector3 flat = new Vector3(aimDir.x, 0f, aimDir.z);
                if (flat.sqrMagnitude > 0.000001f)
                {
                    Quaternion want = Quaternion.LookRotation(flat.normalized, Vector3.up * _mountUp);
                    TurretYaw.rotation = Quaternion.RotateTowards(TurretYaw.rotation, want, YawRate * dt);
                }
            }

            if (TurretPitch)
            {
                float pitch = Mathf.Asin(Mathf.Clamp(aimDir.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
                pitch = Mathf.Clamp(pitch, MinPitch, MaxPitch);
                // MinPitch·MaxPitch는 월드 고각이다 — 뒤집어 달면 포탑 쪽 회전 방향만 반대가 된다
                Quaternion want = Quaternion.Euler(-pitch * _mountUp, 0f, 0f);
                TurretPitch.localRotation = Quaternion.RotateTowards(TurretPitch.localRotation, want, PitchRate * dt);
            }
        }

        /// 기울여 단 포대: 조준 방향을 받침 좌표로 바꿔 돌린다. 포탑이 받침에서 벗어나지 않는다.
        private void RotateOnMount(Vector3 aimDir, float dt)
        {
            Vector3 local = transform.InverseTransformDirection(aimDir);
            if (TurretYaw && YawArc < 359.9f) { RotateYawArc(aimDir, dt); }
            else if (TurretYaw)
            {
                Vector3 flat = new Vector3(local.x, 0f, local.z);
                if (flat.sqrMagnitude > 0.000001f)
                {
                    Quaternion want = Quaternion.LookRotation(flat.normalized);
                    TurretYaw.localRotation = Quaternion.RotateTowards(TurretYaw.localRotation, want, YawRate * dt);
                }
            }
            if (TurretPitch)
            {
                float pitch = Mathf.Asin(Mathf.Clamp(local.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
                pitch = Mathf.Clamp(pitch, MinPitch, MaxPitch);
                TurretPitch.localRotation = Quaternion.RotateTowards(TurretPitch.localRotation, Quaternion.Euler(-pitch, 0f, 0f), PitchRate * dt);
            }
        }

        /// 포탑을 시작 자세로 되돌린다. 조준과 같은 회전 속도 한계를 지킨다.
        private void ReturnToRest(float dt)
        {
            if (TurretYaw) { TurretYaw.localRotation = Quaternion.RotateTowards(TurretYaw.localRotation, _restYaw, YawRate * dt); }
            if (TurretPitch) { TurretPitch.localRotation = Quaternion.RotateTowards(TurretPitch.localRotation, _restPitch, PitchRate * dt); }
        }

        private void SnapToRest()
        {
            if (TurretYaw) { TurretYaw.localRotation = _restYaw; }
            if (TurretPitch) { TurretPitch.localRotation = _restPitch; }
            _noTargetTime = 0f;
        }

        // ───────────── 원거리 잠재우기 ─────────────

        /// 깨어 있어야 하는지 확인한다. 조종 중인 플레이어 기체가 가까우면 깨우고,
        /// 아무도 없으면 타겟을 놓고 포탑이 기본 자세로 돌아간 뒤에 잠든다(멈춘 포탑이 엉뚱한 방향을 보고 있지 않게).
        private void UpdateSleep()
        {
            float range = Mathf.Max(DetectRange, LoseTargetRange) + SleepMargin;
            if (AnyPilotedAircraftWithin(range))
            {
                _sleeping = false;
                return;
            }
            if (_sleeping) { return; }
            // 오너는 타겟을 놓은 뒤에(놓는 동기화가 나간 뒤에) 잔다. 다른 클라이언트는 타겟이 멀어 포탑이 쉬는 자세면 된다.
            if (_isOwner && _targetIdx >= 0) { return; }
            if (!TurretAtRest()) { return; }
            _sleeping = true;
            OnSleep();
        }

        /// 판단 기준은 이 유닛이 쏘는 대상과 같은 목록(빌드 시 베이크된 AAMTargets) 중 "조종사가 탄" 기체다 — 세워 둔 빈 기체는 깨우지 않는다.
        private bool AnyPilotedAircraftWithin(float range)
        {
            if (!EntityControl) { return true; }
            GameObject[] targets = EntityControl.AAMTargets;
            if (targets == null) { return true; }
            if (_aamLen != targets.Length)
            {
                // 배열 null 비교(SaccEntity[])는 길이만큼 비싸 길이 값으로 본다(2026-12-01)
                _aamLen = targets.Length;
                _aamEntities = new SaccEntity[_aamLen];
                for (int i = 0; i < _aamLen; i++)
                {
                    if (targets[i]) { _aamEntities[i] = targets[i].GetComponentInParent<SaccEntity>(); }
                }
            }

            int mask = TargetLayers;
            float rangeSq = range * range;
            Vector3 p = transform.position;
            for (int i = 0; i < _aamLen; i++)
            {
                GameObject g = targets[i];
                if (!g || !g.activeInHierarchy) { continue; }
                if (((1 << g.layer) & mask) == 0) { continue; }
                SaccEntity e = _aamEntities[i];
                if (e != null && !e.Occupied) { continue; }
                if ((g.transform.position - p).sqrMagnitude <= rangeSq) { return true; }
            }
            return false;
        }

        private bool TurretAtRest()
        {
            if (TurretYaw && Quaternion.Angle(TurretYaw.localRotation, _restYaw) > 0.5f) { return false; }
            if (TurretPitch && Quaternion.Angle(TurretPitch.localRotation, _restPitch) > 0.5f) { return false; }
            return true;
        }

        /// 스폰/부활 직후에는 깨어 있게 하고, 확인 시점은 유닛마다 흩뜨린다(한 프레임에 몰리지 않게).
        private void WakeUp()
        {
            _sleeping = false;
            _sleepTimer = Random.Range(0f, Mathf.Max(SleepCheckInterval, 0.1f));
        }

        /// 잠들 때: 발사 연출을 확실히 멈춘다.
        private void OnSleep()
        {
            if (Gun) { Gun.ForceStop(); }
        }

        public bool IsSleeping() { return _sleeping; }

        // ───────────── 미사일 요격 (판정은 ACO_Missile이 부른다) ─────────────

        private bool IsIntercepting()
        {
            return _icMissile != null && Time.time - _icLastTick < IC_HOLD;
        }

        /// 이 CIWS가 이 미사일을 막을 수 있는가: 살아 있음, 지키는 레이어의 표적, 미사일이 요격 사거리 · 좌우 한계 안, 표적이 자기 유닛이거나 방어 반경 안.
        public bool CanIntercept(Vector3 missilePos, Transform target)
        {
            if (InterceptProtectLayers.value == 0 || _disabled || Held || !gameObject.activeInHierarchy || !target) { return false; }
            Init();
            if (TargetHealth && TargetHealth.Health <= 0f) { return false; }
            if (((1 << target.gameObject.layer) & InterceptProtectLayers.value) == 0) { return false; }
            Vector3 p = transform.position;
            if ((missilePos - p).sqrMagnitude > InterceptRange * InterceptRange) { return false; }
            if (!InArc(missilePos)) { return false; }   // 좌우 한계 밖(선체 반대편) 미사일은 못 쏜다 — 6-186
            if (_defendedRoot && target.IsChildOf(_defendedRoot)) { return true; }
            return (target.position - p).sqrMagnitude <= DefenseRadius * DefenseRadius;
        }

        /// 미사일이 매 프레임 부른다. -1 = 못 맡음(덮지 못하거나 다른 미사일을 쏘는 중 — 미사일은 다른 CIWS를 찾는다), 0 = 쏘는 중, 1 = 요격했다.
        /// noKill(시스키밍 LASM): 쏘기만 하고 끝나지 않는다 — 미사일이 터지거나 벗어날 때까지 이 CIWS를 붙잡는다.
        public int InterceptTick(ACO_Missile missile, Transform target, float dt, bool noKill)
        {
            if (!missile || !CanIntercept(missile.transform.position, target))
            {
                if (_icMissile == missile) { _icMissile = null; }
                return -1;
            }
            float now = Time.time;
            if (_icMissile != missile)
            {
                if (IsIntercepting() || now < _icBusyUntil) { return -1; }
                bool idle = now - _icLastTick > IC_IDLE;
                bool own = _defendedRoot && target.IsChildOf(_defendedRoot);
                _icMissile = missile;
                _icProgress = 0f;
                _icNeed = ((idle ? InterceptReactionTime : 0f) + InterceptKillTime) * (own ? 1f : Mathf.Max(OtherDefenseFactor, 0.01f));
                if (_ecmJammed) { _icNeed *= EcmInterceptFactor; }
                if (_sleeping) { _sleeping = false; _sleepTimer = SleepCheckInterval; }
            }
            _icLastTick = now;
            _icProgress += dt;
            if (noKill || _icProgress < _icNeed) { return 0; }
            _icMissile = null;
            _icBusyUntil = now + InterceptCooldown;
            return 1;
        }

        // ───────────── 요격 관리자(ACO_InterceptHub — 6-379) ─────────────
        // 관리자가 있으면 미사일 대신 관리자가 짝짓기 · 진행을 부른다. 규칙은 InterceptTick과 같다(관리자는 누가 비었는지를 직접 기억해 바쁜 CIWS에 묻지 않는다).

        /// 요격에 쓸 수 있는가(지키는 레이어가 있고 살아 있고 켜져 있다).
        public bool HubAlive()
        {
            if (InterceptProtectLayers.value == 0 || _disabled || Held || !gameObject.activeInHierarchy) { return false; }
            return !(TargetHealth && TargetHealth.Health <= 0f);
        }

        /// 이 미사일을 맡는다(InterceptTick의 새 미사일 부분과 같다 — 쉬다가 처음이면 반응 시간, 자기/남 배율, 재머, 잠든 포대 깨우기).
        public void HubAssign(ACO_Missile missile, Transform target)
        {
            Init();
            float now = Time.time;
            bool idle = now - _icLastTick > IC_IDLE;
            bool own = _defendedRoot && target != null && target.IsChildOf(_defendedRoot);
            _icMissile = missile;
            _icProgress = 0f;
            _icNeed = ((idle ? InterceptReactionTime : 0f) + InterceptKillTime) * (own ? 1f : Mathf.Max(OtherDefenseFactor, 0.01f));
            if (_ecmJammed) { _icNeed *= EcmInterceptFactor; }
            if (_sleeping) { _sleeping = false; _sleepTimer = SleepCheckInterval; }
            _icLastTick = now;
        }

        /// 맡은 미사일에 시간을 더한다. 1 = 요격(재사용 대기 시작, 짝 풀림), 0 = 쏘는 중.
        public int HubAdvance(float dt, bool noKill)
        {
            float now = Time.time;
            _icLastTick = now;
            _icProgress += dt;
            if (noKill || _icProgress < _icNeed) { return 0; }
            _icMissile = null;
            _icBusyUntil = now + InterceptCooldown;
            return 1;
        }

        /// 관리자 밖(예전 방식 — 등록 칸이 꽉 찬 미사일)에서 쏘는 중이거나 그 재사용 대기 중.
        public bool HubBusy() { return IsIntercepting() || Time.time < _icBusyUntil; }

        /// 짝이 풀렸다(미사일이 터짐 · 표적을 놓침 · 사거리 · 각도 밖).
        public void HubRelease(ACO_Missile missile)
        {
            if (_icMissile == missile) { _icMissile = null; }
        }

        // ───────────── 네트워크 / 격추 / 부활 ─────────────

        public override void OnDeserialization()
        {
            // 상태를 받았다 = 다른 누군가가 오너다
            _isOwner = Networking.IsOwner(gameObject);
            if (_syncTargetIdx != _targetIdx) { BindTarget(_syncTargetIdx); }
        }

        // 체력 0으로 격파 이벤트를 받았다(부활에서 풀림) — 표시 복구(_SyncRevive) 판단용. 본체 격침(Silence)은 따로다
        private bool _exploded;

        public override void OnOwnershipTransferred(VRCPlayerApi player)
        {
            _isOwner = Networking.IsOwner(gameObject);
        }

        /// SaccTarget이 격추 시 ExplodeOther의 스크립트들에 보내는 이벤트(모든 클라이언트에서 실행).
        public void Explode()
        {
            _disabled = true;
            if (Gun) { Gun.ForceStop(); }
            SetDeathVisuals(true);
            _exploded = true;   // 체력으로 격파됨(6-249 표시 복구 판단)
        }

        /// SaccTarget 애니메이터가 처리하지 못하는 부분(자식 모델, 루트가 아닌/MeshCollider가 아닌 콜라이더)을 직접 켜고 끈다.
        private void SetDeathVisuals(bool dead)
        {
            if (HideOnDeath != null)
            {
                for (int i = 0; i < HideOnDeath.Length; i++)
                {
                    if (HideOnDeath[i]) { HideOnDeath[i].SetActive(!dead); }
                }
            }
            if (ShowOnDeath != null)
            {
                for (int i = 0; i < ShowOnDeath.Length; i++)
                {
                    if (ShowOnDeath[i]) { ShowOnDeath[i].SetActive(dead); }
                }
            }
            if (DisableCollidersOnDeath != null)
            {
                for (int i = 0; i < DisableCollidersOnDeath.Length; i++)
                {
                    if (DisableCollidersOnDeath[i]) { DisableCollidersOnDeath[i].enabled = !dead; }
                }
            }
        }

        /// 부활 진입점. SaccTarget의 RespawnDelay는 0으로 두고(자동 부활 안 함) 스폰/웨이브 매니저가 이걸 호출한다.
        public void Respawn()
        {
            SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.All, nameof(NetRespawn));
        }

        /// 미션 스폰(모든 클라이언트). 위치를 옮기고, MissionRevive면 부활시킨다.
        /// 늦게 들어온 클라이언트는 MissionRevive가 false라 위치만 맞춘다 — 생사는 SaccTarget 동기화가 맞춘다.
        public void MissionSpawn()
        {
            Init();
            transform.SetPositionAndRotation(MissionSpawnPosition, MissionSpawnRotation);
            // 주기 시작을 대마다 흩뿌린다(2026-11-30 — 같은 프레임에 켜진 유닛들의 탐색이 한 프레임에 몰려 끊겼다). NetRespawn · BindTarget이 0으로 되돌리므로 그 뒤에
            if (MissionRevive) { NetRespawn(); _scanTimer = Random.Range(0f, ScanInterval); return; }

            // 부활 없이 받는 경우(늦게 들어온 클라이언트): 풀 숨김(MissionDespawn)으로 꺼진 상태를 실제 생사에 맞춰 되돌리고,
            // 지워 둔 타겟을 동기화 값으로 다시 잇는다. 대공포 데미지는 피격자 화면에서 계산하므로, 멈춰 있으면 이 플레이어는 맞지 않는다.
            _disabled = TargetHealth != null && TargetHealth.Health <= 0f;
            BindTarget(_syncTargetIdx);
            WakeUp();
            _scanTimer = Random.Range(0f, ScanInterval);
        }

        /// 이번 미션에 쓰지 않는다. 생성기가 곧 오브젝트를 끈다.
        public void MissionDespawn()
        {
            _disabled = true;
            if (Gun) { Gun.ForceStop(); }
            BindTarget(-1);
        }

        /// 다른 유닛(함선 등)에 붙은 부위로 쓸 때의 스폰(모든 클라이언트). 위치는 부모가 옮기므로 건드리지 않는다.
        /// MissionRevive는 부모가 넣는다.
        public void AttachedSpawn()
        {
            Init();
            if (MissionRevive) { NetRespawn(); return; }
            _disabled = TargetHealth != null && TargetHealth.Health <= 0f;
            BindTarget(_syncTargetIdx);
            WakeUp();
        }

        /// 부모(함선)가 격침됐다: 모델은 그대로 두고(같이 가라앉는다) 교전만 멈추고 히트박스를 끈다.
        public void Silence()
        {
            // 본체가 격침되면 부위도 파괴한다 — 예전엔 교전만 잠깐 멈췄는데, 부위 체력이 남아 있어 락온 마커가 살아 있고
            // _disabled가 체력(> 0)으로 다시 계산되며 사격이 되살아났다. 부활은 본체가 AttachedSpawn/NetRespawn으로 함께 한다.
            if (TargetHealth && TargetHealth.Health > 0f && Networking.IsOwner(TargetHealth.gameObject)) { TargetHealth.Explode(); }
            _disabled = true;
            if (Gun) { Gun.ForceStop(); }
            BindTarget(-1);
            if (DisableCollidersOnDeath != null)
            {
                for (int i = 0; i < DisableCollidersOnDeath.Length; i++)
                {
                    if (DisableCollidersOnDeath[i]) { DisableCollidersOnDeath[i].enabled = false; }
                }
            }
        }

        public void NetRespawn()
        {
            _isOwner = Networking.IsOwner(gameObject);

            // 체력 복구는 한 클라이언트만 해야 한다(RespawnTarget이 내부에서 소유권을 가져가고 동기화한다).
            if (TargetHealth)
            {
                if (_isOwner) { SendCustomEventDelayedFrames(nameof(_RespawnTargetHealth), 2); }
                else { SendCustomEventDelayedFrames(nameof(_LocalRefillHealth), 3); }   // 소유자가 아닌 화면은 같은 값으로 직접 채운다(6-247)
            }

            SetDeathVisuals(false);
            SnapToRest();
            WakeUp();
            _disabled = false;
            SetTarget(-1);
            _exploded = false;
        }

        /// SaccTarget 체력 복구(RespawnTarget). 풀에서 막 켠 유닛은 SaccTarget의 Start가 아직 안 돌아 localPlayer·FullHealth가 비어 있다 —
        /// 바로 부르면 예외로 SaccTarget이 멈춘다(그 뒤로 피해·격추가 안 된다). 그래서 2프레임 뒤에 부른다.
        public void _RespawnTargetHealth()
        {
            if (TargetHealth) { TargetHealth.RespawnTarget(); }
        }

        /// 소유자가 아닌 화면(6-247): 유닛을 켜기 전에 지나간 소유자의 스폰 채우기(RespawnTarget)를 놓쳤을 수 있다 — 그러면 지난 미션 체력 · 격파 상태가 남아
        /// 쏜 사람 화면의 격추 미리 보기가 틀리거나(투명 · 무적) 피해가 안 들어간다. 소유자와 같은 값(최대 체력)으로 직접 채운다.
        /// 숙련도 최대 체력(2프레임 뒤) 다음인 3프레임 뒤에, SaccTarget.Start가 끝난 것만(Start 전에 부르면 SaccTarget이 멈춘다).
        public void _LocalRefillHealth()
        {
            if (!TargetHealth || !TargetHealth.gameObject.activeInHierarchy || Networking.IsOwner(TargetHealth.gameObject)) { return; }
            if (TargetHealth.GetProgramVariable("TargetAnimator") == null) { return; }
            if (TargetHealth.FullHealth <= 0f) { return; }
            float before = TargetHealth.Health;
            TargetHealth.Health = TargetHealth.FullHealth;
            TargetHealth.SendCustomEvent("_onDeserialization");   // 격파 상태 · 체력 바를 새 값으로(이 화면에서만)
            if (before < TargetHealth.FullHealth * 0.99f) { Debug.Log("[ACO_SYNC] 스폰 직접 채우기: " + gameObject.name + " " + before.ToString("F0") + " → " + TargetHealth.FullHealth.ToString("F0") + "(소유자 채우기를 놓침)"); }
            _SyncRevive();
        }

        /// 소유자가 아닌 화면(6-249): SaccTarget은 살아 있는데(체력 > 0) 이 스크립트만 격파 상태면 표시를 되돌린다. 미리 보기 격추를 껐으므로(6-248) 늘 어긋남이다
        /// (예: 꺼져 있던 동안의 지난 미션 격파가 켜진 뒤 늦게 적용). 스폰 채우기와 1.5 · 4초 다시 보내기(ACO_MissionGenerator) 때 부른다.
        public void _SyncRevive()
        {
            if (!TargetHealth || TargetHealth.Health <= 0f || !gameObject.activeInHierarchy || Networking.IsOwner(TargetHealth.gameObject)) { return; }
            if (!_exploded) { return; }
            _exploded = false;
            SetDeathVisuals(false);
            WakeUp();
            _disabled = false;
            Debug.Log("[ACO_SYNC] 표시 복구(격파 상태였음): " + gameObject.name + " 체력 " + TargetHealth.Health.ToString("F0") + "/" + TargetHealth.FullHealth.ToString("F0"));
        }
    }
}
