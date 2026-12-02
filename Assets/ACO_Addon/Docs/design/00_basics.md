# 기초 — 구현 현황·핵심 결정·SAV 분석·파일 구조·셋업·다음 단계

> 설계 문서의 한 분야. 목차·작성 규칙은 `Docs/DESIGN.md`. 절 번호는 예전 DESIGN.md 그대로(코드 주석의 "DESIGN.md 6-xx"가 가리키는 번호).

## 0. 구현 현황

> 2026-11-19 기준. 자세한 내용은 각 절(6-NNN) — 표는 큰 줄기만 적는다.

| 기능 | 상태 | 파일 |
|---|---|---|
| NPC 전투기 비행 모델 (뱅크-투-턴, 월드축 분리 제어, 지형 회피) | ✅ | `ACO_NPCFlightController` |
| NPC 전투기 AI (순찰/추격/이탈, 요격 조준, 편대 간격) | ✅ | `ACO_NPCFighterAI` |
| 기동 동기화 (오차 기반 데드 레커닝) | ✅ | `ACO_NPCFighterNet` |
| SAM 포대 (탐지, 포탑, 레이더 콘/LOS) | ✅ | `ACO_SAMSite` |
| 미사일 런처 (락온·피락온 경고·탄약/재장전, SAV 미사일 호환) | ✅ | `ACO_MissileLauncher` |
| 자체 미사일 (직접 추적, 대응책, 접근 경고, 피격자 판정) | ✅ | `ACO_Missile` |
| NPC 기총 (시각 전용 파티클 + 타겟 오너의 조준 체류 판정) | ✅ | `ACO_NPCGun` |
| 격추/부활 (체력은 SaccTarget, 명시적 `Respawn()`), 격추는 오너 기준 | ✅ | AI/SAM |
| 프리팹 생성, 주변 NPC 목록 빌드 시 베이크 | ✅ | `ACO_PrefabBuilder`, `ACO_SceneBaker` (6-94) |
| CombatDirector — 공격 정원·대기 선회·교대·자기 방어 | ✅ | `ACO_CombatDirector`, AI |
| CombatDirector — LOD, 오너십 분산 | ⏳ | — (8절) |
| 미션 생성기 (풀 숨김 → 미션 시작 일괄 배치, 증원, 전투기 임무 엄호/CAP, NPC 작전 지역 25km) | ✅ | `ACO_MissionGenerator` |
| 고가치 표적 (공장/벙커, 방공 호위 링) | ✅ | `ACO_StaticTarget` |
| 미션 진행 — 페이즈 모듈(6-32: 타격 · SEAD · 제공권 · 스코어 어택 · 시한 표적 · 호위 · 콘보이 · 요격 · 상륙전 · 함대전 · 정밀 타격 · 터널 · 보스), 웨이브, 이벤트 | ✅ | `ACO_MissionManager`, `ACO_Phase*` |
| 호위 대상(아군 수송기/콘보이/LCAC — 서버 시간 항로, 적 우선 공격, 이동 방식 공중/해상/지상/공기부양, 행렬) | ✅ | `ACO_EscortUnit` (해상은 상륙전 LCAC · 함대전) |
| 전차 · 헬리콥터 · 곡사포(지상 항로 순찰/매복, 아군 지상 표적 포격) | ✅ | `ACO_MobileUnit` + `ACO_AAGunSite` / `ACO_ArtilleryGun` |
| 공격기 (지상·해상 호위 전용 적기) | ✅ | `NPC_Attacker` (6-43) |
| 육각 기둥 지형(씨앗 생성, 미션마다 새 지형, 경사 치마로 차량 통행) + 지형 장식(도시 · 마을 · 터널 · 항구 등) | ✅ | `ACO_HexTerrain` + `ACO_HexColumn`, `ACO_TerrainFeatures` |
| 게임 진행 — 참가 명단 · READY · 일제 출격 · 과반 자동 시작 | ✅ | `ACO_GameFlow` (6-15, 6-89) |
| 전투기 숙련도 (신병/베테랑/에이스, 편대 단위) | ✅ | 생성기 + AI |
| 팀 공통 점수(페이즈 배율), 제한 시간 실패, 결과 랭크(팀 격추 수 — 6-297) | ✅ | `ACO_MissionManager` |
| 점수 HUD(머리 고정), 표적 마커(사각형/육각형, TGT, 시선 정보) | ✅ | `ACO_ScoreHUD`, `ACO_TargetMarkers` |
| 작전판(격추 기록 + 디브리핑, 로컬) | ✅ | `ACO_MissionLog` |
| 무전 채터 — 자막 + 음성(ElevenLabs로 만든 클립, 한 · 영 · 일 자막) | ✅ | `ACO_Chatter` (6-19, 6-175) |
| 대공포 (포탑 리드 조준, 급기동 회피 가능, NPC 기총 판정 재사용) | ✅ | `ACO_AAGunSite` |
| 지상 유닛 원거리 잠재우기 (조종 중인 플레이어 기체 기준) | ✅ | `ACO_SAMSite`, `ACO_AAGunSite` |
| 부위 파괴형 함선 — 전함/구축함/항모/기함, 순항, 격침 연출 | ✅ | `ACO_Warship` + SAM/대공포 부위 |
| CIWS 미사일 요격 (구역 방어, 시간 방식, LASM 면역) | ✅ | `ACO_AAGunSite`, `ACO_Missile` (6-40, 6-186) |
| 보스 — 공중 요새 · 육상전함 · 잠수함 · 에이스(형제 · 레이저 · SHADE · LUNA · MR. S) | ✅ | `03_bosses.md` |
| 재화 · 강화 · 특수무장 · 상점 · 지원 호출(벙커버스터 · 급유 드론 · 가디언 드론 · 아군 편대) | ✅ | `ACO_PlayerProgress`, `ACO_VehicleUpgrades`, `ACO_Shop`, `ACO_SupportManager` (6-14, 6-22, 6-142, 6-143, 6-273) |
| CIC 도구 — 작전 테이블 웨이포인트 · 지역 편대 · 정찰 UAV · 고글 · 순항미사일 | ✅ | `ACO_Cic*` (6-275 ~ 6-293) |
| 비행 HUD(SAV HUD 대체) · HUD 설정 · 레이더 · RWR · 작전 테이블 | ✅ | `ACO_FlightHud`, `ACO_HudSettings`, `ACO_HudRadar`, `ACO_RWR`, `ACO_TacticalMap` (6-51, 6-17, 6-30, 6-20, 6-16) |
| 날씨 · 구름 · 비 · 낙뢰 · 물 연출 · BGM | ✅ | `ACO_Weather`, `ACO_CloudField`, `ACO_Rain`, `ACO_Lightning`, `ACO_WaterFx`, `ACO_Bgm` |
| 번역(한 · 영 · 일, VRChat 언어 따름) | ✅ | `ACO_Localization`, `Localization/ACO_Strings.tsv` (6-166) |
| 관전 · 데칼 · 라운델 · TAC 네임 · 튜토리얼 · 크레딧 / 업데이트 노트 | ✅ | `ACO_SpectatorCam`, `ACO_DecalStudio`, `ACO_TacName`, `ACO_TutorialPopup`, `ACO_CreditBoard` |
| 항모 함내 격실 · 캐터펄트 갑판 요원 | ✅ | `ACO_InteriorBuilder`, `ACO_CatapultCrew` (`07_interior.md`) |
| 이전 버전 인스턴스 알림 | ✅ | `ACO_VersionGuard` (6-296) |

---

## 1. 핵심 설계 결정

1. **NPC는 진짜 SAV 컴포넌트를 가진다.** 가짜 체력 시스템을 병행하지 않는다. 그래야 플레이어의 SAV 무기가 NPC에게 그대로 작동한다. 체력은 **`SaccTarget`**, 타겟 목록/런처 계약은 **`SaccEntity`**가 맡는다(2.4절).
2. **경량화 — NPC는 `SaccAirVehicle`을 쓰지 않는다.** 조종 입력·탑승석·연료·사운드까지 든 "완전체" 스크립트는 수십 기 운용에 과하고 synced 필드도 많다. 비행은 NPC 전용 경량 스크립트가 맡는다. 플레이어는 SAV를 그대로 쓰는 이원화 구조다.
3. **PvE, IFF는 고정 레이어 + 인스펙터 설정.** 사람은 플레이어뿐이고 NPC 간 교전은 가능하다. 소속 레이어는 런타임에 바뀌지 않으며, "누구를 적으로 보는가"는 각 유닛의 `TargetLayers` 인스펙터 필드로 정한다(4.1절).

---

## 2. SAV 분석 — 검증된 사실과 함정

> 모두 SAV 코드/프로젝트 설정을 직접 열어 확인한 내용이다(파일·줄 번호 표기). 구현이 이 제약들을 전제로 한다.

### 2.1 SAV 구조 요약 (`Assets/SaccFlightAndVehicles/Scripts/`)

| 항목 | 위치 | 핵심 |
|---|---|---|
| `SaccEntity` | `SaccEntity.cs` | `public LayerMask AAMTargetsLayer = 1 << 25`(L31, 다중 레이어 가능), `public int OutsideVehicleLayer = 17`(L94), `public GameObject[] AAMTargets`(L99, 빌드 시 자동 생성), `WeaponDamageVehicle()`, `ExtensionUdonBehaviours[]`, `GetExtention(typeName)`, `InVehicle`(로컬 유저 탑승 여부) |
| `SaccTarget` | `Other/SaccTarget.cs` | `[UdonSynced] Health`, `FullHealth`(=시작 Health), `RespawnDelay`, `ArmorStrength`, `ExplodeOther[]`(격추 시 `"Explode"` 전송), `WeaponDamageTarget()`, `RespawnTarget()` |
| 미사일 | `SaccAirVehicle/Weapons/SAV_AAMController.cs` | 런처를 `public UdonSharpBehaviour AAMLauncherControl`(L13)로만 참조하고 값은 전부 `GetProgramVariable()`로 읽음 → 덕 타이핑으로 런처 교체 가능 |
| 락온(플레이어 런처) | `DFUNC/DFUNC_AAM.cs` | `EntityControl.AAMTargets`를 FixedUpdate당 1개씩 순회(L427~500), `Target.transform.parent.GetComponent<SaccAirVehicle>()`로 비행기 여부 판정(L188) |
| 빌드 자동 셋업 | `SaccFlightEditorScripts/SaccFlightMenu.cs` | `OnBuildRequested` → `SetEntityTargets()`가 씬을 스캔해 각 SaccEntity의 `AAMTargets`를 채움(L151~185) |
| 참조 프리팹 | `Prefabs/Accessories/AAMDummyTarget.prefab`, `Prefabs/Accessories/Target.prefab` | 비행기가 아닌 락온 대상의 공식 패턴 / SaccTarget 공식 패턴 |

### 2.2 레이어 규약과 배정

SAV 규약 레이어(`Instructions.txt` "Custom Layers")와 이 프로젝트의 배정. `SaccFlight → RenameLayers`는 **실행됨**(TagManager 확인).

| 레이어 | SAV 규약 | 이 프로젝트 |
|---|---|---|
| 17 Walkthrough | 차체 콜라이더(`OutsideVehicleLayer`), 락온 LOS Raycast 대상 | **모든 유닛의 히트박스**(아군/적 공통) |
| 23 / 24 / 27 / 28 / 31 | Hook / Catapult / ReSupply / Racing / OnBoardVehicleLayer | 사용 안 함 |
| 25 AAMTargets | 미사일 락온 마커 | **아군 항공기 락온 마커** (플레이어 기체 포함) |
| 26 AGMTargets | 공대지 락온 | **아군 지상 차량 락온 마커** — AGM 미사용이라 재활용. AGM 도입 시 `DFUNC_AGM.AGMTargetsLayer`를 옮긴다 |
| 29 (빈 레이어) | — | **적 항공기 락온 마커** |
| 30 (빈 레이어) | — | **적 지상 유닛 락온 마커** |
| 22 (빈 레이어) | — | 예비 |

