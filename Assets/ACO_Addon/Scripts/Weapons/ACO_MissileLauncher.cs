using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.UdonNetworkCalling;
using SaccFlightAndVehicles;

namespace ACO
{
    /// SAV 미사일(SAV_AAMController)을 비행기 없이 발사하는 공용 런처. NPC 전투기와 SAM이 공유한다.
    /// SAV_AAMController는 런처를 타입 고정 없이 GetProgramVariable로만 읽으므로,
    /// 아래 "덕 타이핑 계약" 변수들을 같은 이름/타입으로 노출하면 DFUNC_AAM을 대체할 수 있다.
    /// (타입은 SaccAAGunController의 선언을 따른다 — 미사일이 AAMTarget을 (int)로 언박싱한다)
    [UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
    public class ACO_MissileLauncher : UdonSharpBehaviour
    {
        [Header("덕 타이핑 계약 (SAV_AAMController가 읽는 값)")]
        [Tooltip("필수. 미사일이 타겟 락온 시 EntityControl.CenterOfMass를 역참조하므로 null이면 안 된다")]
        public SaccEntity EntityControl;
        [Tooltip("0=레이더, 1=열추적, 2=기타")]
        public int MissileType = 1;
        public float AAMMaxTargetDistance = 6000f;
        public GameObject PitBullIndicator;

        [Tooltip("빌드 시 ACO_SceneBaker가 씬의 무전 자막을 넣는다(나를 노린 미사일 경보)")]
        [UnityEngine.Serialization.FormerlySerializedAs("Radio")]
        public ACO_Chatter Chatter;
        [Tooltip("아군 편대(6-273): 켜면 미사일 명중을 쏜 기체의 오너(부른 사람)가 판정하고 플레이어 무기로 넣는다 — 격추 점수가 부른 사람에게. 미사일 무전은 내지 않는다")]
        public bool CreditOwner = false;
        [Tooltip("빌드 시 ACO_SceneBaker가 씬의 RWR을 넣는다(락온 방향·날아오는 미사일 방향/거리 표시)")]
        public ACO_RWR Rwr;
        [Tooltip("빌드 시 ACO_SceneBaker가 씬의 미사일 요격 CIWS를 넣는다 — 아군을 노린 이 런처의 미사일은 아군 CIWS(호위함 등)에 요격될 수 있다")]
        public ACO_AAGunSite[] InterceptSites;
        [Tooltip("CIWS 요격 관리자(6-379) — Bake가 넣는다. 미사일에 넘긴다")]
        public ACO_InterceptHub InterceptHub;
        [Tooltip("빌드 시 ACO_SceneBaker가 씬의 레이더 접촉 목록을 넣는다(HUD 레이더에 날아가는 미사일 표시)")]
        public ACO_RadarContacts Radar;

        [Header("발사 설정")]
        public GameObject AAM;
        [Tooltip("발사 위치. 여러 개면 번갈아 사용한다")]
        public Transform[] LaunchPoints;
        [Tooltip("발사 후 미사일을 둘 부모. 비우면 씬 루트")]
        public Transform WorldParent;
        public int NumMissiles = 4;
        [Tooltip("켜진 뒤 미리 만들어 두는 발 수 — 한 번에 만들지 않고 한 발씩 나눠 채운다(6-390). 실제로는 이 값과 min(NumMissiles, 4) 중 큰 값(NumMissiles 이하)")]
        public int NumPreInstantiated = 2;
        [Tooltip("연속 발사 최소 간격(초)")]
        public float FireInterval = 1.5f;
        [Tooltip("전탄 소모 후 재장전 시간(초). 0이면 재장전 없음")]
        public float ReloadTime = 20f;
        public AudioSource LaunchSound;
        [Tooltip("한 번 쏠 때 연달아 쏘는 발 수(1 = 한 발). 발사 이벤트 한 번에 모든 화면이 BurstGap 간격으로 같은 연사를 재생한다(탄창에서 발마다 뺀다). 발 수는 오너가 정해 이벤트에 싣는다(6-159)")]
        public int BurstCount = 1;
        [Tooltip("탄의 비틀거림 씨앗 기준(런처마다 다르게 — 흔들림이 켜진 탄만 쓴다, 6-407 스칼렛1 VLS)")]
        public float WanderSeedBase = 0f;
        public float BurstGap = 0.3f;
        [Tooltip("0보다 크면 쏠 때 미사일 수명(MaxLifetime)을 이 값(초)으로 — 플레이어 무장(DFUNC)의 MissileLifetime과 같다. 0이면 미사일 프리팹 수명. 적 VLS는 락온 거리까지 수명의 50%, 그 밖의 VLS · SAM은 미사일 수명 그대로(6-410 — Setup Check가 맞춘다)")]
        public float MissileLifetime = 0f;
        [Tooltip("곧게 나는 레일건 탄(LUNA): 쏠 때마다 스침 소리 판정(ACO_BulletFlyby.ReportRail — Bake가 Flyby를 넣는다, 6-156)")]
        public bool RailFlyby;
        public ACO_BulletFlyby Flyby;
        [Tooltip("쏠 때마다(모든 화면 — 연사의 발마다) 이 스크립트의 _OnLauncherShot을 부른다(LastShot · LastShotFrom을 읽는다). 비면 없음 — 스칼렛1 레일건 궤적(6-407)")]
        public UdonSharpBehaviour ShotListener;
        [System.NonSerialized] public GameObject LastShot;
        [System.NonSerialized] public Vector3 LastShotFrom;
        public float RailFlybySpeed = 4000f;
        public float RailFlybyRange = 6000f;
        public float RailFlybyHitRadius = 10f;

        [Header("덮개 (VLS)")]
        [Tooltip("덮개의 경첩. 비우면 없는 것으로 친다. 락온을 시작하거나 발사하면 모두 열리고, 조용해지면 닫힌다")]
        public Transform[] Hatches;
        public float HatchAngle = 110f;
        [Tooltip("마지막 경고·발사 뒤 이 시간(초)이 지나면 닫는다")]
        public float HatchHoldTime = 4f;
        public float HatchOpenTime = 0.5f;
        public float HatchCloseTime = 1.2f;

        [Header("락온")]
        [Tooltip("조준을 이만큼 유지해야 발사할 수 있다. 0이면 즉시 발사")]
        public float LockTime = 2f;
        [Tooltip("빌드 시 ACO_SceneBaker가 적 런처에 넣는다 — 플레이어 ECM 구역 안의 표적은 잠그지 못하고, 쏜 미사일도 교란된다. 아군 런처는 비운다")]
        public ACO_RadarContacts EcmHub;
        [Tooltip("조준이 끊기면 락온 진행도가 초당 이 속도로 감소한다")]
        public float LockDecayRate = 1.5f;
        [Tooltip("락온 중 타겟 플레이어 조종석에 경고음을 보낸다")]
        public bool SendLockWarning = true;
        public float LockWarningInterval = 1f;
        [Tooltip("모기체 속도를 미사일 초기 속도로 물려줄 비행 컨트롤러. SAM(정지 발사)은 비워둔다")]
        public ACO_NPCFlightController InheritVelocityFrom;
        [Tooltip("모기체가 서버 시각으로 움직이는 보스(HYDRA, 6-359 ③)면 여기에 — 발사 순간 그 속도 벡터를 미사일에 물려준다(콜드 런치 사출 속도 · 발사 속력)")]
        public ACO_HydraBomber InheritPlatform;
        [Tooltip("C.K.W 발사기면 여기에 — InheritPlatform과 같다")]
        public ACO_Ckw InheritCkw;

        // SAV_AAMController가 GetProgramVariable로 읽는 값들 — 이름을 바꾸면 안 된다.
        [System.NonSerialized] public UdonSharpBehaviour SAVControl = null;
        [System.NonSerialized] public bool InEditor = true;
        [System.NonSerialized] public bool IsOwner = false;
        [System.NonSerialized] public int AAMTarget = 0;
        [System.NonSerialized] public GameObject[] AAMTargets;

        private int _numChildrenStart;
        private int _ammo;
        private float _nextFireTime;
        private float _reloadDoneTime;
        private int _launchPointIdx;
        private bool _initialized;

        // 미사일 미리 채우기(6-390 — 8294SQ 공개 순간 8기가 한꺼번에 쏘며 미사일을 그 자리에서 만들어 크게 끊겼다):
        // 켜지면 PREWARM_DELAY 뒤부터 PREWARM_GAP마다 한 발씩(기체마다 흩어서) PrewarmTarget()까지 만든다. 다 채우기 전에 쏘면 예전처럼 그 자리에서 만든다
        private const int PREWARM_CAP = 4;
        private const float PREWARM_DELAY_MIN = 0.5f;
        private const float PREWARM_DELAY_MAX = 2.5f;
        private const float PREWARM_GAP_MIN = 0.4f;
        private const float PREWARM_GAP_MAX = 0.8f;
        private int _created;      // 이 런처가 만든 미사일 수(날고 있는 것 포함 — 풀로 돌아온다)
        private float _topUpAt;    // 유효한 다음 채우기 시각(이보다 이른 예약은 지난 것 — 버린다)

        private float _lockProgress;
        private Transform _aimMarker;
        private float _ecmCheck;
        private bool _ecmJammed;
        private int _aimTargetIdx = -1;
        private float _warningTimer;

        private Quaternion[] _hatchRest;
        private float _hatchOpen;
        private float _hatchCloseAt;
        private bool _hatchMoving;

        void Start()
        {
            Initialize();
        }

        void OnEnable()
        {
            _hatchMoving = false;   // 꺼져 있던 동안 지연 이벤트가 끊겼을 수 있다
            if (_initialized) { ScheduleTopUp(Random.Range(PREWARM_DELAY_MIN, PREWARM_DELAY_MAX)); }   // 꺼져 있던 동안 멈춘 채우기를 잇는다
        }

        private void Initialize()
        {
            if (_initialized) { return; }
            _initialized = true;

            if (!EntityControl) { EntityControl = GetComponentInParent<SaccEntity>(); }
            InEditor = Networking.LocalPlayer == null;
            IsOwner = Networking.IsOwner(gameObject);
            _ammo = NumMissiles;

            if (Hatches != null)
            {
                _hatchRest = new Quaternion[Hatches.Length];
                for (int i = 0; i < Hatches.Length; i++) { if (Hatches[i]) { _hatchRest[i] = Hatches[i].localRotation; } }
            }

            // 미사일 풀은 "시작 시점 이후에 추가된 자식"이다. 미사일은 MoveBackToPool에서 스스로 여기로 돌아온다.
            _numChildrenStart = transform.childCount;

            // 한 번에 만들지 않는다(6-390) — 풀에서 여러 기가 함께 켜지면 한 프레임에 수십 발을 만들어 끊겼다
            ScheduleTopUp(Random.Range(PREWARM_DELAY_MIN, PREWARM_DELAY_MAX));
        }

        private GameObject InstantiateMissile()
        {
            GameObject m = Object.Instantiate(AAM);
            m.transform.SetParent(transform);
            m.SetActive(false);
            _created++;
            return m;
        }

        private int PrewarmTarget()
        {
            int n = Mathf.Max(NumMissiles, 1);
            return Mathf.Max(Mathf.Min(n, PREWARM_CAP), Mathf.Min(n, NumPreInstantiated));
        }

        private void ScheduleTopUp(float delay)
        {
            if (!AAM || _created >= PrewarmTarget()) { return; }
            _topUpAt = Time.time + delay;
            SendCustomEventDelayedSeconds(nameof(_TopUp), delay);
        }

        /// 미리 채우기 한 발(로컬 예약 — 밑줄 이름이라 네트워크로 부를 수 없다). 꺼져 있으면 멈추고 OnEnable이 잇는다.
        public void _TopUp()
        {
            if (Time.time + 0.05f < _topUpAt) { return; }   // 뒤에 다시 예약됐다 — 이건 지난 예약
            if (!gameObject.activeInHierarchy || !AAM || _created >= PrewarmTarget()) { return; }
            InstantiateMissile();
            ScheduleTopUp(Random.Range(PREWARM_GAP_MIN, PREWARM_GAP_MAX));
        }

        /// 탄약/연사 간격을 확인한다. 재장전 완료 판정도 여기서 처리하므로 Update가 필요 없다.
        public bool CanFire()
        {
            if (!AAM) { return false; }
            if (_ammo <= 0)
            {
                if (ReloadTime <= 0f || Time.time < _reloadDoneTime) { return false; }
                _ammo = NumMissiles;
            }
            return Time.time >= _nextFireTime;
        }

        /// 탄을 가득 채운다(아군 편대가 새로 출격할 때 — 6-273).
        public void ResetAmmo()
        {
            _ammo = NumMissiles;
            _reloadDoneTime = 0f;
            _nextFireTime = 0f;
        }

        /// 오너: 발 수와 연사 간격(초)을 정해 쏜다(BurstCount · BurstGap 대신 — 스칼렛1 VLS가 사람 수로 나눈 몫 · 순차 발사 간격, 6-407). 탄창보다 많으면 탄창만큼.
        public void FireBurstGap(int targetIndex, int shots, float gap)
        {
            if (!CanFire()) { return; }
            if (targetIndex < 0) { return; }
            int n = Mathf.Clamp(Mathf.Min(Mathf.Max(shots, 1), _ammo), 1, 255);
            int cs = Mathf.Clamp(Mathf.RoundToInt(gap * 100f), 2, 255);
            SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.All, nameof(LaunchEventGap), (ushort)targetIndex, (byte)n, (byte)cs);
        }

        /// 발사 이벤트(간격 포함 — FireBurstGap). gapCs = 연사 간격(1/100초).
        [NetworkCallable]
        public void LaunchEventGap(ushort targetIndex, byte shots, byte gapCs)
        {
            _burstGapNow = Mathf.Max(gapCs * 0.01f, 0.02f);
            StartBurst(targetIndex, shots);
        }

        public int GetAmmo()
        {
            return _ammo;
        }

        /// 오너의 AI가 조준 중일 때 매 틱 호출한다. 락온 진행도를 누적하고 타겟에게 경고를 보낸다.
        /// "누구를 조준할지"는 플랫폼(AI/SAM)이, "락온됐는지"는 무기(이 스크립트)가 판단한다.
        public void AimAt(int targetIndex, float dt)
        {
            if (targetIndex < 0) { ReleaseAim(); return; }

            // 타겟이 바뀌면 락온을 처음부터 다시 쌓는다.
            if (targetIndex != _aimTargetIdx)
            {
                _aimTargetIdx = targetIndex;
                _lockProgress = 0f;
                _warningTimer = 0f;
                GameObject[] list = EntityControl ? EntityControl.AAMTargets : null;
                GameObject marker = list != null && targetIndex < list.Length ? list[targetIndex] : null;
                _aimSmoke = marker ? marker.GetComponentInParent<ACO_FlareDispenser>() : null;
                _aimMarker = marker ? marker.transform : null;
                _ecmCheck = 0f;
            }
            // 연막 속 표적은 락온할 수 없다(쌓인 락온도 잃는다)
            if (_aimSmoke != null && _aimSmoke.IsObscured()) { _lockProgress = 0f; return; }
            // ECM 구역 안의 표적도 같다. 0.25초마다만 묻는다
            if (EcmHub != null && _aimMarker != null)
            {
                _ecmCheck -= dt;
                if (_ecmCheck <= 0f)
                {
                    _ecmCheck = 0.25f;
                    _ecmJammed = EcmHub.IsJammed(_aimMarker.position);
                }
                if (_ecmJammed) { _lockProgress = 0f; return; }
            }

            _lockProgress += dt;

            if (!SendLockWarning) { return; }
            _warningTimer -= dt;
            if (_warningTimer <= 0f)
            {
                _warningTimer = LockWarningInterval;
                SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.All,
                    nameof(LockWarningEvent), (ushort)targetIndex);
            }
        }

