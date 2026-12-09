using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using SaccFlightAndVehicles;

namespace ACO
{
    /// 보스 C.K.W(Circum-orbital Kinetic Weapon) 한 기. 체력 · 부위 · 스폰은 같은 오브젝트의 ACO_Warship(ExternalPose)이 맡고, 이 스크립트는 자리 · 회전 · 셔터 · 떨어져 나가는 부위 · 최종 폭발을 다룬다.
    /// 위치는 동기화하지 않는다 — 페이즈(ACO_PhaseCkw)가 동기화한 경로(시작 시각 · 출발점 · 도착점 · 걸리는 시간) + 서버 시각으로 모든 화면이 같은 자리를 계산한다(HYDRA와 같은 방식).
    /// 앞(+z) = 포구(코어 쪽), 뒤 = 긴 포신. 진행 방향 = 앞.
    ///  - 호위(8294SQ)가 살아 있는 동안(SetEngaged false): 모두 잠긴다 — 락온 문 MODE_BLOCK, 포탑 Held(쏘지 않음 · 판정 상자 · 마커 끔), 부위 드러나지 않음.
    ///  - 교전: 전지판 12장 · 포탑 24문(팔마다 6문 — 팔 뒷면 한 줄)이 드러난다. 한 팔의 포탑이 다 부서지면 그 팔 뿌리(ArmRoots)가 드러나고, 뿌리가 부서지면 팔이 떨어져 나간다.
    ///    네 팔이 다 떨어지면 뒤 셔터가 열리고(RearOpenTime) 포신 안 탄두(Round)가 드러난다. 탄두는 직격만(범위 피해 0 — 빌더).
    ///  - 탄두 파괴(본체 체력 0 — 함선 부위 피해 100%): 앞 셔터가 터지듯 열리고(FrontOpenTime) 멈춘다 → FinalDelay초 뒤 공중 대폭발(연출만 — 피해 없음).
    ///  - 떨어져 나가는 부위(팔 · 전지판): 그때 속도로 뒤로 처지며 떨어지고 돈다. 충돌 상자(선체 층)를 그대로 달고 있어 플레이어 기체와 부딪힌다. 팔은 DebrisLife초 뒤 공중 폭발(땅 가까이면 땅 폭발)하고 사라지고, 전지판은 터지지 않고 2.4배 오래 떨어지다 사라진다(6-431).
    [UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
    public class ACO_Ckw : UdonSharpBehaviour
    {
        [Header("참조")]
        public ACO_Warship Warship;
        [Tooltip("본체 체력(직접 맞지 않는다 — 탄두가 부서지면 함선 부위 피해로 0)")]
        public SaccTarget TargetHealth;
        [Tooltip("락온 문(루트) — 잠김(호위 중 · 탄두 파괴 뒤)에만 MODE_BLOCK, 교전 중엔 꺼서 거리 제한 없음(6-434)")]
        public ACO_LockGate Gate;
        [Tooltip("쓰지 않음(6-434 — 교전 중 3km 락온 제한을 없앴다). 씬 값 호환으로 남김")]
        public float LockRange = 3000f;

        [Header("회전")]
        public Transform ArmSpin;
        public Transform PanelSpin;
        [Tooltip("팔 회전(도/초, 앞에서 볼 때 + = 반시계)")]
        public float ArmSpinRate = 3f;
        [Tooltip("전지판 회전(도/초) — 팔과 반대")]
        public float PanelSpinRate = -3f;

        [Header("팔 [4]")]
        [Tooltip("팔 묶음(메시 · 충돌 상자 · 포탑의 부모) — 떨어질 때 이걸 옮긴다")]
        public Transform[] Arms;
        [Tooltip("팔 뿌리(부위 — 그 팔의 포탑이 다 부서져야 드러난다)")]
        public ACO_FortressPart[] ArmRoots;
        [Tooltip("팔 충돌 상자(선체 층 — 떨어져도 그대로 달고 다닌다)")]
        public Collider[] ArmHulls;

        [Header("전지판 [12]")]
        public ACO_FortressPart[] Panels;
        public Collider[] PanelHulls;

        [Header("포탑 (기총 · L-APS 다음 VLS — 같은 순서)")]
        public ACO_AAGunSite[] Guns;
        public int[] GunArm;
        public ACO_SAMSite[] Launchers;
        public int[] LauncherArm;

        [Header("탄두 · 셔터")]
        public ACO_FortressPart Round;
        [Tooltip("탄두 겉모양(부서지면 숨긴다 — 부위 HideOnDeath에도 들어 있다)")]
        public GameObject RoundModel;
        [Tooltip("뒤 셔터 날개 4장(경첩 원점 — 로컬 x축으로 돌리면 바깥으로 열린다)")]
        public Transform[] RearPetals;
        public Transform[] FrontPetals;
        public float PetalOpenAngle = 105f;
        public float RearOpenTime = 3f;
        public float FrontOpenTime = 0.4f;

        [Header("최종 폭발")]
        [Tooltip("탄두가 부서지고 이 시간(초) 뒤 공중 대폭발 — 그 사이 포신 안 플레이어가 빠져나온다")]
        public float FinalDelay = 10f;
        public ACO_FortressBlast Blast;
        public float BlastScale = 3f;
        [Tooltip("최종 폭발 때 숨길 것(비워도 된다 — 본체는 지하로 옮긴다)")]
        public GameObject Model;
        [Tooltip("최종 폭발 때 끌 충돌 상자(몸통 · 포신 · 셔터)")]
        public Collider[] BodyColliders;
        [Tooltip("탄두가 부서진 뒤 켤 것(포구 화염 · 연기)")]
        public GameObject[] ShowOnRoundDown;

        [Header("떨어져 나가는 부위")]
        public float DebrisLife = 25f;
        [Tooltip("앞으로 가던 속도가 줄어드는 빠르기(1/초)")]
        public float DebrisDrag = 0.12f;
        public float DebrisGravity = 7f;
        [Tooltip("바깥으로 밀려나는 속도(m/s)")]
        public float DebrisKick = 6f;
        [Tooltip("이 높이(m) 아래로 내려가면 터진다")]
        public float DebrisFloor = 40f;
        public float DebrisBlastScale = 0.35f;
        [Tooltip("스폰 뒤 이 시간(초) 동안은 부서진 부위를 떨어뜨리지 않는다(풀에서 다시 쓸 때 지난 미션 체력 0이 먼저 보인다)")]
        public float SpawnGrace = 2f;

        [Header("편집기 시험")]
        [Tooltip("페이즈 없이 시험할 때 — 켜면 교전 상태로 시작")]
        public bool TestEngaged;

        public const int ARMS = 4;
        public const int PANELS = 12;
        private const int DEBRIS = ARMS + PANELS;   // 0~3 팔, 4~15 전지판

        // 경로(페이즈가 SetPath — 모든 화면 같은 값)
        private bool _hasPath;
        private int _startMs;
        private Vector3 _from;
        private Vector3 _to;
        private float _duration = 480f;
        private bool _engaged;

        // 상태
        private bool _initialized;
        private bool _spawned;
        private float _spawnAt = -100f;
        private bool _frozen;
        private float _frozenT;
        private int[] _aliveOnArm;   // 단계 검사용(0.2초마다 새로 만들지 않게)
        private float _roundDownAt = -1f;
        private bool _finalDone;
        // 출현 직후 탄두 파괴(6-268과 같은 문제 — 같은 인스턴스의 두 번째 C.K.W에 지난 판 체력 0이 늦게 들어온다): 스폰 SPAWN_DOWN_GRACE초 안의 파괴는 보류하고,
        // 체력이 살아 있는 걸로 오면 취소 · DOWN_CONFIRM초 넘게 0이면 연출 없이 끝난 상태로. 최종 폭발 전에 체력이 다시 살아 있으면 멈춤 · 앞 셔터도 되돌린다.
        private const float SPAWN_DOWN_GRACE = 1f;
        private const float DOWN_CONFIRM = 5f;
        private float _pendingDownAt = -1f;
        private float _rearOpenAt = -1f;
        private float _rear;
        private float _front;
        private bool _heldApplied;
        private float _checkTimer;
        private Vector3 _velocity;

        private Vector3[] _homePos;
        private Quaternion[] _homeRot;
        private Quaternion[] _rearClosed;
        private Quaternion[] _frontClosed;
        private bool[] _debrisOn;      // 떨어지는 중
        private bool[] _debrisGone;    // 끝났다(숨김)
        private float[] _debrisAt;
        private Vector3[] _debrisPos;
        private Vector3[] _debrisVel;
        private Quaternion[] _debrisRot;
        private Vector3[] _debrisSpin;
        private bool[] _turretOpen;
        private SaccTarget[] _gunHp;
        private SaccTarget[] _launcherHp;
        private Collider[] _gunBox;
        private Collider[] _launcherBox;
        private GameObject[] _gunMarker;
        private GameObject[] _launcherMarker;

        void Start() { Init(); }

        private void Init()
        {
            if (_initialized) { return; }
            _initialized = true;
            if (!Warship) { Warship = GetComponent<ACO_Warship>(); }
            if (!TargetHealth) { TargetHealth = GetComponent<SaccTarget>(); }
            if (!Gate) { Gate = GetComponent<ACO_LockGate>(); }
            _homePos = new Vector3[DEBRIS];
            _homeRot = new Quaternion[DEBRIS];
            for (int i = 0; i < DEBRIS; i++)
            {
                Transform t = DebrisTransform(i);
                if (t == null) { continue; }
                _homePos[i] = t.localPosition;
                _homeRot[i] = t.localRotation;
            }
            _rearClosed = ClosedRotations(RearPetals);
            _frontClosed = ClosedRotations(FrontPetals);
            _debrisOn = new bool[DEBRIS];
            _debrisGone = new bool[DEBRIS];
            _debrisAt = new float[DEBRIS];
            _debrisPos = new Vector3[DEBRIS];
            _debrisVel = new Vector3[DEBRIS];
            _debrisRot = new Quaternion[DEBRIS];
            _debrisSpin = new Vector3[DEBRIS];
            int ng = Guns != null ? Guns.Length : 0;
            int nl = Launchers != null ? Launchers.Length : 0;
            _gunHp = new SaccTarget[ng];
            _gunBox = new Collider[ng];
            _gunMarker = new GameObject[ng];
            for (int i = 0; i < ng; i++)
            {
                if (Guns[i] == null) { continue; }
                _gunHp[i] = Guns[i].GetComponent<SaccTarget>();
                _gunBox[i] = Guns[i].GetComponent<Collider>();
                Transform m = Guns[i].transform.Find("AAMTarget");
                _gunMarker[i] = m != null ? m.gameObject : null;
            }
            _launcherHp = new SaccTarget[nl];
            _launcherBox = new Collider[nl];
            _launcherMarker = new GameObject[nl];
            for (int i = 0; i < nl; i++)
            {
                if (Launchers[i] == null) { continue; }
                _launcherHp[i] = Launchers[i].GetComponent<SaccTarget>();
                _launcherBox[i] = Launchers[i].GetComponent<Collider>();
                Transform m = Launchers[i].transform.Find("AAMTarget");
                _launcherMarker[i] = m != null ? m.gameObject : null;
            }
            _turretOpen = new bool[ng + nl];
            if (TestEngaged) { _engaged = true; }
        }

        private Quaternion[] ClosedRotations(Transform[] list)
        {
            int n = list != null ? list.Length : 0;
            Quaternion[] r = new Quaternion[n];
            for (int i = 0; i < n; i++) { r[i] = list[i] != null ? list[i].localRotation : Quaternion.identity; }
            return r;
        }

        private Transform DebrisTransform(int i)
        {
            if (i < ARMS) { return Arms != null && i < Arms.Length ? Arms[i] : null; }
            int p = i - ARMS;
            return Panels != null && p < Panels.Length && Panels[p] != null ? Panels[p].transform : null;
        }

        private ACO_FortressPart DebrisPart(int i)
        {
            if (i < ARMS) { return ArmRoots != null && i < ArmRoots.Length ? ArmRoots[i] : null; }
            int p = i - ARMS;
            return Panels != null && p < Panels.Length ? Panels[p] : null;
        }

        private Collider DebrisHull(int i)
        {
            if (i < ARMS) { return ArmHulls != null && i < ArmHulls.Length ? ArmHulls[i] : null; }
            int p = i - ARMS;
            return PanelHulls != null && p < PanelHulls.Length ? PanelHulls[p] : null;
        }

        // ───────────── 페이즈가 넣는다(모든 화면) ─────────────

        /// 경로: startMs(서버 시각)에 from, duration초 뒤 to(높이 포함 — 곧게).
        public void SetPath(int startMs, Vector3 from, Vector3 to, float duration)
        {
            Init();
            _startMs = startMs;
            _from = from;
            _to = to;
            _duration = Mathf.Max(duration, 1f);
            _hasPath = true;
            if (_spawned) { ApplyPose(); }
        }

        /// 호위가 다 떨어졌다(교전 — 부위가 드러난다). false면 모두 잠긴다.
        public void SetEngaged(bool on)
        {
            Init();
            if (_engaged == on) { return; }
            _engaged = on;
            _checkTimer = 0f;
        }

        public bool HasPath() { return _hasPath; }
        /// 잠겨 있는가(호위 중 · 탄두 파괴 뒤 — 표적 마커가 부위 · 포탑을 숨긴다).
        public bool IsHeld() { return !_engaged || _roundDownAt >= 0f; }
        /// 경로를 끝까지 갔는가(멈추지 않았는데 — 실패 판정은 페이즈가 서버 시각으로 한다).
        public float GetProgress() { return _hasPath ? Mathf.Clamp01(PathTime() / _duration) : 0f; }
        public float GetDuration() { return _duration; }
        public Vector3 GetVelocity() { return _velocity; }
        public bool IsRoundDown() { return Round != null && Round.IsDestroyed(); }
        public bool IsFinalDone() { return _finalDone; }
        public int CountArmsAlive()
        {
            int n = 0;
            for (int i = 0; i < ARMS; i++) { ACO_FortressPart p = DebrisPart(i); if (p != null && !p.IsDestroyed()) { n++; } }
            return n;
        }

        // ───────────── 함선 이벤트 ─────────────

        public void ShipSpawned()
        {
            Init();
            _spawned = true;
            _spawnAt = Time.time;
            _frozen = false;
            _roundDownAt = -1f;
            _pendingDownAt = -1f;
            _finalDone = false;
            _rearOpenAt = -1f;
            _rear = 0f;
            _front = 0f;
            _heldApplied = false;
            _checkTimer = 0f;
            _engaged = TestEngaged;
            _velocity = Vector3.zero;
            for (int i = 0; i < DEBRIS; i++) { RestoreDebris(i); }
            SetPetals(RearPetals, _rearClosed, 0f);
            SetPetals(FrontPetals, _frontClosed, 0f);
            if (Model != null) { Model.SetActive(true); }
            SetColliders(BodyColliders, true);
            SetAll(ShowOnRoundDown, false);
            if (_hasPath) { ApplyPose(); }
        }

        public void ShipDespawned()
        {
            _spawned = false;
            _hasPath = false;
            _engaged = false;
            for (int i = 0; i < DEBRIS; i++) { RestoreDebris(i); }
        }

        /// 본체 체력 0(SaccTarget.ExplodeOther — 모든 화면): 탄두가 부서졌다.
        public void Explode()
        {
            Init();
            NoteDown();
        }

        /// 체력 0을 봤다(이벤트 · 확인): 늦게 들어온 화면은 바로(끝난 상태로), 아니면 스폰 직후면 보류, 그 밖엔 탄두 파괴 연출.
        private void NoteDown()
        {
            if (!_spawned || _finalDone || _roundDownAt >= 0f || _pendingDownAt >= 0f) { return; }   // 스폰 전: 스폰 뒤 확인(Update)이 다시 본다
            bool late = Warship != null && !Warship.MissionRevive;
            if (!late && Time.time - _spawnAt < SPAWN_DOWN_GRACE)
            {
                _pendingDownAt = Time.time;
                Debug.Log("[ACO] C.K.W: 출현 직후 탄두 파괴 보류(스폰 뒤 " + (Time.time - _spawnAt).ToString("F1") + "초)");
                return;
            }
            BeginRoundDown();
        }

        /// 탄두 파괴가 잘못이었다(체력이 다시 살아 있다 — 늦게 온 지난 판 값 · 빗나간 예측): 멈춤 · 앞 셔터 · 포구 화염을 되돌린다. 자리는 경로대로 이어진다.
        private void CancelRoundDown()
        {
            Debug.Log("[ACO] C.K.W: 탄두 파괴 취소 — 체력이 다시 살아 있다(" + (Time.time - _roundDownAt).ToString("F1") + "초 뒤)");
            _roundDownAt = -1f;
            _frozen = false;
            _front = 0f;
            SetPetals(FrontPetals, _frontClosed, 0f);
            SetAll(ShowOnRoundDown, false);
            _checkTimer = 0f;
        }

        private void BeginRoundDown()
        {
            if (!_spawned) { return; }
            // 늦게 들어왔는데 이미 끝난 C.K.W: 연출 없이 끝난 상태로
            if (Warship != null && !Warship.MissionRevive && Time.time - _spawnAt < SpawnGrace)
            {
                _roundDownAt = Time.time - FinalDelay - 1f;
                FinishFinal(false);
                return;
            }
            _roundDownAt = Time.time;
            _frozenT = PathTime();   // _frozen을 켜기 전에 읽는다(켠 뒤엔 PathTime이 _frozenT를 돌려줘 출발점으로 튀었다)
            _frozen = true;
            SetAll(ShowOnRoundDown, true);
            if (Blast != null && Round != null) { Blast.PlayAir(Round.transform.position, BlastScale * 0.3f); }   // 6-431: 공중 폭발(땅 파편 · 연기 기둥 없음)
        }

        private void FinishFinal(bool blast)
        {
            _finalDone = true;
            if (blast && Blast != null) { Blast.PlayAir(transform.position + transform.forward * -200f, BlastScale); }   // 6-431: 공중 폭발
            if (Model != null) { Model.SetActive(false); }
            SetColliders(BodyColliders, false);
            SetAll(ShowOnRoundDown, false);
            transform.position = new Vector3(transform.position.x, -3000f, transform.position.z);   // 지하로(오브젝트는 켜 둔다 — 부위 · 포탑 스크립트가 풀 복귀 이벤트를 받게)
            for (int i = 0; i < DEBRIS; i++)
            {
                if (_debrisGone[i]) { continue; }
                HideDebris(i);
            }
            Silence();
        }

        // ───────────── 매 프레임 ─────────────

        void Update()
        {
            if (!_spawned || _finalDone) { return; }
            float dt = Time.deltaTime;
            if (_hasPath) { ApplyPose(); }
            ApplySpin();
            _checkTimer -= dt;
            if (_checkTimer <= 0f)
            {
                _checkTimer = 0.2f;
                UpdateStage();
            }
            UpdateDebris(dt);
            UpdateShutters(dt);
            bool down = TargetHealth != null && TargetHealth.Health <= 0f;
            if (_pendingDownAt >= 0f)
            {
                if (!down) { _pendingDownAt = -1f; Debug.Log("[ACO] C.K.W: 출현 직후 탄두 파괴 보류 취소(체력이 살아 있다)"); }
                else if (Time.time - _pendingDownAt >= DOWN_CONFIRM)
                {
                    // 오래 0이면 진짜(오너도 파괴로 본다) — 다른 보스처럼 연출 없이 끝난 상태로
                    _pendingDownAt = -1f;
                    _roundDownAt = Time.time - FinalDelay - 1f;
                    FinishFinal(false);
                    return;
                }
            }
            else if (_roundDownAt < 0f && down && Time.time - _spawnAt > 0.5f) { NoteDown(); }
            else if (_roundDownAt >= 0f && !down) { CancelRoundDown(); }
            if (_roundDownAt >= 0f && Time.time - _roundDownAt >= FinalDelay) { FinishFinal(true); }
        }

        private float PathTime()
        {
            if (_frozen) { return _frozenT; }
            return Mathf.Max((Networking.GetServerTimeInMilliseconds() - _startMs) * 0.001f, 0f);   // 선(경로 끝)을 넘어도 같은 방향으로 계속 간다 — 실패 뒤 거둘 때까지
        }

        private void ApplyPose()
        {
            float t = PathTime();
            Vector3 d = _to - _from;
            Vector3 pos = _from + d * (t / _duration);
            Quaternion rot = d.sqrMagnitude > 1f ? Quaternion.LookRotation(d.normalized, Vector3.up) : transform.rotation;
            transform.SetPositionAndRotation(pos, rot);
            bool moving = !_frozen;
            _velocity = moving ? d / _duration : Vector3.zero;
        }

        private void ApplySpin()
        {
            float t = _hasPath ? (Networking.GetServerTimeInMilliseconds() - _startMs) * 0.001f : Time.time;
            if (ArmSpin != null) { ArmSpin.localRotation = Quaternion.Euler(0f, 0f, Mathf.Repeat(t * ArmSpinRate, 360f)); }
            if (PanelSpin != null) { PanelSpin.localRotation = Quaternion.Euler(0f, 0f, Mathf.Repeat(t * PanelSpinRate, 360f)); }
        }

        /// 단계(0.2초마다 — 체력은 동기화돼 모든 화면이 같은 답): 잠김 · 포탑 · 팔 뿌리 · 탄두 드러남, 부서진 팔 · 전지판 떨어뜨리기, 뒤 셔터.
        private void UpdateStage()
        {
            bool held = !_engaged || _roundDownAt >= 0f;
            if (Gate != null)
            {
                // 6-434(사용자 2026-12-07 "CKW는 락게이트 지우자"): 교전 중 3km 거리 제한을 없앤다 — 잠김 동안의 막기만 남긴다.
                Gate.Active = held;
                Gate.Mode = ACO_LockGate.MODE_BLOCK;
            }
            bool grace = Time.time - _spawnAt < SpawnGrace;
            // 포탑
            int ng = Guns != null ? Guns.Length : 0;
            int nl = Launchers != null ? Launchers.Length : 0;
            if (_aliveOnArm == null) { _aliveOnArm = new int[ARMS]; }
            int[] aliveOnArm = _aliveOnArm;
            for (int k = 0; k < ARMS; k++) { aliveOnArm[k] = 0; }
            for (int i = 0; i < ng; i++)
            {
                if (Guns[i] == null) { continue; }
                bool alive = _gunHp[i] == null || _gunHp[i].Health > 0f;
                if (alive && GunArm != null && i < GunArm.Length && GunArm[i] >= 0 && GunArm[i] < ARMS) { aliveOnArm[GunArm[i]]++; }
                ApplyTurret(i, alive, held, _gunBox[i], _gunMarker[i]);
                if (Guns[i].Held != held) { Guns[i].Held = held; }
            }
            for (int i = 0; i < nl; i++)
            {
                if (Launchers[i] == null) { continue; }
                bool alive = _launcherHp[i] == null || _launcherHp[i].Health > 0f;
                if (alive && LauncherArm != null && i < LauncherArm.Length && LauncherArm[i] >= 0 && LauncherArm[i] < ARMS) { aliveOnArm[LauncherArm[i]]++; }
                ApplyTurret(ng + i, alive, held, _launcherBox[i], _launcherMarker[i]);
                if (Launchers[i].Held != held) { Launchers[i].Held = held; }
            }
            _heldApplied = true;
            // 팔 · 전지판
            int armsAlive = 0;
            for (int i = 0; i < DEBRIS; i++)
            {
                ACO_FortressPart p = DebrisPart(i);
                if (p == null) { continue; }
                bool dead = p.IsDestroyed();
                if (!dead && (_debrisOn[i] || _debrisGone[i]))
                {
                    // 떨어뜨렸는데 체력이 다시 살아 있다(늦게 온 지난 판 0 · 빗나간 예측): 제자리로 — 부위는 판 중간에 되살아나지 않는다
                    Debug.Log("[ACO] C.K.W: 부위 " + i + " 떨어짐 취소 — 체력이 다시 살아 있다");
                    RestoreDebris(i);
                }
                bool expose = !held && !dead && (i >= ARMS || aliveOnArm[i] == 0);
                if (p.Exposed != expose) { p.SetExposed(expose); }
                if (i < ARMS && !dead) { armsAlive++; }
                if (dead && !_debrisOn[i] && !_debrisGone[i] && !grace)
                {
                    // 스폰 직후 이미 부서져 있던 부위(늦게 들어옴)는 떨어지는 연출 없이 숨긴다
                    if (Time.time - _spawnAt < SpawnGrace + 0.5f && Warship != null && !Warship.MissionRevive) { HideDebris(i); }
                    else { StartDebris(i); }
                }
            }
            // 네 팔이 다 떨어지면 뒤 셔터가 열리고 탄두가 드러난다
            bool open = armsAlive == 0 && !grace && ArmRoots != null && ArmRoots.Length > 0;
            if (armsAlive > 0 && _rearOpenAt >= 0f)
            {
                // 팔이 되살아났다(위 떨어짐 취소): 뒤 셔터도 닫는다
                _rearOpenAt = -1f;
                _rear = 0f;
                SetPetals(RearPetals, _rearClosed, 0f);
            }
            if (open && _rearOpenAt < 0f)
            {
                _rearOpenAt = Time.time;
                if (Time.time - _spawnAt < SpawnGrace + 0.5f)
                {
                    // 늦게 들어옴: 이미 열린 채로 — 날개 각도도 바로 맞춘다(UpdateShutters는 _rear < 1일 때만 돌려서, 안 맞추면 그 화면만 셔터가 닫혀 보이고 탄두를 가린다 — 검토 2026-12-07)
                    _rear = 1f;
                    SetPetals(RearPetals, _rearClosed, PetalOpenAngle);
                }
            }
            if (Round != null)
            {
                bool roundExpose = !held && open && !Round.IsDestroyed();
                if (Round.Exposed != roundExpose) { Round.SetExposed(roundExpose); }
            }
        }

        private void ApplyTurret(int k, bool alive, bool held, Collider box, GameObject marker)
        {
            bool on = alive && !held;
            if (_heldApplied && _turretOpen[k] == on) { return; }
            _turretOpen[k] = on;
            if (box != null) { box.enabled = on; }
            if (marker != null) { marker.SetActive(on); }
        }

        private void StartDebris(int i)
        {
            Transform t = DebrisTransform(i);
            if (t == null) { _debrisGone[i] = true; return; }
            _debrisOn[i] = true;
            _debrisAt[i] = Time.time;
            _debrisPos[i] = t.position;
            _debrisRot[i] = t.rotation;
            Vector3 outward = t.position - transform.position;
            outward -= transform.forward * Vector3.Dot(outward, transform.forward);
            outward = outward.sqrMagnitude > 1f ? outward.normalized : transform.up;
            _debrisVel[i] = _velocity + outward * DebrisKick - transform.forward * 4f;
            // 도는 축 · 빠르기는 부위 번호로 정한다(모든 화면 같게)
            float a = i * 2.39996f;
            _debrisSpin[i] = new Vector3(Mathf.Sin(a) * 9f, Mathf.Cos(a * 1.7f) * 6f, Mathf.Sin(a * 0.6f + 1f) * 12f);
        }

        private void UpdateDebris(float dt)
        {
            for (int i = 0; i < DEBRIS; i++)
            {
                if (!_debrisOn[i]) { continue; }
                Transform t = DebrisTransform(i);
                if (t == null) { _debrisOn[i] = false; continue; }
                Vector3 v = _debrisVel[i];
                float drag = Mathf.Exp(-DebrisDrag * dt);
                v.x *= drag;
                v.z *= drag;
                v.y = v.y * drag - DebrisGravity * dt;
                _debrisVel[i] = v;
                _debrisPos[i] += v * dt;
                _debrisRot[i] = _debrisRot[i] * Quaternion.Euler(_debrisSpin[i] * dt);
                t.SetPositionAndRotation(_debrisPos[i], _debrisRot[i]);
                // 6-431(사용자 "태양광패널 떨어지면서 폭발하는게 어색하네 폭발은 팔만"): 전지판은 터지지 않고 더 오래(DebrisLife × 2.4) 떨어지다 조용히 사라진다.
                // 팔은 공중이면 공중 폭발(위로 튀는 땅 파편 · 연기 기둥 없음 — "지상폭발처럼 파편이 위로 튀어서 어색해"), 바닥에 닿으면 예전처럼 땅 · 물 폭발.
                bool arm = i < ARMS;
                bool floor = _debrisPos[i].y < DebrisFloor;
                if (floor || Time.time - _debrisAt[i] >= (arm ? DebrisLife : DebrisLife * 2.4f))
                {
                    if (Blast != null && arm)
                    {
                        if (floor) { Blast.PlayOverlap(_debrisPos[i], _debrisPos[i].y < 5f, DebrisBlastScale); }
                        else { Blast.PlayAir(_debrisPos[i], DebrisBlastScale); }
                    }
                    HideDebris(i);
                }
            }
        }

        private void HideDebris(int i)
        {
            _debrisOn[i] = false;
            _debrisGone[i] = true;
            Transform t = DebrisTransform(i);
            Collider c = DebrisHull(i);
            if (c != null) { c.enabled = false; }
            if (t != null) { t.position = new Vector3(t.position.x, -3000f, t.position.z); }
        }

        private void RestoreDebris(int i)
        {
            if (_debrisOn == null) { return; }
            _debrisOn[i] = false;
            _debrisGone[i] = false;
            Transform t = DebrisTransform(i);
            if (t != null) { t.localPosition = _homePos[i]; t.localRotation = _homeRot[i]; }
            Collider c = DebrisHull(i);
            if (c != null) { c.enabled = true; }
        }

        private void UpdateShutters(float dt)
        {
            if (_rearOpenAt >= 0f && _rear < 1f)
            {
                _rear = Mathf.MoveTowards(_rear, 1f, dt / Mathf.Max(RearOpenTime, 0.05f));
                SetPetals(RearPetals, _rearClosed, Mathf.SmoothStep(0f, 1f, _rear) * PetalOpenAngle);
            }
            if (_roundDownAt >= 0f && _front < 1f)
            {
                _front = Mathf.MoveTowards(_front, 1f, dt / Mathf.Max(FrontOpenTime, 0.05f));
                float k = 1f - (1f - _front) * (1f - _front);   // 터지듯 — 처음이 빠르다
                SetPetals(FrontPetals, _frontClosed, k * PetalOpenAngle);
            }
        }

        private void SetPetals(Transform[] list, Quaternion[] closed, float angle)
        {
            if (list == null || closed == null) { return; }
            for (int i = 0; i < list.Length && i < closed.Length; i++)
            {
                if (list[i] != null) { list[i].localRotation = closed[i] * Quaternion.Euler(angle, 0f, 0f); }
            }
        }

        /// 끝났다: 남은 포탑 · 부위를 멈춘다(점수 없음).
        private void Silence()
        {
            int ng = Guns != null ? Guns.Length : 0;
            for (int i = 0; i < ng; i++) { if (Guns[i] != null) { Guns[i].Held = true; } }
            int nl = Launchers != null ? Launchers.Length : 0;
            for (int i = 0; i < nl; i++) { if (Launchers[i] != null) { Launchers[i].Held = true; } }
            if (Gate != null) { Gate.Active = true; Gate.Mode = ACO_LockGate.MODE_BLOCK; }
        }

        private void SetAll(GameObject[] list, bool on)
        {
            if (list == null) { return; }
            for (int i = 0; i < list.Length; i++) { if (list[i] != null) { list[i].SetActive(on); } }
        }

        private void SetColliders(Collider[] list, bool on)
        {
            if (list == null) { return; }
            for (int i = 0; i < list.Length; i++) { if (list[i] != null) { list[i].enabled = on; } }
        }
    }
}
