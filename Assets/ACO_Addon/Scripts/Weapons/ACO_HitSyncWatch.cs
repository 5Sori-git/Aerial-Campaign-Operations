using UdonSharp;
using UnityEngine;
using VRC.SDK3.UdonNetworkCalling;
using VRC.SDKBase;
using VRC.Udon.Common.Interfaces;
using SaccFlightAndVehicles;

namespace ACO
{
    /// 유령 표적 복구(6-384 — 씬에 하나, 동기화 없음). 내 화면엔 살아 있는데 소유자(방장 등) 화면에선 이미 죽은 표적은 내 피해를 소유자가 버리고
    /// 아무것도 다시 보내지 않아, 내 화면에 '맞아도 안 죽는' 유령으로 남는다(늦게 들어오거나 동기화를 놓친 화면).
    /// 무장(기총 · 미사일 · 폭탄 · 레이저 · 지원 폭격 · CIC)이 남의 표적을 맞힐 때 Note로 알리면, 그 순간의 마지막 동기화 시각을 적어 두고 WaitTime 뒤 한 번 본다:
    /// 그사이 소유자 동기화가 왔으면(피해가 들어가면 소유자가 곧바로 체력을 보낸다) 정상, 안 왔으면 소유자에게 '지금 체력을 다시 보내기'(SaccTarget.SendNetworkUpdate)를
    /// 한 번 요청한다 — 소유자 값이 0이면 내 화면도 격침으로 정리되고, 살아 있으면 진짜 체력으로 맞춰진다. 표적당 요청은 RequestCooldown초에 한 번.
    /// Update 없음 — 기다리는 표적이 있을 때만 1초 간격 지연 이벤트로 확인하고 비면 멈춘다. 대기 목록 SLOTS칸(가득 차면 가장 오래된 것을 밀어낸다).
    /// 소유자가 SendNetworkUpdate를 받을 때 체력 0이고 RespawnDelay > 0이면 SAV가 자동 부활을 걸므로, 그런 표적(NPC는 모두 0)엔 요청하지 않는다.
    /// 요청은 SaccTarget에 직접 보내지 않고 이 스크립트의 NetResync(표적 번호 — Bake가 씬의 SaccTarget을 Targets에 모은다)로 모두에게 보내, 소유자 화면이 검사한 뒤 부른다:
    /// 소유자 화면에서 그 표적이 꺼져 있거나 SaccTarget.Start 전(TargetAnimator 없음)이면 SendNetworkUpdate → OnDeserialization이 예외로 SaccTarget을 멈추게 해(모두에게 진짜 무적) 부르지 않는다(검토 2026-12-02).
    /// 요청 전, 그 표적의 마지막 공격자가 나면 지운다 — 다시 보내기로 체력 0이 오면 미션 기록이 유령을 쏜 나를 격추자로 적던 것(검토 2026-12-02).
    [UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
    public class ACO_HitSyncWatch : UdonSharpBehaviour
    {
        [Tooltip("맞힌 뒤 소유자 동기화를 기다리는 시간(초) — SAV가 남의 피해를 모아 보내는 시간 + 왕복보다 넉넉히")]
        public float WaitTime = 3f;
        [Tooltip("같은 표적에 다시 요청하기까지(초)")]
        public float RequestCooldown = 5f;
        [Tooltip("씬의 SaccTarget 전부(Bake) — 다시 보내기 요청의 표적 번호")]
        public SaccTarget[] Targets;

        private const int SLOTS = 16;   // 범위 피해 한 번에 여러 표적을 맞히므로 넉넉히(검토 2026-12-02 — 8칸이면 먼저 맞힌 표적이 확인 없이 밀려났다)
        private SaccTarget[] _t = new SaccTarget[SLOTS];
        private float[] _sync = new float[SLOTS];   // 맞힌 순간 표적의 마지막 동기화 시각(SaccTarget.lastUpdateTime)
        private float[] _due = new float[SLOTS];
        private SaccTarget[] _cdT = new SaccTarget[SLOTS];   // 최근에 요청한 표적(쿨다운)
        private float[] _cdUntil = new float[SLOTS];
        private int _cdNext;
        private bool _scheduled;

        /// 무장이 남의 표적을 맞힐 때(쏜 사람 화면). 내 표적 · 내 화면에서 죽은 표적 · 꺼진 표적은 무시.
        public void Note(SaccTarget t)
        {
            if (t == null || !t.gameObject.activeInHierarchy || t.Health <= 0f) { return; }
            if (Networking.IsOwner(t.gameObject)) { return; }
            float now = Time.time;
            int free = -1;
            int oldest = 0;
            for (int i = 0; i < SLOTS; i++)
            {
                if (_t[i] == t) { return; }   // 이미 기다리는 중 — 처음 맞힌 시각 그대로
                if (_t[i] == null) { if (free < 0) { free = i; } }
                else if (_due[i] < _due[oldest] || _t[oldest] == null) { oldest = i; }
            }
            for (int i = 0; i < SLOTS; i++) { if (_cdT[i] == t && now < _cdUntil[i]) { return; } }
            object lu = t.GetProgramVariable("lastUpdateTime");
            int k = free >= 0 ? free : oldest;
            _t[k] = t;
            _sync[k] = lu != null ? (float)lu : 0f;
            _due[k] = now + WaitTime;
            if (!_scheduled)
            {
                _scheduled = true;
                SendCustomEventDelayedSeconds(nameof(_Check), 1f);
            }
        }

        public void _Check()
        {
            _scheduled = false;
            float now = Time.time;
            bool pending = false;
            for (int i = 0; i < SLOTS; i++)
            {
                SaccTarget t = _t[i];
                if (t == null) { continue; }
                if (now < _due[i]) { pending = true; continue; }
                _t[i] = null;
                if (!t.gameObject.activeInHierarchy || t.Health <= 0f || Networking.IsOwner(t.gameObject)) { continue; }
                object lu = t.GetProgramVariable("lastUpdateTime");
                if (lu != null && (float)lu > _sync[i] + 0.001f) { continue; }   // 소유자 동기화가 왔다 — 정상
                if (t.RespawnDelay > 0f) { continue; }   // 소유자가 체력 0이면 SAV가 자동 부활을 건다 — 요청하지 않는다
                int idx = IndexOf(t);
                if (idx < 0) { continue; }   // Bake 목록에 없는 표적
                _cdT[_cdNext] = t;
                _cdUntil[_cdNext] = now + RequestCooldown;
                _cdNext = (_cdNext + 1) % SLOTS;
                if (Utilities.IsValid(t.LastHitByPlayer) && t.LastHitByPlayer.isLocal) { t.LastHitByPlayer = null; }   // 유령을 쏜 나를 격추자로 적지 않게
                SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetResync), idx);
                VRCPlayerApi o = Networking.GetOwner(t.gameObject);
                Debug.Log("[ACO_SYNC] 유령 의심 — 다시 보내기 요청: " + t.gameObject.name + " 내 화면 체력 " + t.Health.ToString("F0") + "/" + t.FullHealth.ToString("F0")
                    + ", 맞힌 뒤 " + WaitTime.ToString("F0") + "초 동안 동기화 없음, 오너 " + (Utilities.IsValid(o) ? o.displayName : "?"));
            }
            if (pending && !_scheduled)
            {
                _scheduled = true;
                SendCustomEventDelayedSeconds(nameof(_Check), 1f);
            }
        }

        private int IndexOf(SaccTarget t)
        {
            if (Targets == null) { return -1; }
            for (int i = 0; i < Targets.Length; i++) { if (Targets[i] == t) { return i; } }
            return -1;
        }

        /// 다시 보내기 요청(모든 화면이 받고 그 표적의 소유자 화면만 한다): 켜져 있고 SaccTarget이 시작된 표적만 지금 체력을 다시 보낸다.
        /// 받는 쪽이 하는 일은 자기 값을 다시 보내는 것뿐이라 누가 불러도 상태가 바뀌지 않는다.
        [NetworkCallable]
        public void NetResync(int idx)
        {
            if (Targets == null || idx < 0 || idx >= Targets.Length) { return; }
            SaccTarget t = Targets[idx];
            if (t == null || !t.gameObject.activeInHierarchy || !Networking.IsOwner(t.gameObject)) { return; }
            if (t.GetProgramVariable("TargetAnimator") == null || t.FullHealth <= 0f) { return; }   // Start 전 — 부르면 SaccTarget이 멈춘다
            if (t.RespawnDelay > 0f && t.Health <= 0f) { return; }
            t.SendNetworkUpdate();
        }
    }
}
