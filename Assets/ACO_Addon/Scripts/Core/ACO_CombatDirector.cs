using UdonSharp;
using UnityEngine;

namespace ACO
{
    /// 전장 지휘. 한 타겟을 동시에 공격하는 NPC 수(공격 정원)를 제한하고, 오래 붙어 있던 NPC를 대기 중인 NPC와 교대시킨다.
    /// 정원이 없으면 탐지 범위 안의 NPC가 전부 한 플레이어에게 몰려 PvE가 성립하지 않는다(테스트 로그: 수신 상태의 91%가 추격 모드).
    ///
    /// 동기화하지 않는다. 판단은 각 NPC의 오너가 자기 화면에서 하고, 근거가 되는 다른 NPC의 모드/타겟은
    /// ACO_NPCFighterAI가 이미 동기화하고 있으므로 추가 트래픽이 없다. 오너가 여럿으로 나뉘어도 그대로 동작한다
    /// (같은 순간 두 오너가 동시에 자리를 차지하면 잠깐 정원을 1 넘을 수 있지만, 교대 시 다시 맞춰진다).
    ///
    /// Update가 없다. NPC가 타겟을 재탐색할 때만 호출한다.
    ///
    /// 집계(2026-11-30 — 미션 중 프레임 드랍): 예전엔 묻는 NPC마다 Fighters 51기를 다 돌며 IsAttacking을 물었다 — 추격 중인 NPC가 매 프레임 묻고
    /// (ShouldStepDown) 대기 NPC는 후보마다 물어(IsTargetFull) 오너 화면에서 프레임당 수천 번의 교차 호출이 됐다. 이제 NPC 상태를 한 번에 읽어
    /// 표적별 공격 · 대기 수를 세어 두고(CountRefreshInterval마다, 또는 NPC 상태가 바뀌면 다음 질문 때) 질문엔 그 수로 답한다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
    public class ACO_CombatDirector : UdonSharpBehaviour
    {
        [Header("공격 정원")]
        [Tooltip("한 타겟을 동시에 공격할 수 있는 NPC 수. 나머지는 타겟 주위에서 선회하며 차례를 기다린다")]
        public int MaxAttackersPerTarget = 2;
        [Tooltip("공격을 이 시간(초) 이상 계속한 NPC는 대기 중인 NPC가 있으면 자리를 넘긴다. 0이면 교대하지 않는다")]
        public float MaxEngageTime = 30f;
        [Tooltip("자리를 넘긴 NPC가 다시 공격을 신청하기까지 기다리는 시간(초)")]
        public float YieldCooldown = 10f;
        [Tooltip("타겟을 고를 때 정원이 찬 타겟에 더하는 거리(m). 클수록 플레이어가 여럿이면 NPC가 고르게 흩어진다")]
        public float FullTargetPenalty = 1500f;

        [Header("대기 선회 / 자기 방어 (모든 NPC 공통)")]
        [Tooltip("차례를 기다릴 때 타겟 주위를 도는 반경(m). 각 NPC의 LoseTargetRange 80%를 넘으면 그 NPC에선 자동으로 줄인다(타겟을 놓치지 않게)")]
        public float WaitOrbitRadius = 2500f;
        [Tooltip("대기 선회 고도 = 타겟 고도 + 이 값(m)")]
        public float WaitAltitudeAboveTarget = 400f;
        [Tooltip("대기 중이라도 타겟이 이 거리(m) 안으로 들어오면 정원과 무관하게 교전한다")]
        public float DefendDistance = 800f;

        [Header("집계")]
        [Tooltip("표적별 공격 · 대기 수를 다시 세는 주기(초). NPC 모드 · 표적이 바뀌면 이 주기를 기다리지 않고 다음 질문 때 다시 센다")]
        public float CountRefreshInterval = 0.1f;
        [Tooltip("간격 유지(SeparationFor)에 쓰는 NPC 위치를 다시 읽는 주기(초). 예전엔 NPC마다 0.2초마다 다른 NPC 51기를 직접 읽었다")]
        public float PositionRefreshInterval = 0.2f;

        [Header("에디터 시각화 (게임에는 영향 없음)")]
        [Tooltip("씬 뷰에 공격/대기 흐름을 그린다. 플레이 모드에서 각 NPC의 실제 상태를 읽어 표시한다(ACO_CombatDirectorGizmo)")]
        public bool ShowGizmos = true;
        [Tooltip("NPC/타겟 머리 위에 모드·순번·시간 라벨을 표시한다")]
        public bool ShowLabels = true;

