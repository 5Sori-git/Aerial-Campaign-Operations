using UdonSharp;
using UnityEngine;

namespace ACO
{
    /// F형 후방석 미사일(6-362, 로컬 전용 — 동기화 없음). 이 화면의 내가 이 기체 뒷자리(승객석)에 앉아 있는 동안 후방석 모듈(ACO_DFUNC_Missile, HeadAim)을 켠다.
    ///  - 켜면: 뒷자리 사람 자신의 일반 미사일 강화(모듈의 UpgradeFamily)를 적용하고 SetWso(true) — 시선 방향 락온 · 오른쪽 트리거 / 스페이스 발사 · 표적 마커 락온 표시.
    ///  - 내리면: SetWso(false), 강화를 1로 되돌린다(기체는 여럿이 같이 쓰므로 — 조종사 쪽 ACO_VehicleUpgrades와 같은 규칙).
    ///  - 발사 · 탄 소모는 모듈의 발사 이벤트(NetLaunch)로 모든 화면이 같이 하고, 명중 판정은 이벤트를 보낸 뒷자리 화면이 한다(격추 점수도 뒷자리 사람).
    ///  - 앉고 내릴 때 진행도에 알린다(ReportRearSeat — 6-365): 뒷자리 출격 = 보상 50%, 앉아 있는 동안의 격추 = 뒷자리 격추(WSO 칭호) + 누적 격추.
    /// 이 오브젝트는 F형 부품 묶음(뒷좌석 화면 아래)에 있어 E형이면 꺼져 있다. 모듈은 기체 쪽(DFUNC_MSL 옆)에 있다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_WsoWeapon : UdonSharpBehaviour
    {
        [Header("참조 (설치 도구 · Bake가 넣는다)")]
        public ACO_AirframeVariant Airframe;
        [Tooltip("후방석 미사일 모듈(HeadAim)")]
        public ACO_DFUNC_Missile Module;
        [Tooltip("F-14 RIO 피닉스 모듈(6-415 — 형식 프로필 RearPhoenix일 때 Module 대신 켠다)")]
        public ACO_DFUNC_Missile PhoenixModule;
        [Tooltip("진행도(강화 단계) — Bake가 넣는다")]
        public ACO_PlayerProgress Progress;
        [Tooltip("앉았는지 확인하는 간격(초)")]
        public float CheckInterval = 0.1f;

        private bool _on;
        private ACO_DFUNC_Missile _active;   // 지금 켠 모듈(Module 또는 PhoenixModule)
        private float _timer;
        private int _appliedVersion = -1;

        void OnDisable()
        {
            if (_on) { TurnOff(); }
        }

        void Update()
        {
            _timer -= Time.deltaTime;
            if (_timer > 0f) { return; }
            _timer = CheckInterval;
            ACO_DFUNC_Missile want = null;
            if (Airframe != null && Airframe.IsLocalPassenger() && Airframe.RearWeaponAllowed())
            {
                want = Airframe.RearPhoenix() ? PhoenixModule : Module;   // F-14 = RIO 피닉스(6-415)
            }
            if (want != _active)
            {
                if (_on) { TurnOff(); }
                if (want != null)
                {
                    _on = true;
                    _active = want;
                    _appliedVersion = -1;
                    ApplyUpgrades(true);
                    _active.SetWso(true);
                    if (Progress != null) { Progress.ReportRearSeat(true); }   // 뒷자리 출격 · 뒷자리 격추 기록(6-365)
                }
                return;
            }
            if (!_on) { return; }
            // 앉아 있는 동안 강화가 바뀌거나(저장 복원이 늦게 끝남 등) — 다시 맞춘다
            if (Progress != null && Progress.GetVersion() != _appliedVersion) { ApplyUpgrades(true); }
            // 격추(폭발 이벤트) · 조종사 하차로 모듈이 꺼졌다가 다시 켜지면(조종사 재탑승) 다시 켠다
            if (_active.gameObject.activeInHierarchy && !_active.IsWsoActive()) { _active.SetWso(true); }
        }

        private void TurnOff()
        {
            _on = false;
            if (Progress != null) { Progress.ReportRearSeat(false); }
            if (_active == null) { return; }
            _active.SetWso(false);
            ApplyUpgrades(false);
            _active = null;
        }

        /// ACO_VehicleUpgrades.Apply와 같은 계산(탄약 증량 소모품은 특수무장만이라 일반 미사일엔 없다).
        private void ApplyUpgrades(bool on)
        {
            ACO_DFUNC_Missile mod = _active;
            if (mod == null) { return; }
            if (!on || Progress == null || !Progress.IsRestored())
            {
                mod.ApplyUpgrades(1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f);
                _appliedVersion = on && Progress != null && Progress.IsRestored() ? Progress.GetVersion() : -1;
                return;
            }
            _appliedVersion = Progress.GetVersion();
            int f = (int)mod.UpgradeFamily;
            mod.ApplyUpgrades(
                Progress.GetFamilyFactor(f, ACO_PlayerProgress.STAT_DAMAGE),
                Progress.GetFamilyFactor(f, ACO_PlayerProgress.STAT_AMMO),
                Progress.GetFamilyFactor(f, ACO_PlayerProgress.STAT_TURN),
                Progress.GetFamilyFactor(f, ACO_PlayerProgress.STAT_LOCK_SPEED),
                Progress.GetFamilyFactor(f, ACO_PlayerProgress.STAT_LOCK_RANGE),
                Progress.GetFamilyFactor(f, ACO_PlayerProgress.STAT_SEEKER),
                Progress.GetFamilyFactor(f, ACO_PlayerProgress.STAT_BLAST),
                Progress.GetFamilyFactor(f, ACO_PlayerProgress.STAT_RELOAD));
        }
    }
}
