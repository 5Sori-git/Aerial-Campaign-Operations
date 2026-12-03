using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using SaccFlightAndVehicles;

namespace ACO
{
    /// IFF 위장 에이스 편대 8294SQ 페이즈(공중 보스, 3 · 4번째 — 6-382). 생성기 풀의 8294SQ(NPC_8294) 8기가 편대로 나타난다(모두 목표 태그).
    ///  1) 위장: 아군 증원인 척 플레이어 쪽으로 다가온다. HUD · 레이더 · 작전판엔 아군, 락온 마커 꺼짐, 피해 무효, 사격 안 함(기체 쪽 ACO_Ace8294).
    ///     배너 · BGM도 평소 페이즈(DisguiseName — 보스 곡 아님). 진행 글자 "-".
    ///  2) 공개: 8기 중 하나라도 날고 있는 플레이어 기체와 RevealDistance(= 8294SQ 미사일 사거리 MissileMaxRange) 안에 들어오면, 또는 배치 뒤 RevealTimeout초 —
    ///     모두 동시에(동기화) 정체를 드러낸다: 적 마커 · 락온 · 피해 · 교전 · ECM(기체마다 적 재머). 배너를 빨갛게 다시, 보스 곡.
    ///     AWACS 통신 두절: 편대가 하나라도 살아 있는 동안 관제(CH_CONTROL) 대사를 버린다(ACO_Chatter.Blackout — 공개 순간 잡음 자막 LinkLostText).
    ///  3) 성공: 8기 모두 격추 — 두절이 풀리고 성공 대사(SuccessText — AWACS 복구). 이 페이즈만의 실패 조건은 없다(미션 제한 시간만).
    ///
    /// 자체 동기화(Manual): 도장 · 공개 여부 · 배치 시각 · 공개 시각. 판정은 관리자 오너만(Tick). 위장 · 두절은 모든 화면이 동기화 값으로 정한다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class ACO_Phase8294 : ACO_PhaseBoss
    {
        /// 보스 칭호 · 기록 ID(6-341) — 절대 바꾸지 않는다.
        public override string GetAchievementId() { return "8294sq"; }

        [Header("8294SQ")]
        [Tooltip("함께 나오는 8294SQ 수(풀에 있는 만큼)")]
        public int Aces = 8;
        [Tooltip("배치 뒤 이 시간(초)이 지나면 거리와 관계없이 정체를 드러낸다(플레이어가 다가오지 않을 때)")]
        public float RevealTimeout = 120f;
        [Tooltip("공개 거리(m)를 못 읽을 때(편대가 비었을 때)만 쓰는 값 — 평소엔 8294SQ AI의 미사일 사거리(MissileMaxRange)")]
        public float RevealDistanceFallback = 3000f;
        [Tooltip("이 속도(m/s)보다 빨리 움직이는 참가자 기체는 날고 있는 것으로 본다(탑승이 다른 화면에 안 보이는 아바타 대비). 탑승 중이면 언제나")]
        public float FlyingSpeed = 25f;

        [Header("공개 때 매복 편대 (2026-12-02 사용자)")]
        [Tooltip("공개 순간, 8294SQ에 가장 가까운 날고 있는 플레이어 뒤에 나오는 일반 적 편대 수(4기씩 — 페이즈 목표 아님). 0이면 없음")]
        public int AmbushFlights = 1;   // 2 → 1(사용자 2026-12-02)
        [Tooltip("매복 편대 숙련도(0 신병 · 1 베테랑 · 2 에이스)")]
        public int AmbushTier = 1;
        [Tooltip("그 플레이어 뒤 거리(m) — 플레이어 쪽으로 기수를 두고 그 자리로 날아온다")]
        public float AmbushDistance = 3000f;
        [Tooltip("편대끼리 좌우 간격(m)")]
        public float AmbushSpacing = 800f;
        [Tooltip("매복 편대 최소 고도(m) — 플레이어가 낮게 날아도 이보다 위에서 나온다")]
        public float AmbushMinAltitude = 600f;

        [Header("위장 중 글자")]
        public string DisguiseName = "REINFORCEMENTS";
        public string DisguiseDescription = "FRIENDLY FLIGHT INBOUND - HOLD YOUR SECTOR";

        // 상황(대사 표 LineEvent — 인스펙터 ACO_PhaseFortressEditor 이름과 같은 순서, 2026-12-02 다른 보스와 같은 표 형식으로)
        public const int SIT_CHECKIN = 0;   // 배치 직후 합류(아군인 척 — 잡담 급, CheckInKeep초까지)
        public const int SIT_APPROACH = 1;  // A1 위장 중 접근(ApproachDistance 안 — 잡담 급)
        public const int SIT_REVEAL = 2;    // 정체 공개(끊김 자막 바로 뒤 — 보통)
        public const int SIT_TAUNT = 3;     // C1 공개 뒤 TauntDelay초(잡담 급)
        public const int SIT_HALF = 4;      // C4 처음 4기 이하(잡담 급)
        public const int SIT_LAST = 5;      // C5 마지막 한 기(잡담 급)
        public const int SIT_DOWN = 6;      // C6 편대원 격추(에이스 잡담 — DownLineGap 간격)

        [Header("상황별 대사 표 (같은 순서의 배열 — 한 줄 = 대사 하나)")]
        // 위장 대사(합류 · 접근)는 화자 아군(AllyName "8294SQ" · 아군 색 — 공개 뒤는 같은 이름이 적 색 EnemyName/EnemyColor로). 공개되면 밀린 아군 대사는 버린다.
        public int[] LineEvent = new int[] { SIT_CHECKIN, SIT_APPROACH, SIT_REVEAL, SIT_TAUNT, SIT_HALF, SIT_LAST, SIT_DOWN };
        public int[] LineSpeaker = new int[] { SPEAKER_ALLY, SPEAKER_ALLY, SPEAKER_ENEMY, SPEAKER_ENEMY, SPEAKER_ENEMY, SPEAKER_ENEMY, SPEAKER_ENEMY };
        public string[] LineText = new string[] {
            "AWACS, this is 8294 Squadron. We're here to support you. Joining up now.",
            "AWACS, we have the friendlies on radar. Closing in to join.",
            "8294, drop the act. Weapons free.",
            "Two years we flew your colors. You never once asked who we were.",
            "Half the squadron... They're better than the files said.",
            "Just me now. Then I'll make it count.",
            "For the homeland..." };
        public AudioClip[] LineClip = new AudioClip[7];

        [Header("대사 시점 (2026-12-02 사용자 — A1 · C1 · C4 · C5 · C6)")]
        [Tooltip("A1 위장 중 접근: 8294SQ 한 기라도 날고 있는 플레이어와 이 거리(m) 안에 처음 들어올 때(합류 대사를 한 화면만, 페이즈당 한 번)")]
        public float ApproachDistance = 8000f;
        [Tooltip("C1 공개 뒤 이 시간(초)(편대가 살아 있으면, 한 번)")]
        public float TauntDelay = 18f;
        [Tooltip("C6 편대원 격추 대사 최소 간격(초 — 같은 순간 C4 · C5가 나오면 생략, 마지막 한 기 격추엔 없음)")]
        public float DownLineGap = 25f;
        [Tooltip("격추 대사 기준을 잡기 전 기다림(초 — 처음 본 뒤): 원격 · 늦게 들어온 화면은 배치(풀에서 켜기)와 체력 동기화가 몇 초 늦게 들어와, 그 사이 살아 있는 수가 0이거나 실제보다 많다(검토 2026-12-02)")]
        public float AliveSettleTime = 5f;
        [Tooltip("합류 대사가 밀려 있을 수 있는 시간(초) — 페이즈 시작 · 앞 페이즈 성공 대사 뒤라 VoiceQueueDelay(8초)면 버려질 수 있었다(검토 2026-12-02)")]
        public float CheckInKeep = 20f;
        [Tooltip("정체 공개 직후 비행 HUD에 IFF MISMATCH가 깜빡이는 시간(초 — 6-387)")]
        public float IffAlertTime = 6f;
        /// 지금 IFF MISMATCH를 띄울 때인가(6-387 — 비행 HUD가 읽는다, Update가 쓴다).
        [System.NonSerialized] public bool IffAlert;

        [Header("공개")]
        [Tooltip("공개 순간 AWACS가 전파 간섭을 알리다 간섭원을 말하기 전에 끊기는 자막(관제 이름 · 색, 나오던 대사를 끊고 잡음과 함께)")]
        public string LinkLostText = "All aircraft, heavy radio interference... The source is...";
        [Tooltip("끊길 때 소리(잡음) — 비우면 자막만. 편대장 공개 대사는 대사 표(정체 공개)")]
        public AudioClip LinkLostClip;

        [Header("연결 (Bake가 넣는다)")]
        [Tooltip("참가자 기체(날고 있는 플레이어 — 공개 거리 · 위장 접근)")]
        public ACO_GameFlow Flow;
        [Tooltip("풀의 8294SQ(풀 순서 — 번호 1~8)")]
        public ACO_Ace8294[] Squad;

        [UdonSynced] private int _stamp;
        [UdonSynced] private bool _revealed;
        [UdonSynced] private int _deployMs;
        [UdonSynced] private int _revealMs;

        // 모든 화면: 날고 있는 참가자 기체(0.5초마다)
        private bool[] _flying;
        private Vector3[] _lastPos;
        private float _flyTimer;
        private float _flyStep;
        // 모든 화면: 대사
        private int _lineStamp;
        private bool _saidReveal;
        private bool _saidCheckIn;
        private bool _checkInSpoken;    // 이 화면에서 합류 대사를 실제로 냈다(A1은 그 뒤에만)
        private bool _saidApproach;
        private bool _saidTaunt;
        private bool _saidHalf;
        private bool _saidLast;
        private int _aliveSeen = -1;
        private float _lastDownLine = -1000f;
        private float _lineInitAt;
        private bool _initRevealed;

        // ───────────── 오너 ─────────────

        public override bool IsFeasible(int phaseIndex, Vector3 focus)
        {
            return Generator != null && Generator.CanDeployAce(ACO_AceBase.KIND_8294);
        }

        public override void Begin(int phaseIndex, int tag, Vector3 focus, int now)
        {
            Manager.SetModuleProgress(0, Mathf.Max(Aces, 1), false);
            Generator.RequestDeployObjective(ACO_MissionGenerator.OBJ_8294, tag, Mathf.Max(Aces, 1), -1, focus, Manager.FlightDistanceMin, Manager.FlightDistanceMax);
            Manager.SetModuleSite(-1);
            _stamp = CurrentStamp();
            _revealed = false;
            _deployMs = 0;
            _revealMs = 0;
            SyncNow();
        }

        public override int Tick(int now)
        {
            Manager.CountTaggedObjectives(Manager.GetModuleTag());
            int total = Manager.GetTaggedTotal();
            if (_stamp != CurrentStamp())
            {
                // 이번 페이즈 값을 못 받은 새 오너(드문 경우): 이미 배치됐으면 드러난 것으로 본다(위장으로 되돌리지 않는다)
                _stamp = CurrentStamp();
                _revealed = total > 0;
                _deployMs = total > 0 ? now : 0;
                _revealMs = _revealed ? now : 0;
                SyncNow();
            }
            if (total == 0)
            {
                if (now - Manager.GetPhaseStartMs() >= Mathf.RoundToInt(Manager.GetDeployTimeout() * 1000f)) { return RESULT_REPLACE; }
                return RESULT_RUNNING;
            }
            if (_deployMs == 0)
            {
                _deployMs = now;
                SyncNow();
            }
            int done = Manager.GetTaggedDone();
            if (!_revealed)
            {
                Manager.SetModuleProgress(0, total, false);
                if (ShouldReveal(now))
                {
                    _revealed = true;
                    _revealMs = now;
                    SyncNow();
                    Debug.Log("[ACO] 8294SQ: 정체 공개");
                    RequestAmbush();
                }
                return RESULT_RUNNING;
            }
            Manager.SetModuleProgress(done, total, true);
            return done >= total ? RESULT_CLEAR : RESULT_RUNNING;
        }

        public override void End() { }

        /// 공개 조건(관리자 오너): 배치 뒤 RevealTimeout초, 또는 살아 있는 8294SQ 하나가 날고 있는 참가자 기체와 공개 거리 안.
        private bool ShouldReveal(int now)
        {
            if (now - _deployMs >= Mathf.RoundToInt(RevealTimeout * 1000f)) { return true; }
            // 위장 중 한 기라도 떨어졌다(한 번에 최대 체력을 넘는 피해) — 바로 공개(검토 2026-12-02). 배치 직후 풀의 지난 체력 0을 격추로 잘못 세지 않게 정착 시간(6-338) 뒤부터
            if (now - Manager.GetPhaseStartMs() >= Mathf.RoundToInt(Manager.GetObjectiveSettleTime() * 1000f) && Manager.GetTaggedDone() > 0) { return true; }
            float r = GetRevealDistance();
            float r2 = r * r;
            if (Squad == null || Flow == null || Flow.Aircraft == null) { return false; }
            SaccEntity[] a = Flow.Aircraft;
            for (int s = 0; s < Squad.Length; s++)
            {
                ACO_Ace8294 ace = Squad[s];
                if (ace == null || !ace.gameObject.activeInHierarchy || !ace.IsAliveNow()) { continue; }
                Vector3 p = ace.GetPosition();
                for (int i = 0; i < a.Length; i++)
                {
                    if (!IsFlying(i)) { continue; }
                    if ((a[i].transform.position - p).sqrMagnitude <= r2) { return true; }
                }
            }
            return false;
        }

        /// 매복 편대(관리자 오너 — 공개 판정 때 한 번): 8294SQ에 가장 가까운 날고 있는 참가자 기체의 수평 진행 방향 뒤 AmbushDistance에
        /// AmbushFlights개 편대(4기씩, AmbushTier, 태그 0 — 목표 아님)를 좌우 AmbushSpacing 간격으로, 기수는 그 기체 쪽. 날고 있는 기체가 없으면 없음.
        private void RequestAmbush()
        {
            if (AmbushFlights <= 0 || Generator == null || Squad == null || Flow == null || Flow.Aircraft == null) { return; }
            SaccEntity[] a = Flow.Aircraft;
            int bestI = -1;
            float best = float.MaxValue;
            for (int s = 0; s < Squad.Length; s++)
            {
                ACO_Ace8294 ace = Squad[s];
                if (ace == null || !ace.gameObject.activeInHierarchy || !ace.IsAliveNow()) { continue; }
                Vector3 p = ace.GetPosition();
                for (int i = 0; i < a.Length; i++)
                {
                    if (!IsFlying(i)) { continue; }
                    float d = (a[i].transform.position - p).sqrMagnitude;
                    if (d < best) { best = d; bestI = i; }
                }
            }
            if (bestI < 0) { Debug.Log("[ACO] 8294SQ: 날고 있는 플레이어가 없어 매복 편대 없음"); return; }
            Transform target = a[bestI].transform;
            Vector3 fwd = target.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) { fwd = Vector3.forward; }
            fwd = fwd.normalized;   // Udon: 구조체 변경 메서드(Normalize)는 값에 반영되지 않는다(검토 2026-12-02 — 기수를 든 플레이어 뒤 매복이 가까이 겹쳐 나왔다)
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
            Vector3 center = target.position - fwd * AmbushDistance;
            center.y = Mathf.Max(target.position.y, AmbushMinAltitude);
            float yaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
            for (int f = 0; f < AmbushFlights; f++)
            {
                float side = (f - (AmbushFlights - 1) * 0.5f) * AmbushSpacing;
                Generator.RequestDeployObjective(ACO_MissionGenerator.OBJ_AMBUSH, 0, 4, AmbushTier, center + right * side, yaw, AmbushDistance);
            }
            Debug.Log("[ACO] 8294SQ: 매복 편대 " + AmbushFlights + "개 — 플레이어 기체 " + bestI + " 뒤 " + Mathf.RoundToInt(AmbushDistance) + "m");
        }