> 29/30은 아직 이름이 비어 있다. 동작엔 지장 없지만 인스펙터 가독성을 위해 이름을 붙여두면 좋다.

### 2.3 락온 대상 = 트리거 마커, 그리고 빌드 시 베이크 → 풀링 필수

- `AAMDummyTarget.prefab` 구조: **루트(레이어 25, 트리거)** = 락온 마커 / **자식(레이어 17, 솔리드)** = 실제 히트박스.
- `AAMTargets`는 **빌드할 때마다** 씬의 모든 GameObject를 레이어로 훑어 각 SaccEntity의 `AAMTargetsLayer`에 맞는 것을 모은다(콜라이더 유무 무관, 자기 자식 제외).
- 결과:
  1. 유닛마다 **락온 마커(소속 레이어 트리거) + 히트박스(레이어 17)**가 둘 다 필요하다.
  2. **런타임 `Instantiate`한 NPC는 락온할 수 없다**(베이크된 배열에 없음) → NPC는 **씬에 미리 배치하고 활성/비활성으로 풀링**한다. `DFUNC_AAM`이 비활성 타겟을 건너뛰도록 되어 있어(L477, L526) 이게 SAV가 의도한 패턴이다.
  3. NPC의 `SaccEntity.AAMTargetsLayer`를 25로 두면 빌드 시 그 NPC의 `AAMTargets`가 **아군 기체 마커로 자동으로 채워진다** → NPC 탐지 목록을 따로 만들 필요가 없다.

### 2.4 NPC 체력은 `SaccEntity`가 아니라 `SaccTarget`이 소유한다

증상: "락온·비행은 되는데 데미지가 안 들어간다." `SAV_AAMController`의 데미지 분기:

| 경로 | 조건 |
|---|---|
| 직접 충돌(L609~645) | `other.gameObject`의 `SaccEntity` **+ 그 엔티티의 `SaccAirVehicle`**이 있어야 데미지(L630). 없으면 `SaccTarget` 분기로 |
| 근접 폭발(L688~720) | `SaccAirVehicle`이 없으면 `GetComponentInParent<SaccTarget>()`(L707) |

데미지 계산에 `FullHealth`가 필요한데 이를 `SaccAirVehicle` 또는 `SaccTarget`에서만 읽는다 → **`SaccEntity`만 있는 NPC는 데미지 0.**

NPC 구성 규칙:
- **`SaccTarget`**: 체력·데미지·방어력. 격추 시 `ExplodeOther[]`에 `"Explode"`를 보낸다(모든 클라이언트) — AI/SAM을 여기 등록한다.
- **`SaccEntity`**: 체력과 무관하게 유지 — `AAMTargets` 베이크(2.3)와 런처 계약(2.5)에 필요.
- ⚠ **`SaccTarget`은 같은 오브젝트에 `Animator`가 필수**(null 체크 없이 사용, `dead`/`healthpc`/`hit` 파라미터). SAV의 `AssetFiles/Target/Target.controller`를 쓴다.
- ⚠ **직접 충돌 분기는 부모를 타지 않는다** → 히트박스 콜라이더와 `SaccTarget`을 **같은 GameObject(루트)**에 둔다. 루트 레이어는 17(락온 LOS Raycast가 이 레이어를 요구, `DFUNC_AAM` L467). 락온 마커만 자식.
- ⚠ **사망 애니메이션이 처리하는 범위** — `TargetExplode.anim`의 바인딩을 해독한 결과:

  | 대상(경로 CRC32) | 컴포넌트 | 동작 |
  |---|---|---|
  | 루트("") | MeshCollider(typeID 64) | 끔 |
  | 루트("") | MeshRenderer(typeID 23) | 끔 |
  | `Effects`(2276853046) | GameObject | 켬 — 폭발 |
  | `AAMTarget`(520773193) | GameObject | 끔 — 재락온 방지 |

  즉 SAV는 **메시·콜라이더가 루트에 있는 구조**를 전제한다. 실제 모델은 보통 여러 자식 메시라서, 자식 모델과 BoxCollider는 AI/SAM의 **`HideOnDeath` / `DisableCollidersOnDeath`**로 직접 끄고 켠다. 자식 이름 `Effects`/`AAMTarget`은 애니메이션이 찾으므로 그대로 써야 한다.

### 2.5 SAV 미사일 런처 계약 (덕 타이핑)과 함정

`SAV_AAMController`가 런처에서 `GetProgramVariable()`로 읽는 변수: `EntityControl`, `SAVControl`, `InEditor`, `MissileType`, `PitBullIndicator`, `AAMMaxTargetDistance`, `IsOwner`, `AAMTarget`, `AAMTargets`. 타입은 지상 런처 선례인 `SaccAAGunController`를 따른다 — 특히 **`AAMTarget`은 `int`**(미사일이 `(int)`로 언박싱). `ACO_MissileLauncher`가 이 계약을 그대로 노출하므로 SAV 미사일도 발사할 수 있다(기본은 자체 미사일 `ACO_Missile`).

- ⚠ **`NoSaccEntity = true`를 쓰면 안 된다**: L262가 `TargetEntityControl`이 있을 때 `EntityControl.CenterOfMass`를 역참조하는데(SAV 버그 — 변수를 잘못 씀), 플레이어 기체는 SaccEntity가 있으므로 즉시 NullReference. 런처는 반드시 실제 SaccEntity를 제공해야 한다(SAM 포함). `CenterOfMass`는 SaccEntity가 미할당 시 자기 transform으로 채운다(L415).
- 발사 절차는 `DFUNC_AAM.LaunchAAM()`과 동일: 풀(런처의 자식)에서 꺼냄 → 부모 분리 → 위치/회전 → `SetActive(true)` → `SendCustomEvent("EnableWeapon")`. 미사일은 `MoveBackToPool()`에서 런처의 자식으로 스스로 돌아온다.

### 2.5-1 SAV 기총은 "충돌이 난 클라이언트"가 무조건 데미지를 준다

`SaccEntity.OnParticleCollision`(L427)은 파티클이 콜라이더에 닿은 클라이언트에서, 파티클 시스템 자식 이름 `d:데미지`/`t:무기타입`을 읽어 **조건 없이** `WeaponDamageVehicle`을 호출한다(기본 10 / ArmorStrength, 타입 1). 그래서 `DFUNC_Gun`은 충돌이 켜진 `GunDamageParticle`을 **쏜 사람(오너)에게서만** 켜고, 다른 클라이언트는 시각용 파티클만 본다.
→ NPC 기총에 충돌 파티클을 쓰면, 특정 클라이언트에서만 켜더라도 **그 화면에서 날아간 탄이 옆의 다른 기체에 닿으면 그 클라이언트 기준으로 엉뚱한 기체가 맞는다.** 모든 기체가 레이어 17을 공유해 파티클 충돌 대상을 "한 기체"로 제한할 방법도 없다. 그래서 NPC 기총은 충돌 파티클을 쓰지 않는다(4.3).

### 2.6 NPC에 `SaccAirVehicle`이 없을 때 플레이어 락온에 미치는 영향

`DFUNC_AAM`은 NPC를 정적 타겟처럼 취급한다: 스로틀 기반 락온 시간 보정 없음, 열추적의 "엔진 꺼지면 락온 불가"·`HighAspectPreventLock` 우회 → **NPC가 플레이어 기체보다 락온하기 쉽다.** 수용하기로 결정됨.

### 2.7 규모 상한 — 플레이어 락온 스윕

`DFUNC_AAM`은 FixedUpdate당 `AAMTargets` 1개씩 돈다. 한 바퀴 = **전체 엔트리 수 × 1틱**(50Hz 기준 70개 ≈ 1.4초). **비활성 풀도 순번을 차지한다.** CPU 비용은 늘지 않고 반응 지연만 는다 → **전체 풀 80개 이하 권장.** 함선은 본체 + 부위마다 락온 마커가 있어 전함 1척 = 6개, 구축함 1척 = 3개로 센다. 플레이어 쪽 `DFUNC_AAM`은 추후 자체 스크립트로 대체할 예정이라(8절) 이 제약은 그때 다시 본다.

### 2.8 이동은 `Update()`에서

`Instructions.txt`: 미사일은 Update에서 추적하도록 설계됐으니 움직이는 타겟도 Update에서 움직이라고 명시. → NPC 이동은 **`Update()`에서 Transform 직접 이동**. Rigidbody/FixedUpdate 이동은 피한다.

### 2.9 권장 규모

비용을 결정하는 건 개수보다 **위치 동기화 여부**다.

| 분류 | 비용 | 권장 |
|---|---|---|
| 정지 지상 유닛 | 위치 동기화 0, 포탑 조준은 로컬 계산. 매 프레임 Update가 모든 클라이언트에서 돈다 → 원거리 잠재우기(아래) | 잠재우기 없이 50~60기, 잠재우기 + 플레이어 AAM 레이어에서 30 제외 시 100~120기 |
| NPC 전투기 | 패턴 동기화(4.5절) 시 기체당 약 0.3Hz | 20기 가능 |
| 전체 풀 | 락온 스윕 지연(2.7) | 80개 이하 |

**원거리 잠재우기**(`ACO_SAMSite`/`ACO_AAGunSite`): **조종 중인**(`SaccEntity.Occupied`) 플레이어 기체가 `max(DetectRange, LoseTargetRange) + SleepMargin`(3km) 안에 하나도 없으면, 타겟을 놓고 포탑이 기본 자세로 돌아간 뒤 잠든다 — 탐지/조준/기총 계산을 건너뛰고 `SleepCheckInterval`(1초)마다 깨울지만 본다(확인 시점은 유닛마다 흩뜨림). 기준 목록은 그 유닛이 쏘는 대상과 같은 베이크된 `AAMTargets`라 세워 둔 빈 기체나 걸어 다니는 플레이어는 깨우지 않는다. 깨우는 거리가 탐지 거리보다 넉넉해 탐지 타이밍은 그대로이고, 잠든 동안에도 피격/파괴/마커/점수는 정상(체력은 SaccTarget 소관). 모든 클라이언트가 같은 기준(동기화되는 Occupied)으로 판단한다. `SleepMargin` ≤ 0이면 끈다. 플레이어 `DFUNC_AAM`의 `AAMTargetsLayer`에서 30(적 지상)을 빼면 지상 유닛 수가 락온 스윕(2.7)에도 영향을 주지 않는다(AGM은 SphereCast라 무관).

⚠ 오너십 분산이 없는 현재는 **1인 인스턴스가 최악의 부하**(모든 NPC를 한 클라이언트가 돌림). 1인 기준으로 성립하는 수치를 기준선으로 잡는다.

---

## 3. 파일 구조 (실제)

> 2026-11-19에 폴더를 다시 훑어 고쳤다. 스크립트마다 자세한 동작은 각 절(6-NNN)과 스크립트 머리 주석에 있다.

