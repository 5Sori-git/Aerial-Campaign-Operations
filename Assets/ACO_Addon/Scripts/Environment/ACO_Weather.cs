using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace ACO
{
    /// 날씨(동기화 없음). 육각 지형 시드(동기화됨)로 날씨를 고른다 — 모든 클라이언트가 같은 날씨를 보고, 지형을 리롤하면(미션 뒤 새 지형 포함) 날씨도 바뀐다.
    /// 날씨(WX_*)마다 비율(Weights)과 값: 구름 양(ACO_CloudField.SetCoverage), 구름 어둡기(SetDarkness), 안개(씬 안개 밀도 × 배율, 색 × 색조 —
    /// 구름 속 안개는 그 위에 덮인다), 비 세기(ACO_Rain.SetIntensity), 태양 세기(Sun.intensity × 배율), 구름층(SetLayer — 비 = 비구름층, 안개 = 낮은 안개층).
    /// 폭풍(WX_STORM) = 더 어두운 비구름층 + 센 비 + 번개(ACO_Lightning.SetStorm — 섬광·낙뢰 줄기·천둥). 바뀔 때 TransitionTime 동안 서서히(처음엔 바로).
    /// 게임 진행이 작전 카드·명단 글자에 날씨 이름을 띄운다(GetWeatherName).
    /// 눈(WX_SNOW, 6-394) = 밝은 회색 비구름층 + 눈송이(ACO_Rain.SetSnow — 같은 렌더러에 눈 머티리얼) + 쌓인 눈(지형·나무·바다 셰이더 전역 _UdonACOSnow).
    /// 붉은 폭풍(WX_REDSTORM, 6-407 — 별개 날씨, 비율 0이라 무작위로는 안 나온다): 스칼렛1 페이즈가 SetRedStorm으로 켠다(켤 땐 바로) — 폭풍 값(단 비는 없고 안개는 옅게, 번개는 ACO_Lightning이 0.4초 칸으로 마구) + 구름 · 번개 · 안개 · 햇빛을 붉게,
    ///  땅에 붉은 균열(전역 _UdonACOCrack — ACO_HexTerrain 셰이더), 구름층 14~18km. 디버그 ForcedWeather 6으로도 켤 수 있다. 지형을 다시 만들면(시드가 바뀌면 — 미션이 끝남) 꺼지고 새로 고른 날씨 · 색 · 균열이 RedFadeTime(10초)에 걸쳐 돌아온다(페이즈가 끝나도 남는다 — 사용자 2026-12-04).
    /// 비와 폭풍에는 건물 창문 불빛을 켠다(WindowGlow). 창문 머티리얼 에셋의 _EmissionColor를 직접 바꾸므로 모든 건물이 함께 바뀐다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_Weather : UdonSharpBehaviour
    {
        public const int WX_CLEAR = 0;
        public const int WX_CLOUDY = 1;
        public const int WX_FOG = 2;
        public const int WX_RAIN = 3;
        public const int WX_STORM = 4;
        public const int WX_SNOW = 5;
        public const int WX_REDSTORM = 6;   // 붉은 폭풍(스칼렛1 — 무작위로는 안 나온다)
        public const int WEATHER_COUNT = 7;

        [Header("참조 (ACO_SkyBuilder·Bake가 넣는다)")]
        public ACO_HexTerrain Terrain;
        public ACO_CloudField Clouds;
        public ACO_Rain Rain;
        [Tooltip("번개(폭풍) — 날씨별 LightningAmount로 켠다")]
        public ACO_Lightning Lightning;
        [Tooltip("태양(디렉셔널 라이트). 비면 태양 세기를 바꾸지 않는다")]
        public Light Sun;

        [Header("고르기")]
        [Tooltip("-1 = 지형 시드로 무작위, 0~6 = 고정(맑음/구름 많음/안개/비/폭풍/눈/붉은 폭풍) — 테스트용")]
        [Range(-1, 6)] public int ForcedWeather = -1;
        [Tooltip("날씨별 비율(WX_* 순서: 맑음, 구름 많음, 안개, 비, 폭풍, 눈, 붉은 폭풍 — 붉은 폭풍은 0)")]
        public float[] Weights = new float[] { 4f, 3f, 1.5f, 1.5f, 0.8f, 1.5f, 0f };
        [Tooltip("바뀔 때 서서히 바뀌는 시간(초)")]
        public float TransitionTime = 5f;

        [Header("날씨별 값 (WX_* 순서)")]
        public string[] WeatherNames = new string[] { "CLEAR", "CLOUDY", "FOG", "RAIN", "STORM", "SNOW", "RED STORM" };
        [Tooltip("구름 양(0~1, 구름 풀 중 켜는 비율)")]
        public float[] CloudCoverage = new float[] { 0.25f, 0.85f, 0.4f, 1f, 1f, 1f, 1f };
        [Tooltip("구름 어둡기(0 = 흰 구름, 1 = 어두운 회색)")]
        public float[] CloudDarkness = new float[] { 0f, 0.2f, 0.1f, 0.65f, 0.9f, 0.3f, 0.9f };
        [Tooltip("안개 밀도 = 씬 안개 밀도 × 이 배율(Exponential Squared — 씬 기본 0.000028이면 ×18 ≈ 시야 3km)")]
        public float[] FogDensityScale = new float[] { 1f, 2.2f, 18f, 7f, 9f, 6f, 1.5f };
        [Tooltip("안개 색 = 씬 안개 색 × 이 색")]
        public Color[] FogTint = new Color[] { new Color(1f, 1f, 1f, 1f), new Color(0.88f, 0.9f, 0.93f, 1f), new Color(1.05f, 1.05f, 1.05f, 1f), new Color(0.62f, 0.65f, 0.7f, 1f), new Color(0.48f, 0.5f, 0.56f, 1f), new Color(0.9f, 0.93f, 0.98f, 1f), new Color(0.48f, 0.5f, 0.56f, 1f) };
        [Tooltip("비 세기(0~1)")]
        public float[] RainIntensity = new float[] { 0f, 0f, 0f, 0.85f, 1f, 0f, 0f };
        [Tooltip("눈 세기(0~1) — 눈만")]
        public float[] SnowIntensity = new float[] { 0f, 0f, 0f, 0f, 0f, 1f, 0f };
        [Tooltip("태양 세기 배율")]
        public float[] SunScale = new float[] { 1f, 0.75f, 0.6f, 0.45f, 0.3f, 0.6f, 0.3f };
        [Tooltip("구름층(ACO_CloudField.LAYER_*: 0 = 없음, 1 = 비구름층, 2 = 낮은 안개층)")]
        public int[] CloudLayer = new int[] { 0, 0, 2, 1, 1, 1, 1 };
        [Tooltip("번개(0~1) — 폭풍만")]
        public float[] LightningAmount = new float[] { 0f, 0f, 0f, 0f, 1f, 0f, 1f };
        [Tooltip("창문 불빛 세기(0 = 꺼짐, 비·폭풍·눈에 켠다)")]
        public float[] WindowGlow = new float[] { 0f, 0f, 0f, 1f, 1.3f, 0.6f, 1.3f };

        [Header("항모 착함 등화 (6-396)")]
        [Tooltip("착함 등화 머티리얼(ACO/DeckLights — Bake가 넣는다). 날씨별 _Intensity를 바꾼다")]
        public Material DeckLights;
        [Tooltip("착함 등화 밝기(WX_* 순서 — 맑음은 은은하게, 시야가 나쁜 날 1)")]
        public float[] DeckLightLevel = new float[] { 0.35f, 0.5f, 1f, 1f, 1f, 1f, 1f };

        [Header("붉은 폭풍 (6-407 — 스칼렛1)")]
        [Tooltip("붉은 폭풍 안개 색(폭풍 안개 대신)")]
        public Color RedFogColor = new Color(0.36f, 0.07f, 0.05f, 1f);
        [Tooltip("붉은 폭풍 햇빛 색")]
        public Color RedSunColor = new Color(1f, 0.38f, 0.26f, 1f);
        [Tooltip("끌 때 날씨 · 색 · 균열이 돌아오는 시간(초)")]
        public float RedFadeTime = 10f;

        [Header("창문 불빛")]
        [Tooltip("건물 창문 머티리얼(Bake가 넣는다). 이미션 마스크의 켜진 창에 불이 들어온다")]
        public Material[] WindowMaterials;
        [Tooltip("불빛 세기 1일 때의 색")]
        public Color WindowGlowColor = Color.white;

        private int _weather = -1;
        private int _seenSeed = int.MinValue;
        private int _seenForced = -2;
        private float _pollTimer;
        private float _t = 1f;
        private float _baseDensity;
        private Color _baseColor;
        private float _baseSun = 1f;
        // 전환 시작·끝 값
        private float _fromDensity, _toDensity, _fromDark, _toDark, _fromSun, _toSun, _fromGlow, _toGlow, _fromDeck, _toDeck;
        private Color _fromColor, _toColor;
        private float _dur = 5f;          // 이번 전환 시간(붉은 폭풍이 끝날 때는 RedFadeTime)
        private bool _redOn;              // 스칼렛1 페이즈가 켰다(날씨를 붉은 폭풍으로 고정)
        private bool _redInstant;
        private float _red = -1f;         // 지금 붉은 정도(0~1, -1 = 아직 안 씀)
        private float _redApplied = -1f;
        private Color _baseSunColor = Color.white;
        private int _idCrack;

        void Start()
        {
            _baseDensity = RenderSettings.fogDensity;
            _baseColor = RenderSettings.fogColor;
            if (Sun) { _baseSun = Sun.intensity; _baseSunColor = Sun.color; }
            _idCrack = VRCShader.PropertyToID("_UdonACOCrack");
            VRCShader.SetGlobalFloat(_idCrack, 0f);
            _fromDensity = _toDensity = _baseDensity;
            _fromColor = _toColor = _baseColor;
            _fromSun = _toSun = 1f;
            // 첫 확인은 첫 Update에서(구름·비의 Start가 먼저 끝나도록)
        }

        void Update()
        {
            _pollTimer -= Time.deltaTime;
            if (_pollTimer <= 0f)
            {
                _pollTimer = 1f;
                Check();
            }
            UpdateRed();
            if (_t >= 1f) { return; }
            _t = _dur > 0.01f ? Mathf.Min(_t + Time.deltaTime / _dur, 1f) : 1f;
            ApplyBlend(_t * _t * (3f - 2f * _t));
        }

        /// 붉은 폭풍 켜기 · 끄기(모든 화면이 스스로 — 스칼렛1 연출이 페이즈 동기화 값으로 부른다). 켤 때 instant면 바로(화면이 하얄 때).
        public void SetRedStorm(bool on, bool instant)
        {
            if (on == _redOn) { return; }
            _redOn = on;
            _redInstant = instant;
            if (on && instant) { _red = 1f; }
            _seenForced = -99;   // 다음 Check에서 날씨를 다시 고른다
            Check();
        }

        public bool IsRedStorm() { return _weather == WX_REDSTORM; }

        /// 붉은 정도: 켜면 바로(또는 RedFadeTime), 끄면 RedFadeTime 동안 0으로. 바뀌는 동안만 구름 · 번개 · 햇빛 · 균열 · 안개 색을 다시 쓴다.
        private void UpdateRed()
        {
            float target = _weather == WX_REDSTORM ? 1f : 0f;
            if (_red < 0f) { _red = target; }
            if (_red != target) { _red = Mathf.MoveTowards(_red, target, Time.deltaTime / Mathf.Max(RedFadeTime, 0.01f)); }
            if (_red == _redApplied) { return; }
            _redApplied = _red;
            float k = _red * _red * (3f - 2f * _red);
            if (Clouds)
            {
                Clouds.SetRed(k);
                if (Rain) { Rain.MaxAltitude = Clouds.GetDeckTop(); }   // 비는 구름층 윗면까지(붉은 폭풍이면 층이 14~18km로 올라간다)
            }
            if (Lightning) { Lightning.SetRed(k); }
            if (Sun) { Sun.color = Color.Lerp(_baseSunColor, RedSunColor, k); }
            VRCShader.SetGlobalFloat(_idCrack, k);
            if (_t >= 1f) { ApplyBlend(1f); }   // 전환 중이면 Update가 곧 다시 쓴다
        }

        private void Check()
        {
            int seed = Terrain ? Terrain.GetSeed() : 0;
            if (seed == _seenSeed && ForcedWeather == _seenForced) { return; }
            bool first = _weather < 0;
            // 지형을 다시 만들었다(미션이 끝남) — 붉은 폭풍을 걷는다. 스칼렛1 페이즈가 진행 중이면 연출이 곧 다시 켠다(늦게 들어와 시드를 나중에 받은 경우)
            if (seed != _seenSeed && _seenSeed != int.MinValue) { _redOn = false; }
            _seenSeed = seed;
            _seenForced = ForcedWeather;
            int w = ForcedWeather >= 0 ? Mathf.Min(ForcedWeather, WEATHER_COUNT - 1) : (seed != 0 ? Pick(seed) : WX_CLEAR);
            if (_redOn) { w = WX_REDSTORM; }
            bool redInstant = _redOn && _redInstant;
            _redInstant = false;
            _dur = w != WX_REDSTORM && _red > 0f ? RedFadeTime : TransitionTime;   // 붉은 폭풍이 끝나면 천천히 돌아온다
            if (w == _weather) { return; }
            SetWeather(w, first || redInstant);
        }

        /// 시드로 날씨를 고른다(정수 해시 — 전역 Random을 건드리지 않는다).
        private int Pick(int seed)
        {
            float total = 0f;
            for (int i = 0; i < WEATHER_COUNT; i++) { total += Value(Weights, i, 0f); }
            if (total <= 0f) { return WX_CLEAR; }
            int h = seed ^ 0x2F6B3A1;
            h = (h ^ (h >> 16)) * 0x45d9f3b;
            h = (h ^ (h >> 16)) * 0x45d9f3b;
            h = h ^ (h >> 16);
            float r = (h & 0xFFFFFF) / 16777216f * total;
            for (int i = 0; i < WEATHER_COUNT; i++)
            {
                r -= Value(Weights, i, 0f);
                if (r < 0f) { return i; }
            }
            return WEATHER_COUNT - 1;
        }

        private void SetWeather(int w, bool instant)
        {
            _weather = w;
            // 지금 값에서 새 값으로
            _fromDensity = CurrentDensity();
            _fromColor = CurrentColor();
            _fromDark = _toDark;
            _fromSun = _toSun;
            _fromGlow = _toGlow;
            _fromDeck = _toDeck;
            _toDensity = _baseDensity * Value(FogDensityScale, w, 1f);
            Color tint = FogTint != null && w < FogTint.Length ? FogTint[w] : Color.white;
            _toColor = new Color(_baseColor.r * tint.r, _baseColor.g * tint.g, _baseColor.b * tint.b, _baseColor.a);
            _toDark = Value(CloudDarkness, w, 0f);
            _toSun = Value(SunScale, w, 1f);
            _toGlow = Value(WindowGlow, w, 0f);
            _toDeck = Value(DeckLightLevel, w, 1f);
            if (instant) { _fromDeck = _toDeck; }

            if (Clouds)
            {
                Clouds.SetCoverage(Value(CloudCoverage, w, 0.5f));
                Clouds.SetLayer(CloudLayer != null && w < CloudLayer.Length ? CloudLayer[w] : ACO_CloudField.LAYER_NONE, instant);
            }
            if (Rain)
            {
                Rain.SetIntensity(Value(RainIntensity, w, 0f));
                Rain.SetSnow(Value(SnowIntensity, w, 0f), instant);
            }
            if (Lightning) { Lightning.SetStorm(Value(LightningAmount, w, 0f), instant); }
            _t = instant ? 1f : 0f;
            ApplyBlend(instant ? 1f : 0f);
        }

        private float _curDensity;
        private Color _curColor;
        private bool _curSet;

        private float CurrentDensity() { return _curSet ? _curDensity : _baseDensity; }
        private Color CurrentColor() { return _curSet ? _curColor : _baseColor; }

        private void ApplyBlend(float k)
        {
            _curDensity = Mathf.Lerp(_fromDensity, _toDensity, k);
            _curColor = Color.Lerp(_fromColor, _toColor, k);
            if (_red > 0f) { _curColor = Color.Lerp(_curColor, RedFogColor, _red * _red * (3f - 2f * _red)); }
            _curSet = true;
            if (Clouds)
            {
                Clouds.SetBaseFog(_curDensity, _curColor);
                Clouds.SetDarkness(Mathf.Lerp(_fromDark, _toDark, k));
                Clouds.SetSunScale(Mathf.Lerp(_fromSun, _toSun, k));
            }
            else
            {
                RenderSettings.fogDensity = _curDensity;
                RenderSettings.fogColor = _curColor;
            }
            if (Sun) { Sun.intensity = _baseSun * Mathf.Lerp(_fromSun, _toSun, k); }
            SetWindowGlow(Mathf.Lerp(_fromGlow, _toGlow, k));
            if (DeckLights) { DeckLights.SetFloat("_Intensity", Mathf.Lerp(_fromDeck, _toDeck, k)); }
        }

        private void SetWindowGlow(float glow)
        {
            if (WindowMaterials == null) { return; }
            Color c = WindowGlowColor * glow;
            for (int i = 0; i < WindowMaterials.Length; i++)
            {
                if (WindowMaterials[i]) { WindowMaterials[i].SetColor("_EmissionColor", c); }
            }
        }

        private float Value(float[] a, int i, float fallback) { return a != null && i >= 0 && i < a.Length ? a[i] : fallback; }

        // ───────────── 조회 ─────────────

        public int GetWeather() { return _weather < 0 ? WX_CLEAR : _weather; }

        public string GetWeatherName()
        {
            int w = GetWeather();
            return WeatherNames != null && w < WeatherNames.Length ? WeatherNames[w] : "";
        }
    }
}