        // ───────────── 모든 클라이언트 ─────────────

        /// 이번 페이즈 값을 받았는가(지금 진행 중인 페이즈가 이것일 때만).
        public bool IsLive() { return Manager != null && _stamp != 0 && _stamp == CurrentStamp() && Manager.GetActiveModule() == this; }

        /// 정체를 드러냈는가(이번 페이즈 값일 때만 — 지난 미션 값은 무시). 기체 쪽은 이게 false인 동안 위장한다.
        /// 이번 페이즈 공개 뒤 지난 시간(ms — 6-387). 공개 전 · 다른 페이즈면 -1.
        public int GetRevealSinceMs()
        {
            if (!IsRevealed() || _revealMs == 0) { return -1; }
            return Networking.GetServerTimeInMilliseconds() - _revealMs;
        }

        public bool IsRevealed() { return _revealed && _stamp != 0 && _stamp == CurrentStamp(); }

        /// AWACS 통신 두절: 드러난 뒤 이 페이즈가 진행 중이고 편대가 하나라도 살아 있다.
        public bool IsBlackout()
        {
            if (!IsRevealed() || Manager.GetActiveModule() != this) { return false; }
            return AnyAlive();
        }

        /// 살아 있는(쓰는 중인) 8294SQ가 있는가.
        public bool AnyAlive()
        {
            if (Squad == null) { return false; }
            for (int s = 0; s < Squad.Length; s++)
            {
                ACO_Ace8294 ace = Squad[s];
                if (ace != null && ace.gameObject.activeInHierarchy && ace.IsAliveNow()) { return true; }
            }
            return false;
        }

