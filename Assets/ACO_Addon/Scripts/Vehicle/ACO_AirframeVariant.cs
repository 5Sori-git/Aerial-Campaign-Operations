using SaccFlightAndVehicles;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.UdonNetworkCalling;
using VRC.Udon.Common.Interfaces;

namespace ACO
{
    /// 기체 형식 스위치(6-343 → N종 틀 6-373): 같은 기체 안에 형식마다 부품 묶음(ACO_AirframeProfile)을 두고 하나만 켠다.
    ///  - 동기화: 형식 번호 하나(Manual). 바꾼 사람이 오너가 되어 보낸다 — 모든 화면 · 늦게 들어온 사람이 같은 형식. 번호 = Profiles 순서(0 E · 1 F …).
    ///  - 바꾸기(ACO_GameFlow — 로스터 그 슬롯을 채운 사람만, 조종석이 비었을 때): 누를 때마다 다음 형식. 뒷자리에 승객이 있으면 먼저 강제로 내려
    ///    브리핑실로 보내고, 좌석이 빈 뒤 바꾼다(최대 WaitSeconds).
    ///  - 형식 적용(Apply): 부품 묶음 · 뒷자리 콜라이더 · 공용 부품 자리(SharedParts → 프로필 Anchors) · 성능(InheritSav가 아닌 형식만 SAV 값 · 관성 · 강화 기준값).
    ///  - 승객 강제 하차(ForceExitPassengers — 모든 화면에 보내면 그 좌석에 앉은 사람만 자기 화면에서 내리고 브리핑실로): 형식 전환 · 보관 장소로 되돌리기 · 기체 폭발 때.
    ///  - SAV 기체와 동기화가 섞이지 않게 기체의 자식 오브젝트에 따로 둔다.
    ///  - Profiles가 비면 옛 방식(EObjects · FObjects 두 묶음)으로 동작한다 — 설치 도구가 프로필로 옮긴다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class ACO_AirframeVariant : UdonSharpBehaviour
    {
        public const byte TYPE_E = 0;
        public const byte TYPE_F = 1;
        public const int PERF_COUNT = 27;

        [Header("참조 (설치 도구 · Bake가 넣는다)")]
        public SaccEntity Entity;
        public ACO_GameFlow Flow;
        [Tooltip("SAV 기체 — 형식마다 성능 값이 다를 때 넣는다")]
        public SaccAirVehicle AirVehicle;
        [Tooltip("기체 확장 — 성능이 바뀐 뒤 강화 기준값을 다시 잡게 한다")]
        public ACO_VehicleUpgrades Upgrades;
        [Tooltip("형식 프로필(순서 = 형식 번호). 비면 옛 방식(EObjects · FObjects)")]
        public ACO_AirframeProfile[] Profiles;
        [Tooltip("형식마다 자리가 다른 공용 부품(좌석 · HUD · MFD · 바퀴 · 캐터펄트 지점 …) — 프로필 Anchors와 같은 순서")]
        public Transform[] SharedParts;
        [Tooltip("SAV 바퀴(옮기는 것은 SharedParts, 반지름은 프로필 WheelRadius)")]
        public WheelCollider[] Wheels;
        [Tooltip("데칼 · 마킹 — 지원하지 않는 형식이면 끄게 다시 그린다(6-374)")]
        public ACO_VehicleDecal Decal;
        public ACO_VehicleMarks Marks;
        [Tooltip("특수무장 — 형식마다 무장 모형 묶음을 바꿔 낀다(프로필 SpecialVisuals — 6-380)")]
        public ACO_DFUNC_Special Special;
        [Tooltip("지원 다이얼 — 형식마다 급유 프로브 끝을 바꿔 낀다(프로필 ProbeTip)")]
        public ACO_DFUNC_Support Support;
        private Transform _origProbeTip;
        private Transform _origLaserOrigin;
        private bool _probeSet;
        [Tooltip("(옛 방식) E형(1인승)일 때 켜는 부품 — 프로필로 옮긴 뒤에는 비어 있다")]
        public GameObject[] EObjects;
        [Tooltip("(옛 방식) F형(2인승)일 때 켜는 부품 — 프로필로 옮긴 뒤에는 비어 있다")]
        public GameObject[] FObjects;
        [Tooltip("승객석 오브젝트(켜고 끄지 않는다 — 기체 애니메이터의 Respawn 상태가 매 프레임 켜 둔다)")]
        public GameObject PassengerSeat;
        [Tooltip("승객석 상호작용 콜라이더 — 2인승 형식일 때만 켠다")]
        public Collider PassengerCollider;
        [Tooltip("승객이 내리기를 기다리는 최대 시간(초) — 넘으면 바꾸지 않는다")]
        public float WaitSeconds = 3f;

        [UdonSynced] private byte _type = TYPE_E;
        private byte _applied = 255;
        private byte _pending = 255;
        private float _waitUntil;
        // 공용 부품 처음 자리(부모 기준) — 앵커가 없는 형식은 여기로 되돌린다
        private Vector3[] _homePos;
        private Quaternion[] _homeRot;
        private Vector3[] _homeScale;
        private float[] _homeRadius;
        private bool _homeSet;
        // 다른 형식이라 꺼 둔 렌더러와 끄기 전 켜짐 상태(돌아오면 되돌린다 — 마킹 · 라운델처럼 스크립트가 켜고 끄는 것도 있어서)
        private Renderer[] _hidden;
        private bool[] _hiddenWas;
        private int _hiddenCount;
        // InheritSav 형식(E · F)의 원래 SAV 값 — 처음으로 다른 성능의 형식으로 바꿀 때(조종석이 빈 상태 = 강화 꺼짐) 한 번 잰다
        private float[] _savDefault;
        private Vector3 _defInertia;
        private Quaternion _defInertiaRot;
        private int _perfApplied = -1;   // 지금 SAV에 들어 있는 성능의 형식(-1 = 원래 값)
        // 무장 발사 지점 원래 목록(어느 프로필이든 LaunchModules에 든 모듈 — 처음 한 번 잰다, 펴서 둔다)
        private ACO_DFUNC_Missile[] _lpMods;
        private int[] _lpStart;
        private int[] _lpCount;
        private Transform[] _lpFlat;
        private bool _lpSet;

        void Start()
        {
            RecordHome();
            RecordLaunchPoints();
            Apply();
        }

        public byte GetAirframeType() { return _type; }
        public int ProfileCount() { return Profiles != null ? Profiles.Length : 0; }
        public bool IsTwoSeat()
        {
            ACO_AirframeProfile p = CurrentProfile();
            if (p != null) { return p.TwoSeat; }
            return _type == TYPE_F;
        }

        /// 지금 형식의 프로필(옛 방식이거나 번호가 범위 밖이면 0번, 프로필이 없으면 null).
        public ACO_AirframeProfile CurrentProfile() { return ProfileAt(SafeType()); }

        public ACO_AirframeProfile ProfileAt(int t)
        {
            int n = ProfileCount();
            if (n == 0 || t < 0 || t >= n) { return null; }
            return Profiles[t];
        }

        /// 형식 이름 · 좌석 수 번역 키와 키가 없을 때 글자(게임 진행 버튼).
        public string NameKey() { ACO_AirframeProfile p = CurrentProfile(); return p != null ? p.NameKey : (IsTwoSeat() ? "flow.airframe.f" : "flow.airframe.e"); }
        public string NameFallback() { ACO_AirframeProfile p = CurrentProfile(); return p != null ? p.NameFallback : (IsTwoSeat() ? "F/A-18F" : "F/A-18E"); }
        public string SeatKey() { ACO_AirframeProfile p = CurrentProfile(); return p != null ? p.SeatKey : (IsTwoSeat() ? "flow.btn.airframe.f" : "flow.btn.airframe.e"); }
        public string SeatFallback() { ACO_AirframeProfile p = CurrentProfile(); return p != null ? p.SeatFallback : (IsTwoSeat() ? "2-SEAT" : "1-SEAT"); }

        /// 지금 형식이 데칼 · 마킹을 지원하는가(F-35B는 4단계 전까지 아님 — ACO_VehicleDecal · ACO_VehicleMarks가 묻는다).
        public bool DecalsAllowed() { ACO_AirframeProfile p = CurrentProfile(); return p == null || p.DecalSupported; }
        public bool MarksAllowed() { ACO_AirframeProfile p = CurrentProfile(); return p == null || p.MarksSupported; }

        /// 형식 t를 고를 수 있는가(모델 파일이 없는 환경이면 부품 첫칸이 비어 건너뛴다).
        public bool ProfileAvailable(int t)
        {
            ACO_AirframeProfile p = ProfileAt(t);
            if (p == null) { return ProfileCount() == 0 && t <= TYPE_F; }
            return p.Objects != null && p.Objects.Length > 0 && p.Objects[0] != null;
        }

        /// 형식 t일 때 켜는 부품(에디터 설치 도구도 쓴다 — 프로필이 없으면 옛 E/F 묶음).
        public GameObject[] ObjectsOf(int t)
        {
            ACO_AirframeProfile p = ProfileAt(t);
            if (p != null) { return p.Objects; }
            if (ProfileCount() > 0) { return null; }
            return t == TYPE_F ? FObjects : (t == TYPE_E ? EObjects : null);
        }

        public override void OnDeserialization() { Apply(); }

        /// 형식 전환 요청(게임 진행이 권한을 확인한 뒤 부른다): 다음 형식으로. 조종석이 차 있으면 false.
        public bool RequestToggle()
        {
            if (NetworkCalling.InNetworkCall) { return false; }   // 네트워크로 불린 버튼(6-370) — 모든 화면이 오너를 가져가며 바꾸는 사고 방지
            int n = TypeCount();
            int next = SafeType();
            for (int k = 0; k < n; k++) { next = (next + 1) % n; if (ProfileAvailable(next)) { break; } }
            return RequestSet(next);
        }

        /// 형식 수(프로필이 없으면 옛 E/F 둘).
        public int TypeCount() { return ProfileCount() > 0 ? ProfileCount() : 2; }

        /// 고를 수 있는 형식 수(기체 선택 창 — 하나뿐이면 창을 열지 않는다).
        public int AvailableCount()
        {
            int c = 0;
            for (int t = 0; t < TypeCount(); t++) { if (ProfileAvailable(t)) { c++; } }
            return c;
        }

        /// 지금 형식 번호(범위 밖이면 0).
        public int CurrentType() { return SafeType(); }

        /// 형식 t로 바꾸기(기체 선택 창 — 6-375. 게임 진행이 권한을 확인한 뒤 부른다). 인자가 있어 네트워크로 불릴 수 없다.
        /// 지금 형식이거나 고를 수 없는 형식 · 조종석이 차 있으면 false.
        public bool RequestSet(int t)
        {
            if (Entity == null || Entity.Occupied || Entity.dead) { return false; }
            if (t < 0 || t >= TypeCount() || !ProfileAvailable(t)) { return false; }
            byte want = (byte)t;
            if (want == SafeType()) { return false; }
            Networking.SetOwner(Networking.LocalPlayer, gameObject);
            if (HasPassenger())
            {
                // 승객을 먼저 내리게 하고, 좌석이 비면 바꾼다(2인승끼리 바꿔도 — 좌석 자리가 옮겨질 수 있다)
                _pending = want;
                _waitUntil = Time.time + WaitSeconds;
                SendCustomNetworkEvent(NetworkEventTarget.All, nameof(ForceExitPassengers));
                SendCustomEventDelayedSeconds(nameof(_TryApplyPending), 0.3f);
                return true;
            }
            SetType(want);
            return true;
        }

        /// 후방석 승객이 내리기를 기다리며 형식 전환을 미뤄 둔 중인가(이 화면이 요청한 것 — RequestSet).
        public bool IsSwitching() { return _pending != 255; }

        public void _TryApplyPending()
        {
            if (_pending == 255) { return; }
            // 기다리는 동안 조종석이 찼거나 기체가 파괴됐으면 취소(조종사 밑에서 형식이 바뀌지 않게)
            if (Entity == null || Entity.Occupied || Entity.dead) { _pending = 255; Failed(); return; }
            if (!HasPassenger()) { byte t = _pending; _pending = 255; SetType(t); return; }
            if (Time.time >= _waitUntil) { _pending = 255; Debug.LogWarning("[ACO] 기체 형식: 승객이 내리지 않아 바꾸지 않았습니다 — " + (Entity ? Entity.gameObject.name : name)); Failed(); return; }
            SendCustomEventDelayedSeconds(nameof(_TryApplyPending), 0.3f);
        }

        private void Failed()
        {
            if (Flow) { Flow.AirframeSwitchFailed(); }
        }

        private void SetType(byte t)
        {
            if (!Networking.IsOwner(gameObject)) { Networking.SetOwner(Networking.LocalPlayer, gameObject); }
            _type = t;
            RequestSerialization();
            Apply();
        }

        /// 범위 밖 번호(옛 판 · 잘못된 동기화)는 0번으로 읽는다.
        private int SafeType()
        {
            int n = ProfileCount();
            if (n == 0) { return _type <= TYPE_F ? _type : TYPE_E; }
            return _type < n ? _type : 0;
        }

        /// 형식대로 부품 묶음 · 승객석 · 공용 부품 자리 · 성능을 맞춘다(바뀌었을 때만).
        private void Apply()
        {
            int t = SafeType();
            if (_applied == t) { return; }
            if (ProfileCount() > 0 && t != _type) { Debug.LogWarning("[ACO] 기체 형식: 번호 " + _type + "가 프로필 수(" + ProfileCount() + ")를 넘어 0번으로 씁니다 — " + name); }
            bool twoSeat;
            ACO_AirframeProfile np = ProfileAt(t);
            if (np != null) { twoSeat = np.TwoSeat; }
            else { twoSeat = t == TYPE_F; }
            // 내가 승객석에 앉아 있는데 1인승으로 바뀌었다(드묾 — 보통은 먼저 내린다) → 먼저 내린다
            if (!twoSeat && IsLocalPassenger()) { ForceExitPassengers(); }
            _applied = (byte)t;

            if (ProfileCount() == 0)
            {
                SetAll(EObjects, t != TYPE_F);
                SetAll(FObjects, t == TYPE_F);
            }
            else
            {
                // 다른 형식만의 부품 끔 → 이 형식 켬(여러 형식이 함께 쓰는 부품은 껐다 켜지 않는다)
                GameObject[] mine = np ? np.Objects : null;
                for (int i = 0; i < Profiles.Length; i++)
                {
                    if (i == t || !Profiles[i] || Profiles[i].Objects == null) { continue; }
                    GameObject[] list = Profiles[i].Objects;
                    for (int j = 0; j < list.Length; j++) { if (list[j] && list[j].activeSelf && !HasObject(mine, list[j])) { list[j].SetActive(false); } }
                }
                SetAll(mine, true);
                ApplyRenderers(t);
                MoveSharedParts(t);
                ApplyWheels(t);
                ApplyLaunchPoints(t);
                ApplyWeaponVisuals(t);
                ApplyMissileTemplates(t);
                ApplyPerformance(t);
                if (Decal) { Decal.Refresh(); }
                if (Marks) { Marks.RefreshNow(); }
            }
            // 승객석 오브젝트는 애니메이터가 켜 두므로 상호작용 콜라이더만 켜고 끈다
            if (PassengerCollider && PassengerCollider.enabled != twoSeat) { PassengerCollider.enabled = twoSeat; }
        }

        private void SetAll(GameObject[] list, bool on)
        {
            if (list == null) { return; }
            for (int i = 0; i < list.Length; i++) { if (list[i] && list[i].activeSelf != on) { list[i].SetActive(on); } }
        }

        private bool HasObject(GameObject[] list, GameObject g)
        {
            if (list == null) { return false; }
            for (int i = 0; i < list.Length; i++) { if (list[i] == g) { return true; } }
            return false;
        }

        private bool HasRenderer(Renderer[] list, Renderer r)
        {
            if (list == null) { return false; }
            for (int i = 0; i < list.Length; i++) { if (list[i] == r) { return true; } }
            return false;
        }

        /// 다른 형식만의 렌더러를 끈다(끄기 전 상태를 적어 두고, 형식이 바뀌면 먼저 되돌린 뒤 다시 계산).
        private void ApplyRenderers(int t)
        {
            for (int i = 0; i < _hiddenCount; i++) { if (_hidden[i]) { _hidden[i].enabled = _hiddenWas[i]; } }
            _hiddenCount = 0;
            ACO_AirframeProfile np = ProfileAt(t);
            Renderer[] mine = np ? np.Renderers : null;
            Renderer[] hide = np ? np.HideShared : null;   // 이 형식일 때 끄는 공용 렌더러(F-14 — E 자리 충돌방지등, 2026-12-07)
            int total = hide != null ? hide.Length : 0;
            for (int i = 0; i < Profiles.Length; i++) { if (i != t && Profiles[i] && Profiles[i].Renderers != null) { total += Profiles[i].Renderers.Length; } }
            if (total == 0) { return; }
            if (_hidden == null || _hidden.Length < total) { _hidden = new Renderer[total]; _hiddenWas = new bool[total]; }
            for (int j = 0; hide != null && j < hide.Length; j++)
            {
                Renderer r = hide[j];
                if (!r) { continue; }
                bool dup = false;
                for (int k = 0; k < _hiddenCount; k++) { if (_hidden[k] == r) { dup = true; break; } }
                if (dup) { continue; }
                _hidden[_hiddenCount] = r;
                _hiddenWas[_hiddenCount] = r.enabled;
                _hiddenCount++;
                r.enabled = false;
            }
            for (int i = 0; i < Profiles.Length; i++)
            {
                if (i == t || !Profiles[i] || Profiles[i].Renderers == null) { continue; }
                Renderer[] list = Profiles[i].Renderers;
                for (int j = 0; j < list.Length; j++)
                {
                    Renderer r = list[j];
                    if (!r || HasRenderer(mine, r)) { continue; }
                    bool dup = false;
                    for (int k = 0; k < _hiddenCount; k++) { if (_hidden[k] == r) { dup = true; break; } }
                    if (dup) { continue; }
                    _hidden[_hiddenCount] = r;
                    _hiddenWas[_hiddenCount] = r.enabled;
                    _hiddenCount++;
                    r.enabled = false;
                }
            }
        }

        private void RecordHome()
        {
            if (_homeSet) { return; }
            _homeSet = true;
            int n = SharedParts != null ? SharedParts.Length : 0;
            _homePos = new Vector3[n];
            _homeRot = new Quaternion[n];
            _homeScale = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                if (SharedParts[i] == null) { _homeRot[i] = Quaternion.identity; _homeScale[i] = Vector3.one; continue; }
                _homePos[i] = SharedParts[i].localPosition;
                _homeRot[i] = SharedParts[i].localRotation;
                _homeScale[i] = SharedParts[i].localScale;
            }
            int w = Wheels != null ? Wheels.Length : 0;
            _homeRadius = new float[w];
            for (int i = 0; i < w; i++) { _homeRadius[i] = Wheels[i] ? Wheels[i].radius : 0f; }
        }

