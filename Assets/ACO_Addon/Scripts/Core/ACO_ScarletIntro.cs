using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace ACO
{
    /// 스칼렛1 등장 연출(6-407 2단계 — 동기화 없음, 피해 없음). ACO_PhaseScarlet의 동기화 값(시작 시각 · 씨앗)과 서버 시각만으로 그린다.
    ///  - 운석 미사일: k번째가 GetImpactMs(k)에 내 위치 둘레 MeteorRadiusMin~Max(m)에 떨어진다(방위 · 거리 · 기울기는 씨앗 해시). 빛줄기가 FallDistance에서 비스듬히 일정한 속도로 내려오고
    ///    착탄하면 대폭발(ACO_FortressBlast — 돌려 쓴다, 바다면 물기둥)과 하늘 섬광. 늦게 들어와 이미 3초 넘게 지난 착탄은 그리지 않는다.
    ///    착탄마다 화면 섬광(거리로 세기, 겹치면 쌓인다), 땅에 붙은 화구(ACO/Fireball 반구 — 0.6초에 600m, 흰색 → 주황 → 검붉은색, 4초), 버섯구름(파티클 — 20초에 3km, 40초 남는다 — 늦게 들어와도 남은 만큼 보인다).
    ///  - 화이트아웃: 머리를 따라다니는 안쪽 구(ACO/Whiteout — 맨 위에 그린다, 반지름 50m, 위치는 PostLateUpdate — 비행기 안에서도)의 알파 = max(GetWhiteAlpha, 착탄 섬광).
    ///    비 · 안개처럼 화면을 나눈다(2026-12-05): 내 구는 효과 레이어(28 — 관전 카메라가 안 그린다), 함내 구역(Interior) 안이면 0(브리핑실 등 — 비처럼).
    ///    관전 카메라(패널 · CIC 고글 · 스트림 전체 화면)는 카메라 자식 구(ACO_SpectatorCam.WhiteoutSphere — 레이어 18, 내 눈엔 안 보인다)에 따로: 같은 화이트아웃 + 카메라 자리로 잰 착탄 섬광, 카메라가 꺼져 있으면 끈다.
    ///  - 붉은 폭풍: 가장 하얀 순간이 지나 있고 페이즈가 진행 중이면 ACO_Weather.SetRedStorm(true, 바로), 페이즈가 끝나도 끄지 않는다 — 미션이 끝나고 지형을 다시 만들면(시드가 바뀌면) ACO_Weather가 10초에 걸쳐 새 날씨로 되돌린다.
    ///  - 대사: 시작 LaughLineAt초 ???의 실소 · WarnLineAt초 AWACS 경고, 가장 하얀 순간 RevealLineDelay초 뒤 AWACS 재부팅 → 스칼렛1 등장(각각 한 번, 4초 넘게 늦으면 생략).
    ///  - 시간 대사: 가장 하얀 순간 TimedLineFirst초부터 TimedLineGap초마다 스칼렛1의 LineTimed 다음 줄, 마지막 발악 뒤엔 TimedLineAfterLastStand초부터 LineTimedLast(3초 넘게 늦은 줄은 건너뛴다 — 늦게 들어와도 몰아서 말하지 않는다).
    /// 운석 자리는 화면마다 내 위치 기준이다(연출 전용 — 모두가 가까이에서 보게).
    [UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
    public class ACO_ScarletIntro : UdonSharpBehaviour
    {
        [Header("참조 (Bake가 넣는다)")]
        public ACO_PhaseScarlet Phase;
        public ACO_Weather Weather;
        public ACO_CloudField Clouds;
        [Tooltip("함내 구역 — 머리가 안이면 내 화면의 화이트아웃 · 섬광을 끈다(브리핑실 등, 비처럼)")]
        public ACO_InteriorZone Interior;
        [Tooltip("관전 카메라 — 카메라 자식 화이트아웃 구(WhiteoutSphere)에 카메라 기준 화이트아웃 · 섬광을 그린다")]
        public ACO_SpectatorCam Spectator;

        [Header("운석 미사일")]
        [Tooltip("내려오는 빛줄기(월드 좌표 LineRenderer, 점 2개) — 운석 수만큼")]
        public LineRenderer[] Streaks;
        [Tooltip("빛줄기 머리가 출발하는 거리(m) — 착탄 자리에서 비스듬히. MeteorFallTime 동안 일정한 속도로 내려온다(60km / 2.5초 = 초속 24km)")]
        public float FallDistance = 60000f;
        [Tooltip("빛줄기 꼬리 길이(m)")]
        public float StreakLength = 5000f;
        public float StreakWidth = 45f;
        [Tooltip("수직에서 기운 각도(도) 범위")]
        public float TiltMin = 20f;
        public float TiltMax = 40f;
        [Tooltip("내려오는 동안 도는 소리(2D, 선택)")]
        public AudioSource FallSound;

        [Header("착탄")]
        [Tooltip("대폭발(차례로 돌려 쓴다)")]
        public ACO_FortressBlast[] Blasts;
        [Tooltip("대폭발 크기 배율")]
        public float BlastScale = 2.2f;
        [Tooltip("하늘(구름)이 밝아지는 세기와 시간")]
        public float SkyFlash = 1.4f;
        public float SkyFlashTime = 2.5f;
        [Tooltip("착탄 자리 땅 높이를 재는 층")]
        public LayerMask GroundLayers = 2049;
        public float SeaLevel = 0f;

        [Header("화이트아웃")]
        [Tooltip("머리를 감싸는 안쪽 구(ACO/Whiteout)")]
        public Renderer Whiteout;
        public Color WhiteColor = new Color(1f, 0.97f, 0.93f, 1f);

        [Header("착탄 화면 섬광 (화이트아웃 구를 같이 쓴다 — 알파는 둘 중 큰 값)")]
        [Tooltip("착탄 거리 FlashNearDistance(m)에서의 세기 → FlashFarDistance에서의 세기")]
        public float FlashNear = 0.45f;
        public float FlashFar = 0.2f;
        public float FlashNearDistance = 3000f;
        public float FlashFarDistance = 11000f;
        [Tooltip("섬광이 오르는 시간 · 걷히는 시간(초) — 겹치면 쌓인다(깜빡이지 않는다)")]
        public float FlashRise = 0.05f;
        public float FlashDecay = 0.6f;
        [Tooltip("섬광 최대 알파(화이트아웃보다 낮게)")]
        public float FlashMax = 0.8f;
        [Tooltip("비구름층 위에서 섬광을 이 배율로(번개는 구름 아래)")]
        public float FlashAboveDeck = 0.4f;

        [Header("화구 (착탄마다 하나 — 땅에 붙은 반구, ACO/Fireball)")]
        public Renderer[] Fireballs;
        [Tooltip("화구 반지름(m) · 그만큼 커지는 시간(초) · 사라질 때까지(초)")]
        public float FireballRadius = 600f;
        public float FireballGrowTime = 0.6f;
        public float FireballLife = 4f;
        [Tooltip("다 커진 뒤 사라질 때까지 더 커지는 비율")]
        public float FireballDrift = 0.15f;
        [Tooltip("밝기 배율(HDR) — 흰색 → 주황 → 검붉은색으로 줄어든다")]
        public float FireballBright = 4f;

        [Header("버섯구름 (월드 좌표 파티클 하나 — 착탄마다 Emit)")]
        public ParticleSystem Mushroom;
        [Tooltip("버섯 머리가 오르는 높이(m) · 걸리는 시간(초) — 파티클의 Velocity over Lifetime 속도 곡선이 RiseTime/Life에서 0이 된다(빌더)")]
        public float MushroomHeight = 3000f;
        public float MushroomRiseTime = 20f;
        [Tooltip("버섯구름이 남는 시간(초)")]
        public float MushroomLife = 40f;
        [Tooltip("기둥 · 머리 · 밑동 고리 파티클 수(착탄 하나에)")]
        public int MushroomStem = 12;
        public int MushroomCap = 20;
        public int MushroomBase = 8;

        private int _seenStamp;
        private int _nextMeteor;        // 아직 터지지 않은 첫 운석
        private Vector3 _center;        // 이 화면의 운석 기준점(처음 본 순간 내 위치)
        private Vector3[] _impact;      // 착탄 자리(땅 높이 잰 뒤)
        private Vector3[] _dir;         // 내려오는 방향(단위 — 아래쪽)
        private bool[] _water;
        private int _blastNext;
        private bool _saidReveal;
        private bool _saidLaugh;
        private bool _saidWarn;
        private int _timedPre;      // 다음 발악 전 시간 대사
        private int _timedPost;     // 다음 발악 뒤 시간 대사
        private bool _redSet;
        private bool _slow;
        private float _slowTimer;
        private float _skyLeft;
        private Vector3 _flashPoint;
        private Material _whiteMat;
        private int _idColor;
        private bool _whiteOn;
        private float _flash;           // 착탄 섬광 알파(지금)
        private float _flashPend;       // 아직 오르지 않은 섬광
        private float _sFlash;          // 관전 카메라 섬광(지금)
        private float _sFlashPend;
        private Material _specMat;
        private Renderer _specSphere;
        private bool _specOn;
        private Material[] _fireMat;
        private float[] _fireStart;     // Time.time(음수 = 꺼짐)
        private int _fireLive;
        private int _fireNext;

        void Start()
        {
            _idColor = VRCShader.PropertyToID("_Color");
            if (Whiteout != null)
            {
                _whiteMat = Whiteout.material;
                Whiteout.enabled = false;
            }
            int nf = Fireballs != null ? Fireballs.Length : 0;
            _fireMat = new Material[nf];
            _fireStart = new float[nf];
            for (int k = 0; k < nf; k++)
            {
                _fireStart[k] = -1f;
                if (Fireballs[k] == null) { continue; }
                _fireMat[k] = Fireballs[k].material;
                Fireballs[k].enabled = false;
            }
            HideStreaks();
        }

        /// 화이트아웃 구는 머리를 따라간다 — 비행기가 움직인 뒤(PostLateUpdate)에 옮긴다. Update에서 옮기면 빠른 비행기에선 한 프레임 이동만큼 구 밖에 카메라가 있다.
        public override void PostLateUpdate()
        {
            if (!_whiteOn || Whiteout == null) { return; }
            VRCPlayerApi player = Networking.LocalPlayer;
            if (Utilities.IsValid(player)) { Whiteout.transform.position = player.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position; }
        }

        void Update()
        {
            UpdateSkyFlash(Time.deltaTime);
            // 페이즈 밖이거나 연출이 다 끝났으면(거의 언제나) 0.5초마다만 본다
            if (_slow)
            {
                _slowTimer -= Time.deltaTime;
                if (_slowTimer > 0f) { return; }
                _slowTimer = 0.5f;
            }
            bool live = Phase != null && Phase.IsLive();
            if (!live)
            {
                // 붉은 폭풍은 끄지 않는다 — 미션이 끝나고 지형을 다시 만들 때(시드가 바뀌면) ACO_Weather가 걷는다(사용자 2026-12-04)
                _redSet = false;
                // 페이즈가 끝난 뒤 들어온 화면: 이 지형에서 붉은 폭풍이 일어났으면 켠다(바로 — 이미 켜져 있으면 곧장 돌아온다. 2026-12-06)
                if (Phase != null && Weather != null && Weather.Terrain != null && Phase.RedStormHolds(Weather.Terrain.GetSeed())) { Weather.SetRedStorm(true, true); }
                if (!_slow)
                {
                    HideStreaks();
                    HideFireballs();
                    _flash = 0f;
                    _flashPend = 0f;
                    _sFlash = 0f;
                    _sFlashPend = 0f;
                    SetWhite(0f);
                    SetSpecWhite(0f);
                }
                _slow = true;
                return;
            }
            int now = Networking.GetServerTimeInMilliseconds();
            int stamp = Phase.GetStartMs();
            if (_seenStamp != stamp) { Prepare(stamp, now); }
            int sinceStart = now - stamp;
            if (!_saidLaugh && sinceStart >= Mathf.RoundToInt(Phase.LaughLineAt * 1000f))
            {
                _saidLaugh = true;
                if (sinceStart < Mathf.RoundToInt((Phase.LaughLineAt + 4f) * 1000f)) { Phase.SayIntro(ACO_PhaseScarlet.SIT_LAUGH); }
            }
            if (!_saidWarn && sinceStart >= Mathf.RoundToInt(Phase.WarnLineAt * 1000f))
            {
                _saidWarn = true;
                if (sinceStart < Mathf.RoundToInt((Phase.WarnLineAt + 4f) * 1000f)) { Phase.SayIntro(ACO_PhaseScarlet.SIT_WARN); }
            }
            UpdateMeteors(now);
            UpdateFlash(Time.deltaTime);
            if (_fireLive > 0) { UpdateFireballs(); }
            float white = Phase.GetWhiteAlpha(now);
            SetWhite(Indoors() ? 0f : Mathf.Max(white, _flash));   // 함내(브리핑실 등)에선 끈다 — 비처럼
            SetSpecWhite(SpecLive() ? Mathf.Max(white, _sFlash) : 0f);
            int sincePeak = now - Phase.GetPeakMs();
            if (sincePeak >= 0)
            {
                // 매번 다시 켠다(이미 켜져 있으면 바로 돌아간다) — 늦게 들어와 지형 시드를 나중에 받아 날씨가 붉은 폭풍을 걷어도 다시 붉게
                if (Weather != null) { Weather.SetRedStorm(true, true); }
                _redSet = true;
                if (!_saidReveal && sincePeak >= Mathf.RoundToInt(Phase.RevealLineDelay * 1000f))
                {
                    _saidReveal = true;
                    if (sincePeak < Mathf.RoundToInt((Phase.RevealLineDelay + 4f) * 1000f)) { Phase._SayReveal(); }
                }
            }
            if (sincePeak >= 0) { UpdateTimedLines(now); }
            // 운석 · 화이트아웃 · 대사가 다 끝났다 — 이제 시간 대사와 페이즈가 끝나는지만 본다(0.5초마다)
            _slow = _saidReveal && !_whiteOn && !_specOn && _fireLive == 0 && _impact != null && _nextMeteor >= _impact.Length;
        }

        /// 시간 대사: 줄마다 정해진 서버 시각이 되면 한 번(3초 넘게 지난 줄은 말없이 건너뛴다). 발악 뒤엔 발악 전 줄을 버리고 발악 뒤 목록으로.
        private void UpdateTimedLines(int now)
        {
            ACO_ScarletAce ace = Phase.GetAce();
            if (ace == null || !ace.IsAceAlive()) { return; }
            int peak = Phase.GetPeakMs();
            bool ls = ace.IsLastStand();
            int lsMs = ace.GetLastStandMs();
            int gap = Mathf.RoundToInt(Mathf.Max(Phase.TimedLineGap, 1f) * 1000f);
            int nPre = ace.LineTimed != null ? ace.LineTimed.Length : 0;
            while (_timedPre < nPre)
            {
                int t = peak + Mathf.RoundToInt(Phase.TimedLineFirst * 1000f) + gap * _timedPre;
                if (ls && t - lsMs >= 0) { _timedPre = nPre; break; }
                if (now - t < 0) { break; }
                int k = _timedPre;
                _timedPre++;
                if (now - t < 3000) { ace.SayTimed(false, k); }
            }
            if (!ls) { return; }
            int nPost = ace.LineTimedLast != null ? ace.LineTimedLast.Length : 0;
            while (_timedPost < nPost)
            {
                int t = lsMs + Mathf.RoundToInt(Phase.TimedLineAfterLastStand * 1000f) + gap * _timedPost;
                if (now - t < 0) { break; }
                int k = _timedPost;
                _timedPost++;
                if (now - t < 3000) { ace.SayTimed(true, k); }
            }
        }

        /// 이 페이즈를 처음 본다: 운석 자리를 씨앗으로 정한다. 이미 지난 착탄은 건너뛴다.
        private void Prepare(int stamp, int now)
        {
            _seenStamp = stamp;
            _saidReveal = false;
            _saidLaugh = false;
            _saidWarn = false;
            _timedPre = 0;
            _timedPost = 0;
            int n = Mathf.Max(Phase.MeteorCount, 0);
            _impact = new Vector3[n];
            _dir = new Vector3[n];
            _water = new bool[n];
            VRCPlayerApi player = Networking.LocalPlayer;
            _center = Utilities.IsValid(player) ? player.GetPosition() : Vector3.zero;
            int seed = Phase.GetSeed();
            float slice = 360f / Mathf.Max(n, 1);
            for (int k = 0; k < n; k++)
            {
                // 방위는 고르게 나눈 칸 안에서 흔든다(한쪽에 몰리지 않게)
                float yaw = (k * 7 % Mathf.Max(n, 1)) * slice + Hash01(seed, k * 4) * slice * 0.8f;
                float dist = Mathf.Lerp(Phase.MeteorRadiusMin, Phase.MeteorRadiusMax, Mathf.Sqrt(Hash01(seed, k * 4 + 1)));
                float a = yaw * Mathf.Deg2Rad;
                Vector3 p = Ground(_center + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * dist);
                _impact[k] = p;
                _water[k] = p.y <= SeaLevel + 0.5f;
                float tilt = Mathf.Lerp(TiltMin, TiltMax, Hash01(seed, k * 4 + 2)) * Mathf.Deg2Rad;
                float from = Hash01(seed, k * 4 + 3) * Mathf.PI * 2f;
                Vector3 horiz = new Vector3(Mathf.Sin(from), 0f, Mathf.Cos(from));
                _dir[k] = (Vector3.down * Mathf.Cos(tilt) + horiz * Mathf.Sin(tilt)).normalized;
            }
            _nextMeteor = 0;
            while (_nextMeteor < n && now - Phase.GetImpactMs(_nextMeteor) > 3000) { _nextMeteor++; }
            CatchUpMushrooms(now);
        }

        /// 늦게 들어왔다: 건너뛴 착탄(3초 넘게 지난 것)의 버섯구름을 남은 수명만큼 — 차례로 내보내고 그 사이 시간을 Simulate로 흘린다.
        private void CatchUpMushrooms(int now)
        {
            if (Mushroom == null) { return; }
            int lifeMs = Mathf.RoundToInt(MushroomLife * 1100f);   // 수명이 ±10% 흔들린다
            int last = -1;
            for (int k = 0; k < _nextMeteor; k++)
            {
                int at = Phase.GetImpactMs(k);
                if (now - at >= lifeMs) { continue; }
                if (last >= 0) { Mushroom.Simulate((at - Phase.GetImpactMs(last)) * 0.001f, true, false, true); }
                EmitMushroom(k);
                last = k;
            }
            if (last < 0) { return; }
            Mushroom.Simulate((now - Phase.GetImpactMs(last)) * 0.001f, true, false, true);
            Mushroom.Play();
        }

        private void UpdateMeteors(int now)
        {
            int n = _impact != null ? _impact.Length : 0;
            int fallMs = Mathf.RoundToInt(Phase.MeteorFallTime * 1000f);
            bool any = false;
            for (int k = 0; k < n; k++)
            {
                LineRenderer streak = Streaks != null && k < Streaks.Length ? Streaks[k] : null;
                int left = Phase.GetImpactMs(k) - now;
                bool falling = k >= _nextMeteor && left > 0 && left <= fallMs;
                if (streak != null)
                {
                    if (streak.enabled != falling) { streak.enabled = falling; streak.widthMultiplier = StreakWidth; }
                    if (falling)
                    {
                        float t = left / (float)Mathf.Max(fallMs, 1);
                        Vector3 head = _impact[k] - _dir[k] * (FallDistance * t);   // 일정한 속도(탄도탄 — 땅 가까이서 느려지지 않는다)
                        streak.SetPosition(0, head - _dir[k] * StreakLength);
                        streak.SetPosition(1, head);
                    }
                }
                if (falling) { any = true; }
            }
            SetFallSound(any);
            // 착탄(차례로 한 번씩)
            while (_nextMeteor < n && now - Phase.GetImpactMs(_nextMeteor) >= 0)
            {
                int k = _nextMeteor;
                _nextMeteor++;
                if (now - Phase.GetImpactMs(k) > 3000) { continue; }
                Impact(k);
            }
        }

        private void Impact(int k)
        {
            int count = Blasts != null ? Blasts.Length : 0;
            if (count > 0)
            {
                ACO_FortressBlast blast = Blasts[_blastNext % count];
                _blastNext = (_blastNext + 1) % count;
                if (blast != null) { blast.PlayOverlap(_impact[k], _water[k], BlastScale); }
            }
            _flashPoint = _impact[k];
            _skyLeft = SkyFlashTime;
            AddFlash(_impact[k]);
            StartFireball(_impact[k]);
            if (Mushroom != null)
            {
                EmitMushroom(k);
                if (!Mushroom.isPlaying) { Mushroom.Play(); }
            }
        }

        /// 착탄 화면 섬광: 거리로 세기(가까이 FlashNear → 멀리 FlashFar), 구름층 위면 줄인다. 겹치면 쌓인다(FlashMax까지).
        private void AddFlash(Vector3 point)
        {
            VRCPlayerApi player = Networking.LocalPlayer;
            if (Utilities.IsValid(player)) { _flashPend += FlashStrength(player.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position, point); }
            if (SpecLive()) { _sFlashPend += FlashStrength(Spectator.Cam.transform.position, point); }   // 관전 카메라는 카메라 자리로 잰다
        }

        /// eye에서 본 착탄 섬광 세기.
        private float FlashStrength(Vector3 eye, Vector3 point)
        {
            float d = Vector3.Distance(eye, point);
            float s = Mathf.Lerp(FlashNear, FlashFar, Mathf.InverseLerp(FlashNearDistance, FlashFarDistance, d));
            if (d > FlashFarDistance) { s *= Mathf.Clamp01(1f - (d - FlashFarDistance) / Mathf.Max(FlashFarDistance, 1f)); }
            if (Clouds != null && eye.y > Clouds.GetDeckTop() && point.y < Clouds.GetDeckBottom()) { s *= FlashAboveDeck; }
            return s;
        }

        /// 내 머리가 함내 구역 안인가(브리핑실 · 격납고 등 — 비가 안 오는 곳).
        private bool Indoors()
        {
            if (Interior == null) { return false; }
            VRCPlayerApi player = Networking.LocalPlayer;
            return Utilities.IsValid(player) && Interior.Contains(player.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position);
        }

        /// 관전 카메라가 지금 그리는 중인가(패널을 켰거나 CIC 고글이 빌려 쓰는 중).
        private bool SpecLive()
        {
            return Spectator != null && Spectator.Cam != null && Spectator.Cam.enabled && Spectator.Cam.gameObject.activeInHierarchy && Spectator.WhiteoutSphere != null;
        }

        /// 관전 카메라 화이트아웃 구(카메라 자식이라 옮기지 않는다).
        private void SetSpecWhite(float alpha)
        {
            bool on = alpha > 0.001f;
            if (!on && !_specOn) { return; }
            Renderer r = Spectator != null ? Spectator.WhiteoutSphere : null;
            if (r == null) { _specOn = false; return; }
            if (r != _specSphere) { _specSphere = r; _specMat = r.material; }
            if (on != _specOn)
            {
                _specOn = on;
                r.enabled = on;
            }
            if (!on) { return; }
            Color c = WhiteColor;
            c.a = Mathf.Clamp01(alpha);
            _specMat.SetColor(_idColor, c);
        }

        private void UpdateFlash(float dt)
        {
            // 관전 카메라 섬광(같은 규칙)
            if (_sFlashPend > 0f)
            {
                float st = Mathf.Min(_sFlashPend, dt * FlashNear / Mathf.Max(FlashRise, 0.01f));
                _sFlashPend -= st;
                _sFlash = Mathf.Min(_sFlash + st, FlashMax);
            }
            else if (_sFlash > 0f)
            {
                _sFlash *= Mathf.Exp(-dt * 4f / Mathf.Max(FlashDecay, 0.01f));
                if (_sFlash < 0.004f) { _sFlash = 0f; }
            }
            if (_flashPend > 0f)
            {
                float step = Mathf.Min(_flashPend, dt * FlashNear / Mathf.Max(FlashRise, 0.01f));
                _flashPend -= step;
                _flash = Mathf.Min(_flash + step, FlashMax);
                return;
            }
            if (_flash > 0f)
            {
                _flash *= Mathf.Exp(-dt * 4f / Mathf.Max(FlashDecay, 0.01f));   // FlashDecay초에 약 2%
                if (_flash < 0.004f) { _flash = 0f; }
            }
        }

        /// 화구 하나를 착탄 자리에 켠다(차례로 돌려 쓴다 — 운석 수만큼 있어 겹쳐도 끊기지 않는다).
        private void StartFireball(Vector3 point)
        {
            int n = Fireballs != null ? Fireballs.Length : 0;
            if (n == 0) { return; }
            int k = _fireNext % n;
            _fireNext = (_fireNext + 1) % n;
            Renderer r = Fireballs[k];
            if (r == null || _fireMat[k] == null) { return; }
            r.transform.position = point;
            r.transform.localScale = Vector3.zero;
            if (_fireStart[k] < 0f) { _fireLive++; }
            _fireStart[k] = Time.time;
            r.enabled = true;
        }

        /// 화구: FireballGrowTime 동안 0 → FireballRadius(빠르게 부풀다 느려진다), 그 뒤 FireballDrift만큼 더. 색은 흰색 → 주황 → 검붉은색 → 0.
        private void UpdateFireballs()
        {
            int n = Fireballs.Length;
            for (int k = 0; k < n; k++)
            {
                if (_fireStart[k] < 0f) { continue; }
                Renderer r = Fireballs[k];
                float age = Time.time - _fireStart[k];
                if (age >= FireballLife || r == null)
                {
                    _fireStart[k] = -1f;
                    _fireLive--;
                    if (r != null) { r.enabled = false; }
                    continue;
                }
                float g = Mathf.Clamp01(age / Mathf.Max(FireballGrowTime, 0.01f));
                g = 1f - (1f - g) * (1f - g) * (1f - g);
                float life = age / Mathf.Max(FireballLife, 0.01f);
                float radius = FireballRadius * (g + FireballDrift * life);
                r.transform.localScale = Vector3.one * (radius * 2f);   // 유니티 구 지름 1
                Color c;
                if (life < 0.12f) { c = Color.Lerp(new Color(1f, 0.97f, 0.9f), new Color(1f, 0.55f, 0.18f), life / 0.12f); }
                else if (life < 0.5f) { c = Color.Lerp(new Color(1f, 0.55f, 0.18f), new Color(0.55f, 0.08f, 0.03f), (life - 0.12f) / 0.38f); }
                else { c = Color.Lerp(new Color(0.55f, 0.08f, 0.03f), Color.black, (life - 0.5f) / 0.5f); }
                float bright = FireballBright * (1f - 0.6f * life);
                _fireMat[k].SetColor(_idColor, new Color(c.r * bright, c.g * bright, c.b * bright, 1f));
            }
        }

        private void HideFireballs()
        {
            int n = Fireballs != null ? Fireballs.Length : 0;
            for (int k = 0; k < n; k++)
            {
                if (_fireStart == null || k >= _fireStart.Length) { break; }
                _fireStart[k] = -1f;
                if (Fireballs[k] != null && Fireballs[k].enabled) { Fireballs[k].enabled = false; }
            }
            _fireLive = 0;
        }

        /// 버섯구름 한 개: 기둥(아래는 불빛 주황 → 위는 짙은 연기), 머리(둥글게 퍼지며 MushroomHeight까지), 밑동 고리(땅을 따라 퍼진다).
        /// 오르는 속도는 2 × 높이 / 오르는 시간 — 파티클 속도 곡선이 오르는 시간에 0으로 줄어 평균이 절반이다.
        /// 큰 판(수백 m)이 땅에 박혀 밑이 평평하게 잘리지 않게 판 반지름만큼 띄워서 내보낸다.
        private void EmitMushroom(int k)
        {
            Vector3 p = _impact[k];
            float v = 2f * MushroomHeight / Mathf.Max(MushroomRiseTime, 0.1f);
            var e = new ParticleSystem.EmitParams();
            e.applyShapeToPosition = false;
            float hr = 2f * 500f / Mathf.Max(MushroomRiseTime, 0.1f);   // 머리 반지름 약 500m가 되는 가로 속도
            for (int i = 0; i < MushroomStem; i++)
            {
                float f = (i + 0.5f) / Mathf.Max(MushroomStem, 1);
                Vector2 j = Random.insideUnitCircle * hr * 0.12f;
                float size = Mathf.Lerp(380f, 520f, f);
                e.position = p + new Vector3(j.x, size * 0.3f, j.y);
                e.velocity = new Vector3(j.x, v * f * 0.88f, j.y);
                e.startSize = size;
                e.startLifetime = MushroomLife * Random.Range(0.9f, 1.1f);
                e.rotation = Random.Range(0f, 360f);
                e.startColor = Smoke(Mathf.Lerp(1f, 0.15f, Mathf.Clamp01(f * 1.8f)));
                Mushroom.Emit(e, 1);
            }
            for (int i = 0; i < MushroomCap; i++)
            {
                float a = (i + Random.value * 0.6f) * Mathf.PI * 2f / Mathf.Max(MushroomCap, 1);
                float out1 = (i % 2 == 0) ? 1f : 0.5f;
                float size = Random.Range(650f, 850f);
                e.position = p + Vector3.up * (size * 0.3f);
                e.velocity = new Vector3(Mathf.Cos(a) * hr * out1, v * Random.Range(0.9f, 1.04f), Mathf.Sin(a) * hr * out1);
                e.startSize = size;
                e.startLifetime = MushroomLife * Random.Range(0.9f, 1.1f);
                e.rotation = Random.Range(0f, 360f);
                e.startColor = Smoke(Random.Range(0f, 0.25f));
                Mushroom.Emit(e, 1);
            }
            for (int i = 0; i < MushroomBase; i++)
            {
                float a = (i + Random.value * 0.5f) * Mathf.PI * 2f / Mathf.Max(MushroomBase, 1);
                float sp = hr * Random.Range(1.1f, 1.5f);
                float size = Random.Range(420f, 560f);
                e.position = p + Vector3.up * (size * 0.35f);
                e.velocity = new Vector3(Mathf.Cos(a) * sp, Random.Range(4f, 12f), Mathf.Sin(a) * sp);
                e.startSize = size;
                e.startLifetime = MushroomLife * Random.Range(0.6f, 0.75f);
                e.rotation = Random.Range(0f, 360f);
                e.startColor = Smoke(0.7f);
                Mushroom.Emit(e, 1);
            }
        }

        /// 연기 색: glow 1 = 불빛에 물든 주황, 0 = 짙은 갈색 연기.
        private Color32 Smoke(float glow)
        {
            float r = Mathf.Lerp(0.2f, 1f, glow);
            float g = Mathf.Lerp(0.14f, 0.42f, glow);
            float b = Mathf.Lerp(0.12f, 0.16f, glow);
            return new Color32((byte)(r * 255f), (byte)(g * 255f), (byte)(b * 255f), 255);
        }

        private void HideStreaks()
        {
            if (Streaks != null)
            {
                for (int k = 0; k < Streaks.Length; k++)
                {
                    if (Streaks[k] != null && Streaks[k].enabled) { Streaks[k].enabled = false; }
                }
            }
            SetFallSound(false);
        }

        private void SetFallSound(bool on)
        {
            if (FallSound == null) { return; }
            if (on && !FallSound.isPlaying) { FallSound.Play(); }
            else if (!on && FallSound.isPlaying) { FallSound.Stop(); }
        }

        private void SetWhite(float alpha)
        {
            if (Whiteout == null || _whiteMat == null) { return; }
            bool on = alpha > 0.001f;
            if (on != _whiteOn)
            {
                _whiteOn = on;
                Whiteout.enabled = on;
            }
            if (!on) { return; }
            VRCPlayerApi player = Networking.LocalPlayer;
            if (Utilities.IsValid(player)) { Whiteout.transform.position = player.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position; }
            Color c = WhiteColor;
            c.a = Mathf.Clamp01(alpha);
            _whiteMat.SetColor(_idColor, c);
        }

        private void UpdateSkyFlash(float dt)
        {
            if (_skyLeft <= 0f) { return; }
            _skyLeft -= dt;
            if (Clouds) { Clouds.SetFlash(_skyLeft > 0f ? SkyFlash * _skyLeft / Mathf.Max(SkyFlashTime, 0.01f) : 0f, _flashPoint); }
        }

        /// 그 자리의 땅 높이(못 재면 바다 높이).
        private Vector3 Ground(Vector3 p)
        {
            RaycastHit hit;
            if (Physics.Raycast(new Vector3(p.x, 6000f, p.z), Vector3.down, out hit, 12000f, GroundLayers.value, QueryTriggerInteraction.Ignore)) { return hit.point; }
            return new Vector3(p.x, SeaLevel, p.z);
        }

        /// 씨앗 · 번호로 정하는 0~1 값(모든 화면이 같다).
        private float Hash01(int seed, int i)
        {
            float v = Mathf.Sin(seed * 0.0137f + i * 78.233f) * 43758.5453f;
            return v - Mathf.Floor(v);
        }
    }
}
