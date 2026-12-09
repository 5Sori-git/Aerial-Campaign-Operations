using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace ACO
{
    /// 자판기 음료 효과(6-455, 로컬 전용 — 마신 사람에게만, 저장 · 동기화 없음). 세 모금째를 마시는 순간 시작한다.
    ///  - 0 ACO LAGER: 화면 가장자리가 호박색으로 천천히 숨 쉬듯 진해졌다 옅어진다(가운데 또렷, 화면 이동 · 왜곡 없음). 비행 중에도 그대로. UI 레이어 = 사진에 안 찍힘.
    ///  - 1 AFTERBURNER: 걷기 · 달리기 · 옆걸음 속도 x2.
    ///  - 2 ICE COLD: 점프 높이 x2(점프 힘은 √2배 — 높이는 힘의 제곱에 비례).
    /// 모두 Duration(2분). 효과 중에 같은 음료를 또 마시면 겹치지 않고 시간만 처음부터. 서로 다른 음료는 따로 적용.
    /// 속도 · 점프는 시작할 때 값을 기억해 두었다가 끝나면 그 값으로 되돌린다. 효과가 하나도 없으면 스스로 꺼져(enabled = false) 매 프레임 비용이 없다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_DrinkEffects : UdonSharpBehaviour
    {
        [Tooltip("머리를 감싸는 구(ACO/DrinkBuzz 머티리얼, UI 레이어)")]
        public Renderer Buzz;
        public float Duration = 120f;
        public float SpeedScale = 2f;
        [Tooltip("점프 높이 배율(점프 힘은 이것의 제곱근)")]
        public float JumpHeightScale = 2f;
        public float BuzzFadeIn = 2f;
        public float BuzzFadeOut = 5f;
        [Tooltip("숨 쉬는 주기(초)")]
        public float BuzzPeriod = 5f;
        [Tooltip("가장 진할 때 가장자리 불투명도")]
        public float BuzzMax = 0.55f;

        public const int LAGER = 0;
        public const int AFTERBURNER = 1;
        public const int ICE_COLD = 2;

        private Material _mat;
        private bool _speedOn;
        private bool _jumpOn;
        private bool _buzzOn;
        private float _speedUntil;
        private float _jumpUntil;
        private float _buzzStart;
        private float _buzzUntil;
        private float _baseWalk;
        private float _baseRun;
        private float _baseStrafe;
        private float _baseJump;

        void Start()
        {
            if (Buzz)
            {
                _mat = Buzz.material;
                _mat.SetFloat("_Strength", 0f);
                Buzz.enabled = false;
            }
            if (!_speedOn && !_jumpOn && !_buzzOn) { enabled = false; }
        }

        /// 다 마셨다(마신 사람 화면). p = 상품 번호.
        public void _Drink(int p)
        {
            VRCPlayerApi me = Networking.LocalPlayer;
            if (!Utilities.IsValid(me)) { return; }
            float now = Time.time;
            if (p == AFTERBURNER)
            {
                if (!_speedOn)
                {
                    _baseWalk = me.GetWalkSpeed();
                    _baseRun = me.GetRunSpeed();
                    _baseStrafe = me.GetStrafeSpeed();
                    me.SetWalkSpeed(_baseWalk * SpeedScale);
                    me.SetRunSpeed(_baseRun * SpeedScale);
                    me.SetStrafeSpeed(_baseStrafe * SpeedScale);
                    _speedOn = true;
                }
                _speedUntil = now + Duration;
            }
            else if (p == ICE_COLD)
            {
                if (!_jumpOn)
                {
                    _baseJump = me.GetJumpImpulse();
                    me.SetJumpImpulse(_baseJump * Mathf.Sqrt(Mathf.Max(JumpHeightScale, 0f)));
                    _jumpOn = true;
                }
                _jumpUntil = now + Duration;
            }
            else if (p == LAGER)
            {
                // 이미 보이는 중이면 진하기를 끊지 않고 끝 시간만 늦춘다
                if (!_buzzOn) { _buzzStart = now; }
                _buzzOn = true;
                _buzzUntil = now + Duration;
                if (Buzz) { Buzz.enabled = true; }
            }
            enabled = true;
        }

        void Update()
        {
            float now = Time.time;
            VRCPlayerApi me = Networking.LocalPlayer;
            bool valid = Utilities.IsValid(me);
            if (_speedOn && now >= _speedUntil)
            {
                _speedOn = false;
                if (valid)
                {
                    me.SetWalkSpeed(_baseWalk);
                    me.SetRunSpeed(_baseRun);
                    me.SetStrafeSpeed(_baseStrafe);
                }
            }
            if (_jumpOn && now >= _jumpUntil)
            {
                _jumpOn = false;
                if (valid) { me.SetJumpImpulse(_baseJump); }
            }
            if (_buzzOn)
            {
                if (now >= _buzzUntil)
                {
                    _buzzOn = false;
                    if (Buzz) { Buzz.enabled = false; }
                }
                else if (_mat)
                {
                    float fade = Mathf.Clamp01((now - _buzzStart) / Mathf.Max(BuzzFadeIn, 0.01f)) * Mathf.Clamp01((_buzzUntil - now) / Mathf.Max(BuzzFadeOut, 0.01f));
                    float breath = 0.5f - 0.5f * Mathf.Cos((now - _buzzStart) * 6.2831853f / Mathf.Max(BuzzPeriod, 0.5f));
                    _mat.SetFloat("_Strength", BuzzMax * fade * (0.55f + 0.45f * breath));
                    _mat.SetFloat("_Inner", 0.62f - 0.12f * breath);
                }
            }
            if (!_speedOn && !_jumpOn && !_buzzOn) { enabled = false; }
        }

        /// 머리를 따라간다(머리 위치가 확정된 뒤).
        public override void PostLateUpdate()
        {
            if (!_buzzOn || !Buzz) { return; }
            VRCPlayerApi me = Networking.LocalPlayer;
            if (!Utilities.IsValid(me)) { return; }
            Buzz.transform.position = me.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position;
        }
    }
}