        /// 바퀴 반지름(프로필 값이 0이거나 없으면 처음 값).
        private void ApplyWheels(int t)
        {
            if (Wheels == null || Wheels.Length == 0) { return; }
            RecordHome();
            ACO_AirframeProfile p = ProfileAt(t);
            for (int i = 0; i < Wheels.Length; i++)
            {
                if (!Wheels[i]) { continue; }
                float r = (p != null && p.WheelRadius != null && i < p.WheelRadius.Length) ? p.WheelRadius[i] : 0f;
                Wheels[i].radius = r > 0f ? r : _homeRadius[i];
            }
        }

        /// 공용 부품을 형식 t의 앵커 자리로(앵커가 비면 0번 형식 앵커, 그것도 비면 처음 자리).
        private void MoveSharedParts(int t)
        {
            if (SharedParts == null || SharedParts.Length == 0) { return; }
            RecordHome();
            for (int i = 0; i < SharedParts.Length; i++)
            {
                Transform part = SharedParts[i];
                if (part == null) { continue; }
                Transform a = AnchorOf(t, i);
                if (a == null) { a = AnchorOf(0, i); }
                if (a != null)
                {
                    part.SetPositionAndRotation(a.position, a.rotation);
                    if (i < _homeScale.Length) { part.localScale = Vector3.Scale(_homeScale[i], a.localScale); }
                }
                else if (i < _homePos.Length) { part.localPosition = _homePos[i]; part.localRotation = _homeRot[i]; part.localScale = _homeScale[i]; }
            }
        }

