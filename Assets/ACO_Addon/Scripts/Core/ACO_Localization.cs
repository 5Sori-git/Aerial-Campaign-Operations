using UdonSharp;
using UnityEngine;
using TMPro;
using VRC.SDKBase;
using VRC.SDK3.Data;

namespace ACO
{
    /// 패널 번역(6-166, 동기화 없음 — 각자 자기 언어). 씬에 하나.
    /// - 문장 표: Localization/ACO_Strings.tsv(키 · 한국어 · 영어 · 일본어 · 번체 중국어 · 간체 중국어)를 Setup Check가 Keys/Ko/En/Ja/Zht/Zhs에 넣는다(6-477 번체 · 6-478 간체 — 빈칸은 영어).
    /// - 고정 라벨: 생성기가 라벨 오브젝트 이름을 키로 짓고, Bake가 씬에서 이름이 표의 키인 TMP 글자를 모아 Labels/LabelKeys에 넣는다 — 언어가 바뀌면 한꺼번에 바꾼다.
    /// - 스크립트 문장: Get(키), 숫자 · 이름이 들어가면 Get1/Get2(키, 값) — 문장 안의 {0}, {1}을 바꾼다(이어 붙이지 않는다).
    /// - 듣는 쪽: Bake가 Loc 필드가 있는 스크립트를 Listeners에 넣고, 언어가 바뀌면 LocalizationChanged를 부른다.
    /// - 언어: 설정(ACO_HudSettings LANGUAGE)이 AUTO면 VRChat 클라이언트 언어(ko → 한국어, ja → 일본어, 번체 중국어(zh-TW · zh-HK · Traditional …) → 번체, 그 밖의 중국어(zh-CN · zh-SG · Simplified · 지역 없는 zh) → 간체, 그 밖 → 영어)를 따르고 바뀌면 따라간다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_Localization : UdonSharpBehaviour
    {
        public const int LANG_KO = 0;
        public const int LANG_EN = 1;
        public const int LANG_JA = 2;
        public const int LANG_ZHT = 3;   // 번체 중국어(6-477)
        public const int LANG_ZHS = 4;   // 간체 중국어(6-478)
        public const int SET_AUTO = 0;
        public const int SET_KO = 1;
        public const int SET_EN = 2;
        public const int SET_JA = 3;
        public const int SET_ZHT = 4;
        public const int SET_ZHS = 5;

        [Header("문장 표 (Setup Check가 Localization/ACO_Strings.tsv에서 넣는다)")]
        public string[] Keys;
        public string[] Ko;
        public string[] En;
        public string[] Ja;
        public string[] Zht;
        public string[] Zhs;

        [Header("연결 (Bake가 넣는다)")]
        [Tooltip("이름이 표의 키인 TMP 글자")]
        public TextMeshProUGUI[] Labels;
        public string[] LabelKeys;
        [Tooltip("이름이 표의 키인 3D TMP 글자(작전판 · 하이스코어판처럼 Canvas 없는 판)")]
        public TextMeshPro[] Labels3D;
        public string[] Label3DKeys;
        [Tooltip("언어가 바뀌면 LocalizationChanged를 부를 스크립트(Loc 필드가 있는 것)")]
        public UdonSharpBehaviour[] Listeners;

        private DataDictionary _index;
        private DataDictionary _radio;
        private int _setting = SET_AUTO;
        private int _lang = -1;
        private bool _ready;
        private string _loggedCode = "-";   // AUTO가 본 VRChat 언어 글자(바뀔 때 한 줄 남긴다 — 실제 값 확인용, 6-477)

        void Start()
        {
            Init();
        }

        private void Init()
        {
            if (_ready) { return; }
            _ready = true;
            _index = new DataDictionary();
            int n = Keys != null ? Keys.Length : 0;
            for (int i = 0; i < n; i++)
            {
                if (!string.IsNullOrEmpty(Keys[i])) { _index.SetValue(Keys[i], i); }
            }
            // 무전 자막(6-175): radio.* 줄은 영어 원문으로 찾는다(대사가 인스펙터 영어 그대로 오기 때문)
            _radio = new DataDictionary();
            for (int i = 0; i < n; i++)
            {
                if (Keys[i] == null || !Keys[i].StartsWith("radio.") || En == null || i >= En.Length || string.IsNullOrEmpty(En[i])) { continue; }
                _radio.SetValue(En[i].Trim(), i);
            }
            Apply(Resolve());
        }

        /// 무전 자막 번역(6-175): 영어 대사 → 지금 언어. 표에 없거나 그 언어 칸이 비면 받은 글자 그대로.
        public string Radio(string en)
        {
            Init();
            if (string.IsNullOrEmpty(en) || _lang == LANG_EN || _radio == null) { return en; }
            DataToken t;
            if (!_radio.TryGetValue(en.Trim(), TokenType.Int, out t)) { return en; }
            int i = t.Int;
            string[] src = Column(_lang);
            string s = src != null && i < src.Length ? src[i] : null;
            return string.IsNullOrEmpty(s) ? en : s;
        }

        /// 지금 언어(LANG_*).
        public int GetLanguage()
        {
            Init();
            return _lang;
        }

        /// 설정 값(SET_*) — 설정 패널이 부른다.
        public void SetSetting(int setting)
        {
            Init();
            _setting = Mathf.Clamp(setting, SET_AUTO, SET_ZHS);
            Apply(Resolve());
        }

        public override void OnLanguageChanged(string language)
        {
            if (_setting == SET_AUTO) { Apply(Resolve()); }
        }

        /// 키의 지금 언어 문장. 그 언어 칸이 비었으면 영어, 표에 없으면 키 그대로.
        public string Get(string key)
        {
            Init();
            DataToken t;
            if (_index == null || !_index.TryGetValue(key, TokenType.Int, out t)) { return key; }
            int i = t.Int;
            string[] src = Column(_lang);
            string s = src != null && i < src.Length ? src[i] : null;
            if (string.IsNullOrEmpty(s) && En != null && i < En.Length) { s = En[i]; }
            return string.IsNullOrEmpty(s) ? key : s;
        }

        public string Get1(string key, string a)
        {
            return Get(key).Replace("{0}", a);
        }

        public string Get2(string key, string a, string b)
        {
            return Get(key).Replace("{0}", a).Replace("{1}", b);
        }

        public string Get3(string key, string a, string b, string c)
        {
            return Get(key).Replace("{0}", a).Replace("{1}", b).Replace("{2}", c);
        }

        private int Resolve()
        {
            if (_setting == SET_KO) { return LANG_KO; }
            if (_setting == SET_EN) { return LANG_EN; }
            if (_setting == SET_JA) { return LANG_JA; }
            if (_setting == SET_ZHT) { return LANG_ZHT; }
            if (_setting == SET_ZHS) { return LANG_ZHS; }
            string code = VRCPlayerApi.GetCurrentLanguage();
            int lang = FromCode(code);
            if (code != _loggedCode) { _loggedCode = code; Debug.Log("[ACO] 번역: VRChat 언어 '" + code + "' → " + lang + "(0 한국어 · 1 영어 · 2 일본어 · 3 번체 · 4 간체)"); }
            return lang;
        }

        /// 언어(LANG_*)의 문장 칸.
        private string[] Column(int lang)
        {
            if (lang == LANG_KO) { return Ko; }
            if (lang == LANG_JA) { return Ja; }
            if (lang == LANG_ZHT) { return Zht; }
            if (lang == LANG_ZHS) { return Zhs; }
            return En;
        }

        /// 언어 코드(ko, ja, en-US …) → LANG_*.
        public int FromCode(string code)
        {
            if (string.IsNullOrEmpty(code)) { return LANG_EN; }
            string c = code.ToLower();
            if (c.StartsWith("ko") || c.Contains("korean") || c.Contains("한국")) { return LANG_KO; }
            if (c.StartsWith("ja") || c.Contains("japanese") || c.Contains("日本")) { return LANG_JA; }
            // 번체 중국어(6-477): VRChat이 코드(zh-TW)를 줄지 이름(Chinese (Traditional) · 繁體中文)을 줄지 몰라 둘 다 본다
            if (c.StartsWith("zh-tw") || c.StartsWith("zh-hk") || c.StartsWith("zh-mo") || c.Contains("hant") || c.Contains("traditional") || c.Contains("繁")) { return LANG_ZHT; }
            // 간체(6-478): 번체가 아닌 중국어 전부(zh-CN · zh-SG · Chinese (Simplified) · 简体中文 · 지역 없는 zh)
            if (c.StartsWith("zh") || c.Contains("hans") || c.Contains("simplified") || c.Contains("chinese") || c.Contains("中文") || c.Contains("简")) { return LANG_ZHS; }
            return LANG_EN;
        }

        private void Apply(int lang)
        {
            if (lang == _lang) { return; }
            _lang = lang;
            if (Labels != null && LabelKeys != null)
            {
                int n = Mathf.Min(Labels.Length, LabelKeys.Length);
                for (int i = 0; i < n; i++) { if (Labels[i]) { Labels[i].text = Get(LabelKeys[i]); } }
            }
            if (Labels3D != null && Label3DKeys != null)
            {
                int n3 = Mathf.Min(Labels3D.Length, Label3DKeys.Length);
                for (int i = 0; i < n3; i++) { if (Labels3D[i]) { Labels3D[i].text = Get(Label3DKeys[i]); } }
            }
            if (Listeners != null)
            {
                for (int i = 0; i < Listeners.Length; i++) { if (Listeners[i]) { Listeners[i].SendCustomEvent("LocalizationChanged"); } }
            }
        }
    }
}