        /// 락온 경보만 보낸다(락온 진행 없이) — 슈퍼에이스 다연장이 쏘기 전에 고른 플레이어들에게.
        public void WarnTarget(int targetIndex)
        {
            if (targetIndex < 0) { return; }
            SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.All, nameof(LockWarningEvent), (ushort)targetIndex);
        }

        private ACO_FlareDispenser _aimSmoke;

        public void ReleaseAim()
        {
            _aimTargetIdx = -1;
            _lockProgress = Mathf.Max(0f, _lockProgress - LockDecayRate * Time.deltaTime);
        }

        public bool IsLocked()
        {
            return _lockProgress >= LockTime;
        }

        public float GetLockProgress()
        {
            return LockTime > 0f ? Mathf.Clamp01(_lockProgress / LockTime) : 1f;
        }

        /// SAV는 자기 DFUNC_AAM에서만 경고음을 보내므로 우리 런처가 직접 보내야 한다(설계 0.4절).
        /// 각 클라이언트가 "그 기체에 내가 타고 있는가"를 확인하고 로컬 경고음을 재생한다.
        [NetworkCallable]
        public void LockWarningEvent(ushort targetIndex)
        {
            OpenHatches();
            if (!EntityControl) { return; }
            GameObject[] targets = EntityControl.AAMTargets;
            if (targets == null || targetIndex >= targets.Length) { return; }

            GameObject g = targets[targetIndex];
            if (!g) { return; }

            SaccEntity victim = g.GetComponentInParent<SaccEntity>();
            if (victim && victim.InVehicle)
            {
                victim.SendEventToExtensions("SFEXT_L_AAMTargeted");
                if (Rwr) { Rwr.ReportLock(transform, victim); }
            }
        }

        /// 오너가 호출한다. 모든 클라이언트가 같은 발사를 로컬에서 재현하도록 1회 브로드캐스트한다.
        /// 연사 발 수는 오너가 정해 싣는다(6-159) — 탄창 재장전은 오너만 하므로(CanFire) 다른 화면의 탄창 숫자는 믿을 수 없다.
        public void FireAt(int targetIndex)
        {
            if (!CanFire()) { return; }
            if (targetIndex < 0) { return; }
            int shots = Mathf.Clamp(Mathf.Min(Mathf.Max(BurstCount, 1), _ammo), 1, 255);
            SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.All, nameof(LaunchEvent), (ushort)targetIndex, (byte)shots);
        }

        private int _burstLeft;      // 이번 연사에 남은 발
        private int _burstNext;      // 다음에 쏠 연사 번호(0 = 연사 아님) — 조준하는 쪽이 읽는다(뒤 발일수록 더 앞을 겨눈다)
        private ushort _burstTarget;

        /// 다음에 쏠 발의 연사 번호(1 = 둘째 발, 2 = 셋째 발…). 연사 중이 아니면 0.
        public int GetPendingBurstIndex() { return _burstNext; }

        /// shots = 이번 연사의 발 수(오너가 정한다). 받는 화면은 자기 탄창과 관계없이 그만큼 쏜다(탄창은 0 밑으로 내려가지 않게만 뺀다).
        [NetworkCallable]
        public void LaunchEvent(ushort targetIndex, byte shots)
        {
            _burstGapNow = Mathf.Max(BurstGap, 0.02f);
            StartBurst(targetIndex, shots);
        }

        private float _burstGapNow = 0.3f;   // 이번 연사 간격(LaunchEvent = BurstGap, LaunchEventGap = 실려 온 값)

        private void StartBurst(ushort targetIndex, byte shots)
        {
            Launch(targetIndex, true);
            if (shots > 1)
            {
                _burstLeft = shots - 1;
                _burstNext = 1;
                _burstTarget = targetIndex;
                SendCustomEventDelayedSeconds(nameof(_BurstShot), _burstGapNow);
            }
        }

        /// 연사의 다음 발(모든 화면, 로컬 예약). 쏜 쪽이 격추됐거나 꺼지면 남은 발을 거둔다(탄창 숫자는 보지 않는다 — 발 수는 오너가 정했다).
        public void _BurstShot()
        {
            if (_burstLeft <= 0) { _burstNext = 0; return; }
            if (EntityControl == null || EntityControl.dead || !gameObject.activeInHierarchy) { _burstLeft = 0; _burstNext = 0; return; }
            _burstLeft--;
            Launch(_burstTarget, false);
            if (_burstLeft > 0)
            {
                _burstNext++;
                SendCustomEventDelayedSeconds(nameof(_BurstShot), _burstGapNow);
            }
            else { _burstLeft = 0; _burstNext = 0; }
        }

        /// 한 발. first = 연사의 첫 발(다음 발사 간격을 이때 센다).
        private void Launch(ushort targetIndex, bool first)
        {
            if (!_initialized) { Initialize(); }
            if (!AAM) { return; }
            OpenHatches();

            // 각 클라이언트가 스스로 판정하므로 오너에서만 true가 된다.
            IsOwner = Networking.IsOwner(gameObject);
            if (!EntityControl) { return; }

            AAMTargets = EntityControl.AAMTargets;
            if (AAMTargets == null || targetIndex >= AAMTargets.Length) { return; }
            AAMTarget = targetIndex;

            if (_ammo > 0) { _ammo--; }
            if (first) { _nextFireTime = Time.time + FireInterval; }
            if (_ammo <= 0) { _reloadDoneTime = Time.time + ReloadTime; }
            _lockProgress = 0f;

            Transform launchPoint = GetLaunchPoint();
            GameObject missile = TakeFromPool();
            if (!missile) { return; }

            if (WorldParent) { missile.transform.SetParent(WorldParent); }
            else { missile.transform.SetParent(null); }

            missile.transform.SetPositionAndRotation(launchPoint.position, launchPoint.rotation);
            if (RailFlyby && Flyby != null) { Flyby.ReportRail(launchPoint.position, launchPoint.forward, RailFlybyRange, RailFlybySpeed, RailFlybyHitRadius); }

            Rigidbody rb = missile.GetComponent<Rigidbody>();
            if (rb)
            {
                rb.position = launchPoint.position;
                rb.rotation = launchPoint.rotation;
                // 모든 클라이언트가 같은 비행 상태를 재생하므로 여기서 계산해도 값이 일치한다.
                rb.velocity = InheritVelocityFrom != null
                    ? InheritVelocityFrom.transform.forward * InheritVelocityFrom.Speed
                    : (InheritPlatform != null ? InheritPlatform.GetVelocity() : (InheritCkw != null ? InheritCkw.GetVelocity() : Vector3.zero));
                rb.angularVelocity = Vector3.zero;
            }

            // 자체 미사일(ACO_Missile)은 발사 정보를 직접 주입한다.
            // SAV 미사일은 GetProgramVariable로 이 스크립트를 읽으므로 주입이 필요 없다.
            ACO_Missile acoMissile = missile.GetComponent<ACO_Missile>();
            if (acoMissile) { acoMissile.Chatter = CreditOwner ? null : Chatter; acoMissile.Rwr = Rwr; }
            if (acoMissile != null)
            {
                acoMissile.EntityControl = EntityControl;
                acoMissile.LaunchTarget = AAMTargets[targetIndex];
                acoMissile.LaunchMissileType = MissileType;
                acoMissile.LaunchInheritSpeed = InheritVelocityFrom != null ? InheritVelocityFrom.Speed : 0f;
                acoMissile.LaunchInheritVelocity = Vector3.zero;
                if (InheritPlatform != null || InheritCkw != null)
                {
                    Vector3 pv = InheritPlatform != null ? InheritPlatform.GetVelocity() : InheritCkw.GetVelocity();
                    acoMissile.LaunchInheritVelocity = pv;
                    acoMissile.LaunchInheritSpeed = Mathf.Max(Vector3.Dot(pv, launchPoint.forward), 0f);
                }
                acoMissile.PoolParent = transform;
                acoMissile.FromNpc = !CreditOwner;            // 작전판: 아군 유닛 격추로 표시(개인 점수 없음) — 아군 편대는 부른 사람 격추
                acoMissile.ShooterJudgesHit = CreditOwner;   // NPC 미사일은 피격자가, 아군 편대는 쏜 기체의 오너가 판정한다
                acoMissile.IsShooter = CreditOwner && EntityControl != null && Networking.IsOwner(EntityControl.gameObject);
                acoMissile.InterceptSites = InterceptSites;
                acoMissile.InterceptHub = InterceptHub;
                acoMissile.EcmHub = EcmHub;
                // 플레이어 무장이 넣는 특수 동작은 NPC 미사일에선 늘 끈다(풀은 이 런처 것)
                acoMissile.SeaSkim = false;
                if (MissileLifetime > 0f) { acoMissile.MaxLifetime = MissileLifetime; }
                // 비틀거림 씨앗(흔들림이 켜진 탄만 쓴다 — 스칼렛1 VLS): 런처 · 연사 순서 · 표적으로 정해 모든 화면이 같고, 발마다 다르게 흔들린다(예전엔 모두 0이라 함께 꺾였다)
                acoMissile.WanderSeed = WanderSeedBase + (first ? 0 : _burstNext) * 5.31f + targetIndex * 1.73f;
            }

            missile.SetActive(true);
            if (ShotListener != null)
            {
                LastShot = missile;
                LastShotFrom = launchPoint.position;
                ShotListener.SendCustomEvent("_OnLauncherShot");
            }

            if (LaunchSound && LaunchSound.clip) { LaunchSound.PlayOneShot(LaunchSound.clip); }

            UdonSharpBehaviour missileBehaviour = missile.GetComponent<UdonSharpBehaviour>();
            if (missileBehaviour) { missileBehaviour.SendCustomEvent("EnableWeapon"); }
            if (Radar != null && acoMissile != null) { Radar.AddMissile(acoMissile); }
        }

        /// 경고·발사 이벤트로 모든 클라이언트에서 불린다. 움직이는 동안만 프레임을 쓴다.
        private void OpenHatches()
        {
            if (Hatches == null || Hatches.Length == 0) { return; }
            if (!_initialized) { Initialize(); }
            _hatchCloseAt = Time.time + HatchHoldTime;
            if (_hatchMoving) { return; }
            _hatchMoving = true;
            SendCustomEventDelayedFrames(nameof(HatchTick), 1);
        }

        public void HatchTick()
        {
            if (!_hatchMoving) { return; }
            bool open = Time.time < _hatchCloseAt;
            float rate = open ? 1f / Mathf.Max(HatchOpenTime, 0.01f) : 1f / Mathf.Max(HatchCloseTime, 0.01f);
            _hatchOpen = Mathf.MoveTowards(_hatchOpen, open ? 1f : 0f, rate * Time.deltaTime);
            Quaternion turn = Quaternion.Euler(0f, 0f, -HatchAngle * _hatchOpen);
            for (int i = 0; i < Hatches.Length; i++)
            {
                if (Hatches[i]) { Hatches[i].localRotation = _hatchRest[i] * turn; }
            }
            if (!open && _hatchOpen <= 0f) { _hatchMoving = false; return; }
            SendCustomEventDelayedFrames(nameof(HatchTick), 1);
        }

        private Transform GetLaunchPoint()
        {
            if (LaunchPoints == null || LaunchPoints.Length == 0) { return transform; }
            if (_launchPointIdx >= LaunchPoints.Length) { _launchPointIdx = 0; }
            Transform p = LaunchPoints[_launchPointIdx];
            _launchPointIdx++;
            return p != null ? p : transform;
        }

        private GameObject TakeFromPool()
        {
            if (transform.childCount - _numChildrenStart > 0)
            {
                return transform.GetChild(_numChildrenStart).gameObject;
            }
            return InstantiateMissile();
        }
    }
}