        /// 무장 모듈의 원래 발사 지점을 적어 둔다(어느 형식으로든 바꾸기 전 — 적힌 값은 프리팹 그대로인 E/F 지점).
        private void RecordLaunchPoints()
        {
            if (_lpSet) { return; }
            _lpSet = true;
            int nm = 0, nf = 0;
            ACO_DFUNC_Missile[] mods = new ACO_DFUNC_Missile[0];
            for (int i = 0; i < ProfileCount(); i++)
            {
                ACO_AirframeProfile p = Profiles[i];
                if (!p || p.LaunchModules == null) { continue; }
                ACO_DFUNC_Missile[] grown = new ACO_DFUNC_Missile[mods.Length + p.LaunchModules.Length];
                for (int j = 0; j < mods.Length; j++) { grown[j] = mods[j]; }
                int c = mods.Length;
                for (int j = 0; j < p.LaunchModules.Length; j++)
                {
                    ACO_DFUNC_Missile m = p.LaunchModules[j];
                    if (!m) { continue; }
                    bool dup = false;
                    for (int k = 0; k < c; k++) { if (grown[k] == m) { dup = true; break; } }
                    if (!dup) { grown[c] = m; c++; }
                }
                mods = new ACO_DFUNC_Missile[c];
                for (int j = 0; j < c; j++) { mods[j] = grown[j]; }
            }
            nm = mods.Length;
            _lpMods = mods;
            _lpStart = new int[nm];
            _lpCount = new int[nm];
            for (int i = 0; i < nm; i++) { _lpCount[i] = mods[i].LaunchPoints != null ? mods[i].LaunchPoints.Length : 0; _lpStart[i] = nf; nf += _lpCount[i]; }
            _lpFlat = new Transform[nf];
            for (int i = 0; i < nm; i++) { for (int j = 0; j < _lpCount[i]; j++) { _lpFlat[_lpStart[i] + j] = mods[i].LaunchPoints[j]; } }
        }

