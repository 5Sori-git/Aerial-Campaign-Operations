using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace ACO
{
    /// HYDRA(6-359) 동기화 값 보관함. 모듈(ACO_PhaseHydra)의 런 계획 · 상태를 들고 다른 화면에 보낸다.
    /// 모듈 자체의 [UdonSynced]는 다른 사람 화면에서 값이 들어가지 않았다(2026-11-24 — 오너는 180바이트를 성공적으로 보내고 받는 쪽 OnDeserialization도 불리는데
    /// 변수는 전부 초기값). 원인은 아래 _codecPad 주석의 VRChat 버그(고정 크기 변수만 약 144바이트 넘게)였다 — 보관함으로 옮긴 뒤 빈 배열을 더해 고쳤다.
    ///  - 오너: 모듈이 판정한 뒤 PushSync로 값을 여기에 복사하고 RequestSerialization.
    ///  - 다른 화면: OnDeserialization에서 모듈의 OnSyncReceived가 값을 복사해 가고 런을 폭격기에 넣는다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class ACO_HydraSync : UdonSharpBehaviour
    {
        [Tooltip("Bake — HYDRA 모듈")]
        public ACO_PhaseHydra Module;

        [UdonSynced] [System.NonSerialized] public int stamp;
        [UdonSynced] [System.NonSerialized] public int runIndex;
        [UdonSynced] [System.NonSerialized] public int runMs;
        [UdonSynced] [System.NonSerialized] public Vector3 runStart;
        [UdonSynced] [System.NonSerialized] public Vector3 runDir;
        [UdonSynced] [System.NonSerialized] public float runV0;
        [UdonSynced] [System.NonSerialized] public float runVMax;
        [UdonSynced] [System.NonSerialized] public float runVTurn;
        [UdonSynced] [System.NonSerialized] public float lenA;
        [UdonSynced] [System.NonSerialized] public float lenB;
        [UdonSynced] [System.NonSerialized] public float arcSweep;
        [UdonSynced] [System.NonSerialized] public float formSide = 1f;
        [UdonSynced] [System.NonSerialized] public int launchRun = -1;
        [UdonSynced] [System.NonSerialized] public int launchMask;
        [UdonSynced] [System.NonSerialized] public int launchMs;
        [UdonSynced] [System.NonSerialized] public int slcmDone;
        [UdonSynced] [System.NonSerialized] public int carrierHp = 100;
        [UdonSynced] [System.NonSerialized] public int carrierHits;
        [UdonSynced] [System.NonSerialized] public bool phase2;
        [UdonSynced] [System.NonSerialized] public int droneRun = -1;
        [UdonSynced] [System.NonSerialized] public int droneShooter;
        [UdonSynced] [System.NonSerialized] public int droneMs;
        [UdonSynced] [System.NonSerialized] public int droneWant;
        [UdonSynced] [System.NonSerialized] public int droneDone;
        [UdonSynced] [System.NonSerialized] public int decoyRun = -1;
        [UdonSynced] [System.NonSerialized] public int decoyUsed0;
        [UdonSynced] [System.NonSerialized] public int decoyUsed1;
        [UdonSynced] [System.NonSerialized] public int retreatMs;
        [UdonSynced] [System.NonSerialized] public int rearmMs;
        [UdonSynced] [System.NonSerialized] public int rearmShooter = -1;
        [UdonSynced] [System.NonSerialized] public bool rearmDone;
        // VRChat Manual 동기화 버그 우회(2026-11-24 확인): 동기화 변수가 고정 크기(int · float · bool · Vector3)뿐이고 직렬화가 약 144바이트를 넘으면
        // 오너는 성공으로 보내고 받는 쪽 OnDeserialization도 불리는데 값이 초기값 그대로다(feedback.vrchat.com "Manual Udon sync fails despite successful serialization").
        // 동기화 배열이 하나라도 있으면 다른 인코딩을 써서 정상 — 그래서 빈 배열 하나를 둔다. 지우지 말 것.
        [UdonSynced] private int[] _codecPad = new int[0];

        public override void OnDeserialization()
        {
            if (Module != null) { Module.OnSyncReceived(); }
        }
    }
}