```
Assets/ACO_Addon/
  Docs/DESIGN.md                   설계 목차 · 작성 규칙 (분야별 절은 Docs/design/*.md)
  Docs/TEST_CHECKLIST.md           아직 테스트하지 않은 항목(7-NNN)
  Scripts/
    Core/                          진행 · 생성 · 공통
      ACO_CombatDirector           전장 지휘: 타겟당 공격 정원, 대기 순서, 교대. 동기화·Update 없음
      ACO_MissionGenerator         미션 생성: 풀 유닛 무작위 배치(지상/바다/공역 밖), 페이즈 목표 배치·태그, 함대, 결과 배열만 동기화
      ACO_MissionManager           미션 진행: 페이즈 모듈 고르기, 증원 웨이브, 팀 점수·랭크, 이벤트 방송
      ACO_GameFlow                 게임 진행: 참가 명단 · READY · 일제 출격 · 과반 자동 시작(6-15)
      ACO_PhaseModule              페이즈 모듈 기반(추상): 고르기·시작·판정·종료·표시·대사 — 관리자 자식에 두면 Bake가 목록에 넣는다(6-32~6-38)
      ACO_Phase*                   페이즈 모듈: Destroy(타격·SEAD·제공권) · Quota · TimeSensitive · Escort · Convoy · Intercept · Amphibious ·
                                   Fleet · Precision · Tunnel · Boss · Fortress · LandShip · Submarine · Railgun · Borderless · Twins · Shade · Luna · MrS
      ACO_HexTerrain               육각 기둥 지형: 씨앗 노이즈 높이 → 기둥 배치(런타임 Instantiate 1회 후 재사용, 프레임 분할)
      ACO_TerrainFeatures          지형 장식 배치(도시 블록 · 마을 · 터널 · 항구 · 등대 · 폐허 등)
      ACO_PlayerProgress           재화 · 보상 · 영구 저장(PlayerData, 고정 키)
      ACO_VehicleUpgrades          기체 강화 적용
      ACO_SupportManager           지원 호출(벙커버스터 · 급유 드론 · 가디언 드론 · 아군 편대) · CIC 무전
      ACO_Localization             번역 장치(문장 표 · VRChat 언어)
      ACO_VersionGuard             이전 버전 인스턴스 알림(6-296)
      ACO_LockGate                 락온 제한(적 공통 부품 — 켜져 있으면 플레이어 무장이 못 잠근다)
      ACO_SeatRecenter             VR 좌석 눈높이 재조정(점프 한 번)
      ACO_UrlStore                 플레이어별 URL 영구 저장소(Player Object 16칸, 6-153)
    AirUnits/
      ACO_NPCFighterAI             전투기 두뇌: 순찰/추격/이탈/대기 상태머신, 요격 조준, 편대 간격, 격추/부활, 숙련도
      ACO_NPCFighterNet            전투기 동기화: 오차 기반 전송, 원격 예측/보정, 소유권. Update 없음(AI가 호출)
      ACO_NPCFlightController      비행 모델: 뱅크-투-턴, 월드축 분리 제어, 지형 회피. Update 없음(AI가 호출)
      ACO_AceBase · ACO_Twins · ACO_Borderless · ACO_ShadeAce · ACO_LunaAce · ACO_MrS   에이스 보스 행동(03_bosses)
      ACO_CrossManeuver            교차 기동 · 편대 집결(에이스 공통 부품)
      ACO_AirWreck                 에이스 추락 연출(6-145)
      ACO_Wingman                  아군 편대(지원 호출 WINGMEN, 6-273)
      ACO_AirCollisionIgnore       공중 유닛과 내 조종 기체 충돌 무시
    GroundUnits/
      ACO_SAMSite                  SAM 포대(함선 VLS 겸용): 탐지, 포탑 조준, 원거리 잠재우기, 격추/부활
      ACO_AAGunSite                대공포(함포/CIWS 겸용): 리드 + 조준 흔들림, ACO_NPCGun 사격, CIWS 미사일 요격(6-40)
      ACO_StaticTarget             고가치 표적(공장/벙커): 무장 없음, 체력은 SaccTarget, 잔해 전환
      ACO_MobileUnit               이동 유닛(전차·헬리콥터·곡사포, Kind): 서버 시간 지상 항로, 지면 추종, 거리 LOD
      ACO_ArtilleryGun             곡사포 포탑(호위 대상 포격)
      ACO_EscortUnit               호위 대상(아군): 서버 시간 항로, 이동 방식 공중/해상/지상/공기부양, 적 우선순위, 격추 연출
      ACO_Warship                  부위 파괴형 함선: 본체 체력, 부위 → 본체 피해, 서버 시간 순항, 격침 연출
      ACO_CityVehicle              도시 도로 차량(민간 · 지휘 차량, 6-270)
      ACO_TelUnit                  TEL: 발사 준비(지상 표적) → 탄도탄 상승(공중 표적), 서버 시간 궤적
      ACO_FlyingFortress · ACO_FortressPart · ACO_FortressBlast   공중 요새 보스
      ACO_LandShip                 육상전함 보스
      ACO_Submarine · ACO_Slcm     잠수함 보스 · SLCM(6-202)
      ACO_Railgun · ACO_MiniRailgun   레일건 보스 · 소형 레일건 포대
      ACO_IcbmSite · ACO_OrbitalStrike   레이저 에이스 사일로 · LUNA 궤도 폭격 연출(피해 없음)
      ACO_FlareDispenser           NPC · 호위 대상 플레어/연막
    Weapons/
      ACO_MissileLauncher          공용 런처: 락온 누적·피락온 경고·탄약/재장전, SAV 미사일 덕 타이핑 계약. Update 없음
      ACO_Missile                  자체 미사일: 유도 3종, 콜드런치, 대응책/접근 경고(SAV 호환), 피격자/사수 판정, 특수 동작, CIWS 요격 판정
      ACO_Dispenser                산탄 탄두(SCM)
      ACO_Ordnance                 폭탄/로켓 탄체: 중력/추진, 범위 피해(아군 제외), 근접 신관(FLAK), 유도(LGB·LGR)
      ACO_DFUNC_Missile            플레이어 미사일 다이얼(DFUNC_AAM 대체): 레이어 표적, 슬롯 장전, 강화 성능, 특수 동작
      ACO_DFUNC_Special · ACO_SpecialWeaponDef   특수무장 슬롯 · 무장 정의(6-22)
      ACO_DFUNC_Support            SUPPORT 다이얼(지원 호출, 6-142)
      ACO_NPCGun · ACO_NPCLaser    NPC 기총(시각 파티클 + 조준 체류 판정) · 레이저 모드
      ACO_TankerDrone              급유 드론 연출
      ACO_GunDamageBonus           기총 피해 강화
      ACO_BulletFlyby              나를 노린 총탄 스치는 소리
    Vehicle/                       플레이어 기체 · 항모 갑판
      ACO_VehicleAutomation        기체 자동화(자동 캐노피 등, SaccEntity 확장)
      ACO_VehicleMarks · ACO_VehicleDecal   헐넘버 · 콜사인 · 킬마크 · 데칼
      ACO_DFUNC_Catapult · ACO_CatapultCrew · ACO_LaunchOperator   캐터펄트 · 갑판 요원 · 발함 지휘소 요원
      ACO_PilotOnlyColliders       탑승자 전용 충돌(6-259)
    Environment/
      ACO_Weather · ACO_CloudField · ACO_Rain · ACO_Lightning   날씨 · 구름 · 비 · 낙뢰
      ACO_WaterFx · ACO_Underwater 물보라 · 항적 · 물속 연출
      ACO_InteriorZone             함내 구역(비 · 물속 · 마커 끔, 안전지대)
      ACO_WallClock                벽시계(로컬 시각)
    UI/
      ACO_ScoreHUD · ACO_TargetMarkers · ACO_FlightHud · ACO_HudSettings(+Button) · ACO_Units   HUD · 표적 마커 · 비행 HUD · HUD 설정 · 거리 단위
      ACO_HudRadar · ACO_RadarContacts · ACO_RWR · ACO_VoiceWarning   레이더 · 접촉 목록 · RWR · 조종석 음성 경고
      ACO_TacticalMap · ACO_CockpitMap   CIC 작전 테이블 · 브리핑실 벽 지도/조종석 지도
      ACO_MissionLog · ACO_LogScrollButton · ACO_MissionStartButton · ACO_FlowButton   작전판 · 작전 콘솔 · 게임 진행 버튼
      ACO_Chatter                  무전 채터(자막 + 음성, 6-19)
      ACO_Cic*                     CIC 도구(Console · Strike · CruiseMissile · DroneSync · Goggles · GogglesPanel, 6-275)
      ACO_Loadout · ACO_HangarButton · ACO_Shop   격납고 특수무장 · 상점
      ACO_SpectatorCam · ACO_SpectatorButton   관전 패널
      ACO_DecalStudio · ACO_DecalGun · ACO_DecalButton · ACO_TacName   데칼 · 라운델 · 콜사인
      ACO_TutorialPopup · ACO_CreditBoard · ACO_CreditScrollButton   튜토리얼 · 크레딧/업데이트 노트 보드
      ACO_Bgm · ACO_BgmPanel · ACO_VideoAudioToggle · ACO_UiSound   BGM · 영상 소리 · UI 소리
      ACO_ScreenFader · ACO_Teleporter · ACO_DebugPanel · ACO_DebugButton   암전 · 이동 · 디버그(AllowedPlayers)
  Shaders/                         ACO/* 셰이더 — 마커(MarkerOverlay) · 지형/나무 · 바다 · 하늘 안개 · 구름(Puffs · Layer · Veil · Volume) · 비 ·
                                   캐노피 빗방울 · 낙뢰 · 데칼 · 표시 글자/이미지(MarkText · MarkImage) · 파티클(FxParticle) · 레이저 · 경계 벽 ·
                                   지도 정점색 · 고글 화면 · 함내(Interior) 등
  Generated/                       빌더가 만든 메시·머티리얼·텍스처(HUD 선 · 마커 · 보드 · 구름 · 터널 · 장식 등) — 손으로 고치지 않는다
  Localization/ACO_Strings.tsv     번역 문장 표(키 · 한 · 영 · 일) — 고친 뒤 ACO_LocalizationSetup.ApplyTable → Bake
  Credits/                         크레딧 · 업데이트 노트(ko · en · ja)
  Audio/ · Models/ · Textures/ · Fonts/ · animation/
  Udon/                            U# Program Asset (스크립트당 1개 — 셋업 검사가 빠진 것을 만든다)
  Prefabs/                         빌더가 생성: NPC_* (적 · 아군 유닛 · 보스 · 포탑), ACO_Missile_* , ACO_* (HUD · 패널 · 보드 · 지형 장식 · 연출)
  SpecialWeapons/                  특수무장 정의 프리팹(ACO_Special_*). Bake가 격납고·기체에 맞춘다
  Editor/
    ACO_ToolsWindow                ACO → Tools...: 셋업 도구 모음
    ACO_SetupValidator(.Tuning)    셋업 검사 · [고치기] · 프리팹 수치 맞춤 표시
    ACO_SceneBaker(.*)             Bake: 씬 참조 연결(빌드 시 자동) — Aircraft · Cic · Create · Environment · Game · Localization · Support · Ui · Units
    ACO_PrefabBuilder(.*) · ACO_PrefabBuilderWindow   NPC · 미사일 · 표적 프리팹 생성
    ACO_PrefabVersions             프리팹 판 번호(판이 오르면 셋업 검사가 다시 만들기를 권한다)
    ACO_PrefabTuning               프리팹 · 씬 수치 맞춤 항목(예전 값과 같을 때만 바꾼다, ACO_AppliedTuning.txt에 기록)
    ACO_HUDBuilder(.Cic · .Tutorial · .Version)   HUD · 비행 HUD · HUD 설정 · 작전판 · 콘솔 · 튜토리얼 · 버전 알림
    ACO_RadarBuilder               레이더 · 브리핑 지도(PlanMap) · 작전 테이블 격자
    *Builder · *Model              유닛 · 보스 · 장식 · 함내 · 터널 · 하늘 · 물 연출 빌더(Fleet · Fortress · LandShip · Submarine · Railgun · Luna · MrS ·
                                   Borderless · Tel · CityVehicle · Wingman · Support · Crew · Interior · Tunnel · Deco · Sky · WaterFx · Fx · Boundary 등)
    ACO_LocalizationSetup · ACO_VoiceLines   문장 표 적용 · 무전 대사 목록
    ACO_UdonPrograms · ACO_NetworkIDFixer · ACO_SyncModeFixer   프로그램 에셋 · 네트워크 ID · 동기화 모드 정리
    ACO_CombatDirectorGizmo · ACO_MissionGeneratorGizmo   씬 뷰 시각화
Tools/ (프로젝트 루트)
  aco_compile_check.py             Unity 컴파일러로 ACO 스크립트만 컴파일해 C# 오류 확인
  aco_elevenlabs.py · aco_voice_lines.json · aco_make_voice.py · aco_radio_filter.py   무전 음성 생성(ElevenLabs) · 대사 목록 · 무전 필터
  aco_*_model.py                   Blender 모델 스크립트(터널 · 잠수함 · 육상전함 · 에이스 기체 · TEL · 도시 차량 · 함내 등)
  aco_make_*.py · aco_sfx_*.py     효과음 합성(스침 · 레이저 · 천둥 등)
  aco_*_tex.py · aco_icons.py      텍스처 · 아이콘 생성
  aco_sync_sim.py · aco_ciws_sim.py   페이즈 동기화(6-34) · CIWS 요격(6-40) 시뮬레이션
  aco_interior_check.py · aco_interior_bake.py   함내 검사 · 굽기
```