        /// 형식 t의 발사 지점으로 바꿔 낀다(그 형식 프로필에 없는 모듈은 원래 지점으로). 모든 화면이 같은 형식 번호로 같게 한다.
        private void ApplyLaunchPoints(int t)
        {
            RecordLaunchPoints();
            if (_lpMods == null || _lpMods.Length == 0) { return; }
            ACO_AirframeProfile p = ProfileAt(t);
            for (int i = 0; i < _lpMods.Length; i++)
            {
                ACO_DFUNC_Missile m = _lpMods[i];
                if (!m) { continue; }
                int idx = -1;
                if (p != null && p.LaunchModules != null && p.LaunchStart != null && p.LaunchCount != null && p.LaunchPointsFlat != null)
                {
                    for (int j = 0; j < p.LaunchModules.Length && j < p.LaunchStart.Length && j < p.LaunchCount.Length; j++) { if (p.LaunchModules[j] == m) { idx = j; break; } }
                }
                Transform[] src = _lpFlat;
                int start = _lpStart[i], count = _lpCount[i];
                bool fwd = false;
                if (idx >= 0 && p.LaunchCount[idx] > 0 && p.LaunchStart[idx] + p.LaunchCount[idx] <= p.LaunchPointsFlat.Length)
                {
                    src = p.LaunchPointsFlat; start = p.LaunchStart[idx]; count = p.LaunchCount[idx];
                    fwd = p.LaunchVehicleForward;
                }
                m.LaunchVehicleForward = fwd && !m.KeepLaunchPointDirection;   // MSMC는 F-35B에서도 셀 방향(2026-12-01 사용자)
                Transform[] arr = new Transform[count];
                for (int j = 0; j < count; j++)
                {
                    Transform lp = src[start + j];
                    if (!lp && src != _lpFlat && _lpCount[i] > 0) { lp = _lpFlat[_lpStart[i] + j % _lpCount[i]]; }   // 지점이 지워졌으면 원래 지점(슬롯 수가 원래보다 많으면 돌려 쓴다 — 2026-11-28 검토)
                    arr[j] = lp;
                }
                m.LaunchPoints = arr;
            }
        }