        /// 공개 거리(m) = 8294SQ 미사일 사거리(첫 편대원 AI 값 — 모두 같은 프리팹).
        public float GetRevealDistance()
        {
            if (Squad != null)
            {
                for (int s = 0; s < Squad.Length; s++)
                {
                    ACO_Ace8294 ace = Squad[s];
                    if (ace != null && ace.AI != null) { return ace.AI.MissileMaxRange; }
                }
            }
            return RevealDistanceFallback;
        }

        /// 참가자 기체 i가 날고 있는가(0.5초마다 갱신 — 탑승 중이거나 FlyingSpeed보다 빨리 움직임).
        public bool IsFlying(int i)
        {
            return _flying != null && i >= 0 && i < _flying.Length && _flying[i];
        }

        /// FindNearestFlying이 찾은 자리.
        [System.NonSerialized] public Vector3 NearestFlyingPos;

        /// pos에서 가장 가까운 날고 있는 참가자 기체를 찾아 NearestFlyingPos에 넣는다. 없으면 false(다른 동작에서 부르므로 out 대신 필드).
        public bool FindNearestFlying(Vector3 pos)
        {
            Vector3 nearest = Vector3.zero;
            NearestFlyingPos = nearest;
            if (_flying == null || Flow == null || Flow.Aircraft == null) { return false; }
            SaccEntity[] a = Flow.Aircraft;
            float best = float.MaxValue;
            bool found = false;
            for (int i = 0; i < a.Length && i < _flying.Length; i++)
            {
                if (!_flying[i]) { continue; }
                Vector3 p = a[i].transform.position;
                float d = (p - pos).sqrMagnitude;
                if (d < best) { best = d; nearest = p; found = true; }
            }
            NearestFlyingPos = nearest;
            return found;
        }

