using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using VRC.SDKBase;

namespace ACO
{
    /// 선원실 투명 거울(6-352 — 동기화 없음, 로컬): 플레이어만 비치고 배경은 비어 있다. 켜기/끄기 + 불투명도(− / +, 20% 단위). 처음엔 꺼져 있다.
    /// 불투명도는 셰이더 전역 값(_Udon_ACO_MirrorOpacity — ACO/MirrorTransparent)으로 넣는다.
    /// 거울에서 AutoOffDistance보다 멀어지면(선원실을 나가면) 스스로 꺼진다 — 켜 둔 채 출격해 렌더링 비용을 쓰지 않게.
    /// 버튼(Button.onClick → SendCustomEvent "Toggle" · "OpacityDown" · "OpacityUp")이 부른다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_MirrorToggle : UdonSharpBehaviour
    {
        [Tooltip("거울(VRCMirrorReflection — 플레이어만, 투명 배경)")]
        public GameObject Mirror;
        [Tooltip("켜기/끄기 버튼 배경 — 켜져 있으면 OnColor")]
        public Image ToggleButton;
        [Tooltip("불투명도 글자(번역 키 mirror.opacity — '불투명도 {0}%')")]
        public TextMeshProUGUI OpacityText;
        public Color OnColor = new Color(0.08f, 0.3f, 0.14f, 1f);
        public Color OffColor = new Color(0.1f, 0.16f, 0.12f, 1f);
        [Tooltip("처음 불투명도(0.2 ~ 1)")]
        [Range(0.2f, 1f)] public float DefaultOpacity = 1f;
        [Tooltip("거울(이 오브젝트)에서 이 거리(m)보다 멀어지면 끈다")]
        public float AutoOffDistance = 9f;
        [Tooltip("Bake가 넣는다 — 버튼 효과음")]
        public ACO_UiSound Sound;
        [Tooltip("번역 장치(6-166). Bake가 넣는다")]
        public ACO_Localization Loc;

        private bool _on;
        private int _step;          // 1 ~ 5 = 20% ~ 100%
        private float _checkTimer;
        private int _opacityId;

        private void Start()
        {
            Apply();
        }

        /// 번역 장치가 Start보다 먼저 LocalizationChanged를 부를 수 있다 — 셰이더 ID · 단계는 쓰기 직전에 채운다(ID 0이면 VRCShader가 예외 → 스크립트 정지).
        private void EnsureInit()
        {
            if (_opacityId == 0) { _opacityId = VRCShader.PropertyToID("_Udon_ACO_MirrorOpacity"); }
            if (_step == 0) { _step = Mathf.Clamp(Mathf.RoundToInt(DefaultOpacity * 5f), 1, 5); }
        }

        public void Toggle() { _on = !_on; Apply(); Click(); }
        public void OpacityDown() { EnsureInit(); _step = Mathf.Max(_step - 1, 1); Apply(); Click(); }
        public void OpacityUp() { EnsureInit(); _step = Mathf.Min(_step + 1, 5); Apply(); Click(); }

        public bool IsOn() { return _on; }

        /// 번역 장치가 언어를 바꾸면 부른다.
        public void LocalizationChanged() { Apply(); }

        private void Click()
        {
            if (Sound != null) { Sound.PlayAt(ACO_UiSound.KIND_CONFIRM, transform.position); }
        }

        private void Update()
        {
            if (!_on) { return; }
            _checkTimer -= Time.deltaTime;
            if (_checkTimer > 0f) { return; }
            _checkTimer = 1f;
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (!Utilities.IsValid(lp)) { return; }
            if ((lp.GetPosition() - transform.position).sqrMagnitude > AutoOffDistance * AutoOffDistance)
            {
                _on = false;
                Apply();
            }
        }

        private void Apply()
        {
            EnsureInit();
            if (Mirror) { Mirror.SetActive(_on); }
            VRCShader.SetGlobalFloat(_opacityId, _step * 0.2f);
            if (ToggleButton) { ToggleButton.color = _on ? OnColor : OffColor; }
            if (OpacityText)
            {
                string t = Loc != null ? Loc.Get("mirror.opacity") : "mirror.opacity";
                if (t == "mirror.opacity") { t = "OPACITY {0}%"; }
                OpacityText.text = t.Replace("{0}", (_step * 20).ToString());
            }
        }
    }
}