        // ── 기종별 무장 모형(6-380 — 2026-11-30 사용자 "35만의 WeaponVis — 나중에 기종별로 모델 다른 거 쓸 수도"): 특수무장 모형 묶음 · 딸린 효과를 그 형식 것으로 ──
        private ACO_DFUNC_Missile[] _fxMods;
        private ParticleSystem[] _fxFlash;
        private AudioSource[] _fxSound;
        private GameObject[] _fxGlow;
        private ParticleSystem[][] _fxFlashes;
        private GameObject[][] _fxInd;
        private bool _fxSet;

        /// 효과를 바꿔 끼우는 모듈(어느 프로필이든 FxModules에 든 것)의 원래 값을 한 번 적는다.
        private void RecordFx()
        {
            if (_fxSet) { return; }
            _fxSet = true;
            int total = 0;
            for (int i = 0; i < ProfileCount(); i++) { if (Profiles[i] && Profiles[i].FxModules != null) { total += Profiles[i].FxModules.Length; } }
            ACO_DFUNC_Missile[] tmp = new ACO_DFUNC_Missile[total];
            int c = 0;
            for (int i = 0; i < ProfileCount(); i++)
            {
                ACO_AirframeProfile p = Profiles[i];
                if (!p || p.FxModules == null) { continue; }
                for (int j = 0; j < p.FxModules.Length; j++)
                {
                    ACO_DFUNC_Missile m = p.FxModules[j];
                    if (!m) { continue; }
                    bool dup = false;
                    for (int k = 0; k < c; k++) { if (tmp[k] == m) { dup = true; break; } }
                    if (!dup) { tmp[c] = m; c++; }
                }
            }
            _fxMods = new ACO_DFUNC_Missile[c];
            _fxFlash = new ParticleSystem[c];
            _fxSound = new AudioSource[c];
            _fxGlow = new GameObject[c];
            _fxFlashes = new ParticleSystem[c][];
            _fxInd = new GameObject[c][];
            for (int i = 0; i < c; i++)
            {
                ACO_DFUNC_Missile m = tmp[i];
                _fxMods[i] = m;
                _fxFlash[i] = m.LaunchFlash;
                _fxSound[i] = m.LaunchSound;
                _fxGlow[i] = m.LaserGlow;
                _fxFlashes[i] = m.LaunchFlashes;
                _fxInd[i] = m.SlotReadyIndicators;
            }
        }