        [Header("참조")]
        [Tooltip("빌드 시 ACO_SceneBaker가 자동으로 채운다. 수동: ACO → Bake NPC References")]
        public ACO_NPCFighterAI[] Fighters;

        // ───────────── 집계 ─────────────
        // NPC마다 GetDirectorState() 한 값: -1 = 세지 않음, 아니면 표적 * 4 + 1(공격 중) / 2(바로 투입 가능한 대기).
        private int[] _state;
        private int[] _atkCount = new int[0];
        private int[] _waitCount = new int[0];
        private float _nextCount;
        private bool _countDirty = true;

        /// NPC 모드 · 표적 · 생사가 바뀌었다(ACO_NPCFighterAI.MarkNetDirty) — 다음 질문 때 다시 센다.
        public void MarkDirty() { _countDirty = true; }

        private void RefreshCounts()
        {
            if (Fighters == null) { return; }
            float now = Time.time;
            if (!_countDirty && now < _nextCount && _state != null) { return; }
            _countDirty = false;
            _nextCount = now + CountRefreshInterval;
            EnsureSlots();
            int n = _state.Length;
            for (int i = 0; i < n; i++)
            {
                ACO_NPCFighterAI f = Fighters[i];
                int s = f != null ? f.GetDirectorState() : -1;
                int old = _state[i];
                if (s == old) { continue; }
                if (old >= 0) { Bump(old, -1); }
                if (s >= 0) { Bump(s, 1); }
                _state[i] = s;
            }
        }

        private Vector3[] _pos;
        private bool[] _act;
        private float _nextPos;

        /// NPC마다 자리 번호(DirectorSlot)를 주고 집계 배열을 만든다(처음 한 번).
        private void EnsureSlots()
        {
            int n = Fighters.Length;
            if (_state != null && _state.Length == n) { return; }
            _state = new int[n];
            _pos = new Vector3[n];
            _act = new bool[n];
            _atkCount = new int[0];
            _waitCount = new int[0];
            _nextPos = 0f;
            for (int i = 0; i < n; i++)
            {
                _state[i] = -1;
                if (Fighters[i] != null) { Fighters[i].DirectorSlot = i; }
            }
        }

        /// 간격 유지 벡터(ACO_NPCFighterAI.ComputeSeparation과 같은 식) — 다른 NPC 위치는 PositionRefreshInterval마다 한 번 읽어 모두가 같이 쓴다.
        /// 적 NPC의 Neighbors(Bake)는 이 Fighters에서 자기만 뺀 목록과 같다.
        public Vector3 SeparationFor(ACO_NPCFighterAI self, Vector3 myPos, float radius)
        {
            Vector3 sum = Vector3.zero;
            if (Fighters == null || radius <= 0f) { return sum; }
            EnsureSlots();
            float now = Time.time;
            int n = _state.Length;
            if (now >= _nextPos)
            {
                _nextPos = now + PositionRefreshInterval;
                for (int i = 0; i < n; i++)
                {
                    ACO_NPCFighterAI f = Fighters[i];
                    bool a = f != null && f.IsActiveFighter();
                    _act[i] = a;
                    if (a) { _pos[i] = f.transform.position; }
                }
            }
            int me = self != null ? self.DirectorSlot : -1;
            if (me >= 0 && me < n && _act[me]) { myPos = _pos[me]; }   // 내 자리도 같은 순간(스냅샷)으로 — 서로 다른 시각을 비교하면 앞뒤 기체가 엉뚱하게 밀렸다(2026-11-30 검토)
            float radiusSq = radius * radius;
            for (int i = 0; i < n; i++)
            {
                if (!_act[i] || i == me) { continue; }
                Vector3 away = myPos - _pos[i];
                float distSq = away.sqrMagnitude;
                if (distSq >= radiusSq || distSq < 0.0001f) { continue; }
                float dist = Mathf.Sqrt(distSq);
                sum += (away / dist) * (1f - dist / radius);
            }
            return sum;
        }

