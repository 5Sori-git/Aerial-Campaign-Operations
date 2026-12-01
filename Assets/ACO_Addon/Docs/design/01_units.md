# 적 유닛 — 공통 시스템·NPC 전투기·대공포·함선·호위·지상·포대·부품

> 설계 문서의 한 분야. 목차·작성 규칙은 `Docs/DESIGN.md`. 절 번호는 예전 DESIGN.md 그대로(코드 주석의 "DESIGN.md 6-xx"가 가리키는 번호).

## 4. 공통 시스템

### 4.1 IFF ✅

- 소속 = 락온 마커의 레이어(2.2). 런타임에 바뀌지 않으며 동기화하지 않는다.
- "누구를 적으로 보는가" = 각 유닛의 `TargetLayers`(기본 25). NPC 간 교전은 아군 NPC를 25/26에, 적 NPC를 29/30에 두고 서로를 `TargetLayers`에 넣으면 성립한다.
- ⚠ 플레이어 기체의 `SaccEntity.AAMTargetsLayer`를 **29+30으로 바꿔야 한다**(인스펙터 값이라 SAV 파일 수정 아님). SAV 프리팹은 25로 출고되어, 그대로면 플레이어 미사일이 아군을 락온한다.
- 포획/배신처럼 전투 중 소속이 바뀌는 연출은 범위 밖.

### 4.2 탐지 ✅

`Physics.OverlapSphere`를 쓰지 않고(호출마다 배열 할당 — Udon에서 비쌈) 빌드 때 베이크된 `SaccEntity.AAMTargets`를 순회한다. 적 NPC의 배열엔 아군 마커(플레이어 기체 몇 대)만 있어 후보가 한 자릿수다. 전투기는 거리, SAM은 거리 + 레이더 콘 + 최소 고도 + LOS로 거른다.

### 4.3 무기 ✅

**락온은 플랫폼이 아니라 무기가 소유한다** — 락온 시간은 미사일/레이더 종류에 따라 다르고(`MissileType`도 런처에 있음), 한 플랫폼에 다른 런처를 달면 각각 다른 특성을 가져야 하기 때문.

- 플랫폼(AI/SAM): 누구를 조준할지 + 교전 가능 여부를 판단해 매 틱 `AimAt(idx, dt)` 또는 `ReleaseAim()`. `IsLocked() && CanFire()`이면 `FireAt(idx)`.
- 런처(`ACO_MissileLauncher`): 락온 누적/감쇠(`LockTime`, `LockDecayRate`), **피락온 경고** 전송, 탄약·연사·재장전. 발사는 `NetworkEventTarget.All` 1회 브로드캐스트 → 모든 클라이언트가 같은 미사일을 로컬 재현. 탄약/연사/재장전은 `Time.time` 타임스탬프 방식이라 Update가 없다.
- **피락온 경고**: SAV는 자기 `DFUNC_AAM`에서만 경고를 보내므로 런처가 직접 `LockWarningEvent`를 전역 전송하고, 각 클라이언트가 `victim.InVehicle`이면 `SFEXT_L_AAMTargeted`로 조종석 경고음을 울린다.

**미사일(`ACO_Missile`)**
- **유도** (`GuidanceMode`, 미사일 프리팹마다 선택, `TurnRate` 한도는 공통):
  - `0` 직접 추적(기본): 현재 타겟 위치를 곧장 향함. 단순·예측 가능하지만 가로지르는 타겟은 뒤를 쫓다 끝에서 스친다(시뮬레이션: 측면 통과 타겟에 최근접 약 75m로 빗나감).
  - `1` 예측 조준: `|D + V·t| = s·t` 요격점(최대 `MaxLeadTime` 4초)을 향함. 타겟 속도는 SAV 기체면 `CurrentVel`, NPC면 비행 컨트롤러 값, 아니면 위치 미분(0.25초 평활).
  - `2` 비례항법: 기수 회전율 = `NavigationConstant`(N=3) x 시선 회전율(시선 방향의 프레임 간 외적/경과시간, 평활). 기수가 시선에서 `PNPursuitAngle`(45°) 넘게 벗어나 있으면 직접 추적으로 먼저 돌려 세운다(발사 직후·콜드 런치 후).
  - 시커/대응탄/노칭/근접 신관은 세 방식 모두 같다. 예측 조준·비례항법은 기수가 타겟보다 앞을 보므로 `MaxTrackingAngle`이 너무 좁으면 리드각 때문에 놓칠 수 있다.
  - ⚠ 세 방식의 비교 시뮬레이션은 아직 못 돌렸다(실행 환경 제약) — 실제 테스트로 N과 회전 한도를 맞춘다.
- **탑 어택(상공 진입 후 내리꽂기, AGM용)** (`ACO_Missile.TopAttack`): 먼저 표적 바로 위 `TopAttackAltitude`(500m) 지점을 향해 `TopAttackClimbTurnRate`(45°/s, TurnRate보다 크면 TurnRate)로 올라가며 날다가, 표적을 내려다보는 각도가 `TopAttackDiveAngle`(40°) 이상이거나 수평 거리가 `TopAttackMinDistance`(150m) 안이면 내리꽂는다 — 그때부터는 원래 유도 방식(직접/예측/비례항법, 비례항법 시선 기준은 새로 잡음). 올라가는 동안은 시커 각도 제한을 보지 않는다(표적이 옆·아래에 있어도 놓치지 않는다, 대응탄 판정은 그대로). 미사일 프리팹에서 켠다(AGM 모듈의 탄체).
- **콜드 런치(수직 발사)** (`ColdLaunchTime` > 0): 발사 후 N초 동안 엔진을 켜지 않고 `ColdLaunchSpeed`(30m/s) 사출 속도 + 중력(`ColdLaunchGravity` 배수, 기본 1)의 **탄도 궤적**으로 날아간다(수직 30m/s 사출 시 1초 후 약 25m 상승, 상승 속도 20m/s). 점화 순간의 속력을 이어받아 기수 방향으로 가속한다. `ColdLaunchTurnRate`(기본 0)를 주면 콜드 중 **기수만** 타겟 쪽으로 돌고 이동 벡터는 바뀌지 않으며, 점화하는 순간부터 기수 방향으로 날기 시작한다. 이 동안과 **점화 후 타겟이 처음 시커 각도 안에 들어올 때까지**(최대 2초)는 각도로 락온을 잃지 않는다(360°). N초 직후 바로 각도 검사를 켜면 수직 기수에서 낮은 타겟을 향해 돌아서는 동안 놓친다. 대응탄 판정은 그대로 적용된다. 시뮬레이션: 시커 45°로 고도 300m 타겟에 수직 발사 시 일반/360° 유지 없음은 0.5~1.1초에 놓치고, 360° 유지는 명중. 미사일 프리팹은 전투기와 공유되므로 SAM용은 복제해서 따로 설정하고, 런처의 `LaunchPoint` 앞쪽(파란 축)을 위로 향하게 둔다.
- **시커/대응책** — `SAV_AAMController`와 같은 규칙·기본값: 매 프레임 아래 중 하나면 그 프레임은 무력화되어 직진하고, **`UnlockTime`(0.1초) 연속되면 영구히 놓친다**(근접 신관도 꺼짐).
  - 시커 각도 초과 `MaxTrackingAngle`(90°) — 타겟을 지나치면 자연히 걸림
  - 대응탄 — 확률 판정 없이 **켜져 있으면 100% 속는다**(5.6). 타겟 `SaccAirVehicle`의 `NumActiveChaff/Flares/OtherCM`을 런처 `MissileType`(0 레이더→채프, 1 열추적→플레어, 2 기타)으로 읽고, NPC 전투기는 `ACO_NPCFighterAI.IsFlareActive()`
  - 노칭 — SAV L417과 동일, `NotchAngle = 0`이면 비활성(SAV 기본값)
- **미사일 접근 경고**: 발사 시 타겟 `SaccAirVehicle`의 `MissilesIncomingRadar/Heat/Other` +1, 상실·폭발·회수 시 −1, `VehicleAnimator`의 `missilesincoming` 갱신(SAV L237~246, L495~503, L677~684). 조종 중일 때만. 카운터는 로컬 값이지만 모든 클라이언트가 같은 미사일을 재현하므로 조종 중인 플레이어의 값이 맞게 유지된다(SAV도 같은 구조).
- 접근 경고는 `SaccAirVehicle`이 있는 타겟(=플레이어 기체)에만 적용된다. 대응탄은 NPC 전투기 플레어에도 적용된다(5.6).
- **데미지 대상**: NPC는 루트에 SaccEntity와 SaccTarget이 둘 다 있으므로 **SaccTarget을 우선**한다(SaccEntity로 가면 2.4의 함정으로 데미지 0). 플레이어 기체는 SaccEntity.

**기총(`ACO_NPCGun`)** — 조준 체류 시간 방식
- **탄은 시각 전용 파티클**(충돌 끔, 2.5-1). 데미지는 **타겟으로 지정된 기체의 오너만** 계산한다 — 그 클라이언트가 자기 화면에서 본 상황이 판정 기준이고 계산자가 한 명이라 중복 데미지가 없다. 타겟이 아닌 기체는 검사하지 않는다(유탄 피해 없음).
- 판정 흐름:
  1. 리드 조준점과 기수가 **A = `FireStartAngle`(6°)** 이내 → 발포 시작(시각 효과, 모든 클라이언트가 로컬 판단 → 트래픽 0)
  2. **B = `EffectiveAngle`(3°)** 이내에 **N = `DwellTime`(0.5초)** 연속 머물면 데미지 시작. 한 번이라도 벗어나면 리셋 — 이 N초가 플레이어에게 회피할 틈을 주는 경고 구간이다
  3. 데미지 1회분(`DamagePerTick` 4)은 고정, **주기가 거리에 비례**: 코앞 `MinDamageInterval`(0.1초) ↔ 최대 사거리 `MaxDamageInterval`(0.5초) 선형 보간 → 가까울수록 빠르게 깎인다
  4. 연사 휴식(`BurstCooldown`) 중엔 트레이서가 안 나가므로 데미지도 멈춘다(체류 시간은 유지). 지형에 가리면 무효
- 각도는 **리드 조준점 기준**으로 잰다 — 타겟의 현재 위치로 재면 트레이서는 타겟 뒤로 빗나가는데 데미지가 들어가는 화면이 나온다. 리드는 `|D + V·t| = s·t`의 정확한 해(쏜 기체 속도 상속 포함). 고정점 반복 근사는 측면 교차에서 조준점이 5~7m 어긋났다.
- AI는 기총 사거리(`MaxRange` 800m) 안에서 이 리드 조준점으로 기체를 돌린다. 미사일용 요격점(내 기체 속력 기준)을 향하면 훨씬 빠른 탄이 타겟 앞을 지나간다.
- 기본값 기준 SAV 전투기(체력 54) 격추 시간 — 사격 중 시간 / 연사 휴식 포함:

  | 거리 | 데미지 주기 | 초당 | 격추 |
  |---|---|---|---|
  | 100m | 0.15초 | 26.7 | 2.6초 / 약 4.3초 |
  | 200m | 0.20초 | 20.0 | 3.3초 / 약 5.5초 |
  | 400m | 0.30초 | 13.3 | 4.7초 / 약 7.8초 |
  | 800m | 0.50초 | 8.0 | 7.5초 / 약 12.5초 |

- 시각 파티클은 프리팹 빌더가 기총의 탄속·사거리·`Spread`(시각 전용)로 만든다(월드 시뮬레이션, Transform 기준 방출기 속도, 속도 상속 Initial).

**플레이어 미사일(`ACO_DFUNC_Missile`)** — SAV `DFUNC_AAM` + `SAV_AAMController` 대체. SaccEntity의 `Dial_Functions_L/R`에 넣는 다이얼 기능이고, 미사일 본체는 `ACO_Missile`을 그대로 쓴다.
- **표적**: `TargetLayers`(기본 29 적 항공기 + 30 적 지상)에 있는 씬 오브젝트를 빌드 시 `ACO_SceneBaker`가 `Targets`에 굽는다(SAV의 AAMTargets 규칙과 같고 자기 기체 안은 뺀다). SaccEntity의 `AAMTargetsLayer`와 무관하다. 0.1초마다 전체 후보를 보고 기준 방향에 가장 가까운 표적을 고르며, 지금 표적이 아직 `LockAngle` 안이면 유지한다(SAV는 프레임당 1개씩 돌아 표적이 많으면 락온이 느리다). `LockTime` 동안 각도 안에 두면 락온. 지형(`ObstacleLayers`)에 0.25초 넘게 가리면 놓는다.
- **장전(에이스컴뱃 방식)**: 슬롯 `SlotCount`개. 장전된 슬롯마다 한 발씩 쏠 수 있고(트리거 한 번에 한 발), 쏜 슬롯은 예비탄이 있으면 `SlotReloadTime` 뒤 다시 장전된다. 예비탄이 없으면 그 슬롯은 빈다. 표시 잔탄 = 예비탄 + 장전(중)인 탄. 슬롯은 번갈아 쓴다(좌우 파일런, `LaunchPoints[slot % 길이]`). 락온 없이 쏘면 직진(`AllowUnguidedFire`). 보급 지점은 한 틱에 총 탄수의 10%씩 채운다.
- **성장 요소**: 피해·최고속도·가속·선회·유도 방식·항법 상수·근접 신관·락온 거리/각도/시간·슬롯 수·장전 시간·총 탄수가 모두 public 필드다. 외부 스크립트가 바꾸면 다음 발사부터 적용(슬롯 수·총 탄수는 `ResetAmmo()`). 비행 성능은 발사 이벤트(`NetLaunch`, 파라미터 8개)에 실어 보내므로 다른 클라이언트도 같은 궤적을 그린다. 피해는 명중을 판정하는 쏜 사람의 값만 쓴다.
- **명중 판정은 쏜 사람**(`ACO_Missile.ShooterJudgesHit`) — SAV와 같다. 격추 점수·작전 기록이 `SaccTarget.LastHitByPlayer`(=데미지를 보낸 사람)로 매겨지기 때문. NPC 미사일은 지금처럼 피격자가 판정한다.
- `ACO_Missile`은 발사하는 쪽이 `EnableWeapon` 전에 `LaunchTarget`·`LaunchMissileType`·`LaunchInheritSpeed`·`PoolParent`·`ShooterJudgesHit`·`IsShooter`를 넣는다(특정 런처 타입에 묶이지 않는다).
- **HUD 슬롯 막대**: `SlotBarTemplate`(꺼 둔 원본) 하나를 슬롯 수만큼 복제해 `SlotBarSpacing` 간격으로 늘어놓는다(`ResetAmmo`마다 다시 만들므로 슬롯 수 강화에도 맞는다). 자식 `Fill`의 X 스케일 = 장전 진행도(빈 슬롯 0, 장전 완료 1), 자식 `Ready`(선택)는 장전 완료 시 켜진다. `Fill`은 피벗이 왼쪽 끝이어야 왼쪽부터 찬다.
- **선택 시 표시** (`SelectedObjects`, `SlotBarsOnlyWhenSelected`): `SelectedObjects`는 이 무장을 선택했을 때만 켜지고 선택 해제·하차·특수무장 교체 시 꺼진다(시작 시 꺼 둔다, 조종사 화면 전용). `SlotBarsOnlyWhenSelected`(기본 켬)면 슬롯 장전 막대도 선택했을 때만 보인다(끄면 예전처럼 장착 중이면 늘 보임). 특수무장 슬롯은 선택을 장착된 모듈에 넘기므로 모듈마다 설정한다.
- 외부 조회: `IsLocked()`, `GetLockProgress()`, `GetAmmo()`, `GetSlotProgress(i)`, 슬롯별 `GetLockSlotCount()/GetLockObject(k)/IsLockedAt(k)/GetLockProgressAt(k)`.
- **교체 도구** (`ACO_PlayerMissileSetup`, **기체 셋업** 1단계 — `ACO → Tools → 기체 셋업 (한 번에)` / `ACO/Player Vehicle/Set Up Selected Vehicles`): 선택한 SAV 기체의 DFUNC_AAM 옆에 ACO_DFUNC_Missile을 붙이고 참조(SAVControl·HUDControl·조준 기준·소리·표적 표시·잔탄 텍스트·애니메이터·락온 각도/시간/거리)를 옮긴다. 발사 지점은 기존 것 + 기체 좌우 대칭 위치(`AAMLaunchPoint_Mirror`). SaccEntity 다이얼 배열의 DFUNC_AAM 자리를 바꾸고 DFUNC_AAM은 끈다(지우지 않음). 씬 인스턴스만 고친다(SAV 프리팹 에셋은 그대로).
- **HUD 막대 생성**: 잔탄 텍스트(SF-2: `HUDController_static/bigstuff/HudCanvas/AAMs`, 캔버스 단위 약 271×98, 아래로 AGM·폭탄·로켓이 약 73 간격) 오른쪽에 `ACO_MissileSlotBars`를 만든다. 막대 170×14, 간격 8, 같은 캔버스·같은 HUDText 머티리얼·같은 색(가산 블렌딩이라 알파 = 밝기: 배경 0.18, 장전 중 0.5, 완료 1). HUDText 셰이더는 텍스처 없는 Image도 색 그대로 그린다. ⚠ HUDText는 한 번 그린 픽셀의 스텐실을 지운다(Ref 1, Comp Equal, Op Zero — 가산 HUD가 겹쳐 과하게 밝아지지 않게). 그래서 겹친 자리엔 **먼저 그린 것만** 남으므로 형제 순서를 밝은 것부터 `Ready → Fill → Back`으로 둔다(배경이 먼저면 Fill/Ready가 전혀 안 보인다 — 실제로 겪음). 런타임도 원본의 순서를 이렇게 다시 맞춘다. 다시 만들기: `ACO/Player Vehicle/Rebuild HUD Slot Bars on Selected Vehicles`.

**다중 유도 미사일** (`ACO_DFUNC_Missile.MaxLockTargets` ≥ 2, 4AAM 류): 락온 상태가 칸 배열(`MaxLockTargets`개)이다. 칸마다 잡은 표적이 각도 안이면 유지하고, 빈 칸은 아직 안 잡은 표적 중 기준 방향에 가장 가까운 것으로 채워 칸마다 따로 락온 시간을 잰다. 트리거 한 번에 일제 발사한다: `OneMissilePerTarget`(기본 켬)이면 락온한 표적마다 한 발씩(표적 2개면 2발, 나머지 슬롯은 남는다), 끄면 장전된 슬롯을 모두 쏴 표적들에 차례로 나눠 준다(표적이 1개면 전부 그 표적에). 장전은 일반 미사일과 같은 슬롯 방식(쏜 슬롯만 `SlotReloadTime` 뒤 다시 장전). 칸이 1이면 일반 미사일 — 단, 탐색 원 가운데(기준 방향)에 확실히 더 가까운 표적이 생기면 그쪽으로 옮겨 잡는다(`CenterSwitchMargin` 1.5° 또는 지금 표적 각도의 25% 중 큰 만큼 더 가까울 때, 0.1초마다 확인, 락온 시간은 새로 잰다 — 두 표적 사이에서 깜빡이지 않게. 0이면 예전처럼 각도 밖으로 나갈 때까지 유지). 다중 락온은 그대로(잡은 칸 유지). 주 표적 = 처음으로 채워진 칸(SAV 표적 표시·단일 조회용) — 칸을 옮기지 않아 마커 연출이 끊기지 않는다. 일제 발사는 한 프레임에 슬롯 수만큼 `NetLaunch`를 보내므로 `[NetworkCallable(20)]`. 표적 마커는 칸마다 깜빡임·이름표·마름모(풀 `LockDiamonds`, `MAX_LOCKS` 8)를 따로 그린다.

**키보드 단축키**: SAV는 데스크톱 키를 `SAV_KeyboardControls`(`Lfunc1~10`/`Rfunc1~10` = 기능 ↔ 키)로 연결한다. 기능을 바꿔 끼우면 키가 꺼진 옛 기능을 가리키므로 Bake(`ACO_PlayerMissileSetup.FixKeyboardBindings`, 셋업 메뉴들도 Bake를 부른다)가 옮긴다 — DFUNC_AAM → 같은 오브젝트의 ACO_DFUNC_Missile, 특수무장 슬롯 모듈(SAV 폭탄/로켓)이나 특수무장 자리에서 빠져 꺼진 옛 기능 → 특수무장 슬롯. 다이얼에 있는 기능·켜져 있는 키보드 전용 기능은 건드리지 않는다. 셋업 검사가 남은 옛 키를 경고한다.

**특수무장 슬롯 / 격납고** (`ACO_DFUNC_Special`, `ACO_Loadout`, `ACO_HangarButton`, 프리팹 `ACO_Hangar`)
- 슬롯: SaccEntity 다이얼 한 칸(오른쪽 다이얼 Element 2, 데스크톱 키 숫자 3)에 고정으로 두는 다이얼 기능. 실제 무장은 자식의 모듈(`Modules`, 지금은 ACO_DFUNC_Missile)이고 `ModuleIds[i]`가 무장 ID다. 다이얼 배열은 건드리지 않고, SaccEntity가 슬롯에 보내는 이벤트(선택/탑승/폭발/보급…)를 장착된 모듈에 넘긴다. 모듈은 다이얼 배열에 없으므로 `EntityControl`/`LeftDial`/`DialPosition` 주입과 `SFEXT_L_EntityStart`도 슬롯이 대신 한다. 탄약 초기화(폭발·리스폰)는 모든 모듈에 보낸다(바꿔 끼웠을 때 가득 차 있게).
- 장착(플레이어별): 조종석에 앉으면(`SFEXT_O_PilotEnter`) 격납고에서 고른 무장 ID로 모듈을 골라 내 화면은 바로 바꾸고 다른 클라이언트에 `NetEquip`으로 알린다. 늦게 들어온 플레이어에게는 조종사가 다시 보낸다. 바꿀 때는 지금 상태(탑승/조종/선택)를 옛 모듈에서 내리고 새 모듈에 다시 올린다. 내린 모듈은 `SetEquipped(false)` — 입력·락온·소리·HUD 막대를 쉬고 잔탄 텍스트를 쓰지 않는다(모듈들이 텍스트를 함께 쓴다). 모듈별 표시 오브젝트 — 기체 외형(`ModuleVisuals`), HUD 탄종(`ModuleHudLabels`), MFD 탄종(`ModuleMfdLabels`), 다이얼 아이콘(`ModuleDialIcons`) — 은 장착된 모듈 것만 켜고 나머지는 끈다(시작할 때 모두 끄고 장착된 것만 켠다 — 씬에 켜 둔 채여도 된다). 장착된 무장이 없으면 `EmptyObjects`(빈 파일런, "NO WPN" 등)만 켠다. 인스펙터(`ACO_DFUNC_SpecialEditor`)는 모듈마다 한 칸(번호·무장 ID·모듈 이름 아래 네 오브젝트)으로 보여 주고, 배열 길이를 모듈 수에 맞춘다. 여러 오브젝트는 빈 부모로 묶어 부모를 넣는다. 카탈로그가 모듈을 넣고 뺄 때 네 배열을 같은 칸으로 맞춘다.
- 격납고(로컬 전용): 무장 목록 `SpecialIds/Names/Descriptions`(같은 순서), 버튼이 목록 번호로 고르고 고른 무장의 이름·설명을 패널에 띄운다. 고른 값은 이 클라이언트에만 있다. 무장을 더하면 목록 기본값을 늘리고 격납고 프리팹을 다시 만든다. Bake가 기체의 슬롯을 씬의 첫 격납고에 연결한다.
- SAV 무장 모듈: 폭탄(UGB)·로켓(RKT)은 SAV `DFUNC_Bomb`을 그대로 모듈로 쓴다(SF-2의 로켓도 DFUNC_Bomb을 로켓 설정으로 쓴다 — 오브젝트 이름으로 가른다). (예전 방식 — 이 도구는 없앴다. 기체 셋업이 같은 ID의 SAV 모듈을 찾으면 ACO 모듈로 바꾼다.) SAV 기능은 탑승자 수를 세므로(PilotEnter/Exit 짝) 슬롯이 시작할 때 억지로 끄지 않고, 장착/해제 신호(`_ACO_Equip`)도 ACO 모듈에만 보낸다(`GetUdonTypeName`으로 가른다). 탄약 초기화를 모든 모듈에 보낼 때 장착된 모듈을 마지막에 보낸다(잔탄 텍스트를 함께 쓰므로 장착된 값이 남게). SAV 무장엔 우리 슬롯 장전·강화 필드·장전 막대가 없고 보급 때만 채워진다 — 에이스컴뱃식 낙하 지점 표시나 유도 폭탄이 필요하면 ACO 모듈로 따로 만든다.
- **폭발 범위 표시** (`ACO_Missile`·`ACO_Ordnance`의 `SplashVisual`): 터질 때 이 오브젝트(반투명 구 메시 등 — ExplosionObject 안에 두면 함께 켜지고 꺼진다)의 크기를 범위 피해 반경(강화 반영)에 맞춘다 — 스케일 = 반경 / `SplashVisualRadius`(스케일 1일 때 반지름, Unity 기본 구 0.5) / 부모 크기. `SplashVisualGrowTime`(0.25초) 동안 5%에서 반경까지 커진다(0이면 바로). 범위 피해가 없으면(반경 0) 건드리지 않는다. 반경은 발사 이벤트에 실어 보낸다(쏜 사람의 강화 반영 값 — 모든 화면에서 같은 크기): `NetLaunch(target, slot, maxSpeed, acceleration, turnRate, proximity, splash)` — 유도 방식·비례항법 상수는 강화로 바뀌지 않아 빼고 받는 쪽 무장 값을 쓴다. `NetLaunchOrdnance(slot, maxSpeed, acceleration, splash)`. 미사일의 범위 피해는 쏜 사람 화면에만(`SplashRadius`), 표시는 모든 화면(`VisualSplashRadius`). 폭탄·로켓은 모든 화면에 반경을 넣지만 범위 피해는 쏜 사람만(`IsShooter`).
- **ACO 폭탄/로켓** (`ACO_Ordnance`, 프리팹 `ACO_Bomb`/`ACO_Rocket`, 모듈 UGB/RKT): 발사는 ACO_DFUNC_Missile이 그대로 한다(슬롯 장전·강화·장전 막대) — 탄체가 ACO_Ordnance면 모기체 **속도 벡터**를 이어받고(`LaunchVelocity`) 비행 성능·범위 피해를 넣는다. 락온은 안 한다(`TargetLayers` 0, `AllowUnguidedFire`). `HoldToFire`면 누르고 있는 동안 `FireInterval`마다 연사. 탄체는 매 프레임 이동 구간 Linecast(`HitLayers` = Default·Water·Environment·Walkthrough)로 지형/유닛에 닿으면 터지고(`ArmTime` 동안은 충돌 안 함, 내 기체 콜라이더는 무시), `SplashRadius` 안의 SaccTarget마다 한 번씩 피해 = `Damage` × (1 → `MinSplashFraction`, 콜라이더 경계까지 거리에 선형). 호위 대상(ACO_EscortUnit)은 피해를 받지 않는다. 피해는 쏜 사람만(격추 점수). SAV 폭탄은 범위 피해를 리지드바디가 있는 대상에만 줘서(`attachedRigidbody`) NPC 지상 유닛엔 직격만 들어갔다 — 그래서 따로 만들었다. 기본값: UGB 슬롯 2 / 24발 / 4초, 0.3초 간격 투하, 중심 150·반경 35m. RKT 슬롯 8 / 72발 / 3초, 0.08초 연사, 450m/s, 중심 45·반경 12m. 모듈은 무장 카탈로그(6-22)의 UGB/RKT 정의로 기체 셋업이 넣는다 — 발사 지점·발사음·잔탄 텍스트는 SAV 폭탄/로켓(DFUNC_Bomb)에서 가져오고 그 SAV 기능은 빼서 끈다(앞서 SAV 기능을 UGB/RKT 모듈로 넣었으면 바꿔 끼운다). 장전 막대 묶음 이름은 모듈마다 다르다(`ACO_MissileSlotBars_Module_UGB` 등).
  - **발사 동기화 (SAV 방식)**: 폭탄/로켓은 전용 이벤트 `NetLaunchOrdnance(슬롯, 최고 속력, 가속)` 9바이트만 보낸다. 받은 쪽은 자기 화면의 기체 발사 지점과 `SaccAirVehicle.CurrentVel`(다른 클라이언트에선 SAV_SyncScript가 채우는 동기화 속도)에서 쏜다 — SAV 폭탄과 같다. 이벤트가 오는 동안 기체가 앞으로 간 만큼(폭탄 ~20m, 로켓 수십 m) 다른 사람 화면의 궤적이 어긋나지만 연출만이고, 피해는 쏜 사람 화면 기준이라 판정엔 영향이 없다(쏜 사람의 위치·속도·시각을 보내 맞추는 방법은 대역폭 대비 이득이 작아 쓰지 않기로 했다). 로켓 연사가 초당 10발을 넘으므로 `[NetworkCallable(60)]`. (6-41부터 유도 폭탄·로켓을 위해 표적 번호·선회율·시커 범위가 더해져 `NetLaunchOrdnance(슬롯, 최고 속력, 가속, 반경, 표적, 선회율, 시커)` 7칸 — 무유도는 표적 없음.)
  - **CCIP**(폭탄 낙하 지점, `CcipReticle`): 추진 없는 탄체를 고르면 `CcipInterval`(0.05초)마다 다음 발사 슬롯의 발사 지점에서 기체 속도로 폭탄과 같은 식(중력 → 공기 저항 → 이동)을 굴려 지형/물에 닿는 점을 찾는다(처음 3초는 0.1초, 그 뒤 0.25초 스텝, 최대 `CcipMaxTime` 40초, 유닛 히트박스 17은 빼고 지형만). 표시는 표적 마커와 같은 방식(머리에서 그 방향으로 30m, 고정 화면 크기 `CcipAngle` 3°, ACO/MarkerOverlay, `PostLateUpdate`). 표시 오브젝트(원 테두리 + 가운데 점)는 폭탄 모듈을 만들 때 모듈 아래에 생긴다(`ACO_HUDBuilder.CreateCcipReticle`). UI 레이어 5라서 관전 카메라에 찍히지 않는다.
  - **예측 = 실제(정확히 같은 궤적)**: 폭탄·로켓(`ACO_Ordnance`)은 프레임 속도와 상관없이 고정 간격 `FLIGHT_STEP`(0.02초)으로 계산한다(추진 → 중력 → 공기 저항 → 이동, 화면에는 남은 시간만큼 속도로 앞으로 그려 90fps에서도 매끄럽게). CCIP는 같은 점화식 v(n+1) = a·(v(n) + G), x(n+1) = x(n) + h·v(n+1)의 닫힌 꼴로 n번째 위치를 바로 구해 표본점(처음 3초 0.1초, 그 뒤 0.24초 간격) 사이를 선으로 검사한다 — 예전엔 예측만 0.1/0.25초 간격으로 따로 적분해 고도 따라 탄착점이 20~30m 짧게 찍혔다. `Drag` 0이면 저항 없는 식(차이는 게임 감각뿐 — 비용·정확도는 같다).
  - 범위 피해는 지형을 무시한다(산·기둥 뒤 유닛도 반경 안이면 피해).
- 패널 UI: 작전 콘솔·격납고 모두 월드 공간 Canvas(Default 레이어, 1단위 = 1mm, `CanvasScaler`+`GraphicRaycaster`+`VRCUiShape` — VRChat SDK가 만드는 UI와 같다) + UI 버튼. 버튼의 `onClick` → 버튼 오브젝트의 U# 스크립트에 `SendCustomEvent("Click")`(VRChat UI 이벤트 허용 목록). 콜라이더가 있으면 Interact로도 눌린다.
- 설치: **기체 셋업** 4~5단계 — 오른쪽 다이얼 Element 2 자리에 빈 슬롯을 넣고 그 기능은 끈 뒤, 무장 카탈로그(6-22)의 모든 정의(4AAM·UGB·RKT 포함)를 모듈로 복제해 넣는다(소리·HUD·발사 지점·미사일은 일반 미사일에서, 잔탄 텍스트는 바꿔 낀 기능의 것(SF-2: `HudCanvas/Bombs`)을 모듈들이 같이 쓰고 그 옆에 모듈마다 장전 막대). 데스크톱 키는 숫자 3으로 연결한다(SAV_KeyboardControls — 슬롯을 가리키는 칸이 있으면 그 키를, 없으면 빈 칸에 넣고, 같은 키를 쓰던 다른 칸은 비운다).
- 4AAM 기본값: 공중 표적(29)만, 4칸 동시 락온, 표적당 한 발, 슬롯 4 / 총 16발, 쏜 슬롯마다 12초 뒤 재장전, 락온 3.5km·25°·1.2초, 비례항법, 락온 없이는 발사 안 함.

### 4.4 데미지 판정 · 격추 · 부활 ✅

**누가 명중을 판정하는가**

| 무기 | 판정자 |
|---|---|
| `ACO_Missile` (NPC가 쏨) | **피격 대상의 체력 소유자**(NPC → 그 SaccTarget의 오너, 플레이어 → 그 플레이어 자신). 비행 중 오너십이 바뀔 수 있어 명중 순간에 확인한다 |
| `ACO_NPCGun` (NPC가 쏨) | **타겟으로 지정된 기체의 오너만** 조준 체류 시간으로 계산 |
| SAV 미사일/총 (플레이어가 쏨) | SAV 규칙 그대로(쏜 쪽) |

자체 미사일을 만든 이유가 이것이다: 미사일은 위치를 동기화하지 않고 각자 재현하므로, 쏜 쪽이 판정하면 디싱크로 **"내 화면엔 안 맞았는데 데미지를 입는"** 일이 생긴다. 피격자가 자기 화면 기준으로 판정하면 "내가 본 것 = 내가 입는 데미지"가 항상 일치한다. 트레이드오프: 제3자 시점의 미세한 시각적 불일치는 허용. 판정 후 데미지 전파는 SaccTarget/SaccEntity의 기존 경로(로컬 적용 + 0.2초 묶음 전파)를 그대로 쓴다.

**격추**: SaccTarget → `ExplodeOther`의 AI/SAM에 `Explode()` → AI 정지 + `HideOnDeath`/`DisableCollidersOnDeath` 처리. 락온 마커 끄기와 폭발 연출은 SaccTarget의 애니메이터가 한다(2.4).

**부활**: 프리팹의 `SaccTarget.RespawnDelay = 0`(자동 부활 안 함 — SAV 문서가 안내하는 방식). 스폰/웨이브 매니저가 유닛의 **`Respawn()`** 하나만 호출하면 전역 전파 → 오너가 `SaccTarget.RespawnTarget()`으로 체력 복구(한 명만 해야 소유권 쟁탈이 없다) + 모든 클라이언트가 위치 리셋·표시 복구·AI 재개. SaccTarget엔 부활 통지 이벤트가 없어서 이 방식으로 폴링을 없앴다.

### 4.5 네트워킹

**구현됨 ✅ — 전투기 기동 동기화 (오차 기반 데드 레커닝)**
- 구조: 동기화는 `ACO_NPCFighterNet`이 맡는다(AI와 같은 오브젝트 — 소유권이 같아야 한다). AI와는 모드/웨이포인트/표적 조회·적용, 소유권 변경 통지, 상태 변경 표시(`MarkStateDirty`)로만 주고받는다. 매 프레임 호출은 AI의 Update가 한다(비행 계산 → 운동 측정 → 전송 순서를 고정하려고). 네트워크 인스펙터 값(전송 기준, 보정 시간, `DebugNetwork`)은 Net 컴포넌트에 있다.
- **교전 상대에게 소유권 넘기기** (`HandoffToEngagedPlayer`): 오너는 같은 플레이어와 `HandoffHoldTime`(2초) 이상 교전(추격/이탈)하면 그 조종사에게 NPC 소유권을 넘긴다(`Networking.SetOwner`). 그 플레이어 화면에서는 NPC가 직접 계산되어 튀지 않으므로 리드 사격·미사일 예측이 정확하다. 조종사 = 표적 엔티티가 `Occupied`일 때 그 엔티티의 오너(SAV는 탑승 시 기체 소유권을 가져간다). 빈 기체·호위 대상(NPC)은 넘기지 않는다. 소유권이 바뀐 뒤 `HandoffCooldown`(5초) 동안은 다시 넘기지 않는다. 표적은 놓침 거리 이탈·격추·우선 표적 등장 때만 바뀌므로 자주 넘어가지 않는다. 넘겨도 그대로 동작하는 이유: NPC 무기 명중은 피격자가 판정하고, 플레이어가 NPC를 맞힌 데미지는 SaccTarget이 Self+Others로 보내 오너가 사수여도 적용되며, CombatDirector는 오너가 여럿이어도 동작하게 짜여 있다. 루트에 있는 SaccTarget 체력 소유권도 함께 넘어간다. 플레이어가 나가면 VRChat이 소유권을 마스터에게 돌려준다.
- 오너만 AI와 비행을 계산한다. **원격은 AI를 재생하지 않는다** — 추격 중엔 클라이언트마다 보는 타겟 위치가 달라 재생 궤적이 금방 갈라지기 때문(이전 방식의 튐 원인).
- 동기화 필드(52바이트): 모드, 웨이포인트, 타겟 인덱스, 위치, **기수 방향**, 속력, 가속도, **기수 방향 각속도**, 서버 시각. **롤은 보내지 않는다.**
- 원격 예측 모델: "기수가 같은 각속도로 계속 돈다". 선회 중 월드 각속도는 거의 일정하므로 직선 외삽과 달리 **원호를 그대로** 따라간다. 오너는 `(f0×f1)/dt`로 기수 방향 각속도를 잰다.
- 롤: 원격이 예측 선회율에서 정상선회 뱅크각을 역산(`tan(bank) = 선회율·속력 / (TurnG·g)`)하고 `MaxRollRate`로 따라간다.
- 전송 조건: 오너가 원격과 **같은 예측(ghost)을 돌려 보고**, 실제와 `PositionErrorThreshold`(4m + 가장 가까운 다른 플레이어 거리 1km당 `ThresholdPerKm` 10m) 또는 `DirectionErrorThreshold`(5°) 이상 벌어질 때, 모드/타겟/웨이포인트가 바뀔 때, `HeartbeatInterval`(4초)마다. 최소 간격 `MinSendInterval`(0.3초). (6m/10°/0.5초에서는 기동 중 패킷마다 기수가 평균 12°씩 다시 맞춰져 튀어 보였다. 그때 전체 전송량은 초당 2.3회라 여유가 있다.)
- 먼 적(바뀜 6-134): 가장 가까운 다른 플레이어가 `FarDistance`(10km) 밖이면(혼자일 때도) 위치·방향 기준 ×`FarErrorScale` 3(54m → 162m, 5° → 15°), 하트비트 ×`FarHeartbeatScale` 2.5(10초), 최소 간격 ×`FarMinIntervalScale` 3(0.9초). 가까운 플레이어 확인은 1초마다 — 10km 안으로 들어오면 다음 확인에서 기준이 돌아오고 벌어진 오차는 바로 보낸다.
- 전송 경로: 상태는 **파라미터 네트워크 이벤트**(`NetState`, `[NetworkCallable]`)로 보낸다 — SAV_SyncScript가 위치를 보내는 방식과 같다. 동기화 변수로 보냈을 때는 Manual인데도 VRChat이 0.25초마다 다시 직렬화했고, 새 상태가 평균 1.5초 늦게 도착해(전송 구간 자체는 0.1초) 기체가 튀고 미사일이 빗나갔다. 풀에서 꺼낼 때 수십 초 전 직렬화 상태가 다시 넘어와 28km씩 튀는 문제도 있어서 AI의 동기화 변수는 없앴다. 늦게 들어온 플레이어에게는 들어올 때 이벤트를 한 번 보내고, 놓쳐도 4초 하트비트가 맞춘다. 상태 시각으로 순서를 가려 뒤바뀐 옛 상태는 버린다. 이벤트 파라미터는 8개까지라 모드·웨이포인트·표적(+1)을 int 하나에 묶는다.
- 혼잡 제어: `Networking.IsClogged` 동안 위 기준·간격을 최대 `MaxCongestionScale`(4)배까지 늘리고, 풀리면 천천히 되돌린다.
- 수신 시: 이미 적용한 것보다 옛 상태는 버린다(격추된 NPC는 마지막 상태가 반복 전달됨). 보낸 시각부터 흐른 시간(≤2초)을 1/30초 스텝으로 따라잡고, 화면과의 차이는 위치·방향 오프셋으로 들고 있다가 임계 감쇠 스프링(w = 2/`SmoothTime`, 0.5초면 약 1초에 90% 흡수)으로 없앤다. 받을 때 **위치만 잇고 보정 속도는 0에서 다시 시작**한다(바뀜(6-252): 보이던 속도를 이어 받고 보정 0.8초 — 받는 순간 꺾임이 기총 리드 표시를 튀게 했다). 지수 감쇠는 받는 순간 옆으로 미는 속도(오차/시간)가 갑자기 생겨 기동 중 '통통' 튀어 보였고, 받기 직전의 화면 속도까지 잇는 스프링(이전 시도)은 틀린 움직임이 다음 보정으로 넘어가 오차가 누적됐다. `HardSnapDistance`(200m) 초과는 즉시 이동.
- **실측 교훈 (2클라이언트 로컬 테스트, 18기)**: 롤까지 4° 기준으로 보던 1차 버전은 초당 약 50회를 보냈고(97%가 롤 때문), VRChat은 초당 약 22회만 전달했다 → 큐가 밀려 지연 0.35초→2.4초, 보정 오차 중앙값 142m, 순간이동 562회. **NPC 전체 전송량은 초당 20회보다 충분히 낮게** 유지해야 한다.
- 시뮬레이션(도그파이트 + 잔기동, 편도 250ms): 위 기본값에서 NPC당 약 1.0회/초, 원격 위치 오차 평균 12m / 95% 25m, 프레임 간 튐 최대 약 2m.
- 오너 쪽 잔떨림 제거: 타겟 속도를 위치 미분 대신 `SaccAirVehicle.CurrentVel`(SAV가 동기화·평활)이나 NPC 비행 컨트롤러 값에서 직접 받고(0.25초 평활), 분리 벡터도 검사 주기마다 계단식으로 바꾸지 않고 0.3초에 걸쳐 따라간다. 원격 플레이어 위치를 미분한 속도는 네트워크 보간 때문에 흔들려 리드 조준점(속도 × 최대 3초)과 NPC 기수를 떨게 했다.
- 3차 실측(2클라이언트, 18기): 전송 28회/초, 혼잡 없음, 지연 중앙값 0.12초, 순간이동은 첫 수신뿐. "통통 튐"의 주원인은 네트워크가 아니라 지면 근처의 상승/하강 반복이었다(5.1 지형 회피 참고). 4차 실측에서는 같은 전송량에도 전달량이 12.6회/초로 떨어져 지연 2~3초·순간이동이 재발했고 `IsClogged`는 한 번도 켜지지 않았다 → 세션마다 망 여유가 다르므로, 계속 문제면 **묶음 전송 + 보간** 방식(매니저 1개가 전 NPC를 0.5초마다 1패킷으로, 원격은 스냅샷 사이를 위치·속도 에르미트 보간; 시뮬레이션 오차 최대 0.3m, 대가는 원격 화면 0.6~1초 지연)으로 전환한다.
- `DebugNetwork`: 켜면 `[ACO_NET]` 로그(전송 이유·오차·혼잡도 / 수신 간격·지연·보정량 / 프레임 튐 / 외부 이동)를 남긴다. 로그 위치: `%LOCALAPPDATA%Low\VRChat\VRChat\output_log_*.txt`.
- 기총: 원격은 예측 자세로 발포를 판단하므로 피격자(타겟 오너)는 **자기 화면에 보이는 NPC 기수 방향대로** 맞는다.
- 오너가 바뀌면 화면에 보이던 자세에서 AI를 이어받는다(순찰이면 패턴 새로 선택). 부활 시 0.5초 뒤 한 번 더 보내 이벤트/패킷 순서 역전을 덮는다.
- 시간 기준은 `Networking.GetServerTimeInMilliseconds()`(int). `double` 동기화는 SAV에 선례가 없어 피했다. int 뺄셈이라 오버플로가 나도 짧은 구간 경과 시간은 정상이다.
- 타겟을 **인덱스로** 동기화한다 — `AAMTargets`는 빌드 때 베이크되어 모든 클라이언트가 같은 배열을 갖기 때문.
- SAM은 타겟 인덱스만 동기화하고, 포탑 각도는 각 클라이언트가 동기화된 타겟 위치로 로컬 계산한다.
- **발사**는 런처의 전역 이벤트 1회, **투사체는 위치 동기화하지 않는다.**

**설계만 있음 ⏳**
- **LOD**: 원거리 유닛의 AI 틱/동기화 빈도 낮추기, `behaviour.enabled = false`.
- **오너십 분산**: 접속 플레이어들에게 NPC 소유를 라운드로빈 배분, `OnPlayerLeft` 시 재분배. 현재는 기본 오너(마스터)가 전부 담당.
- **지상 유닛 스테이지 재배치**: 매니저의 `[UdonSynced] byte CurrentStage` 하나로 전 유닛을 로컬 재배치. ⚠ `SendCustomNetworkEvent`는 **늦게 들어온 플레이어에게 도달하지 않으므로** 위치는 이벤트가 아니라 synced 상태로 들고 있어야 한다.

---

## 5. NPC 전투기 ✅

### 5.1 비행 모델 (`ACO_NPCFlightController`)

- **뱅크-투-턴**: 방위 오차에 비례한 목표 뱅크각(`BankPerYawError` 2.5, 최대 `MaxBankAngle` 75°)으로 먼저 눕고, 선회는 **정상선회 공식** `선회율 = TurnG·9.81·tan(뱅크) / 속도`에서 나온다. 롤이 먼저 들어가고 기수가 따라 돌며, 빠를수록 선회 반경이 커진다. 수평 비행으로 돌아오면 목표 뱅크가 0이 되어 롤이 저절로 펴진다.
- **제어 축은 월드 기준으로 분리한다**: 방위 오차(지평선 위) → 뱅크 → 선회 / 상승각 오차 → **지평선 기준 축**으로 피치.
  - 이유: 기울어진 기체 좌표에서 피치 오차를 재면 옆의 타겟이 "위"로 잡혀 선회할 때마다 당긴 힘이 고도로 새고, 아래 타겟도 선회 중엔 위로 보여 내려가지 못한다(도그파이트에서 상승만 하던 원인).
  - 시뮬레이션: 선회 타겟 25초 추격 시 기존 +304m 상승·최근접 96m → 분리 후 고도 유지·최근접 3m.
- Unity 회전 부호(검증): 로컬 +Z = 왼쪽 롤, 월드 +Y = 우선회, 수평 우측 축 + = 기수 하강.
- **지형 회피**: `MinAltitude`(80m)는 절대 Y가 아니라 **아래 지형까지의 여유 고도**. `ProbeInterval`(0.15초)마다 아래 Raycast로 지형 높이를, 전방 SphereCast(속도 × `LookAheadTime` 3초, 반경 15m)로 산·구조물을 잰다. 하강 중엔 전방 캐스트를 **수평**으로 쏜다(기수 방향으로 쏘면 아래 평지가 장애물로 잡혀 상승/하강을 반복). 회피는 원하는 방향을 덮어쓰지 않고 **상승각에 연속 바닥을 건다**: `바닥 각 = asin(((MinAltitude - (여유고도 + 수직속도 x SinkLeadTime 0.8초)) / AltitudeSettleTime 2초) / 속도)`, 전방 장애물은 긴급도만큼 바닥 각을 `MaxAvoidClimbAngle` 쪽으로 보간(긴급도는 즉시 상승, 천천히 해제). ⚠ `max(바닥 각, MaxAvoidClimbAngle x 긴급도)`로 합치면 장애물이 없을 때 그 항이 0도라 바닥 각이 0도로 고정되어, 고도 5km에서도 수평 아래로 내려가지 못했다(진단 로그로 발견). 높을 땐 자유 하강, 최소 고도에 가까울수록 0도로 수렴해 바닥에 붙어 수평 비행한다. 예전 스위치식(80m 미만이면 25~55도 상승으로 덮어쓰기)은 낮은 타겟 추격 시 상승/하강을 반복해 "통통" 튀었다(시뮬레이션 32초 동안 전환 8회 → 0회). 아래에 아무것도 없으면 `GroundHeight`를 바닥으로 쓴다. 매 프레임 캐스트하지 않는 건 유닛 수만큼 비용이 늘기 때문. 저고도 급강하를 꺼리면 `LookAheadTime`을 1.5~2초로 줄인다.

### 5.2 상태머신 (`ACO_NPCFighterAI`)

| 모드 | 동작 | 전이 |
|---|---|---|
| **Patrol** | 웨이포인트 순회 → 대기 지점(`HoldPoint`) 선회 → 자유 기동 패턴(직진/좌·우선회/상승/하강/위브) 순으로 우선 | 타겟 탐지 → 자리가 있으면 Pursuit, 없으면 Wait |
| **Pursuit** | 요격점 조준(5.3) + 우회 슬롯(5.4)으로 추격, 기총 사거리 안에선 탄속 리드로 조준(4.3), 교전 조건이면 런처로 조준/발사 | 타겟이 앞에 있고 `BreakOffDistance`(350m) 이내 → Extend / `MaxEngageTime` 경과 + 대기자 있음 → Wait(교대) / 자기 방어 후 정원 초과 → Wait / 타겟 상실 → Patrol |
| **Extend** | 타겟 반대 방향으로 이탈, 고도는 `타겟 고도 + ExtendAltitudeAboveTarget`(300m)으로 수렴 | `ReEngageDistance`(1400m)까지 벌어지면 → Pursuit (`MaxExtendDuration` 15초는 안전장치). 이탈 중에도 공격 자리는 유지 |
| **Wait** | 공격 정원이 차서 타겟 중심 `WaitOrbitRadius`(2500m, `LoseTargetRange`의 80% 이하) 원을 `타겟 고도 + WaitAltitudeAboveTarget`(400m)에서 선회. 궤도에서 1.3배 넘게 벗어나면 최대 속도. 미사일/기총 사용 안 함 | 차례가 오면(재탐색 주기마다 확인) → Pursuit / 타겟이 `DefendDistance`(800m) 안 → 즉시 Pursuit(자기 방어) / 다른 타겟에 자리가 나면 갈아탐 |

- 이탈을 **시간이 아니라 거리로** 끝내는 이유: 시간 기반이면 지상 타겟 위에서 거리를 못 벌린 채 재진입해 선회만 반복한다.
- **타겟이 앞에 있을 때만** 이탈한다 — 뒤에 붙은 적을 두고 직진 이탈하면 그게 도망이다. 뒤에 있으면 선회전을 계속한다.
- 이탈 고도를 타겟 기준으로 둔 이유: 고정 상승각이면 이탈할 때마다 고도가 래칫처럼 쌓인다.
- 교전 조건: 거리 300~2000m, 기수와 타겟 사이 15° 이내. 조건 밖이면 `ReleaseAim()`으로 락온 감쇠.

### 5.2-1 공격 정원 (`ACO_CombatDirector`)

정원이 없으면 탐지 범위 안의 NPC가 전부 한 플레이어에게 몰린다(네트워크 테스트 로그: 원격 수신 상태의 91%가 추격 모드). 씬에 디렉터 1개를 두면:

- **정원**: 타겟당 동시 공격(Pursuit+Extend) `MaxAttackersPerTarget`(2)기. 나머지는 Wait로 선회.
- **대기 순서**: 먼저 기다린 NPC부터 투입(`GetWaitStartTime`). 순서 없이 "빈자리를 먼저 본 NPC"가 가져가게 하면 시뮬레이션에서 600초 동안 한 번도 공격 못 한 NPC가 생겼다.
- **교대**: `MaxEngageTime`(30초) 넘게 공격했고 **바로 투입 가능한** 대기자가 있으면 자리를 넘기고 `YieldCooldown`(10초) 동안 재신청하지 않는다. 쿨다운 중인 대기자는 "대기자"로 세지 않는다 — 세면 넘긴 자리를 아무도 못 받아 공격이 빈다.
- **자기 방어**: 대기 중 타겟이 `DefendDistance`(800m) 안이면 정원과 무관하게 교전. 위협이 지나가면 **가장 늦게 합류한** 공격자 한 명이 Wait로 돌아간다(모두가 동시에 빠지지 않게 합류 순서로 고름).
- **타겟 분산**: 타겟 선택 시 정원이 찬 타겟은 `FullTargetPenalty`(1500m)만큼 먼 것으로 본다. 대기 중에도 재탐색해 자리가 난 다른 타겟으로 갈아탄다.
- **동기화 없음**: 판단은 각 NPC 오너가 로컬로 하고, 근거(다른 NPC의 모드/타겟)는 이미 동기화된다. 대기 시작 시각·공격 시간처럼 동기화하지 않는 값은 **같은 오너의 NPC끼리만** 비교한다. 오너가 여럿이면 같은 순간 두 오너가 자리를 잡아 잠깐 정원+1이 될 수 있다.
- 설정은 모두 디렉터 인스펙터에서 일괄 조정한다: 정원·교대(`MaxAttackersPerTarget`, `MaxEngageTime`, `YieldCooldown`, `FullTargetPenalty`)와 대기 선회·자기 방어(`WaitOrbitRadius`, `WaitAltitudeAboveTarget`, `DefendDistance`). NPC별 차이는 `LoseTargetRange`에 따른 선회 반경 자동 축소뿐이다.
- 디렉터가 없으면(`Director` 비어 있음) 예전처럼 정원 없이 모두 공격한다.
- **시각화** (`ShowGizmos`, `ShowLabels`): 플레이 모드에서 씬 뷰에 NPC→타겟 선(빨강 추격 / 주황 이탈 / 하늘색 점선 대기), 타겟별 "공격 n/정원 · 대기 n" 라벨, 대기 선회 원, 자기 방어 구, NPC별 "추격 12s (교대까지 18s)" / "대기 #2 · 쿨다운 6s" 라벨을 그린다. 실제 로직은 Udon이 돌리므로 각 NPC의 UdonBehaviour 변수(`_mode`, `_target`, `_engageTimer` 등)를 이름으로 읽는다 — AI에서 이 필드 이름을 바꾸면 기즈모 스크립트의 상수도 바꿔야 한다. 편집 모드에선 디렉터를 선택하면 연결된 NPC로 점선을 그린다.
- 상태 전환 시뮬레이션(900초): 정원 초과 0%, 공격자 0명 구간 0%, 18기 vs 1명에서 NPC별 공격 시간 90~124초(공평 기대치 100초). 대기 중 위협이 잦은 경우 위협이 지난 뒤 정원 초과가 최장 약 10초 남는다(이탈 중인 공격자는 재진입 시 정리).

### 5.3 추격 조준 — 요격 해

`|D + V·t| = s·t`를 t에 대해 푼다(D = 타겟−나, V = 타겟 속도, s = 내 속력). 가장 이른 양의 해를 쓰고 `MaxLeadTime`(3초)으로 상한, 해가 없으면(따라잡을 수 없으면) 순수 추적.

- 이렇게 바꾼 이유: 이전의 `거리 / 내 속도`는 접근 속도를 무시해서, **정면 접근 시 플레이어가 더 빠르면 조준점이 NPC 뒤에 찍혀 반대로 선회**했다(검증: 플레이어 200 vs NPC 140, 2000m 정면 → 기존 lead 14.3초로 조준점이 NPC 뒤 857m).
- 타겟 속도는 위치 차분으로 추정하되, 0.2초 넘게 끊긴 샘플은 버린다(이탈 후 재추격 시 몇 초 전 위치로 계산해 수만 m/s가 나오던 문제).

### 5.4 편대 간격 — 우회 접근 슬롯 + 분리

같은 타겟을 같은 비행 모델로 순수 추격하면 전원이 같은 점으로 수렴해 겹친다. 두 장치를 쓴다.

**① 우회 접근 슬롯 (예방)**
- NPC마다 **슬롯 각도**(0~360°) 하나를 갖는다. 나→타겟 시선을 축으로 하는 원판 위의 방향이다: 0° = 시선의 오른쪽, 90° = 위, 180° = 왼쪽, 270° = 아래.
- 추격 조준점을 그 방향으로 `ApproachOffsetDistance`(600m)만큼 비킨다. 위아래 성분은 절반만 쓴다(아래로 크게 돌면 지형과 겹치므로).
- 비키는 정도는 거리에 따라 줄어든다: `가중치 = clamp01((거리 − ApproachConvergeDistance) / ApproachFadeRange)` — 2300m 이상이면 전부, 1500m에서 0. 즉 **멀리서는 각자 다른 방향으로 펼쳐져 들어오다가 사거리 안에서 타겟으로 모인다.** 결과적으로 여러 방향에서 동시에 들어오는 협공처럼 보인다.
- 비키는 방향이 매 프레임 "지금 시선" 기준으로 다시 계산되므로, NPC가 움직이면 기준축도 함께 돈다. 그래서 고정 좌표로 우회하는 게 아니라 **타겟을 중심으로 슬롯 방향의 사면(斜面)을 타고 들어가는** 궤적이 된다.
- 슬롯 각도는 `ApproachSlotAngle`(음수 = 자동). 자동이면 **배치 위치의 정수 해시**로 정한다: `(round(x)·73856093 ⊕ round(y)·19349663 ⊕ round(z)·83492791) & 0x7fffffff mod 360`.
  - 정수 해시를 쓰는 이유: 슬롯은 원격 클라이언트도 똑같이 계산해야 하는데(동기화하지 않음), 삼각함수 기반 해시는 클라이언트마다 부동소수점이 비트 단위로 달라 큰 수를 곱하면 각도가 완전히 달라질 수 있다. 반올림한 정수 연산은 모든 클라이언트에서 같다.
  - 배치 위치를 쓰는 이유: 씬에 미리 배치(풀링)하므로 모든 클라이언트에서 같고, 별도 설정 없이 NPC마다 다르다.
  - 한계: 같은 자리에 겹쳐 배치한 NPC는 슬롯도 같아진다 → `ApproachSlotAngle`을 직접 지정한다. 해시라 두 NPC의 각도가 우연히 가까울 수도 있는데, 그건 ②가 처리한다.

**② 분리 (안전망)**
- `SeparationRadius`(250m) 안의 다른 NPC마다 `멀어지는 방향 × (1 − 거리/반경)`을 더해, `SeparationWeight`(1.5)를 곱해 목표 방향에 섞는다. 가까울수록 강하다. 모든 모드에서 동작한다.
- `NeighborCheckInterval`(0.2초)마다 계산해 캐시한다.

- 둘 다 위치만으로 계산하는 결정론적 로직이라 **추가 동기화가 없다.**
- **공중 충돌 방지**: 플레이어 기체와 NPC 전투기는 서로 통과한다(충돌 데미지로 한 번에 추락하지 않게). 레이어·충돌 매트릭스는 건드리지 않고 `Physics.IgnoreCollision`으로 콜라이더 쌍만 끈다 — 기총(파티클 충돌)·미사일(근접신관)·범위 피해·지형/항모 충돌·NPC끼리·플레이어끼리는 그대로. 충돌 데미지는 기체 오너(조종사) 화면에서만 계산하므로(SAV는 `!IsOwner`면 무시, NPC는 SaccTarget이라 충돌 데미지 없음) **각 클라이언트는 자기가 조종 중인 기체만** 건다. Bake가 양쪽의 충돌 콜라이더(트리거·WheelCollider 제외)를 굽는다: NPC `BodyColliders`/`PlayerVehicles`, 플레이어 기체 확장(`ACO_VehicleUpgrades`) `BodyColliders`/`NPCFighters`. 거는 때: 탑승할 때 내 기체 × NPC 전부(2프레임 뒤부터 NPC 한 대씩 프레임마다 — SAV가 콜라이더 레이어를 바꾼 다음), NPC가 켜질 때(OnEnable)·부활할 때(바로 + 0.5초 뒤) 그 NPC × 내가 조종 중인 기체(`IsLocalPilot`, 조종 중이 아니면 안 함) — 무시 상태는 콜라이더가 꺼졌다 켜지면 풀릴 수 있어서. 비용은 거는 순간뿐(한 번에 내 기체 콜라이더 × NPC 한 대 콜라이더 — 보통 수십 회, Bake 로그에 나온다)이고 그 뒤 물리 비용은 없다. **다른 공중 유닛**(폭격기·수송기·아군 공격헬기 = 항로 비행 `ACO_EscortUnit` MOVE_AIR, 적 헬기 = `ACO_MobileUnit` KIND_HELICOPTER)도 같은 규칙: Bake가 유닛 루트에 `ACO_AirCollisionIgnore`를 붙이고(콜라이더·플레이어 기체를 채운다) 플레이어 기체 확장 `OtherAirUnits`에 넣는다 — 탑승할 때 전투기 다음에 한 대씩, 유닛이 켜질 때(OnEnable), 그리고 1초마다 내 기체가 2.5km 안이면 다시(이 유닛들은 격파·부활 때 콜라이더를 껐다 켜 무시 상태가 풀릴 수 있다 — 가까운 몇 대만이라 가볍다).
- 주변 NPC 목록(`Neighbors`)은 **빌드 시 `ACO_SceneBaker`가 베이크**한다(SAV의 `IVRCSDKBuildRequestedCallback`, SAV 다음 순서 11, 비활성 풀 포함) — 런타임 탐색 비용 0.
- 시뮬레이션(3기가 40~60m 간격으로 뭉쳐 출발, 선회 타겟 30초 추격): 미적용 최소 간격 6m·100m 이내 체류 100% → 적용 최소 88m·체류 1.4%.

### 5.5 프리팹 구성 (`NPC_Fighter`)

```
NPC_Fighter (레이어 17)   BoxCollider(히트박스), Animator(Target.controller),
                          SaccEntity(AAMTargetsLayer=25, Extension=[AI]),
                          SaccTarget(Health 100, RespawnDelay 0, ExplodeOther=[AI]),
                          ACO_NPCFlightController, ACO_NPCFighterAI, ACO_NPCFighterNet
├ Model (레이어 17)        비주얼 — AI.HideOnDeath
├ AAMTarget (레이어 29)    트리거 — 플레이어 락온 마커 (사망 시 애니메이터가 끔)
├ Effects                 폭발 연출 (사망 시 애니메이터가 켬)
├ MissileLauncher         ACO_MissileLauncher (열추적, LockTime 1.5초, 모기체 속도 상속)
│ └ LaunchPoint_L / _R
└ Gun (기수)               ACO_NPCGun
  └ Tracers               시각 전용 파티클(충돌 끔)
```

---

### 5.6 플레어 (`ACO_FlareDispenser`, `ACO_Missile`) — 에이스컴뱃식: 켜져 있으면 100% 회피 (NPC·플레이어 공통)

- **모듈화**: 플레어 규칙·연출은 **플레어 장치 `ACO_FlareDispenser`** 하나가 맡는다 — NPC 전투기·수송기·폭격기가 같은 부품을 루트에 붙인다(미사일은 표적 마커에서 `GetComponentInParent<ACO_FlareDispenser>`로 찾는다). NPC 전투기 AI는 `Flares`로 장치를 잇고 **등급별 값만 넣는다**: `ApplySkill`에서 `FlareChance` = `RookieFlareChance`/`VeteranFlareChance`/`AceFlareChance`, `ReactDistanceMultiplier` = 신병 0.7 / 베테랑 1 / 에이스 1.3, 부활 때 `ResetSalvos`. 수송기·폭격기는 고정 확률 0.5·간격 4초·12개 방출. 아래의 횟수·활성 시간·반응 거리·중력·연출(이미터 방식 포함) 필드는 모두 장치 쪽에 있다(예전에는 AI 안에 있었다). 예전 프리팹(장치 없음)은 셋업 검사가 알리고 [고치기]가 장치를 붙인다(이름에 flare가 들어간 파티클을 잇는다). 슈퍼에이스 기만체는 `AI.Flares.HasIncomingWithin`으로 접근 미사일을 본다.

- **접근 감지**: `ACO_Missile`이 발사될 때 표적이 NPC 전투기면(`GetComponentInParent<ACO_NPCFighterAI>`) 그 AI에 `RegisterIncoming`으로 등록하고, 표적을 놓치거나 터지거나 회수될 때 `UnregisterIncoming`으로 뺀다. 모든 클라이언트가 등록한다(소유권이 넘어가도 이어지게).
- **투하 판단(오너)**: 0.2초마다 등록된 미사일 중 아직 쫓고 있고(`IsTracking`) `FlareReactDistance`(1.5km, 신병 ×0.7·에이스 ×1.3) 안에 들어온 것에 대해 **미사일당 한 번** 숙련도별 확률(`RookieFlareChance` 0.1 / `VeteranFlareChance` 0.5 / `AceFlareChance` 0.9)을 굴린다. 성공하면 `NetFlare`를 모두에게 보내고 `FlareCooldown`(3초) 동안 다시 안 뿌린다. 출격당 `FlareSalvos`(6)회.
- **효과(100%)**: `NetFlare`(모든 클라이언트)가 `FlareActiveTime`(2.5초)를 시작한다. 그동안 이 NPC를 쫓는 미사일은(켜진 동안 새로 쏜 것 포함) 다음 추적 프레임에 표적을 놓치고(`_decoyed`) 플레어 지점을 직접 추적하다가 근접 신관 반경 안에 들어오면 피해 없이 터진다. 플레어가 꺼지면 그대로 직진한다. 플레어 지점 = 뿌린 자리 + 플레어 속도(기수 방향 기체 속력 × 0.8 − 25m/s) × t + ½·g·`FlareGravity`(0.35)·t² — 연출 파티클과 같은 값으로 맞췄다.
- 각 클라이언트가 같은 이벤트로 같은 시각에 켜므로 결과도 같다(확률은 오너가 한 번만 굴린다). 명중 판정은 쏜 사람 화면이라 그 화면의 결과가 기준이다.
- 연출: `FlareParticles`(프리팹 빌더가 꼬리 아래에 만든다 — 월드 시뮬레이션, 기체 속도 상속, 약한 중력)에서 `FlareParticleCount`(8)개를 한 번에 방출, `FlareSound`.
- 횟수는 모든 클라이언트가 같이 센다(`NetFlare`가 모두에게서 줄이고, `Init`·부활 때 채운다).
- **플레이어 기체(SAV 대응탄)도 같다**: NPC·SAM이 쏜 `ACO_Missile`은 표적 기체의 대응탄 수(미사일 `MissileType`에 맞는 `NumActiveChaff/Flares/OtherCM`)가 0보다 크면 100% 속는다. SAV `DFUNC_Flares`는 투하를 모두에게 보내고 각자 `FlareActiveTime`(4초) 동안 개수를 올려 두므로 어느 화면에서나 같은 시각에 켜진다. 끌려가는 지점은 속은 순간의 기체 위치에서 기체 속도 × 0.8로 날며 중력 × 0.5로 떨어지는 점(SAV 플레어는 리지드바디라 정확히 같진 않다 — 연출만), 대응탄 수가 0이 되면 직진. 예전 SAV식 확률 판정(`FlareEffect`)은 쓰지 않는다. 채프는 레이더 미사일(MissileType 0)만 속인다(SAV 규칙 그대로).
- **대응탄 종류 무시(기본)**: `ACO_Missile.AnyCountermeasure`(기본 켬) — 표적 기체가 채프/플레어/기타 중 무엇이든 켜면 속는다(에이스컴뱃식). SAV는 종류를 따로 세서 레이더 미사일(`MissileType` 0 — 빌더의 NPC 전투기·SAM 기본값)엔 채프만 통하므로, 플레어만 있는 기체(SF-2 `DFUNC_Flares.FlareType` 1)로는 NPC 미사일을 피할 수 없었다. 끄면 SAV처럼 종류가 맞아야 통한다.
- **플레어 연출 방식**(`ACO_FlareDispenser.FlareUseEmitter`, 연출만 — 미사일이 속는 시간은 `FlareActiveTime` 그대로): 끔 = 한 번에 `FlareParticleCount`개, 켬 = 파티클 시스템 Emission을 `FlareEmitDuration` 동안 켰다 끈다(양·간격은 파티클 시스템의 Rate/Bursts — 간격을 두고 뿌리려면 Bursts에 간격, 평소엔 꺼 둔다, 다시 뿌리면 끄는 시각이 늦춰진다).

## 6. SAM 포대 ✅

- 탐지: `AAMTargets` 순회 + `DetectRange`(4000m) + 레이더 콘(`RadarConeAngle`, 180이면 전방위) + 최소 고도(20m, 지면 클러터) + LOS. 기존 타겟은 `LoseTargetRange`(5000m)까지 유지해 락온 진행을 버리지 않는다.
- 교전: 조건을 만족하는 동안 런처에 `AimAt` → `IsLocked()`이면 발사, 이후 `PostFireDelay`(2초) 대기. 조건이 깨지면 `ReleaseAim`.
- 포탑: `TurretYaw`/`TurretPitch`를 각 클라이언트가 로컬 계산(추가 트래픽 0). 추적할 타겟이 없어지면 `ReturnToRestDelay`(2초) 뒤 회전 속도 한계를 지키며 시작 자세로 돌아간다(대공포도 같음). 부활 시엔 즉시 시작 자세.
- 프리팹 `NPC_SAM`: 루트(레이어 17, BoxCollider, Animator, SaccEntity, SaccTarget Health 200, ACO_SAMSite) + `Model` + `AAMTarget`(레이어 30) + `Effects` + `TurretYaw/TurretPitch/Rail/MissileLauncher`(레이더, 4발, LockTime 3초 — 회피 기회를 준다). 사망 시 `Model`과 포탑을 숨긴다.

### 6-1. 대공포 ✅ (`ACO_AAGunSite`)

- 구조는 SAM과 같다: `AAMTargets` 순회 탐지(`DetectRange` 2500m, `LoseTargetRange` 3000m, 최소 고도 20m, LOS), 타겟 인덱스만 동기화, 포탑은 각 클라이언트가 로컬 계산, `Explode`/`Respawn`.
- 사격은 **ACO_NPCGun 재사용**(4.3 체류 방식, 타겟 오너가 판정). 포대는 매 프레임 모든 클라이언트에서 `GunTick`을 부른다 — 피격자는 자기 화면에서 포신이 자신을 향할 때만 맞는다.
- **회피 설계**: 포탑은 `TrackingLag`(0.6초)만큼 늦게 따라가는 타겟 속도로 리드를 잡고(+ `AimError` 0.8° 흔들림), 기총의 명중 판정은 **현재** 속도로 잡은 리드와 비교한다. 직진/완만한 선회는 둘이 일치해 맞고, 급기동하면 어긋나 빗나간다. 포탑 회전 한계(`YawRate` 70°/s, `PitchRate` 50°/s) 때문에 근거리 고속 통과도 못 따라간다.
- 기총 값(빌더): 사거리 2000m, 탄속 1000m/s, 발포각 8°(넓게 — 피하는 중에도 계속 쏴서 위협이 보이게), 유효각 2.5°, 체류 0.6초, 연사 2.5초/휴식 1.5초, 데미지 3, 주기 0.15~0.6초.
- 시뮬레이션(40초, 250m/s, 체력 54):

  | 기동 | 데미지 | 발포 시간 |
  |---|---|---|
  | 직진 통과 | 54~66 (한 번 통과에 거의 격추) | 9~10초 |
  | 완만한 선회 6°/s | 51 | 10초 |
  | 근처에서 꾸준한 급선회 20°/s | 75 (머무르면 위험) | 25초 |
  | 지그재그 ±25°, 3초 주기 | 3 | 10초 |
  | 지그재그 ±40°, 2초 주기 | 0 | 10초 |

  `TrackingLag`를 줄이면 기동에 강해지고(어려워짐), 늘리면 피하기 쉬워진다. 지그재그도 맞게 하려면 기총의 `EffectiveAngle`을 키운다.
- 프리팹 `NPC_AAGun`: 루트(레이어 17, BoxCollider, Animator, SaccEntity, SaccTarget Health 120, ACO_AAGunSite) + `Model` + `AAMTarget`(레이어 30) + `Effects` + `TurretYaw/TurretPitch/Barrel/Gun(Tracers)`. 사망 시 `Model`과 포탑을 숨긴다.
- SAM/대공포 공통 격추 연출 필드: `HideOnDeath`(숨김), `ShowOnDeath`(켬 — 화재/잔해 등), `DisableCollidersOnDeath`. 빌더는 대공포 수치를 `GunSpec`으로 받아 함포/CIWS에도 같은 생성 코드를 쓴다(지상 대공포 값은 위 그대로).

### 6-3. 전투기 숙련도 ✅

- **등급별 외형**: `ACO_NPCFighterAI`의 `RookieVisuals`/`VeteranVisuals`/`AceVisuals`에 그 등급의 오브젝트(모델 통째로, 도색, 표식, 트레일)를 넣으면 그 등급의 것만 켜진다(`ApplyTierVisuals`, 모든 클라이언트 — 생성기가 등급을 동기화). 모델들은 `HideOnDeath`에 넣은 공통 부모 아래에 두는 걸 권하지만, 모델을 `HideOnDeath`에 직접 넣어도 부활 직후 등급 외형을 다시 적용하므로 다른 등급 모델이 같이 켜지지 않는다.
- 편대 단위로 신병(0)/베테랑(1)/에이스(2)를 정한다. 인스펙터에 맞춰 둔 전투기 값이 **베테랑(1.0)** 기준이고, 생성기의 단계별 배율 표 `[신병, 베테랑, 에이스]`를 곱한다(기본):

  | 항목 | 신병 | 베테랑 | 에이스 |
  |---|---|---|---|
  | `TurnG` (`TierTurnGMultiplier`) | 0.8 | 1.0 | 1.25 |
  | `MaxSpeed`/`CruiseSpeed` (`TierSpeedMultiplier`) | 0.9 | 1.0 | 1.1 |
  | 런처 `LockTime` (`TierLockTimeMultiplier`) | 1.4 | 1.0 | 0.6 |
  | 기총 `DwellTime` (`TierGunDwellMultiplier`) | 1.5 | 1.0 | 0.6 |
  | `MissileFireConeAngle` (`TierMissileConeMultiplier`) | 0.7 | 1.0 | 1.3 |
  | 최대 체력 (`TierHealthMultiplier` × AI `BaseHealth`) | 0.66 (99) | 1.0 (150) | 1.33 (199.5) |

- **체력 배율**: 전투기·공격기 `BaseHealth`(베테랑) 150 → 신병 99 / 베테랑 150 / 에이스 199.5. AI `BaseHealth`(비었으면 Bake가 SaccTarget 체력으로 채우고, 일반 전투기의 예전 기본 100은 150으로)에 배율을 곱해 `SaccTarget.FullHealth`에 넣는다. FullHealth는 동기화되지 않고 SaccTarget.Start가 시작 체력으로 덮으므로 숙련도 적용 2프레임 뒤 모든 클라이언트에서 넣고(체력 바 비율이 화면마다 같다), 부활 체력 채우기(오너, `RespawnTarget`)도 이 값을 쓴다. 공격기 포함, 슈퍼에이스는 배율 없이 `BaseHealth`.

- 미션 시작/일반 증원 확률은 생성기의 `VeteranChance`(0.35)/`AceChance`(0.05). 웨이브는 미션 관리자가 확률을 정한다(웨이브가 거듭될수록 상승).
- 단계는 전투기별로 동기화하고 **모든 클라이언트**에서 적용한다 — 비행/락온은 오너가, 기총 체류 시간은 피격자(타겟 오너)가 쓰기 때문. AI는 처음 적용할 때 인스펙터 값을 저장해 두고 배율을 곱하므로 여러 번 적용해도 누적되지 않는다. 스폰 전에 적용해야 순항 속도가 반영된다.
- `VeteranVisuals`/`AceVisuals`(AI 인스펙터): 해당 단계일 때만 켜는 오브젝트(전용 도색, 트레일 등).

### 6-8. 부위 파괴형 함선 ✅ (`ACO_Warship`, 프리팹 `NPC_Warship` 전함 / `NPC_Destroyer` 구축함)

| | 전함 `BB` (`HighValue` 켬) | 구축함 `DD` (`HighValue` 끔) |
|---|---|---|
| 풀 | 고가치 표적 — 타격 페이즈 목표 | 지상 유닛 — 일반 유닛 |
| 본체 | 120m, 체력 1000, 장갑 4(미사일 직격 25%), 1500점 | 80m, 체력 500, 장갑 2.5(직격 40%), 500점 |
| 부위 | VLS 2, 함포 1, CIWS 2 — 부위당 본체 12% | VLS 1, CIWS 1 — 부위당 본체 20% |
| 순항 | 반경 2.5km, 12m/s, 호위 간격 500m | 반경 1.5km, 14m/s, 호위 간격 350m |

- **구조**: 루트(SaccTarget + 선체/함교 BoxCollider + 락온 마커 + Animator) 아래 `Body`(모델 `Model`, 부위들, 격침 연출 `DeathEffects`). 부위는 `ACO_SAMSite`(VLS: 포탑 없음, 셀이 위를 보고 콜드런치 미사일 `ACO_Missile_VLS`) / `ACO_AAGunSite`(함포, CIWS)이고, 부위마다 자기 SaccTarget/SaccEntity/히트박스/락온 마커가 있어 **따로 락온·파괴**된다. SaccTarget 규칙("자식 콜라이더 금지")상 본체 콜라이더는 루트에, 부위 콜라이더는 각 부위 루트에.
- **본체 판정**: SAV 미사일 데미지 = `AAMDamage × FullHealth ÷ ArmorStrength`라 장갑이 미사일 몇 발에 가라앉을지를 정한다. 기총은 `NoDamageBelow`에 걸려 선체엔 안 들어간다(바뀜(6-256): 문턱 0 — 기총도 선체에 2.5씩 들어간다). **부위가 파괴될 때마다 본체가 최대 체력의 `PartHullDamage`를 잃는다** — 본체 오너가 SaccTarget 체력을 깎고 `SendNetworkUpdate`로 SAV 동기화 경로를 탄다. 부위는 "살아 있는 걸 본 뒤" 파괴됐을 때만 센다. 마지막 공격자는 모든 클라이언트에서 본체 기록(`LastHitByPlayer`)으로 옮겨 작전판이 격침자를 맞게 쓴다.
- **격침**: 함선은 그 자리에 멈추고(순항 중지), 남은 부위는 `Silence()`(교전 중지, 히트박스 끔, 모델 그대로 — 점수 없음, 마커에서 빠짐 `IsUnitSuppressed`). `HideOnDeath`/`ShowOnDeath`(연출용, 프리팹은 `Body/DeathEffects`)/`DisableCollidersOnDeath`. **가라앉는 연출은 본체 Animator의 격침 애니메이션**으로 한다 — `Body`를 움직일 것(루트는 스크립트가 순항시키므로 애니메이션으로 루트 위치를 건드리면 안 된다). SAM/대공포에도 `ShowOnDeath`가 있다.
- **순항**: 스폰 지점을 중심으로 반경 `CruiseRadius` 원을 `CruiseSpeed`로 돈다. 위치 = f(서버 시간)이라 **스폰 후 동기화 0**. 시작 각도와 도는 방향은 스폰 방위각에서(생성기가 함선엔 정수+0.5도 방위). `BobAngle`/`BobPeriod`로 약하게 흔들린다. 씬에 직접 둔 함선은 그 자리를 중심으로 바로 돈다.
- **편대(호위)**: 호위함의 배치 위치/회전은 기함과 **같은 값**(순항 중심/방위)이고, 편대 슬롯은 생성기 동기화 배열 `_groundLeader`(기함코드 × 16 + 슬롯)로 받는다. 호위함은 기함의 반경/속도로 같은 궤도를 계산하고 슬롯(기함 `EscortSpacing` 기준: 좌후·우후·정후·정전·…)만큼 떨어져 간다 — 결정적이라 추가 동기화가 없고, 기함이 격침돼도 호위함은 같은 궤도를 계속 돈다.
- **스폰**:
  - 전함: 타격 페이즈 후보로 뽑히면 바다(순항 원 + 편대 폭 `EscortSpacing × 2` + `SeaClearance`)에 놓고 **호위 구축함 `EscortCount`(2)척**을 붙인다. 근처에 바다가 없으면 그 함선은 건너뛰고 다음 후보(육상 표적).
  - 구축함: 미션 시작(전체 배치) 때 **함대 `BackgroundShipGroups`(2)개**를 공역 아무 곳 바다에 — 함대 = 기함 1 + 호위 0~2(`ShipGroupSizeMin~Max` 1~3척). 지상 그룹/방공 링/페이즈 지상 목표/증원 웨이브에는 함선을 쓰지 않는다.
  - 함대 후보 = 쓰지 않던 함선 → 파괴된 함선. 살아 있는 함선은 건드리지 않는다. 권장 풀: 구축함 = 배경 함대 최대 6 + 전함 호위 2 × 전함 수.
- **바다 판정**(생성기 "해상 배치"): 해수면 `SeaLevel`, 지면 Raycast가 `SeaLevel − MinSeaDepth`보다 깊거나 `SeaSurfaceLayers`(물 콜라이더)에 맞거나 아무것도 안 맞으면(`NoHitIsSea`) 바다. 순항 원 위 `SeaCheckPoints`(12)점도 전부 바다·안전지대 밖이어야 한다.
- **육상 판정**: 지면이 맞아도 `SeaLevel + LandMinAboveSea`(1m)보다 낮거나 물 콜라이더에 먼저 맞으면 육상 유닛을 놓지 않는다(`RejectBelowSeaLevel`, 기본 켬). 육각 지형은 해안 칸 경사면(스커트)이 바닷속까지 내려가 완만한 지면으로 찍히므로 꼭 필요하다. 전차 순찰로/매복 줄(`PathClear`)도 150m마다 같은 검사를 한다.
- **부위 카테고리**: 생성기 `CAT_PART`(3) — 전함 부위(소속 = 고가치 표적)와 구축함 부위(소속 = 지상 유닛) 모두. 배치/배치 번호는 소속 함선, 생사는 부위 SaccTarget(`PartOwner/PartOwnerCategory`). 관리자는 부위 격추를 지상 격추로 센다(VLS 300, 함포 250, CIWS 150 × 페이즈 배율). 마커/작전판에 `VLS`, `GUN`, `CIWS`로 따로 나온다. 구축함 본체는 지상 유닛이라 교착 판단(적 전력)에도 들어간다. 순항하는 함선은 전투기 엄호 임무 대상에서 뺀다(배치 위치 ≠ 실제 위치).
- 부위용 진입점(SAM/대공포 공통): `AttachedSpawn()`(부모가 `MissionRevive`를 넣고 부른다 — 위치는 안 건드림), `Silence()`. 원거리 잠재우기(2.9)는 부위에 그대로 적용된다.

### 6-9. 호위 ✅ (`ACO_EscortUnit`, 프리팹 `NPC_Transport`, 페이즈 ESCORT)

- **호위 대상**(`ACO_EscortUnit`): 미션 생성기가 정한 항로(경유점 `EscortRoutePoints` 2~6개)를 **서버 시간으로** 따라간다 — 위치 = f(항로, 출발 시각, 경과 시간 × `Speed`)라 출발 후 동기화가 없고 늦게 들어와도 같은 곳에 있다. 경유점 사이는 Catmull-Rom 곡선(구간별 길이를 미리 재서 일정한 속도), 공중이면 선회율에 비례해 뱅크(`BankPerTurnRate`, 최대 `MaxBank`). 도착 판정도 시간 함수라 모든 클라이언트가 같은 순간에 도착한다. 체력은 같은 오브젝트의 SaccTarget.
- **확장(이동 방식 `MoveMode`)**: 0 공중(항로 고도 그대로) / 1 해상(해수면, 흔들림) / 2 지상(0.2초마다 지면 Raycast를 따라감). 생성기는 이동 방식에 맞는 항로를 만든다 — 공중 = 지형 + `EscortTerrainClearance` 이상의 `EscortAltitude`, 해상 = 경유점과 그 사이가 모두 바다(6-8 판정), 지상 = 지면. **지금 ESCORT 페이즈는 공중 수송기를 쓰고, 해상 선단/지상 콘보이는 같은 유닛·항로에 프리팹만 바꾸면 된다** — 다만 적 NPC가 배/차량을 공격하는 대함·대지 공격 AI는 아직 없어서(지금 적 전투기는 공중 표적 위주), 그 AI가 생기면 페이즈 종류만 더하면 된다.
- **적이 노리게**: 락온 마커(`AAMTarget`)를 **아군 항공기 레이어 25**에 둬서, 빌드 때 적 SaccEntity의 `AAMTargets`에 자동으로 들어간다(적 전투기/SAM/대공포가 기존 로직 그대로 탐지·공격). 적 전투기는 `AttackPriority`(3000m)만큼 이 표적을 가깝게 보고, **교전 중이라도 더 높은 우선순위 표적이 탐지 거리에 들어오면 다시 고른다**(표적이 처음 활성으로 보일 때 부모의 ACO_EscortUnit을 찾아 캐시). 공격 정원(5.2-1)은 그대로라 한 번에 2기가 수송기를, 나머지는 플레이어를 노린다.
- **오사 방지**: 플레이어 미사일은 29/30만 락온해 수송기를 노리지 않는다. 기총은 SaccTarget `DisableBulletHitEvent`로 막는다 — NPC 기총/미사일은 파티클이 아니라 직접 판정(`WeaponDamageTarget`)이라 영향이 없다.
- **페이즈 진행**(관리자 `UpdateEscort`):
  - 항로: **목적지에서 거꾸로** 만든다. 지형 장식에 도시/비행장이 있으면(`EscortDestinationChance` 1) 그중 하나가 최종 목적지 — 수송기는 그 상공에서, 콘보이는 그 가장자리 `EscortDestinationMargin`(500m) 바깥에서 멈추고 바깥에서 도시 쪽(±60°)으로 들어온다. 없으면(또는 시도의 마지막 1/4) 공역 아무 곳. 출발점은 목적지에서 항로 길이만큼 거슬러 올라간 곳 — **플레이어 위치와 무관하게 공역 어디든**(경유점은 옆으로 `EscortRouteLateral` 4km까지 흩뜨림, 공역 안). 목적지가 장식이면 페이즈 배너에 **"DEST: 이름"**.
  - **도착 연출**(생성기가 도착 방식 `_escortArrival`을 동기화, 위치·속도는 전부 서버 시간 함수라 모든 클라이언트가 같다):
    - **투하**(수송기 → 도시/아무 곳): 마지막 구간에서 목적지 지면 위 `EscortDropAltitude`(600m)로 내려와(내려오는 길에 산이 있으면 순항 고도 그대로), 목적지 상공에서 꼬리 램프로 **보급 상자 + 공수부대 낙하산**(파티클 `DropEffects`, 0.5초마다 2개씩 6번, 종단 속도 6m/s, 땅에 닿으면 사라짐)을 떨구고 수평으로 계속 날며 `DepartClimbRate`(15m/s)로 상승. 방출이 끝나면(`DropDetachDelay` 4초) 연출을 월드에 떼어 놓아 기체가 거둬져도 낙하산이 끝까지 내려간다(다음 출발 때 다시 붙인다).
    - **착륙**(수송기 → 비행장): 경유점 6개 — 출발 → 중간 → 중간 접근점(최종 접근 시작점에서 `LandingIntermediateDistance` 8km 앞, 활주로 위 1000m+, 활주로 축에서 ±40°) → 최종 접근 시작점(접지점에서 `LandingApproachDistance` 6km, 활주로 위 `LandingApproachHeight` 350m) → 접지점(활주로 시작에서 200m) → 정지점(활주로 가운데 너머 300m). 착륙 방향은 활주로 양쪽 중 무작위, 접근 구간이 지형에 걸리면 다른 방향/목적지. 최종 접근 시작점부터 **등감속**(120m/s → 접지 약 50m/s → 정지), 활주로 위에서는 `GearHeight`(3m) 높이로 기수 수평. 멈춘 순간이 도착.
    - **정차**(콘보이): 끝에서 `StopDistance`(150m)에 걸쳐 감속해 도시 앞에 선다. 행렬은 같은 시각에 감속해 간격을 유지한 채 선두 뒤로 줄지어 멈춘다.
  - 성공 후 `EscortLingerTime`(30초) 동안 그대로 두었다가 거둔다(투하 후 날아가는 모습/활주로 정지/정차가 보인다, 미션이 끝난 뒤에도). 새 미션의 전체 배치는 바로 거둔다. 항로를 따라 `EscortSites`(2)곳에 방공 시설(SAM/대공포 `EscortSiteSize` 3대 링)을 항로에서 0.8~2.5km 옆 **지면이 있는 곳에만** 놓는다(바다 위 구간은 건너뜀, 목표 아님).
  - 요격: 진행률 5%~80% 사이에 `EscortInterceptWaves`(3)회, 수송기보다 `EscortInterceptLead`(12%) 앞 항로 위 지점에 적 편대(`EscortInterceptBase` 2 + `PerPhase` × (페이즈−1)기)를 보낸다. 편대는 그 지점에서 7~11km 떨어져 나타나 **그 지점 고도**로 기다린다(목표 편대는 기준점이 공중이면 그 고도로 온다 — 제공권/보스 편대도 플레이어 고도로 온다).
  - 도착: 클리어 + `PhaseClearBonus` × 배율 + `EscortBonus`(1000) × 남은 체력 비율 × 배율. 수송기는 도착하면 이탈(거둬들임).
  - 격추: **그 즉시 미션 실패**(`FAIL_VIP_LOST`). HUD 배너 "MISSION FAILED / ESCORT TARGET SHOT DOWN", 디브리핑 "(VIP LOST)". (예전에는 보너스 없이 다음 페이즈였다.) 아군 격추는 점수/적 전력에 들어가지 않는다(카테고리 `CAT_ESCORT` 4는 관리자 격추 집계에서 제외).
  - HUD 페이즈 줄: `PHASE 2/4  ESCORT  VIP 74%  12.3km`(30% 이하 빨강).
  - 조회: `GetActiveEscort()`, `GetLastPhaseFailed()`, 수송기 `GetProgress/GetRemainingDistance/GetHealthFraction/PointAtProgress/IsArrived`.
- **격추 연출**: `HideOnDeath`/`ShowOnDeath`(프리팹 `DeathEffects`)/`DisableCollidersOnDeath`. 공중이면 `CrashFallTime`(8초) 동안 관성 + 중력으로 떨어진 뒤 `HideAfterCrash`(모델)를 숨긴다(연출 전용, 클라이언트마다 로컬).
- **생성기**: 풀 `EscortUnits`(베이커가 `ACO_EscortUnit` 수집), 동기화 배열 `_escortUsed/_escortSerial/_escortTimeMs/_escortTag/_escortRouteCount/_escortRoute`(유닛당 6칸). 후보 = 쓰지 않던 것 → 파괴된 것. `RequestDeployEscort(태그, 기준점, 항로 길이, 방공 시설 수)`, `RequestReleaseTag`는 호위 대상도 거둬들인다.

### 6-10. 전차 / 지상 호위 ✅ (`ACO_MobileUnit`, `NPC_Tank` / `NPC_ConvoyTruck`, 페이즈 CONVOY)

- **전차**(`ACO_MobileUnit`, 지상 풀): 미션 생성기가 준 **지상 항로를 서버 시간으로** 따라간다(경유점 최대 6, Catmull-Rom, `Speed` 10m/s). 위치 = f(항로, 배치 시각, 경과 시간)라 동기화가 없다. 지면은 0.2초마다 Raycast(`GroundLayers`)로 재서 따라가고, 로컬 플레이어가 `LodDistance`(12km)보다 멀면 자세를 `LodInterval`(1초)마다만 갱신한다 — 쏘고 맞는 쪽(가까운 플레이어) 화면에선 매 프레임 정확하다.
  - **포탑/사격 = 같은 오브젝트의 `ACO_AAGunSite`**(재사용): 표적 레이어 = **아군 지상 26**(SaccEntity `AAMTargetsLayer`도 26 — 빌드 시 콘보이/플레이어 지상 차량 마커로 채워짐), `MinTargetAltitude` 해제, 포탑 30°/s·10°/s, 고각 −8~20°. 사격은 `ACO_NPCGun`의 체류 판정을 단발포처럼(체류 1.5초 → 0.25초 사격, 한 발 35, 휴식 4초). 판정은 피격자(타겟 오너). 원거리 잠재우기(2.9)도 그대로 — 콘보이(SaccEntity 없는 표적)가 가까이 오면 깬다. `RequireLineOfSight`라 지형에 가리면 쏘지 않는다.
  - 체력 SaccTarget(150, 장갑 2 → 미사일 직격 50%)은 포탑과 공유, `ExplodeOther` = 포탑 + 전차. 격파되면 멈추고 포탑만 숨긴다(차체 = 잔해, `DeathEffects` 켬).
  - 생성기 배치: 지상 그룹/방공 링/증원에는 쓰지 않는다(함선과 같은 "스스로 움직이는 지상 유닛").
    - **순찰 소대** `BackgroundTankPlatoons`(2) × `TankGroupSize`(3): 공역 아무 곳 지면에 반경 `TankPatrolRadius`(700m) 사각 고리(네 점 모두 지면) — 소대원은 같은 고리를 `TankSpacing`(40m) 간격으로 계속 돈다.
    - **매복조**(지상 호위 페이즈): 호위 항로를 따라 고르게, 항로 옆 `AmbushDistanceMin~Max`(0.4~0.9km) 매복 지점까지 `AmbushApproachDistance`(1.5km) 바깥에서 달려와 멈춘다. 지면이 있는 곳만.
  - 동기화: 전차 칸(`_mobileSlot`, 지상 풀 순서로 정해짐)마다 항로 `_mobileRoute`(6칸)/`_mobileRouteCount`/`_mobileLoop`/`_mobileOffset`(소대 안 앞선 거리). 출발 시각 = 지상 유닛 배치 시각. 적용 시 `SetRoute` → `SetStartTime` → `MissionSpawn`.
- **아군 콘보이**(`NPC_ConvoyTruck` = `ACO_EscortUnit` 지상 이동 방식, `Speed` 20m/s, 락온 마커 **레이어 26**, 체력 250, 플레이어 기총 오사 방지): `ConvoySize`(3)대가 같은 지상 항로를 `EscortConvoySpacing`(60m) 간격 행렬로 간다(선두가 앞 — 유닛별 `_escortOffset`). 짧은 항로는 옆 흩뜨림을 길이의 15%로 줄인다.
  - **지상 항로 만들기**: 목적지(도시/비행장 가장자리, 없으면 아무 곳)에서 거꾸로 직선 위에 경유점 `EscortRoutePoints`(4)개(중간 경유점은 옆으로 흩뜨림). ① 경유점과 그 사이 3곳을 빠르게 확인해 일찍 버리고, ② **차량이 실제로 달리는 Catmull-Rom 곡선**(ACO_EscortUnit과 같은 식)을 `RouteCheckSpacing`(150m)마다 다시 확인한다 — 각 점이 지상 배치 조건(공역, 안전지대, 표면 경사 `MaxGroundSlope`) + **마른 지면**(물 콜라이더 `SeaSurfaceLayers`에 먼저 맞거나 해수면 + `RouteWaterMargin`(1m)보다 낮으면 버림, `AvoidWaterOnGroundRoutes`), 이웃 확인점 사이 **오르내림 경사 `MaxRouteGrade`(18°) 이하**(절벽/급한 둑). 한 점이라도 걸리면 다른 방향으로 다시(`MaxPlacementAttempts` 40회). 해상 항로도 같은 곡선 확인(전부 바다).
  - 확인은 무작위를 쓰지 않아 항로 씨앗 재현(6-4)에 영향이 없다. 비용은 6km 항로 한 번에 Raycast 약 80개 × 시도 수 — 페이즈 시작 때 한 번(사전 확인 + 배치)뿐이다.
  - 항로 옆 매복 전차/방공 시설 자리도 마른 지면만 쓴다. 도로는 모른다(지형만 보고 거의 직선) — 도로를 따라가게 하려면 도로 웨이포인트 지정(⏳)이 필요하다.
- **페이즈 CONVOY**(관리자 `UpdateConvoy`): 살아 있는 차량이 모두 도착하면 클리어 + `PhaseClearBonus` + `ConvoyBonus`(1200) × 생존 비율 × 배율, 전멸이면 그 즉시 미션 실패(`FAIL_CONVOY_LOST`, "CONVOY DESTROYED" / 디브리핑 "(CONVOY LOST)"). 위협 = 매복 전차(콘보이 포격) + 방공 시설(플레이어). 적 전투기는 공중 표적(25)만 노려 콘보이엔 오지 않는다. HUD: `PHASE 2/4  CONVOY  CVY 3/3  4.2km`(가장 뒤처진 차량 기준, 절반 이하 빨강). 조회: `GetConvoyAlive/GetConvoyTotal/GetConvoyRemainingDistance`.

### 6-29. 공격 헬리콥터 / 곡사포 (ACO_MobileUnit.Kind — 지상 풀)

- **공통**: 전차와 같은 이동 유닛 스크립트(`ACO_MobileUnit`, 예전 이름 ACO_Tank)를 쓴다 — 서버 시간 항로(동기화 없음), 생성기 계약, 지상 풀(Bake가 ACO_MobileUnit로 모은다). `Kind` 0 전차 / 1 헬리콥터 / 2 곡사포. 생성기는 종류별 후보(`CollectFreeMobilesOfKind`)로 나눠 놓는다.
- **헬리콥터**(`NPC_Helicopter`): 높이만 '지면 또는 해수면(`SeaLevel`) + `HoverHeight`(70m)'. 0.2초마다 바로 아래와 `HeliLookAhead`(120m) 앞의 지면 중 높은 쪽을 따라 절벽 앞에서 미리 오르고, 아래 지형이 없거나 해수면보다 낮으면 해수면 기준 — 바다·절벽 위로 다닌다. 지면 + 높이의 절반 아래로는 내려가지 않는다. 전진 중 기수 `HoverPitch` 숙임. 격추되면 돌며 중력으로 떨어져 지면/해수면에서 멈춘다(늦게 들어온 플레이어는 바닥 잔해). 턱 밑 기관포(ACO_AAGunSite)가 아군 지상·공중(26·25)을 쏜다. 락온 마커는 적 공중(29) — 공대공 미사일로 잡고, 표적 마커도 항공기 모양.
  - 생성기: 순찰 소대를 `HelicopterPlatoonShare` 확률로 헬리콥터 편대(`HelicopterGroupSize`, 고리 반경 2배, 바다·급경사 허용 — `SampleHeliPoint`, 길 막힘 검사 없음), 호위 매복조를 `HelicopterAmbushShare` 확률로 헬리콥터.
- **곡사포**(`NPC_Artillery` + 포탄 `ACO_ArtilleryShell`): 대공포 스크립트 대신 `ACO_ArtilleryGun`. 표적 = 생성기 호위 대상 중 아군 지상·해상(콘보이·함선, 공중 수송기 제외), `MinRange`~`MaxRange`의 가장 가까운 것. 탄착 예고 없음(플레이어가 아니라 호위 대상을 노린다).
  - 오너가 표적 진행 방향 × 속도로 비행 시간만큼 앞을 예측해(3회 반복) 고각 탄도(tanθ = (v² + √(v⁴ − g(gx² + 2yv²))) / gx)를 풀고, `FireInterval`(+지터)마다 `Spread` 안 무작위 탄착점으로 `NetFire(초속도)`를 모두에게 보낸다. 모든 클라이언트가 같은 초속도로 포탄(ACO_Ordnance, 중력 × `ShellGravityScale` 3 — 4km 비행 약 27초)을 쏜다.
  - 범위 피해는 오너 화면에서만, `ACO_Ordnance.HitFriendlies` — 아군 호위 대상만 맞고 적 유닛은 맞지 않는다(플레이어 폭탄은 반대로 아군을 건너뛴다).
  - 생성기: 매복조를 `ArtilleryAmbushShare` 확률로 곡사포(지상·해상 호위만) — 항로 옆 `ArtilleryStandoffMin`~`Max`(2.5~4.5km)의 마른 지면, 출발점은 `ArtilleryApproachDistance`(400m) 뒤 → 짧게 와서 멈춘 뒤에만 쏜다(`ACO_MobileUnit.IsStopped`). 순찰에는 쓰지 않는다.
  - Bake가 곡사포의 `Generator`를 연결한다.

### 6-43. 공격기 (지상·해상 호위 전용 적기)

- **프리팹** `NPC_Attacker`(프리팹 생성 창 → 공격기): 일반 NPC 전투기(`CreateFighterObject`)의 바리에이션. 아군 지상 레이어(26 — 콘보이 차량·LCAC·호위함)만 노리고(`TargetLayers`·`AAMTargetsLayer`), 대지 미사일(`ACO_Missile_AGM`, 없으면 AAM, 4발·재장전 30초·락온 2.5초)과 기총(틱 피해 8)으로 치고 빠진다(이탈 300m → 재진입 1.8km, 탐지 6km). 플레이어는 노리지 않지만 락온 마커는 적 항공기(29)라 잡을 수 있다. 체력 150, 순항 120·최고 220m/s(전투기보다 느리다), 플레어 2번. 모델은 올리브색 상자 + 직선 날개(바꿔 끼운다).
- **배치**: `ACO_NPCFighterAI.GroundAttacker`가 켜진 기체는 생성기가 일반 배치(초기 CAP·증원·편대 목표·호위 요격·슈퍼에이스 호위)에 쓰지 않는다(슈퍼에이스와 같은 예약). 새 목표 종류 `OBJ_ATTACK`으로만 2기 편대로 나온다.
  - **지상 호위**(`ACO_PhaseConvoy`)와 **상륙전**(`ACO_PhaseAmphibious`)이 시작할 때 `AttackersBase`(2) + `AttackersPerPhase`(1) × (페이즈 번호 − 1)기를 부른다 — 콘보이는 항로 중심, 상륙전은 상륙 지점(항구·해안선)에서 `AttackerDistanceMin~Max`(6~9km) 떨어진 곳에서 들어온다. 풀에 공격기가 없으면 부르지 않는다.
  - 생성기 풀(UnitPoolRoot) 아래에 4~6기 두면 Bake가 전투기 목록에 넣는다.
- 태그 없는 배치(공격기·호위 요격 편대·폭격기 호위)는 이제 지금 페이즈 목표의 보호(`_protectTag`)를 풀지 않는다(예전엔 0으로 덮어 증원이 파괴된 목표 유닛을 다시 쓸 수 있었다).
- 아군 CIWS(호위함 대공포, 6-40)는 공격기의 대지 미사일도 막는다(아군 지상 26을 지킨다).

### 6-67. 부위 락온 고침

- **엔진·냉각기가 안 잠기던 원인**: SAV `Target.controller`의 `TargetExplode` 클립이 자식 `AAMTarget`의 활성 상태를 다루고 Write Defaults가 켜져 있어, 애니메이터가 시작할 때 값(꺼짐)을 매 프레임 되돌렸다. 처음에 꺼 두고 스크립트로 켜는 부위 마커는 이름을 `LockMarker`로 둔다(`PartMarkerName`). 이미 있는 프리팹은 Bake가 이름만 고친다. 코어 마커는 `Core` 자식이라 클립 경로에 걸리지 않는다.
- **락온 표시가 본체 마커로 옮겨 가던 원인**: `ACO_TargetMarkers.FindUnitOf`가 첫 조상을 골라, 부위를 잠그면 먼저 등록된 본체(요새·함선) 마커가 그 부위 자리로 갔다. 가장 가까운 조상을 고른다 — 부위를 잠그면 그 부위 마커가 잠긴 표시가 된다.

### 6-69. 아군 기함 VLS 풀 분리

- **문제**: Bake가 풀의 SAM을 지상 풀에 넣을 때 `ACO_Warship` 부모만 걸러, `ACO_EscortUnit`인 아군 기함의 VLS 2기가 적 지상 유닛으로 등록됐다. 적 마커가 붙고, 생성기가 일반 SAM처럼 숨기거나 다른 자리로 옮길 수 있었다.
- **처리**: 대공포와 같이 호위 유닛 아래의 SAM도 지상 풀에서 뺀다. 씬은 다시 Bake해야 적용된다.

### 6-70. 보스 포대 공용 프리팹

- `NPC_Turret_Flak` / `NPC_Turret_CIWS` / `NPC_Turret_VLS`(`ACO_TurretPrefabs`): 공중 요새·랜스 포대의 방공 부위는 이 프리팹의 중첩 인스턴스다. 체력·사거리·요격 수치·모델은 프리팹 하나만 고치면 두 보스에 함께 적용된다.
- 인스턴스 값은 자리·회전·크기, 요새의 피치 범위(윗면·배), 요새의 락온 레이어(29)뿐이다. 재질도 공용 프리팹의 것 하나다(랜스 포대 포대의 강철 텍스처는 쓰지 않는다).
- `BaseHealth`와 요격 판 번호를 프리팹에 넣어 둬 Bake가 씬에 덮어쓰지 않는다. 프리팹 체력을 바꾸면 Bake가 `BaseHealth`만 맞춘다.
- 먼저 만든 랜스 포대는 Bake(`EnsureRailgunTurrets`)가 자리를 유지한 채 인스턴스로 바꾼다. 소형 레일건은 연출을 공유해 프리팹으로 빼지 않았다.
- 배 쪽 포대는 뒤집어 단다(루트 Z 180도). `ACO_AAGunSite`가 시작할 때 뒤집힘을 보고 방위축을 아래로 잡아, 머리가 되돌아 눕지 않는다. `MinPitch`·`MaxPitch`는 뒤집어도 월드 고각(배 쪽 -85~20)이다.
- 프리팹 창에 넣지 않았다: 같은 경로로 다시 만들면 중첩 인스턴스 연결이 끊어진다. 없을 때만 만든다.

### 6-71. 적 CIWS 요격 약화

- 바뀜(6-186): 반응 0.3 · 격추 0.6 · 쉼 5.5초(사거리 900m 그대로), 각도 판정 추가.

- 사거리 1200 → 900m, 격추 0.5 → 1.0초, 재교전 대기 `InterceptCooldown` 0 → 1.5초(반응 0.5초 유지). 아군 CIWS는 그대로다.
- AAM 최고 속도 600m/s면 사거리를 1.5초에 지나 CIWS 한 문이 겨우 맞출 수 있는 값이다. 느린 미사일(짧은 거리 발사)은 여전히 잘 막히고, 일제 사격은 뚫는다. 시뮬레이션(`Tools/aco_ciws_sim.py`, 요새 배치) 4발 일제 명중: 이전 0발 → 600m/s 평균 약 2발(부위별 0.4~4발).
- `InterceptDefaultsApplied`는 한 번만 넣는 값이라, 먼저 만든 CIWS는 판 번호(`InterceptTuneVersion`, `ACO_SceneBaker.CiwsTuneVersion`)로 Bake가 한 번 더 넣는다.

### 6-79. 대공포 탄 도착 판정

- **문제**: 조준 체류 판정이 쏘는 순간 끝나, 탄이 날아가는 동안(Flak 2km면 2초 넘게) 기체가 꺾어도 데미지가 들어갔다. 예광탄은 직진 예측 자리로 날아가 빗나가는데 체력만 깎였다.
- **처리**(`ACO_NPCGun.ShellHitRadius`): 데미지 주기마다 바로 맞히지 않고, 그 순간의 조준점(직진 예측)에 탄속 뒤 도착하는 탄을 표적 오너 화면에 띄운다. 도착할 때 표적이 반경 안에 있어야 맞는다. 체류·유효 각도·주기는 그대로라 직진 비행의 피해량은 같고, 데미지가 탄 도착 뒤에 들어온다.
- 반경: CIWS 20m, 그 밖의 포 45m(`ApplyShellRadius`). 공용 포대는 프리팹에, 다른 유닛은 씬에 Bake가 넣는다. 전투기 기총은 0(기존 즉시 판정)이다.
- 빗나가는 거리 ≈ ½ × 기체 횡가속 × 탄 비행 시간². 먼 거리에서 꺾을수록 잘 피하고, 가까우면 탄이 금방 닿아 맞는다.

### 6-84. 갑판 요원 (`ACO_CatapultCrew`, 프리팹 `NPC_CatapultCrew`)

- **절차**: 대기 → 유도(유도요원이 전진·좌우 선회·감속·정지) → 점검(고정 뒤 점검요원 3명이 허리를 숙인 채 기체를 돌고 홀드백 요원이 들고 있던 펜던트를 앞바퀴에 건다. 모두 제자리로 물러나 무릎을 꿇고, 팔을 수평에서 50도쯤 든 채 손목을 꺾어 엄지가 하늘을 보게 한다. 엄지는 사출이 끝날 때까지 유지) → 준비(유도요원이 앉고 사출장교가 스로틀 업 신호) → 애프터버너 → 지적확인(사출장교가 요원 5명을 한 명씩 돌아보며 가리킨다, `PointEachTime` 0.6초씩) → 발함 신호 2초(무릎을 꿇고 고개를 돌려 전방 확인 뒤 팔을 뻗는다) → 사출. 신호 중 애프터버너를 끄면 준비로 돌아간다. 점검 중 먼저 켜 두면 점검이 끝나는 대로 지적확인으로 간다.
- **유도 판단**: 캐터펄트는 방향이 15도 안이어야 걸리므로 트리거를 바로 겨누게 하지 않는다. 축에서 벗어난 거리의 `LineupRatio`(1.5)배 앞 축 위 지점을 향하게 해 먼저 축에 올려놓고, 그 방향에서 `AlignAngle`(5도) 넘게 벗어나면 선회 신호를 준다. 옆에서 가까이 들어오면 뒤로 돌아가는 신호가 나온다. 트리거 앞 12m까지 유도한다. 앞 기체를 점검하는 동안 뒤 기체에는 정지 신호를 주고, 점검이 끝나면 앉는다.
- **사출 연동**: `ACO_DFUNC_Catapult`는 물린 트리거의 요원을 찾아, 그 요원이 내 화면에 켜져 있으면 `LaunchApproved`로만 사출한다(풀스로틀 유지·트리거 사출은 쉰다). 요원을 끄면 기존 풀스로틀 유지 사출로 돌아간다.
- **동기화**: 새 동기화 변수 없음. 기체 위치·`OnCatapult`·`AfterburnerOn`·`LaunchStarted`(`LaunchCatapult` 이벤트에서 설정)로 각 클라이언트가 스스로 계산한다. 사출 판단은 조종사 쪽만 쓴다.
- **홀드백 펜던트**: `Pendant`는 평소 요원 손의 `PendantGrip` 아래에 있고, 마지막 경유점에서 `PendantPoint`로 옮긴다. `LaunchStarted`에서 숨기고 절차가 끝나면 다시 손으로 돌린다. 기본은 원기둥이며 모델은 프리팹에서 바꾼다.
- **로컬 토글**: HUD 설정 `DECK CREW`(`PlayerData` `aco_hud_deck_crew`). 끄면 내 화면에서 사라진다.
- **애니메이션**: Synty에 클립이 없어 `ACO_CrewBuilder`가 만든다. 자세는 뼈 방향 표로 적고 모델에 입혀 `HumanPoseHandler`로 Humanoid 값을 얻는다(손가락만 근육 값 직접). 애니메이터 정수 `Signal` = `SIG_*`, AnyState 전이. 교체는 `Assets/ACO_Addon/animation/Crew/ACO_Crew.controller`의 상태 클립만 바꾸면 된다. 표를 고치면 `CrewClipVersion`을 올린다 — Bake가 `Crew_*.anim`을 다시 만들고 컨트롤러에 없는 상태만 더한다(버전은 `Crew_Idle.anim` 메타의 userData).
- **JBD**: 항모의 `JBD 1·2`를 가까운 캐터펄트에 잇는다(`BakeJbd`, 경첩 = 판의 사출 방향 쪽 끝, 정적 배칭에서 뺀다). 고정되면 뒤쪽 끝이 `JbdAngle`(55도)까지 올라오고 사출이 끝나면 내려간다. 요원 표시를 꺼도 움직이고, 콜라이더도 함께 움직인다.
- **발함지휘소**: `ACO_LaunchOperator`(프리팹 `NPC_LaunchOperator`, 모델 White)가 지휘소 바닥에 서서 평소 패널을 조작하고, 발함 신호부터 사출까지 버튼을 누른다. 캐터펄트 2개를 함께 본다. 첫 Bake 때만 놓는다.
- **모델**: EEI DeckCrewSet — 유도 Yellow, 사출장교 Shooter, 점검 FinalChecker 2명, 추가 점검·홀드백 Green. 없으면 Synty 조종사. lilToon이 없으면 머티리얼이 분홍색이라 같은 색·노멀 텍스처로 Standard 머티리얼을 `Generated/CrewMaterials`에 만들어 끼운다(lilToon을 넣으면 원본 그대로). 클립은 Humanoid라 그대로 쓴다(`EnsureCatapultCrewModels`).
- **배치**: `BakeCatapultCrew`가 씬의 트리거(레이어 24, 이름 Trigger, 기체 밖)마다 `ACO_DeckCrew` 아래에 한 벌 놓는다. 이미 있으면 자리를 건드리지 않는다. 요원에게 콜라이더는 없다. 내가 600m 밖이면 끈다.

### 6-95. 소형 레일건 프리팹

- **프리팹**: `NPC_Turret_RailgunMini` 하나를 고치면 네 문이 함께 바뀐다. 체력, 사거리, 사격 값, 모델, 레이저, 소리가 들어 있다. 자리와 크기만 인스턴스 값이다. 탄·폭발 파티클은 랜스 포대의 `MiniFx`를 함께 쓴다.
- **사격 순서**: 조준 레이저 `AimTime` 1.5초 → 표적의 `LeadTime` 3초 뒤 자리에 포신 고정 → 탄이 고정 3초 뒤에 닿도록 늦춰 발사(`ShellSpeed` 5000m/s). 탄이 1초 걸리면 고정 2초 뒤에 쏜다.
- **최소 폭발 거리**: `MinRange` 1km. 고정한 자리가 그 안이어도 쏘지만, 안에서는 터지지 않고 직격(`DirectHitRadius` 15m, `DirectDamage` 60)만 맞는다. 빗나간 탄은 1km에서 터져 폭발 지역을 연다. 직격은 맞은 사람이 판정하고, 그 사람의 화면에서만 폭발이 취소된다.
- **회피**: 고정된 레이저가 3초 동안 폭발 자리를 보여 준다. 직진하면 맞고, 방향을 틀면 피한다.

### 6-100. 포대 모델 교체 (Flak, CIWS, VLS)

- **파일**: `Models/Lance/ACO_Turrets.fbx`. `Tools/aco_lance_model.py`가 함께 만든다. 메시 크기는 프리팹 로컬 크기다.
- **적용**: Setup Check `프리팹 수치`의 `turret-model-1`. 프리팹을 제자리에서 고친다. 이 포대를 쓰는 공중 요새도 함께 바뀐다. 팩 모델(`Turret_0*`) 자식은 프리팹에서 지운다. 팩 파일은 프로젝트에 남는다.
- **Flak**: 쌍열포. 받침(`Model`), 포탑(`YawModel`), 포신(`pitchModel`). 포구는 두 포신 가운데의 `Gun` 하나라 예광탄도 가운데서 나간다.
- **CIWS**: 회전 포신. 구조는 Flak과 같다. `TurretYaw`를 (0, 2, 0)으로, `TurretPitch`를 원점으로 옮겼고, 포구 `Gun`은 z 3.45다. 포신은 돌지 않는다.
- **고각**: 두 포 모두 -20도에서 85도까지 포탑과 받침에 닿지 않는다.
- **VLS**: 몸체(`Model`), 경고띠, 덮개 넷(`Hatch_0~3`). `ACO_MissileLauncher.Hatches`에 경첩을 넣으면 락온 경고나 발사 때 모두 열리고, 마지막 이벤트 4초 뒤 닫힌다. 이벤트가 모든 클라이언트로 가므로 따로 동기화하지 않는다.
- **표기**: 멀리서만 보이므로 문구와 기호는 넣지 않았다.

### 6-108. TEL 모델

- **만들기**: `Tools/aco_tel_model.py`(Blender)가 `Models/TEL/ACO_TEL.fbx`와 `ACO_TEL_Albedo.png`를 만들고, `ACO_TelModel.cs`가 프리팹에 넣는다(`tel-model-1`). 예전 팩 모델은 끈다. 재질 하나, 텍스처 2048. 원거리에서 보는 유닛이라 트레드, 볼트, 난간, 사다리, 창틀 같은 작은 부품은 넣지 않았다.
- **모양**: 전방에 운전석이 좌우로 갈라진 8×8 트럭. 누운 탄도탄의 기수가 두 운전석 사이로 들어간다. 판정(18×5×6m)에 맞춰 실물보다 약 1.5배 크다. 공중에서 보이도록 키운 값이다.
- **이렉터**: 차체 뒤쪽 축(`PIVOT`)에서 90도까지 일어난다. 꼬리 받침은 뚫린 고리라 배기가 막히지 않는다. 날개는 + 배치로 이렉터 보 사이를 지나간다.
- **유압 실린더**: 3단이고 `ACO_TelUnit.AimRam`이 두 축 사이에 놓는다. 윗단은 이렉터, 아랫단과 가운데 단은 차체 소속이다.
- **발사 자리**: 비행용 탄도탄은 다 일어선 탄도탄과 같은 자리(차체 뒤 `TelFlyingTail`)에서 시작한다. 공중 판정, 공중 표적 마커, 공중 폭발, 궤적을 그 자리로 옮겼다. 불꽃과 궤적의 간격은 프리팹 값을 지킨다.
- **늦은 접속**: 발사 뒤에 들어오면 이렉터가 다 선 자세로 나온다(예전에는 누운 채였다).
- **표기**: 번호와 탄도탄 글자는 텍스처에 칠했다. 옆면은 좌우 띠가 따로라 어느 쪽에서 봐도 글자가 바로 읽힌다.
- **치수 변경**: `aco_tel_model.py`의 `PIVOT`, `RAM_*`, `CRADLE_Y`, `MISSILE_*`와 `ACO_TelModel.cs`의 같은 값을 함께 바꾼다.

### 6-112. 해상 유닛 부위 범위 피해 감소

폭탄 하나가 갑판에 떨어지면 반경 안의 포탑·스커트·궤도가 한꺼번에 깎여 부위가 너무 빨리 사라졌다. 해상 유닛 부위는 직접 맞지 않으면 범위 피해를 적게 받는다.

- **배율**(`ACO_Warship.PartSplashScale`): 본체(`TargetHealth`)가 아닌 같은 계층의 SaccTarget(부위)이 받는 범위 피해 배율. 해상 유닛(함선, 항공모함, 구축함, 육상전함) 0.2(`ACO_PrefabBuilder.SeaPartSplash`), 공중 요새·랜스 포대 1. 무기가 `GetComponentInParent<ACO_Warship>().GetSplashScale(target)`로 묻는다.
- **직격 부위**: 탄이 실제로 닿은 콜라이더의 부위 하나는 배율 없이 그대로 받는다. 거리(콜라이더 경계 상자)로 정하지 않는다 — 비스듬하거나 긴 부위는 상자가 실제보다 커서 닿지 않아도 거리 0이 된다.
  - 미사일(`ACO_Missile`): 락온 표적에 명중하면 그 표적(이미 직격 피해를 받아 범위 피해에서 빠진다), 땅 선 검사에 부딪히면 그 콜라이더의 표적.
  - 폭탄·로켓(`ACO_Ordnance`): 선 검사가 처음 닿은 콜라이더의 표적, 유도 근접 신관이면 유도 표적.
  - 집속탄 자탄(`ACO_Dispenser`): 자탄마다 떨어진 자리의 콜라이더 표적(`SubmunitionHit(point, direct)`).
  - 본체 갑판처럼 부위가 아닌 곳에 맞으면 직격 부위가 없어 주변 부위는 모두 배율을 받는다. 닿은 콜라이더가 유닛 히트박스(17)일 때만 직접 맞은 것으로 친다 — 선체(Environment) MeshCollider는 본체 SaccTarget으로 이어져, 갑판에 맞은 폭발이 코어를 "직접" 때린 것으로 잡히던 것을 막는다.
- **예외 무기**(`ACO_DFUNC_Missile.FullPartSplash`): 켜면 부위에도 범위 피해를 그대로 준다. 쏠 때 탄(`ACO_Missile`·`ACO_Ordnance`)에 넘긴다 — 탄 프리팹이 아니라 무장에 두는 이유는 LASM과 LAGM이 같은 탄 프리팹을 쓸 수 있어서다. 지금은 LASM만(카탈로그 `ApplyLASM`, Setup Check `sea-part-splash-1`이 `Module_LASM`을 켠다).
- 직격 피해, 본체 피해, 기관포는 바뀌지 않는다.
- **코어 범위 피해 면역**(`ACO_Warship.CoreSplashImmune` — 보스 셋(육상전함·공중 요새·랜스 포대), Setup Check `landship-core-splash-1`·`boss-core-splash-1`): 본체(코어)는 범위 피해를 받지 않는다. 예외 무기(LASM)도 마찬가지 — LASM 연사로 배기구가 몰아서 깨지자마자 코어가 열리고 날아오던 범위 피해에 곧바로 녹아 코어 단계가 순식간에 끝났다. 코어를 락온해 맞히거나(미사일 직격) 폭탄이 코어 히트박스에 닿아야(직접 닿은 표적) 깎인다.

### 6-118. 같은 함선 부위끼리 락온 진행도 잇기

- 부위가 촘촘한 함선(육상전함 — 500m 안에 락온 지점 수십 곳)에서 기수가 조금만 흔들려도 시커 원 가운데에 더 가까운 부위가 생겨 표적이 옮겨 갔고(`CenterSwitchMargin`), 옮길 때마다 락온 시간이 처음부터 다시 시작돼 락온을 끝내기 어려웠다.
- `ACO_DFUNC_Missile`: 표적(락온 마커)마다 속한 함선(`ACO_Warship` — 처음 볼 때 부모를 거슬러 찾아 기억)을 안다. 같은 함선의 부위끼리 옮겨 가면 락온 진행도(시간·완료)를 그대로 잇는다 — 가운데 쪽으로 옮길 때, 부위가 시커 원 밖으로 나가거나 부서지거나 가려져 칸이 비었다가 1초(`CARRY_TIME`) 안에 같은 함선의 다른 부위로 채워질 때 모두. 함선 부위가 잠깐 가린 동안(`OBSCURED_GRACE` 안)은 진행도를 지우지 않고 멈춰 둔다. 다른 유닛으로 옮기거나 무장을 바꾸면(`ClearLock`) 예전처럼 처음부터.
- 발사는 그 순간 칸에 있는 부위(가운데에 가장 가까운 부위)로 간다. 육상전함뿐 아니라 함선·공중 요새·랜스 포대 부위에도 똑같이 적용된다.

### 6-128. 락온 제한 (적 공통 부품) — `ACO_LockGate`
- 락온을 막아야 하는 적의 루트(락온 마커의 부모 쪽)에 붙인다. 플레이어 무장(`ACO_DFUNC_Missile`)은 시작할 때 표적 마커마다 부모 쪽으로 이 부품을 찾아 두고, 락온 시간을 쌓을 때마다 `CanBeLockedFrom(내 위치)`를 묻는다(거짓이면 락온 시간이 0으로 돌아간다). 무장은 어떤 적인지 모른다.
- 값: `Active`(그 적의 스크립트가 켜고 끈다 — 꺼져 있으면 언제나 락온), `Mode`(0 = 정면 원뿔 안에서만 — ECM, 1 = 어디서도 안 됨, 2 = 뒤쪽 원뿔 안에서만), `HalfAngle`(원뿔 반각), `Facing`(정면 기준, 비우면 자기).
- 락온 단계만 막는다 — 이미 쏜 미사일·기총·로켓·폭탄은 그대로. 쓰는 곳: 레이저 에이스 2단계 ECM(정면 ±15도).

### 6-134. NPC 전투기 동기화 — 먼 적은 크게 줄이기 (`ACO_NPCFighterNet`)
- 가장 가까운 다른 플레이어가 10km(`FarDistance`) 밖이면 전송 기준을 늘린다: 위치·기수 방향 오차 ×3(162m·15°), 하트비트 ×2.5(10초), 최소 간격 ×3(0.9초). 혼자일 때도 같다(보는 사람이 없다).
- 10km에서 162m는 각도 약 0.9° — 화면에서 점 크기라 티가 나지 않는다. 교전 중인 적은 소유권이 교전 상대에게 넘어가 있어 대개 이 조건에 들지 않는다.
- 가까운 플레이어 거리는 1초마다 다시 잰다. 들어오는 순간 기준이 원래대로 돌아오고, 그때 벌어진 오차가 크면 바로 한 번 보낸다.

### 6-148. 투하 파티클 모양 — 보급 상자·공수부대원 새 모델, 폭격기 폭탄 GBU-24
- 모델: `Tools/aco_airdrop_model.py`(Blender) → `Models/AirDrop/ACO_AirDrop.fbx` + 텍스처 512 한 장(`ACO_AirDrop_Albedo.png`). 파티클 메시라 저폴리(상자 약 370, 공수부대원 약 520 삼각형).
  - 보급 상자: 나무 팔레트(판 + 받침 3줄) 위 합판 상자 1.6×1.3×1.6m, 십자 고정 끈. 둥근 낙하산 지름 9m(흰색·주황 천 조각 번갈아, 꼭대기 구멍), 줄 8가닥 → 상자 위 1m 고리 → 상자 윗모서리 슬링 4줄.
  - 공수부대원: 헬멧·몸통·주 낙하산 배낭(등)·예비 낙하산(배)·팔을 들어 라이저를 잡은 자세·다리·군화. 낙하산 지름 7m(국방색 두 톤), 줄은 좌우 반씩 어깨 위 라이저 끝으로.
  - 원점·크기는 예전과 같다(상자 가운데, 몸 가운데) — 투하 위치·충돌 그대로. 낙하산 펴짐 연출은 없다(처음부터 펴진 채).
- 메시·머티리얼: `ACO_DecoBuilder`가 FBX 자식 변환을 구워 `Generated/Deco/ACO_DropCrate·ACO_DropTrooper.asset`에 그 자리에서 고쳐 쓴다(GUID 유지). 머티리얼 `ACO_Drop_Supply·Troop`은 같은 텍스처·양면(Particles/Standard Surface, Cull Off).
- 떨어지는 모습(`ACO_PrefabBuilder.StyleAirDrop`): 낙하산은 방향(Y) 무작위, 앞뒤·옆 ±6도 기울기, 노이즈 회전 4도/초로 천천히 흔들림. 투하 수·간격·종단 속도(6m/s)·땅에 닿으면 사라짐은 그대로.
- 폭격기(`NPC_Bomber` BombDrop): 예전엔 보급 상자 메시(낙하산 달린)였다 → 폭격 호출과 같은 GBU-24(`Pit-bool/FA-18 … GBU-24.prefab`)의 메시를 프리팹 루트 회전째 구워(`ACO_DropBomb.asset`, 기수 +Z) 원래 머티리얼로, 렌더 정렬 Velocity(수평으로 나와 기수를 점점 숙인다).
- 설치: Setup Check `airdrop-model-1`(NPC_Transport·NPC_Bomber 투하 파티클만).

### 6-157. AI 상한 고도 40,000ft (`ACO_NPCFlightController.MaxAltitude`)
- 문제: 공중전 중 플레이어를 쫓아 계속 고도를 높였다(위쪽 한계 없음).
- 지면 쪽 바닥 각과 같은 방식의 **천장 각**: 0.8초 뒤 예상 높이에서 상한(12192m = 40,000ft, 월드 높이 = HUD 고도 — 해수면 0)까지 남은 고도를 4초(`CeilingSettleTime`)에 걸쳐 메우는 각도를 상승각 상한으로. 한참 아래면 영향 없고, 가까울수록 0도로 둥글게 수평, 넘으면 내려온다. 방위는 그대로 두고 상승각만 깎는다. 바닥(지형 회피)이 우선.
- 40,000ft = SAV `AtmosphereThinningStart`(그 위 65,000ft까지 공기가 옅어져 추력·양력이 준다) — 플레이어가 그 위로 피해도 둔해지므로 사격 각도는 그대로.
- 보스(루나 저격 급가속·SHADE 집결 등)도 같은 비행 컨트롤러라 지킨다. 호위 유닛·급유기는 항로 비행이라 관계없음. 미사일은 제한 없음.
- 설치: Setup Check `ai-ceiling-1`(NPC 프리팹 비행 컨트롤러).

### 6-183. 항모 CIWS 자리 — 모델에 그려진 포대로
- 항모(`NPC_Carrier`, 쿠즈네초프 모델 ×2.3)의 CIWS 4개가 앞쪽 (±30, 19, 110)에 있어 좁아지는 갑판 밖 허공에 떠 있었고, 뒤쪽 (±30, 19, -120)도 포대보다 바깥 · 위였다.
- 모델의 포탑 메시(`Weapons/Large_Turret` 짝 — 양현 스폰슨) 가운데로 옮겼다: FL (-20.9, 13.9, 69.65), FR (20.9, 15.7, 72.5), AL (-21.3, 13.7, -127.85), AR (28, 13.7, -127.85) — 모델이 좌우 비대칭이라 자리도 그대로 따랐다. `ACO_FleetBuilder.CarrierCiwsSpots`(새로 만들 때) + Setup Check `carrier-ciws-1`(있는 프리팹, 씬에서 옮긴 값은 지운다).

### 6-184. 항모 VLS 4개 — 모델 해치 자리
- 쿠즈네초프 모델에는 양현 포대 옆에 VLS 해치 묶음(둥근 해치 6개짜리 판 — `Weapons/Etc_Turret01~04`)이 그려져 있는데, 항모는 CIWS 4개뿐이라 해치가 비어 있었다.
- 다른 적 함선과 같은 VLS 부위(`CreateVLSObject` — 대공 미사일 `ACO_Missile_VLS`, 체력 150, 히트박스 · 락온 마커)를 해치판 가운데에 붙였다: FL (-22, 14.2, 55.6), FR (21.1, 14.2, 60.9), AL (-21.8, 14.2, -117.4), AR (28.2, 14.2, -117.4)(`ACO_FleetBuilder.CarrierVlsSpots` — 발사기 상자가 해치판 위로 반쯤 나온다). 함선 `Parts`에 더해 CIWS 4 · VLS 4.
- 항모가 이제 대공 미사일을 쏜다. 부위가 하나 부서질 때마다 본체도 최대 체력의 5%(160)씩 깎이므로(6-183과 같은 규칙) VLS까지 모두 정리하면 본체 피해가 640 더 들어간다.
- `ACO_FleetBuilder.CarrierSpec`(새로 만들 때) + Setup Check `carrier-vls-1`(`EnsureCarrierVls` — 있는 프리팹에 없는 VLS만 붙이고 자리를 맞춘다). Bake가 레이더 · RWR · 무전 · 요격 연결을 채운다.

### 6-185. 항모 부위 임시 외형 숨김
- 항모 CIWS · VLS의 임시 외형(회색 상자 · 포신 상자 MeshRenderer)을 끈다 — 쿠즈네초프 선체 모델에 포대 · VLS 해치가 그려져 있어 겹쳐 보였다.
- 히트박스 · 락온 마커 · 포구(TurretYaw/Pitch — 조준은 그대로 돈다) · 예광탄 · 파괴 연출(파티클)은 그대로라 쏘고 맞고 터지는 건 같다. 부위가 부서져도 선체 모델의 포대는 남는다(연기 · 불꽃만).
- `ACO_FleetBuilder.HideCarrierPartModels`(새로 만들 때 · VLS를 붙일 때도) + Setup Check `carrier-part-models-1`.

### 6-186. CIWS 요격: 빠르게 잡고 오래 쉰다 + 사격 각도
- **문제**: 1) 요격 판정에 각도가 없어 요새 · 함선 반대편 CIWS가 선체 너머 미사일도 막았다. 2) 미사일이 4km 안 CIWS를 모두 물어봐(0.1초마다 최대 4개 고름) 수백 발 · CIWS 수십 개일 때 비용이 컸다(ClientSim 측정: 적 CIWS 39 · 미사일 100발 한 바퀴 4.4~19ms).
- **스캔 범위**: 4km → 1.7km(`ACO_Missile.IC_SCAN_RANGE_SQ` — 가장 긴 요격 사거리 1.5km(아군 호위 대공포) + 200m). 결과는 같고, 멀리 있는 CIWS를 묻지 않는다.
- **각도**: `CanIntercept`가 사거리 다음에 `InArc`(사격과 같은 판정 — `YawArc` < 360일 때만, 처음 자세 기준 ±YawArc/2, MountRelativeAim이면 받침 기준 고각도)를 본다. 360° CIWS는 비용 · 동작이 그대로. LOS(Linecast)보다 싸다(측정: 내적 0.4µs, Linecast 0.5~0.8µs).
- **항모 CIWS 4개**: 양현 스폰슨에 붙어 있어 바깥쪽 200°만 맡는다 — 쉬는 자세(`TurretYaw` 로컬 회전)를 좌현 -90° · 우현 +90°로, `YawArc` 200(`ACO_FleetBuilder.ApplyCarrierCiwsArc`, 새로 만들 때 + Setup Check `carrier-ciws-arc-1`). 사격 · 요격 모두 선체 반대편을 못 본다.
- **적 CIWS 수치**(바뀜 — 6-71, 쉼은 바뀜 6-350: 12초): 반응 0.5 → 0.3, 격추 1.0 → 0.6, 쉼(`InterceptCooldown`) 1.5 → 5.5초, 사거리 900m 그대로. 사거리를 늘리면 함대의 CIWS 범위가 겹쳐 빈틈이 사라져서, 대신 빨리 잡고 오래 쉬게 했다.
  - 혼자서도 뚫린다: 미사일 재장전 6초 - 격추 0.9초 = 5.1초보다 오래 쉬므로, 한 CIWS가 첫 발을 잡고 쉬는 동안 다음 발이 들어간다. 일제 사격은 더 쉽게 뚫는다.
  - `CiwsTuneVersion` 1 → 2: Setup Check `ciws-intercept-2`가 공용 포대(`NPC_Turret_CIWS` — 요새 · 랜스) · 함선 프리팹의 적 CIWS(MarkerLabel "CIWS")에 다시 넣고 씬 덮어쓰기를 지운다. LUNA UAV · 가디언 드론 · 아군 호위 대공포는 그대로(MarkerLabel로 거른다).

### 6-215. 함선 VLS 미사일 기본값 = ACO_Missile_VLS_HOT (`ACO_PrefabBuilder.VlsMissileDefault`, Setup Check `vls-missile-hot-1`)
- 사용자 요청("이제 VLS미사일은 ACO_Missile_VLS_HOT 이 기본값이야 이걸로바꿔줘"). 함선 VLS를 만드는 빌더(구축함 · 전함 · 항모 · 육상전함 · 랜스 포대 · VLS 포탑)가 예전 ACO_Missile_VLS(비례항법 N=3 — 프로젝트에서 유일한 비례항법 탄)를 기본으로 집어 왔다. 이미 구축함 · 기함 · 전함 · VLS 포탑은 손으로 VLS_HOT(직접 추적)으로 바꿔 두었고, 적 항모(NPC_Carrier)의 VLS 4기(VLS_FL · FR · AL · AR)만 예전 탄이었다 — 바꿈 확인(씬 런처 중 예전 탄 0).
- 빌더 기본값을 ACO_Missile_VLS_HOT으로(없으면 경고 뒤 예전 탄). 기존 NPC 프리팹은 `vls-missile-hot-1`이 런처의 예전 탄 참조를 VLS_HOT으로 바꾼다. 예전 탄 프리팹은 지우지 않는다(SHADE 미사일의 대비 바탕).
- 같이 확인: SAV 기본 미사일 · 폭탄 스크립트(DFUNC_AAM · DFUNC_AGM · DFUNC_Bomb · SAV_AAM/AGM/BombController)는 씬에 하나도 없다. 남은 곳은 원본 Pit-bool 기체 프리팹(FA-18E Main · FA-18F Main · EA-18G Main Variant — 씬에서 안 씀)뿐이고, 쓰는 기체(FA-18E Main_ACO)엔 없다.

### 6-225. 야포 포탄이 쏘자마자 공중에서 터지던 문제 — 포탄 모델의 충돌용 메시 제거
- 사용자 질문("야포 쏠때 보니까 쏘자마자 공중에서 터지던데 이유가뭐야?") → "충돌용 메시를 지우자".
- 원인: 포탄 프리팹 `ACO_ArtilleryShell`에 바꿔 끼운 박격포탄 모델(`SM_Prop_Mortar_Shell_01`)에 MeshCollider(레이어 0)가 붙어 있었다. `ACO_Ordnance`는 매 프레임 지난 위치 → 이번 위치를 Linecast로 보는데 그 구간 안에 자기 몸이 있어, 무장 시간(`ArmTime` 0.5초)이 끝나는 순간 자기 몸에 맞아 터졌다(플레이 모드 시험 사격 3발 모두 0.5초 뒤 지면 위 180~210m, 맞은 콜라이더 = 자기 모델). 범위 피해도 허공에서 나 호위 대상에게 거의 안 맞았다.
- 고침: Setup Check 프리팹 수치 `artillery-shell-collider-1`이 포탄 프리팹의 콜라이더를 모두 지운다(다른 탄 프리팹 — 폭탄 · 로켓 — 에는 콜라이더가 없다). `ACO_Ordnance` 코드는 그대로.

### 6-227. 공개 전 정리 — "NPC 프리팹 2개에 파괴 효과가 없습니다" · 탄 디버그 로그
- 사용자 요청("디버그로그만 빼주고 프리펩2개에 파괴효과가 없다고 뜨는데 뭘까?").
- **적 항모 `NPC_Carrier`**: VLS 4기(VLS_FL · FR · AL · AR — 6-184에서 Setup Check `carrier-vls-1`이 붙인 부위)에 파괴 효과가 정말 없었다(`ShowOnDeath` 비어 있음 — 부수면 외형만 사라지고 폭발이 없다). Setup Check [고치기](`ACO_FxBuilder.ApplyToDeath`)가 부위 파괴 효과(`ACO_DeathFx_Part`)를 넣는다.
- **잠수함 `NPC_Submarine`**: SLCM 18발(쏠 수 있는 탄 — `ACO_Slcm`)을 잘못 셌다. SLCM은 격추 연출(LASM 폭발 · 파편 — 6-206)을 스스로 하고 `ShowOnDeath`가 없어 [고치기]도 건너뛰므로, 눌러도 경고가 사라지지 않았다. `CountMissingDeathFx`가 [고치기]와 같은 조건(`TakesDeathFx` — 신호를 받는 스크립트에 `ShowOnDeath`가 있거나 TEL)으로만 센다.
- **탄 디버그 로그**: 폭탄 프리팹 `ACO_Bomb` · `ACO_Bomb(LGB)`의 `DebugHitLog`가 켜져 있었다(터질 때마다 로그) → Setup Check 프리팹 수치 `ordnance-debuglog-off-1`이 끈다. 다른 Debug 옵션(NPC `DebugFlight` · `DebugNetwork` 등)은 씬 · 프리팹 모두 꺼져 있었다.

### 6-241. NPC 전투기 스폰 직후 체력이 깎여 보이던 것 (루나 40%)
- 사용자 지적("루나가 스폰하자마자 체력이 40%로 보인다"): 프리팹 시작 체력(SaccTarget.Health 2000)과 최대 체력(BaseHealth 5000)이 달랐다 — 2000 / 5000 = 40%. 최대 체력(FullHealth)은 동기화되지 않아 각 화면에서 BaseHealth로 바꾸고, 남은 체력(Health, 동기화)은 소유자가 스폰 2프레임 뒤 한 번 채워 보낸다. 그 한 번을 놓친 화면(그때 아직 꺼져 있었거나, 스폰 순간 소유권이 바뀌어 아무도 채우지 않음)은 시작 체력 그대로 — 첫 피격 전까지 깎여 보였다. 같은 차이: 셰이드 300 / 450(67%), 공격기 150 / 250(60%).
- 고침:
  - `ACO_NPCFighterAI._HealthResend`: 스폰 1.5초 · 4초 뒤 모든 화면에서 예약, 그때의 소유자만 남은 체력을 다시 보낸다. 남은 체력이 아직 시작 체력(SaccTarget.Start가 잡은 프리팹 값) 그대로면 최대 체력으로 다시 채운다(소유권이 바뀌던 경우).
  - Setup Check 프리팹 수치 `fighter-start-health-1`: NPC 전투기 프리팹 뿌리의 SaccTarget.Health = BaseHealth(루나 5000, 셰이드 450, 공격기 250), 씬 인스턴스에서 바꾼 Health는 지운다.
  - 빌더(`ACO_LunaBuilder` 등)는 그대로(인스펙터에서 바꾼 BaseHealth가 기준) — 다시 만들면 이 항목을 다시 돌린다.

### 6-245. 지상 · 고가치 표적 · 호위(VIP) 스폰 체력이 100%로 안 보이던 것
- 사용자 지적("가끔 VIP라던가 보스 스폰했을 때 체력이 100%로 안 보인다"): 6-241과 같은 구조 — 소유자가 스폰 2프레임 뒤 남은 체력(동기화)을 한 번 채워 보내는데, 생성기는 유닛 켜기를 화면마다 나눠서 해(`TakeApplyBudget`) 그 순간 아직 꺼져 있던 화면은 갱신을 못 받아 지난 값(프리팹 · 지난 미션) 그대로였다. 부위가 많은 함선 · 보스, 큰 체력 바를 띄우는 VIP에서 눈에 띄었다.
- 고침(`ACO_MissionGenerator.QueueHealthResend`): 지상 · 고가치 표적(ApplyGroundLike) · 호위(ApplyEscorts) 유닛을 켤 때 그 유닛 아래 모든 SaccTarget(부위 포함)을 1.5초 · 4초 뒤 고리(각 512)에 넣고(모든 화면에서 예약), 그때의 소유자가 살아 있고 켜져 있으면 남은 체력을 그대로 다시 보낸다(SendNetworkUpdate — 맞아서 깎였으면 깎인 값). 전투기 · 에이스는 6-241.

### 6-246. 적기가 맞아도 피해가 안 들어가고, 격추 뒤 투명해져서 따라오던 것
- 바뀜(6-248): 미리 보기 격추를 모두 꺼서 아래 고침 1(격추 확인 · 소유자 재요청 · 보강)은 지웠다. 고침 2(맞는 중엔 소유권 안 넘김)는 그대로.
- 사용자 지적("적기 중에 데미지가 안 들어가고, 격추 후에 투명화돼서 따라오는 게 있었다"): 두 증상이 한 원인이다. SaccTarget은 쏜 사람 화면에서 쌓인 피해로 체력이 0이 될 것 같으면 소유자 확인 전에 먼저 터뜨린다(`PredictExplode`) — 이때 전투기 `Explode()`가 모델을 숨기고 콜라이더를 끄고 AI를 멈춘다. 소유자 쪽 실제 체력이 0이 아니면(소유권을 넘기는 사이 도착한 피해가 버려짐, 쏜 사람 화면의 체력이 낡음) 소유자는 계속 날리는데, SaccTarget은 새 갱신이 없으면 0 그대로 두고, 나중에 체력이 와도 ACO 쪽을 되살리는 처리가 없었다. 그래서 그 화면에서만 위치 동기화는 받으면서 안 보이고(따라옴 · 공격) 콜라이더가 꺼져 맞지 않았다.
- 고침 1 — 격추 확인(`ACO_NPCFighterAI._DeathCheck`): 원격(SaccTarget 소유자가 아닌 화면)에서 `Explode()` 2.5초 뒤 동기화된 체력이 0보다 크면 그 화면에서 되살린다(`LocalRevive` — 모델 · 콜라이더 켜기, 에이스 잔해 정리, 플레이어 충돌 무시 다시 걸기, AI 살림 · 위치는 동기화가 맞춰 와서 옮기지 않음). 아직 0이면 소유자에게 체력을 다시 보내 달라고 하고(소유자 대상 이벤트 `NetHealthQuery` → `SendNetworkUpdate`, 0.5초에 한 번) 2초 뒤 다시 본다 — 최대 2번, 그래도 0이면 진짜 격추. 부활(`RespawnAt`) · 미션 해제(`MissionDespawn`) · 꺼짐 · 그 사이 소유자가 됨이면 확인을 그만둔다.
- 보강(시뮬레이션에서 찾음): 소유자의 '살아 있음'이 확인(최대 6.5초)이 끝난 뒤에 오면 되살리지 못했다. 원격 · 격추 상태에서 매 프레임 동기화된 체력이 0보다 크게 1초 이어지면 되살린다(`DeadMismatchTick` — 켜져 있는 원격 기체가 격추 상태인데 체력이 남은 건 늘 어긋남). 늦게 온 진짜 격추(0)가 그 뒤에 오면 다시 터진다.
- 고침 2 — 맞는 중엔 소유권 넘기지 않음(`ACO_NPCFighterNet.HandoffHitGuard` = 2초): 소유자가 0.5초마다 체력을 보고 줄었으면 맞은 시각을 적어, 최근 2초 안에 맞았으면 교전 상대에게 넘기지 않는다. 넘기는 사이 피해가 사라지는 경우(감사 A1)를 줄인다.
- 에이스(셰이드 · 루나 · MR. S 등)도 같은 전투기 스크립트라 함께 고쳐진다. 지상 · 함선 유닛은 그대로.

### 6-247. 스폰 순간 낡은 체력(소유자가 아닌 화면) — 직접 채우기 · 파괴도 다시 보내기
- 사용자 지적(6-246 후속, "지상에도 비슷한 현상"): 격추 미리 보기(SaccTarget.PredictExplode)는 그 화면의 마지막 체력에서 내 피해를 빼서 판단하는데, 스폰 순간엔 그 체력이 낡아 있을 수 있다. 소유자는 스폰 2프레임 뒤 최대 체력으로 채워 한 번 보내지만(RespawnTarget), 생성기가 유닛 켜기를 화면마다 나눠 해서(`TakeApplyBudget`) 아직 꺼져 있던 화면은 그 갱신을 놓치고 1.5초 다시 보내기(6-241 · 6-245)까지 지난 미션 값이 남는다 — 깎였던 유닛은 조금만 맞아도 '파괴'로 미리 보기(투명 · 무적), 파괴됐던 유닛(0)은 처음부터 피해가 안 들어간다. 또 다시 보내기가 살아 있는 유닛만 보내서, 켜기 전에 파괴된 유닛은 그 화면에서 영영 살아 있었다.
- 고침 1 — 직접 채우기(`_LocalRefillHealth`, 전투기 · 대공포 · SAM · 야포 · TEL · 호위 · 고정 표적 · 함선 · 함선 부위): 스폰(부활) 때 소유자가 아니면 3프레임 뒤(숙련도 최대 체력 다음) 그 화면에서 SaccTarget 체력을 최대 체력으로 넣고 갱신 처리(`_onDeserialization`)를 직접 불러 격파 상태 · 체력 바를 맞춘다(네트워크 없음). SaccTarget.Start 전이면(`TargetAnimator` 비어 있음 — 풀 유닛은 처음 켤 때 Start가 돈다) 건너뛴다. 늦게 들어온 화면(MissionRevive false)은 건드리지 않는다. 켜기 전에 소유자 쪽에서 맞았으면 잠깐 높게 보이는데, 높게 보이는 쪽은 미리 보기를 틀리게 하지 않는다(터지는 게 늦을 뿐 — 다음 갱신에 맞춰진다).
- 고침 2 — 파괴도 다시 보내기: 1.5 · 4초 다시 보내기(`ACO_MissionGenerator.ResendHealth`, `ACO_NPCFighterAI._HealthResend`)가 이미 파괴(0)된 것도 보낸다. 놓친 화면은 그때 터진다(이미 아는 화면은 SaccTarget이 다시 터뜨리지 않는다).
- 틀린 미리 보기를 되돌리는 처리(6-246의 지상판)는 넣지 않았다(사용자 결정 — 이 고침으로 줄어드는지 먼저 본다).

### 6-248. 미리 보기 격추 끔 — 파괴는 소유자 기준
- 사용자 결정("그냥 파괴는 호스트 기준으로 하면 다 해결되나? 미리보기 없애면?"): SaccTarget.PredictExplosion(쏜 사람 화면이 소유자 확인 전에 먼저 터뜨린다)을 모든 NPC · 표적에서 끈다. 미리 보기가 틀리면 그 화면에서만 투명 · 무적이 되던 것(6-246 · 6-247)이 원천적으로 없어지고, 막타 피해가 버려지지 않아 격파자 기록(UNKNOWN) · 점수도 맞는다. SaccTarget(SAV) 수정은 하지 않았다.
- 대가: 소유자가 아닌 사람 화면에서는 터지는 게 '피해 묶음(최대 0.2초) + 왕복 핑'만큼 늦다(보통 0.3~0.5초). 소유자가 쏘면 바로 — 적기는 교전 상대에게 소유권이 넘어가므로(6-246 고침 2) 도그파이트 당사자는 대개 바로 터진다.
- 적용: Setup Check '씬 부품'이 켜진 곳을 세고 [고치기]로 끈다(`ACO_PrefabTuning.CountPredictOn` · `DisablePrediction` — NPC 프리팹(포탑 먼저) + 씬, 씬 인스턴스는 오버라이드를 지움). 빌더가 SaccTarget을 새로 붙이면 SAV 기본값(켜짐)이라 프리팹을 다시 만들면 다시 뜬다. → 2026-11-24부터 공용 `SaveAndCleanup`이 저장 전에 모두 끈다(HYDRA · 잠수함 · 레일건 · 레이저 타워를 다시 만들 때 켜져 있었다). 보더리스가 체력 하한 동안만 끄던 것(ACO_Borderless)은 늘 끈 채로.
- 지운 것: 전투기 격추 확인(`_DeathCheck` · `NetHealthQuery` · `DeadMismatchTick` · `LocalRevive`, 6-246) — 미리 보기가 없으면 격추마다 소유자에게 쓸데없이 묻는다. 남긴 것: 스폰 직접 채우기 · 파괴도 다시 보내기(6-247 — 스폰 순간 무적 · 놓친 파괴), 맞는 중 소유권 안 넘김(6-246).
- 남은 것: 소유권이 넘어가는 순간의 피해 유실(투명은 안 되고 덜 맞은 정도), 늦게 들어온 사람의 최대 체력(체력 바 · 마스터가 바뀐 뒤 스폰 체력) — 따로 다룬다.

### 6-249. 시뮬레이션으로 찾은 체력 동기화 빈틈 — 고정 최대 체력 · 표시 복구 · 확인 로그
- 사용자 요청("로직을 돌려서 여러 경우의 수에 어떤 상황이 발생할 수 있는지 시뮬레이션"): SaccTarget + ACO 스폰 · 채우기 · 다시 보내기 · 소유권을 옮긴 이산 사건 모델(scratchpad `healthsim.py`)로 플레이어 2~4명 · 핑 · 렉 · 켜는 순서 · 마스터 이탈 · 늦은 입장 · 교전 · 미션 2번을 무작위로 3,000판씩, VRChat이 꺼진 오브젝트로 온 갱신을 버리는지 / 켤 때 주는지(Start 전 · 뒤) 세 가정으로 돌렸다. 예전 설정은 실제 증상을 재현했고(보이는데 무적 15%, 투명 3%, 스폰 100% 아님 7%), 6-248 설정은 대부분 0이 됐다. 남은 것:
  - R1(모든 가정): 숙련도가 없는 유닛(호위 · 고정 표적 · TEL · 보스 부위 · 공중 요새 코어)은 SaccTarget.Start가 처음 켜질 때의 체력을 최대 체력으로 잡아, 늦게 켜진 화면은 깎인 값을 최대 체력으로 들고 있었다 — 그 화면의 체력 바가 틀리고, 그 사람이 마스터가 되면 다음 스폰에서 모두에게 그 값으로 나온다.
  - R3('켤 때 Start 뒤에 준다' 가정, 0.4%): 꺼져 있던 동안의 지난 미션 격파가 다음 스폰 뒤 늦게 적용 — 그 화면에서 그 미션 내내 투명하고 맞지 않음.
  - R2('버린다' 가정): 늦게 들어온 사람에게 이미 파괴된 유닛이 살아 보임 — 로그로 실제 여부를 보고 정한다(보류).
- 고침 R1: 호위 · 고정 표적 · TEL · 보스 부위에 `BaseHealth`(Bake가 SaccTarget 체력을 복사 — 대공포 · SAM과 같은 방식). 생성기가 스폰 때 모든 화면에 고정 최대 체력을 넣는다(`QueueFullHealth`, 2프레임 뒤 — 부활 채우기보다 먼저). 호위의 방어 기총(숙련도 없음), 공중 요새 코어(ExternalPose)도.
- 고침 R3: 소유자가 아닌 화면에서 SaccTarget 체력 > 0인데 유닛 스크립트만 격파 상태면 표시를 되돌린다(`_SyncRevive` — 대공포 · SAM · 고정 표적은 체력 격파 표시(`_exploded`)로만 판단, 본체 격침(Silence)은 제외). 스폰 직접 채우기 끝, 1.5 · 4초 다시 보내기(생성기가 ExplodeOther에 보냄 · 전투기는 자기 다시 보내기) 때 확인. 미리 보기를 껐으므로 이 상태는 늘 어긋남이다. 함선 본체 · 보스 본체(격침 연출)는 넣지 않았다.
- 확인 로그(VRChat 로그 `[ACO_SYNC]`, 이상할 때만): 스폰 직접 채우기에서 값을 고침(= 소유자 채우기를 놓침 — '버린다' 가정의 증거), 최대 체력 바로잡음(R1), 표시 복구(R3).

### 6-252. 전투기 동기화 — 튀지 않게(속도 이어 보정 · 보정 0.8초 · 기동 전환 즉시 전송 · 에이스 자주 보내기)
- 사용자 지적("에이스 기동 때문에 동기화가 틀어진다 … 거리가 조금 차이 나는 건 상관없는데 튀어 보여서 조준이 어렵다"): 문제는 위치 오차가 아니라 **패킷을 받는 순간 보이는 속도가 한 프레임에 꺾이는 것**이었다. SAV 기총 리드 표시는 적이 화면에서 움직인 양으로 속도를 재고(반응도 1 — 평활 없음) 그 속도 × 탄 비행시간 앞을 그리므로, 받을 때 보정 속도를 0에서 다시 시작하던 방식(아래 '수신 시')이 리드 점을 그만큼 순간 이동시켰다 — 에이스 급선회에서 90~170m.
- 고침 E — 속도 이어 보정(`KeepVelocityOnCorrect`, 모든 전투기): 받을 때 위치뿐 아니라 화면에 보이던 속도 · 회전 속도(예측 + 보정 오프셋의 속도)를 이어 받아 스프링이 거기서 출발한다. 이어 받는 차이는 예측 속력의 절반 · 1.5rad/s까지(엉뚱한 미끄러짐 방지). 순간이동(HardSnap) · 격추 · 부활은 그대로 즉시 맞춘다. 예전 '오차가 쌓인다'(위 수신 시)는 그대로 맞는 말 — 위치 오차는 10~20% 는다.
- 고침 — 보정 시간 0.5 → 0.8초(`SmoothTime`, 모든 전투기 — Setup Check 튜닝 fighter-net-sync-1): 꾸준히 선회하는 적을 쫓는 경우까지 모든 상황에서 지금보다 덜 튄다. 위치 오차는 약 1.5배(지연 0.4초 LUNA 최대 152 → 211m, 순간이동 기준 약 500m 아래).
- 고침 B — 기동 전환 즉시 전송(`SendOnManeuverChange`, 모든 전투기 — 실제로는 배율을 쓰는 에이스만): 오너가 비행 배율(TurnBoost · AccelBoost · SpeedBoost · AllowLowSpeed)이 바뀐 걸 보면 최소 간격을 기다리지 않고 바로 한 번, `ManeuverFollowUpDelay`(0.15초) 뒤 한 번 더 보낸다(전환 순간엔 잰 선회율이 아직 예전 값). 최소 0.12초 간격(NetState 한도 초당 10회 안), 네트워크가 밀리면 늘어난다. 보스 스크립트는 배율을 기동 단계가 바뀔 때만 바꿔야 한다(지금 MR. S · LUNA · SHADE · BORDERLESS 모두 그렇다).
- 고침 A — 에이스만 더 자주(Setup Check 튜닝 fighter-net-sync-1 — 자식에 `ACO_AceBase`가 있는 프리팹: HEADS · TAILS · SHADE · BORDERLESS · LUNA · MR. S): 최소 간격 0.3 → 0.15초, 위치 4 → 2.5m, 방향 5 → 3도. 일반 적기는 그대로. 에이스 1기당 초당 0.3~0.5번 더.
- 시뮬레이션(scratchpad `acesync*.py` — 소유자 비행 · 오차 기반 전송 · 지연 · 원격 예측 · 스프링을 그대로 옮김, 지연 0.15초, 패킷 받을 때 리드 점이 한 프레임에 튀는 크기 상위 1%): 지금 → E+A+B 0.8초 — 일반 교전 37 → 3.6m, HEADS/TAILS 교차 28 → 3.8m, SHADE 집결 25 → 2.9m, BORDERLESS 이탈 30 → 3.6m, LUNA 돌아서기 49 → 10m, 꾸준한 선회 추적 3.2 → 2.6m. MR. S 태양 이탈(×2.8 · 약 900m/s)은 91 → 43m로 남는다(맞히라고 만든 기동이 아니라 둔다).
- 미사일(scratchpad `missilesim.py` — ACO_Missile_AAM: 직접 추적 · 40도/초 · 600m/s · 시커 30도 · 근접 2m, 쏜 사람 화면만 피해): 쏜 사람 화면과 다른 사람 화면의 명중이 갈리는 비율은 오히려 준다(보통 네트워크 4.0 → 1.5%, 보는 사람만 0.4초 13.8 → 10.0%). 명중률(일반 52 → 53%, 에이스 50 → 51%)은 그대로 — 난이도 변화 없음. 갈려도 연출만 다르고 피해는 쏜 사람 화면 기준으로 들어간다.
- 넣지 않은 것: 목표 방향 · 속도를 패킷에 싣는 예측(꾸준한 선회 추적에서 오차 · 전송이 2배로 나빠짐), 보정을 빠르게(0.3초 — 오히려 더 튐), 속도가 줄면 선회율을 키우는 예측(효과 없음).
- 위 '구현됨 — 전투기 기동 동기화'의 수신 시 설명("위치만 잇고 보정 속도는 0에서")은 이 절로 바뀌었다(`KeepVelocityOnCorrect`를 끄면 예전 방식).

### 6-255. 함선 · 보스 범위 피해 저항 — 직격이 아니면 탄을 약 2배
- 사용자 지적("무유도 폭탄 풀업 기준 … 함선도 한두 발에 격침되는 것 같다"): 풀업 UGB(피해 300 × 2.5 = 750, 반경 200 × 2.5 = 500m, 가장자리 25%)는 반경이 함선(150~300m)보다 훨씬 커서 100m 빗나가도 직격과 같았다(순양함 · 구축함 2발, 항모 4발, LEVIATHAN 16~19발 — 부상 45초에 혼자 격침). 한 발이 부위를 모두 깎아 부위 파괴 피해(`PartHullDamage` — 구축함 20% × 3)까지 겹쳤다. 보스는 랜스 · 공중 요새 부위 배율 1이라 한 발에 포탑이 전멸했고, 육상전함(부위 0.2)도 반경 안에 전함 전체가 들어가 한 발이 부위 31개를 같이 깎아 13발에 코어가 열렸다. 장갑(ArmorStrength)은 기총에만 걸려 상관없다.
- 사용자 결정: 범위(반경)는 그대로, 직격이 아니면 거의 2배 탄, 보스와 함선에 범위 피해 저항. 구축함은 조금 빨리 깨져도 된다. 랜스 0.5, 공중 요새는 육상전함처럼 단단하게. 벙커버스터는 배율을 받는 대신 피해를 크게.
- 고침: `ACO_Warship.CoreSplashScale`(새 값, 기본 1) — 본체가 직접 맞지 않은 범위 피해에 곱한다(`GetSplashScale`이 본체에 이 값을 돌려준다). 직격(탄이 본체에 닿음, 락온 명중)은 무기가 따로 거르므로 그대로. 코어 면역 보스(CoreSplashImmune)는 그대로 면역.
- 값(Setup Check 튜닝 ship-splash-resist-1 — 프리팹, 씬이 덮어쓴 값은 지움): 순양함 · 구축함 · 항모 부위 0.2 → 0.1, 본체 0.4 / 잠수함 부위 0.1, 본체 0.5 / 랜스 부위 1 → 0.5 / 공중 요새 부위 1 → 0.1 / 육상전함 부위 0.2 → 0.1. 벙커버스터(`ACO_SupportManager.StrikeDamage`) 1500 → 4500 — 함선 본체 0.4배 = 1800.
- 시뮬레이션(실제 히트박스 위치, 숙련도 최고 ×1.3, 풀업 UGB — 직격 / 30m 빗나감 / 100m): 순양함 2/2/2 → 2/4/4, 구축함 2/2/2 → 3/4/5, 항모 4/4/4 → 4/9/10, LEVIATHAN 16/17/19 → 16/34/38. 부위 전멸(갑판 직격): 순양함 3 → 6, 구축함 2 → 4, 항모 2 → 3, 잠수함 3 → 6발. 육상전함 코어 개방 13 → 24발, 랜스 포탑 전멸 2 → 3발 · 냉각기 3 → 6발, 공중 요새(상부 한가운데) 포탑 전멸 1 → 8발 · 엔진 4개 5 → 47발(엔진 직격이면 2발씩). 기본 UGB도 빗나가면 약 2배(순양함 4/4/5 → 5/9/13).
- 영향: 함선을 때리는 모든 범위 피해(폭탄 · 로켓 · 빗나간 미사일 폭발 · 지원 폭격)에 걸린다. 락온 명중과 부위 직격은 그대로.
- 구축함 체력 1500 → 700(사용자: "구축함 직격이 순양함보다 버티는 게 좀 그렇다 … 직격 한 방으로도 괜찮다 … 최고 숙련도에 두 방 되는 정도", 튜닝 destroyer-health-2 — SaccTarget 체력과 숙련도 기준 BaseHealth, 처음엔 550이었다): 숙련도 630 / 700 / 910 — 풀업 UGB 직격 1 / 1 / 2발, 기본 UGB 직격 3~4발, 기본 미사일 7~10발(예전 15~20), 풀업 미사일 3~4발. 모든 무기로 순양함(1000)보다 먼저 깨진다. 부위 파괴 피해(20%) · 장갑(2.5)은 그대로.

### 6-256. 기총 면역 없앰 — 모든 적에 기총이 먹힌다
- 사용자 요청("기총 안 먹히는 아머 적용된 유닛이 있어? … 전부 기총 먹히게"): SAV 기총 한 발 = 10 ÷ 장갑, 그 값이 `NoDamageBelow`보다 작으면 무시(기총 강화 덤도 같이 무시 — `ACO_GunDamageBonus`). 순양함 · 항모 본체(장갑 4 → 2.5 < 문턱 3)와 벙커(2.5 < 20)가 기총 면역이었다(설계상 의도였다 — 위 함선 '본체 판정', 02_mission 벙커). 구축함(4 ≥ 3)만 먹혔다.
- 고침(Setup Check 튜닝 gun-damage-all-1, 빌더 사양도 0): 순양함 · 항모 · 벙커 · 구축함 문턱 0. 장갑은 그대로 — 한 발 2.5(구축함 4, 전차 · 야포 5, 그 밖 10). 최고 숙련도 기준 기본 기총 순양함 약 520발 · 항모 약 1660발 · 벙커 약 320발(기총 강화 풀업 ×2.5면 그 40%).
- 그대로: 아군 호위 대상(상륙함 · 호송 트럭 · 기함 · 경비함 · LCAC · 수송기 · 아군 건십 — `DisableBulletHitEvent`, 오사 방지), 보스 외피(공중 요새 · 육상전함 · 랜스 `Hull` — 탄을 막는 껍데기).

### 6-332. 적 ECM(재머) — 공용 기능 (`ACO_EnemyJammer`, 허브 `ACO_RadarContacts`)
- **사용자 결정(2026-11-20)**: 레이저 탑 난이도 안 중 "적 ECM이 플레이어도 방해" → "넣자, 특히 이건 다른 데서도 쓸 거니까", 레이더 표시는 "노란 테두리 원".
- **부품** `ACO_EnemyJammer`: 어느 적 유닛에든 붙인다 — 반경 `Radius`(기본 4,000m — 처음 1,500m, 사용자 "재머 크기를 4km 정도로", 튜닝 jammer-radius-4km-1), 락온 속도 배율 `LockSpeedFactor`(기본 0.5), 체력 `Health`(SaccTarget — Bake가 같은 오브젝트 · 부모에서 찾아 넣는다, 비면 살아 있는 것으로 본다).
  오브젝트가 꺼지거나(풀에서 안 쓰임) 체력 0이면 효과 없음. Bake가 씬의 재머를 모아 `ACO_RadarContacts.EnemyJammers`에 넣는다(플레이어 ECM과 같은 허브).
- **효과**(내 기체가 살아 있는 재머 구역 안일 때만, 로컬 · 동기화 없음):
  - 플레이어 미사일 락온이 쌓이는 속도 × 배율(겹치면 가장 작은 배율 하나만). 이미 걸린 락온은 풀지 않는다. 기총 · 아군 AI · 함선은 영향 없음.
  - 비행 HUD에 깜빡이는 `JAMMED`(ECM SUPPORT 위), 구역 안에서 낮은 지직 루프(`EnemyJamSound` — ECM 루프 소리를 낮은 음으로).
  - HUD 레이더 · 조종석 지도에 살아 있는 재머 구역을 **노란 테두리 원**으로(플레이어 ECM 초록 원과 구분, 화면 밖 호는 뺀다).
- **비용**: 허브가 0.5초마다 내 기체 자리만 잰다(재머가 없으면 곧바로 1).

| 경우 | 처리 |
|---|---|
| 구역 안에서 락온 중 | 쌓이는 속도만 배율, 걸린 락온 유지 |
| 구역을 나감 | 다음 확인(0.5초 안)부터 정상 |
| 재머 둘 겹침 | 가장 작은 배율 하나 |
| 플레이어 ECM과 같이 | 서로 무관 |
| 재머 파괴 · 풀로 돌아감 | 다음 확인부터 효과 · 원 없음 |
| 기체에 안 탔음 | 효과 없음 |

- **구현(2026-11-20)**: `Scripts/GroundUnits/ACO_EnemyJammer.cs`(프로그램 에셋 `Udon/ACO_EnemyJammer.asset`), 허브 `ACO_RadarContacts.EnemyJammers` · `EnemyLockFactor(pos)` · `LocalEnemyJammed` · `LocalLockFactor`(0.5초마다), `ACO_DFUNC_Missile` 락온 누적 × `EcmHub.LocalLockFactor`(Bake가 이제 **모든** 플레이어 무장에 허브를 넣는다 — 예전엔 ECM 모듈만), 비행 HUD `JamText`(ACO_FlightHud 판 6 — ECM SUPPORT 위 (0, 10.9), 0.8초 주기 깜빡임), `ACO_HudRadar` · `ACO_CockpitMap.EnemyJamColor`(노랑) 원, 소리 `EnemyJamSound`(ECM 루프 · 음높이 0.62 · 볼륨 0.35 — 특수무장 ECM 설치 · Setup Check가 만든다). 편집 모드 계산 확인: 구역 밖 1.0 · 1.4km 0.5 · 1.6km 1.0 · 겹침(0.5, 0.3) 0.3 · 하나 꺼지면 0.5.

### 6-337. 격추된 폭격기의 방어 기총이 계속 쏘던 것
- **사용자(2026-11-20)**: "폭격기 파괴되었는데도 후방 기총 계속 쏘는 것 같다".
- 원인: 항로 비행 유닛(`ACO_EscortUnit`)이 격추되면 방어 기총(`DefenseGuns` — ACO_AAGunSite · ACO_SAMSite)에 `MissionDespawn`만 보냈다 — 사격만 멈추고 기총 체력은 남아, 함선 부위(6-249 무렵)와 같이 다시 쏠 수 있었다.
- 수정: 격추 때는 `Silence`(기총 오너가 SaccTarget을 터뜨린다 — 교전 · 히트박스 끝, 점수 없음 — 기총은 생성기 표적 목록에 없다). 미션에서 뺄 때는 그대로 `MissionDespawn`. 다음 출격은 `SpawnGuns(revive)`가 되살린다.

### 6-342. F/A-18F(2인승) 플레이어 기체 — 3 · 4번기
- **사용자 결정(2026-11-21)**: "F형 프리팹을 만들어줘, 4대 중 3 · 4번기를 F형으로, 데칼 · 커스터마이즈 · 무장도 반영". 그 전에 "E형에서 했던 것처럼 F형 캐노피 프레임 · 아치 크기 · 볼트를 맞춰줘".
- **프리팹** `Assets/Pit-bool/FA-18F Main_ACO.prefab` = ACO E형(`FA-18E Main_ACO`)의 **프리팹 변형**(`ACO_FVariantBuilder.BuildVariant`, 메뉴 ACO/FA-18F) — 무장 · HUD · 데칼 · 마킹 · 튜닝은 E에서 물려받는다(E 프리팹을 고치면 F도 따라간다).
  - F 차이만 덮어씀: Pit-bool F 원본과 같은 자리 스킨 메시 8개(동체 · 캐노피 · 조종석 · 착륙장치 · 좌석), 몸체 재질 FA-18E → FA-18F(조종석은 ACO cockpit_ACO 그대로), 승객석 켬 + F 뒷자리 위치(0, 2.30, 2.90), 뒷자리 좌석 모델(PasengerSeat) 추가. 뒷자리 화면(CoPilotScreen 카메라)은 넣지 않음(카메라 비용).
  - 모델 루트 이름은 E와 같게(`F/A-18E`) — 바꾸면 씬 기체를 바꿀 때 계층 이름 맞춤이 깨져 참조가 끊겼다(실제로 끊겨 되돌림).
- **캐노피**(`ACO_CanopyThin.ApplyF`): F 앞 캐노피 · 앞유리 아치는 E와 같은 모양(동체 정점 97% 일치) — E에서 잰 값 그대로. 단 F 앞 프레임이 안쪽으로 1 ~ 5cm 두꺼워 먼저 E 프레임 안쪽 깊이에 맞추고(`MatchFrameToRef`), 아치 48° 부근 단면 빈 곳을 넘도록 볼트 선 허용을 넓혔다(F만 — `_missMax` 8°, `_boltJump` 4cm). 결과 볼트 한쪽 11개(E와 같음), 메시 `Generated/Canopy/Canopy_ACOThin` · `Main_ACOThin`.
- **씬**: 게임 진행 `Aircraft[2]` · `[3]`(3 · 4번기)의 프리팹 원본만 F 변형으로(`PrefabUtility.ReplacePrefabAssetOfPrefabInstance`, 계층으로 맞춤 · 덮어쓰기 유지) — 참조 그대로, 끊긴 참조 0. 1 · 2번기는 E(승객석 꺼짐).
- **남은 차이**: 앞 프레임 안쪽 색(E 검정 · F 회색 — F 텍스처), 캐노피 거울 위치(F 원본 모델).

### 6-343. 기체 형식 스위치 — 로스터에서 E(1인승) ↔ F(2인승)
- **사용자 결정(2026-11-21)**: "3 · 4번기를 F형으로 쓰는 게 아니라 선택 가능하게" → 오브젝트 끄고 켜기, 로스터 그 슬롯을 채운 사람만, 승객이 타고 있으면 강제 하차, 기체를 디스폰할 때도 강제 하차 → 리스폰 지점 = 브리핑실, 기본값 4대 모두 E. 6-342의 F형 변형(3 · 4번 고정)은 쓰지 않는다(파일은 남김).
- **기체**(`ACO_AirframeInstaller.Install` → E형 프리팹): E 부품 6개(`FA-18F/Main.E` · `Canopy.E` · `cockpit.E` · `MainGear` · `Nosegear` · `Armature/Seat` — 자식 · 스크립트 참조 없음) 옆에 F 복사본 `X.F`(F 메시 · FA-18F 재질, 동체 · 캐노피는 E에 맞춘 F 메시 6-342), 뒷자리 좌석 모델 `Armature/PasengerSeat`, 승객석을 F 뒷자리 위치로 — F 부품 · 승객석은 처음 꺼짐.
- **스위치** `ACO_AirframeVariant`(기체 자식 `ACO_Airframe` — SAV 동기화와 섞이지 않게, Manual): `[UdonSynced] byte` 형식 하나, 바꾼 사람이 오너. 받으면 E 묶음 / F 묶음 + 승객석을 켜고 끈다. 늦게 들어온 사람도 같은 형식.
- **바꾸기**(게임 진행 `ACTION_AIRFRAME` — 명단 칸 카드의 `E 1인승 / F 2인승` 버튼): 그 슬롯 주인만(아니면 거절 "그 슬롯 조종사만…"), 조종석이 비었을 때만. 뒷자리에 승객이 있으면 `ForceExitPassengers`(모든 화면 — 그 좌석에 앉은 사람만 내리고 브리핑실로, 암전) 뒤 좌석이 비면 바꾼다(3초 넘게 안 비면 바꾸지 않음).
- **강제 하차 → 브리핑실**: 형식 전환, 빈 기체를 보관 장소로 되돌릴 때(승객이 있으면 먼저 내리고 다음 확인 때 되돌림), 기체 폭발(SAV가 좌석에서 내리는데 그 자리에 남던 것 — 기체 확장 `SFEXT_G_Explode`). 미션 끝 · 자유 비행 끄기의 브리핑실 이동도 조종석뿐 아니라 뒷자리에서도 먼저 내린다(`SeatedSlot`).
- **명단 칸 카드**(사용자 결정 2026-11-21): 왼쪽 칸 = 위 아이콘, 아래 기체 형식 버튼(`F/A-18E` / `F/A-18F` + 작은 글자 `1인승` / `2인승` — 누르면 전환, 그 슬롯 주인만 초록, 나머지는 회색 = 이름 표시). 오른쪽 정보는 왼쪽 정렬, 머리줄은 `1번기`만. 강화 · 무장 · 데칼 · 헐 넘버 · 이름표 · CIC는 같은 기체라 그대로.
- **승객석은 콜라이더로 막는다**: 기체 애니메이터(`FA-18F.controller` Explode 층의 `Respawn` 상태)가 `PassengerSeat`를 매 프레임 켜 둔다(프리팹에서 꺼도 게임 중 켜지던 까닭). 그래서 오브젝트는 켜 둔 채 상호작용 콜라이더만 E에서 끄고 F에서 켠다.

- **F 동체 재질(2026-11-21, 사용자 "전부 E형과 같게")**: 설치 도구가 `Generated/ACO_FA-18F.mat`을 만든다 — E 재질(FA-18E.mat)을 통째로 복사하고 텍스처만 F 원본(FA-18F.mat)의 F 텍스처로(F 메시 UV). F 원본은 노멀맵 세기 −2.3 · 발광 색이 달라 E와 다르게 보였다. 뒷자리 좌석 모델의 F 원본 재질도 이 재질로.

### 6-344. F형 뒷자리 탑승 — 브리핑 패널에서
- **사용자 결정(2026-11-21)**: 출격한 F형이면 브리핑 패널(명단 칸 카드)을 눌러 뒷자리에 탄다. 탈 수 있는 사람 = 좌석에 앉아 있지 않은 누구나(명단 여부 무관). 조종사가 승객을 내리게 하는 기능은 넣지 않는다(필요하면 나중에).
- **조건**: 그 슬롯 기체가 F형 + 조종석에 사람(`Occupied` — 갑판이든 공중이든) + 뒷자리 빔. 카드에 `뒷자리 비어 있음 · 눌러서 탑승`(내 슬롯이면 `뒷자리 비어 있음`), 앉아 있으면 `뒷자리: 이름`(SAV `SeatedPlayers` — 모든 화면 같음). 빈 슬롯인데 기체가 사용 중인 카드도 같다.
- **탑승**: 카드 클릭(`ACTION_JOIN_SLOT` — 슬롯 주인 · 사용 중 거절보다 먼저) → 암전 → 어두워진 뒤 조건을 다시 보고 뒷자리 좌석 `Interact`(조종사 탑승과 같은 방식, 멀리서도 좌석으로). 1.5초 뒤 못 앉았으면 "뒷자리에 이미 사람이 있습니다"(동시에 누르면 좌석은 한 명만 받는다). 이미 다른 좌석이면 "지금 좌석에서 먼저 내리세요".
- **내릴 때**: 기체 확장 `SFEXT_P_PassengerExit`(이 화면의 나) — 공중(`Taxiing` 아님)이면 브리핑실로(암전), 갑판 · 지상이면 그냥 내린다. 형식 전환 · 미션 끝 · 폭발 등으로 이미 옮기는 중이면(2초 안) 겹치지 않는다.
- 승객은 명단 밖이라 격추 · S랭크 · 출격 인원 · 보상과 무관. 조종사가 내리면 기존대로(빈 기체 회수 때 승객 브리핑실로, 6-343).
- **검토 반영(2026-11-21, 사용자 결정)**: 명단에 있는 사람은 다른 기체 뒷자리에 탈 수 없다(출격과 겹쳐 끌려가는 문제를 원천 차단). 뒷자리에 앉은 채로는 명단에 들어올 수 없다. 탑승 안내 줄은 명단 밖 · 좌석 밖일 때만 `뒷자리 비어 있음 · 탑승`, 그 밖엔 `뒷자리 비어 있음`. 파괴된 기체는 탈 수 없다.
- **내릴 때(바뀜)**: 공중이거나 **안전 구역(항모 등) 밖**이면 브리핑실 — 조종사 격추 판정과 같은 구역 기준(SAV는 적 지형 · 물 위도 지상으로 본다). 좌석 내리기가 늦는 경우의 재시도는 넣지 않는다(리스폰 버튼으로 돌아올 수 있음 — 사용자 결정).
- **형식 전환 보강**: 출격 카운트다운 · 미션 시작 중 잠금(무장 · 강화와 같게), 파괴 중 거절, 승객 대기 중 조종석이 차거나 파괴되면 취소 + 안내("기체 형식을 바꾸지 못했습니다"). 빈 기체 회수 때 승객 강제 하차는 한 번만 보내고 5초 뒤엔 그냥 회수(승객째 보관 장소로). 관전 카메라 · CIC 고글의 슬롯 이름도 지금 형식.

### 6-346. F형 뒷좌석 화면 — 지도 · RWR · 미션 · 비행 · 조종사
- **사용자 결정(2026-11-21)**: 뒷좌석 가운데 큰 화면에 지도(아래 띠는 범례), 왼쪽 MPCD = RWR, 오른쪽 MPCD = 미션 상황, 위 작은 화면 = 비행 정보, 왼쪽 아래 작은 화면 = 조종사 · 기체. 뒷자리에 앉은 사람의 화면(로컬)에서만 켠다 — 조종사 · 다른 사람에겐 꺼져 있다.
- **자리**: cockpit.F 뒷좌석 계기판 유리면(기체 좌표 — 가운데 0.19×0.28m, MPCD 0.10×0.12m, 위 0.16×0.15m, 왼쪽 아래 0.12×0.10m, 앞면 −Z). 설치 도구가 E형 프리팹에 `ACO_RearCockpit`을 만들어 F형 부품 묶음에 넣는다(E형이면 통째로 꺼짐).
- **지도**: 조종석 지도와 같은 `ACO_CockpitMap`, 좌석 필터 = 뒷자리만(`SeatFilter`). 앞좌석 지도는 조종석만으로 바꿨다(승객 화면에서 지도 두 장을 그리지 않게).
- **RWR**: `ACO_RWR`이 모든 화면에서 로컬로 재현하는 미사일 · 락온 목록에서 이 기체를 노린 것만 — 위 = 기수, 미사일은 빨강 쉐브론(로그 거리, 1.5km 안 깜빡임), 락온은 바깥 고리의 노랑 막대. 위 글자 `RWR 미사일 n 거리 / 락온됨 / 위협 없음`.
- **미션**: 미션 관리자 값(페이즈, 이번 페이즈 목표, 남은 시간, 팀 격추). 미션이 없으면 `미션 없음` / `자유 비행`. **비행**: 기체 위치 변화로 속도(kt) · 고도(ft) · 상승률(fpm) · 방위(HUD와 같은 단위). **조종사**: 번기 · 형식, 콜사인 · 닉네임, 특수무장 · 지원(명단 카드와 같은 문구).

### 6-362. F형 후방석 미사일(WSO) — 시선 락온 · 뒷자리 화면이 발사 · 판정 (`ACO_WsoWeapon`, `ACO_DFUNC_Missile.HeadAim`, `ACO_WsoInstaller`)
- 사용자 결정(2026-11-24): 뒷자리에서 할 일 — 표적 지시(지도가 작고 직접 보기는 흔들림 · 속도감) · 회피 지시(말로 하면 됨) · 플레어(미사일 비동기 · 화면 차이로 낭비)를 거쳐 "뒷자리에서도 미사일을". 방식 A(뒷자리 전용 미사일), 락온 기준 = 뒷자리 사람이 바라보는 방향, 락온 각도 · 성능은 일반 미사일과 같고 VLS처럼 1초 시커 무시, 강화 = 뒷자리 사람의 일반 미사일 강화, 발사는 뒷자리 화면, 탄 수 · 발사 방식은 일반 미사일과 같다(2슬롯), 일반 미사일과 같은 위치에서 나간다. 데스크톱 발사 키는 스페이스(키 입력은 각자 PC라 조종사 발사 키와 겹치지 않는다).
- **모듈**: E형 프리팹 DFUNC_MSL 옆 `WSO_MSL` — DFUNC_MSL 사본(탄체 · 탄 · 슬롯 · 장전 · 락온 각도 · 시간 · 사거리 · 발사 지점 같음). 조종사 다이얼에 넣지 않고 SaccEntity 확장 목록에만(보급 · 재무장 · 리셋 · 폭발 · 탑승 G 이벤트). `HeadAim` 켬: 락온 기준점 · 방향 = 이 화면 머리(HUD · 기수 대신), 조종사 탑승 O 이벤트 무시, 발사 때 SFEXT_O_AAMLaunch 안 부름. 조종사 HUD 참조(표적 표시 · 슬롯 막대 · 잔탄 글자 · CCIP · HUD 기준점)와 날개 미사일 애니메이터는 비웠다 — 날개에 보이는 미사일은 조종사 탄 기준 그대로.
- **켜기**(`ACO_WsoWeapon` — 뒷좌석 화면 아래, F형 부품 묶음): 이 화면의 내가 승객석에 앉아 있으면(0.1초마다 확인) 뒷자리 사람 강화(모듈 UpgradeFamily — 일반 미사일)를 적용하고 `SetWso(true)` — 모듈 Update가 시선 락온 · 오른쪽 트리거(데스크톱 스페이스) 발사. 내리면 `SetWso(false)` + 강화 1(조종사 ACO_VehicleUpgrades와 같은 규칙 — 탄은 늘어난 만큼만 더하고 뺀다). 강화 저장이 늦게 복원되면 다시 맞춘다. Bake는 이 모듈을 조종사 강화 목록(ACO_VehicleUpgrades.Weapons)에서 빼고 WsoWeapon에 진행도를 잇는다.
- **락온 표시**: 표적 마커(ACO_TargetMarkers — 각자 머리 기준 로컬)가 "이 화면에서 쓰는 무장"(IsHudActive)의 락온을 그리므로 뒷자리 화면에도 조종사와 같은 깜빡임 · 마름모 · 빨강 락온이 그대로 뜬다. 락온음은 모듈 소리(뒷자리 화면만). 뒷좌석 비행 정보 화면 아래 줄 `MSL  n RDY  /  남은 탄`(→ 6-363에서 뒷자리 HUD 잔탄 칸 · 장전 막대로 옮김).
- **발사 · 판정**: 발사 이벤트(NetLaunch)를 보낸 사람 = 뒷자리 → 모든 화면이 같은 발사 지점에서 쏘고, 명중 판정 · 피해는 뒷자리 화면(SaccTarget.LastHitByPlayer = 뒷자리 → 작전판 · 개인 점수 · 크레딧 · 킬피드 모두 뒷자리 사람 — SAV는 승객에게도 SF_VehicleName 태그를 단다). 탄 소모는 이벤트로 모든 화면이 같이.
- **시커 무시**(`ACO_Missile.SeekerFreeTime`, 모듈 값 1초 — 받는 쪽 무장 값): 발사 뒤 1초 동안 표적이 시커 각도 밖이어도 놓치지 않고 돈다(VLS 콜드 런치와 같은 규칙 — 표적이 시커 안에 들어오면 그때부터 일반 시커). 선회 속도는 일반 미사일 그대로라 완전히 뒤쪽 표적은 1초 안에 못 돌면 놓친다.

| 상황 | 처리 |
|---|---|
| E형 / 혼자 탄 F형 | 없음(뒷자리에 사람이 없으면 모듈이 꺼져 있다) |
| 뒷자리가 내림 | 락온 해제 · 강화 1. 날아가던 미사일은 계속(판정은 쏜 화면) |
| 쏜 뒤 뒷자리 사람이 나감 | 판정할 화면이 없어 피해 없이 날아감(조종사 미사일과 같은 규칙) |
| 조종사가 내림(뒷자리만 남음) | SAV가 무장을 끈다 — 다시 탈 때까지 못 쏨 |
| 지상 활주 · 물속 | 일반 미사일처럼 못 쏨 |
| 기체 격추 · 리셋 · 보급 | 일반 미사일과 같이 채움 · 초기화 |
| 시선이 기체 안(계기판) | 앞쪽 바깥 표적이 각도 안에 없으면 락온 안 됨 |
| 조종사가 내림(모듈 꺼짐) | 락온 · 락온음(조종석 공용 소리)을 먼저 끄고, 조종사가 다시 타면 ACO_WsoWeapon이 다시 켠다 · 격추 뒤도 같다 |

- **설치 사고(2026-11-24 두 번째 디버깅)**: 뒷좌석 화면을 다시 만들 때 설치 도구가 일반 미사일 값을 `EditorUtility.CopySerialized`로 복사해 U# 숨은 필드(백킹 UdonBehaviour)까지 옮겼다 — 후방석 프록시가 DFUNC_MSL의 UdonBehaviour를 가리켜, 조종사 일반 미사일의 Udon 데이터가 HeadAim 켬으로 덮였다(빌드하면 조종사 기본 미사일이 꺼진다). WSO_MSL을 복제로 다시 만들고 DFUNC_MSL 데이터를 되돌렸다. 설치 도구는 무장 필드만(m_* · _udonSharp* 제외) 복사하고, Setup Check가 두 모듈이 각자 자기 UdonBehaviour를 쓰는지 · 일반 미사일이 HeadAim이 아닌지 본다.
- **에이전트 디버깅(2026-11-24)**: Setup Check [고치기](Ensure)가 사고 상태를 못 고치고 다시 덮어쓸 수 있었다 — 이제 일반 미사일은 이름(DFUNC_MSL)으로 찾고, 두 프록시가 UdonBehaviour를 함께 쓰면 WSO_MSL을 버리고 새로 복제, DFUNC_MSL은 HeadAim을 끄고 자기 UdonBehaviour에 다시 쓴다. 특수무장 설치(`ACO_SpecialWeaponCatalog.FindPrimary`)도 HeadAim 모듈을 일반 미사일로 잡지 않는다(형제 순서가 바뀌어도).

### 6-363. F형 뒷자리 HUD · 전방 카메라 화면 (`ACO_FlightHud` 뒷자리 모드, `ACO_RearCockpit.ForwardCamera`)
- **전방 카메라 안개 · 지면(2026-11-24 사용자 "후방석 카메라 안개 뚫고 보이고 … 지면이 이상하게 보여", "60km 정도로")**: 지면이 깜빡이던 원인은 거리(30km)가 아니라 렌더 텍스처 깊이 16비트 + 가까운 0.4m(5km 앞 깊이 오차 약 1km — 지형 · 바다가 서로 뚫음). 깊이 24비트(DX11은 D32 + 스텐실로 만든다 — 에셋을 그대로 고쳐 화면 머티리얼 연결 유지) · 가까운 1m · 먼 60km(`RearCamDepthBits` · `RearCamNear` · `RearCamFar`). FX 레이어(28 — 안개 돔 · 체적 구름 · 비)는 이제 찍는다: 이 카메라는 뒷자리에 앉은 내 화면에서만 켜지고 머리 몇 m 앞이라 안개 속에 함께 있다(관전 카메라처럼 멀리 있지 않다). 물안개 막(반지름 1.5m) · 캐노피 빗물은 머리 자리라 카메라 뒤 — 안 보인다. 체적 구름 · 바다 경계가 깊이 텍스처를 읽으므로 `ACO_RearCockpit.Start`가 `depthTextureMode = Depth`(관전 카메라와 같다). `RearCockpitCurrent`가 깊이 · 거리 · 레이어도 보므로 Setup Check가 옛 카메라를 다시 만든다(`RebuildRearCockpit` → Bake).
- **전방 카메라 레이어(2026-11-24 에이전트 디버깅)**: UI(5) · PlayerLocal(10) · MirrorReflection(18)에 더해 UiMenu(12) · InternalUI(19) · FxLayer(28 — 머리에 붙는 안개 돔 · 물막 · 비 · 물줄기 화면)도 뺀다. E형 프리팹 카메라에 바로 넣었다(생성기도 같은 값).
- **안 쓰는 코드 정리(2026-11-24)**: 위 화면이 전방 카메라로 바뀌어 남아 있던 예전 비행 정보 글자 코드(`ACO_RearCockpit.FlightText` · `UpdateFlight` · `Wso` · `AirVehicle`, `ACO_WsoWeapon.GetReadySlots/GetAmmo/IsActive`)를 지웠다. Setup Check "뒷좌석 화면이 지금 판인가"는 전방 카메라가 있는지만 본다.
- 사용자 결정(2026-11-24): "제일 위 전방 비행 정보란 빼고 HUD" → 3안(뒷자리 시선 앞 HUD)에 "카메라랑 화면을 넣자", 해상도는 처음 안(256 × 240)보다 조금 높게.
- **뒷자리 HUD**(`ACO_FlightHud`, 로컬): 후방석 미사일이 있는 기체(F형)의 승객석에 앉은 화면이면 앞좌석과 같은 HUD를 내 머리 앞 · 기체 자세로 띄운다(앞을 보면 풍경에 겹침). 헤딩 · 속도(동기화된 기체 속도 — SAV 공기 속도는 조종사 쪽 계산) · 고도 테이프, 피치 래더, 속도 벡터, 상태(GEAR · FLAP · HOOK · 에어브레이크), HP, 추력 막대(엔진 출력), 전파고도, ILS는 그대로. G · 받음각(기어를 내렸을 때)도 보인다(SAV가 동기화 — 사용자 "G랑 받음각도 보여줘", 뒷자리 받음각은 저속 보정 없이 SAV 값). 숨김: 스로틀 글자(입력은 동기화되지 않음), 조종사가 고른 무장 표시 · 피퍼 · W · 로켓 십자 · 지원 경고(이 화면이 모른다) — 기수 십자만. 잔탄 칸 = `> MSL 남은 탄`(후방석 미사일), 장전 막대 = 후방석 미사일 슬롯. HUD 크기 · 밝기 · 색 설정은 그대로 따른다. Bake가 `WsoMissiles`(Vehicles 순서)를 넣고, 조종사 기본 미사일(Missiles)에서 후방석 모듈을 뺀다.
- **위 작은 화면 = 전방 카메라**(뒷좌석 화면 `ForwardCamera`): 기체 기준 (0, 3.35, 6.1) — 캐노피 바로 앞 기수 위(조종석 안이면 조종사 아바타가 가린다), 시야 40°, 렌더 텍스처 384 × 352(화면 비율 — `Generated/ACO_RearForwardCam.renderTexture`), 가까운 면 0.4m · 먼 면 30km, UI(5) · PlayerLocal(10) · MirrorReflection(18) 레이어는 찍지 않는다(뒷자리 눈앞 HUD · 표적 마커가 찍히지 않게). 뒷자리에 앉은 화면에서만 `CameraFrameSkip`(1 = 매 프레임 — 사용자 "그냥 매 프레임") 렌더 — 조종사 · 다른 사람은 비용 0. 예전 비행 정보 글자(`FlightText`)와 그 아래 후방석 미사일 줄은 뺐다(HUD로).
- **설치**: `ACO_AirframeInstaller.RebuildRearCockpit`(뒷좌석 화면만 다시 — F형 부품 목록 교체 + 후방석 미사일 입력 다시) — Setup Check가 예전 판(카메라 없음 · 비행 정보 글자)이면 경고 + [고치기](다시 만들고 Bake). 기체 형식 전체 설치도 같은 화면을 만든다.

| 상황 | 처리 |
|---|---|
| E형 / 조종사 / 다른 사람 | 변화 없음(HUD는 조종사 것 그대로, 카메라 꺼짐) |
| 뒷자리가 내림 | HUD · 카메라 끔 |
| 조종사 없이 뒷자리만 | HUD · 카메라 켬(비행 값은 보임), 미사일은 못 쏨 |
| 늦게 들어와 뒷자리에 앉음 | 앉는 순간 켬 |
| HUD 설정 패널 미리보기 | 그대로(기체 밖에서 시선 앞) |

### 6-350. 적 CIWS 쉬는 시간 12초 (`ACO_SceneBaker.ApplyEnemyCiwsTune`, `CiwsTuneVersion` 3)
- **사용자 결정(2026-11-22)**: "CIWS는 쿨타임을 좀 길게 — 함선 체력도 높고 여러 번 패스해야 해서 애매". 쉼 5.5 → 12초(반응 0.3 · 격추 0.6 · 사거리 900m 그대로).
- 시뮬레이션(`Tools/aco_ciws_sim.py` 규칙, 150회): 첫 일제 사격은 그대로(전함 2발 0.1/2, 4AGM 2.2/4 — CIWS가 한 발씩 받아 낸다), 이어 쏘는 미사일이 쉬는 틈에 들어간다 — 전함 기본 미사일 2발씩 6초마다 ×3: 2.2 → 4.0/6, 풀업 2발씩 3초마다 ×4: 4.1 → 6.0/8, 항모 측면 풀업 4.0 → 6.0/8. 8초는 지금과 거의 같고, 10초는 풀업에만 효과.
- 대상: 함선 · 공용 CIWS 포대(MarkerLabel "CIWS", 플레이어 미사일을 막는 쪽 — 공중 요새 · 랜스 · 육상전함 · 레이저 탑 · 잠수함 포함). LUNA UAV · 가디언 드론 · 아군 호위 대공포는 그대로.
- 씬 값: Tuning `ciws-intercept-3`(판 번호 2 → 3이라 `TuneCiws`가 다시 넣고 씬 덮어쓰기를 지운다).

### 6-351. 전차 · 벙커 범위 피해 저항 (`ACO_MobileUnit` · `ACO_StaticTarget` `ArmorSplashScale`)
- **사용자 요청(2026-11-22)**: "UGB 풀업 1패스(두 발)에 전차가 몇 대든 다 터진다" → 분석(풀업 UGB 375 · 반경 500m: 두 발이 가까이 떨어지면 보통 전차 약 310m 안이 모두 격파 — 150m 간격 전차 조 전체) → "0.5로, 벙커도".
- **규칙**: 탄이 직접 닿지 않았고 폭발 지점이 몸체 콜라이더에서 `ArmorFullRadius`(20m)보다 멀면 범위 피해 × `ArmorSplashScale`(0.5). 거리는 범위 피해 계산과 같은 '가장 가까운 콜라이더 점'.
  - 대상: 전차(`ACO_MobileUnit` 전차 종류 — NPC_Tank), 벙커(`ACO_StaticTarget` "Bunker" — NPC_Bunker). 헬기 · 자주포 · 공장 · 대공포 · SAM · 트럭은 1(그대로).
  - 넣은 곳(범위 피해 4곳 — 쏜 사람/부른 사람 화면, 동기화 없음): `ACO_Ordnance.ApplySplash`(폭탄 · 로켓, 직격 `_directPart` 제외), `ACO_Missile.ApplySplash`(직격 `direct` 제외), `ACO_SupportManager`(지원 폭격), `ACO_CicStrike`(CIC 타격) — 각자 `ArmorSplash(target, best)`.
- **풀업 UGB(375, 반경 500m)로 보통 전차(400)**: 1패스 두 발이면 20m 안에 한 발 + 다른 한 발이 범위 안이어야 격파(예전: 두 발이 약 310m 안이면 모두). 신병(360)은 20m 안 한 발, 또는 두 발이 약 26m 안. 에이스(520)는 20m 안 한 발 + 다른 한 발 약 110m 안. 4발이면 약 310m까지 다시 넓어진다.
  - 한 발 처치 반경(풀업, 보통 전차): LGB 113 → 60m, LAGM 250 → 125m, 4AGM 그대로(직격). 기본(강화 없음) UGB는 원래 전차를 한 패스에 못 잡아 체감 차이가 작다.
- 값: 빌더 `ACO_PrefabBuilder.ArmorSplash`(0.5 — BuildTank · BuildStaticTargetPrefab "Bunker"), Tuning `armor-splash-1`(예전 값 1일 때만, 씬 덮어쓰기 지움).

### 6-354. 받침 기준 조준 포대의 높이각 판정 (`ACO_AAGunSite.InArc`)
- **사용자 질문(2026-11-22)**: "아크버드(공중 요새) CIWS 미사일 요격에 각도 제한이 걸려 있나?" → 6-186의 각도 판정(`InArc`)이 좌우 360°이면 바로 통과해, 받침 기준 높이각(`MountRelativeAim` · MinPitch ~ MaxPitch)을 보지 않았다. 기울여 단 요새 CIWS(윗면 · 배 · 꼬리 8문, 받침 기준 −15° ~ 85°)가 선체 너머 반대편 미사일까지 요격했다(포신은 그쪽을 못 향하는데).
- **수정**: 좌우 360°여도 `MountRelativeAim`이면 높이각을 본다. 요격(`CanIntercept`)과 표적 고르기(사격) 모두 같은 판정 — 요격 판정 = 포신이 향할 수 있는 방향.
- **영향**(받침 기준 조준 포대만, 함선 · 일반 포대는 그대로):
  - 공중 요새 CIWS · 대공포: 달린 면 쪽 반구(받침 평면 아래 15°까지)만 — 아래에서 오면 배 CIWS만, 위에서 오면 윗면 · 꼬리 CIWS만.
  - 육상전함 · 잠수함 CIWS(−5° ~ 85°): 바로 위 5° 원뿔과 갑판 아래는 못 막는다. 주포(−2° ~ 45°)는 45° 위 항공기를 표적으로 고르지 않는다(예전엔 고르고 포신만 멈췄다).
  - 가디언 드론 · LUNA UAV(−85° ~ 85°): 바로 위 · 아래 5° 원뿔만 빠진다. BORDERLESS 레이저 포탑은 원래 좌우 30°라 그대로.
- 프리팹 값 · Bake 변화 없음.

### 6-364. 기체 형식 여러 종 — 실증 메모 (보류, 아직 구현 안 함)

**아이디어**: 슬롯마다 SAV 기체는 하나만 두고, 지금 E/F 스위치(ACO_AirframeVariant)를 N개 형식 스위치로 넓힌다. 형식마다 스크립트가 바꾸는 것: 외형 묶음, 좌석 · MFD · HUD · 지도 위치, 보이는 무장 · 발사 지점, 콜라이더 묶음, 애니메이터, 성능 값. SAV 기체를 형식마다 따로 두면 무겁고 매번 새로 세팅해야 해서 이 방식을 택했다(2026-11-24 사용자). 새 형식에는 판매 중인 시판 모델을 구해 쓴다(외형 · 성능 · 좌석 · MFD 배치 · 콜라이더 · 애니메이션이 E/F와 달라야 함). 비슷한 크기의 전투 · 공격기가 맞다(엔진 수 · 바퀴 구성이 크게 다른 기체는 SAV 기본 세팅이 안 맞을 수 있음).

**실증(2026-11-24, ClientSim 플레이 모드에서만 — 저장 안 함)**: F/A-18 한 대를 XFW 모델(날개폭 15.6m · 길이 20m, F/A-18과 비슷)로 바꿔 갑판 출격 → 공중 → 갑판 → 원래대로.

| 항목 | 한 일 | 결과 |
|---|---|---|
| 외형 | E형 부품 끄고 XFW 붙임 | 됨, 조종석 시점 정상 |
| 좌석 · HUD · MFD · 지도 | 앞 0.8m · 위 0.15m 옮김 | 됨 |
| 콜라이더 | F/A-18 콜라이더 끄고 상자 2개 | 됨 — 관성 약 2.1배 |
| 바퀴 | 주 바퀴를 양쪽 0.6m 벌림 | 갑판에서 3개 모두 닿고 안정(기울기 0.2°) |
| 추력 | 30 → 39(× 1.3, 애프터버너 값도 다시 계산) | 가속 28.3 → 38.2 m/s²(5초 평균) |
| 애니메이터 | 새 애니메이터에 SAV 애니메이터 값 57개 매 프레임 복사 | 2,280번 비교, 어긋남 0 |
| 되돌리기 | F/A-18로 다시 | 좌석 · 바퀴 · 추력 원래대로, 관성은 최대 3% 차이 |

- 애니메이터 복사는 실증 때 에디터 코드로 돌렸다. Udon도 `Animator.parameters` · `AnimatorControllerParameter.nameHash/type` · 해시로 `GetFloat/SetFloat`(Bool · Int 같음)를 지원하는 것을 노드 목록에서 확인 — 형식별 애니메이터는 같은 파라미터 이름만 쓰면 된다.

**구현할 때 꼭 넣을 것(실증에서 나온 주의점)**
1. **관성 · 무게중심**: 콜라이더를 바꾸면 Unity가 관성을 다시 계산해 비행 느낌이 크게 바뀐다(2배). 다시 계산하면 원래 값과도 조금 어긋난다 → 형식마다 관성 · 무게중심을 고정값으로 저장해 넣는다(SAV `SetCoM_ITR`).
2. **SAV가 시작할 때 계산하는 값**: `ThrottleStrengthAB` · `FuelConsumptionAB` · `FullHealth` · `FullFuel` · `VelLiftStart/MaxStart` · 추력편향 Start 값 등 — 성능을 바꿀 때 같이 다시 계산.
3. **강화 기준값**: ACO_VehicleUpgrades가 처음 한 번 기준값(`_base*`)을 저장한다(기본 추력 15 → 강화 30). 형식을 바꾸면 기준값을 새 형식 값으로 다시 잡아야 한다(안 그러면 이전 형식 값에 강화가 곱해짐).
4. **바퀴**: SAV가 시작할 때 바퀴 질량 · 스프링 · 댐퍼에 기체 질량을 곱하고 `VehicleWheelColliders`를 한 번 모은다 → 바퀴는 형식마다 새로 만들지 말고 같은 바퀴를 옮긴다(형식 기어 뼈대로 다시 붙이기). 형식마다 질량이 다르면 바퀴 값도 다시 맞춘다.
5. **좌석 높이**: SAV 좌석이 앉은 사람 눈높이에 맞춰 높이를 조절한다 → 형식별 좌석 위치는 조절 전 기준 위치로.
6. **항모 지점**: 캐터펄트가 무는 지점(DFUNC_Catapult 오브젝트) · 어레스팅 후크 위치도 형식마다 옮긴다. (실증 중 공중 시험의 최대 추력 설정을 남긴 채 캐터펄트 위 출격 지점에 옮겼더니 갑판을 떠나 바다에 빠짐 — 원인 확인 안 함, 추력 0으로 다시 하니 정상.)
7. **그 밖에 형식마다**: 엔진 효과 · 소리 위치, 락온 마커(AAMTarget) · 피격 위치, 데칼 영역(형식별 UV), ACO 충돌 무시 목록, 뒷좌석 화면(복좌 형식만).
8. **전환 조건**: 지금 E/F처럼 조종석이 비었을 때만, 승객은 먼저 내린다. 동기화는 형식 번호 하나(지금 E/F 방식). 형식이 늘수록 기체 하나의 메모리(모델 · 텍스처)가 는다 — 4~5종은 괜찮을 것.

**실증에서 안 해 본 것**: 무장 모형 · 발사 지점 · 데칼 교체(F/A-18 미사일 · 데칼이 그대로 보였음), 원격 화면, 실제 Udon 스크립트 구현.

**진행 순서(할 때)**: ① N형식 프레임워크(형식 프로필: 모델 묶음 · 위치들 · 콜라이더 · 관성 · 애니메이터 · 성능 · 이름 · 복좌 여부 · 도장(6-367 — 도장 행렬 · 무늬 크기 배율 · 영역 마스크))로 바꾸고 E/F를 옮겨 지금과 똑같이 동작하는지 확인 → ② 시판 모델이 생기면 설치 도구로 형식 묶음을 넣고 프로필만 채운다. 상세 설계(프로필 항목 · 동기화 · 예외 표)를 먼저 보여 주고 승인 받은 뒤 구현.

### 6-372. F-35B 저속 모드(STOVL) — 조건 자동 전환 · 실기식 조작 (3단계 구현 2026-11-27 — 아래 §9)

**전제**: 6-364 N형식 틀이 먼저 있어야 한다. F-35B 프로필에만 붙는 부품(`ACO_StovlControl`)이고 E/F에는 없다. SAV는 고치지 않는다.

**결정된 것(2026-11-27 사용자)**: SAV 추력만으로 호버(따로 힘 안 더함). 버튼 없이 조건으로 전환. 저속 모드에서 피치 = 오르내리기, 스로틀 = 앞뒤 속도, 롤 = 좌우 미끄러지기(실제 F-35B식). 스로틀 최저 = 정지, 뒤로 가기 없음. 경계 숫자는 테스트하면서 맞춘다. 엔진이 멈추면 보조가 꺼지고 떨어진다.

#### 1. 모드와 전환 조건

| 모드 | 들어가는 조건 | 나가는 조건 |
|---|---|---|
| 일반 비행 | 속도 > `ExitSpeed`(220 km/h) | 아래 저속 모드 조건 |
| 저속 모드 | ① 지상(바퀴 닿음) + 속도 < `EnterSpeed`(180) **또는** ② 공중 + 속도 < 180 + 스로틀 최저(5% 이하) + G < 3 + 자세(롤 ±60° · 피치 ±45° 안) 1초 유지 | 속도 > 220 |

- 들어가는 속도(180)와 나가는 속도(220)를 다르게 해서 경계에서 왔다갔다 하지 않는다.
- 전환은 `BlendTime`(1.5초) 동안 조작 · 보조 세기를 섞는다.
- 출격 · 리스폰 · 탑승 시 지상에 멈춰 있으면 바로 저속 모드.

#### 2. 저속 모드 조작(플레이어 의도 → 목표값)

| 입력 | 목표 | 값(시작점, 조정) |
|---|---|---|
| 스로틀 0~5% | 앞 속도 0(정지 · 호버) | — |
| 스로틀 5~90% | 앞 속도 0 → `HoverMaxSpeed` 비례 | 160 km/h |
| 스로틀 90~100% | **가속 구간**: 속도 제한 없이 노즐을 뒤로 돌려 최대 추력 → 220을 넘으면 일반 비행 | — |
| 피치(당김/밂) | 상승 · 하강 속도, 가운데 = 고도 유지 | ±8 m/s |
| 롤 | 기체를 기울여 좌우로 미끄러짐 | 최대 20° · 15 m/s |
| 요 | 제자리 회전 | 30°/s |

- 스로틀 90% 위에서 일반 비행으로 넘어가면 스로틀 뜻이 "출력"으로 바뀌어도 이미 높은 위치라 끊기지 않는다. 반대로 공중에서 스로틀 최저로 들어오면 목표 속도 0이라 그대로 감속해 멈춘다.
- 노즐 각도는 자동: 정지 90° → 속도 · 가속 요구에 따라 0°까지. 피치 자세는 수평 근처(+3°)로 잡는다.

#### 3. 동작 장면

- **수직 이륙**: 멈춘 채 조종간 당김 → 노즐 90°, 떠오름.
- **STO**: 스로틀 밂 → 갑판 위를 달리며 노즐이 올라감 → 당기면 짧게 뜸 → 계속 가속하면 일반 비행.
- **호버 진입**: 공중에서 스로틀 최저로 감속 → 180 아래에서 1초 뒤 저속 모드 → 멈춰 떠 있음.
- **착륙**: 조종간 밂 → 지면 · 갑판 `SurfaceSlowHeight`(10 m) 안에서는 하강을 `TouchdownRate`(3 m/s)로 제한 → 닿으면 스로틀 최저일 때 제자리 정지.
- **움직이는 항모**: 아래로 쏜 레이가 항모(갑판 콜라이더)에 닿으면(60 m 안) 목표 속도에 항모 속도를 더한다. 들어오고 나갈 때 1초 동안 섞어 튀지 않게 한다.

#### 4. 구현 방식(실증으로 확인할 것)

**SAV 추력만 쓴다(2026-11-27 사용자)** — 리지드바디에 따로 힘을 더하지 않는다. 크루즈 · 고도 유지 DFUNC처럼 SAV 입력값만 바꿔 넣고, 실제로 기체를 미는 건 SAV의 추력 · 노즐 방향 · 추력편향이다.

- **제어 계산**: 목표 속도(앞뒤 · 상하 · 좌우)와 지금 속도의 차이로 필요한 가속을 구한다 → 기체 기준 "앞 성분 · 위 성분"으로 나눠 **노즐 각도 = atan2(위, 앞)**, **스로틀 = 필요한 추력 크기 ÷ (최대 추력 × `VTOLThrottleStrengthMulti`)**. 중력은 위 성분에 더한다. 좌우는 목표 기울기(롤)로 추력이 옆으로 기울어 생긴다. 자세(피치 +3° · 롤 목표 · 요 속도)는 PD 제어로 조종간 값을 만든다 — 저속에서는 SAV 추력편향(`VTOLPitch/Yaw/RollThrustVecMulti`)이 자세를 잡는다.
- **값을 넣는 길**: 크루즈 · 고도 유지가 쓰는 `ThrottleOverridden` · `JoystickOverridden`은 켜면 조종사 입력을 못 읽는다(오버라이드 중에는 SAV가 `PlayerThrottle`도 덮어쓰고, VR 조종간 값은 SAV 안의 지역 변수라 밖에서 못 읽음 — 고도 유지가 조종간을 잡으면 꺼지는 이유). 그래서:
  - SAV가 `Update`에서 만든 조종사 입력 `PlayerThrottle`(스로틀) · `RotationInputs`(조종간)을 `LateUpdate`에서 "의도"로 읽는다.
  - 같은 `LateUpdate`에서 계산 결과로 `ThrottleInput` · `RotationInputs` · `VTOLAngleInput`을 넣고 SAV `SetRotInputs`를 불러 조종 세기를 다시 계산 → 다음 `FixedUpdate`에서 SAV가 그 값으로 민다. `PlayerThrottle`은 건드리지 않으니 다음 프레임에도 조종사 스로틀이 그대로 읽힌다.
  - VR · 데스크탑 · 패드 입력은 SAV가 이미 처리한 값이라 따로 읽지 않는다.
  - 안 되면 대안: 오버라이드 플래그를 켜고 입력을 직접 읽기(데스크탑 키 · VR 조종간 계산을 옮겨야 해서 큼).
- **추력 여유(프로필 값)**: 노즐 90°에서 스로틀 약 60%로 떠 있도록 F-35B 프로필의 추력 · `VTOLThrottleStrengthMulti`를 맞춘다. Setup Check가 "호버 스로틀"을 계산해 85%를 넘으면 경고. 애프터버너 없이(`VTOLAllowAfterburner` 끔).
- **착지 하강 제한**: 추력으로만 멈춰야 하므로 고도에 따라 하강 목표를 미리 줄인다(멈출 수 있는 속도 = √(2 × 남는 추력 가속 × 높이), 최대 `TouchdownRate` 3 m/s). 지면 효과는 SAV `VTOLGroundEffectStrength`.
- **노즐 표시 · 동기화**: SAV 애니메이터 노즐 값이 원격에도 동기화될 것으로 보고(사용자) 실증에서 확인. 안 되면 `[UdonSynced] byte` 노즐 각도(0.25초 간격) 추가.
- **랜딩기어**: 저속 모드 + 고도 30 m 아래 + 하강 중이면 자동으로 내린다(SAV 기어 DFUNC 호출).
- **HUD**: F-35B HUD에 `STOVL` 표시 · 목표 속도 · 상승/하강 속도 · 노즐 각도. 모드가 바뀔 때 짧은 소리. 문구는 키(`hud.stovl` 등)로.

#### 5. 예외

| 상황 | 처리 |
|---|---|
| 공중전에서 선회하려고 감속 | 스로틀 최저 · G < 3 · 1초가 다 맞아야 들어감 → 선회 중에는 안 들어감 |
| 스로틀을 올린 채 저속 실속 | 저속 모드 안 들어감(SAV 일반 실속) — 스로틀을 내리면 들어감 |
| 뒤집힌 자세 · 급강하 중 감속 | 자세 조건(롤 ±60° · 피치 ±45°)이 맞을 때까지 기다림 |
| 엔진 정지 · 연료 0 · 파괴 | SAV 추력이 0이 되니 따로 처리 없이 떨어짐(결정). 제어는 계속 값을 넣지만 효과 없음 |
| 추력으로 못 따라가는 요구(급하강 · 급가속) | 목표를 추력 한계 안으로 자름 → 반응이 느려질 뿐 튀지 않음 |
| 호버 중 피격 | 보통 피격과 같음 |
| 호버 중 조종사가 내림 · 탈출 | 제어 끔 → SAV 기본대로(떨어짐) |
| 조종사가 바뀜 · 소유권 이동 | 모드는 조종사 로컬. 새 조종사가 조건으로 다시 판단 |
| 갑판 가장자리를 벗어남 | 항모 속도를 1초 동안 빼며 섞음 |
| 기어를 올린 채 낮게 하강 | 30 m 아래에서 자동으로 내림 |
| 착지 직후 튐 | 하강 제한 + 닿은 뒤 0.5초 동안 스로틀을 천천히 내림 |
| 캐터펄트 위로 이동 | F-35B 프로필은 캐터펄트 · 후크 없음(6-364 프로필 값) |
| 애프터버너 | 저속 모드에서는 끔, 일반 비행에서만 |
| 추력 강화 | SAV 추력이 커지니 호버 스로틀이 낮아지고 반응이 빨라짐 — 제어가 최대 추력을 매번 읽어 자동으로 맞춤 |
| 늦게 들어온 사람 | 동기화된 노즐 각도로 모습만 맞춤(조작은 조종사만) |
| 호버 중 무장 | 허용(아케이드). 바꿀 수 있음 |
| E/F | 부품이 없어 영향 없음 |

#### 6. 진행 순서

1. **실증(플레이 모드, 저장 안 함)**: E 기체를 대역으로 SAV VTOL을 켜고 LateUpdate로 값 넣기 · SAV 추력만으로 호버 · 앞뒤 · 미끄러짐 · 항모 위 호버 · 노즐 원격 동기화 확인.
2. 6-364 틀 → F-35B 프로필이 생긴 뒤 `ACO_StovlControl` 구현 · 설치 도구 · Setup Check(F-35B VTOL 설정 · 호버 스로틀 계산).
3. HUD · 문구(3개 언어) · 체크리스트.

숫자(`EnterSpeed` 180 · `ExitSpeed` 220 · `HoverMaxSpeed` 160 · 상승 ±8 · 미끄러짐 15 · `TouchdownRate` 3 · `BlendTime` 1.5 · 호버 스로틀 목표 60%)는 모두 공개 필드로 두고 테스트하며 맞춘다.

#### 7. 들어온 모델 확인(2026-11-27, HHI HF-35B — `Assets/HHI/HF-35B`, gitignore로 커밋 안 됨)

- **구성**: SAV 완성 기체 프리팹 5종(무장 없음 · 공대공 · 공대공 스텔스 · 공대지 · 공대지 스텔스) + 정지 모델 2종 + 조작 설명 보드. 크기 약 10.5 × 15.1 m(E는 13.2 × 18.1). 삼각형: 정지 모델 52.7만 · 비행 프리팹 59.8만(E 25만의 약 2배), LODGroup 1개 · 저폴리 fbx 있음. 원본 텍스처 8K/4K, 임포트 2048 제한.
- **SAV 값**: 추력 17 · AB 1.1배 · AB 지점 0.8 · 질량 19000 · MaxGs 25 · VTOL 추력 0.7배 · 노즐 0~90° · 90°/s · VTOL 조작 상실 120 · 지면 효과 0.14 · 추력편향(VTOL) 피치 0.3 · 요 0.3 · 롤 0.07. → 노즐 90°에서 AB 없이 최대 11.9 m/s², 호버 스로틀 약 66%(여유 21%). 6-372의 "60% 목표"와 거의 맞음. 롤 추력편향 0.07은 호버 중 롤이 약할 수 있음(실증에서 확인).
- **호버 기믹 `DFUNC_Hover`(HHI 제작)**: 버튼(DFUNC)으로 켬. 공중 + 노즐을 손으로 90°±8°에 맞췄을 때만. 조종간 앞뒤 = 앞뒤 이동(최대 3 m/s) · 롤 = 옆 이동 · 비틀기 = 방향, 스로틀 손 밀고 당기기(데스크탑 Shift/Ctrl) = 오르내리기 ±2 m/s(SAV `ThrottleOverride` — SAV 추력). 앞뒤 · 옆 이동과 자세는 리지드바디에 직접 힘 · 토크(`AddForce` · `AddTorque`)를 더함 → 6-372 "SAV 추력만" 결정과 다름. 실행 순서(SAV 5 → 10)로 SAV가 읽은 조종간 값을 가로채고 0으로 지우는 방식 — 6-372 입력 읽기와 같은 원리가 실제로 동작한다는 근거. 조종석 STOVL 표시용 애니메이터 값 4개(`side/move/turn/alt input`).
- **노즐 동기화**: `DFUNC_VTOLAngle`이 들어 있고 애니메이터에 `vtolangle`이 있음 → 원격 노즐 동기화는 SAV 기본 기능으로 해결(사용자 예상대로).
- **애니메이터**: 파라미터 이름이 SAV 표준(`gearup` · `vtolangle` · `throttle` · `engineoutput` …) + 추가(`hashigo` · `probe` · STOVL 입력 4개), 레이어 41개 → 6-364 애니메이터 복사가 그대로 맞음.
- **그 밖에**: `DFUNC_Hook` · `DFUNC_AltHold` · `DFUNC_Cruise` · `DFUNC_Limits` 포함(F-35B 프로필은 후크 끔). 꺼져 있는 파이런 묶음 하나가 밈 이름(`野獣先輩`)이라 설치 때 빼거나 이름을 바꾼다.
- **쓰는 것 / 안 쓰는 것**: 모델 · 애니메이터 · 노즐 동기화 · SAV 값(프로필 시작값) · 입력 가로채기 방식 · STOVL 표시 애니메이터 값은 쓴다. `DFUNC_Hover`는 그대로 쓰지 않고 `ACO_StovlControl`(조건 전환 · SAV 추력만)로 대신한다.
- **실증 순서 바뀜**: 비행 프리팹이 완성된 SAV 기체라 E 대역 없이 이 기체로 바로 플레이 모드 실증 가능(6-364 틀 전에).

#### 8. 실증 결과(2026-11-27, ClientSim 플레이 모드 — 저장 안 함, 실증 스크립트는 휴지통으로)

**방법**: HF-35B 비행 프리팹을 플레이 중에 꺼내면 Udon이 시작되지 않아(아래 주의 1) E 기체를 대역으로 씀. E에 F-35B 값(추력 17 · 엔진 반응 4.5 · 줄어드는 속도 0.5 · VTOL 추력 0.7배 · VTOL 추력편향 0.3/0.3/0.07)을 넣고, 임시 MonoBehaviour(LateUpdate, 실행 순서 100)가 6-372 제어식으로 SAV `ThrottleInput` · `VTOLAngleInput` · `RotationInputs`(+`SetRotInputs`)만 넣음. 리지드바디에 힘 · 토크 추가 없음. 조종사 입력 대신 시험 입력값을 넣음(입력 가로채기 자체는 HHI `DFUNC_Hover`가 같은 원리로 동작).

| 시험 | 결과 |
|---|---|
| 400 m 정지 호버 | 고도 ±1 m 유지, 호버 스로틀 **65%**(계산 66%), 피치 3° 유지 |
| 앞으로(목표 23.5 m/s) | 0 → 20.7 m/s, 노즐 63° → 80°, 고도 유지 — 남은 오차 약 3 m/s |
| 정지(스로틀 0) | 20.7 → 0 m/s 약 7초, 기수 15° 들어 감속, 고도 유지 |
| 상승(목표 4 m/s) | 2초 만에 4.0 m/s 유지 |
| 옆 미끄러짐(목표 7.5 m/s) | 8.3 m/s, 롤 14~18°로 기울었다 돌아옴 — 롤 방향 맞음 |
| 제자리 회전(15°/s) | 따라가지만 끝난 뒤 방향이 ±10~15° 흔들림(요 감쇠 부족) |
| 가속 구간(스로틀 95%) → 일반 비행 | 6.8초 만에 220 km/h 넘어 일반 비행, 고도 손실 2 m |
| 일반 비행 감속 → 저속 모드 | 180 km/h 아래에서 들어갔지만 그 전에 이미 실속(초당 24 m 낙하), 들어간 뒤 회복까지 약 180 m 손실 |
| 갑판 수직 착륙(하강 2.4 m/s) | 일정하게 내려와 지면 효과로 1.7 m/s까지 줄며 부드럽게 닿음(체력 100) |
| 갑판 수직 이륙(상승 4 m/s) | 2.5초 만에 떠서 4 m/s로 상승, 놓으면 52 m에서 멈춤 |

**고칠 것(구현 때 반영)**
1. **노즐 각도에 기체 피치 빼기**: 노즐은 기체 기준이라 기수를 3° 든 만큼 추력이 뒤로 기울어 계속 0.8 m/s 뒤로 밀림 → 노즐 = 목표 각도 − 지금 피치.
2. **고도 유지**: 상하 입력이 0이면 그때 고도를 잡아 위치로 유지(지금은 속도만 맞춰서 초당 0.1~0.5 m씩 떠오름).
3. **요 감쇠**: 요 D를 키우거나 P를 낮춤(회전 뒤 흔들림).
4. **앞뒤 속도 적분**: 목표 속도에 못 미치는 3 m/s를 적분으로 채움.
5. **저속 모드 들어가는 속도 올리기**: 180 km/h에서는 이미 실속 중이었다 → 들어가는 속도를 실속 전으로(시작점 260 km/h · 나가는 속도 300 km/h로 다시 맞춤), 또는 "초당 10 m 넘게 떨어지면 바로 들어감" 조건 추가. F-35B 양력 값으로 다시 확인.
6. **엔진 반응**: E 기본값(줄어드는 속도 0.1)이면 스로틀을 내려도 추력이 늦게 줄어 고도가 크게 출렁임(처음 시험에서 +10 m/s 넘게 튐). F-35B 값(0.5)에서는 괜찮았다 — 프로필 값으로 0.5 이상 유지, Setup Check 경고.
7. **착지 뒤 스로틀**: 갑판에 닿은 뒤에도 0.39로 남아 천천히 밀림 → 닿고 하강 입력이면 0.5초 동안 최저로 내림.

**실증에서 나온 주의점**
1. **HF-35B 프리팹은 이 프로젝트에서 그대로는 Udon이 안 돈다**: 컴파일된 Udon 프로그램 연결이 제작자 프로젝트 것이라 "Could not load the program"(54개 모두). 장면에 놓고 U# 데이터를 다시 쓰면(설치 도구가 E 프리팹에 넣을 때) 해결될 것 — 우리는 SAV를 새로 쓰지 않고 모델만 옮기므로 직접 문제는 아님.
2. **노즐 원격 동기화는 저절로 안 된다**: `DFUNC_VTOLAngle`은 조종사가 손이나 키로 노즐을 움직일 때만 `RequestSerialization`을 하고, VR에서 선택하지 않으면 SAV 노즐 값도 읽지 않는다 → 자동 노즐은 다른 사람 화면에서 멈춰 보임. `ACO_StovlControl`에 `[UdonSynced]` 노즐 값(0.25초 간격)을 두고, 원격에서는 `DFUNC_VTOLAngle`의 목표값(`NewVTOLAngle`)에 넣어 부드럽게 움직이게 한다(2인 테스트로 확인 필요).
3. **항모는 움직이지 않는다**: 갑판 위치가 그대로 → "항모 속도 맞추기"는 필요 없음(빼도 됨).

#### 9. 3단계 구현(2026-11-27, 사용자 "ㄱㄱ" — 캐터펄트 · 후크 빼기와 진입 260/300 km/h 승인)

- **`ACO_StovlControl`**(U#, Manual 동기화, 실행 순서 10): `Profile_F35B/ACO_Stovl`(늘 켜짐 — 노즐 동기화를 받아야 해서 모델 안이 아님), SaccEntity 확장 목록에 등록. 지금 형식의 프로필이 `Stovl`일 때만 동작.
  - 입력: SAV가 LateUpdate(순서 5)에서 만든 `PlayerThrottle`(÷ AB 지점 — 노즐이 내려가면 AB가 막혀 최대가 AB 지점) · `RotationInputs`를 의도로 읽음. 부호: S(당김) = 위, D = 오른쪽 미끄러짐, E = 오른쪽 회전.
  - 출력: `ThrottleInput` · `VTOLAngleInput` · `RotationInputs` + `SetRotInputs()`. 공중 진입은 `BlendTime` 1.5초 동안 조종사 값과 섞음, 지상 진입은 바로.
  - 모드: 지상 + 260 km/h 미만 → 바로. 공중: 260 미만 + 스로틀 최저 + G < 3 + 롤 ±60 · 피치 ±45를 1초 유지, 또는 스로틀 최저로 초당 10 m 넘게 떨어지면 바로(300 미만). 300 km/h 넘으면 일반 비행(노즐 앞으로).
  - **2026-11-28 변경(사용자 "140 kt는 너무 느리다 — 그 전에 실속", 켜짐 · 꺼짐만 +60 kt)**: 들어감 **200 kt(370 km/h, 102.9 m/s)** · 나감 **222 kt(411 km/h, 114.2 m/s)**. 저속 모드 최대 앞 속도(`HoverMaxSpeed`)는 86 kt(160 km/h) 그대로(호버 · 착함용과 일반 비행 구분). 지상에서는 200 kt 아래면 저속 모드라 일반 이륙 활주도 222 kt 넘을 때까지 저속 모드(스로틀 90% 넘으면 가속 구간이라 이륙은 됨 — 노즐이 앞으로 다 돌아오는 시점만 늦어짐). 스크립트 기본값 · E 프리팹 값 모두 바꿈.
  - **2026-11-28 가속 구간 고침(사용자 "수직 이착륙 뒤 가속해도 통상 비행으로 못 들어간다")**: 나감 속도를 222 kt로 올린 뒤 가속 구간이 372 km/h까지 가다 300 km/h에 멈췄다 — 날개 양력이 생겨 뜨면 고도 유지가 스로틀(엔진)을 0까지 줄여 앞 추력도 없어졌고, 위 가속 아래 한계(−4 m/s²) 때문에 노즐이 18° 밑으로 못 갔다. → 가속 구간은 엔진 최대(애프터버너 지점 바로 아래) 고정, 오르내림은 노즐 각도로만(위 가속 아래 한계 −9.81 — 양력이 무게를 받치면 노즐 0°). ClientSim(300 m 호버 → 스로틀 최대): 약 12초 만에 414 km/h로 일반 비행, 고도 +13 m.
  - **2026-11-28 F-35B 실속 · 추력편향 · E/F 기본 무장(사용자 "35 스톨이 너무 쉽게 걸린다 — 양력도 올려줘, 통상 비행엔 추력편향 안 먹히게")**:
    - 양력: 프로필 Lift · MaxLift를 E 값(0.00016 · 16 — HF는 0.000075 · 6, 절반이라 같은 G에 받음각이 커져 실속각 25°에 금방 닿았다), 속도 양력은 HF · E 중 큰 것, 공기 저항은 HF 그대로.
    - 추력편향: SAV는 VTOL 기체에서 노즐이 조금이라도 내려가 있으면 저속 모드 추력편향을 섞고, 아니면 시작값(하이알파 강화 포함)을 쓴다 → `ACO_StovlControl`이 일반 비행(저속 모드 아님 — 나오는 중 포함)에서 SAV Update 뒤 피치 · 요 · 롤 추력편향을 0으로 덮는다. 기동성 8단계 이상 하이알파 추력편향도 F-35B 일반 비행에서는 쓰지 않는다. ClientSim: 호버 0.28 → 가속 중 줄고 → 417 km/h 일반 비행부터 0.
    - E/F 기본 무장: F-35B 설치가 원래 꺼진 `FA-18F/pyron`(모델 기본 무장 외형)을 E/F 프로필 '켜는' 목록에 넣어 E/F 적용 때 켜졌다 → 원래 꺼진 것은 넣지 않고 예전 것도 뺀다.
    - 조종석 지도: F-35B에서 검은 테두리(`ACO_CockpitMap/Bezel`)를 숨기고 화면(Sea) 크기로 칸 높이에 맞춤(`MapFitMargin` 3.5 mm), FLT DATA 열을 조금 오른쪽으로.
    - 충돌체 · 리프트 팬 먼지(2026-11-28 사용자 "기총을 쏠 때 자기 콜라이더에 부딪힌다", "리프트팬 파티클 위치가 이상"): 동체 상자(y 0.905부터)가 동체 아래 건포드 총구(y 0.95)와 리프트 팬 먼지 발사점을 품고 있었다 — 조종사 탄 파티클은 기체 레이어 17과 충돌한다. → 동체 상자를 총구 + 15 cm(1.10)에서 나눠 위 상자는 전체 길이, 배 상자는 총구 30 cm 뒤부터 꼬리까지(`SplitBodyForGun`). 리프트 팬 아래바람 먼지(`vtolbrast` — 안 보이는 입자가 닿은 곳에 먼지 서브 이미터)는 기체 레이어 17을 무시(먼지가 배 밑이 아니라 지면 · 수면에). ClientSim: 총구가 자기 충돌체 밖 · 앞 12 m 경로에 자기 충돌체 없음.
    - 2차 다듬기(2026-11-28 사용자 "vtolbrast2가 90도 돌아가 있고, F18 HazeParticle이 켜진 채, 조종석에서 지도가 흰 선을 빠져나가고, 35 본체에 도색이 안 먹힌다"):
    - 헐넘버 · 킬마크 크기(2026-11-28 사용자 사진 "35의 헐넘버랑 킬마크는 조금 작게"): `ACO_F35BMarks` 헐넘버 E 판의 55%(`HullScale`) · 앞 유리 바로 아래로(자리 y −5.0 → −4.80, 높이 −0.35 → −0.20), 킬마크 65%(`KillScale`, 뒤 끝 기준으로 줄어든다). E/F 판은 그대로.
      - 도장: F-35B 모델이 꺼졌다 켜지면(형식 전환 · 리스폰) 그 애니메이터가 다시 묶이며 본체 프로퍼티 블록을 자기 값(발광색)만 남기고 덮어 도장 무늬 · 색이 0이 됐다(ClientSim: 모델 끄고 켜면 _Mode 8 → 0). → `ACO_AnimatorMirror.Paint` — 켜질 때 2프레임 뒤 `ACO_VehiclePaint._Reapply()`(설치 도구가 잇는다). 확인: 끄고 켜도 _Mode 8 유지.
      - E 엔진 불꽃 · 열기: `AB.L` · `HazeParticle.L`이 F-35B 숨김 목록에서 빠져 있었다(.R만) → `AB.*` · `HazeParticle*` 모두. 확인: F-35B 4개 꺼짐, E로 돌아오면 4개 켜짐.
      - 리프트 팬 먼지(vtolbrast2): 원뿔 축이 기체 앞뒤로 누워 세로 부채꼴(높이 폭 11 m)로 퍼졌다 → 모양 회전 X 90°(수평 원판, 높이 폭 0.8 m — 방위 270° · 19°에서 같음).
      - 지도: 조종석 눈(화면보다 약 35 cm 위 · 40 cm 뒤 — 약 40° 내려다봄)에서는 화면 몇 mm 앞의 지도가 아래로 밀려 보여 칸 선을 넘었다 → 여백 3.5 → 7 mm, 3 mm 위로(`MapFitMargin` · `MapParallaxUp`). 조종석 눈 렌더로 칸 선 안 확인.
  - 실증 고칠 것 반영: 노즐 = 원하는 추력 각도 − 지금 피치(1) · 조종간을 놓으면 그 고도를 잡아 유지(2) · 요는 P 2 · D 2.5로 따로(3) · 앞 속도 적분 0.3(4) · 지상에서 스로틀 최저면 엔진 최저 · 노즐 아래(착지 뒤 밀림 없음, 7). 항모 속도 맞추기는 뺌(항모가 안 움직임).
  - 지상(조종간 당김 없음): 스로틀 최저 = 멈춤, 올리면 노즐 0°로 달린다(STO) — 당기면 뜬다. 지상 회전 · 브레이크는 조종사 입력 그대로.
  - 착지: 아래 지면 · 갑판 · 물 높이를 0.1초마다 레이로 잼(자기 기체 콜라이더 건너뜀, SAV 지면 감지 층 + 물). 하강 허용 = 3 m/s + √(2 × 3 × (높이 − 10)). 30 m 아래로 내려가면 착륙장치 자동(2초마다 확인).
  - 노즐 동기화: `[UdonSynced] byte`(0.25초 간격, 조종사가 오너), 원격은 SAV `VTOLAngle`을 노즐 회전 속도로 따라감(E 기체에 `DFUNC_VTOLAngle`이 없어서).
  - 다른 형식으로 바뀌면 노즐을 0으로(VTOL 켜고 끄기 · 추력편향은 기체 형식 스위치가 프로필 값으로 다시 씀).
- **캐터펄트 · 후크 없음**(프로필 `HasCatapult` · `HasHook` 끔): `ACO_DFUNC_Catapult.Blocked`(제어가 켬 — 걸리지 않음), 후크는 SAV라 고치지 않고 내리면 1초 안에 다시 올림. HUD는 HOOK 줄을 숨김.
- **프로필**: `VTOLEnabled` 켬, `VTOLAllowAfterburner` 끔, `Stovl` 켬.
- **HUD**(`ACO_FlightHud.Stovls` — Bake 연결): 저속 모드면 상태 글자에 `STOVL` · `NOZ 각도` · `VS 상승/하강 m/s`(다른 HUD 글자처럼 영어 약어).
- 숫자는 모두 공개 필드 — 플레이 테스트로 맞춘다.
- 크루즈 · 고도 유지 DFUNC(SAV 오버라이드)를 저속 모드에서 켜면 스로틀을 서로 덮어쓴다 — 저속 모드에서는 쓰지 않는 것으로(필요하면 나중에 막음).
- **플레이 시험으로 고친 것(ClientSim, 2026-11-27)**:
  - 감속: 원하는 추력 각도가 90°를 넘으면 노즐도 끝까지 뒤로(전에는 기수만 들어 25 → 12.6 m/s에 10초 → 이제 24 → 1.4 m/s에 7초).
  - 고도 유지는 오르내림이 초당 1 m 아래로 멈춘 뒤에 잡는다(떨어지며 들어오면 들어온 고도까지 70 m를 되올라갔다).
  - 지면 · 갑판 5 m 안 + 조종간 중립 + 스로틀 최저면 고도를 잡지 않고 초당 1.5 m로 내려앉는다(`SettleHeight` · `SettleRate`).
  - 출격 높이: 갑판 지점이 E 기준(E는 캐터펄트가 높이를 다시 맞춤)이라 F-35B는 바퀴가 갑판 속 0.8 m에 묻혀 동체로 얹혔다 → `SFEXT_O_VehicleTeleported`에서 캐터펄트 없는 형식은 바퀴 바닥이 갑판에 닿게 올린다(`Wheels`).
  - 갑판 지상 이동 속도 제한(`ACO_VehicleAutomation.LimitDeckTaxi`)은 F-35B일 때 끔(`Stovl` 연결) — 짧은 활주 이륙이 갑판에서 가속해야 한다.
- **시험 결과(마지막 판)**: 출격 → 바퀴로 갑판에 서서 엔진 최저 · 노즐 90°. 초속 15 m로 떨어지는 상태에서 들어감 → 약 9초에 멈추고 그 고도 ±7 m. 스로틀 50% → 24 m/s, 고도 ±1 m. 정지 7초. 스로틀 100% → 8초 만에 300 km/h 넘어 일반 비행, 고도 손실 약 5 m(2회차). Udon 멈춤 없음.
- **회전 · 표시 조정(2026-11-27 사용자 — "롤이 강하고 피치가 약함", "HUD에 호버 목표치가 나옴")**:
  - SAV는 시작할 때 켜진 충돌체로 관성을 계산해 고정하고(`SetCoM_ITR` — `inertiaTensor = inertiaTensor`) 다시 계산하지 않는다 → F-35B도 E 관성(피치 240,767 · 롤 24,184). 회전 힘은 `ForceMode.Force`(질량 곱)라 반응 = 세기 ÷ 관성. HF 세기(피치 4 · 롤 160)는 HF 관성(187,751 · 29,388)용이라 E 관성과 섞으면 E 대비 피치 40% · 롤 2.7배였다. F-35B 충돌체(상자 2개)로 다시 계산하면 롤 관성이 E의 2.7배라 쓰지 않음.
  - → 회전(조종 세기 · 일반 비행 추력편향)은 **E 값**(피치 10 · 요 2 · 롤 60, 추력편향 0)으로. 추력 · 노즐 · 저속 모드 추력편향(0.3/0.3/0.07)은 HF 그대로. 플레이 시험: 호버 · 전진(24.5 m/s, 고도 ±1 m) · 정지 7초 그대로, 떨어지며 들어갈 때 롤이 ±19°까지 흔들렸다 4초에 가라앉음.
  - 추력 강화: `ACO_VehicleUpgrades`가 SAV `ThrottleStrength`를 키우고 제어가 매 프레임 그 값으로 필요한 스로틀을 계산 → 강화하면 호버 스로틀이 자동으로 낮아진다.
  - 표시: SAV `ThrottleInput`은 엔진을 실제로 미는 값이라 저속 모드에서 제어가 써야 한다 → 표시만 나눔. HUD `THR` = 조종사 입력(저속 모드에서는 `PlayerThrottle` ÷ AB 지점 → 0~100%), 계기판 ENGINE PW(숫자 · 바늘) = 실제 엔진 출력(`engineoutput` — 컨트롤러 복사본의 throttleslider 층 시간 값을 바꿈).
- **경고 · 기어 · 표시(2026-11-27 사용자)**:
  - 실속 음성(ACO_VoiceWarning STALL — 기어 올림 · 공중 · 55 m/s 미만이면 울림)이 호버 중 계속 울렸다 → 저속 모드 중에는 STALL만 끈다(PULL UP · ALTITUDE는 그대로).
  - 기어: 기어를 올린 채 갑판에 내려앉으면 동체로 얹혀 바퀴가 갑판 속 · SAV 지면 감지 레이가 갑판 속에서 시작해 지상으로도 안 잡혔다("기어 넣은 상태에서 타면 이상해") → 지면 · 갑판 3.5 m(무게중심 기준, 기어로 서면 ≈2.2) 안 · 30 m/s 미만이면 올라간 기어를 자동으로 내리고, 멈춰 있으면 3프레임 뒤 바퀴 바닥이 갑판에 닿는 높이로 들어 올린다(`AutoGear` · `LiftOntoWheels` — 출격 높이 맞추기와 같은 계산). 저속 모드로 30 m 아래에서 내려가면 내리는 것도 같은 곳.
  - HUD: 가운데 아래(ICLS 글자 위) 노란 굵은 `STOVL`(`ACO_FlightHud.StovlText` — HUD 색 설정을 따르지 않게 AllTexts에서 뺌, 생성기 판 7). 들어가는 중(조작 섞는 1.5초) · 나오는 중(노즐이 앞으로 돌아가는 동안) 깜빡임(`ACO_StovlControl.Transitioning`). 상태 목록의 초록 STOVL 줄은 빼고 NOZ · VS 줄은 남김.
  - 무장창 무장 수: 한 번에 4발을 장전하는 무장(모듈 `SlotCount` ≥ 4 — 4AGM · 4AAM)만 바깥쪽 문까지 4발, 나머지(UGB · LAGM · LAAM · LASM 등)는 안쪽 문 2발. 숨긴 무장의 발사 지점은 안쪽 문 자리를 따라간다 (2026-11-28부터 F-35B 전용 지점 — 아래 'F-35B 전용 발사 지점').
  - ECM은 내장 설정: 무장창에 아무것도 없고(모형 전부 숨김), 골라도 문이 열리지 않는다(무장창 모듈 목록에서 뺌 · `SyncSelected` 끔). `BuiltInGroups`.
- 남은 것(사람이 해 볼 것): 조종간 오르내림 · 미끄러짐 · 회전 감각, 수직 착륙 · 짧은 활주 이륙, 원격 노즐, 정지 직후 기수가 15° 든 채 잠깐 뒤로 밀리는 정도.

- **2026-11-29 조정(사용자)**:
  - **기어 조건(B안)**: 공중 진입(멈춤 1초 · 빠른 하강 둘 다)은 착륙장치를 내렸을 때만(`Gear.GearUp` 거짓). 기어를 올린 채 감속하면 일반 비행 그대로(실속 가능). 저속 모드 중 기어를 올려도 나가지 않는다 — 나가기는 속도(411 km/h)만. 지상 진입은 그대로(기어를 올린 채 얹혀 있으면 자동 기어가 내린다).
  - **감속 기수**: `MaxDecelPitch` 12° → **6°**(`ACO_F35BInstaller.DecelPitch`) — 감속 때 최대 기수 15° → 9°. 노즐은 이미 끝까지 뒤라 멈추는 데 조금 더 걸린다.
  - **무게중심(2026-11-29 사용자 "롤할 때 축이 틀어지는 느낌" → "35 무게중심을 낮춰줘")**: HF 무게중심은 높이 2.18 m(E 1.50 m보다 0.68 m 위)라 롤 축이 조종사 눈 바로 0.9 m 아래였다(E 1.6 m). 설치 도구가 `A_CenterOfMass` 높이를 E와 같게(`ComMatchE` — 1.50 m), 앞뒤(−0.15)는 HF 그대로. 관성 텐서는 E 값 그대로(원본 F-18E도 주관성축이 피치 −1.97° 기울어 있음 — `InertiaTensorRotationMulti` 1, 바꾸지 않음). 저속 모드 지면 높이(`ProbeSurface`)는 무게중심에서 재므로 갑판 위 값이 약 2.2 → 1.5 m로 낮아짐(문턱 3.5 · 5 · 10 m 안쪽이라 동작은 같음).
  - **업로드 전 검토 수정(2026-11-29 — 에이전트 4개 점검 뒤 사용자 "고쳐주고")**: ① 형식 전환 때 강화를 먼저 풀고(`ACO_VehicleUpgrades._SuspendForSwitch` / `_ResumeAfterSwitch`) 원래 값을 잰다 — 자유 비행에서 남긴 강화가 원래 값으로 굳어 E로 돌아오면 두 번 곱해지고, 실속각이 바꿀 때마다 커졌다. ② SAV 시작 전(늦게 들어온 화면에서 형식 동기화가 먼저 옴 — FullHealth 0)이면 성능 적용을 10프레임 뒤로 미룬다(`_RetryPerformance`). ③ 저속 모드 동안 SAV `EnterVTOLEvent_Angle`을 최소 노즐 아래(2°)로 내려 SAV 스스로 AB를 막는다(원래 3° 노즐이 20° 기준 밑이라 AB 키 · VR 디텐트가 먹어 모든 화면에 불꽃 · 소리, 연료는 AB 기준). 나오면 원래 값. ④ 데칼에 찍을 때의 형식 `_decalType`(동기화 byte)을 두고 지금 형식과 다르면 데칼(프로젝터)을 숨긴다(라운델은 형식별 판이라 그대로). ⑤ 노즐 동기화: 보낼지 동기화 값과 비교 · 형식을 떠날 때 오너가 0을 보냄 · 폭발 · 리스폰 때 원격 노즐 0. ⑥ `SFEXT_O_VehicleTeleported`(STOVL) · `NetSelOn/Off`(무장창 문 — 조종사 · 오너가 보낸 것만) · `ACO_SupplyCrate.EquipLast` 네트워크 호출 막기. ⑦ F-35B 공중 기어 내림 때 후크를 내리지 않음(`ACO_VehicleAutomation.SyncHook`). ⑧ 모델이 다시 켜지면 스윙 레일 상태 초기화. ⑨ F-35B 계기판 글자(FloatTexts · FlightTexts)는 탑승자 화면에서만 보이고 갱신(사용자 요청 — 원격 기체마다 글자 메시를 계속 다시 만들던 비용도 없앰). ⑩ 빈 기체가 주기장(홈 자리 `HomeTolerance` 50 m) 밖이면 형식을 바꾸지 않는다(`ACO_GameFlow.AircraftChangeBlock` → 3 — 선호 기종 · 미보유 되돌리기는 1초마다 다시 보고, 기종 탭은 "사용 중 · 재출격 대기" 안내). 30초 자동 회수로 돌아오면 바뀐다. 회수 때 격추는 6-377대로 미션 중 그 기체를 버린 사람만(새로 칸을 맡은 사람은 아님 — 사용자 확인).
  - **스윙 레일 노말 · 위치(2026-11-29 사용자 "레일 노말이 이상" · "레일 윗부분이 인테이크 쪽으로 삐져나온다" → "무장 위치는 그대로 두고 레일만 뒤로")**: ① 레일 모델(`Tools/aco_f35b_rail_model.py`)이 마지막에 `recalc_face_normals`로 면 방향을 다시 잡아 정점을 따로 가진 뚜껑 · 마구리가 아무 쪽으로나 뒤집혔다(감기 어긋남 팔 90 · 브래킷 42 · 러그 32 …) → 만든 감기를 그대로 두고 위치로 합친 닫힌 덩어리의 부피가 음수인 것만 뒤집는다(`flip_inside_out`, 어긋남 0 — 실린더 마디 사이 숨은 16곳만). ② 무장창 천장은 z ≈ 0.55까지라 앞 경첩 받침이 z 1.01까지 나간 레일은 받침 · 작동기가 인테이크 공간으로 나왔다 → 앞 경첩 상한 `RailHingeMaxZ` 0.45: 넘으면 무장은 그 자리에 두고 캐리어 핀 두 개를 무장 안에서 뒤로 민다(`po` — 빔 · 러그 · 스웨이 · 경첩 · 작동기가 같이, 평행 팔이라 내려오는 동작 그대로, 뒤 핀이 무장 뒤끝 5cm 안쪽을 넘으면 핀 간격을 줄임 · 최소 0.15). 결과: 앞 받침 전부 z 0.45, 작동기 고정점 최대 0.37, 무장 배율은 예전 그대로(한때 무장을 뒤로 밀어 5~9% 작아졌던 시도는 되돌림). ③ (사용자 "레일에 다는 미사일 몸체가 레일에 붙지 않는다") 캐리어 빔이 무장 묶음 상단(날개 · 핀 끝 높이)에 있어 몸통과 떠 있었다(LASM 12.8cm · ADAM 13.2cm · SCM 5.9cm …) → 설치 도구가 빔 길이 구간 아래 몸통 윗면을 삼각형 기준으로 재서(`BodyTopUnder`, 파일런 · 어댑터 제외) 빔을 그 틈만큼 아래로 늘린다(빔 윗면 · 핀 · 팔 · 동작은 그대로, 최대 0.4m). 결과: 레일 무장 18개 모두 빔 바닥 = 몸통 윗면(틈 0.0cm) — LAGM 15cm · LASM 12 · ADAM 9 · LGB 8 · SCM · RGP · RGP-D · TLP 3~5 · MMP 1cm 내림. ④ (사용자 "뒤쪽 미사일 잡는 부분이 떠 있다") 스웨이 브레이스 발 높이를 정점으로 재서(`SurfaceY` — 발 근처 ±3cm·±8cm에 정점이 없으면 무장 윗면, 내림 상한 12cm) 긴 원통 무장 뒤쪽 발이 최대 22cm 뜨고 일부는 몸통에 4.6cm 파고들었다 → 빔과 같은 면 기준(`BodyTopUnder`)으로 발판 넓이(±1.5cm 3×3점) 중 가장 높은 면에 놓는다(상한 0.4m, `SurfaceY` 지움). 결과: 파고듦 0, 발판 가운데 틈 0~1.7cm(둥근 몸통이라 발판 안쪽 끝이 닿는다), TLP 앞발만 3.6cm.
  - **기총 탄 길 비우기(2026-11-29 사용자 "비행 중 기총이 본체에 막혀 안 나간다" → "남이 봐도 통과해야 하니 콜라이더 위치 조정" · "전방도 꽤 여유 있게")**: 탄 파티클은 기체 층(17)과 충돌하는데 F-35B 콜라이더는 VehicleMesh(FA-18F) 밖이라 탑승해도 층이 안 바뀐다(E는 바뀜) — 층 대신 모양으로: 비행 중엔 이미터가 프레임마다 수 m 움직여 총구 뒤 경로에서도 탄이 생겨 배 상자 안에서 바로 죽었다. `SplitBodyForGun`: 앞(총구 − 0.3 m ~ 기수) 위 상자 바닥 = 총구 + `GunFrontClear` 0.50, 뒤 위 상자 바닥 = 총구 + `GunRearClear` 0.25, 그 아래 배 상자 둘은 총구 줄 좌우 `GunChannelX` ±0.35를 비운다. 확인: 총구 뒤 5 m ~ 앞 12 m, 피치 ±3° · 요 ±2° 경로 2550점 중 콜라이더(5cm 여유) 안 0. 기어를 올린 채 배로 내려앉으면 앞쪽 배 아래가 비어 기수가 조금 더 내려갈 수 있다(자동 기어가 내리므로 드묾). **탑승 층(2026-11-29 사용자 "기동 중 피치를 올리며 쏘면 안 나간다")**: SAV는 조종석에 앉으면 `VehicleMesh`(FA-18F) 아래 충돌체만 탑승 층(31 — 내 기총 탄 파티클 · 무장 레이캐스트가 무시)으로 바꾼다. F-35B 충돌체는 프로필 아래라 기체 층(17)에 남았고, 받음각이 크면 월드 공간 이미터가 프레임 사이 지나온 자리(총구 뒤 · 위, 비행 경로 반대쪽으로 최대 V·dt)에서 생긴 탄이 동체 상자를 지나며 맞아 사라졌다(곧게 날 땐 그 자리가 총구 줄이라 비움으로 충분했다) → `ACO_StovlControl.BodyColliders`(설치 도구가 `Colliders`의 트리거 아닌 충돌체를 넣음)를 SFEXT_O_PilotEnter/Exit에서 `OnboardVehicleLayer` / `OutsideVehicleLayer`로 바꾼다 — E와 같은 규칙(로컬). **총구 줄 홈(사용자 "충돌체를 좀 더 깎자" — 다른 사람 화면용)**: 다른 사람 화면(GunParticle_other — 보기만, 피해 없음)에선 F-35B 충돌체가 17 그대로라 → 앞 · 뒤 나눔(앞 바닥 총구 + 0.5, 뒤 + 0.25 · 배 좌우 ±0.35)을 그만두고 동체 길이 전체에 총구 줄 홈을 판다: 위 상자 총구 + `GunSlotUp` 1.6(y 2.55)~동체 위, 옆 상자 둘 바닥~2.55 · 총구 줄 좌우 `GunSlotX` ±0.30 밖(날개 상자 y 2.70~는 그대로). 탄이 생기는 자리 = 총구 · 총구 뒤 비행 경로 반대 끝(V·dt, 받음각만큼 위) · 총구 앞 m·dt 삼각형. 시뮬레이션(옆미끄럼 ±1°, 탄 반지름 5cm)으로 탄이 막히지 않는 최대 받음각: 60fps 150 m/s 38° · 200 m/s 27° · 250 m/s 21° · 300 m/s 18°, 90fps 44° · 33° · 27°(200 · 250 · 300), 45fps 27° · 20° · 16° · 13°(1.2 m 홈은 60fps 200 m/s 20°). 그 이상(저프레임 고속 급기동)은 남의 화면에서만 일부가 기체 근처에서 사라질 수 있다.
  - **무장창 안쪽 문(HF "vtol on" 층 — ウェポンベイ内側 .STOVL · 小窓)**: HF는 노즐 0.93(거의 다 내림)에서만 열렸다 → 설치 도구가 컨트롤러 복사본 전환 기준을 `StovlDoorOpen` **0.02**로 바꾼다. 저속 모드는 노즐을 `StovlMinNozzle` **3°** 아래로 두지 않아(지상 STO · 가속 구간 포함) 저속 모드 동안 늘 열림. 일반 비행은 노즐 0 → 닫힘. 내리면(조종사 없음) 오너가 노즐을 턴 속도로 앞으로 되돌려(`ReturnNozzle` — SAV는 조종 중에만 노즐을 돌린다) 닫힌다. 원격은 노즐 동기화 값을 따라 같게 보인다(새 동기화 값 없음). "stovl on" 층(노즐 > 0)은 그대로.
  - **무장 문 vs STOVL 문(2026-11-29 사용자 "무장이랑 STOVL 중 더 열리는 기준으로")**: HF 모델은 무장창 문이 두 벌 — 일반 문(`ウェポンベイ　動翼` — 무장을 고르면 안쪽 · 바깥쪽 90°, AAMSelected · AGMSelected 층)과 STOVL 문(`動翼.STOVL` — "vtol on" 층이 안쪽만 45°). HF "stovl on" 층이 노즐 > 0이면 일반 문 묶음을 통째로 숨기고 STOVL 문을 보여, 저속 모드에서 무장을 고르면 문은 45°(바깥쪽 닫힘)인데 무장 모형은 숨은 일반 문 뼈를 따라 90° 나와 문을 뚫는 것처럼 보였다. 무장 문(전부 90°)이 늘 더 열리므로: 설치 도구가 컨트롤러 복사본에 bool `weaponbay`를 더하고, "stovl on" 클립 복사본(`ACO_stovl on no bay` — 리프트팬 · 흡입구 · 롤포스트 · 배기는 그대로)에서 문 묶음 키를 빼 새 맨 뒤 층 `ACO bay swap`(일반 문 ↔ vtolangle > 0 이고 weaponbay 꺼짐이면 STOVL 문, 노즐이 올라가거나 weaponbay면 바로 일반 문)으로 옮기고, "vtol on" 여는 전환에 weaponbay 꺼짐 조건 · weaponbay면 닫는 전환을 더한다. `ACO_AnimatorMirror`는 무장창이 열려 있는 동안(무장 선택 · 스윙 레일) weaponbay를 켜고, 닫은 뒤 `BayHoldTime` 0.85초(일반 문이 다 닫힐 때까지) 더 켜 둔다 — 그 뒤 STOVL 문으로 바뀌어 안쪽이 0 → 45°로 다시 열린다. 저속 모드 중 무장을 고르면 STOVL 문이 바로 일반 문으로 바뀌어 0 → 90°(약 0.7초).
  - **문 묶음 맞춰 바꾸기(2026-11-29 검토 뒤 사용자 "자연스럽게" → "ㄱㄱ")**: 위 첫 판(weaponbay · 0.85초 유지)은 저속 모드에서 나갈 때 45° STOVL 문이 닫힌 일반 문으로 튀고(HF는 STOVL 문이 다 닫힌 뒤 바꿨다), 무장을 고를 때 반대로 튀었다. 바꿈: 컨트롤러 복사본의 bool `baystovl`(설치 도구가 weaponbay 조건 · 전환 · 값을 지우고 더함)만 `ACO bay swap` 층을 움직이고, "vtol on"은 다시 노즐만 따른다(숨어서도 45°). `ACO_AnimatorMirror.BayDoorSets`가 대표 문 뼈(왼쪽 — 일반 안쪽 `ウェポンベイ内側.L` · 일반 바깥쪽 `ウェポンベイ外側.L` · STOVL 안쪽 `ウェポンベイ内側.L.STOVL`, 닫힌 자세 = 문 클립 첫 키)의 각도를 재서 두 묶음이 같은 모양일 때만 바꾼다(차 `DoorMatchTolerance` 4°): STOVL 묶음 + 무장 → 숨은 일반 안쪽 문만 먼저 열고 STOVL 안쪽 각도를 넘으면 일반 묶음 → 바깥쪽 문 열기(레일 대기 시간도 이때부터), STOVL 묶음 + 노즐 올라감 → STOVL 안쪽이 다 닫힌 뒤 일반 묶음, 일반 묶음 + 무장 없음 + 저속 모드 → 바깥쪽 먼저 닫고 안쪽을 STOVL 각도까지 닫은 뒤 STOVL 묶음. `BaySwapTimeout` 1.5초 안에 안 맞으면 그냥 바꾼다. 다시 켜질 때(형식 전환 · 리스폰)는 일반 묶음부터. 저속 모드에서 무장을 고르면 바깥쪽 문이 약 0.4초 늦게 열린다. 노즐 최소 3°는 섞기(blend) 뒤에도 적용(진입 직후부터 안쪽 문 열림).

### 6-373. 기체 형식 N종 틀 — 상세 설계 (1단계: E/F를 옮기기만)

**1단계 구현(2026-11-27, 승인 — 전환은 누를 때마다 다음 형식, F-35B 도장 · 데칼 · 마킹은 4단계)**: `ACO_AirframeProfile`(새) · `ACO_AirframeVariant`(Profiles · SharedParts · 성능은 InheritSav가 아닌 형식만 — E/F는 아무것도 안 씀) · `ACO_VehicleUpgrades._ResetBase` · 게임 진행 글자 · 설치 도구(`EnsureProfiles` · 메뉴 Migrate To Profiles · Setup Check 경고 · 프로필 오류 검사) · 도장/보급 상자 미리보기(`ACO_PaintInstaller.ShowAirframe`). E 프리팹을 프로필로 옮김(E 6 · F 8 부품). 기능 묶음(캐터펄트 · 후크 · 저속 모드 · 도장 지원) · 모델 애니메이터는 데이터만 두고 2단계에서 적용. 뒷좌석 화면 머리글은 아직 F/A-18F 고정(2인승이 F뿐). ClientSim 회귀 확인 — 체크리스트 7-433.

**E/F 완전 프로필 전환(2026-11-27, 승인)**: E/F도 `InheritSav` 끔 — 설치 도구(`EnsureProfile`)가 상속 중인 프로필만 **한 번** 프리팹 SAV 값으로 채우고 끈다(이미 값이 있으면 그대로 둠). **F = 2인승 화력의 대가로 추력 ×0.95(15 → 14.25) · 피치/요/롤 세기 ×0.93**(AB 배수 · 체력 · 연료 · MaxGs는 E와 같음). 이제 **E 성능을 바꾸려면 SAV가 아니라 `Profile_E`를 고친다**(SAV 값은 E로 돌아올 때 프로필 값으로 덮인다). Setup Check 경고 2개: 아직 상속 중인 프로필(→ Migrate To Profiles + Bake), Profile_E 성능 ≠ 프리팹 SAV(→ 어느 쪽이 맞는지 확인). ClientSim 전환 확인: E → F → F-35B → E 값이 정확히 돌아옴 — 체크리스트 7-436. **F-35B(2026-11-28 승인)**: 피치 · 요 = E, **롤만 E × 0.9(60 → 54)**, 추력 17 · AB 1.1 · 체력 · 연료 · MaxGs는 그대로 — 대가는 무장창(대부분 2발)과 약한 AB. → **기종 탭 균형(2026-11-28, 6-375)으로 바꿈**: F 체력 E × 1.2, F-35B 피치 · 롤 E × 1.08(10.8 · 64.8) · 체력 E × 0.85(85).

**목표**: 6-364 방식(슬롯마다 SAV 기체 하나, 형식 스위치를 N종으로)의 틀을 만든다. 1단계는 **E/F를 새 틀로 옮기기만** 하고 겉으로 아무것도 바뀌지 않아야 성공이다. F-35B는 2단계(6-372 · 6-374 예정)에서 프로필 하나를 더 넣는다.

#### 1. 구조

- **`ACO_AirframeProfile`(새 U#, 동기화 없음)**: 형식 하나의 데이터. E 프리팹 안 `Airframes/Profile_E` · `Profile_F` 오브젝트에 하나씩 붙는다. 순서 = 형식 번호(0 E · 1 F · 2 F-35B …) — **번호는 저장 ID처럼 고정, 뒤에만 붙인다.**
- **`ACO_AirframeVariant`(지금 스크립트 확장)**: `EObjects` · `FObjects` 대신 `Profiles[]` + `SharedParts[]`. 동기화는 지금처럼 `[UdonSynced] byte _type` 하나(값 0/1 그대로 — 이미 있는 화면 · 저장과 맞음).
- **고정점(SharedParts + 프로필별 Anchors)**: 기체마다 위치가 다른 공용 부품(좌석 · HUD · MFD · 바퀴 · 캐터펄트 지점 · 후크 · 락온 지점 · 발사 지점 · 무게중심 · 엔진 효과/소리 …)은 Variant의 `SharedParts[i]`에 두고, 프로필마다 같은 순서의 `Anchors[i]`(빈 오브젝트)를 둔다. 적용할 때 부품을 그 앵커의 위치 · 회전 · 크기로 옮긴다. 앵커가 비면(null) 그 형식은 0번(E) 자리를 쓴다. 1단계 E/F는 모든 부품 자리가 같아 **앵커 0개**(옮김 없음 → 위험 없음).

#### 2. 프로필 항목

| 묶음 | 항목 | 1단계 E/F |
|---|---|---|
| 이름 | `TypeId`(byte) · 이름 키(`flow.airframe.e`) · 좌석 키(`flow.btn.airframe.e`) | 지금 문구 그대로 |
| 좌석 | `TwoSeat` — 뒷자리 콜라이더 · 후방석 기능 | E false · F true |
| 부품 | `Objects[]` — 이 형식일 때 켜는 묶음(모델 · 콜라이더 · 무장 모형) | 지금 EObjects · FObjects |
| 고정점 | `Anchors[]`(SharedParts와 같은 순서) | 비움 |
| 물리 | 관성(`InertiaTensor` · 회전) · 바퀴 반지름/서스펜션 배열(0 = 그대로) | 지금 값 기록만 |
| 성능 | SAV 값: 추력 · AB 배수 · 피치/요/롤 세기 · 양력 · MaxLift · VelLift(+Max) · 공기저항 · 체력 · 연료 · 연료 소모 · MaxGs · 추력편향 3 · 엔진 반응 2 · VTOL(켜기 · 추력 배수 · 추력편향 3 · 최대각 · 조작 상실 속도 · AB 허용) | E 프리팹 값을 두 프로필에 똑같이 복사 |
| 애니메이터 | `ModelAnimator`(비면 SAV 애니메이터가 직접 움직임) | 비움 |
| 기능 | `HasCatapult` · `HasHook` · `Stovl` · `PaintSupported` · `DecalSupported` · `MarksSupported` | 모두 지금대로(켬, Stovl 끔) |

#### 3. 형식 적용 순서(`Apply`, 모든 화면 — 바뀌었을 때만)

1. 뒷자리에 승객이 있으면 먼저 내린다(2인승끼리 바꿔도 — 좌석 자리가 옮겨질 수 있다. 지금과 같음).
2. 다른 형식의 `Objects` 끔 → 새 형식 켬.
3. 뒷자리 콜라이더 = `TwoSeat`.
4. `SharedParts`를 앵커 자리로(앵커 null이면 0번 형식 앵커, 그것도 null이면 처음 자리 — 처음 자리는 Start에서 기록).
5. 관성 · 무게중심: 리지드바디 `inertiaTensor` · `inertiaTensorRotation`을 프로필 값으로 고정(콜라이더가 바뀌면 Unity가 다시 계산하므로 콜라이더를 켠 뒤에 넣는다). 무게중심은 SAV `CenterOfMass` 부품을 앵커로 옮기고 SAV `SetCoM_ITR` 호출.
6. SAV 성능 값을 쓰고, SAV가 시작할 때 계산해 두는 값을 다시 계산: `ThrottleStrengthAB` · `FuelConsumptionAB` · `VelLiftStart` · `VelLiftMaxStart` · `Pitch/Yaw/RollThrustVecMultiStart` · `vtolangledif`.
7. `ACO_VehicleUpgrades.ResetBase()`(새) — 기준값을 다시 잡게 한다. 조종석이 빈 상태에서만 바뀌므로 강화는 꺼져 있고, 다음 탑승 때 새 형식 값을 기준으로 강화가 붙는다(6-364 주의 3).
8. 기능 묶음 켜고 끄기: 캐터펄트 · 후크 · 저속 모드 부품, 도장 · 데칼 · 마킹이 안 되는 형식이면 그 기능을 끄고 기체 꾸미기 탭에 "이 기체는 아직 지원 안 함" 표시.
9. 관련 화면 갱신 알림: 격납고 미리보기(Aircraft Studio의 PreviewE/F → 프로필별), 게임 진행 버튼 글자.

#### 4. 전환(격납고 버튼)

- 지금 "1-SEAT / 2-SEAT" 버튼을 **누를 때마다 다음 형식**으로(E → F → (F-35B) → E). 글자 = 형식 이름 + 좌석 수. 조건은 지금 그대로: 그 슬롯 주인 · 조종석 빔 · 기체 살아 있음 · 무장 고정 전.
- 공개 버튼 함수에 네트워크 호출 막기(`NetworkCalling.InNetworkCall` — 6-370 규칙).

#### 5. 고치는 곳(1단계)

| 파일 | 바뀌는 것 |
|---|---|
| `ACO_AirframeVariant` | Profiles · SharedParts · Apply 확장 · `GetProfile()` · `NameKey()` · 다음 형식 |
| `ACO_AirframeProfile`(새) | 데이터만 |
| `ACO_VehicleUpgrades` | `ResetBase()` |
| `ACO_GameFlow` | 형식 이름 · 좌석 글자를 프로필 키로(`IsTwoSeat` 이름은 유지 — 호출하는 12곳 그대로) |
| `ACO_AirframeInstaller` | Profile_E · Profile_F 만들고 EObjects/FObjects를 옮김, SAV 값 · 관성을 E 프리팹에서 복사. 여러 번 눌러도 같음 |
| `ACO_PaintInstaller` · `ACO_SupplyCrateInstaller` · `ACO_WsoInstaller` · 격납고 미리보기 설치 | `EObjects/FObjects` 대신 프로필 0 · 1의 Objects |
| `ACO_SetupValidator` | 프로필 검사(아래 6) |
| `ACO_PrefabVersions` | E 프리팹 판 올림(형식 틀) |
| 문서 · 체크리스트 | 6-373 · 회귀 체크 |

E 프리팹 수정은 설치 도구가 **프리팹 파일**에 한다(장면 인스턴스 X · 기체 오브젝트 이름 안 바꿈 — 기존 규칙). 일회성 패치 없음.

#### 6. Setup Check 항목

- 프로필 개수 ≥ 2, 순서 = TypeId.
- 프로필마다 Objects가 비지 않음 · 다른 프로필과 겹치지 않음.
- `Anchors` 길이 = `SharedParts` 길이.
- 관성이 0이 아님, 성능 값이 0이 아님(추력 · 체력 · 연료).
- 콜라이더를 모으는 목록(조종사 전용 콜라이더 · 충돌 무시 · 보관 장소 판정)에 모든 프로필 콜라이더가 들어 있음.
- (2단계) Stovl 프로필: VTOL 켬, 호버 스로틀 ≤ 85%, 엔진 줄어드는 속도 ≥ 0.5.

#### 7. 예외

| 상황 | 처리 |
|---|---|
| 조종석이 찼을 때 버튼 | 지금처럼 거절 |
| 뒷자리 승객이 있는데 1인승으로 | 먼저 내리고 바꿈(최대 3초, 지금과 같음) |
| 바꾸는 사이 누가 조종석에 탐 | 취소(지금과 같음) |
| 늦게 들어온 사람 | `_type` 하나로 같은 형식 — 부품 · 고정점 · 성능을 모두 다시 적용 |
| 성능 값을 누구 화면에 넣나 | 모든 화면(조종사만 쓰지만 소유권이 바뀌어도 맞게) |
| 강화가 켜진 채 형식이 바뀜 | 조종석이 빈 때만 바뀌므로 강화는 꺼져 있다. 혹시 켜져 있으면 끄고 기준값을 다시 잡은 뒤 다시 켬 |
| 프로필 번호가 범위 밖(옛 판 · 잘못된 동기화) | 0번(E)으로, 경고 로그 |
| 폭발 · 리스폰 | 형식 유지(지금과 같음). 리스폰이 관성을 되돌리면 다시 넣음 |
| 바퀴 | 새로 만들지 않고 같은 WheelCollider를 옮김(SAV가 시작할 때 모아 둠). 질량은 형식끼리 같게(19000 — F-35B 프리팹도 19000) |
| 기체 하나당 메모리 | 형식마다 모델 · 텍스처가 4대 모두에 들어감. 꺼진 형식은 그리지 않지만 메모리는 씀 → 형식 4~5종까지(6-364) |
| 도장 · 데칼 · 마킹을 지원 안 하는 형식 | 그 기능을 끄고 꾸미기 탭에 안내. 장착한 도장은 저장에 그대로 두고 E/F로 돌아오면 다시 보임 |
| 보급 상자 · 도장 미리보기 | 지금처럼 E 모델로 보여 줌 |

#### 8. 1단계 회귀 체크(겉으로 그대로인지)

E↔F 전환 · 늦게 들어온 사람 형식 · 후방석 탑승/강제 하차 · 강화(추력 · 체력 · 연료) 수치 · 캐터펄트 출격 · 착함 · 도장/데칼/마킹(E · F) · 격납고 미리보기 · 보급 상자 미리보기 · Setup Check 0 오류.

#### 9. 다음 단계(참고, 이번 승인 범위 아님)

2단계: F-35B 프로필 설치 도구(모델 · 애니메이터 복사 `ACO_AnimatorMirror` · 앵커 · 콜라이더 · 값) → 3단계: `ACO_StovlControl`(6-372 + 실증 고칠 점 7개) → 4단계: F-35B 도장 · 데칼 · 마킹 배치.

### 6-374. 기체 형식 2단계 — F-35B 프로필(좌석 · MFD · 지도 · 애니메이션 · 무장 위치)

**2단계 구현(2026-11-27, 승인)** — 바뀐 결정:
- **일반 미사일**: F-35B 모델에 원래 있는 날개 파일런의 AIM-9X(HF `野獣先輩/パイロン2` — 이름이 밈이라 `Pylons`로 바꿔 씀, 자리 ±4.82, 1.77, −2.64)에서 나간다. E 레일을 복사하던 방식은 버림(사용자).
- **무장창 문**: 특수무장을 고르면 종류 상관없이 **양쪽 문 모두** 연다(사용자).
- ~~발사기 포드가 0.7 m 아래로 밀려 나오는 방식~~ → 아래 "문 안쪽에 붙은 무장"으로 바뀜.
- **문 안쪽에 붙은 무장(2026-11-27 사용자 — "파일런 없이 무장만 문 안쪽에 붙여 열리면 자연스럽게 나오게")**: 특수무장 모형(WeaponVis 묶음의 Hornet 배치를 그대로 씀)은 파일런 · 발사 레일 · 어댑터 없이 **무장 본체만** 무장창 문 안쪽에 붙는다. 묶음마다 한쪽 무장이 1개면 안쪽 문(닫힘 가운데 ±0.67, 1.55, −0.70), 2개면 바깥 것은 바깥쪽 문(±0.90, 1.50) · 안쪽 것은 안쪽 문. 가운데 파일런 무장 · 한쪽 3개째부터는 숨김. 무장 가운데(정점 기준 범위 — 렌더러 AABB는 부풀어 있어 쓰지 않음)가 문 뼈를 따라가고, 자세는 기체 앞쪽 그대로(`ACO_AnimatorMirror.Followers/FollowDoors/FollowOffset/FollowRot/FollowPivot`, LateUpdate). 문이 닫히면 동체 안에 숨고(위 · 옆 · 아래 렌더로 확인), 열리면 문과 함께 밖으로 나온다. 포구 · 발사 지점 · 섬광은 무장 안에 있으면 무장을 따라가고, 무장 밖 발사 지점은 안쪽 문 자리를 따라간다 (2026-11-28부터 F-35B 전용 지점 — 아래 'F-35B 전용 발사 지점'). HF 모델의 AIM-120 2발은 지움(사용자).
- **스윙 레일(2026-11-27 사용자 — 나이트호크식, 큰 발사기만)**: 레일건(RGP) · RGP-D · TLP · 마이크로미사일 포드(MMP) · 로켓 포드는 문 대신 레일에 싣는다(미사일 · 폭탄은 실물 F-35처럼 문에 그대로).
  - 자리: 열린 안쪽 문(x ≈ ±0.3)과 바깥쪽 문(x ≈ ±1.3) 사이 x ±0.85. 접힌 무장 윗면은 늘 1.81(천장 1.86 − 경첩 핀 0.025 − 캐리어 핀 0.025), 다 내리면 1.10(동체 아랫면 ≈1.2 바로 아래 — 그 사이는 팔). 그래서 팔 길이가 무장마다 0.76 m로 같다.
  - 움직임: 평행 팔 두 개(앞 · 뒤 캐리어 핀 = 무장 가운데 ± 길이 ¼, 최대 0.6 m)가 천장 경첩에서 0° → 70° 돌아 무장이 자세 그대로 아래 · 앞으로 호를 그린다. 문이 열리기 시작한 0.3초 뒤 0.6초 동안 내려오고(SmoothStep), 놓으면 다 들어간 뒤 문이 닫힌다. 장착 무장이 바뀌면 접힌 자세부터 다시.
  - 한쪽에 무장이 둘인 묶음(로켓 · RGP-D)은 안쪽 것 하나만 보이고, 나머지는 렌더러를 숨긴 채 같은 레일을 따라가 발사 지점만 쓴다.
  - **보조 포드는 고정**(2026-11-27 사용자 — "발사 안 하는 캐패시터 포드 같은 건 안에 고정"): 같은 묶음에 발사 지점이 든 포드가 있는데 이 포드엔 없으면(레일건 캐패시터 · TLP 전원 포드) 접힌 레일에 걸린 채 무장창 안에 고정 — 문이 열리면 안에 보이고 내려오지 않는다(레일 부품도 접힌 자세로 무장 모형 안에 고정, 미러 목록에 없음). 로켓처럼 묶음 전체에 발사 지점이 없으면(발사 지점이 포드 밖) 모두 내려온다.
  - **문 속도**(2026-11-27 사용자 — 양쪽 문이 느리다): HF 컨트롤러 복사본 `ACO_HF-35B AtoAG FastDoors.controller`(HHI 폴더 — gitignore, 원본은 그대로)에서 무장창 문 층(AAMSelected · AGMSelected) 상태를 2.5배속(AAM 1.83 → 0.73초 · AGM 2.0 → 0.8초), 전환은 바로(원본 AGM 층의 "75% 지나야 전환" 없앰 · 섞기 0.1초). 레일은 문이 60%쯤 열린 0.45초 뒤 내려오기 시작.
  - **좌석**(2026-11-27 사용자 — 좌석 위치가 안 맞음, "프리펩 위치가 대체로 맞으니 참고"): SaccVehicleSeat가 플레이어 눈을 `TargetEyePosition`에 맞추므로 E 좌석의 눈 기준점을 HF 프리팹의 눈 기준점(0, 2.984, 3.919)에 맞춘다. 전에는 좌석 루트끼리 맞춰 눈이 0.68 m 높고 0.18 m 뒤였다(HF 루트는 눈 아래 0.81, E 루트는 눈 아래 1.49로 구성이 다름). HUD도 같은 눈 차이만큼 옮긴다.
  - **계기판**(2026-11-27 사용자 — "프리펩 것을 참고해 노즐 방향 같은 것도 표기", "연료 막대 위치 조정", "엔진이 켜지면 화면 배경이 검게"): HF `InVehicleOnly`의 `STOVL UI`(옆모습 · 노즐 화살표 2개 · STOVL/VTOL MODE · 노즐 각도 숫자 2개) · `MFD ENGINE`(ENGINE PW % · 바늘) · `fuelguage`(연료 막대)를 같은 경로(`Model/InVehicleOnly/…`)로 옮겨 HF 애니메이터 층(nozzle · throttleslider · Fuel · EngineStarting)이 그대로 움직인다. E 연료 게이지는 F-35B에서 숨김(전에는 HF 자리로 옮겼으나 모양이 달라 어긋남).
    - 숫자: HHI `AnimatorFloatToTMP`(유료 폴더 스크립트 — 참조하면 HHI 없는 곳에서 컴파일이 깨짐) 대신 `ACO_AnimatorMirror.FloatTexts`가 0.05초마다 `vtolangle` × 90 · `throttle` × 100.
    - 화면 배경 · 시동: E 애니메이터엔 `EngineStarting`이 없어 미러가 `EngineOn` → `EngineStarting`을 옮긴다(`AliasFrom/To`) → HF 시동 순서(SACC SYSTEM 글자 → 화면 · 계기판 켜짐 · 리프트팬 회전)와 배경 전환. 시동 20초는 컨트롤러 복사본에서 4배속(5초).
    - 가져오지 않음: 나침반(가운데 = ACO 지도) · ALT/AIRSPEED(ACO HUD) · 무장 그림(HF 무장 구성) · 다이얼 글자(ACO 스틱 표시) · 헬멧 HUD.
    - **화면에 붙이기 · 칸 맞춤**(2026-11-27 사용자 — "계기가 붕 뜬 것 같아", "지도는 오른쪽 칸에"): HF 메인 디스플레이(세로 평면 z ≈4.331)의 정점 · uv로 자리를 계산한다(`DisplayRect` · `UvToXY`). 엔진이 켜지면 보이는 화면 텍스처의 칸(4열: L FUNC | 가운데 왼쪽 | 가운데 오른쪽 | R FUNC, 위 · 아래 띠)에 맞춘다.
    - **조종석 화면 다듬기(2026-11-28 사용자 "셰브론도 스로틀 따라오게 · 부팅 생략 · TANBO 없애고 빈칸 채우기 · 지도 왼쪽 + 오른쪽 수치")**:
      - HUD 스로틀 셰브론(`ACO_FlightHud.ThrottleTarget`): 저속 모드에서는 `ThrottleInput`이 제어가 쓰는 호버 값이라 조종사 스로틀(`PlayerThrottle`)을 따라간다(THR 글자와 같음). 막대는 그대로 실제 엔진 출력.
      - 화면 부팅 생략: 시동 클립 복사본 `ACO_engine st instant display.anim`(컨트롤러 옆 HHI — gitignore)에서 소리 · 효과 · 엔진 모양 말고 모든 곡선을 클립 끝 값으로 고정 → 시동을 걸자마자 화면 · 계기판이 켜진 모습(시동 소리 · 리프트팬 회전은 그대로). ClientSim: 시동 0.5초 뒤 화면 다 켜짐.
      - TANBO: 화면 텍스처 복사본(`ACO_Display_MergedCenter_*`)에서 글자 자리(`TanboErase` — 2048 기준 x 84~157, 위 36~69)를 칸 배경색으로.
      - 빈 칸 계기 수치(`ACO_F35BInstaller.DisplayFill` → `MFD ENGINE/ACO_DisplayFill`, 엔진이 켜질 때만 보임): 왼쪽 위 FUEL LB · 2×2 N2 % · EGT C · FF PPH · OIL PSI · 위 오른쪽 GW LB · BINGO · HYD A/B · 아래 ELEC · LIFT FAN RPM % · ECS. 실시간 값은 `ACO_AnimatorMirror` 계기판 숫자(모델 애니메이터 fuel · engineoutput · health · vtolangle × 배율 + `FloatTextOffset`), 나머지는 고정 글자.
      - 지도는 가운데 합친 칸 왼쪽에 붙이고, 오른쪽 빈자리에 FLT DATA(KCAS · ALT · HDG · VVI · G · MACH — `ACO_AnimatorMirror.FlightTexts` · `FlightTextKinds`, SAV 값 0.1초마다).
      - 스틱 표시: 표면에서 0.3 cm(전에는 1.1 cm), 좌우 다이얼 가운데를 L FUNC · R FUNC 칸 가운데에 — 다이얼 간격으로 크기를 정함(전에는 1 cm 바깥이라 R FUNC 글자가 화면 밖으로 잘렸다).
      - ACO 지도: 처음엔 가운데 줄 오른쪽 칸(0.119 × 0.145 m, ×0.68)에 넣었으나 작아 보여(사용자 "줄을 옮기거나 해서 지도를 크게") **가운데 두 칸 사이 세로선을 지운 화면 텍스처 복사본**(`ACO_Display_MergedCenter_MainTex.png` · `_EmissionMap.png` · `.mat` — HHI 폴더, gitignore, 설치기가 원본에서 밝은 선 픽셀만 배경색으로 칠해 만든다. 발광 맵에도 같은 선이 있어 색 텍스처만 지우면 흐린 선이 남았다 — 사용자 "세로선 남아있는데?")을 켜진 화면(`ディスプレイ　メイン (1)`)에 쓰고, 합친 칸(0.236 × 0.146 m) 가운데에 칸 높이로(×0.85, 칸 선과 6 mm), 표면에서 0.4 cm(전에는 3.1 cm). 노즐 표시는 아래 띠라 겹치지 않는다.
  - HF 모델의 바깥쪽 문에 붙은 GBU-12 2발(`GBU-12.005/.006`)도 AIM-120처럼 지움(사용자 — 레일 옆에 초록 폭탄이 보였다).
  - **모델**(2026-11-27 사용자 "레일 모델링좀 하자"): `Tools/aco_f35b_rail_model.py` → `Models/F35BRail/ACO_F35BRail.fbx`(부품별 메시, Blender에서 축 · 단위를 메시에 구워 원점 · +Z가 부품 기준, 한 쪽 약 1.5천 삼각형, 색 칸 텍스처 256 — 글자 없음).
    천장 경첩 받침 ×2(받침판 · 볼트 · 혀) · 평행 팔 ×2(판 두 장 포크 + 사이 관 + 핀) · 캐리어 빔 + 핀 받침 ×2 + 스웨이 브레이스 ×4(발이 무장 표면에 닿게 설치기가 정점으로 높이를 재서 늘임) · 유압 작동기(몸통 + 로드 — 고정점은 앞 경첩 + 위 0.16L · 뒤 0.107L로 천장 안, 앞 팔 가운데 관을 밀어 0.32 → 0.48 m로 실제로 늘어남).
  - 부품은 무장 모형 안(`F35B_Rail*`, 재질 `Generated/ACO_F35B_Rail.mat` — 모델 텍스처)에 만든다 — 그 무장을 장착했을 때만 보이고 F-35B 프로필 렌더러라 E/F에서는 꺼진다. 빔 · 핀 받침 · 브레이스는 무장에 고정, 받침 · 팔 · 작동기는 `ACO_AnimatorMirror.RailParts`(역할 0 고정 · 1 팔 · 2 몸통 · 3 로드)가 Model 기준(SAV 무게중심 이동과 같이 움직임)으로 매 프레임 놓는다. 부품 옆(x)은 늘 회전축(기체 오른쪽) — 작동기가 거의 수직이 돼도 돌지 않게.
  - 확인(에디터 렌더): 다 내렸을 때 문 · 동체에 걸리지 않음, 닫혔을 때 위 · 옆 · 아래 어디서도 안 보임.
- **무장 모형 묶음(WeaponVis)**은 켜 둔 채 파일런 · 레일 · 어댑터 · 가운데 연료탱크 렌더러만 E/F 전용(F-35B일 때 꺼짐, 돌아오면 원래 켜짐 상태로)으로.
- 구현: `ACO_F35BInstaller`(메뉴 Install F-35B Profile · Setup Check) · `ACO_AnimatorMirror`(애니메이터 35값 복사 · 사다리/프로브 접기 · 문 · 포드) · 틀 보강(공유 부품 · 렌더러 숨김/되돌림 · 앵커 크기 · 바퀴 반지름 · 데칼/마킹 끄기 · 모델 없는 형식 건너뛰기). F-35B 부품은 꺼진 채 저장(켜 둔 채면 첫 프레임에 E 포드를 옮기던 문제).
- ClientSim 확인: E→F→F-35B→E 전환 · 값(추력 17 → 15 복귀) · 좌석/스틱 표시/지도/HUD 자리 · 갑판 3바퀴 접지 · 애니메이터(캐노피 등) · 문 · 포드 · E 복귀 값/자리 일치. 체크리스트 7-434.
- **선택 동기화(2026-11-27 사용자 — 따로 스크립트 만들지 않고 무장 코드에)**: `ACO_DFUNC_Missile.SyncSelected`를 켜면 고르고 놓을 때 네트워크 이벤트(NetSelOn/Off)로 모든 화면에 알리고(`IsSelectedGlobal`), 적어 둔 `SelectedAnimator` · `SelectedBool`을 켜고 끈다(다른 곳에서도 쓸 수 있게). 늦게 들어온 사람에게는 조종사 화면이 다시 보내고, 조종사가 내리면 모든 화면에서 끈다. F-35B 문은 여러 모듈이 같은 bool을 쓰므로 `ACO_AnimatorMirror`가 모듈들의 IsSelectedGlobal을 OR로 묶어 넣는다(바꿔 고를 때 원격 도착 순서가 바뀌어도 닫히지 않게). 무장창 무장 21개만 켬.
- 무장창 미사일 모형(사용자 지적으로 다시 확인): HF 모델의 AIM-120 2발은 **안쪽 문 뼈(`ウェポンベイ内側.L/R`)에 스킨으로 붙어** 문이 열리면 같이 밖으로 나온다 — 닫힘 (±0.67, 1.55, −0.70) → 열림 (±0.55, 0.89, −0.73). 이 측정값으로 위 "문 안쪽에 붙은 무장" 자리를 잡았다(AIM-120 자체는 지움). 처음에 문이 안 열렸던 것은 모델 애니메이터가 CullUpdateTransforms(보이는데도 안 보인다고 판단) — AlwaysAnimate로 바꿈(다른 형식일 때는 모델째 꺼져 비용 없음).
- Bake · 번역 표 적용 · 씬 저장 완료(사용자 허락 — Main_BK 백업).
- 남은 것: 실제 비행 · 캐터펄트 출격 · 무장 발사, 2인 이상 원격 화면.

**전제**: 6-373 틀 위에 형식 2번(F-35B)을 더한다. 모델은 `Assets/HHI/HF-35B`(gitignore — 커밋 X, 거기서 만든 파생물도 ACO 폴더에 넣지 않는다). SAV는 E 것을 그대로 쓰고 **모델 · 위치 · 값만** 바꾼다. 저속 모드 조종(6-372)은 3단계.

#### 1. 모델 넣기

- E 프리팹 `ACO_Airframe/Profile_F35B/Model`에 HF-35B **정지 모델**(`HF-35B Static.prefab` — 스크립트 없음, 52.7만 삼각형)을 넣는다. 그 안의 SAV · DFUNC는 없다(비행 프리팹은 쓰지 않음).
- **높이 맞춤**: 바퀴 접지면이 E와 같은 높이가 되게 모델을 올리고 내린다(설치 도구가 두 프리팹의 바퀴 위치 · 반지름 · 서스펜션에서 계산). 기수 방향 · 앞뒤는 E 좌석과 F-35B 좌석의 차이로 맞추지 않고 **모델 원점 그대로**(무게중심 · 바퀴가 실제 기체 기준이라).
- 끄는 것: 밈 이름 파이런 묶음(`野獣先輩`), HHI 전용 표시(조작 설명 · 디버그 글자).

#### 2. 형식마다 옮기는 것(공용 부품 → 앵커)

설치 도구가 HF-35B 비행 프리팹의 같은 이름 오브젝트 위치를 읽어 앵커를 만든다(+ 1의 높이 차이). 짝이 없는 것은 **E 좌석 기준 상대 위치**를 F-35B 좌석으로 옮긴 자리. 앵커는 크기도 담는다(부품 크기 = 처음 크기 × 앵커 크기).

| 부품 | E 자리(기체 기준) | F-35B 자리를 정하는 방법 |
|---|---|---|
| 조종석 `PilotSeat`(+ `ACO_SeatRecenter`) | (0, 1.62, 4.61) | HF `PilotSeat` (0, 2.17, 3.92) |
| HUD | — | **지금 ACO HUD 그대로**(2026-11-27 사용자 — F-35 전용 헬멧 표시 안 만듦). SAV HUD 유리 `HUDController`만 좌석 상대 자리로 |
| MFD · 스틱 표시 `StickDisplayCanvas`(MFD 글자 32개 포함) | (0, 2.86, 4.90) | HF `StickDisplayCanvas` (0, 2.52, 4.32) |
| 지도 `ACO_CockpitMap` | (0, 2.66, 4.87) | HF `MFD F-15`(가운데 큰 화면) (0.04, 2.36, 4.04), 크기는 화면 폭에 맞춤 |
| 카메라 자리 `CameraPositions` | — | 좌석 상대 |
| 기총 `GunParticle_pilot/other/Smoke` · 소리 | 기수 (0, 2.46, 13.73) | HF `GunParticle_pilot` (0, 2.33, 7.43) |
| 무게중심 `CenterOfMass` · 지면 효과 `GroundEffectEmpty` | | HF 같은 이름 |
| 바퀴 3개(WheelCollider — 옮기기만, 새로 안 만듦) | 주 (±1.31, 0.40, −2.03) r 0.40 · 앞 (0, 0.34, 3.55) r 0.32 | HF 바퀴 3개 자리 · 반지름(프로필 배열로 반지름 · 서스펜션도) |
| 캐터펄트 지점 `DFUNC_Catapult` · 후크 | (0, 0.35, 3.95) | HF 앞바퀴 앞(3 참고) |
| 엔진 효과 · 애프터버너 · 엔진 소리 | E 노즐 2개 | E 효과는 E/F 묶음에 넣어 끄고, F-35B 노즐 뼈에 HHI 애프터버너(`ACEAB`) — 노즐 회전을 따라감 |
| 락온 표적 `AAMTarget` · 피격 판정 콜라이더 | | F-35B 콜라이더 묶음(상자 몇 개 — 설치 도구가 모델 크기로 초안) |

**앵커 수가 많아도 형식을 바꿀 때 한 번만** 옮긴다(매 프레임 아님).

#### 3. 애니메이션

- **`ACO_AnimatorMirror`(새 U#)**: SAV 애니메이터(E 뼈대를 움직이는 `ACO_FA18`)의 값을 매 프레임 F-35B 모델 애니메이터(HHI 컨트롤러)로 복사. HHI 컨트롤러는 파라미터 이름이 SAV 표준(`gearup` · `flaps` · `canopyopen` · `vtolangle` · `throttle` · `engineoutput` · `pitchinput` …)이라 그대로 맞는다(6-364 실증: 57개 · 어긋남 0).
  - 시작할 때 이름 · 형식이 같은 파라미터만 짝지어 둔다(해시). HHI 전용 값(`hashigo` 사다리 · `probe` · STOVL 입력 4개)은 기본값, 3단계에서 저속 모드가 넣는다.
  - 부품이 Profile_F35B 묶음 안에 있어 **다른 형식일 때는 통째로 꺼져** 비용이 없다. 원격 화면에서도 SAV 애니메이터가 돌므로 똑같이 따라간다.
- 노즐 · 착륙장치 · 캐노피 · 조종면 · 스틱/스로틀 모형이 모두 이 경로로 움직인다.

#### 4. 무장 위치(발사 지점 · 무장 모형) — 결정(2026-11-27 사용자): 일반 미사일은 날개 끝 파일런, 나머지는 내부 무장창

지금 E: 발사 지점 30개, 무장 모형 묶음 21개(`DialFunctions/WeaponVis` — 로드아웃에 따라 켜짐). 모듈별로 확인한 발사 지점(2026-11-27):
- **날개 끝** `Wingtip/AAMLaunchPointL·R` = 일반 미사일(`DFUNC_MSL`) · 후방석 미사일(`WSO_MSL`, F 전용) · ECM(효과 위치)만 쓴다 → **F-35B 날개 끝 앵커**로 옮긴다.
- 나머지 = 특수무장 전부: `DualLauncher`(4AAM · SASM · QAAM · HVAA · HPAA · CCAA), `FullPoint` · `RPY2`(UGB · RKT · 4AGM · LAGM · LAAM · LGB · LGR · LASM · FLAK · ADAM · SCM), 포드 속 지점(`MMP_Launch_0~7` · `RGP_Muzzle` · `TLP_Lens` — WeaponVis 포드 모형 안) → **무장창 앵커 2개**(왼쪽 · 오른쪽, HF `AAMLaunchPoint` (−0.88, 0.96, −1.39)와 좌우 대칭)로 모은다. x가 음수인 지점은 왼쪽 문, 양수는 오른쪽 문 → 좌우 번갈아 쏘는 순서가 그대로 살아 있다. 자리는 문 열린 곳 바로 아래(동체 콜라이더에 걸리지 않게 — 실증에서 확인).
- **무장 모형**: F-35B일 때 `WeaponVis` 전체를 끈다(E · F 형식 부품 묶음에 함께 넣음 — 스텔스라 밖에 아무것도 안 보임). 연료탱크 · 장갑판 · 대응탄 포드 같은 소모품 모형도 같이 숨는다(효과는 그대로).
- **날개 끝 미사일 모형**: F-35B 날개 끝에 레일 + 미사일 모형을 Profile_F35B 묶음에 넣는다(E 모델의 날개 끝 레일 · AIM-9 메시를 참조 — 파일 복사 없음). 일반 미사일은 지금도 슬롯별 모형을 숨기지 않으므로(E와 같음) 늘 보인다.
- **무장창 문**: 특수무장을 고른 동안 문을 연다(HHI 애니메이션 `AAM ON` · `AGM ON` — 대공 계열은 AAM 문, 나머지는 AGM 문). `ACO_AnimatorMirror`가 SAV 값 복사 뒤 지금 고른 ACO 특수무장 모듈을 보고 그 bool만 덮어쓴다. 원격 화면은 고른 무장 동기화가 없으면 문이 닫힌 채 — 쏠 때 0.8초 열기(발사 이벤트)로 보완할지 실증에서 판단.

#### 5. 그 밖에

- **캐터펄트 출격(결정 2026-11-27 사용자: 2단계는 유지, 3단계 저속 모드를 만들 때 뺀다)**: 지금 출격 흐름(갑판 · 캐터펄트 · 발사 신호)이 캐터펄트를 전제로 한다. 2단계에서는 F-35B도 캐터펄트를 쓰게 지점만 옮기고, 단거리 이륙 · 수직 이륙은 3단계(저속 모드)에서 더한다(그때 캐터펄트를 끌지 결정).
- **꾸미기**: 도장 · 데칼 · 마킹은 4단계 — F-35B일 때 끄고 꾸미기 탭에 "F-35B는 아직 지원 안 함". 장착한 것은 저장에 그대로.
- **성능**: Profile_F35B는 `InheritSav` 끔 + HF 비행 프리팹 SAV 값(추력 17 · VTOL 값 · 엔진 반응 4.5/0.5 · 체력 · 연료 · 관성)을 설치 도구가 복사. 질량은 E와 같은 19000.
- **문구 · 버튼**: 이름 `flow.airframe.f35b` "F-35B", 좌석 `flow.btn.airframe.e`(1-SEAT) — 3개 언어.
- **틀 고칠 점**: (1) 같은 오브젝트가 여러 형식에 있어도 되게(E · F가 함께 쓰는 콜라이더 · 엔진 효과) — 지금 Setup Check의 "겹침" 오류를 없애고 "모든 형식에 빠진 부품"만 경고. (2) 앵커 크기 적용. (3) 바퀴 반지름 · 서스펜션 배열 적용. (4) 기능 묶음 적용(꾸미기 끄기 · 후크).
- **프리팹 크기**: F-35B 모델이 4대 모두에 들어간다(꺼져 있으면 그리지 않음, 메모리만 — 텍스처는 2048 제한).

#### 6. 예외

| 상황 | 처리 |
|---|---|
| F-35B에서 E/F로 돌아감 | 모든 공용 부품이 E 자리 · 크기로, 성능은 원래 값, 바퀴 반지름 원래대로, 애니메이터 복사 꺼짐 |
| 후방석 승객 | F-35B는 1인승 → 바꾸기 전에 내림(6-373) |
| 특수무장 발사가 무장창 안 콜라이더에 걸림 | 앵커를 문 아래로(실증), 모듈 발사 무시 목록에 F-35B 콜라이더 포함 |
| RGP · TLP처럼 빛줄기가 포구에서 나가는 무장 | 무장창 앵커에서 나간다(포드 모형 · 섬광은 숨김) |
| 원격 · 늦게 들어온 사람 | 형식 번호 하나로 같은 모델 · 위치 · 애니메이션 |
| HHI 모델 파일이 없는 환경(다른 PC · 커밋 체크아웃) | Profile_F35B가 빈 모델이 되고 형식 버튼에서 건너뛴다(Setup Check 경고) |
| 데칼 건 · 꾸미기 미리보기 | 4단계 전까지 E/F만 |
| 무게 · 삼각형 | 꺼진 형식은 그리지 않음. 그래도 기체 4대 × 모델 메모리 |

#### 7. 진행

① 틀 보강(위 5의 4가지) → ② 설치 도구 `ACO_F35BInstaller`(모델 · 높이 맞춤 · 앵커 · 콜라이더 초안 · 성능 · 애니메이터 복사 · 문구) → ③ Setup Check → ④ ClientSim 확인(형식 전환 · 좌석 시점 · MFD/지도 보임 · 바퀴 접지 · 캐터펄트 출격 · 애니메이션 · 발사 위치) → 체크리스트.

### 6-375. 기종 고르기 — 로드아웃 패널 기종 탭 (구현 2026-11-28 — 처음 만든 기체 선택 창을 대신)

- **사용자 결정(2026-11-28)**: "35B 선택을 해금 요소로", "복좌는 무료", "선택창에 기체 실루엣이랑 성능 그래프 · 특징", "F형은 둔한 대신 조금 단단하게, 35는 날렵한 대신 좀 약하게", "로드아웃에 기체 탭을 만들어서 거기서 구매하고 고르게", "A로 하고 150만"(명단 카드 버튼은 기종 탭을 연다). 처음 구현한 팝업 창(명단 카드 자리를 덮는 형식 카드 — 아래 '이전' 참고)은 뺐다.
- **기종 탭**(`ACO_Shop.TAB_AIRCRAFT` = 7, ~~상점 탭 줄 맨 앞에 보임 — 격납고 판 14~~): 강화 줄 · 상세 칸 · 구매 버튼 대신 기종 카드 3장(E · F · F-35B, 안 쓰는 형식은 숨김).
- **머리 탭 [강화] [기체 선택](2026-11-28 사용자 "기체선택은 강화안에 말고 강화랑 같은 뎁스에", "강화가 앞에오게" — 격납고 판 15)**: 오른쪽 칸의 `강화` 제목 띠를 두 탭으로 나눴다(`HeaderTab_0` 강화 · `HeaderTab_1` 기체 선택, `ACO_HangarButton.ACTION_SHOP_HEADER` → `ACO_Shop.SelectHeader`). 강화가 앞 · 패널을 열면 강화. 강화 = 분류 탭 7개(기체 … 장비 — 기종 탭은 줄에서 뺌) + 강화 줄, 기체 선택 = 분류 탭 줄 · 탭 안내 · 상세 칸 · 구매 버튼을 숨기고(`UpgradeOnlyObjects`) 그 자리에 두 줄 안내(`AircraftInfo`) + 카드. 강화로 돌아오면 마지막으로 본 분류(`_lastUpgradeTab`). 이미 고른 머리 탭을 다시 누르면 그대로. 고른 머리 탭 = 초록 배경 + 금색 글자. 번역 표 `load.hdr.aircraft`(기체 선택 / AIRCRAFT / 機体選択). ClientSim 확인: 기본 강화 · 기체 선택 전환 · 장비 분류 기억 · 명단 카드 버튼(OpenAircraftTab) → 기체 선택 머리 탭.
  - 카드: 이름(금색) · `좌석 · 특징` · 위에서 본 실루엣(보유 = 밝은 초록, 미보유 = 어두운 회색) · 성능 그래프 6항목 × 10칸 · 버튼. 지금 형식 카드는 금색 테두리.
  - 그래프(`StatRaw` · `StatCells`): 속도 = √(최대 추력 ÷ 공기 저항), 가속 = 최대 추력, 선회 = 피치 세기, 롤 = 롤 세기, 연료 = 용량 ÷ 소모, 내구 = 체력. E를 7칸으로 두고 차이 1%마다 0.15칸(1~10칸). 지금 값: E 7·7·7·7·7·7, F 7·6·6·6·7·10, F-35B 5·5·8·8·7·5.
  - **카드 2차(2026-11-28 사용자 "선회 롤은 기동성 하나로 합치고, 연료도 빼줘, 대신 특성란" → "이렇게가자", 격납고 판 16)**: 그래프 4줄 — 속도 · 가속 · **기동성**(피치 세기 비율과 롤 세기 비율의 평균, E = 7칸 · 1%당 0.15칸) · 내구, 연료 뺌. 이름 아래 줄은 좌석만. 그래프 아래 **특성란**: 선 + `특성`(금색) + 한 줄에 하나 최대 3줄(`· 글자`, 색 = 프로필 `TraitKinds` — 0 기능 흰색, 1 장점 초록, 2 단점 주황). 프로필 `TraitKeys` · `TraitFallbacks` · `TraitKinds`(`ACO_AirframeInstaller.ApplyTraits` — E/F 설치와 F-35B 설치 둘 다 부른다). E: 표준 기체(흰) · 균형 잡힌 성능(초록). F: 후방석 무장 · 두꺼운 장갑(초록) · 둔한 기동(주황). F-35B: 수직 이착륙 · 날렵한 기동(초록) · 얇은 장갑(주황). 번역 키 `shop.aircraft.stat.maneuver` · `shop.aircraft.traits` · `shop.aircraft.trait.*`. 예전 `TraitKey`(한 줄 특징)는 화면에서 안 쓴다.
  - **특성 도움말(2026-11-29 사용자 "수직이착륙에 ? 아이콘 · 저속모드 튜토리얼" → "이렇게가자", 격납고 판 17)**: 특성 줄 오른쪽 끝(카드 안쪽 가장자리)에 `?` 버튼(40 × 36, 줄 글자 오른쪽 여백 48) — 프로필 `TraitHelp`(줄마다 도움말 번호, −1 없음 · `ApplyTraits`가 채움: F-35B 수직 이착륙 = `ACO_Shop.HELP_STOVL` 0)가 있는 줄만 켠다. 사기 전(★ 잠금)에도 누를 수 있다. 누르면 카드 자리 전체를 덮는 도움말 창(`TraitHelpPopup` — 뒤 버튼은 가려 안 눌림, 내 화면에서만): 페이지마다 제목 · 소제목 · 줄(번역 표 `help.stovl.*` — 속도는 kt), 아래 [< 이전] `n / m` [다음 >](첫 · 마지막 페이지에서 숨김), 오른쪽 위 X. 늘 1페이지부터, 탭 · 머리 탭을 바꾸면 닫힌다(`SelectTab` → `CloseHelp`). 버튼 동작 `ACO_HangarButton.ACTION_TRAIT_HELP`(10, Index = 카드 × 3 + 줄) · `ACTION_HELP_PAGE`(11, −1/+1/0 닫기). 페이지 정의는 생성기 `ACO_HUDBuilder.TraitHelpPages`(도움말 번호 · 제목 · 소제목 · 줄 키) — 도움말을 늘리면 HELP_* 번호와 페이지 줄만 더한다. 내용(2026-11-29 사용자 다듬음 — 합니다체, "=" 같은 기호식 문장 지양, 무장창 문 · 최대 속도 · 지면 근처 자동 내려앉기는 뺌, 진입 조건 자세히 → 3페이지): 1/3 들어가기(공중: 기어 내림 + 200 kt 아래 + 스로틀 끝까지 내림 + 크게 기울이거나 급기동 없이 1초(코드: 3G · 경사 60° · 피치 45° 미만) / 빠른 하강: 222 kt 아래 + 스로틀 최저 + 초당 10 m보다 빠른 하강이면 바로, 기어 필요 / 갑판 · 땅: 바퀴가 닿으면 처음부터) · 일반 비행으로(222 kt, 기어를 올려도 안 풀림) · 주의(기어 올린 채 감속 = 실속, 먼저 G), 2/3 조작(스로틀 = 전진 속도 · 끝까지 내리면 호버, 조종간 앞뒤 오르내림 · 놓으면 높이 유지, 좌우 미끄러짐, 요 제자리 회전, AB 없음), 3/3 이착륙(수직 착륙: 떠서 밀어 내려감 · 30 m 아래 기어 자동, 이륙: 당기면 수직 · 조금 달리다 당겨도 됨 · 캐터펄트 · 후크 없음). 격납고 판 18.
  - **F-35B 애프터버너(2026-11-29 사용자 "최대속도는 18과 비슷하지만 가속은 더좋게")**: AB 배수 1.1 → **1.46**(`ACO_F35BInstaller.AbMul` — HF 값 대신). 최대 추력 17 × 1.46 = 24.8(E 15 × 1.425 = 21.4의 116%), 공기 저항 0.00058 그대로라 AB 최고 속도 √(추력 ÷ 저항)이 E와 같다(100.05%). 비AB 추력 17(호버 · 저속 모드 · 가속 구간 — 가속 구간은 AB 바로 아래)은 그대로, 비AB 최고 속도 E의 99%. 그래프 속도 7 · 가속 9 · 기동성 8 · 내구 5.
  - **F-35B 좌석 5 cm 뒤로(2026-11-29 사용자 "35의 앉는 위치를 약간 뒤로")**: `ACO_F35BInstaller.SeatBack` 0.05 — HF 눈 기준점 맞춤(seatDelta)에 기체 뒤쪽 5 cm를 더해 좌석 앵커와 HUD 앵커를 같이 옮긴다.
  - 버튼: 보유 · 고를 수 있음 = `선택`(초록) / 지금 형식 = `현재 기종` / 미보유 = `구매  1,500,000 CR`(금색) → 누르면 `한 번 더 누르면 구매`(3초 안에 다시 누르면 산다) / 크레딧 부족 = `n CR 부족`(회색) / 못 바꿈 = 이유(명단에 들어가야 · 모두 준비 완료 잠김 · 사용 중이거나 재출격 대기).
  - 명단에 들어가기 전에도 탭을 보고 살 수 있다(고르기만 막힘). 0.5초마다 다시 그린다(명단 · 탑승 상태 반영).
- **보유 · 가격**: E · F 무료, F-35B ~~1,500,000 CR~~ → **프레스티지 ★1 이상 + 1,000,000 CR**(2026-11-28 사용자 "35 구매조건을 프레스티지 1이상으로" → "100만크레딧정도로 낮추자" — ★1까지 강화 만렙 약 321만 CR이 이미 들어 가격을 내림). 프로필 `PrestigeRequired`(F-35B 설치 도구 `PrestigeRequired = 1`), ★0이면 카드 버튼 `★I 필요` + 둘째 줄 가격(회색 · `load.prestige.req`) · 누르면 거절 + `shop.aircraft.needprestige` 안내, 실루엣 · 그래프 · 특징은 그대로 보인다. 이미 보유(디버그 OWN 등)면 조건 없이 쓴다 — 사는 것만 막는다. 프레스티지 ★1 확인 창 보상 줄에 "F-35B를 살 수 있습니다"를 더했다. 저장 키 `aco_aircraft_f35b`(`ACO_PlayerProgress.KEY_AIRCRAFT` + 프로필 `UnlockId`, 프레스티지에도 남는다 — 강화만 초기화). `ACO_PlayerProgress.BuyAircraft` · `IsAircraftOwned` · `DebugSetAircraftOwned`. 가격 · 키는 프로필(`Price` · `UnlockId`)에 — F-35B 설치 도구가 채운다.
- **고르기**(`ACO_GameFlow.PickAircraftType` · `AircraftChangeBlock`): 내 명단 칸 기체만, 권한은 예전과 같음(ALL READY 전 · 기체 살아 있음 · 조종석 빔). 후방석 승객 강제 하차 뒤 전환도 그대로. 미보유 F-35B가 내 칸에 있으면(저장을 지웠거나 디버그 잠금) E로 되돌리고 안내(`flow.msg.aircraftreverted`, 3초 간격).
- **선호 기종(2026-11-28 사용자 "슬롯에 들어가 있지 않더라도 기체를 고를 수 있게" — 설계 승인)**: 명단 칸이 없어도 기종 탭에서 보유 기종을 고르면 선호 기종으로 저장(로컬, 키 `aco_pref_aircraft` — int 기종 번호, -1 = 고른 적 없음, 프레스티지에도 남음). 명단 칸에 들어가거나 옮기면 그 칸 기체가 선호 기종과 다를 때 한 번 맞춘다(`ACO_GameFlow.ApplyPreferredAircraft` — 누가 탐 · 재출현 · ALL READY 잠김이면 그 칸에 있는 동안 다시 본다, 후방석 승객이 있으면 지금처럼 내리게 한 뒤 — 그 칸에서 한 번만 요청, 실제로 바뀐 뒤에만 `flow.msg.prefapplied` 안내). 명단에 있을 때 고르면 지금처럼 바로 바꾸고 선호도 같이. 선호가 없으면(-1) 칸 기체를 그대로 둔다. 선호 기종을 더 보유하지 않으면 선호를 지운다. 카드: 명단 밖에서 선호 기종 = 금색 테두리 + `선호 기종`, 나머지 보유 기종 = `선택`. 번역 표 `shop.aircraft.preferred` · `shop.aircraft.prefset` · `flow.msg.prefapplied`, 탭 안내 문구 수정.
- **명단 카드 기체 버튼**(A안): `ACTION_AIRFRAME` = 권한 확인 뒤 모든 로드아웃 패널(`ACO_GameFlow.Shops` — Bake가 잇는다)의 기종 탭을 열고 `로드아웃 패널의 기종 탭에서 고르세요` 안내. 작전 콘솔의 팝업 창은 뺐다(콘솔 판 9). `RefreshPicker` · `AirframePickers` 코드는 빈 배열로 남아 아무 일도 안 한다.
- **균형**(설치 도구가 프로필에 쓴다, 2026-11-28 승인): F 체력 E × 1.2(`ACO_AirframeInstaller.FHealthMul`, 추력 95% · 기동 93%는 그대로), F-35B 체력 E × 0.85 · 피치 · 롤 세기 E × 1.08(예전 롤 × 0.9를 바꿈, 추력 · 애프터버너 그대로 — `ACO_F35BInstaller.ManeuverMul` · `HealthMul`).
- **특징 글자**: E 스탠다드 / F 후방석 무장 · 둔하지만 튼튼함 / F-35B 수직 이착륙 · 날렵하지만 약함(번역 표 `flow.airframe.*.trait`).
- **실루엣**(`Editor/ACO_AircraftSilhouette.cs`, 메뉴 ACO → Airframe Variant → Build Aircraft Silhouettes, F-35B 설치 끝에 자동): E 프리팹 사본을 미리보기 장면에 두고 형식마다 위에서 직교로 두 번(검정 · 흰 배경) 찍어 차이로 흰 실루엣 PNG를 만들고 프로필 `Silhouette`에. 스킨 메시는 구운 정점으로 크기를 잰다(렌더러 bounds가 수십 m). 파일: E · F `Generated/Silhouettes`(Pit-bool 파생 — gitignore), F-35B `Assets/HHI/Generated/Silhouettes`.
- **디버그 패널**: `F-35B: OWN` · `F-35B: LOCK`(`ACT_AIRCRAFT` — 로컬 · 저장, 디버그 판 9).
- **번역 표**: `shop.tab.aircraft` · `shop.tabinfo.aircraft` · `shop.aircraft.*`(안내 · 구매 확인 · 버튼 · 이유 · 그래프 항목 6개) · `flow.msg.pickinloadout` · `flow.msg.aircraftreverted`.
- **이전(처음 구현 — 뺐음)**: 명단 카드 기체 버튼 → 명단 자리를 덮는 팝업(형식 카드 이름 · 좌석 · 특징, 로컬, 조건이 깨지면 자동 닫힘, `ACTION_AIRFRAME_PICK` · `ACTION_AIRFRAME_CLOSE`).
- 체크리스트 7-437.

### 6-376. 기체 형식 4단계 — F-35B 도장 · 표시 · 데칼 (4a 도장 · 4b 표시 · 4c 데칼 구현 2026-11-28)

- **사용자 결정(2026-11-28 "ㄱㄱ")**: 도장은 "부위별로 F/A-18 좌표에 맞춰 굽기"(셰이더 · 무늬 그대로), 표시는 형식별 고정점 + F-35B 표면에 맞춘 라운델 판, 데칼은 스튜디오에 F-35B 미리보기(겉면만 가벼운 사본) + 기종별 자리 키. 순서 4a 도장 → 4b 표시 → 4c 데칼, 단계마다 렌더 확인.
- **4a 도장(`Editor/ACO_F35BPaint.cs`)**: 무늬는 F/A-18 기체 좌표(Main.E 로컬)로 계산하므로 F-35B 정점을 부위별로 E의 같은 부위 좌표로 옮겨 UV2에 굽는다.
  - 수직꼬리: 두 기체 모두 기울기 0.38 — 뿌리 → 끝 높이 비율 · 앞뒤 비율 · 꼬리 면에서의 거리를 그대로 옮김. 주날개 · 수평꼬리: 날개폭 비율 · 앞뒤 비율. 동체: 길이는 기수 · 캐노피 앞(−4.4 → −4.83) · 날개 뿌리 앞전 · 꼬리 끝 맞춤, 폭은 그 자리 동체 폭 비율(두 모델에서 0.25m 칸으로 잼), 높이 그대로.
  - 칠하는 곳: F-35B 모델에서 몸체 재질(本体) 칸이 있는 렌더러 — 몸체 · 조종면/무장창 문 · STOVL 문 · 사다리 덮개(사다리 · 레이더 반사판 · 조종석 화면 제외). 흡입구 안 등은 E와 같은 광선 검사. 정점 마스크는 면적 가중 평균(큰 날개 삼각형이 안쪽 면과 정점을 나눠 써서 단순 평균이면 넓은 면이 빠졌다).
  - 굽는 미리보기 씬에서 기체 자체 충돌체를 끈다(F-35B 날개 상자 충돌체가 광선을 막았다). 도장 머티리얼은 금속성 0 · 광택 0.3(F-35B 금속 맵이 강해 위에서 보면 하늘이 비쳐 색이 지워졌다), 세부 밝기 기준(_DetailRef)은 두 텍스처 평균 밝기 비로.
  - 파일: 마스크 메시 `Assets/HHI/Generated/PaintMasks/PaintMask_F35B_*` · 도장 머티리얼 `Assets/HHI/Generated/ACO_Paint_F35B.mat`(HHI 파생 — 커밋 안 함). 기존 마스크에 덮어쓸 때 색 · UV2를 다시 대입해 GPU에 올린다(CopySerialized만으로는 에디터 화면에 옛 마스크가 남았다).
  - 연결: `ACO_PaintInstaller.Install`이 E/F 다음에 F-35B를 같은 `ACO_VehiclePaint` 목록에 붙이고(Setup Check `IsCurrent`도 F-35B 수 포함), F-35B 설치(모델을 새로 만든다)가 끝나면 도장 설치를 다시 돌린다. 프로필 `PaintSupported` = true. 도장 고르기 카드 그림은 F/A-18 그대로.
  - **꼬리 무늬 고침(2026-11-28 사용자 "수직 꼬리 도장 이상, 성조기")**: ① E 꼬리 앞전 · 뒷전을 셰이더 식(앞전 3.6 + 0.894z, 뒷전 7.1 − 0.08z)으로 — 처음엔 뿌리를 잘라 잰 값이라 F-35B 꼬리가 E 꼬리 뒤쪽 띠에만 대응돼 성조기 별 칸이 구석에 눌렸다. ② F-35B 꼬리 뿌리 앞전 4.97(처음 5.79 — 앞전 뿌리 정점이 동체로 처리돼 별이 빗금처럼 번졌다). ③ 수평꼬리: 뿌리 기준 1.78(뿌리 정점이 동체로 빠졌다) · 높이를 E 수평꼬리(z −0.74)로 옮김(수평꼬리 무늬 조건 z −1.0 ~ −0.4에 안 걸려 사선 무늬 수평꼬리가 회색이었다) · E 수평꼬리 치수는 셰이더 무늬 28 주석 값. 꼬리 확대 렌더 `RenderSheet(..., fin: true)`로 E와 나란히 확인. 스튜디오 미리보기는 도장 마스크를 복사해 굽기 때문에 설치 순서를 표시 → 도장 → 스튜디오 → 샘플 빌드 지킴이로 바꿨다.
  - **별 · 옆구리 줄 고침(2026-11-28 사용자 "성조기 별 찌그러짐 — 반복시키든가", "기수 옆 줄무늬 끊김")**: F-35B 꼬리는 작고 끝이 넓은 사다리꼴이라 F/A-18 좌표로 늘리면 별이 눌리고 큰 삼각형 보간으로 간격이 흔들린다 → 셰이더에 꼬리 실제 미터 좌표(TEXCOORD3 — x 앞전에서 뒤로, y 꼭대기 띠 아래 깊이, z 1 = 꼬리 · 2 = 그 밖 F-35B, w 그 높이의 시위 길이)를 넣고 성조기(무늬 30) 별 격자를 그 좌표로 반복(간격 0.142 × 0.117m, 반지름 0.037, 줄마다 반 칸 · 중심은 앞전 기울기 상수 1.014, 모양은 똑바로). 청색 칸 뒤 경계(시위 절반)도 꼬리 좌표 x / w로 잰다 — E 좌표로 재면 큰 삼각형 보간 때문에 경계 안쪽이 꺾였다(2026-11-28 사용자 "성조 꼬리날개 안쪽이 꺾여 있다", 고친 뒤 양쪽 직선 확인). 다크라인 · 별 띠(무늬 25 · 26 · 27)는 F-35B면 옆면 조건(폭 0.66 → 1.5, 법선 x 0.85 → 0.35)을 넓힘 — 조종석 아래 흡입구 옆 · 차인 모서리에서 끊겼다. **E/F 마스크 · 파일런 사본에도 UV3 = 0을 넣었다(마스크 판 2)** — 비워 두면 셰이더가 다른 채널 값을 읽어 E 성조기 아래 줄이 F-35B 경로로 빠졌다. 기존 마스크를 덮어쓸 때 색 · UV2 · UV3를 다시 넣어 에디터 화면에도 바로 반영. 고르기 카드 셰이더는 그대로(꼬리 좌표 없음).
  - 상어 이빨(무늬 31, 2026-11-28 사용자 "35는 눈 위치를 살짝 내리자"): F-35B만 눈 · 눈꺼풀을 10cm 내림(셰이더 eyeDrop). 입은 그대로(F-35B 기수가 짧아 E보다 짧고, 턱 밑 EOTS 유리는 칠하지 않음).
  - 검토 렌더: `ACO_F35BPaint.RenderSheet(형식, 시작, 개수, 파일)` — 200종을 위 · 옆 두 모습으로(Assets/_ACO_Local/F35B_bay_renders/45_*). 부위 무늬(날개 끝 · 꼬리 투톤 · 기수 · 별 띠 등)가 F-35B 제자리에 맞음.
- **4b 표시(`Editor/ACO_F35BMarks.cs`, 구현 2026-11-28)**: E/F 판은 E 곡면에 맞춰 휘었거나 E 날개 · 플랩 뼈대에 붙어 있어 옮겨 쓸 수 없다 → E 판을 복제해 이름 끝에 `.F35B`를 붙이고 F-35B 표면 자리로 옮긴다(미리보기 씬에서 F-35B만 켠 바퀴 올림 자세 스킨 메시에 광선).
  - 자리(Main.E 로컬, 2026-11-28 사용자 렌더 지정 반영): 헐넘버 기수 옆(y −5.0) · 콜사인 캐노피 아래 선(y −3.5) · 킬마크 캐노피 앞 아래 패널(헐넘버 뒤, 뒤 끝 y −4.1에서 기수 쪽으로) — 콜사인 · 킬마크는 캐노피 사선 · 기수 옆 각진 선을 따라 기수 쪽으로 9° 내려가게 · 꼬리 끝 헐넘버(꼬리 높이 85%) · 날개 헐넘버 날개 윗면 뒤 안쪽(x ±3.0, y 4.4, 글자 줄이 뒷전 기울기를 따름) · 라운델 동체(날개 앞 아래 둥근 패널 y −0.4, z −0.8) · 날개 위아래(x ±3.9, 앞전 뒤젖힘에 맞춰) · 꼬리(높이 60%, 앞전 쪽 y 6.42).
  - 런타임: `ACO_VehicleMarks.TypeRoots`(형식별 글자 묶음 — E/F = Marks, F-35B = Marks.F35B, 지금 형식만 켠다) · `FlapTypeMasks`(날개 판 형식 비트) · `ACO_VehicleDecal.RoundelTypeMasks`(E/F 판 3, F-35B 판 4). 라운델은 이제 데칼 지원이 아니라 표시 지원(`MarksAllowed`)으로 켠다 — F-35B `MarksSupported` = true, 데칼(프로젝터)은 4c까지 꺼짐.
  - 곡면: 글자는 `ACO_MarkSurfaceFit.FitPlate`(판별 3차 곡면, 최대 어긋남 0.5 ~ 1.9cm), 라운델은 `ACO_RoundelBuilder.BuildPlate`(격자). 파일은 `Assets/HHI/Generated/Marks`(HHI 파생).
  - 보존: 기존 생성기(라운델 Ensure · 플랩 · 꼬리 헐넘버)는 `.F35B` 판을 지우지 않고 뒤에 남긴다. F-35B 설치 → 표시 설치 → 도장 설치 순으로 이어 돈다. 검토 렌더 `ACO_F35BMarks.RenderReview`(Assets/_ACO_Local/F35B_bay_renders/51_*).
- **4c 데칼(`Editor/ACO_F35BStudio.cs`, 구현 2026-11-28)**: 데칼 스튜디오 미리보기 전환이 E → F → F-35B → E(버튼 글자 F-35B). F-35B 미리보기는 바퀴 올림 자세의 겉면(몸체 · 조종면/무장창 문 · 엔진 · 노즐)만 샘플 기준점 좌표의 정적 메시로 구운 것(약 7.7만 삼각형 — 바퀴 · 내부 · 조종석 · 무장 없음, 그래서 E처럼 바퀴로 서지 않고 그 높이에 떠 있다). 도장 마스크를 옮겨 도장 탭 미리보기가 되고(샘플 빌드 지킴이 포함), 몸체 메시 충돌체(레이어 17)로 데칼 건이 겨눈다.
  - F-35B 미리보기일 때 F/A-18 미리보기 묶음 · 라운델 판은 끈다(`PreviewNotF35Objects`) — [표시] 탭 샘플 표시는 아래 4d.
  - 데칼 자리 키: E/F = default, F-35B = "f35b"(스튜디오 `PreviewDecalKeys` · 실기체 `ACO_VehicleDecal.TypeDecalKeys`) — 미리보기를 바꾸면 그 형식에서 정한 자리를 불러오고, 데칼 건으로 찍으면 그 키로 저장. 탑승할 때 지금 형식의 키로 보낸다. F-35B 프로필 `DecalSupported` = true.
  - 파일: `Assets/HHI/Generated/StudioPreview`(HHI 파생). F-35B 설치 → 표시 → 스튜디오 → 도장 순으로 이어 돈다. ClientSim에서 스튜디오 버튼 전환(F → F-35B → E) 확인.
- **4d 표시 미리보기(`ACO_F35BStudio.InstallMarks`, 구현 2026-11-28 승인)**: 스튜디오를 F-35B로 바꾸면 [표시] 탭 샘플에도 실기체 F-35B 자리의 헐넘버 · 콜사인 · 킬마크 · 꼬리 헐넘버 · 플랩 헐넘버 · 라운델이 보인다.
  - 실기체 `Marks.F35B`를 샘플 `ACO_Marks` 아래에 복사(기준점이 같아 자리 그대로) — 샘플 표시 `TypeRoots` = Marks · Marks · Marks.F35B, 글자 · 킬마크 배열에 덧붙임. 플랩 헐넘버 · 라운델 `.F35B` 판은 기체 기준 자리로 미리보기 묶음 아래 `Marks`에(F-35B일 때만 보임), 플랩 형식 비트 3/4, 스튜디오 `PreviewRoundels` · 비트에 덧붙임.
  - 샘플 표시는 실기체가 없어 늘 E 형식이었다 → `ACO_VehicleMarks.SetPreviewType`(Airframe이 없을 때 쓰는 미리보기 형식), 스튜디오가 형식을 바꿀 때 `PreviewMarks`로 알린다(Bake가 잇는다). 샘플 `ACO_Marks`는 이제 F-35B일 때 끄는 묶음에서 빠진다.
  - 보존: 라운델 Ensure · Setup Check(`Missing`)가 스튜디오 `.F35B` 판을 지우지 않고 앞부분만 비교. 플랩 · 꼬리 헐넘버 생성기는 이미 `.F35B`를 남긴다.
- **4e 무장 미리보기(`ACO_F35BStudio.BakeOpen`, 구현 2026-11-28 승인 — 사용자 "무장 미리보기는 내부 무장창이 열린 상태로")**: 격납고에서 무장을 보면 F-35B 미리보기는 양쪽 무장창 문이 열리고 실기체가 다 꺼냈을 때 자세로 무장이 보인다.
  - 굽기: 미리보기 씬에서 실기체 F-35B가 특수무장을 고른 자세를 그대로 만든다 — 형식 부품 · 렌더러 · 공용 부품 앵커(ACO_AirframeVariant와 같게), 바퀴 올림, 문 클립(AAM ON · AGM ON) 끝, 문 따라가기 · 스윙 레일 70°(ACO_AnimatorMirror 계산 그대로). 특수무장 모형 묶음(`ModuleIds → ModuleVisuals`, 여러 무장이 한 묶음을 나눠 씀 — 4AAM · HVAA · HPAA = MRAAM 등)마다 켜진 렌더러를 기체 기준 자리로 복사해 `Weapons/<묶음>`(꺼 둠). 무장창 문 렌더러를 열린 자세로 한 번 더 구워 `F35BPreview_Bay_Open`(도장 마스크 포함).
  - 격납고: `ACO_Loadout.PreviewVisualsF35`(PreviewVisuals와 같은 순서, 같은 묶음 여러 칸) · `PreviewBayOpen` / `PreviewBayClosed` — F-35B 묶음이 있는 무장을 보면 문을 연다. 어느 형식이 보일지는 스튜디오가 켠 묶음(부모)이 정한다. 무장 목록 순서가 바뀌면 카탈로그가 `LinkLoadouts`로 다시 잇는다.
  - 소모품(연료탱크 · 장갑판 · 대응탄 포드 · 추가 파일런) · ECM(내장): F-35B 묶음이 없어 아무것도 안 보이고 문도 닫힘. 날개 파일런 AIM-9X(일반 미사일)는 실기체처럼 미리보기 겉면에 늘 붙인다.
  - RGP-D: 실기체에서 이미 캐패시터 포드(바깥 `pyron.short.L/R`)는 숨기고 레일건 2개만 레일로 내린다(같은 쪽 두 번째 포드 숨김 규칙) — 미리보기도 같다(사용자 "캐패시터 포드 빼고 레일건만", 실기체도 같게 — 확인 결과 이미 그렇게 동작).
  - **전시 자세 바퀴 내림(2026-11-28 사용자 "기어도 내린 상태로 전시")**: 스튜디오 F-35B 미리보기 · 열린 무장창 굽기를 바퀴 내린 자세(GearUp 클립 0초)로, 바퀴 렌더러(ギア, 약 16만 삼각형)도 겉면에 넣음 — 미리보기 합계 약 27만 삼각형(무장 · 무장창 내부 제외). 바퀴 충돌체 접지점은 E와 같고(기체 기준 0.23), F-35B 바퀴 메시 아랫면은 E보다 6.7cm 낮다(실기체도 같음).
  - **2차 고침(2026-11-28 사용자 "미리보기 모델 일부 없음 · 기어 묻힘 · 윤곽선 · 꼬리(안쪽 · 뿌리) · 한쪽 날개 뿌리 · 벌집 · 기수 체크 찌그러짐 — 같은 곳 칠하는 다른 도장도", 여러 번 렌더로 확인)**:
    - 바퀴 높이: F-35B 바퀴 메시가 갑판(샘플 기준 0.10)보다 주 바퀴 12cm · 앞바퀴 16cm 아래였다(콜라이더 접지점은 E와 같음) — `ACO_F35BInstaller.ModelLift` 0.12로 프로필(모델 · 충돌체 · 앵커)을 올리고 바퀴 · 무게중심 앵커는 제자리, 앞바퀴 콜라이더는 `NoseWheelDrop` 0.04 더 내림(기수 약 0.4° 들림). 도장 · 표시 · 스튜디오는 올린 양(`ACO_F35BPaint.LiftWorld` = 프로필 로컬 위치)을 빼고 예전 치수를 쓴다. 스튜디오 정적 미리보기는 앞바퀴 다리를 그만큼 줄인다(`NoseStrut`). 갑판 위 바퀴 아랫면 0.102 ~ 0.104.
    - 스튜디오 미리보기: 모델 전부(타고 있을 때만 보이는 것 · 글자 제외) — 약 43만 삼각형. 무장창 안 잘라 넣던 것은 뺌.
    - 꼬리 뿌리: 꼬리 면은 z 0.03까지 내려온다(0.53은 패널선) — 뿌리 치수(뿌리 z 0.03 · 앞전 4.46 · 뒷전 6.76)를 고치고, 꼬리 판정은 꼬리 면 ±0.12m · 그 높이 앞전 −0.10 ~ 뒷전 +0.40 · z −0.07 이상. 바깥을 보는 면(법선 x > 0.8)은 뿌리 아래 옆벽까지(z −0.31, 허용 폭 0.12 + 0.6 × 뿌리 아래 깊이 — 사용자 "꼬리 바깥이 파먹은 것처럼": 뒤쪽 뿌리 아래 옆벽이 몸색이라 계단처럼 파였다), 안쪽은 그 아래가 갑판이라 그대로. 안쪽 아래 경계(뿌리 z 0.12 아래)는 셰이더가 실제 좌표로 곧게 자른다 — z −0.06 위 + (꼬리 면에서 안쪽 9cm 안 또는 법선이 가운데를 봄 sx < −0.3)(사용자 "안쪽 뿌리 울퉁불퉁 — 일자로": 정점 표시 경계는 앞전 필렛 · 러더 힌지 정점에서 V자 · 계단, 거리만으로 자르면 뿌리 페어링 혹이 파였다). 셰이더 꼬리 영역은 F-35B면 굽을 때 적은 꼬리 정점 표시(UV3.z 1 / 2)로 정한다(F/A-18 법선 조건이 러더 힌지 홈에서 뒤집혀 안쪽 뿌리에 톱니 · 홈).
    - 부위 이음: 꼬리 · 주날개 · 수평꼬리와 동체 좌표를 뿌리 근처 띠에서 부드럽게 섞는다(`FinW` · `WingW` · `HtW` — 부위 식은 뿌리 밖으로 연장). 한쪽 날개 자리(`wingAny`)는 F-35B 실제 좌표 |x| > 1.95로(뿌리 선이 곧게).
    - 실제 좌표 채널: F-35B 마스크 UV4 = 실제 좌표(올리기 전 Main.E 로컬). 셰이더 `pr` — 반복 무늬 모양(얼룩 · 스플린터 · 디지털 · 체크 · 다즐 · 벌집 · 호랑이 · 위장 칸 · 물결 · 별)은 pr로, 자리는 옮긴 p로. 자리 안 칸 크기는 F-35B가 작아 꼬리 · 날개 끝 0.78배 · 기수 0.63배, 기수 체크는 기수 축 둘레로 감아 찍는다. 마스크 판 3.
    - 윤곽선(무늬 36): F-35B는 자기 평면 윤곽(실측) 20cm 안쪽 꺾은선 · 꼬리 앞전 · 끝 15cm 안쪽 · 기수 차인 선(z −0.56 + 0.0944(y + 6.6)). 스타더스트(37)도 F-35B 윤곽 · 꼬리 치수로 모서리를 피한다.
    - 셰이더 컴파일: 4점 평균을 반복문으로(무늬 함수를 한 번만 컴파일 — 펼쳐 넣어 몇 분씩 걸렸다), 긴 반복문은 [loop].
  - **원래 라운델 지우기(2026-11-28 사용자 "기본 텍스처의 자위대 라운델 전부 자연스럽게 지워줘")**: 몸체 알베도(8192²)에 그려진 원 6개(위 날개 2 · 아래 날개 2 · 동체 옆 2 — ACO 라운델을 끄거나 도장하면 비쳤다)를 `ACO_F35BRoundelErase`가 지운 복사본(`Assets/HHI/Generated/F35B/F35B_Body_Albedo_NoRoundel.png` — HHI 파생, git 제외)을 만들어 몸체 재질(本体)의 _MainTex로 건다. 원 = 바탕보다 밝은 테두리 픽셀로 중심 · 반지름을 재고 반지름 + 4px 안을 둘레 값으로 라플라스 채움(바탕이 평평한 색이라 이음 없음 — 8배 대비로 확인). 노멀 · 금속성 · 발광 맵에는 원이 없다. F-35B 설치 · 도장 설치가 도장 머티리얼 만들기 전에 부른다(복사본이 있으면 다시 안 만듦, 메뉴 `ACO/Airframe Variant/Erase F-35B Base Roundels`는 다시 만듦). 원본 PNG는 그대로.
  - **무장창 무장 자리 고침(2026-11-28 사용자 "미사일이 떠 있거나 무장창 밖 — 듀얼 런처를 무장 하나로 묶은 것 아냐?", "LGB 스윙 런처 위치도 안 맞음")**:
    - 듀얼 런처: 호넷 LAU-115(4AAM · QAAM · HVAA · HPAA · SASM · CCAA가 쓰는 MRAAM · SRAAM 묶음)는 파일런 하나에 미사일 2발 — 설치기가 파일런째 재서 가운데가 두 발 사이로 잡혀 한 발은 문 밖에 떴다. 문에 붙이는 단위를 **무장 한 발**로(`WeaponUnits` — 다른 무장 렌더러 아래가 아닌 무장 렌더러). 첫 발은 파일런째 옮기고, 같은 파일런의 다른 발을 다른 문에 붙일 때는 그 발만 옮긴다(공용 부품 · 미러 순서 = 부모 먼저). 안 붙이는 같은 파일런의 발은 그 발만 숨김. 4발 무장은 한쪽 바깥 문 · 안쪽 문 한 발씩.
    - 어댑터: 오브젝트 이름이 무장 이름인 어댑터(`AGM-88 (2)` — 메시 AGM-88_adpt)가 F-35B에서 보였다 — 장착 부품 판정에 메시 이름(`_adpt` · `LAU-`)도 본다.
    - LGB: GBU-24는 스킨 메시라 sharedMesh를 렌더러 transform으로 옮겨 재면 눕혀진 채 높이 1.06 m로 나와(실제 0.49) 레일 빔과 폭탄 사이가 31 cm 떴고 닫힌 문 아래로 나왔다 — 정점 재기(`WorldVerts`)는 스킨 메시를 지금 뼈 자세로 구워서. 빔과 폭탄 사이 0, 닫힘 상태 안에 들어감.
    - **닫힌 무장창에 맞춤(2026-11-28 사용자 승인 "사이즈를 조금 줄일까?" → ㄱㄱ, "위치가 맞을 때까지 여러 번 확인")**: 무장창 바닥(문 · 몸체 바깥 면)은 가운데(z ≈ 0)가 깊고 앞뒤 · 옆으로 올라가는 오목한 모양이라 호넷 무장 모형이 끝 · 날개에서 문 밖으로 나왔다(TLP 전원 포드 18 cm 등).
      - 바깥 면 격자(`SkinGrid` — 몸체 · 문 렌더러를 2 cm 칸으로 위에서 래스터, 세로줄의 가장 낮은 면, 문 틈은 둘레 8 cm 안 최저값으로 메움)로 F-35B 자리의 모든 정점이 바깥 면 + 3 cm 위 · 무장창 앞뒤 끝(z −2.84 ~ 1.25) 안인지 검사(`Fit`).
      - 찾는 순서: 크기(1% 단위, 최소 60%)가 가장 큰 것 → 옮김이 가장 적은 것. 옮김 = 앞뒤 ±50 cm(5 cm 단위), 문 쪽은 문 면에서 띄움 최대 10 cm(2.5 cm 단위) · 문짝 안 좌우(가운데 → 안쪽 20 cm · 바깥쪽 10 cm). **F-35B에서만**(앵커 크기 — E/F는 그대로).
      - 문 쪽 무장(2026-11-28 사용자 "4개짜리 무장은 양쪽 도어에 나눠서"): 예전 고정 자리(x 0.67/0.90, y 1.55/1.50)는 문 면에서 15 ~ 30 cm 떠 있어 문이 열리면 두 발이 가운데 허공에 몰려 보였다 → 무장 아랫면을 **그 문짝 가운데 안쪽 면**(문 재질 内部의 가장 낮은 면)에 얹고, 문을 따라가는 점 = 무장 가운데(문 뼈 기준이라 열려도 문 면에서 같은 거리). 문짝 폭은 뼈 가중치로 재고(안쪽 문 x 0.14 ~ 1.09, 바깥 문 0.83 ~ 1.57 — 톱니로 겹침), 겹친 곳 가운데(0.96)를 경계로 가운데를 잡는다(안쪽 0.55 · 바깥 1.27).
      - **문에 고정 + 문 면 기울기(2026-11-28 사용자 "꼬리날개 핀이 반대쪽으로 튀어나옴 — 기울여서", "문 곡면에 맞춰서 기울여서 붙여줘")**: 무장이 기체 방향 그대로 문 점만 따라가서, 열린 문짝(휘어 있고 갈빗대 · 가장자리 턱이 있음)을 X자 날개가 뚫었다(ADAM · 4AGM 약 7 cm, QAAM 등). → 문 쪽 무장은 **문에 고정**(`ACO_AnimatorMirror.FollowRigid` — 켜면 FollowRot · FollowPivot이 문 뼈 기준, 문과 같이 돈다. 발사 지점은 꺼 둠 — 쏘는 방향은 기체 앞쪽)하고, 붙는 자리의 안쪽 면 기울기(좌우 ±12 cm · 앞뒤 무장 길이 80% 구간)에 맞춰 무장 '위'를 문 면 법선으로 기울인다. 문짝마다 그 뼈에 묶인 삼각형의 가장 높은 면(갈빗대 · 턱 포함, `SkinGrid` highest)보다 1 cm 위여야 맞춤 통과(고정이라 닫힌 자세에서 안 뚫으면 열려도 안 뚫는다). 굴림(길이 축) 0 ~ 75°(15°)도 같이 찾아 가장 큰 크기 → 덜 굴리고 덜 옮긴 것. 격납고 미리보기(`ACO_F35BStudio.PoseOpen`)도 같은 계산.
        - 확인(열린 자세, 무장마다 자기 문짝 삼각형만으로 축 → 정점 광선): 22개 중 20개 0 cm, LAGM 한쪽 2 cm(정점 3개) · LASM 12 cm(정점 12개, 문 경첩 쪽 가장자리). 닫힘 7방향 렌더 — 모두 안 보임.
      - **기총은 건포드에서(2026-11-28 사용자 "기총 하부의 건포드에서 나가게")**: 총구 파티클(GunParticle_pilot · _other · _Smoke) · 발사음(PlaneGun)을 HF 프리팹 자리(기수 위 z 7.43) 대신 동체 아래 가운데 건포드(ガンポッド) 코끝의 총열 돌출부로 — 포드 메시에서 맨 위 25 cm(동체에 붙는 페어링, 앞으로 더 뾰족함)를 빼고 가장 앞 정점들(3 cm 안) 가운데 + 5 cm 앞. (0, 0.95, −1.14) 올리기 전 · 렌더 확인. 건포드가 없으면 예전 자리.
      - **SCM · LASM · LAGM · ADAM은 스윙 레일로(2026-11-28 사용자 "큰 건 레일 형식이 낫겠다", ADAM "그렇게 해줘")**: `RailGroups`에 추가 — 한쪽 한 발이라 기존 레일(x ±0.85) 그대로. 레일 크기 SCM 90% · LASM 93% · LAGM 86% · ADAM 63%(닫힌 무장창 맞춤 — 레일은 윗면이 천장에 고정돼 굵고 긴 ADAM은 문 쪽(82%)보다 더 줄었다. 모형 자체가 커서 펼친 모습은 LASM과 비슷한 크기). 발사 지점은 무장 모형 밖이라 안쪽 문 지점을 따라간다(LGB와 같음) (2026-11-28부터 F-35B 전용 지점 — 아래 'F-35B 전용 발사 지점'). 레일 팔 · 핀 · 받침 0 cm, 닫힘 7방향 렌더 안 보임.
      - 레일 무장도 줄일 수 있게: 레일 부품이 무장 모형 안이라 같이 줄어드는 만큼 빔 · 핀 받침 · 팔 · 받침대 · 작동기는 자리 · 크기를 1/배율로 미리 벌려 둔다(스웨이 브레이스는 무장 표면에 붙어 같이 줄어듦). 보조 포드도 같은 식.
      - 결과(F-35B): 4AAM 100%(바깥 발 98%) · QAAM · UGB · 4AGM · LASM 100% · LAGM · SCM 97% · LAAM 95% · ADAM 79% · LGB 88% · RGP 86% · RGP-D 86 ~ 87% · TLP 발사기 78% · RGP 캐패시터 75% · TLP 전원 68% · 로켓 · MMP 100%. 문 쪽 무장은 문 면에서 5 ~ 10 cm.
      - 확인: 닫힘 — 15종 모두 바깥 면에서 3 cm 이상 안, 7방향 800×600 렌더에서 무장 없을 때와 같은 화면(원래 모델 표면의 0.5 cm 틈 1픽셀만 — 무장 종류와 상관없이 같은 자리). 열림 — 문 쪽 무장이 각자 문짝 옆, 레일 팔이 천장 받침 · 무장 핀에 0 cm로 닿음.
  - **LGB 스윙 레일(2026-11-28 사용자 "LGB는 좀 큰데, 얘도 레일로")**: `ACO_F35BInstaller.RailGroups`에 LGB 추가 — 문 안쪽 대신 레일(x ±0.85)로 내린다. 발사 지점은 포드 밖이라 로켓처럼 안쪽 문 지점을 따라간다 (2026-11-28부터 F-35B 전용 지점 — 아래 'F-35B 전용 발사 지점').
  - **F-35B 전용 발사 지점(2026-11-28 사용자 승인 — "무장 위치랑 발사 위치 35에 반영돼?")**: 무장창 무장이 같이 쓰던 E 파일런 발사 지점(한쪽 하나 — 안쪽 문 가운데 ±0.55를 따라감)은 문마다 나눠 단 4발 무장 · 레일 무장과 0.3 ~ 0.8 m 어긋났다(4AAM 바깥 발이 안쪽 자리에서, 4AGM은 두 발 사이, 레일 무장은 30 cm 안쪽 · 50 ~ 80 cm 뒤). 그래서 설치 도구가 **무장 모듈 · 슬롯마다** F-35B에서 보이는 그 칸 무장 모형 아래에 지점(`F35B_LP_<모듈>_<슬롯>`)을 만든다.
    - 고르기: 슬롯 i에 사라지는 모형(`SlotReadyIndicators[i]` — 4AAM)이 있으면 그 모형. 없으면 E 지점 쪽(좌우)의 보이는 무장을 안쪽부터 돌아가며. 자리 = 무장 가운데(정점 범위), 방향 = E 지점 방향 — 무장 아래라 문 · 레일과 같이 움직인다. 슬롯 수 = max(E 지점 수, `SlotCount`).
    - 실행 중(`ACO_AirframeVariant.ApplyLaunchPoints`): 프로필 `LaunchModules` · `LaunchStart` · `LaunchCount` · `LaunchPointsFlat`(U#은 배열 안 배열이 없어 펴서 둔다)로 형식을 바꿀 때 모듈 `LaunchPoints`를 바꿔 끼고, 그 형식에 없으면 처음에 적어 둔 원래 지점(E/F)으로 되돌린다. 모든 화면이 같은 형식 번호로 같게 한다. 지점이 지워졌으면(무장 모형을 다시 만듦) 그 칸은 원래 지점.
    - 탄 방향: 문에 고정된 무장은 문과 같이 기울어 지점도 앞 3 ~ 5° · 굴림이 틀어진다 → 프로필 `LaunchVehicleForward` → 모듈 `ACO_DFUNC_Missile.LaunchVehicleForward`(형식 스위치가 켜고 끈다): 자리는 지점, 방향은 기체 방향. E/F는 꺼짐(예전 그대로).
    - 결과(열린 자세 렌더 · 모듈 17개): 4AAM 바깥 ±1.24 · 안쪽 ±0.65(사라지는 모형 순서 — 바깥 먼저), 4AGM ±0.75 · ±1.14, 레일 무장 ±0.85(무장 가운데), 로켓 포드 가운데. 기본 미사일 · 기총 · MMP · RGP · TLP · RGP-D는 원래대로(무장 안 지점).
    - Setup Check: 지점이 비면 경고 → [고치기] = F-35B 설치 다시 + Bake(`ACO_F35BInstaller.LaunchPointsOk`).
- 체크리스트 7-438 · 7-439 · 7-440 · 7-441 · 7-442 · 7-443 · 7-444.
