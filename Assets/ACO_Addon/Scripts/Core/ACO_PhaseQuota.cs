using UdonSharp;
using UnityEngine;

namespace ACO
{
    /// 점수 할당량 페이즈(모듈, 동기화 없음) — 페이즈 시작 후 얻은 팀 점수가 목표(QuotaScore × 페이즈 배율)에 닿으면 클리어.
    /// 사냥터(지상 GroundUnits대)와 편대(Fighters기)를 놓지만 무엇을 잡아도 된다 — 표적 마커에 목표 표시를 하지 않는다.
    /// 진행 값 = 얻은 점수(관리자 팀 점수 − 페이즈 시작 점수, 둘 다 동기화) — 오너가 바뀌어도 그대로 이어진다.
    /// 보충(6-348): RefillInterval마다 살아 있는 이 페이즈 목표(지상 · 전투기)의 점수 합이 남은 점수 × RefillMargin보다 작으면
    ///   사냥터 둘레에 지상 RefillGround대(살아 있는 지상 < GroundUnits일 때), 안 되면 전투기 RefillFighters기(살아 있는 전투기 < Fighters일 때)를 더 놓는다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_PhaseQuota : ACO_PhaseModule
    {
        [Header("점수 할당량")]
        [Tooltip("얻어야 하는 점수(페이즈 배율을 곱한다 — 격추 점수도 같은 배율이라 필요한 격추 수는 같다)")]
        public int QuotaScore = 3000;   // 6-307: 1500 → 3000(사냥터도 같이 늘려 밀도 유지)
        [Tooltip("사냥터 지상 유닛 수")]
        public int GroundUnits = 14;    // 6-307: 8 → 14
        [Tooltip("사냥터로 오는 전투기 수")]
        public int Fighters = 4;        // 6-307: 2 → 4

        [Header("보충 (6-348)")]
        [Tooltip("보충을 확인하는 간격(초)")]
        public float RefillInterval = 10f;
        [Tooltip("한 번에 더 놓는 지상 유닛 수(살아 있는 지상이 GroundUnits를 넘지 않게)")]
        public int RefillGround = 4;
        [Tooltip("지상을 놓을 수 없을 때 더 보내는 전투기 수(살아 있는 전투기가 Fighters를 넘지 않게)")]
        public int RefillFighters = 2;
        [Tooltip("살아 있는 목표 점수 합이 남은 점수 x 이 값보다 작으면 보충한다(놓치는 적 여유)")]
        public float RefillMargin = 1.25f;
        [Tooltip("보충 전투기가 나타날 거리(m) — 사냥터 기준")]
        public float RefillFlightDistanceMin = 6000f;
        public float RefillFlightDistanceMax = 12000f;

        private bool _planHasPoint;
        private Vector3 _planPoint;
        private int _planSite = -1;

        // 보충(오너 지역 상태 — 오너가 바뀌면 새 오너가 다시 시작한다)
        private int _refillTag;
        private int _nextRefillMs;
        private bool _hasHuntPoint;
        private Vector3 _huntPoint;

        public override bool IsFeasible(int phaseIndex, Vector3 focus)
        {
            _planHasPoint = false;
            _planSite = -1;
            if (Generator == null || Manager == null) { return false; }
            // 사냥터든 편대든 점수를 얻을 거리가 있으면 된다. 사냥터 자리를 찾았으면 그 자리에.
            bool ground = Generator.CountFreeLandGround() >= 3 && Generator.HasGroundNear(focus, Manager.TargetDistanceMin * 0.5f, Manager.TargetDistanceMax * 0.6f);
            if (ground)
            {
                _planPoint = Generator.GetCheckedPoint();
                _planHasPoint = true;
                _planSite = Generator.FindSiteNear(_planPoint, Manager.SiteNameRadius);
            }
            return ground || Generator.CountFreeFighterUnits() >= 2;
        }

        public override void Begin(int phaseIndex, int tag, Vector3 focus, int now)
        {
            int total = Mathf.Max(Mathf.RoundToInt(QuotaScore * Manager.GetPhaseMultiplier(phaseIndex)), 1);
            Manager.SetModuleProgress(0, total, false);
            if (_planHasPoint) { Generator.RequestDeployObjective(ACO_MissionGenerator.OBJ_HUNT, tag, GroundUnits, -1, _planPoint, -1f, -1f); }
            else { Generator.RequestDeployObjective(ACO_MissionGenerator.OBJ_HUNT, tag, GroundUnits, -1, focus, Manager.TargetDistanceMin * 0.5f, Manager.TargetDistanceMax * 0.6f); }
            Generator.RequestDeployObjective(ACO_MissionGenerator.OBJ_FLIGHT, tag, Fighters, -1, focus, Manager.FlightDistanceMin, Manager.FlightDistanceMax);
            Manager.SetModuleSite(_planHasPoint ? _planSite : -1);
            _hasHuntPoint = _planHasPoint;
            _huntPoint = _planPoint;
            _refillTag = tag;
            _nextRefillMs = now + RefillMs();
            _planHasPoint = false;
        }

        public override int Tick(int now)
        {
            int total = Manager.GetObjectiveTotal();
            int earned = Manager.GetTeamScore() - Manager.GetPhaseScoreStart();
            Manager.SetModuleProgress(earned, total, false);
            if (total > 0 && earned >= total) { return RESULT_CLEAR; }
            int tag = Manager.GetActiveTag();
            if (tag != _refillTag)
            {
                // 이 화면이 이 페이즈를 처음 맡았다(오너가 바뀜) — 사냥터 자리는 모르니 보충 때 다시 찾는다
                _refillTag = tag;
                _hasHuntPoint = false;
                _nextRefillMs = now + RefillMs();
            }
            if (tag != 0 && total > 0 && now - _nextRefillMs >= 0)
            {
                _nextRefillMs = now + RefillMs();
                Refill(tag, total - earned);
            }
            return RESULT_RUNNING;
        }

        private int RefillMs() { return Mathf.RoundToInt(Mathf.Max(RefillInterval, 5f) * 1000f); }

        /// 살아 있는 목표 점수가 남은 점수에 모자라면 한 묶음 더 놓는다(지상 먼저, 안 되면 전투기).
        private void Refill(int tag, int remaining)
        {
            int aliveScore = 0;
            int aliveGround = 0;
            int aliveFighters = 0;
            int c = ACO_MissionGenerator.CAT_GROUND;
            int n = Generator.GetUnitCount(c);
            for (int i = 0; i < n; i++)
            {
                if (!Generator.IsUnitUsed(c, i) || Generator.GetUnitTag(c, i) != tag || Generator.IsUnitDestroyed(c, i)) { continue; }
                aliveGround++;
                aliveScore += Mathf.Max(Manager.GetKillScore(c, i), 0);
            }
            c = ACO_MissionGenerator.CAT_FIGHTER;
            n = Generator.GetUnitCount(c);
            for (int i = 0; i < n; i++)
            {
                if (!Generator.IsUnitUsed(c, i) || Generator.GetUnitTag(c, i) != tag || Generator.IsUnitDestroyed(c, i)) { continue; }
                if (Generator.Fighters != null && i < Generator.Fighters.Length && Generator.Fighters[i] != null && Generator.Fighters[i].Retreating) { continue; }
                aliveFighters++;
                aliveScore += Mathf.Max(Manager.GetKillScore(c, i), 0);
            }
            if (aliveScore >= remaining * Mathf.Max(RefillMargin, 1f)) { return; }

            if (aliveGround < GroundUnits && RefillGround > 0 && Generator.CountFreeLandGround() > 0)
            {
                if (!_hasHuntPoint && Generator.HasGroundNear(Manager.GetPlayerCenter(), Manager.TargetDistanceMin * 0.5f, Manager.TargetDistanceMax * 0.6f))
                {
                    _huntPoint = Generator.GetCheckedPoint();
                    _hasHuntPoint = true;
                }
                if (_hasHuntPoint)
                {
                    int g = Mathf.Min(RefillGround, GroundUnits - aliveGround);
                    Debug.Log("[ACO] 점수벌기 보충: 지상 " + g + "대 (남은 " + remaining + ", 살아 있는 목표 " + aliveScore + "점)");
                    Generator.RequestDeployObjective(ACO_MissionGenerator.OBJ_HUNT_MORE, tag, g, -1, _huntPoint, -1f, -1f);
                    return;
                }
            }
            if (aliveFighters < Fighters && RefillFighters > 0 && Generator.CountFreeFighterUnits() > 0)
            {
                int f = Mathf.Min(RefillFighters, Fighters - aliveFighters);
                Vector3 center = _hasHuntPoint ? _huntPoint : Manager.GetPlayerCenter();
                Debug.Log("[ACO] 점수벌기 보충: 전투기 " + f + "기 (남은 " + remaining + ", 살아 있는 목표 " + aliveScore + "점)");
                Generator.RequestDeployObjective(ACO_MissionGenerator.OBJ_FLIGHT_MORE, tag, f, -1, center, RefillFlightDistanceMin, RefillFlightDistanceMax);
            }
        }

        public override bool MarksObjectiveTag() { return false; }

        public override string GetDescription()
        {
            if (Description.Length > 0) { return Description; }
            return "EARN " + (Manager != null ? Manager.GetObjectiveTotal() : QuotaScore).ToString("N0") + " POINTS";
        }

        public override string GetProgressText()
        {
            if (Manager == null) { return ""; }
            return Manager.GetObjectivesDone().ToString("N0") + "/" + Manager.GetObjectiveTotal().ToString("N0");
        }
    }
}