        /// 형식 t의 특수무장 모형 묶음과 딸린 효과(발사 불꽃 · 발사 소리 · 레이저 빛 · 잔탄 표시)로 바꿔 낀다. 그 형식 프로필에 없으면 원래 것.
        private void ApplyWeaponVisuals(int t)
        {
            ACO_AirframeProfile p = ProfileAt(t);
            // 급유 프로브 끝(드로그 끝이 오는 점) · 조준 레이저가 나가는 점: 그 형식 모델 것 — 비면 원래(E 프로브 뼈 · 타게팅 포드)
            if (Support)
            {
                if (!_probeSet) { _probeSet = true; _origProbeTip = Support.ProbeTip; _origLaserOrigin = Support.LaserOrigin; }
                Support.ProbeTip = p != null && p.ProbeTip != null ? p.ProbeTip : _origProbeTip;
                Support.LaserOrigin = p != null && p.LaserOrigin != null ? p.LaserOrigin : _origLaserOrigin;
            }
            if (Special)
            {
                bool own = p != null && p.SpecialVisuals != null && p.SpecialVisuals.Length > 0;
                Special.SetVisualSet(own ? p.SpecialVisuals : null, own ? p.SpecialExtra : null, own ? p.SpecialExtraOf : null);
            }
            RecordFx();
            for (int i = 0; i < _fxMods.Length; i++)
            {
                ACO_DFUNC_Missile m = _fxMods[i];
                if (!m) { continue; }
                int idx = -1;
                if (p != null && p.FxModules != null)
                {
                    for (int j = 0; j < p.FxModules.Length; j++) { if (p.FxModules[j] == m) { idx = j; break; } }
                }
                ParticleSystem flash = _fxFlash[i];
                AudioSource sound = _fxSound[i];
                GameObject glow = _fxGlow[i];
                ParticleSystem[] flashes = _fxFlashes[i];
                GameObject[] ind = _fxInd[i];
                if (idx >= 0)
                {
                    if (p.FxLaunchFlash != null && idx < p.FxLaunchFlash.Length && p.FxLaunchFlash[idx]) { flash = p.FxLaunchFlash[idx]; }
                    if (p.FxLaunchSound != null && idx < p.FxLaunchSound.Length && p.FxLaunchSound[idx]) { sound = p.FxLaunchSound[idx]; }
                    if (p.FxLaserGlow != null && idx < p.FxLaserGlow.Length && p.FxLaserGlow[idx]) { glow = p.FxLaserGlow[idx]; }
                    if (p.FxFlashStart != null && p.FxFlashCount != null && p.FxFlashesFlat != null && idx < p.FxFlashStart.Length && idx < p.FxFlashCount.Length && p.FxFlashCount[idx] > 0
                        && p.FxFlashStart[idx] + p.FxFlashCount[idx] <= p.FxFlashesFlat.Length)
                    {
                        flashes = new ParticleSystem[p.FxFlashCount[idx]];
                        for (int k = 0; k < flashes.Length; k++) { flashes[k] = p.FxFlashesFlat[p.FxFlashStart[idx] + k]; }
                    }
                    if (p.FxIndStart != null && p.FxIndCount != null && p.FxIndFlat != null && idx < p.FxIndStart.Length && idx < p.FxIndCount.Length && p.FxIndCount[idx] > 0
                        && p.FxIndStart[idx] + p.FxIndCount[idx] <= p.FxIndFlat.Length)
                    {
                        ind = new GameObject[p.FxIndCount[idx]];
                        for (int k = 0; k < ind.Length; k++) { ind[k] = p.FxIndFlat[p.FxIndStart[idx] + k]; }
                    }
                }
                // 켜져 있던 레이저 빛은 새 자리로 넘긴다(바꾸는 동안 쏘는 일은 거의 없다 — 격납고 · 리스폰)
                if (m.LaserGlow && m.LaserGlow != glow && m.LaserGlow.activeSelf)
                {
                    m.LaserGlow.SetActive(false);
                    if (glow) { glow.SetActive(true); }
                }
                // 잔탄 표시: 새 것을 지금 장전 상태로(모듈이 다음 프레임에 다시 맞추지만 첫 프레임에 다 보이지 않게)
                if (ind != null && m.SlotReadyIndicators != null && ind != m.SlotReadyIndicators)
                {
                    for (int k = 0; k < ind.Length && k < m.SlotReadyIndicators.Length; k++)
                    {
                        if (ind[k] && m.SlotReadyIndicators[k]) { ind[k].SetActive(m.SlotReadyIndicators[k].activeSelf); }
                    }
                }
                m.LaunchFlash = flash;
                m.LaunchSound = sound;
                m.LaserGlow = glow;
                m.LaunchFlashes = flashes;
                m.SlotReadyIndicators = ind;
            }
        }

        // ── 기종별 탄 프리팹(6-411 — F-14 AIM-54): 프로필 MissileModules → MissileTemplates, 없으면 원래 프리팹 ──
        private ACO_DFUNC_Missile[] _tmMods;
        private GameObject[] _tmOrig;

        private void ApplyMissileTemplates(int t)
        {
            if (_tmMods == null)
            {
                int total = 0;
                for (int i = 0; i < ProfileCount(); i++) { if (Profiles[i] && Profiles[i].MissileModules != null) { total += Profiles[i].MissileModules.Length; } }
                ACO_DFUNC_Missile[] tmp = new ACO_DFUNC_Missile[total];
                int c = 0;
                for (int i = 0; i < ProfileCount(); i++)
                {
                    ACO_AirframeProfile pp = Profiles[i];
                    if (!pp || pp.MissileModules == null) { continue; }
                    for (int j = 0; j < pp.MissileModules.Length; j++)
                    {
                        ACO_DFUNC_Missile m = pp.MissileModules[j];
                        if (!m) { continue; }
                        bool dup = false;
                        for (int k = 0; k < c; k++) { if (tmp[k] == m) { dup = true; break; } }
                        if (!dup) { tmp[c] = m; c++; }
                    }
                }
                _tmMods = new ACO_DFUNC_Missile[c];
                _tmOrig = new GameObject[c];
                for (int i = 0; i < c; i++) { _tmMods[i] = tmp[i]; _tmOrig[i] = tmp[i].Missile; }   // 아직 어느 형식도 적용 전 = 프리팹 그대로
            }
            ACO_AirframeProfile p = ProfileAt(t);
            for (int i = 0; i < _tmMods.Length; i++)
            {
                ACO_DFUNC_Missile m = _tmMods[i];
                if (!m) { continue; }
                GameObject want = _tmOrig[i];
                if (p != null && p.MissileModules != null && p.MissileTemplates != null)
                {
                    for (int j = 0; j < p.MissileModules.Length && j < p.MissileTemplates.Length; j++) { if (p.MissileModules[j] == m && p.MissileTemplates[j]) { want = p.MissileTemplates[j]; break; } }
                }
                m.SetMissileTemplate(want);
            }
        }