        void Update()
        {
            if (!IsLive()) { IffAlert = false; return; }
            int since = GetRevealSinceMs();
            IffAlert = since >= 0 && since < Mathf.RoundToInt(IffAlertTime * 1000f);
            _flyTimer -= Time.deltaTime;
            if (_flyTimer <= 0f)
            {
                _flyStep = 0.5f - _flyTimer;
                _flyTimer = 0.5f;
                UpdateFlying();
                CheckExtraLines();
            }
            CheckLines();
        }

        private void UpdateFlying()
        {
            if (Flow == null || Flow.Aircraft == null) { return; }
            SaccEntity[] a = Flow.Aircraft;
            if (_flying == null || _flying.Length != a.Length)
            {
                _flying = new bool[a.Length];
                _lastPos = new Vector3[a.Length];
                for (int i = 0; i < a.Length; i++) { if (a[i] != null) { _lastPos[i] = a[i].transform.position; } }
                return;
            }
            float minMove = FlyingSpeed * Mathf.Max(_flyStep, 0.05f);
            float minMove2 = minMove * minMove;
            for (int i = 0; i < a.Length; i++)
            {
                SaccEntity e = a[i];
                if (e == null || !e.gameObject.activeInHierarchy) { _flying[i] = false; continue; }
                Vector3 p = e.transform.position;
                _flying[i] = e.Occupied || (p - _lastPos[i]).sqrMagnitude >= minMove2;
                _lastPos[i] = p;
            }
        }

