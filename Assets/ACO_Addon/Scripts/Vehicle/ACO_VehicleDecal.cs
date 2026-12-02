using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace ACO
{
    /// 실기체 데칼(플레이어 기체마다, 수동 동기화 — 오너 = 조종사): 조종석에 앉으면(ACO_VehicleUpgrades가 LocalPilotEnter) 내 데칼 이미지 URL(스튜디오, 이번 접속)과
    /// 저장된 자리 2개(기종 DecalKey — 샘플 기준 상대값 = 이 기체 기준점 기준 상대값)를 동기화 값으로 보낸다. 내리면 끈다.
    /// 모든 클라이언트: 받은 자리에 프로젝터 2개(이 기체 기준점 자식)를 놓고, 스튜디오가 받아 둔 이미지(대기열·캐시)를 머티리얼에 넣어 켠다.
    /// 다른 사람 데칼은 스튜디오의 HIDE OTHERS가 켜져 있으면 숨긴다. 이미지를 못 받으면 꺼 두고 계속 기다린다 —
    /// 스튜디오가 다른 사람 이미지를 시간을 두고 다시 받아(6-267) 받아지면 그때 켠다. 캐시에서 밀려난 이미지도 다시 부탁한다.
    /// 라운델(6-191): 내 라운델 이미지 URL(스튜디오 ROUNDEL)도 같이 보낸다 — 자리는 고정(기체에 붙은 판 Roundels — 동체 양옆, 왼쪽 날개 위, 오른쪽 날개 아래).
    /// 이미지가 없으면 안 보인다. 판들은 처음 켤 때 머티리얼 하나를 복제해 같이 쓴다(기체마다 따로 — 프리팹 머티리얼을 건드리지 않는다).
    /// 라운델 자리 켜기(6-368): 판마다 자리 비트(RoundelBits — ACO_VehicleMarks.M_RND_*)가 조종사의 표시 설정(PlayerData)에 켜져 있을 때만 보인다.
    /// 보이는 동안 2초마다 조종사 설정을 다시 읽는다(프리플라이트에서 내려 [표시] 탭을 바꾼 경우).
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class ACO_VehicleDecal : UdonSharpBehaviour
    {
        [Tooltip("기종 — 격납고 스튜디오 DecalKey와 같으면 그 샘플에서 정한 자리를 쓴다")]
        public string DecalKey = "default";
        [Tooltip("기체 형식마다 데칼 자리 키(6-376 — 형식 번호 순서, 비면 DecalKey). F-35B는 자기 샘플에서 정한 자리를 쓴다")]
        public string[] TypeDecalKeys;
        [Tooltip("격납고 데칼 스튜디오(Bake가 넣는다 — 이미지 받기·내 저장 자리)")]
        public ACO_DecalStudio Studio;
        [Tooltip("기체 형식 스위치(6-374) — 데칼을 지원하지 않는 형식이면 숨긴다")]
        public ACO_AirframeVariant Airframe;
        [Tooltip("프로젝터(기체 기준점 자식)와 각 머티리얼(프로젝터마다 따로 — Bake가 만든다). 0 · 1 데칼, 2 · 3 그 미러 사본(2026-11-27 — 없으면 미러를 안 그린다)")]
        public Transform[] Projectors;
        public Material[] Materials;
        [Tooltip("라운델 판(고정 자리, 기체 표면에 맞춰 구운 메시 — 생성 코드가 넣는다). 비면 라운델 없음")]
        public Renderer[] Roundels;
        [Tooltip("라운델 판마다 자리 비트(ACO_VehicleMarks.M_RND_* — 생성 코드가 넣는다). 비면 모두 켠다")]
        public int[] RoundelBits;
        [Tooltip("라운델 판마다 보이는 기체 형식 비트(6-376 — 비트 t = 형식 t, 0 = 모든 형식). 비면 모두. F-35B는 자기 표면에 맞춘 판을 따로 쓴다")]
        public int[] RoundelTypeMasks;

        [UdonSynced] private VRCUrl _url = VRCUrl.Empty;    // 데칼 1
        [UdonSynced] private VRCUrl _url1 = VRCUrl.Empty;   // 데칼 2
        [UdonSynced] private Vector3 _p0;
        [UdonSynced] private Vector3 _p1;
        [UdonSynced] private Quaternion _r0 = Quaternion.identity;
        [UdonSynced] private Quaternion _r1 = Quaternion.identity;
        [UdonSynced] private float _s0 = 1f;
        [UdonSynced] private float _s1 = 1f;
        [UdonSynced] private byte _flags;   // 1 켜짐, 2 데칼1, 4 데칼2, 8 뒤집기1, 16 뒤집기2, 32 라운델, 64 조종사 사양 있음(6-194)
        [UdonSynced] private int _pilotId;  // 사양을 보낸 조종사(playerId) — 자유 비행 빈 기체의 표시(헐넘버 · 콜사인 · 킬마크)가 읽는다
        [UdonSynced] private VRCUrl _url2 = VRCUrl.Empty;   // 라운델
        [UdonSynced] private byte _mirrorBits;   // 2026-11-27: 1 데칼1 미러, 2 데칼2 미러 — 대칭 사본은 받는 쪽이 계산(프로젝터 3 · 4)
        [UdonSynced] private byte _decalType;    // 2026-11-29: 데칼 자리를 잰 기체 형식 — 자유 비행에서 남긴 뒤 형식이 바뀌면 데칼은 숨긴다(자리가 다른 형식 기준)

        private const int FLAG_ROUNDEL = 32;
        private const int FLAG_PILOT = 64;
        private const int ROUNDEL = 2;   // 이미지 칸 번호(0·1 데칼, 2 라운델)
        private string[] _appliedUrl = new string[] { "", "", "" };
        private bool[] _waiting = new bool[3];   // 보여야 하는데 이미지가 아직(실패해도 계속 — 스튜디오가 다른 사람 이미지를 다시 받는다, 6-267)
        private bool[] _texReady = new bool[3];
        private Material _roundelMat;
        private float _pollTimer;
        private float _maskTimer;
        private int _roundelMask = -1;   // 지금 판에 적용한 조종사 설정
        private bool _roundelShown;

        void Start() { Apply(); }

        /// 내가 이 기체에 탔다: 내 데칼을 보낸다(이미지 URL이 없으면 끈다).
        public void LocalPilotEnter()
        {
            if (Studio == null) { return; }
            VRCPlayerApi me = Networking.LocalPlayer;
            if (!Utilities.IsValid(me)) { return; }
            Networking.SetOwner(me, gameObject);
            VRCUrl url0 = Studio.GetUrl(0);
            VRCUrl url1 = Studio.GetUrl(1);
            string key = DecalKey;
            int type = Airframe != null ? Airframe.CurrentType() : 0;
            if (TypeDecalKeys != null && type < TypeDecalKeys.Length && !string.IsNullOrEmpty(TypeDecalKeys[type])) { key = TypeDecalKeys[type]; }
            bool on0 = Studio.HasPose(key, 0) && url0 != null && !string.IsNullOrEmpty(url0.Get());
            bool on1 = Studio.HasPose(key, 1) && url1 != null && !string.IsNullOrEmpty(url1.Get());
            VRCUrl url2 = Studio.GetRoundelUrl();
            bool on2 = Roundels != null && Roundels.Length > 0 && url2 != null && !string.IsNullOrEmpty(url2.Get());
            byte f = FLAG_PILOT;   // 데칼이 없어도 — 표시(ACO_VehicleMarks)가 마지막 조종사를 안다
            _pilotId = me.playerId;
            _decalType = (byte)Mathf.Clamp(type, 0, 255);
            if (on0 || on1 || on2) { f |= 1; }
            if (on2) { f |= FLAG_ROUNDEL; }
            if (on0) { f |= 2; _p0 = Studio.GetPos(key, 0); _r0 = Studio.GetRot(key, 0); _s0 = Studio.GetSize(key, 0); if (Studio.GetFlip(key, 0)) { f |= 8; } }
            if (on1) { f |= 4; _p1 = Studio.GetPos(key, 1); _r1 = Studio.GetRot(key, 1); _s1 = Studio.GetSize(key, 1); if (Studio.GetFlip(key, 1)) { f |= 16; } }
            _flags = f;
            _mirrorBits = (byte)((on0 && Studio.GetMirror(key, 0) ? 1 : 0) | (on1 && Studio.GetMirror(key, 1) ? 2 : 0));
            _url = on0 ? url0 : VRCUrl.Empty;
            _url1 = on1 ? url1 : VRCUrl.Empty;
            _url2 = on2 ? url2 : VRCUrl.Empty;
            RequestSerialization();
            Apply();
        }

        /// 내가 내렸다: 끈다.
        public void LocalPilotExit()
        {
            if (!Networking.IsOwner(gameObject)) { return; }
            _flags = 0;
            _mirrorBits = 0;
            _pilotId = 0;
            _url = VRCUrl.Empty;
            _url1 = VRCUrl.Empty;
            _url2 = VRCUrl.Empty;
            RequestSerialization();
            Apply();
        }

        public override void OnDeserialization() { Apply(); }

        private void Apply()
        {
            bool on = (_flags & 1) != 0;
            bool mine = Networking.IsOwner(gameObject);
            if (on && !mine && Studio != null && Studio.HideOthers()) { on = false; }
            // 데칼(프로젝터)은 데칼 지원 형식만, 라운델은 표시(마킹) 지원 형식만(6-376 — F-35B는 표시 먼저)
            bool active = on && (Airframe == null || (Airframe.DecalsAllowed() && Airframe.CurrentType() == _decalType));
            bool marksOn = on && (Airframe == null || Airframe.MarksAllowed());
            Prepare(0, _url, active && (_flags & 2) != 0);
            Prepare(1, _url1, active && (_flags & 4) != 0);
            bool a0 = active && (_flags & 2) != 0;
            bool a1 = active && (_flags & 4) != 0;
            SetOne(0, 0, a0, _p0, _r0, _s0, (_flags & 8) != 0);
            SetOne(1, 1, a1, _p1, _r1, _s1, (_flags & 16) != 0);
            // 미러 사본(기체 좌우 대칭 — 스튜디오 미리보기와 같은 식): 위치 x 반대, 회전 거울 반사, 좌우 뒤집기. 가운데 선 가까이면 그리지 않는다
            float skip = Studio != null ? Studio.GetMirrorCenterSkip() : 0.05f;
            SetOne(2, 0, a0 && (_mirrorBits & 1) != 0 && Mathf.Abs(_p0.x) >= skip, new Vector3(-_p0.x, _p0.y, _p0.z), new Quaternion(_r0.x, -_r0.y, -_r0.z, _r0.w), _s0, (_flags & 8) == 0);
            SetOne(3, 1, a1 && (_mirrorBits & 2) != 0 && Mathf.Abs(_p1.x) >= skip, new Vector3(-_p1.x, _p1.y, _p1.z), new Quaternion(_r1.x, -_r1.y, -_r1.z, _r1.w), _s1, (_flags & 16) == 0);
            bool roundel = marksOn && (_flags & FLAG_ROUNDEL) != 0;
            Prepare(ROUNDEL, _url2, roundel);
            SetRoundel(roundel && _texReady[ROUNDEL]);
        }

        private VRCUrl UrlOf(int i) { return i == 0 ? _url : (i == 1 ? _url1 : _url2); }

        /// 이 기체가 지금 이 이미지를 보이려 하는가(스튜디오 캐시가 밀어내기 · 메모리 해제 전에 묻는다 — 2026-11-26).
        public bool UsesUrl(string u)
        {
            if (string.IsNullOrEmpty(u) || (_flags & 1) == 0) { return false; }
            if ((_flags & 2) != 0 && _url != null && _url.Get() == u) { return true; }
            if ((_flags & 4) != 0 && _url1 != null && _url1.Get() == u) { return true; }
            return (_flags & FLAG_ROUNDEL) != 0 && _url2 != null && _url2.Get() == u;
        }

        /// 라운델 판을 켜고 끈다. 처음 켤 때 첫 판의 머티리얼을 복제해 모든 판에 같이 준다(기체마다 하나).
        private void SetRoundel(bool show)
        {
            if (Roundels == null || Roundels.Length == 0) { return; }
            if (show && Studio != null)
            {
                Texture2D tex = Studio.GetTexture(_url2);
                if (tex == null) { show = false; }
                else
                {
                    if (_roundelMat == null && Roundels[0] != null)
                    {
                        _roundelMat = Roundels[0].material;
                        for (int i = 1; i < Roundels.Length; i++) { if (Roundels[i]) { Roundels[i].sharedMaterial = _roundelMat; } }
                    }
                    if (_roundelMat != null) { _roundelMat.SetTexture("_MainTex", tex); }
                }
            }
            _roundelShown = show;
            _roundelMask = show ? PilotMask() : -1;
            int type = Airframe != null ? Airframe.CurrentType() : 0;
            for (int i = 0; i < Roundels.Length; i++)
            {
                if (!Roundels[i]) { continue; }
                bool typeOk = RoundelTypeMasks == null || i >= RoundelTypeMasks.Length || RoundelTypeMasks[i] == 0 || (RoundelTypeMasks[i] & (1 << type)) != 0;
                bool on = show && typeOk && (RoundelBits == null || i >= RoundelBits.Length || (_roundelMask & RoundelBits[i]) != 0);
                Roundels[i].enabled = on;
            }
        }

        /// 라운델을 보여 주는 조종사의 표시 설정(없으면 기본).
        private int PilotMask()
        {
            VRCPlayerApi p = _pilotId > 0 ? VRCPlayerApi.GetPlayerById(_pilotId) : null;
            return ACO_VehicleMarks.ReadMask(p);
        }

        // 보여야 하는데 이미지가 아직이면: 받아 둔 게 있으면 바로, 없으면 스튜디오에 부탁하고 기다린다
        private void Prepare(int i, VRCUrl url, bool wanted)
        {
            string u = url != null ? url.Get() : "";
            if (u != _appliedUrl[i])
            {
                _appliedUrl[i] = u;
                _texReady[i] = false;
                _waiting[i] = false;
            }
            if (!wanted || u.Length == 0 || Studio == null)
            {
                if (!wanted) { _waiting[i] = false; }
                return;
            }
            // 받아 둔 적이 있어도 스튜디오 캐시에서 내려갔으면(안 보이는 동안 메모리 해제) 다시 부탁한다 — 내려간 텍스처를 그대로 쓰지 않게
            if (Studio.GetTexture(url) != null) { _texReady[i] = true; _waiting[i] = false; }
            else
            {
                _texReady[i] = false;
                Studio.Request(url);   // 이미 있거나(받는 중 · 실패 포함) 대기 중이면 그대로
                _waiting[i] = true;
            }
        }

        /// 프로젝터 i에 이미지 칸 src(0 · 1)의 데칼을 놓는다(미러 사본은 i = 2 · 3, src = 원본).
        private void SetOne(int i, int src, bool on, Vector3 p, Quaternion r, float s, bool flip)
        {
            if (Projectors == null || i >= Projectors.Length || Projectors[i] == null) { return; }
            Material m = Materials != null && i < Materials.Length ? Materials[i] : null;
            Transform t = Projectors[i];
            t.localPosition = p;
            t.localRotation = r;
            bool show = on && _texReady[src];
            // 안 보이는 프로젝터도 기체를 다시 그린다 — 오브젝트째 끈다
            t.gameObject.SetActive(show);
            if (m == null) { return; }
            m.SetFloat("_Size", s);
            m.SetFloat("_Flip", flip ? 1f : 0f);
            if (show && Studio != null)
            {
                Texture2D tex = Studio.GetTexture(UrlOf(src));
                if (tex != null) { m.SetTexture("_MainTex", tex); }
            }
            m.SetFloat("_Visible", show ? 1f : 0f);
        }

        void Update()
        {
            if (_roundelShown)
            {
                _maskTimer -= Time.deltaTime;
                if (_maskTimer <= 0f)
                {
                    _maskTimer = 2f;
                    if (PilotMask() != _roundelMask) { Apply(); }
                }
            }
            if (!_waiting[0] && !_waiting[1] && !_waiting[ROUNDEL] || Studio == null) { return; }
            _pollTimer -= Time.deltaTime;
            if (_pollTimer > 0f) { return; }
            _pollTimer = 0.5f;
            bool changed = false;
            for (int i = 0; i < 3; i++)
            {
                if (!_waiting[i]) { continue; }
                VRCUrl url = UrlOf(i);
                if (Studio.GetTexture(url) != null)
                {
                    _waiting[i] = false;
                    _texReady[i] = true;
                    changed = true;
                }
                else
                {
                    // 실패로 남아도 기다린다(스튜디오가 시간을 두고 다시 받는다). 캐시에서 밀려났으면 다시 부탁한다
                    Studio.Request(url);
                }
            }
            if (changed) { Apply(); }
        }

        /// 사양을 남겨 둔 조종사(playerId, 없으면 0) — 앉으면 켜지고, 미션에서 내리거나 폭발 · 리스폰 · 회수되면 꺼진다(자유 비행은 내려도 남는다, 6-194).
        public int KeptPilotId() { return (_flags & FLAG_PILOT) != 0 ? _pilotId : 0; }

        /// 다른 사람 데칼 숨기기를 바꿨을 때 스튜디오가 부른다.
        public void Refresh() { Apply(); }
    }
}