- 레이어 상수는 별도 파일 없이 `ACO_PrefabBuilder`에 있다(25 아군 항공기 / 29 적 항공기 / 30 적 지상 / 17 히트박스). 런타임은 각 유닛의 `TargetLayers` 필드를 쓴다.
- 업데이트 비용을 줄이려고 Update를 가진 스크립트를 최소화했다: 전투기는 AI 1개만, 비행 컨트롤러와 런처는 Update가 없다. 지상 유닛은 원거리 잠재우기로 플레이어 근처 유닛만 계산한다(2.9).
- 새 U# 스크립트는 코드만 만들면 프로그램 에셋이 없다 — 셋업 검사 [고치기]가 만든다. static 필드는 쓰지 않는다. 플레이 모드 중이거나 자동 새로고침이 꺼져 있으면 Assets → Refresh(Ctrl+R)가 돌아야 인식된다(안 그러면 CS0246).
- `SaccFlightAndVehicles.Runtime.asmdef`가 `autoReferenced: true`라 ACO 스크립트는 별도 asmdef 없이 SAV를 참조한다. SAV 폴더는 고치지 않는다(허용된 패치만 — SaccTarget 6-274, DFUNC 탑승 인원 6-274b).

---

## 7. 셋업 체크리스트

0. **ACO → Tools...** — 모든 셋업 도구를 설명과 함께 모은 창(시작하기: 셋업 검사·프리팹 생성·Bake / 씬 오브젝트 만들기 / 패널 놓기 / 선택한 기체에 적용 / 유지보수). 그 안의 **셋업 검사(ACO → Setup Check...)** 로 빠진 셋업을 한눈에 확인하고 [고치기]로 채운다(아래 항목 대부분을 검사한다).
1. ✅ `SaccFlight → RenameLayers` (실행됨)
2. **ACO → Create Prefabs...** → 창에서 필요한 프리팹(미사일, 전투기, SAM, 대공포, 공장, 벙커, 전함, 구축함, HUD, 작전판, 작전 콘솔)을 체크해 생성. 이미 있는 프리팹은 기본으로 체크가 꺼져 있고, 체크하면 덮어쓰기 확인 후 초기화된다. 전투기/SAM은 미사일이 없으면 같이 만든다.
3. 플레이어 기체들의 `SaccEntity.AAMTargetsLayer` → **29+30** (2.2, 4.1)
4. NPC를 씬에 **미리 배치**(런타임 생성 불가, 2.3)
5. **ACO → Create Combat Director**로 씬에 디렉터를 1개 만든다(공격 정원). 없으면 정원 없이 동작한다.
6. 빌드하면 `AAMTargets`와 `Neighbors`·`Director`가 자동 베이크된다. 에디터 테스트 전에는 수동으로:
   - `SaccFlight → Debug_OnBuild_SetReferences` (AAMTargets)
   - `ACO → Bake NPC References` (Neighbors, Director)
7. 격추된 NPC는 `Respawn()`을 호출하기 전까지 그대로 남는다(`RespawnDelay = 0`). 테스트 중엔 버튼으로 `Respawn()`을 호출하거나 `RespawnDelay`를 잠시 양수로 둔다.
8. 빌더가 만드는 `Effects`(NPC)와 `Explosion`(미사일)은 **빈 오브젝트**다. 파티클/사운드를 그 아래에 넣어야 폭발이 보인다(애니메이터/스크립트는 켜고 끄기만 한다). 모델(`Model`, 미사일의 캡슐)도 임시 도형이니 실제 모델로 교체한다 — 교체 후에도 사망 시 숨기려면 `HideOnDeath`에 들어 있어야 한다.
9. 플레이어 미사일(SAV) 위력: `AAMDamage` 기본 1은 "타겟 FullHealth의 100%"라 한 발에 격추된다. 여러 발을 견디게 하려면 미사일 프리팹의 `AAMDamage`를 낮추거나 `AAMDamage_AbsoluteMode`를 켠다. 함선 본체는 `ArmorStrength`로 나눠서(전함 4 → 25%) 기본값으로도 여러 발이 든다.
10. 함선을 쓰면: 생성기의 `SeaLevel`(해수면), 물 콜라이더 레이어(`SeaSurfaceLayers`), `NoHitIsSea`를 맵에 맞춘다(6-8). 격침 애니메이션은 루트가 아니라 `Body`를 움직이게 만들고 함선 SaccTarget의 Animator 컨트롤러에 넣는다. 연출은 `Body/DeathEffects`(ShowOnDeath) 아래에.
11. 호위: `NPC_Transport`(1기 이상), 지상 호위: `NPC_ConvoyTruck`(3대 이상), 전차: `NPC_Tank`(15대 정도)를 생성기 풀 아래에 두고 Bake. 플레이어 기체의 `AAMTargetsLayer`에 25가 없어야(3번) 플레이어가 수송기를 락온하지 않는다. 파란 마커를 쓰려면 HUD 프리팹을 다시 만든다.
12. 육각 지형(선택): `ACO → Create Hex Terrain`(기둥 프리팹이 없으면 같이 만든다) → 위치를 지형 중심(높이 = 해수면)에, 항공모함을 `ExcludeZones`에(범위 가장자리 근처 바다 권장), 생성기 공역/해수면을 맞춘 뒤 Bake.
13. 지형 장식(선택, 육각 지형 필요): `ACO → Create Terrain Features`(장식 프리팹이 없으면 같이 만든다) — 지형/생성기와 자동 연결. 비우면 Bake가 빌더 프리팹으로 채운다.
14. 미션 UI: `ACO_HUD`, `ACO_MissionBoard`(작전판), `ACO_MissionConsole`(페이즈 수 선택)을 씬에 두고 `ACO → Bake NPC References`(빌드 시 자동)로 관리자/생성기를 연결한다. 작전판/콘솔은 파란 화살표(+Z)가 관객을 보게 놓는다.
15. 재화/강화: `ACO → Create Player Progress`(씬에 하나), 플레이어 기체 프리팹(씬 인스턴스가 아니라)을 골라 `ACO → Player Vehicle → Set Up Selected Vehicles`(미사일 다이얼 교체 · 강화 확장 · 좌석 재조정 · 특수무장 슬롯 · 카탈로그 · 키보드 단축키 — 여러 번 해도 된다), 격납고 프리팹을 다시 만든 뒤 Bake.
16. 게임 진행 · 무전 · HUD 설정 · 작전 테이블 · 구름과 비 등 나머지 씬 오브젝트는 `ACO → Tools...`의 "씬 오브젝트 만들기"에서 만들고, 셋업 검사가 빠진 것을 알려 준다.

---

## 8. 다음 단계와 미해결 항목

> 2026-11-19 정리. 끝난 항목(무전 음성 6-19 · 공격기 6-43 · 전차 · CIWS 요격 6-40 · DFUNC_AAM 대체 `ACO_DFUNC_Missile`)은 지웠다. 테스트 못 한 항목은 `Docs/TEST_CHECKLIST.md`.

- **CombatDirector 확장** ⏳ (공격 정원은 ✅ 5.2-1):
  - 교전 LOD — 대기/원거리 NPC의 AI 틱·동기화 빈도 낮추기(네트워크 예산의 안전장치)
  - 오너십 분산 — 1인 최악 부하 완화. 디렉터는 이미 다중 오너를 견디도록 만들었다
- **미션 진행 확장** ⏳ — 추가 실패 조건(기지 방어 페이즈), 클리어 후 다음 미션 자동 시작, 전투기 편대 유지 비행(편대장 추종).
- **전차 확장** ⏳ — 지금은 정해진 항로만 따라간다(결정적, 동기화 0). 표적을 쫓아 방향을 트는 기동은 위치 동기화가 필요하다.
- **튜닝 값** — 동기화 빈도, 편대 간격, 지형 회피 거리 등은 실제 맵·유닛 수로 프로파일링 후 확정.
- **플레이어 락온 스윕** — 락온은 `ACO_DFUNC_Missile`로 바뀌었다. 표적 수가 늘면 스윕 비용(2.7)과 지상 유닛 수 제약을 다시 본다.
- **언어 전환** — 패널 · 자막은 번역 표(6-166)로 바뀐다. 새 글자는 템플릿 · 키로 넣고 글상자를 넉넉히 둔다.
- 범위 밖: 포획/배신(전투 중 소속 변경), NPC 측 대응탄 사용.

### 6-94. Bake·프리팹 생성·Setup Check 역할

