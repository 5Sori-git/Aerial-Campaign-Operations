using UdonSharp;
using UnityEngine;

namespace ACO
{
    /// 기체 형식 하나의 데이터(6-373). E 프리팹 안 ACO_Airframe/Profile_X에 하나씩 붙고, ACO_AirframeVariant.Profiles 순서가 형식 번호다
    /// (0 E · 1 F · 2 F-35B … — 저장 ID처럼 고정, 뒤에만 붙인다). 동기화 없음 — 형식 번호는 스위치가 보낸다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_AirframeProfile : UdonSharpBehaviour
    {
        [Header("이름")]
        [Tooltip("형식 번호(Profiles 순서와 같아야 한다 — Setup Check가 확인)")]
        public byte TypeId;
        [Tooltip("형식 이름 번역 키 · 키가 없을 때 글자")]
        public string NameKey = "flow.airframe.e";
        public string NameFallback = "F/A-18E";
        [Tooltip("좌석 수 번역 키 · 키가 없을 때 글자(격납고 형식 버튼 둘째 줄)")]
        public string SeatKey = "flow.btn.airframe.e";
        public string SeatFallback = "1-SEAT";
        [Tooltip("특징 번역 키 · 키가 없을 때 글자(작전 콘솔 기체 선택 창 카드 — 6-375)")]
        public string TraitKey = "flow.airframe.e.trait";
        public string TraitFallback = "STANDARD";
        [Tooltip("기종 탭 카드 특성란(2026-11-28 — 한 줄에 하나, 앞 3개만 보인다). 번역 키 · 키가 없을 때 글자 · 종류(0 기능 흰색, 1 장점 초록, 2 단점 주황). 설치 도구가 채운다")]
        public string[] TraitKeys = new string[0];
        public string[] TraitFallbacks = new string[0];
        public int[] TraitKinds = new int[0];
        [Tooltip("특성 줄 오른쪽 '?' 도움말 번호(ACO_Shop.HELP_* — −1 = 없음, 2026-11-29). 설치 도구가 채운다")]
        public int[] TraitHelp = new int[0];

        [Header("기종 탭(로드아웃 — 2026-11-28)")]
        [Tooltip("구매 가격(CR). 0이면 처음부터 쓸 수 있다(E · F)")]
        public int Price;
        [Tooltip("보유 저장 ID(진행도 aco_aircraft_<ID> — 고정, 바꾸지 않는다). 가격이 있을 때만 쓴다")]
        public string UnlockId = "";
        [Tooltip("살 수 있는 프레스티지 횟수(0 = 조건 없음). 이미 보유하면 조건과 상관없이 쓴다(2026-11-28 — F-35B ★1)")]
        public int PrestigeRequired;
        [Tooltip("기종 카드 실루엣(위에서 본 모습 — 설치 도구가 그려 넣는다. 유료 모델에서 나온 그림이라 커밋하지 않는 폴더)")]
        public Sprite Silhouette;

        [Header("좌석 · 부품")]
        [Tooltip("2인승(뒷자리 콜라이더 · 후방석 기능을 켠다)")]
        public bool TwoSeat;
        [Tooltip("2인승이지만 후방석 미사일(WSO_MSL)이 없다(F-14 — 6-411, 전용 기믹은 나중에)")]
        public bool NoRearWeapon;
        [Tooltip("후방석 무장이 RIO 피닉스(6-415 — 장거리 레이더 스코프로 지정해 쏘는 AIM-54, ACO_PhoenixScope)다. 끄면 WSO_MSL(시선 락온)")]
        public bool RearPhoenix;
        [Tooltip("이 형식일 때 켜는 부품 묶음(모델 · 콜라이더 · 무장 모형) — 다른 형식과 겹치면 안 된다")]
        public GameObject[] Objects;
        [Tooltip("이 형식일 때만 보이는 렌더러(뼈대에 붙어 오브젝트째 끌 수 없는 것 — 다른 형식일 때 끄고, 돌아오면 원래 켜짐 상태로)")]
        public Renderer[] Renderers;
        [Tooltip("이 형식일 때 끄는 공용 렌더러(F-14 — E 꼬리 자리에서 번쩍이는 충돌방지등 불빛. 자기 불빛은 모델 아래에 따로 둔다, 2026-12-07). 다른 형식으로 돌아가면 원래 켜짐 상태로")]
        public Renderer[] HideShared;
        [Tooltip("공용 부품 자리(ACO_AirframeVariant.SharedParts와 같은 순서). 빈칸이면 0번 형식 자리, 그것도 비면 처음 자리. 앵커 크기 = 처음 크기에 곱하는 배율")]
        public Transform[] Anchors;
        [Tooltip("바퀴 반지름(ACO_AirframeVariant.Wheels와 같은 순서, 0 = 처음 값)")]
        public float[] WheelRadius;

        [Header("무장 발사 지점 (2026-11-28 — 비면 모듈 원래 지점)")]
        [Tooltip("이 형식일 때 발사 지점을 바꿔 끼는 무장 모듈. 지점 목록은 LaunchPointsFlat[LaunchStart[i] .. + LaunchCount[i]](U#은 배열 안 배열이 없어 펴서 둔다)")]
        public ACO_DFUNC_Missile[] LaunchModules;
        public int[] LaunchStart;
        public int[] LaunchCount;
        public Transform[] LaunchPointsFlat;
        [Tooltip("LaunchModules 무장은 탄을 기체 방향으로 낸다(발사 지점이 문과 같이 기울어도) — ACO_DFUNC_Missile.LaunchVehicleForward")]
        public bool LaunchVehicleForward;

        [Header("기종별 무장 모형 (6-380 — 2026-11-30, 비면 원래 WeaponVis)")]
        [Tooltip("이 형식의 특수무장 모형 묶음(ACO_DFUNC_Special.ModuleVisuals와 같은 순서). 비면 원래 묶음")]
        public GameObject[] SpecialVisuals;
        [Tooltip("묶음 밖에 따로 놓인 조각(무장창 문 뼈 · 레일 받침에 붙은 파일런 · 무장, 레일 팔) — 같은 칸 SpecialExtraOf = 모듈 번호")]
        public GameObject[] SpecialExtra;
        public int[] SpecialExtraOf;
        [Tooltip("(설치 도구 기록용) 복사할 때 원래 묶음의 모양 표시 — 원래 무장 모형이 바뀌면 Setup Check가 다시 설치하라고 알린다")]
        public string[] SpecialVisualsSig;
        [Tooltip("급유 프로브 끝(드로그 끝이 오는 점 — ACO_DFUNC_Support.ProbeTip을 이 형식 것으로). 비면 원래(E 프로브)")]
        public Transform ProbeTip;
        [Tooltip("지원 다이얼 조준 레이저가 나가는 점(ACO_DFUNC_Support.LaserOrigin을 이 형식 것으로 — F-35B는 기수 아래 EOTS). 비면 원래(E 타게팅 포드)")]
        public Transform LaserOrigin;
        [Tooltip("이 형식에서 무장 모형에 딸린 효과를 바꿔 끼우는 무장 모듈(발사 불꽃 · 발사 소리 · 레이저 빛 · 잔탄 표시). 같은 칸 값으로, 비면 원래 것")]
        public ACO_DFUNC_Missile[] FxModules;
        public ParticleSystem[] FxLaunchFlash;
        public AudioSource[] FxLaunchSound;
        public GameObject[] FxLaserGlow;
        [Tooltip("모듈마다 발사 지점별 섬광(LaunchFlashes) — FxFlashesFlat[FxFlashStart[i] .. + FxFlashCount[i]], 개수 0이면 원래 것")]
        public int[] FxFlashStart;
        public int[] FxFlashCount;
        public ParticleSystem[] FxFlashesFlat;
        [Tooltip("모듈마다 잔탄 표시(SlotReadyIndicators) — FxIndFlat[FxIndStart[i] .. + FxIndCount[i]], 개수 0이면 원래 것")]
        public int[] FxIndStart;
        public int[] FxIndCount;
        public GameObject[] FxIndFlat;
        [Tooltip("이 형식일 때 탄 프리팹을 바꾸는 무장 모듈과 바꿀 프리팹(같은 순서 — F-14 AIM-54, 6-411). 다른 형식이면 원래 프리팹")]
        public ACO_DFUNC_Missile[] MissileModules;
        public GameObject[] MissileTemplates;

        [Header("성능 (InheritSav면 쓰지 않는다)")]
        [Tooltip("켜면 기체의 원래 SAV 값을 그대로 쓴다(E · F). 끄면 아래 값을 SAV에 넣는다")]
        public bool InheritSav = true;
        public float ThrottleStrength = 15f;
        public float AfterburnerThrustMulti = 1.5f;
        public float AccelerationResponse = 4.5f;
        public float EngineSpoolDownSpeedMulti = 0.5f;
        public float PitchStrength = 5f;
        public float YawStrength = 3f;
        public float RollStrength = 450f;
        public float PitchThrustVecMulti;
        public float YawThrustVecMulti;
        public float RollThrustVecMulti;
        public float Lift = 0.00015f;
        public float MaxLift = 10f;
        public float VelLift = 0.00015f;
        public float VelLiftMax = 10f;
        public float AirFriction = 0.0004f;
        public float MaxGs = 40f;
        public float FullHealth = 100f;
        public float FullFuel = 900f;
        public float FuelConsumption = 1f;
        public bool VTOLEnabled;
        public bool VTOLAllowAfterburner;
        public float VTOLThrottleStrengthMulti = 0.7f;
        public float VTOLPitchThrustVecMulti = 0.3f;
        public float VTOLYawThrustVecMulti = 0.3f;
        public float VTOLRollThrustVecMulti = 0.07f;
        public float VTOLMaxAngle = 90f;
        public float VTOLLoseControlSpeed = 120f;
        [Tooltip("관성을 고정값으로 넣는다(콜라이더가 바뀌면 Unity가 다시 계산해 비행 느낌이 달라지므로)")]
        public bool HasInertia;
        public Vector3 InertiaTensor;
        public Quaternion InertiaTensorRotation = Quaternion.identity;

        [Header("애니메이터 · 기능 (2단계에서 쓴다)")]
        [Tooltip("모델 전용 애니메이터 — 비면 SAV 애니메이터가 직접 움직인다")]
        public Animator ModelAnimator;
        public bool HasCatapult = true;
        public bool HasHook = true;
        public bool Stovl;
        public bool PaintSupported = true;
        public bool DecalSupported = true;
        public bool MarksSupported = true;

        /// 성능 값을 ACO_AirframeVariant.PERF_* 순서의 배열로(2단계 F-35B처럼 InheritSav가 꺼진 형식만 쓴다).
        public float[] PerfArray()
        {
            float[] v = new float[27];
            v[0] = ThrottleStrength; v[1] = AfterburnerThrustMulti; v[2] = AccelerationResponse; v[3] = EngineSpoolDownSpeedMulti;
            v[4] = PitchStrength; v[5] = YawStrength; v[6] = RollStrength;
            v[7] = PitchThrustVecMulti; v[8] = YawThrustVecMulti; v[9] = RollThrustVecMulti;
            v[10] = Lift; v[11] = MaxLift; v[12] = VelLift; v[13] = VelLiftMax; v[14] = AirFriction; v[15] = MaxGs;
            v[16] = FullHealth; v[17] = FullFuel; v[18] = FuelConsumption;
            v[19] = VTOLThrottleStrengthMulti; v[20] = VTOLPitchThrustVecMulti; v[21] = VTOLYawThrustVecMulti; v[22] = VTOLRollThrustVecMulti;
            v[23] = VTOLMaxAngle; v[24] = VTOLLoseControlSpeed; v[25] = VTOLEnabled ? 1f : 0f; v[26] = VTOLAllowAfterburner ? 1f : 0f;
            return v;
        }
    }
}
