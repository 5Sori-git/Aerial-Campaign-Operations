using SaccFlightAndVehicles;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common.Interfaces;
using VRC.SDK3.UdonNetworkCalling;

namespace ACO
{
    /// F-35B 저속 모드(STOVL — 설계 6-372, 3단계 구현 2026-11-27). 버튼 없이 조건으로 들어가고 나오며, 실제 F-35B식 조작으로 바꾼다:
    /// 스로틀 = 앞 속도(최저 = 정지 · 호버, 90% 위 = 가속 → 일반 비행), 조종간 앞뒤 = 오르내리기(놓으면 그 고도 유지), 롤 = 좌우 미끄러짐, 요 = 제자리 회전.
    /// SAV 추력만 쓴다(사용자 결정 — 리지드바디에 힘을 더하지 않는다): SAV가 LateUpdate(실행 순서 5)에서 조종사 입력(PlayerThrottle · RotationInputs)을 만든 뒤
    /// 여기(순서 10)서 그것을 "의도"로 읽고, 계산한 ThrottleInput · VTOLAngleInput · RotationInputs(+SetRotInputs)를 넣는다 → 다음 FixedUpdate에서 SAV가 민다.
    /// 지금 형식의 프로필이 Stovl일 때만 동작(E/F에서는 아무것도 안 함). 프로필에 캐터펄트 · 후크가 없으면 막는다(F-35B — 6-372 결정).
    /// 노즐 각도는 SAV가 원격으로 보내지 않아(E 기체에는 DFUNC_VTOLAngle이 없다) 여기서 0.25초 간격으로 동기화하고, 원격은 SAV VTOLAngle을 부드럽게 맞춘다.
    [DefaultExecutionOrder(10)]
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class ACO_StovlControl : UdonSharpBehaviour
    {
        public SaccAirVehicle SAV;
        public ACO_AirframeVariant Airframe;
        public DFUNC_Gear Gear;
        public DFUNC_Hook Hook;
        public ACO_DFUNC_Catapult Catapult;
        [Tooltip("바퀴(출격 순간이동 뒤 갑판 높이 맞추기)")]
        public WheelCollider[] Wheels;
        [Tooltip("F-35B 동체 · 날개 충돌체(설치 도구). E 충돌체(SAV VehicleMesh 아래)처럼 조종석에 앉으면 탑승 층으로 바꿔 내 기총 탄 · 무장이 내 기체에 막히지 않게 한다")]
        public Collider[] BodyColliders;
        [Tooltip("아래 지면 · 갑판 · 물 높이를 재는 층 마스크(기본 Default · Water · Environment)")]
        public int SurfaceMask = 2065;

        [Header("모드 전환(m/s)")]
        [Tooltip("이보다 느리면 저속 모드에 들어갈 수 있다(200 kt = 370 km/h — 2026-11-28 사용자: 140 kt는 그 전에 실속이 걸린다, +60 kt)")]
        public float EnterSpeed = 102.9f;
        [Tooltip("이보다 빠르면 일반 비행(222 kt = 411 km/h)")]
        public float ExitSpeed = 114.2f;
        [Tooltip("공중에서 들어갈 때 스로틀 최저 · G · 자세가 맞은 채 이만큼(초)")]
        public float EnterHold = 1f;
        public float EnterMaxG = 3f;
        public float EnterMaxRoll = 60f;
        public float EnterMaxPitch = 45f;
        [Tooltip("스로틀 최저로 이보다 빨리 떨어지면(m/s) 기다리지 않고 바로 들어간다")]
        public float EnterSinkRate = 10f;
        [Tooltip("공중에서 들어갈 때 조작을 섞는 시간(초)")]
        public float BlendTime = 1.5f;

        [Header("목표")]
        public float HoverMaxSpeed = 44.4f;
        public float MaxClimb = 8f;
        public float MaxSlide = 15f;
        public float YawRate = 30f;
        public float MaxBank = 20f;
        [Tooltip("감속할 때 기수를 더 드는 최대 각도(°, BasePitch 위로 — 2026-11-29 사용자: 12 → 6, 덜 든다)")]
        public float MaxDecelPitch = 6f;
        public float BasePitch = 3f;
        [Tooltip("저속 모드 중 노즐 최소 각도(°) — 무장창 안쪽 문이 열린 채 있게(애니메이터 열림 기준 vtolangle 0.02 ≈ 1.8°보다 크게)")]
        public float StovlMinNozzle = 3f;
        [Tooltip("조종간을 놓았을 때 고도 유지 세기(고도 1 m 차이당 m/s)")]
        public float AltHoldGain = 0.6f;
        [Tooltip("지면 · 갑판 이 높이(m) 안에서는 하강을 TouchdownRate로 줄인다")]
        public float SurfaceSlowHeight = 10f;
        public float TouchdownRate = 3f;
        [Tooltip("조종간 중립 · 스로틀 최저로 지면 · 갑판 이 높이(m) 안이면 고도를 잡지 않고 SettleRate로 내려앉는다")]
        public float SettleHeight = 5f;
        public float SettleRate = 1.5f;
        [Tooltip("그 위에서 멈출 수 있게 미리 줄이는 감속(m/s²)")]
        public float DescentDecel = 3f;
        [Tooltip("저속 모드로 이 높이(m) 아래에서 내려가면 착륙장치를 자동으로 내린다")]
        public float GearDownHeight = 30f;
        [Tooltip("지면 · 갑판 이 높이(m — 무게중심 기준, 기어로 서 있으면 ≈2.2) 안에서 GroundGearSpeed보다 느리면 올라간 기어를 내린다")]
        public float GroundGearHeight = 3.5f;
        public float GroundGearSpeed = 30f;

        [Header("제어")]
        public float VelGain = 0.8f;
        public float ForwardI = 0.3f;
        public float MaxHorizAcc = 5f;
        public float MaxVertAcc = 4f;
        public float AttP = 3f;
        public float AttD = 1.2f;
        [Tooltip("요는 따로(실증: 회전 뒤 흔들림 — D를 키움)")]
        public float YawP = 2f;
        public float YawD = 2.5f;
        public float VertP = 0.05f;
        public float VertI = 0.03f;
        [Tooltip("노즐 동기화 간격(초)")]
        public float SyncInterval = 0.25f;

        [UdonSynced] private byte _nozSync;

        private bool _typeActive;
        private bool _stovl;
        private float _blend;
        private float _enterTimer;
        private float _heading;
        private bool _altHold;
        private float _altTarget;
        private float _vInt;
        private float _fInt;
        private float _surfaceH = 999f;
        private float _probeT;
        private float _syncT;
        private byte _sentNoz;
        private float _gearT;
        private float _remoteNoz;
        private float _hookT;
        private Rigidbody _rb;
        private Transform _vt;

        // HUD(ACO_FlightHud)가 읽는 값
        [System.NonSerialized] public float HudTargetSpeed;
        [System.NonSerialized] public float HudVertSpeed;

        public bool IsStovlType() { return _typeActive; }
        public bool InStovl() { return _typeActive && _stovl; }
        public float NozzleDegrees() { return SAV != null ? SAV.VTOLAngleDegrees : 0f; }
        public bool HookBlocked()
        {
            ACO_AirframeProfile p = Airframe != null ? Airframe.CurrentProfile() : null;
            return p != null && !p.HasHook;
        }

        public void SFEXT_O_PilotEnter()
        {
            if (!Networking.IsOwner(gameObject)) { Networking.SetOwner(Networking.LocalPlayer, gameObject); }
            ResetState();
            SetBodyLayer(true);
        }

        public void SFEXT_O_PilotExit() { ResetState(); SetBodyLayer(false); }

        /// 2026-11-29 사용자 "기동 중 피치를 올리며 기총을 쏘면 안 나간다": SAV는 조종석에 앉으면 VehicleMesh 아래 충돌체만 탑승 층(31 — 내 탄 · 무장이 무시)으로 바꾼다.
        /// F-35B 충돌체는 프로필 아래라 기체 층(17)에 남아, 받음각이 커지면 이미터가 프레임 사이 지나온 자리(총구 뒤 · 위)에서 생긴 탄이 동체 상자에 맞아 사라졌다 → E와 같이 바꾼다(로컬).
        private void SetBodyLayer(bool onboard)
        {
            if (BodyColliders == null || SAV == null || SAV.EntityControl == null) { return; }
            int layer = onboard ? SAV.EntityControl.OnboardVehicleLayer : SAV.EntityControl.OutsideVehicleLayer;
            for (int i = 0; i < BodyColliders.Length; i++) { if (BodyColliders[i]) { BodyColliders[i].gameObject.layer = layer; } }
        }

        /// 출격 순간이동(ACO_GameFlow): 모든 형식을 바퀴가 갑판에 닿는 높이로 올린다. 갑판 지점은 갑판 면에서 0.63 m 위라 바퀴 축이 갑판 속에서 시작한다 —
        /// 바퀴 충돌체는 "다 눌린 자리 + 반지름"에서 아래로 재는데, E는 그 시작점이 갑판 위 0.16 m라 서스펜션이 0.86 m를 튕겨 올렸고(우연히 됐다),
        /// F-35B는 0.8 m 묻혀 동체로 얹혔고(플레이 시험), F-14는 바퀴가 작고 낮아 시작점이 갑판 아래 1~4 cm → 0.46 m 떨어져 동체로 얹혔다
        /// (2026-12-07 사용자 "런치하니까 기어가 뭍힌상태로 시작" — 6-417). 처음에는 캐터펄트를 쓰지 않는 형식만 올렸다.
        public void SFEXT_O_VehicleTeleported()
        {
            // 이벤트 이름 그대로 네트워크로 불릴 수 있다 — 비행 중인 기체를 바닥에 붙이지 않게(2026-11-29 검토). 출격 순간이동은 앉기 전이다
            if (NetworkCalling.InNetworkCall) { return; }
            if (SAV != null && SAV.Piloting) { return; }
            LiftOntoWheels(false);
            // 기어를 올린 채 출격하면(ACO_VehicleAutomation이 이때 내린다) 방금은 접힌 바퀴로 쟀다 — 내려온 뒤 묻혀 있으면 한 번 더
            SendCustomEventDelayedFrames(nameof(_LiftAfterTeleport), 5);
        }

        public void _LiftAfterTeleport()
        {
            if (SAV == null) { return; }
            if (_rb != null && _rb.velocity.sqrMagnitude > 4f) { return; }
            LiftOntoWheels(true);
        }

        /// 바퀴 바닥이 아래 지면 · 갑판에 닿는 높이로 기체를 올린다(내리지는 않는다 — onlyIfSunk면 바퀴가 표면보다 5 cm 넘게 묻혔을 때만).
        /// 출격 순간이동 뒤, 그리고 기어를 올린 채 동체로 얹힌 뒤 기어를 자동으로 내릴 때(바퀴가 갑판 속에 있으면 서스펜션이 밀어 올리지 못한다).
        private void LiftOntoWheels(bool onlyIfSunk)
        {
            if (Wheels == null || Wheels.Length == 0) { return; }
            if (_rb == null) { _rb = SAV != null ? SAV.VehicleRigidbody : null; if (_rb == null) { return; } _vt = _rb.transform; }
            float drop = 0f;   // 기체 원점 → 가장 낮은 바퀴 바닥
            for (int i = 0; i < Wheels.Length; i++)
            {
                WheelCollider w = Wheels[i];
                if (w == null) { continue; }
                float bottom = w.transform.TransformPoint(w.center).y - w.radius * w.transform.lossyScale.y;
                drop = Mathf.Max(drop, _rb.position.y - bottom);
            }
            RaycastHit[] hits = Physics.RaycastAll(_rb.position + Vector3.up * 4f, Vector3.down, 12f, SurfaceMask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            float surfaceY = 0f;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider c = hits[i].collider;
                if (c == null || c.attachedRigidbody == _rb) { continue; }
                if (hits[i].distance < best) { best = hits[i].distance; surfaceY = hits[i].point.y; }
            }
            if (best == float.MaxValue) { return; }
            Vector3 pos = _rb.position;
            float want = surfaceY + drop + 0.05f;
            if (onlyIfSunk && pos.y > want - 0.1f) { return; }
            pos.y = want;
            _rb.position = pos;
            _vt.position = pos;
            _rb.velocity = Vector3.zero;
        }
        // 폭발 · 리스폰: SAV가 모든 화면에서 노즐을 0으로 — 원격 화면도 이전 값으로 되돌아가지 않게
        public void SFEXT_G_RespawnButton() { ResetState(); _remoteNoz = 0f; }
        public void SFEXT_G_Explode() { ResetState(); _remoteNoz = 0f; }

        private void ResetState()
        {
            _stovl = false;
            _blend = 0f;
            _enterTimer = 0f;
            _altHold = false;
            _vInt = 0f;
            _fInt = 0f;
            SetAbBlock(false);
        }

        private float _vtolEvtDef = -1f;

        /// 저속 모드 동안 애프터버너 막기(2026-11-29 검토 — 노즐 최소 3°가 SAV의 막는 각도 20°보다 작아 AB 키 · VR 디텐트가 먹었다):
        /// SAV가 AB를 막는 기준 각도(EnterVTOLEvent_Angle)를 최소 노즐 아래로 낮춘다 — SAV 스스로 AB를 막고, 켜져 있으면 끈다. 나오면 원래 값.
        private void SetAbBlock(bool on)
        {
            if (SAV == null) { return; }
            if (_vtolEvtDef < 0f) { _vtolEvtDef = SAV.EnterVTOLEvent_Angle; }
            float want = on ? Mathf.Max(StovlMinNozzle - 1f, 0.5f) : _vtolEvtDef;
            if (SAV.EnterVTOLEvent_Angle != want) { SAV.EnterVTOLEvent_Angle = want; }
        }

        private void LateUpdate()
        {
            if (SAV == null) { return; }
            ACO_AirframeProfile p = Airframe != null ? Airframe.CurrentProfile() : null;
            bool active = p != null && p.Stovl;
            if (active != _typeActive)
            {
                _typeActive = active;
                if (!active) { LeaveType(); }
                ResetState();
            }
            if (Catapult != null)
            {
                bool block = p != null && !p.HasCatapult;
                if (Catapult.Blocked != block) { Catapult.Blocked = block; }
            }
            if (!active) { return; }
            if (_rb == null) { _rb = SAV.VehicleRigidbody; if (_rb == null) { return; } _vt = _rb.transform; }

            if (!SAV.IsOwner)
            {
                RemoteNozzle();
                return;
            }
            // 후크 없음 — 내리면 바로 올린다(올림은 네트워크 이벤트라 1초에 한 번만)
            _hookT -= Time.deltaTime;
            if (Hook != null && Hook.HookDown && !p.HasHook && _hookT <= 0f) { _hookT = 1f; Hook.ToggleHook(); }
            if (!SAV.Piloting) { ReturnNozzle(); return; }
            Control();
        }

        /// 조종사가 없다(내렸다): 노즐을 앞으로 되돌린다 — SAV는 조종 중에만 노즐을 돌린다. 노즐이 올라가면 무장창 안쪽 문(애니메이터 "vtol on" 층)도 닫힌다(2026-11-29 사용자).
        private void ReturnNozzle()
        {
            if (SAV.VTOLAngle <= 0f && _nozSync == 0) { return; }
            SAV.VTOLAngleInput = 0f;
            float range = SAV.VTOLMaxAngle - SAV.VTOLMinAngle;
            float rate = range > 0.01f ? SAV.VTOLAngleTurnRate / range : 1f;
            SAV.VTOLAngle = Mathf.MoveTowards(SAV.VTOLAngle, 0f, rate * Time.deltaTime);
            SAV.VTOLAngleDegrees = SAV.VTOLMinAngle + range * SAV.VTOLAngle;
            SyncNozzle();
        }

        /// 다른 형식으로 바뀜: 노즐을 앞으로 되돌린다(VTOL 켜고 끄기 · 추력편향 값은 기체 형식 스위치가 프로필 값으로 다시 쓴다).
        private void LeaveType()
        {
            SAV.VTOLAngleInput = 0f;
            SAV.VTOLAngle = 0f;
            SAV.VTOLAngleDegrees = SAV.VTOLMinAngle;
            _remoteNoz = 0f;
            // 노즐 동기화 값도 0으로(형식을 바꾼 뒤 남은 값 때문에 원격 화면에서 노즐 · 문이 내려간 채 남지 않게 — 2026-11-29 검토)
            if (Networking.IsOwner(gameObject) && _nozSync != 0) { _nozSync = 0; _sentNoz = 0; RequestSerialization(); }
        }

        private void RemoteNozzle()
        {
            float target = _nozSync / 255f;
            float rate = SAV.VTOLMaxAngle - SAV.VTOLMinAngle > 0.01f ? SAV.VTOLAngleTurnRate / (SAV.VTOLMaxAngle - SAV.VTOLMinAngle) : 1f;
            _remoteNoz = Mathf.MoveTowards(_remoteNoz, target, rate * Time.deltaTime);
            SAV.VTOLAngle = _remoteNoz;
            SAV.VTOLAngleDegrees = SAV.VTOLMinAngle + (SAV.VTOLMaxAngle - SAV.VTOLMinAngle) * _remoteNoz;
        }

        private void SyncNozzle()
        {
            _syncT += Time.deltaTime;
            byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(SAV.VTOLAngle * 255f), 0, 255);
            if (b == _nozSync || _syncT < SyncInterval) { return; }   // 동기화 값과 비교(다른 사람이 보낸 값이 남아 있을 수 있다)
            _syncT = 0f;
            _sentNoz = b;
            _nozSync = b;
            if (!Networking.IsOwner(gameObject)) { Networking.SetOwner(Networking.LocalPlayer, gameObject); }
            RequestSerialization();
        }

