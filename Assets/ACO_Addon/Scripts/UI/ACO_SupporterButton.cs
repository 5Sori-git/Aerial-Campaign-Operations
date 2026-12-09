using UdonSharp;
using UnityEngine;
using VRC.SDK3.UdonNetworkCalling;

namespace ACO
{
    /// 후원 자판기(6-451) 버튼(로컬): Index 0 = 빨간 버튼(스토어 리스팅 열기), -1 = ▲, -2 = ▼, -3 = [음료] 탭, -4 = [후원자] 탭, 10 + 상품 = 음료 구매(6-452).
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_SupporterButton : UdonSharpBehaviour
    {
        public ACO_SupporterBoard Board;
        public int Index;
        [Tooltip("빌드 시 ACO_SceneBaker가 씬의 버튼 효과음을 넣는다")]
        public ACO_UiSound Sound;

        /// UI 버튼 OnClick에서 부른다. 네트워크 호출은 무시(모두의 구매창이 열리지 않게 — Board.Buy도 막는다).
        public void Click()
        {
            if (NetworkCalling.InNetworkCall) { return; }
            if (!Board) { return; }
            int kind = Board.Press(Index);
            if (Sound && kind >= 0) { Sound.PlayAt(kind, transform.position); }
        }
    }
}
