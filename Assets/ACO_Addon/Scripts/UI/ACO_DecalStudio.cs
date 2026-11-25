using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using VRC.SDKBase;
using VRC.SDK3.Components;
using VRC.SDK3.Image;
using VRC.SDK3.Persistence;
using VRC.Udon.Common.Interfaces;

namespace ACO
{
    /// 데칼 스튜디오(격납고, 로컬 — 동기화 없음): 내 데칼 이미지(URL)와 자리를 정한다. 실기체에는 탑승할 때 ACO_VehicleDecal이 보낸다.
    ///  - 이미지: URL 입력 칸(VRCUrlInputField — VRChat 키보드)에 붙여 넣고 LOAD. URL은 플레이어별 URL 저장소(ACO_UrlStore — Player Object 영구 저장,
    ///    PlayerData는 VRCUrl을 못 담는다)에 넣어 두고, 다음 접속에 복원되면 다시 받는다(6-153).
    ///    받기는 이 스크립트 하나가 모든 데칼(내 것·다른 사람 기체 것)을 맡는다: 같은 URL은 한 번만(캐시), 월드 전체 제한(5초에 1장)에 맞춰 차례로(DownloadGap).
    ///    패널에서 고른 이미지가 대기열 맨 앞이다. 실패는 한 번 자동으로 다시 받고, 끝내 실패해도 LOAD를 누르면 다시 받는다. 응답이 없으면 DownloadTimeout 뒤 실패로 친다(대기열이 멈추지 않게).
    ///    불러온 이미지는 패널의 작은 창(LoadedImage)에 비율을 지켜 보인다 — 받는 동안엔 이전 이미지가 남아 있다.
    ///    LOAD는 지금 고른 데칼(1 또는 2)의 이미지를 바꾼다. 이미지를 넣지 않은 데칼은 다른 데칼의 이미지를 같이 쓴다(하나만 넣으면 둘 다 그 이미지).
    ///  - 자리: 격납고 샘플 기체(SampleRoot — 실기체와 같은 모델, 같은 기준점)에 데칼 건(ACO_DecalGun)을 겨누고 방아쇠를 누르는 순간 그 자리에 찍고 저장. 데칼 2개(1·2를 골라 놓는다),
    ///    SIZE ±(×1.15), ROTATE ±(15°), FLIP(좌우), MIRROR(1을 기체 좌우 대칭 자리에 2로 — 좌우도 뒤집어 밖에서 바로 읽힌다), CLEAR(고른 데칼 끄기).
    ///    자리는 샘플 기준 상대값(위치·회전·크기·뒤집기·켜짐)으로 플레이어 영구 저장에 기종(DecalKey)별로 남는다 — 확정·조정할 때마다 바로.
    ///  - HIDE OTHERS: 다른 사람 기체의 데칼을 내 화면에서 숨긴다(저장됨).
    ///  - 탭(6-193): [데칼] [라운델]. URL 칸 · LOAD · 안내 줄 · 이미지 창은 같이 쓰고, LOAD는 지금 탭에 넣는다(데칼 탭 = 고른 데칼 1/2, 라운델 탭 = 라운델).
    ///    라운델(6-191): 라운델 탭에서 LOAD하면 라운델 이미지(URL 저장소 2번 칸)가 되고, 자리는 고정이다(동체 양옆, 왼쪽 날개 위, 오른쪽 날개 아래 — 기체에 붙은 판).
    ///    라운델 지우기 = 라운델 이미지 지우기(안 보인다). 라운델 탭에서는 데칼 건을 쏴도 아무 일도 없다(분사 · 소리도 없음).
    ///  - [도장] 탭(6-367): 고르기는 ACO_PaintPicker가 맡는다 — 탭을 바꿀 때 알려 주고, URL 칸 · LOAD · 이미지 창 · 안내 글자(DecalOnlyObjects)를 숨긴다.
    ///    데칼 건은 데칼 탭에서만 찍는다.
    ///  - [표시] 탭(6-368): 헐넘버 · 라운델 · 콜사인 · 킬마크 자리 켜기와 색(ACO_MarkPicker). 샘플 기체 라운델 판도 내 설정(PreviewRoundelBits)대로 켠다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_DecalStudio : UdonSharpBehaviour
    {
        public const int ACT_LOAD = 0;
        public const int ACT_SELECT = 1;
        public const int ACT_SIZE = 2;
        public const int ACT_ROTATE = 3;
        public const int ACT_FLIP = 4;
        public const int ACT_MIRROR = 5;
        public const int ACT_CLEAR = 6;
        public const int ACT_HIDE_OTHERS = 7;
        public const int ACT_RESET_GUN = 8;
        public const int ACT_TAB = 9;              // step 0 = 데칼 탭, 1 = 라운델 탭, 2 = 도장 탭, 3 = 표시 탭
        public const int ACT_ROUNDEL_CLEAR = 10;
        public const int ACT_AIRFRAME = 11;         // 미리보기 기체 E ↔ F(6-347 — 미리보기만, 실제 기체 형식은 명단 카드)
        /// 이미지 칸 2 = 라운델(URL 저장소 SLOT_DECAL + 2).
        public const int ROUNDEL = 2;
        public const int TAB_DECAL = 0;
        public const int TAB_ROUNDEL = 1;
        public const int TAB_PAINT = 2;
        public const int TAB_MARKS = 3;
        private const int CACHE = 16;
        private const string KEY_PREFIX = "aco_decal_";
        private const string KEY_HIDE = "aco_decal_hide_others";

        [Header("샘플 기체 (씬 — 직접 넣는다)")]
        [Tooltip("격납고 샘플 기체의 기준점 — 실기체의 기준점(SaccEntity 루트)과 같은 자리·같은 모델이어야 자리가 그대로 옮겨진다")]
        public Transform SampleRoot;
        [Tooltip("이 샘플이 나타내는 기종(실기체 ACO_VehicleDecal.DecalKey와 같아야 한다)")]
        public string DecalKey = "default";

        [Header("구성 (프리팹 빌더·Bake)")]
        public VRCUrlInputField UrlInput;
        [Tooltip("샘플 기체의 미리보기 프로젝터 2개(SampleRoot 자식으로 Bake가 옮긴다)와 각 머티리얼(프로젝터마다 따로)")]
        public Transform[] PreviewProjectors;
        public Material[] PreviewMaterials;
        public TextMeshProUGUI StatusText;
        public TextMeshProUGUI SelectText;
        public TextMeshProUGUI SizeText;
        public TextMeshProUGUI HideText;
        [Header("탭 (6-193 — 프리팹 빌더)")]
        [Tooltip("탭 내용 묶음 — 0 데칼, 1 라운델")]
        public GameObject[] TabPages;
        [Tooltip("탭 버튼 배경 — 고른 탭은 밝게")]
        public Image[] TabButtons;
        public Color TabOn = new Color(0.16f, 0.55f, 0.28f, 1f);
        public Color TabOff = new Color(0.05f, 0.16f, 0.09f, 1f);
        [Tooltip("탭 옆 안내 한 줄(탭마다 다르다)")]
        public TextMeshProUGUI TabHintText;
        [Tooltip("라운델 탭: 라운델 상태(없음 · 불러오는 중 · 표시 중 · 실패)")]
        public TextMeshProUGUI RoundelStateText;
        [Tooltip("불러온 이미지를 보여 주는 작은 창")]
        public RawImage LoadedImage;
        [Tooltip("이미지가 아직 없을 때 보이는 글자")]
        public GameObject LoadedEmpty;
        [Tooltip("작은 창의 한 변(픽셀 단위 — 긴 쪽이 이 크기가 된다)")]
        public float LoadedImageSize = 200f;
        public ACO_UiSound Sound;
        [Tooltip("데칼 건 — RESET GUN이 받침대로 돌려놓는다")]
        public ACO_DecalGun Gun;
        [Tooltip("실기체 데칼 전부(Bake) — HIDE OTHERS를 바꾸면 바로 다시 그린다")]
        public ACO_VehicleDecal[] VehicleDecals;
        [Tooltip("격납고 샘플 기체의 라운델 판(실기체와 같은 자리 — Setup Check가 만든다)")]
        public Renderer[] PreviewRoundels;
        [Tooltip("샘플 라운델 판마다 자리 비트(ACO_VehicleMarks.M_RND_* — 생성 코드가 넣는다)")]
        public int[] PreviewRoundelBits;
        [Header("미리보기 기체 형식 (6-347 — 설치 도구가 넣는다)")]
        [Tooltip("미리보기 E형 부품(E일 때 켠다)")]
        public GameObject[] PreviewEObjects;
        [Tooltip("미리보기 F형 부품(F일 때 켠다)")]
        public GameObject[] PreviewFObjects;
        [Tooltip("E/F 버튼 글자")]
        public TextMeshProUGUI AirframeText;
        private bool _previewF;
        [Header("도장 탭 (6-367 — 프리팹 빌더가 넣는다)")]
        public ACO_PaintPicker Picker;
        [Tooltip("표시 탭(6-368) — 자리 켜기 · 색")]
        public ACO_MarkPicker MarkPicker;
        [Tooltip("데칼 · 라운델 탭에서만 보이는 것(URL 칸 · LOAD · 이미지 창 · 안내 글자) — 도장 탭에서는 숨긴다")]
        public GameObject[] DecalOnlyObjects;

        [Header("값")]
        public float MinSize = 0.2f;
        public float MaxSize = 6f;
        [Tooltip("프로젝터 깊이(m) — 표면 앞뒤로 이만큼만 비춘다")]
        public float Depth = 0.6f;
        [Tooltip("다운로드 간격(초) — VRChat 제한 5초")]
        public float DownloadGap = 5.5f;
        [Tooltip("이 시간(초) 안에 응답이 없으면 실패로 치고 대기열을 넘긴다")]
        public float DownloadTimeout = 30f;
        [Tooltip("다른 사람 데칼 · 라운델 이미지가 실패하면 이 시간(초) 뒤 다시 받는다(6-267 — 번째마다 2배: 30 → 60 → 120초). 내 이미지는 LOAD로")]
        public float OtherRetryDelay = 30f;
        [Tooltip("다른 사람 이미지 자동 재시도 횟수(한 번 = 받기 2번 — 처음 + 바로 한 번 더)")]
        public int OtherRetryRounds = 3;

        private VRCUrl[] _urls = new VRCUrl[] { VRCUrl.Empty, VRCUrl.Empty };
        private int _selected;
        private int _tab;
        private bool _restored;
        private bool _hideOthers;
        // 자리(샘플 기준) — 0·1
        private Vector3[] _pos = new Vector3[2];
        private Quaternion[] _rot = new Quaternion[2];
        private float[] _size = new float[2];
        private bool[] _flip = new bool[2];
        private bool[] _on = new bool[2];
        // 이미지 캐시·대기열
        private VRCImageDownloader _downloader;
        private string[] _cacheUrl = new string[CACHE];
        private Texture2D[] _cacheTex = new Texture2D[CACHE];
        private int[] _cacheState = new int[CACHE];   // 0 없음, 1 대기, 2 받는 중, 3 성공, 4 실패
        private int[] _cacheRetries = new int[CACHE];
        private int[] _cacheRounds = new int[CACHE];      // 다른 사람 이미지 자동 재시도 번째(6-267)
        private float[] _cacheFailAt = new float[CACHE];  // 실패로 남은 시각
        private VRCUrl[] _cacheVrcUrl = new VRCUrl[CACHE];
        private float _nextDownload;
        private int _downloading = -1;
        private ACO_UrlStore _store;   // 내 URL 저장소(복원되면 저장소가 알려 준다)
        private string _downloadingUrl = "";   // 칸이 다른 이미지로 다시 쓰여도 늦게 온 응답을 알아본다
        private float _downloadStart;
        private int _evictNext;
        private VRCUrl _roundelUrl = VRCUrl.Empty;
        private Material _previewRoundelMat;

        void Start()
        {
            ApplyPreviewAirframe();   // 처음은 E형(6-347)
            _downloader = new VRCImageDownloader();
            for (int i = 0; i < 2; i++) { _rot[i] = Quaternion.identity; _size[i] = 1f; }
            ApplyPreview();
            ApplyTab();
            Msg("decal.msg.start", "PICK A TAB, PASTE AN IMAGE URL AND PRESS LOAD", "", false);
        }

        public override void OnPlayerRestored(VRCPlayerApi player)
        {
            if (!Utilities.IsValid(player) || !player.isLocal) { return; }
            _restored = true;
            int h;
            _hideOthers = PlayerData.TryGetInt(player, KEY_HIDE, out h) && h > 0;
            for (int i = 0; i < 2; i++)
            {
                _on[i] = HasPose(DecalKey, i);
                if (!_on[i]) { continue; }
                _pos[i] = GetPos(DecalKey, i);
                _rot[i] = GetRot(DecalKey, i);
                _size[i] = GetSize(DecalKey, i);
                _flip[i] = GetFlip(DecalKey, i);
            }
            ApplyPreview();
            UpdateTexts("");
        }

        /// 내 URL 저장소가 복원됐다(ACO_UrlStore가 부른다): 저장된 데칼 이미지 URL을 다시 받는다(이번 접속에 이미 넣은 칸은 그대로).
        public void OnUrlStoreRestored(ACO_UrlStore store)
        {
            _store = store;
            bool any = false;
            for (int i = 0; i < 2; i++)
            {
                if (HasUrl(i) || store == null || !store.Has(ACO_UrlStore.SLOT_DECAL + i)) { continue; }
                VRCUrl u = store.Get(ACO_UrlStore.SLOT_DECAL + i);
                _urls[i] = u;
                Request(u);
                any = true;
            }
            if (!HasRoundel() && store != null && store.Has(ACO_UrlStore.SLOT_DECAL + ROUNDEL))
            {
                _roundelUrl = store.Get(ACO_UrlStore.SLOT_DECAL + ROUNDEL);
                Request(_roundelUrl);
                any = true;
            }
            if (!any) { return; }
            ApplyPreview();
            Msg("decal.msg.restored", "SAVED IMAGES RESTORED - LOADING...", "", false);
        }

        void OnDestroy()
        {
            if (_downloader != null) { _downloader.Dispose(); }
        }

        // ───────────── 패널 ─────────────

        /// 미리보기 기체를 지금 형식(E · F)으로 — 부품 묶음을 켜고 끄고 버튼 글자를 쓴다.
        private void ApplyPreviewAirframe()
        {
            SetObjects(PreviewEObjects, !_previewF);
            SetObjects(PreviewFObjects, _previewF);
            if (AirframeText) { AirframeText.text = _previewF ? T("flow.airframe.f", "F/A-18F") : T("flow.airframe.e", "F/A-18E"); }
        }

        private void SetObjects(GameObject[] list, bool on)
        {
            if (list == null) { return; }
            for (int i = 0; i < list.Length; i++) { if (list[i] && list[i].activeSelf != on) { list[i].SetActive(on); } }
        }

        /// URL 입력 칸 입력 끝.
        public void OnUrlEntered() { Press(ACT_LOAD, 0); }

        /// 패널 버튼(ACO_DecalButton). step = ±1.
        public int Press(int action, int step)
        {
            if (action == ACT_LOAD)
            {
                VRCUrl u = UrlInput != null ? UrlInput.GetUrl() : VRCUrl.Empty;
                if (u == null || string.IsNullOrEmpty(u.Get())) { Msg("decal.msg.nourl", "NO URL", "", true); return ACO_UiSound.KIND_DENY; }
                int slot = Target();
                if (slot == ROUNDEL) { _roundelUrl = u; } else { _urls[slot] = u; }
                // 다음 접속에도 쓰게 저장(복원 뒤에만 — 저장소가 스스로 막는다)
                if (_store != null) { _store.Set(ACO_UrlStore.SLOT_DECAL + slot, u); }
                int c = Find(u.Get());
                if (c >= 0 && _cacheState[c] == 3)
                {
                    // 이미 받아 둔 이미지 — 받기 응답이 오지 않으므로 여기서 바로 바꾼다
                    ApplyPreview();
                    LoadedText();
                    return ACO_UiSound.KIND_CONFIRM;
                }
                if (c >= 0 && _cacheState[c] == 4)
                {
                    // 실패했던 이미지 — 다시 받는다
                    _cacheState[c] = 1;
                    _cacheRetries[c] = 0;
                }
                Request(u);
                WaitText();
                return ACO_UiSound.KIND_CONFIRM;
            }
            if (action == ACT_RESET_GUN)
            {
                if (!Gun) { return ACO_UiSound.KIND_DENY; }
                Gun.ResetToHome();
                Msg("decal.msg.gunreturned", "DECAL GUN RETURNED", "", false);
                return ACO_UiSound.KIND_CLICK;
            }
            if (action == ACT_AIRFRAME)
            {
                _previewF = !_previewF;
                ApplyPreviewAirframe();
                return ACO_UiSound.KIND_CLICK;
            }
            if (action == ACT_TAB)
            {
                _tab = step == TAB_ROUNDEL ? TAB_ROUNDEL : (step == TAB_PAINT ? TAB_PAINT : (step == TAB_MARKS ? TAB_MARKS : TAB_DECAL));
                ApplyTab();
                ApplyLoadedImage();
                UpdateTexts("");
                return ACO_UiSound.KIND_CLICK;
            }
            if (action == ACT_SELECT)
            {
                _selected = _selected == 0 ? 1 : 0;
                ApplyLoadedImage();
                UpdateTexts("");
                return ACO_UiSound.KIND_CLICK;
            }
            if (action == ACT_HIDE_OTHERS)
            {
                _hideOthers = !_hideOthers;
                if (_restored) { PlayerData.SetInt(KEY_HIDE, _hideOthers ? 1 : 0); }
                if (VehicleDecals != null) { for (int i = 0; i < VehicleDecals.Length; i++) { if (VehicleDecals[i]) { VehicleDecals[i].Refresh(); } } }
                UpdateTexts("");
                return ACO_UiSound.KIND_CLICK;
            }
            if (!_restored) { Msg("common.loadingsave", "LOADING SAVE DATA...", "", true); return ACO_UiSound.KIND_DENY; }
            if (action == ACT_ROUNDEL_CLEAR)
            {
                _roundelUrl = VRCUrl.Empty;
                if (_store != null) { _store.Set(ACO_UrlStore.SLOT_DECAL + ROUNDEL, VRCUrl.Empty); }
                ApplyPreview();
                UpdateTexts("");
                Msg("decal.msg.roundelcleared", "ROUNDEL CLEARED", "", false);
                return ACO_UiSound.KIND_CLICK;
            }
            int k = _selected;
            if (action == ACT_CLEAR)
            {
                _on[k] = false;
                Save(k);
                ApplyPreview();
                Msg("decal.msg.cleared", "DECAL {0} CLEARED", (k + 1).ToString(), false);
                return ACO_UiSound.KIND_CLICK;
            }
            if (action == ACT_MIRROR)
            {
                if (!_on[0]) { Msg("decal.msg.place1first", "PLACE DECAL 1 FIRST", "", true); return ACO_UiSound.KIND_DENY; }
                // 기체 좌우 대칭(샘플 기준 X = 0 면): 위치 x 반대, 회전 = 거울 반사(qx, -qy, -qz, qw), 좌우 뒤집기
                Quaternion q = _rot[0];
                _pos[1] = new Vector3(-_pos[0].x, _pos[0].y, _pos[0].z);
                _rot[1] = new Quaternion(q.x, -q.y, -q.z, q.w);
                _size[1] = _size[0];
                _flip[1] = !_flip[0];
                _on[1] = true;
                _urls[1] = _urls[0];   // 대칭은 같은 이미지
                Save(1);
                ApplyPreview();
                Msg("decal.msg.mirrored", "DECAL 1 MIRRORED TO DECAL 2", "", false);
                return ACO_UiSound.KIND_CONFIRM;
            }
            if (!_on[k]) { Msg("decal.msg.placefirst", "PLACE DECAL {0} FIRST (AIM THE DECAL GUN, PULL TRIGGER)", (k + 1).ToString(), true); return ACO_UiSound.KIND_DENY; }
            if (action == ACT_SIZE) { _size[k] = Mathf.Clamp(_size[k] * (step >= 0 ? 1.15f : 1f / 1.15f), MinSize, MaxSize); }
            else if (action == ACT_ROTATE) { _rot[k] = _rot[k] * Quaternion.Euler(0f, 0f, step >= 0 ? -15f : 15f); }
            else if (action == ACT_FLIP) { _flip[k] = !_flip[k]; }
            Save(k);
            ApplyPreview();
            UpdateTexts("");
            return ACO_UiSound.KIND_CLICK;
        }

        // ───────────── 데칼 건 ─────────────

        /// 방아쇠를 누른 순간: 데칼 건이 맞힌 표면(point·normal)에 고른 데칼을 바로 찍고 저장한다(건의 위쪽 = 데칼 위쪽).
        /// 겨누는 동안 따라다니는 미리보기는 없다 — 누르자마자 그 자리에 깔린다. 크기·뒤집기는 그대로.
        public bool PlaceAt(Vector3 point, Vector3 normal, Vector3 gunUp)
        {
            if (SampleRoot == null) { return false; }
            if (_tab != TAB_DECAL) { return false; }   // 라운델 · 도장 탭에선 아무 일도 없다(건도 분사하지 않는다 — IsDecalTab)
            Vector3 fwd = -normal;
            Vector3 up = Vector3.ProjectOnPlane(gunUp, fwd);
            if (up.sqrMagnitude < 0.0001f) { up = Vector3.ProjectOnPlane(Vector3.up, fwd); }
            Quaternion world = Quaternion.LookRotation(fwd, up);
            Vector3 p = point + normal * (Depth * 0.5f);
            int k = _selected;
            _pos[k] = SampleRoot.InverseTransformPoint(p);
            _rot[k] = Quaternion.Inverse(SampleRoot.rotation) * world;
            if (_size[k] <= 0f) { _size[k] = 1f; }
            _on[k] = true;
            ApplyPreviewOne(k, true);
            // 저장은 플레이어 데이터를 받은 뒤에만(접속 직후 잠깐) — 그 전엔 화면에만 찍힌다
            if (_restored) { Save(k); }
            if (_restored) { Msg("decal.msg.placed", "DECAL {0} PLACED (SAVED)", (k + 1).ToString(), false); } else { Msg("decal.msg.placedunsaved", "DECAL {0} PLACED (NOT SAVED — DATA LOADING)", (k + 1).ToString(), false); }
            return true;
        }

        // ───────────── 미리보기 ─────────────

        private void ApplyPreview()
        {
            for (int i = 0; i < 2; i++) { ApplyPreviewOne(i, _on[i]); }
            ApplyPreviewRoundel();
            ApplyLoadedImage();
        }

        /// 샘플 기체의 라운델 판: 받아 둔 이미지가 있으면 켠다(판 머티리얼은 처음 켤 때 하나를 복제해 같이 쓴다).
        private void ApplyPreviewRoundel()
        {
            if (PreviewRoundels == null || PreviewRoundels.Length == 0) { return; }
            Texture2D tex = GetTexture(_roundelUrl);
            bool show = tex != null;
            if (show)
            {
                if (_previewRoundelMat == null && PreviewRoundels[0] != null)
                {
                    _previewRoundelMat = PreviewRoundels[0].material;
                    for (int i = 1; i < PreviewRoundels.Length; i++) { if (PreviewRoundels[i]) { PreviewRoundels[i].sharedMaterial = _previewRoundelMat; } }
                }
                if (_previewRoundelMat != null) { _previewRoundelMat.SetTexture("_MainTex", tex); }
            }
            int mask = ACO_VehicleMarks.ReadMask(Networking.LocalPlayer);   // 내 표시 설정(6-368)
            for (int i = 0; i < PreviewRoundels.Length; i++)
            {
                if (!PreviewRoundels[i]) { continue; }
                bool on = show && (PreviewRoundelBits == null || i >= PreviewRoundelBits.Length || (mask & PreviewRoundelBits[i]) != 0);
                PreviewRoundels[i].enabled = on;
            }
        }

        /// 표시 설정을 바꿨다(ACO_MarkPicker) — 샘플 기체 라운델 판을 다시 켜고 끈다.
        public void RefreshMarks() { ApplyPreviewRoundel(); }

        /// 작은 창: 받아 둔 이미지를 비율대로 보인다. 아직 없으면 지금 보이는 것을 그대로 둔다.
        private void ApplyLoadedImage()
        {
            if (!LoadedImage) { return; }
            if (_tab == TAB_PAINT || _tab == TAB_MARKS) { return; }   // 도장 · 표시 탭: 이미지 창은 DecalOnlyObjects로 숨겨 둔다(다시 켜지 않게)
            Texture2D tex = GetTexture(GetUrl(Target()));
            if (tex == null)
            {
                if (LoadedImage.texture == null)
                {
                    LoadedImage.enabled = false;
                    if (LoadedEmpty) { LoadedEmpty.SetActive(true); }
                }
                return;
            }
            float k = LoadedImageSize / Mathf.Max(Mathf.Max(tex.width, tex.height), 1);
            LoadedImage.texture = tex;
            LoadedImage.rectTransform.sizeDelta = new Vector2(tex.width * k, tex.height * k);
            LoadedImage.enabled = true;
            if (LoadedEmpty) { LoadedEmpty.SetActive(false); }
        }

        private void ApplyPreviewOne(int i, bool visible)
        {
            if (PreviewProjectors == null || i >= PreviewProjectors.Length || PreviewProjectors[i] == null) { return; }
            Transform t = PreviewProjectors[i];
            // 샘플 기준 상대값 → 월드(프로젝터의 부모와 상관없이 — Bake가 SampleRoot 아래로 못 옮겼어도 샘플에 찍힌다)
            if (SampleRoot != null) { t.SetPositionAndRotation(SampleRoot.TransformPoint(_pos[i]), SampleRoot.rotation * _rot[i]); }
            else { t.localPosition = _pos[i]; t.localRotation = _rot[i]; }
            Material m = PreviewMaterials != null && i < PreviewMaterials.Length ? PreviewMaterials[i] : null;
            if (m == null) { return; }
            Texture2D tex = GetTexture(GetUrl(i));
            m.SetFloat("_Size", _size[i]);
            m.SetFloat("_Flip", _flip[i] ? 1f : 0f);
            if (tex != null) { m.SetTexture("_MainTex", tex); }
            // 이미지가 아직 없으면 흰 사각형으로 자리만 보인다
            m.SetFloat("_Visible", visible ? 1f : 0f);
        }

        [Tooltip("번역 장치(6-166). Bake가 넣는다")]
        public ACO_Localization Loc;

        // 안내 한 줄: 번역 키 + 값으로 들고 있다가 그릴 때 지금 언어로 만든다(6-166)
        private string _msgKey = "";
        private string _msgEn = "";
        private string _msgArg = "";
        private bool _msgRed;

        /// 번역 장치가 언어를 바꾸면 부른다.
        public void LocalizationChanged() { ApplyPreviewAirframe(); UpdateTexts(""); }

        private string T(string key, string english)
        {
            if (Loc == null) { return english; }
            string s = Loc.Get(key);
            return s == key ? english : s;
        }
        private string T1(string key, string english, string a) { return T(key, english).Replace("{0}", a); }

        private void Msg(string key, string english, string arg, bool red)
        {
            _msgKey = key;
            _msgEn = english;
            _msgArg = arg;
            _msgRed = red;
            UpdateTexts("");
        }

        /// 칸 글자를 다시 쓴다. 안내 한 줄은 마지막 Msg(인자는 쓰지 않는다 — 예전 호출 모양).
        private void UpdateTexts(string unused)
        {
            if (SelectText) { SelectText.text = T1("decal.editing", "EDITING: DECAL {0}", (_selected + 1).ToString()) + (_on[_selected] ? "" : "  <color=#7FBF8A>" + T("decal.notplaced", "(NOT PLACED)") + "</color>"); }
            if (SizeText) { SizeText.text = _on[_selected] ? T1("decal.size", "SIZE {0} m", _size[_selected].ToString("0.0")) + (_flip[_selected] ? "  " + T("decal.flipped", "FLIPPED") : "") : T("decal.sizenone", "SIZE -"); }
            if (TabHintText)
            {
                TabHintText.text = _tab == TAB_ROUNDEL
                    ? T("decal.tabhint.roundel", "SHOWN AT THE FIXED SPOTS RIGHT AWAY (TRANSPARENT PNG)")
                    : (_tab == TAB_PAINT ? T("decal.tabhint.paint", "TAP A CARD TO PREVIEW IT ON THE SAMPLE AIRCRAFT")
                    : (_tab == TAB_MARKS ? T("decal.tabhint.marks", "CHANGES SHOW ON THE SAMPLE AIRCRAFT RIGHT AWAY")
                    : T("decal.tabhint.decal", "AIM THE DECAL GUN AT THE SAMPLE AIRCRAFT AND PULL THE TRIGGER")));
            }
            if (RoundelStateText)
            {
                string st;
                if (!HasRoundel()) { st = "<color=#7FBF8A>" + T("decal.roundel.none", "NONE") + "</color>"; }
                else if (GetTexture(_roundelUrl) != null) { st = T("decal.roundel.shown", "SHOWN"); }
                else if (IsFailed(_roundelUrl)) { st = "<color=#FF5544>" + T("decal.roundel.failed", "FAILED") + "</color>"; }
                else { st = T("decal.roundel.loading", "LOADING..."); }
                RoundelStateText.text = T1("decal.roundel.state", "ROUNDEL: {0}", st);
            }
            if (HideText) { HideText.text = T1("decal.others", "OTHERS' DECALS: {0}", _hideOthers ? "<color=#FF5544>" + T("decal.hidden", "HIDDEN") + "</color>" : T("decal.shown", "SHOWN")); }
            if (StatusText && _msgKey.Length > 0)
            {
                string m = T1(_msgKey, _msgEn, _msgArg);
                StatusText.text = _msgRed ? "<color=#FF5544>" + m + "</color>" : m;
            }
        }

        // ───────────── 저장 (플레이어 영구 저장 — 기종별, 샘플 기준 상대값) ─────────────

        private string Key(string key, int i, string field) { return KEY_PREFIX + key + "_" + i + "_" + field; }

        private void Save(int i)
        {
            if (!_restored) { return; }
            string key = DecalKey;
            PlayerData.SetInt(Key(key, i, "on"), _on[i] ? 1 : 0);
            PlayerData.SetFloat(Key(key, i, "px"), _pos[i].x);
            PlayerData.SetFloat(Key(key, i, "py"), _pos[i].y);
            PlayerData.SetFloat(Key(key, i, "pz"), _pos[i].z);
            PlayerData.SetFloat(Key(key, i, "rx"), _rot[i].x);
            PlayerData.SetFloat(Key(key, i, "ry"), _rot[i].y);
            PlayerData.SetFloat(Key(key, i, "rz"), _rot[i].z);
            PlayerData.SetFloat(Key(key, i, "rw"), _rot[i].w);
            PlayerData.SetFloat(Key(key, i, "size"), _size[i]);
            PlayerData.SetInt(Key(key, i, "flip"), _flip[i] ? 1 : 0);
        }

        private float F(string key, int i, string field, float fallback)
        {
            float v;
            VRCPlayerApi me = Networking.LocalPlayer;
            return Utilities.IsValid(me) && PlayerData.TryGetFloat(me, Key(key, i, field), out v) ? v : fallback;
        }

        private int I(string key, int i, string field)
        {
            int v;
            VRCPlayerApi me = Networking.LocalPlayer;
            return Utilities.IsValid(me) && PlayerData.TryGetInt(me, Key(key, i, field), out v) ? v : 0;
        }

        /// 내 저장된 데칼 i(기종 key)가 있고 켜져 있는가 — ACO_VehicleDecal이 탑승할 때 읽는다.
        public bool HasPose(string key, int i) { return I(key, i, "on") > 0; }
        public Vector3 GetPos(string key, int i) { return new Vector3(F(key, i, "px", 0f), F(key, i, "py", 0f), F(key, i, "pz", 0f)); }
        public Quaternion GetRot(string key, int i)
        {
            Quaternion q = new Quaternion(F(key, i, "rx", 0f), F(key, i, "ry", 0f), F(key, i, "rz", 0f), F(key, i, "rw", 1f));
            float m = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return m > 0.0001f ? new Quaternion(q.x / m, q.y / m, q.z / m, q.w / m) : Quaternion.identity;
        }
        public float GetSize(string key, int i) { return Mathf.Clamp(F(key, i, "size", 1f), MinSize, MaxSize); }
        public bool GetFlip(string key, int i) { return I(key, i, "flip") > 0; }

        private bool HasUrl(int i) { return _urls[i] != null && !string.IsNullOrEmpty(_urls[i].Get()); }

        /// 데칼 i의 이미지 — 자기 이미지가 없으면 다른 데칼의 이미지. i = ROUNDEL이면 라운델 이미지(없으면 빈 값 — 데칼 이미지를 빌리지 않는다).
        public VRCUrl GetUrl(int i)
        {
            if (i == ROUNDEL) { return _roundelUrl; }
            return HasUrl(i) ? _urls[i] : _urls[1 - i];
        }

        private bool HasRoundel() { return _roundelUrl != null && !string.IsNullOrEmpty(_roundelUrl.Get()); }

        /// 내 라운델 이미지(없으면 빈 값) — ACO_VehicleDecal이 탑승할 때 읽는다.
        public VRCUrl GetRoundelUrl() { return _roundelUrl; }

        /// LOAD가 넣을 이미지 칸: 데칼 탭 = 고른 데칼(0·1), 라운델 탭 = 라운델(2).
        private int Target() { return _tab == TAB_ROUNDEL ? ROUNDEL : _selected; }

        /// 데칼 건이 쓸 수 있는 탭인가(라운델 탭이면 건은 아무것도 하지 않는다).
        public bool IsDecalTab() { return _tab == TAB_DECAL; }

        /// 탭 내용 · 탭 버튼 색.
        private void ApplyTab()
        {
            if (TabPages != null) { for (int i = 0; i < TabPages.Length; i++) { if (TabPages[i]) { TabPages[i].SetActive(i == _tab); } } }
            if (TabButtons != null) { for (int i = 0; i < TabButtons.Length; i++) { if (TabButtons[i]) { TabButtons[i].color = i == _tab ? TabOn : TabOff; } } }
            SetObjects(DecalOnlyObjects, _tab != TAB_PAINT && _tab != TAB_MARKS);
            if (Picker) { Picker.SetShown(_tab == TAB_PAINT); }
            if (MarkPicker) { MarkPicker.SetShown(_tab == TAB_MARKS); }
        }

        private void LoadedText()
        {
            if (_tab == TAB_ROUNDEL) { Msg("decal.msg.roundelloaded", "ROUNDEL IMAGE LOADED - SHOWN ON THE SAMPLE AIRCRAFT", "", false); return; }
            Msg("decal.msg.loaded", "DECAL {0} IMAGE LOADED - AIM THE DECAL GUN AT THE SAMPLE AIRCRAFT", (_selected + 1).ToString(), false);
        }

        public bool HideOthers() { return _hideOthers; }

        // ───────────── 이미지 (캐시·대기열 — 모든 데칼이 같이 쓴다) ─────────────

        /// 이 URL의 이미지를 받아 달라(이미 있거나 대기 중이면 그대로).
        public void Request(VRCUrl url)
        {
            if (url == null) { return; }
            string s = url.Get();
            if (string.IsNullOrEmpty(s) || Find(s) >= 0) { return; }
            int slot = FreeSlot();
            _cacheUrl[slot] = s;
            _cacheVrcUrl[slot] = url;
            _cacheTex[slot] = null;
            _cacheState[slot] = 1;
            _cacheRetries[slot] = 0;
            _cacheRounds[slot] = 0;
        }

        /// 받아 둔 이미지(없거나 아직이면 null).
        public Texture2D GetTexture(VRCUrl url)
        {
            if (url == null) { return null; }
            int i = Find(url.Get());
            return i >= 0 && _cacheState[i] == 3 ? _cacheTex[i] : null;
        }

        /// 받기가 끝났는가(성공·실패) — 실패면 데칼을 끈다.
        public bool IsFailed(VRCUrl url)
        {
            if (url == null) { return true; }
            int i = Find(url.Get());
            return i >= 0 && _cacheState[i] == 4;
        }

        private int Find(string s)
        {
            if (string.IsNullOrEmpty(s)) { return -1; }
            for (int i = 0; i < CACHE; i++) { if (_cacheState[i] != 0 && _cacheUrl[i] == s) { return i; } }
            return -1;
        }

        /// 빈 칸, 없으면 실패한 칸 → 받아 둔 칸 → 기다리는 칸 순으로 돌아가며 다시 쓴다. 받는 중인 칸과 패널이 쓰는 이미지는 건드리지 않는다.
        private int FreeSlot()
        {
            for (int i = 0; i < CACHE; i++) { if (_cacheState[i] == 0) { return i; } }
            int reuse = PickReuse(4);
            if (reuse < 0) { reuse = PickReuse(3); }
            if (reuse < 0) { reuse = PickReuse(1); }
            return reuse >= 0 ? reuse : (_downloading == 0 ? 1 : 0);
        }

        private int PickReuse(int state)
        {
            for (int k = 0; k < CACHE; k++)
            {
                int i = (_evictNext + k) % CACHE;
                if (_cacheState[i] != state || IsCurrent(_cacheUrl[i])) { continue; }
                _evictNext = (i + 1) % CACHE;
                return i;
            }
            return -1;
        }

        /// 패널이 고른 이미지가 먼저, 그다음 앞 칸부터.
        private int NextPending()
        {
            for (int s = 0; s < 3; s++)
            {
                VRCUrl u = GetUrl((Target() + s) % 3);   // 지금 탭 · 고른 칸이 먼저
                int mine = u != null ? Find(u.Get()) : -1;
                if (mine >= 0 && _cacheState[mine] == 1) { return mine; }
            }
            for (int i = 0; i < CACHE; i++) { if (_cacheState[i] == 1) { return i; } }
            return -1;
        }

        private void WaitText()
        {
            float wait = _nextDownload - Time.time;
            if (_downloading >= 0 || wait > 0.5f) { Msg("decal.msg.loadingwait", "LOADING IMAGE... (VRCHAT ALLOWS ONE IMAGE EVERY 5 SECONDS)", "", false); return; }
            Msg("decal.msg.loading", "LOADING IMAGE...", "", false);
        }

        void Update()
        {
            if (_downloading >= 0)
            {
                // 응답이 오지 않으면 대기열이 영영 멈춘다
                if (Time.time - _downloadStart < DownloadTimeout) { return; }
                FailDownload(_downloading, _downloadingUrl, T("decal.timeout", "TIMED OUT"));
            }
            RetryOthers();
            if (Time.time < _nextDownload || _downloader == null) { return; }
            int i = NextPending();
            if (i < 0) { return; }
            _cacheState[i] = 2;
            _downloading = i;
            _downloadingUrl = _cacheUrl[i];
            _downloadStart = Time.time;
            _nextDownload = Time.time + DownloadGap;
            TextureInfo info = new TextureInfo();
            info.GenerateMipMaps = true;
            info.WrapModeU = TextureWrapMode.Clamp;
            info.WrapModeV = TextureWrapMode.Clamp;
            _downloader.DownloadImage(_cacheVrcUrl[i], null, (IUdonEventReceiver)this, info);
            if (IsCurrent(_downloadingUrl)) { Msg("decal.msg.downloading", "DOWNLOADING IMAGE...", "", false); }
        }

        private bool IsCurrent(string url)
        {
            for (int i = 0; i < 2; i++) { if (HasUrl(i) && url == _urls[i].Get()) { return true; } }
            return HasRoundel() && url == _roundelUrl.Get();
        }

        /// 지금 받는 이미지의 응답이면 대기열을 넘긴다(시간 초과 뒤 늦게 온 응답이 다음 받기를 끊지 않게).
        private void EndDownload(string url)
        {
            if (url != _downloadingUrl) { return; }
            _downloading = -1;
            _downloadingUrl = "";
        }

        /// 다른 사람 이미지(내 스튜디오 URL이 아닌 것)가 실패로 남았으면 OtherRetryDelay × 2^번째 뒤 다시 대기열에 넣는다(6-267 — 렉 · 시간 초과 같은 일시 실패로
        /// 그 접속 내내 안 보이던 것). OtherRetryRounds번까지 — 허용되지 않은 호스트처럼 계속 실패하는 주소를 끝없이 받지 않게.
        private void RetryOthers()
        {
            for (int i = 0; i < CACHE; i++)
            {
                if (_cacheState[i] != 4 || _cacheRounds[i] >= OtherRetryRounds || IsCurrent(_cacheUrl[i])) { continue; }
                float wait = OtherRetryDelay * (1 << Mathf.Clamp(_cacheRounds[i], 0, 6));
                if (Time.time - _cacheFailAt[i] < wait) { continue; }
                _cacheRounds[i]++;
                _cacheRetries[i] = 0;
                _cacheState[i] = 1;
                Debug.Log("[ACO] 데칼 이미지: 다른 사람 이미지 다시 받기 " + _cacheRounds[i] + "/" + OtherRetryRounds + " — " + HostOf(_cacheUrl[i]));
            }
        }

        /// URL의 호스트(로그용 — 전체 주소는 남기지 않는다).
        private string HostOf(string url)
        {
            if (string.IsNullOrEmpty(url)) { return "(empty)"; }
            int start = url.IndexOf("://");
            start = start >= 0 ? start + 3 : 0;
            int end = url.IndexOf('/', start);
            return end > start ? url.Substring(start, end - start) : url.Substring(start);
        }

        /// 실패: 한 번은 자동으로 다시 받고, 그래도 안 되면 실패로 남긴다(LOAD를 누르면 다시 받는다 — 다른 사람 이미지는 RetryOthers가 시간을 두고 다시).
        private void FailDownload(int i, string url, string reason)
        {
            EndDownload(url);
            if (i < 0 || _cacheUrl[i] != url) { return; }
            bool mine = IsCurrent(url);
            Debug.Log("[ACO] 데칼 이미지 실패: " + (mine ? "내 이미지" : "다른 사람 이미지") + ", 호스트 " + HostOf(url) + ", 오류 " + reason
                + ", 받기 " + (_cacheRetries[i] + 1) + "번째" + (mine ? "" : ", 자동 재시도 " + _cacheRounds[i] + "/" + OtherRetryRounds));
            if (_cacheRetries[i] < 1)
            {
                _cacheRetries[i]++;
                _cacheState[i] = 1;
                if (mine) { Msg("decal.msg.retrying", "RETRYING IMAGE...", "", false); }
                return;
            }
            _cacheState[i] = 4;
            _cacheFailAt[i] = Time.time;
            if (IsCurrent(url)) { Msg("decal.msg.failed", "IMAGE FAILED: {0} - PRESS LOAD TO TRY AGAIN (ALLOWED HOSTS: IMGUR, GITHUB... OR ENABLE UNTRUSTED URLS)", reason, true); }
        }

        public override void OnImageLoadSuccess(IVRCImageDownload result)
        {
            string url = result.Url.Get();
            int i = Find(url);
            if (i >= 0) { _cacheTex[i] = result.Result; _cacheState[i] = 3; }
            EndDownload(url);
            if (IsCurrent(url)) { ApplyPreview(); LoadedText(); }
        }

        public override void OnImageLoadError(IVRCImageDownload result)
        {
            string url = result.Url.Get();
            FailDownload(Find(url), url, result.Error.ToString());
        }
    }
}