- **Bake**: 참조 연결과 씬에서 매번 다시 계산되는 값. VRChat 업로드 때도 자동으로 돌기 때문에 구조나 수치를 바꾸지 않는다. 코드는 `ACO_SceneBaker.*.cs`로 나눴다.
- **Create Prefabs**: 없는 프리팹·에셋을 새로 만든다. 기존 프리팹을 고치는 일은 맡지 않는다(다시 만들면 직접 고친 내용이 사라진다).
- **Setup Check**: 구조 변경과 일회성 변경. `Manual` 항목은 `자동 수정 모두`에서 빠진다.
- **프리팹 수치**: 수치만 바꾸는 일은 씬이 아니라 프리팹에 넣는다. `ACO_PrefabTuning.Entries`에 ID로 더하면 Setup Check에 나타나고, 고치기는 프리팹을 저장한 뒤 씬 인스턴스의 같은 값 오버라이드를 지운다. 적용·무시한 ID는 `Editor/ACO_AppliedTuning.txt`에 남는다. 수치를 또 바꾸면 새 ID를 쓴다.
- **작전판 스크롤 버튼**: 프리팹을 만들 때 넣는 월드 UI 버튼이다(레이저로 누른다). Bake의 자동 추가는 없앴고, 씬에만 남은 옛 버튼은 Setup Check가 알려 준다.
- **패널·격납고**: 콘솔, 작전판, 격납고, 관전, 콜사인, HUD 설정, 비행 HUD의 레이아웃은 프리팹 생성 코드에만 있다. 기존 프리팹을 고치던 `Ensure*` 패치는 지웠다.
- **유닛 풀**: 요새, TEL 3대, 기함, 항모, 레일건은 Setup Check가 넣는다(`MissingPoolUnits`, `AddPoolUnits`).
- **갑판 요원**: 설치는 Setup Check(`InstallCatapultCrew`), 연결은 Bake가 맡는다. 애니메이션 표를 바꾸면 Setup Check에 나타난다.
- **특수무장·ECM**: `ACO/Weapons/Install Special Weapons`와 Setup Check가 모듈과 ECM 구역 소리를 함께 설치한다. Bake는 격납고 목록(`SyncLoadouts`)과 ECM 연결만 맡는다.
- **씬 부품**: 보스 페이즈 모듈, 물속 부품, 버튼 효과음, 총탄 스침 소리, 공중 충돌 방지, 데칼 샘플 콜라이더는 Setup Check가 넣는다. 지형 표, 무전 대사, 강화 표도 코드가 늘면 Setup Check에 나온다. 강화 표는 값을 기본값으로 덮어써 `Manual`이다.
- **기체 설치**: 기체 표시, 데칼, 기총 강화, 좌석 재조정은 `SetupVehicle`이 한다. 빠지면 Setup Check 항목에 나온다.
- **프리팹 생성**: 카운트다운 판(콘솔·격납고), HUD 레이더, 관전 카메라 비는 프리팹을 만들 때 넣는다. 씬에 남은 옛 복사본과 겹치면 Setup Check `패널`에 나온다.
- **보스 프리팹**: 요새·레일건을 고치던 `Ensure*` 패치를 지웠다. 생성 코드에 같은 내용이 있다.
- **패널 변경 규칙**: 패널을 고칠 때는 씬이나 기존 프리팹을 패치하지 않는다. 생성 코드를 고치고 `ACO_PrefabVersions.Entries`의 판을 올린다. Setup Check `프리팹 판`이 구버전을 알려 주고 [고치기]가 다시 만든다. 직접 고친 내용이 사라지므로 `자동 수정 모두`에서 빠진다.
- **Bake에 남긴 값**: 참조 목록, HexRadius, 비 고도, SAV HUD 숨김, UI·FX 레이어처럼 씬에서 매번 다시 맞추는 값만 둔다.

### 6-274. SAV 원본 패치 기록 — SaccTarget 늦은 접속 멈춤
SAV 폴더(`Assets/SaccFlightAndVehicles/`)는 손대지 않는 게 원칙이고, `Other/SaccTarget.cs`만 사용자 승인으로 최소한 고친다. SAV 폴더는 git에 올라가지 않으므로 **SAV를 새로 받거나 덮어쓰면 아래 패치를 다시 넣어야 한다**. 모든 패치 줄 끝에는 `// ACO PATCH` 표시가 있다(`grep -n "ACO PATCH"`로 확인).

- **증상**: 진행 중인 방에 늦게 들어갈 때마다 콘솔에 `EXTERN to 'VRCSDKBaseVRCPlayerApi.__IsOwner__UnityEngineGameObject__SystemBoolean' … NullReferenceException`이 2~4번 나고, 그 NPC의 SaccTarget이 그 사람 화면에서 멈췄다(피격 · 파괴 표시가 안 바뀜). 2026-11-17 로그에서 접속할 때마다 반복됨.
- **원인**: 접속 직후 다른 사람이 쏜 피격 네트워크 이벤트(`SendDamageEvent`)가 그 오브젝트의 `Start`보다 먼저 도착한다. `localPlayer`는 `Start`에서 채우므로 아직 null이고, `localPlayer.IsOwner(gameObject)`에서 멈춘다. `KillEvent`도 같은 구조(`localPlayer.playerId`).
- **패치**: 두 네트워크 이벤트 맨 앞에 `if (localPlayer == null) { return; }// ACO PATCH (6-274): …`를 넣었다.
  - `localPlayer`를 그 자리에서 채우지 않고 건너뛰는 이유: `Start` 전에는 `FullHealth`도 0이라, 드물게 접속자가 이미 오너면 `Health = Min(Health - dmg, FullHealth)`가 0 이하가 되어 바로 격파된다. 접속 중 피격 한두 번을 건너뛰는 편이 안전하다(체력은 오너 동기화로 곧 맞는다).
  - 피해 계산 자체는 그대로다.

| 경우 | 결과 |
|---|---|
| 늦게 들어오는 중 피격 이벤트 도착(오너 아님) | 건너뜀 — 원래도 오너가 아니면 기록만 하고 끝났다. 멈추지 않음 |
| 늦게 들어오는 중 오너인 채로 피격(방장이 나가는 순간 등) | 그 한 번 피해를 건너뜀. 체력 0으로 즉사하지 않음 |
| 접속 중 KillEvent 도착 | 건너뜀 — 킬 알림은 쏜 사람에게만 의미가 있다 |
| Start 뒤 | 바뀐 것 없음 |

#### 6-274b. DFUNC 탑승 인원 오버플로 (2026-11-24, 사용자 "Sacc 업데이트 할 일 없으니까 A 패치해줘")
- **증상**: 2026-11-23 정식 월드 로그 — 조종 중인 사람이 있는 방에 들어가고 11~15초 뒤 그 사람들이 내리자 `EXTERN to 'SystemConvert.__ToByte__SystemInt32__SystemByte' … OverflowException`으로 UdonBehaviour 6개가 멈췄다. 멈춘 DFUNC는 그 방에 있는 동안 그 화면에서 죽어 있어, 나중에 그 기체에 타면 기총 · 플레어 등이 선택되지 않는다.
- **원인**: SAV DFUNC들은 탑승 인원을 `byte numUsers`로 센다(`SFEXT_G_PilotEnter`에서 `++`, `SFEXT_G_PilotExit`에서 `--`). 늦게 들어온 화면이 "앉음"을 놓치고(기체 초기화 전 좌석 이벤트 · 아바타 좌석 동기화 문제) "내림"만 받으면 `0 - 1`을 byte로 바꾸다 오버플로로 멈춘다. 멈춘 경로(좌석 OnStationExited → SaccEntity → 확장 `SFEXT_G_PilotExit`, 3단계)와 `ToByte`를 쓰는 DFUNC 목록이 로그와 일치.
- **패치**: 아래 10개 파일의 `SFEXT_G_PilotExit` 첫 줄 `numUsers--;`를 `if (numUsers > 0) { numUsers--; }// ACO PATCH (6-274b): …`로.
  - `Scripts/DFUNC/` — DFUNC_AAM · DFUNC_AGM · DFUNC_Bomb · DFUNC_Flares · DFUNC_Gun · DFUNC_Laser · DFUNC_SlideAnimation · DFUNC_Smoke · DFUNC_ToggleBool · DFUNC_Tractor

| 경우 | 결과 |
|---|---|
| 앉음 · 내림 둘 다 받음 | 바뀐 것 없음 |
| 앉음을 놓치고 내림만 받음 | 0에 머물고 아래 정리(끄기 · 선택 해제)를 그대로 한다. 멈추지 않음 |
| 앉음만 받고 내림을 놓침 | 원래와 같음(1로 남음 — 다음 탑승 · 내림에서 정리가 한 번 늦을 수 있다) |

### 6-296. 이전 버전 인스턴스 알림 — 버전 확인 (`ACO_VersionGuard`, 프리팹 `ACO_VersionGuard`)
- 바뀜(6-325): 2026-11-19 씬에서 `ACO_VersionGuard` 오브젝트를 꺼 두었다(알림 안 뜸). 다시 켜면 그대로 동작한다.
- 바뀜(6-327): 번호를 기록하는 사람 = 들어온 순간 마스터(예전 "Start에서 오너이고 혼자" — 우르르 들어오면 아무도 기록 못 했다), 확인 기다림 15 → 60초.
- **계기(2026-11-19)**: 일본 사용자 신고 — 업데이트 전에 열린 인스턴스에 나중에 들어갔는데, 연 사람이 나간 뒤부터 페이즈가 시작되자마자 TGT가 "不明"에게 몇 초 만에 파괴돼 클리어됐다. 같은 인스턴스에 두 월드 버전이 섞여 미션 순번(페이즈 · 유닛 풀)을 서로 다르게 읽은 것으로 추정. VRChat은 동기화 구조가 같으면(호환) 옛 인스턴스 입장을 막지 않는다.
- **사용자 결정**: "이전 버전 인스턴스랑 안 섞이게 방지 기능" → 오너가 쏜 값이 없으면 이전 버전으로 본다 → 15초 동안 "확인 중" 알림 → 알림은 로스터를 고르는 작전판에 → 빌드 번호는 분까지 → **"막지는 말고 계속 위에 띄워두자"**(작전판 버튼 · CIC 도구는 막지 않고, 판을 덮는 창 대신 판 위 알림 띠를 계속).
- **빌드 번호**(`BuildStamp`): 빌드(업로드 · Build & Test)할 때 `ACO_SceneBaker.OnBuildRequested`가 Bake 전에 `ACO_HUDBuilder.StampVersionGuards`로 넣는다 — 2020-01-01 UTC부터 지난 분(정수, int 한도까지 수천 년). 문자열 · 날짜 형식을 거치지 않고 정수 같음만 비교한다. 0이면 검사를 끈다(번호가 안 찍힌 빌드에서 모두에게 경고가 뜨지 않게). 같은 분 안에 두 번 올리면 같은 번호(무시).
- **인스턴스 번호**(`_instanceStamp`, Manual 동기화): 시작할 때 오너이고 혼자인 사람(인스턴스를 연 사람)만 자기 번호를 기록한다. 오너가 바뀌어도 새 오너는 0을 채우지 않는다(섞인 인스턴스가 정상처럼 보이지 않게).
- **판정(로컬)**: 번호가 같으면 정상, 다르면 다른 버전. 번호가 없으면 입장 뒤 `CheckTimeout`(15초)까지 확인 중, 그 뒤 다른 버전(이 기능이 없는 옛 버전 인스턴스). 다른 버전 뒤에 늦게 받은 번호가 같으면 정상으로.
- **표시**: 작전판(브리핑 판) 위 가장자리 바로 위 알림 띠(판 너비 · 높이 170 판 단위, 판 앞 1cm, sortingOrder 3). 확인 중 = 노랑 "월드 버전 확인 중..."(정상이면 바로 사라짐), 다른 버전 = 빨강 "이 인스턴스는 다른(이전) 버전의 월드로 열렸습니다. 새 인스턴스를 만들어 주세요."(정상이 될 때까지 계속, 닫기 없음). 클릭을 받지 않아(VRCUiShape · 레이캐스터 없음) 판 버튼을 가리지 않는다. 문구 키 `ver.checking` · `ver.mismatch`(한 · 영 · 일), 언어를 바꾸면 바로 바뀐다.
- **막지 않는다**: 작전판 버튼 · CIC 도구 · 미션 진행은 그대로. 미션 진행 판정이 오너 이탈로 다른 버전 사람에게 넘어가는 것도 VRChat이 정해 막을 수 없다 — 알림으로 새 인스턴스를 유도한다.
- 연결: Setup Check가 없으면 [고치기]로 작전판 자리(튜토리얼과 같은 기준)에 놓는다. `Loc`은 번역 Bake가 넣는다.