        /// 대사(모든 화면 — 동기화 값이 바뀐 것을 본 때):
        ///  - 합류: 배치 시각이 들어오면(AWACS 시작 대사 다음) 8294SQ가 아군 채널로 — 잡담 급이라 페이즈 대사 뒤에 나오고, 공개되면 밀려 있어도 버린다.
        ///  - 공개: AWACS 끊김 자막 + 편대장 대사.
        /// 늦게 들어와 이미 배치 · 공개된 걸 처음 보면 지난 대사는 말하지 않는다.
        private void CheckLines()
        {
            if (_lineStamp != _stamp)
            {
                _lineStamp = _stamp;
                _saidReveal = _revealed;
                // 합류 대사는 배치된 지 10초 안이면 처음 본 화면도 한다(관리자 · 모듈 동기화가 늦게 · 함께 오면 늦게 들어온 사람으로 잘못 보던 것 — 검토 2026-12-02)
                _saidCheckIn = _revealed || (_deployMs != 0 && Networking.GetServerTimeInMilliseconds() - _deployMs > 10000);
                // 추가 대사: 처음 본 상태 기준 — 늦게 들어온 사람은 지난 대사를 듣지 않는다
                _checkInSpoken = false;
                _saidApproach = _revealed;
                _saidTaunt = _revealed;
                // 격추 대사 기준은 여기서 잡지 않는다(검토 2026-12-02): 원격 · 늦게 들어온 화면은 이 순간 편대가 아직 풀에 있어(배치 적용이 몇 프레임 늦다)
                // 살아 있는 수가 0이라 C4 · C5가 꺼져 버렸다. 공개 뒤 AliveSettleTime이 지나 살아 있는 게 보이는 첫 판정에서 잡는다(CheckExtraLines).
                _aliveSeen = -1;
                _saidHalf = false;
                _saidLast = false;
                _lineInitAt = Time.time;
                _initRevealed = _revealed;
                _lastDownLine = -1000f;
                return;
            }
            if (!_saidCheckIn && _deployMs != 0 && !_revealed)
            {
                _saidCheckIn = true;
                _checkInSpoken = true;
                SayLine(SIT_CHECKIN, SAY_LOW, Mathf.Max(CheckInKeep, VoiceQueueDelay));
            }
            if (_saidReveal || !_revealed) { return; }
            _saidReveal = true;
            _saidCheckIn = true;
            if (Chatter == null) { return; }
            Chatter.DropQueued(AllyName);   // 아직 못 한 위장 대사(합류 · 접근 — 아군 이름)는 버린다
            Chatter.SayControlLost(LinkLostText, LinkLostClip);
            SayLine(SIT_REVEAL, SAY_VOICE, VoiceQueueDelay);
        }

