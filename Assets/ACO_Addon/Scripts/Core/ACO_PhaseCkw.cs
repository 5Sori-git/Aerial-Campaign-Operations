using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace ACO
{
    /// 보스 C.K.W(Circum-orbital Kinetic Weapon — 6-408) 페이즈. 마지막(5번째) 페이즈 후보.
    /// 설정: 적이 궤도 병기를 궤도에서 끌어내려 공역 밖 도시에 떨어뜨려 자폭시키려 한다 — 반대쪽 끝(선)에 닿으면 실패.
    ///  - 경로(사용자 2026-12-06 "정대각선 방향으로만"): 네 귀퉁이 중 하나(±CornerDistance, ±CornerDistance — 플레이어 순환 경계 ±30km 꼭짓점) 한계 고도(StartAltitude)에서
    ///    정반대 귀퉁이(EndAltitude)로 PathTime초(600 — 6-430) 동안 곧게 낙하하며 이동(약 84.9km · 141m/s). 실패하면 멈추지 않고 같은 방향으로 계속 가다가 매니저가 EscortLingerTime 뒤에 거둔다.
    ///  - 호위: 8294SQ 편대가 처음부터 정체를 드러낸 채 나온다(위장 없음 — ACO_Ace8294.Ckw). 편대가 다 떨어질 때까지 C.K.W는 잠겨 있다(락온 · 피해 · 포탑 없음).
    ///  - 교전: 전지판 · 팔 포탑 → 한 팔의 포탑이 다 부서지면 그 팔 뿌리 → 네 팔이 다 떨어지면 뒤 셔터가 열리고 포신 안 탄두가 드러난다(ACO_Ckw).
    ///  - 탄두 파괴 → 앞 셔터가 터지며 열리고 C.K.W가 멈춘다 → 10초 뒤 공중 대폭발 → ClearDelay초 뒤 성공.
    ///  - 8294SQ 페이즈 다음에도 나온다(2026-12-09 — 예전엔 같은 미션에 8294SQ가 나왔으면 막았다).
    /// 동기화(Manual): 도장 · 경로(시작 시각 · 출발 · 도착 수평 자리) · 교전 시각. 위치는 보내지 않는다 — 모든 화면이 경로 + 서버 시각으로 같은 자리를 계산한다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class ACO_PhaseCkw : ACO_PhaseBoss
    {
        /// 보스 칭호 · 기록 ID — 절대 바꾸지 않는다.
        public override string GetAchievementId() { return "ckw"; }

        [Header("연결 (Bake)")]
        public ACO_Phase8294 Phase8294;   // 지금은 쓰지 않는다(8294SQ 뒤 막음을 뺐다 — Bake 연결은 그대로)
        [Tooltip("풀의 8294SQ(호위 수 · 생사)")]
        public ACO_Ace8294[] Squad;

        [Header("경로")]
        [Tooltip("출발 · 도착 귀퉁이의 축마다 거리(m) — (±값, ±값). 정대각선으로 중심을 지난다(플레이어 순환 경계 ±30km 꼭짓점)")]
        public float CornerDistance = 30000f;
        public float StartAltitude = 12000f;
        public float EndAltitude = 3000f;
        [Tooltip("출발에서 도착까지(초) — 600초면 약 84.9km를 141m/s(275노트). 6-430: 480 → 600(사용자 2026-12-07 \"10분으로 늘리자\")")]
        public float PathTime = 600f;
        [Tooltip("도착 판정 유예(초)")]
        public float FailGrace = 1f;

        [Header("호위 8294SQ")]
        public int Escorts = 8;
        [Tooltip("호위가 처음 나오는 높이의 위 끝(m) — NPC 최고 고도(12,192m) 아래. 나오는 자리는 표적이 없을 때 도는 자리와 같다(출발점 EscortLead 앞, StartAltitude + EscortAbove)")]
        public float EscortMaxAltitude = 11800f;
        [Tooltip("그 자리에서 이 거리(m) 사이에 흩어져 나온다 — EscortLead보다 작게(C.K.W 몸체 · 팔과 떨어지게)")]
        public float EscortSpawnMin = 600f;
        public float EscortSpawnMax = 1500f;
        [Tooltip("이 시간(초) 안에 호위가 보이지 않으면(풀이 비었거나 배치 실패) 바로 교전")]
        public float EscortWait = 30f;
        [Tooltip("표적이 없을 때 호위가 도는 자리: C.K.W 진행 방향 앞(m) — 선회 반경(600m)이 몸체 · 팔에 닿지 않게")]
        public float EscortLead = 2500f;
        [Tooltip("표적이 없을 때 호위가 도는 자리: C.K.W 위(m)")]
        public float EscortAbove = 500f;

        [Header("끝")]
        [Tooltip("탄두가 부서지고 성공까지(초) — 최종 폭발(ACO_Ckw.FinalDelay 10초) 뒤")]
        public float ClearDelay = 13f;
        [Tooltip("대사 기준을 잡기 전 기다림(초) — 늦게 들어온 화면이 지난 상황 대사를 다시 내지 않게")]
        public float LineSettleTime = 5f;

        // 상황(대사 표 LineEvent — 인스펙터 ACO_PhaseFortressEditor 이름과 같은 순서)
        public const int SIT_START = 0;    // 시작 뒤 — AWACS 정체 설명(StartText 다음)
        public const int SIT_ESCORT = 1;   // 호위가 처음 보일 때 — 8294 편대장
        public const int SIT_ENGAGE = 2;   // 호위 전멸 — 공격 가능
        public const int SIT_ARM = 3;      // 팔 하나 떨어짐(마지막 팔은 SIT_SHUTTER)
        public const int SIT_SHUTTER = 4;  // 네 팔 다 — 뒤 셔터 열림
        public const int SIT_ROUND = 5;    // 탄두 파괴 — 폭발 경고
        public const int SIT_LASTESCORT = 6;   // 마지막 호위가 떨어지며 — 8294 편대장 "방어 시스템 가동"(6-431, SIT_ENGAGE 바로 앞). 호위를 본 화면만

        [Header("상황별 대사 표 (같은 순서의 배열 — 한 줄 = 대사 하나)")]
        public int[] LineEvent = new int[] { SIT_START, SIT_ESCORT, SIT_ENGAGE, SIT_ARM, SIT_SHUTTER, SIT_ROUND, SIT_LASTESCORT };
        public int[] LineSpeaker = new int[] { SPEAKER_AWACS, SPEAKER_ENEMY, SPEAKER_AWACS, SPEAKER_AWACS, SPEAKER_AWACS, SPEAKER_AWACS, SPEAKER_ENEMY };
        public string[] LineText = new string[] {
            "They dragged it down from orbit to drop it on the city. This airspace is our last line. Once it crosses, nothing can stop it!",
            "For our homeland! We'll restore her glory!",
            "Escorts are down. Hit the arms, take out its defenses!",
            "Arm down! Keep it up!",
            "Its rear hatch is open. There's a warhead in the barrel. Destroy it!",
            "It's going to blow! Break away!",
            "Activating the C.K.W's defense systems... Glory to the homeland...!" };
        public AudioClip[] LineClip = new AudioClip[7];

        [UdonSynced] private int _stamp;
        [UdonSynced] private int _startMs;
        [UdonSynced] private int _engageMs;
        [UdonSynced] private float _fromX;
        [UdonSynced] private float _fromZ;
        [UdonSynced] private float _toX;
        [UdonSynced] private float _toZ;

        // 오너 지역 상태
        private bool _planned;
        private Vector3 _planFrom;
        private Vector3 _planTo;
        private bool _beginFailed;
        private bool _failed;   // 선을 넘어 실패 — End에서 거두지 않는다(매니저가 EscortLingerTime 뒤에 거둔다)
        private bool _escortSeen;
        private int _downMs;

        // 모든 화면 지역 상태
        private int _appliedStamp;
        private int _appliedStartMs;
        private int _lineStamp;
        private float _lineInitAt;
        private bool _lineReady;
        private bool _saidStart;
        private bool _saidEscort;
        private bool _saidEngage;
        private bool _saidShutter;
        private bool _saidRound;
        private int _armsSeen = -1;
        private bool _escortHeard;   // 이 화면이 살아 있는 호위를 봤다 — 마지막 호위 대사(SIT_LASTESCORT)는 그때만

        private ACO_Ckw Unit() { return Generator != null ? Generator.Ckw : null; }

        // ───────────── 오너 ─────────────

        public override bool IsFeasible(int phaseIndex, Vector3 focus)
        {
            if (Generator == null || !Generator.CanDeployCkw()) { return false; }
            // (예전: 이 미션에서 8294SQ 페이즈가 이미 나왔으면 안 나왔다 — 2026-12-09 사용자 요청으로 뺐다. 8294SQ 다음에도 나오고, 호위는 같은 편대가 다시 나온다.
            //  이 막음 때문에 후보가 모두 배치 불가일 때 가중치로만 뽑힌 C.K.W가 시작하자마자 교체되어 HUD에 C.K.W → ??? 배너가 잇달아 떴다)
            // 네 대각선 중 하나: 도착 귀퉁이 (±C, ±C), 출발은 정반대 귀퉁이
            _planTo = new Vector3(Random.value < 0.5f ? -CornerDistance : CornerDistance, 0f, Random.value < 0.5f ? -CornerDistance : CornerDistance);
            _planFrom = -_planTo;
            _planned = true;
            return true;
        }

        public override bool WaveOnStart() { return false; }
        public override bool StallWaves() { return false; }

        public override void Begin(int phaseIndex, int tag, Vector3 focus, int now)
        {
            Manager.SetModuleProgress(0, 5, false);
            Manager.SetModuleSite(-1);
            _beginFailed = false;
            _failed = false;
            _escortSeen = false;
            _downMs = 0;
            if (!_planned && !IsFeasible(phaseIndex, focus)) { _beginFailed = true; return; }
            _planned = false;
            Vector3 dir = _planTo - _planFrom;
            dir.y = 0f;
            int yaw = Mathf.RoundToInt(Quaternion.LookRotation(dir.normalized, Vector3.up).eulerAngles.y);
            Generator.RequestDeployObjective(ACO_MissionGenerator.OBJ_CKW, tag, 1, yaw, new Vector3(_planFrom.x, StartAltitude, _planFrom.z), 0f, 0f);
            if (Escorts > 0 && Generator.CanDeployAce(ACO_AceBase.KIND_8294))
            {
                // 처음부터 C.K.W 곁(표적이 없을 때 도는 자리와 같은 곳)에 — 예전엔 6km 앞 · 고도 6km라 C.K.W까지 올라오는 데 1~2분 걸렸다
                Vector3 rally = _planFrom + dir.normalized * EscortLead;
                float alt = Mathf.Min(StartAltitude + EscortAbove, EscortMaxAltitude);
                Generator.RequestDeployObjectiveAtAlt(ACO_MissionGenerator.OBJ_8294, tag, Escorts, -1, new Vector3(rally.x, alt, rally.z), EscortSpawnMin, EscortSpawnMax);
            }
            // 제한 시간: 이 페이즈는 경로 끝(실패)이 제한 — 미션 제한 시간이 먼저 끝나지 않게
            Manager.AddModuleTime(PathTime + ClearDelay + 30f);
            _stamp = CurrentStamp();
            _startMs = now;
            _engageMs = 0;
            _fromX = _planFrom.x;
            _fromZ = _planFrom.z;
            _toX = _planTo.x;
            _toZ = _planTo.z;
            SyncNow();
            Debug.Log("[ACO] C.K.W: 배치 요청 — " + _planFrom + " → " + _planTo + ", " + PathTime + "초");
        }

        public override int Tick(int now)
        {
            if (_beginFailed) { return RESULT_REPLACE; }
            if (_stamp != CurrentStamp())
            {
                // 이번 페이즈 값을 못 받은 새 오너: 페이즈 시작 시각과 C.K.W 자리로 다시 잡는다(드문 경우 — 자리가 조금 튈 수 있다)
                ACO_Ckw u0 = Unit();
                Vector3 p = u0 != null ? u0.transform.position : Vector3.zero;
                Vector3 f = u0 != null ? u0.transform.forward : Vector3.forward;
                f.y = 0f;
                f = f.sqrMagnitude > 0.01f ? f.normalized : Vector3.forward;
                _stamp = CurrentStamp();
                _startMs = Manager.GetPhaseStartMs();
                _engageMs = 0;   // 지난 판 값이 남아 있으면 호위가 살아 있어도 바로 교전이 됐다 — 호위 수로 다시 판정한다(다 떨어졌으면 EscortWait 뒤 곧바로)
                // 진행 방향이 가리키는 귀퉁이가 도착, 정반대가 출발(경로는 늘 정대각선)
                _toX = f.x < 0f ? -CornerDistance : CornerDistance;
                _toZ = f.z < 0f ? -CornerDistance : CornerDistance;
                _fromX = -_toX;
                _fromZ = -_toZ;
                SyncNow();
            }
            ACO_Ckw u = Unit();
            if (u == null) { return RESULT_REPLACE; }
            int tag = Manager.GetModuleTag();
            Manager.CountTaggedObjectives(tag);
            if (Manager.GetTaggedTotal() == 0)
            {
                if (now - Manager.GetPhaseStartMs() >= Mathf.RoundToInt(Manager.GetDeployTimeout() * 1000f)) { return RESULT_REPLACE; }
                return RESULT_RUNNING;
            }
            // 호위 → 교전
            int escorts = CountEscorts();
            if (escorts > 0) { _escortSeen = true; }
            if (_engageMs == 0 && ((_escortSeen && escorts == 0) || (!_escortSeen && now - _startMs >= Mathf.RoundToInt(EscortWait * 1000f))))
            {
                _engageMs = now;
                SyncNow();
            }
            // 탄두 파괴 → 최종 폭발 → 성공
            if (u.TargetHealth != null && u.TargetHealth.Health <= 0f)
            {
                if (_downMs == 0) { _downMs = now; }
                Manager.SetModuleProgress(5, 5, false);
                return now - _downMs >= Mathf.RoundToInt(ClearDelay * 1000f) ? RESULT_CLEAR : RESULT_RUNNING;
            }
            if (_downMs != 0) { _downMs = 0; }   // 확정 전 오판(늦게 온 지난 판 체력 0 — 탄두가 다시 살아 있다). PhaseHydra와 같다
            // 선을 넘었다
            if (now - _startMs >= Mathf.RoundToInt((PathTime + FailGrace) * 1000f)) { _failed = true; return RESULT_FAIL; }
            Manager.SetModuleProgress(4 - u.CountArmsAlive(), 5, false);
            return RESULT_RUNNING;
        }

        public override void End()
        {
            _planned = false;
            _escortSeen = false;
            _downMs = 0;
            // 실패(선을 넘음): C.K.W가 도시 쪽으로 계속 가는 모습을 남긴다 — 매니저가 EscortLingerTime 뒤에 거둔다(LingersOnFail)
            if (Generator != null && Manager != null && !_beginFailed && !_failed)
            {
                Generator.RequestReleaseTag(Manager.GetModuleTag());
            }
            _failed = false;
            _beginFailed = false;   // 남아 있으면 나중에 오너를 넘겨받은 이 화면이 다음 C.K.W를 시작하자마자 바꿔 버린다(PhaseHydra와 같다)
        }

        /// 탄두가 부서진 뒤 최종 폭발까지는 제한 시간으로 실패하지 않는다.
        public override bool HoldsResult() { return _downMs != 0; }

        /// 실패해도 C.K.W · 호위를 바로 거두지 않는다(사용자 2026-12-06 "실패하더라도 디스폰될 때까지 진행방향으로 계속").
        public override bool LingersOnFail() { return true; }

        // ───────────── 모든 화면 ─────────────

        public bool IsLive() { return Manager != null && _stamp != 0 && _stamp == CurrentStamp() && Manager.GetActiveModule() == this; }

        /// 8294SQ가 이 페이즈의 호위로 나와 있다(위장하지 않는다 — ACO_Ace8294).
        public bool IsEscortLive() { return IsLive(); }

        public bool IsEngaged() { return IsLive() && _engageMs != 0; }

        /// 호위가 C.K.W를 따라 돌 수 있다(페이즈 진행 중 · C.K.W가 경로를 받았고 아직 끝나지 않음).
        public bool CanEscort()
        {
            ACO_Ckw u = Unit();
            return IsLive() && u != null && u.gameObject.activeInHierarchy && u.HasPath() && !u.IsFinalDone();
        }

        /// 호위 집결 지점: C.K.W 앞 EscortLead · 위 EscortAbove(CanEscort일 때만 부른다).
        public Vector3 GetEscortPoint()
        {
            ACO_Ckw u = Unit();
            if (u == null) { return Vector3.zero; }
            Vector3 f = u.transform.forward;
            f.y = 0f;
            f = f.sqrMagnitude > 0.01f ? f.normalized : Vector3.forward;
            return u.transform.position + f * EscortLead + Vector3.up * EscortAbove;
        }

        private int CountEscorts()
        {
            if (Squad == null) { return 0; }
            int n = 0;
            for (int i = 0; i < Squad.Length; i++)
            {
                ACO_Ace8294 a = Squad[i];
                if (a != null && a.gameObject.activeInHierarchy && a.IsAliveNow()) { n++; }
            }
            return n;
        }

        private Vector3 From() { return new Vector3(_fromX, StartAltitude, _fromZ); }
        private Vector3 To() { return new Vector3(_toX, EndAltitude, _toZ); }

        void Update()
        {
            if (!IsLive()) { return; }
            ACO_Ckw u = Unit();
            if (u == null) { return; }
            // 경로 · 교전을 C.K.W에 넣는다(스폰 · 늦게 들어옴 · 값이 바뀜)
            if (_appliedStamp != _stamp || _appliedStartMs != _startMs || !u.HasPath())
            {
                _appliedStamp = _stamp;
                _appliedStartMs = _startMs;
                u.SetPath(_startMs, From(), To(), PathTime);
            }
            u.SetEngaged(_engageMs != 0);
            CheckLines(u);
        }

        private void CheckLines(ACO_Ckw u)
        {
            if (_lineStamp != _stamp)
            {
                _lineStamp = _stamp;
                _lineInitAt = Time.time;
                _lineReady = false;
                _saidStart = false;
                _saidEscort = false;
                _saidEngage = false;
                _saidShutter = false;
                _saidRound = false;
                _armsSeen = -1;
                _escortHeard = false;
            }
            int now = Networking.GetServerTimeInMilliseconds();
            int arms = u.CountArmsAlive();
            bool round = u.IsRoundDown();
            if (!_lineReady)
            {
                if (Time.time - _lineInitAt < LineSettleTime) { return; }
                _lineReady = true;
                // 늦게 들어온 화면: 이미 지난 상황은 말하지 않는다
                if (now - _startMs > Mathf.RoundToInt((LineSettleTime + 15f) * 1000f)) { _saidStart = true; _saidEscort = true; }
                if (_engageMs != 0) { _saidEngage = true; _saidEscort = true; }
                if (arms == 0 && _engageMs != 0) { _saidShutter = true; }
                if (round) { _saidRound = true; }
                _armsSeen = arms;
            }
            if (!_saidStart && now - _startMs >= 2000)
            {
                _saidStart = true;
                Say(SIT_START);
            }
            if (!_saidEscort && _engageMs == 0 && CountEscorts() > 0)
            {
                _saidEscort = true;
                Say(SIT_ESCORT);
            }
            if (!_escortHeard && _engageMs == 0 && CountEscorts() > 0) { _escortHeard = true; }
            if (!_saidEngage && _engageMs != 0)
            {
                _saidEngage = true;
                _saidEscort = true;
                if (_escortHeard) { Say(SIT_LASTESCORT); }   // 6-431: 마지막 호위가 떨어지며 "방어 시스템 가동 … 조국에 영광을" → AWACS 호위 전멸
                Say(SIT_ENGAGE);
            }
            if (_engageMs != 0 && arms < _armsSeen && arms > 0) { Say(SIT_ARM); }
            if (arms < _armsSeen || _armsSeen < 0) { _armsSeen = arms; }
            if (!_saidShutter && _engageMs != 0 && arms == 0 && !round)
            {
                _saidShutter = true;
                Say(SIT_SHUTTER);
            }
            if (!_saidRound && round)
            {
                _saidRound = true;
                _saidShutter = true;
                Say(SIT_ROUND);
            }
        }

        private void Say(int situation) { SayTable(situation, "", LineEvent, LineSpeaker, LineText, LineClip); }

        /// BGM: 뒤 셔터가 열리면 2단계 곡(있으면).
        public override int GetBgmStage()
        {
            ACO_Ckw u = Unit();
            return IsEngaged() && u != null && u.CountArmsAlive() == 0 ? 1 : 0;
        }

        public override string GetDescription()
        {
            return Description.Length > 0 ? Description : "STOP THE C.K.W BEFORE IT CROSSES THE LINE";
        }

        /// "ESCORT 6 · LINE 21.4km" → "ARMS 2/4 · LINE 12.0km" → "WARHEAD · LINE 3.1km".
        public override string GetProgressText()
        {
            ACO_Ckw u = Unit();
            if (!IsLive() || u == null) { return ""; }
            string stage;
            if (u.IsRoundDown()) { return "WARHEAD DOWN"; }
            if (_engageMs == 0) { stage = "ESCORT " + CountEscorts(); }
            else
            {
                int arms = u.CountArmsAlive();
                stage = arms > 0 ? "ARMS " + arms + "/4" : "WARHEAD";
            }
            Vector3 p = u.transform.position;
            Vector2 left = new Vector2(_toX - p.x, _toZ - p.z);
            return stage + "  LINE " + Dist(left.magnitude);
        }
    }
}
