using UdonSharp;
using UnityEngine;
using VRC.SDK3.Components;
using VRC.SDKBase;

namespace ACO
{
    /// 자판기 음료 캔 하나(6-452). 위치는 VRCObjectSync, 상태(재고 · 배출구 · 꺼냄 · 마신 모금 · MMP)는 자판기(ACO_VendingDrinks)의 동기화 배열이 정한다.
    /// 이 스크립트는 픽업 이벤트를 자판기에 넘기고, 자판기가 시키는 대로 모양(캔 · 찌그러진 캔 · MMP 탄두) · 소리 · 자리를 바꾼다.
    ///  - 재고 상태: 렌더러 · 콜라이더 끔, 잡을 수 없음(자판기 안 보관 자리).
    ///  - 물리 충돌 없음(2026-12-09 사용자 "기체랑 충돌 판정 나면 큰일", "그냥 트리거에 키네마틱으로"): 콜라이더는 늘 트리거, Rigidbody는 늘 키네마틱.
    ///    기체 충돌체가 함내 바닥과 같은 Default 층이라 층으로는 못 가르고, SAV는 충돌 충격량으로 피해를 준다.
    ///    그래서 놓으면 떨어지지 않고 놓은 자리에 그대로 떠 있다(회수는 자판기 주인이 시간으로).
    ///  - 조종석 · 후방석에서 놓으면 자판기로 돌려보낸다.
    ///  - 뚜껑(6-454): 따는 고리(Tab) · 구멍 덮개(Mouth)를 돌린다. 따는 순간(첫 모금)은 모두의 화면에서 0.55초 움직이고, 그 밖(늦게 들어옴 · 동기화)은 딴 자세로 바로 놓는다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
    public class ACO_DrinkCan : UdonSharpBehaviour
    {
        public ACO_VendingDrinks Machine;
        public int Index;
        public VRCPickup Pickup;
        [Tooltip("캔 · 찌그러진 캔 콜라이더(캡슐, 트리거)")]
        public Collider CanCollider;
        [Tooltip("MMP 탄두 콜라이더(캡슐, 트리거 — 더 길다)")]
        public Collider MmpCollider;
        public GameObject FullModel;
        public GameObject EmptyModel;
        public GameObject MmpModel;
        public AudioSource Audio;
        [Tooltip("따는 고리(피벗 = 리벳). x축 +각도로 고리 끝이 들린다")]
        public Transform Tab;
        [Tooltip("구멍 덮개(피벗 = 경첩). x축 +각도로 캔 안으로 꺾인다")]
        public Transform Mouth;

        private const float OPEN_TIME = 0.55f;
        private const float TAB_OPEN = 10f;      // 딴 뒤(고리는 거의 눕는다)
        private const float TAB_LIFT = 65f;      // 따는 중 가장 높이
        private const float MOUTH_OPEN = 85f;

        private VRCObjectSync _sync;
        private bool _shown;            // 프리팹은 재고 상태(숨김)로 만든다
        private bool _mmp;
        private int _sips;              // ACO_VendingDrinks.SIP_* (0 안 땀 · 1 땀 · 2 ~ 4 마심 · 5 찌그러뜨림)
        private float _nextUse;
        private int _lid;               // 0 닫힘, 1 따는 중, 2 땀
        private float _lidT0;
        private bool _lidTicking;

        void Start()
        {
            _sync = (VRCObjectSync)GetComponent(typeof(VRCObjectSync));
        }

        // ───────────── 자판기가 부른다 ─────────────

        /// 모양 정하기(모두의 화면 — 동기화 배열을 받을 때마다).
        public void _Apply(bool shown, bool mmp, int sips)
        {
            if (_shown == shown && _mmp == mmp && _sips == sips) { return; }
            _shown = shown;
            _mmp = mmp;
            _sips = sips;
            bool opened = sips >= ACO_VendingDrinks.SIP_OPEN;
            bool empty = sips >= ACO_VendingDrinks.SIP_EMPTY;
            if (!opened) { _lid = 0; _Pose(0f, 0f); }
            else if (_lid == 0) { _lid = 2; _Pose(TAB_OPEN, MOUTH_OPEN); }
            if (FullModel) { FullModel.SetActive(shown && !mmp && !empty); }
            if (EmptyModel) { EmptyModel.SetActive(shown && !mmp && empty); }
            if (MmpModel) { MmpModel.SetActive(shown && mmp); }
            if (CanCollider) { CanCollider.enabled = shown && !mmp; }
            if (MmpCollider) { MmpCollider.enabled = shown && mmp; }
            if (Pickup)
            {
                if (!shown && Pickup.IsHeld) { Pickup.Drop(); }
                Pickup.pickupable = shown;
                // 따기 → 마시기(세 번) → 다 마신 뒤 한 번 더 = 찌그러뜨리기
                Pickup.UseText = mmp ? "?" : (empty ? "" : (sips >= ACO_VendingDrinks.SIP_DRAINED ? "CRUSH" : (opened ? "DRINK" : "OPEN")));
            }
        }

