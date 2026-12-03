using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using SaccFlightAndVehicles;

namespace ACO
{
    /// 기총 피해 강화(동기화 없음). SAV 기총 탄(충돌 메시지를 보내는 파티클 — FA-18이면 GunParticle_pilot, 조종사 화면에서만 충돌한다)에 붙는다.
    /// SAV는 탄이 SaccTarget에 맞으면 '10 ÷ 표적 장갑'(탄 오브젝트에 'd:값' 자식이 있으면 그 값)만큼 피해를 준다 — 그 값은 기체에 묶여 있어
    /// 플레이어별 강화를 넣을 수 없다. 그래서 같은 충돌을 이 스크립트도 받아, 같은 규칙의 기본 피해 × (Factor − 1)을 덤으로 준다(장갑 규칙 그대로).
    /// Factor는 기체 강화 확장(ACO_VehicleUpgrades)이 탑승할 때 내 강화(진행도 UP_GUN)로 넣고 내릴 때 1로 돌린다. 플레이어 기체(SaccEntity)는 건드리지 않는다(PvE).
    /// Bake가 플레이어 기체의 기총 탄 파티클에 붙이고 강화 확장에 연결한다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_GunDamageBonus : UdonSharpBehaviour
    {
        [Tooltip("SAV 기총의 무기 종류(작전판 GUN 표시)")]
        public byte WeaponType = 1;
        [Tooltip("유령 표적 복구(6-384 — Bake가 씬의 ACO_HitSyncWatch를 넣는다). 비면 안 한다")]
        public ACO_HitSyncWatch HitWatch;

        /// 강화 배수. 1이면 아무것도 하지 않는다.
        [System.NonSerialized] public float Factor = 1f;

        private float _childDamage = -1f;   // 탄 오브젝트의 'd:값' 자식(없으면 -1 — 표적 장갑으로 계산)
        private bool _started;
        // 무적 의심 복구(2026-12-02): 확인은 0.25초에 한 번(물체와 관계없이 — 한 표적의 여러 콜라이더를 번갈아 맞혀도 매 충돌마다 표적을 찾지 않게, 검토 2026-12-02)
        private const float STALE_CHECK_INTERVAL = 0.25f;
        private float _staleNext;

        void Start()
        {
            if (_started) { return; }
            _started = true;
            for (int i = 0; i < transform.childCount; i++)
            {
                string n = transform.GetChild(i).name;
                if (!n.StartsWith("d:")) { continue; }
                float v;
                if (float.TryParse(n.Substring(2), out v)) { _childDamage = v; }
            }
        }

        void OnParticleCollision(GameObject other)
        {
            if (!other) { return; }
            bool hasBonus = Factor > 1.0001f;
            bool check = Time.time >= _staleNext;
            if (!hasBonus && !check) { return; }   // 강화 덤이 없고 방금 확인한 물체 — 아무것도 안 한다
            Start();
            SaccTarget t = other.GetComponent<SaccTarget>();
            if (!t) { t = other.GetComponentInParent<SaccTarget>(); }
            if (check)
            {
                _staleNext = Time.time + STALE_CHECK_INTERVAL;
                if (t && !t.DisableBulletHitEvent) { FixStaleDead(t); }
            }
            if (!hasBonus) { return; }
            if (!t || t.DisableBulletHitEvent || t.Health <= 0f) { return; }
            float baseDamage = _childDamage >= 0f ? _childDamage : 10f / Mathf.Max(t.ArmorStrength, 0.0001f);
            if (baseDamage > 0f && baseDamage < t.NoDamageBelow) { return; }   // SAV가 무시하는 약한 탄은 덤도 없다
            float bonus = baseDamage * (Factor - 1f);
            if (bonus <= 0f) { return; }
            t.WeaponDamageTarget(bonus, gameObject, WeaponType);
        }

        /// 무적 의심 복구(2026-12-02): 맞은 표적이 이 화면에서 '죽음'으로 잘못 남아 있으면(SaccTarget.dead인데 체력 > 0 — 지난 미션의 격침 상태를 소유자 동기화로 못 지움)
        /// SAV가 이 화면의 피해를 버린다(배는 떠 있는데 내 탄만 안 먹음). 죽음 표시를 풀어(체력 그대로 다시 읽기) 피해가 들어가게 한다. 체력 0이면 진짜 격침 — 그대로.
        private void FixStaleDead(SaccTarget t)
        {
            if (t == null || t.Health <= 0f) { return; }
            object d = t.GetProgramVariable("dead");
            if (d != null && (bool)d)
            {
                t.SendCustomEvent("_onDeserialization");
                VRCPlayerApi o = Networking.GetOwner(t.gameObject);
                Debug.Log("[ACO_SYNC] 무적 의심 복구: " + t.gameObject.name + " 체력 " + t.Health.ToString("F0") + "/" + t.FullHealth.ToString("F0") + ", 오너 " + (Utilities.IsValid(o) ? o.displayName : "?"));
            }
            if (HitWatch != null) { HitWatch.Note(t); }   // 유령 표적 확인(6-384) — 맞힌 뒤 소유자 동기화가 안 오면 다시 보내기 요청
        }
    }
}
