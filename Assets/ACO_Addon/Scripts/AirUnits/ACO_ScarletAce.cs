using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.UdonNetworkCalling;
using VRC.Udon.Common.Interfaces;
using SaccFlightAndVehicles;

namespace ACO
{
    /// 붉은 폭풍 에이스 스칼렛1(SCARLET 1 — 기종 PJ.W MK2, NPC_Scarlet 안의 자식) — 설계 6-407.
    /// 기체·비행·AI·동기화는 일반 NPC 전투기(ACO_NPCFighterAI) 그대로 쓰고, 이 스크립트가 저격·레일건 궤적·VLS 연사·마지막 발악을 더한다.
    /// 미션 생성기는 일반 배치에 쓰지 않는다 — 스칼렛1 페이즈(ACO_PhaseScarlet)만 내보낸다(OBJ_SCARLET).
    ///
    /// - 레일건 = AI의 미사일 런처(LUNA와 같은 3연사 · 곧게 나는 초고속 탄, 붉은 탄 ACO_Missile_ScarletRail). 기수가 플레이어를 WarnAngle 안에 겨누면
    ///   모든 화면에 배 밑 충전 빛 · 소리, 그 플레이어 화면엔 RAILGUN WARNING. 포구는 기수에서 GimbalAngle 안으로 표적의 앞 자리를 겨눈다(LUNA와 같다).
    /// - 레일건 궤적(모든 화면): 런처가 쏠 때마다(ShotListener → _OnLauncherShot) 포구에서 탄까지 붉은 빛줄기를 긋고, 탄이 멈추면(맞음 · 땅 · 수명) 그 자리에서
    ///   BeamLinger초 동안 가늘어지며 남는다. 빛줄기가 있는 동안 반경 BeamRadius 안의 내 기체는 BeamTick마다 피해(맞는 사람 화면이 판정 — 레이저 타워와 같다).
    /// - 저격(AI 오너 — LUNA와 같다, 도시 없이): SnipeInterval마다 또는 꼬리 위협 → 플레이어 반대쪽 급가속 이탈 → 돌아서기 → 조준(AI 런처가 쏜다).
    /// - VLS(AI 오너가 정하고 런처가 모든 화면에 쏜다): VlsInterval마다 VlsRange 안 플레이어를 가까운 순으로 VlsMaxTargets명 골라 VlsWarnTime 동안 락온 경보 →
    ///   VlsTotal발을 고른 사람 수로 똑같이 나눠 쏜다(1명 24 · 2명 12 · 3명 8 · 4명 6 — 사용자 2026-12-04). 런처 하나는 한 번에 한 표적에 탄창(NumMissiles)까지 연사하므로
    ///   한 사람 몫이 탄창보다 크면 런처 여럿을 그 사람에게 준다(나셀 위 VLS 점에서 위로 사출 뒤 꺾인다). 저격 조준 중엔 쉬고 끝난 뒤 쏜다.
    /// - 마지막 발악(체력 오너가 정하고 동기화 — 늦게 들어와도 같다): 체력이 LastStandAt 이하로 처음 떨어지면 한 번 — 체력을 가득 채우고,
    ///   대사 · 검붉은 연기(격추까지)를 켜고, 몸체에서 화구 한 회차(FireballCount개)를 뒤쪽 원뿔(±FireballConeAngle) 무작위 방향으로 FireballGap 간격 발사한다.
    ///   그 뒤 격추까지 FireballInterval초마다 꼬리 쪽(±FireballTailAngle, FireballTailRange 안)에 플레이어가 있으면 한 회차씩 더(없으면 1초마다 다시 본다 — 사용자 2026-12-04).
    ///   화구는 FireballDistMin~Max 사이 무작위 거리를 반지름 FireballFlyRadius로 날아가 멈추고(땅 · 바다에 닿으면 거기서), FireballRadius로 커져 FireballTime초 남는다.
    ///   껍질은 두 조(Fireballs = FireballCount × 2)를 번갈아 써서 회차가 겹쳐도 앞 회차가 끊기지 않는다.
    ///   회차마다 동기화한 번호 · 시각 · 씨앗 · 위치 · 자세로 모든 화면이 같게 계산한다. 화구에 닿으면 FireballTick마다 FireballDamage(맞는 사람 화면).
    ///   한 번에 0이 되면(35% 위에서 바로 격추) 발동하지 않는다. 다시 35% 아래로 내려가도 다시 하지 않는다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class ACO_ScarletAce : ACO_AceBase
    {
        public override int GetAceKind() { return KIND_SCARLET; }
        public override string GetAceName() { return AceName; }

        [Header("이름 / 무전")]
        [Tooltip("HUD 마커·페이즈 배너·무전에 쓰는 이름(영문 대문자)")]
        public string AceName = "SCARLET 1";
        public Color SpeakerColor = new Color(1f, 0.32f, 0.3f, 1f);
        [Tooltip("Bake가 넣는다")]
        public ACO_Chatter Chatter;
        [Tooltip("조종석 음성 경고(RAILGUN WARNING) — Bake가 넣는다")]
        public ACO_VoiceWarning Voice;
        [Tooltip("내 기체(경고 · 궤적 · 화구 피해) — Bake가 넣는다")]
        public ACO_RadarContacts Contacts;
        public float VoiceQueueDelay = 8f;
        public float FlareLineCooldown = 25f;
        [Tooltip("출격 뒤 이 시간(초) 안의 VLS · 조준은 대사를 세지 않는다 — 등장 대사(AWACS 재부팅 → 등장)와 겹쳐 버려지지 않게")]
        public float IntroQuietTime = 21f;   // 등장 둘째 줄이 붙어 16 → 21(2026-12-04)
        [Tooltip("조준 · VLS 대사(출격마다 한 번)는 다른 스칼렛1 대사 뒤 이 시간(초) 안이면 다음 조준 · 발사로 미룬다 — 겹쳐 무전 줄에서 버려지지 않게")]
        public float OneShotLineGap = 7f;

        [Tooltip("등장 — 페이즈가 AWACS 재부팅 뒤에 부른다(_SaySpawnLine)")]
        public string LineSpawn = "You're a slave to history.";
        [Tooltip("등장 둘째 줄 — LineSpawn 바로 다음(사용자 2026-12-04)")]
        public string LineSpawn2 = "You, solely, are responsible for this.";
        [Tooltip("레일건 조준 — 출격마다 두 번째 조준부터 한 번(\"두 번은 빗나가지 않아\" — 방금 다른 대사가 나왔으면 다음 조준으로)")]
        public string LineSnipe = "Limiters off. I don't miss twice.";
        [Tooltip("VLS 발사 — 출격마다 한 번(등장 대사 구간 · 다른 대사 직후면 다음 발사로 — 첫 발사가 아니어도 된다)")]
        public string LineVls = "What are you even fighting for now? Medals? Ghosts? Count these instead.";
        public string LineFlare = "Predictable. You always were.";
        [Tooltip("마지막 발악(2페이즈 전환)")]
        public string LineLastStand = "No no! Not yet! God damnit!";
        public string LineDown = "Listen... when the sky turns red again... you'll know I'm still up here.";
        [Tooltip("시간 대사 — 발악 전(ACO_PhaseScarlet.TimedLine*). 차례로 한 번씩")]
        public string[] LineTimed = new string[] {
            "I burned this sky so no one else would have to. You'll never understand that.",
            "Look down. Every fire down there has your name on it.",
            "You call yourself a pilot? You're a weapon someone forgot to put away.",
            "What will you go home to when this is over? There's nothing left down there.",
            "Peace needed someone willing to do this. I was willing." };
        [Tooltip("시간 대사 — 마지막 발악 뒤")]
        public string[] LineTimedLast = new string[] {
            "(coughs) Closer... come closer and finish it!",
            "GRAAAAAAGH!!",
            "This was my sky before it was yours!",
            "I had you... I had you! (coughs)" };
        [Header("음성 (선택 — 위 대사와 짝, 비우면 자막만)")]
        public AudioClip ClipSpawn;
        public AudioClip ClipSpawn2;
        public AudioClip ClipSnipe;
        public AudioClip ClipVls;
        public AudioClip ClipFlare;
        public AudioClip ClipLastStand;
        public AudioClip ClipDown;
        public AudioClip[] ClipTimed = new AudioClip[5];
        public AudioClip[] ClipTimedLast = new AudioClip[4];

        [Header("참조 (같은 기체 — 프리팹 빌더/Bake가 넣는다)")]
        public ACO_NPCFighterAI AI;
        public SaccTarget TargetHealth;

        [Header("저격 (AI 오너 — LUNA와 같다)")]
        public float SnipeInterval = 18f;
        public float SnipeFirstDelay = 6f;
        public float SnipeBoost = 1.8f;
        public float SnipeAccelBoost = 3f;
        [Tooltip("가장 가까운 플레이어와 이만큼(m) 벌어지면 돌아선다")]
        public float SnipeDistance = 4000f;
        public float SnipeEscapeMaxTime = 10f;
        public float SnipeClimbAngle = 6f;
        public float SnipeTurnBoost = 3f;
        public float SnipeTurnMaxTime = 12f;
        public float SnipeHoldTime = 6f;
        public float SnipeAbortDistance = 1200f;
        public float TailThreatDistance = 1500f;
        public float SnipeTailCooldown = 8f;

        [Header("레일건 (AI 미사일 런처 — 빌더가 넣는다)")]
        public Transform Muzzle;
        [Tooltip("충전 빛(배 밑 포구 — 플레이어를 겨누는 동안)")]
        public ParticleSystem ChargeFx;
        public AudioSource ChargeSound;
        public float RailRange = 5000f;
        public float WarnAngle = 15f;
        public float GimbalAngle = 5f;
        public float RailSlugSpeed = 4000f;
        public float BurstLeadStep = 0.6f;
        public float BurstJitter = 1.5f;

        [Header("레일건 궤적")]
        [Tooltip("빛줄기 풀(꺼진 LineRenderer — 3연사 두 번을 담게 6개)")]
        public LineRenderer[] Beams;
        public float BeamWidth = 7f;
        [Tooltip("탄이 멈춘 뒤 남는 시간(초)")]
        public float BeamLinger = 1.5f;
        [Tooltip("탄이 이 시간(초) 넘게 날면 거기서 멈춘 것으로 본다(탄 수명 2.5초)")]
        public float BeamMaxTravel = 2.6f;
        public float BeamRadius = 15f;
        public float BeamDps = 60f;
        public float BeamTick = 0.2f;

        [Header("VLS 마이크로미사일 (AI 오너)")]
        [Tooltip("런처 하나는 한 번에 한 표적에 연사한다(연사 상태가 런처마다 하나) — 한 사람 몫이 탄창(NumMissiles)보다 크면 런처 여럿이 그 사람을 쏜다")]
        public ACO_MissileLauncher[] VlsLaunchers;
        [Tooltip("한 번에 쏘는 총 발 수 — 고른 사람 수로 똑같이 나눈다(나머지는 가까운 사람부터 한 발씩). 런처 수 × 탄창보다 크면 그만큼만")]
        public int VlsTotal = 24;
        [Tooltip("순차 발사 간격(초) — 쓰는 런처들이 이만큼씩 어긋나 시작하고 각자 (간격 × 쓰는 런처 수)마다 쏴서 전체가 한 발씩 차례로 나간다(사용자 2026-12-04: 4발 뭉치 → 순차 0.06)")]
        public float VlsShotGap = 0.06f;
        public float VlsInterval = 15f;
        public float VlsFirstDelay = 10f;
        public float VlsRange = 6000f;
        public int VlsMaxTargets = 4;
        public float VlsWarnTime = 1.5f;

        [Header("마지막 발악 (체력 오너가 정하고 동기화)")]
        [Range(0.05f, 0.9f)] public float LastStandAt = 0.35f;
        [Tooltip("검붉은 연기(몸체 · 엔진 — 마지막 발악부터 격추까지)")]
        public ParticleSystem Smoke;
        [Tooltip("화구 껍질(꺼진 구 — FireballCount × 2: 두 조를 번갈아 쓴다)")]
        public Transform[] Fireballs;
        [Tooltip("화구 불꽃(월드 — 화구 자리에 뿜는다)")]
        public ParticleSystem FireParticle;
        public AudioSource FireballSound;
        [Tooltip("구 메시 반지름(Unity 내장 Sphere.fbx = 1)")]
        public float ShellMeshRadius = 1f;
        [Tooltip("한 회차 화구 수")]
        public int FireballCount = 5;
        [Tooltip("발악 뒤 회차 간격(초) — 꼬리 쪽에 플레이어가 없으면 1초마다 다시 본다")]
        public float FireballInterval = 8f;
        public float FireballTailRange = 3000f;
        public float FireballTailAngle = 60f;
        public float FireballGap = 0.1f;
        public float FireballConeAngle = 35f;
        public float FireballDistMin = 300f;
        public float FireballDistMax = 1000f;
        public float FireballSpeed = 700f;
        public float FireballFlyRadius = 30f;
        public float FireballRadius = 150f;
        public float FireballGrowTime = 0.4f;
        public float FireballTime = 4f;
        public float FireballFade = 0.6f;
        public float FireballDamage = 20f;
        public float FireballTick = 0.5f;
        [Tooltip("화구가 멈추는 땅 · 바다 층")]
        public LayerMask GroundLayers = 2049;

        // 동기화(체력 오너가 쓴다 — 늦게 들어온 화면도 연기 · 화구를 같게)
        [UdonSynced] private bool _lsOn;
        [UdonSynced] private int _lsMs;
        // 화구 회차(이 behaviour 오너가 쓴다 — 번호가 바뀌면 모든 화면이 그 회차를 그린다)
        [UdonSynced] private int _fbSeq;
        [UdonSynced] private int _fbMs;
        [UdonSynced] private int _fbSeed;
        [UdonSynced] private Vector3 _fbPos;
        [UdonSynced] private Quaternion _fbRot = Quaternion.identity;

        private bool _started;
        private bool _wasAlive;
        private const float SPAWN_DOWN_GRACE = 1f;
        private const float DOWN_CONFIRM = 5f;
        private float _aliveSince = -100f;
        private float _pendingDownAt = -1f;
        private int _snipeCalls;
        private bool _saidVls;
        private bool _saidSnipe;
        private bool _staleHpRefilled;   // 이번 출격에 지난 미션 체력을 한 번 다시 채웠다
        private const float STALE_HP_WINDOW = 5f;   // ACO_NPCFighterAI.STALE_ZERO_WINDOW(6-401)과 같다
        private float _lastLineAt = -100f;
        private float _nextFlareLine;

        // 저격(오너)
        private bool _flying;
        private int _snp;
        private float _snpStart;
        private float _snpNext = -1f;
        private float _snpEnd = -100f;
        private Vector3 _snpDir;
        private int _snpTarget = -1;
        private int _snpAmmo;
        private Vector3 _snpPrev;
        private Vector3 _snpVel;
        private float _tailCheck;

        // VLS(오너)
        private int _vlsState;
        private float _vlsNext = -1f;
        private float _vlsFireAt;
        private float _vlsWarnTimer;
        private int[] _vlsTargets;
        private int _vlsCount;
        private int[] _vlsLaunchTarget;   // 런처마다 이번 표적(-1 = 쉼)
        private int[] _vlsLaunchShots;    // 런처마다 이번 발 수
        private float _vlsFireT0;         // 순차 발사 시작 시각(상태 2)
        private int _vlsFired;            // 이번 회차에 이미 시작한 런처 수

        // 조준 · 충전(모든 화면)
        private int _aimIdx = -1;
        private int _jitterFor = -1;
        private Vector3 _jitter;
        private Vector3 _aimPrev;
        private Vector3 _aimVel;
        private bool _chargeOn;

        // 궤적(모든 화면)
        private int[] _bmState;           // 0 = 빈 칸, 1 = 탄을 따라감, 2 = 남음
        private Transform[] _bmShot;
        private Vector3[] _bmFrom;
        private Vector3[] _bmTo;
        private float[] _bmT0;
        private float _nextBeamHit;

        // 마지막 발악(모든 화면)
        private int _lsAppliedMs = int.MinValue;
        private bool _fbActive;
        private Vector3[] _fbDir;
        private float[] _fbDist;
        private bool[] _fbShown;
        private float[] _fbNextFire;
        private Material[] _fbMats;
        private int _fbAppliedSeq;
        private int[] _fbSetMs;          // 조마다 회차 시각
        private Vector3[] _fbSetPos;     // 조마다 쏜 자리
        private bool[] _fbSetActive;
        private float _fbNextVolley = -1f;   // 오너: 다음 회차를 볼 시각
        private float _nextFbHit;

        void Start()
        {
            if (_started) { return; }
            _started = true;
            if (!AI) { AI = GetComponentInParent<ACO_NPCFighterAI>(); }
            if (AI && !TargetHealth) { TargetHealth = AI.TargetHealth; }
            _vlsTargets = new int[Mathf.Max(VlsMaxTargets, 1)];
            int nl = VlsLaunchers != null ? VlsLaunchers.Length : 0;
            _vlsLaunchTarget = new int[nl];
            _vlsLaunchShots = new int[nl];
            int nb = Beams != null ? Beams.Length : 0;
            _bmState = new int[nb];
            _bmShot = new Transform[nb];
            _bmFrom = new Vector3[nb];
            _bmTo = new Vector3[nb];
            _bmT0 = new float[nb];
            for (int i = 0; i < nb; i++) { if (Beams[i] != null) { Beams[i].enabled = false; Beams[i].useWorldSpace = true; } }
            int ns = Fireballs != null ? Fireballs.Length : 0;
            _fbDir = new Vector3[ns];
            _fbDist = new float[ns];
            _fbShown = new bool[ns];
            _fbNextFire = new float[ns];
            int sets = FireballSets();
            _fbSetMs = new int[sets];
            _fbSetPos = new Vector3[sets];
            _fbSetActive = new bool[sets];
            _fbMats = new Material[ns];
            for (int i = 0; i < ns; i++)
            {
                if (Fireballs[i] == null) { continue; }
                MeshRenderer r = Fireballs[i].GetComponent<MeshRenderer>();
                if (r != null) { _fbMats[i] = r.material; }
                Fireballs[i].gameObject.SetActive(false);
            }
            SetCharge(false);
            StopSmoke(true);
        }

        void OnDisable()
        {
            if (!_started) { return; }
            EndSnipe();
            ReleaseFlight();
            _vlsState = 0;
            SetCharge(false);
            ClearBeams();
            EndFireballs();
            StopSmoke(true);
            _wasAlive = false;
            _pendingDownAt = -1f;
        }

        private bool Alive() { return AI != null && AI.IsAlive() && (TargetHealth == null || TargetHealth.Health > 0f); }

        /// 살아 있는가(모든 화면 — 페이즈가 읽는다).
        public bool IsAceAlive() { return _wasAlive; }

        /// 마지막 발악을 했는가(모든 화면 — 동기화).
        public bool IsLastStand() { return _lsOn; }

        void Update()
        {
            if (!_started) { Start(); }
            bool alive = Alive();
            if (_pendingDownAt >= 0f)
            {
                // 출현 직후 격추 판정 보류(6-268 — MR. S와 같다)
                if (alive) { _pendingDownAt = -1f; }
                else if (Time.time - _pendingDownAt >= DOWN_CONFIRM) { _pendingDownAt = -1f; _wasAlive = false; OnDown(); }
            }
            else
            {
                if (alive && !_wasAlive) { _aliveSince = Time.time; HandleSpawn(); }
                if (!alive && _wasAlive)
                {
                    if (Time.time - _aliveSince < SPAWN_DOWN_GRACE) { _pendingDownAt = Time.time; }
                    else { OnDown(); }
                }
                if (_pendingDownAt < 0f) { _wasAlive = alive; }
            }

            UpdateBeams();
            if (_fbSeq != _fbAppliedSeq) { ApplyVolley(); }
            if (_fbActive) { UpdateFireballs(); }
            if (!alive || _pendingDownAt >= 0f)
            {
                SetCharge(false);
                if (_flying || _snp != 0) { EndSnipe(); ReleaseFlight(); }
                return;
            }
            if (_lsOn && _lsMs != _lsAppliedMs) { ApplyLastStand(); }
            else if (!_lsOn && Smoke != null && Smoke.isEmitting) { StopSmoke(false); }   // 새 출격에 지난 값이 잠깐 남았던 화면
            if (TargetHealth != null && Networking.IsOwner(TargetHealth.gameObject)) { CheckLastStand(); }
            if (_lsOn && Networking.IsOwner(gameObject)) { OwnerFireballs(); }
            if (Networking.IsOwner(AI.gameObject)) { OwnerTick(); }
            else
            {
                if (_flying || _snp != 0) { EndSnipe(); ReleaseFlight(); }
                _vlsState = 0;
            }
            UpdateAim();
        }

        private void HandleSpawn()
        {
            _snpNext = -1f;
            _snp = 0;
            _vlsState = 0;
            _vlsNext = Time.time + VlsFirstDelay;
            _snipeCalls = 0;
            _saidVls = false;
            _saidSnipe = false;
            _staleHpRefilled = false;
            _fbNextVolley = -1f;
            StopSmoke(true);
            // 새 출격: 체력 오너가 지난 발악 값을 비운다(이미 본 화면은 같은 시각이라 다시 하지 않는다 — 늦게 들어온 화면은 지금 값을 따른다).
            // 내 값이 이미 false여도 보낸다 — 지난 판 값을 못 받은 오너(꺼진 채 들어와 첫 동기화를 놓침)면 다른 화면에 true가 남아 시간 대사가 모두 빠졌다
            if (TargetHealth != null && Networking.IsOwner(TargetHealth.gameObject))
            {
                if (!Networking.IsOwner(gameObject)) { Networking.SetOwner(Networking.LocalPlayer, gameObject); }
                _lsOn = false;
                RequestSerialization();
            }
            // 등장 대사는 페이즈가 AWACS 재부팅 뒤에 부른다(_SaySpawnLine)
        }

        /// 등장 대사(페이즈 연출이 AWACS 재부팅 줄 바로 뒤에 — 같은 줄에 차례로).
        public void _SaySpawnLine() { SayStory(LineSpawn, ClipSpawn); SayStory(LineSpawn2, ClipSpawn2); }   // 같은 줄에 차례로(둘째 줄은 첫 줄이 끝난 뒤)

        /// 마지막 발악 시각(서버 ms — 동기화).
        public int GetLastStandMs() { return _lsMs; }

        /// 시간 대사 k번째(last = 발악 뒤 목록) — 페이즈 연출이 서버 시각으로 부른다. 우선 대사(사용자 2026-12-04 — 밀려도 버리지 않고 차례로;
        /// 예전엔 잡담 급 + 다른 스칼렛1 대사 8초 안이면 건너뛰어 자주 사라졌다). 발악 · 격추 때 밀린 것은 모두 버린다(DropQueuedAll).
        public void SayTimed(bool last, int k)
        {
            if (!_wasAlive) { return; }
            string[] lines = last ? LineTimedLast : LineTimed;
            AudioClip[] clips = last ? ClipTimedLast : ClipTimed;
            if (lines == null || k < 0 || k >= lines.Length) { return; }
            SayStory(lines[k], clips != null && k < clips.Length ? clips[k] : null);
        }

        private void OnDown()
        {
            if (Chatter != null) { Chatter.DropQueuedAll(AceName); }   // 우선 대사로 밀린 시간 대사까지
            SayNow(LineDown, ClipDown);
            EndSnipe();
            ReleaseFlight();
            _vlsState = 0;
            SetCharge(false);
            StopSmoke(false);
        }

        // ───────────── 오너: 저격 · VLS ─────────────

        private void OwnerTick()
        {
            if (AI.Flight == null) { return; }
            OwnerVls();
            if (_snp != 0) { SnipeTick(); return; }
            Vector3 np;
            if (NearestPlayer(out np) > RailRange * 1.4f) { return; }   // 교전 전엔 AI 평소 비행(추적)
            if (_snpNext < 0f) { _snpNext = Time.time + SnipeFirstDelay; }
            if (Time.time >= _snpNext) { BeginSnipe(); return; }
            _tailCheck -= Time.deltaTime;
            if (_tailCheck <= 0f && Time.time - _snpEnd >= SnipeTailCooldown)
            {
                _tailCheck = 0.25f;
                if (TailThreat()) { BeginSnipe(); }
            }
        }

        private void BeginSnipe()
        {
            Vector3 center;
            Vector3 away = PlayerCenter(out center) ? AI.transform.position - center : AI.transform.forward;
            away.y = 0f;
            if (away.sqrMagnitude < 1f) { away = AI.transform.forward; away.y = 0f; }
            if (away.sqrMagnitude < 0.000001f) { away = Vector3.forward; }
            _snpDir = away.normalized;
            _snp = 1;
            _snpStart = Time.time;
            _snpTarget = -1;
            _flying = true;
            AI.SteerOverride = true;
            AI.OverrideDirection = EscapeDirection();
            AI.OverrideSpeed = AI.Flight.MaxSpeed * SnipeBoost;
            AI.Flight.SpeedBoost = SnipeBoost;
            AI.Flight.AccelBoost = SnipeAccelBoost;
            SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetSnipeCall));
        }

        public void NetSnipeCall()
        {
            if (!_wasAlive || !FromAiOwner()) { return; }
            _snipeCalls++;
            // 두 번째 조준부터 한 번(첫 사격이 빗나간 뒤 — "I don't miss twice"). 방금 다른 대사가 나왔으면 다음 조준으로 미룬다(VLS 대사와 겹쳐 버려졌다 — ClientSim 2026-12-04)
            if (_snipeCalls >= 2 && !_saidSnipe && OneShotReady()) { _saidSnipe = true; Say(LineSnipe, ClipSnipe); }
        }

        private Vector3 EscapeDirection()
        {
            Vector3 dir = _snpDir;
            // 고도 상한 가까이면 더 오르지 않는다
            float climb = AI.transform.position.y >= AI.Flight.MaxAltitude - 500f ? 0f : SnipeClimbAngle;
            return (dir + Vector3.up * Mathf.Tan(climb * Mathf.Deg2Rad)).normalized;
        }

        private void SnipeTick()
        {
            float t = Time.time - _snpStart;
            if (_snp == 1)
            {
                AI.OverrideDirection = EscapeDirection();
                Vector3 np;
                if (NearestPlayer(out np) >= SnipeDistance || t >= SnipeEscapeMaxTime)
                {
                    _snp = 2;
                    _snpStart = Time.time;
                    AI.Flight.SpeedBoost = 1f;
                    AI.Flight.AccelBoost = SnipeAccelBoost;
                    AI.Flight.TurnBoost = SnipeTurnBoost;
                    AI.OverrideSpeed = AI.Flight.CruiseSpeed;
                }
                return;
            }
            GameObject[] tg = Targets();
            int idx = SnipeTarget(tg);
            if (idx < 0) { EndSnipe(); return; }
            Vector3 me = AI.transform.position;
            Vector3 tp = tg[idx].transform.position;
            if (_snp == 2)
            {
                Vector3 to = tp - me;
                AI.OverrideDirection = to;
                if (Vector3.Angle(AI.transform.forward, to) <= 10f || t >= SnipeTurnMaxTime)
                {
                    _snp = 3;
                    _snpStart = Time.time;
                    AI.Flight.TurnBoost = 1f;
                    AI.Flight.AccelBoost = 1f;
                    AI.OverrideSpeed = AI.Flight.MaxSpeed;
                    _snpAmmo = AI.MissileLauncher != null ? AI.MissileLauncher.GetAmmo() : 0;
                    _snpPrev = tp;
                    _snpVel = Vector3.zero;
                }
                return;
            }
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            _snpVel = Vector3.Lerp(_snpVel, (tp - _snpPrev) / dt, 0.3f);
            _snpPrev = tp;
            float dist = Vector3.Distance(me, tp);
            AI.OverrideDirection = tp + _snpVel * (dist / Mathf.Max(RailSlugSpeed, 1f)) - me;
            bool fired = AI.MissileLauncher != null && AI.MissileLauncher.GetAmmo() < _snpAmmo;
            if (fired || t >= SnipeHoldTime || dist <= SnipeAbortDistance) { EndSnipe(); }
        }

        private int SnipeTarget(GameObject[] t)
        {
            if (t == null) { return -1; }
            if (_snpTarget >= 0 && _snpTarget < t.Length && IsPlayerTarget(t, _snpTarget)) { return _snpTarget; }
            int ai = AI.GetNetTargetIdx();
            if (ai >= 0 && ai < t.Length && IsPlayerTarget(t, ai)) { _snpTarget = ai; return ai; }
            Vector3 me = AI.transform.position;
            float best = 1e18f;
            int bi = -1;
            for (int i = 0; i < t.Length; i++)
            {
                if (!IsPlayerTarget(t, i)) { continue; }
                float d = (t[i].transform.position - me).sqrMagnitude;
                if (d < best) { best = d; bi = i; }
            }
            _snpTarget = bi;
            return bi;
        }

        private void EndSnipe()
        {
            if (_snp != 0)
            {
                _snpNext = Time.time + SnipeInterval;
                _snpEnd = Time.time;
            }
            _snp = 0;
            _snpTarget = -1;
            if (AI == null) { return; }
            if (_flying) { ReleaseFlight(); }
            if (AI.Flight != null)
            {
                AI.Flight.SpeedBoost = 1f;
                AI.Flight.AccelBoost = 1f;
                AI.Flight.TurnBoost = 1f;
            }
        }

        private void ReleaseFlight()
        {
            _flying = false;
            if (AI != null) { AI.SteerOverride = false; }
        }

        /// VLS 연사(오너): 경보 VlsWarnTime 뒤 VlsTotal발을 고른 플레이어에게 나눠 쏜다(AllotVls). 저격 조준 중엔 미룬다.
        /// 상태 0 대기 · 1 경보 · 2 순차 발사(쓰는 런처 j번째를 j × VlsShotGap 뒤에 시작 — 런처마다 연사 간격 VlsShotGap × 쓰는 런처 수를 이벤트에 싣는다).
        private void OwnerVls()
        {
            if (VlsLaunchers == null || VlsLaunchers.Length == 0 || VlsLaunchers[0] == null) { return; }
            if (_vlsState == 0)
            {
                if (Time.time < _vlsNext || _snp == 3) { return; }
                _vlsNext = Time.time + 2f;   // 쏠 대상이 없으면 2초 뒤 다시 본다
                if (!VlsLaunchers[0].CanFire()) { return; }
                PickVlsTargets();
                if (_vlsCount == 0) { return; }
                _vlsState = 1;
                _vlsFireAt = Time.time + VlsWarnTime;
                _vlsWarnTimer = 0f;
                SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetVlsCall));
            }
            if (_vlsState == 1)
            {
                _vlsWarnTimer -= Time.deltaTime;
                if (_vlsWarnTimer <= 0f)
                {
                    _vlsWarnTimer = 0.5f;
                    for (int k = 0; k < _vlsCount; k++) { if (VlsLaunchers[k] != null) { VlsLaunchers[k].WarnTarget(_vlsTargets[k]); } }
                }
                if (Time.time < _vlsFireAt) { return; }
                AllotVls();
                _vlsState = 2;
                _vlsFireT0 = Time.time;
                _vlsFired = 0;
            }
            if (_vlsState != 2) { return; }
            int used = 0;
            for (int k = 0; k < VlsLaunchers.Length; k++) { if (VlsLaunchers[k] != null && _vlsLaunchTarget[k] >= 0 && _vlsLaunchShots[k] > 0) { used++; } }
            float gap = Mathf.Max(VlsShotGap, 0.02f);
            float elapsed = Time.time - _vlsFireT0;
            int j = 0;
            for (int k = 0; k < VlsLaunchers.Length; k++)
            {
                ACO_MissileLauncher l = VlsLaunchers[k];
                if (l == null || _vlsLaunchTarget[k] < 0 || _vlsLaunchShots[k] <= 0) { continue; }
                if (j >= _vlsFired && elapsed >= j * gap)
                {
                    l.ResetAmmo();   // 지난 회차에 남은 탄 수와 관계없이 이번 몫을 다 쏘게(발 수 · 간격은 이벤트에 실려 모든 화면이 같다)
                    l.FireBurstGap(_vlsLaunchTarget[k], _vlsLaunchShots[k], gap * used);
                    _vlsFired = j + 1;
                }
                j++;
            }
            if (_vlsFired < used) { return; }
            _vlsState = 0;
            _vlsNext = Time.time + VlsInterval;
        }

        public void NetVlsCall() { if (_wasAlive && !_saidVls && FromAiOwner() && OneShotReady()) { _saidVls = true; Say(LineVls, ClipVls); } }

        /// 출격마다 한 번인 대사(조준 · VLS)를 지금 해도 되나: 등장 대사 구간이 지났고 다른 스칼렛1 대사가 OneShotLineGap초 안에 없었다.
        /// 네트워크 이벤트가 이 기체 AI 오너가 보낸 것인가(아무나 부르면 대사가 나오고 조준 횟수가 늘었다 — 리뷰 2026-12-04).
        private bool FromAiOwner() { return !NetworkCalling.InNetworkCall || Networking.IsOwner(NetworkCalling.CallingPlayer, AI.gameObject); }

        private bool OneShotReady() { return Time.time - _aliveSince >= IntroQuietTime && Time.time - _lastLineAt >= OneShotLineGap; }

        /// VlsTotal을 고른 _vlsCount명에게 똑같이 나누고(나머지는 가까운 사람부터 +1), 한 사람 몫을 탄창 크기로 나눠 런처 수를 정한 뒤
        /// 그 런처들에 고르게 나눈다. 런처가 모자라면 가까운 사람부터 런처를 주고 못 받은 몫은 버린다(런처 4 · 탄창 8 · 24발이면 1~4명 모두 딱 맞는다).
        private void AllotVls()
        {
            int nl = VlsLaunchers.Length;
            for (int k = 0; k < nl; k++) { _vlsLaunchTarget[k] = -1; _vlsLaunchShots[k] = 0; }
            if (_vlsCount <= 0) { return; }
            int total = Mathf.Max(VlsTotal, _vlsCount);
            int per = total / _vlsCount;
            int extra = total % _vlsCount;
            int next = 0;
            for (int i = 0; i < _vlsCount && next < nl; i++)
            {
                int shots = per + (i < extra ? 1 : 0);
                ACO_MissileLauncher first = VlsLaunchers[next];
                int cap = first != null ? Mathf.Max(first.NumMissiles, 1) : 1;
                int need = Mathf.Clamp((shots + cap - 1) / cap, 1, nl - next);
                // 뒤 사람 몫의 런처를 남긴다(사람마다 적어도 하나)
                need = Mathf.Min(need, Mathf.Max(nl - next - (_vlsCount - 1 - i), 1));
                int each = shots / need;
                int left = shots % need;
                for (int j = 0; j < need; j++)
                {
                    _vlsLaunchTarget[next] = _vlsTargets[i];
                    _vlsLaunchShots[next] = Mathf.Min(each + (j < left ? 1 : 0), cap);
                    next++;
                }
            }
        }

        private void PickVlsTargets()
        {
            _vlsCount = 0;
            GameObject[] t = Targets();
            if (t == null) { return; }
            Vector3 me = AI.transform.position;
            float r2 = VlsRange * VlsRange;
            int max = Mathf.Min(Mathf.Min(Mathf.Max(VlsMaxTargets, 1), _vlsTargets.Length), VlsLaunchers.Length);
            for (int pass = 0; pass < max; pass++)
            {
                float best = r2;
                int bi = -1;
                for (int i = 0; i < t.Length; i++)
                {
                    if (!IsPlayerTarget(t, i)) { continue; }
                    bool used = false;
                    for (int k = 0; k < _vlsCount; k++) { if (_vlsTargets[k] == i) { used = true; break; } }
                    if (used) { continue; }
                    float d = (t[i].transform.position - me).sqrMagnitude;
                    if (d <= best) { best = d; bi = i; }
                }
                if (bi < 0) { break; }
                _vlsTargets[_vlsCount] = bi;
                _vlsCount++;
            }
        }

        // ───────────── 마지막 발악 ─────────────

        /// 체력 오너: 처음으로 LastStandAt 이하(0 초과) — 체력을 채우고 동기화 값을 쓴다.
        private void CheckLastStand()
        {
            if (_lsOn || TargetHealth.FullHealth <= 0f) { return; }
            float hp = TargetHealth.Health;
            if (hp <= 0f || hp > TargetHealth.FullHealth * LastStandAt) { return; }
            // 등장 5초 안에 피해 기록 없이 내려온 체력 = 꺼져 있던 동안 밀린 지난 미션 값(6-401과 같은 뿌리 — 그쪽은 0만 막는다) → 발악 대신 다시 채운다(출격당 한 번)
            if (!_staleHpRefilled && TargetHealth.LastHitDamage <= 0f && Time.time - _aliveSince < STALE_HP_WINDOW)
            {
                _staleHpRefilled = true;
                Debug.Log("[ACO_SYNC] SCARLET 1 등장 직후 피해 없이 체력 " + Mathf.RoundToInt(hp) + "/" + Mathf.RoundToInt(TargetHealth.FullHealth) + "(지난 미션 값) — 발악 대신 다시 채움");
                TargetHealth.Health = TargetHealth.FullHealth;
                TargetHealth.SendNetworkUpdate();
                return;
            }
            TargetHealth.Health = TargetHealth.FullHealth;
            TargetHealth.SendNetworkUpdate();
            if (!Networking.IsOwner(gameObject)) { Networking.SetOwner(Networking.LocalPlayer, gameObject); }
            _lsOn = true;
            _lsMs = Networking.GetServerTimeInMilliseconds();
            StartVolley();   // 발악 순간 첫 회차(조건 없이) — 직렬화 요청도 여기서
            ApplyLastStand();
            Debug.Log("[ACO_SYNC] SCARLET 1 마지막 발악: 체력 가득, 화구 회차 " + _fbSeq);
        }

        public override void OnDeserialization()
        {
            if (_lsOn && _lsMs != _lsAppliedMs && _wasAlive) { ApplyLastStand(); }
            if (_fbSeq != _fbAppliedSeq) { ApplyVolley(); }
        }

        /// 이 behaviour 오너(발악 뒤): FireballInterval마다 꼬리 쪽에 플레이어가 있으면 한 회차. 저격 조준 중엔 쉰다.
        private void OwnerFireballs()
        {
            if (_fbNextVolley < 0f) { _fbNextVolley = Time.time + FireballInterval; }   // 오너가 바뀌었거나 새로 셈
            if (Time.time < _fbNextVolley) { return; }
            if (_snp == 3 || !TailThreatIn(FireballTailRange, FireballTailAngle)) { _fbNextVolley = Time.time + 1f; return; }
            StartVolley();
        }

        /// 오너: 새 회차 값을 쓰고 보낸 뒤 내 화면에도 그린다.
        private void StartVolley()
        {
            if (!Networking.IsOwner(gameObject)) { Networking.SetOwner(Networking.LocalPlayer, gameObject); }
            _fbSeq = _fbSeq >= 1000000000 ? 1 : _fbSeq + 1;
            _fbMs = Networking.GetServerTimeInMilliseconds();
            _fbSeed = Random.Range(1, 1000000);
            _fbPos = AI.transform.position;
            _fbRot = AI.transform.rotation;
            _fbNextVolley = Time.time + FireballInterval;
            RequestSerialization();
            ApplyVolley();
        }

        private int FireballSets()
        {
            int ns = Fireballs != null ? Fireballs.Length : 0;
            return Mathf.Max(ns / Mathf.Max(FireballCount, 1), 1);
        }

        private float VolleyLength() { return FireballGap * FireballCount + FireballDistMax / Mathf.Max(FireballSpeed, 1f) + FireballTime + FireballFade; }

        /// 모든 화면: 연기 · 대사 · 화구(지난 시간만큼 건너뛴다 — 늦게 들어온 화면).
        private void ApplyLastStand()
        {
            _lsAppliedMs = _lsMs;
            float late = (Networking.GetServerTimeInMilliseconds() - _lsMs) / 1000f;
            if (Smoke != null) { Smoke.Play(); }
            if (late < 4f)
            {
                if (Chatter != null) { Chatter.DropQueuedAll(AceName); }   // 밀린 발악 전 시간 대사가 발악 대사 뒤에 나오지 않게
                SayNow(LineLastStand, ClipLastStand);
            }
        }

        /// 모든 화면: 동기화된 회차(_fbSeq)를 그 번호의 조에 그린다(지난 시간만큼 건너뛴다 — 늦게 들어왔거나 끝난 회차는 그리지 않는다).
        private void ApplyVolley()
        {
            _fbAppliedSeq = _fbSeq;
            if (_fbSeq <= 0 || _fbSetMs == null) { return; }
            float late = (Networking.GetServerTimeInMilliseconds() - _fbMs) / 1000f;
            if (late >= VolleyLength()) { return; }
            int sets = Mathf.Min(FireballSets(), _fbSetMs.Length);
            int set = _fbSeq % sets;
            int nPer = Mathf.Max(FireballCount, 1);
            int baseIdx = set * nPer;
            for (int i = 0; i < nPer; i++)
            {
                int k = baseIdx + i;
                if (k >= _fbDir.Length) { break; }
                float yaw = (Hash01(_fbSeed, i, 1) * 2f - 1f) * FireballConeAngle;
                float pitch = (Hash01(_fbSeed, i, 2) * 2f - 1f) * FireballConeAngle;
                Vector3 dir = _fbRot * (Quaternion.Euler(pitch, 180f + yaw, 0f) * Vector3.forward);
                float dist = Mathf.Lerp(FireballDistMin, FireballDistMax, Hash01(_fbSeed, i, 3));
                // 땅 · 바다에 닿으면 거기서 멈춘다(위로 조금 띄운다)
                RaycastHit hit;
                if (Physics.Raycast(_fbPos, dir, out hit, dist, GroundLayers.value, QueryTriggerInteraction.Ignore)) { dist = Mathf.Max(hit.distance - FireballFlyRadius, 0f); }
                _fbDir[k] = dir;
                _fbDist[k] = dist;
                if (_fbShown[k] && Fireballs[k] != null) { Fireballs[k].gameObject.SetActive(false); }   // 같은 조의 지난 회차가 남아 있었다
                _fbShown[k] = false;
                _fbNextFire[k] = 0f;
            }
            _fbSetMs[set] = _fbMs;
            _fbSetPos[set] = _fbPos;
            _fbSetActive[set] = true;
            _fbActive = true;
            if (FireballSound != null && FireballSound.clip != null) { FireballSound.transform.position = _fbPos; FireballSound.Play(); }
        }

        private void UpdateFireballs()
        {
            int now = Networking.GetServerTimeInMilliseconds();
            int n = Mathf.Min(_fbDir.Length, Fireballs != null ? Fireballs.Length : 0);
            int nPer = Mathf.Max(FireballCount, 1);
            int sets = Mathf.Min(FireballSets(), _fbSetMs.Length);
            bool anySet = false;
            for (int set = 0; set < sets; set++)
            {
                if (!_fbSetActive[set]) { continue; }
                float t = (now - _fbSetMs[set]) / 1000f;
                Vector3 origin = _fbSetPos[set];
                bool any = false;
                for (int j = 0; j < nPer; j++)
                {
                    int i = set * nPer + j;
                    if (i >= n) { break; }
                    if (UpdateFireball(i, j, t, origin)) { any = true; }
                }
                if (any) { anySet = true; }
                else { _fbSetActive[set] = false; }
            }
            if (!anySet) { EndFireballs(); }
        }

        /// 화구 하나(껍질 i, 회차 안 순서 j, 회차 시작 뒤 t초). 아직 남아 있으면 true.
        private bool UpdateFireball(int i, int j, float t, Vector3 origin)
        {
            bool any = false;
            {
                Transform s = Fireballs[i];
                if (s == null) { return false; }
                float age = t - j * FireballGap;
                float travel = _fbDist[i] / Mathf.Max(FireballSpeed, 1f);
                float end = travel + FireballTime + FireballFade;
                if (age < 0f) { return true; }
                if (age >= end)
                {
                    if (_fbShown[i]) { _fbShown[i] = false; s.gameObject.SetActive(false); }
                    return false;
                }
                any = true;
                Vector3 pos = origin + _fbDir[i] * Mathf.Min(age * FireballSpeed, _fbDist[i]);
                float radius;
                float fade = 1f;
                bool hurts = true;
                if (age < travel) { radius = FireballFlyRadius; }
                else
                {
                    float stop = age - travel;
                    float g = Mathf.Clamp01(stop / Mathf.Max(FireballGrowTime, 0.01f));
                    g = 1f - (1f - g) * (1f - g);
                    radius = Mathf.Lerp(FireballFlyRadius, FireballRadius, g);
                    if (stop > FireballTime)
                    {
                        hurts = false;
                        fade = Mathf.Clamp01(1f - (stop - FireballTime) / Mathf.Max(FireballFade, 0.01f));
                    }
                }
                if (!_fbShown[i]) { _fbShown[i] = true; s.gameObject.SetActive(true); }
                s.SetPositionAndRotation(pos, Quaternion.identity);
                s.localScale = Vector3.one * (radius / Mathf.Max(ShellMeshRadius, 0.001f));
                Material m = i < _fbMats.Length ? _fbMats[i] : null;
                if (m != null) { m.SetFloat("_Fade", fade); }
                if (FireParticle != null && hurts && Time.time >= _fbNextFire[i])
                {
                    _fbNextFire[i] = Time.time + 0.25f;
                    var emit = new ParticleSystem.EmitParams();
                    emit.position = pos + Random.insideUnitSphere * (radius * 0.35f);
                    emit.applyShapeToPosition = false;
                    emit.startSize = radius * 1.1f;
                    emit.startLifetime = Random.Range(0.6f, 1f);
                    FireParticle.Emit(emit, 1);
                }
                if (hurts) { HurtIfInside(pos, radius); }
            }
            return any;
        }

        private void EndFireballs()
        {
            _fbActive = false;
            if (_fbSetActive != null) { for (int k = 0; k < _fbSetActive.Length; k++) { _fbSetActive[k] = false; } }
            if (Fireballs == null) { return; }
            for (int i = 0; i < Fireballs.Length; i++)
            {
                if (Fireballs[i] != null) { Fireballs[i].gameObject.SetActive(false); }
                if (_fbShown != null && i < _fbShown.Length) { _fbShown[i] = false; }
            }
        }

        private void HurtIfInside(Vector3 point, float radius)
        {
            if (Time.time < _nextFbHit || Contacts == null || Contacts.LocalVehicle == null) { return; }
            SaccEntity e = Contacts.LocalVehicle;
            if (e.dead || !e.Piloting) { return; }   // 승객 화면은 판정하지 않는다(2인승 두 배 피해 방지)
            if ((e.transform.position - point).sqrMagnitude > radius * radius) { return; }
            _nextFbHit = Time.time + FireballTick;
            e.WeaponDamageVehicle(FireballDamage, gameObject, 0);
        }

        private void StopSmoke(bool clear)
        {
            if (Smoke == null) { return; }
            Smoke.Stop(true, clear ? ParticleSystemStopBehavior.StopEmittingAndClear : ParticleSystemStopBehavior.StopEmitting);
        }

        /// 0~1 해시(모든 화면이 같은 씨앗으로 같은 값).
        private float Hash01(int seed, int i, int k)
        {
            float v = Mathf.Sin(seed * 0.0137f + i * 78.233f + k * 37.719f) * 43758.5453f;
            return v - Mathf.Floor(v);
        }

        // ───────────── 레일건 조준 · 충전 (모든 화면) ─────────────

        private void UpdateAim()
        {
            GameObject[] t = Targets();
            if (t == null || Muzzle == null) { SetCharge(false); return; }
            Vector3 from = Muzzle.position;
            Vector3 fwd = AI.transform.forward;
            float r2 = RailRange * RailRange;
            float warnAngle = Mathf.Max(WarnAngle, AI.MissileFireConeAngle);
            SaccEntity mine = Contacts != null ? Contacts.LocalVehicle : null;
            int aimed = -1;
            bool me = false;
            for (int i = 0; i < t.Length; i++)
            {
                if (!IsPlayerTarget(t, i)) { continue; }
                Vector3 d = t[i].transform.position - from;
                if (d.sqrMagnitude > r2 || Vector3.Angle(fwd, d) > warnAngle) { continue; }
                bool mineHit = mine != null && t[i].transform.IsChildOf(mine.transform);
                if (aimed < 0 || mineHit) { aimed = i; me = mineHit; }
                if (me) { break; }
            }
            int burst = AI.MissileLauncher != null ? AI.MissileLauncher.GetPendingBurstIndex() : 0;
            if (aimed < 0)
            {
                _aimIdx = -1;
                if (burst == 0) { Muzzle.localRotation = Quaternion.identity; }
                SetCharge(burst > 0);
                return;
            }
            Vector3 tp = t[aimed].transform.position;
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            if (aimed != _aimIdx) { _aimIdx = aimed; _aimVel = Vector3.zero; }
            else { _aimVel = Vector3.Lerp(_aimVel, (tp - _aimPrev) / dt, 0.3f); }
            _aimPrev = tp;
            float flight = Vector3.Distance(from, tp) / Mathf.Max(RailSlugSpeed, 1f);
            Vector3 lead = tp + _aimVel * (flight + burst * BurstLeadStep);
            Vector3 aimDir = (lead - from).normalized;
            if (burst > 0)
            {
                if (_jitterFor != burst)
                {
                    _jitterFor = burst;
                    Vector2 r = Random.insideUnitCircle * (BurstJitter * Mathf.Deg2Rad);
                    _jitter = new Vector3(r.x, r.y, 0f);
                }
                Vector3 side = Vector3.Cross(Vector3.up, aimDir);
                side = side.sqrMagnitude > 0.000001f ? side.normalized : AI.transform.right;
                Vector3 up = Vector3.Cross(aimDir, side);
                aimDir = (aimDir + side * _jitter.x + up * _jitter.y).normalized;
            }
            else { _jitterFor = -1; }
            Vector3 dir = Vector3.RotateTowards(fwd, aimDir, GimbalAngle * Mathf.Deg2Rad, 0f);
            Muzzle.rotation = Quaternion.LookRotation(dir, AI.transform.up);
            SetCharge(true);
            if (me && Voice != null) { Voice.Warn(ACO_VoiceWarning.W_RAILGUN); }
        }

        private void SetCharge(bool on)
        {
            if (_chargeOn == on) { return; }
            _chargeOn = on;
            if (ChargeFx != null)
            {
                if (on) { ChargeFx.Play(); }
                else { ChargeFx.Stop(true, ParticleSystemStopBehavior.StopEmitting); }
            }
            if (ChargeSound != null && ChargeSound.clip != null)
            {
                if (on) { ChargeSound.Play(); }
                else { ChargeSound.Stop(); }
            }
        }

        // ───────────── 레일건 궤적 (모든 화면) ─────────────

        /// 런처가 한 발 쏠 때마다(모든 화면 — ShotListener). 빈 칸(없으면 가장 오래된 칸)에 빛줄기를 잇는다.
        public void _OnLauncherShot()
        {
            if (!_started) { Start(); }
            ACO_MissileLauncher l = AI != null ? AI.MissileLauncher : null;
            if (l == null || l.LastShot == null || Beams == null || Beams.Length == 0) { return; }
            int slot = -1;
            float oldest = 1e9f;
            int oldestIdx = 0;
            for (int i = 0; i < Beams.Length; i++)
            {
                if (_bmState[i] == 0) { slot = i; break; }
                if (_bmT0[i] < oldest) { oldest = _bmT0[i]; oldestIdx = i; }
            }
            if (slot < 0) { slot = oldestIdx; }
            _bmState[slot] = 1;
            _bmShot[slot] = l.LastShot.transform;
            _bmFrom[slot] = l.LastShotFrom;
            _bmTo[slot] = l.LastShotFrom;
            _bmT0[slot] = Time.time;
            LineRenderer b = Beams[slot];
            if (b != null)
            {
                b.widthMultiplier = BeamWidth;
                b.SetPosition(0, _bmFrom[slot]);
                b.SetPosition(1, _bmTo[slot]);
                b.enabled = true;
            }
        }

        private void UpdateBeams()
        {
            if (Beams == null || _bmState == null) { return; }
            for (int i = 0; i < Beams.Length; i++)
            {
                int st = _bmState[i];
                if (st == 0) { continue; }
                LineRenderer b = Beams[i];
                if (st == 1)
                {
                    Transform shot = _bmShot[i];
                    float age = Time.time - _bmT0[i];
                    bool stop = shot == null || !shot.gameObject.activeInHierarchy || age >= BeamMaxTravel;
                    if (!stop)
                    {
                        Vector3 p = shot.position;
                        // 풀로 돌아가며 쏜 자리 쪽으로 튀었거나(MoveBackToPool) 멈췄으면(터짐) 지난 자리에서 끝
                        float dNow = (p - _bmFrom[i]).sqrMagnitude;
                        float dLast = (_bmTo[i] - _bmFrom[i]).sqrMagnitude;
                        if (age > 0.05f && dNow <= dLast + 0.25f) { stop = true; }
                        else { _bmTo[i] = p; }
                    }
                    if (stop)
                    {
                        _bmState[i] = 2;
                        _bmT0[i] = Time.time;
                        _bmShot[i] = null;
                    }
                    if (b != null) { b.SetPosition(0, _bmFrom[i]); b.SetPosition(1, _bmTo[i]); }
                    HitBeam(_bmFrom[i], _bmTo[i]);
                    continue;
                }
                float k = (Time.time - _bmT0[i]) / Mathf.Max(BeamLinger, 0.01f);
                if (k >= 1f)
                {
                    _bmState[i] = 0;
                    if (b != null) { b.enabled = false; }
                    continue;
                }
                if (b != null) { b.widthMultiplier = BeamWidth * (1f - k) * (1f - k * 0.5f); }
                if (k < 0.85f) { HitBeam(_bmFrom[i], _bmTo[i]); }
            }
        }

        private void ClearBeams()
        {
            if (Beams == null || _bmState == null) { return; }
            for (int i = 0; i < Beams.Length; i++)
            {
                _bmState[i] = 0;
                _bmShot[i] = null;
                if (Beams[i] != null) { Beams[i].enabled = false; }
            }
        }

        /// 내 기체가 빛줄기(a → b) BeamRadius 안이면 피해(맞는 사람 화면 — 레이저 타워와 같다).
        private void HitBeam(Vector3 a, Vector3 b)
        {
            if (Time.time < _nextBeamHit || Contacts == null || Contacts.LocalVehicle == null) { return; }
            SaccEntity e = Contacts.LocalVehicle;
            if (e.dead || !e.Piloting) { return; }
            Vector3 p = e.transform.position;
            Vector3 ab = b - a;
            float len2 = ab.sqrMagnitude;
            if (len2 < 1f) { return; }
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / len2);
            if ((a + ab * t - p).sqrMagnitude > BeamRadius * BeamRadius) { return; }
            _nextBeamHit = Time.time + BeamTick;
            e.WeaponDamageVehicle(BeamDps * BeamTick, gameObject, 0);
        }

        // ───────────── 도우미 ─────────────

        private bool TailThreat() { return TailThreatIn(TailThreatDistance, 60f); }

        /// 꼬리 쪽(뒤 ±angle°, range m 안)에 플레이어 기체가 있나.
        private bool TailThreatIn(float range, float angle)
        {
            GameObject[] t = Targets();
            if (t == null) { return false; }
            Vector3 me = AI.transform.position;
            Vector3 back = -AI.transform.forward;
            float r2 = range * range;
            for (int i = 0; i < t.Length; i++)
            {
                if (!IsPlayerTarget(t, i)) { continue; }
                Vector3 d = t[i].transform.position - me;
                if (d.sqrMagnitude <= r2 && Vector3.Angle(back, d) <= angle) { return true; }
            }
            return false;
        }

        private bool PlayerCenter(out Vector3 center)
        {
            center = Vector3.zero;
            GameObject[] t = Targets();
            if (t == null) { return false; }
            int n = 0;
            for (int i = 0; i < t.Length; i++)
            {
                if (!IsPlayerTarget(t, i)) { continue; }
                center += t[i].transform.position;
                n++;
            }
            if (n == 0) { return false; }
            center /= n;
            return true;
        }

        private float NearestPlayer(out Vector3 pos)
        {
            pos = Vector3.zero;
            GameObject[] t = Targets();
            float best = 1e9f;
            if (t == null || AI == null) { return best; }
            Vector3 me = AI.transform.position;
            for (int i = 0; i < t.Length; i++)
            {
                if (!IsPlayerTarget(t, i)) { continue; }
                float d = Vector3.Distance(t[i].transform.position, me);
                if (d < best) { best = d; pos = t[i].transform.position; }
            }
            return best;
        }

        private bool IsPlayerTarget(GameObject[] t, int i)
        {
            return t[i] && t[i].activeInHierarchy && ((1 << t[i].layer) & AI.TargetLayers.value) != 0;
        }

        private GameObject[] Targets() { return AI != null && AI.EntityControl != null ? AI.EntityControl.AAMTargets : null; }

        public override void OnFlare()
        {
            if (!_wasAlive || Time.time < _nextFlareLine) { return; }
            _nextFlareLine = Time.time + FlareLineCooldown;
            Say(LineFlare, ClipFlare);
        }

        private void Say(string text, AudioClip clip)
        {
            if (Chatter == null || string.IsNullOrEmpty(text)) { return; }
            _lastLineAt = Time.time;
            Chatter.SayAce(AceName, SpeakerColor, text, clip, VoiceQueueDelay, ACO_Chatter.CH_ENEMY);
        }

        private void SayStory(string text, AudioClip clip)
        {
            if (Chatter == null || string.IsNullOrEmpty(text)) { return; }
            _lastLineAt = Time.time;
            Chatter.SayVoice(AceName, SpeakerColor, text, clip, VoiceQueueDelay, ACO_Chatter.CH_ENEMY);
        }

        private void SayNow(string text, AudioClip clip)
        {
            if (Chatter == null || string.IsNullOrEmpty(text)) { return; }
            _lastLineAt = Time.time;
            Chatter.SayAceNow(AceName, SpeakerColor, text, clip, ACO_Chatter.CH_ENEMY);
        }
    }
}
