using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using SaccFlightAndVehicles;

namespace ACO
{
    /// IFF 위장 에이스 편대 8294SQ(NPC_8294 안의 자식 — 8기가 한 편대, 6-382). 기체 · 비행 · AI · 동기화는 일반 NPC 전투기(ACO_NPCFighterAI) 그대로 쓰고,
    /// 이 스크립트가 위장 · 공개를 더한다. 전용 기동은 없다(수치만 호전적 — 빌더). 미션 생성기는 일반 배치에 쓰지 않는다 — 8294SQ 페이즈(ACO_Phase8294)만 내보낸다(OBJ_8294).
    ///
    /// 위장(페이즈가 아직 정체를 드러내지 않았다 — 모든 화면이 동기화 값으로 같게 본다):
    ///  - HUD 마커 · 레이더 · 작전판은 아군(IsDisguised — 이름 DisguiseLabel). 락온 마커(AceLockMarker — 이름이 AAMTarget이 아니라 SAV 애니메이터가 건드리지 않는다)를 꺼
    ///    플레이어 미사일 · 아군 CIWS · 대공 · 윙맨이 노리지 못한다. ECM(Ecm — 적 재머)도 꺼 둔다(노란 재밍 링이 정체를 알리지 않게).
    ///  - 사격 안 함(AI.HoldFire — 표적도 잡지 않는다).
    ///  - 피해 무효: 기총탄은 SaccTarget.DisableBulletHitEvent로 막고(쏜 사람 화면에서 판정하므로 모든 화면에서 켠다), 그 밖의 피해(로켓 · 폭탄 · 폭발)는
    ///    체력 오너가 바로 가득 채운다. 한 번에 최대 체력을 넘는 피해는 막지 못한다(그럴 무기는 락온 없이 맞히기 어렵다).
    ///  - 접근(AI 오너만 — 조종 덮어쓰기): 가장 가까운 날고 있는 참가자 기체 쪽으로 편대 자리(SlotOffset)를 지키며 ApproachSpeed로.
    ///    날고 있는 기체가 없으면 AI 평소대로(작전 지역 쪽).
    /// 공개: 락온 마커 · ECM을 켜고 사격 · 피해를 되돌리고 조종 덮어쓰기를 푼다 — 그 뒤는 평소 에이스 교전.
    [UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
    public class ACO_Ace8294 : ACO_AceBase
    {
        public override int GetAceKind() { return KIND_8294; }
        public override bool CanDisguise() { return true; }
        public override bool IsDisguised() { return _disguised; }
        public override string GetAceName() { return _disguised ? DisguiseLabel : Callsign + " " + Number; }
        public override string GetDisguiseName() { return DisguiseLabel; }

        [Header("이름")]
        public string Callsign = "8294SQ";
        [Tooltip("편대 번호 1~8(Bake가 풀 순서로 넣는다) — 편대 자리도 이 번호로")]
        public int Number = 1;
        [Tooltip("위장 중 HUD 아군 마커 이름")]
        public string DisguiseLabel = "ALLY";
        [Tooltip("정체 공개 직후 마커가 아군(ALLY · 파랑)과 적(빨강)을 번갈아 보이며 흔들리는 시간(초 — 6-387)")]
        public float RevealFlickerTime = 2f;

        [Header("위장 접근 (AI 오너)")]
        [Tooltip("접근 속도 = 기체 최고 속도 × 이 값")]
        public float ApproachSpeedFactor = 0.9f;
        [Tooltip("접근 고도 하한(m) — 플레이어가 낮게 날아도 이보다 위로 온다")]
        public float ApproachMinAltitude = 800f;
        [Tooltip("편대 간격(m) — 생성기 FormationSpacing과 같게")]
        public float SlotSpacing = 150f;

        [Header("참조 (같은 기체 — 빌더/Bake가 넣는다)")]
        public ACO_NPCFighterAI AI;
        public SaccTarget TargetHealth;
        [Tooltip("락온 마커(레이어 29 — AceLockMarker). 살아 있고 드러났을 때만 켠다")]
        public GameObject LockMarker;
        [Tooltip("ECM(적 재머 ACO_EnemyJammer가 붙은 자식). 살아 있고 드러났을 때만 켠다")]
        public GameObject Ecm;
        [Tooltip("Bake가 넣는다")]
        public ACO_Phase8294 Phase;
        [Tooltip("Bake가 넣는다 — C.K.W 호위로 나왔을 때(6-408)는 처음부터 정체를 드러낸 채(위장 없음)")]
        public ACO_PhaseCkw Ckw;

        private bool _started;
        private bool _disguised;
        private bool _wasDisguised;
        private bool _flickPending = true;   // 공개 지지직을 아직 볼 수 있다(6-387)
        private bool _markerOn = true;
        private bool _ecmOn = true;
        private bool _steering;
        private float _steerTimer;
        private float _ckwHoldTimer;   // C.K.W 호위 집결 지점 갱신(오너 — 6-408)
        private bool _ckwEscort;       // 이번 출격이 C.K.W 호위였다 — 페이즈가 끝나도(실패 뒤 남아 있는 동안) 다시 위장하지 않는다. 풀로 들어가면 지운다

        void Start()
        {
            if (_started) { return; }
            _started = true;
            if (!AI) { AI = GetComponentInParent<ACO_NPCFighterAI>(); }
            if (AI && !TargetHealth) { TargetHealth = AI.TargetHealth; }
        }

        void OnDisable()
        {
            RevealFlicker = 0f;
            _flickPending = true;
            // 위장 중 풀로 들어가면 사격 금지를 풀어 둔다(검토 2026-12-02 — 부활은 물러나기 중일 때만 HoldFire를 끈다. 다음에 켜질 때 첫 프레임이 이미 공개면 사격 금지가 남았다)
            if (_wasDisguised && AI != null && !AI.Retreating) { AI.HoldFire = false; }
            _disguised = false;
            _wasDisguised = false;
            _steering = false;
            _ckwEscort = false;
        }

        /// 살아 있는가(체력 동기화 — 모든 화면).
        public bool IsAliveNow() { return AI != null && AI.IsAlive() && (TargetHealth == null || TargetHealth.Health > 0f); }

        public Vector3 GetPosition() { return AI != null ? AI.transform.position : transform.position; }

        void Update()
        {
            if (!_started) { Start(); }
            bool alive = IsAliveNow();
            // 페이즈가 없거나(연결 안 됨) 드러났으면 위장하지 않는다. C.K.W 호위로 나온 출격은 페이즈가 끝나도(실패 뒤 남는 30초) 드러난 채로
            if (!_ckwEscort && alive && Ckw != null && Ckw.IsEscortLive()) { _ckwEscort = true; }
            bool disguised = alive && Phase != null && !Phase.IsRevealed() && !_ckwEscort;
            _disguised = disguised;
            // 공개 지지직(6-387): 동기화된 공개 시각에서 RevealFlickerTime초 동안(늦게 들어온 화면은 남은 만큼)
            // 위장 중 · 켜질 때만 다시 볼 준비를 하고, 지지직이 끝났거나 해당 없으면 더 묻지 않는다(매 프레임 페이즈를 부르지 않게)
            float flick = 0f;
            if (disguised) { _flickPending = true; }
            else if (_flickPending && alive && Phase != null && RevealFlickerTime > 0f)
            {
                int since = Phase.GetRevealSinceMs();
                float span = RevealFlickerTime * 1000f;
                if (since >= 0 && since < span) { flick = 1f - since / span; }
                else { _flickPending = false; }
            }
            RevealFlicker = flick;
            SetMarker(alive && !disguised);
            SetEcm(alive && !disguised && !_ckwEscort);   // 6-428(사용자 2026-12-07): C.K.W 호위는 재밍하지 않는다 — 호위전 내내 락온 ×0.5가 걸렸다
            if (TargetHealth && TargetHealth.DisableBulletHitEvent != disguised) { TargetHealth.DisableBulletHitEvent = disguised; }
            if (AI)
            {
                // 사격 금지: 위장 중엔 매 프레임 켠다, 드러나는 순간 한 번 푼다(물러나기 중이면 그대로 — 6-333). 풀로 들어갈 때도 푼다(OnDisable)
                if (disguised) { AI.HoldFire = true; }
                else if (_wasDisguised && !AI.Retreating) { AI.HoldFire = false; }
            }
            _wasDisguised = disguised;
            if (AI == null || !Networking.IsOwner(AI.gameObject))
            {
                if (_steering && AI != null) { AI.SteerOverride = false; }   // 위장 중 오너를 넘겼다 — 내 조종 덮어쓰기를 남기지 않는다
                _steering = false;
                return;
            }
            if (disguised)
            {
                OwnerKeepHealth();
                OwnerApproach();
            }
            else if (_steering)
            {
                _steering = false;
                AI.SteerOverride = false;
            }
            // C.K.W 호위(6-408 — 사용자 2026-12-05): 표적이 없을 때 도는 집결 지점을 C.K.W 앞 · 위로 계속 옮긴다(교전 중엔 집결 지점을 쓰지 않으므로 그대로 둬도 된다 — 놓치면 그때의 C.K.W 곁으로 돌아온다)
            // _ckwEscort를 먼저 본다: CanEscort는 페이즈 진행 중일 때만 참이고 그때는 위에서 _ckwEscort가 켜져 있다 — 일반 8294SQ 페이즈에서 매 프레임 C.K.W 페이즈를 부르지 않게(검토 2026-12-07)
            if (_ckwEscort && !disguised && alive && Ckw != null && !AI.Retreating && Ckw.CanEscort())
            {
                _ckwHoldTimer -= Time.deltaTime;
                if (_ckwHoldTimer <= 0f)
                {
                    _ckwHoldTimer = 2f;
                    AI.SetMissionHold(Ckw.GetEscortPoint());
                }
            }
        }

        private void SetMarker(bool on)
        {
            if (_markerOn == on || !LockMarker) { return; }
            _markerOn = on;
            LockMarker.SetActive(on);
        }

        private void SetEcm(bool on)
        {
            if (_ecmOn == on || !Ecm) { return; }
            _ecmOn = on;
            Ecm.SetActive(on);
        }

        // ───────────── 오너 ─────────────

        /// 위장 중 피해 무효: 줄어든 체력을 바로 가득 채운다(체력 오너).
        private void OwnerKeepHealth()
        {
            if (TargetHealth == null || !Networking.IsOwner(TargetHealth.gameObject)) { return; }
            if (TargetHealth.Health > 0f && TargetHealth.Health < TargetHealth.FullHealth)
            {
                TargetHealth.Health = TargetHealth.FullHealth;
                TargetHealth.SendNetworkUpdate();
            }
        }

        /// 위장 접근: 가장 가까운 날고 있는 참가자 기체 + 편대 자리(내 기수 방향 기준)로. 0.25초마다 방향을 다시 잡는다.
        private void OwnerApproach()
        {
            _steerTimer -= Time.deltaTime;
            if (_steerTimer > 0f && _steering) { return; }
            _steerTimer = 0.25f;
            Vector3 me = AI.transform.position;
            if (Phase == null || !Phase.FindNearestFlying(me))
            {
                if (_steering) { _steering = false; AI.SteerOverride = false; }
                return;
            }
            Vector3 player = Phase.NearestFlyingPos;
            Vector3 flat = player - me;
            flat.y = 0f;
            if (flat.sqrMagnitude < 1f) { flat = AI.transform.forward; flat.y = 0f; }
            if (flat.sqrMagnitude < 0.0001f) { flat = Vector3.forward; }
            Quaternion heading = Quaternion.LookRotation(flat.normalized, Vector3.up);
            Vector3 goal = player + heading * SlotOffset(Number - 1);
            goal.y = Mathf.Max(goal.y, ApproachMinAltitude);
            Vector3 dir = goal - me;
            if (dir.sqrMagnitude < 1f) { dir = AI.transform.forward; }
            AI.OverrideDirection = dir.normalized;
            AI.OverrideSpeed = AI.Flight != null ? AI.Flight.MaxSpeed * ApproachSpeedFactor : 0f;
            AI.SteerOverride = true;
            _steering = true;
        }

        /// 편대 자리(기수 기준, 0 = 편대장) — ACO_MissionGenerator.SquadOffset과 같은 모양(앞 4기 핑거 포, 뒤 4기 왼쪽 뒤 · 조금 위).
        private Vector3 SlotOffset(int slot)
        {
            float s = SlotSpacing;
            int k = slot % 4;
            Vector3 o = Vector3.zero;
            if (k == 1) { o = new Vector3(-s, 0f, -s); }
            else if (k == 2) { o = new Vector3(s, 0f, -s); }
            else if (k == 3) { o = new Vector3(s * 2f, 0f, -s * 2f); }
            if (slot >= 4) { o += new Vector3(-s * 3f, 40f, -s * 3f); }
            return o;
        }
    }
}