        private void Bump(int s, int d)
        {
            int t = s >> 2;
            if (t >= _atkCount.Length)
            {
                int size = Mathf.Max(t + 1, Mathf.Max(_atkCount.Length * 2, 64));
                int[] a = new int[size];
                int[] w = new int[size];
                for (int i = 0; i < _atkCount.Length; i++) { a[i] = _atkCount[i]; w[i] = _waitCount[i]; }
                _atkCount = a;
                _waitCount = w;
            }
            if ((s & 1) != 0) { _atkCount[t] += d; }
            else { _waitCount[t] += d; }
        }

        /// except의 집계 상태가 code면 1(빼야 한다).
        private int Self(ACO_NPCFighterAI except, int code)
        {
            if (except == null || _state == null) { return 0; }
            int k = except.DirectorSlot;
            return k >= 0 && k < _state.Length && _state[k] == code ? 1 : 0;
        }

        /// 이 타겟을 공격 중(추격 또는 이탈 후 재진입 대기)인 NPC 수. except는 세지 않는다.
        public int CountAttackers(int targetIdx, ACO_NPCFighterAI except)
        {
            if (targetIdx < 0 || Fighters == null) { return 0; }
            RefreshCounts();
            if (targetIdx >= _atkCount.Length) { return 0; }
            return _atkCount[targetIdx] - Self(except, targetIdx * 4 + 1);
        }

        /// 자리가 비어 있고, 이 NPC보다 먼저 기다린 NPC들에게 돌아갈 몫을 빼고도 남으면 공격할 수 있다.
        /// 순서를 안 지키면 빈자리를 먼저 확인한 NPC가 가져가서, 시뮬레이션에서 600초 동안 한 번도 공격하지 못한 NPC가 생겼다.
        /// 대기 시작 시각은 로컬 시간이라 같은 오너의 NPC끼리만 비교한다.
        public bool CanAttack(ACO_NPCFighterAI requester, int targetIdx)
        {
            int free = Mathf.Max(MaxAttackersPerTarget, 1) - CountAttackers(targetIdx, requester);
            if (free <= 0) { return false; }
            if (requester == null || Fighters == null || !requester.IsWaitingOn(targetIdx)) { return true; }

            // 나 말고 기다리는 NPC가 없으면 순서를 볼 필요가 없다
            if (targetIdx >= _waitCount.Length || _waitCount[targetIdx] - Self(requester, targetIdx * 4 + 2) <= 0) { return true; }
            float myStart = requester.GetWaitStartTime();
            int code = targetIdx * 4 + 2;
            int ahead = 0;
            for (int i = 0; i < _state.Length; i++)
            {
                if (_state[i] != code) { continue; }
                ACO_NPCFighterAI f = Fighters[i];
                if (f == null || f == requester || !f.IsLocallyOwned()) { continue; }
                if (f.GetWaitStartTime() < myStart) { ahead++; }
            }
            return ahead < free;
        }

        public bool IsTargetFull(int targetIdx, ACO_NPCFighterAI except)
        {
            return CountAttackers(targetIdx, except) >= Mathf.Max(MaxAttackersPerTarget, 1);
        }

        /// 자기 방어로 정원을 넘겨 교전한 뒤 위협이 지나갔으면, 가장 늦게 합류한 공격자가 대기로 돌아간다.
        /// 모두가 "내가 초과분"이라고 판단해 한꺼번에 빠지지 않도록 합류 순서로 한 명만 고른다(같은 오너의 NPC끼리 비교).
        public bool ShouldStepDown(ACO_NPCFighterAI attacker, int targetIdx)
        {
            if (CountAttackers(targetIdx, attacker) < Mathf.Max(MaxAttackersPerTarget, 1)) { return false; }
            if (Fighters == null) { return false; }

            float myTime = attacker.GetEngageTime();
            int code = targetIdx * 4 + 1;
            for (int i = 0; i < _state.Length; i++)
            {
                if (_state[i] != code) { continue; }
                ACO_NPCFighterAI f = Fighters[i];
                if (f == null || f == attacker || !f.IsLocallyOwned()) { continue; }
                if (f.GetEngageTime() < myTime) { return false; }
            }
            return true;
        }

        /// 이 타겟을 기다리는 NPC가 있는지. 없으면 교대할 필요가 없다.
        public bool HasWaiting(int targetIdx, ACO_NPCFighterAI except)
        {
            if (targetIdx < 0 || Fighters == null) { return false; }
            RefreshCounts();
            if (targetIdx >= _waitCount.Length) { return false; }
            return _waitCount[targetIdx] - Self(except, targetIdx * 4 + 2) > 0;
        }
    }
}