        /// 누가 들고 있다(원격 플레이어가 든 것도 — 자판기 주인이 회수 시간을 잴 때).
        public bool _IsHeld()
        {
            if (!Pickup) { return false; }
            return Pickup.IsHeld || Utilities.IsValid(Pickup.currentPlayer);
        }

        /// 그 자리로 옮긴다(배출구 · 보관 자리). 소유권은 자판기 주인이 가져온다.
        public void _Place(Transform at)
        {
            if (!at) { return; }
            if (!Networking.IsOwner(gameObject)) { Networking.SetOwner(Networking.LocalPlayer, gameObject); }
            if (Pickup && Pickup.IsHeld) { Pickup.Drop(); }
            transform.SetPositionAndRotation(at.position, at.rotation);
            if (_sync) { _sync.FlagDiscontinuity(); }
        }

        /// 따는 움직임(첫 모금 — 모두의 화면). 이미 따는 중이거나 딴 캔이면 그대로 둔다.
        public void _PlayOpen()
        {
            if (_lid != 0) { return; }
            _lid = 1;
            _lidT0 = Time.time;
            _Pose(0f, 0f);
            if (_lidTicking) { return; }
            _lidTicking = true;
            SendCustomEventDelayedFrames(nameof(_LidTick), 1);
        }

        public void _LidTick()
        {
            _lidTicking = false;
            if (_lid != 1) { return; }
            float t = Time.time - _lidT0;
            if (t >= OPEN_TIME) { _lid = 2; _Pose(TAB_OPEN, MOUTH_OPEN); return; }
            // 0 ~ 0.22초: 고리가 들리며 덮개를 누른다 · 0.22 ~ 0.40초: 덮개가 꺾여 들어간다 · 0.40초 ~: 고리가 내려앉는다
            float tab, mouth;
            if (t < 0.22f) { float k = Mathf.SmoothStep(0f, 1f, t / 0.22f); tab = TAB_LIFT * k; mouth = 40f * k; }
            else if (t < 0.40f) { float k = Mathf.SmoothStep(0f, 1f, (t - 0.22f) / 0.18f); tab = TAB_LIFT; mouth = Mathf.Lerp(40f, MOUTH_OPEN, k); }
            else { float k = Mathf.SmoothStep(0f, 1f, (t - 0.40f) / (OPEN_TIME - 0.40f)); tab = Mathf.Lerp(TAB_LIFT, TAB_OPEN, k); mouth = MOUTH_OPEN; }
            _Pose(tab, mouth);
            _lidTicking = true;
            SendCustomEventDelayedFrames(nameof(_LidTick), 1);
        }

        private void _Pose(float tab, float mouth)
        {
            if (Tab) { Tab.localRotation = Quaternion.Euler(tab, 0f, 0f); }
            if (Mouth) { Mouth.localRotation = Quaternion.Euler(mouth, 0f, 0f); }
        }

        public void _PlaySfx(AudioClip clip, float volume)
        {
            if (!Audio || !clip) { return; }
            Audio.PlayOneShot(clip, volume);
        }

        // ───────────── 픽업 ─────────────

        public override void OnPickup()
        {
            if (Machine) { Machine._CanPicked(Index); }
        }

        public override void OnDrop()
        {
            if (Machine && Machine._LocalSeated()) { Machine._CanDroppedSeated(Index); }
        }

        public override void OnPickupUseDown()
        {
            if (Time.time < _nextUse) { return; }
            _nextUse = Time.time + 0.9f;
            if (Machine) { Machine._CanUse(Index); }
        }
    }
}