        private void SayLine(int situation, int mode, float keep)
        {
            SayTableAs(situation, "", LineEvent, LineSpeaker, LineText, LineClip, mode, keep);
        }

        /// 살아 있는(쓰는 중인) 8294SQ 수.
        private int AliveCount()
        {
            if (Squad == null) { return 0; }
            int n = 0;
            for (int s = 0; s < Squad.Length; s++)
            {
                ACO_Ace8294 ace = Squad[s];
                if (ace != null && ace.gameObject.activeInHierarchy && ace.IsAliveNow()) { n++; }
            }
            return n;
        }

        /// 적 추가 대사(0.5초마다 — 모든 화면이 동기화된 공개 여부 · 시각 · 체력 · 위치로 정한다):
        ///  A1 위장 중 접근(합류 대사를 낸 화면만, 날고 있는 플레이어와 ApproachDistance 안), C1 공개 뒤 TauntDelay초,
        ///  격추로 살아 있는 수가 줄면 C5(마지막 한 기) > C4(처음 4기 이하) > C6(DownLineGap 간격) 중 하나.
        private void CheckExtraLines()
        {
            if (Chatter == null || _lineStamp != _stamp) { return; }
            if (!_revealed)
            {
                if (_saidApproach || !_checkInSpoken || Flow == null || Flow.Aircraft == null) { return; }
                float r2 = ApproachDistance * ApproachDistance;
                SaccEntity[] a = Flow.Aircraft;
                for (int s = 0; Squad != null && s < Squad.Length; s++)
                {
                    ACO_Ace8294 ace = Squad[s];
                    if (ace == null || !ace.gameObject.activeInHierarchy || !ace.IsAliveNow()) { continue; }
                    Vector3 p = ace.GetPosition();
                    for (int i = 0; i < a.Length; i++)
                    {
                        if (!IsFlying(i)) { continue; }
                        if ((a[i].transform.position - p).sqrMagnitude > r2) { continue; }
                        _saidApproach = true;
                        SayLine(SIT_APPROACH, SAY_LOW, VoiceQueueDelay);
                        return;
                    }
                }
                return;
            }
            _saidApproach = true;
            int alive = AliveCount();
            if (!_saidTaunt && Networking.GetServerTimeInMilliseconds() - _revealMs >= Mathf.RoundToInt(TauntDelay * 1000f))
            {
                _saidTaunt = true;
                if (alive > 0) { SayLine(SIT_TAUNT, SAY_LOW, VoiceQueueDelay); }   // 한 번뿐인 대사 — 잡담 급 3초 버림(SayAce) 대신 8초
            }
            if (_aliveSeen < 0)
            {
                // 기준(검토 2026-12-02): 처음 본 뒤 AliveSettleTime이 지나고 살아 있는 게 보일 때. 처음 볼 때 이미 공개돼 있었으면(늦게 들어옴) 지난 절반 · 마지막 대사는 하지 않는다
                if (alive <= 0 || Time.time - _lineInitAt < AliveSettleTime) { return; }
                _aliveSeen = alive;
                if (_initRevealed) { _saidHalf = alive <= 4; _saidLast = alive <= 1; }
                return;
            }
            if (alive > _aliveSeen) { _aliveSeen = alive; return; }
            if (alive == _aliveSeen) { return; }
            _aliveSeen = alive;
            if (alive <= 0) { return; }   // 전멸 — AWACS 복구 대사가 나온다
            if (alive == 1 && !_saidLast)
            {
                _saidLast = true;
                _saidHalf = true;
                SayLine(SIT_LAST, SAY_LOW, VoiceQueueDelay);
            }
            else if (alive <= 4 && alive >= 2 && !_saidHalf)
            {
                _saidHalf = true;
                SayLine(SIT_HALF, SAY_LOW, VoiceQueueDelay);
            }
            else if (Time.time - _lastDownLine >= DownLineGap)
            {
                _lastDownLine = Time.time;
                SayLine(SIT_DOWN, SAY_ACE, VoiceQueueDelay);
            }
        }

