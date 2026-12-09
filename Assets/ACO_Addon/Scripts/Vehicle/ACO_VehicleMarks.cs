using UdonSharp;
using UnityEngine;
using TMPro;
using VRC.SDKBase;
using VRC.SDK3.Persistence;
using SaccFlightAndVehicles;

namespace ACO
{
    /// 기체 표시(헐넘버·콜사인·킬마크, 양쪽 면). 동기화 코드 없음 — 조종사의 PlayerData는 VRChat이 모두에게 보내 준다.
    /// 프로젝터가 아니라 기체에 붙인 판이다(ACO/MarkText: 카메라 쪽으로 당겨 Z파이팅이 없고, 멀면 사라진다).
    /// 탑승자가 있는 동안만 보인다(자유 비행은 내려도 마지막 조종사가 월드에 있는 동안 — 6-194). 거리로 끄지 않는다 — 관전 카메라는 내 몸과 멀리 떨어져 있어서, 먼 글자는 셰이더가 지운다. 값이 바뀔 때만 다시 만든다.
    /// 글자는 Black Ops One(A-Z 0-9 - 공백만 담은 고정 폰트 — 콜사인·헐넘버 입력 규칙과 같다).
    /// 킬마크: 한 미션 최고 격추수를 100·10·1 단위 아이콘으로 줄여 그린다(날개 달린 별 / 전투기 3기 편대 / 전투기). 폰트에 기호가 없어 메시로 만든다.
    /// 격납고 미리보기: EntityControl이 비어 있으면 데칼 샘플 기체다 — 탑승자 대신 내 값을 보여 준다.
    /// 자리: 기체 프리팹의 ACO_Marks/Marks 아래를 옮기면 된다 — Bake가 미리보기로 같은 자리를 복사한다.
    /// 표시 설정(6-368 — 데칼 스튜디오 [표시] 탭, ACO_MarkPicker): 조종사의 PlayerData — 켜는 자리 묶음(KEY_MARK_ON, M_* 비트, 없으면 M_DEFAULT = 예전 모습)과
    /// 헐넘버(기수 · 날개 · 꼬리 따로 — 날개 · 꼬리는 없으면 기수 색) · 콜사인 · 킬마크 색(팔레트 번호, 없으면 0 = 검정). 라운델 자리(M_RND_*)는 ACO_VehicleDecal이 같은 값을 읽는다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_VehicleMarks : UdonSharpBehaviour
    {
        private const int ICON_KINDS = 3;

        // 표시 설정 저장 키(조종사 PlayerData — 모두가 읽는다). 절대 바꾸지 않는다
        public const string KEY_MARK_ON = "aco_mark_on";
        public const string KEY_COL_HULL = "aco_mark_col_hull";            // 기수 헐넘버
        public const string KEY_COL_HULL_FLAP = "aco_mark_col_hull_flap";  // 날개(플랩) 헐넘버 — 없으면 기수 색
        public const string KEY_COL_HULL_FIN = "aco_mark_col_hull_fin";    // 꼬리 끝 헐넘버 — 없으면 기수 색
        public const string KEY_COL_NAME = "aco_mark_col_name";
        public const string KEY_COL_KILL = "aco_mark_col_kill";
        // 켜는 자리(비트 — 번호는 바꾸지 않는다, 새 자리는 끝에)
        public const int M_HULL_NOSE = 1;
        public const int M_HULL_FLAP = 2;
        public const int M_HULL_FIN = 4;
        public const int M_RND_FUSE = 8;
        public const int M_RND_WTOP_L = 16;
        public const int M_RND_WTOP_R = 32;
        public const int M_RND_WBOT_L = 64;
        public const int M_RND_WBOT_R = 128;
        public const int M_RND_FIN = 256;
        public const int M_CALLSIGN = 512;
        public const int M_KILLS = 1024;
        /// 설정이 없을 때 = 예전 모습(새 자리는 꺼짐)
        public const int M_DEFAULT = M_HULL_NOSE | M_HULL_FLAP | M_RND_FUSE | M_RND_WTOP_L | M_RND_WBOT_R | M_CALLSIGN | M_KILLS;
        public const int COLOR_COUNT = 10;

        /// 팔레트(번호 = 저장 값 — 순서를 바꾸지 않는다): 검정 · 흰색 · 회색 · 짙은 회색 · 빨강 · 노랑 · 주황 · 파랑 · 금색 · 초록.
        public static Color PaletteColor(int i)
        {
            if (i == 1) { return new Color(0.92f, 0.92f, 0.92f, 1f); }
            if (i == 2) { return new Color(0.55f, 0.57f, 0.6f, 1f); }
            if (i == 3) { return new Color(0.25f, 0.26f, 0.28f, 1f); }
            if (i == 4) { return new Color(0.5f, 0.05f, 0.05f, 1f); }   // 짙은 빨강(2026-11-26 사용자 "너무 밝다" — 0.75 → 0.5)
            if (i == 5) { return new Color(0.95f, 0.8f, 0.12f, 1f); }
            if (i == 6) { return new Color(0.95f, 0.5f, 0.1f, 1f); }
            if (i == 7) { return new Color(0.1f, 0.3f, 0.8f, 1f); }
            if (i == 8) { return new Color(0.85f, 0.66f, 0.22f, 1f); }
            if (i == 9) { return new Color(0.1f, 0.55f, 0.2f, 1f); }
            return new Color(0.019f, 0.019f, 0.019f, 1f);
        }

        /// 그 사람이 켠 자리(없으면 M_DEFAULT).
        public static int ReadMask(VRCPlayerApi p)
        {
            int v;
            if (Utilities.IsValid(p) && PlayerData.TryGetInt(p, KEY_MARK_ON, out v)) { return v; }
            return M_DEFAULT;
        }

        /// 그 사람이 고른 색 번호(없거나 틀리면 0 = 검정).
        public static int ReadColor(VRCPlayerApi p, string key) { return ReadColorOr(p, key, 0); }

        /// 그 사람이 고른 색 번호(없거나 틀리면 fallback).
        public static int ReadColorOr(VRCPlayerApi p, string key, int fallback)
        {
            int v;
            if (Utilities.IsValid(p) && PlayerData.TryGetInt(p, key, out v) && v >= 0 && v < COLOR_COUNT) { return v; }
            return fallback;
        }

        [Header("참조 (Bake가 채운다)")]
        [Tooltip("실제 기체는 반드시 넣는다. 비어 있으면 격납고 샘플로 보고 내 값을 보여 준다")]
        public SaccEntity EntityControl;
        [Tooltip("같은 기체의 데칼(ACO_Decals) — 자유 비행에서 빈 기체에도 마지막 조종사의 표시를 남긴다(6-194). 생성 코드가 넣는다")]
        public ACO_VehicleDecal Decal;
        [Tooltip("기체 형식 스위치(6-374) — 마킹을 지원하지 않는 형식이면 숨긴다")]
        public ACO_AirframeVariant Airframe;
        [Tooltip("글자 묶음 — 보이지 않을 때 이것만 끈다")]
        public GameObject Root;
        public TextMeshPro[] HullTexts;
        [Tooltip("뒷전 플랩 윗면의 헐넘버(6-190) — 플랩 본 아래에 붙어 플랩과 함께 움직인다. 글자 묶음(Root) 밖이라 따로 켜고 끈다")]
        public TextMeshPro[] FlapTexts;
        [Tooltip("플랩 판마다 보이는 기체 형식 비트(6-376 — FlapTexts와 같은 순서, 비트 t = 형식 t, 0 = 모든 형식). 비면 모두")]
        public int[] FlapTypeMasks;
        [Tooltip("형식마다 글자 묶음(6-376 — 형식 번호 순서, 칸이 비면 Root). 지금 형식의 묶음만 켠다 — F-35B는 자기 표면에 맞춘 판 묶음")]
        public GameObject[] TypeRoots;
        [Tooltip("수직 꼬리 끝의 헐넘버(6-368 — 꼬리 바깥면, Marks 아래)")]
        public TextMeshPro[] FinTexts;
        public TextMeshPro[] NameTexts;
        [Tooltip("킬마크 메시를 넣을 곳(양쪽 면이 같은 메시를 쓴다)")]
        public MeshFilter[] KillFilters;

        [Header("표시")]
        [Tooltip("격납고 샘플만: 내가 이 거리(m) 밖이면 끈다")]
        public float ShowRange = 400f;
        [Tooltip("다시 읽는 주기(초)")]
        public float Interval = 1f;
        [Tooltip("킬마크 아이콘 한 변(m)")]
        public float IconSize = 0.1f;
        [Tooltip("킬마크 한 줄의 칸 수 — 넘으면 아랫줄로")]
        public int IconColumns = 10;
        [Tooltip("그리는 아이콘 최대 수")]
        public int MaxIcons = 30;
        [Tooltip("킬마크 색")]
        public Color IconColor = Color.black;

        private float _timer;
        private bool _shown = true;
        private string _hull;
        private string _name;
        private int _kills = -1;
        private Mesh _killMesh;
        private int _mask = -1;
        private int _colHull = -1;
        private int _colFlap = -1;
        private int _colFin = -1;
        private int _colName = -1;
        private int _colKill = -1;
        private int _type = -1;          // 지금 묶음을 맞춘 기체 형식(6-376)
        private bool _typeDirty;
        private int _previewType;        // 격납고 샘플(Airframe 없음): 데칼 스튜디오가 고른 미리보기 형식(6-376 4d)

        /// 격납고 샘플 전용: 미리보기 기체 형식(0 E · 1 F · 2 F-35B — ACO_DecalStudio가 부른다). 실기체는 Airframe을 따른다.
        public void SetPreviewType(int type)
        {
            if (type < 0) { type = 0; }
            if (type == _previewType) { return; }
            _previewType = type;
            Refresh();
        }

        /// 격납고 샘플: 미리보기 형식이 표시를 지원하지 않으면(F-14 — 6-411) 데칼 스튜디오가 숨긴다.
        public void SetPreviewHidden(bool hidden)
        {
            if (hidden == _previewHidden) { return; }
            _previewHidden = hidden;
            Refresh();
        }
        private bool _previewHidden;

        void Update()
        {
            _timer -= Time.deltaTime;
            if (_timer > 0f) { return; }
            _timer = Interval;
            Refresh();
        }

        private void Refresh()
        {
            VRCPlayerApi me = Networking.LocalPlayer;
            bool preview = EntityControl == null;
            bool show = Utilities.IsValid(me);
            VRCPlayerApi pilot = null;
            if (preview)
            {
                show = show && (me.GetPosition() - transform.position).sqrMagnitude < ShowRange * ShowRange;
                if (show) { pilot = me; }
            }
            else if (show && !EntityControl.dead)
            {
                if (EntityControl.Occupied) { pilot = Networking.GetOwner(EntityControl.gameObject); }
                else if (Decal != null)
                {
                    // 자유 비행: 빈 기체에도 마지막 조종사의 표시를 남긴다 — 그 사람이 월드를 나갔으면 숨긴다(소유권이 넘어가 엉뚱한 이름이 보이지 않게)
                    int id = Decal.KeptPilotId();
                    if (id > 0) { pilot = VRCPlayerApi.GetPlayerById(id); }
                }
            }
            if (!Utilities.IsValid(pilot)) { show = false; }
            if (Airframe != null && !Airframe.MarksAllowed()) { show = false; }   // 마킹을 지원하지 않는 기체 형식(6-374)
            if (preview && _previewHidden) { show = false; }                       // 샘플: 꾸미기를 지원하지 않는 미리보기 형식(F-14 — 6-411)
            int type = Airframe != null ? Airframe.CurrentType() : _previewType;
            if (type != _type) { _type = type; _typeDirty = true; }
            SetShown(show);
            if (!show) { return; }

            string hull;
            if (!PlayerData.TryGetString(pilot, ACO_TacName.KEY_HULL, out hull)) { hull = ""; }
            if (hull != _hull)
            {
                _hull = hull;
                SetAll(HullTexts, hull);
                SetAll(FlapTexts, hull);
                SetAll(FinTexts, hull);
            }
            string callsign;
            if (!PlayerData.TryGetString(pilot, ACO_TacName.KEY, out callsign)) { callsign = ""; }
            if (callsign != _name)
            {
                _name = callsign;
                SetAll(NameTexts, callsign);
            }
            // 표시 설정(6-368): 켜는 자리 · 색
            int mask = ReadMask(pilot);
            if (mask != _mask)
            {
                _mask = mask;
                SetActive(HullTexts, (mask & M_HULL_NOSE) != 0);
                SetActive(FinTexts, (mask & M_HULL_FIN) != 0);
                SetActive(NameTexts, (mask & M_CALLSIGN) != 0);
                if (KillFilters != null) { for (int i = 0; i < KillFilters.Length; i++) { if (KillFilters[i]) { KillFilters[i].gameObject.SetActive((mask & M_KILLS) != 0); } } }
                ApplyFlapShown();
            }
            int ch = ReadColor(pilot, KEY_COL_HULL);
            if (ch != _colHull)
            {
                _colHull = ch;
                SetColor(HullTexts, PaletteColor(ch));
            }
            int cf = ReadColorOr(pilot, KEY_COL_HULL_FLAP, ch);
            if (cf != _colFlap)
            {
                _colFlap = cf;
                SetColor(FlapTexts, PaletteColor(cf));
            }
            int cv = ReadColorOr(pilot, KEY_COL_HULL_FIN, ch);
            if (cv != _colFin)
            {
                _colFin = cv;
                SetColor(FinTexts, PaletteColor(cv));
            }
            int cn = ReadColor(pilot, KEY_COL_NAME);
            if (cn != _colName)
            {
                _colName = cn;
                SetColor(NameTexts, PaletteColor(cn));
            }
            int ck = ReadColor(pilot, KEY_COL_KILL);
            int kills;
            if (!PlayerData.TryGetInt(pilot, ACO_PlayerProgress.KEY_BEST_KILLS, out kills)) { kills = 0; }
            if (kills != _kills || ck != _colKill)
            {
                _kills = kills;
                _colKill = ck;
                IconColor = PaletteColor(ck);
                BuildKills(kills);
            }
        }

        /// 표시 설정을 바꿨다(스튜디오 [표시] 탭 — 샘플 기체) — 다음 주기를 기다리지 않고 바로 다시 읽는다.
        public void RefreshNow()
        {
            _timer = 0f;
        }

        private void SetActive(TextMeshPro[] texts, bool on)
        {
            if (texts == null) { return; }
            for (int i = 0; i < texts.Length; i++) { if (texts[i] && texts[i].gameObject.activeSelf != on) { texts[i].gameObject.SetActive(on); } }
        }

        private void SetColor(TextMeshPro[] texts, Color c)
        {
            if (texts == null) { return; }
            for (int i = 0; i < texts.Length; i++) { if (texts[i]) { texts[i].color = c; } }
        }

        /// 플랩 판은 글자 묶음(Root) 밖이라 보일 때 + 플랩 자리를 켰을 때만.
        private void ApplyFlapShown()
        {
            if (FlapTexts == null) { return; }
            bool on = _shown && (_mask < 0 || (_mask & M_HULL_FLAP) != 0);
            for (int i = 0; i < FlapTexts.Length; i++)
            {
                if (!FlapTexts[i]) { continue; }
                bool mine = FlapTypeMasks == null || i >= FlapTypeMasks.Length || FlapTypeMasks[i] == 0 || (FlapTypeMasks[i] & (1 << _type)) != 0;   // 다른 형식의 플랩 판(뼈대에 붙어 있다)은 끈다
                bool want = on && mine;
                if (FlapTexts[i].gameObject.activeSelf != want) { FlapTexts[i].gameObject.SetActive(want); }
            }
        }

        private void SetShown(bool on)
        {
            if (on == _shown && !_typeDirty) { return; }
            _shown = on;
            _typeDirty = false;
            ApplyRoots();
            ApplyFlapShown();
        }

        /// 지금 형식의 글자 묶음만 켠다(6-376 — TypeRoots가 비면 Root 하나).
        private void ApplyRoots()
        {
            GameObject cur = Root;
            if (TypeRoots != null && _type >= 0 && _type < TypeRoots.Length && TypeRoots[_type]) { cur = TypeRoots[_type]; }
            if (TypeRoots != null)
            {
                for (int i = 0; i < TypeRoots.Length; i++)
                {
                    GameObject g = TypeRoots[i];
                    if (g && g != cur && g.activeSelf) { g.SetActive(false); }
                }
            }
            if (Root && Root != cur && Root.activeSelf) { Root.SetActive(false); }
            if (cur && cur.activeSelf != _shown) { cur.SetActive(_shown); }
        }

        private void SetAll(TextMeshPro[] texts, string value)
        {
            if (texts == null) { return; }
            for (int i = 0; i < texts.Length; i++) { if (texts[i]) { texts[i].text = value; } }
        }

        /// 123 = 날개 달린 별 1, 편대 2, 전투기 3. 큰 단위부터 왼쪽 위에서 채우고, 줄마다 가운데 맞춘다.
        private void BuildKills(int kills)
        {
            if (kills < 0) { kills = 0; }
            int hundreds = kills / 100;
            int tens = kills / 10 % 10;
            int ones = kills % 10;
            int n = Mathf.Min(hundreds + tens + ones, Mathf.Max(MaxIcons, 1));
            var v = new Vector3[n * 4];
            var uv = new Vector2[n * 4];
            var c = new Color[n * 4];
            var tris = new int[n * 6];
            int cols = Mathf.Max(IconColumns, 1);
            int rows = (n + cols - 1) / cols;
            float cellU = 1f / ICON_KINDS;
            for (int i = 0; i < n; i++)
            {
                int kind = i < hundreds ? 2 : (i < hundreds + tens ? 1 : 0);
                int row = i / cols;
                int inRow = row < rows - 1 ? cols : n - row * cols;
                float x = (i % cols - inRow * 0.5f) * IconSize;
                float y = (rows * 0.5f - row - 1f) * IconSize;
                int b = i * 4;
                v[b] = new Vector3(x, y, 0f);
                v[b + 1] = new Vector3(x, y + IconSize, 0f);
                v[b + 2] = new Vector3(x + IconSize, y + IconSize, 0f);
                v[b + 3] = new Vector3(x + IconSize, y, 0f);
                float u0 = kind * cellU;
                uv[b] = new Vector2(u0, 0f);
                uv[b + 1] = new Vector2(u0, 1f);
                uv[b + 2] = new Vector2(u0 + cellU, 1f);
                uv[b + 3] = new Vector2(u0 + cellU, 0f);
                c[b] = IconColor;
                c[b + 1] = IconColor;
                c[b + 2] = IconColor;
                c[b + 3] = IconColor;
                int t = i * 6;
                tris[t] = b;
                tris[t + 1] = b + 1;
                tris[t + 2] = b + 2;
                tris[t + 3] = b;
                tris[t + 4] = b + 2;
                tris[t + 5] = b + 3;
            }
            if (_killMesh == null)
            {
                _killMesh = new Mesh();
                if (KillFilters != null)
                {
                    for (int i = 0; i < KillFilters.Length; i++) { if (KillFilters[i]) { KillFilters[i].sharedMesh = _killMesh; } }
                }
            }
            _killMesh.Clear();
            _killMesh.vertices = v;
            _killMesh.uv = uv;
            _killMesh.colors = c;
            _killMesh.triangles = tris;
            _killMesh.RecalculateBounds();
        }
    }
}