        /// 지금 형식에 후방석 미사일이 있는가(2인승이고 NoRearWeapon이 아님 — ACO_WsoWeapon이 묻는다).
        public bool RearWeaponAllowed()
        {
            ACO_AirframeProfile p = CurrentProfile();
            if (p != null) { return p.TwoSeat && !p.NoRearWeapon; }
            return IsTwoSeat();
        }

        /// 지금 형식의 후방석 무장이 RIO 피닉스인가(F-14 — 6-415).
        public bool RearPhoenix()
        {
            ACO_AirframeProfile p = CurrentProfile();
            return p != null && p.RearPhoenix;
        }

        private Transform AnchorOf(int t, int i)
        {
            ACO_AirframeProfile p = ProfileAt(t);
            if (p == null || p.Anchors == null || i >= p.Anchors.Length) { return null; }
            return p.Anchors[i];
        }

        /// 성능: 원래 값(InheritSav)과 프로필 값 사이를 오갈 때만 SAV 값 · 관성을 쓰고 강화 기준값을 다시 잡게 한다.
        /// E ↔ F처럼 둘 다 원래 값이면 아무것도 쓰지 않는다(6-373 1단계 — 겉으로 그대로).
        private void ApplyPerformance(int t)
        {
            if (AirVehicle == null) { return; }
            ACO_AirframeProfile p = ProfileAt(t);
            int want = (p != null && !p.InheritSav) ? t : -1;
            if (want == _perfApplied) { return; }
            // SAV가 아직 시작 전이면(늦게 들어온 화면에서 형식 동기화가 먼저 올 수 있다 — FullHealth · FullFuel · …Start 값이 0) 나중에 다시 한다(2026-11-29 검토)
            if (Entity == null || !Entity.Initialized || AirVehicle.FullHealth <= 0f)
            {
                if (!_perfRetry) { _perfRetry = true; SendCustomEventDelayedFrames(nameof(_RetryPerformance), 10); }
                return;
            }
            Rigidbody rb = AirVehicle.VehicleRigidbody;
            // 강화가 걸려 있으면(자유 비행에서 내려도 사양을 남긴다) 먼저 풀어 SAV를 맨 값으로 — 원래 값 기록 · 실속각 기준이 강화된 값으로 굳지 않게(2026-11-29 검토)
            if (Upgrades) { Upgrades._SuspendForSwitch(); }
            if (_perfApplied == -1 && _savDefault == null)
            {
                // 원래 값을 처음 떠날 때 한 번 잰다(강화를 푼 맨 값)
                _savDefault = ReadSav();
                if (rb) { _defInertia = rb.inertiaTensor; _defInertiaRot = rb.inertiaTensorRotation; }
            }
            if (want == -1 && _savDefault == null) { _perfApplied = -1; if (Upgrades) { Upgrades._ResumeAfterSwitch(); } return; }   // 아직 원래 값 그대로

            float[] v = want == -1 ? _savDefault : p.PerfArray();
            WriteSav(v);
            if (rb)
            {
                // 무게중심(CenterOfMass가 공용 부품이면 방금 옮겼다) — SAV SetCoM_ITR과 같은 식. SetCoM_ITR은 관성 회전에 배율 · 뒤집기를 또 걸어
                // 프로필에 관성 값이 없으면 전환할 때마다 회전이 쌓였다(2026-11-30 디버깅)
                Transform vt = AirVehicle.VehicleTransform;
                if (AirVehicle.CenterOfMass && vt) { rb.centerOfMass = vt.InverseTransformDirection(AirVehicle.CenterOfMass.position - vt.position); }
                if (want == -1) { rb.inertiaTensor = _defInertia; rb.inertiaTensorRotation = _defInertiaRot; }
                else if (p.HasInertia) { rb.inertiaTensor = p.InertiaTensor; rb.inertiaTensorRotation = p.InertiaTensorRotation; }
            }
            _perfApplied = want;
            if (Upgrades) { Upgrades._ResumeAfterSwitch(); }   // 새 맨 값을 기준으로 다시 잡고, 풀어 뒀으면 다시 건다
        }

        private bool _perfRetry;

        public void _RetryPerformance()
        {
            _perfRetry = false;
            ApplyPerformance(SafeType());
        }

        private float[] ReadSav()
        {
            SaccAirVehicle s = AirVehicle;
            float[] v = new float[PERF_COUNT];
            v[0] = s.ThrottleStrength; v[1] = s.AfterburnerThrustMulti; v[2] = s.AccelerationResponse; v[3] = s.EngineSpoolDownSpeedMulti;
            v[4] = s.PitchStrength; v[5] = s.YawStrength; v[6] = s.RollStrength;
            // 추력편향 · 속도 양력은 SAV가 매 프레임 바꿀 수 있어 시작값(…Start)을 읽는다
            v[7] = (float)s.GetProgramVariable("PitchThrustVecMultiStart");
            v[8] = (float)s.GetProgramVariable("YawThrustVecMultiStart");
            v[9] = (float)s.GetProgramVariable("RollThrustVecMultiStart");
            v[10] = s.Lift; v[11] = s.MaxLift;
            v[12] = (float)s.GetProgramVariable("VelLiftStart");
            v[13] = (float)s.GetProgramVariable("VelLiftMaxStart");
            v[14] = s.AirFriction; v[15] = s.MaxGs;
            v[16] = s.FullHealth; v[17] = s.FullFuel; v[18] = s.FuelConsumption;
            v[19] = s.VTOLThrottleStrengthMulti; v[20] = s.VTOLPitchThrustVecMulti; v[21] = s.VTOLYawThrustVecMulti; v[22] = s.VTOLRollThrustVecMulti;
            v[23] = s.VTOLMaxAngle; v[24] = s.VTOLLoseControlSpeed; v[25] = s.VTOLenabled ? 1f : 0f; v[26] = s.VTOLAllowAfterburner ? 1f : 0f;
            return v;
        }