| 경우 | 결과 |
|---|---|
| 새 버전으로 새로 연 인스턴스 | 연 사람이 기록, 모두 알림 없음 |
| 새 버전 인스턴스에 나중에 들어옴 | 몇 초 노랑 "확인 중" 뒤 사라짐 |
| 이 기능이 없는 옛 버전 인스턴스에 들어옴 | 15초 뒤 빨강 알림이 계속 |
| 이 기능이 있는 옛 버전 인스턴스에 들어옴 | 번호가 달라 바로 빨강 알림 |
| 옛 버전 오너가 나가 새 버전 사람이 오너가 됨 | 번호 그대로(채우지 않음) — 계속 빨강 |
| 느린 네트워크로 15초 넘어 받음 | 잠깐 빨강 뒤 같으면 사라짐 |
| 모두 나갔다가 다시 염 | 새로 연 사람이 기록 |
| 에디터(ClientSim) | 혼자라 바로 기록, 알림 없음 |
| 빌드 번호 0(빌드 훅이 안 돈 빌드) | 검사 끔 |

### 6-360. 숨은 빌드 고아 정리 (`ACO_HiddenOrphanCleaner`)
- **증상(2026-11-24, 사용자 "건이 선택이 안 되는 버그")**: Build & Test에서 F/A-18E의 `DFUNC_Gun`이 기총을 고른 지 몇 초 만에 멈췄다(`GameObject.get_transform` null — FixedUpdate가 조준 대상 목록을 한 칸씩 훑다 빈 칸). 한 번 멈추면 그 기체에서 기총을 다시 고를 수 없다.
- **원인**: 씬 맨 위에 HYDRA 포탑(L-APS · 기총 · VLS 7종 × 4세트 = 28개)이 "숨김 + 빌드 제외"인데 DontSaveInEditor가 빠진 채(플래그 57) 저장돼 있었다 — HYDRA 프리팹을 다시 만들 때(판 3~6) 임시 빌드 루트(HideAndDontSave)를 지우는 delayCall을 재컴파일이 잃었고(메모리에 숨은 채 남음), 리로드 뒤 안의 부품은 DontSaveInEditor가 빠져(플래그 57 — 2026-11-24 빌드 직후 재컴파일로 재현) 다음 씬 저장 때 부품만 씬 맨 위에 저장된 것. 하이어라키에 안 보이고 빌드에서 빠지지만, SAV 빌드 단계 `SetEntityTargets`(숨김 플래그가 정확히 NotEditable · HideAndDontSave인 것만 거른다)와 Bake가 이들을 조준 대상(912) · 플레이어 미사일 표적(960) · 요격 대상(1,302) · 네트워크 ID(42)에 넣어 VRChat에서 빈 칸이 됐다. 이 세션 초반에 지운 42개도 같은 것.
- **고침**:
  - `ACO_HiddenOrphanCleaner` — 씬 맨 위 루트 중 HideInHierarchy + DontSaveInBuild이고 아래에 UdonBehaviour가 있는 것을 지운다(저장된 고아와 메모리에 남은 임시 루트 모두). 지금 delayCall을 기다리는 임시 루트는 `DestroyAfterSetup`이 알려 둔 명단(`MarkPending`)으로 뺀다 — 바로 지우면 U# 예외. 지우기 전 네트워크 ID 목록에서 그 오브젝트와 이미 없어진 오브젝트 칸을 뺀다. 빌드 때 SAV 조준 목록(순서 10)보다 먼저(9), Bake(`BakeNeighbors`) 시작 때, 메뉴 ACO → Remove Hidden Build Orphans.
  - Setup Check — 있으면 오류 줄, [고치기] = 지우고 Bake.
  - 예방: 공용 `DestroyAfterSetup`이 임시 루트 안의 프리팹 인스턴스를 먼저 풀고(Unpack Completely) 숨김 표시를 붙인다.

| 경우 | 결과 |
|---|---|
| 진짜 임시 빌드 루트(빌드 직후 · delayCall 전) | 명단에 있어 건드리지 않음 |
| 재컴파일로 delayCall을 잃은 임시 루트 | 명단이 리로드로 비어 다음 Bake · 빌드 · Setup Check가 지움 |
| 보드 등 안쪽의 빌드 제외 오브젝트(루트 플래그 None) | 루트가 아니라 건드리지 않음 |
| 숨긴 에디터 도우미(튜토리얼 카메라 · 굽기용 임시 등 HideAndDontSave) | UdonBehaviour가 없거나 같은 호출 안에서 지워져 대상 아님 |
| 고아가 다시 생김 | 다음 빌드 · Bake에서 자동으로 지움, Setup Check에 오류로 보임 |

### 6-378. 미션 중 프레임 드랍 줄이기 (구현 2026-11-30)
사용자 "로비에선 렉이 안 걸리는데 게임을 시작하면 프레임 드랍이 심하다는 사람이 많다" → 점검(코드 3갈래 + 에디터 재생 측정). 로비는 풀 유닛이 꺼져 있어 거의 안 돌고, 미션에서 유닛이 켜지면 유닛 수(또는 그 제곱)에 비례하는 반복이 돈다. 동작은 그대로 두고 계산만 줄였다.

| 단계 | 무엇 | 어디 |
|---|---|---|
| 1 | 공격 정원 집계: 묻는 NPC마다 51기를 돌던 것(추격 NPC가 매 프레임 · 대기 NPC가 후보마다) → NPC 상태를 한 번 읽어(`GetDirectorState` — 표적 × 4 + 공격 1 / 대기 2) 표적별 공격 · 대기 수를 세어 둔다(`CountRefreshInterval` 0.1초, NPC 모드 · 표적이 바뀌면 `MarkDirty`로 다음 질문 때). 순서 비교(대기 순번 · 합류 순서)는 그 표적 NPC만. 간격 유지 위치도 지휘가 0.2초마다 한 번 읽어 같이 쓴다(`SeparationFor` — 적 NPC의 Neighbors = 지휘 Fighters − 자기, 아군 편대는 예전대로) | `ACO_CombatDirector`, `ACO_NPCFighterAI` |
| 2 | 주기 시작 흩뿌리기: 같은 프레임에 켜진 유닛들의 재탐색 · 간격 · 지형 탐지 · 관측자 · 오너 확인 · 넘김 · 대공포/SAM 탐색 · 이동 유닛 LOD 타이머가 한 프레임에 몰렸다 → 부활/스폰 때 0~주기 무작위 | `ACO_NPCFighterAI.RespawnAt`, `ACO_NPCFlightController.JitterProbe`, `ACO_NPCFighterNet.ResetMotion`, `ACO_AAGunSite` · `ACO_SAMSite` · `ACO_MobileUnit.MissionSpawn` |
| 3 | 표적 마커: 목표 · 숨김 · 이름 갱신을 0.5초마다 한 번에 → 매 프레임 조금씩(0.5초에 한 바퀴, TEL은 처음에 찾아 둠). 시선과 100°보다 뒤의 유닛은 마커를 놓지 않는다(락온 표적은 늘). 거리 글자(항모 · DEST · 공역 · 정보 줄)는 0.2초마다만 다시 만들고 같으면 넣지 않는다 | `ACO_TargetMarkers` |
| 4 | 미사일 표적 탐색: 빈 칸마다 · 다시 고를 때마다 표적 131~395개를 다시 훑던 것 → 한 번 훑어 후보(켜짐 · 살아 있음 · 사거리 안)와 각도를 모아 두고 칸 채우기 · 가운데 옮기기는 후보만. 처음 켜진 표적의 부모 찾기는 한 번 훑을 때 24개까지 | `ACO_DFUNC_Missile.CollectCandidates` |
| 5 | 몰아서 훑기 나누기: 미션 관리자 격추 집계(1초 · 방장), 미션 로그 격추 훑기(0.5초), 레이더 접촉(0.5초 — 탑승 · 깨우기 직후 첫 바퀴는 한 번에) → 같은 주기에 한 바퀴가 되도록 매 프레임 조금씩. 미션 끝 마무리 집계는 예전처럼 한 번에 | `ACO_MissionManager.KillSlice`, `ACO_MissionLog`, `ACO_RadarContacts` |
| 6 | 먼 화면 LOD(로컬 플레이어 거리): 대공포 4.5 km 밖 조준 · 사격 연출 4프레임마다(쌓인 시간 — 피해는 표적 오너 화면이 계산하고 그 사람은 사거리 안), SAM 7 km 밖 포탑 4프레임마다, 호위 유닛 6 km 밖 자세 3프레임마다(항로는 시간 함수), 이동 유닛(지상 차량) LOD 거리 상한 5 km(헬기는 그대로), F-35B 애니메이션 미러 1.5 km 밖 · 안 탔으면 파라미터 복사 3프레임마다 | `ACO_AAGunSite`, `ACO_SAMSite`, `ACO_EscortUnit`, `ACO_MobileUnit`, `ACO_AnimatorMirror` |
| 7 | 격납고 패널(상점 · 로드아웃 · 도장 · 조종사 기록 · 보급 상자 · 프레스티지): 비행 중에도 저장 버전이 오를 때마다(비행 시간 · 지원 쿨다운) 한 프레임에 다시 그리던 것 → 40 m 안일 때만(멀리 있는 동안 바뀐 것은 돌아오면). 로드아웃 지원 테두리 깜빡임도 근처에서만. HUD 레이더 · 조종석 지도는 남은 칸 접기를 지난번 쓴 칸까지만. 출격 생성 수 `ApplyPerFrame` 25 → 8 | 각 패널, `ACO_HudRadar`, `ACO_CockpitMap`, `ACO_MissionGenerator` |

추가(2026-11-30 사용자 "연기 셰이더 가볍게"): 미사일 57발 실측 — Udon 0.06 ms/발(100발 ≈ 6 ms, 모든 화면), 연기 파티클 CPU 0.35 ms. `ACO/FxParticle`(연기 리본 · 폭발 · 탄)의 안개 · 구름층 투명도를 정점에서 계산해 넘기고(픽셀은 텍스처 한 번 · 곱하기), 거의 투명한 픽셀(알파 × 밝기 배수 < 0.004)은 버린다. 도장 셰이더 실측(2048², 기체 28%): 도장 없음 0.56 ms · 무늬 0.6~2.8 ms(36 · 37번이 가장 무겁다) — 로비에도 같은 기체가 보여 미션 중 드랍의 주범은 아니다.
추가(2026-12-01 사용자 "후연이 미사일 쪽에서 보면 뚝뚝 끊기듯 — 시작하고 아주 잠시 투명하다 그라디언트로"): 연기 리본은 초당 25점을 이어 그려 맨 앞 구간(420m/s면 17m, 900m/s면 36m)이 1/25초마다 통째로 생겼다. 갓 생긴 점을 완전히 투명(0)에서 시작해 0.25초(`TrailHeadFade`)에 시작 투명도(73/255)까지 올린다 — 맨 앞 몇 구간이 미사일 쪽으로 옅어지는 그라디언트. 새로 만드는 탄은 `StyleTrails`가, 이미 만든 것은 한 번 돌린 일회성 패치(`ApplyTrailHeadFade` — 적용 뒤 지웠다: 생성기 `StyleTrails`에 들어 있어 다시 만들어도 같다, Bake 규칙 "일회성 패치 금지")(투명도 곡선 맨 앞에 키만 더함 — 궤적을 다시 만들지 않아 MMP 폭 5 같은 따로 맞춘 값은 그대로, 여러 번 불러도 같다)가 넣었다: 탄 프리팹 17 · CIC 순항미사일 8 · 잠수함 SLCM 18 · 잠수함 드론 1 · 미리보기 1 · 씬의 HYDRA SLCM 4(ICBM은 이미 0에서 시작). 레일건 빛줄기 · 잔해 조각 연기(Fx_ChunkSmoke)는 뺐다. 점 수는 그대로(늘리면 파티클 1.6배). 연기색(`TrailGray`)도 회색 0.6 → 0.8(사용자 "후연이 너무 어두워" — 11/30 셰이더 최적화를 의심했으나 최적화 전 셰이더와 같은 조건 A/B 렌더에서 차이 없음, 흐린 날 회색 배경에 묻힌 것) — 이미 만든 탄 · CIC · 잠수함 등 후연 48개도 같은 값으로(변형 프리팹은 베이스 먼저 — override 없음).