        private void ProbeSurface()
        {
            _probeT -= Time.deltaTime;
            if (_probeT > 0f) { return; }
            _probeT = 0.1f;
            Vector3 o = SAV.CenterOfMass != null ? SAV.CenterOfMass.position : _vt.position;
            RaycastHit[] hits = Physics.RaycastAll(o, Vector3.down, 200f, SurfaceMask, QueryTriggerInteraction.Ignore);
            float best = 999f;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider c = hits[i].collider;
                if (c == null || c.attachedRigidbody == _rb) { continue; }   // 자기 기체 콜라이더는 건너뛴다
                if (hits[i].distance < best) { best = hits[i].distance; }
            }
            _surfaceH = best;
        }

        /// 착륙장치 자동(2초마다 다시 확인 — 내리기는 네트워크 이벤트):
        ///  - 지면 · 갑판 GroundGearHeight 안에서 느리면(탑승 직후 포함) 올라가 있으면 내린다 — 기어를 올린 채 내려앉으면 동체로 얹혀
        ///    SAV 지면 감지 레이가 갑판 속에서 시작해 지상으로도 안 잡혔다(2026-11-27 사용자 — "기어 넣은 상태에서 타면 이상해").
        ///  - 저속 모드로 GearDownHeight 아래에서 내려가면 내린다.
        private void AutoGear(float dt, Vector3 v, float spd)
        {
            _gearT -= dt;
            if (Gear == null || !Gear.GearUp || _gearT > 0f) { return; }
            bool nearGround = _surfaceH < GroundGearHeight && spd < GroundGearSpeed;
            bool landing = _stovl && !SAV.Taxiing && _surfaceH < GearDownHeight && v.y < -0.5f;
            if (!nearGround && !landing) { return; }
            _gearT = 2f;
            Gear.SendCustomNetworkEvent(NetworkEventTarget.All, nameof(DFUNC_Gear.SetGearDown));
            // 기어를 올린 채 동체로 얹혀 있었으면 바퀴가 갑판 속 — 바퀴 높이로 올린다(플레이 시험: 기어를 다시 내려도 얹힌 채였다)
            if (nearGround && spd < 2f) { SendCustomEventDelayedFrames(nameof(_LiftAfterGear), 3); }
        }

        public void _LiftAfterGear()
        {
            if (!_typeActive || SAV == null || !SAV.IsOwner) { return; }
            LiftOntoWheels(true);
        }

        /// HUD: 저속 모드로 들어가는 중(조작을 섞는 동안) · 나오는 중(노즐이 앞으로 돌아가는 동안) — 깜빡임용.
        public bool Transitioning()
        {
            if (!_typeActive || SAV == null) { return false; }
            if (_stovl) { return _blend < 0.999f; }
            return SAV.Piloting && SAV.VTOLAngleDegrees > 2f;
        }

        private void Control()
        {
            float dt = Time.deltaTime;
            ProbeSurface();
            AutoGear(dt, _rb.velocity, _rb.velocity.magnitude);
            float abp = Mathf.Max(SAV.ThrottleAfterburnerPoint, 0.01f);
            float pThr = Mathf.Clamp01(SAV.PlayerThrottle / abp);   // 저속 모드에서는 애프터버너가 막혀 최대가 AB 지점
            Vector3 pilotRi = SAV.RotationInputs;
            float climb = Mathf.Clamp(-pilotRi.x, -1f, 1f);   // S(당김) = 위
            float slide = Mathf.Clamp(-pilotRi.z, -1f, 1f);   // D(오른쪽 롤) = 오른쪽
            float turn = Mathf.Clamp(pilotRi.y, -1f, 1f);     // E(오른쪽 요) = 오른쪽
            Vector3 v = _rb.velocity;
            float spd = v.magnitude;
            bool grounded = SAV.Taxiing;
            Vector3 fwd = _vt.forward;
            float pitchCur = Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f)) * Mathf.Rad2Deg;
            Vector3 refUp = Vector3.ProjectOnPlane(Vector3.up, fwd);
            float bankCur = -Vector3.SignedAngle(refUp, Vector3.ProjectOnPlane(_vt.up, fwd), fwd);   // + = 오른쪽 날개 아래

            // ── 모드 ──
            if (!_stovl)
            {
                // 공중 진입은 착륙장치를 내렸을 때만(2026-11-29 사용자 — 기어를 올린 채 감속하면 일반 비행 그대로). 저속 모드 중 기어를 올려도 나가지 않는다(B안 — 나가기는 속도만)
                bool gearDown = Gear == null || !Gear.GearUp;
                bool calm = pThr <= 0.05f && Mathf.Abs(SAV.VertGs) < EnterMaxG && Mathf.Abs(bankCur) < EnterMaxRoll && Mathf.Abs(pitchCur) < EnterMaxPitch;
                bool airOk = !grounded && gearDown && spd < EnterSpeed && calm;
                _enterTimer = airOk ? _enterTimer + dt : 0f;
                bool sinking = !grounded && gearDown && spd < ExitSpeed && pThr <= 0.05f && -v.y > EnterSinkRate && Mathf.Abs(bankCur) < EnterMaxRoll;
                if (grounded && spd < EnterSpeed) { Enter(true); }
                else if (_enterTimer >= EnterHold || sinking) { Enter(false); }
            }
            else if (spd > ExitSpeed) { _stovl = false; }
            SetAbBlock(_stovl);

            if (!_stovl)
            {
                SAV.VTOLAngleInput = 0f;   // 일반 비행: 노즐 앞(SAV가 90°/s로 돌린다)
                // 일반 비행에서는 기체 자체 추력편향을 쓰지 않는다(2026-11-28 사용자): SAV는 노즐이 조금이라도 내려가 있으면(나오는 중 포함) 저속 모드 추력편향을 섞고,
                // 아니면 시작값을 넣는다 — SAV Update 뒤(LateUpdate)에 덮어 다음 물리 프레임이 이 값을 쓴다.
                // 단, 기동성 8단계 이상 하이알파 강화분은 남긴다(2026-12-02 사용자 A안 — 그래야 PSM이 된다). 엔진이 꺼져 있으면 0(SAV와 같다)
                ACO_VehicleUpgrades up = Airframe != null ? Airframe.Upgrades : null;
                bool tvc = up != null && SAV._EngineOn;
                SAV.PitchThrustVecMulti = tvc ? up.HighAlphaPitchTvcNow : 0f;
                SAV.YawThrustVecMulti = tvc ? up.HighAlphaYawTvcNow : 0f;
                SAV.RollThrustVecMulti = tvc ? up.HighAlphaRollTvcNow : 0f;
                HudTargetSpeed = 0f;
                SyncNozzle();
                return;
            }
            _blend = BlendTime > 0.01f ? Mathf.Min(1f, _blend + dt / BlendTime) : 1f;

            // ── 목표 속도 ──
            _heading += turn * YawRate * dt;
            Quaternion hq = Quaternion.Euler(0f, _heading, 0f);
            Vector3 hf = hq * Vector3.forward;
            Vector3 hr = hq * Vector3.right;
            bool accelZone = pThr > 0.9f;
            float tf = pThr <= 0.05f ? 0f : Mathf.Min((pThr - 0.05f) / 0.85f, 1f) * HoverMaxSpeed;
            float vf = Vector3.Dot(v, hf);
            float vty;
            if (Mathf.Abs(climb) < 0.1f && !grounded && pThr <= 0.05f && _surfaceH < SettleHeight)
            {
                // 지면 · 갑판 바로 위에서 멈춰 있으면 떠 있지 않고 천천히 내려앉는다(플레이 시험: 출격 순간 고도를 잡아 갑판 3 m 위에 떠 있었다)
                _altHold = false;
                vty = -SettleRate;
            }
            else if (Mathf.Abs(climb) < 0.1f && !grounded)
            {
                // 고도는 오르내림이 거의 멈춘 뒤에 잡는다(플레이 시험: 떨어지며 들어오면 들어온 고도까지 70 m를 되올라갔다)
                if (!_altHold && Mathf.Abs(v.y) < 1f) { _altHold = true; _altTarget = _rb.position.y; }
                vty = _altHold ? Mathf.Clamp((_altTarget - _rb.position.y) * AltHoldGain, -MaxClimb, MaxClimb) : 0f;
            }
            else
            {
                _altHold = false;
                vty = climb * MaxClimb;
            }
            // 지면 · 갑판 위에서는 멈출 수 있는 속도로만 내려간다
            if (vty < 0f)
            {
                float allowed = TouchdownRate + Mathf.Sqrt(2f * DescentDecel * Mathf.Max(_surfaceH - SurfaceSlowHeight, 0f));
                vty = Mathf.Max(vty, -allowed);
            }
            HudTargetSpeed = tf;
            HudVertSpeed = v.y;

            float thrCtrl;
            float noz;
            Vector3 riCtrl;
            if (grounded && climb < 0.1f)
            {
                // 지상: 스로틀 최저 = 멈춤(엔진 최저 · 노즐 아래 — 착지 직후 밀림 없음), 스로틀을 올리면 노즐 앞으로 달린다(STO — 당기면 뜬다)
                _altHold = false;
                _vInt = 0f;
                _fInt = 0f;
                if (pThr <= 0.05f) { thrCtrl = 0f; noz = 90f; }
                else
                {
                    float ff = accelZone ? MaxHorizAcc * 3f : Mathf.Clamp((tf - vf) * VelGain, 0f, MaxHorizAcc);
                    thrCtrl = SAV.ThrottleStrength > 0.01f ? Mathf.Clamp(ff / SAV.ThrottleStrength * abp, 0f, abp - 0.01f) : 0f;
                    noz = 0f;
                }
                riCtrl = pilotRi;   // 지상 회전 · 브레이크는 조종사 그대로
                _heading = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
            }
            else
            {
                Vector3 vt = hf * tf + hr * (slide * MaxSlide) + Vector3.up * vty;
                Vector3 a = (vt - v) * VelGain;
                if (!accelZone) { _fInt = Mathf.Clamp(_fInt + (tf - vf) * dt, -10f, 10f); a += hf * (_fInt * ForwardI); }
                Vector3 ah = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(a, Vector3.up), MaxHorizAcc);
                // 가속 구간: 날개 양력이 생기면 위 성분을 0까지 줄여 노즐을 뒤로 돌린다(플레이 시험 2026-11-28: 아래 한계 −4라 노즐이 18° 밑으로 못 가고, 고도 유지가 스로틀을 줄여 300 km/h에 멈춰 일반 비행으로 못 나갔다)
                float av = Mathf.Clamp(a.y, accelZone ? -9.81f : -MaxVertAcc, MaxVertAcc);
                if (accelZone) { ah = hf * MaxHorizAcc * 3f + Vector3.Project(ah, hr); }
                Vector3 fw = ah + Vector3.up * (av + 9.81f);
                float ffw = Vector3.Dot(fw, hf);
                float fs = Vector3.Dot(fw, hr);
                float fu = fw.y;
                // 가속 구간은 위 성분(fu)이 0 가까이 내려가 작은 옆 오차에도 경사가 ±MaxBank로 튀었다(2026-11-28 검토) — 경사 계산은 1G 이상으로
                float bankT = Mathf.Clamp(Mathf.Atan2(fs, Mathf.Max(fu, 9.81f)) * Mathf.Rad2Deg, -MaxBank, MaxBank);
                float pitchT = BasePitch;
                if (ffw < 0f) { pitchT += Mathf.Clamp(Mathf.Atan2(-ffw, fu) * Mathf.Rad2Deg, 0f, MaxDecelPitch); }
                // 노즐은 기체 기준 — 기수를 든 만큼 빼야 추력이 원하는 방향(실증: 안 빼면 뒤로 밀림).
                // 감속(앞 성분 음수)이면 원하는 각도가 90°를 넘어 노즐도 끝까지 뒤로 — 기수만 들던 때보다 빨리 멈춘다(플레이 시험: 25 → 12.6 m/s에 10초)
                noz = Mathf.Clamp(Mathf.Atan2(fu, ffw) * Mathf.Rad2Deg - pitchCur, 0f, 90f);
                float tMag = Mathf.Sqrt(ffw * ffw + fu * fu + fs * fs);
                float maxT = SAV.ThrottleStrength * Mathf.Lerp(1f, SAV.VTOLThrottleStrengthMulti, noz / 90f);
                _vInt = Mathf.Clamp(_vInt + (vt.y - v.y) * dt, -20f, 20f);
                thrCtrl = maxT > 0.01f ? tMag / maxT * abp : abp;
                thrCtrl += VertP * (vt.y - v.y) + VertI * _vInt;
                thrCtrl = Mathf.Clamp(thrCtrl, 0f, abp - 0.01f);
                if (accelZone) { thrCtrl = abp - 0.01f; }   // 가속 구간은 엔진 최대 — 오르내림은 노즐 각도로만

                // 자세: 피치 · 롤 목표, 요 = 목표 방위
                Vector3 wl = _vt.InverseTransformDirection(_rb.angularVelocity);
                float yawCur = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                float ex = -(pitchT - pitchCur) * Mathf.Deg2Rad;
                float ey = Mathf.DeltaAngle(yawCur, _heading) * Mathf.Deg2Rad;
                float ez = -(bankT - bankCur) * Mathf.Deg2Rad;
                riCtrl = new Vector3(Mathf.Clamp(AttP * ex - AttD * wl.x, -1f, 1f), Mathf.Clamp(YawP * ey - YawD * wl.y, -1f, 1f), Mathf.Clamp(AttP * ez - AttD * wl.z, -1f, 1f));

            }

            // 저속 모드에서는 노즐을 조금은 늘 내려 둔다 — 무장창 안쪽 문이 노즐 각도(vtolangle)로 열린다(지상 STO · 가속 구간 포함, 2026-11-29 사용자 "STOVL 모드에선 항상 열리게")
            noz = Mathf.Max(noz, StovlMinNozzle);
            float w = _blend;
            SAV.ThrottleInput = Mathf.Lerp(SAV.ThrottleInput, thrCtrl, w);
            float vtolRange = SAV.VTOLMaxAngle - SAV.VTOLMinAngle;
            // 최소 노즐은 섞기(w) 뒤에도 — 공중 진입 직후 섞는 동안에도 무장창 안쪽 문이 바로 열리게
            SAV.VTOLAngleInput = vtolRange > 0.01f ? Mathf.Clamp01((Mathf.Max(noz * w, StovlMinNozzle) - SAV.VTOLMinAngle) / vtolRange) : 0f;
            SAV.RotationInputs = Vector3.Lerp(pilotRi, riCtrl, w);
            SAV.SetRotInputs();
            SyncNozzle();
        }

        private void Enter(bool onGround)
        {
            _stovl = true;
            _blend = onGround ? 1f : 0f;
            _enterTimer = 0f;
            _altHold = false;
            _vInt = 0f;
            _fInt = 0f;
            Vector3 f = Vector3.ProjectOnPlane(_vt.forward, Vector3.up);
            _heading = f.sqrMagnitude > 0.001f ? Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg : _vt.eulerAngles.y;
        }
    }
}
