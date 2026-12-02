using SaccFlightAndVehicles;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace ACO
{
    /// 기체 도장(6-367 — 플레이어 기체마다, 수동 동기화 — 오너 = 칠한 조종사). 조종석에 앉으면(ACO_VehicleUpgrades.SFEXT_O_PilotEnter)
    /// 내 장착 도장 번호(ACO_PaintCatalog 순서)와 내 플레이어 ID를 보낸다. 모든 화면: 몸통 · 캐노피 틀(E · F 둘 다)의 기체 머티리얼 칸만
    /// 도장 머티리얼(ACO/AircraftPaint)로 바꾸고 무늬 · 색을 MaterialPropertyBlock으로 넣는다. 도장이 없으면 원래 머티리얼로 되돌린다.
    /// 보이는 조건: 번호가 목록에 있고, 칠한 사람이 인스턴스에 있고, 조종석에 사람이 있거나 프리플라이트(내려도 다른 사람이 탈 때까지 유지).
    ///  - 미션 모드에서 내리면 지운다(ACO_VehicleUpgrades). 프리플라이트는 내려도 · 격추 · 리스폰돼도 남긴다 — 프리플라이트가 꺼지면
    ///    빈 기체는 안 보이게 하고 오너가 값을 지운다(1초마다 확인 — 칠한 값이 있을 때만).
    ///  - 칠한 사람이 나가면 각 화면이 원래 도장으로 보인다(네트워크 없이 — 오너가 바뀌어도 맞다).
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class ACO_VehiclePaint : UdonSharpBehaviour
    {
        [Header("연결 (설치 도구 · Bake가 넣는다)")]
        public SaccEntity Entity;
        [Tooltip("도장 목록(Bake가 넣는다 — 진행도와 같은 오브젝트)")]
        public ACO_PaintCatalog Catalog;
        [Tooltip("진행도(Bake가 넣는다) — 장착 도장 · 프리플라이트")]
        public ACO_PlayerProgress Progress;
        [Tooltip("칠하는 렌더러(Main · Canopy의 E · F — 설치 도구가 넣는다). 바퀴 · 조종석 · 유리는 넣지 않는다")]
        public Renderer[] Renderers;
        [Tooltip("렌더러마다 기체 머티리얼 칸 번호")]
        public int[] Slots;
        [Tooltip("렌더러마다 도장 머티리얼(ACO/AircraftPaint — 그 형식의 기체 텍스처)")]
        public Material[] PaintMaterials;
        [Tooltip("빌드 메시 데이터 지킴이(설치 도구가 넣는다 — Optimize Mesh Data가 도장 정점 데이터를 지우지 않게 도장 머티리얼을 단 렌더러들). 시작할 때 끈다")]
        public GameObject MeshKeep;

        [UdonSynced] private short _scheme = -1;   // 도장 번호(-1 = 원래 도장)
        [UdonSynced] private int _pilotId;          // 칠한 조종사(playerId)

        private Material[] _orig;      // 렌더러마다 원래 기체 머티리얼
        private MaterialPropertyBlock _mpb;
        private int _shown = -2;       // 지금 칠해 둔 번호(-1 = 원래)
        private int _leftId = -1;      // 나간 플레이어(OnPlayerLeft 동안에는 아직 유효하게 나온다)
        private bool _loop;

        void Start()
        {
            if (MeshKeep) { MeshKeep.SetActive(false); }
            Capture();
            Apply();
        }

        private void Capture()
        {
            if (_orig != null || Renderers == null) { return; }
            _orig = new Material[Renderers.Length];
            for (int i = 0; i < Renderers.Length; i++)
            {
                Renderer r = Renderers[i];
                if (!r || Slots == null || i >= Slots.Length) { continue; }
                Material[] mats = r.sharedMaterials;
                if (Slots[i] >= 0 && Slots[i] < mats.Length) { _orig[i] = mats[Slots[i]]; }
            }
        }

        /// 내가 이 기체 조종석에 앉았다: 내 장착 도장을 보낸다(없으면 원래 도장).
        public void LocalPilotEnter()
        {
            VRCPlayerApi me = Networking.LocalPlayer;
            if (!Utilities.IsValid(me)) { return; }
            if (!Networking.IsOwner(gameObject)) { Networking.SetOwner(me, gameObject); }
            int s = Catalog && Progress ? Catalog.IndexOf(Progress.GetPaintEquipped()) : -1;
            _scheme = (short)s;
            _pilotId = me.playerId;
            RequestSerialization();
            Apply();
            if (Progress) { Progress.SetPaintVehicle(this); }
        }

        /// 내가 내렸다. keep(프리플라이트)이면 값을 남기고, 아니면 지운다.
        public void LocalPilotExit(bool keep)
        {
            if (Progress) { Progress.ClearPaintVehicle(this); }
            if (!keep && Networking.IsOwner(gameObject) && (_scheme >= 0 || _pilotId != 0))
            {
                _scheme = -1;
                _pilotId = 0;
                RequestSerialization();
            }
            Apply();
        }

        public override void OnDeserialization() { Apply(); }

        public override void OnPlayerLeft(VRCPlayerApi player)
        {
            if (Utilities.IsValid(player) && player.playerId == _pilotId)
            {
                _leftId = _pilotId;
                Apply();
            }
        }

        /// 칠한 값이 있는 동안 1초마다: 프리플라이트가 꺼졌거나 탑승 상태가 바뀌었는지 본다.
        public void _Tick()
        {
            _loop = false;
            // 프리플라이트가 꺼졌는데 빈 기체에 칠한 값이 남았다 → 오너가 지운다(다시 켜도 옛 도장이 나오지 않게)
            if (_scheme >= 0 && Networking.IsOwner(gameObject) && !FreeFlight() && !Occupied())
            {
                _scheme = -1;
                _pilotId = 0;
                RequestSerialization();
            }
            Apply();
        }

        private bool FreeFlight() { return Progress != null && Progress.FreeFlight; }
        private bool Occupied() { return Entity != null && Entity.Occupied; }

        /// 지금 보일 도장 번호(-1 = 원래).
        private int Visible()
        {
            if (_scheme < 0 || Catalog == null || !Catalog.Valid(_scheme)) { return -1; }
            if (_pilotId == _leftId || !Utilities.IsValid(VRCPlayerApi.GetPlayerById(_pilotId))) { return -1; }
            if (!Occupied() && !FreeFlight()) { return -1; }
            return _scheme;
        }

        private void Apply()
        {
            if (_scheme >= 0 && !_loop)
            {
                _loop = true;
                SendCustomEventDelayedSeconds(nameof(_Tick), 1f);
            }
            int want = Visible();
            if (want == _shown || Renderers == null || Slots == null) { return; }
            Capture();
            _shown = want;
            if (want >= 0 && _mpb == null) { _mpb = new MaterialPropertyBlock(); }
            for (int i = 0; i < Renderers.Length; i++)
            {
                Renderer r = Renderers[i];
                if (!r || i >= Slots.Length) { continue; }
                Material[] mats = r.sharedMaterials;
                int slot = Slots[i];
                if (slot < 0 || slot >= mats.Length) { continue; }
                Material m = want >= 0 && PaintMaterials != null && i < PaintMaterials.Length ? PaintMaterials[i] : null;
                mats[slot] = m != null ? m : _orig[i];
                r.sharedMaterials = mats;
                if (m == null) { continue; }
                r.GetPropertyBlock(_mpb);
                _mpb.SetFloat("_Mode", Catalog.GetMode(want));
                _mpb.SetFloat("_PatScale", Catalog.GetScale(want));
                _mpb.SetColor("_ColA", Catalog.GetColorA(want));
                _mpb.SetColor("_ColB", Catalog.GetColorB(want));
                _mpb.SetColor("_ColC", Catalog.GetColorC(want));
                r.SetPropertyBlock(_mpb);
            }
        }

        /// 도장을 다시 칠한다(2026-11-28): 형식 모델(F-35B)이 꺼졌다 켜지면 그 애니메이터가 다시 묶이면서 렌더러 프로퍼티 블록을 자기 값(발광색)만 남기고
        /// 덮어 도장 색 · 무늬가 0이 됐다(머티리얼은 도장 그대로라 무늬 없는 단색) — ACO_AnimatorMirror가 켜질 때 몇 프레임 뒤 부른다.
        public void _Reapply()
        {
            _shown = -2;
            Apply();
        }

        /// 지금 보이는 도장 번호(-1 = 원래) — 디버그 표시용.
        public int GetShownScheme() { return _shown; }
    }
}