미사일 먼 화면 LOD(2026-11-30 사용자 "미사일이 많을 때 드랍 — 백 발 가까이" · "자기 미사일은 매 프레임?"): `ACO_Missile` — 이 화면이 판정하지 않고(`IJudgeThisHit`) · 내가 쏜 것(`IsShooter`)도 · 나를(내가 탄 기체를) 노린 것도 아니며 · 내 자리에서 2.5 km보다 먼 미사일만. 2.5~6 km(1단계): 위치는 매 프레임(지난 계산의 속도), 유도 · 명중 · 지형/수면 검사는 3프레임마다(쌓인 시간). 6 km 밖(2단계): 4프레임마다 한 번에(몸체가 점보다 작고 연기는 파티클이 자리 사이를 이어 뿌린다). 명중 검사는 건너뛴 구간 처음부터 본다(뚫고 지나가지 않음). 0.25초마다 다시 판단(남은 시간을 이어 — 긴 프레임 한 번에 맞춰지지 않게), 꽉 찬 프레임은 미사일마다 다르게. 관전 카메라의 미사일 캠 대상은 매 프레임(`KeepFullRate`). 실측(같은 60발 · 판정 안 하는 화면): 매 프레임 +3.4 ms → LOD +1.6 ms(약 55% ↓, 발당 0.065 → 0.029 ms).

확인: 씬 실시간 조명은 태양 1개 · 실시간 반사 프로브 없음 · NPC 디버그 플래그 꺼짐 · 장착 안 한 특수무장 모듈은 꺼져 있음 — 렌더 설정은 원인이 아니었다. 남은 후보(이번엔 안 함): 비행 HUD 글자 바뀔 때만 · NPC 미사일 락온 경고 이벤트(1초마다 All) · 정밀 타격 페이즈 0.25초 훑기 · 미사일 비행 중 근접 탐색 캐시 · 관전 카메라 비행 중 쉬기.
- 추가(2026-12-01 사용자 "필요없는 상황에서도 갱신해서 확인하는 기능 — 매 루프 체크보다 이벤트로", 에이전트 점검 → 설계 A~D 승인 "ㄱㄱ"). 플레이 모드 실측(같은 함수를 300번 불러 평균, 옛 방식은 새 코드의 상태 값을 옛 동작대로 강제):
  - **A. 표적 마커 활성 무기 찾기**(`ACO_TargetMarkers.FindActiveWeapon`): 매 프레임 씬의 무기 모듈 약 100개(4대 × 25)에 `IsHudActive`를 묻던 것 → 지난번 찾은 무기부터, 아니면 내가 탄 기체(뒷자리 포함 `SaccEntity.InVehicle`)의 묶음만, 못 찾으면 0.1초마다만. Bake가 `Weapons`를 기체별로 묶어 `WeaponVehicles` · `WeaponStart` · `WeaponCount`를 넣는다(묶음이 없으면 예전처럼 전부). 배열 null 비교는 처음 한 번만. 실외 비탑승 프레임 2.22 → 1.86ms(유닛 37개 배치 중).
  - **C. 유닛이 하나도 없을 때 유닛 루프 · 목표 갱신 쉬기**(`ACO_TargetMarkers`): 직전에 켜진 유닛이 0이면 0.5초마다만 켜진 유닛이 있나 보고, 생성기 배치 번호(`GetDeployCount`)가 바뀌면 2초 동안 매 프레임 본다(비오너는 번호가 먼저 오고 유닛은 2프레임 뒤부터 8개씩 켜진다 — 에이전트 점검). 켜진 유닛을 찾으면 그리기 전에 목표 · 숨김 · 이름을 한 번에 맞춘다(지난 미션 값으로 한 프레임 그려지지 않게). 켜진 유닛이 있으면 예전처럼 매 프레임. 유닛 0개일 때 1.7 → 0.46ms. 참고: 꺼진 풀 유닛 408개를 확인하는 것만으로 프레임당 1ms 넘게 들어 미션 중(켜진 것이 일부)에도 비용이 크다 — 켜진 유닛 목록 방식은 따로 검토.
  - **B. 대공포 · SAM 깨우기 확인**: 설계(쏘는 레이어 항목만 모아 보기)를 구현했으나 실측하니 효과 0 — 기체별 `AAMTargets`가 Bake 때 이미 그 레이어로만 걸러져(대공포 12 · 31 · 43 · 131 · 395개 모두 "모은 수 = 전체") 되돌렸다. `SaccEntity[]` 배열 null 비교를 길이 값으로 바꾼 것만 남겼다.
  - **D. 파일럿 이름표**(`ACO_PilotTag`): 2초마다 최대 32명의 글자를 다시 만들던 것(사람마다 레벨 = 저장값 31번 읽기 + 키 문자열 31번) → 그 사람 저장값이 바뀔 때(`OnPlayerDataUpdated`) · 처음 올 때(`OnPlayerRestored`) · 언어(`LocalizationChanged` — `Loc` 필드, Bake가 연결) · TAC 이름 변경(`ACO_TacName.GetVersion`, 고르기 0.5초마다 확인) · 새 칸에서만, 안전 갱신 `SafetyRefreshInterval` 30초. `ACO_PlayerProgress.UpgradeKey`는 키 문자열을 처음 한 번만 만든다 — `GetPlayerLevel` 48 → 36µs(미션 기록판 등 다른 사용처도).

### 6-379. CIWS 미사일 요격 관리자 (`ACO_InterceptHub` — 구현 2026-11-30)
사용자 제보("항모전에서 미사일이 말도 안 되게 날아와 25fps") → 함대전 실측: 함대 근처 미사일 1발이 프레임당 0.18 ms(평소 0.065의 3배). 원인: 미사일마다 0.1초마다 CIWS 60곳을 훑고, 매 프레임 맡은 CIWS에 `InterceptTick` — 거절(다른 미사일을 쏘는 중)되면 근처 CIWS 전부에 매 프레임 다시 물었다.
- 구조: 미사일은 발사 때 등록(`Register` — 런처 · 무장이 `InterceptHub`를 넘긴다), 터지거나 풀로 돌아갈 때 해제만. 관리자가 ① 후보: 미사일이 다음 확인 전에 닿을 수 있는 거리(속도 + 300 m/s 여유 × 0.3초 + 50 m) 안의 켜진 CIWS(목록 순서, 최대 12) — 후보가 없으면 가장 가까운 CIWS에 닿을 수 있는 시간 뒤(0.25~1초)에 다시 본다 ② 짝짓기(매 프레임 — 지연 없음): CIWS가 없는 미사일은 후보 중 비어 있는 것(누가 누구와 짝인지 · 재사용 대기를 관리자가 기억)만 사거리 → `CanIntercept` 순으로, 덮는 CIWS를 목록 순서로 4곳까지(예전 `_icNear` 4칸 — 사거리 안의 바쁜 CIWS도 셈) ③ 진행(매 프레임): 짝지은 CIWS에 `HubAdvance` — 사거리 이탈은 매 프레임 거리로, 좌우 각도 · 방어 반경은 0.1초마다 `CanIntercept`.
- 0.25초 짝짓기(A′)는 쓰지 않았다(사용자 "요격 가능 · 불가가 많이 갈릴 것"): 함선 CIWS 40곳이 사거리 900 m · 0.9초(남의 것 1.8초)인데 600~900 m/s 미사일은 1~1.5초에 지나가 여유가 0.1~0.6초뿐.
- 규칙은 `ACO_AAGunSite` 그대로(`HubAssign` = InterceptTick의 새 미사일 부분 — 쉬다가 처음이면 반응 시간, 자기/남 배율, 재머, 잠든 포대 깨우기 / `HubAdvance` / `HubRelease`). 시스키밍 무격추(`HubNoKill`), 무음 요격(요격한 CIWS의 SilentIntercept). 보스 함대 방어(`ACO_CarrierDefense` — SLCM)는 별개.
- 안전장치: 등록 칸 256이 차거나 관리자가 없으면(Bake 전) 미사일이 예전 방식(`UpdateIntercept`)으로 직접. 다시 쏠 때 남은 등록은 먼저 푼다(`HubLeave`).
- 씬: ACO → Create Intercept Hub(한 번), Bake가 CIWS 목록과 무장 · 런처 225곳을 잇는다.
- 실측(함대전, 미사일 약 22발): 미사일 전체 1.55 ms(발당 0.071 ms — 일반 미사일 수준), 관리자 0.14 ms. 남은 큰 것: 함선 대공포 · CIWS 약 2 ms(요격 중 조준 연출은 먼 거리 LOD 밖), NPC 전투기 · SAM 각 1 ms 남짓.
- 검토 수정(2026-11-30 사용자 "오늘 수정 디버그" — 4갈래 검토 뒤 확인한 것만): ① 대공포 먼 거리 LOD가 사격 판정(GunTick)까지 건너뛰어 멀리 있는 판정 화면(방장이 오너인 아군 폭격기 등)에서 피해가 줄 수 있었다 → 포탑 조준만 LOD ② 격추 나눠 세기 때문에 보너스 시간 초과 · 페이즈 교체로 태그를 놓기 직전 1초의 격추가 빠질 수 있었다 → 태그 놓기 · 모듈 끝 전에 한 번에(`FlushKills`) ③ 요격 관리자: 덮지 못하는 CIWS(다른 레이어 · 각도 밖)가 후보 · 4곳 칸을 채워 가디언 드론 등이 못 쏠 수 있었다 → 후보는 표적 레이어를 지키는 CIWS만, 덮는지는 0.1초마다 `CanIntercept`로 캐시해 덮는 것만 셈 · 쉬는 동안 위치를 안 읽어 첫 미사일 때 한 번에 · 짝지은 CIWS 위치는 매 프레임 · 예전 방식으로 쏘는 CIWS는 `HubBusy`로 피함 ④ 미사일 LOD 첫 속도(콜드 런치 · 물속 발사) ⑤ 간격 유지는 같은 순간 스냅샷끼리 ⑥ 대공포 탐색 흩뿌리기가 NetRespawn · BindTarget에 덮여 무효 → 그 뒤로 ⑦ 호위 유닛 프레임 건너뛰기 되돌림(지면 따라가기 · 표적 속도 추정이 튐) · 지상 차량 LOD 5 km 상한 되돌림(락온 6 km 안 표적이 1초마다 튐) ⑧ 조종사 기록 칭호 검사는 거리와 무관 · 상점 기종 탭도 근처에서만 · 애니메이션 미러 · 표적 마커 첫 바퀴 ⑨ F-35B 설치 도구: 옆 상자 폭 제한 · 날개 상자가 총구 홈으로 내려오면 위로(지금 모델은 해당 없음). 2차 검토(사용자 "조준 연출에 따라 명중 판정에 영향이 가는 게 아냐?" — 보이는 것이 판정에 쓰이는 곳): 대공포 명중은 포신 방향(`ACO_NPCGun.LeadAngle` · EffectiveAngle — 넘으면 체류 초기화)을 쓴다 → 이 화면이 판정할 때(`JudgesTarget` — 표적 오너)는 포탑을 매 프레임(LOD 중이었으면 밀린 시간만큼 바로), 판정하지 않는 화면만 조준 LOD · SAM 조준 LOD 되돌림(미사일이 포탑 발사 지점 방향으로 나간다) · 미사일 LOD: 내가 오너인 NPC를 노리는 미사일은 매 프레임(그 NPC의 플레어 판단이 미사일 위치를 본다) · 격추 집계 나눠 세기 되돌림(페이즈 판정이 격추를 최대 1초 늦게 알아 제한 시간 경계에서 결과가 바뀔 수 있다 — Tick마다 한 번에, 방장 1초 끊김은 예전 그대로). 격납고 패널 근처 조건은 UI만 다시 그려 그대로.