        // ───────────── 글자 · 곡 ─────────────

        /// 위장 중엔 평소 페이즈 곡(보스 곡은 공개 뒤 — ACO_Bgm이 바뀐 걸 보고 곡을 바꾼다).
        public override bool IsBossPhase() { return IsRevealed(); }

        public override int GetBannerRevision() { return IsRevealed() ? 1 : 0; }

        /// BGM 단계: 공개 뒤 1 — 전용 곡을 넣을 땐 BgmUrls2(공개 뒤)에 넣는다. BgmUrls(0단계)에 넣으면 위장 중에도 그 곡이 나와 정체가 드러난다(검토 2026-12-02).
        public override int GetBgmStage() { return IsRevealed() ? 1 : 0; }

        public override string GetName()
        {
            if (!IsRevealed()) { return DisguiseName; }
            return PhaseName.Length > 0 && PhaseName != "MODULE" ? PhaseName : "ACE SQUADRON - 8294SQ";
        }

        public override string GetDescription()
        {
            if (!IsRevealed()) { return DisguiseDescription; }
            if (Description.Length > 0) { return Description; }
            return "SHOOT DOWN 8294SQ 1-" + Mathf.Max(Aces, 1) + " - AWACS LINK LOST";
        }

        /// 위장 중엔 "-"(목표 수를 보이지 않는다), 드러나면 관리자 진행 값(격추/전체).
        public override string GetProgressText() { return IsRevealed() ? "" : "-"; }
    }
}