        /// SAV에 성능 값을 넣고, SAV가 시작할 때 한 번 계산해 두는 값을 다시 맞춘다(6-364 주의 2).
        private void WriteSav(float[] v)
        {
            SaccAirVehicle s = AirVehicle;
            s.ThrottleStrength = v[0]; s.AfterburnerThrustMulti = v[1]; s.AccelerationResponse = v[2]; s.EngineSpoolDownSpeedMulti = v[3];
            s.ThrottleStrengthAB = s.ThrottleStrength * (s.AfterburnerThrustMulti - 1f);
            s.PitchStrength = v[4]; s.YawStrength = v[5]; s.RollStrength = v[6];
            s.PitchThrustVecMulti = v[7]; s.YawThrustVecMulti = v[8]; s.RollThrustVecMulti = v[9];
            s.SetProgramVariable("PitchThrustVecMultiStart", v[7]);
            s.SetProgramVariable("YawThrustVecMultiStart", v[8]);
            s.SetProgramVariable("RollThrustVecMultiStart", v[9]);
            s.Lift = v[10]; s.MaxLift = v[11];
            s.VelLift = v[12]; s.VelLiftMax = v[13];
            s.SetProgramVariable("VelLiftStart", v[12]);
            s.SetProgramVariable("VelLiftMaxStart", v[13]);
            s.AirFriction = v[14]; s.MaxGs = v[15];
            // 체력 · 연료: 최대값을 바꾸고 남은 양도 같은 비율로(보관 중이면 가득)
            if (s.FullHealth > 0f) { s.Health = s.Health * (v[16] / s.FullHealth); }
            s.FullHealth = v[16];
            if (s.FullFuel > 0f) { s.Fuel = s.Fuel * (v[17] / s.FullFuel); }
            s.FullFuel = v[17];
            s.FuelConsumption = v[18];
            s.FuelConsumptionAB = s.FuelConsumption * (s.FuelConsumptionABMulti - 1f);
            s.VTOLThrottleStrengthMulti = v[19]; s.VTOLPitchThrustVecMulti = v[20]; s.VTOLYawThrustVecMulti = v[21]; s.VTOLRollThrustVecMulti = v[22];
            s.VTOLMaxAngle = v[23]; s.VTOLLoseControlSpeed = v[24];
            s.SetProgramVariable("vtolangledif", s.VTOLMaxAngle - s.VTOLMinAngle);
            // 노즐 도는 빠르기 — SAV가 Start에서 한 번만 구한다(각도 범위가 바뀌면 조종사 화면만 옛 빠르기로 돌았다, 2026-11-30 디버깅)
            s.SetProgramVariable("VTOLAngleDivider", s.VTOLAngleTurnRate / Mathf.Max(s.VTOLMaxAngle - s.VTOLMinAngle, 0.001f));
            s.VTOLenabled = v[25] > 0.5f || s.VTOLOnly;
            s.VTOLAllowAfterburner = v[26] > 0.5f;
        }

        /// 뒷자리(승객석)의 좌석 번호(SaccEntity.VehicleSeats) — 없으면 -1.
        public int RearSeatIndex()
        {
            if (Entity == null || Entity.VehicleSeats == null) { return -1; }
            SaccVehicleSeat[] seats = Entity.VehicleSeats;
            for (int i = 0; i < seats.Length; i++)
            {
                if (i == Entity.PilotSeat || !seats[i]) { continue; }
                if (PassengerSeat == null || seats[i].gameObject == PassengerSeat) { return i; }
            }
            return -1;
        }

        /// 뒷자리에 앉은 플레이어 ID — 비었으면 -1.
        public int RearPlayerId()
        {
            int i = RearSeatIndex();
            if (i < 0 || Entity.SeatedPlayers == null || i >= Entity.SeatedPlayers.Length) { return -1; }
            return Entity.SeatedPlayers[i];
        }

        /// 출격한 2인승(조종석에 사람)이고 뒷자리가 비었는가(6-344 — 브리핑 패널에서 탑승).
        public bool CanBoardRear()
        {
            return IsTwoSeat() && Entity != null && Entity.Occupied && !Entity.dead && RearSeatIndex() >= 0 && RearPlayerId() < 0;
        }

        /// 이 화면의 나를 뒷자리에 앉힌다(조건은 부르는 쪽이 확인). 멀리서도 좌석으로 옮겨진다.
        public void BoardRear()
        {
            int i = RearSeatIndex();
            if (i >= 0) { Entity.VehicleSeats[i].Interact(); }
        }

        /// 조종석 말고 다른 좌석에 누가 앉아 있는가.
        public bool HasPassenger()
        {
            if (Entity == null || Entity.SeatedPlayers == null) { return false; }
            int[] seated = Entity.SeatedPlayers;
            for (int i = 0; i < seated.Length; i++) { if (i != Entity.PilotSeat && seated[i] >= 0) { return true; } }
            return false;
        }

        /// 이 화면의 내가 이 기체의 승객석(조종석이 아닌 좌석)에 앉아 있는가.
        public bool IsLocalPassenger()
        {
            return Entity != null && Entity.MySeat > -1 && Entity.MySeat != Entity.PilotSeat;
        }

        /// 모든 화면에 보낸다: 이 기체의 승객석에 앉은 사람만 자기 화면에서 내리고 브리핑실로(암전).
        public void ForceExitPassengers()
        {
            if (!IsLocalPassenger()) { return; }
            if (Flow) { Flow.ForceToBriefing(); }
            else { Entity.ExitStation(); }   // 게임 진행이 연결되지 않았으면(Bake 전) 좌석에서만 내린다
        }
    }
}