### 6-380. 기종별 무장 모형(F-35B WeaponVis) · 레일 애니메이션 (구현 2026-11-30)
사용자 "F-35 애니메이션 미러가 무겁지 않아?" → 실측(F-35B 4대, 1.5 km 밖 — 파라미터 복사는 이미 3프레임마다): 대당 0.44 ms, 레일 무장(레일건 · RGP-D · TLP · 포드)을 달면 0.97 ms — 미사일 한 발(0.065)의 7~15배, 모든 화면에서 매 프레임. 나눠 재 보니 무장 모듈 21개에 고른 상태를 묻기 0.22 · 문에 붙은 무장 22개 다시 놓기 0.16 · 레일 무장 검사 0.04 · 레일 부품 134개 다시 놓기 +0.53(다 접혀 있어도).
- 사용자 "35 전용 무장 메쉬를 준비하고 거기만 쓰면?" → 처음엔 E 모형을 형식 전환 때 문 뼈 · 레일 받침에 옮겨 붙였다가, 사용자 "무장을 가져오지 말고 35만의 WeaponVis — 나중에 기종별로 모델 다른 거 쓸 수도" → 기종별 복사본으로.
- F-35B 전용 무장 모형: 설치 도구가 E WeaponVis의 특수무장 묶음을 Model/WeaponVis_F35B로 복사(메시 · 재질 같음)해 무장창 맞추기(줄임 · 굴림 · 앞뒤)를 복사본에만 하고, 문에 고정된 무장은 문 뼈 밑, 레일 무장은 레일 받침 밑에 그대로 둔다(형식 전환 때 옮기지 않는다). E 원본은 손대지 않고 F-35B에서 숨긴다. 복사본의 숨길 것(파일런 · 런처 · Base · 소모품 · 넘치는 발)은 렌더러를 꺼 둔다.
- 바꿔 끼우기(형식 전환 — `ACO_AirframeVariant.ApplyWeaponVisuals`): 프로필 `SpecialVisuals`(모듈마다 묶음) · `SpecialExtra/Of`(묶음 밖 조각)를 `ACO_DFUNC_Special.SetVisualSet`으로(장착 무장은 옛 묶음에서 끄고 새 묶음에서 켬, 새 묶음의 나머지는 끔), 무장 모형에 딸린 효과 `Fx*`(발사 불꽃 · 발사 지점별 섬광 · 발사 소리 · 레이저 빛 · 잔탄 표시)를 모듈에(켜져 있던 레이저 빛은 새 것으로 넘기고, 잔탄 표시는 지금 상태로 맞춤). 발사 지점은 예전처럼 `LaunchPointsFlat`(무장 안 지점은 복사본 것). 프로필에 없으면 원래 것 — 다음 기종은 그 설치 도구가 자기 WeaponVis와 같은 항목을 채우면 된다.
- 날아가는 미사일 · 탄은 그대로(사용자 "발사할 때 나가는 건 나중에").
- 레일: 레일 받침(무장마다 하나) · 팔 · 작동기 · 천장 받침을 Model/F35B_Rails 아래에 두고, 설치 도구가 예전 스크립트 계산(팔 각도 = 70° × SmoothStep)을 41키로 구운 클립(`ACO_F35B_RailDeploy.anim` — HHI 폴더)을 F-35B 컨트롤러 복사본의 "ACO rails" 층이 `aco_raildeploy`(0 접힘 ~ 1 다 내림) 재생 위치로 놓는다. `ACO_AnimatorMirror`는 타이밍(문이 열리고 0.45초 뒤 0.6초 동안, 다 접힌 뒤 문 닫힘)만 계산해 값이 바뀔 때만 넣는다.
- Setup Check: E 무장 모형을 다시 만들면(MMP · RGP · TLP 등 모델 스크립트) 복사본이 달라졌다고 알린다(`WeaponVisCurrent` — 묶음 모양 표시 `SpecialVisualsSig`) → [고치기] = F-35B 설치 다시 + Bake.
- 급유 프로브(2026-11-30 사용자 "35용 급유 프로브 애니메이션이랑 위치"): 애니메이터 복사가 HF probe를 늘 꺼 두었고 급유기가 켜는 SAV PROBE와 이름도 달라 F-35B 프로브가 안 나왔다 → PROBE → probe로 옮기고(AliasFrom/To), HF 전환의 종료 시간 기다림을 꺼 바로 펴고 접는다(펴기 3초 = 급유 ExtendTime, 접기 약 2초). 드로그 끝이 오는 점 `ACO_DFUNC_Support.ProbeTip`을 형식 전환 때 프로필 `ProbeTip`(HF 프로브 노즐 끝 표시점 probe enpty 아래 ACO_ProbeTip — 프로브를 따라 나온다)으로 바꿔 낀다(비면 E 프로브). 드로그를 대 보니(사용자 "드로그를 갖다 대서 위치 확인") 노즐 끝에 두면 드로그 끝 뼈(호스 연결부)가 거기 와서 프로브가 드로그 몸통을 1 m 넘게 뚫었다 — 드로그는 끝 뼈 뒤로 1.49 m(바스켓 안 연결부 약 1.1~1.3 m), E 호넷도 ProbeTip이 노즐보다 1.13 m 앞(8.41 → 9.54) → F-35B도 다 편 자세에서 노즐 + 기체 앞쪽 1.13 m(`ProbeDrogueReach`). 노즐이 바스켓 안 연결부에 들어간다(위 · 옆 스크린샷 확인).
- 조준 레이저(사용자 "35B의 EOTS 자리로 레이저를"): `ACO_DFUNC_Support.LaserOrigin`(E 타게팅 포드 렌즈 — F-35B에서 숨김)을 형식 전환 때 프로필 `LaserOrigin`(HF EOTS 뼈 끝 = 기수 아래 창, ACO_LaserOrigin)으로 바꿔 낀다. 레이저 · 폭발 범위 원 · 탄착 레이저(지원 매니저)가 모두 이 점에서.
- 디버깅(2026-11-30 사용자 "전체적으로 디버깅"):
  - 문 · 레일에 붙이는 무장은 빈 받침(`…_Mount`) 밑에 둔다 — 장착 무장 켜고 끄기(ModuleAttached)는 받침이, 무장 자신의 켜짐은 잔탄 표시(SlotReadyIndicators)가 맡는다. 무장을 바로 붙였을 때 안 고른 무장이라 끈 상태가 잔탄 '빈 칸'으로 E에 옮겨 E 날개 AIM-120D가 사라졌다.
  - 폭발: E 폭발 클립은 FA-18F 모델만 끈다 → `ACO_VehicleAutomation.HideOnExplode`(F-35B Model · E WeaponVis)를 폭발 때 숨기고 다시 나타날 때 숨기기 전 켜짐 상태로(형식마다 달라 처음 상태가 아님).
  - Setup Check MMP 발사 지점 · 데칼 샘플 콜라이더 검사가 F-35B 사본(Profile_X 아래 · F35B(preview))을 세지 않는다 — 세면 [고치기]가 E 모듈 발사 지점에 사본 셀을 섞었다.
  - 형식 전환 성능: 무게중심만 다시 잡는다(SAV SetCoM_ITR은 관성 회전에 배율 · 뒤집기를 또 걸어 전환마다 쌓였다) · VTOLAngleDivider도 다시 구한다.
  - 늦게 들어온 화면: DFUNC_Special Start가 형식 전환보다 늦으면 원래(E) 묶음도 끈다. 애니메이터 복사는 매개변수가 비어 있으면 준비 안 됨으로 두고 다시 만든다.
- 최적화(2026-11-30 사용자 "2번만 적용해서 테스트해서 비교"): 미션 생성기 유닛 체력 · 부위 FortressPart는 `EnsureHealth()`가 한 번 찾아 둔다(`TargetAt(category, i)`). U# 스크립트 배열(GroundUnits 등)을 지역 변수에 담거나 null과 비교하면 Udon은 배열 길이만큼 시간이 든다(지상 88개 ≈ 25µs, 문자열 배열은 해당 없음) — `UnitAt` · 지상 종류 검사(함선 · TEL · 도시 차량 · 전차)는 한 번 만든 배열 길이를 쓴다. 측정(로비, 호출 한 번): IsUnitDestroyed 지상 35→3µs · 부위 14→5µs, GetUnitPosition 지상 95→4µs, GetUnitBehaviour 지상 25→2µs. 결과 같음(338개, 체력 0 115개 확인).
- 고른 상태: 무장 모듈이 바뀔 때 알린다(`ACO_DFUNC_Missile.BayMirror._BayDirty()`) — 그때만 다시 센다. 장착한 레일 무장 검사는 0.5초마다 · 알림 · 켜질 때. 문 · 노즐 · 레일 애니메이터 값은 바뀔 때만(1초마다 한 번 다시). 문 묶음 맞춰 바꾸기는 바꿀 차례일 때만 문 각도를 잰다.
- 스크립트 따라가기는 없앴다: 문을 따라다니던 공용 무장창 발사 지점(E 호넷 지점 8개)은 F-35B에서 쓰는 무장이 없었다(교체 목록 72칸 중 0) — 옮기지 않고, F-35B 전용 지점을 못 만든 무장이 생기면 E 자리에서 쏜다(2026-11-30 사용자 "발사 지점이 없으면 옮기지 말고 거기서 나오게").
- 격납고 미리보기(F-35B 스튜디오): F-35B 묶음으로 문 클립 · 레일 클립 끝 자세에서 굽는다.
- 실측(F-35B 4대 · 3대 레일 무장, 1.5 km 밖): 애니메이터 복사 4대 0.31 ms(대당 0.078 — 전 0.44~0.97), 레일 층 애니메이터(엔진 쪽) 4대 0.005 ms. 판정 영향 없음(발사 지점 자리 · 방향 그대로).
- 확인(플레이 모드): 4AAM 문 무장이 문과 같이 열림 · RGP 레일이 0.71 m 아래 · 0.49 m 앞으로 내려오고 팔 끝이 포드 핀에 오차 0 · 놓으면 접힘 · 격납고 미리보기 조각 수 그대로(15묶음 · 309). 복사본 판(같은 날): 장착 무장 묶음만 켜짐 · 4AAM 잔탄 표시가 복사본(문 뼈 · 무장창) · RGP 불꽃이 레일과 같이 내려오고 발사 지점과 같은 자리 · E로 바꾸면 E 묶음 · 불꽃 · 지점(날개), 다시 F-35B면 F-35B 묶음(E 묶음 꺼짐) · 형식 전환 때 옮기는 공용 부품 68 → 26 · Udon 예외 0.
- 설치 주의: 레일 부품은 이름 끝에 레일 · 부품 번호(같은 이름이면 클립 경로가 합쳐진다) · 기본은 꺼 둠(켜 두면 데칼 스튜디오가 몸체 부품으로 굽는다 — 20 → 128개).
