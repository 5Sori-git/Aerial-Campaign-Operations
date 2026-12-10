# 플레이어 — 재화·로드아웃·특수무장·지원·기체 기능·갑판·기체 형식·후방석·외형·CIC

> 설계 문서의 한 분야. 목차·작성 규칙은 `Docs/DESIGN.md`. 절 번호는 예전 DESIGN.md 그대로(코드 주석의 "DESIGN.md 6-xx"가 가리키는 번호).

분류: 재화·강화·프레스티지 / 로드아웃 패널·상점 / 특수무장 / 지원 호출 / 기체 기능 / 항모 갑판·캐터펄트·갑판 요원 / 기체 형식(E·F·F-35B) / 후방석(WSO) / 기체·장착물 모델 / 도장·표시(헐넘버·마크) / 데칼·라운델 / CIC 작전 지원

각 분류는 설계 절 다음에 **수정 기록**(버그 고침 · 값 조정 · 정리)을 둔다. 다른 분야에도 통하는 교훈은 [공통 설계 규칙](00_common.md)에 모았다.

## 재화·강화·프레스티지

### 6-14. 재화 / 강화 / 특수무장 해금 ✅ (`ACO_PlayerProgress`, `ACO_VehicleUpgrades`, `ACO_Shop`, 로컬 전용 + 플레이어 영구 저장)

- **저장**: VRChat `PlayerData`(플레이어 × 월드, VRChat 서버 — 어느 인스턴스에서든 같은 값, 월드를 다시 올려도 남는다, 한도 약 100KB). **항목 번호가 아니라 고정 ID로 저장한다** — 강화 `aco_up_` + ID(`hull`, `mobility`, `engine`, `fuel`, `stability`, `msl_damage`… `bomb_blast`, 코드의 `_upgradeKeys`), 해금 `aco_unlock_` + 무장 ID(bool), 마지막 선택 `aco_special_id`(무장 ID), 크레딧 `aco_credits`, 형식 버전 `aco_ver`(=1). **규칙: 한 번 쓴 ID는 절대 바꾸거나 다른 항목에 재사용하지 않는다** — 새 항목은 아무 자리에나 새 ID로 넣고(순서·탭과 무관), 빼면 저장 값이 쓰이지 않고 남을 뿐이다. 효과 수치·가격·표시 이름은 언제든 바꿔도 된다(저장하는 건 산 단계뿐). ID 배열은 인스펙터에 두지 않는다(실수로 바뀌지 않게). `OnPlayerRestored` 전에는 아무것도 쓰지 않는다(빈 값으로 덮어쓰지 않게) — 그 사이 받은 보상은 불러온 뒤 더한다. 진행도는 씬에 하나(`ACO → Create Player Progress`).
- **보상**(미션이 끝나면 한 번, `RewardDelay` 2초 뒤): `(팀 점수 × TeamShare 0.5 + 개인 점수 × PersonalShare 1.0) × 보정`.
  - 개인 점수 = 내가 격추한 표적의 점수 — 작전판(`ACO_MissionLog`)이 `LastHitByPlayer`로 판정해 `AddPersonalScore`로 넘긴다(작전판이 없으면 개인 점수 0).
  - 보정: 격추당할 때마다 −`DeathPenalty`(45%). **미션 실패** 또는 **`MinimumRewardDeaths`(2)번 이상 격추**면 최소 보상 `MinimumRewardFraction`(10%). 격추 = 조종 중 기체 폭발(추락 포함, `SFEXT_G_Explode` + 내가 조종사).
  - 이번 미션에 한 번도 출격(조종석 탑승)하지 않았으면 0(`RequireSortie`). 늦게 들어와도 끝나기 전에 출격하면 받는다(팀 점수 전체, 개인 점수는 들어온 뒤 것). 미션 도중 나가면 그 미션 보상은 없다.
  - ~~**안전지대 밖 탈출 = 격추**: 내린 순간 격추 1회~~ → **6-377 버린 기체 판정(2026-11-29 사용자 승인)**: 미션 중 스스로 조종석을 벗어났을 때(폭발로 내려진 경우는 빼고) 기체 위치가 진행도 `SafeZones` 바운딩 박스 밖이면 바로 세지 않고 그 기체를 **버린 기체**로 표시한다(`ACO_VehicleUpgrades._abandoned` + 미션 표시 `_missionStart`). 그 기체가 **폭발**(`SFEXT_G_Explode`, 조종사 없음) · **회수**(`SFEXT_G_RespawnButton` — 빈 기체 30초 자동 회수 · `SFEXT_G_ReAppear`) · **순간이동**(`SFEXT_O_VehicleTeleported` — 다시 출격으로 불러옴)되면 그때 **한 번** 격추로 세고 표시를 지운다(`ACO_PlayerProgress.ReportAbandonedLost`). 그 전에 같은 기체 조종석에 다시 앉으면 지우고 세지 않는다(좌석이 잠깐 풀렸다 돌아온 경우 — 다른 사람 입장 · 퇴장 때 본인 격추 2회가 찍힌 보고, 원인 미확정). 땅에 착륙해 멈춘 채 내려도 똑같이 표시한다(2026-11-29 사용자 "안전지대 밖에선 착륙해서 내려도 30초 뒤 디스폰" — 처음 넣었던 `LandedExitMaxSpeed` 8 m/s 예외는 뺐다: 섬에 내려 새 기체로 다시 출격하는 것이 정상 귀환과 같아졌다). 빈 기체는 30초 뒤 회수되며 그때 센다. 버린 미션이 끝났거나 다른 미션이면 세지 않는다. 추락 직전 탈출 꼼수는 기체가 터지거나 회수되니 그대로 센다. VRChat 메뉴 리스폰 · 아바타 변경으로 공중에서 빠져도 기체를 잃으면 센다. 로그: "버린 기체로 표시" · "다시 탔습니다 — 세지 않습니다" · "버린 기체 폭발/회수/순간이동 — 격추로 셉니다(n회)". SafeZones를 비우면 페널티 없음(Bake 경고). 미션이 끝난 뒤 강제로 내리는 건 세지 않는다.
  - 디브리핑(작전판 머리줄)과 격납고 상점에 "REWARD +N CR (TEAM a + YOU b) x55% SHOT DOWN 1"을 띄운다.
- **단계식 강화**(항목마다 0~5단계, 효과 = 1 + `UpgradeSteps` × 단계, n단계 가격 = `UpgradeBaseCosts` × `LevelCostScale[n-1]`(1, 2, 3.5, 5.5, 8)). 상점 탭(분류 `CAT_*`) 5개, 항목 27개(상점 줄은 가장 긴 탭 7줄):

  | 분류(탭) | 항목 (단계당) | 1단계 가격 | 적용 대상 |
  |---|---|---|---|
  | AIRFRAME | 체력 +10% / 기동 +5% / 추력 +4% / 연료 효율 +8% / 안정성 +6% | 2,000 / 2,000 / 2,000 / 1,500 / 1,500 | `SaccAirVehicle.FullHealth`(남은 체력도 같은 비율) / `Pitch·Yaw·RollStrength` / `ThrottleStrength`(+`ThrottleStrengthAB`) / `FuelConsumption` ÷ 배수(+`FuelConsumptionAB`, 5단계 ×1.4 → 약 29% 덜 씀) / 양력: `Lift` × 배수 + `ExtraVelLift`에 (배수 − 1)을 더함(플랩이 같은 값을 더하고 빼므로 곱하지 않고 더한 만큼만 되돌린다) — 저속에서 쳐들어도 버티고 기수가 덜 처진다 | **바뀜(6-141)**: 안정성은 기동성에 합치고, 그 자리에 대응탄 수(단계마다 +1발, 1,500).
  | MISSILE | 피해 +8% / 탄수 +15% / 선회 +6% / 락온 속도 +10% / 락온 거리 +6% / **시커 범위 +6%** / **재장전 속도 +8%** | 2,000 / 1,500… / **3,000** | 일반 미사일(특수무장 슬롯 밖) |
  | SP. AAM | 위와 같은 7개 | 2,500 / 2,000… / **3,500** | 특수 대공 미사일(4AAM 등) |
  | SP. AGM | 피해 +8% / 탄수 +15% / 폭발 반경 +6% / **재장전 속도 +8%** (유도 성능은 강화 없음) | 2,500 / 2,000 / 2,000 / **3,500** | 특수 대지 미사일(AAM·4AAM 모듈의 표적만 지상으로 바꾼 것, `MissileSplash` 켬) |
  | SP. BOMB | 피해 +8% / 탄수 +15% / 폭발 반경 +6% / **재장전 속도 +8%** | 2,500 / 2,000 / 2,000 / **3,500** | 특수 폭탄·로켓(UGB, RKT) |

  - 대지 미사일 범위 피해: `ACO_DFUNC_Missile.MissileSplash`를 켜면 유도 미사일(`ACO_Missile`)도 터진 자리(명중·지형 충돌)에 `SplashRadius` 범위 피해를 준다 — 폭탄/로켓과 같은 규칙(SaccTarget마다 가장 가까운 콜라이더 거리로 한 번, 중심 `Damage` → 가장자리 `MinSplashFraction`, 쏜 기체·호위 대상 제외, 정통으로 맞은 표적은 중복 없음, 레이어 `ACO_Missile.SplashLayers` 17). 쏜 사람 화면에서만 판정한다. 대지 계열인데 꺼져 있으면 Bake가 경고한다.
  - 적용 수치: 피해 `Damage`, 탄수 `MaxAmmo`, 선회 `TurnRate`, 락온 속도 = `LockTime ÷ 배수`, 락온 거리 `LockRange`, **시커 범위** = 미사일 추적 각도 `ACO_Missile.MaxTrackingAngle` × 배수(락온 각도 `LockAngle`은 강화하지 않는다 — 예전 "락온 범위" 강화는 락온만 넓어져 시커 밖 표적을 놓쳤다. 발사 이벤트 `NetLaunch`의 8번째 값으로 보내고, 락온 범위보다 좁지 않게 = max(기본 × 배수, LockAngle), 최대 180°. 저장 ID `msl_seeker`·`aam_seeker`, 이름 "SEEKER CONE"), 폭발 반경 `SplashRadius`, 재장전 = `SlotReloadTime ÷ 배수`(10단계 ×2 → 장전 시간 절반, 장전 중인 슬롯은 다음 장전부터). 저장 ID `msl_reload`·`aam_reload`·`agm_reload`·`bomb_reload`. 씬 진행도의 이름·배수·가격·단계 가격 배열이 항목 수·최대 단계와 다르면 Bake가 새 기본값으로 되돌린다(`MigrateUpgradeArrays`).
  - 무장 계열: 무장 모듈 인스펙터의 `ACO_DFUNC_Missile.UpgradeFamily` 드롭다운(enum `ACO_UpgradeFamily`: Missile / SpecialAAM / SpecialAGM / SpecialBomb / None, 기본 Missile)으로 **직접 고른다** — Bake는 레이어를 보지 않는다. None이면 강화를 받지 않는다. 셋업 메뉴의 4AAM 프리셋은 SpecialAAM, UGB/RKT 프리셋은 SpecialBomb을 넣는다. SpecialAGM인데 `MissileSplash`가 꺼져 있으면 Bake가 경고한다.
  - 적용(`ACO_VehicleUpgrades`, 기체의 `ExtensionUdonBehaviours`): 탑승할 때 내 강화로, 내릴 때 원래대로 — **조종사 화면에서만** 바꾼다(비행·SAV 체력은 오너 계산, 미사일 비행 성능은 발사 이벤트에 실림, 피해는 쏜 사람 값). 다음 탑승부터 적용.
  - 미사일 잔탄은 늘어난 총 탄수만큼만 더하고 뺀다(`ACO_DFUNC_Missile.ApplyUpgrades`) — 다시 채우지 않는다. 못 뺀 만큼은 빚으로 남겨 다음 탑승 때 먼저 갚는다(다 쏘고 내렸다 타서 공짜로 채우지 못하게). 폭발/리스폰의 `ResetAmmo`가 빚을 지운다.
  - SAV 무장(DFUNC_Bomb 등)과 기관포는 강화하지 않는다(기관포 탄수는 SAV 내부 private 값이 얽혀 있다).
- **소모품**(상점 6번째 탭 SUPPLY, `ACO_PlayerProgress.CONS_*`): 크레딧을 꾸준히 쓰게 하는 1회용 품목 — 종류마다 1개까지 사 두고, **출격한 미션이 끝나 보상을 받을 때 모두 사라진다**(그 미션 동안은 격추·재출격해도 유지, 출격하지 않은 미션이 끝나면 그대로 남는다). 강화와 곱해진다. 카운트다운 중에는 못 산다.

  | 소모품(ID) | 기본 효과 | 가격 | 적용 |
  |---|---|---|---|
  | ARMOR PLATE (`armor`) | 체력 ×1.25 | 1,500 | `SaccAirVehicle.FullHealth`(강화 배수에 곱함) |
  | CM POD (`countermeasure`) | 플레어 ×1.5 | 800 | SAV `DFUNC_Flares.FullFlares` → `ReInitNumFlares()`(가득 채움, 내릴 때 원래 수로) — Bake가 기체의 플레어 기능을 `ACO_VehicleUpgrades.Flares`에 굽는다 |
  | EXTRA AMMO (`ammo`) | 특수무장 탄수 ×1.5 | 1,200 | UpgradeFamily가 SpecialAAM/AGM/Bomb인 무장의 탄수 배수에 곱함(일반 미사일 제외). 바뀜: OTHER 무장 중 MMP·RGP(2026-11-24부터 TLP도 — 8 → 12회)도 받는다(`TakesExtraAmmo` — MMP 총 탄약 64 → 96발(한 번에 쏘는 16발은 그대로 — 2026-12-01 바로잡음), MSMC 96 → 144발, RGP 10 → 15발, 강화 트리는 여전히 없음). ECM은 1회 충전식이라 제외 |
  | FUEL TANK (`fuel_tank`) | 연료 용량 ×1.5 | 600 | `SaccAirVehicle.FullFuel`(남은 연료도 같은 비율 — 탑승 때 가득이면 가득) |

  **외형**: 기체 강화 확장(`ACO_VehicleUpgrades.ConsumableVisuals`, CONS_* 순서)에 넣은 오브젝트를 사 둔 소모품으로 탑승하면 켠다 — 조종사가 모든 클라이언트에 알리고(`NetConsumableVisuals(mask)`, 늦게 들어온 사람에게 다시), 내리면(`SFEXT_G_PilotExit`) 끈다. 이 때문에 강화 확장의 동기화 모드가 NoVariableSync(네트워크 이벤트). 격납고 전시 기체는 `ACO_Shop.ConsumablePreviewVisuals`(같은 순서) — 사 둔 것만 켠다(로컬).
  **플레어 연사 연출**(`ACO_VehicleUpgrades`): SAV 플레어가 나갈 때마다(`SFEXT_G_LaunchFlare`) `FlareBurstDuration`(1.5초) 동안 `FlareBurstInterval`(0.12초)마다 플레어 파티클을 더 뿌린다(`FlareBurstEmitters`, 비우면 SAV의 `FlareParticles`) — 보이기만, 대응탄 수·효과는 SAV 그대로.
  저장 `aco_cons_` + ID(int 1/0). 이름·효과 문구·배수·가격은 진행도 인스펙터(`ConsumableNames/Effects/Factors/Prices`)에서 바꿀 수 있다. 상점 줄: `이름  효과  READY`(산 것, 밝은 녹색) 또는 가격. 아이콘 hull / cm_pod / ammo / fuel, 탭 아이콘 tab_supply.
- **특수무장 선택 화면**(격납고 왼쪽, 목록형): 줄 5개 — 왼쪽 아이콘, 오른쪽 무장 이름 + 상태(EQUIPPED 초록 / OWNED / 가격 노랑) + 잠긴 무장 자물쇠. 위의 `<` `>`로 **분류**를 돌아가며 넘긴다: 공대공(AIR-TO-AIR) → 공대지(AIR-TO-GROUND) → 폭탄·로켓(BOMBS / ROCKETS) → 기타(OTHER) → 공대공(`ACO_Loadout.CAT_*`, 이름 `CategoryNames`, 가운데에 "분류 이름 n / 4"). 한 분류가 5개를 넘으면 그 분류의 다음 쪽 → 다음 분류. 빈 분류는 "NO WEAPONS IN THIS CATEGORY YET". 장착·해금하면 그 무장이 있는 분류로 옮겨 보여 준다. "
 "분류는 무장 정의의 `Category`(드롭다운: Auto / AirToAir / AirToGround / Bomb / Other) — Auto면 모듈의 강화 계열(SpecialAAM → 공대공, SpecialAGM → 공대지, SpecialBomb → 폭탄, 그 밖 → 기타). Bake(무장 목록 맞추기)가 `SpecialCategories`에 넣는다.
- **특수무장 해금**: 격납고 `ACO_Loadout.SpecialPrices`(**4AAM 6,000**, UGB 8,000, RKT 8,000 — 모두 잠긴 채 시작). 잠긴 무장을 누르면 설명·가격만 보이고 BUY 버튼으로 사면 바로 장착. 마지막으로 고른 무장은 저장된다. 해금한 무장이 없으면 **특수무장 없이 출격**(슬롯 비움, `NetEquip(255)`). 고른 무장이 기체에 없으면 해금된 첫 모듈을 쓴다.
- **격납고 패널**(`ACO_Hangar` 2.8 × 1.5m): 위 = 크레딧·지난 보상, 왼쪽 = 특수무장(선택/구매), 오른쪽 = 분류 탭 5개 + 강화 줄 6칸(`이름 [##---] +20% 4,000 CR`, 살 수 있으면 녹색·모자라면 회색·최대면 밝은 녹색, 남는 줄은 숨김).
- **아이콘**(HUD 라인 — 흰 선 + 알파, Image 색으로 물든다): `Textures/Icons/aco_icon_*.png` — 기체 강화 5(hull, mobility, engine, fuel, stability), 능력치 8(damage, ammo, turn, lock_speed, lock_range, seeker, blast, reload — 미사일/특수 계열이 같이 쓴다), 탭 5(tab_*), 특수무장(weapon_4aam/ugb/rkt/none/4agm/lagm/laam/sasm/qaam/hpaa/hvaa/flak/ccaa/adam/lasm/lgb/lgr/scm), lock, credits. 프리팹 빌더가 Sprite(밉맵, 256)로 가져오게 설정해 붙인다: 강화 줄 왼쪽(`ACO_Shop.RowIcons` + 강화 ID별 `UpgradeIcons` — 탭에 따라 바뀜), 탭 왼쪽, 특수무장 버튼 위(ID로 고름, 모르면 미사일 그림) + 잠긴 무장 구석 자물쇠(`ACO_Loadout.LockIcons`), 크레딧 옆. 다시 그리려면 `Tools/aco_icons.py <출력 폴더> <미리보기.png>`(표준 파이썬만) 후 격납고 프리팹을 다시 만든다.
- Bake가 진행도를 관리자·격납고·상점·작전판·기체 강화 확장에 연결하고, 강화 확장의 일반 미사일/특수무장/SaccAirVehicle을 굽고, `ExtensionUdonBehaviours`에 없으면 넣는다. 확장이 없는 플레이어 기체는 경고한다.
- ⚠ 저장 값은 각자 컴퓨터(클라이언트)에서 계산한다 — PvE라 조작 방지는 하지 않는다.

### 6-31. 강화 10단계 / 시커 범위 이름 정리

- **최대 단계 10**(`LevelCostScale` 길이). 단계당 값 = (최대 배수 − 1) ÷ 10:
  - ×2.5: 피해, 락온 거리, 폭발 반경, 기총 피해, 연료 효율. ×2: 탄수, 재장전(둘이 곱해지면 화력이 너무 커서 한 단계 낮춤), 추력.
  - ×1.5(성능에 민감): 미사일 선회, 락온 속도, 시커 범위. 체력 ×4. 기동성 ×1.3 — 롤은 다 받고 피치·요는 `ACO_VehicleUpgrades.PitchYawShare`(0.5)만큼만(×1.15). 안정성 ×1.5.
  - 가격: n단계 = 1단계 가격 × `LevelCostScale[n−1]` = 1, 1.4, 1.9, 2.6, 3.5, 4.6, 6, 7.8, 10, 13(합 ≈ 51.8배). 민감한 항목(기동·선회·락온 속도·시커)은 1단계 가격부터 높다.
  - Bake(`MigrateUpgradeArrays`)가 씬 진행도의 예전(5단계) 배열을 새 기본값으로 바꾼다. 산 단계(저장 값)는 그대로, 효과만 새 단계당 값으로.
  - 상점 단계 칸은 10칸이라 작게·고정 폭(`<size=78%><mspace=0.5em>`).
- **추력 ×2 = 최고 속도 거의 ×2**: SAV 공기 저항은 속도에 비례(`AirFriction × 속도`)라 최고 속도가 추력에 비례한다(음속 부근 `SoundBarrierStrength` 혹만 예외). 양력은 속도² × `Lift`이지만 `MaxLift`에서 막혀서 빨라져도 하중(G)은 그 위로 안 오르고 선회율(도/초)은 오히려 준다.
- **특수 대지(SP. AGM) 탭 6항목**: 피해·탄수·폭발 반경·**락온 속도(×1.5)·락온 거리(×2.5)**·재장전 — 대공 계열처럼 락온 시간 ÷ 배수, `LockRange` × 배수(`ACO_VehicleUpgrades`가 이미 모든 계열에 넘기던 값 — 대지 계열은 항목이 없어 1이었다). 새 저장 ID `agm_lock_speed`·`agm_lock_range`(1단계 2,500·1,500), 항목 수 28 → 30(특수 폭탄 탭은 26~29로 밀린다 — 저장은 고정 ID라 산 단계는 그대로). Bake: 진행도 강화 배열 길이가 다르면 새 기본값으로(`MigrateUpgradeArrays`), 상점 강화 아이콘 수가 다르면 다시 채운다. 선회·시커 범위는 특수 대지에 넣지 않았다. 특수 폭탄(LGB·LGR 포함)은 그대로 4항목.
- **시커 범위 ≠ 락온 각도**: 강화 `SEEKER CONE`(상수 `STAT_SEEKER`)은 발사된 미사일의 추적 각도 `ACO_Missile.MaxTrackingAngle`을 키운다. 무장의 `LockAngle`(HUD 탐색 원 — 락온이 걸리는 각도)은 강화하지 않는다. 저장 ID `msl_seeker`/`aam_seeker`(예전 `*_lock_angle`에서 바꿨다 — 그 항목에 산 단계는 0부터 다시), 아이콘 `aco_icon_seeker`.
- **SAV 리미터 권장값**(DFUNC_Limits — `Limits`가 하중 방향 피치 입력과 요 입력을 줄인다): **바뀜(6-141)**: 기동성 강화가 받음각·하중 한계를 최대 +5°·+5G 올린다(안정성 강화는 기동성에 합쳤다).
  - 받음각: `AoALimiter`(완전히 막는 각) ≤ 실속각 `MaxAngleOfAttackPitch` × 0.65, `AoALimiter_Begin` = 그보다 5~6° 낮게. SF-1(실속 25°)이면 Begin 11 / Limit 16(기본 10/14도 안전). 기동 강화로 피치가 세지면 순간 넘침이 커지므로 구간(Limit − Begin)을 좁히지 말 것.
  - 하중: `GLimiter_Pos` ≈ `MaxGs` × 0.9, `GLimiter_Begin_Pos` = 그보다 6~8 낮게(SF-1 MaxGs 40 → 28 / 36). 음의 G는 -1(=양과 같게) 그대로.
  - `DefaultLimitsOn` 켜기, 저속 실속은 리미터가 못 막는다(받음각을 줄이면 양력이 모자라 가라앉는다) — 안정성 강화(`Lift` ×1.5)가 실속 속도를 낮춘다.

### 6-141. 기동성 강화에 안정성 합치기 + 리미터 한계가 같이 오름
- **이유**: 기동성(피치·요·롤 힘)만 올리면 받음각이 순간 튀어 리미터를 지나 실속하기 쉬웠고(그래서 피치·요는 절반만 받았다), 안정성(양력)이 그걸 메우는 짝이라 따로 사면 함정이었다.
- **안정성 강화 뺌**: 저장 키 `stability`는 다시 쓰지 않는다(안정 ID 규칙). 테스트 단계라 산 단계는 돌려주지 않는다.
- **4번 자리 = 대응탄 수(COUNTERMEASURES)**: 새 저장 키 `countermeasure`, **단계마다 한 발씩**(`ACO_PlayerProgress.CountermeasurePerLevel` 1 — 10단계 +10발, 상점에 "+3"처럼 발 수로 표시), 1단계 1,500. SAV 플레어 최대 수(DFUNC_Flares.FullFlares) = (원래 수 + 강화 발 수) × 대응탄 포드(소모품) 배수 — 탈 때 채우고 내릴 때 원래 수로. 아이콘은 대응탄 포드와 같은 `cm_pod`. 이미 있는 씬은 Setup Check `cm-upgrade-1`(진행도의 4번 이름·배수·가격) 뒤 Bake(상점 아이콘 — Bake가 항목 내용이 바뀌어도 아이콘을 다시 채운다).
- **기동성 강화가 함께 올리는 것**(강화 비율 t = 단계 / 최대 단계, `ACO_VehicleUpgrades`):
  - 회전: 롤 ×(1 + 0.03·단계), 피치·요는 그 `PitchYawShare`(0.5)만큼 — 그대로.
  - 양력: Lift × (1 + `LiftBonus`·t), ExtraVelLift + `LiftBonus`·t — 10단계 ×1.5(예전 안정성 10단계와 같다).
  - **리미터 한계**: SAV `DFUNC_Limits`의 받음각 시작·한계를 `LimiterAoABonus`·t(최대 +5°), 하중 시작·한계를 `LimiterGBonus`·t(최대 +5G) 올린다. 시작점과 한계를 같이 올린다(리미터가 구간 폭을 시작할 때만 잰다). 받음각 한계는 실속각의 80%(`LimiterAoAMaxRatio`), 하중 한계는 MaxGs − 2를 넘지 않는다.
  - FA-18E(실속 25°, MaxGs 50, 리미터 10/14°·35/40G) 10단계: 받음각 15/19°(실속의 76%), 하중 40/45G. 내릴 때 원래 값으로.
- 리미터 켜고 끄기(SAV 다이얼)는 그대로다.

### 6-257. 기총 탄약 강화 — 최대 5배
- 사용자 요청("기총 탄약량 강화도 넣어 줘, 최대 5배 정도"): 상점 기체(AIRFRAME) 탭에 기관포 탄약량 · GUN AMMO CAPACITY(저장 ID `gun_ammo`, 항목 6 — 기총 피해 바로 뒤)를 더한다. 단계당 +40%, 10단계 ×5. 1단계 1200크레딧(기총 피해 1500보다 조금 싸게), 단계 가격은 다른 항목과 같은 배수(LevelCostScale).
- 항목 번호가 하나씩 밀린다(일반 미사일 7~13, 특수 대공 14~20, 특수 대지 21~26, 특수 폭탄 27~30, UPGRADE_COUNT 31). 저장은 고정 ID라 기존 기록은 그대로. 씬의 강화 배열(이름 · 배수 · 가격)은 Setup Check가 수 불일치를 보고 기본값으로 다시 넣고, Bake가 상점 아이콘을 다시 채운다(기총 탄약 = 새 `aco_icon_gun_ammo` — 탄띠로 묶인 기관포탄 세 발 + 더하기, `Tools/aco_icons.py`의 `i_gun_ammo`. 미사일 탄수 ammo 아이콘은 미사일 세 발이라 헷갈려서 따로 그렸다). 기체 탭은 7줄 — 상점 줄 수(MAX_CATEGORY_LENGTH 7) 안이라 패널은 그대로.
- 적용(`ACO_VehicleUpgrades`, 조종사 화면 — 탑승할 때 · 내릴 때): SAV 기총(DFUNC_Gun — Bake가 `Guns`에 넣는다)의 사격 가능 시간(`FullGunAmmoInSeconds`, F/A-18 12초)을 × 배수. 남은 탄은 같은 비율로(가득이면 가득), 내리면 원래 시간으로. SAV가 시작할 때 계산해 두는 재보급 속도(`reloadspeed`)와 탄 막대 눈금(`FullGunAmmoDivider`)도 같이. 리스폰 · 격추 · 급유 드론 재보급은 SAV가 늘어난 최대치로 채운다. HUD 기총 탄 수(사격 시간 × 발사 속도)도 그대로 따라 늘어난다.

### 6-345. 출력 · 기동성 적용 단계 — 산 강화는 그대로, 기체에 넣는 단계만 고르기
- **사용자 결정(2026-11-21)**: 기동성 강화가 너무 높아 조종이 어려운 사람을 위해, 상점 설명 칸에서 한 단계씩 고른다. 일단 출력 · 기동성만.
- **저장**: PlayerData `aco_set_mobility` · `aco_set_engine`(int — -1 = 최대(구매 따라감), 0~ = 고정). 보유 단계에 닿으면 -1로 저장(새로 산 단계도 따라간다). 보유보다 큰 값은 보유까지만.
- **적용**: 탑승할 때(`ACO_VehicleUpgrades.Apply`) 출력 = 추력 배수, 기동성 = 롤 · 피치 · 요 · 양력 · 고받음각 · G 리미터를 모두 적용 단계 기준으로. 조종사 레벨 · 칭호 · 상점 단계 표시 · 가격은 보유 단계 그대로. 바꾸면 다음 탑승부터(자유 비행에서 남겨 둔 사양도 탑승 때 다시 계산).
- **UI**: 기체 탭에서 출력 · 기동성을 고르고 한 단계 이상 샀으면 구매 버튼 왼쪽에 `−` `+` `최대`. 설명 칸에 `적용 단계: 최대(구매 따라감) +30%` 또는 노랑 `적용 단계 Lv 7/10 +21%`, 줄의 효과 칸도 낮췄으면 적용 값(노랑). 출격 카운트다운 · 미션 시작 중 잠금.
- 보상 · 점수 · S랭크와 무관. 다른 사람 화면 동기화 없음(세기 값은 조종사 화면에서만 쓴다).

### 6-369. 프레스티지 ★1 · 듀얼 레일건 RGP-D (`ACO_Prestige`, `ACO_PlayerProgress.DoPrestige`, `ACO_SpecialWeaponCatalog.ApplyRGPD`, `ACO_PrefabBuilder.InstallRgpdPods` — ACO_RgpdModel.cs)
- **결정(2026-11-26 사용자)**: 공개 10일 만에 만렙이 많아 "프레스티지 등급" → 스킨 대신 "전용 특수무장(듀얼 레일건 같은)" → "크레딧 초기화는 안 할 거야" · "딱히 안 막아도" → "일단 1단계 보상만" → "동시가 아니라 슬롯 두 개 · 나머지 성능은 같고 탄약 1.5배 · 양쪽 레일건 포드 + 바깥쪽 작은 파일런에 축전기 포드" → "빛줄기는 동일하게 청백색" → "실수로 안 누르게 예/아니오 창이랑 경고 문구" → "ㄱㄱ".
- **조건**: 강화 31항목이 모두 10단계(`CountMaxedUpgrades == CountUpgradeSlots`), 미션 · 출격 카운트다운 중이 아님(`GameFlow.IsLoadoutLocked` · `Progress.IsInMission` = 미션 관리자 RUNNING — `_inMission`은 미션이 끝나도 안 꺼지는 표시라 쓰지 않는다), 조종석에 앉아 있지 않음(`IsPiloting` — 강화 값은 탑승 때 기체에 들어간다). 분야 칭호(강화 합으로 판정)는 프레스티지 1 이상이면 딴 것으로 친다(`ACO_PilotRecord.RoleProgress` — 0단계로 돌아가도 칭호가 풀리지 않게). 아니면 버튼이 어둡다.
- **하는 일**: 강화 31항목을 0단계로, 기동성 · 엔진 적용 단계 설정을 최대(-1, 구매를 따라감)로(사용자 "프레스티지할 때 최대로 따라가게"), 프레스티지 +1(PlayerData `aco_prestige`, int — 고정 ID). **크레딧 · 산 무장 · 도장 · 칭호 · 레벨 경험치는 그대로**(아무것도 막지 않는다). 로컬 — 새 동기화 없음, 다른 사람은 내 PlayerData를 읽는다.
- **UI**: 격납고 LOADOUT 머리줄, 크레딧 칸 왼쪽 작은 버튼(460 × 110) "★n  강화 단계 합/최대 합"(예: ★0 248/310 — 사용자 "현재레벨/최대레벨로 해서 작게", 판 13). 다 차면 금색으로 켜진다. 브리핑 격납고에도(같은 프리팹). 누르면 패널 전체를 어둡게 덮는 확인 창 — 빨간 경고(31항목이 0단계로 · 되돌릴 수 없음), 남는 것, 이번 보상(★1 = RGP-D, 그 뒤 = 이름표 ★n). [아니오] / [예](글자 흰색)는 3초 동안 잠겨 3 · 2 · 1, 20초 아무것도 안 누르거나 미션 · 카운트다운이 시작되면 창이 닫힌다. 어두운 판이 뒤 버튼을 막는다.
- **표시**: 이름표 레벨 앞에 금색 "★n"(`ACO_PilotTag`, `GetPlayerPrestige`). 조종사 기록판 맨 위 LEVEL 칸 = "★n  지금 레벨"(사용자 "누적값 말고 일반값", `ACO_PilotRecord` — 레벨 칭호 진행은 누적 레벨로 따로 계산된다). 칭호용 STAT_LEVEL = 레벨 + 프레스티지 × 최고 레벨(누적 레벨 칭호가 계속 오른다).
- **★1 보상 RGP-D**(Id `RGPD`, 정의 `SpecialWeapons/ACO_Special_RGPD.prefab`, 순서 205, OTHER 탭): `PrestigeRequired = 1` — 가격 0 · **구매 불가**(누르면 "프레스티지 무장 — 격납고 [프레스티지]로 열립니다"), 가격 칸 "★1 필요". 프레스티지 1 이상이면 산 것처럼 열린다(`ACO_Loadout.SpecialPrestige[]` — 카탈로그 Bake가 채움). 조종사 기록 무장 수 집계에서 빠진다(못 사는 무장).
  - 성능: RGP와 같다(탄속 · 위력 · 락 · 청백색 빛줄기 · 발사 무전 Spear) — **슬롯 2개(왼 · 오른 레일 번갈아), 탄약 10 → 15(1.5배)**. 동시 발사 아님.
  - 외형: WeaponVis/RGPD — 안쪽 큰 파일런(pyronout.L/R)에 레일건 포드 2, 바깥쪽 작은 파일런(pyron.short.L/R)에 축전기 포드 2(포드 FBX는 큰 파일런 기준이라 그대로 달면 8cm 뜨고 0.6m 앞으로 나간다 → `FitUnderPylon`이 포드 윗면 걸이를 파일런 바닥 가운데에 맞추고 RGP처럼 2.8cm 겹친다 — 포드가 파일런보다 길어 뒤로 0.47m 나온다). `LaunchPoints` [L, R] — 각 포구, `ACO_DFUNC_Missile.LaunchFlashes[]`(슬롯별 포구 불꽃 — 없으면 예전 `LaunchFlash` 하나). 도장 설치(`ACO_PaintInstaller`)가 새 파일런도 칠한다.
  - Setup Check: RGP-D 포드가 없으면 [고치기](`InstallRgpdPods`).
  - 격납고 미리보기(2026-11-26 사용자 "미리보기 기체 듀얼 레일건 없던데"): 미리보기 기체는 씬 복사본이라 `InstallRgpdPods`가 닿지 않았고, 손으로 맞추던 `ACO_Hangar.PreviewVisuals`가 RGP-D(20번)가 TLP 앞에 끼면서 한 칸 밀려 RGP-D 칸 = TLP 포드, TLP 칸 = 없음이었다. 씬의 `PreviewRoot/FA-18F(preview)/WeaponVis/RGPD`를 한 번 만들었다(미리보기 RGP 묶음 복사 — Animator · 장착 소리 · 파일런 콜라이더 그대로, 파일런 넷은 실기체 RGPD 묶음과 같은 구성, 바깥 작은 파일런 메시 · 자리 · 포드 재질은 미리보기 기체 것, 포구 · 섬광 · 발사음 뺌). 카탈로그 Bake(`AddToLoadout` → `AlignPreviewVisuals`)가 이제 미리보기 목록을 무장 목록과 같이 정렬하고, 칸마다 WeaponVis 아래 이름(앞뒤 공백 무시)이 ID인 묶음을 넣는다(별칭 RKT = Rocket). 없으면 원래 칸, 그 칸이 다른 무장 묶음이면 비우고 경고.
  - 네트워크 호출 막기(2026-11-26 업로드 전 점검, 사용자 승인): 매개변수 없는 public 버튼 함수는 개조 클라이언트가 SendCustomNetworkEvent로 모든 사람에게 부를 수 있다. 돈을 쓰거나 되돌릴 수 없는 버튼 — 보급 상자 `ACO_SupplyCrate.Draw`, 프레스티지 `ACO_Prestige.Open` · `Yes`, 도장 `ACO_PaintPicker.Equip` — 맨 앞에 `if (NetworkCalling.InNetworkCall) return;`(UI 버튼 · SendCustomEvent는 로컬이라 그대로 동작, ClientSim 확인). 거의 동시에 두 명이 뽑을 때 일부 화면 연출이 다를 수 있는 것(겉보기만 — 결제 · 저장은 로컬)은 사용자 결정으로 그대로 둔다.
  - HUD · MFD 탄종 글자 "RGP-D"(`ACO_DFUNC_SpecialEditor.LabelText` — ID에 하이픈을 못 넣어서), 장전바는 슬롯 2칸(HUD `ACO_MissileSlotBars_Module_RGPD`). 카탈로그 설치(`InstallModule`)가 새 모듈의 HUD · MFD 글자 칸을 비워 두던 것을 고쳐 이제 설치 때 만든다. Setup Check: 글자가 빠진 모듈이 있으면 [고치기](`BuildMissingLabels`). (2026-11-27 사용자 "mfd 특수무장에 n/a": MFD 원본 글자가 "SP.W(공백)(줄바꿈)N/A" 두 줄이라 복제할 때 " - N/A"만 지우던 코드에 안 걸려 22종 모두 "이름 / N/A"로 보였다 — 줄바꿈 뒤 N/A도 지워 MSL 글자처럼 이름 + 빈 둘째 줄, 남은 N/A 글자도 Setup Check가 찾아 다시 만든다(기체 4대 × 22 = 88칸 고침).) 격납고 설명 `wpn.RGPD`(3개 언어).
- **뒤 보상**: ★2 = 6-381 MSMC(처음 구상한 ★3 MMP-X를 대신), ★3 = 6-469 TLP-D(2026-12-09), ★4 = 6-471 AEWS(2026-12-10 — 사용자 "4로 당기자"). 건포드 GPOD는 2026-12-10 사용자 "3만 CR로 구매"로 상점 무장이 됐다.

## 로드아웃 패널·상점

### 6-62. 로드아웃 패널 — 보유 크레딧 · 구획 카드 · 아이콘

- **보유 크레딧**: 위쪽 금색 테두리 판에 동전 아이콘 + 큰 금색 숫자(`ACO_Shop.CreditsText`), 그 아래 지난 미션 보상(`LastRewardText` — 비면 예전처럼 둘째 줄).
- **구획**: 특수무장·강화·출격을 옅은 카드로 나누고, 제목 띠에 아이콘을 붙였다. 아이콘 hangar(제목), tab_missile(특수무장), upgrade(강화), roster(명단), ready·launch(버튼), credits(구매 버튼), 무장 분류는 `ACO_Loadout.PageIcon`이 분류에 맞게 바꾼다.
- 새 아이콘은 `Tools/aco_icons.py`. 프리팹 생성 창에서 격납고를 다시 만들어야 반영된다(`CreateHangarPrefab`).

### 6-96. 격납고 OTHER 탭

- **탭**: 강화 탭에 OTHER를 더해 GUN DAMAGE를 AIRFRAME에서 옮겼다. 탭은 AIRFRAME, MISSILE, SP. AAM, SP. AGM, SP. BOMB, OTHER, ITEMS 순이다. **바뀜(6-142)**: 안정성을 빼 AIRFRAME에 자리가 나서 GUN DAMAGE를 AIRFRAME(6번째 줄)으로 되돌리고, OTHER 자리는 SUPPORT 탭(지원 호출권 구매, `ACO_Shop.TAB_SUPPORT` = `CAT_SUPPORT` 5, 강화 항목 0개)이 됐다.
- **ITEMS**: 소모품 탭의 화면 이름을 SUPPLY에서 바꿨다. 구매한 항목은 EQUIPPED로 표시한다. 코드 상수 `TAB_SUPPLY`는 그대로다.
- **탭 설명**: 탭 아래에 설명 한 줄(`ACO_Shop.TabInfoText`)을 둔다. 강화 탭은 내용을, ITEMS는 한 미션용임을 알린다. 글자는 `ACO_Shop._tabInfo`에 있고, 자리를 내려고 줄 간격을 110에서 100으로 줄였다.
- **저장**: 항목 번호 `UP_GUN` 5와 저장 ID `gun_damage`는 그대로다. `_categoryStarts`, `_categoryLengths`가 탭을 나누므로 강화 레벨과 효과는 바뀌지 않는다.
- **이름**: 탭 이름은 씬 값이 아니라 코드에 둔다. 씬에 옛 5칸 값이 남아 있어도 영향이 없다.

### 6-151. 격납고 새 배치 — 머리줄 하나 · 상세 칸 · JOIN · 문구 다듬기
- **배치**(`CreateHangarPrefab`, 프리팹 판 `ACO_Hangar` 6): 제목 HANGAR는 왼쪽 위, 보유 크레딧은 오른쪽 위 판 하나(지난 미션 보상 줄은 뺐다 — `LastRewardText`가 없으면 쓰지 않는다). 생긴 높이(약 240)만큼 두 카드를 위로 늘렸다(위 700 ~ 아래 -680).
  - 왼쪽 특수무장: 제목 줄(SPECIAL WEAPON: 이름 + 잠김·가격·안내만) → 분류 넘김 → 목록 5줄 → **무장 상세 칸**(`ACO_Loadout.DetailText` — 부제 굵게 / 설명 / 기본 수치) → BUY → SUPPORT 줄.
  - 오른쪽 강화: 탭 → 탭 안내 → 줄 7개(크기 그대로) → **상세 칸**(`ACO_Shop.DetailText`) → 구매 버튼 → 메시지.
  - 아래 출격 줄: 명단 글자 + **JOIN/LEAVE**(`ACTION_TOGGLE_JOIN` — 콘솔에 가지 않아도 명단에 들어간다) + READY + LAUNCH.
- **상세 칸**(줄을 고르면, 안 고르면 `SELECT AN ITEM TO SEE DETAILS`): 강화 = 이름 + `LV n/10` / 설명 / `NOW +30% > NEXT +40%`(정확한 수치, 최대면 `MAX LEVEL`), 장비(소모품 — 탭 이름 ITEMS → **EQUIPMENT**) = 이름 / 설명 / 정확한 효과(+ 장착함), 호출권 = 이름 / 설명 / **주의사항**(노랑 — 벙커버스터는 부를 때 찍은 자리에 늦게 떨어진다, 급유는 곧고 수평하게 일정한 속도로, 가디언은 나만 지키고 잠시 뒤 떠난다 — 수치·장수 없음). 크레딧이 모자라면 `NEED n MORE CR`(빨강). 장비·호출권 줄에는 이름과 가격(×장수)만.
  - 무장 상세 칸은 부제 + 설명만(정확한 수치는 쓰지 않는다 — 추상적으로).
  - 문장은 틀(`Detail*`, `CallStatTemplates` — `{NOW}` `{CR}` 같은 자리)로 끼운다(언어 전환 대비). 글자 칸은 자동 크기(34 → 22).
- **문구 새로**(브리핑식 — 무장·호출권은 수치 없이, 강화·장비는 정확한 수치): 특수무장 20종 설명(부제 + 한두 문장 — `ACO_SpecialWeaponCatalog.Descriptions`, Setup Check `hangar-texts-1`이 정의 프리팹을 고친다), 강화 30·소모품 4·호출권 3 설명(`ACO_Shop.*Descriptions`), 탭 안내 7줄.
  - 설명은 무장 성격을 지금 수치에 맞게 쓴다(2026-11-12, Setup Check `hangar-texts-2` — 번역 표 `wpn.*` 한 · 영 · 일 같이): 4AAM 락온 거리는 일반보다 길다, UGB 폭탄 중 폭발이 가장 넓다(연속 투하는 쓰지 않는다), LGB 무유도보다 좁지만 강하다, LGR 위력은 로켓과 같다, SASM 근접 신관이 넓어 스쳐도 피해, CCAA 플레어 무시 · 좁고 느린 락온 · 큰 선회(빠르다 · 강하다는 뺐다), HPAA 대형 탄두로 피해가 크다(폭발 범위는 덤). 수치를 바꾸면 이 문구도 같이 본다.
- 설치: 프리팹 판 `ACO_Hangar` 6 다시 만들기 → Setup Check `hangar-texts-1` → Bake.

### 6-180. 로드아웃 패널 지원 구획 — 제목 줄 + 테두리 칸 + 비었을 때 안내
- 예전 지원 줄(BUY 밑 `< SUPPORT NONE >` 한 줄, 글자 36)은 제목도 테두리도 없어 눈에 안 띄었고, "없음"이 호출권이 없는 건지 안 고른 건지 알 수 없었다.
- **배치**(`CreateHangarPrefab`, 프리팹 판 `ACO_Hangar` 9 — 격납고 · 브리핑실 사본 같이): 무장 상세 칸 290 → 200(가운데 -265), BUY -540 → -425. 그 아래 특수무장과 같은 제목 띠 `지원`(`load.hdr.support`, 아이콘 = 강화 지원 탭의 `operation`, 띠 높이 76) + 테두리 칸(`SupportFrame` — 칸보다 6 큰 판이 테두리, `SupportBox`): `[<]  아이콘(84)  이름(금색) / 남은 n회  [>]`. 화살표는 무장 분류 넘김처럼 140 × 84, 항목 줄 모양(왼쪽 선).
- **표시**(`ACO_Loadout.RefreshSupport`):
  - 골랐으면 `SupportText` 두 줄 — 이름(금색) / `남은 {0}회`(`load.support.left`), 0회면 빨강 `남은 호출권 없음 — 지원 탭에서 구매`(`load.support.out`).
  - 안 골랐는데 호출권이 있으면 칸 가운데 `SupportHint` 노랑 `호출권 {0}개 보유 — 화살표로 고르세요`(`load.support.pick` — "< >"는 TMP 서식 기호로 읽힐 수 있어 "화살표"로) + 테두리가 금색 ↔ 초록으로 천천히 깜빡인다(`SupportPulseSpeed` 3 rad/s, Update).
  - 호출권이 없으면 흐리게 `호출권 없음 · 오른쪽 지원 탭에서 구매`(`load.support.empty`), 테두리 어둡게. 탭 이름은 언어마다 그 언어의 탭 이름(한국어 지원 · 일본어 支援 · 영어 SUPPORT).
  - 예전 패널(안내 칸이 없는 판)이면 안내를 `SupportText`에 쓴다.

### 6-353. 격납고 무장 상세 수치 (`ACO_Loadout.Stat*`, `ACO_SpecialWeaponCatalog.SyncLoadoutStats`)
- **사용자 요청(2026-11-22)**: 밸런스 조정(6-349 ~ 6-351)으로 무장마다 역할이 나뉜 것을 게임 안에서 보이게 — "무장 상세도 보여 주는 것도 나쁘지 않을 것 같다".
- **표시**: 격납고 · 브리핑실 무장 상세 칸(부제 · 설명) 아래에 두 줄, 하늘색 작은 글자. 내 강화가 반영된 값이고 강화로 오른 값은 금색. 잠긴 무장은 기본 값.
  - 1줄: 피해(다중 락온이면 ×발수) · 범위(공대지 · 폭탄) · 탄수 · 재장전(초).
  - 2줄: 락온 거리(km) 또는 무유도 최대 거리(약 km — 폭탄: 물려받는 속도 상한 ÷ 저항, 수명 안 · 로켓: 최고 속력 × 수명) · 유도/무유도/유도(락온 없이도 발사) · (공대공) 선회 °/s.
  - 3줄: 탄 최고 속도(m/s) · 가속도(m/s²) — 미사일은 모듈 값(초기 속도가 더 크면 그것 — RGP), 로켓은 모듈 · 탄 중 큰 최고 속도, 폭탄은 '투하 속도 최대'(물려받는 속도 상한 510 — 6-349, 가속도 없음). 강화로 바뀌지 않는다.
  - 4줄: CIWS(유도 미사일 = 요격됨 — 적 CIWS는 적 항공기 · 지상을 노린 미사일을 막으므로 공대공도, LASM = 함선 상대 요격 안 됨, 폭탄 · 로켓 = 요격 안 됨) · 기만체(유도 미사일 = 플레어 · 연막에 속음, IgnoreCountermeasures(CCAA · RGP) = 무시, 폭탄 · 로켓 · 유도 폭탄/로켓(LGB · LGR) = 영향 없음). 2줄에 있던 CIWS는 이 줄로 옮겼다.
  - 추천 표적 줄은 만들었다가 뺐다(사용자: "추천 타겟은 빼자").
  - ECM(재밍 포드)은 한 줄: 재밍 범위(레이더 허브 `EcmRange`, 5km) · 가동(`EcmDuration`, 20초) · 재충전(`SlotReloadTime`, 20초) — 강화 없음.
- **Bake**(`SyncLoadouts` → `SyncLoadoutStats`): 무장 정의 모듈(피해 · 범위 · 탄수 · 재장전 · 락온 거리 · 선회 · 다중 락온 · 강화 계열)과 탄 프리팹(ACO_Ordnance면 폭탄/로켓)을 읽어 격납고 배열(SpecialIds 순서)에 넣는다. 무장 수치를 바꾸면 Bake만 다시.
- **강화 배수**: `ACO_PlayerProgress.GetFamilyFactor`(피해 · 탄수 · 폭발 반경 · 락온 거리 · 선회 · 재장전 — 재장전은 나눈다). 소모품 탄약 증량은 넣지 않는다.
- 글자: 번역 키 `load.st.*`(형식 문장).

### 6-472. 전자 지원 포드 ESM — 상점 15,000 CR (`ACO_SpecialWeaponCatalog.ApplyESM`, `ACO_DFUNC_Missile.EsmMode`, `ACO_RadarContacts.SupportKind` · `LocalSupportKind`, `ACO_PrefabBuilder.InstallEsmPods` — ACO_EsmModel.cs)
- **결정(2026-12-10 사용자)**: "AEWS에서 ECM 효과를 뺀 ESM도 만들자 외형은 ecm이랑 똑같이 표기는 ESM SUPPORT ecm과 같은 가격" → 설계 → "표시는 똑같이 하늘색으로 하자 나머지는 설계대로".
- **동작**: AEWS(6-471)에서 재밍만 뺐다 — 모듈은 `EcmMode` · `AewsMode` · `EsmMode`. 켜기 · 20초 켜짐 · 20초 재충전 · 반경 5km · 잔탄 칸 `ON 12` / `+8` / `RDY`는 ECM과 같다. 허브 `IsJammed`가 `EsmMode` 포드를 건너뛰어 적 방해(적 미사일 표적 잃음 · NPC 락온 해제 · 대공포 흔들림 · CIWS 요격 지연)가 하나도 없다. 아군 지원은 AEWS와 같다 — 적 ECM 중화, 쏠 때 유도 ×1.5 · 시커 ×1.15, 안에 있는 동안 장전 충전 2배(ECM · AEWS · ESM 자신의 재충전과 GPOD 제외).
- **표시**: 허브가 `LocalSupportKind`(비트 1 = AEWS, 비트 2 = ESM)를 잰다. HUD 글자 — AEWS 구역 안이면 `AEWS SUPPORT`, ECM 구역과 ESM 구역 둘 다 안이면 `ECM + ESM SUPPORT`(HUD 글꼴 Electronic Highway Sign에 가운뎃점 `·`이 없어 빈 네모가 나와 `+` — 2026-12-10 디버깅), ESM만이면 `ESM SUPPORT`, ECM만이면 `ECM SUPPORT`. 소리 — ESM 구역 안에서도 ECM과 같은 루프 소리(2026-12-10 사용자 "esm도 소리효과 넣자" — 허브가 재밍 구역 또는 ESM 구역이면 `EcmSound`를 튼다). HUD 레이더 · 조종석 지도 원은 AEWS와 같은 하늘색(`AewsMode`라 `AewsColor`).
- **겹침**: 지원 구역은 몇 개가 겹쳐도 한 번. ECM + ESM이 함께 켜지면 AEWS와 같은 결과.
- **외형**: ECM과 똑같다 — 기체 프리팹의 ECM 외형 묶음(WeaponVis/ECM — AN/ALQ-99 포드 넷: 안쪽 짧은 파일런 + 바깥 파일런)을 그대로 복사해 WeaponVis/ESM. F-14는 ECM처럼 글러브, F-35B는 내장(`BuiltInGroups`에 ESM). 발광 띠 없음. 격납고 미리보기 기체도 미리보기 ECM 묶음 복사.
- **경우**: 격추 · 하차 · 장착 해제 · 늦게 들어온 사람 · NPC 윙맨 · 후방석 무장은 AEWS와 같다.
- **상점**: 정의 `SpecialWeapons/ACO_Special_ESM.prefab`, 순서 181, OTHER 탭, 15,000 CR(ECM과 같음), 아이콘 ECM, 격납고 설명 `wpn.ESM`, 수치 줄은 재밍 범위 대신 "지원 범위 5 km"(`STAT_F_ESM` 8192 — `load.st.esm.range`) · 가동 · 재충전.
- **설치 순서**: AddMissingExamples → Install → Setup Check ESM [고치기] → F-35B · F-14 다시 설치 → 번역 → Bake.

**수정 기록** — 아래는 버그 고침 · 값 조정 · 정리 기록이다.

### 6-162. 격납고 패널 → 로드아웃 패널 (화면 이름만)
- 왜: "격납고"가 무장·강화 패널(브리핑실 오른쪽 벽 사본 포함)과 데칼·콜사인이 있는 진짜 격납고 방을 함께 가리켜, 처음 온 사람이 "격납고에서 무장을 고르라"를 듣고 방으로 찾아갔다.
- 바꾼 것(보이는 글자만): 패널 제목 HANGAR → **LOADOUT**(`ACO_Hangar` 판 번호 7 — 브리핑실 사본과 격납고 방 패널이 함께), 콘솔 안내 `...ON THE LOADOUT PANEL (RIGHT WALL)...`, 지원 칸 HUD `NONE - PICK IN LOADOUT`, 튜토리얼 "로드아웃 패널"(2·3·4페이지). 방 이름 "격납고"(5페이지 사진, 복도 문 TO HANGAR)는 그대로.
- 그대로 둔 것: 코드·프리팹·오브젝트 이름(`ACO_Hangar`, `ACO_HangarButton` 등), 저장 키, 설계 문서의 기존 "격납고 패널" 표현(같은 것을 가리킨다).

### 6-172. 로드아웃 패널 특수무장 순서 통일 · 데칼 건 홀로그램 화살표
- **특수무장 순서**: 격납고(`ACO_Hangar`)와 브리핑실(`ACO_Hangar_Briefing`) 로드아웃 패널의 특수무장 목록 순서가 달랐다 — 카탈로그 동기화(`ACO_SpecialWeaponCatalog.AddToLoadout`)가 패널마다 없는 ID를 끝에 따로 붙였기 때문.
  - 이제 동기화가 모든 패널 목록(ID · 이름 · 설명 · 가격 · 아이콘 · 분류)을 정의 순서(`SortOrder`)로 정렬한다(정의에 없는 ID는 끝에 원래 순서로).
  - 정의 순서는 격납고 패널 기준: 4AAM 10, UGB 20, RKT 30, 4AGM 40, LAGM 50, LAAM 60, SASM 70, QAAM 80, HVAA 90, HPAA 100, LGB 110, LGR 120, LASM 130, FLAK 140, CCAA 150, ADAM 160, SCM 170, ECM 180, MMP 190, RGP 200(정의 프리팹 · 예시 코드 둘 다).
  - 해금 · 선택은 ID로 저장하므로 기록은 그대로. 기체 다이얼의 기존 모듈 순서는 바뀌지 않는다(새 모듈만 이 순서로 붙는다).
  - 무장 미리보기 모형(`PreviewVisuals`)은 격납고 패널에만 있다(브리핑실엔 모형이 없음 — 그대로).
- **데칼 건 화살표**: 내가 들고 있지 않을 때 건 위 0.22m에 튜토리얼과 같은 녹색 홀로그램 화살표(길이 0.16m, 가산 두 겹 + 링 두 개)가 아래를 가리키며 돌고 흔들리고 링이 맥박친다(`ACO_DecalGun.Marker`).
  - 화살표는 건의 자식이 아니라 스튜디오 루트 아래 — 건이 어디 어떻게 놓여도 월드 위쪽으로 곧게 선다. 8m 안에 있을 때만 움직인다.
  - 집으면 사라지고 놓으면 다시. 로컬(동기화 없음). `ACO_PrefabVersions` 데칼 스튜디오 5.

### 6-476. 장비 자동 구매 (`ACO_PlayerProgress` — `_consAuto` · `ToggleConsumableAuto` · `AutoBuyConsumables`, `ACO_Shop` — `ToggleAutoBuy` · `AutoBuyButton`, 격납고 판 22 · 2026-12-10)
- 사용자 "장비 자동구매 옵션 만들어줘" → 설계(장비마다 켜기 · 경계 표) → "진행해줘".
- **버튼**: EQUIPMENT 탭에서 줄을 고르면 구매 버튼 왼쪽(강화 탭 적용 단계 버튼 자리, 370 × 84)에 `AUTO BUY ON/OFF`(켜짐 = 파랑 `AutoOnColor`). 그 밖의 탭 · 줄을 안 골랐을 때는 숨김. `ACO_HangarButton` Action 12(`ACTION_SHOP_AUTO`) → `ACO_Shop.ToggleAutoBuy()`(네트워크 호출은 무시).
- **표시**: 자동 구매가 켜진 줄은 가격 · 장착됨 뒤에 하늘색 `AUTO`, 상세 칸 수치 줄 끝에 `AUTO-BUY ON`.
- **켜는 순간**: 이미 있으면 켜기만(다음 미션 종료부터), 없으면 바로 한 번 산다(`BuyConsumable` — 구매 버튼과 같음). ALL READY 잠금 중이면 사지 않고 "이번 미션이 끝나면 삽니다". 크레딧이 모자라면 빨간 안내 + 켠 채로 둔다.
- **자동 구매 시점**(`AutoBuyConsumables` — CONS_* 순서, 켠 것 중 없는 것, 모자라면 그 장비만 건너뜀): ① 미션 종료 — 보상 크레딧을 넣고 출격했으면 장비를 쓴 **뒤**(출격 안 한 미션은 지난번에 못 산 것만), ② 저장 불러오기 직후(`OnPlayerRestored` — 지난번 크레딧 부족 · 불러오기 전에 끝난 미션). 불러오기 전이면 하지 않는다(②가 맡는다).
- **결과 메시지**: 진행도가 마지막 결과(산 장비 · 못 산 장비 비트, 쓴 크레딧, 번호 `_autoSerial`)를 두고, 상점이 번호가 바뀐 것을 보면 메시지 줄에 `자동 구매: 장갑판, 대응탄 포드 (-2,300 CR)` / 빨강 `자동 구매 못 함: 연료탱크 (크레딧 부족)`. 상점은 가까이 있을 때만 다시 그리므로 격납고에 돌아오면 보인다.
- **저장**: 새 키 `aco_cons_auto_` + 장비 ID(`armor` · `countermeasure` · `ammo` · `fuel_tank`), int 1/0 — 로컬, 동기화 없음. 끄면 산 장비는 그대로(환불 없음). 프레스티지는 크레딧 · 설정 모두 유지.
- 번역 키: `shop.auto.on/off` · `shop.row.auto` · `shop.detail.auto` · `shop.msg.autooff/autoon/autoonlocked/autoonbought/autoonnocr/autobought/autoskipped`.
- 적용: 격납고 프리팹 판 22(`AutoBuy` 버튼) → 번역 표 적용 → Bake(버튼 효과음 · 번역) → 씬 저장.
- **확인(2026-12-10, ClientSim)**: U# 컴파일 오류 없음, 격납고 2곳(브리핑실 · 격납고) 모두 버튼 연결(Action 12 · 상점 · 효과음). 장갑판 줄에서 켬 → 바로 구매(−1,500 CR) · 메시지 · 파랑 버튼 `자동 구매 켬` · 줄 `자동` · 상세 `자동 구매 켬`. 저장의 장갑판을 0으로 두고 불러오기를 다시 부름 → 자동으로 다시 삼(−1,500, 메시지 `자동 구매: 장갑판 (-1,500 CR)`). 끄기 → `장갑판 자동 구매 끔`, 장비는 남음. 미션 종료(진행도 `GrantReward` 경로를 직접 돌림): 출격 → 장갑판 · 플레어 포드 다시 삼(−2,300, 메시지), 크레딧 1,000 → 장갑판 건너뜀(빨강) · 플레어 포드만, 출격 안 한 다음 미션 → 장갑판만(플레어 포드 남음), 잠금 중 켬 → 안 사고 안내 · 미션 종료 때 구매, 플레이 모드를 다시 시작해도 설정 유지. 실제 VRChat 미션은 미확인.

## 특수무장

> 기본 무장 계약(`ACO_DFUNC_Missile` · 특수무장 슬롯 · 폭탄 · 로켓 · CCIP · 키보드 단축키)은 [01_units 4.3](01_units.md)에 있다.

### 6-22. 특수무장 카탈로그 / 격납고 페이지 ✅ (`ACO_SpecialWeaponDef`, `ACO_SpecialWeaponCatalog`, `ACO → Special Weapons`)

- **탄종 글자 자동 생성**(특수무장 슬롯 인스펙터 아래 버튼, 또는 메뉴 `ACO → Player Vehicle → Build Special Weapon HUD-MFD Labels on Selected Vehicles`): 기체 안의 원본 글자 `SP.W`(HUD, UI Text)·`MFD_SP.W`(MFD, TextMeshPro)를 모듈마다 같은 부모에 복제(`SP.W_<ID>`, 원본 바로 뒤)하고 글자의 "SP.W"를 무장 ID로 바꿔 `ModuleHudLabels`/`ModuleMfdLabels`에 넣는다. 다시 실행하면 있는 복제본의 글자만 고친다(ID가 바뀌었으면). 복제본은 에디터에서 꺼 둔다(슬롯이 장착 모듈 것만 켠다). 원본은 기본으로 `EmptyObjects`에 넣어 무장이 없을 때만 보인다.
- **무장 정의 = 프리팹 하나**(`Assets/ACO_Addon/SpecialWeapons/ACO_Special_<ID>.prefab`): 루트 `ACO_SpecialWeaponDef`(Id·이름·설명·가격·아이콘·목록 순서) + 자식 `Module`(`ACO_DFUNC_Missile` — 표적 레이어·다중 락온·슬롯·탄수·장전·락온 거리/각도/시간·피해·속도·선회·근접 신관·범위 피해·강화 계열 등 성능 전부). `Missile`을 비우면 그 기체의 일반 미사일 모델을 쓴다(폭탄·로켓은 ACO_Bomb/ACO_Rocket). 정의는 일반 MonoBehaviour라 **씬에 두지 않는다**(셋업 검사가 알린다).
- **예제 16종**(프리팹 생성 창 → **플레이어 특수무장** — 있는 예제도 다시 만든다. 새 예제는 Bake가 알아서 만들고 설치한다, 6-42): 성능·미사일 모델 값은 F/A-18(`Assets/Pit-bool/FA-18E Main_ACO.prefab`)에 맞춘 것이다(6-39).
  - 공대공: 4AAM(4표적) 6,000 / FLAK(무유도 근접 신관 로켓, 6-39) 9,000 / LAAM(10km) 12,000 / SASM(근접 신관 45m + 범위 50m) 10,000 / QAAM(선회 360°/s) 15,000 / HVAA(1900m/s) 13,000 / CCAA(대응책 무시, 6-39) 16,000 / HPAA(피해 400, 근접 신관 20m) 14,000 / ADAM(투하 후 가장 가까운 적, 범위 120m, 6-39) 18,000.
  - 공대지: 4AGM(4표적) 9,000 / LAGM(6.5km, 범위 100m) 10,000 / LASM(대함 시스키밍, CIWS에 격추되지 않음, 6-40) 12,000.
  - 특전 무기: MMP · RGP 50,000(2026-11-12 — 일반 최상위 18,000과 떼어 놓은 장기 목표, Setup Check `premium-price-1`. 구매는 한 번뿐이라 이미 산 사람은 그대로).
  - 폭탄·로켓: UGB(CCIP, 범위 200m) 8,000 / LGB(유도 폭탄, 6-41) 11,000 / RKT 8,000 / LGR(유도 로켓, 6-41) 11,000.
  - 대지는 특수 대지 탭, 대공은 특수 대공 탭, 폭탄·로켓은 특수 폭탄 탭 강화를 받는다. 미사일 풀은 2발만 미리 만든다(모자라면 늘어난다).
- **설치**: ① 격납고(`ACO_Loadout`) 목록 — **Bake마다** 없는 ID는 목록 순서로 끝에 더하고, 이름·설명·가격·아이콘은 정의 값으로 맞춘다(바뀐 게 없으면 기록 안 함). ② 기체 모듈 — **기체 셋업**(고른 기체)과 셋업 검사 [고치기](씬 전체)가 슬롯에 같은 ID 모듈이 없으면 정의 모듈을 복제해 넣는다(있으면 건너뜀 — 기체별로 고친 값 보존. 정의를 고친 뒤 다시 반영하려면 그 기체 모듈을 지우고 기체 셋업. 같은 ID가 예전 SAV 폭탄/로켓 모듈이면 ACO 모듈로 바꾼다). 기체에 묶인 칸은 설치가 채운다: SAVControl·HUD·조준 기준·발사 키·장애물 레이어는 일반 미사일에서, 발사 지점·발사음은 유도탄이면 일반 미사일·폭탄/로켓이면 슬롯의 기존 폭탄/로켓 모듈에서, 락온음은 유도탄만, 잔탄 글자는 슬롯의 다른 모듈과 공유, HUD 슬롯 막대를 만든다. ③ Bake(표적·강화·RWR 등).
- **새 무장 만들기**: 예제 프리팹 복제(Ctrl+D) → 루트 Id(**한 번 정하면 바꾸지 않는다** — 해금 저장 키 `aco_unlock_<Id>`)·이름·설명·가격·아이콘 → 자식 Module 성능 → 셋업 검사 [고치기] 또는 기체 셋업. 아이콘은 `Textures/Icons/aco_icon_weapon_<id 소문자>.png`가 있으면 자동(정의 Icon이 우선).
- **격납고 페이지**: 왼쪽 특수무장 = 한 페이지 2줄 × 4칸 + `< PREV` / `PAGE n / m` / `NEXT >`(무장이 8개를 넘을 때만 보인다, 끝에서 넘기면 돈다). 칸의 이름·아이콘·자물쇠·색은 `ACO_Loadout`이 페이지에 맞게 바꾼다(`ButtonLabels/ButtonIcons/LockIcons`, 아이콘은 `SpecialIcons`). 칸 버튼의 Index = 페이지 안 칸 번호(`ACO_HangarButton` 4 = 페이지 넘김). 장착·불러오기 때 그 무장이 있는 페이지로 간다.

### 6-39. 특수 대공 무장 3종 — FLAK · CCAA · ADAM

- **FLAK**(무유도 근접 신관 대공 로켓, 9000): 로켓 탄체(`ACO_Rocket`, `ACO_Ordnance`)를 누르고 있는 동안 0.12초마다 연사한다(슬롯 6 / 60발 / 3초, 피해 90, 범위 20m, 900m/s). 락온이 없어 앞을 겨눠 쏜다. 탄이 지나가는 구간에서 적 항공기 락온 마커(레이어 29) 중심이 12m 안에 들면 가장 가까이 지나는 점에서 터진다. 몸체에 닿아도 터진다. 강화는 특수 대공 탭(피해·탄수·장전).
- **CCAA**(Counter-Countermeasure AAM, 16000): 플레어·채프에 속지 않고 노칭에도 표적을 놓치지 않는다(`IgnoreCountermeasures`). 대신 락온이 느리고(2.5초) 좁고(30도) 덜 돈다(70도/초). 슬롯 2 / 12발 / 12초(6-473 → 16 → 18초), 피해 200.
- **ADAM**(Area Denial Air Munition, 18000): 파일런에서 투하(0.8초 — 모기체 속도 + 중력, 엔진 꺼짐)한 뒤 점화해 느리게(최고 300m/s, 적기 최고 260m/s보다 조금 빠름) 쫓는다. 락온했으면 그 표적, 아니면 4km 안에서 가장 가까운 적을 방향과 상관없이 고른다(전방위 시커 180도). 적 항공기가 35m 안을 지나면 표적이 아니어도 터지고, 범위 피해 120m(피해 400, 가장자리 50% — 6-474: 지금 값은 150 · 400m · 가장자리 25%)로 편대를 한꺼번에 친다. 날아가는 중 표적이 격추되면 그 자리에서 가장 가까운 적으로 옮긴다. 플레어에 속아도 플레어 곁에서 터지므로 범위 안의 표적은 맞는다. 슬롯 1 / 6발 / 18초, 수명 35초.
- **예제 기본값 = F/A-18 설정**: 예제 13종의 성능·미사일 모델은 `Assets/Pit-bool/FA-18E Main_ACO.prefab`의 특수무장 모듈 값을 옮겨 적은 것이다(`ACO_SpecialWeaponCatalog` 프리셋, 4AAM·UGB·RKT는 `ACO_PlayerMissileSetup`). 유도는 모두 직접 추적(0), 미사일 모델은 4AAM = MRAAM, SASM·QAAM = SRAAM, 4AGM = AGM, LAGM = LAGM, 나머지 대공 = AAM이다. FLAK·CCAA·ADAM은 F/A-18에 없어 같은 기준(피해 200~400, 속력 900, 락온 2km·45도·1.5초)에 맞췄다. 기체에서 값을 다시 맞추면 프리셋도 고친다.

- **구현** — 무장 모듈(`ACO_DFUNC_Missile`) [특수 동작] 칸. 강화와 무관해 발사 이벤트로 보내지 않고, 받는 화면마다 자기 무장 값을 쓴다. 풀은 무장마다 따로라서 발사마다 넣어도 다른 무장에 섞이지 않는다.
  - `IgnoreCountermeasures` → `ACO_Missile`이 플레어·채프 판정과 노칭을 건너뛴다.
  - `ProximityAnyEnemy` → 미사일과 로켓 모두 '아무 적 항공기' 근접 신관. 이동 구간 가운데에 구 하나(`OverlapSphereNonAlloc`, 반경 = 신관 + 구간 절반)를 두고 레이어 29 트리거를 모은다. 그다음 마커 중심까지의 선분 최단 거리로 판정한다. 마커 부모의 `SaccTarget`이 살아 있는 적만 세고, 아군 호위 대상과 떼어 낸 슈퍼에이스 기만체는 뺀다. 미사일은 표적을 놓친 뒤에도 동작한다. 피해는 범위 피해로 준다(유도 미사일은 `MissileSplash`).
  - `AutoTargetNearest` → 락온이 없으면 가장 가까운 표적 번호를 정해 보낸다(모든 화면이 같은 표적). 표적이 격추되면 `RetargetPool`(무장의 Targets)에서 다시 고른다 — 화면마다 따로 고르지만 피해는 쏜 사람 화면만 준다.
  - `DropTime` → 콜드 런치(사출 속도 0, 기수 고정, 중력 1). `SeekerAngle` → 시커 범위 기본값(강화 SEEKER CONE이 키운다), `MissileLifetime` → 수명.
- 기존 근접 신관(락온 표적 중심까지 거리, 표적을 놓치면 꺼짐)은 그대로다. 예제 정의는 프리팹 생성 창 "플레이어 특수무장"(예제를 모두 다시 만든다) 또는 새 메뉴 `ACO → Weapons → Add Missing Special Weapon Examples`(없는 것만)로 만든다. 아이콘은 `aco_icon_weapon_flak/ccaa/adam`.

### 6-41. 유도 폭탄 LGB · 유도 로켓 LGR

- 무유도 UGB·RKT와 같은 탄체(`ACO_Bomb`, `ACO_Rocket` — `ACO_Ordnance`)와 같은 피해·연사·탄수. 차이는 셋: 지상 표적(레이어 30) 락온으로 유도된다, 장전이 느리다, 범위 피해가 좁다.
  - **LGB**(11000): 락온 5km·45도·1초, 선회 초당 10도, 장전 10초(UGB 4초), 범위 60m(UGB 200m), 표적 근접 폭발 5m. CCIP 표시는 그대로(락온 없이 떨어뜨리면 UGB처럼 자유 낙하).
    - **락온 기준 = CCIP**(`ACO_DFUNC_Missile.LockFromCcip`, 기본 켬): CCIP가 보이는 동안 락온 탐색 원의 가운데가 기수가 아니라 **눈 → CCIP 지점 방향** — 폭탄이 떨어질 자리 둘레(45°) 표적을 잡는다(내려다보며 수평 비행해도 앞쪽 먼 표적이 아니라 떨어질 곳의 표적). CCIP가 안 보이면(지상·계산 실패) 기수 방향. CCIP가 없는 무장(미사일·로켓)은 영향 없음.
  - **LGR**(11000): 락온 3km·30도·1초, 선회 초당 30도, 0.15초 연사(누르고 있으면 락온한 한 표적에 연달아), 장전 8초(RKT 3초), 범위 15m(RKT 50m), 표적 근접 폭발 4m. 락온 없이 쏘면 RKT처럼 곧게.
- **유도 방식**(`ACO_Ordnance.Steer`): 계산 간격(0.02초)마다 속도 방향을 표적 쪽으로 `GuideTurnRate`만큼 돌린다(속력은 그대로 — 로켓은 추진, 폭탄은 중력이 계속 더한다). 속도 방향과 표적 방향이 시커 범위(무장 `GetSeekerAngle`, 기본 90도)보다 벌어지거나 표적이 사라지면 유도를 끊는다. 표적 마커 중심이 이동 구간에서 근접 반경 안이면 거기서 터진다(범위 피해로 맞힌다).
- **동기화**: 발사 이벤트 `NetLaunchOrdnance`에 표적 번호·선회율·시커 범위를 더했다(7칸). 모든 화면이 같은 표적을 쫓고, 피해는 쏜 사람 화면만. 무유도 무장(UGB·RKT·FLAK)은 락온이 없어 표적 없음으로 보낸다(그대로 무유도).
- 폭탄·로켓이라 CIWS 요격 대상이 아니다(6-40 — 유도 미사일만). 강화는 특수 폭탄 탭(피해·탄수·폭발 반경·장전).

### 6-55. SCM (Stand-off Cluster Missile) — 클러스터 미사일

- **역할**: 넓은 지역 제압. 호송대·기지·상륙 지점처럼 모인 표적용. 단일 표적엔 LAGM이 낫다. 격납고 가격 14000, 정렬 58(LASM 다음), 강화는 특수 대지 탭.
- **성능**(`ApplySCM`): 락온 6km·30도·2초, 표적 1개, 슬롯 2 / 16발(미사일 — 자탄은 발마다 16개) / 14초, 느리다(최고 550m/s, 선회 60, 수명 30초), 시커 180도(올라가는 동안 표적을 놓치지 않게). 자탄마다 피해 110(6-422 — 기체 프리팹은 80이었다) / 범위 30m(가장자리 40%) — 무장 `Damage`·`SplashRadius`라 강화가 자탄마다 적용된다.
- **비행**: 탄체 `ACO_Missile_SCM`(빌더가 LAGM 프리팹을 복사해 만든다 — `ACO_PrefabBuilder.BuildScmMissile`, 프리팹이 없으면 카탈로그가 만든다). 톱어택 — 표적 위 700m를 향해 올라가다 내려다보는 각이 55도가 되면 내리꽂는다.
- **산개**(`ACO_Dispenser`, 미사일 프리팹 자식, 동기화 없음): 살아 있는 표적까지 `BurstDistance`(420m) 안이면 탄체가 터지고(`_dispensed` — 공중에서는 범위 피해·범위 표시 없음) 표적 쪽으로 반각 `ConeAngle`(12도) 원뿔에 자탄 `Count`(16, 최대 32)발을 뿌린다. 자탄은 오브젝트가 아니라 파티클(`Bomblets`, 곧게 `BombletSpeed` 260m/s). 떨어지는 자리는 원뿔 안 황금각 나선 방향으로 지면까지 레이캐스트(모든 화면이 같다, 바다는 트리거라 트리거도 맞힌다, `MaxReach` 1.5km 안에 안 닿으면 그 자탄은 없다) — 내리꽂는 각도 덕에 지면에 약 220 × 180m 타원으로 깔린다.
- **착탄**: 닿는 시각(거리 / 탄속)마다 폭발 파티클(`Blasts`)을 그 자리로 옮겨 방출, `SoundEvery`(3)발마다 폭발음(소스 3개를 돌려 쓴다), `ACO_Missile.SubmunitionHit`으로 범위 피해 — 쏜 사람 화면에서만(폭탄·로켓과 같다). 프레임마다 그때 닿은 자탄만 처리해 판정이 한 프레임에 몰리지 않는다. 한 표적이 자탄 여러 발을 맞을 수 있다.
- **풀 회수**: 자탄이 다 떨어지고 파티클이 사라질 때까지(`Dispenser.GetDuration`) 탄체를 켜 둔다(자식이라 먼저 끄면 같이 사라진다).
- **예외**: 표적이 먼저 죽거나 플레어·시커 이탈로 놓치면 직진하다가, 앞쪽 땅이나 바다가 `BurstDistance`(420m) 안에 들어올 때 비행 방향으로 뿌린다(`HasGroundAhead`). 수명이 다할 때까지 땅을 만나지 않으면 공중에서 터지고 자탄은 없다. CIWS 요격에 걸리면 뿌리기 전에 터진다.
- **값을 바꿀 때**: `BombletSpeed`는 자탄 파티클 시작 속도와 같아야 폭발 시각이 맞다 — 다르게 하려면 프리팹의 Bomblets 파티클도 고친다. 탄체 값(Dispenser·TopAttack)은 프리팹 `ACO_Missile_SCM`, 무장 값은 `ACO_Special_SCM`.

### 6-73. 발사 후 락 유지

- `ACO_Missile.LockHoldTime`(프리팹 옵션)·`ACO_DFUNC_Missile.LockHoldTime`(무장 옵션, 0보다 크면 프리팹 값을 덮어쓴다): 발사 후 이 시간 동안 시커 판정(`IsSeekerDefeated`)을 건너뛴다 — 시커 범위 초과·노칭으로 표적을 놓치지 않는다. 기본 0.
- 플레어·채프는 막지 않는다(`IgnoreCountermeasures`가 따로 있다). 표적이 격추되거나 사라지면 그대로 끝난다. 시간이 끝나면 일반 시커로 돌아가, 그때 범위 밖이면 놓친다.
- 무장 값은 강화로 바뀌지 않아 이벤트로 보내지 않고 받는 쪽 무장 값을 쓴다. 유도 폭탄·로켓(`ACO_Ordnance`)에는 적용되지 않는다.

### 6-81. 플레이어 ECM(전자전 포드)

- **장착**: 특수무장 `ECM`(가격 15000, 격납고 기타 분류). `ACO_DFUNC_Missile.EcmMode`로 만들어 슬롯·다이얼·격납고·HUD를 무장과 같이 쓴다. 해금 키는 ID `ECM`로 고정한다.
- **동작**: 트리거로 켜면 20초 재밍(6-281 — 예전 10초), 끝나면 20초 재충전. 반경 5km(`ACO_RadarContacts.EcmRange`). 비행 HUD 잔탄 칸에 `ON 12` / `+8` / `RDY`.
- **효과**(적만, 켠 사람 주변): 적 미사일은 구역 안에 1초 머물면 표적을 놓친다. NPC 락온은 구역 안 표적에 쌓이지 않고 풀린다. 적 대공포는 조준 흔들림 3배, CIWS 요격 시간 1.5배. 적기 기총은 방해하지 않는다. 플레이어 미사일과 아군 함선·헬기는 영향이 없다.
- **판정**: 미사일 차단은 쓸모없는 계산이 없게 한 번 끊고 끝낸다(유도 약화보다 가볍다). 켜는 이벤트를 모두에게 보내고 끝은 서버 시각으로 계산한다. 켠 ECM이 없으면 `IsJammed`가 바로 false, 있으면 미사일·런처·포대가 0.25초마다 거리만 잰다.
- **표시**: 켜진 ECM의 구역을 HUD 레이더와 조종석 지도에 초록 테두리 원으로 그린다(화면 밖 호는 뺀다). 내 기체가 구역 안이면 비행 HUD에 `ECM SUPPORT`, 소리 `ACO_Ecm_Loop`(레일건 충전 같은 전자음 + 약한 지직거림, `Tools/aco_make_sfx.py`)가 나온다. 소리는 Bake가 `ACO_RadarContacts` 자식 `EcmSound`로 만든다.

### 6-124. MMP(마이크로미사일 포드) 특수무장

- **무장**(`ACO_Special_MMP`, `ApplyMMP`): 공중·지상 표적(레이어 29·30)을 8개까지 락온(0.8초씩, 3.5km·40도). 쏘면 장전된 16발이 `SalvoInterval` 0.07초 간격으로 락온한 표적들에 차례로 나뉘어 나간다(`OneMissilePerTarget` 끔 — 8개면 2발씩, 1개면 16발). 한 발은 피해 60, 범위 8m, 근접 3m, 속력 500, 선회 120(정의 · 기체 프리팹 값 — 카탈로그가 800 · 140 · 8m로 남아 있던 것을 2026-12-03 사용자 "프리펩기준으로"에 따라 맞춤). 16슬롯 / 64발 / 15초. 락온 없이는 쏘지 않는다. 강화를 받지 않고(`UpgradeFamily` None — 16발이 모두 강화되면 너무 세다) 격납고 분류는 OTHER(`mmp-other-1`).
- **사출**: `DropTime` 0.8초 동안 엔진 없이 떨어진다(처음 0.35초 — 아래 바뀜). 모기체 속도 벡터에 발사 지점 기준 `EjectDirection` × `EjectSpeed` 14m/s를 더하고(`ACO_Missile.ColdLaunchKick` · `LaunchInheritVelocity`), 떨어지는 동안 `DropTurnRate` 200도/초로 표적 쪽으로 기수를 돌린 뒤 점화한다. 새 칸은 모두 기본 0(다른 무장은 그대로). 모기체 속도는 속도 벡터 그대로 이어받는다 — 2026-12-01 검토: 속력만 넘겨 미사일 기수(셀 축) 방향으로 들어가, 셀 축을 아래로 돌린 뒤 날면서 쏘면 사출 중 아래로 곤두박질쳤다(250m/s면 0.8초에 약 200m).
  - **바뀜(2026-12-01 사용자 "SAV DFUNC_AAM 기준 — 런치포인트 z+ 방향으로 회전된 채 나가야")**: 처음 만들 때 셀 발사 지점의 앞(z+)을 포드 기수로 두고 아래 방향은 `EjectDirection`에만 넣어, 탄이 정면을 본 채 아래로 떨어졌다(VLS · SAV AAM · MSMC는 발사 지점 z+ = 셀 축 = 탄 기수). 이제 셀 발사 지점 z+ = 셀 축(정면에서 아래로 73° — 예전 사출 방향과 같은 방향, `ACO_PrefabBuilder.MmpLaunchRotation`), `EjectDirection` (0,0,1)(셀 축으로 같은 14m/s), F-35B 레일에서도 발사 지점 자세(`KeepLaunchPointDirection`). 사출 시간 0.35 → 0.8초(`MmpDropTime`): 셀 축에서 락온 각도(40°) 위 끝 표적까지 113°를 점화 전에 돈다(사용자 "락온 각도 내에는 충분히 돌 수 있게"; 예전 0.35초는 이론 70°). 처음 0.6초(이론 200°/초 × 0.6 = 120°)로 플레이 모드 실측 — 처음 0.15초가 느리고 비틀거림(±30°)이 깎아 점화 때 표적까지 36°가 남아(0.85초에 5°) 0.8초로. 시커는 사출 중과 점화 뒤 2초까지 각도 제한이 없어(`_seekerUnlimited`) 기수가 아래여도 표적을 놓치지 않는다. 사출 중 표적을 잃으면(격추 · 사라짐 — 플레어에 속은 건 빼고) 쏜 기체 정면(`ACO_Missile.ColdFallbackForward`, 발사마다 무장이 넣음)으로 돈다 — 셀 축을 본 채 점화해 땅에 박히지 않게. MSMC(6-381)도 같은 값(`ApplyMmpLaunch`). 이미 설치된 기체는 Setup Check MMP 발사 지점 [고치기](`InstallMmpLaunchPoints` — 옛 방향 · 옛 사출 값을 찾는다).
- **비틀거림**(새 — 곧게 나가 보는 재미가 없었다): 유도가 노리는 방향을 표적 쪽에서 노이즈 각도만큼 비튼다(`ACO_Missile.WanderAngle` 최대 30도, `WanderFrequency` 0.9Hz) — 미사일은 선회 한계(140)로 그 흔들리는 방향을 쫓아 술 취한 듯 구불구불 표적 쪽으로 간다(바뀜 — 처음엔 유도 뒤에 기수를 초당 110도로 더 돌렸는데, 유도 선회가 더 빨라 매 프레임 바로잡혀 거의 곧았다). 표적 `WanderFadeDistance` 400m 안에서 줄어 200m부터는 곧게 꽂힌다(명중률 그대로). 노이즈는 발사 뒤 시각과 씨앗(`WanderSeed` = 슬롯·표적 번호, 발사 이벤트에 이미 있는 값)으로만 정해져 모든 화면이 같은 모양을 그린다(새 동기화 없음). 다른 미사일은 0(곧게). 이미 만든 탄체는 Setup Check `mmp-wander-2`.
- **연사**: `ACO_DFUNC_Missile`이 쏠 슬롯·표적을 미리 골라 두고 `_SalvoStep`으로 한 발씩 보낸다(네트워크 이벤트 초당 약 14회 — `NetLaunch` 한도 20 안). 연사 중엔 다시 쏘지 않고, 내리거나 격추되면 멈춘다.
- **포드 외형**(`Models/MMP/ACO_MMP.fbx`, `Tools/aco_mmp_pod.py`): 납작한 육각 단면, 같은 비율로 좁아지는 기수(살짝 뭉툭한 끝면)와 꼬리(평평한 끝면), 길이 2.0m. 아랫면에 VLS처럼 덮개 달린 셀 8개(2열 × 4) — 아래·조금 앞으로만 사출한다(옆으로 쏘면 같은 날개의 다른 파일런에 걸린다). 양옆 아래 경사면에 사출 가스 벤트(루버) 4개씩. 날개 없음. 삼각형 2124개, 텍스처 4096×2048(표기는 모두 가공). 재질 `Generated/ACO_MMP.mat`.
- **발사 지점**: 포드는 기체 프리팹의 파일런 아래 Transform 0으로 직접 놓는다(SCM과 같다). 셋업 검사 [고치기](`InstallMmpLaunchPoints`)가 포드마다 셀 자리에 `MMP_Launch_0~7`(앞 = 기수, 위 = 위)을 만들고 MMP 모듈 `LaunchPoints`에 포드를 번갈아 넣는다(연사가 양쪽 날개에서 번갈아). 자리는 `ACO_MmpModel.MmpLaunch` — 스크립트의 LP 줄과 같아야 한다. 포드가 없으면 날개 파일런에서 나간다.
- **탄체**(`ACO_Missile_MMP`): SRAAM 프리팹 복사. 모델은 맥주캔 같은 원통(`Models/MMP/ACO_MMP_Missile.fbx`, `Tools/aco_mmp_missile.py` — 지름 9.5cm·길이 26cm, 말린 테두리, 좁아지는 목, 유리 시커 돔, 오목한 바닥 안 노즐, 펼친 X자 날개 4장, 삼각형 1104개, 표기는 가공). SRAAM 메시는 끄고 캔을 탄체 축 그대로 `Model` 아래에 둔다. 엔진 불꽃(`Effects`)과 궤적(`Trail`)은 노즐 끝(z -0.135)으로 옮기고 불꽃 메시는 0.35배. 궤적 폭 45%, 폭발 크기 0.6배(`ACO_FxBuilder`가 이름 MMP로). 이미 만든 탄체는 Setup Check `mmp-missile-model-1`이 다시 만든다.
- **SCM 포드 걸이**: 앞 걸이(y 0.781) 자리는 몸통 윗면이 기수 쪽으로 내려가 TOP보다 1~1.7cm 낮아 받침이 떠 보였다. 받침 아래를 그 자리 윗면까지 내려 박았다(`aco_scm_missile.py` — 파일런 외형·비행 모델 둘 다).

### 6-126. RGP(레일건 포드) 특수무장
- **무장**: 초고속 단발탄. 탄속 4000m/s(10km를 2.5초), 10발(처음 16), 한 발 쏠 때마다 8초 재충전(슬롯 1). 공중·지상 모두(레이어 29·30). 피해 370(처음 350 — 전투기 한 발), 범위 6m. 출격당 최대 3,700(EXTRA AMMO 15발이면 5,550). 강화 없음(`UpgradeFamily` None), 격납고 OTHER.
- **락온**: 좁고(2.5도) 즉시(0.05초), 10km. 락온하고 쏘면 발사 순간 탄의 기수를 표적의 예상 자리(지금 속도로 만나는 요격점 — 표적 속도는 SAV `CurrentVel`·NPC 비행값)로 돌린다(`ACO_DFUNC_Missile.SnapAimAtLaunch` → `ACO_Missile.SnapAimAtLaunch`/`AimAtIntercept`). 날아가는 동안은 리드 유도로 6도/초만 보정한다 — 급기동하면 빗나간다. 락온이 없으면 기수 정면으로 곧게(근접 신관이 곁을 지나는 적기에 터진다 — `ProximityAnyEnemy`). 플레어·채프 무시.
- **처음 속력**: 모듈 `MuzzleSpeed`(4000)가 발사마다 탄 `LaunchSpeed`를 덮는다(0이면 프리팹 값).
- **연출**: 소형 레일건과 같게, 공중 폭발 없이. 궤적은 연기 대신 0.5초 남는 청백색 빛줄기(가산), 날아간 거리 180m마다 진행 방향을 보는 충격파 고리(지름 36m — 소형 레일건 고리와 같은 재질·색, `Fx_RailRings`, 궤적처럼 발사마다 지운다). 명중은 청백색 섬광·불티만(불덩이·연기 끔). 포구 섬광(`RGP_Flash` — 섬광·앞으로 튀는 불티·충격파, 모듈 `LaunchFlash`가 발사마다 재생)과 발사음(포구 AudioSource, 소형 레일건 발사음). 충전 연출은 없다 — 충전 표시창·레일 안쪽 판은 늘 켜진 빛나는 재질.
- **탄**(`ACO_Missile_RGP`): SRAAM 프리팹을 복사해 모델을 빛나는 육각 쌍뿔 탄체(길이 0.9m, `Generated/ACO_RGP_Slug.asset`)로 바꾸고 엔진 불꽃·불빛·소리를 끈다(`ACO_PrefabBuilder.BuildRgpSlug`, 카탈로그가 없으면 만든다).
- **외형**: 파일런 두 개 — 왼쪽 파일런 축전기 포드(`Models/RGP/ACO_RGP_Cap.fbx`, 길이 2.76m), 오른쪽 파일런 레일건 포드(`ACO_RGP_Rail.fbx`, 길이 4.25m — 사각 몸통이 덮개로 매끈하게 모여 가는 배럴로 이어진다, 위아래 레일과 가로 슬롯, 배럴이 날개 앞전보다 앞으로 나온다). 모서리를 깎은 사각 단면, 생성기 `Tools/aco_rgp_pod.py`(1.5배로 키운다 — 윗면 높이와 걸이 자리는 그대로). 파일런 로컬 x는 기체 x와 반대라 전원 연결구는 각 포드의 동체 쪽(레일건 +x, 축전기 -x)에 있다.
- **설치**: 포드는 기체 프리팹의 파일런 아래에 Transform 0으로 손으로 놓는다(MMP와 같이 모듈 외형 묶음 `ModuleVisuals`로). Setup Check [고치기](`InstallRgpLaunchPoints`)가 레일건 포드 포구(파일런 로컬 0, 2.805, -0.625)에 `RGP_Muzzle`(발사음·섬광)를 만들어 모듈 `LaunchPoints`·`LaunchSound`·`LaunchFlash`에 넣고, 비어 있는 포드 재질(`Generated/ACO_RGP_Rail.mat`·`ACO_RGP_Cap.mat`·`ACO_RGP_Glow.mat`)을 넣는다. 기체 프리팹 파일을 고친다.

### 6-349. 폭탄 탄도 — 투하 속도 상한 · 저항 · 수명 (`ACO_Ordnance.MaxInheritSpeed`, UGB · LGB)
- **사용자 요청(2026-11-22)**: "다들 공대지하는데 UGB만 사용" → 분석(풀업 기준): 폭탄이 기체 속도를 그대로 물려받아 마하 3 · 고도 3,000m 투하가 약 20km를 날아가 함선 대공포(3km) · CIWS 기총(1.5km) 밖에서 CCIP로 정확히 던질 수 있었고, 고고도에서 강하하며 연속 투하하면 낙하 시간이 줄어 14발 중 9발이 2초 안에 한 점에 떨어졌다(보스가 한순간에) → "수명 60초 · 마하 1.5 상한 · 저항 0.10". 연속 명중 감쇠는 어색해서 뺐고, 로켓 · 범위는 그대로.
- **탄 프리팹**(`ACO_Bomb`, `ACO_Bomb(LGB` — 빌더 `ACO_PrefabBuilder.BombDrag/BombLifetime/BombMaxInheritSpeed`): 저항 0.02 → 0.10, 수명 30 → 60초, `MaxInheritSpeed` 510m/s(마하 1.5 — 물려받는 기체 속도의 크기만 자르고 방향은 그대로, 0 = 제한 없음 · 로켓은 0).
  - 최대 거리 약 5.1km(≈ 510 ÷ 0.10). 고도 500m 3.6km/12초 · 1,500m 4.7km/24초 · 3,000m 5.0km/40초, 저속(250m/s · 500m) 일반 폭격 1.8km(예전 2.4km). 땅에 닿는 최고 투하 고도 약 4,900m. 강하 연속 투하 몰림 2초 안 10 → 4발. 종단 낙하 속도 98m/s — 고고도 투하는 오래 걸려 움직이는 함선은 맞히기 어렵다.
- **발사 모듈**(`ACO_DFUNC_Missile.InheritedVelocity`): 투하(`NetLaunchOrdnance` — 모든 화면)와 CCIP 예측이 같은 상한을 쓴다.
- **CCIP**: 예측 시간 = 탄 수명(`MaxLifetime`, 없으면 `CcipMaxTime`) — 예전엔 40초까지 예측해 수명(30초) 뒤에 공중에서 터질 자리에도 조준점이 떴다. 15초 뒤 표본 간격을 2배로(검사 수 유지).
- **LGB 락온 거리** 5 → 4km(`ACO_SpecialWeaponCatalog.LgbLockRange` — 폭탄 최대 거리 안). 피해 · 범위는 그대로.
- 씬 값: Tuning `bomb-ballistics-1`(탄 프리팹 예전 값일 때만 + LGB 정의 · 기체 칸 · 씬 덮어쓰기).

### 6-357. 전술 레이저 포드 TLP (`ACO_DFUNC_Missile.LaserMode`, `ACO_SpecialWeaponCatalog.ApplyTLP`)
- **사용자 요청(2026-11-23)**: 다음 작업으로 레이저 무기 — "공대공 · 공대지 둘 다, 탄수식(사용하면 일정 시간 켜짐), 지속 조사", 유도는 "A(조준 보정)", 거리 6km(→ 2026-11-24 빔 10km · 조준 보정 6km), 이름 TLP(전술 레이저 포드), 가격 50,000, 소리는 나중에.
- **동작**: 트리거 한 번에 탄 하나 → 5초(`LaserDuration`) 동안 빔(끌 수 없음). 초당 200(`LaserDps` — 처음 150, 2026-11-24 사용자 "명중이 반이나 될까" → 200, 튜닝 tlp-dps-1) — 0.1초 틱(`LaserTick`)마다 20, 한 번에 1,000. 출격당 최대 8,000(EXTRA AMMO 12회면 12,000) — 명중 50%여도 RGP(3,700 · 5,550)보다 조금 위. 4회(`MaxAmmo` · 슬롯 1), 빔이 끝난 뒤 6초 재충전(`SlotReloadTime`). 지상 · 물속에선 못 쏜다.
- **조준 보정(A안)**: 기존 락온을 그대로 쓴다 — 락온 2°(`LockAngle`) · 즉시(`LockTime` 0) · 6km. **빔 사거리(`LaserRange`)는 10km**(2026-11-24 사용자 "레이저 사거리는 10km로 하고 락온을 6km로" — 튜닝 tlp-range-1): 6~10km는 락온 · 보정 없이 기수 정면으로 곧게(큰 표적 · 보스는 기수만 맞추면 닿는다, 전투기는 사실상 6km 안). 격납고 수치 줄 `사거리 10 km · 조준 보정 6 km`(`load.st.laser.assistr`). 잡은 표적이 기수 2°(+0.5° 여유 — 락온은 눈 기준, 빔은 발사 지점) 안이면 빔이 그 표적 쪽으로, 아니면 기수 정면. 꺾이는 속도 제한 없음. HUD 락온 표시(테두리 · 마름모)가 그대로 뜬다.
- **판정**(`LaserTrace` — 틱마다): 지형(`ObstacleLayers`)에서 끊기고, 빔 선 반지름 4m(`LaserRadius`) `SphereCastAll`로 적 층(29 · 30 락온 마커, 17 지상 SaccTarget)에서 가장 가까운 살아 있는 SaccTarget. 내 기체 · 아군 호위 대상 · 아군 편대는 지나간다. 막힌 보스 부위(JAMMED 환풍구)는 히트박스가 꺼져 있어 맞지 않는다.
- **피해**: 쏜 사람 화면만 `WeaponDamageTarget`(무기 종류 2 — 플레어 · CIWS와 무관). SAV가 피해 전송을 0.2초마다 묶으므로 틱을 늘려도 네트워크 부담은 같다.
- **동기화**: 쏘면 `NetLaser`(모두) — 켜짐 시각 · 탄 소모 · 재충전 시작. 조준 보정 표적이 바뀌면 `NetLaserAim`(다른 화면). 모든 화면이 기수 + 보정 방향으로 빔을 그리고, 틱마다 같은 판정으로 길이(닿은 곳)를 맞춘다(불티). 격추 · 하차 · 리셋 · 시간 끝이면 꺼진다. 쏜 뒤 무장을 바꿔도 5초 끝까지(보정은 선택 중일 때만).
- **연출**: 기존 `ACO_NPCLaser`(레이저 에이스 · LUNA UAV 빔 부품) 재사용 — 모듈 자식 `LaserBeam`(청백색, 굵기 1.2, 불티). 발사 지점 = 기체 미사일 발사 지점 0번. 소리: 빔이 켜진 동안 고주파 팬 루프(`Audio/SFX/ACO_TLP_Beam_Loop.wav` — ElevenLabs 효과음 `fan_a` 4초 루프 + 거리 필터 1단계: 3.2kHz 저역 통과 · 짧은 초기 반사 · 스테레오 폭 60%, 루프가 끊기지 않게 3번 이은 신호의 가운데 한 주기). 사용자는 레이저 · 빔 시안 6개를 모두 별로라 했고 "고주파 팬 소리" + "좀 멀리서 들리듯" 중 1단계를 골랐다. 모듈 자식 `LaserSound`(렌즈 자리, 3D, 조종석 최대 음량 · 1.5km까지 줄어듦, 음량 0.8) — 포드 외형 설치(`InstallTlpPods`)가 넣는다. 외형 묶음이 아니라 모듈 아래라 쏜 뒤 무장을 바꿔도 끝까지 들린다.
- **HUD 잔탄 칸**: 켜짐 `ON 3` → 재충전 `+5` → 남은 탄 `3`.
- **격납고**: 분류 OTHER, 강화 없음(`UpgradeFamily` None). **EXTRA AMMO는 받는다**(2026-11-24 사용자 "TLP도 엑스트라 아모 적용받게" — 8 → 12회, 출격당 최대 6,000 → 9,000. 계속 대고 있어야 하는 대신 총화력은 RGP(3,700 · EXTRA AMMO 5,550)보다 위가 되게, `TakesExtraAmmo`, Setup Check 튜닝 tlp-extra-ammo-1). 수치 줄(`STAT_F_LASER`): 초당 피해 150 · 조사 5초 · 탄수 8(처음 4 → 사용자 "레이저 8발로" — 1회 750, 출격당 최대 6,000, `ACO_SpecialWeaponCatalog.TlpAmmo` · Setup Check 튜닝 tlp-ammo-1) · 재충전 6초 / 사거리 6 km · 조준 보정 / CIWS 요격 안 됨 · 기만체 영향 없음. 아이콘 `weapon_tlp`(Tools/aco_icons.py — 포드 → 빔 → 적기). 설명 `wpn.TLP`(한 · 영 · 일).
- **설치**: 카탈로그 예제(정의 프리팹 `SpecialWeapons/ACO_Special_TLP.prefab` — 모듈 + 빔) → Setup Check [고치기](기체에 모듈 설치, 미사일 비움) → Bake(격납고 목록 · 수치).
- **Setup Check**: 레이저 모듈은 "탄체 프리팹이 비어 있음" 검사에서 뺀다(ECM과 같음). 대신 빔 연출(`LaserBeam`)이 없거나 다른 모듈 것이면 오류.

### 6-381. 프레스티지 ★2 · 다용도 포화 미사일 캐니스터 MSMC (`ACO_SpecialWeaponCatalog.ApplyMSMC`, `ACO_PrefabBuilder.InstallMsmcCanisters` · `BuildMsmcMissile` — ACO_MsmcModel.cs, 모델 `Tools/aco_msmc_model.py` · `Tools/aco_msmc_missile.py`)
- **결정(2026-12-01 사용자)**: F-35B 무장창에 들어갈 만한 메카물 느낌의 8연장 캐니스터 — "4개는 전방, 4개는 뒤쪽에 앞쪽과 아래쪽 사이 45도" → 모델 반복(옆 폭 단차 없앰 · 하방 2연장을 앞뒤로(바닥 톱니 홈) · 폭을 2×2 셀에 맞춤 · 패트리어트 캐니스터 같은 사각 셀 · 가운데 노랑 · 검정 띠 없앰 · 정면 몸체 = 셀 묶음 크기 · 빈 관 없음 · 보관용 스키드 프레임 · 앞뒤 한 몸체(이음선 없이) · 같은 색) → "이건 mmp의 강화판" → 이름 "다용도 포화 미사일 캐니스터" = **MSMC**(Multi-purpose Saturation Missile Canister) → "역할은 나눌 필요 없어, 방식은 mmp랑 동일" → "프레스티지 2단계, 모든 기종, 발수는 mmp의 1.5배, 피해 110, 재장전 동일" → 미사일 새로(원통에 베벨, 흰 레이돔 캡 — 시커는 안 드러남) → "무장 설치할 때 스키드 프레임은 빼줘", 아이콘은 MMP 재사용, EXTRA AMMO도 받게 → "이걸로 가자" → (처음 슬롯까지 24로 했다가) "장전 막대가 아니라 총 탄약량을 1.5배".
- **성능**: MMP와 같은 방식(공중 · 지상 8표적 락온 0.8초 · 40° — 락온 거리는 5km(MMP 3.5km, 2026-12-01 사용자 "락온거리를 좀 늘리자"), 셀 축으로 사출 14m/s · 0.8초 떨어지며 표적 쪽으로 돈 뒤 점화(MMP 사출 바뀜 2026-12-01 — 위 MMP 항목), 비틀거림 30°) — 한 번에 16발(슬롯 16 — MMP와 같다) · **총 탄약 96(1.5배) · 한 발 피해 120**(MMP 60 — 처음 110, 2026-12-01 사용자 100, 2026-12-03 사용자 "발당 120" — Setup Check `msmc-damage-120-1`), 재장전 15초 같음, 폭발 20m(가장자리 50%) · 근접 신관 15m(둘 다 8m였다 — 2026-12-03 사용자 "신관이랑 범위피해 15, 20으로", Setup Check `msmc-fuse-splash-1`) · 선회 140°/초(MMP 8m · 3m · 120°/초). 근접 신관으로 터져도 락온 표적은 직격으로 쳐 피해 전부(범위 감쇠는 옆 표적만). 미사일 비행 시간 14초 · 최고 속도 900m/s · 가속도 4000(점화 뒤 약 0.2초에 최고 속도 — 2026-12-03 사용자 "가속하자마자 거의 바로 최고속도에", Setup Check `msmc-accel-1`; 처음 506은 약 1.7초)(MMP 7초 · 500 · 450 — 사용자 "비행시간 2배, 속도 1.5배" → "최고속도는 900으로"). 강화 없음, EXTRA AMMO 받음(MMP와 같은 규칙). 출격당 총 피해 3배(3,840 → 11,520 — 피해 100일 때는 9,600).
- **얻는 법**: `PrestigeRequired = 2`, 가격 0 · 구매 불가(RGP-D와 같은 방식 — 가격 칸 "★II 필요"), 모든 기종(E · F · F-35B). 정의 `SpecialWeapons/ACO_Special_MSMC.prefab`, 순서 195(MMP 190 다음), OTHER 탭, 발사 무전 Drive(MMP와 같다), 아이콘 weapon_mmp. 프레스티지 창 ★2 보상 문구 `prestige.reward.2`, 격납고 설명 `wpn.MSMC`(3개 언어).
- **캐니스터 모델**(본체 약 2,280 · 스키드 프레임 약 2,440 삼각형, 텍스처 2048): 한 몸체 옆모습 — 꼬리 → 바닥 톱니 홈(45° 뒷벽 · 비스듬한 앞벽) → 앞 45° 면 → 낮은 앞부분(높이 0.30) → 기수. 길이 1.9 · 폭 0.30 · 높이 0.42 m. 셀 8개 = 기수 2×2(앞) + 앞 45° 면 2 + 바닥 홈 45° 면 2(앞 · 아래 45°), 한 변 11.5cm 사각 셀 + 평평한 사각 덮개(X자 홈 · 번호 — 쏴도 사라지지 않는다, 빈 관 없음). 옆 짙은 장갑판(MSMC-8 표기 · 앞쪽 FWD LAUNCH MODULE · LIFT 손잡이), 꼬리 루버 벤트, 윗면 걸이 2. 보관용 스키드 프레임은 따로(`ACO_MSMC_Frame` — 기체엔 달지 않는다: 바닥 레일 · 앞 고리 · 받침대 · 받침판 볼트 · D링 · 고무 받침, 관 굵기 1.4cm 통일, 미사일 길은 비움).
- **미사일**(576 삼각형): 지름 10.4 · 길이 42cm 원통, 꼬리 6mm · 기수 1.4cm 45° 베벨, 흰 레이돔 캡(평평한 기수 면), X자 꼬리 날개 · 앞 카나드. SRAAM 프리팹 복사(엔진 불꽃 · 궤적을 노즐로). SRAAM의 `Model` 아래 원래 미사일 메시(`Model` 캡슐 · `Mesh/AIM-9X` 3m)는 `Effects` 밑 불꽃만 빼고 지운다 — 메시만 있던 오브젝트는 통째로, `Model`은 폭발 때 끄는 목록(`DisableOnExplode`)이 가리켜 메시 컴포넌트만(2026-12-01 검토: 처음 만든 탄에 AIM-9X가 켜진 채 겹쳐 보였다 → 사용자 "안 쓰는 메시는 삭제". MMP 탄은 SRAAM에 AIM-9X가 붙기 전에 만들어져 괜찮다). F-35B는 모든 발사 모듈을 기체 방향으로 쏘지만(`LaunchVehicleForward`, 문과 같이 기우는 지점 때문) MSMC 모듈은 `KeepLaunchPointDirection`을 켜 레일 위에서도 셀 방향 그대로 — 대각 셀은 앞 · 아래 45°(2026-12-01 사용자 "35도 대각선 셀에서 나온 건 대각선으로"). 궤적(후연) 폭 25 — MMP보다 굵고 일반 미사일 50의 절반(사용자 "후연을 약간 굵게" → "25 정도로", `ACO_FxBuilder.IsSaturationMissile`).
- **기체 외형**(`InstallMsmcCanisters` — Setup Check [고치기]): WeaponVis/MSMC = MMP 묶음과 같은 파일런(pyronout.L/R) 복사 + 파일런마다 캐니스터 본체(FBX 인스턴스가 아니라 본체 메시만 — 프레임 제외). 캐니스터 축 = 기체 축, 높이는 윗면 걸이를 파일런 바닥에 2.8cm 겹치게, 앞뒤 · 좌우는 MMP 포드 가운데에(걸이 기준이면 파일런 앞으로 0.4m 나갔다). 셀 발사 지점 `MSMC_Launch_0~7`(앞 = 셀 축), 모듈 LaunchPoints = 두 캐니스터 번갈아 16개(슬롯 16과 1:1), EjectDirection (0,0,1) · LaunchVehicleForward 끔 — 탄이 셀 방향으로 나온다. 격납고 미리보기 기체(씬 복사본)에도 같은 묶음(발사 지점 없이). F-35B는 레일 무장(`RailGroups`에 MSMC) — 복사본 캐니스터의 셀 지점에서 쏜다. 도장 설치가 새 파일런을 칠한다.
- **HUD**: 장전 막대 16칸(MMP와 같다 — 한때 24칸으로 늘렸다가 되돌림, FlightHud 판 9).

### 6-469. 프레스티지 ★3 · 듀얼 전술 레이저 포드 TLP-D (`ACO_SpecialWeaponCatalog.ApplyTLPD`, `ACO_DFUNC_Missile.LaserBeam2` · `NetLaserAim2`, `ACO_PrefabBuilder.InstallTlpdPods` — ACO_TlpdModel.cs)
- **결정(2026-12-09 사용자)**: 프레스티지 보상 순서를 "건포드 4, AEWS 5로 하고 3에 듀얼 레이저 포드" → 두 빔 조준은 A안(빔마다 자기 표적) → "탄수도 1.5배" → "ㄱㄱ".
- **성능**: TLP와 같다(빔 5초 · 초당 200 · 0.1초 틱 · 빔 사거리 10km · 조준 보정 6km · 재충전 6초 · CIWS · 기만체 무시 · 강화 없음 · EXTRA AMMO 받음) — **빔 2개가 동시에**, **탄수 8 → 12(1.5배, `TlpdAmmo`)**. 트리거 한 번에 탄 하나로 두 빔이 같이 켜진다.
- **조준(A안)**: 락온 칸 2(`MaxLockTargets` 2, 즉시, 조준 각 6°(`TlpdAimAngle` — TLP 2°)). 왼쪽 빔(`LaserBeam`, 발사 지점 0) = 칸 0 표적, 오른쪽 빔(`LaserBeam2`, 발사 지점 1) = 칸 1 표적. 한 칸만 잡히면 두 빔 모두 그 표적(초당 400). 하나도 없으면 둘 다 기수 정면. 빔마다 따로 판정(`LaserTrace(from, dir, beam)`)하고 따로 동기화(`NetLaserAim` · `NetLaserAim2` — ushort 표적 번호).
- **얻는 법**: `PrestigeRequired = 3`, 가격 0 · 구매 불가(가격 칸 "★III 필요"), 모든 기종(E · F · F-35B 레일 `RailGroups` · F-14 `GloveContact`). 정의 `SpecialWeapons/ACO_Special_TLPD.prefab`, 순서 212(TLP 다음), OTHER 탭, 아이콘 weapon_tlp, HUD · MFD 글자 "TLP-D"(`LabelText`). 프레스티지 창 ★3 보상 문구 `prestige.reward.3`, 격납고 설명 `wpn.TLPD`, 수치 줄 `load.st.laser.dps2`(초당 피해 ×빔 2 — `StatSalvo` 2, 3개 언어).
- **기체 외형**(`InstallTlpdPods` — Setup Check [고치기]): WeaponVis/TLPD = TLP 묶음과 같은 파일런(pyronout.L/R)에 **양쪽 모두 발사 포드**(TLP는 왼쪽 전원 포드 + 오른쪽 발사 포드). 렌즈 `TLP_Lens` 둘 = `LaunchPoints` [L, R], 발광판 `LaserGlow` · `LaserGlow2`, 빔 소리는 오른쪽 렌즈. 격납고 미리보기 기체(씬 복사본)는 미리보기 TLP 묶음을 복사해 전원 포드를 발사 포드로 바꾼다(발사 지점 없이 — `InstallTlpdPreview`). 도장 설치가 새 파일런을 칠한다.
- **얻는 순서(2026-12-09 바뀜)**: ★3 TLP-D · ★4 AEWS(처음 구상은 ★3 GPOD · ★4 AEWS, 2026-12-09 한때 ★4 GPOD · ★5 AEWS). 2026-12-10 건포드 GPOD는 프레스티지에서 빠져 상점 30,000 CR(6-470).

### 6-470. 건 포드 GPOD — 상점 30,000 CR (`ACO_SpecialWeaponCatalog.ApplyGPOD`, `ACO_DFUNC_Missile.GunPodMode` · `UpdateGunPod`, `ACO_PrefabBuilder.InstallGpodPods` — ACO_GpodModel.cs, 모델 Tools/aco_gpod.py)
- **결정(2026-12-10 사용자)**: 프레스티지 보상으로 구상했던 건포드를 "3만cr로 구매" → 설계(기총 연동 · 탄 공유 · F-35B 레일) → "시작해".
- **동작**: 특수무장 슬롯에 GPOD를 달면 바깥 파일런 두 곳에 건 포드. 다이얼로 고를 것이 없다(HUD · MFD 잔탄 칸 "LINK"). **기수 기총을 쏘는 동안 두 포드도 같은 탄을 평행으로 쏜다**(기총 탄 파티클 GunParticle_pilot · other · Smoke 복사본 — 포드마다 셋). 탄 피해 · 격추 판정 · GUN 기록은 기총과 같다(탄이 기체 아래에 있어 SaccEntity가 공격자). 충돌은 조종사 화면에서만, 다른 화면은 보이기만(기총과 같다). 연출은 기총의 동기화 `_firing`을 따른다 — 따로 동기화하지 않는다.
- **강화 · 탄**: 기총 피해 강화 · GUN AMMO 강화를 그대로 받는다(포드 탄에도 ACO_GunDamageBonus — 설치가 붙이고 Bake가 VehicleUpgrades.GunBonuses · 유령 표적 복구 · 수면 판정에 잇는다). 탄은 기총과 함께 쓴다(따로 줄지 않고, 기총이 0발이면 같이 멈춘다).
- **포신**: 쏘는 동안 6연장 포신(`ACO_GPOD_Barrels`)이 0.4초에 걸쳐 분당 400회전(초당 2400°)까지 돌고, 멈추면 같은 시간에 걸쳐 선다.
- **기종**: E · F = 바깥 파일런(RGP 자리). F-14 = 글러브 파일런(`GloveContact`). F-35B = 무장창 스윙 레일(`RailGroups`) — 기총을 고르면 조종사 화면이 `SyncSelected`로 모든 화면에 알려 문이 열리고 레일이 내려오며, **레일이 다 내려온 뒤에만** 포드가 쏜다(`ACO_AnimatorMirror.GetRailDeploy`). 쏘기 시작할 때마다 탄 방향을 기총과 다시 평행으로 맞춘다. 탄 복사본은 모듈 아래에 두고 실행 중 지금 형식의 총구(`LaunchPoints` — 형식마다 ACO_AirframeVariant가 바꿔 낀다) 아래로 옮긴다.
- **경우**: 안전 구역 — 기총과 같이(기총이 쏘면 쏜다). 후방석 — 조종사 기총만 따른다. 폭발 · 하차 · 장착 해제 — 탄 방출을 끄고 포신을 세운다. 리스폰 — 기총을 따라 다시. 형식 전환 — 지금 형식의 포드만 보이고 탄이 그 총구로 옮겨 간다.
- **상점**: 정의 `SpecialWeapons/ACO_Special_GPOD.prefab`, 순서 185, OTHER 탭, 30,000 CR, 격납고 설명 `wpn.GPOD`, 수치 줄 `load.st.gpod.1` · `.2`(포드 수 · 기총 연동 — `STAT_F_GUNPOD`), 아이콘은 아직 없음(기본 탭 아이콘). 격납고 미리보기 기체에도 포드(미리보기 RGP 묶음 복사 — `InstallGpodPreview`).
- **모델**: 포드 길이 약 3.6m · 반지름 0.2m, 4,674 삼각형(몸통 3,702 · 포신 972), 텍스처 2048×1024 한 장. 옆면 표기 "GPOD / 25 MM ROTARY GUN POD"는 텍스처에 그렸다 — 파일런 좌표 +x가 기체 왼쪽이라 몸통 둘레 v를 거꾸로 센다(그대로면 Unity에서 거울상 — 2026-12-10 렌더로 잡음).
- **포드 자리(2026-12-10 사용자 "너무 앞에 달린 느낌 — 뒤로, 고리는 파일런에 겹쳐도 된다")**: E · F 바깥 파일런에서 포드를 파일런 로컬 −y(뒤)로 GPOD 0.85m · AEWS 0.6m 민다(`GpodPodOffset` · `AewsPodOffset` — 포드 가운데 ≈ 파일런 가운데, 뒤끝 ≈ 파일런 뒤끝). 이어서 "위로 붙여" — +z(위)로 GPOD 0.11m · AEWS 0.08m, 몸통 윗면이 파일런 밑면(약 −0.32)에 닿는다. 셋업 검사가 기체 프리팹 · 격납고 미리보기 기체의 포드 자리까지 보고 [고치기]가 맞춘다. F-14 글러브 · F-35B 레일은 포드 외곽 기준으로 다시 자리를 잡아 겉모습이 같다(E 무장 모형이 바뀌어 다시 설치는 필요).
- **상점 아이콘(2026-12-10 사용자 "건포드 상점아이콘")**: `aco_icon_weapon_gpod`(Tools/aco_icons.py `i_w_gpod` — 원통 포드 + 포신 셋 → 포구 불꽃 → 끊어진 예광탄 → 적기). 전에는 파일이 없어 미사일 탭 아이콘이었다. Def(`ACO_Special_GPOD.prefab`) Icon에 넣고 Bake가 두 격납고 상점에 잇는다.

### 6-471. 프레스티지 ★4 · 발전형 전자전 시스템 AEWS (`ACO_SpecialWeaponCatalog.ApplyAEWS`, `ACO_DFUNC_Missile.AewsMode` · `UpdateAewsReload`, `ACO_RadarContacts.InAews` · `NotifyAews`, `ACO_PrefabBuilder.InstallAewsPods` — ACO_AewsModel.cs, 모델 Tools/aco_aews.py)
- **결정(2026-12-09 ~ 12-10 사용자)**: "기본 ECM효과에 적 ECM중화 아군 미사일 유도성능과 장전속도버프" → "유도 50% 장전 0.5 나머지는 제안대로" → 육각 포드 모델(직전 버전으로 롤백) → ★4로 당김 → 설계에 "1.내장으로 2.추천대로" → 장전은 "장전 충전속도 2배"(구역 안에 있는 동안) → "시작해줘".
- **켜기**: ECM과 같다 — 방아쇠로 켜면 모든 화면에 `NetEcm`, 20초 켜짐 · 20초 재충전 · 반경 5km(`EcmRange`), HUD 잔탄 칸 `ON 12` / `+8` / `RDY`. 모듈이 `EcmMode`이기도 해서 Bake가 `EcmPods`에 넣고, 적 방해(적 미사일 1초 뒤 표적 잃음 · NPC 락온 해제 · 대공포 흔들림 ×3 · CIWS 요격 시간 ×1.5)는 ECM과 똑같다. 켜진 동안 포드의 발광 띠(`AewsGlows` — 기체 안의 모든 ACO_AEWS_Glow)가 모든 화면에서 켜진다.
- **아군 지원**(켜진 AEWS 구역 안의 플레이어 기체 — 켠 본인 포함, 겹쳐도 한 번, NPC 윙맨 · 아군 함선은 없음): 
  - 적 ECM 중화 — 허브가 `RefreshInterval`마다 `LocalAews`를 재고, 안이면 적 재머의 락온 ×0.5 · `JAMMED` · 화면 노이즈 · 지직 소리가 모두 꺼진다(노란 원은 그대로 그린다).
  - 유도 +50% · 시커 +15% — 쏘는 순간 구역 안이면 쏜 사람이 선회력 ×1.5 · 시커 각도 ×1.15(최대 180°)를 발사 이벤트(`NetLaunch` · `NetLaunchOrdnance`)에 실어 보낸다(모든 화면이 같은 궤적 — 새 동기화 없음). 쏜 뒤 구역을 나가도 그 탄은 그대로, 밖에서 쏘고 들어오면 보너스 없음. 기총 · GPOD · 무유도 탄에는 의미 없음.
  - 장전 충전 속도 2배 — 구역 안에 있는 동안 장전 중인 슬롯이 2배로 찬다(0.25초마다 구역 확인, 모든 화면 — 장전 막대 · 잔탄 표시가 같게). 남은 시간이 `SlotReloadTime` 안일 때만 줄여 레이저(TLP · TLP-D) 빔이 켜진 시간은 그대로다. ECM · AEWS 자신의 재충전과 GPOD는 제외. 다른 화면은 구역 경계에서 막대가 잠깐 어긋날 수 있다(표시만 — 쏠 수 있는지는 쏘는 사람 화면).
- **표시**: 구역 안이면 비행 HUD의 ECM SUPPORT 자리 글자가 `AEWS SUPPORT`(AEWS도 재밍 구역이라 LocalJammed가 같이 켜진다), ECM 루프 소리. HUD 레이더 · 조종석 지도에 AEWS 구역은 하늘색 원(`AewsColor` — ECM 초록, 적 재머 노랑).
- **기종**: E · F = 바깥 파일런(RGP 자리) 육각 포드 둘. F-14 = 글러브 파일런(`GloveContact`). F-35B = 내장 장비(`BuiltInGroups` — ECM과 같이: 포드가 보이지 않고 무장창도 열리지 않음, 효과는 같다). 발사 지점은 ECM처럼 기체 공용 지점.
- **경우**: 격추 · 하차 · 장착 해제 — 그 자리에서 꺼지고 띠도 끈다(ECM과 같다). 늦게 들어온 사람 — 이미 켜진 AEWS는 보이지 않고 다음에 켤 때부터(ECM과 같다). ECM과 AEWS가 함께 켜짐 — 적 방해는 같은 효과, 아군 지원은 AEWS만. 후방석 무장(WSO · RIO 피닉스)도 같은 기체라 지원을 받는다. 프레스티지 리셋 — 해금 유지.
- **상점**: 정의 `SpecialWeapons/ACO_Special_AEWS.prefab`, 순서 182, OTHER 탭, 가격 0 · `PrestigeRequired` 4(사지 않고 ★IV에서 열림), 격납고 설명 `wpn.AEWS`, 수치 줄은 ECM과 같은 재밍 범위 · 가동 · 재충전, 아이콘은 ECM 아이콘. 프레스티지 확인 창 ★4 보상 글자 `prestige.reward.4`. 격납고 미리보기 기체에도 포드(미리보기 RGP 묶음 복사 — `InstallAewsPreview`, 띠는 꺼 둔 채).
- **모델**: 육각 단면 포드(길이 약 3m), 경사면 배열 안테나 창 앞뒤 둘씩 · 창 위 발광 띠(`ACO_AEWS_Glow`, 재질 `Generated/ACO_AEWS_Glow.mat` 하늘색 발광 ×1.4), 340 삼각형. 옆면 "AEWS" 표기는 텍스처 — u를 기수 → 꼬리로 센다(꼬리 → 기수면 Unity에서 거울상 — 2026-12-10 렌더로 잡음, GPOD는 v를 거꾸로 셌다).
- **설치 순서**: AddMissingExamples → Install → Setup Check AEWS [고치기] → F-35B · F-14 다시 설치 → AEWS [고치기] 한 번 더(형식 복사본 띠를 목록에 모은다) → 번역 → Bake.
- **포드 자리(2026-12-10 사용자 "너무 앞에 달린 느낌 — 뒤로, 고리는 파일런에 겹쳐도 된다")**: E · F 바깥 파일런에서 포드를 파일런 로컬 −y(뒤)로 GPOD 0.85m · AEWS 0.6m 민다(`GpodPodOffset` · `AewsPodOffset` — 포드 가운데 ≈ 파일런 가운데, 뒤끝 ≈ 파일런 뒤끝). 이어서 "위로 붙여" — +z(위)로 GPOD 0.11m · AEWS 0.08m, 몸통 윗면이 파일런 밑면(약 −0.32)에 닿는다. 셋업 검사가 기체 프리팹 · 격납고 미리보기 기체의 포드 자리까지 보고 [고치기]가 맞춘다. F-14 글러브 · F-35B 레일은 포드 외곽 기준으로 다시 자리를 잡아 겉모습이 같다(E 무장 모형이 바뀌어 다시 설치는 필요).

**수정 기록** — 아래는 버그 고침 · 값 조정 · 정리 기록이다.

### 6-243. 특수무장이 기총과 같이 발사되던 것
- 사용자 지적("특수무장이 기총이랑 동시 발사되는 경우가 있다"): 기총(DFUNC_Gun)과 특수무장 슬롯(`ACO_DFUNC_Special`)은 같은 오른쪽 다이얼. SAV는 내릴 때 DFUNC_Deselected를 보내지 않아(다이얼 선택만 비운다), 특수무장을 선택한 채 내리면 슬롯의 `_selected`가 남았다. 격납고에서 특수무장을 바꿔 다시 타면 탑승 때 `Equip()`이 그 값을 보고 새 모듈에 DFUNC_Selected를 보내 — 다이얼은 기총인데 특수무장도 선택된 채 → 방아쇠 한 번에 둘 다.
- 고침: 내릴 때(SFEXT_O_PilotExit) 선택돼 있으면 모듈에 DFUNC_Deselected를 보내고 `_selected = false`, 탈 때(SFEXT_O_PilotEnter)도 `_selected = false`로 시작 — 선택은 다이얼이 보내는 DFUNC_Selected만 따른다.

### 6-260. 로켓(RKT) 밸런스 — 탄수 72 · 재장전 4초
- 사용자 요청("로켓은 밸런스 어때? … 3번으로"): 풀업(폭탄 계열 강화 — 피해 ×2.5 · 탄수 ×2 · 재장전 ×2) RKT는 한 발 250 · 128발 · 슬롯 8개 1.5초 재장전이라 지속 화력이 초당 약 1330으로 다른 공대지 무장(170~750)의 2~3배였다. 곧게 날아가 큰 표적에 맞히기 쉽고 CIWS에 요격되지도 않아, LEVIATHAN을 부상 45초 중 약 9초 만에 혼자 격침했다.
- 값(F/A-18 프리팹 Module_RKT — Setup Check 튜닝 rkt-balance-3, 프리셋 `ACO_PlayerMissileSetup.RocketAmmo · RocketSlotReload`도): 탄수 64 → 72, 슬롯 재장전 3 → 4초. 한 번에 8발(0.08초 간격) 연사는 그대로. 풀업 지속 화력 약 1000/초 · 144발 · 총 36,000.
  - 거쳐 온 값: 처음 탄수 48 · 재장전 6초(약 670/초 · 24,000) → 사용자 "DPS 자체는 로켓이 폭탄보다 높으면 좋겠다, 범위가 훨씬 좁잖아"로 재장전 4초(1000/초) → "총 피해도 UGB랑 비슷하거나 같았으면"으로 탄수 72(36,000 = UGB와 같음).
  - 구도: 총량은 UGB와 같고, 범위가 좁은 대신(37m vs 500m) 화력이 높다(1000 vs 750/초). LEVIATHAN 혼자 약 12초(UGB 직격 약 16초). 기본 RKT는 약 200/초 · 총 7,200.
- 설명 글자 "탄창이 크고 재장전이 빠릅니다"를 "한 번에 8발씩 몰아 쏩니다"로(wpn.RKT, 카탈로그).
- 같이 본 다른 공대지 무장(풀업, 직격 · 요격 제외): 4AGM 약 500/초 · 36,000, LGB 350 · 31,500, LASM 310 · 24,000, LAGM 300 · 24,000, LGR 500 · 27,000, 일반 미사일 170 · 30,000 — 고르게 모여 그대로. SCM은 넓은 표적(항모 · 요새)에 강한 편이지만 요격되는 미사일이라 그대로. MMP · RGP는 강화 계열이 없어 풀업 시대엔 1/8~1/10(약 3,800 · 3,700) — 보류.

### 6-261. LGB · LGR 밸런스 — 특징에 맞게
- 사용자 요청("LGR이랑 LGB도 특징에 맞게 조정해 줘"): 풀업 LGB는 반경 375m로 UGB만큼 넓은데 유도라 늘 직격 — "범위가 좁다"는 설명과 달리 UGB의 상위 호환이었다. LGR은 다 맞는데 총 피해(27,000)가 무유도 RKT(6-260 뒤 24,000)보다 컸다.
- LGB(한 발이 가장 센 정밀 폭탄): 피해 350 → 500, 범위 150 → 50m, 탄수 18 → 12(장전 10초 그대로). 풀업 1250 · 125m · 24발 · 약 500/초 · 총 30,000 — 구축함 · 순양함 직격 1발, 항모 4발, 여러 척을 함께 깎지는 못한다.
- LGR(확실히 맞는 정밀 연사): 탄수 54 → 60, 재장전 8 → 6초(피해 100 · 범위 15m 그대로). 풀업 250 · 37m · 120발 · 약 667/초 · 총 30,000. 처음엔 40발 · 8초(500/초 · 20,000)였다가 사용자 "LGB랑 LGR도 컨셉에 맞게"(RKT를 UGB와 총량 같게 · 화력 높게 맞춘 뒤)로 바꿨다.
- 구도(짝): 무유도형 UGB · RKT 총 36,000 — 폭탄은 범위(500m · 750/초), 로켓은 화력(37m · 1000/초). 유도형 LGB · LGR 총 30,000(약 5/6 — 확실히 맞는 값) — 폭탄은 한 방(1250 · 125m · 500/초), 로켓은 화력(250 · 37m · 667/초). 짝 안에선 로켓이 폭탄보다 화력이 높고 총량은 같다.
- 적용: Setup Check 튜닝 lgb-lgr-balance-2(F/A-18 프리팹 Module_LGB · Module_LGR, 씬이 덮어쓴 값은 지움), 카탈로그 프리셋(`ACO_SpecialWeaponCatalog.Lgb* · LgrAmmo · LgrReload`), 설명 글자(wpn.LGB · wpn.LGR — "폭발은 좁지만 한 발이 가장 강합니다", "확실히 맞는 대신 탄수가 적고 재장전이 느립니다").

### 6-262. 공대공 밸런스 — LAAM · HVAA 컨셉 나누기, CCAA 대에이스 상향
- 배경: 에이스는 1,950m(1500 × 1.3) 안에 들어온 미사일마다 90%로 플레어를 뿌리고, 켜진 2.5초 동안 쫓는 미사일은 모두 속는다(쿨 3초, 12번). 그래서 에이스 상대 락온 미사일은 확률 실패 · 0.5초 틈 · 플레어 소진 · 대응책 무시로만 맞는다. 대응책을 무시하는 CCAA가 정체성이 맞는데 락온 2.5초 · 30도 · 선회 70이라 기동하는 에이스를 잡기 어려웠다.
- 유도는 모두 직접 추적 그대로 — 비례항법은 동기화 탓에 오히려 덜 맞는다(사용자). HVAA가 에이스를 잘 못 잡는 것도 그대로 둔다(사용자 "hvaa는 냅두자").
- LAAM(장거리 요격 — 느리게 출발해 멀리서 가장 빠름): 가속 320 → 200, 최고 속도 1200 → 2400(HVAA 1900보다 빠름), 선회 90 → 110. 락온 7km는 일부러 둔 값(락온 거리 풀업 17.5km). 비행 시간(기체 250m/s 발사, 멈춘 표적): 2km 2.7 → 3.1초, 7km 6.8 → 6.9초, 17.5km 15.6 → 11.8초. 최고 속도에서 선회 반경 약 1.25km — 직진하는 폭격기 · 수송기 요격용. 수명 20초에 약 37km.
- HVAA(단거리 순간 가속): 가속 700 → 1500(약 1초 만에 1900). 1km 1.3 → 1.0초, 2km 2.0 → 1.5초. 선회 70 · 피해 200 그대로.
- CCAA(대에이스): 락온 2.5 → 1.5초(풀업 1.0초), 선회 70 → 90(풀업 135). 대가는 좁은 락온 각도 30도와 장전 12초(6-473 → 16 → 18초). 플레어 · MR. S 태양 · SHADE 코브라 미끼에 안 속는 것은 그대로.
- 적용: Setup Check 튜닝 aam-balance-1(F/A-18 프리팹 Module_LAAM · HVAA · CCAA와 특수무장 정의 프리팹 — 새 기체에 설치할 때 복제되는 원본 · 설명, 씬이 덮어쓴 MaxSpeed · Acceleration · TurnRate · LockTime은 지움), 카탈로그 프리셋(`ACO_SpecialWeaponCatalog.Laam* · HvaaAccel · Ccaa*` — 세 무장의 다른 값도 실제 기체 값에 맞춤: LAAM 락온 7km, HVAA 피해 200 · 24발, CCAA 20발), 설명 글자(wpn.LAAM · wpn.HVAA · wpn.CCAA).

### 6-263. FLAK 피해 상향 · 특수무장 정의 프리팹을 기체 값으로
- FLAK: 피해 30 → 50(사용자 "50으로 가자"). 신관(적기 마커 중심 100m)이 반경 안에 드는 첫 순간 터지므로 거의 늘 범위(150m) 가장자리 약 95m에서 터져 표시 피해의 약 절반이 들어간다(MinSplashFraction 0.2). 기본 약 25/발 — 전투기(200) 8발, 에이스(600) 24발, 총 약 1,350(54발, ADAM 1,200과 비슷), 지속 약 50/초. 풀업 약 62/발 · 108발 · 약 250/초 — 무유도라 기동하는 에이스엔 실제로 절반쯤이어서 CCAA(풀업 약 167/초, 플레어 무시) 근처, 대에이스 주력은 CCAA로 남는다. 플레어와 무관한 것은 그대로.
- 특수무장 정의 프리팹(`SpecialWeapons/ACO_Special_*` — 새 기체에 설치할 때 복제되는 원본): 그동안 튜닝 항목이 기체(F/A-18) 프리팹만 바꿔 정의에 옛 값이 남아 있었다(19개 무장, 예: HVAA 최고 속도 800 · 피해 130, FLAK 피해 90 · 신관 12m, LGB 150 · 24발). 사용자 "수정사항들 무장 프리팹에도 적용해 줘"로 정의의 숫자 · 켜기 · 선택 값을 기체 모듈과 같게 맞췄다(참조 · 레이어 마스크는 그대로). 기준은 기체 값.
- 적용: Setup Check 튜닝 flak-damage-1(기체 Module_FLAK, 씬 덮어쓴 값 지움), weapon-defs-sync-1(`ACO_PrefabTuning.SyncWeaponDefsFromAircraft` — 다시 맞출 땐 새 ID로 같은 함수), 카탈로그 FLAK 프리셋을 실제 값으로(50 · 54발 · 신관 100m · 범위 150m · 가장자리 0.2).
- 남은 것(6-263): 카탈로그 프리셋(예제를 다시 만들 때 쓰는 값)은 오늘 손본 무장(RKT · LGB · LGR · LAAM · HVAA · CCAA · FLAK) 말고는 아직 옛 값이다 — 예제를 다시 만들면 정의가 옛 값으로 돌아가므로 다시 만든 뒤엔 weapon-defs-sync를 새 ID로 한 번 더.

### 6-281. ECM 재밍 시간 10 → 20초 (`ACO_DFUNC_Missile.EcmDuration`, 프리팹 수치 `ecm-20s-1`)
- **사용자 요청(2026-11-18)**: ECM 동작(6-81)을 묻고 "재밍시간을 20초로하자".
- 재밍 20초 · 재충전 20초(그대로) — 켜진 시간이 한 주기(40초)의 절반. 반경 5km · 미사일 1초 차단 · 대공포 흔들림 3배 · CIWS 1.5배는 그대로.
- 바꾼 곳: 플레이어 기체 프리팹(`FA-18E Main_ACO`)의 `Module_ECM`, 특수무장 정의 `ACO_Special_ECM`, 예제 생성(`ACO_SpecialWeaponCatalog.ApplyECM` → `ACO_PrefabTuning.EcmDuration`), 스크립트 기본값. 씬 기체 4대의 덮어쓴 값은 지웠다.
- **중복 정리**: 씬 기체 (1) · (2) · (3)에는 프리팹에 없는 `Module_ECM`이 하나씩 더 있다(`ACO_SpecialWeapon` 아래 21번째 — 다이얼 목록 `ACO_DFUNC_Special.Modules`에는 없고 `ACO_VehicleUpgrades.Weapons`에만 걸려 있어 쓰이지 않는다, 값은 10초 그대로) → 사용자 "정리해줘": 씬에서 추가된 오브젝트라 프리팹 쪽으로 되돌려(RevertAddedGameObject) 지우고, 강화 목록 덮어쓰기도 되돌린 뒤 Bake — 네 기체 모두 Weapons 21 · Modules 20 · ECM 1개, 빈 참조 없음(Bake "ECM 모듈 7개 → 4개"). 이어서 같은 중복이 남긴 HUD 탄수 막대 `ACO_MissileSlotBars_Module_ECM`(1 · 2 · 3번, 씬에서 추가 · 아무도 안 가리킴)도 지웠다.
- **기체와 프리팹 차이 점검(사용자 "프리팹이랑 다른 부분", 목록 `Screenshots/jet_prefab_diff.txt`)**: 기체마다 약 4,900~5,000개 — 거의 다 Bake가 거는 씬 참조(무장 표적 · 요격 대상 · AAMTargets · NPC 목록 · 무전/경보/관전)와 기체별 의도(위치 · 이름 · SupportIndex 0~3 · 데칼 머티리얼 V1~V3), Udon 직렬화 기록. 문서로 의도를 확인한 뒤 되돌린 것: ① 1 · 2 · 3번 `ACO_Upgrades` 백킹 UdonBehaviour의 옛 공개 변수 덮어쓰기(serializedPublicVariablesBytesString · publicVariablesUnityEngineObjects 107개 — 문서에 없음, 0번엔 없음), ② 0번 `Module_MMP`의 `_syncMethod` 2(02 "동기화 방식 통일" · `ACO_SyncModeFixer` 주석의 UdonSharp 버그 흔적 — 빌드에서 맞춰진다). 되돌린 뒤 플레이 중 네 기체 모두 Weapons 21 · BodyColliders 9 · NPCFighters 47, 빈 칸 · 오류 없음. 남긴 것: 프리팹 원본 BodyColliders 28칸 중 19칸 빈 칸(씬은 Bake가 9칸으로 채운다), 캐터펄트 Crews 덮어쓰기(값은 프리팹과 같은 2명).
- HUD 잔탄 칸 `ON n`은 남은 재밍 초를 그대로 보여 준다(따로 고칠 것 없음).

### 6-422. SCM 자탄 피해를 코드 값 110으로 (`ACO_PrefabTuning` scm-damage-1 · `ACO_SpecialWeaponCatalog.ScmDamage` — 2026-12-07)
- 사용자 "SCM 데미지를 코드에 있는 수치로 맞추고"(다른 세션 밸런스 점검에서 카탈로그 · 문서 110 ↔ 기체 프리팹 `Module_SCM` 80 불일치가 나옴).
- **고침**: 카탈로그 값을 상수 `ScmDamage = 110`으로 빼고, 프리팹 수치 항목 `scm-damage-1`이 E 프리팹 `Module_SCM` 피해를 그 값으로 맞춘다(씬 인스턴스의 덮어쓴 피해는 지움 — 없었음). F · F-35B · F-14는 E 안의 같은 모듈이라 함께 바뀐다. 강화(특수 대지 피해)는 이 값에 곱해진다 — 풀업 자탄 275.
- 탄수는 6-424에서 8로 줄였다가 16으로 되돌렸다(카탈로그 상수도 16).
- **확인(2026-12-07)**: 적용 후 프리팹 · 씬 `Module_SCM` 피해 110, 탄수 16. 씬 저장. 실제 자탄 피해는 미확인.

### 6-424. SCM 탄수 16 → 8 → 다시 16 (`ACO_PrefabTuning` scm-ammo-1 · 2 · `ACO_SpecialWeaponCatalog.ScmAmmo` — 2026-12-07)
- **되돌림(같은 날)**: 사용자 "16발로 롤백해줘" — 탄수(미사일 수, HUD 숫자)는 16, 자탄 수(`ACO_Dispenser.Count` 16)와는 다른 값이다. 게임엔 늘 16발이었고 8은 카탈로그 코드 · 이 문서에만 있었다. 지금: 미사일 16발 · 피해 110(6-422) · 자탄 16개. 아래는 8로 줄였던 때의 기록.
- 사용자 "SCM은 어떤게 밸런스적으로 나을지 확인해줘" → "네 제안대로하자"(8발).
- 계산(scratchpad `scm_calc.py` — 자탄 16발 해바라기 배치 · 원뿔 12° · 420 m 앞에서 터짐, 표적 3 m, 요격 제외): 미사일 1발 — 작은 표적 강화 0 약 80~140 · 풀업 약 1,100~2,000(내리꽂는 각 30~90°), 큰 표적(16발 다 맞음) 1,760 · 4,400. 풀업은 폭발 반경 ×2.5로 덮는 넓이가 약 6배라 한 발이 12~15배가 된다.
- 풀업 총량: 16발(풀업 32발)이면 작은 표적 약 35,000~64,000 · 큰 표적 약 140,000 — 다른 공대지 무장(24,000~36,000)의 최대 2배. 8발(풀업 16발)이면 약 18,000~32,000 · 약 70,000으로 같은 범위. 지속 화력(작은 표적 약 300~570/초)은 탄수와 무관.
- 적용: E 프리팹 `Module_SCM` 탄수 8, 특수무장 정의 `ACO_Special_SCM`도 피해 110 · 탄수 8(기체와 같게), 씬 덮어쓴 탄수 지움.
- **확인(2026-12-07)**: 프리팹 · 정의 · 씬 모두 110 / 8. 씬 저장.

### 6-425. UGB 너프 — 탄수 24 → 20 · 가장자리 피해 0% (`ACO_PrefabTuning` ugb-nerf-1 · `ACO_SpecialWeaponCatalog.ApplyUGB` — 2026-12-07)
- 다른 세션 밸런스 점검(풀업 UGB 반경 500m) → 사용자 "UGB의 반경과 데미지를 안낮추고 너프", 재장전 · 반경 · 범위 피해 비교 뒤 "탄수 너프하고 반경끝데미지는 0으로 고정하자".
- 비교에서 본 것: 문제는 풀업 한 발(중심 750 · 반경 500m · 가장자리 25% = 188)이 반경 안을 거의 다 지우는 것. 재장전 · 탄수는 한 발 위력을 못 고치고, 반경은 산 강화를 깎는 느낌이 커서, 폭발 크기 · 중심 위력은 두고 가장자리만 약하게(멀리 있던 건 버틴다).
- **값**: 가장자리 피해 `MinSplashFraction` 0.25 → **0**(중심 → 반경 끝 0으로 곧게), 탄수 24 → **20**. 반경 200(풀업 500) · 피해 300(풀업 750) · 재장전 4초 · 슬롯 2는 그대로.
- 한 발에 죽는 거리(풀업, 장갑 제외): 포대(120) 500 → 420m, SAM(200) 약 490 → 367m, 전차(400) 311 → 233m. 기본(200m): SAM 89 → 67m, 포대 160 → 120m. 반경 안 평균 피해 −33%.
- 총량(풀업): 48발 · 36,000 → 40발 · 30,000(직격 기준 — RKT 36,000보다 낮아짐), 지속 화력 750/초 그대로.
- 적용: E 프리팹 `Module_UGB`, 특수무장 정의 `ACO_Special_UGB`(피해도 300으로 — 기체와 같게), 카탈로그 프리셋 `ApplyUGB`(예전엔 폭탄 공통 프리셋 150 · 24발 · 0.25), 씬 덮어쓴 값 지움. LGB는 그대로(0.25).
- **확인(2026-12-07)**: 기체 · 정의 · 씬 4대 모두 300 / 20발 / 가장자리 0, LGB 변화 없음. 씬 저장. 실제 폭격 체감은 미확인.

### 6-426. MMP · MSMC 상향 — 적 하나에 2발로 격추 (`ACO_PrefabTuning` mmp-msmc-buff-1 · `ACO_SpecialWeaponCatalog.MmpDamage · MsmcDamage · MmpReload` — 2026-12-07)
- 사용자 "MMP랑 MSMC 버프하고싶은데 어떤방안이 좋을것같아?" → 제안 1(값만 — MMP 100 · MSMC 140) 적용, 제안 2(특수 대공 강화를 절반만 받기)는 뺌 → "기본피해가 풀강화수준으로" 검토(×1.75면 MMP 175 · MSMC 245, ×2.5면 MSMC 한 표적 16발 5,600으로 보스를 한 번에) 뒤 "MSMC는 220, MMP는 120"(Setup Check mmp-msmc-buff-2).
- 배경: 8표적 락온이면 적 하나에 2발인데 MMP 2발(120)이 루키 전투기(200 × 0.66 = 132)도 못 잡았다. 강화가 없어 풀업 시대엔 다른 무장의 1/6~1/9(MSMC 1/2~1/3).
- **값**: MMP 피해 60 → **120**(2발 240 = 베테랑 전투기 200 · SAM 200, 에이스 266은 3발), MSMC 120 → **225**(2발 450 = 에이스 266 · 공격기 에이스 333 · 8294 450 — 220이면 8294가 3발이라 사용자 "225로", Setup Check mmp-msmc-buff-3), 둘 다 슬롯 재장전 15 → **12초**. 탄수 · 락온 · 범위는 그대로.
- 결과(강화 없음): MMP 한 번 16발 1,920 · 160/초 · 총 7,680(강화 0 무장 4,800~7,200보다 조금 위), MSMC 3,600 · 300/초 · 총 21,600 — 한 표적에 16발을 몰아도 3,600이라 보스(4,000~7,000)를 한 번에 잡지 못한다.
- 적용: E 프리팹 `Module_MMP` · `Module_MSMC`, 특수무장 정의 `ACO_Special_MMP` · `ACO_Special_MSMC`, 카탈로그, 씬 덮어쓴 값 지움.
- **확인(2026-12-07)**: 기체 · 정의 · 씬 모두 MMP 120 / 12초, MSMC 225 / 12초. 씬 저장. 실제 교전은 미확인.

### 6-427. MMP · MSMC 종말 직선비행 앞당김 (`ACO_PrefabBuilder.MmpWanderFade` · `ACO_PrefabTuning` mmp-wander-fade-1 — 2026-12-07)
- 사용자 "종말 직선비행 시작을 조금 앞당기자". 두 탄체(`ACO_Missile_MMP` · `ACO_Missile_MSMC`)는 비틀거림(최대 30° · 0.9Hz)으로 구불구불 날다가 표적 `WanderFadeDistance` 안에서 흔들림이 줄어 그 절반부터 곧게 꽂힌다.
- **값**: 400 → **600m** — 흔들림이 600m부터 줄고 **300m부터 곧게**(예전 200m). 곧게 나는 시간 MMP(500m/s) 약 0.4 → 0.6초, MSMC(900m/s) 약 0.22 → 0.33초. 흔들림 폭 · 빠르기는 그대로.
- 생성기(`ApplyMmpWander` — 두 탄체 공용)도 같은 값. 스칼렛1 VLS 탄(따로 55°)은 그대로.
- **확인(2026-12-07)**: 두 탄체 프리팹 30 / 0.9 / 600. 실제 비행 모양은 미확인.

### 6-473. CCAA · MMP · MSMC 재장전 너프 — CCAA 12 → 16초, MMP · MSMC 12 → 18초 (`ACO_PrefabTuning` ccaa-reload-16-1 · mmp-msmc-reload-18-1 · `ACO_SpecialWeaponCatalog.CcaaReload` · `MmpReload` — 2026-12-10)
- 사용자 "ccaa랑 adam 격추하는데 걸리는시간이 qaam보다 조금만 더 빠르게" → "풀강화기준" → "adam이랑 ccaa를 너프하려는거야" → "보통 두발 연달아쏘니까 … 보스상대로" → "평균을내면?" → "ccaa 18초로하고, msmc도 한번비교해줘" → "일반미사일로 플레어를 빼고 쓴다고 가정하자" → "ccaa 16초 mmp msmc 18초 정도로하면 어때?" → "mmp는 대지상용으로 쓸수있으니 충분히 강하다고보는데 msmc는 프레스티지무장이니까 좀강하게 두려는것뿐이야" → "그렇게해줘". (같은 날 18초로 먼저 적용했다가 배포 전에 16초로 바꿨다 — 프리팹 수치 항목은 16초 하나만 남김.)
- 배경(계산 — 풀업, 2발 연사, 보스 7종): 보스는 모두 에이스 등급(플레어 60%, 반응 거리 1,950m, 횟수는 등장 때 한 번만 채움). QAAM 두 발을 0.5초 안에 쏘면 판정은 한 번(실패 뒤 0.5초 동안 들어온 미사일은 같은 판정 — `ACO_FlareDispenser.FailRollCooldown`) → 40%로 둘 다 맞아 1,000, 60%로 둘 다 속는다. CCAA는 대응책 무시라 항상 1,000(SHADE 코브라 · MR. S 태양 · 트윈스 기만체 플레어도 무시하면서 보스는 CCAA에도 플레어를 굴려 횟수를 쓴다). 12초(풀업 6초)면 보스 합계 시간 CCAA 약 212초 대 QAAM 약 328초 — 약 35% 빨랐다(작은 보스 40~67%).
- MMP · MSMC는 16발에 판정이 2~3번뿐이라 플레어가 남은 보스에겐 일제 사격이 6~16%만 들어간다. 일반 미사일(풀업)로 플레어를 먼저 빼고 MSMC로 마무리하면 큰 보스 4종(MR. S · BORDERLESS · LUNA · SCARLET) 합계가 12초에서 약 180초로 CCAA(16초 184초)보다도 빨랐다.
- **값**: CCAA 슬롯 재장전 12 → **16초**(풀업 8초), MMP · MSMC 12 → **18초**(강화 없음 — 피해 120 · 225 그대로, 둘은 상수 `MmpReload`를 같이 쓴다).
- 결과(계산): CCAA 보스 7종 합계 약 278초 = QAAM보다 약 15% 빠름(SHADE 32% · 8294 19% · 트윈스 44~58% · MR. S · BORDERLESS 26% · LUNA 11% 빠름, SCARLET 15% 느림 — QAAM의 보급 시간 제외). 일반 미사일 + MSMC는 큰 보스 4종 약 198초(QAAM 197초 + 보급과 비슷). 일반 전투 12초당 격추(페이즈 1/3/5): MSMC 5.9/4.0/3.0 → 3.9/2.7/2.0, MMP 5.5/3.3/2.2 → 3.7/2.2/1.5(풀업 QAAM 5.0/4.3/3.7, CCAA 3.0).
- 역할: CCAA = 보스 전용(일반 전투는 QAAM보다 느림), MMP = 대공 · 대지 겸용(지상 표적도 노린다 — 공중 표적만 본 계산에선 후반에 약하다), MSMC = 프레스티지 ★2라 MMP의 상위(한 발 225 · 탄 96발). ADAM은 단일 표적 계산으로 이미 QAAM보다 느려 그대로 둔다(범위 피해 · 300m 근접 신관 · 표적 재지정은 계산 밖).
- 적용: E 프리팹 `Module_CCAA` · `Module_MMP` · `Module_MSMC`, 특수무장 정의 `ACO_Special_CCAA` · `MMP` · `MSMC`, 카탈로그 상수, 씬 덮어쓴 값 지움, Bake(격납고 수치 `ACO_Loadout.StatReload`).
- **확인(2026-12-10)**: 기체 프리팹 · 정의 · 씬 기체 4대 모두 CCAA 16초 / MMP 18초 / MSMC 18초(피해 200 · 120 · 225 그대로), 로드아웃 수치 16 · 18 · 18, 씬 저장. 실제 교전은 미확인.
- **2차(2026-12-10)**: 사용자 "ccaa는 18초로하자. 미사일 날아가는 시간까지 생각하면 얻는 이득이 커" → CCAA 16 → **18초**(풀업 9초, MMP · MSMC와 같은 값). `ACO_PrefabTuning` ccaa-reload-18-1(같은 `TuneCcaaReload` — 카탈로그 `CcaaReload` 18). 업데이트 노트는 한 줄로 합침(CCAA · MMP · MSMC 12 → 18초).

### 6-474. ADAM 가장자리 피해 50% → 25% (`ACO_PrefabTuning` adam-edge-25-1 · `ACO_SpecialWeaponCatalog.AdamEdge` — 2026-12-10)
- 사용자 "adam은 락온안하고 쏴도 플레어가 먹힌다는거지? … 동기화안될거같은데?" → "240이면 에이스 제외 무조건격추아냐?" → "다른무장들이 적을 사격각에 넣기위해 기동해야하는걸 생각하면 적절한 트레이드오프가 필요할거같은데" → 방안 A(매드독 각도 제한) · B(속으면 피해 없음) · C(가장자리 피해 낮춤) 중 "C로가자" → 설계 확인 "ㄱㄱ".
- 배경: 다른 무장은 락온 각도(QAAM 60° · 일반 45° · CCAA 30°)에 적을 넣는 기동과 락온 시간을 치르는데, ADAM은 매드독(락온 거리 안 가장 가까운 적, 방향 무관) · 전방위 시커 · 근접 신관 300m · 표적 재지정으로 그 비용이 없다. 게다가 속아도 근접 신관이 원래 표적에 반응해(`ProximityAnyEnemy` — 표적을 놓친 뒤에도 동작) 약 290m에서 터지면 풀업(375) 약 240 — 신병 · 베테랑 전투기는 플레어와 상관없이 격추됐다.
- 동기화 확인(코드): 매드독도 쏜 화면이 고른 표적 번호를 발사 이벤트(`NetLaunch`)에 실어 모든 화면이 같은 적을 쫓고, 적 오너 화면만 플레어를 굴린다 — 락온 발사와 같은 경로. 표적 격추 뒤 재지정과 표적 없이 쏜 뒤의 첫 표적은 화면마다 따로 고르므로 비슷한 거리의 적이 둘이면 어긋날 수 있다(그대로 둠).
- **값**: `MinSplashFraction` 0.5 → **0.25**(중심 100% → 400m 가장자리 25%). 피해 150 · 반경 400m · 근접 신관 300m · 탄수 · 재장전은 그대로. 속지 않으면 표적에는 직격 피해 전부(바뀐 건 주변 적과 속았을 때뿐).
- 결과(계산, 풀업 375): 150m 305 → 270, 약 290m(속았을 때 최선) 240 → 171, 400m 188 → 94. 한 발에 격추되는 거리 — 신병 전투기(132) 400m 전부 → 345m, 베테랑(200) 373 → 249m, 에이스(266) 232 → 155m. 속았을 때 확정 격추는 신병 전투기 · 신병 공격기 · 잠수함 드론까지 — 베테랑부터는 플레어가 다시 의미를 갖는다. 일반 전투 격추당 발수(페이즈 1/3/5) 1.0/1.05/1.13 → 1.06/1.19/1.33(풀업 QAAM 1.19/1.39/1.61). 강화 없음은 속았을 때 약 95 → 68.
- 카탈로그 `ApplyADAM`을 기체 프리팹 값으로 맞춤(예전 카탈로그는 피해 400 · 300m/s · 범위 120m · 신관 35m · 슬롯 1 · 6발 · 투하 0.8초로 프리팹과 달랐다 — 언제 바뀌었는지 기록 없음): 슬롯 2 · 8발 · 18초 · 4km · 45° · 1.5초 · 150 · 250m/s · 가속 80 · 선회 60 · 신관 300m · 범위 400m · 투하 1초 · 시커 180° · 수명 35초.
- 적용: E 프리팹 `Module_ADAM`, 특수무장 정의 `ACO_Special_ADAM`, 씬 덮어쓴 값 지움. 격납고 수치 표는 이 값을 쓰지 않아 Bake 필요 없음.
- **확인(2026-12-10)**: 기체 프리팹 · 정의 · 씬 기체 4대 모두 0.25(피해 150 · 반경 400 그대로), 씬 저장. 실제 교전(속았을 때 정말 원래 표적 근처에서 터지는 비율 포함)은 미확인.

### 6-475. 4AAM 선회 50 → 90°/초 (`ACO_PrefabTuning` aam4-turn-90-1 · `ACO_PlayerMissileSetup.Aam4Turn` — 2026-12-10)
- 사용자 "4aam선회각도좀 높여주자" → 값 고르기(70 추천 · 80 · 90) → **90**.
- 배경: 4AAM 선회 50은 대공 무장 중 가장 낮았다(일반 미사일 60 · HVAA 70 · SASM · HPAA · CCAA 90 · LAAM 110 · QAAM 360) — 4표적 동시 락온의 대가였지만 기동하는 적에게 잘 빗나갔다.
- **값**: 선회 50 → **90**(SASM · HPAA · CCAA와 같은 표준 대공 수준, SP.AAM 선회 풀업 ×1.5 = 135). 나머지(4표적 · 슬롯 4 · 24발 · 12초 · 3.5km · 60° · 1.5초 · 피해 200 · 900m/s)는 그대로.
- 프리셋 `Apply4AAMPreset`도 기체 프리팹 값에 맞춤(탄수 16 → 24 — 예전 프리셋이 프리팹과 달랐다).
- 적용: E 프리팹 `Module_4AAM`, 특수무장 정의 `ACO_Special_4AAM`, 씬 덮어쓴 값 지움, Bake(격납고 수치 선회 90).
- **확인(2026-12-10)**: 기체 프리팹 · 정의 · 씬 기체 4대 모두 선회 90(탄수 24 그대로), 로드아웃 수치 90, 씬 저장. 실제 교전은 미확인.

## 지원 호출

### 6-142. 지원 호출권 — 벙커버스터 폭격 · 급유 드론
- **개요**: 상점에서 사 모으는 **호출권**(산 만큼 쌓임, 종류마다 최대 9장, 미션이 끝나도 남는다). 격납고에서 이번 출격에 가져갈 지원을 **하나** 고르고(없음 / 폭격 / 급유), 조종석 다이얼의 **SUPPORT 칸**으로 부른다. 쿨타임은 플레이어마다(폭격 120초, 급유 180초 — 진행도 인스펙터 값). 플레이어 기체는 FA-18E(`Pit-bool/FA-18E Main_ACO.prefab`) 하나 — 프리팹 에셋을 고친다.
- **저장**(새 키 — 바꾸거나 다시 쓰지 않는다): 장수 `aco_call_strike`, `aco_call_tanker`(int), 고른 지원 `aco_call_pick`(0 없음 / 1 폭격 / 2 급유). 진행도 `ACO_PlayerProgress`에 `CALL_STRIKE = 0`, `CALL_TANKER = 1`, 이름·효과 문구·가격·쿨타임·최대 장수 배열(`CallNames/CallEffects/CallPrices/CallCooldowns/CallMaxCount`).
- **상점**(**SUPPORT 탭** — 예전 OTHER 자리, 탭 아이콘 `operation`): 두 줄 `BUNKER BUSTER  LASER STRIKE 500M x3  10,000 CR`, `TANKER DRONE  FULL RESUPPLY x1  4,800 CR`(최대면 MAX). 카운트다운 중에는 못 산다(소모품과 같다). 아이콘은 폭탄 탭(`tab_sp_bomb`)·연료(`fuel`) — Bake가 `CallIcons`에. 탭 설명 "SUPPORT CALLS - KEPT UNTIL USED, PICK ONE UNDER SUPPORT (LEFT)". 소모품(ITEMS) 탭은 소모품 4줄만.
- **격납고**: 특수무장 목록 아래 한 줄 `SUPPORT  < BUNKER BUSTER ×3 >` — `<` `>`로 없음/폭격/급유를 돌린다. 장수 0인 것도 고를 수 있지만 부르면 "NO CALLS LEFT". 고른 지원은 저장된다.
- **SUPPORT 다이얼 칸**(`ACO_DFUNC_Support`, 새 스크립트): 기체 SaccEntity의 **오른쪽 다이얼 4번째 칸**(`Dial_Functions_R[3]`). Setup Check [고치기]가 프리팹에 넣는다(그 칸에 다른 기능이 있으면 경고만 — 직접 옮긴다). HUD 잔탄 줄에 `BB`/`TNK` + 장수(쿨타임 중엔 `85s`, 안내는 잠깐 `NO SPOT` 등). **MFD**: 오른쪽 다이얼 표시(StickDisplayR)의 왼쪽 칸에 `MFD_Support`(기총 글자 MFD_Gun 복제 — 다이얼 칸 순서 위·오른쪽·아래·왼쪽이라 Element 3 = 왼쪽) — 첫 줄 `BB x3`, 쿨타임·안내는 줄바꿈해 둘째 줄. 고른 지원이 없으면 `SUP - N/A`, 불러도 아무 일도 없다.

#### 벙커버스터 폭격(`CALL_STRIKE`)
- **조준**: SUPPORT 칸을 고르면 기체의 **타게팅 포드**(AN/ASQ-228 — 프리팹에 이미 있음, 렌즈 자리 `TGP_Laser` 점을 Setup Check가 만든다)에서 **바라보는 방향**(머리 방향 — VR은 머리, 데스크톱은 시선)으로 레이저가 나간다. 지면·물·유닛에 닿는 점(최대 10km)에 원형 지역 표시(반경 = 폭발 범위). 각도 제약 없음. 닿는 곳이 없으면 표시 없이 `NO SPOT` — 트리거를 당겨도 무시.
  - 고르기 전·조준 중 레이저는 **로컬**(머리 방향을 매 프레임 보내지 않는다).
- **투하**: 트리거를 당기면 그 지점으로 확정 — 호출권 1장 사용, 쿨타임 시작, AWACS 응답 무전. **지역 지정형**(락온 없음, 확정 뒤에는 기동해도 된다). 확정부터 탄착까지 포드 → 지점 레이저를 **모든 화면**에 보인다(포드 쪽 끝은 내 기체를 따라간다).
- **폭격기**: 확정 지점 상공(지점 높이 + 2,500m), 호출한 사람의 진행 방향으로 3km 앞에서 아군 폭격기 한 대가 나타나 지점 위를 지난다(220m/s). 투하점에서 벙커버스터 한 발을 떨어뜨리고 상승·이탈, 화면 밖에서 사라진다. 무적, 적이 노리지 않고 HUD 표적이 아니다. 모델은 **프리팹 `ACO_SupportBomber`**(바뀜 — 예전엔 풀마다 씬 복사본): 없을 때 NPC_Bomber의 `Model` 겉모양만 복사해 만든다(스크립트·충돌·파티클 없음). 풀 4칸은 이 프리팹의 인스턴스라 `Model`을 바꾸면 모두 바뀐다(진행 방향 +Z).
- **벙커버스터**: `ACO_Ordnance`(유도 폭탄)에 **고정 지점 유도**(표적 대신 위치)를 더해 쓴다. 모델은 `Pit-bool/FA-18/prefab/weapon/GBU-24` 메시(원본 프리팹 루트 회전 -90도 X를 모델에 그대로 둬야 기수가 진행 방향 — 바뀜: 예전엔 회전을 0으로 둬 옆으로 누운 채 날았다, Setup Check `strike-bomb-forward-1`). 낙하 약 12초. 피해 중심 1,500 → 가장자리 30%, **범위 500m**(진행도 값), 큰 폭발(`ACO_FortressBlast` 작은 크기 + 지면 충격파). 피해·격추 점수는 **호출한 사람**(다른 폭탄과 같은 규칙 — 피해는 그 화면만). 호위 대상(아군)은 피해 없음.
- 확정부터 탄착까지 약 20초(폭격기 접근 + 낙하).
- **동기화**: 호출한 사람이 `지점·진행 방향·시각`을 네트워크 이벤트로 보내면 모든 화면이 폭격기·폭탄·폭발을 각자 재현(늦게 들어온 사람은 진행 중인 폭격을 못 봐도 된다). 장면 관리자 `ACO_SupportManager`(씬에 하나)가 폭격기·폭탄 풀(4세트)을 가진다 — 여러 명이 동시에 불러도 된다.

#### 급유 드론(`CALL_TANKER`)
- **호출**: SUPPORT 칸에서 트리거 — 쿨타임 중이 아니고 장수가 있으면 출발(이때는 호출권을 쓰지 않는다). AWACS 응답.
- **드론**: 호출한 사람 뒤쪽 위 2km에서 나타나 **호출한 사람 앞쪽 위**로 와서 속도를 맞춘다(약 12초). **편대 추종**(LUNA UAV와 같은 방식): 드론은 월드 좌표로 움직이며 매 프레임 기체 속도만큼 같이 가고 자리 쪽으로 지수 보간한다(대기·호스 풀기 `FollowSharpness` 2.5, 연결 이후 `ContactSharpness` 8). 접근은 상대 속력 최대 `ApproachSpeed` 220m/s, 남은 거리 × 0.8로 감속. 자세는 진행 방향(속도) + 플레이어 뱅크의 `BankFollow`(절반)만 — 기체에 매달린 것처럼 같이 기울지 않는다. 자리·출현 오프셋은 진행 방향 프레임(뱅크 무시). 이탈은 앞쪽 위로 가속(`LeaveAccel`). 꽂힌 동안 드론이 살짝 늦어 생기는 차이는 호스가 곧게 당겨지며 받는다(드로그는 프로브에 그대로).
- **대기**: 자리에 오면 호출한 사람이 `SteadyTime`(1초) 동안 이탈 조건에 안 걸려야 호스를 푼다(`NetTankerExtend`). 그 전엔 HUD/MFD에 STEADY, `WaitTimeout`(20초) 동안 안정되지 않으면 돌아간다(호출권 그대로, 쿨타임). **이미 뱅크·G가 걸린 상태에서 불러도 접근·대기 중에는 끊지 않는다.** 바뀜 — **최저 속도**: 드론은 `MinSpeedKt`(180kt)보다 느리게 날 수 없다(기체가 그보다 느리면 진행 방향으로 최저 속도를 지킨다). 그래서 착륙·저속 중에 부르면 드론이 자리를 지나쳐 버리고(오버슈트) 급유 실패 — "BREAKAWAY / TOO SLOW - MIN 180KT", 무전 break, 호출권 그대로, 쿨타임 `TankerFailCooldown`(15초) — 로 앞·위로 이탈한다. 자리에 온 뒤 느려졌으면 `SlowGraceTime`(2초) 동안 HUD STEADY(SPEED UP)로 기다리고 그래도 느리면 같은 실패. 예전엔 착륙한 기체 앞에 그냥 떠 있었다. 아래에 **버디 포드**(`EEIproducts/AirCraftSupportSet/BuddyPod` — 호스 본 `Drogue_Base → Drogue_001~025 → Drogue_Head`)가 달려 있다. 드론 몸체는 **자리 표시 큐브**(길이 8m 정도 — 사용자가 모델로 바꾼다. 몸체는 `Model` 자식 하나라 통째로 바꾸면 된다).
- **연결 연출**(모든 화면):
  1. 드론이 자리에 오면 기체 애니메이터 bool **`PROBE`**를 켠다(F-18 프로브가 펴진다 — `Prove/Prove.1` 끝이 프로브 끝). 끄면 `OFF` 상태(같은 클립 역재생)로 접힌다 — `FA-18F.controller`의 DEPLOY → OFF 전환 오프셋을 1로 바꿔(펴진 끝부터 거꾸로) 2초에 걸쳐 들어간다(Pit-bool 에셋 — git 밖이라 다시 받으면 되돌려야 한다).
  2. 버디 포드 호스가 풀려나온다(약 3초) — 바뀜: 드로그가 포드 출구에서 **프로브 앞 대기 자리**(프로브 끝에서 기수 방향으로 `PreContactGap` 3m — 프로브 축 위)까지 곧게 나온다. 예전엔 뒤로 아래로 늘어졌다가 프로브로 수직으로 올라와 꽂혀 어색했다.
  3. 드로그(`Drogue_Head`)가 대기 자리에서 프로브 끝으로 들어가 꽂힌다(`ConnectTime` 1.5초) — 코드가 본 사슬을 포드 → 드로그 2차 베지어로 매 프레임 맞춘다. 바뀜: 조절점은 드로그 높이에서 기수 방향으로 출구까지 수평 거리 × `FlowBend`(0.5) — 호스가 출구에서 뒤·아래로 나와 드로그 쪽에선 기수와 나란해져 바스켓이 뒤를 보고 프로브가 축으로 들어간다(예전 처짐 곡선은 끝이 아래에서 올라와 바스켓이 위로 들려 프로브보다 위에 찍혔다). 감겨 있을 때도 모든 본이 출구에서 뒤를 본다(예전엔 감긴 동안 본 회전을 두지 않아 풀리기 시작·다 감길 때 드로그 자세가 튀었다).
     - 본 자세(바뀜 — 드로그가 틀어져 보였다): 본마다 펼친 포드의 원래 자세를 처음에 기억해 두고, 원래 사슬 축(다음 본 쪽)만 곡선 접선으로 돌린다(최소 회전 — 본의 원래 비틀림·기울기 유지). 예전엔 모든 본을 "포드 자세 + 위(+Y) = 접선"으로 놓아, 원래 자세가 포드와 다른 본(바스켓)이 틀어졌다.
     - 꽂으러 가는 동안(`ConnectTime`)도 목표점에 그대로 둔다(예전엔 호스 길이로 잘라 두어 꽂히는 순간 튀었다).
     - 드론·가디언 위치는 `PostLateUpdate`에서 놓는다(바뀜 — Update에선 기체가 그 뒤에 움직여 고속에서 드로그가 프로브와 한 프레임씩 어긋나 뚝뚝 끊겨 보였다).
  4. 꽂힌 채 **3초** 지나면 **연료·체력·모든 무장이 즉시 가득**(SAV 보급을 한 번에 — 연료·체력 = 최대, SAV 무장 각자 가득, ACO 미사일·특수무장 모듈 가득). **이때 호출권 1장을 쓴다.** 무전 "transfer complete".
  5. 드로그가 빠지고(바뀜 — `DisconnectTime` 0.8초 동안 프로브에서 프로브 앞 대기 자리로 물러난다. 예전엔 아래 늘어진 자리로 꺼졌다가 당겨졌다. 빠지기 시작 자리는 기체 기준으로 기억한다 — 드론 기준이던 때는 호출한 사람 화면에서 한 프레임 비행 거리만큼 튀었다) 호스가 같은 선을 따라 출구로 감기고(`RetractTime` 2초 — 풀다 만 상태면 그때 드로그 자리에서부터) `PROBE` 끔, 드론은 앞으로 상승·이탈하고 사라진다.
- **급유는 호출한 사람만**(드론·호스는 모두 보이지만 보급은 호출한 사람 기체만 — 보급 구역 트리거를 쓰지 않는다).
- **급유 조건**(관리자 값 — 대기 중엔 맞을 때까지 기다리고, 호스를 푼 뒤 어기면 이탈): 뒤집힘 없음, 뱅크 `MaxBank` 45도 안, **피치 `MaxPitch` ±20도 안**, 하중 0.3~2.5G, 애프터버너 끔, **속도 `MinSpeedKt`~`MaxSpeedKt` 180~1000kt**(HUD 속도와 같은 대기 속도. 바뀜 — 최고 400kt가 빡빡해 넉넉하게, Setup Check `tanker-max-speed-1`. 0이면 그쪽은 보지 않음). **HUD 경고**: 조건이 안 맞으면 비행 HUD 왼쪽 상태 줄(GEAR·FLAP 아래)에 두 줄로 깜빡인다 — 대기 중 `TANKER` / `BANK UNDER 45`, 이탈하면 `BREAKAWAY` / 이유(3초). 잔탄 줄·MFD 둘째 줄은 짧게(`STEADY`·`BRK`). 호출 실패도 같은 자리(`SUPPORT` / `COOLDOWN 85s`, `NO CALLS - BUY IN ITEMS`, `STRIKE` / `NO SPOT - LOOK AT GROUND` 등).
- **이탈 조건**(호스를 풀기 시작한 뒤부터 완료 전까지, 관리자 값): 하중 0.3G 아래 또는 2.5G 위, 뱅크 45도 위, 애프터버너, 내리거나 격추. 하나라도 걸리면 무전 "breakaway", 호스를 감고 돌아간다 — **호출권은 쓰지 않고 쿨타임은 15초**(바뀜 — 실패해도 정해진 쿨타임 전부였다. 관리자 `TankerFailCooldown` — 이탈·CANNOT JOIN·NOT STABLE·기체가 사라짐 모두. 성공하면 진행도의 급유 쿨타임 그대로).
- **쿨타임 초기화**(바뀜 — 모든 지원 호출): 작전(미션)이 시작되면 폭격·급유·가디언 쿨타임이 모두 0이 된다(`ACO_PlayerProgress`가 미션 시작 시각이 바뀐 것을 보고 지운다). 작전 사이 대기 중에 쓴 쿨타임이 다음 작전으로 이어지지 않는다.
- 이미 가득이어도 부를 수 있다(그대로 쓴다 — 막지 않는다).
- **동기화**: 호출·연결·완료·이탈을 네트워크 이벤트로. 드론은 각 화면이 호출한 사람 기체(SAV가 동기화하는 위치)를 따라가며 그린다. 보급은 호출한 사람 화면(기체 오너)만.

#### 무전(AWACS, `Tools/aco_voice_lines.json`의 새 줄)
- 폭격: 호출 응답("Copy your mark. Bomber inbound."), 투하("Bomb away."), 탄착 확인("Impact. Good effect on target.").
- 급유: 호출 응답("Tanker drone en route. Hold steady."), 연결("Contact."), 완료("Transfer complete. Clear to break."), 이탈("Breakaway, breakaway. Tanker is returning.").
- 문구는 키로 고르고(언어 바꾸기 대비), 음성은 AWACS 목소리(eleven_v4).

#### 구현
- **스크립트**: `ACO_DFUNC_Support`(다이얼 — 조준·호출·HUD 글자), `ACO_SupportManager`(씬에 하나 — 폭격·드론 시간표, 범위 피해, 보급, 이탈 판정, 무전), `ACO_TankerDrone`(드론 한 대 — 호스 본을 포드 출구 → 드로그 목표 2차 베지어에 늘어놓음, 길이는 펼친 포드 본 간격 합).
- **벙커버스터 탄도**: `ACO_Ordnance`를 쓰지 않고 관리자가 정해진 시간표로 그린다(모든 화면이 같은 모양 — 수평 속도는 폭격기 그대로, 높이는 등가속으로 BombFallTime 뒤 지점). 출현 → 1,500m 날아 투하(약 6.8초) → 12초 낙하. 피해는 `ACO_Ordnance.ApplySplash`와 같은 규칙(관리자 오브젝트의 `EntityControl`에 호출한 기체를 넣어 격추 점수가 호출한 사람).
- **보급(완료)**: 오너 화면이 연료·체력을 최대로 + SAV `SFEXT_G_ReFuel` 한 번(저연료 해제 알림 한 번) + 모든 화면이 `SFEXT_G_ReArm`을 `RearmRepeats`(12)번 — SAV 보급 이벤트를 연달아 부르면 오너가 매번 네트워크 이벤트를 보내서 나눴다.
- **드론 자리**: 포드 출구 = 프로브 끝 + (위 0.15, 앞 0.95) × 호스 길이(기체 기준). 드로그는 프로브 앞 대기 자리까지 풀리고, 연결하면 1.5초에 프로브로 들어가 꽂힌다(바뀜 — 예전엔 늘어진 드로그가 프로브 근처 아래에 왔다). 이탈 판정은 SAV `VertGs`·`AfterburnerOn`·기체 자세.
- **Setup Check**: 플레이어 기체 "SUPPORT 다이얼"(`ACO_PrefabBuilder.InstallSupportSlots` — 프리팹 에셋에, `Dial_Functions_R[3]`이 비어 있을 때만, 키 4는 `BindDialKey`), "지원 관리자"(`EnsureSupportManager` — 풀 4세트·드론 4대, 드론 프리팹은 없을 때만 만든다). 격납고 프리팹 판 5(SUPPORT 줄).
- **Bake**(`BakeSupport`): 다이얼 번호(`SupportIndex` = 관리자 `Supports` 순서 — 네트워크 이벤트가 이 번호로 기체를 가리킨다)·진행도·관리자·무전 연결, 빈 무전 음성 칸을 `Audio/AWACSVoiceLines/Support/`로, 상점 `CallIcons`·격납고 `SupportIcons`. 비행 HUD `Supports`.
- **무전 음성**: `Tools/aco_voice_lines.json`의 `support_*` 7줄(AWACS, eleven_v4).

### 6-143. 지원 호출 — 가디언 드론
- **개요**: 세 번째 지원 호출(6-142 구조 그대로 — 상점 SUPPORT 탭에서 호출권을 사고, 격납고 SUPPORT 줄에서 고르고, SUPPORT 다이얼로 부른다). 요격 드론 **한 대**가 내 기체 **옆 살짝 앞**(조종석에서 잘 보이는 자리)에 붙어 일정 시간 동안 **나를 노린 미사일**을 레이저로 떨어뜨린다. 공격(벙커버스터)·유지(급유)에 이어 방어 카드.
- **저장**: `CALL_GUARDIAN = 2`, 저장 키 `aco_call_guardian`(새 키), 고른 지원 값 3. 이름 `GUARDIAN DRONE`, 효과 `MISSILE DEFENSE 90s`, HUD 이름 `GD`.
- **값**(진행도 `CallPrices/CallCooldowns`, 관리자 `GuardianDuration`): 가격 8,000, 유지 90초, 쿨타임 150초(드론이 돌아간 뒤부터), 호출권은 부를 때 1장.
- **자리**: 진행 방향 프레임에서 옆 18m · 위 2m · 앞 12m(조종석에서 고개를 조금 돌리면 보이는 곳). **왼쪽/오른쪽은 부를 때마다 랜덤**(호출한 사람이 정해 이벤트에 싣는다 — 모든 화면이 같은 쪽). 급유 드론과 같은 편대 추종(기체 속도만큼 같이 가고 자리로 지수 보간, 뱅크는 따라 기움). 출현은 뒤쪽 위에서 따라붙고, 끝나면 위로 빠져 사라진다.
- **요격**: 함선 CIWS·LUNA UAV와 같은 방식 — 드론이 대공포(`ACO_AAGunSite`, 비행기는 노리지 않음 `TargetLayers` 0)이고 판정은 미사일이 한다(`InterceptProtectLayers` = 아군 항공기 25, 방어 반경 작게 — 호출한 기체 근처만). 한 번에 한 발, 반응 0.4초 + 격추 0.8초, 한 발 떨어뜨린 뒤 2초 쉼 — 일제 발사·연속 발사는 일부 뚫린다(회피·플레어는 여전히 필요). 바뀜(6-258): 반응 0.1 · 격추 0.45 · 쉼 0 · 사거리 1500m — 거의 미사일 면역, 레일건 탄은 못 막음. 레이저는 기총 레이저 부품(`ACO_NPCLaser`) — 아군 색(초록 계열). 폭탄·로켓은 막지 않는다(CIWS 규칙 그대로).
- **내구**: 무적·락온 불가(적이 노리지 않고 HUD 표적이 아니다). 그래서 SaccEntity·SaccTarget·표적 Animator가 없다(바뀜 — 대공포 바탕에서 뺀다, 요격은 `ACO_AAGunSite`만으로 된다. 이미 있는 프리팹은 Setup Check "가디언 드론 프리팹에 SaccEntity·SaccTarget이 남아 있음" [고치기]).
- **HUD 아군 표시**(6-142 폭격기·급유 드론과 같이): 나와 있는 동안 아군기처럼 파란 사각 테두리 + 이름(`ACO_TargetMarkers.Support` — Bake가 씬의 지원 관리자를 넣는다). 이름 `SUPPORT BOMBER`·`TANKER DRONE`·`GUARDIAN DRONE`(마커 칸 `Support*Label`). `SupportMinDistance`(150m)보다 가까우면 그리지 않는다 — 내 옆에 붙은 가디언·급유 중인 드론이 시야를 가리지 않게. 목표처럼 멀리서도 보인다(`ObjectiveMaxDistance`).
- **끝**: 시간이 다 되거나 호출한 사람이 내리거나 격추되면 돌아간다.
- **표시**: HUD 잔탄 줄 `GD x2`, 떠 있는 동안 `ON 64s`(남은 시간). MFD 둘째 줄도 같다. 부를 때·돌아갈 때 AWACS 무전.
- **요격 무전 없음**: 가디언이 떨어뜨린 미사일은 아군 CIWS 요격 대사(`EV_CIWS_SAVE` "아군 CIWS가 막음")를 내지 않는다 — 대공포에 `SilentIntercept` 표시를 두고, 미사일이 요격될 때 그 CIWS가 표시돼 있으면 무전을 건너뛴다(함선 CIWS는 그대로).
- **모델**: **프리팹 `ACO_GuardianDrone`**(바뀜 — 예전엔 풀마다 씬에서 만든 오브젝트): 요격 대공포 + `Model` 아래 자리 표시 상자(사용자가 바꾼다 — 레이저 포탑 `TurretYaw` 자리도 함께). 없을 때만 만든다. 풀 `Guardians/Guardian_0~3`은 이 프리팹의 인스턴스. 이미 있는 씬은 Setup Check "지원 관리자의 폭격기·가디언 드론이 프리팹이 아님" [고치기](`ConvertSupportPoolsToPrefabs` — 같은 자리·이름으로 바꾼다).
- **동기화**: 변수 동기화 없이 이벤트만.
  - `NetGuardianStart(support, caller, side, seconds)`(전원): 기체 번호·호출한 사람·쪽(±1)·남은 시간. 각 화면이 받은 순간부터 남은 시간을 세고, 드론 자리는 각 화면이 호출한 기체(SAV가 동기화하는 위치)를 따라 같은 편대 공식으로 그린다 — 화면마다 수십 cm 차이는 있어도 같은 자리.
  - `NetGuardianEnd(support)`(전원): 호출한 사람이 내리거나 격추되면 일찍 끝낸다(시간이 다 된 끝은 각 화면이 센다).
  - 늦게 들어온 사람: 호출한 사람이 `OnPlayerJoined`에서 그 사람에게 남은 시간으로 `NetGuardianStart`를 다시 보낸다.
  - 요격: CIWS 규칙 그대로 — 미사일이 모든 화면에서 같은 궤적으로 날고 각 화면이 요격을 계산하지만, **피해는 판정자(NPC 미사일 = 맞는 쪽 = 호출한 사람) 화면 결과만**. 드론 위치 차이로 드물게 다른 화면에서만 요격돼 보일 수 있다(연출 차이 — 피해에는 영향 없음).
  - 호출권·쿨타임은 호출한 사람의 진행도(PlayerData)만.
- **구현**: 관리자 `ACO_SupportManager`의 가디언 풀 `Guardians`(4대, `Guardians/Guardian_0~3` — `CreateGuardianDrone`: LUNA UAV와 같은 대공포, 판정 상자·락온 마커 없음, 초록 레이저, `SilentIntercept`). 자리 `GuardianOffset`(18, 2, 25 — 바뀜: 앞 12m였는데 더 앞으로) — x에 쪽(±1), 진행 방향 + 뱅크 프레임(뱅크를 다 따라 조종석 옆에 보인다). 출현 `GuardianStartOffset`(80, 120, −600)에서 급유 드론과 같은 접근(`ApproachSpeed` 등)으로 다가와 `GuardianJoinDistance`(25m) 안이면 `GuardianSharpness`(4)로 붙는다. 돌아갈 때 위·바깥으로 가속 `GuardianLeaveTime`(6초). **저속 선회**(추가): 드론은 `MinSpeedKt`(180kt)보다 느리게 날 수 없어, 기체가 그보다 느리면(착륙·이륙 직후·저속) 옆 자리를 떠나 기체 위 `GuardianOrbitHeight`(300m)에서 반경 `GuardianOrbitRadius`(600m)로 최저 속도 선회하며 엄호한다 — 선회 각도는 서버 시각이라 모든 화면이 같은 자리, 도는 방향은 붙는 쪽, 원심 가속만큼 기운다. 선회 중엔 방어 반경을 `GuardianOrbitDefense`(900m)로 넓혀 머리 위에서도 내 기체를 노리는 미사일을 요격한다(옆 자리로 오면 원래 60m). 기체가 `MinSpeedKt × GuardianRejoinFactor`(1.1 — 약 198kt)를 넘으면 지금 속도를 이어받아 옆 자리로 다시 붙는다. 시간(90초)은 그대로 흐르고, 선회 중에 끝나면 그대로 위로 빠진다. 판정은 모든 화면이 같은 방법(위치 차로 잰 기체 속도). Bake: 대공포 요격 목록(`BakeCiws`)에 들어가 NPC 미사일이 가디언을 본다. 지원 관리자 아래 대공포는 아군이라 ECM 대상이 아니다(`IsFriendlyUnit`). 무전 `support_guardian_call/end`.

### 6-273. 지원 호출 — 아군 편대(WINGMEN)
- 사용자 요청("아군 ai기체를 부르는 지원권 만들수있을까?" → 역할 둘 다(공대공 먼저, 없으면 지상), 2기 120초, 격추될 수 있음, 점수는 부른 사람에게 전부).
- **호출권**: `CALL_WINGMEN = 3`(저장 ID `wingmen` — 바꾸지 않는다), 5,000 CR(처음 8,000 — 바뀜 2026-11-17, 튜닝 `wingmen-8-180-1`), 쿨타임 30초(편대가 돌아간 뒤부터 — 처음 180초, 바뀜 2026-11-18, 튜닝 `wingmen-cd-30-1`), 최대 9장. 상점 SUPPORT 탭 4번째 줄 · 격납고 SUPPORT 줄 · 다이얼 HUD 이름 `WM`(떠 있으면 `ON 64s`). 아이콘 `aco_icon_sup_wingmen`(앞 테두리 기체 + 뒤 양옆 채운 기체). 저장된 배열이 3칸이면 튜닝 `wingmen-call-1`이 늘린다 — 그 전에도 가격 · 이름은 코드 기본값(공짜로 사지 않게).
- **부르기**(`ACO_DFUNC_Support.TryWingmen` → `ACO_SupportManager.CallWingmen`): 작전 중에만(`NO OPERATION IN PROGRESS`), 같은 기체로 이미 떠 있으면 `ALREADY ON STATION`, 빈 편대가 없으면 `NO FLIGHT AVAILABLE`(호출권 그대로). 부르면 호출권 1장, 무전 "Wingmen inbound. Forming up on you."
- **풀**: 지원 관리자 아래 `Wingmen` 10기(2026-11-18 8 → 10 — CIC 지역 편대 6-275 몫 한 편대 더. 두 기씩 한 편대 — 동시에 네 사람 = 플레이어 기체 4대 모두. 처음 4기 — 바뀜 2026-11-17, 사용자 "아군기 총8대로해서 모두다 부르게"). 편대 수는 풀 크기 / 2로 정해져 코드는 그대로. 프리팹 `NPC_Wingman` = `NPC_Fighter` 복사본 — 노리는 대상 적 공중(29) · 지상(30)(`AAMTargetsLayer`, SAV가 빌드 때 328개를 굽는다), 락온 마커는 아군 공중(25 — 적 전투기 · 대공포 · SAM이 노리고 플레이어 미사일은 잠그지 않는다), 체력 400, 플레이어 기총은 맞지 않는다(`SaccTarget.DisableBulletHitEvent`), 회청색 도색(`Generated/ACO_Wingman_*.mat`), 소유권 넘기기 끔. Setup Check가 없으면 만든다.
- **시작**(모든 화면 — 이벤트 `NetWingmenStart`(편대 · 다이얼 · 부른 사람 · 남은 초 · 자리 · 방향 · 새로 부름)): 부른 사람 기체 뒤 2.5km · 위 200m에 좌우 80m로 나타난다. 부른 사람이 두 기의 소유권을 가져가 계산한다(`ACO_NPCFighterNet`가 위치를 보낸다). 늦게 들어온 사람에겐 부른 사람이 남은 시간으로 다시 알린다(위치 · 생사는 동기화가 맞춘다).
- **전투**(`ACO_NPCFighterAI` 그대로 — 새 옵션은 기본 꺼짐이라 적 AI는 그대로): `AirTargetBonus` 3000m(공중 표적을 그만큼 가깝게 본다 — 3km 안의 적 전투기가 어떤 지상 표적보다 앞선다), `SkipCityVehicles`(시가지 정밀 타격의 도시 차량은 적 · 민간 모두 노리지 않는다), 공격 정원(적 디렉터) 밖, 적과 서로 간격 유지 목록이 따로(아군 편대끼리만). 체력 0인 표적은 쫓지 않는다(모든 NPC 공통 — 잔해 마커를 쫓지 않게).
- **편대 · 이탈**(`ACO_Wingman`, 오너): 표적이 없으면 부른 사람 기체 뒤쪽 옆(오른쪽 · 왼쪽 60m, 뒤 70m)으로 따라가고, 4km 넘게 멀어지면 교전을 멈추고 돌아온다. 부른 사람이 기체에 없으면(내림 · 격추 · 다른 사람이 탐) 마지막 자리 주변에서 싸운다. 180초(처음 120 — 바뀜 2026-11-17, 사용자 "생각보다 강하진 않더라")가 지나거나 작전이 끝나면 위로 빠져 12초 뒤 꺼진다. 귀환 무전 "Wingmen are bingo fuel. RTB."(시간 끝일 때만).
- **점수**: 기총(`ACO_NPCGun.CreditOwner`) · 미사일(`ACO_MissileLauncher.CreditOwner` → 쏜 기체의 오너가 판정, NPC 무기 표시 없음)의 명중을 부른 사람 화면이 판정해 `LastHitByPlayer` = 부른 사람 — 팀 점수 · 개인 점수 · 작전 기록 격파 모두 직접 잡은 것과 같다. 미사일 무전은 내지 않는다.
- **격추**: 적이 노리고 맞힐 수 있다(SaccTarget이 `ExplodeOther`로 `ACO_Wingman.Explode`). 부른 사람에게 "Wingman down!", 둘 다 떨어지면 편대 종료(쿨타임 시작).
- **아군 오폭 없음**: 플레이어 폭탄 · 로켓(`ACO_Ordnance` 범위 · 직격 · 근접 신관), 미사일 범위 · 근접(`ACO_Missile`), 벙커버스터 범위(`ACO_SupportManager`)가 아군 편대를 건너뛴다. 아군 편대와 플레이어 기체는 서로 통과(6-272와 같은 IgnoreCollision 목록).
- **표시**: HUD 마커 아군 테두리 + `WINGMAN`(`ACO_TargetMarkers.SupportWingmanLabel`, 150m보다 가까우면 안 그린다), 레이더 아군 공중(`ACO_RadarContacts.Support` — Bake).
- **무전**(AWACS, 새 음성 `Audio/AWACSVoiceLines/Support/Support_Wingmen{Call,Down,End}.mp3`, 번역 `radio.supportmanager.10~12`), 상점 문구 `prog.call/callfx/calldesc/callnote.wingmen`.
- **디버그 검토 수정**(2026-11-17, 편대 자리 배정 문제는 그대로 둠):
  - 이탈 중 사격 금지: `ACO_NPCFighterAI.HoldFire`(NonSerialized, 모든 화면) — 켜지면 표적을 놓고 미사일 · 기총을 쏘지 않는다. `StartLeave`가 켜고 `Begin` · `Finish`가 끈다.
  - 복귀 히스테리시스: 4km 넘으면 복귀를 시작하고, `ReturnFraction` 0.6(2.4km) 안으로 들어와야 다시 교전한다.
  - 격추 후 재사용: 락온 마커(아군 공중 25 층)를 `HideOnDeath`에 넣어 격추되면 꺼진다(부활 때 다시 켜진다). AI가 살아 있으면 `_dead`를 되돌린다. 새로 부르면 `MissileLauncher.ResetAmmo()`. `Finish`가 관리자 `OnWingmanGone`보다 먼저 돈다.
  - 소유권: `SendWingmenStart`는 두 기의 소유권을 먼저 가져온 뒤 이벤트를 보낸다. `_RespawnTargetHealth`는 그 사이 소유권이 넘어갔으면 다시 뺏지 않고 값만 맞춘다.
  - 동시 호출: 3초 안에 같은 편대를 두 사람이 부르면 플레이어 번호가 낮은 쪽이 갖고, 진 쪽은 남은 편대로 다시 부르거나 없으면 호출권을 돌려받는다(`ACO_PlayerProgress.RefundCall`) + `WINGMEN NO FLIGHT AVAILABLE` 경고.
  - 시작 직후 2초는 작전 진행 여부를 보지 않는다(상태 동기화가 늦게 와도 바로 끝나지 않게).
  - 기총 점수: `ACO_NPCGun` 오너 판정이 `LastHitByPlayer` · `LastHitWeaponType`을 먼저 적는다(미사일과 같다).
  - 상위 표적 재탐색(`HigherPriorityInRange`)이 체력 0인 표적을 건너뛴다(모든 NPC).
  - 적 디렉터 `Fighters`에서 아군 편대를 뺀다(Bake). 빌더: 미사일 락온 경고 끔(`SendLockWarning`), 플레어가 있으면 `Friendly`, 이미 칠한 `ACO_Wingman_*` 재질은 다시 칠하지 않는다.
  - 저장: 호출권 저장 키 범위 확인(`c < _callKeys.Length`).
- **전용 미사일**(2026-11-17 사용자 결정 — "전용 미사일로 가자"): `ACO_Missile_Wingman` = `ACO_Missile_AAM`의 프리팹 변형(겉모습 · 소리 같음). 피해 100 · 선회 60°/초 · 최고 속도 900 · 근접신관 9m(플레이어 기본 MSL, 강화 전), 플레어에는 그대로 속는다, 미사일 접근 경고 없음. 적 전투기는 신참 · 베테랑 2발, 에이스 3발. 발사 조건(4발 · 1.5초 · 재장전 20초 · 300~2000m · 15°)과 점수는 그대로. 빌더 `BuildWingmanMissile`이 없으면 만들고, 있으면 값만 다시 넣는다(GUID 유지).
- **기체 모델 · 도장**(2026-11-17): 사용자가 프리팹 모델을 `Jet_02`(CartoonMilitaryModelPack)로 바꿨고, 등급별 모델 목록은 비웠다(항상 같은 모습). 원본 FBX · 텍스처는 그대로 두고 `Tools/aco_wingman_jet.py`(Blender)가 만든다:
  - `bake`: UV를 다시 편다(Smart UV, 섬 크기 = 3D 면적 비례). 위치 · 법선 · 원본색 · AO · 면 구분(캐노피 / 흡입구 · 노즐 — 원본 텍스처의 면 가운데 색)을 굽고, 메시를 `Models/Wingman/ACO_WingmanJet_Mesh.json`으로 쓴다.
  - `paint`: 3D 위치 기준으로 칠한다(섬 경계에서 끊기지 않음) → `ACO_WingmanJet_Albedo.png`(2048). 윗면 회청 2색 위장 · 아랫면 옅은 회색, 레이돔 · 눈부심 방지 판, 패널 라인(동체 이음매 · 점검 해치 · 날개 앞전 플랩 · 플랩/에일러론 경첩 · 리브 · 방향타 — 날개 · 꼬리 앞전 · 뒷전은 직선으로 맞춤), 날개 끝 · 꼬리 끝 남색 띠, 편대등, 원형 표식(왼날개 윗면 · 오른날개 아랫면 — 가공), 수직꼬리 바깥 `WM`, 기수 옆 `201`, 구조 표시, 캐노피 유리 · 테, 흡입구 · 노즐, AO. 표식은 모두 가공.
  - Unity: `BuildWingmanPrefab`이 모델 아래 `Jet_02_Body`를 찾아 JSON으로 메시 에셋 `ACO_WingmanJet.asset`(x 반전 · 0.1배 · 감기 뒤집기 — 원본 꼭짓점과 오차 0)과 재질 `ACO_Wingman_Jet.mat`(Standard, 회청색 곱하기 제외)을 넣는다. 삼각형 수는 원본과 같다(902).
- **플레어**(2026-11-17, 사용자 "윙맨에 플레어좀 붙여줘라" → 확률 60%): 적 전투기의 플레어 장치는 Setup Check가 씬에서 붙이는데 아군 편대 풀은 그 검사 밖이라 플레어가 없었다. 빌더가 `NPC_Wingman` 프리팹에 `ACO_FlareDispenser`를 넣는다 — 아군 표시(`Friendly`, 무전은 아군 플레어 대사), 출격마다 6회(AI 스폰 때 `ResetSalvos`), 확률 60%(아군 편대는 항상 베테랑이라 `VeteranFlareChance` — 신참 · 에이스 값도 0.6), 반응 1,500m · 쿨타임 3초(장치 기본값), 나오는 자리 `Flares` 파티클을 Jet_02 꼬리 배 아래(로컬 0, −1, −7.5)로. 이탈 중에도 뿌린다.
- **그대로 두기로 한 것**(사용자 결정):
  - 레일건 포대(`ACO_MiniRailgun`)는 가장 가까운 표적을 따라 아군 편대도 겨누지만, 피해는 플레이어 기체만 받는다(아군 편대는 맞지 않음).
  - 대공포 · SAM은 아군 편대만으로는 깨어나지 않는다(사람이 탄 기체만 깨운다).
  - 6-272 충돌 끄기는 세워 둔 빈 기체에도 적용된다.

**수정 기록** — 아래는 버그 고침 · 값 조정 · 정리 기록이다.

### 6-258. 가디언 드론 요격 강화 — 거의 미사일 면역, 레일건은 못 막음
- 사용자 지적("가디언 드론 성능을 좀 높이자, 거의 미사일 면역이 될 정도로. 유료치곤 성능이 별로 … 레일건 탄은 아주 빠르니까 레일건은 요격 못 할 정도로"): 예전(6-143)은 반응 0.4초 + 격추 0.8초 뒤 2초 쉼이라 약 2.8초에 한 발 — 연달아 두 발이면 둘째가 뚫렸다.
- 값(가디언 프리팹의 `ACO_AAGunSite` — Setup Check 튜닝 guardian-intercept-2, 빌더 `ACO_PrefabBuilder.Guardian*`(ACO_SupportBuilder.cs)도): 반응 0.1초, 격추 0.45초, 쉼 0초, 사거리 1200 → 1500m(미사일이 CIWS를 찾는 거리 1700m 안). 방어 반경 60m · 가격 8,000 · 90초 · 쿨타임 150초는 그대로.
- 레일건은 따로 막지 않는다 — 속도로 갈린다: 레일건 탄(LUNA · MR. S, 4000m/s)은 사거리 1500m를 0.375초에 지나 격추(0.45초, 쉬다 처음이면 0.55초)를 못 채운다. 일반 미사일 600m/s는 사거리 안 2.5초 동안 5발, VLS 900m/s 3발, VLS+ 1200m/s 2발까지. 랜스 소형 레일건은 포탄(요격 대상 아님)이라 원래 못 막는다. 폭탄 · 로켓 · 기총도 그대로 못 막는다.

### 6-289. 아군 편대 플레어 무전 끔 (`ACO_FlareDispenser.RadioCallout`, 프리팹 수치 `wingman-flare-quiet-1`)
- **사용자 보고(2026-11-18)**: "윙맨 공격받을 때 수송기 공격받는 대사랑 플레어 대사가 나오는 것 같은데 원인 좀 찾아줘" → 원인 설명 · 안(A 끄기 / B 전용 대사) → "그냥 지금은 윙맨 대사를 빼자".
- **원인**: 6-274에서 윙맨 플레어 장치를 아군(`Friendly`)으로 달아, 플레어를 뿌리면 무전 "아군 플레어"(EV_ALLY_FLARE)가 났다. 이 상황의 대사 둘("Missile..! Flare! Flare!", "Countermeasures away - we're evading!")은 호위 수송기용 — 화자 TRANSPORT, 수송기 목소리(`Transprot_Flare`, `Transprot_Flare2`) — 라 윙맨이 수송기처럼 들렸다. 씬 대사 표 자체는 맞다. 수송기 피격 대사("Transport under attack!" 등)는 호위 페이즈 수송기 체력이 줄 때만 나온다(윙맨과 무관).
- **수정**: 플레어 장치에 `RadioCallout`(기본 켬)을 더하고, 아군 편대(빌더 · 프리팹 · 씬 편대 10기)만 끈다. 플레어 연출 · 소리 · 미사일 유인은 그대로. 호위 수송기 · 적 플레어 대사는 그대로.
- 나중에 윙맨 전용 플레어 대사(화자 WINGMAN, 아군 목소리)를 넣으려면 새 상황을 만들고 `RadioCallout`을 다시 켠다.

## 기체 기능

### 6-21. 좌석 눈높이 재조정 ✅ (`ACO_SeatRecenter`, SAV 확장, 로컬 전용)
- VR에서 탑승 중 **점프 버튼 한 번 = 좌석 재조정**, **두 번(0.3초 안) = 내리기**(SAV `SaccEntity.DoubleTapToExit`). 한 번 누른 뒤 0.3초 동안 두 번째 입력이 없을 때만 재조정한다.
- 재조정 = SAV `SaccVehicleSeat`가 탈 때 하는 보정 그대로(높이·앞뒤를 `TargetEyePosition`에, VR이면 방향을 `RotationCalibrationTarget`에, 1~2초). SAV 파일은 그대로 — private `CalibratedY/Z/Yaw`, `AdjustTime`을 `SetProgramVariable`로 되돌리고 `SeatAdjustment()`를 부른다. 탄 직후 보정이 아직 돌고 있으면 겹치지 않게 무시(안내만). SAV가 변수 이름을 바꾸면 경고 한 번 남기고 아무것도 안 한다.
- 안내: 점수 HUD의 `NoticeText`(`ACO_ScoreHUD.ShowNotice`, 미션 상태와 상관없이 2.5초) — "SEAT RECENTERING / SIT UPRIGHT AND LOOK STRAIGHT AHEAD", 보정 중이면 "SEAT ADJUSTING...".
- 셋업: Bake가 강화 확장이 있는 기체(플레이어 기체)마다 확장을 넣어 `ExtensionUdonBehaviours`에 등록하고 `DoubleTapToExit`를 켠다, 점수 HUD에 안내 글자가 없으면 만들고 연결한다. 셋업 검사에도 항목. SAV 메뉴의 Double Tap To Exit 토글을 연결해 뒀다면 플레이어가 끌 수 있다(끄면 점프 한 번에 내린다 — 재조정은 동작 안 함).
- 에디터(ClientSim)에서는 SAV 좌석 보정 자체가 돌지 않는다 — VRChat VR에서 확인.

### 6-27. 기체 자동화(자동 캐노피 / 기어·후크 연동 / 리스폰 복구) ✅ (`ACO_VehicleAutomation` — `Scripts/Vehicle`, 셋업 메뉴 `Editor/ACO_VehicleAutomationSetup`)

- 한 번 지웠다가 다시 들였다(내용 그대로). 자동 캐노피(움직이거나 캐터펄트면 닫고, 지상에서 멈추면 2초 뒤 열기), 기어·후크 연동(공중에서 기어를 따라 후크, 지면 3초면 후크 올림), 리스폰 복구(다시 나타난 뒤 폭발 클립이 끈 오브젝트를 켜고 `Animator.Rebind()` — 기체 애니메이터에 리스폰 애니메이션을 넣었다면 `RebindOnRespawn`을 꺼도 된다). 셋업: `ACO → Player Vehicle → Add Auto Canopy + Gear-Hook Link to Selected Vehicles`(기체 아래 오브젝트 + 확장 목록, 캐노피·후크를 다이얼에서 뺄지 선택). 셋업 스크립트는 UnityEditor를 쓰므로 반드시 Editor 폴더에 둔다(빌드 실패 방지).

### 6-83. 스로틀 위치 표시, 지상 기어 잠금, 갑판 택싱 제한

- **스로틀 위치**: 엔진 출력 막대 왼쪽의 `>`가 `ThrottleInput`(목표 출력)을 가리킨다. 막대는 실제 출력이라 `>`를 뒤따라간다. 조종사에게만 보인다.
- **지상 기어 잠금**: `ACO_VehicleAutomation`이 `Taxiing` 동안 `DFUNC_Gear.DisableGearToggle`을 올린다. 갑판뿐 아니라 모든 지면에 적용한다. SAV의 `AllowToggleGrounded`를 끄면 동체 착륙 뒤 기어를 내릴 수 없어(지면 레이 검사) 쓰지 않았다.
- **갑판 택싱 제한**: 갑판(`ACO_PlayerProgress.SafeZones`) 위에 닿아 있고 `DeckTaxiSpeed`(2.6m/s, 약 5kt — 사용자 요청으로 낮춤, 예전 10m/s · 약 19kt, Setup Check `deck-taxi-5kt-1`) 이하이면 제한이 걸려 `FixedUpdate`에서 수평 속도를 그 값으로 묶는다. FA-18의 충돌 사망 속도(30m/s) 아래이고, 스로틀은 건드리지 않아 `>`와 조종사 입력이 그대로 남는다. `ThrottleOverride`는 `PlayerThrottle`까지 덮어써서 쓰지 않았다.
- **걸리지 않는 경우**: 캐터펄트에 걸린 동안, 제한보다 빠른 채로 갑판에 닿은 경우(착함 실패 뒤 재이륙), 비행장 활주로. 갑판에서 활주 이륙은 할 수 없고 캐터펄트로만 뜬다.

### 6-154. 내 기체 피격음 — 금속판에 총알 4종
- SaccFlight 기본 `Hit.wav` 하나 대신 ElevenLabs 효과음(`Tools/aco_sfx_gen.py` — 얇은 금속판에 맞는 짧고 밝은 깡 + 작은 덜그럭, 조종석에서 듣는 느낌) 4개(`Audio/SFX/ACO_BulletHit_0~3`, 같은 설명으로 네 번 뽑은 변형). `SAV_SoundController.BulletHit`에 4개를 넣으면 SAV가 맞을 때마다 하나를 무작위로, 음높이 0.8~1.2배로 튼다.
- 설치: Setup Check `bullet-hit-sound-1` — 기체 프리팹(Pit-bool)의 첫 피격음 오브젝트를 본떠 3개를 복제하고 클립을 넣는다. 씬 인스턴스가 BulletHit 배열을 덮어쓰면 경고(Revert).

### 6-179. 하중 · 경고음 정리와 기동성 강화 하이알파 해금
- **G 손상 끔**: 플레이어 기체 SAV `GDamage` 0(몇 G든 손상 · 파괴 없음), `MaxGs` 52(이제 강화 하중 상한 계산에만 — `MaxGs − 2` = 50). 최대 50G는 리미터가 막는다. 리미터는 조종석에서 끌 수 없다(`DFUNC_Limits`가 다이얼 · 키보드에 없다 — 늘 켜짐).
- **G 리미터**: 시작 = 한계 − 10G(30 → 40G). 예전 5G 폭(35 → 40)은 고속에서 입력이 0 ↔ 100%를 오가며 걸렸다 풀렸다 했다. 기동성 강화 하중 보너스 +10G(`LimiterGBonus`) — 최대 단계 40 → 50G. 밀기(-1G)는 그대로.
- **경고음**: 조종석 실속음(`StallTone`) · 받음각 삐(`AoAWarning`) · G 손상음(`GDamageWarning`)은 AudioSource를 꺼 둔다. G 경고음은 ±30G를 넘으면 끊김 없이(예전엔 20 ~ 40G 경고음 / 40G부터 손상음이라 40G 근처에서 둘이 번갈아 났다). 원본 클립(`Pit-bool/FA-18/Animations/FA-18F_Gs.anim` — 다른 FA-18 프리팹도 쓴다)은 두고 복사본 `Generated/ACO_FA18_Gs.anim`을 오버라이드 컨트롤러 `Generated/ACO_FA18.overrideController`로 이 기체에만. STALL 음성 경고(`ACO_VoiceWarning`, 실속각의 90%)는 그대로 — 하이알파 중에도 PSM 경고로 울린다. HUD는 ACO 자체 HUD라 상관없다.
- **하이알파 해금**(`ACO_VehicleUpgrades` — 칸 배열 `HighAlphaLevels` · `HighAlphaAoALimit` · `HighAlphaStall` · `HighAlphaControl` · `HighAlpha{Pitch,Yaw,Roll}Tvc`, 그 단계 이상이면 그 칸, 내리면 되돌린다):

  | 단계 | 리미터 받음각 | SAV 실속각 | 실속 뒤 피치 조종력 | TVC 피치 / 요 / 롤 |
  |---|---|---|---|---|
  | 1 ~ 7 | 지금처럼(+5° × t, 실속각 80%까지) | 25° | 0.2 | 0 / 0 / 0 |
  | 8 | 40° | 30° | 0.4 | 0.3 / 0 / 0 |
  | 9 | 55° | 33° | 0.5 | 0.45 / 0.2 / 0.15 |
  | 10 | 제한 끔(`HighAlphaAoALimit` 0 — 하중 제한은 그대로) | 35° | 0.6 | 0.6 / 0.4 / 0.3 |

  리미터 한계가 실속각보다 커서 8단계부터 실속 영역까지 당길 수 있다(양력 · 조종력이 줄어 속도가 떨어진다 — PSM의 대가, STALL 음성은 실속각 90%부터). 실속각을 리미터만큼 올리지 않는 건 고받음각에서도 속도가 안 떨어지는 "공짜 선회"를 막으려고. 롤 TVC는 세운 채 몸을 굴려 방향을 트는 기동용(롤은 리미터에 안 걸리고 기동성 강화로 이미 세지므로 낮게).
  SAV TVC(`PitchThrustVecMulti` 등)는 추력 크기가 아니라 엔진이 켜져 있으면 속도 · 받음각과 상관없이 남는 최소 조종력이다. SAV는 엔진을 켤 때 TVC를 `*Start` 값으로 되돌리므로 그 값도 같이 바꾼다(`SetProgramVariable`). 수치는 출발점 — 비행해 보며 맞춘다.
- 강화 설명(`prog.updesc.mobility`, 한 · 영 · 일)에 "후반 단계에서 PSM이 가능해진다"를 두루뭉술하게 적었다(정확한 단계 · 각도는 쓰지 않는다).
- **상세 칸**(격납고 · 브리핑실 강화 탭, 기동성 줄): `NOW +21% > NEXT +24%` 아래에 `받음각 한계 17.5° > 40°`, `최대 하중 47G > 48G` 두 줄(최대 단계면 지금 값만, 10단계는 `제한 없음 (PSM)`). 받음각 한계가 크게 뛰는 단계(하이알파 · 해제)는 다음 값을 노랑으로. 값은 상점에 적어 두지 않고 기체 강화 스크립트(`ACO_VehicleUpgrades.GetAoALimitAt` · `GetGLimitAt` — 적용과 같은 계산)로 계산한다 — Bake가 `ACO_Shop.MobilityPreview`에 씬의 첫 플레이어 기체를 넣는다. 번역 키 `shop.detail.aoa` · `aoa1` · `glimit` · `glimit1` · `aoaoff`.
- Setup Check `g-limit-psm-1`이 기체 프리팹 값 · 소리 · 오버라이드 컨트롤러를 넣는다(씬 인스턴스 덮어쓰기는 지운다).

### 6-272. 플레이어 기체끼리 기총 피해 · 충돌 끄기
- 사용자 요청("건이나 무유도무기로 팀킬가능해?" → "막아줘, 그리고 가능하다면 기체끼리 충돌도 끄고싶은데").
- 조사: 무유도 폭탄 · 로켓(`ACO_Ordnance`)은 직격 · 범위 모두 `SaccTarget`(NPC 체력)에만 주고, 유도 미사일은 락온 후보(`Targets`)에 플레이어 기체가 없어 원래 팀킬이 없다. 기총만 SAV 방식(탄 파티클 → 맞은 기체 `SaccEntity.OnParticleCollision`)이라 아군 기체에 들어갔다.
- **기총**: 플레이어 기체(F/A-18E 프리팹)의 `SaccEntity.DisableBulletHitEvent`를 켠다(튜닝 `player-gun-friendly-off-1`). 플레이어 기체가 파티클로 받는 피해는 아군 기총뿐이었다 — 적 기총 · 대공포(`ACO_NPCGun`) · 레일건 · 미사일은 `WeaponDamageVehicle` 직접 피해라 그대로, 보급(`SaccResupplyTrigger`)은 트리거라 영향 없음. 적 전차 탄 파티클(보이기용)이 기체에 닿으면 SAV 기본 피해 10이 한 번 더 들어가던 것도 같이 사라진다.
- **충돌**: `ACO_VehicleUpgrades`가 탑승 중 `PlayerIgnoreInterval`(1초)마다 `PlayerIgnoreDistance`(1500m) 안의 다른 플레이어 기체(`OtherPlayerVehicles`, Bake가 채운다)와 충돌 콜라이더 쌍을 `Physics.IgnoreCollision`으로 끈다. NPC 공중 유닛과 같은 규칙 — 충돌 데미지는 조종사(오너) 화면에서 계산하므로 각자 자기 기체만 건다. 주기적으로 다시 거는 건 상대가 격추 · 부활하며 콜라이더를 껐다 켜면 무시 상태가 풀리기 때문. 기총 · 미사일 · 지형 · 갑판 충돌은 그대로.

**수정 기록** — 아래는 버그 고침 · 값 조정 · 정리 기록이다.

### 6-254. LAUNCH 직후 기체가 앞으로 밀려 나가던 것 — 엔진 출력 · 속도 지우기, 기어 즉시 내리기
- 사용자 지적("물에 빠진 비행기를 같은 사람이 LAUNCH로 다시 탔을 때 스폰하자마자 앞으로 날아간다 … 공중에서 가속을 넣은 채 내린 뒤에도 생길 수 있다"): SAV는 내릴 때(EngineOffOnExit) 엔진만 끄고 스로틀 입력만 0으로 한다 — 엔진 출력(`EngineOutput`)은 꺼진 뒤 천천히 줄어(F/A-18: AccelerationResponse 2.5 × EngineSpoolDownSpeedMulti 0.1 → 반감기 약 4초) 그동안 추력이 남는다. LAUNCH(`ACO_GameFlow._LaunchMove`)는 SAV 리스폰을 거치지 않고 갑판으로 옮겨 속도만 0으로 하므로 남은 출력이 그대로 — 격추 · 탈출 5초 뒤 격납고로 와서 바로 누르면 출력이 수십 %. 탈 때 SAV가 엔진을 다시 켜면 그 출력에서 줄어들며 밀어낸다. 또 LAUNCH는 기어를 내리지 않아, 기어를 올린 채 내린 기체는 기어가 접힌 채 갑판에 놓였다(SAV는 기어가 올라가 있으면 땅 감지를 꺼 공중으로 보고, ACO 갑판 택싱 제한도 걸리지 않는다).
- 고침(`ACO_VehicleAutomation.SFEXT_O_VehicleTeleported` — LAUNCH가 옮긴 직후 보내는 신호, 오너 화면): 조종사가 타고 있지 않으면 엔진 출력 · 스로틀 입력 · 조종사 스로틀 0, SAV `CurrentVel` · `LastFrameVel` 0(탈 때 SAV가 기체 속도를 CurrentVel로 덮어쓴다), 강체 속도 · 회전 속도 0, 애프터버너가 켜져 있으면 모두의 화면에서 끔(`SetAfterburnerOff`), 기어가 올라가 있으면 모두의 화면에서 즉시 내림(DFUNC_Gear의 리스폰 처리 — `SetGearDown` + `instantgeardown`). 연료 · 체력 · 탄약은 그대로(LAUNCH는 리스폰이 아니다). 엔진 출력은 동기화 값이라 다른 화면의 소리 · 불꽃도 따라온다.

### 6-295. PSM 중 조작 뒤집힘 끔 (`ACO_VehicleUpgrades.ApplyHighAlpha`)
- **사용자 보고(2026-11-19)**: "PSM 할 때 조작이 반대가 되는 것 같던데 이유가 뭘까?" → 원인 설명 → "그냥 기본적으로 뒤집히지 않게 하자".
- **원인**: SAV `SetRotInputs`는 기체가 기수 반대로 움직이면(AirVel · forward < 0 — 속도 기준 받음각 90° 넘음, 코브라를 수직 넘게 세우거나 꼬리 미끄러짐) 피치 · 요 · 롤에 `Reversing*StrengthZero`를 곱한다. 이 값은 SAV Start에서 그 축 TVC가 0이면 −`Reversing*StrengthMulti`(−2 · −2.4 · −1.6), 아니면 1로 한 번만 정한다. F/A-18E는 기본 TVC 0이라 음수로 정해졌고, 하이알파 해금(6-179)이 나중에 TVC를 켜도 이 값은 그대로라 PSM 중 받음각 90°를 넘는 순간 조작이 반대로(더 세게) 걸렸다.
- **고침**(SAV 수정 없음): 기체 강화를 적용할 때(탑승 — `ApplyHighAlpha`) 단계 · 축과 상관없이 `Reversing{Pitch,Yaw,Roll}StrengthZero`와 `…Start`(엔진을 켤 때 SAV가 되돌리는 값)를 1로(`SetProgramVariable`). 뒤로 미끄러져도 조작 방향은 그대로, 세기는 앞으로 갈 때와 같다.

## 항모 갑판·캐터펄트·갑판 요원

### 6-26. 캐터펄트 — 풀스로틀 유지 사출 ✅ (`ACO_DFUNC_Catapult`, SAV DFUNC_Catapult 대체, `ACO → Player Vehicle → Replace Catapult on Selected Vehicles`)

- SAV `DFUNC_Catapult`를 복사해 같은 방식(물리는 지점 = 이 오브젝트, BoxCollider 트리거, 캐터펄트 레이어 24, 정렬·묶기·네트워크 이벤트·애니메이터 `launch`/`oncatapult`·"speed=" 이름 규칙·사출 속도/각속도)으로 동작한다.
- **풀스로틀 사출**: 캐터펄트에 걸린 채 `ThrottleInput` ≥ `FullThrottleThreshold`(0.95)를 `FullThrottleHoldTime`(2초) 유지하면 사출(중간에 내리면 다시 센다). SAV의 AutoLaunch_FullThrottle은 정확히 1만 보고 트리거 사출을 껐다 — 여기서는 `AllowTriggerLaunch`(다이얼 선택 후 트리거·데스크톱 키)도 함께 된다.
- **표시(선택, 조종사 화면)**: `AttachedObjects`(걸려 있는 동안), `HoldObjects`(풀스로틀 유지 중), `HoldFill`(X 스케일 = 진행도, 피벗 왼쪽 끝).
- **교체 메뉴**: 선택한 기체마다 DFUNC_Catapult가 있는 오브젝트에 새 컴포넌트를 붙여 값(SAVControl·다이얼 표시·소리·각도·레이어·기어·애니 트리거·정렬)을 옮기고, SaccEntity의 Dial_Functions_L/R·ExtensionUdonBehaviours에서 바꾼 뒤 옛 컴포넌트를 지운다. SAV AutoLaunch_FullThrottle이었으면 그 지연을 유지 시간으로(최소 1초). SAV 폴더는 건드리지 않는다.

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

### 6-229. 갑판 점검요원 걸음 — 디딤 순서 · 템포 · 돌고 나서 걷기 (`ACO_CatapultCrew`, `ACO_CrewBuilder` 클립 판 9)
- 사용자 요청("데크크루들 움직임이 어색한데 네가 보고 한번 고쳐줘봐").
- **디딤 순서**: 걷기 클립의 지나가는 자세(2 · 4번째 키)가 거꾸로였다 — 왼발을 앞에 디딘 뒤 그 왼발로 서야 하는데 오른발로 서고 왼발이 흔들려, 디딘 발이 미끄러졌다. `WalkPose(true,false)` · `WalkPose(false,false)` 순서로 바로잡았다(플레이에서 발 뼈를 재 확인 — 디딘 발은 낮게 뒤로, 흔드는 발은 들려 앞으로).
- **템포**: 몸은 `CheckWalkSpeed` 3.2m/s로 가는데 클립의 디딘 발은 약 1.75m/s로 뒤로 가 발이 미끄러졌다. 빠르기를 2.2m/s로 내리고(Setup Check `crew-walk-1`), 걸음을 두 걸음 0.68 → 0.54초로 빨리 해 디딘 발도 약 2.2m/s(날개 밑을 숙여 바삐 걷는 느낌).
- **덜 뻣뻣하게**(사용자: "모션이 뒷걸음질 치는것같고, 전체적으로 뻣뻣해" — 뒷걸음 느낌은 위 디딤 순서 탓): 숙임 38 → 26도(무릎은 굽힌 채 — 날개 밑을 지난다), 두 팔을 앞으로 내민 채 굳어 있던 것을 다리와 엇갈려 흔든다(앞으로 간 팔은 팔꿈치를 더 굽힌다 — 손이 약 0.3m 오간다), 디딜 때 가슴을 8도 같이 비튼다(`CrewPose.Twist`). 클립 판 9.
- **돌고 나서 걷기**: 경유점마다 방향이 크게 바뀌는데 돌면서 제 빠르기로 움직여 옆 · 뒤로 미끄러졌다. 가야 할 쪽에서 25도 안이면 제 빠르기, 80도 넘게 틀어져 있으면 제자리에서 돌기만 하고, 그 사이는 비례해 줄인다(`Walk`).

### 6-230. 갑판 요원 앉기 · 슈터 신호를 덜 딱딱하게 (`ACO_CrewBuilder` 클립 판 10)
- 사용자 요청("앉을때랑 슈터의 움직임도 너무딱딱해").
- **전환 시간**: 모든 상태로 0.2초였다 — 서 있다 무릎을 꿇으면 툭 떨어졌다. 꿇기 · 앉기 · 엄지 0.45초, 대기로 돌아갈 때 0.4초, 발함 신호 0.3초, 걷기 0.15초, 나머지 0.25초(`CrewTransition`). 컨트롤러에 이미 있는 전환도 시간만 맞춘다(클립을 바꿔 끼운 것은 그대로).
- **앉아 있기**(유도요원 Sit): 굳은 한 자세 → 5.2초 주기로 숨쉬듯 들썩이며 고개와 가슴을 좌우로 천천히 돌려 둘러본다.
- **슈터 스로틀 업**: 오른팔만 돌던 것 → 몸이 원을 따라 숙이고 비틀며, 왼팔은 기체 쪽으로 반쯤 든다. **지적확인**: 가리킬 때 몸 · 고개가 같이 끄덕이고 가슴이 가리키는 쪽으로 조금 돈다.
- **발함 신호**: 서 있다 바로 꿇던 것 → 반쯤 숙인 자세(0.3초)를 거쳐 꿇고(0.65초), 고개 ±38도 · 가슴 ±12도로 크게 살핀 뒤, 팔을 뒤로 당겼다(2.0초) 뻗으며 앞으로 깊이 숙였다가(24도) 조금 돌아와(16도) 버틴다. 클립 3.0초(사출 신호 SignalTime 2초 뒤 사출 — 숙이는 동안 사출된다).
- **엄지**: 올린 채 굳던 것 → 살짝 더 올렸다 돌아오며 유지.

### 6-231. 슈터 발함 신호 = 런지 (`ACO_CrewBuilder.LungePose`, 클립 판 11)
- 사용자 요청(실제 슈터 사진 3장 — "자세를 이런느낌으로 좀더 역동적이게"). 6-230의 무릎 꿇기 신호를 바꾼다.
- 순서(3.0초, 사출은 신호 2초 뒤): 서서 고개 ±42도 · 가슴 ±14도로 앞뒤를 살핌(0.35 · 0.75초) → 앞 보기(1.05) → 런지로 낮게 내려가 오른손으로 앞 갑판을 짚음(1.45, 숙임 50도) → 오른팔을 사출 방향으로 곧게 뻗으며 쏠림(1.8, 36도) → 버팀(2.15~3.0, 28도, 고개를 들어 기체를 본다).
- 런지: 앞(오른)다리 허벅지를 거의 수평으로 굽히고 정강이는 세운다, 뒷(왼)다리는 뒤로 길게 뻗는다. 바뀜(6-233 — 사용자: "런지 더 깊게 거의 완전히 앉듯이"): 앞 허벅지를 수평보다 조금 아래까지, 무릎이 발보다 앞으로 나오게, 뒷다리는 더 낮게 길게 — 엉덩이가 거의 갑판 가까이 내려간다. 왼손은 앞 무릎 위, 가슴은 오른 어깨가 앞으로 12도 비튼다.

### 6-232. 점검요원 버티기 · 유도요원 쪼그려 앉기 — 후폭풍 대비 (`BracePose` · `SquatPose`, 클립 판 12)
- 사용자 요청(실제 갑판 사진 4장 — "다른 크루도 자연스럽게 … 이런느낌으로 앉거나 후폭풍에 대비하게").
- **점검요원 엄지**(점검 뒤 제자리에서 사출까지): 무릎 꿇고 팔을 50도 드는 자세 → 오른다리를 깊게 굽히고 왼다리를 옆뒤로 길게 뻗어 낮게 버티며, 왼손은 갑판을 짚고 오른팔은 곧게 위로 뻗어 엄지를 든다. 몸을 40도 숙이고 고개를 들어 기체를 본다. 꿇은 자세에서 0.45초에 내려가고 2초 동안 한 번 들썩인 뒤 버틴다.
- **유도요원 앉기**(준비 ~ 사출): 무릎 꿇기 → 두 발을 벌리고 낮게 쪼그려 팔뚝을 무릎에 얹고 몸을 앞으로 숙여 기체를 본다. 6-230의 숨쉬기 · 둘러보기는 그대로.

### 6-233. 런지 · 버티기를 실제로 낮게 — 아바타 다리 한계에 맞춘 다리 모양 (클립 판 21)
- 사용자 요청("런지 더 깊게 거의 완전히 앉듯이"). 다리 방향만 더 숙여서는 엉덩이가 0.75~0.9m에서 안 내려갔다 — 플레이에서 뼈 높이를 재 원인을 찾았다.
- **원인**: 갑판 요원 아바타(DCS, 기본 근육 한계)는 허벅지를 뒤로 약 36도까지만 뻗는다. 뒷다리를 곧게 길게 뻗게 하면 뒷발이 먼저 갑판에 닿아 몸 전체를 들어 올렸다. 골반을 앞으로 기울이면(`CrewPose.HipPitch` — 남겨 둠, 지금은 0) 앞 허벅지 굽힘 한계를 먼저 써 버려 오히려 높아졌다. 아바타 한계를 늘리는 것은 산 모델(EEI)의 아바타 설정을 바꾸고 모든 동작 값이 함께 변해 하지 않았다.
- **슈터 런지**(`LungePose`): 앞다리는 쪼그려 앉기처럼 — 허벅지를 조금 벌려 수평에 가깝게, 무릎이 발보다 앞(정강이 방향은 무릎 → 발이라 z가 음수). 뒷허벅지는 한계까지 뒤로, 뒷정강이는 거의 수평으로 뒤로 눕혀 무릎이 낮게. 엉덩이 약 0.69m, 앞발은 갑판에.
- **점검요원 버티기**(`BracePose`): 슈터 런지를 좌우로 뒤집은 다리(왼다리 앞, 오른다리 뒤 — 참고 사진 2의 녹색 요원), 몸을 55~59도 숙여 왼손이 갑판 가까이(0.4m), 오른팔은 위로 엄지. 엉덩이 약 0.69m. 예전 판(왼다리를 옆으로 뻗기)은 다리 벌림 한계로 0.9m에서 멈췄다.
- **유도요원 쪼그려 앉기**: 엉덩이 약 0.53m(바뀌지 않음).

### 6-234. 유도요원 앉기 = 런지 (`SitLungePose`, 클립 판 22)
- 사용자 요청("유도요원도 런지하듯 앉는걸로하자"). 6-232 · 6-233의 쪼그려 앉기를 바꾼다.
- 다리는 슈터 런지와 같다(오른다리 앞 깊게, 왼다리 뒤로 길게 — 엉덩이 약 0.69m). 오른팔뚝은 앞 무릎에 얹고 왼손은 옆 갑판을 짚으며, 몸을 34도 숙이고 고개를 들어 기체를 본다. 숨쉬기 · 둘러보기(6-230)는 그대로.

### 6-235. 슈터 지적확인 — 다리는 서 있고 상체 · 고개 · 손짓만 (`ACO_CatapultCrew.PostLateUpdate`, 클립 판 23)
- 사용자 요청("슈터 지적하는것도 너무딱딱해, 자연스럽게 다리를 살짝벌리고 서서 고개랑 상체 손짓으로만 움직이는게 더 자연스럽지 않아?").
- 예전: 요원을 한 명씩 가리킬 때마다 스크립트가 몸 전체(발까지)를 그 요원 쪽으로 돌렸다 — 제자리에서 빙빙 도는 것처럼 보였다.
- 이제: 몸(루트)은 지적확인 전 바라보던 조종석 쪽 그대로. 애니메이션이 자세를 쓴 뒤(`PostLateUpdate`) 허리 30% · 가슴 40% · 고개 30%로 나눠 요원 쪽으로 비튼다(최대 `PointTwistMax` 110도, `PointTwistRate` 300도/초 — 끝나면 같은 빠르기로 정면으로). 뻗은 팔은 가슴에 달려 있어 같이 따라간다. 동기화 없음(각자 화면에서 같은 계산).
- 동작(`CrewPoint`): 다리를 어깨너비로 벌리고 무릎을 살짝 굽혀 선다, 오른팔을 굽혔다가 뻗으며 끊어 가리키고(0.16초) 몸 · 고개가 같이 끄덕인다. 0.6초(요원 한 명 PointEachTime)마다 되풀이.

**수정 기록** — 아래는 버그 고침 · 값 조정 · 정리 기록이다.

### 6-216. 갑판 택싱 10노트 (`ACO_VehicleAutomation.DeckTaxiSpeed` 5.14, Setup Check `deck-taxi-10kt-1`)
- 사용자 요청("항모 택싱속도 10노트로 바꿔주고"). 6-83의 갑판 택싱 제한 2.6m/s(약 5노트) → 5.14m/s(10노트). 스크립트 기본값 · 튜닝 상수(`ACO_PrefabTuning.DeckTaxiSpeed`)도 같이. 플레이어 기체 프리팹(FA-18E Main_ACO)에 넣었고 씬 기체 4대가 따라온다(덮어쓴 값 없음).

### 6-242. 캐터펄트 JBD가 올라간 채로 남던 것
- 사용자 지적("캐터펄트의 JBD가 올라간 채로 보이는 경우가 있다"): JBD는 그 캐터펄트에 걸린 기체(`OnCatapult`)가 있는 동안 올라간다. 걸린 채 폭발하면 SFEXT_O_Explode(조종사 화면)만 걸림을 풀어, 다른 사람 화면에서는 계속 걸림 → JBD가 올라간 채. 사출 끝의 풀림 알림(CatapultLockOff)을 놓쳐도 같다.
- 고침:
  - `ACO_DFUNC_Catapult`: SFEXT_G_Explode · SFEXT_G_RespawnButton(모든 화면)에서 걸려 있으면 CatapultLockOff.
  - `ACO_CatapultCrew.UpdateJbd`: 사출 시작 뒤 `JbdLaunchHold`(5초)가 지나거나, 사출 전에 기체가 걸림 반경 × 2(16m)보다 멀어지면(텔레포트 · 리스폰) 알림이 없어도 내린다. 정상 사출은 그대로(알림이 먼저 와서 내려간다).

### 6-253. JBD 충돌 없앰 — 갑판에 파인 자리는 고정 바닥으로
- 사용자 요청("JBD 콜라이더 없애 주고 갑판 위를 이동하는 데 문제없게"): JBD 판(항모 모델 `JBD 1` · `JBD 2`)의 MeshCollider를 지운다 — JBD는 모양만 움직이고(6-242), 올라가 있어도 기체 · 사람이 지나간다.
- 함정: 항모 갑판 충돌(모델 `甲板` 메시)은 JBD 자리가 약 1m 파여 있었다(갑판 21.41 · 바닥 20.43, 약 13.4 × 6.2m — 지금까지는 JBD 판 충돌(윗면 21.44)이 덮고 있었다). 충돌만 지우면 바퀴 · 발이 빠진다. 그래서 갑판 높이에 맞춘 납작한 상자 충돌(`JBD 1 Floor` · `JBD 2 Floor`, 두께 0.3m, 가장자리 0.1m씩 갑판에 걸침, 갑판과 같은 레이어)을 JBD와 같은 부모(항모 모델)에 둔다 — 항모와 함께 움직인다. 내려간 JBD는 바닥보다 3cm 위에 그려져 겉보기는 그대로.
- 적용: Setup Check '갑판 요원'이 "JBD 충돌 남음" · "JBD 자리 바닥 없음"을 보고 [고치기](`ACO_SceneBaker.InstallCatapultCrew` → `BakeJbd` → `FixJbdCollision`): 바닥이 없으면 JBD 충돌을 잠깐 끄고 판 둘레(판 크기 + 1.5m)를 0.1m 간격으로 내려 쏴 둘레 갑판보다 0.3m 넘게 낮은 칸을 감싸는 상자를 만든 뒤 JBD와 자식의 충돌을 지운다. 바닥을 못 만들면 충돌을 남긴다(빠지는 것보다 낫다). 여러 번 눌러도 같다.

### 6-259. 발함 지휘소 뚜껑 충돌 없앰
- 사용자 지적("캐터펄트 사이 조작하는 장소에 콜라이더가 있어서 걸리면 공중에 뜬 걸로 인식돼 10노트 이상으로 가속된다"): 두 캐터펄트 사이 발함 지휘소(항모 모델 `発艦指揮所`, MeshCollider)는 갑판 위로 테두리 턱 · 돔이 약 0.95m 솟아, 바퀴가 걸려 뜨면 SAV가 공중(Taxiing 아님)으로 보고 갑판 택싱 제한(6-216 — 땅에 닿아 있을 때만)이 풀렸다. 풀린 뒤 제한 속도보다 빨라진 채 내려앉으면 다시 걸리지 않는다(착함 실패 뒤 다시 뜨게 둔 규칙).
- 사용자 결정("뚜껑 쪽만 콜라이더 지워 줘"): 충돌 메시를 둘레 갑판 높이(21.41)에서 잘라 아래(구덩이 벽)만 남긴 메시(`Generated/ACO_LaunchBubbleCollider.asset`)로 바꾼다 — 원본 FBX는 그대로. 겉모습(돔)은 그대로라 기체가 돔을 통과해 지나간다.
- 적용: Setup Check '갑판 요원'이 "발함 지휘소 뚜껑 충돌 남음"을 보고 [고치기](`ACO_SceneBaker.InstallCatapultCrew` → `RemoveLaunchBubbleLid`). 걸치는 삼각형은 갑판 높이에서 자른다(한 평면 Sutherland–Hodgman).
- 구덩이 바닥(사용자: "워크스루 레이어가 아니라 디폴트 레이어로 덮자"): 뚜껑이 없어져 열린 지휘소 아래 구덩이(약 2 × 4.5m · 깊이 3m)를 갑판 높이의 납작한 상자 충돌(`発艦指揮所 Floor`, 두께 0.3m, 가장자리 0.1m씩 갑판에 걸침, 갑판과 같은 Default 레이어 — JBD 자리 바닥 6-253과 같은 방식)로 덮는다. 워크스루 레이어는 SAV 땅 감지 레이(Default · Environment)에 안 잡혀 그 위에선 공중으로 판정되므로 쓰지 않았다. Setup Check '갑판 요원' "발함 지휘소 구덩이 바닥 없음" → [고치기](`FillLaunchBubblePit`).
- 탑승자 전용(사용자: "기체에 탑승한 유저만 디폴트 레이어로 보이게"): 바닥에 `ACO_PilotOnlyColliders`(동기화 없음 — 화면마다)를 붙여, 기체를 조종 중인 사람 화면에서만 충돌을 켠다. 기체 물리는 소유자(조종사) 화면에서만 계산되므로 다른 화면은 바닥이 없어도 기체가 빠지지 않는다. 걸어 다니는 사람은 구덩이(지휘소 자리)로 내려간다.
  - 탈 때 · 내릴 때는 `ACO_VehicleAutomation`이 이벤트로 바로 알린다(`SetLocalPiloting`). 걸어 다니는 동안만 0.5초마다(내린 순간에는 바로) 내가 소유한 플레이어 기체가 15m 안에 있는지 보고, 있으면 켜 둔다 — 지휘소 위에서 내린 빈 기체가 내 화면에서 빠지지 않게(그동안은 나만 구덩이에 못 들어간다).
  - Setup Check "발함 지휘소 바닥이 탑승자 전용이 아님" → [고치기](`MakeLaunchBubbleFloorPilotOnly`), 기체 자동화 · 플레이어 기체 목록 연결은 Bake(`BakePilotOnly`).

## 기체 형식(E·F·F-35B)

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

### 6-364. 기체 형식 여러 종 — 실증 메모 (구현은 6-373 · 6-374 · 6-372)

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
    - 추력편향: SAV는 VTOL 기체에서 노즐이 조금이라도 내려가 있으면 저속 모드 추력편향을 섞고, 아니면 시작값(하이알파 강화 포함)을 쓴다 → `ACO_StovlControl`이 일반 비행(저속 모드 아님 — 나오는 중 포함)에서 SAV Update 뒤 피치 · 요 · 롤 추력편향을 0으로 덮는다. 기동성 8단계 이상 하이알파 추력편향도 F-35B 일반 비행에서는 쓰지 않는다. → **바꿈(2026-12-02 사용자 "PSM이 안 된다" — A안 "내 의도는 A였어")**: 기체 자체 추력편향만 0, 하이알파 강화분(`ACO_VehicleUpgrades.HighAlpha*TvcNow` — 8단계 피치 0.3 · 9단계 0.45/0.2/0.15 · 10단계 0.6/0.4/0.3)은 일반 비행(나오는 중 포함)에도 넣는다, 엔진이 꺼져 있으면 0. 테스트 7-464. ClientSim: 호버 0.28 → 가속 중 줄고 → 417 km/h 일반 비행부터 0.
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

**기어 자세 고침(2026-12-03 — 사용자 "f-35 기어 넣은 채로 재출격하니까 넣은 상태로 보이네")**: F-35B 모델 애니메이터는 켜질 때 지금 뼈 자세를 기본값으로 잡는데, 기어 레이어 시작 상태 `instantgeardown`은 빈 상태 + Write Defaults라 그 기본값을 써 넣는다. 기어를 올린 채 모델이 꺼졌다 켜지면(리스폰 · 재출격) 올린 자세가 기본값이 되어 기어를 내려도(gearup false) 올라간 채로 남았다(플레이 모드 재현 — 노즈기어 회전 −0.54 그대로). 모델 애니메이터의 `writeDefaultValuesOnDisable`을 켜 꺼질 때 처음 자세(기어 내림)로 돌아가게 했다 — 다시 켜면 내린 자세가 기본값(재현에서 0.00). 설치 도구가 넣고, 이미 설치된 E 프리팹은 Setup Check 항목 `f35b-gear-reset-1`(`ACO_F35BInstaller.ApplyGearResetOnDisable`). 무장창 문 · 레일 등 다른 모델 전용 자세도 꺼질 때 처음 자세로 돌아간다(켜질 때 미러가 값을 다시 넣는다).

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
    - 3차(2026-12-06 사용자 "F-35 외곽선도 뭔가 이상"): 동체 구간(|x| < 1.8) 꺾은선이 흡입구 옆 아래 비탈면(z 약 −0.6, 법선 z ±0.4 ~ 0.7)에도 걸려 옆에서 보면 굵게 일렁이는 띠가 됐다 → 동체 구간은 아랫면이면 평평한 배(n.z < −0.75)만, 앞쪽(y < 1) 윗면은 차인 위(z > −0.35)만. 옆 · 캐노피 · 3/4 렌더로 확인(선이 차인 모서리 위 한 줄로). 이어서 사용자 "이부분 튀어서 이상해보이네"(조종석 옆): 꺾은선 첫 마디(0.763, −2.815 → 1.289, −2.596)가 흡입구 앞 날카로운 입술 비탈면에 걸려 차인 선 위로 비스듬히 튄 토막이 됐다 → 첫 마디를 뺌(차인 선은 흡입구 입구에서 끝나고 입술 뒤 흡입구 윗면에서 다시 시작 — 입구 자리만 빈다). 근접 렌더(옆 · 위 · 앞뒤 3/4)로 확인.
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

### 6-406. F-35B 날개 헐넘버가 플랩을 펴면 떠 보이던 것 (`ACO_F35BMarks.MountFlaps`, `ACO_F35BInstaller.BayClipPath` — 2026-12-04)
- 사용자 "f35 날개쪽헐넘버 플랩펴면 떠보여".
- **원인**: F-35B 날개 헐넘버 판(6-376 4b)이 F-35B 모델(`Model`) 바로 아래에 있었다 — 플래퍼론은 뼈로 움직이는데(플랩 `フラッペロン　フラップ軸` 약 19° · 롤 `エルロン軸`) 판은 그대로 → 플랩을 펴면 뒤쪽 끝이 최대 약 21cm 떴다. E/F 판은 처음부터 E 플랩 뼈에 붙어 있어 괜찮다. 게다가 글자(높이 63cm)가 그 자리 플래퍼론 폭(약 53cm)보다 커서 앞쪽 약 20%가 경첩 앞 고정 날개에 걸쳐 있었다.
- **고침(설치기 — F-35B 설치 끝에 표시 설치가 다시 돈다)**
  1. 판을 플래퍼론 뼈에 단다. F-35B 동익 메시는 두 벌 — 일반(`ウェポンベイ　動翼`, 뼈 `フラップ軸 → エルロン軸`)과 STOVL(`ウェポンベイ　動翼.STOVL`, 뼈 `フラッペロン　L/R.STOVL` — 호버 처짐). 쪽마다 받침 두 개(`ACO_FlapHullMount.L/R.F35B` · `.STOVL.F35B`)를 두 뼈에 두고 판을 하나씩(STOVL 판은 복제 — 같은 곡면 머티리얼), 문 묶음 층(`ACO bay swap`) 클립 `ACO_bay set normal/stovl`에 받침 켜고 끄기 키를 더해 보이는 메시의 뼈를 따라가게. F-35B 설치가 클립을 비우면 표시 설치가 다시 넣는다(설치 순서 그대로).
  2. 판을 플래퍼론 안에 다 들어가게: 자리 Y 4.4 → 4.5(뒤로 10cm), 크기 E 판의 80%(`FlapScale`).
- **확인(2026-12-04, 프리팹에서 클립을 샘플해 판 꼭짓점 · 격자와 표면 거리)**: 플랩 편 자세 — 예전(고정) 최대 약 21cm → 판이 뼈를 따라 같이 움직임(접힘 · 플랩 · STOVL에서 표면과의 관계가 같다), 예전 자리에 고정이면 플랩 편 자세에서 글자 격자 63점 중 35~40점이 플래퍼론 밖. 크기 · 자리 조정 뒤 글자 "07" 0점 · "123" 1점(가장자리)만 플래퍼론 밖, 곡면 맞춤 최대 어긋남 0.7cm. 설치 뒤 Bake · 씬 저장. 오프라인 컴파일 오류 0. 실기 화면은 아직.
- 날개 판 수: F-35B 4개(좌우 × 일반/STOVL). `FlapTypeMasks`는 모두 F-35B 비트. Bake는 링크만(판 목록은 설치기가 프리팹에 넣는다).

### 6-414. F-35B 꼬리 헐넘버가 러더를 움직이면 떠 보이던 것 (`ACO_F35BMarks.TextSpot("Fin")` · 라운델 `FinL/R` — 2026-12-06)
- 사용자 "F-35 꼬리날개 러더 움직이면 숫자가 뜨던데, 고정된 꼬리날개쪽으로 당겨줘".
- **원인**: 수직꼬리 헐넘버 판(6-376 4b, y 6.95 · z 1.70 → 판 y 6.55~7.35 · z 1.66~1.96)의 뒤쪽이 러더(`ラダー　ヨー軸.L/R` 뼈, 경첩선 y ≈ 6.44 + (z − 0.6) × 0.5 — 뿌리 6.44 · 끝 7.14) 위에 걸쳐 있었다. 판은 고정이라 러더가 꺾이면 그 부분이 떴다.
- **고침**: 자리를 고정부(앞전 y ≈ 4.97 + (z − 0.6)과 경첩선 사이)로 — y 6.95 → 6.55(앞 40cm), z 1.70 → 1.62(아래 8cm), x는 꼬리 기울기를 따라 2.09 → 2.06. 그러면 숫자 바로 밑 꼬리 라운델(y 6.42 · z 1.36, 지름 0.42)과 맞붙어 라운델도 y 6.35 · z 1.15(x 1.90)로 내렸다. 판을 러더 뼈에 다는 방법(6-406처럼)은 쓰지 않았다 — 사용자가 고정부로 당기길 원했고, 러더는 꼬리 뒤쪽 좁은 띠라 글자가 들어가지 않는다.
- F-14 꼬리 헐넘버는 그대로: 렌더에서 글자가 경첩선보다 약 11cm 앞(러더가 z 1.5 위로는 없음).
- **확인(2026-12-06)**: 표시 재설치(곡면 맞춤 최대 0.3cm) · F-35B 스튜디오 미리보기 재설치 · 도장 설치 · Bake · Setup Check(남은 경고는 원래 있던 NPC 플레어 · 파괴 효과). 렌더 — 옆과 뒤 3/4에서 러더를 끝까지 꺾은 자세(`Yaw f35 B` 클립 처음)에서도 숫자 · 라운델이 고정 꼬리 위.

### 6-411. 기체 형식 F-14 — 2인승 · 가변익 · AIM-54 콜드 런치 (`Editor/ACO_F14Installer.cs` — 구현 2026-12-06)
- 사용자 "f-14모델 있을건데 구조파악좀" → "가격은 50만 프레스티지 불필요. 성능은 가속과 최고속도가 높은대신 기동성이 떨어지는 방향으로" · "특수무장은 폭탄, 4연장무장은 동체아래, 이외에는 날개뿌리 파일런에 다는걸로. Fox3계열은 aim-54 모델링" · "2인승으로" · "후방석무장은 나중에 조절하자, 14만의 기믹을 만들까 생각중" · "lgb도 동체아래는 4개로" · "54프리펩은 콜드런치방식으로 나갈거야, 투하후 잠시뒤 점화하게".
- 모델: studio symphony B-F14AD verRE1(유료 — `Assets/studio_symphony`, 커밋 안 함. 컨트롤러 복사본 · 클립 · 실루엣도 그 폴더 아래). 모델 · 애니메이션만 쓴다.
- 형식 번호 3 · 보유 키 `aco_aircraft_f14`(UnlockId `f14`, 고정) · 500,000 CR · 프레스티지 조건 없음.
- 성능: 추력 16.5 · AB 1.55(E 15 · 1.425), 피치 · 롤 E × 0.85, 나머지 E. 기종 카드 그래프 속도 8 · 가속 10 · 기동성 5 · 내구 7, 특성 2인승 / 빠른 가속 · 고속 / 둔한 기동.
- 꾸미기: 도장은 6-412에서 지원(PaintSupported 켬), 데칼 · 표시는 6-413에서 지원(Decal/MarksSupported 켬). (처음 판은 데칼 · 표시를 막고 "도장만 지원합니다"만 알렸다 — 6-413에서 걷어냄.) `ACO_DecalStudio.HasF14`는 Bake가 넣는다.
- 가변익: 컨트롤러 복사본(`ACO_B-F14RE`)에 "aco sweep" 층 — 날개 키 구간을 0~1로 편 클립 `ACO_sweep`를 `aco_sweep` 재생 위치로. 250 kt 이하 펼침 · 500 kt 이상 접음 · 약 2초에 걸쳐. 땅에서 엔진이 꺼져 있으면 주기 자세(`aco_park` — 오버스윕, 3초). 모델의 마하 클립 날개 키는 뺀 복사본(`ACO_mach`), 캐노피 클립도 몸통 키를 뺀 복사본. `ACO_AnimatorMirror`는 값이 바뀔 때만 넣는다. 날개 끝 등 · 날개 끝 연기는 날개 뼈를 따라간다(WingFollowers).
- 2인승: 후방석 화면을 RIO 계기판에 — 위 화면 레이더 스코프(6-415, 칸 크기 10.58 × 10.14 cm 그대로) · 아래 화면 지도(12.5 cm — 2026-12-06 사용자 "하단은 전방카메라가 아니라 지도", 전방 카메라 화면 · 카메라 · 범례는 F-14에서 끈다. 처음엔 위 화면 지도 9.5 cm · 아래 화면 전방 카메라 ×0.82) · 오른쪽 사각 화면 RWR(×0.94, 화면 가운데보다 조금 아래 · RWR 글자는 그 위 — 2026-12-06 사용자 "rwr 조금 잘리는거같은데": 처음엔 원 아래쪽이 화면 아래 테두리에 잘렸다), 범례는 위 화면 아래 턱, 임무 · 조종사 글자는 새 왼쪽 디스플레이 화면 위 · 아래 반(×0.75 — 아래 후방석 계기판 수정. 처음엔 왼쪽 원형 계기 묶음 앞면에 ×0.7). 위 화면 둘레 패널 면이 화면보다 5 mm 앞이라 그 뒤에 두면 글자가 묻힌다(첫 설치에서 확인). 후방석 무장은 RIO 피닉스(6-415 — 처음 판은 `NoRearWeapon`으로 없었다).
- 앞좌석(2026-12-06 사용자 "전방지도는 중앙 디스플레이에두고, 왼쪽다이얼은 왼쪽계기를지우고, 오른쪽디스플레이와 같은걸 두자"): 계기판 메시를 고친 복사본(`ACO_F14_Panel` · 글자 판 `ACO_F14_PanelLabels` — `Assets/studio_symphony/B-F14ADverRE1/ACO`, 유료 모델 파생이라 커밋 안 함, 설치 때마다 SSY 원본에서 다시 만듦)으로 바꾼다.
  - 왼쪽 다이얼 묶음(큰 것 2 · 작은 것 2×2 · 나사 · 그 사이 노브 · 이름표 1)을 지우고, 오른쪽 MFD(테두리 · 버튼 20 · 노브 2 · BRT/CONT 등 글자 4)를 좌우 대칭 자리(x −0.132)에 복사. 조각 = 맞붙은 삼각형 묶음, 상자 안에 통째로 들어가는 것만(위 스위치 줄 · 계기판 면은 그대로). 복사 조각은 모두 root 뼈 100%라 그대로 옮긴다. 지운 자리 뒤에는 계기판 면이 있어 구멍이 없다(렌더 확인).
  - 왼쪽 MFD = 왼쪽 스틱 화면 · 가운데 MFD = 지도(8.4 cm, 화면 9 cm) · 오른쪽 MFD = 오른쪽 스틱 화면. HVD는 비움(처음엔 HVD 기울어진 화면 면에 지도 3.2 cm — 너무 작았다).
  - 후방석도 같은 방식(2026-12-06 사용자 "후방석에도 왼쪽계기 지우고 오른쪽 디스플레이 대칭하는위치에 왼쪽 디스플레이를두자"): 왼쪽 원형 계기 바깥 두 열(x −0.252 · −0.186, 4개 — 링 · 면 · 나사 · 노브)을 지우고 오른쪽(RWR) 디스플레이(테두리 · 버튼 · 노브)를 x 대칭 자리(가운데 −0.222)에 복사 — 같은 `ACO_F14_Panel`에 앞뒤 수정을 함께(지울 상자 · 복사할 상자 + 옮길 거리 목록). 안쪽 열(x −0.124) 2개는 남김. 새 왼쪽 디스플레이 = 임무(위) · 조종사(아래) 글자. SSY 프리팹의 계기 몸통(hontai · Dials)은 모델로 옮기는 B-F14ADRE 밖이라 F-14 모델에 없다.
  - Setup Check: F-14 모델이 고친 메시를 쓰지 않으면 경고 → [고치기] = F-14 설치 다시 + Bake.
- 대지 카메라 화면 삭제(2026-12-06 사용자 "sav카메라쓰는 대지무기는 안쓰니까 삭제해도돼. f-14나 18,35에도 마찬가지야"): E 프리팹의 SAV `AtGScreen` · `AtGCam`(켜진 카메라가 조종석에서 렌더 텍스처를 계속 그리기만 했다 — 쓰는 DFUNC 없음)을 지운다. `ACO_AirframeInstaller.RemoveAtG` — 공용 부품 · 모든 형식의 앵커 목록에서도 같은 자리를 뺀다. F-35B · F-14 설치가 부르고, Setup Check가 남아 있으면 경고 → [고치기] = 지우기 + Bake.
- 공용 부품 36개를 F-14 자리로(좌석 · HUD · 스틱 화면 · 지도 · 기총 · 무게중심 · AAM 표적점 · 바퀴 3개(SSY 반지름) · 캐터펄트(앞바퀴를 따라) · 후크 · 날개 끝 등 · 연기 · AB). 충돌체는 SSY 볼록 메시 7개(E 충돌체 층). 급유 프로브 끝은 prob 클립 다 편 자세의 노즐 + 기체 앞쪽 1.13 m, 조준 레이저는 기수 아래.
- 무장(F-14 전용 무장 모형 `WeaponVis_F14` — SSY 고정 무장 + E 묶음 복사본):
  - 글러브 레일 AIM-9 = 기본 미사일(늘 보임).
  - 동체 아래 네 자리: 4AAM → AIM-54 ×4, 4AGM · UGB · LGB ×4(LGB 2발 묶음은 복제해 4발, 겹치면 앞은 앞으로 · 뒤는 뒤로).
  - 글러브 파일런(좌우 하나씩): LAAM · HVAA → AIM-54(ADAM은 2026-12-06 사용자 "ADAM은 기존이랑같은외형으로" → E ADAM 모형 묶음 그대로), SASM · QAAM · CCAA → AIM-9, HPAA → AIM-120. 그 밖은 E 묶음 그대로(가장 안쪽 포드만 옮기고 나머지는 숨김, 파일런 · 런처 렌더러는 끔).
  - 발사 지점: 모듈마다 보이는 무장 자리(복사본 지점, 없으면 고른 무장 가운데 — 안쪽부터 · 앞부터).
- AIM-54 탄(Fox3 — 4AAM · LAAM · HVAA. ADAM은 E 탄 그대로 — 콜드 런치 없음, `_ADAM_AIM54` 프리팹은 이제 안 씀): 날아가는 탄도 AIM-54 전용 프리팹(`Prefabs/ACO_Missile_MRAAM_AIM54` · `_AAM_AIM54` · `_ADAM_AIM54` — 원래 탄의 변형, 원래 메시는 숨기고 AIM-54 메시). 콜드 런치 0.8초: 속도 0으로 아래로 2 m/s 차내고 중력 1 → 점화 때 연기 · 불꽃 켬(`ACO_Missile.IgniteEffectsAfterCold` · `IgniteObjects`). 형식 전환 때 `ACO_DFUNC_Missile.SetMissileTemplate`이 탄 풀을 바꾼다.
- 예외(승인 표): SSY 모델이 없으면 형식 자체가 없음(카드 숨김 · 스튜디오 순환에서 빠짐 · Setup Check 해당 없음) · E로 돌아가면 모두 원래대로 · 재출격은 처음 자세 · 늦게 들어온 화면도 같은 형식 · 승객은 전환 전에 내림 · 보유하지 않은 F-14면 E로 · 아주 낮은 고도에서 쏘면 투하 중 땅에 닿을 수 있음 · 뒤집혀 쏘면 세계 아래로 차냄.
- Setup Check: 설치 · 무장 모형 · 발사 지점 · AIM-54 프리팹 점검 → [고치기] = F-14 설치 다시 + Bake. 도장 부품 집계는 도장 미지원 프로필 아래(F-14 무장 모형의 E 파일런 복사본)를 세지 않는다(세면 도장 '예전 판' 경고).
- 격납고 기종 카드 4장(카드 폭 365 — 그래프 칸 간격 28 → 18, 항목 이름 자동 크기) · 디버그 패널 F-35B/F-14 보유 켜기 · 끄기.
- 확인(2026-12-06): 미리보기 렌더 — 외형 · 동체 아래 AIM-54 ×4 · 글러브 AIM-54 / AIM-9 · UGB ×4 · LGB ×4 · 로켓 · MMP, 앞 MFD 스틱 화면, HVD 지도(계기판 수정 전), 후방석 지도 · 범례 · RWR · 글자. ClientSim — 형식 3 적용: F-14 모델 · 충돌체 켜짐, E 몸체 꺼짐, 바퀴 3개 F-14 자리, 주기 자세(aco_park 1), 동체 아래 AIM-54 묶음; 4AAM · LAAM 탄 풀이 AIM-54 프리팹; 풀 탄을 3,000 m에서 발사 — 0.8초 동안 4.6 m 떨어지고 점화(불꽃 켬) · 속도 600. Udon 예외 0. Setup Check F-14 · 도장 통과. 비행 중 가변익 · 갑판 바퀴 · 후방석 탑승은 실기 확인 필요.
- 확인(계기판 수정 · 대지 카메라 화면 삭제, 2026-12-06): 미리보기 렌더 — 앞좌석 왼쪽 MFD(복사본) 스틱 화면 · 가운데 MFD 지도 · 오른쪽 MFD 스틱 화면, 다이얼 자리 구멍 · 뜬 조각 없음, 후방석 그대로. 설치 로그 — 계기판 조각 지움 36 · 복사 23, 글자 지움 1 · 복사 4. Bake · Setup Check 통과(대지 카메라 화면 없음 · 공용 부품 36 = 앵커 36). 후방석 왼쪽 디스플레이(2026-12-06): 계기판 조각 지움 60 · 복사 47(앞 36 · 23 포함), 렌더 — 새 디스플레이에 임무 · 조종사 글자(긴 이름도 화면 안), 지운 자리 구멍 없음, 안쪽 열 계기 그대로, Bake · Setup Check 통과.

### 6-412. F-14 도장 (`Editor/ACO_F14Paint.cs` — 구현 2026-12-06)
- 사용자 "이번엔 도색을 해보자" → 설계(F-35B 4a와 같은 방식: F-14 정점을 부위별로 F/A-18 좌표로 옮겨 구움 + 셰이더 F-14 갈래) 제시 → "A와B둘다 적용해줘"(A = 꾸미기 스튜디오 도장 탭 F-14 정지 미리보기, B = F-14 무장 모형의 E 파일런 복사본도 F-14 좌표로 칠함).
- 칠하는 곳(2026-12-06 고침 — 아래 "사용자 확인 3"): 몸체 재질 "body"가 있는 `1.001` · `1.002`(사다리 · 발판 · 글러브 윗면 덮개) + 소부품 재질 "komono"의 `2` · `2komono.002` 중 칠할 조각. 가림막은 칠하는 것 전부 + 엔진 팬 `2ENGINE` + 캐노피 유리 `5`. 텍스처에 마킹이 없어 지울 것 없음.
- 마스크 메시(`Assets/studio_symphony/B-F14ADverRE1/ACO/PaintMasks/PaintMask_F14_*` — 유료 모델 파생, 커밋 안 함): COLOR.r 바깥(160방향 광선, 빠져나감 0.10) · COLOR.gba 법선 · UV2 F/A-18 좌표 · UV3 (부위, 0, 형식 코드, 시위) · UV4 실제 좌표. 형식 코드 3 = F-14 수직꼬리, 4 = 그 밖(UV3.x 부위: 1 가변익 · 2 수평꼬리 · 0 동체).
- 부위 나누기: 가변익 = `wing2.L/R` 아래 뼈, 수평꼬리 = `pitch.*`, 방향타 = `yaw.*`, 고정 수직꼬리 = 맞붙은 정점 묶음 중 |x| 1.15~1.55 · y > 5.4 · z > −0.45 · 최고 z > 1.0. 정점 수: 동체 26539 · 가변익 2632 · 수평꼬리 328 · 수직꼬리 660.
- 굽는 자세: 바퀴 올림 · ENGINE 끝(사다리 접힘) · 캐노피 닫힘 · 피치 · 롤 · 요 클립 가운데. 날개는 펼친 자세(가변익 뼈를 따라 칠이 같이 움직인다).
- 좌표 옮기기: 동체 = 기수 · 캐노피 앞 · 날개 앞전 · 꼬리 기준점으로 길이 방향을 맞추고 폭은 위치별 폭 비(0.5~1.6로 자름) · 가변익 / 수평꼬리 / 수직꼬리 = 뿌리 · 끝 · 앞전 · 뒷전 비율로 E 날개 · 꼬리에.
- 셰이더(`ACO_PaintPatterns.cginc`): F-14 날개 · 수평꼬리만 날개 무늬 · 꼬리 끝 무늬를 받는다(`htOk` — 동체가 F/A-18 수평꼬리 자리에 겹쳐 칠해지지 않게). 옆 띠 축 · 법선 기준, 꼬리 별 격자, 외곽선(F-14 평면 외곽 16점 · 수직꼬리 · 기수 옆선)을 F-14 실제 좌표로.
- 스튜디오 미리보기(A): 설치가 바퀴 내린 자세로 구운 정지 메시(`.../ACO/StudioPreview`, 부품 11개 · 약 13.9만 삼각형)를 샘플 자리 아래 `F14(preview)`(꺼진 채)에 둔다 — Bake가 `ACO_DecalStudio.PreviewF14Objects`에 넣고, F-14를 고르면 켠다. (처음 판의 데칼 · 표시 막음 `decal.msg.f14`는 6-413에서 지움.)
- 파일런(B): F-14 무장 모형 아래 E 파일런 복사본을 매달린 자리의 F-14 좌표 → F/A-18 좌표로 칠함. |x| > 2.9(날개 아래)는 날개 무늬, 안쪽은 글러브 · 동체 무늬. 41개 모두 F-14 코드.
- 고친 것: 스킨 메시 굽기(`ACO_F35BPaint.BakedWorld` · `ACO_F35BStudio.BakeRenderer`)가 부모 축척을 빼먹었다 — `BakeMesh(useScale: true)`는 렌더러 로컬(축척 뺀) 좌표라 localToWorldMatrix를 곱해야 한다. F-14 모델은 부모가 1.2배라 좌표가 1/1.2로 줄어 고정 수직꼬리를 못 찾았다(처음 굽기 수직꼬리 156 = 방향타만). E · F-35B는 축척 1이라 바뀐 것 없음.
- 근접 점검(2026-12-06 사용자 "주익 꼬리날개 수직미익과 수평미익, 캐노피주변 도색이 의도랑다르거나 깨지거나 부자연스럽게칠해지지않는지 확인하고 이상해지지않을때까지 반복해서 수정해줘"): 무늬 37종마다 대표 하나씩 F-14와 E를 나란히 — 위 · 아래 · 날개 접음 · 수직꼬리 바깥 · 안쪽 · 수평꼬리 위 · 아래 · 주익 · 글러브 이음 · 캐노피 옆 · 위 · 턱 밑 · 뒤 비스듬히 렌더(검사 도구는 유료 모델 폴더 `.../ACO/Editor/F14PaintInspect.cs` — 커밋 안 함). 고친 것:
  - 26 · 27(쉐브론 · 별 띠 + 검은 꼬리): 캐노피 둘레 검은 칠이 F-14에 없었다(옮긴 높이가 E 조건 밖) → F-14 실제 좌표로 같은 모양(앞유리 1.6m 앞에서 곧게 · 턱 20cm 아래 · 캐노피 뒤 1.8m까지 포탄 모양).
  - 16(인베이전 띠): 몸통 띠가 엔진 사이 등판(옮긴 z 약 −0.5)에도 칠해졌다 → F-14는 배(아래를 보는 면 · z < −0.9)만.
  - 17(번개): 옆면 번개가 낮은 캐노피 턱(z 0.05) · 틀까지 올라왔다 → F-14는 옆면 가운데(z −0.40 ± 0.26).
  - 36(윤곽선): E · F-35B의 등 패널 사각형이 F-14에 없었다 → 캐노피 뒤 글러브 윗면(|x| 0.80 ~ 1.25, y −0.5 ~ 0.8)에.
- 근접 점검 2(2026-12-06 사용자 "다시한번 지금 안본 각도로도 확인해줘"): 37종 × 정면 · 후면 · 옆 3분할(기수 · 가운데 · 꼬리) · 뒤 위 3/4 · 앞 아래 3/4 · 날개 접음 뒤 3/4 · 뒤 아래 3/4 + 근접(날개 앞전 · 뒷전 · 흡입구 옆 · 엔진 아래 · 꼬리 사이 등 · 수직꼬리 뒤 · 수평꼬리 끝 · 기수 아래 · 접은 날개 글러브). 기수의 "TEST" 글자는 검사 미리보기에서만 켜진 E 표시(실기체는 F-14면 ACO_VehicleMarks가 숨김)라 해당 없음. 고친 것:
  - 17(번개): 위 · 뒤에서 보면 등판 옆 · 글러브 · 흡입구 안벽에 노란 조각이 흩어졌다(옮긴 좌표 · 옆 법선 조건이 같은 높이의 여러 벽에 걸림) → F-14는 실제 좌표로 바깥을 보는 옆면만 — 앞동체(y < −2, |x| < 0.8)와 흡입구 바깥벽(y −2 ~ 3, |x| > 1.5), z −0.40 ± 0.22.
  - 25(가는 줄): 뒤 몸통 세로 줄(옮긴 y 3.25)이 엔진 사이 안벽(|x| 0.8) · 엔진 덮개 위 모서리(|x| 1.73)에 빨간 점으로 흩어졌다 → F-14는 엔진 바깥벽(|x| > 1.9, y 3.3, z −1.6 ~ −0.1)에 줄 하나.
  - 그 밖(위장 · 체크 · 사선 날개 · 한쪽 날개 · 꼬리 투톤 · 성조 꼬리 · 체크 끝 · 호랑이 · 벌집 · 별 · 상어 입 · 불꽃 · 할리퀸 · 가짜 캐노피 등)은 주익 · 수평꼬리 · 수직꼬리 양면 · 캐노피 둘레에서 E와 같은 자리 · 방향으로 나오고 깨짐 없음.
- 사용자 확인 3(2026-12-06 "캐노피 안쪽이랑 콕핏안쪽까지 도색되고, 윗면에서봤을떄 안칠해지는 파츠있고, 옆에서 봤을때 피토관이랑 사다리쪽도 안칠해진 파츠가있어. 그리고 파일런도 도색이안됐는데" → 설계 제시 → 피토관 · 받음각 센서 색을 묻자 "도장색으로 칠해줘"):
  - 조종석 안: 캐노피 유리(`5`)를 가림막에서 빼 두어 광선이 유리 너머로 빠져나가 조종석 안 정점 94%가 칠해졌다 → 유리를 가림막에 넣음.
  - 윗면 · 사다리: `1.002`는 사다리만이 아니라 사다리 문 · 발판 · 글러브 윗면 사각 덮개였다 → 칠함(접힌 사다리 단은 광선 검사로 빠짐). 칠함 138면 · 안쪽 82면.
  - 파일런 · 피토관: 사용자가 본 파일런은 E 파일런 복사본(이미 칠함)이 아니라 모델 소부품(`2` — 글러브 파일런 · 배 밑 피닉스 받침대 · 기수 탐침 등)이었다 → 소부품 재질 칸도 칠한다. 칠할 조각 = 삼각형으로 이은 정점 묶음마다 원래 텍스처 평균색이 무채색(최대−최소 ≤ 0.08) · 밝기 0.25 이상인 것 — 등화 · 색 있는 센서 · 검은 안테나 · 고무는 원래대로. 착륙장치(`gear*` 뼈에 붙은 조각)도 원래대로 — 바퀴 올린 자세로 구워도 바퀴통 · 다리 절반이 바깥으로 잡혔다(바퀴 내린 렌더에서 발견). 소부품 광선은 64방향(조각이 많아 160방향은 느림).
  - 소부품은 텍스처가 달라 도장 머티리얼을 따로 만든다(`.../ACO/ACO_Paint_F14_komono.mat` — 유료 모델 폴더, 커밋 안 함). 스튜디오 미리보기도 `F14Preview_2` · `F14Preview_2komono_002`만 소부품 도장(엔진 팬 등 다른 komono 부품은 안 칠함).
  - 확인: 설치 로그 — F-14 렌더러 4개(1.001 칠함 34708 · 안쪽 6122, 1.002 138 · 82, 2 10071 · 10289, 2komono.002 1133 · 703). 칠한 곳을 빨강으로 바꾼 렌더(위 · 옆 · 아래 · 조종석 위 · 옆 · 기수 · 왼쪽 사다리 · 글러브 파일런 · 배 밑 · 바퀴 내림) — 조종석 안 · 착륙장치 · 미사일은 원래 색, 사다리 쪽 · 글러브 덮개 · 파일런 · 받침대 · 기수 아래 탐침은 칠함. 실제 무늬 3종(사막 위장 · 회색 · 해군)에서 소부품과 몸체 색이 같음. E · F-35B 설치 로그 면 수 그대로. Bake · Setup Check(거리 숨김 낡음은 미리보기 재생성 때문 — [고치기]로 다시 맞춤, 남은 경고는 원래 있던 NPC 플레어 · 파괴 효과).
- 예외: SSY 모델이 없으면 F-14 도장 · 미리보기 · 파일런 F-14 칠 모두 건너뜀 · 다른 형식 도장은 그대로 · 데칼 · 표시는 F-14 키에 저장되지 않음.
- 확인(2026-12-06): 설치 로그 — F-14 1.001 칠함 34804면 · 안쪽 6026면. 200종 렌더(위 · 옆) · 수직꼬리 · 기수 근접 렌더 — 위장 · 체크 · 날개 한쪽 · 날개 끝 · 꼬리 깃발 · 별 · 상어 입 · 불꽃 · 외곽선이 F-14 형태에 맞게 나옴. F-35B · E 회귀 렌더 같음. 스튜디오 미리보기 바닥 = E 샘플 바닥(6.13 / 6.17). Bake · Setup Check 통과(남은 경고는 원래 있던 NPC 플레어 · 파괴 효과).

### 6-413. F-14 데칼 · 표시 · 격납고 무장 미리보기 (`Editor/ACO_F14Marks.cs` · `Editor/ACO_F14Studio.cs` — 구현 2026-12-06)
- 사용자 "격납고 미리보기랑 데칼 콜사인,헐넘버,킬마크,라운델 설정하자" → 설계 제시 → "데칼은 일단 꼬리랑 동체위주로 찍을수있게하자 / 꼬리라운델도 넣어줘", 만드는 중 "주익 헐넘버는 플랩안쪽부분에 붙이자".
- 표시(실기체 `Marks.F14` — 이름 끝 `.F14`, 형식 3 · 비트 8): E · F 원본 글자판을 복사해 F-14 표면(1.001 · 1.002 굽기, 부모 축척 1.2 포함)에 맞춘다.
  - (자리는 6-416에서 옮김 — 기수 헐넘버 · 콜사인 · 킬마크 · 동체 라운델, 꼬리 헐넘버는 벤트럴 핀으로.) 헐넘버: 기수 옆(y −5.6) · 수직꼬리 끝 바깥(y 8.6, z 1.45) · 주익 안쪽 플랩 윗면(x ±3.55, y 4.28 — `flap.L/R` 뼈 받침 `ACO_FlapMarkMount`에 달아 날개 접힘 · 플랩 내림을 따라감, FlapTypeMasks에 F-14 비트).
  - 콜사인: 캐노피 턱 아래(y −2.4). 킬마크: 앞 캐노피 아래(y −3.2).
  - 라운델 8장: 흡입구 옆(y 0.7, z −1.12 — 글러브 파일런 · AIM-9에 가리지 않는 자리) · 주익 위 왼쪽 / 아래 오른쪽 · 위 오른쪽 / 아래 왼쪽(x ±6.3 — `wing2.L/R` 받침 `ACO_WingMarkMount`) · 수직꼬리 바깥(y 7.75). 비트는 E와 같은 M_RND_* (흡입구 = FUSE, 수직꼬리 = FIN).
  - `ACO_VehicleMarks.TypeRoots[3]` · `ACO_VehicleDecal.RoundelTypeMasks` — 런타임 코드는 바꾸지 않음(형식별 묶음 · 비트가 이미 있음). F-14 프로필 MarksSupported 켬.
  - 다시 깔기: F-14 설치 끝 · F-35B 표시 설치 끝에서 부른다(F-35B 표시 설치는 `.F14` 판을 건드리지 않는다).
- 데칼: 스튜디오 조준면 = 미리보기 몸체 메시에서 동체 · 수직꼬리 삼각형만(UV3 부위 코드) 레이어 17 충돌체 `F14Preview_Aim`. 가변익 · 수평꼬리는 뺀다 — 데칼은 기체 기준 프로젝터라 날개가 움직이면 허공에 남는다. 데칼 자리 키 "f14"(스튜디오 PreviewDecalKeys · 실기체 TypeDecalKeys [3]). F-14 프로필 DecalSupported 켬. 스튜디오의 F-14 막음(알림 · 버튼 거절 · 찍기 거절)과 `decal.msg.f14` 줄을 지움.
- 스튜디오 표시 미리보기: 실기체 `Marks.F14`를 샘플 `ACO_Marks` 아래에 복사(TypeRoots[3]), 플랩 헐넘버 · 라운델은 미리보기 자세(바퀴 내림 · 날개 폄)로 잰 기체 기준 자리에 `F14(preview)/Marks`로.
- 격납고 무장 미리보기: 실기체 F-14 특수무장 모형 묶음(프로필 SpecialVisuals — WeaponVis_F14)을 미리보기 자세로 구워 `F14(preview)/Weapons/<묶음>`(꺼 둠, 묶음 17개 · 조각 59). `ACO_Loadout.PreviewVisualsF14`(PreviewVisuals와 같은 순서)로 잇고, 보고 있는 무장 묶음만 켠다(부모 F-14 미리보기가 켜졌을 때만 보임). 설치가 숨긴 포드 · 파일런은 빠지고, F-14 모형이 없는 무장은 빈 칸. 무장 목록 순서가 바뀌면 `ACO_SpecialWeaponCatalog`가 다시 잇는다. 무장 미리보기는 도장 대상에서 뺀다.
- 설치 순서: `ACO_F14Paint.InstallStudio`(미리보기 새로 만듦) · `ACO_F35BStudio.Install`(키 · 형식 묶음을 3칸으로 다시 씀) 끝에 `ACO_F14Studio.InstallExtras`(조준면 · 키 · 표시 · 무장 굽기 · 잇기).
- 예외: E · F · F-35B 표시 · 데칼은 그대로(배열은 F-14 것 아닌 항목을 지키고 덧붙임). SSY 모델이 없으면 F-14 표시 · 스튜디오 추가 · 무장 미리보기 모두 건너뜀.
- 확인(2026-12-06): 표시 설치 로그 — 헐넘버 2 · 콜사인 2 · 꼬리 2 · 날개 2 · 킬마크 1 · 라운델 8(왼쪽 기수 판은 사다리 쪽이라 맞춤 오차 5 cm, 오른쪽 1 cm 이하). 렌더 — 옆 · 위 · 아래 · 기수 · 수직꼬리, 날개 반쯤 접고 플랩 내린 자세에서 날개 판 · 플랩 헐넘버가 따라감. 스튜디오 — 조준면 36656삼각형(몸체 40848 중), 키 ",,f35b,f14", TypeRoots 4칸, 미리보기 렌더에서 표시 자리 맞음. 무장 묶음 17개 렌더(동체 아래 · 글러브 자리) · 무장 고르기 23칸 모두 연결. Bake · Setup Check 통과(남은 경고는 원래 있던 NPC 플레어 · 파괴 효과).

### 6-416. F-14 마무리 조정 — 표시 자리 · 띠 도장 · 흡입구 안 · 엔진 덮개 이음매 · 글러브 포드 · 충돌방지등 (`ACO_F14Marks` · `ACO_F14Paint` · `ACO_F14Installer` · `ACO_PaintPatterns.cginc` — 2026-12-07)
- 사용자(VF-84 F-14A 사진에 주황 표시 4곳) "미리보기에서 14꼬리날개 플랩윗면 헐넘버 안보임 / 플랩은 면이 이중으로 되어있는것 같은데 위에서봤을때 플랩내리면 뚫려보임 / 헐넘버,콜사인,킬마크,동체옆 라운델위치 조정 — 표시한곳 왼쪽부터 헐넘버,킬마크,콜사인,라운델 / 인테이크안쪽은 도장 안칠하게 / 꼬리날개 아래쪽동체 버텍스 잘려보이는문제 / 스트라이프 있는도장 위치조정(이미지 위치로) / 레일건마운트위치 이상함 / LGR은 마운트에 날개가 안삐져나오게 살짝 아래에 띄워서달기 / TLP,SCM도 마운트를 파고들음 / 충돌방지등 위치 및 이펙트조정", 이어서 "기체 뒤쪽옆에서 봤을때 표시한부분 버텍스가없음 매워줘", "꼬리쪽헐넘버는 표시한것처럼 벤트럴핀쪽에넣자"(라즈그리즈 F-14 데칼 그림).
- **스튜디오 플랩 헐넘버가 안 보임**: `ACO_HUDBuilder.EnsureFlapMarks`가 `FlapTexts`를 다시 쓸 때 E 판과 `.F35B` 판만 남겨 `.F14` 판이 빠졌다(판은 있는데 글자를 못 받음) → `.F14` 접미사도 남긴다. 다시 설치한 뒤 실기체 · 스튜디오 `FlapTexts`에 `ACO_FlapHull.F14` 2장(비트 8).
- **표시 자리**(사진의 표시 순서대로 — 기체 기준 x, y(앞 −), z):
  - 헐넘버: 레이돔 이음매 바로 뒤 앞유리 아래 (±0.55, −5.05, −0.58) — 처음 y −5.25는 레이돔 이음매에 걸려 뒤로 20cm.
  - 킬마크: 앞 캐노피 아래 (|x| 0.68, −3.8, −0.36 — 콜사인 바로 밑, 뒤 끝에서 기수 쪽으로 늘어남).
  - 콜사인: 앞 캐노피 턱 바로 아래 (±0.7, −3.45, −0.07) — 사진은 캐노피 틀 위지만 틀이 캐노피를 따라 열려 고정 동체 쪽 가장 위에 둠.
  - 동체 라운델: 흡입구 앞 앞동체 옆 (±0.75, −2.0, −0.62) · 지름 0.5(예전 흡입구 옆 y 0.7).
  - 꼬리 헐넘버: 수직꼬리 끝 → **벤트럴 핀 바깥면** (±1.36, 5.45, −1.95), 축척 0.8(글자 0.14 × 0.40 m — 핀 높이 0.47의 약 1/3. 처음 0.5는 0.09 m라 작았다).
- **흡입구 안쪽은 칠하지 않음**: 도장 굽기에서 면 가운데가 흡입구 상자(|x| 0.8~1.95, y −1.2~6, z −1.7~−0.15) 안이고, 좌우 벽(각 0.9 m 안)과 천장(1.3 m 안)에 광선이 닿고 벽 사이 폭이 0.45~0.95 m면 덕트 안으로 보고 뺀다(`IntakeInside`). 입구 테두리는 칠한 채.
- **엔진 덮개 이음매(뒤 옆에서 보이던 틈)**: 몸체 `1.001`의 엔진 덮개 윗 바깥 모서리(|x| 1.83~1.94, z −0.45~−0.79, y 1.35~8.44)에 서로 닿지 않는 열린 모서리 줄이 좌우 두 줄씩 있었다(틈 0.4~2.7cm, y 3.6~3.9 꺾이는 곳 5.2cm). 도장 마스크 메시를 구울 때 메운다(`StitchSeams` — 자리로 정점을 묶고, 상자 안 열린 모서리를 사슬로 이어 6cm 안의 두 사슬을 지퍼처럼 삼각형으로, 양면). 새 정점은 만들지 않는다(UV · 색 그대로). 4구간 · 삼각형 164개. 마스크 판 3 → 4. `Save`가 기존 에셋에 덮어쓸 때 삼각형 목록도 옮기게 고침.
- **띠 도장(25 가는 줄 · 26/27 쉐브론 · 별 띠)**: F-14는 옮긴 좌표 대신 실제 좌표로(`ACO_F14Flank`) — 앞뒤 조종석 사이 캐노피 턱 아래에서 뒤 아래로 비스듬히 내려가 배 밑에서 만난다(사진의 띠 자리). 턱 바로 아래 한 뼘(z > −0.16)은 콜사인 자리로 비움.
- **글러브 포드가 파일런 · 사이드와인더를 파고듦**(레일건 · LGR · TLP · SCM — 같은 방식이라 로켓 · RGP-D · MMP · MSMC도): 설치가 포드 정점과 글러브 파일런 아랫면 · AIM-9 날개를 재서 닿지 않을 만큼만 내린다(`GloveDrop` — 파일런 폭 ±5cm 기둥 안 파고든 깊이, AIM-9 정점과의 겹침 + 여유 2cm · 로켓 포드는 6cm). 좌우 차가 5cm 안이면 큰 쪽으로 맞춤. 내린 양: 로켓 4.8cm · SCM 13.5 · MMP 6.3 · RGP 6.7(덮개)/19.5(레일) · TLP 9.2 · RGP-D 19.5 · MSMC 6.2. 스킨 메시 정점은 `BakeMesh(useScale: true)` × localToWorld(`WorldVertsScaled` — `ACO_F35BInstaller.WorldVerts`는 부모 축척을 두 번 곱한다).
- **충돌방지등**: 공용 섬광등 `NavLightFlashing`(흰색 · E 등 위 4 m 모서리)이 F-14에서는 허공에 떠 있었다 → 프로필 `HideShared`(새 필드 — 이 형식일 때 끄는 공용 렌더러, `ACO_AirframeVariant.ApplyRenderers`가 끄고 다른 형식으로 가면 되살림)에 넣어 끄고, F-14 모델 아래 `ACO_F14_Strobes`에 붉은 섬광 둘(실기 F-14 자리 — 왼쪽 수직꼬리 꼭대기 · 기수 아래 턱 포드, 1.4초 주기 · 0.7초 엇갈림 · 크기 1.5 · 0.12초) → 6-419에서 SSY 원본처럼 두 수직꼬리 끝 흰 별 섬광으로 바꿈. E LEX 위치등 `NavLightL/R (1)`은 글러브 옆(±2.45)에 고정 앵커로(날개 뼈를 따라가는 목록에 넣지 않는다 — 날개 끝 등 `NavLightL/R`만 따라감).
- **플랩 내리면 뚫려 보임**: 뒷면 검사 렌더(날개 관련 클립 전부 · 가변익 조합)로는 재현하지 못했다 — 실제 증상은 플랩 헐넘버가 덮개판 밑에 묻히는 것이었다(사용자 화면 사진) → 6-417.
- Setup Check: F-14 `HideShared`가 비었거나 `ACO_F14_Strobes`가 없으면 경고(`LightsOk`) → [고치기] = F-14 설치 다시 + Bake.
- **확인(2026-12-07)**: F-14 설치(표시 · 도장 · 스튜디오 포함) · Bake · Setup Check(남은 경고는 원래 있던 NPC 플레어 · 파괴 효과). 렌더 — 표시 자리(옆 · 기수 · 벤트럴 핀), 선명한 도장에서 흡입구 안 회색 · 테두리 칠함, 뒤 옆 이음매 틈 없음, 띠 도장 25 · 26 자리, 글러브 포드 8종이 파일런 아래 · AIM-9 날개와 떨어짐, 등 자리(표시 구슬). ClientSim — 형식 3: `NavLightFlashing` 렌더러 꺼짐 · 붉은 섬광 둘 켜져 돌아감 · 위치등 (±2.45) · E로 돌아가면 섬광등 켜짐 · 위치등 원래 자리 · 섬광 꺼짐, Udon 예외 0. 비행 중 모습 · 밤 밝기는 실기 확인 필요.

### 6-417. F-14 출격 때 기어가 갑판에 묻힘 · 플랩 헐넘버가 묻혀 보임 (`ACO_StovlControl` · `ACO_F14Marks` — 2026-12-07)
- 사용자(VRChat 화면 사진 — 내린 플랩 위 헐넘버 "5050" 일부가 잘림) "여전히 기어 내리지않은채로 스폰되고 날개쪽은 좀 가까이서 사선으로보면 뭍힌걸로보여", "F-14로 지정하고 런치하니까 기어가 뭍힌상태로 시작하는것같던데".
- **출격 때 기어가 묻힘 — 원인**: 갑판 출격 지점(`ACO_GameFlow.DeckPoints`)은 갑판 면(엘리베이터 충돌체 윗면)에서 0.63 m 위인데, 기체가 바퀴로 섰을 때 기준점 높이는 1.49 ~ 1.51 m다. 즉 순간이동 직후 바퀴는 모든 형식에서 갑판 속에 있다. 바퀴 충돌체는 "다 눌린 자리 + 반지름"에서 아래로 재는데 —
  - E: 시작점이 갑판 위 0.16 m(다 눌린 축 −0.87, 반지름 0.40) → 서스펜션이 한 프레임에 0.86 m를 튕겨 올려 섰다(우연히 됐다).
  - F-14: 바퀴가 작고(0.317) 낮아(축 −0.95 ~ −0.99) 시작점이 갑판 아래 1 ~ 4 cm → 바퀴가 갑판을 못 잡고 0.46 m 떨어져 동체 충돌체(`F14_Colliders`, 가장 낮은 곳 −0.17)로 얹혔다(바퀴 셋 모두 `isGrounded` false).
  - F-35B: 같은 문제를 6-372 때 겪어 캐터펄트를 쓰지 않는 형식만 올리고 있었다(`LiftOntoWheels`). 주석의 "E는 캐터펄트가 높이를 다시 맞춘다"는 틀렸다 — 출격 지점은 엘리베이터 위이고 SAV 캐터펄트는 붙을 때 높이를 그대로 둔다.
  - 기어 애니메이션은 원인이 아니다(형식 전환 · 무장 모형 켜고 끄기 · 모델 껐다 켜기 모두 내린 자세 유지 — ClientSim).
- **고침**: `ACO_StovlControl.SFEXT_O_VehicleTeleported`가 형식과 상관없이 `LiftOntoWheels`(다 눌린 바퀴 바닥이 아래 표면 + 5 cm가 되게 기준점을 옮김)를 한다. 기어를 올린 채 출격하면(`ACO_VehicleAutomation`이 이때 내린다) 접힌 바퀴로 재게 되므로 5프레임 뒤 `_LiftAfterTeleport`가 묻혀 있을 때만 한 번 더 올린다(속도 2 m/s 넘으면 안 함). 출격 지점 높이는 그대로 둔다.
- **플랩 헐넘버가 묻힘 — 원인**: F-14 안쪽 플랩 윗면의 앞 0.3 m(Main.E y 3.9 ~ 4.3)는 날개에 붙은 덮개판(`roll` 뼈 — 스포일러, 플랩 면 위 1 ~ 1.5 cm) 아래에 있고 플랩을 내리면 그 밑에서 빠져나온다(사용자가 말한 "면이 이중"). 헐넘버 판(y 4.28 · 글자 높이 0.50 m)은 위 절반이 덮개판 위, 아래 절반이 플랩 위에 걸쳐 있었다 — 판은 플랩 뼈를 따라가므로 플랩을 내리면 위 절반이 덮개판 밑 3 ~ 9 cm로 들어가 잘려 보였고, 올린 상태에서도 두 면의 단차 때문에 곡면 맞춤이 0.8 ~ 0.9 cm 어긋났다.
- **고침**: 판을 플랩의 드러난 띠(덮개판 뒤 끝 y = 4.20 + 0.117(|x| − 2.9) ~ 뒷전 y = 4.70 + 0.061(|x| − 2.9), 폭 0.39 ~ 0.49 m) 안으로 — 자리 (±3.6, 4.52), 축척 0.8 → 0.54(글자 높이 0.34 m, 4자 0.79 m · 6자 1.06 m). 곡면 맞춤 어긋남 0.1 cm.
- **확인(2026-12-07)**: 판 아래 표면 검사(4자 · 6자 × 189점 × 플랩 올림 · 내림) — 전부 플랩 면 위, 글자가 표면 위 0.1 ~ 0.3 cm. 가까운 사선 렌더(플랩 올림 · 내림) 글자 온전. F-14 표시 · 스튜디오 다시 설치 · Bake · Setup Check(기존 경고 2개만). ClientSim 출격 흉내(순간이동 + 이벤트 + 2프레임 뒤 착석) — F-14 · E · F-35B 모두 순간이동 직후 기준점이 갑판 위 1.32 ~ 1.36 m, 첫 프레임부터 바퀴 셋 `isGrounded`, 12프레임 안에 1.49 ~ 1.51 m로 가라앉고 바퀴 바닥이 갑판 ±0.1 cm · 피치 0.5° 안. 실제 LAUNCH 버튼 · VRChat 클라이언트에서는 미확인.

### 6-418. F-14 날개 끝 위치등이 날개 밖 허공에 뜸 · 정점 축척 두 번 (`ACO_F14Installer` — 2026-12-07)
- 사용자 "충돌방지등 위치가이상한데". 붉은 섬광(6-416 — 왼쪽 수직꼬리 끝 · 기수 아래)은 제자리였고, 이상한 건 날개 끝 위치등(좌 빨강 · 우 초록)과 날개 끝 비행운 자리였다 — 옆에서 보면 동체 위 허공에, 위에서 보면 날개 끝 바깥에 붉은 · 초록 빛이 떠 있었다.
- **원인 ①**: 날개 끝을 잴 때(`Tip`) `ACO_F35BInstaller.WorldVerts`를 썼다 — 스킨 메시를 축척 없이 굽고 변환 행렬을 곱해 SSY 부모 축척 1.2가 두 번 들어간다(6-412 · 6-416 교훈과 같은 함정). 날개 끝이 x 8.45가 아니라 10.14로 나와 다 편 날개에서 등이 1.7 m 바깥 · 1 m 뒤에 있었다.
- **원인 ②**: F-14 자리 = F-14 날개 끝 + (E 등 − E 날개 끝)으로 옮겼는데, E 날개 끝 정점은 끝 레일 뒤쪽이라 E 등은 그보다 1.5 m 앞이다 — F-14에 그대로 더하면 날개 앞 허공.
- **고침**: 정점은 `WorldVertsScaled`(축척 넣어 굽기 × 변환)로. 날개 끝 = 가장 바깥에서 20 cm 안 정점들의 가운데(F-14 날개 끝은 비스듬히 잘려 가장 바깥 한 점이 뒤 모서리) — 위치등은 그 자리에서 3 cm 바깥, 비행운은 그 자리. 날개 뼈를 따라가는 방식(`ACO_AnimatorMirror.WingFollowers`)은 그대로. 같은 함수를 쓰던 급유 프로브 끝(노즐 z 4.96)과 조준 레이저 시작점(기수 아래 y 1.09 · z 5.66 — 예전 y 1.41은 기수 안)도 함께 바로잡혔다.
- **확인(2026-12-07)**: F-14 설치 · Bake · Setup Check(기존 경고 2개만). ClientSim 출격 흉내 — 날개를 다 펴면 위치등이 날개 끝 가운데에서 3 cm · 비행운 0 cm, 접힌 자세에서 펴지는 동안 날개 뼈를 따라 움직임. 렌더(옆 · 뒤 위) — 날개 끝 · 글러브 위치등, 왼쪽 수직꼬리 끝 · 기수 아래 붉은 섬광. 접힌 주기 자세의 모습 · 밤 밝기는 미확인.

### 6-419. 위치등 · 충돌방지 섬광 모양을 모든 형식에서 SSY F-14 원본으로 통일 (`ACO_AirframeInstaller.UnifyNavLights` · `ACO_F14Installer` · `ACO_F35BInstaller` — 2026-12-07)
- 사용자 "위치등이랑 꼬리날개에 번쩍이는 등 위치랑, 이펙트 다맞아? 위치등 텍스쳐가 저게아니였던것같은데", "다른기체 파티클도 통일해줘".
- **원인**: 모든 형식이 E 프리팹의 공용 등(`EffectsController/AttachedEffects/NavLightL · R · L (1) · R (1) · NavLightFlashing`)을 쓰는데, Pit-bool E 원본은 `Default-Particle`(둥근 번짐) 크기 1 · 섬광 2였다. SSY F-14 원본은 같은 구성(1발 · 수명 1000 / 2초마다 0.1초 2발)에 SAV `star.mat`(별 빛살 — E 플레어와 같은 재질) 크기 2 · 섬광 4. F-14에서 사용자가 본 둥근 등은 E 것이었다. 또 6-416의 붉은 섬광 둘(왼쪽 꼬리 끝 · 기수 아래, 1.4초)은 원본에 없는 모양이었다.
- **고침**: `UnifyNavLights`가 공용 등 5개의 재질을 star, 크기를 2(위치등) · 4(섬광)로 — 자리 · 색 · 시간은 그대로. `ACO_AirframeInstaller.Install`과 F-14 설치가 부른다. F-14 섬광은 공용 섬광을 본떠 **두 수직꼬리 꼭대기(±1.39, 4.53, −9.0)** 에 흰 별 하나씩, 원본처럼 2초마다 0.1초 함께 번쩍인다(원본은 꼬리 위 5 m 선 위 아무 데서나 → 꼬리 사이 허공에서도 번쩍여 꼭대기 점으로 고정). 기수 아래 붉은 섬광은 원본에 없어 뺐다.
- **F-35B LEX 등**: E의 LEX 위치등 `NavLight? (1)`이 날개 끝과 같은 만큼 옮겨져 F-35B 동체 속(x ±0.13)에 묻혀 있었다 — F-35B에는 LEX가 없어 프로필 `HideShared`로 끈다.
- **Setup Check**: 공용 등이 star · 크기 2/4가 아니면 경고(고치기 = 맞추고 F-14 섬광 다시 만들기 · Bake). F-14 충돌방지등 검사는 `StrobeL/R` · star 재질까지 본다.
- **확인(2026-12-07)**: F-14 · F-35B 설치 · Bake · Setup Check(기존 경고 2개만) · 저장. ClientSim 렌더(어두운 배경, 위 · 뒤 옆) — E: 날개 끝 · LEX 별 위치등, 꼬리 위 흰 섬광 / F-35B: 날개 끝 별 위치등, LEX 등 꺼짐, 흰 섬광 / F-14: 날개 끝 · 글러브 별 위치등, 두 꼬리 끝 흰 섬광, 공용 섬광 꺼짐. 형식 전환(2 → 3 → 0 → 2)마다 LEX 등 · 공용 섬광 켜짐/꺼짐이 맞음. 실제 밤 밝기 · VRChat 클라이언트는 미확인.

### 6-420. F-14 급유 프로브 — 사용자가 고친 원본 애니메이션 기준으로 (`ACO_F14Installer.BuildProbeTip` — 2026-12-07)
- 사용자 "프로브 애니메이션 이상해보여서 내가 수정했거든? 수정한거 기준으로 만들어줘" — SSY 원본 클립 `studio_symphony/B-F14ADverRE1/anime/prob.anim`을 직접 고침(Unity에 저장 안 된 상태였어서 저장함). 원본은 1.5초 동안 프로브가 세워지며 돌아 올라오는 모양, 고친 것은 1초 · 문이 열리고(0.25초부터) 프로브가 같은 자세로 앞 · 위 · 바깥으로 미끄러져 나온다.
- ACO 컨트롤러 복사본(`ACO_B-F14RE.controller`)은 원본 클립을 그대로 가리켜 따로 바꿀 것 없음. 프로브 끝(`ACO_ProbeTip`)은 설치 때 클립 끝 자세에서 재므로 F-14 설치를 다시 — 노즐 끝 z 4.96 → **5.30**(기체 기준 0.77, 2.42), 드로그 연결점은 1.13 m 앞(6.43).
- **주의**: `prob.anim`은 유료 SSY 폴더(커밋 안 함) 안이라 고친 내용은 이 PC에만 있다. SSY 패키지를 다시 가져오면 원래 애니메이션으로 돌아가므로 다시 고친 뒤 F-14 설치를 한다.
- **확인(2026-12-07)**: 렌더 — 다 편 자세에서 노즐 끝 표시가 프로브 끝, 접힌 자세(0 · 0.5초)에서 프로브가 동체 밖으로 나오지 않음. Bake · Setup Check(기존 경고 2개만) · 저장. ClientSim — 급유 신호(E `PROBE`)를 켜면 F-14 `prob`가 따라 펴지고 끝 자세의 프로브 끝이 설치 때 잰 자리와 같음, 끄면 접힘. 원본 컨트롤러 그대로라 켠 뒤 펴지기 시작까지 · 끈 뒤 접히기 시작까지 최대 약 1초 늦었다(전이에 종료 시간 0.75) → 6-421.

### 6-421. F-14 급유 프로브 반응이 늦음 — 재생 위치 층으로 (`ACO_F14Installer.BuildController` · `ACO_AnimatorMirror.UpdateProbe` — 2026-12-07)
- 사용자 "반응이늦는거 고쳐줘". 원인: SSY 원본 컨트롤러의 프로브 층은 bool `prob`로 두 상태(prob 0 = 정방향 · prob = 거꾸로)를 오가는데 전이마다 종료 시간 0.75가 걸려 있어, 켜고 끈 뒤 지금 상태의 다음 0.75 지점까지 기다렸다(클립 1초 기준 최대 약 1초). 또 처음 상태가 거꾸로 재생이라 스폰 · 형식 전환 때 펴진 자세에서 접히는 장면이 한 번 보였다.
- **고침**: ACO 컨트롤러 복사본에서 원본 프로브 상태 둘의 동작을 비우고, 맨 위에 재생 위치 층 `aco probe`(float `aco_probe` 0 접힘 ~ 1 다 폄 — 가변익 · 주기 층과 같은 방식)를 둔다. `ACO_AnimatorMirror`가 SAV `PROBE`를 따라 그 값을 클립 길이(`ProbeTime` = 1초)에 걸쳐 바로 움직인다 — 다음 프레임부터 움직이고, 중간에 바꾸면 그 자리에서 되돌아간다. 처음엔 그 자리 값에서 시작해 접히는 장면이 없다. 별칭 PROBE → prob는 뺐다. 각 화면이 SAV 애니메이터 값(이미 동기화됨)으로 따로 움직인다.
- **Setup Check**: F-14 묶음 검사에 `ProbeLayerOk`(컨트롤러에 층 · 값, 미러에 `ProbeParam`)를 더했다.
- **확인(2026-12-07)**: 컴파일 · F-14 설치 · Bake · Setup Check(기존 경고 2개만) · 저장. ClientSim — 스폰 직후 0(접힘, 움직임 없음), 켜면 다음 프레임부터 올라 약 1초에 1 · 프로브 끝이 설치 때 잰 자리, 펴는 중(0.32)에 끄면 그 자리에서 되돌아 접힘, 끄면 약 1초에 0. Udon 오류 0. VRChat 클라이언트 · 원격 화면은 미확인.

## 후방석(WSO)

### 6-344. F형 후방석 탑승 — 브리핑 패널에서
- **사용자 결정(2026-11-21)**: 출격한 F형이면 브리핑 패널(명단 칸 카드)을 눌러 뒷자리에 탄다. 탈 수 있는 사람 = 좌석에 앉아 있지 않은 누구나(명단 여부 무관). 조종사가 승객을 내리게 하는 기능은 넣지 않는다(필요하면 나중에).
- **조건**: 그 슬롯 기체가 F형 + 조종석에 사람(`Occupied` — 갑판이든 공중이든) + 뒷자리 빔. 카드에 `뒷자리 비어 있음 · 눌러서 탑승`(내 슬롯이면 `뒷자리 비어 있음`), 앉아 있으면 `뒷자리: 이름`(SAV `SeatedPlayers` — 모든 화면 같음). 빈 슬롯인데 기체가 사용 중인 카드도 같다.
- **탑승**: 카드 클릭(`ACTION_JOIN_SLOT` — 슬롯 주인 · 사용 중 거절보다 먼저) → 암전 → 어두워진 뒤 조건을 다시 보고 뒷자리 좌석 `Interact`(조종사 탑승과 같은 방식, 멀리서도 좌석으로). 1.5초 뒤 못 앉았으면 "뒷자리에 이미 사람이 있습니다"(동시에 누르면 좌석은 한 명만 받는다). 이미 다른 좌석이면 "지금 좌석에서 먼저 내리세요".
- **내릴 때**: 기체 확장 `SFEXT_P_PassengerExit`(이 화면의 나) — 공중(`Taxiing` 아님)이면 브리핑실로(암전), 갑판 · 지상이면 그냥 내린다. 형식 전환 · 미션 끝 · 폭발 등으로 이미 옮기는 중이면(2초 안) 겹치지 않는다.
- 승객은 명단 밖이라 격추 · S랭크 · 출격 인원 · 보상과 무관. 조종사가 내리면 기존대로(빈 기체 회수 때 승객 브리핑실로, 6-343).
- **검토 반영(2026-11-21, 사용자 결정)**: 명단에 있는 사람은 다른 기체 뒷자리에 탈 수 없다(출격과 겹쳐 끌려가는 문제를 원천 차단). 뒷자리에 앉은 채로는 명단에 들어올 수 없다. 탑승 안내 줄은 명단 밖 · 좌석 밖일 때만 `뒷자리 비어 있음 · 탑승`, 그 밖엔 `뒷자리 비어 있음`. 파괴된 기체는 탈 수 없다.
- **내릴 때(바뀜)**: 공중이거나 **안전 구역(항모 등) 밖**이면 브리핑실 — 조종사 격추 판정과 같은 구역 기준(SAV는 적 지형 · 물 위도 지상으로 본다). 좌석 내리기가 늦는 경우의 재시도는 넣지 않는다(리스폰 버튼으로 돌아올 수 있음 — 사용자 결정).
- **형식 전환 보강**: 출격 카운트다운 · 미션 시작 중 잠금(무장 · 강화와 같게), 파괴 중 거절, 승객 대기 중 조종석이 차거나 파괴되면 취소 + 안내("기체 형식을 바꾸지 못했습니다"). 빈 기체 회수 때 승객 강제 하차는 한 번만 보내고 5초 뒤엔 그냥 회수(승객째 보관 장소로). 관전 카메라 · CIC 고글의 슬롯 이름도 지금 형식.

### 6-346. F형 후방석 화면 — 지도 · RWR · 미션 · 비행 · 조종사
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

### 6-400. F형 후방석 화면 글자 고정 크기 (`ACO_HUDBuilder.RearFixSize`, 2026-12-03)
- **요청(2026-12-03 사용자 "뒷좌석에 텍스트들 막 커졌다작아졌다하던데" → "고정크기로하고") — 글자 고정 크기**: 화면 글자 4개(범례 · RWR · 미션 · 조종사)가 자동 크기 맞춤(최대의 35%까지)이라 0.15초마다 바뀌는 글자 폭(미사일 거리 숫자, CLEAR ↔ LOCKED ↔ MISSILE, 남은 시간 · 격추 자릿수, 조종사 · 무장)을 따라 크기가 계속 바뀌었다. 이제 자동 크기를 끄고, 빌더(`ACO_HUDBuilder.RearFixSize`)가 가장 긴 경우(번역 표의 한 · 영 · 일 — RWR 미사일 8발 · 99,999m, 미션 페이즈 26/26 · 표적 888/888 · 59:59 · 격추 8888, 조종사 12자 콜사인 · 14자 이름 · 무장 · 지원 GUARDIAN DRONE x3)가 칸에 들어가는 고정 크기를 정한다 — 범례 0.112 · RWR 0.068 · 미션 0.093 · 조종사 0.070(예전 최대 0.16 · 0.1 · 0.14 · 0.12). 더 긴 이름은 끝이 잘린다. Setup Check "F형 뒷좌석 화면이 예전 판"(`RearCockpitCurrent` — 자동 크기 글자가 있으면) [고치기] = 뒷좌석 화면 다시 만들기 → Bake. 확인(2026-12-03): 다시 만든 뒤 Setup Check 오류 0.

### 6-363. F형 후방석 HUD · 전방 카메라 화면 (`ACO_FlightHud` 후방석 모드, `ACO_RearCockpit.ForwardCamera`)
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

### 6-393. 동료 락온 표시 — 조종사 ↔ 후방석 (`ACO_TargetMarkers` 동료 락온 · `ACO_VehicleUpgrades.CrewPublish` · `NetCrewLocks`, 2026-12-03)
- **요청(2026-12-03 사용자 "후방석에서 전방석이 뭘락온했는지, 전방석에서 후방석이 뭘락온했는지 알수있는 방법이 있어?" → "표시만해주고 다중락온도 표시한다면?" → "주황색이 좋을것같고, 락온시도하는 타겟을 기준으로하자 락온이 겹칠걸 예상해서 텍스트를 붙여주는게 좋을것같아" → 부하 확인 → "그렇게하자 진행해")**: 2인승(F형)에서 상대 좌석이 지금 고른 무기로 락온을 **시도하는** 표적(칸에 표적이 들어 있으면 — 단일 · 다중 최대 8칸, 후방석 미사일은 1칸)을 내 화면에 보여 준다. 표시만 — 락온 · 발사에는 영향 없음.
- **모양**: 그 표적 마커와 같은 방향에 주황(`ACO_MarkerCrew`, 1 · 0.6 · 0.12) 사각 테두리, 크기 = 마커 × `CrewFrameScale`(1.3), 깊이 `CrewFrameNear`(0.955 — 내 락온 테두리 0.97보다 앞, 마름모 0.94보다 뒤). 테두리 왼쪽 아래 바깥에 주황 글자 — 후방석 화면 `PLT`, 조종석 화면 `WSO`(`CrewPilotLabel` · `CrewWsoLabel`). 설계 때는 마커 아래였으나 아래는 이름표(종류 · 거리 · 체력) 자리라 왼쪽 아래로 옮겼다. 시도 중엔 초당 `CrewBlinkRate`(4)번 깜빡이고(테두리 · 글자 렌더러만 껐다 켠다), 락온되면 켜진 채. 내 빨간 테두리 · 마름모와 따로 그려 같은 표적을 둘 다 노리면 둘 다 보인다. 위 `TGT`는 그대로.
- **그리는 범위**: 표적 마커 루프에서 내 락온처럼 머리 뒤(`BEHIND_DOT`) · 재밍 끊김에도 빠지지 않는다. 화면 밖 화살표는 없다. 마커가 없는 표적(10km 밖 · 숨김 · 격파 · 마커 풀이 꽉 참)은 그리지 않는다. 격실 · 브리핑실(실내)에선 다른 마커처럼 끈다.
- **보내기**(`ACO_TargetMarkers.ReadCrew` → `ACO_VehicleUpgrades.CrewPublish`, 매 프레임): 지금 탄 기체(뒷자리 포함 — `WeaponVehicles[g].InVehicle`, 0.25초마다 다시 찾음)의 `ACO_VehicleUpgrades`에 칸 코드 8개를 넘긴다. 코드 = 유닛 번호 + 1(못 찾은 표적은 0), 락온되면 `CREW_LOCKED`(0x8000) 비트. 기체 쪽이 정한다: 지금도 비었고 보낸 것도 비었으면 바로 끝, 상대 좌석이 비었으면 보내지 않음(보낸 기록을 지워 누가 앉으면 '바뀜'으로 보냄 — 0.3초 간격 안이면 그 뒤 프레임에), 바뀌었으면 0.3초마다만, 그대로면 비어 있지 않을 때 3초마다 다시. 16비트 8칸을 int 4개에 담아 `NetworkEventTarget.Others`로 `NetCrewLocks(int, int, int, int)`(음수를 short로 바꾸지 않고 `& 0xFFFF` · `>> 16`으로만 다룬다).
- **받기**(`NetCrewLocks`): 초기화 전(EntityControl 없음)이면 버린다. `NetworkCalling.CallingPlayer`가 지금 이 기체의 상대 좌석(내가 조종석이면 `RearPlayerId`, 후방석이면 조종석 플레이어)이 아니면 버린다. 받은 것을 두고 0.5초마다 상대가 그 좌석을 떠났거나 7.5초 넘게 안 오면 지운다. 표적 마커는 지금 탄 기체의 것만 읽는다(`GetCrewCodes` — 칸 배열을 한 번에).
- **비용(ClientSim 측정)**: 표적 마커 `PostLateUpdate` — 동료 표적 3개일 때 약 +65µs(950 vs 885µs, 에디터 VM · 켜진 유닛 32), 동료 락온이 없거나 기체 밖이면 차이 없음(측정 오차 안). 네트워크: 락온을 시작 · 바꿀 때 최대 초당 3번 + 시도 중 3초마다 1번, 이벤트 하나 16바이트 정도(NPC 전투기 상태 동기화 한 번보다 작다). 1인승 · 혼자 탄 F형은 보내지 않는다.
- **디버깅(2026-12-03, ClientSim)**: ClientSim은 `Others` 이벤트를 버려서, 보내기는 `CrewPublish`를 직접 불러 판단만(상대 없음 안 보냄 · 앉으면 보냄 · 같으면 안 보냄 · 0.3초 안 바뀜 대기 · 3초 재전송 · 빈 목록 한 번 · 상대 내림 기록 지움 · E형 안 보냄 — 모두 맞음), 받기는 같은 이벤트를 `All`로 쏴 확인(락온 비트로 음수가 된 int · 8번째 칸까지 그대로 풀림, 조종석/후방석 글자, 상대 좌석 빔 · E형 · 초기화 전은 버림, 상대가 내리면 0.5초 확인으로 지움, 7.5초 안 오면 지움, 받은 표적에 테두리 — 10km 밖 표적은 마커가 없어 안 그림). 조종석 · 후방석 실제 두 사람 시험은 남음.
- **설치**: HUD 프리팹 생성기(`ACO_HUDBuilder.EnsureLockVisuals` → `EnsureCrewLockFrames` — `CrewLock_0~7` 테두리 + `Label`, TGT 글자와 같은 글꼴 · 오버레이 머티리얼) · `ACO_PrefabVersions` ACO_HUD 판 4. Bake(`ACO_SceneBaker.Aircraft` 무기 묶음)가 `WeaponVehicleUpgrades`를 `WeaponVehicles`와 같은 순서로 넣는다 — 길이가 다르면 동료 락온을 쓰지 않는다.

| 상황 | 처리 |
|---|---|
| 1인승(E · F-35B) · F형에 혼자 | 표시 없음, 이벤트도 안 나감 |
| 상대가 무기를 바꿈 | 새 무기 칸으로 다시 보냄(빈 무기 · 기총이면 빈 목록) |
| 다중 → 단일 무기 | 남는 칸이 0이 되어 꺼진다 |
| 상대가 내림 · 폭발 · 미션 끝 | 0.5초 좌석 확인으로 지움 |
| 늦게 앉음 | '바뀜'으로 보냄(0.3초 간격 안이면 0.3초 뒤, +3초 재전송) |
| 같은 표적을 둘 다 노림 | 빨간 테두리 · 마름모 + 주황 테두리 둘 다 |
| 함선 부위 | 가장 가까운 부위 마커(내 락온과 같은 `FindUnitOf`) |
| 상대 표적이 머리 뒤 · 재밍 중 | 그대로 그린다 |
| 10km 밖 · 마커 풀 꽉 참 | 안 그린다 |
| 다른 기체에서 온 이벤트 · 좌석 아닌 사람 | 버린다 |
| 이전 버전 인스턴스와 섞임 | 이벤트가 없거나 유닛 번호가 다를 수 있다(새 인스턴스에서 확인) |
| 고개를 빨리 돌림 · 짧은 표적 | 0.3초 간격이라 잠깐 잡힌 표적은 안 보일 수 있다 |
| 목표(TGT) 표적 | 위 TGT, 왼쪽 아래 PLT/WSO |

### 6-415. F-14 RIO 피닉스 — 장거리 레이더 스코프로 지정해 쏘는 AIM-54 (`ACO_PhoenixScope` · `ACO_DFUNC_Missile.RadarDesignate` · `ACO_Missile.PhoenixGuide` · `Editor/ACO_PhoenixInstaller.cs` — 구현 2026-12-06)
- 사용자(2026-12-06): "2발로하자 … 장거리 레이더를 보며 지정해서 초장거리 피닉스 미사일을 쏠수있게" · "동체아래 달리는건 보이는것만 4발 2발은 재장전 슬롯이 2개에 탄약은 LAAM이랑 비슷한수준으로하고 특수대공 효과를 받게하자" · "고속으로 이동중에 클릭이 제대로 안될텐데 … 종말속도는 에이스도 반응하지못할정도로 … 락온거리랑 사거리는 효과안받고 고정 30km … 60도 각도를 시각적으로 … 중간유도 넣자" · "커서를 만들어서 왼쪽스틱으로 커서움직이게하고 왼쪽 트리거를당기면 커서랑 가장가까운적이 락온" · "좋아 이렇게가자" · (구현 중) "디스플레이 부동소수 에러로 z파이팅이 일어나거나 깨져보이지 않게 셰이더로".
- 장착(모든 화면): 특수무장이 동체 아래(UGB · 4AGM · LGB · 4AAM)면 글러브 파일런 AIM-54 2발, 아니면(글러브 특수무장 · ECM · 없음) 동체 아래 4발 — 앞 2발이 슬롯(쏘면 사라지고 장전되면 다시), 뒤 2발은 장식. `WeaponVis_F14/PHX_Belly` · `PHX_Glove`(F-14 설치가 AIM54_Belly · AIM54_Glove 복사본으로), 고르기 · 발사 지점 · 슬롯 표시는 스코프가 0.25초마다 지금 특수무장 ID로 바꿔 낀다.
- 무장 `RIO_PHX`(WSO_MSL 사본 + LAAM 값): 탄 16 · 슬롯 2 · 장전 10초 · 피해 200 · 락온 2초 · 락온 거리 30 km 고정(락온 거리 강화 무시) · 특수 대공 강화(피해 · 탄 · 장전 · 락온 속도 · 범위 · 선회) · AIM-54 콜드 런치 탄(`ACO_Missile_AAM_AIM54`) · 근접 신관 20 m · 수명 45초 · 대응책 무시. 조종사 다이얼엔 없고 SaccEntity 확장(보급 · 리셋 · 폭발). `ACO_WsoWeapon`이 형식 프로필 `RearPhoenix`면 WSO_MSL 대신 켠다(뒷자리 사람 강화). 비행 HUD 뒷자리 잔탄 줄은 `PHX`.
- 스코프(후방석 위 화면 칸을 꽉 채운다 — 지도는 아래 화면, F-14일 때 전방 카메라 화면 · 카메라 · 범례는 끈다. 화면 면(렌더러)은 후방석에 앉은 본인 화면에서만 켠다 — 조종사 · 다른 플레이어 화면엔 빈 부채꼴도 그리지 않는다, 2026-12-06 사용자 "빈 화면도 끄게 하자 최적화를 위해"): heading-up ±45° 부채꼴 · 30 km · 10 km 링 · 2 km 최소 거리 점선 · 0/±15/±30° 방위선 · 스윕. 적 항공기(무장 Targets)만 — 노랑 네모, 락온 못 하는 것(2 km 안 · 기수 45° 원뿔 밖)은 흐리게. 다음에 당기면 고를 적(지금 표적이 아닌 것 중 커서에 가장 가까운 락온 가능한 적)에 괄호, 락온 중엔 진행도 원호 + 깜빡이는 괄호, 락온되면 큰 빨간 네모. 미사일은 마름모(ACTIVE = 깜빡 + 원, LOST = 회색 X). 글자 3줄(호 위, 12자 두 칸): `PHX 남은 탄` + `NO TGT` / `LOCKING` / `LOCK 18.2`, 미사일은 한 줄에 둘씩 `M1 TTI 12` / `M1 ACTIVE` / `M1 LOST`. 배치: 꼭짓점이 화면 아래 가운데(uv 0.5, 0.045) · 반지름 0.675 — 부채꼴 폭이 화면 폭(0.955)을 채우고 호 꼭대기가 0.72, 글자는 0.78 위.
  - 사각형 한 장의 픽셀 셰이더(`ACO/PhoenixScope`)가 글자(5×7 글꼴 — 셰이더 상수)까지 모두 그린다 — 겹친 면이 없어 먼 좌표에서도 z-파이팅이 없다. 계기판 면과도 정점을 시점 공간에서 카메라 쪽으로 6 mm 당기고 깊이 오프셋. 값은 `MaterialPropertyBlock` 낱개 벡터(`_C0~15` · `_M0~3` · `_T0~5` — 글자는 float 하나에 6비트 3자). 부채꼴 반각 · 최소 거리(`_FanAngle` · `_MinRange`)도 스크립트가 넣고, 자리(꼭짓점 · 반지름)는 셰이더 상수 — 머티리얼에 남은 예전 값과 어긋나지 않는다.
- 조작(RIO): VR 왼쪽 스틱 = 커서(`CursorSpeed` 0.85 반지름/초 — 부채꼴 폭을 약 1.7초, 놓으면 그 자리, 부채꼴 안으로 묶음), 왼쪽 트리거 = 커서에 가장 가까운 락온 가능한 적 락온 시작(무장 LockTime — 락온 속도 강화 반영). 락온(시도 포함) 중에 다시 당기면 **지금 표적이 아닌 것 중** 커서에 가장 가까운 적으로 옮겨 처음부터 락온 — 당길 때마다 커서 근처 두 적을 오간다. 다른 락온 가능한 적이 없으면 아무 일도 없다(지금 락온 유지). 데스크톱 WASD · F. 발사 = 오른쪽 트리거 · 스페이스(락온된 때만 — 무유도 발사 없음, 활주 중 못 쏨). 앉을 때마다 커서 가운데 · 락온 없음.
- 락온 해제(커서는 그대로): 표적 격추 · 사라짐 · 30 km 밖 · 2 km 안 · 기수 45° 원뿔 밖 · 부채꼴 밖. 무장 락온 칸 0을 스코프가 직접 채워(`Designate`) 후방석 표적 마커 · 동료 락온 표시가 그대로 읽는다 — 조종사 화면 글자는 `PH`(`ACO_TargetMarkers.CrewPhoenixLabel`). 조종사가 기수 안에 붙잡아 둘 적을 알아야 하므로(2026-12-06 사용자 OK): ① 동료 락온 표적은 표적 마커 표시 거리(10 km) 밖에서도 마커 + 주황 테두리를 그린다(피닉스 30 km) ② 중간유도 중인 미사일의 표적도 락온 칸 뒤쪽 칸(8칸 중 뒤 4칸 — 피닉스 락온 칸은 0번뿐)에 '락온'으로 실어 보낸다 — RIO가 락온을 다른 적으로 옮긴 뒤에도 테두리가 남고, 미사일이 ACTIVE · LOST · 끝나면 빠진다. 같은 적이 락온 칸에 이미 있으면 그 칸만(테두리 하나, 고정 표시).
- 비행(`ACO_Missile.PhoenixMidcourse`): 콜드 런치 뒤 중간유도 — 요격점 위로 남은 거리 × 0.2(최대 5 km) 높이를 겨눠 솟았다가, ACTIVE 거리 + 4 km부터 높이가 0으로 줄어 내리꽂는다(최고 1,300 m/s · 가속 250 · 선회 60°/초 — 30 km 약 25초). 표적 4 km 안이면 ACTIVE — 최고 2,400 m/s · 가속 1,500 · 선회 300°/초 · 시커 120° · 비례항법 N 4, 1초 락 유지. 대응책은 처음부터 무시(사실상 플레어 · 노칭 면역).
- 중간유도(`ACO_PhoenixScope.GuidanceOk` — 모든 화면이 같은 규칙, 0.1초마다): 쏜 기체가 살아 있고 · 뒷자리에 사람이 있고 · 표적이 기수 45° 원뿔(`ConeAngle`) 안. 하나라도 아니면 그 미사일은 표적을 놓친다(다른 표적으로 옮기지 않음 — 빗나감 무전). ACTIVE 뒤엔 RIO · 기체와 무관하게 끝까지.
- 유도 원(45° — 조종사 · RIO 화면만): 락온(시도 포함) 중이거나 중간유도 중인 미사일이 있으면, 기수 축 45° 원뿔 위 띠(반지름 500 m 구면, 폭 0.2° · 불투명도 초록 0.45 / 노랑 0.6 / 빨강 0.75 — `ACO/PhoenixRing`. 2026-12-06 사용자 "조금 반투명하거나 얇아도": 처음엔 폭 0.4° · 0.85 / 0.9 / 0.95). 점선(둘레 90칸 · 칸의 55%만 — 셰이더 `_Dashes` · `_DashFill`, 2026-12-06 사용자 "락온범위 원은 점선으로"). 조종 HUD처럼 기체 앞 고정(매 프레임 내 머리 위치 + 기체 자세 — 시준) · 사물에 가려지지 않고 늘 맨 위(깊이 판정 없음 · Overlay 큐 — 2026-12-06 사용자. 처음엔 두 좌석 사이 고정 · 조종석 · 기체 뒤로 가려짐). 지켜보는 표적(락온 · 중간유도 표적) 중 가장 벗어난 것 기준 초록 / 가장자리 10° 안 노랑 / 밖 빨강 — 스코프 부채꼴 가장자리도 같은 색. 조종사 화면은 동기화된 락온 표적 + 자기 화면의 미사일로 본다.
- 동기화(스코프 Manual, 오너 = 지금 RIO — 앉을 때 가져감): 락온 표적 번호 · 락온 완료 · 장전 슬롯 비트 · 남은 탄(바뀔 때 0.25초마다). 늦게 들어온 화면은 처음 받은 한 번(시작 20초 안)만 슬롯 · 탄을 맞춘다(남은 미사일 모형).
- 예외(승인 표): 뒷자리가 비었거나 다른 형식 — 없음 · 쏘기 전 표적 격추 · 원뿔 · 거리 밖 — 락온 풀림, 커서 그대로 · 놓친 미사일은 다른 표적으로 안 옮김 · RIO가 내리거나 기체 격추 — 중간유도 끊김(ACTIVE 뒤면 계속, 판정은 쏜 RIO 화면) · 지상 표적 없음 · 격추 점수 = RIO · 보급은 LAAM처럼 · 늦게 들어온 화면도 남은 미사일 · 격납고 미리보기는 고른 특수무장에 맞는 AIM-54 자리(`ACO_F14Studio.BakeWeapons`가 묶음마다 함께 굽는다) · CIWS 요격 그대로 · 같은 표적 두 발 가능 · 유도 중 다시 락온 가능 · 조종사 입력 무관 · 다시 앉으면 커서 가운데 · 락온 없음.
- Setup Check: F-14 항목에 피닉스 설치 점검(`ACO_PhoenixInstaller.Installed`) → [고치기] = F-14 설치 다시 + Bake. 격납고 미리보기 기체에 피닉스 무장이 새로 구워지면 항모 거리 숨김(6-409)의 `PreviewRoot` 렌더러 목록이 낡았다고 나온다 → 그 [고치기](다시 맞추기).
- 확인(2026-12-06, 에디터): 스코프 렌더(부채꼴 · 접촉 · 락 상자 · 커서 · 글자) · 장착 렌더(UGB → 글러브 2발, LAAM → 동체 4발) · Bake(RIO_PHX 공중 표적 181개, 기체 4대 스코프 · HUD `WsoPhoenix` · 마커 무장) · Setup Check 기존 경고만. 인게임 비행 · 발사는 아직.
- **수정(2026-12-06 — 사용자 플레이 뒤)**: "60도는 너무 넓은것같은데 45도 정도로 … 화면은 정사각형인데 부채꼴이라 윗부분이 잘리는거같네, 그리고 커서 감도를 지금의 절반정도로하고, 다시한번 트리거당기면 지금타겟이 아닌 가장가까운 다른타겟으로".
  - 원뿔 · 부채꼴 60° → 45°(`ACO_PhoenixInstaller.ConeAngle` 하나가 스코프 `ConeAngle` · `FanAngle` · 유도 원 메시 · 머티리얼 값을 정한다), 경고 폭 10°는 그대로(35°부터 노랑).
  - 화면 배치: 예전엔 ±60° 부채꼴이 폭에 묶여 반지름 0.56(화면 아래 60%)뿐이고 위 40%는 글자 5줄이었다 → ±45°는 같은 폭에서 반지름 0.675(호 꼭대기 0.72), 글자는 3줄(미사일 둘씩 한 줄)로 호 위.
  - 커서 속도 1.7 → 0.85. 다시 당기기 = 지금 표적을 뺀 가장 가까운 적(위 조작). 괄호(미리 보기)도 그 "다음 표적"을 가리킨다.
  - 예전 설치 감지: `ACO_PhoenixInstaller.Installed`가 스코프의 각도 · 커서 속도까지 본다 → Setup Check [고치기](F-14 설치 다시 + Bake).
  - 기어(같은 날 "스폰할때 기어가 접혀있는것처럼보이던데"): SSY 컨트롤러의 기어 층 처음 상태가 `GearDown`(올리는 클립을 거꾸로 — 다 접힌 자세에서 시작)이라 모델이 켜질 때마다(형식 전환 · 스폰 · 리스폰) 접힌 채 나와 4초 동안 내려왔다(ClientSim 실측: 켜진 직후 앞바퀴 뼈 121° → 4.5초 뒤 2°). F-35B 컨트롤러는 처음 상태가 `instantgeardown`(바로 내린 자세)이라 문제가 없었다 → `ACO_F14Installer.FixGearDefault`가 컨트롤러 복사본의 처음 상태를 `instantgeardown`으로, Setup Check `GearDefaultOk`.
  - 확인(ClientSim 2026-12-06): F-14로 바꾼 직후 0.3초부터 6초까지 기어 뼈 자세 변화 없음(내린 자세 · 상태 `instantgeardown`). 스코프: 접촉 4개 중 커서에 가장 가까운 2번 → 당김 → 미리 보기가 4번으로 → 당김 → 다시 2번, 방위 −50° 적은 목록에서 빠지고 −42°는 락온 가능, 1.4 km 적은 락온 불가, 락온 약 1.35초(테스트 저장이 특수 대공 최대 강화 — 락온 속도 ×1.5, 피해 500 · 선회 90°/초 · 탄 32). 발사 2발: 한 발은 로프트(3,000 → 4,134 m) · 표적 4 km에서 ACTIVE(2,400 m/s) · 14.7초에 16 km 표적 명중(체력 132 → 0), 다른 한 발은 3초 뒤 기수를 돌려 표적이 59°가 되자 0.5초 안에 LOST. 가장자리 색: 표적 37°에서 노랑.
  - 기어를 올린 채 LAUNCH(같은 날 "기어 올린 채 LAUNCH하는 것도 고쳐줘"): 출격 정리(6-254)는 SAV 애니메이터에만 `instantgeardown` 트리거를 건다. 미러는 트리거를 옮기지 않아 모델은 `gearup = false`만 받고 내리는 애니메이션(F-14 4초 · F-35B 8초)을 처음부터 돌렸다 — 갑판에 접힌 채 나와 천천히 내려옴.
    - 먼저 해 본 것: 모델에도 같은 트리거 → 상태는 `instantgeardown`으로 가지만 그 상태가 빈 상태(Write Defaults)라 올린 자세가 그대로 남았다(F-14 실측 3초 넘게 94° · 다시 올리기 전까지 안 내려옴). 쓰지 않는다.
    - 고침(`ACO_AnimatorMirror`): SAV 기어 층(`Gear`)이 `instantgeardown` 상태에 들어간 때 한 번, 모델 기어 층의 `GearDown` 상태를 끝(재생 위치 1)으로 `Play` → 그 프레임에 내린 자세, 곧 `Down`으로 넘어간다. 상태를 보므로 다른 사람 화면도 같은 길(먼 화면 3프레임 간격으로도 놓치지 않음 — 상태가 남아 있다). 켜진 직후 첫 확인 때는 건너뛰지 않는다(모델은 처음부터 내린 자세). 모델 컨트롤러에 `Gear` 층 · `GearDown` 상태가 없으면 아무것도 하지 않는다. 설치 도구 · 컨트롤러 · Bake 변경 없음.
    - 확인(ClientSim 2026-12-06, 기어 올림 → DFUNC_Gear 리스폰 이벤트): F-14 0.1초 뒤 앞바퀴 · 주바퀴 · 기어 문 뼈가 내린 자세와 0°(전 133° · 123° · 125°), 1초 뒤 상태 `Down`. F-35B도 0.1초 뒤 일반 내림이 끝난 자세와 같다. 그 뒤 일반 올림 · 내림(F-14 4초 · F-35B 8초)은 그대로.
  - 유도 원 · 후방석 화면(같은 날 "45도 원 조종hud처럼 전방고정에, 사물 무시하고 위에 보이게" · "후방석하단은 전방카메라가 아니라, 지도를 넣어주고 상단레이더스코프 화면칸에 맞게" · "F-14에서 지도 범례는 안보이게"):
    - 유도 원: `ACO/PhoenixRing` 깊이 판정 없음(ZTest Always) · Overlay+10 큐, `ACO_PhoenixScope.PostLateUpdate`가 보이는 동안 원을 내 머리 위치 + 기체 자세로 놓는다(`ACO_FlightHud`와 같은 방식). 늘 맨 위가 되자 후방석에서 띠가 계기판 · 지도 화면을 가로질러 눈에 띄어, 폭을 반(0.4° → 0.2° — `ACO_PhoenixInstaller.RingHalfWidth`, 메시는 설치 때 다시 굽는다)으로 줄이고 불투명도를 낮췄다(`RingAlphaGreen/Yellow/Red` 0.45 / 0.6 / 0.75 — 경고 색일수록 진하게. Setup Check는 초록 불투명도로 예전 설치를 가린다). 이어서 점선으로(사용자 "락온범위 원은 점선으로" — 셰이더만: 메시 uv.x(둘레 0→1) × 90칸, 칸의 55%만 그리고 끝은 픽셀 폭만큼 부드럽게. 설치 · 메시 변경 없음). ClientSim: F-14 후방석 락온 중 점선 원이 하늘 · 구름 · 계기판 위에 보임.
    - 조종사 화면 확인(2026-12-06 사용자 "파일럿이 락온하거나 유도중인 적이 보이는지" — ClientSim에서 조종석에 앉아 받은 동료 락온 코드 · 동기화 표적을 넣어 흉내): 6 km 표적엔 주황 테두리 + `PH` · 점선 원이 보인다. **한계 둘**: ① 동료 락온 테두리는 표적 마커가 있어야 그려져 마커 표시 거리(`ACO_TargetMarkers.MaxDistance` 10 km) 밖 표적(16 km로 확인)은 조종사 화면에 원만 보이고 표적 표시가 없다(피닉스는 30 km까지 락온) ② RIO가 락온을 다른 적으로 옮기면 먼저 쏜 미사일의 표적(중간유도 중)은 조종사 화면에 표시가 없다 — 원 색에만 반영. → 사용자 OK로 둘 다 고침: `ACO_TargetMarkers` 마커 거리 제한에서 동료 락온 표적은 빼고(`crewK >= 0`), `ReadCrew`가 피닉스 무장(`RadarDesignate`)이면 `ScanGuided`(0.25초마다 `GetFlight` · `GetPhoenixState() == 0` · 표적이 바뀔 때만 `FindUnitOf`)로 유도 표적을 뒤 칸에 싣는다. ClientSim: 조종석 수신 흉내로 14.7 km 표적에 테두리 + PH 보임 / 후방석에서 발사 뒤 락온을 옮기면 보내는 코드가 [새 락온, …, 유도 표적] · 같은 적이면 한 칸 · 명중 뒤 지워짐. 두 사람 사이 실제 전송은 미확인.
    - 스코프 화면 끄기(2026-12-06 사용자 "레이더스코프야, 빈 화면도 끄게 하자 최적화를 위해"): `ACO_PhoenixScope`가 `ScopeRenderer`를 시작 때 끄고 `EnterRio`에서 켜고 `LeaveRio`에서 끈다 — 예전엔 모든 화면이 빈 부채꼴(`DrawIdle` — 지움)을 픽셀 셰이더로 그렸다. ClientSim: 서 있을 때 · 조종석 꺼짐, 후방석 켜짐.
  - 공개 전 점검 고침(2026-12-06 사용자 "공개전에 빠뜨린거있는지 체크하고 디버그해줘" — 코드 검토로 찾음):
    - **락온 제한 무시**: 스코프 지정(`Designate`)은 일반 락온 길(`IsCandidate` · `UpdateLock`)을 거치지 않아 표적의 `ACO_LockGate`를 보지 않았다 — 피닉스 표적 181개 중 58개(BORDERLESS 정면 원뿔 · HYDRA 3 km · C.K.W 잠김 등)를 30 km에서 락온할 수 있었다. `ACO_PhoenixScope.GateOk`(표적이 켜진 뒤 한 번 `GetComponentInParent<ACO_LockGate>` — 미사일 `LookUpTarget`과 같다)를 `Lockable` · 접촉점 락온 가능 표시에 넣었다. 막히면 스코프에는 흐리게 보이고 잡던 락온도 풀린다(일반 락온과 같은 규칙). ClientSim(후방석, HYDRA 10 km 앞): 제한 켬 → 접촉 5개 모두 락온 불가 · 미리 보기 없음, 제한 끔 → 모두 가능 · 미리 보기 HYDRA, 제한 켬 + 2.5 km → 가능.
    - **RIO 자기 화면 10 km**: 마커 거리 제한 면제가 동료 락온(`crewK`)에만 있어 RIO 본인 화면에는 10 km 밖 락온 표적에 마커 · 락온 표시가 없었다 → 내 락온도 면제(`keep`).
    - **조종사 유도 원이 남음**: 조종사 화면은 받은 표적(`_syncTarget`)을 확인 없이 봤다 — RIO 접속이 끊기면 `LeaveRio`가 돌지 않아 원이 다음 사람이 앉을 때까지 남았다 → 뒷자리에 사람이 있고(`HasPassenger`) 표적이 살아 있을 때만. 또 다시 앉을 때 첫 동기화를 꼭 보낸다(`_syncTarget = -2` — 격추 중 꺼지며 보낸 "표적 없음"이 빠졌을 수 있다).
    - **유도 중인 미사일이 표시에서 빠짐**: 날고 있는 피닉스 칸(4)이 차면 가장 오래된 칸을 덮어 중간유도 중인 미사일이 스코프 · 원 · 조종사 유도 테두리에서 빠질 수 있었다(유도 자체는 그대로) → 빈 칸 다음에 중간유도가 끝난(ACTIVE · LOST) 미사일 칸을 먼저 쓴다(`RecordFlight`).
    - 화면 칸(7.001 화면 면을 메시에서 잼): 위 x −0.0523~0.0535 · y 2.7161~2.8175, 아래 x −0.0627~0.0641 · y 2.5308~2.6558(모서리 깎임). 스코프 사각형을 위 칸 크기 그대로(예전 9.5 cm 정사각형은 오른쪽 0.6 cm · 아래 0.64 cm 화면 면이 남았다) — 그림은 `_Aspect`(가로/세로 1.043)로 정사각형을 유지하고 남는 좌우는 바탕색. 지도는 아래 칸에 12.5 cm(`ACO_F14Installer.RearLowerMapCenter/Side`), 깎인 모서리 밖은 테두리 몸통 안이라 안 보인다.
    - 끄는 것(`ACO_PhoenixScope.HideWhileActive`): 지도 · 범례 → 전방 카메라 화면 · 카메라 오브젝트(F-14에서는 렌더도 안 한다) · 범례. Setup Check는 `ACO_PhoenixInstaller.Installed`(끄는 목록에 지도가 있거나 세 가지 중 빠진 것이 있으면 예전 설치)로 다시 설치를 권한다.
    - 확인(ClientSim 2026-12-06, F-14 후방석 · 락온 상태): 원 켜짐 · 머리와 원 중심 거리 0.2 mm · 기체 자세와 0° · 큐 4010, 렌더에서 원이 계기판 · 화면 · 스틱 위에 그려짐. 지도 켜짐(가운데 (0.0006, 2.5931), 12.5 cm) · 범례 · 전방 카메라 화면 · 카메라 꺼짐, 스코프가 위 칸을 채움(렌더 `_ACO_Local/F14_renders/rear_screens_rio.png`). 다른 형식으로 바꾸면 전방 카메라 화면 · 카메라가 다시 켜진다(F형 탑승 화면은 미확인).

### 6-435. 후방석 도움말(F/A-18F · F-14) · 후방석 미사일 추적 2초 (`ACO_Shop.HELP_WSO/HELP_PHOENIX` · `ACO_HUDBuilder.TraitHelpPages` · `ACO_AirframeInstaller.ApplyTraits` · `ACO_WsoInstaller.SeekerFreeTime` — 2026-12-07)
- 사용자 "F-18F 후방석 미사일 2초까지 시커각외 표적 안놓지게해주고, 14에 후방석 장거리미사일 적고 F-35 STOVL 튜토리얼처럼 설명 넣어줘. 튜토리얼에 후방석에 이메뉴에서 조작법알수있다고 적어주고".
- **후방석 미사일 추적**: `WSO_MSL.SeekerFreeTime` 1 → **2초**(`ACO_WsoInstaller.SeekerFreeTime` — Setup Check가 값으로 예전 설치를 가린다). 선회 속도는 그대로라 바로 뒤 표적은 여전히 놓칠 수 있다.
- **기종 특성**: F-14 첫 줄 '2인승'(기능) → **후방석 장거리 미사일**(장점, 키 `shop.aircraft.trait.rearlrm` — 영어는 칸이 좁아 `REAR-SEAT PHOENIX`), 기체 선택 창 특징 `flow.airframe.f14.trait`도 같이. F형 '후방석 무장' 줄과 F-14 첫 줄에 '?'(TraitHelp `HELP_WSO` 1 · `HELP_PHOENIX` 2).
- **도움말 창**(STOVL과 같은 짜임 — 번역 키 `help.wso.*` · `help.phx.*`): F/A-18F 후방석 미사일 1쪽(타기 · 락온 · 발사 · 추적 2초 · 강화), F-14 피닉스 2쪽(① 스코프 · 커서 · 락온 · 발사 · 강화 ② 중간 유도 · 45° 원 · 놓치는 경우 · 조종사 PH 표시).
- **튜토리얼 6쪽**(판단 — "이 메뉴"를 로드아웃 패널 기종 탭의 '?' 도움말로 읽음): 후방석 미사일 설명 1 → 2초, 아래 안내에 "후방석 조작법(F-14 피닉스 포함)은 로드아웃 패널 기종 탭에서 특성 옆 ?를 누르면 볼 수 있습니다" 한 줄(밝은 글자).
- 적용: Setup Check `rear-seat-help-1`(E형 프로필 특성 다시 · WSO 설치 다시 · 번역 표), 프리팹 판 격납고 21 · 튜토리얼 23.
- **확인(2026-12-07)**: C# · U# 컴파일, 프로필 특성(F help 1 · F-14 help 2 · 장점 표시), WSO_MSL 시커 무시 2 · DFUNC_MSL 0 · 설치 점검 통과, 격납고 도움말 쪽 6개(0 0 0 1 2 2), 세 언어 글자 칸 맞음(도움말 줄 모두 기본 크기, 튜토리얼 안내 영어 · 일본어는 27.9pt로 줄어 6줄, F-14 특성 영어 20.8pt), Bake, 씬 저장. 인게임 '?' 열기 · 2초 추적은 미확인.

### 6-436. F/A-18F 후방석 표적 전환 — 왼쪽 트리거 · F (`ACO_DFUNC_Missile.UpdateWsoSwitch/ManualSwitch` — 2026-12-07)
- 사용자 "18F도 ?로 튜토리얼 추가해주고 18F후방석은 왼쪽트리거로 락온 조준점에서 가장가까운 다른타겟으로 전환하게 하자, 키보드는F" · "이대로 진행해줘. 적이 격파되면 기존처럼 자동전환으로 돌아가게하고". ('?' 도움말은 6-435에서 이미 들어가 있었다.)
- **동작**(HeadAim 모듈 = 후방석 미사일만): 왼쪽 트리거(`Oculus_CrossPlatform_PrimaryIndexTrigger` > 0.75) 또는 데스크톱 **F**를 **누르는 순간 한 번**, 락온 각도 안 · 사거리 안 · 건너뜀/가려짐 아닌 후보 중 시선 가운데(조준점)에 가장 가까운 **지금 표적이 아닌 적**으로 옮긴다. 락온 시간은 처음부터(같은 함선 부위라도 진행도 안 이음).
- 다른 후보가 없으면 그대로. 지금 표적이 없을 때 누르면 가장 가까운 적을 잡는다(자동으로 잡은 것과 같음 — 자동 옮기기 그대로).
- **손으로 고른 표적**: 그 표적을 놓칠 때까지(격추 · 각도/사거리 밖 · 가려짐 · 무장 해제 — 0번 칸 `ClearSlot`) 자동 가운데 옮기기(`CenterSwitchMargin`)를 멈춘다. 놓치면 다시 자동.
- 앉는 순간 쥐고 있던 왼쪽 트리거로 바로 바꾸지 않는다(`SetWso`에서 `_switchLast = true`). 지상(·물속)에서는 안 바뀐다. 조종사 미사일 · E형 · F-14 피닉스(스코프 락온은 6-415의 자체 전환)와 무관. 승무원 락온 공유는 칸을 그대로 읽으니 따라간다.
- 안내: 도움말 `help.wso.p1.l2`(락온 줄) · 튜토리얼 6쪽 `tut.pw.i3.body`에 왼쪽 트리거(F) 전환 추가. 튜토리얼 프리팹 판 24.
- **확인(2026-12-07)**: C# · U# 컴파일, 번역 표 · 튜토리얼 프리팹 · Bake · 씬 저장, 글자 칸(튜토리얼 자동 크기 24.5/21.9/23.5pt 3~4줄 · 도움말 34pt 2~3줄, 넘침 없음). 인게임 전환은 미확인.

### 6-437. F-14 앞좌석 HUD 양옆 계기 지움 (`ACO_F14Installer.BuildPanel` — `ACO_F14_Hud` · 2026-12-07)
- 사용자 "F-14 HUD 좌우에있는 계기 지우자 걸리적거리네".
- SSY `7hud` 메시에서 HUD 양옆에 솟은 조각 5개를 지운 복사본 `ACO_F14_Hud`(MeshDir — 유료 모델 파생, 커밋 안 함, 설치 때마다 SSY 원본에서 다시): 왼쪽 AOA 표시기 · WHEELS/BRAKE 경고등 줄(상자 x −0.155~−0.095 · y 2.768~2.838), 오른쪽 네모 계기 · SAN/AAA/CW/AI 경고등 줄(x 0.075~0.145 · y 2.768~2.888). 그 경고등 글자(앞 글자 판 Plane, 10개)도 같은 상자로 지운다. HUD 기둥 · 유리, 그 아래 FIRE · AOA 띠 계기, 캐노피 거울은 그대로.
- 지운 자리 아래는 글레어실드 윗면이라 구멍이 없다(렌더 확인). `PanelOk`(Setup Check)가 7hud도 본다 → 예전 설치면 경고 · [고치기] = F-14 설치 다시 + Bake.
- **확인(2026-12-07)**: 컴파일, F-14 설치 다시(7hud 조각 5 · 글자 10 지움), 조종석 눈 위치 렌더 전후(`_ACO_Local/F14_renders/hud_eye.png` · `hud_eye_after.png`), PanelOk 통과, Bake, 씬 저장. 미공개 기체라 패치노트 줄 없음.

### 6-438. 기종 탭 F-14 실루엣이 잘리던 것 (`ACO_AircraftSilhouette.Shoot` — 2026-12-07)
- 사용자 "기체선택란에 F14 포트레이트가 잘린거같은데 봐줄래?". F-14 실루엣이 기수 · 꼬리 · 양 날개 끝에서 잘려 있었다 — 렌더러 상자(스킨 메시 구운 정점)가 실제 보이는 모양보다 작게 잡혔다.
- 고침: 찍은 그림이 테두리에 닿으면 촬영 크기를 1.5배씩 넓혀 다시 찍고(최대 6번), 다 들어오면 보이는 화소 상자에 맞춰 가운데 · 크기(여백 4%)를 다시 잡아 한 번 더 찍는다. 처음부터 다 들어온 형식(E · F · F-35B)은 예전과 같은 그림.
- **확인(2026-12-07)**: 컴파일, 실루엣 다시 만들기(4장), 그림 전후 비교 — F-14 전체가 들어오고 E · F-35B는 그대로. 미공개 기체라 패치노트 줄 없음.

### 6-440. F-14 앞 계기판 엔진 RPM · 연료계 (`ACO_F14Installer` — 공용 부품 앵커 · 2026-12-08)
- 사용자 "f-14의 연료계 배치되어있어?" → 없었다(E 연료계는 E/F 렌더러 목록이라 F-14에서 숨고, E RPM 막대 둘은 E 조종석 자리 — F-14 계기판 1 m 앞 기수 속에 남아 있었다) → "우측하단에 테이프형 인디케이터 있을건데 거기로" → 렌더로 보니 테이프(세로 세 칸)는 가운데 MFD 아래 왼쪽, 오른쪽엔 방패 모양 화면 → "왼쪽테이프는 rpm 오른쪽 방패모양에 연료".
- **자리(7.001 화면 면을 메시에서 잰 값, 앞면 z 3.9437)**: 테이프 세 칸 y 2.4582~2.5312, x −0.1388~−0.1249 · −0.1203~−0.0974 · −0.0935~−0.0793 → RPM.L은 왼쪽 칸, RPM.R은 오른쪽 칸 가운데, 칸 아래에서 4 mm 위(가운데 칸은 비움 — 판단). 방패 화면 x 0.0909~0.1261 · y 2.4597~2.5341 → E 연료계(틀 + FUEL 글자 + 막대)를 높이 5.6 cm(배율 1.15 — 틀 1.4 × 5.6 cm)로 가운데. 화면 면에서 1.5 mm 앞(테두리 앞면 z 3.9424보다 안쪽).
- **크기**: RPM 막대는 E 애니메이터(FA-18F_ThrottleSlider)가 막대 자체의 크기를 정해(폭 2.8 mm · 최대 높이 4.3 cm) 앵커 배율이 먹지 않는다 — 자리만 옮겼다(칸 폭 1.4 cm 안의 가는 막대). 연료계는 막대(fuel_bar)만 애니메이션이라 틀째 키웠다.
- **보이기**: E 연료계 렌더러는 F-35B 설치가 E/F 목록에 넣어 둔 것 — F-14 프로필 `Renderers`에 넣어 F-14에서 다시 보인다(`ApplyRenderers`는 지금 형식 목록에 있는 렌더러를 끄지 않는다). RPM 막대는 원래 공용(F-35B만 HideShared로 숨김). 공용 부품 36 → 39.
- Setup Check: `GaugesOk`(F-14 프로필 Renderers가 비었으면 예전 설치) → 기존 F-14 경고 묶음에 더함, [고치기] = F-14 설치 다시 + Bake.
- **확인(2026-12-08)**: 컴파일, F-14 설치 다시(연료계 1.4 × 5.6 cm), 앵커 자리로 옮긴 조종사 눈 위치 렌더(`_ACO_Local/F14_renders/f14_panel_d.png` 전 · `f14_gauges_eye.png` 후 — RPM 최대 · 0.67, 연료 0.7로 세워 봄), GaugesOk · PanelOk · LightsOk 통과, Bake, 씬 저장. 공개된 기체라 패치노트 줄 있음(새 빈 날짜 묶음).

- **(6-449)** RPM 막대는 E/F 부품 목록(`Objects`)에 있어 F-14에서 꺼져 있었다 — 위 확인 렌더는 막대를 손으로 켜고 찍어 놓쳤다. F-14 목록에도 넣어 고침.

### 6-441. F-14 앞 MFD 스틱 표시 · 지도를 화면 가운데로 (`ACO_F14Installer` — `MfdRScreen` · `MfdLScreen` · `FrontMapCenter` · 2026-12-08)
- 사용자 "그리고 mfd랑 지도 살짝 삐뚠거같던데확인해줘". 세 화면 안쪽 면(7.001, z 3.917 — 기울기 없음, 법선 정확히 −z)을 메시에서 다시 쟀다: 가운데 x −0.0373~0.0386, 오른쪽 0.0944~0.1703, 왼쪽(복사본) −0.1696~−0.0937, 모두 y 2.5891~2.6787.
- 어긋남: 스틱 표시 둘은 SSY StickDisplayR 자리(0.134, 2.6385)를 그대로 써서 화면 가운데보다 **4.6 mm 위 · 1.7 mm 오른쪽**(왼쪽은 그 대칭 복사라 같이 1.7 mm 오른쪽) — 아래 여백이 위보다 커 삐뚤어 보였다. 지도는 (0, 2.635)라 0.7 mm · 1.1 mm.
- 고침: 스틱 표시 L · R과 캔버스를 잰 화면 가운데(−0.13165 · 0.13235, y 2.6339)에, 지도를 (0.0007, 2.6339)에. 깊이 · 회전 · 크기는 그대로(스틱 표시 z는 SSY).
- **확인(2026-12-08)**: 컴파일, F-14 설치 다시, 앵커 자리 확인(지도 (0.0007, 2.6339) · L −0.1316 · R 0.1324), 정면 렌더 전후(`_ACO_Local/F14_renders/f14_mfd_straight.png` · `f14_mfd_straight_after.png`), Bake, 씬 저장. 패치노트 줄 있음.

### 6-442. F-14 RIO 화면 — 피닉스 유도 중인 발 수 (`ACO_TargetMarkers` — `UpdateGuided` · `ScanGuided` · `GuidedLabel` · 2026-12-08)
- 사용자 "후방석에서도 이미 유도되고있는대상 hud로 확인할방법이 있을까" → 처음 안(내 기체 모든 미사일 · 새 HUD 글자 8개)에 "rio에만 보이게하면돼, 지금 락온한대상에 지금 피닉스가 몇발 유도중인지" → "락온하지 않아도 유도중인게있으면 간략하게라도 표시" → OK.
- **보이는 것(RIO 본인 화면만 — 활성 무기가 피닉스 = RadarDesignate)**: 피닉스 비행 기록(`ACO_DFUNC_Missile.GetFlight` 4칸 — 스코프 M1~M4와 같은 목록)에서 중간유도 · ACTIVE인 미사일을 표적 유닛별로 센다(LOST · 끝난 것 제외, 0.25초마다 — 표적이 바뀔 때만 유닛을 찾는다). 이름표가 있는 표적(락온 · 시선 정면)은 끝에 `  PHX×N`, 이름표가 없던 유도 중 표적엔 그 마커 이름표 자리에 `PHX×N`만(이름 · 거리 · 체력 바 없음).
- 유도 중 표적은 락온 · 동료 락온처럼 마커 거리(10 km) · 머리 뒤 · 재밍 끊김에서 빠지지 않는다(피닉스 30 km).
- 새 오브젝트 없음 — 마커마다 있는 이름표(InfoLabels)를 쓴다(거리 -1 = 짧은 글자). HUD 판 번호 그대로. `×`는 LiberationSans SDF에 있음(확인).
- 조종사에게 보내는 동료 락온(6-415 `PH` 테두리)은 예전처럼 중간유도만(`_guidedMid`) — 비행 기록 읽기를 `ReadCrew`에서 `UpdateGuided`(프레임 앞)로 옮겨 둘이 같이 쓴다.
- 조종사 · 다른 플레이어 · 1인승 · 다른 무장: 바뀌지 않음.
- **점검(2026-12-08)**: 같은 유닛 · 같은 발 수인 채 짧은 글자(`PHX×N`) ↔ 이름표로 바뀔 때(시선이 닿거나 떠날 때) 거리 갱신(0.2초)까지 예전 글자가 남았다 → 바뀐 것 비교에 짧은 글자 여부를 넣어 바로 바꾼다.

### 6-443. 피닉스 속도 — 종말 급가속 없애고 최고 2,000 m/s까지 서서히 (`ACO_PhoenixInstaller.MidSpeed · MidAccel` · `ACO_Missile.PhoenixMidcourse` · 2026-12-08)
- 사용자: (에이스 플레어 반응 속도 · 3,900 + 플레어 기만 검토 · 실제 AIM-54 약 마하 5 → 고공 1,300~1,500 m/s) → "종말에 빨라지는걸빼고 대신 최고속도 2000m/s까지 서서히 빨라지게 하자".
- 예전: 중간유도 최고 1,300 · 가속 250, 표적 4 km 안 ACTIVE에서 최고 2,400 · 가속 1,500으로 급가속.
- 지금: 발사부터 최고 2,000 · 가속 150(판단 — "서서히": 발사 속도 약 250에서 약 12초 · 13 km에 최고 속도, 직선 기준 10 km 약 10초 · 30 km 약 20초). ACTIVE에서 속도 · 가속은 그대로, 선회 300°/초 · 시커 120° · 1초 락 유지만 ACTIVE 값. 스코프의 `ActiveSpeed` · `ActiveAcceleration` 필드는 지웠다.
- 대응책: 그대로 무시(플레어 면역 — 사용자가 3,900 + 기만 안은 정하지 않음). 기만을 켜면 2,000 m/s에선 에이스(1,950 m — 약 0.97초) · 베테랑(1,500 m — 약 0.75초)은 늘 제때, 신병(1,050 m — 약 0.52초)도 대부분 제때 반응한다.
- Setup Check: `ACO_PhoenixInstaller.Installed`가 무장 MaxSpeed · Acceleration도 본다 → 예전 설치면 기존 F-14 경고, [고치기] = F-14 설치 다시 + Bake.
- **확인(2026-12-08)**: 컴파일, F-14 설치 다시(RIO_PHX 2,000 · 150), Bake, 씬 저장.
- **원뿔 밖 2초 유예(6-443b, 2026-12-08 사용자 "그리고 2초동안은 원밖으로나가도 유도 되게하자, 싱크때문에 기수가 튀거나해도 잠시는 봐주게")**: 중간유도 확인(0.1초마다)에서 표적이 기수 45° 원뿔 밖이면 나간 시각을 적고, `ACO_PhoenixScope.CONE_GRACE`(2초 — 상수, 씬 값 없음) 넘게 계속 밖이면 LOST. 안으로 돌아오면 0부터. 유예 동안 로프트 유도 · 스코프 상태(중간유도) 그대로, 유도 원은 빨강(밖)으로 보인다. 기체 격추 · 뒷자리 비움은 판단으로 예전처럼 바로 LOST(동기화 흔들림과 무관 — `CarrierOk`). `GuidanceOk`는 `CarrierOk` · `InCone` 둘로 나눴다. 확인: 컴파일.
- **TTI 어림 고침(점검 2026-12-08)**: 스코프 `TTI`가 "남은 거리 ÷ max(지금 속력, 300)"이라 6-443(가속 150) 뒤엔 발사 직후 크게 나왔다(30 km 100초 → 실제 약 20초) → `Tti`: 지금 속력에서 무장 Acceleration으로 MaxSpeed까지 오르는 거리 · 시간을 넣어 계산(표적 움직임 · 로프트 곡선은 예전처럼 안 넣음). 수치 확인: 5 · 15 · 30 km = 6.4 · 12.3 · 19.8초(1 ms 적분과 같음).

### 6-444. 피닉스 스코프 확대 — 커서 주변 ×1 · ×4 · ×8 (`ACO_PhoenixScope` — `_zoom` · `ToScreen` · `InView` · `ClampView`, `ACO_PhoenixScope.shader` `_View` · 2026-12-08)
- 사용자 "혹시 오른쪽스틱으로 스코프 줌인. 줌아웃 해줄수있어?" → (거리 단계 안) → "거리가아니라 전체스코프에서 특정지점만 줌하게는 안돼?" → A안(화면 전체를 커서 주변으로, B안 돋보기는 화면이 작아 뺌) "좋아 A안대로 해줘".
- 조작(RIO): VR 오른쪽 스틱 위 = 확대 · 아래 = 축소(0.7 넘게 튕기면 한 단계, 0.3 안으로 돌아와야 다음), 데스크톱 E/Q(누를 때마다). ×1 → ×2 → ×4. 앉을 때 ×1. 오른쪽 스틱은 후방석에서 쓰던 곳이 없었다.
- 화면: 확대하면 커서 지점이 그림 칸 가운데(uv 0.5, 0.39 — 글자 줄 아래 칸)에 오고, 커서를 움직이면 보이는 곳이 따라간다. 부채꼴 · 링 · 방위선 · 가장자리 · 2 km 점선은 배율만큼 커지고(선 굵기 그대로), 접촉점 · 미사일 · 커서 · 자기 기체 표시는 크기 그대로 자리만. 글자 줄은 확대하지 않고 확대 중엔 그 뒤를 어둡게. 첫 줄 `PHX 16 X2`(스코프 글꼴에 ×가 없어 X).
- 커서 속도는 화면 기준(실제로는 ÷배율 — 확대하면 세밀하게). 확대 화면 밖 접촉점은 안 그리고 못 고른다(`NearestToCursor`가 `InView`로 거름). 락온 표적 · 미사일은 밖이면 그림 칸 가장자리(상자가 다 보이게 0.045 안쪽)에 붙인다. 락온 · 원뿔 · 중간유도 규칙은 그대로, 동기화 없음(RIO 화면만).
- 셰이더: `_View`(x, y = 기준점에 올 부채꼴 좌표, z = 배율, w = 기준점 y) — 화면 uv → 부채꼴 좌표 V + ((uv − O)/R − S)/Z, 표시 자리는 O + (S + (p − V)·Z)·R. z < 0.5(값 없음)면 예전 그대로.
- 도움말(F-14 후방석 장거리 미사일 '?'): 커서 줄에 확대 조작, '놓치는 경우' 줄을 2초 유예(6-443b)에 맞게 — ko/en/ja.
- **확인(2026-12-08)**: 컴파일 · 셰이더 오류 없음, 스코프 셰이더 렌더 ×1 · ×2 · ×4(`_ACO_Local/F14_renders/phx_zoom_x1~4.png` — 뭉친 접촉 3개가 ×4에서 갈라지고, 화면 밖 락온 상자는 가장자리 → 여백을 0.03 → 0.045로 고침), 번역 표 적용, Bake, 씬 저장. 인게임 입력은 아직.
- **배율 ×1 · ×4 · ×16으로(2026-12-08)**: 생성기 4기 편대(핑거 포, `FormationSpacing` 150 m)를 정면 15 km에 두고 렌더(`_ACO_Local/F14_renders/phx_4ship_x1~4.png`) — 600 px 화면에서 150 m가 ×1 2 px · ×2 4 px · ×4 8 px, 적 네모 9.6 px라 ×4에서도 붙어 보였다(×8 16 px · ×16 32 px면 갈라짐). 사용자 "1로해줘" → 단계 수는 셋 그대로 배율만 ×1 · ×4 · ×16(`1 << (step × 2)`). 첫 줄 `X4` · `X16`(12자 칸 안). 도움말 · 패치노트 배율 글자도 바꿈.
- **×1 · ×4 · ×8 + 확대 중 지점 고정(2026-12-08)**: 사용자 "줌인했을때 기체의 상대적방향으로 스크롤링 넣어줄수있어?" → (A 지도 고정 · B 적에 붙기 안, ×16 화면 약 2.9 × 2.1 km · ×8 약 5.8 × 4.2 km — ×8 4기 편대 렌더 `phx_4ship_x8.png`: 150 m = 16 px, 네모 9.6 px라 6 px 틈) → "A안으로 1,4,8배율로가자". 확대 중엔 커서 자리를 월드 수평 점(`_anchor` — `ScopeWorld`, ScopePos의 거꾸로)으로 들고 매 프레임 `ScopePos(_anchor)`로 다시 읽는다 — 기체가 날거나 돌아도 그 지점이 칸 가운데에 남는다(적 자체의 움직임은 보정 없음). 스틱으로 움직이면 고정점도 옮긴다. 고정점이 부채꼴 밖으로 나가면 커서가 가장자리에 묶이고 고정점도 그 자리로. ×1로 돌아오면 고정 풀림(예전처럼 기체 기준). 도움말 · 패치노트 배율 ×4 · ×8.
- **점검(2026-12-08, 사용자 "엣지케이스 체크한번해주고 오늘작업한내용들 디버깅좀해줘")**: 접촉점 자리는 0.1초 스캔 때만 다시 쟀는데 확대 중 고정점은 매 프레임 움직여, 선회(20°/초)할 때 10 km 적이 ×8에서 스캔마다 약 38 px 튀었다(600 px 화면 기준 계산) → 스캔 사이 프레임엔 `RefreshContacts`가 찾아 둔 접촉점 자리만 다시 잰다(목록 · 락온 가능 여부는 스캔 것, 기준 축은 프레임에 한 번). 예전 락온 표적만 매 프레임 다시 재던 줄은 지웠다. 오른쪽 스틱 · E/Q 겹침 없음(후방석은 SAV 다이얼이 없다 — 오른쪽 스틱을 읽는 ACO 스크립트도 스코프뿐). 수치 확인: 고정점 왕복 오차 2e-8, 2초 선회 뒤 고정점 어긋남 1 mm, 빠른 식 = ScopePos.

### 6-445. 피닉스 스코프 — 미사일 ↔ 표적 선 (`ACO_PhoenixScope` `_mtNames` · `ACO_PhoenixScope.shader` `_MT0~3` · 2026-12-08)
- 사용자 "유도되는 미사일이랑 타겟사이에 선을그어줄수있어?" → (스코프 / 바깥 HUD) "스코프면 충분해".
- 미사일 M1~M4마다 그 미사일이 쫓는 표적(`GetTargetTransform`)의 스코프 자리를 셰이더에 넘기고(`_MTk` — z 0 중간유도 / 1 ACTIVE), 미사일 마름모 → 표적에 하늘색 가는 선(굵기 화면 기준 0.0009, 불투명 0.75). 중간유도 점선(0.018 간격) · ACTIVE 실선 · LOST · 끝난 미사일은 선 없음. 같은 적을 여러 발이 쫓으면 선이 모인다.
- 선은 접촉점 · 미사일 아래에 그리고, 글자 칸(uv y 0.765 위)엔 안 그린다. 표적 끝은 실제 자리(확대 화면 · 부채꼴 밖이어도 — 화면 밖은 잘려 방향만 보인다), 미사일 끝은 마름모 자리(확대 중 화면 밖이면 가장자리에 붙인 자리).
- **확인(2026-12-08)**: 컴파일 · 셰이더 오류 없음, 렌더 ×1 · ×2(`_ACO_Local/F14_renders/phx_lines_x1.png` · `x2.png` — 중간유도 점선이 락온 상자까지, ACTIVE 실선, LOST 선 없음). 인게임은 아직.

### 6-448. F-14 표시 자리 — 기수 헐넘버는 편대등 띠 위로 · 킬마크 앞으로 · 격납고 미리보기 꼬리 헐넘버 (`ACO_F14Marks.TextSpot` · `ACO_HUDBuilder.EnsureFinMarks` · 2026-12-08)
- 사용자(격납고 미리보기 사진): "꼬리쪽 헐넘버가 안 보여, 노즈쪽 헐넘버는 편대등을 가리고, 킬마크는 스킨에 가려서 미묘해" → "원래 회색이야, 띠 모양 무늬에 겹치니까 좀 앞으로 당기자는 거지".
- **기수 헐넘버**: z −0.58은 앞 편대등 띠(y −4.5 ~ −5.04, z ≈ −0.61 — 텍스처의 노란 띠) 한가운데였다. 앞(레이돔 이음 y ≈ −5.6)까지는 글자 폭(0.82 m)이 들어가지 않아 실기처럼 띠 **바로 위**로 올림: (±0.55, −5.05, **−0.40**). 띠와 약 10 cm, 위 모서리까지 7 cm 이상(측면 정사영 렌더로 양쪽 확인 — 왼쪽 기관포 돌기는 띠 아래라 상관없음).
- **킬마크**: 색(회색)은 조종사가 고른 것. 줄은 칸마다 가운데 정렬이라 자리 y −3.8 → **−4.0**(앞유리 아래 사선 띠 도장에서 0.2 m 기수 쪽). 10칸이 다 차면 앞 끝이 오른쪽 점검 패널 선에 5 cm 걸친다(판단 — 띠 도장보다 덜 거슬림).
- **꼬리 헐넘버가 미리보기에서 안 나온 까닭**: Bake의 `EnsureFinMarks`가 `FinTexts`를 E 판 + **F-35B 판만** 남기고 다시 만들어, F-14 스튜디오 설치가 넣은 `Fin_L/R.F14`가 격납고 샘플 목록에서 빠졌다 → 글자가 안 채워져 빈 판. F-14(`.F14`) 판도 남기게 고침. 실기체 프리팹 목록은 그대로였다(게임 속 기체는 정상).
- 점검: `ACO_F14Marks.Install()` → `ACO_F14Studio.InstallExtras()` → Bake 뒤 샘플 · 기체 4대 · 프리팹 `FinTexts` 모두 `Fin_L/R.F14` 포함 확인. 미리보기 정사영 렌더(오른쪽 · 왼쪽 기수, 원근 전체)로 헐넘버 · 킬마크 · 벤트럴 핀 글자 확인.

### 6-449. F-14 엔진 RPM 막대가 안 보임 — E/F 부품 목록이 F-14에서 꺼 버림 (`ACO_F14Installer` — `RpmBars` · `GaugesOk` · 2026-12-08)
- 사용자 "왼쪽 RPM 테이프 안 보이던데". 6-440에서 RPM 막대 둘(`InVehicleOnly/RPM.L · R`)을 왼쪽 테이프 바깥 칸으로 옮겼지만, 막대 오브젝트가 **E · F 프로필 `Objects`**(형식 전용 부품 — F-35B 설치가 넣음)에 들어 있어 F-14로 바꾸면 형식 적용(`Apply` — 다른 형식 목록에만 있는 부품을 끈다)이 꺼 버렸다. 연료계는 렌더러(`Renderers`)라 6-440에서 F-14 목록에 넣어 살았고, RPM은 "원래 공용"이라 보고 놓쳤다.
- 6-440 확인 렌더는 막대 크기를 손으로 세우면서 켜고 찍어 문제를 못 봤다 → 이번 확인은 런타임 순서(다른 형식 끔 → 내 형식 켬 → 공용 부품 앵커)를 그대로 흉내 낸 미리보기 씬에서, 켜기는 손대지 않고 크기만 세워 찍음.
- 고침: F-14 설치가 RPM 막대 둘을 F-14 프로필 `Objects`에도 넣는다(`Apply`는 내 목록에 있는 부품을 끄지 않는다). F-35B는 목록에 없어 그대로 꺼짐(자기 계기 — HideShared와 같은 뜻).
- Setup Check: `GaugesOk`에 "RPM 막대 둘이 F-14 `Objects`에 있다"를 더함(예전 설치면 기존 F-14 경고 묶음, [고치기] = F-14 설치 다시 + Bake).
- 확인(2026-12-08): 컴파일, 고치기 전 `GaugesOk` false → F-14 설치 다시(표시 · 도장 · 스튜디오 연쇄) · Bake · 저장 뒤 `GaugesOk` · `PanelOk` · `LightsOk` true, 미리보기 씬 F-14 전환에서 RPM.L · R 켜짐(E 목록에도 그대로) · 근접 렌더에 두 막대 보임. 공개된 기체라 패치노트 수정 줄 있음.

### 6-450. F-14 기수 헐넘버 · 킬마크 — 급유 프로브 덮개를 피해 줄이고 내림 (`ACO_F14Marks` — `HullScale` · `KillScale` · `TextSpot` · 2026-12-08)
- 사용자(6-448 결과를 보고): "킬마크랑 노즈 헐넘버 끝부분 걸친 거 프로브 덮개 아냐? 크기 조정하고 약간 아래로 내리자". 맞다 — 오른쪽 기수의 직사각형 패널이 급유 프로브 덮개.
- **잰 값(고배율 측면 정사영, Main.E 좌표)**: 오른쪽 덮개 y −4.35 ~ −4.92 · z −0.22(위) ~ −0.37(뒤 아래) / −0.41(앞 아래). 앞 편대등 띠 틀 위 끝 z −0.567. 왼쪽 같은 자리엔 덮개 대신 작은 창(y −4.10 ~ −4.31). 킬마크 아래 안테나 y −3.76 ~ −3.97 · z −0.46.
- **헐넘버**: 덮개 아래 칸(z −0.41 ~ −0.567)은 16cm라 글자가 빠듯해, 크기 0.8 → **0.5배**(글자 높이 0.14m — 6자 VFA-41 폭 0.75m, 3자 약 0.37m)로 줄이고 덮개 앞으로 빼 **(±0.55, −5.33, −0.46)**. 6자 기준 y −4.96 ~ −5.70(덮개와 약 3cm), 글자 z −0.39 ~ −0.53(띠와 약 4cm).
  - 0.6배 · y −5.26에서는 6자 첫 글자 V가 덮개 앞 아래 모서리에 4cm 걸쳤다 → 0.5배 · y −5.30 → 그래도 V가 모서리에 닿아 −5.33.
- **킬마크**: 0.8 → **0.65배**(칸 0.065m, 10칸 0.65m) — 10칸이 다 차도 앞 끝 y −4.33(덮개 앞 2 ~ 3cm). z −0.36 → −0.38 → **−0.40**(두 줄 −0.335 ~ −0.465, 안테나 위).
- 같은 날 사용자가 스트라이프 도장을 씌워 보자 함 → 스타밴드(노랑 #145) 렌더에서 사선 띠 노란 테두리가 맨 앞 칸(에이스 별)을 약 3cm 덮었다 → "살짝 아래로" z −0.40. 띠는 아래로 갈수록 뒤로 빠져 덮던 게 걷히고 테두리가 맨 앞 칸 왼쪽 끝에 닿는 정도. 더 내리면 아래 안테나(남은 틈 약 1.3cm)에 닿는다.
  - 어두운 도장(흑금 스트라이프 등)에서 검은 마크가 묻히는 건 표시 탭 색 팔레트(6-368 — 헐넘버 · 이름 · 킬마크 따로)로 고르면 된다 — 따로 만들 것 없음.
- 확인: 설치(표시 · 스튜디오) · Bake · 저장, 미리보기 정사영 렌더 — 오른쪽 6자(VFA-41) · 3자(107), 왼쪽 6자.

### 6-460. 후방석 HP가 강화분만큼 100%에 붙어 보이던 것 (`ACO_VehicleUpgrades.NetFullStats` · `ShownFullHealth` · 2026-12-09)
- **증상(사용자 2026-12-09)**: 후방석에 타면 최대 HP가 조종사와 달라, 맞아도 일정 수치까지 100%로 보였다.
- **원인**: 체력 강화 × 장갑판(· 연료 강화)은 조종사 화면에서만 SAV의 `FullHealth` · `FullFuel`을 바꾼다(`Apply`). 체력 · 연료 값은 SAV가 동기화하므로 후방석 화면은 강화된 체력을 맨 최대치로 나눠 1을 넘었고, 그만큼 100%에 붙었다(경고 음성 DAMAGE · 연료도 같은 이유로 늦음).
- **고침**: 조종사가 자기 최대 체력 · 연료를 `NetFullStats`(Others)로 알린다 — 탑승(강화 적용 직후) · 내릴 때(맨 값) · 후방석에 누가 앉을 때 · 늦게 들어온 사람 · 형식 전환으로 다시 걸 때. 다른 화면은 받은 값을 표시에만 쓴다(`ShownFullHealth` · `ShownFullFuel` — HUD HP 칸 · 경고 음성). SAV 값은 바꾸지 않는다(그 화면이 나중에 조종할 때 강화 기준값 `_baseHealth`가 흐트러지지 않게). 0 이하 · 터무니없는 값은 무시, 못 받았으면 SAV 값.
- **확인(ClientSim 2026-12-09)**: 받기 전 100 → 260 · 1500을 받으면 표시 최대치 260 · 1500, 조종사 화면은 자기 값(100), 잘못된 값은 무시.

## 기체·장착물 모델

### 6-97. FA-18E 추가 장갑판 외형

- **형태**: 조종석 뒤쪽 판과 흡입구 옆면 판, 좌우 2장씩. 톱니는 모두 높이 35cm, 깊이 10cm로 같고 끝이 기수를 향한다. 판 높이 2.4cm, 가장자리 3mm.
- **제작**: `Tools/aco_armor_kit.py`(Blender 스크립트)가 본체 표면에 판을 투영하고 텍스처와 FBX를 만든다. 판과 동체 사이 거리를 재서 파고드는 곳이 없음을 확인했다.
- **재질**: 판 자리의 본체 도장색을 읽어 14% 어둡게 한다. 패널선과 리벳 줄로 본체 도장에 맞춘다.
- **설치**: `Models/Armor/ACO_ArmorKit_FA18E.fbx`를 기체에 직접 놓고 `ConsumableVisuals[CONS_ARMOR]`에 넣는다. 항공기 원점 기준이고 +Z가 기수, 1단위가 1m다. 격납고 샘플은 `ConsumablePreviewVisuals`에 넣는다.

### 6-98. 외부 무장 컨테이너 외형

- **용도**: 추가 탄약(`CONS_AMMO`) 외형. 안쪽 파일런 `WeaponVis/Weapon/pyronin.L/R` 아래 기존 `Tank` 자리에 넣는다. 평소에는 닫힌 채로 쓴다.
- **메시**: `Models/WeaponPod/ACO_WeaponPod.fbx`에 몸체, 도어 좌우, 내부(벽·레일)가 나뉘어 있다. 도어 원점은 경첩이고, 길이 방향 축으로 서로 반대로 돌리면 바깥으로 열린다. 도어 옆면 끝은 톱니, 아랫면 끝은 일자다.
- **축**: 기존 `Tank`와 같다(+Z 기수, +Y 아래, 원점 = 파일런 바닥 0.28m 아래). `Tank`의 Transform 값을 붙이면 같은 자리다.
- **크기**: 길이 4.55m, 폭 0.82m, 높이 0.64m. 표기는 모두 가공이고 `Tools/aco_weapon_pod.py`에서 고친다.
- **텍스처 고침**: (1) 둘레(약 2.42m) + 여백이 텍스처 높이 1024px를 넘어(420px/m) 왼쪽 어깨(NO STEP·HOIST POINT 줄)가 잘리고 반대편 텍스처가 비쳤다 → 400px/m. (2) 아랫면 글자(FWD·JETTISON)가 거울 글자였다 — 옆면과 뒤집는 방향이 달라 `BOTTOM_SIDE` = 'L', 화살표는 돌리지 않아도 기수를 가리킨다. 장착 자세(받침이 위)로 렌더해 옆면·아랫면 모두 바로 읽히는 것을 확인했다.

### 6-102. 대응탄 포드 외형

- **용도**: 소모품 `CONS_CM`의 외형이다. 효과는 그대로 플레어 1.5배이고, 플레어는 기존 방출 지점에서 나간다. 모델은 외형만 맡는다.
- **파일**: `Models/FlarePod/ACO_FlarePod_FA18E.fbx`(한 메시, 좌우 한 쌍, 864삼각형)와 `ACO_FlarePod_Albedo.png`. `Tools/aco_flare_pod.py`가 만든다. 원점은 항공기 원점이라 FA-18E 아래에 Transform 0으로 넣으면 제자리다. 칸은 `ConsumableVisuals[1]`이다.
- **자리**: 엔진 나셀 아랫면, 바퀴 수납부 뒤다. 표면에 평면을 맞췄고 밑면은 표면 안에 묻힌다.
- **모양**: 앞이 낮은 경사로이고, 3 × 6칸 발사 격자가 있다. 톱니 판은 기수 쪽을 향해 장갑판과 맞춘다. 색은 포드 자리의 본체 도장에서 읽는다.

### 6-103. SCM 파일런 모델

- **용도**: `WeaponVis/SCM/Weapons/pyronout.L·R` 아래의 임시 모델(`F135/AALD_TER` 6.5배)을 대체한다.
- **파일**: `Models/SCM/ACO_SCM.fbx`(908삼각형)와 `ACO_SCM_Albedo.png`(4096 × 2048). `Tools/aco_scm_missile.py`가 만든다.
- **좌표**: 파일런 로컬이다. +Y 기수, +Z 위라서 `pyronout` 아래에 Transform 0으로 넣으면 제자리다. 좌우 같은 메시를 쓴다.
- **모양**: 길이 4.1m, 가장 굵은 곳 폭 0.53m, 높이 0.4m. 꼬리로 갈수록 폭 0.22m까지 가늘어지고 윗면은 평평하다. 모서리는 세 번 꺾은 베벨이고, 몸통과 흡입구, 배기구는 부드러운 음영이다. 시커 창, 꼬리날개 6장, 배 쪽 흡입구, 꼬리 배기구가 있다.
- **걸이**: 고리 두 개로, 구멍은 좌우로 뚫려 있다. 파일런 갈고리 위치(y 0.781, 0.292)에 맞춰 갈고리 끝이 구멍에 들어간다.
- **날개**: 활공폭탄처럼 길고 좁은 날개다. 등 위 좌우 축(x ±0.16, y -0.02)에 하나씩 달려 같은 높이로 나란히 뒤로 접힌다. 왼쪽은 오른쪽의 거울상이고, 길이 2.05m, 뿌리 폭 0.3m다.
- **UV**: 몸통을 아래, 위, 좌, 우 네 띠로 따로 펴고, 접힌 날개 두 장도 따로 편다. 1m = 910픽셀로 같다. 띠 경계는 모서리 베벨 가운데에 있다.
- **편 날개**: `build(deployed=True)`는 날개를 55도 펴 뒤로 35도 젖힌 자세를 만든다. 날개 끝 폭은 3.7m다.
- **비행 모델**: `Models/SCM/ACO_SCM_Flight.fbx`는 날개를 편 탄체 모델이다. 처음부터 펴진 자세이고 접히는 움직임은 없다. Setup Check `scm-model-1`이 `ACO_Missile_SCM`의 `Model/Mesh` 아래에 넣고 예전 모델을 끈다. 재질 `Generated/ACO_SCM.mat`을 파일런 모델과 같이 쓴다. 배기구는 트레일 자리(z -1.9)에 맞췄다.
- **표기**: 텍스처에 직접 그린다. 이음매와 리벳, 노란 탄두 띠, 양옆의 이름·실탄·인양·연료 표기, 배의 흡입구 위험·진행 방향, 날개의 NO STEP이다. 문구는 모두 가공이고 좌우 모두 바로 읽힌다.

### 6-358. TLP 포드 외형 (`Tools/aco_tlp_pod.py`, `ACO_PrefabBuilder.InstallTlpPods` — ACO_TlpModel.cs)
- **사용자 요청(2026-11-23)**: "모델은?" → "플레이어 기체라 저폴리로 만들면 안 돼, 설치 위치는 RGP랑 동일하게", 왼쪽 = 전원 · 냉각 포드, 발광만(터렛 회전은 빼고).
- **모델**(Blender, aco_rgp_pod.py의 몸통 단면 · 띠 UV · 텍스처 페이지 · FBX 내보내기를 그대로 쓴다 — RGP · MMP 계열 외형):
  - 오른쪽 바깥 파일런 **레이저 발사 포드**(`ACO_TLP_Emitter`, 약 5,100 삼각형): 앞이 좁아지는 몸통 → 목 링 → 구형 광학 터렛(볼 48분할 — 32분할은 외곽선이 각져 보였다). 볼은 **받침(포크) 둘**이 양옆에서 잡는다(사용자 스케치 "이런 느낌으로 받침대" → "좀 더 각지게 사다리꼴로, 몸체에서 뻗어 나온 것처럼" → "접합부 안 보이게 몸체에서 면을 뽑아 올려서"): 몸통 앞면(y 1.00 — 앞 좁아짐을 0.70배 → 0.86배로 줄여 앞면을 넓혔다)을 셋으로 나눠 양옆 조각(x > 0.131 — 옆면 · 베벨 · 윗면 · 아랫면 일부)을 축 앞(볼 가운데 +0.062)까지 뽑아 올린다. 몸통 꼭짓점을 같이 써 이음매가 없고, 앞으로 갈수록 위아래(반높이 → 0.054)와 바깥(→ x 0.153)이 줄어 옆에서 보면 사다리꼴, 끝 모서리 모따기. 가운데 앞면에서 목이 나온다. 회전축: 볼 쪽 보스 · 받침 바깥 허브 · 마개 · 볼트 넷. (거친 단계: 혀 모양 판 → 따로 붙인 사다리꼴 판 — 관통선이 보여 뽑아 올림으로) (그 전: 적도 띠 호 + 판 없는 트러니언 — 축이 몸통과 이어지지 않아 귀처럼 떠 보이고 띠 끝이 뚝 잘려 보여 뺐다) 앞이 평평하게 잘려 렌즈 둘레 판 → 렌즈 후드(속 빈 고리) → 움푹한 렌즈 자리 → 볼록 렌즈(`_Lens`) → 발광판(`_Fire`). 윗면 방열 리브, 양쪽 윗 경사면 방열 루버, 꼬리 배기 슬롯, 안쪽(+x) 전원 연결구 · 광섬유 관(죔쇠 셋), 아랫면 센서 창 · 안테나.
  - 왼쪽 바깥 파일런 **전원 · 냉각 포드**(`ACO_TLP_Power`, 약 2,470 삼각형): 기수는 앞면 전체를 덮는 둥근 유선형 노즈(사용자 스케치 — 위에서 길게 내려와 아래쪽(높이 30%)에서 가장 앞, 아래로 짧게 돌아 들어간다, 길이 0.30(×1.5), 뿌리 이음 테). 흡입구는 몸통 아랫면에 앞뒤로 긴 **배 밑 덕트**(사용자 "아래쪽에 덕트를 만들어서 인테이크" — 반폭 0.14 · 깊이 0.10, 앞 입구는 노즈 뿌리 아래에서 앞을 향하고 뒤는 경사로로 아랫면에 붙는다): 둥글게 말린 립 · 어두운 덕트 벽 · 안쪽 판, 가운데 가름판, 방호망(세로 5 · 가로 1), 옆 볼트 줄, 아랫면 점검 판. 덕트 몸통의 앞 마개는 안쪽 판 뒤에 둔다(앞에 두면 입구가 막혀 밝게 보였다). (그 전: 앞면 가운데 흡입구 → 턱 흡입구 + 뾰족한 노즈콘 — 사용자 "노즈콘을 유선형으로, 아래쪽에 덕트"로 바꿈) 냉각수 띠 셋, 양쪽 윗 경사면 충전 표시창(5칸 `_Bar0~4` — 늘 켜진 빛), 양쪽 아랫 경사면 방열판(지느러미 7장), 꼬리 배기 루버, 윗면 냉각수 주입구, 아랫면 배수구, 안쪽(-x) 전원 연결구.
  - 텍스처: 두 포드가 2048 × 2048 한 장(`ACO_TLP_Albedo`, 사용자 "두 개 합쳐서 2048²") — 왼쪽 열 발사 포드 띠 넷, 오른쪽 열 전원 · 냉각 포드 띠 넷, 위쪽에 작은 부품 면(1m ≈ 525픽셀). 표기는 직접 그림 · 모두 가공: TLP-7 TACTICAL LASER POD, 레이저 경고 표지(가공 도안), DANGER LASER RADIATION, 데이터 판, KEEP CLEAR OF BEAM LINE / TLP-P POWER / COOLING POD, CHARGE, 파란 냉각수 띠, DANGER HIGH VOLTAGE, RAM AIR INLET, HOT 등.
    - 표기 배치(사용자 "글자가 가려지지 않는지 확인하고 줄이거나 옮겨" — 네 방향 정사영 렌더로 확인): 루버 판 · 광섬유관 · 냉각수 고리 · 방열판 · 이음선 리벳(±0.02) · 파일런(윗면 가운데 반폭 약 0.05)과 겹치지 않게 둔다. 발사 포드 = 이름은 노란 띠(0.80~0.84)와 0.30 이음선 사이 위 줄, 일련번호는 0.30 이음선 ~ 루버 판 사이, 경고 표지 · 빨간 경고는 광섬유관 아래, 표기판 -0.20, 윗면 표기는 양옆(v ±0.10), 아랫면은 두 이음선 사이에 FWD → TLP-7 → 작은 경고 상자. 전원 포드 = 냉각수 고리는 둘(0.78 · -0.40 — 가운데 고리는 표기판 · 방열판과 겹쳐 뺐다), 파란 띠는 앞 고리 앞에만, DANGER HIGH VOLTAGE는 옆면 가운데 0.68, PWR LINK 틀 · 글자는 방열판 위로, 아랫면 HV는 0.20 이음선에서 떼고 FWD는 배수구 옆. (뺀 것: LASER APERTURE 작은 글씨, HOT EXHAUST, 옆면 COOLANT, 윗면 FWD/AFT LUG — 모두 파일런 · 띠에 가려졌다)
  - 렌즈 가운데(파일런 로컬) (0, 1.5818, -0.64), 방향 +y — Unity 표 `TlpLens`와 같아야 한다.
- **설치**(Setup Check [고치기] → 기체 프리팹 파일): 슬롯의 RGP 외형 묶음(`WeaponVis/RGP` — 파일런 모델 포함)과 같은 부모 · 같은 자리에 `WeaponVis/TLP`(`Weapons/pyronout.L · R` — 파일런 모델은 메시 · 재질만 복사), 파일런 아래 Transform 0에 포드 FBX. `ModuleVisuals[TLP]` = 그 묶음(TLP 장착 때만 보임).
  - 격납고 미리보기(사용자 "다른 무장들처럼 추가"): 씬의 `PreviewRoot/FA-18F(preview)/WeaponVis/TLP` — 다른 무장 미리보기처럼 씬에 직접 놓았다(미리보기 RGP 묶음을 복사(Sounds = 장착 드릴 소리 DrillSound — 켜질 때 울린다, 다른 무장과 같이 둔다)해 파일런 아래 포드 FBX 둘, 재질 TLP_Body · Lens · Glow · Fire, 렌즈 발광판 꺼짐, 묶음 꺼짐). 격납고 패널 `ACO_Hangar.PreviewVisuals[TLP 칸]`에 넣었다(브리핑실 패널엔 모형이 없다). 미리보기 목록은 (2026-11-26부터) 카탈로그 Bake가 이름으로 맞춘다 — 6-369 RGP-D 참고.
  - 렌즈 가운데 `TLP_Lens`(발사 포드 몸통 아래) → 모듈 `LaunchPoints` — 빔이 렌즈에서 나간다. 발광판 → 모듈 `LaserGlow`(평소 꺼짐, `NetLaser`에서 켜고 `StopLaser`에서 끈다).
  - 재질(Generated): 몸통 `ACO_TLP_Body`(두 포드 공용 알베도), 렌즈 `ACO_TLP_Lens`(어두운 유리), 충전창 `ACO_TLP_Glow`, 발광판 `ACO_TLP_Fire`(밝은 청백).
- Setup Check: TLP 모듈에 외형 · 렌즈 발사 지점 · 발광판이 없으면 경고 + [고치기].

**수정 기록** — 아래는 버그 고침 · 값 조정 · 정리 기록이다.

### 6-189. 기체 프리팹의 non-convex MeshCollider 정리
- **문제**: 플레이 모드마다 "Non-convex MeshCollider with non-kinematic Rigidbody" 오류(`ACO_Marks/Marks/Kills_R`). FA-18E 프리팹에 히트박스(동체 · 날개 convex 9개, 레이어 17) 말고 non-convex MeshCollider가 37개 있었다 — 특수무장 외형(`WeaponVis` 파일런 · 포드) 32, 기체 표시(`ACO_Marks` 이름 · 선체번호 · 킬마크) 5. 데칼 스튜디오 미리보기 외형(데칼 건 조준용 콜라이더가 붙어 있다)을 복사해 넣으면서 따라 들어온 것.
- **영향**: 내 기체(오너, non-kinematic)에선 Unity가 무시하고 오류만 남긴다. 남의 기체(SAV가 kinematic으로 둔다)에선 실제 충돌체가 되어 화면마다 기체 충돌 모양이 달랐다(대부분 레이어 0 — 레이어 0을 보는 레이캐스트에 걸릴 수 있었다).
- **처리**: 지웠다(히트박스는 그대로). 다시 복사해 넣어도 Setup Check가 경고하고 [고치기]가 지운다(`ACO_PrefabTuning.PlayerAircraftNonConvexColliders` · `RemovePlayerAircraftNonConvexColliders` — 씬 플레이어 기체의 프리팹에서 Rigidbody 아래 non-convex MeshCollider). 데칼 스튜디오 샘플(`PreviewRoot`)의 콜라이더는 그대로.
- 같이 확인한 것: 플레이 시작 때 한 번 나는 `IsNetworkingSupported cannot be changed` 예외는 ClientSim 자기 오브젝트(`InputController`)가 SDK의 씬 초기화보다 먼저 초기화돼서 난다 — 씬 UdonBehaviour는 모두 네트워크 설정이 켜진 뒤라(2,750개 확인) 월드에는 영향이 없고 VRChat에선 나지 않는다. 고치지 않는다.

### 6-195. FA-18E 캐노피 앞 프레임 가늘게
- 조종석 앞을 가로지르는 띠 = 캐노피 앞 프레임(`Canopy.E`, 폭 5~7cm, 거울 5개) + 동체 앞유리 아치(`Main.E`, 약 8cm)가 맞닿아 약 15cm로 보였다(사용자 요청: 조금 얇게).
- `ACO_CanopyThin`: 두 띠의 이음선(캐노피 앞끝 = 아치 뒤끝, 높이별 z) 쪽으로 기수 방향 거리를 모은다 — 이음선 뒤(캐노피 앞 프레임) ×0.65, 이음선 앞(앞유리 아치) ×0.45(사용자 요청 "앞아치도" → 0.3까지 했다가 "너무 얇다" → ×1.5 = 0.45). 띠 반폭 8.5cm 안은 그대로 모으고 바깥 10cm에서 0으로, 아치 다리 아래 문턱(2.62 → 2.72m)에서 0으로. 붙어 있는 캐노피 유리 앞끝 · 앞유리 뒤끝도 같은 변위라 틈이 없다(유리는 조금 늘어남). 거울은 프레임과 함께 옮겨진다. 옮긴 정점: Canopy.E 930(거울 포함) · Main.E 266, 최대 약 6cm.
- **안쪽 깊이 줄이기**(사용자 요청 "유리와 연결부가 매끄럽게"): 띠의 바깥면(유리와 맞닿는 면)은 그대로, 캐노피 단면 중심(x 0, y 2.70)에서 잰 안쪽 깊이를 ×0.4(`DepthKeep`) — 안쪽 면이 유리 쪽으로 올라가 단차가 줄어든다(아치 3~4cm · 캐노피 앞 프레임 6~7cm → 약 40%). 바깥 모습은 그대로. 유리는 건드리지 않고, 거울(작은 덩어리)은 붙은 자리 변위로 통째로 옮겨 납작해지지 않는다.
- **높이 올리기**(사용자 요청 — 실기 조종석처럼 앞이 높게 열려 보이게): 문턱(2.78m) 위로 갈수록 비례해 올려 꼭대기 +5cm(`Lift`). 앞뒤는 아치 부근(z 4.2 ~ 5.2)만 다 올리고 캐노피 뒤(3.2) · 기수 쪽(6.0)으로 갈수록 0, 옆은 |x| 0.5 → 0.7에서 0 — 캐노피 · 앞유리가 꺾이지 않고 이어진다(옆모습은 아치 부근이 살짝 높아짐).
- **옆모습 이음부 매끄럽게**(사용자 요청 "이부분이 매끄럽게 안이어지잖아" — 원본 모델부터 있던 꺾임): ① 앞유리 쪽 올리기 — 앞유리 뒤끝이 캐노피 유리 앞끝보다 낮아 윤곽이 계단처럼 꺾였다. 이음선에서 아치 앞끝(+8cm)까지 0 → 3.5cm(`StepFix`)로 올리고 앞유리 앞쪽(z 5.9)으로 갈수록 0(문턱 위로 갈수록 비례) — 꼭대기에서 앞유리 · 캐노피 유리 선이 한 직선(차이 1mm 안). ② 이음선 홈 메우기 — 캐노피 앞 프레임과 아치가 맞닿는 줄이 양쪽 테두리보다 꼭대기에서 1.6cm 파여 V자로 보였다. 두 메시에서 같은 자리 정점으로 이음선을 찾아(각도별 z, 아치 부근만) 그 줄을 1.6cm(`NotchDepth`) 바깥으로 밀고 뒤 테두리(2.1cm) · 앞 테두리(아치 폭 = 원래 8cm × `FactorFront`, 3.6cm)까지 직선으로 0 — 옆으로 35°에서 0. 띠 안쪽 면 · 밑에 깔린 유리 끝도 같은 거리로 따라가 두께 · 틈 그대로.
- **아치 안쪽 깊이 맞추기**(사용자 요청 — 조종석에서 보면 아치 안쪽이 캐노피 프레임보다 깊어(25° ~ 45°에서 2 ~ 2.5cm) 그 턱의 옆면이 어두운 띠로 보였다): 각도마다 이음선 뒤 2.5cm 안의 캐노피 앞 프레임(거울 같은 작은 덩어리 제외) 면을 그 각도 평면으로 잘라 가장 안쪽 거리를 재고(정점이 각도마다 드문드문이라 칸으로 재면 들쭉날쭉해 면으로), 그보다 깊은 아치(Main.E, 이음선 앞 4cm 띠, 바깥면에서 10cm 안) 정점만 그 거리까지 바깥으로 올린다(`ArchMatch`) — 닫았을 때 두 조각 안쪽 면이 같은 높이로 이어진다. 바깥면 · 유리 · 옆모습 선은 그대로, 아치가 이미 얕은 곳(꼭대기 · 65° 아래 다리)은 그대로, 문턱 쪽은 띠 가중치로 0.
- **아치 안쪽 볼트**(사용자 요청 — 실기 조종석처럼 앞유리 아치 안쪽에 볼트가 줄지어 박힌 디테일, 색은 프레임과 같게): 아치(Main.E) 복사본에 볼트 정점 · 면을 더한다(`Bolts`). 각도마다 아치를 잘라 안쪽 면 가운데 선을 찾고(0.5° 간격, 정점 줄과 겹쳐 못 찾는 칸은 3°까지 건너뜀), 꼭대기 가운데는 꺾인 면이라 비우고 양쪽 반 간격부터 문턱 위 y 2.86m까지 고른 간격으로 박는다. 간격은 6cm(`BoltSpacing`) 근처 ±1cm에서 모든 볼트가 평평한 자리에 앉는 값을 고른다(`PlaceSide` — 현재 6.2cm, 한쪽 11개 · 모두 22개). 볼트마다 가운데 아래 면을 찾아 축을 그 면에 수직으로 잡고(단면 방향과 35° 안), 그 축으로 와셔 테두리 8곳 아래 높이 차가 1mm(`SeatSpread`) 안일 때만 가장 높은 곳에 앉힌다 — 안 되면 선을 따라 ±5mm, 옆으로 ±3 · 6mm 옮겨 본다. 사용자 지적으로 고친 것: "붕 떠 있다"(좁은 면 조각을 안쪽 면으로 잡아 2cm 뜬 볼트), "혼자만 따로 떠 보인다"(아치가 꺾이는 부품 이음매에서 접힌 선에 걸쳐 기울어 앉음), "저기만 간격이 많이 떠서 이상하다"(꺾이는 구간 6.5cm는 면이 단면 방향에서 17 ~ 22° 기울고 와셔보다 좁아 건너뛰었다 → 축을 면 방향으로, 옆으로도 옮겨 앉힘). 볼트 = 8각 와셔(지름 1.6cm, 면 속 2mm 묻힘) + 육각 머리(지름 1.2cm, 높이 3.6mm, 윗모서리 깎음). 안 보이는 밑면 없음, 면마다 노멀 따로. UV · 본 가중치는 바로 옆 아치 정점 것 — 새 오브젝트 · 머티리얼 · 드로우콜 없음(정점 약 2,100개 추가). 메시 저장은 정점 · 면을 직접 옮겨 담는다(`CopySerialized`는 정점 수가 바뀐 메시를 옮기지 못했다). 되돌리기 메뉴로 원본에 돌리면 볼트도 없어진다.
- **미리보기 모델**(사용자 요청): 격납고 미리보기 기체(`PreviewRoot` 아래 — 프리팹이 아니라 씬에 직접 놓인 FA-18)에도 같은 복사본 메시를 끼운다(같은 FBX 리그라 메시만 바꾸면 된다). 적용 · 되돌리기 메뉴가 같이 바꾸고, Setup Check `canopy-thin-preview-1`. 격납고 소품 기체(FA-18F (Prop) 3대)는 원본 그대로.
- 원본 FBX(`Pit-bool/FA-18/FBX/FA-18E.fbx`)는 그대로, 복사본(`Generated/Canopy/*_ACOThin.asset`)을 기체 프리팹 스킨 메시에 끼운다 — 본 · 가중치 · 노멀 그대로(캐노피 여닫기 그대로). Setup Check `canopy-thin-1`, 되돌리기 메뉴 `ACO/FA-18E Canopy Frame/Restore Original`. 배율은 `ACO_CanopyThin.Factor` · `FactorFront`.
- **바뀜(2026-11-14, Setup Check `canopy-thin-2`)**: 사용자 지적 "아치 너트쪽 검은부분이 HUD를 가려", "앞유리가 안맞아서 떨어져보여". ① 볼트 옆면이 거의 검어(옆을 보는 면이라 조종석 조명을 못 받음) 반투명 HUD 글자(Overlay 셰이더 — 렌더 순서로는 가려지지 않는다) 뒤로 진한 육각 테두리가 비쳐 글자를 덮은 것처럼 보였다 → 볼트의 모든 정점 노멀을 그 자리 아치 면 방향으로(아치와 같은 밝기, 감김 확인은 따로 둔 실제 면 방향). ② 띠를 얇게 · 얕게 하며 프레임 안쪽 면을 바깥으로 올렸는데 프레임 속에 묻혀 있던 유리 끝(submesh 1)은 그대로라 아치 안쪽 가장자리를 따라 옅은 띠로 드러났다 → `TuckGlass`: 단면 중심에서 유리 정점 쪽 광선이 처음 닿는 프레임 면(거울 · 볼트 제외)보다 유리가 안쪽이면 그 면 바로 바깥(1.5mm)으로 — Main.E 유리 정점 21개. 렌더(조종석 눈 위치)로 옅은 띠가 사라진 것과 볼트 테두리가 HUD 글자 뒤로 비치지 않는 것을 확인.
- **바뀜(같은 날, `canopy-thin-3`)**: 사용자 "오른쪽에는 볼트가 박히지가 않았는데.. 양쪽 대칭으로", "검은색말고 약간 짙은회색으로 음영 표시". 오른쪽 볼트는 있었지만 아치 텍스처 색(검정)을 빌려 묻혀 보였다 → 볼트를 submesh 2 · 전용 재질 `Generated/Canopy/ACO_CanopyBolt.mat`(짙은 회색 0.32, 금속 0.35, 매끈함 0.45)로, 음영 노멀 = 아치 면 방향 + 실제 면 방향 × 0.7(옆면이 조금 어둡게 — 입체감), 자리는 +x 쪽만 찾고 반대쪽은 x를 뒤집어 그대로(대칭, 한쪽 11개). 기체 재질 칸은 메시 submesh 수에 맞춰 셋째 칸을 붙인다(`FitMaterials` — 원본으로 되돌리면 두 칸).

### 6-196. FA-18E 조종석 UFC(스크래치패드) · 연료계 화면 다시 그리기
- 사용자 요청("스크래치패드와 연료계 텍스쳐 깔끔해 보이게", "둥근 사각 말고 각진 사각 테두리"): 원본 조종석 텍스처(`Pit-bool/FA-18/material/cockpit/cockpit_Base_color.png` · `cockpit_Emissive.png`, 4096)에 손으로 그린 그림이라 키 칸이 비뚤고 선이 굵거나 울퉁불퉁했다.
- `ACO_CockpitTexture`(메뉴 `ACO/FA-18E Cockpit Displays/Redraw`, 되돌리기 `Restore Original`): 원본은 그대로, 복사본(`Generated/Cockpit/cockpit_Base_color_ACO.png` · `cockpit_Emissive_ACO.png`)에 두 영역만 새로 그리고 머티리얼 복사본 `cockpit_ACO.mat`을 기체 프리팹(`FA-18E Main_ACO`)의 `cockpit.E`에만 끼운다(원본 머티리얼은 원래 FA-18E/F 프리팹 · 테스트 씬도 씀). 금속 · 매끄러움 맵(원본 발광 텍스처를 같이 씀)은 원본 그대로. 복사본 텍스처는 비등방 필터 4(비스듬히 볼 때 작은 글자 덜 뭉개짐), 크기 · 압축은 원본과 같게.
- 그리기: 도형(각진 사각 테두리 · 선 · 삼각형)은 4배 슈퍼샘플 마스크에, 글자는 TMP(Pretendard)를 임시 카메라로 렌더해 합치고 내려 뽑는다. 두 영역은 텍스처 안에서 90° 돌아가 있어 같은 방향으로 붙인다. 판 · 화면 위치는 원본 그림에서 찾는다(녹색 판 / 검은 화면 픽셀 상자).
- **UFC**: 배치 · 글자는 원본 그대로(숫자 3×4 — 1 2 3 / 4 5 6 / 7 8 9 / CLR 0 ENT, 옵션 2×5 — CPL T/R · CH12 122.500, BALT · ROLL, RALT · GTRK, FPAH · HDG, CNI · CH 6). 반듯한 격자에 같은 크기 각진 사각 테두리(가는 선), 글자 크기 통일(숫자 / CLR · ENT / 옵션 / 두 줄 옵션). 배경 어두운 녹색, 빛나는 건 테두리 · 글자만. UFC 면은 UV가 사다리꼴(원본 그림이 비뚤었던 이유)이라 픽셀마다 면 삼각형으로 실제 자리(기체 좌표, 14.3 × 10.6cm)를 구해 3D에서 반듯하게 그린다.
- **연료계(RPM · FUEL)**: 움직이는 RPM · 연료 막대(SAV 메시)가 겹치므로 선 자리는 원래 그대로 — 가로 구분선 · 세로 구분선(RPM | FUEL) · BINGO 상자(+안쪽 막대)를 가늘고 반듯하게, 글자(B▶, BINGO 4.5, INT 7.2, RPM, L, R, FUEL) 한 글꼴로 줄 맞춤. 화면 둥근 모서리 바깥(회색)은 그대로.
- Setup Check `cockpit-display-1`.

### 6-264. 캐노피 앞 프레임 손잡이 · 거울 붙이기(6-195 보완)
- 사용자 지적: 조종석 캐노피 앞 프레임 안쪽의 손잡이(좌우 C자 손잡이)가 공중에 떠 있다. 원본 모델에선 손잡이 팔 끝이 프레임 안쪽 면에 박혀 있다.
- 원인: 6-195의 프레임 안쪽 깊이 줄이기(×0.4)가 안쪽 면을 바깥쪽(유리 쪽)으로 크게 옮기는데, 작은 덩어리(손잡이 2 · 거울 3)는 자기 가장 바깥 정점 — 프레임 속에 박힌 끝이라 바깥면 근처, 변위가 작다 — 의 변위로 옮겨져 안쪽 면과 벌어졌다.
- 고침(`ACO_CanopyThin.GlueParts`, Canopy.E만, 프레임 면에 3mm 안으로 직접 닿은 덩어리만 — 손잡이 2 · 옆 거울 2. 가운데 거울은 면에서 약 7mm 떨어져 매달린 모양이라 붙이면 오히려 벌어져 예전 방식 그대로): 덩어리 정점 둘레 2cm 안의 프레임 면 점 중 안쪽 면(단면 중심에서 가장 가까운 점 + 5mm)의 변위(모으기 · 올리기 · 깊이 줄이기 · 홈 메우기 모두 넣은 값) 평균으로 덩어리를 통째로 옮긴다 — 박힌 깊이가 원본과 같다. 바깥면을 고르지 않는 것은 박힌 끝에서 가장 가까운 면이 바깥면일 수 있어서.
- 적용: Setup Check 튜닝 canopy-thin-4(메시 다시 만들기 — 기체 프리팹 · 격납고 미리보기).

### 6-392. FA-18 조종석 스틱 피치 방향 뒤집기(2026-12-03)
- 사용자 요청("f-18의 피치 조종간 애니메이션 확인", "원본수정해도되니까 스틱 움직임 고쳐줘"). SAV `pitchinput`은 0 = 끝까지 당김(기수 올림 — W가 +1 = 밂), 1 = 끝까지 밂. 원본 피치 클립 `Pit-bool/FA-18/Animations/FA-18F_Pitch.anim`의 조종석 스틱 본(`FA-18F/Armature/F-18/Cockpit.Root/FlightStic`, 피벗 위로 메시)이 x −15° → +15°라 당기면 스틱 윗부분이 앞으로(+z) 기울었다 — 반대.
- 고침: **원본 클립을 직접** +15° → −15°로(사용자 허락). 기체 좌표로 확인: 당김 = 스틱 끝 (0, 0.97, −0.26) 뒤로, 밂 = 앞으로. E · F가 같은 클립(`ACO_FA18.overrideController`가 덮어쓰지 않음).
- 그대로 둔 것: 수평꼬리(`Elev.empty.L/R` +20° → −20° — 당기면 뒷전이 위로, 맞음), 롤(`FlightStic` z +15° → −15° — rollinput 0 = D = 오른쪽, 스틱 끝이 +x, 맞음). 같은 클립의 `InVehicleOnly/JoystickPitchEmpty`(SAV 기본과 부호 반대)는 F-18에 그 오브젝트가 없어 아무것도 안 움직이고, SAV HUD 입력 표시 `pitchanimator`도 꺼져 있어(ACO 비행 HUD) 손대지 않았다.
- **주의**: `Pit-bool/`은 gitignore(유료 에셋 — 커밋 금지)라 이 고침은 저장소에 남지 않는다. 에셋을 다시 가져오면 원본으로 돌아가니 FlightStic `localEulerAnglesRaw.x` 키를 다시 뒤집는다.

## 도장·표시(헐넘버·마크)

### 6-87. 기체 표시 — 헐넘버·콜사인·킬마크 (`ACO_VehicleMarks`)

- **프로젝터를 쓰지 않는 이유**: 프로젝터는 틀에 걸친 메시를 통째로 다시 그린다(FA-18은 렌더러가 잘게 나뉘어 비싸다). 표시는 기체에 붙인 판 항목당 1드로우다. 데칼 프로젝터도 안 보일 때는 오브젝트째 끈다.
- **Z파이팅**: 셰이더 `ACO/MarkText`가 정점을 카메라 쪽으로 당긴다(`_PullPercent` 거리의 0.5% + `_PullMeters` 5cm, 값이 클수록 많이). 화면 자리는 그대로다. 앞의 물체를 뚫어 보이면 두 값을 줄인다.
- **보이는 거리**: 헐넘버·콜사인·킬마크 모두 1500m까지 그대로 보이고 1800m에서 사라진다(`ACO_MarkText.mat`, `ACO_MarkIcons.mat` — 관전 망원 최대 약 1.5km). 실제 기체는 거리로 오브젝트를 끄지 않는다 — 관전 카메라는 내 몸과 멀리 떨어져 있어 내 위치로는 판단할 수 없다. `ShowRange`(400m)는 격납고 샘플에만 쓴다.
- **데이터**: 새 동기화 없음. 조종사의 `PlayerData`를 읽는다 — 헐넘버 `aco_hull_no`(콜사인 패널 아래 HULL NUMBER, A-Z 0-9, 최대 6자), 콜사인 `aco_tac_name`(비어 있으면 표시하지 않는다), 최고 격추수 `aco_best_kills`(`ACO_PlayerProgress.AddMissionKill`). 두 키는 절대 바꾸지 않는다.
- **킬마크**: 한 미션에서 내가 쓰러뜨린 표적 수(공중·지상 모두)의 최고 기록. 100·10·1 단위 아이콘(날개 달린 별·전투기 3기 편대·전투기, 검은색 `IconColor`)으로 줄인다. 폰트에 기호가 없어 `Tools/aco_mark_icons.py`의 거리값 아틀라스 `Textures/Marks/ACO_KillMarks.png`로 메시를 만든다. 한 줄 `IconColumns`(10)칸, 최대 `MaxIcons`(30)개.
- **집계**: 최고 격추수는 미션이 끝날 때(`GrantReward`, 성공·실패 모두) 저장한다. 도중에 나가면 기록되지 않는다.
- **격납고 미리보기**: 데칼 스튜디오 `SampleRoot` 아래 `ACO_Marks`는 `EntityControl`이 비어 있어 탑승자 대신 내 값을 보여 준다. 다른 사람에게도 각자 자기 값이 보인다. 별도 체크 칸을 두지 않는다 — 예전 `PreviewMode`가 기체 프리팹에 켜져 있어 모든 기체가 보는 사람의 값을 그렸다.
- **설치**: `BakeVehicleMarks`가 플레이어 기체 프리팹의 `SaccEntity` 아래(FA-18은 자식 `F/A-18E`)에 `ACO_Marks`를 넣는다(이미 있으면 건너뜀). 자리는 FA-18 어림값이라 프리팹의 `ACO_Marks/Marks` 아래에서 맞추고, Bake가 같은 자리를 미리보기로 복사한다. 킬마크는 실행 중에 메시를 만들므로 에디터용 메시 `Generated/ACO_KillMarkPreview.asset`(199킬 모양)을 `Kills_L/R`에 넣어 두고, 실행하면 실제 값으로 바뀐다.
- **폰트**: Black Ops One(OFL, `Fonts/BlackOpsOne-OFL.txt`). Bake가 A-Z 0-9 - 공백만 담은 고정 SDF 폰트 `Fonts/ACO_MarkFont.asset`을 만든다 — 콜사인·헐넘버 입력 규칙이 같아 한글 폰트가 필요 없고, 동적 폰트를 쓰지 않으며, 빌드에 폰트 파일이 들어가지 않는다.

### 6-190. 플랩 헐넘버
- 실기(호넷)처럼 뒷전 플랩 윗면에 헐넘버를 쓴다 — 플랩을 내리면 뒤 · 옆에서 보이고, 올리면 위에서 보인다. 동체 헐넘버(6-87)와 같은 글자(PlayerData `aco_hull_no`, 최대 6자), 같은 폰트 · 재질(ACO/MarkText), 같은 표시 규칙(탑승자가 있을 때만, 1500~1800m에서 사라짐). 동기화 없음.
- **자리**: FA-18 스킨 메시의 플랩 본(`Armature/F-18/Flap.L` · `Flap.R`) 아래 `ACO_FlapHull` — 본과 함께 움직인다(플랩 메시 정점이 이 본에 묶여 있다). 본 좌표 x = 윗면(오른쪽 본은 반대), y = 바깥쪽, z = 앞(경첩). 판 2.3 × 0.7m, 바깥 끝이 본에서 2.0m(플랩 끝 2.15~2.3m), 가운데가 경첩 뒤 0.6m, 윗면 위 0.11m.
- **방향 · 맞춤**: 글자는 윗면에 눕고 위쪽이 경첩(앞)을 본다 — 뒤에서 바로 읽힌다. 바깥쪽 맞춤: 뒤에서 볼 때 왼쪽 플랩은 왼쪽 정렬, 오른쪽 플랩은 오른쪽 정렬(사용자 요청 — 실기 사진처럼). 글자 크기 5, 길면 3까지 줄어든다(6자 "VFA-41"도 들어간다).
- **코드**: `ACO_VehicleMarks.FlapTexts`(헐넘버를 같이 쓰고, 글자 묶음 `Root` 밖이라 켜고 끄기를 따로). 생성 `ACO_HUDBuilder.EnsureFlapMarks`(새 기체 `AddVehicleMarks`, 있는 기체 `EnsureVehicleMarks`, 격납고 샘플 `EnsurePreviewMarks` — 샘플은 프리팹 판의 자리 · 크기를 복사한다), Setup Check `flap-hull-1`. 플랩 본이 없는 기체는 건너뛴다.
- 자리를 옮기려면 기체 프리팹의 `ACO_FlapHull`을 옮긴다 — Bake가 격납고 샘플에 따라 복사한다.

### 6-192. 헐넘버 곡면 맞춤 (VR)
- **문제**: 헐넘버 글자는 평평한 TMP 판이라 둥근 기수 · 기운 플랩 위에서 떠 있거나 묻혔다(기수 최대 6cm 뜸, 플랩 8cm 뜸 · 9cm 묻힘). 카메라 쪽 당김(MarkText)은 시선 방향으로만 움직여 양 눈 시차가 그대로라 VR에서도 제자리에 보이지만, 판 자체가 표면과 떨어진 거리는 VR 시차로 드러난다. 라운델(표면에 맞춰 구운 판) · 콜사인은 1cm 아래라 그대로.
- **처리**: 표면 메시를 복제해 글자를 얹는 대신(글자가 조종사마다 바뀌어 실행 중 글자 메시를 따로 만들어야 한다), 글자 셰이더가 정점을 표면 모양으로 휜다. 편집기(`ACO_MarkSurfaceFit`)가 판 아래 기체 표면(쉬는 자세 스킨 메시에 CPU 광선, 가장 긴 6자 글자 자리 + 5%, 11 × 7점)을 재서 판 좌표 3차 곡면 z = f(x, y)로 맞추고, 판마다 머티리얼(`Generated/Marks/ACO_MarkText_Fit_Hull_L/R · FlapHull_L/R`)의 `_BendA · _BendB · _BendC`에 넣는다(표면 위 4mm). `ACO/MarkText`가 오브젝트 공간에서 휘므로 배칭을 끈다(`DisableBatching`). 계수 0이면 평판 그대로(콜사인 · 킬마크).
- **결과(맞춘 뒤 최대 어긋남)**: 플랩 0.5cm(본에 붙어 있어 플랩을 내려도 그대로), 기수 1.8 ~ 1.9cm(6자일 때 첫 글자 위 모서리 — 기수가 좁아지며 말려 들어가는 곳, 3자는 더 작다). 격납고 샘플도 같은 머티리얼.
- **설치**: Setup Check `mark-fit-1`, 판을 옮기거나 새로 만들면 Setup Check 경고 [고치기] · 메뉴 `ACO/Fit Marks To Surface`로 다시 맞춘다.

### 6-194. 자유 비행 빈 기체에 마지막 조종사 표시 · 특수무장 장착 알림
- **배경**: 자유 비행은 내려도 사양을 남긴다(데칼 · 라운델 · 소모품 · 특수무장 · 강화). 그런데 헐넘버 · 콜사인 · 킬마크 · 플랩 헐넘버만 탑승자가 있을 때만 보여 반쯤 남은 기체가 됐다.
- **표시 유지**: `ACO_VehicleDecal`이 앉을 때 "조종사 사양 있음"(플래그 64)과 조종사 번호(`_pilotId`, 동기화)를 보낸다 — 데칼이 없어도. 미션에서 내리거나 폭발 · 리스폰 · 회수되면 지운다(데칼과 같은 때). `ACO_VehicleMarks`는 탑승자가 없어도 이 값이 있으면 그 사람의 PlayerData(헐넘버 · 콜사인 · 최고 격추수)로 계속 보이고, **그 사람이 월드를 나갔으면 숨긴다**(소유권이 다른 사람에게 넘어가 엉뚱한 이름이 보이지 않게 — 데칼 · 라운델은 남긴다, 사용자 결정). 격추(dead) 중엔 숨김. 표시 → 데칼 연결은 생성 코드(`LinkMarksDecal`) · Setup Check `marks-keep-1`.
- **특수무장 장착 알림**: 조종사가 앉을 때 무장이 바뀌었을 때만 모두에게 알려, 빈 기체일 때 들어온 사람은 같은 무장으로 다시 타도 끝내 틀린 외형을 봤다(미션에서도). 이제 앉을 때마다 늘 알린다(`ACO_DFUNC_Special.SFEXT_O_PilotEnter`).
- 하지 않은 것: 빈 기체 상태에서 늦게 들어온 사람에게 소모품 · 특수무장 외형을 다시 보내기 — 누가 다시 타면 맞춰지므로(사용자 결정).

### 6-367. 기체 도장 · 보급 상자 가챠 (도장 적용 2026-11-25 · 가챠 2026-11-26 구현)
- **사용자(2026-11-24)**: "가챠 시스템을 만든다면 뭘 넣을까?" → 외형 위주(크레딧 소비처) 제안 → "기체 도장 네가 칠할 수 있어?" → 시안 8종 렌더 → "생각보다 괜찮은데? 일단 전부 저장해두자".
- **가챠 제안(정해지지 않음)**: 크레딧으로 돌리는 외형 위주 — 기체 도장 · 데칼/라운델 · 비행운 · 애프터버너 · 플레어 · 예광탄 색 · 격추 마크 모양 · 이름표 꾸밈 · 조종석 소품 · HUD 색 · 특수 무전 대사, 낮은 등급에 소모품 · 호출권. 등급 색은 칭호와 같게(동 → 빨강), 중복은 조각으로 바꿔 교환, 천장, 10연차 할인. 남은 결정: 성능 아이템 포함 여부 · 첫 분류 · 뽑기 위치.
- **도장 시안 15종**(처음 8종 + 체크 3 · 다즐 · 날개 3)(`Tools/aco_paint_schemes.py` — Blender, F/A-18E 원래 텍스처의 밝기(패널 선 · 그을음)를 새 색에 곱하고, 위장 무늬는 기체 표면(오브젝트 좌표) 기준이라 UV 경계에서 끊기지 않음):
- **몸체만 칠하기 · 시안 100개(2026-11-24 사용자 "패턴 한 100개정도 만들 수 있어?" → "일단 항공기 몸체만 칠해야 해, 랜딩기어나 콕핏이나 캐노피 안쪽을 칠하면 안 된다" → 마스크 방식 "그래" → "노즐 빼고 ㄱㄱ")**: 바퀴(`MainGear` · `Nosegear`)는 같은 기체 머티리얼을 쓰지만 렌더러가 따로라 도장 머티리얼은 몸통 · 캐노피 틀(`Main` · `Canopy`)의 기체 머티리얼 칸에만 넣는다. 조종석 · 좌석 · 유리 · 볼트는 다른 머티리얼이라 그대로. 몸통 메시 안의 안쪽 면(기어 베이 · 흡입구 깊은 곳 · 캐노피 틀 안쪽)은 **바깥 노출 마스크**로 뺀다: 바퀴 올림 · 캐노피 닫힘 자세로 구운 몸통 · 캐노피 · 조종석을 가림막으로, 면마다 법선 쪽 반구로 광선 약 80개 — 10% 넘게 빠져나가면 바깥(칠함). 바퀴는 가림막에서 뺀다(미리보기 자세가 어긋날 수 있다). 엔진 노즐은 금속 그대로(사용자 결정) — 좌표 상자(Main 로컬 y > 7.45, |x| < 1, z < −0.1). 결과는 정점 색 R(1 = 칠함)로, 셰이더는 R ≥ 0.5만 도장한다(정점 색 없으면 흰색 = 전부). E형 몸통 바깥 5,387 · 캐노피 317면, F형 5,445 · 495면. 미리보기 복사본 `Assets/_PaintPreview/PaintMask_*.asset`(git 무시 — 유료 모델 파생). 확인 사진 `Screenshots/PaintSchemes/mask/`. 흡입구는 입구 쪽 약 1m가 칠해진다(실기체처럼). 시안 100개 = 무늬 20종 × 색 5개(`Tools/aco_paint_schemes100.py` → `.txt`): 얼룩 · 스플린터 · 디지털 · 다즐 · 넓은 다즐 · 호랑이 / 꼬리 체크 · 전체 체크 · 큰 체크 · 투톤 / 왼 날개 · 오른 날개 · 사선 날개 · 에이스 / 야간 띠 · 꼬리 · 날개 끝 / 인베이전 스트라이프 · 번개 · 그라데이션 · 벌집(2026-11-25 레이싱 줄이 별로라 인베이전 스트라이프로 대체 — 사용자: 주날개 3.0~4.6m와 날개 뒤 몸통 아래쪽에 밝은 · 어두운 다섯 줄. 몸통 줄은 꼬리날개 사이 윗면까지 올라가지 않고 날개 뿌리 뒷전 모서리선 아래(Main 로컬 z < −0.46, |x| < 1.4)에만 — 사용자 "가로줄은 꼬리날개 위까지 올라가지 말고 아래쪽에만" → 사진에 선 긋고 "날개 위로 올리지 말고 딱 여기서 끊자"). 2026-11-25 추가 — 체크 끝(모드 21, 사용자 참고 사진에서 인베이전 스트라이프를 뺀 것, 시안 101~105): 몸은 2색 얼룩(A 바탕 · B 얼룩), 주날개 끝(|x| > 5.25) · 수평 꼬리 끝(y > 5.5, |x| > 2.75, z < 0.6) · 수직 꼬리 위(z > 1.85) · 기수 고리(y −7.15~−6.6)에 C / 검정 체크(0.22m 칸). 색 5개 = 헤리티지(황갈 · 녹색 · 주황) · 회색 · 사막 · 해군 · 설원. 같은 날 사용자 "몸체 도색 없이 날개 끝 체커만 있는 버전도" → 모드 22(시안 106~110): 몸은 단색 A, 날개 · 꼬리 끝 체크만(기수 고리 없음). 색 = 회색/빨강 · 흰색/파랑 · 남색/노랑 · 검정/주황 · 짙은 회색/흰색. 이어서 사용자 "양쪽 날개 사선이나 한쪽 날개 색으로 칠한 거, 동체가 어두운 버전도" → 모드 12 · 13 · 14를 짙은 숯색 몸(0.12, 0.125, 0.14)으로 15개(시안 111~125, 12 · 13줄). 파랑은 어두운 바탕에서 보이게 밝은 파랑, 초록도 조금 밝게. 표는 125개 · 13줄(파일 이름은 schemes100 그대로). 새 셰이더 모드 16~22 + `_PatScale`. 사용자 "시안들 저장해 둬"(2026-11-25) — 125개 모두 보관. git 무시 폴더의 셰이더는 `Tools/aco_paint_preview.shader`로 사본(직접 쓴 코드, 유료 모델 데이터 없음)(위장 · 체크 · 벌집 크기). 한 장 `Screenshots/PaintSchemes/unity/schemes100.png`.
- **6-368 기체 표시 설정(2026-11-25 사용자 "가챠는 나중에 만들고 헐넘버, 라운델 도색 위치 추가하고 어디 끄고 킬 건지 선택할 수 있는 기능이랑 헐넘버 · 콜사인 · 킬마크 색상 고를 수 있게 하자" → 참고 사진 "라운델은 양쪽 날개 위아래, 그리고 수직 꼬리 · 헐넘버는 수직 꼬리 날개 끝" → "꼬리 쪽 라운델 편대등 안 가리게 조금 앞쪽 위로 당기고 작게" → "ㄱㄱ")**: 데칼 스튜디오 4번째 탭 [표시](`ACO_MarkPicker`, 로컬) — 왼쪽 자리 스위치 11개(헐넘버 기수 · 플랩 · 수직 꼬리 끝 / 라운델 동체 · 수직 꼬리 · 왼 · 오른 날개 위 · 아래 / 콜사인 · 킬마크), 오른쪽 헐넘버 · 콜사인 · 킬마크 색 팔레트 10색(검정 · 흰색 · 회색 · 짙은 회색 · 빨강 · 노랑 · 주황 · 파랑 · 금색 · 초록 — 번호 = 저장 값, 순서 고정). 저장: 내 PlayerData `aco_mark_on`(자리 비트 int — 없으면 M_DEFAULT = 예전 모습: 새 자리 꺼짐) · `aco_mark_col_hull` · `_name` · `_kill`(팔레트 번호). 새 동기화 없음 — 다른 화면은 조종사 PlayerData를 읽는다(`ACO_VehicleMarks` 1초마다 · 라운델 판은 `ACO_VehicleDecal.RoundelBits`가 보이는 동안 2초마다). 바꾸면 격납고 샘플 기체(표시 · 라운델 판)에 바로. 새 판: 라운델 오른쪽 날개 위 · 왼쪽 날개 아래(접히는 날개 본), 수직 꼬리 양쪽(편대등 앞 위, 지름 0.46m — 라운델 판 8장, 자리 표 끝에 더함), 꼬리 끝 헐넘버 `ACO_Marks/Marks/Fin_L · Fin_R`(꼬리 표면을 재서, 약 0.62 × 0.24m, 기본 꺼짐). 킬마크는 오른쪽만(예전대로). 헐넘버 색은 기수 · 날개(플랩) · 꼬리 따로(사용자 "헐넘버는 기수, 날개, 꼬리날개별로 색상 정할 수 있게") — `aco_mark_col_hull`(기수) · `aco_mark_col_hull_flap` · `aco_mark_col_hull_fin`(없으면 기수 색), 색 줄 5개(판 11). 콜사인 · 헐넘버 입력도 [표시] 탭 오른쪽 아래에(사용자 "헐넘버랑 콜사인 입력도 이 탭에 넣어서 통일" → 기존 TAC 네임 패널은 그대로 "그래") — `ACO_TacName.SetCallsign · SetHull`로 같은 키 · 같은 규칙(두 패널 입력 칸이 서로 맞춰진다), 판 12. Setup Check: 라운델 판 · 자리 비트 / 꼬리 헐넘버 판이 없으면 [고치기]. 탭 4개(폭 200), 데칼 스튜디오 판 10.
- **꼬리 투톤 무늬 23(2026-11-25 사용자 참고 사진 "도색에 이렇게 꼬리날개 투컬러로 색칠해놓은 버전도 만들어줘, 엠블럼이나 헐넘버 라운델 제외하고" → "수직꼬리날개 다 덮게" → "아래쪽 삼각형 부분이 너무 커 얕게, 안쪽은 두 색 위치를 바꿔줘" → "뿌리 · 러더 아래쪽 덜 칠해짐" → "그렇게 해줘")**: 몸 A, 수직 꼬리 양쪽 전체를 사선(앞전 뿌리 → 뒷전 높이 약 40%)으로 나눠 바깥 면은 앞 · 위 B · 뒤 · 아래 C, 안쪽 면(법선이 가운데를 향함)은 반대. 꼬리 범위는 기체를 레이캐스트로 재서 정함 — 바깥 면은 몸통 턱 접힘선(z −0.12, 위를 향한 턱은 몸), 안쪽 면은 z −0.04 아래에서 꼬리 면 법선(sx < −0.85)만(러더 아래 뒤쪽은 z −0.15까지 내려옴 · 등판 골짜기 벽 제외). 러더 아래 뒤 모서리와 몸통 사이 틈은 원래 모델 모양(도장 무관). 표 끝에 `tailtwo_` navy · red · yellow · gold · olive 5개(번호 125~129, 전체 130).
- **위장 + 끝 색 무늬 24(2026-11-25 사용자 참고 사진 "이렇게 날개끝색이랑 위장무늬 섞은 것도 만들어줘" → "위장무늬가 좀 더 촘촘했으면" → 디지털 계단 위장으로 사진에 맞춰 봄 → "디지털은 아닌데 그냥 이거 직전 걸로 하자")**: 몸 전체 각진 조각 위장(보로노이, 조각 약 0.8 ~ 1.6m) 3톤 — A 밝게 · A/B 중간 · B 어둡게, 주날개 끝(|x| > 5.0) · 수평꼬리 끝(|x| > 2.9) · 수직 꼬리 꼭대기(z > 1.95)는 C(비행 방향과 나란히 자름). 표 끝에 `camotip_` sand · red · yellow · desert · orange 5개(번호 130~134, 전체 135).
- **도장 경계 계단 줄이기(2026-11-25 사용자 "빗면 계단현상 일어나는 거 어떻게 못하나?" → 설계 → "ㄱㄱ")**: 무늬 경계가 픽셀마다 딱 잘려 MSAA로도 안 풀리던 것 — `ACO_PaintAA`(ACO_PaintPatterns.cginc)가 한 픽셀 안 네 점(회전 격자, ddx/ddy)에서 `ACO_Paint`를 구해 평균. 기체 셰이더 · 고르기 카드 셰이더 둘 다(카드는 기체 윤곽에서 튀지 않게 한 픽셀 폭을 0.12m로 묶음). 모든 무늬에 같이 적용, 단색 면은 그대로. 비용(편집기 2560×1440 위에서 본 기체가 화면 가득, 대략): 안 칠함 약 1.0ms · 꼬리 투톤 · 얼룩 약 1.3ms · 조각 위장(2 · 24) 약 2.0ms — 조각 위장이 무거우면 그 무늬만 2점으로 줄일 수 있음. → 사용자 "8개로 해볼까?": 조각 칸 찾기를 27칸 → 8칸(`vcell8`, 점이 있는 쪽 절반의 2×2×2)으로 — 스플린터 · 다즐 · 넓은 다즐 · 위장 · 끝 색에 적용, 모양 차이는 기체 픽셀의 약 1 ~ 4%(가장 가까운 점이 8칸 밖일 때 작은 조각이 조금 바뀜), 조각 위장 늘어난 시간 약 2.0 → 1.2ms(같은 조건). 되돌리려면 `ACO_VCELL`을 vcell로.
- **다크 핀스트라이프 무늬 25(2026-11-25 사용자 참고 도면 "이런 도색도 만들어 볼래?" → 사진 2장 "이런 느낌?" → "주익 끝이랑 수평미익 끝단 색은 지워 주고, 평행선 위치는 슈퍼호넷 그림이랑 비슷하게, 스트레이크 위에는 그리지 말고" → "평행선을 앞으로 당겨 주고 LEX 위에 안 칠해지게" → 그림 "이쯤까지 당기자" → "ㄱㄱ")**: 몸 A 거의 검정, 기수 끝(y < −6.6) B 더 어둡게, C = 수직 꼬리 꼭대기(z > 2.1) · 캐노피 아래 옆구리 사선 평행선 두 줄(중심 y + 3.9 + 0.55z = 0, 줄 간격 0.34m · 굵기 약 6cm, 몸통 옆 세로면만 |n.x| > 0.85 · ax < 0.66 — LEX 윗면 · 등 · 배는 안 칠함, LEX 위 · 아래 옆면이 한 줄로 이어짐) · 뒤 몸통 옆 세로 가는 줄(y 3.25, 거의 가려짐). 엠블럼 · 헐넘버 · 작은 표시는 뺐다. 표 끝에 `darkline_` red · orange · yellow · blue · white(남색 몸) 5개(번호 135~139, 전체 140). → 사용자 "평행선 사이에 평행선 위로 보는 쉐브론 몇 개" → "크기만 줄이고 간격은 유지, 평행선은 LEX가 아니라 동체 하부에서 반대쪽 평행선이랑 이어지게, LEX에 그려진 건 지워" → 시안(26)을 기존 다섯 개에 "바꾸자": 무늬 25에 합침 — 평행선 사이 작은 ^ 쉐브론(간격 0.26m, 옆면에만) · 옆면 줄이 배(z −0.7 ~ −1.4, 아래를 향함)로 말려 내려가 반대쪽 줄과 만남, LEX는 위 · 아래 모두 안 칠함. 번호 · ID 그대로(셰이더만 바뀜).
- **쉐브론 띠 26 · 별 띠 27(2026-11-25 사용자 참고 그림 "평행선 사이 검은 띠와 별무늬, 검은 수직 꼬리날개에 끝단색" → "별이 아니라 쉐브론이네" → "두 버전 다 만들자")**: 몸 A 밝은 회색, 다크 핀스트라이프(25)와 같은 자리 평행선(C) 사이를 B 검정으로 채우고 26은 흰 쉐브론 ^(간격 0.2m, 작게 — 사용자 "쉐브론은 흰색으로 통일, 너무 커") · 27은 흰 별(간격 0.24m, 고정 색) — 무늬는 옆면에만, 배 아래에서 검은 띠가 이어짐, LEX 안 칠함. 수직 꼬리 전체 B + 꼭대기(z > 1.95) C — 꼬리 범위는 `ACO_FinMask`(꼬리 투톤 23과 같은 측정값, 함수로 뺌). 해골 엠블럼 · 글자는 뺐다. 표 끝에 `chevband_` · `starband_` yellow · orange · red · blue · gold 각 5개(번호 140~149, 전체 150). → 사용자 참고 사진 "캐노피랑 앞뒤로 검게 칠해줄 수 있어?" → 여러 번 다듬음("앞부분은 노즈콘 앞까지, 뒷부분은 유선형으로 뾰족하게" → "이 부분이 자연스럽게 이어지게" → "앞은 기총구에 딱 맞춰 끊고, 뒤는 얕게 날카롭게" → "옆에서 자연스럽게 이어지고 위에서는 곡선이 들어가게" → "F형 기준으로 하나만"): 캐노피 둘레 검은 칠(B) — 앞은 기총구(기수 위 y −7.48)에서 곧게, 아래 경계는 z −0.16 + 0.06(y + 7.48)의 매끈한 선이 F형 캐노피 뒤끝(−1.0) 뒤로 부드럽게 등 꼭대기 바로 아래(0.42)까지 올라가고, 캐노피 뒤에서 폭이 0.48(1 − s^1.5)로 줄어 y +0.8에서 뾰족하게 끝남(사용자 "뒤로 좀 더 늘려도 되니까 약간 뾰족하게", E형은 등 위로 더 길게). |x| < 0.7(LEX 윗면은 경계 아래라 안 칠함).
- **꼬리 끝 헐넘버 키우기 · 끝단 높이 통일(2026-11-25 사용자 "수직꼬리날개 끝부분 도색하는 도장들 헐넘버 그 안에 들어가?" → 걸치는 것 렌더 → "헐넘버 크기를 키우고 끝단 안에 들어가게 늘려서 통일하자" → 예시 → "헐넘버를 더 위로 붙이고 도색도 더 위로" → "거의 위에 딱 붙이고 여유를 약간만" → "좋아 이렇게 통일하자")**: 꼬리 헐넘버 판 0.62×0.24 → 0.80×0.32m(글자 최대 2.2 → 2.9), 기준점 (1.89, 4.60) → (1.95, 4.78)(꼬리 표면을 다시 재서 붙임) — 글자 높이 2.13 ~ 2.29m, 꼬리 끝(2.35m) 아래 6cm. 예전 크기 판은 `EnsureFinMarks`가 자리 · 크기를 다시 맞추고 Setup Check가 "없거나 예전 크기"로 잡는다(켜짐 상태 · 색은 그대로). 끝단이 있는 무늬(야간 띠 3 · 에이스 5 · 체크 끝 21 · 22 · 위장 끝 색 24 · 다크 핀스트라이프 25 · 쉐브론/별 띠 26 · 27)는 `ACO_FIN_CAP_Z` 2.08m 한 값으로(글자 아래 약 5cm) — 에이스의 아래 줄도 같이 올림(끝단 − 0.15m). 꼬리 · 날개 끝(20) · 꼬리 · 기수 체크(8) · 꼬리 투톤(23)은 원래 숫자를 감싸 그대로.
- **선택한 도장 칸 옆모습(2026-11-25 사용자 "선택창에 옆모습도 있으면 좋겠는데" → 방법 1(선택한 도장 칸에만) "ㄱㄱ")**: 위 · 아래 평면도(288×180) 밑에 옆모습(340×114, 기수 왼쪽). 도장 설치(`BakePlanMaps`)가 옆에서 정사영으로 찍은 위치 · 법선 지도(MaskDir `PaintSidePos/Nrm`, 384×128 — 유료 모델 모양이라 git 제외)와 `ACO_PaintCardSide.mat`(같은 카드 셰이더 · 값 표, `_ShadeAxis` = 옆)을 만든다. `ACO_PaintPicker.PreviewSide`가 카드와 같은 uvRect 규칙으로 번호를 받는다. 카드 목록은 그대로. 데칼 스튜디오 판 13, 옆모습 지도가 없으면 Setup Check(도장 설치 IsCurrent)가 잡는다.
- **도장 카드 클릭 고침(2026-11-25 사용자 "도장선택화면 클릭이 안돼" → 원인 설명 · 수정안 "ㄱㄱ")**: 카드는 목록 ScrollRect 안의 버튼이다. ClientSim은 클릭 위치를 매 프레임 레이캐스트 지점으로 다시 구하는데(서 있어도 프레임마다 약 0.02px 흔들림), 이벤트 시스템 끌기 문턱이 0픽셀이라 누르는 순간 목록이 끌기를 가져가고 Unity가 버튼 클릭을 취소했다(VR 레이저 흔들림 · 움직이는 함선도 같다). 카드마다 내용 없는 ScrollRect(가로 · 세로 끔)를 붙여 끌기를 카드 자신이 받게 했다 — 누른 대상 = 끌기 대상이라 클릭이 살아 있고, 내용이 없어 아무것도 안 움직인다. 대가: 카드 위 끌기로는 목록이 안 움직인다(빈 곳 · 제목 줄 끌기, 스크롤바, ▲▼). 생성기 `ACO_HUDBuilder.PaintPicker`, DecalStudio 판 14. 첫 플레이 때 카드가 하늘색으로 보이는 것은 에디터의 비동기 셰이더 컴파일(도장 셰이더가 커서 수십 초) — VRChat 빌드는 미리 컴파일되어 없다.
- **파일런 · 장갑판 칠하기(2026-11-25 사용자 "파일런도 같이 칠할 수 없어?" · "파일런이랑 장갑판" → 색 규칙 A "A로 해줘" — 기체 무늬를 그 자리에서 이어서)**: 파일런 본체(`pyron` · `pyron.002` · 가운데 `Tank_Pilon` — 무장 세트마다 있는 복사본까지, 꺼져 있어도)와 장갑판(`ACO_ArmorKit_FA18E`)을 칠한다. 발사 레일 · 어댑터(LAU-115/127, 미사일 어댑터) · 무장 · 포드 · 연료 탱크는 칠하지 않는다. 도장 설치(`ACO_PaintInstaller.AddParts`)가 부품 메시를 붙은 자리(Main.E 기준 위치 · 방향 · 크기)별 사본(`PaintPart_<메시>_<해시>`, MaskDir — 파일런은 유료 모델 파생이라 git 밖)으로 바꾼다 — COLOR.r 1(전부 칠함) · COLOR.gba 기체 좌표 법선 · UV2 기체 좌표. 같은 자리는 사본 하나를 같이 쓴다(E 프리팹 렌더러 65개 → 메시 16개). 원래 머티리얼마다 도장 머티리얼 `Generated/ACO_Paint_Part_<EW · POD · armor>`. ACO_VehiclePaint 목록이 4 → 69개(앉을 때 머티리얼만 바꾼다 — 그리기 수 그대로). 샘플 기체(81개)도 같은 사본 · Bake가 고르기 샘플 목록에 넣는다. Setup Check: 프리팹 안 부품 수 + 4와 목록 길이, 사본 판(`PartVersion`), 샘플 부품이 사본인지. 렌더 확인: 체크 · 위장이 파일런으로 이어지고 왼쪽 날개(빨강) 아래 파일런이 빨강.
- **도장 보유 저장을 비트로(2026-11-25 사용자 "앞으로 계속 도장을 추가해도 문제없겠지?" → "데이터 한도 확인해줄래?" → ClientSim 실측(키 292개 약 57.9KB, 그중 도장 보유 키 125개가 약 43%) → "비트로 하자" → 업로드한 적 "없어")**: `aco_paint_own_<ID>` bool 키를 없애고 `aco_paint_bits`(bytes) 하나에 — 비트 i = 도장 목록 번호 i(150개 = 19바이트, 실측 키 1개 추가 약 0.2KB). 불러올 때 한 번 읽고 얻을 때만 저장, "전부 해제"도 한 번 저장. `HasPaintIndex(idx)`(고르기 화면은 번호로 바로). 번호가 영구가 되므로 생성기가 `Tools/aco_paint_ids.lock`(이미 있는 ID 순서)의 앞부분이 그대로인지 검사하고 다르면 멈춘다 — 빼고 싶으면 HIDDEN. 도장 기능을 올린 적이 없어 옮기기 코드는 없음(테스트 데이터의 예전 키는 지울 수 없어 남지만 안 쓴다). 장착은 그대로 `aco_paint_eq`(ID 문자열). VRChat 한도: 플레이어 · 월드당 압축 후 100KB.
- **사선 날개 · 꼬리 무늬 28(2026-11-25 사용자 참고 사진 "사선날개 도장에 꼬리날개도 이렇게 칠한 버전 하나 넣자" → 그림 "색칠 방향이 이쪽이야, 수평꼬리날개도 칠해줘" → "수평꼬리 날개 사선이 앞쪽 뿌리에서 나와서 뒤쪽 중간쯤에 끝나게" → "이걸로 가자, 어두운 버전도")**: 날개 = 사선 날개(14)와 같음, 수직 꼬리(양면, `ACO_FinMask`) = 앞전 뿌리 → 뒷전 약 45% 높이 사선 위를 B(z > 0.355(y − 3.6), 뒤 아래 쐐기만 몸색), 수평 꼬리(재서 얻음: z 약 −0.74, 앞전 뿌리 (|x| 1.2, y 5.2) · 뒷전 가운데 (|x| 2.3, y 8.4)) = 사선 바깥쪽 B. 엠블럼 · 글자 · 헐넘버 제외. 표 끝에 `wingdiagfin_` blue · red · yellow · orange · green(회색 몸) · `wingdiagfin_dark_` red · blue · yellow · orange · green(숯색 몸) 10개(번호 150~159, 전체 160). → 사용자 "어두운 버전은 좀 다르게 가자, 수평미익 도색을 빼고, 수직미익 전체를 도색한 걸로": 다크 다섯 개는 무늬 29(날개 사선 + 수직 꼬리 바깥 면 · 꼭대기 전체, 수평 꼬리는 몸색) → "수직미익 안쪽은 도색에서 빼고 검게": 꼬리 안쪽 면(가운데를 봄)은 몸색(숯색).
- **성조 꼬리 무늬 30(2026-11-25 사용자 "1만 CR · 20개 교환안으로 하고 40개 더 만들어서 200개 채우자" → 8그룹 제안 "좋아" → "선다운은 빼고 다른 걸로" → 용암 균열 · 회로 기판 · 물감 튀김 시안 "셋 다 애매" → 새 후보 중 "성조 꼬리 괜찮네" → 시안 "ㄱㄱ")**: 수직 꼬리(양면, `ACO_FinMask`) = 끝단(z > `ACO_FIN_CAP_Z`) B(헐넘버 자리) · 끝단 아래 1m · 앞쪽 절반(앞전 y ≈ 3.6 + 0.894z, 뒷전 ≈ 7.1 − 0.08z 사이 u < 0.5) 별 칸 B + 흰 별(`ACO_Star5`, 줄마다 반 칸 어긋남, 중심만 앞전 기울기를 따른다) · 나머지 가로 줄 0.2m(C · 흰 번갈아). 수평 꼬리 바깥 1m(|x| > 2.4)와 주날개 끝(|x| > 4.5)에 폭 방향 줄(0.2 · 0.24m). 몸 A. 반복 계산 없음. 표 끝에 `starstripe_` classic(회색/남색/빨강) · white · blackgold(숯색/검정/금색) · desert · navy(남색/검정/빨강) 5개(번호 160~164). 탈락 시안(셰이더에서 지움): 용암 균열(보로노이 금) · 회로 기판(격자 선 + 패드) · 물감 튀김(방울 + 흘러내림).
- **샤크마우스 무늬 31(2026-11-25 새 그룹 1번 → 기수 아래 입 · 눈 시안 → "눈은 노려보듯, 입은 턱 밑에서 안 만나게" → 참고 사진(F/A-18 상어 입) "편대등 안 가리게" → 사용자가 렌더 위에 그린 모양 → "아래쪽으로 반대편이랑 이어지게" · "입이 아래로 벌린 모양" → "아랫니가 바닥에 있으면 안 돼, 앞은 부드럽게 아래로" → "아래쪽 연결 부자연스러움 · 이빨 조각" → "눈썹 더 길고 두껍게 · 떠 있는 이빨 조각 지워" → "ㄱㄱ")**: 옆면과 턱 밑을 한 장으로 편 좌표 w(아래를 보는 면은 배 가장자리 반폭에서 가운데로 간 만큼 더 아래)에서 그린다 — 옆에서 턱 밑으로 끊기지 않는다. 쐐기 입: 입꼬리 y −5.5 z −0.55, 윗입술은 거의 수평(앞 −0.62)으로 오다 앞 끝(레이돔 이음 y −7.44 뒤)에서 반지름 0.3 둥근 모서리로 내려가 턱 밑을 가로지르고, 아랫입술은 입꼬리에서 앞 아래로 사선(앞 끝 −1.12) + 앞 40%에서 더 내려가 턱 밑에서 반대편과 V자로 만난다. 이빨은 입술을 따라 잰 길이로 칸을 나눠 입술에 수직(위 0.17 → 0.08m, 아래 0.15 → 0.07m, 턱 밑 V 꼭짓점 쪽 아랫니는 줄여 없앤다). 입술 B · 입 안 C · 흰 이빨. 눈 = 편대등(y −7.45 ~ −6.55, z 약 −0.3) 뒤쪽 위(y −6.62, z −0.13), 비스듬한 굵은 눈꺼풀 선(앞 0.36 ~ 뒤 0.52m, 두께 6cm). 표 끝에 `shark_` gray · desert · olive · navy · black 5개(입술 빨강 · 입 안 검정 공통, 번호 165~169). 시안 렌더용 도구 `Assets/_ACO_Local/Editor/ACO_PaintPreviewTool.cs`(git 밖).
- **핫로드 불꽃 무늬 32(2026-11-25 새 그룹 2번 → 첫 시안 "너무 규칙적" → 참고 이미지(핫로드 자동차 불꽃) "이런 느낌" → "혀가 중간에 두 갈래로" → "빨간 부분이 뿌리는 굵게, 끝으로 갈수록 얇게" → "노즈에 테두리 안 보이게" → "이걸로 하자")**: 기수(y < −7.7) = 끝 B → 뿌리 C 그라데이션 단색, 그 뒤 혀 7개(한쪽 — 동체 둘레 거리 lat = 중심 높이 기준 각도 × 0.45m). 혀마다 길이 2.6 ~ 4.6m · S자 중심선 + 끝 갈고리(위아래 번갈아) · 반폭 0.11 ~ 0.16m가 끝으로 가늘어지고 뿌리는 넓혀 옆 혀와 겹친다. 약 2/3는 길이 40 ~ 55%에서 두 갈래(긴 갈래는 끝까지, 짧은 갈래는 70%에서 끝). 혀 전체를 합친 모양(거리 최소)의 바깥 윤곽에만 테두리 B(뿌리 4.5cm → 끝 1cm), 안쪽은 C → C·B 60% 그라데이션. |x| < 0.75(날개 · LEX 제외). 표 끝에 `flame_` red(숯색 몸) · blue(흰 몸) · purple(회색 몸) · green(숯색 몸) · navy(남색 몸) 5개(번호 170~174).
- **카운터셰이딩 + 가짜 캐노피 무늬 33(2026-11-25 새 그룹 3번 → "프레임 위치를 생각하면 가로줄이 조금 앞으로" → "ㄱㄱ")**: 위를 보는 면 A(진한 색) · 아래를 보는 면 B(밝은 색) — 날개 · LEX · 수평 꼬리 · 뒤 동체(|x| > 0.75 또는 y > −3)는 면 방향(|n.z| > 0.35)으로, 동체 옆면은 물결 경계(중심 높이 −0.6 → −0.42 + 0.07 sin)로 나눈다. 수직 꼬리는 A. 조종석 아래 배(아래를 보는 면, y −6.4 ~ −2.9)에 가짜 캐노피 C — 물방울 타원(중심 y −4.45, 앞 1.35 · 뒤 0.85 · 반폭 0.34m), 가장자리 틀과 가로 프레임(y −4.9 — 진짜 캐노피 앞유리 아치 자리)은 A. 표 끝에 `counter_` gray · desert · navy · snow(북극) · night(다크) 5개(번호 175~179).
- **좌우 분할(할리퀸) 무늬 34(2026-11-25 새 그룹 5번 → "ㄱㄱ")**: 조종사 오른쪽(+X) A · 왼쪽(−X) B — 수직 꼬리 · 날개 · 수평 꼬리도 자기 쪽 색, 등 · 배 가운데 |x| < 0.03 띠 C. (첫 렌더에서 한쪽 꼬리가 검게 보인 것은 그늘진 면 — 꼬리 정점 378개 좌표 부호를 재서 확인, 좌우 바뀜 없음.) 표 끝에 `harlequin_` red(흰/빨강/검정 띠) · mono(흰/검정/빨강 띠) · navy(노랑/남색/흰 띠) · orange(회색/주황/검정 띠) · green(숯색/초록/흰 띠) 5개(번호 180~184).
- **물결 위장 무늬 35(2026-11-25 새 그룹 6번 → 첫 시안 가로 줄무늬(얼룩말) · 둘째 가는 사선(호랑이) · 셋째 넓은 사선 → "물결이랑은 거리가 멀다" → "ㄱㄱ")**: 넓은 띠 3색(A 36% · B 32% · C 32%, 주기 2.6) — 띠 좌표 u = 0.36x + 0.06y + 0.8 sin(0.95y + 0.3x) + 0.28 sin(2.1y + 0.5x + 1.3) + 0.2z + 노이즈(q = p / 무늬 크기). 경계가 약 6m 파장으로 크게 출렁인다(러시아 전투기 해상 위장 느낌). 표 끝에 `wave_` bluewhite(하늘 · 청 · 흰) · desert · jungle · gray · ocean(해상 청록) 5개(번호 185~189).
- **윤곽선 무늬 36(2026-11-25 새 그룹 7번 다이아몬드(아가일) 시안 → "생각보다 안 예쁘다, 동체 안쪽 따라서 선 그어 놓은 거" 참고 그림(어두운 몸 + 주황 · 노랑 선) → "등에 선 하나 더 · 가운데서 만나게 · LEX만 빼고 직선 꺾임" → "등쪽 패널선이었다, Y · V · 가운데 선 빼고 안쪽에 하나씩" → "플랩 접히는 부분 아냐? 위로" → "날개 쪽 패널선만 다 빼" → "ㄱㄱ")**: 평면 윤곽(평면 지도 · 메시에서 잼 — LEX 곡선 · 날개 앞전 (1.84, −0.25) → (6.2, 2.3) · 끝 · 뒷전 (6.2, 4.0) → (1.48, 4.42) · 엔진 옆 · 수평 꼬리 앞전 (1.96, 6.0) → (3.48, 7.7) · 끝 · 뒷전)을 24cm 안쪽으로 평행 이동해 모서리를 맞댄 꺾은선(16점, 꼬리 끝은 가운데까지)을 위 · 아래를 보는 면에 선 B(폭 7cm). 기수는 옆면 아래 차인 높이 선(−0.66 → −0.18)으로 꺾은선 시작(y −4.3)과 만난다. 수직 꼬리 = 앞전 · 윗변 18cm 안쪽. 위를 보는 면에 날개 뿌리 앞 동체 위 작은 사각형(|x| 0.7 ~ 1.12, y −1.15 ~ 0) 테두리. 날개 끝 · 수평 꼬리 끝 가장자리 C. 몸 A. 표 끝에 `trim_` orange(검정) · yellow(숯색) · gold(남색) · red(회색) · cyan(검정) 5개(번호 190~194). 탈락: 다이아몬드(아가일).
- **스타더스트 무늬 37(2026-11-25 새 그룹 8번 → 첫 시안 별이 작다 → "별 안 잘리게 — 이어지게 하거나 잘릴 만한 부분에 배치하지 말거나" → "ㄱㄱ")**: 몸 A에 오각별 B(반지름 7 ~ 30cm), 레이돔(y < −7.48) C. 별 중심은 3D 칸(1.2m, 네 겹 엇갈림, 칸마다 75%) 안쪽(별 반지름 + 0.3m 여유)에만 두고, 각 점의 법선 평면에 그린다(중심과 법선 방향 거리 0.3m 이내) — 면 방향 투영 경계 · 칸 경계에서 안 잘리고 곡면을 따라 감긴다. 각진 모서리는 피한다: 날개 · LEX · 수평 꼬리는 평면 윤곽(윤곽선 무늬와 같은 17점)에서, 수직 꼬리는 앞전 · 윗변 · 뒷전에서 별 반지름 + 10cm 안쪽에만. 표 끝에 `stardust_` gold(남색) · white(검정) · purple(보라/은) · red(빨강/흰) · cyan(청록/흰) 5개(번호 195~199) — 전체 200개 채움(사용자 "40개 더 만들어서 200개 채우자").
- **가챠 규칙 정한 것(2026-11-25 사용자 "중복은 안 나오는 걸로 하고 특정 패턴의 특정 색상은 등급 좀 높게 설정할까 생각 중인데 이건 나중에 내가 골라 줄게")**: 중복 없음 — 뽑기는 아직 안 가진 도장(숨긴 것 제외) 중에서만 나온다. 다 가지면 뽑기 불가. 등급: 일부 무늬 · 색 조합을 높은 등급으로(사용자가 나중에 고른다 — 그 전까지 등급 · 확률 · 가격 미정). 구현 메모(아직 안 함): 등급은 목록 생성 스크립트에 도장 ID별 값(기본 = 일반)으로 넣어 목록 코드 · 고르기 카드 표시에 쓴다.
- **가챠 규칙 바뀜(2026-11-25 사용자 "가챠는 별도로 — 보급 상자 같은 데서 나오는 걸로" · "결과는 공유됐으면" · "최근 획득 목록까지는 필요 없고 연출이랑 뭐가 나오는지 정도만" → 비용 계산 → "1만 CR · 20개 교환안으로")**: 위 "중복 없음"을 대신한다. 뽑기는 도장 탭이 아니라 격납고의 보급 상자에서. 연출과 결과(누가 무엇을)는 글로벌 — 모두가 상자가 열리고 무엇이 나왔는지 본다(최근 획득 목록 없음). 중복 나옴, 1회 10,000 CR, 중복 20개 = 원하는 도장 하나와 교환(마일리지). 등급 · 확률은 여전히 사용자가 나중에 고른다. 아직 구현 안 함.
- **보급 상자 모델(2026-11-25 사용자 "상자 모델부터 해보자" → 나무 · 강철 군용 상자 1차 시안 → "뭔가 구형 아니야? 대형 펠리컨 케이스 같은 거 생각했는데" → 플라스틱 운반 케이스로 다시 → "괜찮네 이거면 됐어")**: `Tools/aco_supply_crate_model.py`(Blender) → `Models/SupplyCrate/ACO_SupplyCrate.fbx` + `_Albedo.png`(2048, 아틀라스 4m). 성형 플라스틱 검정 케이스 1.54 × 0.99m, 높이 0.75m(몸통 0.48 + 뚜껑 0.26), 삼각형 약 1,700. 둥근 모서리 · 몸통 · 뚜껑 경계 테두리 · 몸통 가로 줄 · 뚜껑 위 돋움판, 걸쇠 홈 칸막이, 양끝 접이 손잡이, 뒤 바퀴 2 · 앞 발 2, 앞 압력 밸브, 뒤 긴 경첩. 안: 몸통 큐브 폼(윗면 z 0.36), 뚜껑 계란판 폼. 표기는 텍스처에 직접(흰 스텐실 ACO SUPPLY · 노란 식별 스티커 · THIS SIDE UP) — 실제 상표 없음. 따로 움직이는 물체: Lid(원점 = 경첩 축, 열기 X -100°) · LatchF1/F2(앞, X +150°) · LatchL(Y -150°) · LatchR(Y +150°) · Lamp(몸통 앞 테두리 가운데 흰 창 — 등급 색으로 빛낼 자리). 블렌더 앞 = -Y. 원경용 투하 상자(`aco_airdrop_model.py`)와는 별개.
- **도장 가챠 구현(2026-11-26 설계 · 예외 표 → 사용자 "데칼 스튜디오 옆이 좋겠어. 8초 정도면 적당" → "좋아")**: 격납고 보급 상자 `ACO_SupplyCrate`(수동 동기화, 프리팹 `Prefabs/ACO_SupplyCrate` — 빌더 `ACO_HUDBuilder.SupplyCrate.cs`). 데칼 스튜디오 왼쪽(보는 사람 기준) 2.8m에 스튜디오와 같은 방향으로 놓는다(Setup Check [고치기] = `ACO_SupplyCrateInstaller.Place` — 옮겨 둔 뒤엔 다시 놓지 않는다). 같은 케이스를 쌓은 더미 앞면에 단말 화면(사용자 "옆에 콘솔 두지 말고 … 상자 여러 개 쌓아 두고 그 앞에 패널을 붙이는 것처럼" — 프리팹은 상자 오른쪽 2단, 씬에서는 사용자가 상자 뒤로 8개를 엇갈려 쌓았다(복사본은 씬 추가 오브젝트). 뚜껑이 뒤 경첩으로 약 1m 반경을 쓸고 지나가서 더미 전체(Terminal)를 상자 기준 뒤 1.53m로 — 화면은 상자 중심 뒤 1.0m, 연출 중엔 열린 뚜껑에 가린다. 충돌체는 케이스마다(프리팹 판 4 · 씬 복사본은 ACO_HUDBuilder.AddCaseCollider). 가격 · 내 크레딧 · 보유 · 마일리지 · 상태 · [뽑기] · [장착] · 내 결과).
  - 뽑기(`ACO_PlayerProgress.DrawPaint`): 내 화면에서 10,000 CR을 빼고 숨기지 않은 도장 중 등급 가중치(`TierWeights` — 등급은 목록 생성기 `TIER`, 정하기 전엔 전부 0 = 균등 1/200)로 하나. 새 도장이면 보유 비트, 중복이면 마일리지 +1(`aco_paint_miles` int) — 연출 전에 저장. 다 가지면 뽑기 막음(DRAW_ALL_OWNED).
  - 동기화: 회차 · 도장 번호 · 중복 · 뽑은 사람 playerId · 서버 시작 시각(ms)만(2026-11-26 사용자 "뭐 얻었는지 그리고 중복 여부 정도만 공유, 뽑은 사람 이름은 냅두자" — 등급은 각 화면이 도장 번호로 목록에서 찾고, 마일리지는 뽑은 사람 화면에서만 자기 저장값으로 "중복 — 마일리지 +1 (보유 n)", 다른 사람은 "중복"). 모든 화면이 시작 시각 기준으로 같은 8초 연출 — 걸쇠 4개 차례로(0 ~ 0.6초) → 압력 해제 소리(0.55) → 뚜껑 −100°(0.75 ~ 1.55) → 상태등 · 안쪽 점광원 등급 색(1.2 ~) → 미니 기체 1/14가 폼 아래에서 돌며 떠오름(1.6 ~ 2.9) → 결과음 · 이름표(2.7 ~ 6.6, 상자 위 2m, 보는 사람 쪽으로 돈다: 이름 · 등급 색 무늬 · 색 이름 · NEW! 또는 중복 마일리지 n/20) → 가라앉음 · 뚜껑 닫힘 · 걸쇠 역순(6.2 ~ 7.7). 연출 중엔 모두의 [뽑기]가 꺼진다. 연출 중 들어온 사람은 남은 부분만(지난 소리 0.3초 넘으면 건너뜀), 끝난 연출은 다시 틀지 않는다. 거의 같은 순간 두 명이 누르면 둘 다 결제 · 저장되고 연출은 나중 쪽(다른 사람은 단말에 자기 결과).
  - 미니 기체: `ACO_SupplyCrateInstaller.InstallModel` — E형(바퀴 올림 · 캐노피 닫힘)의 스킨 메시를 정지 메시로 구워(몸통 · 캐노피는 도장 마스크라 도장 칸이 칠해진다) `GachaModel/Aircraft`(0.048배 — 약 0.88m: 돌 때 기수가 열린 뚜껑 · 상자 벽 안쪽, 떠오르기 시작 ~ 가라앉을 때까지만 보임)에. 케이스 곡면(둥근 모서리 · 원통)은 셰이드 스무스(이웃 면 40° 미만만 — 테두리 · 모따기는 날카롭게). 단말 화면은 줄마다 아이콘(상자 · 크레딧 · 도장 · 마일리지 `aco_icon_crate · mileage` 새로) + 마일리지 막대. 메시는 `_ACO_Local/PaintMasks/Gacha_*`(유료 모델 파생 — git 제외, .meta userData gacha=판). 무늬 · 색은 실기체와 같은 MaterialPropertyBlock.
  - 교환: 데칼 스튜디오 [도장] 탭 — 못 가진 카드를 고르고 마일리지 20 이상이면 장착 버튼이 "교환 (마일리지 20)", 두 번 눌러 확인(4초 안) → `ExchangePaint`. 전체 보유 줄에 마일리지 n/20.
  - 룰렛(2026-11-26 사용자 "여러 개 랜덤으로 바뀌면서 올라오다 결정되는 연출은 어때?" → 설계 → "좋아 시작해"): 미니 기체가 떠오르기 시작하는 1.6초부터 도장이 0.03초 간격으로 바뀌고(사용자 "처음 룰렛 속도가 더 빨랐으면") 바뀔 때마다 1.22배씩 느려져(약 14번) 3.5초에 결과에서 멈춘다 — 그때 결과음 · 상태등 · 안쪽 빛이 흰색에서 등급 색으로 번쩍 · 이름표(3.5 ~ 6.6초). 순서는 회차 · 시작 시각으로 섞어(작은 곱셈 합동 난수 × 171 mod 30269 — Udon은 64비트 나머지를 못 쓴다) 모든 화면이 같다(동기화 값 추가 없음, 중간에 들어와도 같은 장면). 후보 = 숨기지 않은 도장(바로 앞 · 결과와 같은 것은 건너뜀), 2개 미만이면 룰렛 없이 결과.
  - 소리: ElevenLabs 효과음 `Audio/SFX/ACO_Crate_Latch · Unseal · LidOpen · LidClose · Tick · Reveal0~3`(등급별 결과음 — git 제외). 음량은 소리마다(사용자 "열릴 때 소리가 너무 크다" → "걸쇠 클릭이 4개인 게 문제, 하나면 되지 않나"): 걸쇠 0.45(열 때 · 마지막이 닫힐 때 한 번씩만) · 봉인 해제 0.3(예전 치익 Hiss는 "너무 크고 거슬려" → 짧은 퐁 Unseal, 판 6) · 뚜껑 0.4 · 결과 0.7 · 틱 0.25, 들리는 거리 20m(프리팹 판 5). 상태등 = 몸통 앞 테두리 흰 창(머티리얼 `Generated/ACO_SupplyCrate_Lamp` 발광, 색은 MPB).
  - 디버그 패널: PAINT MILEAGE +20(판 6). 번역 키 `gacha.*` · `paint.miles` · `paint.equip.exchange` · `paint.msg.exchange.confirm` · `paint.msg.exchanged`. 등급 이름(레어 · 에픽 · 레전드)은 자리만 — 등급 · 확률은 사용자가 고른다.
- **도장 고르기 화면(2026-11-25 사용자 "도장 고르기 화면을 만들자" → 목업 4번 · 셰이더 평면도 · 5열 · 스크롤 · 선택한 도장 칸 → "좋다 이렇게 가자")**: 데칼 스튜디오에 세 번째 탭 [도장](제목 "기체 꾸미기" — `decal.title`). 도장 탭에서는 URL 칸 · LOAD · 이미지 창 · 안내 글자(DecalOnlyObjects)를 숨기고 데칼 건은 아무것도 안 한다. `ACO_PaintPicker`(로컬, 동기화 없음): 왼쪽 = 무늬 그룹 줄(색이 5개 넘으면 다음 줄 — 그룹 이름은 첫 줄에만, 보유 n / m) 5열 카드 스크롤(끌기 · 스크롤바 · ▲▼ 한 줄씩) — 카드는 줄 5개 × 5칸만 두고 스크롤 위치에 맞춰 다시 쓴다(가상 목록, 도장이 늘어도 오브젝트 그대로). 카드 그림 = 셰이더 `ACO/PaintCard`가 기체 평면도(왼쪽 위에서 · 오른쪽 아래에서)를 실기체와 같은 무늬 계산(`Shaders/ACO_PaintPatterns.cginc` — 실기체 셰이더와 같이 쓴다)으로 칠한다. 카드 전부 머티리얼 하나(`Generated/ACO_PaintCard`) — 도장 번호 · 잠김은 RawImage.uvRect(x = 번호 × 2, y = 잠김 × 2), 무늬 · 색은 값 표(`Generated/ACO_PaintParams` — 목록에서 만든다), 평면도 지도(위치 RGBAHalf · 법선 RGBA32, 384 × 240, 약 1.1MB — `_ACO_Local/PaintMasks`, 유료 모델 파생 git 제외). 오른쪽 = 선택한 도장 칸(큰 평면도 · 무늬 이름 · 색 이름 · 색 견본 3 · 상태(장착 중 / 보유 / 잠김) · [장착](잠김이면 막힘) · [원래 도장으로] · 장착 중: 이름). 아래 = 전체 보유 · 안내 · ▼▲. 카드를 누르면 격납고 샘플 기체에 미리 칠한다(못 가진 것도 — 내 화면만). 샘플 기체는 도장 탭에서는 고른 도장, 다른 탭에서는 장착한 도장. 숨긴 도장은 목록에 없다. 이름은 번역 표 `paint.g.<그룹>` · `paint.c.<색>`(ID 마지막 "_" 앞 · 뒤 — 생성 스크립트가 그룹 · 색 키를 목록 코드에 넣는다). 설치 도구가 샘플 기체(씬 SampleRoot)의 몸통 · 캐노피에도 마스크 메시를 넣고, 지도 · 값 표 · 카드 머티리얼을 만든다(Setup Check — 목록을 바꾸면 값 표가 낡았다고 알린다, 메뉴 Rebuild Paint Card Table). 샘플 렌더러 · 목록 · 진행도 · 효과음 연결은 Bake. 데칼 스튜디오 프리팹 판 9.
- **도장 고르기 다듬기(2026-11-26 사용자 "커스터마이징 탭 위치를 도장이랑 마킹이랑 바꿔주고, 소유한 도장만 보여주는 필터, 미소유 도장은 좀 어둡게" → 설계 → "좋아")**: 탭 자리 [데칼] [라운델] [표시] [도장](탭 번호는 그대로, 버튼 자리만 — 데칼 스튜디오 판 15). [도장] 탭 아래 줄 ▼▲ 왼쪽에 [보유만] 토글(`ACO_PaintPicker.ToggleOwnedOnly` — 로컬, 저장 안 함, 켜지면 버튼 하늘색): 가진 도장만 목록에, 하나도 없는 그룹은 줄째 빠지고 그룹 옆 "보유 n / 전체"는 그룹 전체 수. 켜고 끌 때 선택(없으면 장착) 도장 줄로 스크롤, 필터 중 보유가 바뀌면(가챠 · 교환) 바로 다시 만든다, 하나도 없으면 "격납고 보급 상자에서" 안내, 마일리지 20 이상이면 "교환은 필터를 끄고" 안내. 미보유 카드: 카드 셰이더가 채도 60% 빼고 밝기 약 25%(예전 45%), 테두리 FrameLocked(어두운 회녹). 아래 줄 전체 보유 수는 필터와 상관없이 전체 기준.
- **가챠 단말 최근 이름 · 장착 미리보기(2026-11-26 사용자 "가챠 장착 바로 위에 최근 뽑은 스킨 명칭, 장착 누르면 미리보기도 그걸로")**: 단말 상태 줄을 [뽑기] 위로 좁히고 [장착] 바로 위에 `LastDraw`("최근: 무늬 · 색" — 내가 마지막으로 뽑은 도장, 로컬), 아래 결과 줄은 NEW!/중복 마일리지만(보급 상자 판 7). 단말 [장착] → `ACO_PaintPicker.ShowScheme`(Bake가 상자에 잇는다): 데칼 스튜디오 선택 칸 · 샘플 기체가 그 도장으로, [도장] 탭이 열려 있으면 그 줄로 스크롤(보유만 필터 중이면 목록부터 다시).
- **가챠 등급 정하기(2026-11-26 — 아래 "가챠 등급 · 가격 확정"으로 넣음)**: 만렙 약 321만 CR(강화 기본값) · 공개 10일에 만렙 다수 → 1회 가격 올리기 검토(추천 30,000). 등급별 교환 마일리지 — 사용자 "80은 가혹, 10 · 20 · 30 · 40이 좋지 않을까, 등급은 3개 정도" → 비교: 4등급 10/20/30/40(전부 평균 557회) · 3등급 10/20/30(483회) · 3등급 10/20/40(496회, 추천). 사용자가 레전드를 고르는 중 — 확정: 50 · 80 · 125 · 126 · 130 · 135 · 150 · 158 · 192(번호 = 목록 순서, 미리보기 `Screenshots/PaintSchemes/unity/numbered/`). 125(예전 tailtwo_navy)는 "검정으로 바꿔줘" → 꼬리 아래쪽 색 NAVY → BLACK, 이어서 "ID도 바꿔줘" → `tailtwo_black`(번호 125 그대로 — 보유 비트는 그대로, 예전 ID로 장착해 둔 사람은 원래 도장으로. 가챠 공개 전이라 사실상 없음. 잠금 파일도 같이 고침). 생성기 COLOR_NAME(화면 색 이름 바꾸기)은 남겨 둠(지금은 비어 있음). 레어 후보 9그룹(다즐 · 호랑이 · 전체 체크 · 에이스 · 야간 띠 · 번개 · 그라데이션 · 좌우 분할 · 윤곽선)은 레전드 확정 뒤 다시 맞춘다.
- **가챠 등급 · 가격 확정(2026-11-26 사용자 레전드 · 레어 번호 고름 → "40개로 하고 2만 CR이면 어때?" → "좋아 시작해")**: 위의 "1회 10,000 CR · 중복 20 = 아무 도장"을 대신한다. 등급 3개 — 레전드 15(50 · 80 · 125 · 126 · 130 · 132 · 135 · 144 · 149 · 150 · 158 · 160 · 169 · 191 · 192), 레어 50(15~24 · 45~49 · 81~84 · 90~94 · 100~104 · 136~143 · 145~148 · 165~168 · 175~179), 일반 135(나머지) — 생성기 `TIER_LEGEND` · `TIER_RARE`(번호 = 표 순서). 뽑기: 등급을 먼저 고르고(`ACO_SupplyCrate.TierChance` 75 · 20 · 5% — 도장이 없는 등급은 빼고 나눈다) 그 등급 안에서 균등. 1회 20,000 CR(`Price`). 마일리지는 하나로 쌓이고 교환 값은 등급별(`ACO_PlayerProgress.PaintExchangeCosts` 10 · 20 · 40 — 이미 쌓인 마일리지는 그대로). 단말: 마일리지 줄 "마일리지 n", 막대 40칸 + 10 · 20 눈금, 안내 "교환: 일반 10 · 레어 20 · 레전드 40", 중복 결과 "마일리지 +1 (보유 n)". 결과 이름표 · 빛 · 결과음 등급 3개(하늘 · 보라 · 금, Reveal0 · 1 · 3 — 보급 상자 판 8). 도장 탭: 카드 왼쪽 위 등급 점(레어 보라 · 레전드 금), 선택 칸 색 이름 옆에 등급 이름, 잠긴 도장 버튼 "잠김 — 마일리지 n / 값" · 모자라지 않으면 "교환 (마일리지 값)"(데칼 스튜디오 판 17). 예상(마일리지를 모았다 쓰면): 전부 평균 약 505회(약 1,010만 CR) · 레전드 1개 약 111회(약 220만) · 레어 약 80회 · 일반 약 55회.
- **중복 마일리지 등급별(2026-11-26 사용자 "일반 중복 1 · 레어 2 · 레전드 3이면 기댓값은?" → 전부 510 → 475회(−7%), 레전드 1개 112 → 104회 → "좋아")**: `ACO_PlayerProgress.PaintDupMiles` 1 · 2 · 3 — 비싼 등급 중복의 아쉬움을 줄인다. 이름표: 뽑은 사람 "중복 — 마일리지 +n (보유 m)", 다른 사람 "중복 — 마일리지 +n"(n은 등급으로 각 화면이 계산 — 동기화 그대로). 단말 안내 "중복 마일리지 일반 +1 · 레어 +2 · 레전드 +3 — 교환 일반 10 · 레어 20 · 레전드 40".
- **입력 칸 키보드 이동 끔(2026-11-26 사용자 "데스크톱에서 격납고에 가지도 않았는데 헐넘버에 wasdwds가 들어간다")**: 원인 — Unity UI 입력 칸 Navigation이 Automatic이라 입력을 마친 칸이 선택된 채 남고, 걷는 키(WASD = UI 이동)로 옆 입력 칸(TAC 네임 패널 콜사인 아래 헐넘버)이 선택되며 켜져 그다음 키가 글자로 들어갔다. ACO 입력 칸 5개(TAC 네임 콜사인 · 헐넘버, 데칼 스튜디오 URL · [표시] 콜사인 · 헐넘버) Navigation None(TAC 네임 판 3 · 데칼 스튜디오 판 16). 새 입력 칸도 만들 때 None으로.
- **도장 적용 1단계 구현(2026-11-25 사용자 "다음은 뭘 할까? 가챠용 상자 디자인?" → 도장 적용부터 추천 → 설계 "프리플라이트에서만 다른 유저가 탈 때까지 유지로 가자" → "ㄱㄱ")**: 데칼과 같은 흐름 — 조종석에 앉으면(ACO_VehicleUpgrades) 내 장착 도장 번호(2바이트) + 칠한 사람 ID를 기체마다의 `ACO_VehiclePaint`(수동 동기화, E 프리팹 자식 ACO_Paint)가 보낸다. 모든 화면: 몸통 · 캐노피 틀(E · F 4개 렌더러)의 기체 머티리얼 칸만 도장 머티리얼(`Generated/ACO_Paint_E · F` — 셰이더 `Shaders/ACO_AircraftPaint`)로 바꾸고 무늬 · 색은 MaterialPropertyBlock. 도장이 없으면 원래 머티리얼(모습 그대로). 보이는 조건 = 목록에 있는 번호 + 칠한 사람이 인스턴스에 있음 + (조종석에 사람 또는 프리플라이트). 미션 모드는 내리면(격추 포함) 지우고, 프리플라이트는 내려도 · 격추 · 리스폰돼도 남기며 다른 사람이 타면 그 사람 것. 프리플라이트가 꺼지면 빈 기체는 안 보이고 오너가 지운다(칠한 값이 있을 때만 1초마다 확인). 칠한 사람이 나가면 각 화면이 원래 도장으로(네트워크 없음). 무늬 좌표는 마스크 메시에 굽는다(UV2 = 기체 좌표, COLOR.r = 칠함, COLOR.gba = 법선) — 캐노피 · 조종면이 움직여도 무늬가 표면에 붙는다. 설치 `ACO_PaintInstaller`(ACO → Airframe Variant → Install Paint In E Prefab, Setup Check [고치기]) — 마스크는 git 제외 폴더 `Assets/_ACO_Local/PaintMasks`(유료 모델 파생), .meta에 원래 메시 · 판 번호. 기체 형식 설치를 다시 하면 도장도 다시 굽는다. 저장: `aco_paint_own_` + 도장 ID(보유 bool), `aco_paint_eq`(장착 ID string) — 도장 ID · 번호는 `Tools/aco_paint_schemes100.py`가 만드는 `ACO_PaintCatalog`(값은 코드에만, 표 끝에 더하기만, 빼려면 HIDDEN). 목록은 Bake가 진행도 오브젝트에 단다(동기화 없음 — 진행도와 같게). 이번 단계는 디버그 패널(도장 < > · UNLOCK ALL PAINTS)로만 고른다 — 고르기 화면 · 가챠는 다음 단계. 시험 렌더 `Screenshots/PaintSchemes/ingame/`.
- **dazzle_wide 되살림(2026-11-24)**: "데즐은 좀 더 촘촘하게" 때 시안을 고치며 처음 다즐(넓은 띠 — 큰 각진 덩어리, 흰색 · 청회색 · 검정)을 덮어썼다. 사용자가 처음 그림을 보고 "이건 왜 빠졌어?" → "둘다하자": `dazzle_wide`(보로노이 0.22, 띠 간격 계수 1.6~3.8, 청회색 문턱 0.62)로 따로 되살려 **16종**. 시험 셰이더 모드 15. 줄 세우기 카메라는 줄 수에 맞춰 멀어진다(16종 = 4줄). 앞으로 마음에 든 시안을 고칠 땐 덮어쓰지 않고 변형을 더한다.
  | 이름 | 내용 |
  |---|---|
  | original | 비교용 기본 회색 |
  | desert | 모래 · 황토 · 갈색 3색 얼룩(노이즈) |
  | arctic | 흰색 · 연회색 · 청회색 각진 조각(보로노이) |
  | night | 검정 기체 + 날개 끝 · 꼬리 끝 빨간 띠 |
  | digital | 해군 계열 픽셀 위장(좌표 스냅 노이즈) |
  | ace | 진홍 기체 · 검은 기수 · 꼬리 끝 + 금색 줄 |
  | twotone | 위 짙은 회색 · 아래 밝은 회색(카운터셰이딩 — 면 방향) |
  | tiger | 꼬리 · 날개 끝만 주황 호랑이 줄무늬 |
  | checker | 부대 체크 — 꼬리 윗부분 · 기수에만 검정/노랑 체크, 몸통 기본 회색, 기수 끝 검정 (사용자 요청 추가) |
  | checker_full | 기체 전체 큰 빨강/흰색 체크(3D 칸 홀짝 — 어느 면에서도 이어짐) |
  | dazzle | 다즐 위장 — 큰 조각(보로노이)마다 방향이 다른 촘촘한 흑백 줄무늬(간격 약 0.45 ~ 0.8m — 사용자 "좀 더 촘촘하게"), 일부 조각 청회색 |
  | checker_black | 기체 전체 큰 검정/흰색 체크 |
  | wing_red | 한쪽(왼쪽 · −X — +X는 조종사 오른쪽) 주날개만 빨강 |
  | wing_red_r | wing_red 반대쪽(오른쪽 · −X) 주날개만 빨강 |
  | wing_blue | 양쪽 주날개 바깥쪽을 사선으로 잘라 파랗게 — 뒷전 가운데(|X| 4.2)에서 날개 뿌리 앞전(|X| 2.2)으로 가는 선의 날개 끝 쪽(사용자 스케치, 좌우 대칭), 짙은 파랑(사용자 "좀 더 짙은 파란색") |
  - 부분 도색 영역(오브젝트 좌표, m): 꼬리 Z > 0.85 · Y > 3 · |X| > 0.55, 기수 Y < −7.2, 날개 끝 |X| > 4.9(기수 = −Y, 날개폭 ±6.26, 길이 −9.2 ~ 9.0).
- **미리보기**: 프로젝트 루트 `Screenshots/PaintSchemes/`(시안별 front · top · rear + `sheet_*.png` 모음 + `lineup_front/top.png` — 전부 한 장면에 5대씩 3줄로 세우고 기수 앞 바닥에 이름(`-- lineup`), git 무시). 유료 모델(Pit-bool) 텍스처 기반이라 올리지 않는다 — 스크립트만 커밋.
- **용량 · 방식(2026-11-24 사용자 "텍스쳐 용량 크겠지?")**: 도장마다 4096² 바탕색을 구우면 BC1 약 11MB × 15 = 약 160MB(그래픽 메모리 — 월드에 넣은 텍스처는 쓰지 않아도 올라간다), E/F 따로면 2배. → **셰이더 방식(추천)**: 원래 텍스처의 밝기 위에 무늬 · 색을 셰이더가 계산(기체 좌표 기준) — 도장마다 색 몇 개 · 숫자만, E/F 공용. 손그림 도장만 작은 마스크 텍스처로 더한다.
- **셰이더 시험(2026-11-24 "1 추천 방식으로 한번 뽑아봐")**: `Assets/_PaintPreview/ACO_PaintPreview.shader`(git 무시 — 시험용, Standard 표면 셰이더 + 원래 FA-18E 텍스처 슬롯, `_Mode` 0~14 · 색 A~C, `_PaintW2L` = Main.E worldToLocal — 스킨 메시라 오브젝트 좌표 대신 스크립트가 넣는 행렬). Unity에서 임시 기체(저장 안 함)에 입혀 15종을 게임 조명으로 찍음 → `Screenshots/PaintSchemes/unity/`(시안별 front · top + `sheet_unity_front.png`). Blender 시안과 같은 무늬가 나왔다(노이즈 함수는 근사). 게임에 넣으려면: 동기화 · 장착 저장 · 형식별 재질 교체.
  - **① 움직이는 기체 좌표(2026-11-24 완료 — 시험 셰이더)**: 스킨 메시는 오브젝트 좌표가 기준 뼈(F-18) 좌표라, 고정 행렬 `_PaintO2M` = Main.E.worldToLocal × rootBone.localToWorld(F/A-18E = 축 바꿈 (−X, Z, Y), 위치 0)으로 기체 좌표를 얻는다(`_PaintSpace` 1). **매 프레임 스크립트 갱신 없음** — 기체 형식마다 재질 값 하나. 편집 중 자세를 옮기고 돌려도, 플레이 중 실제 비행(GPU 스키닝 · 1,200m · 180m/s · 경사)에서도 무늬가 기체에 붙어 있었다(`Screenshots/PaintSchemes/unity/space_test_A/B.png`, `flight_dazzle_*.png`). 움직이는 부품(플랩 · 착륙장치 문)은 뼈를 따라 움직여 무늬가 살짝 미끄러질 수 있다(Blender 시안과 같음).
- **다른 기체에 쓰기(2026-11-24 사용자 결정 "추천대로 하지. 지금은 적용하지 말고 기억만") — 아직 구현 안 함**:
  - 모양과 무관한 도장(위장 · 체크 · 다즐 · 2톤 · 단색)은 그 기체의 고정 행렬만 넣으면 그대로 된다. 크기가 많이 다르면 무늬 크기 배율 값 하나.
  - 영역 도장(야간 띠 · 에이스 · 타이거 · 부대 체크 · 날개 빨강 · 파란 날개)은 지금 F/A-18 숫자가 셰이더에 박혀 있다 → **기체 형식마다 영역 마스크 텍스처 한 장(512², 약 0.3MB — 날개 좌/우 · 꼬리 · 기수를 채널 · 색으로)** 으로 바꾼다(추천안 채택). 형식당 한 번 칠하면 모든 영역 도장이 맞는다.
  - 새 기체 기본 텍스처는 회색 계열이어야 한다 — 색이 강한 시판 텍스처면 패널 선만 뽑은 흑백 세부 텍스처를 따로.
  - 여러 기체(6-364) 형식 프로필에 **도장 행렬 · 무늬 크기 배율 · 영역 마스크** 셋을 넣는다 — 가챠 도장 하나가 어느 기체에든 맞춰 칠해진다.
- **게임에 넣을 때 할 일**: 고른 시안을 4096² 텍스처로 굽기(Blender bake — 같은 노드를 Emit로) → 재질 · 형식별 적용(E/F 텍스처가 다르다 — F는 `material/F`) → 데칼 · 라운델 · 헐 넘버와 겹침 확인 → 소유 · 장착 저장(PlayerData 고정 ID) · 다른 화면 표시 동기화 → 가챠 설계. 구운 텍스처는 월드에는 넣고 git에는 올리지 않는다(FTex처럼 생성 도구로 다시 만든다).

- **6-367 보급 상자 단말 v9 · 도장 카드 자물쇠(2026-11-26 사용자 "locked 대신 자물쇠 아이콘", "가챠 패널 디자인 개선" → 설계 → "패널디자인으로 돌아가자")**: 단말(900 × 640, 불투명 바탕 — 예전엔 뒤 케이스 글씨가 비쳤다)을 위에서부터 머리(아이콘 · 제목) → 내 크레딧 크게(사용자 "퍼센트 표기는 빼고 보유금액을 크게" — 확률 칩은 뺐다, 판 10) → 보유 n/200 + 막대 + 등급별 보유(레전드 n/15 · 레어 n/50 · 일반 n/135) → 마일리지 + 40칸 막대 + 눈금 글자("10 일반" · "20 레어" · 끝 "40 레전드") → 최근 결과 카드(왼쪽 등급 색 띠 · "최근 뽑기" · 도장 이름 · 새 도장/중복 · 카드 안 [장착]) → 상태 줄 → [뽑기] 버튼(오른쪽에 가격)으로. 뽑은 결과를 숨기는 동안(룰렛 전)은 등급별 보유도 뽑기 전 값. 새 번역 `gacha.lastdraw`. 프리팹 판 9. [도장] 탭 카드: 가지지 않은 도장은 "LOCKED" 글자 대신 오른쪽 위 자물쇠(격납고 무장 목록과 같은 아이콘) — 지금 마일리지로 교환할 수 있으면 금색, 아니면 회색. 데칼 스튜디오 판 19. 판 20: 탭 안내(예: "카드를 누르면 샘플 기체에 미리 보입니다")가 탭 줄 오른쪽 380 폭에서 잘려, 판을 위로 50 키우고 제목과 탭 사이 한 줄(1500 폭)로 옮겼다(사용자 "위로 조금 키우고 그 사이에"). 아래 자리는 그대로. 판 21: 사용자 "탭이랑 페이지 사이에 — 각 페이지 설명이니까" → 탭 줄(과 기체 E/F 버튼)을 제목 바로 아래로 올리고 안내를 탭과 페이지 사이 한 줄로.

- **6-367 인게임에서 별 띠가 안 보임 · 가챠 NEW/중복 뒤바뀜(2026-11-26 사용자 디버깅 요청)**: (1) 원인 = Player Settings의 Optimize Mesh Data(StripUnusedMeshComponents). 기체 렌더러의 기본 머티리얼은 Standard이고 도장 머티리얼은 실행 중에 바꿔 끼우므로, 빌드가 마스크 메시의 정점 색(R 마스크 · GBA 기체 좌표 법선)을 "안 쓰는 값"으로 지운다(기체 좌표 UV2는 Standard도 선언해 남는다). 법선이 한 방향이 되어 옆면 · 위아래 판정을 쓰는 무늬(별 띠 · 쉐브론 띠의 띠, 투톤 등)가 사라지거나 단색이 되고, 위치만 쓰는 무늬와 캐노피 둘레 칠은 남는다. 에디터 · ClientSim에선 재현되지 않는다. 도장란 카드는 위치 · 법선을 텍스처에서 읽어 멀쩡했고, 격납고 미리보기 기체는 같은 메시라 같이 깨졌다. 해결(사용자 "기체에만 적용하면 되지 않나?" → 프로젝트 전체를 끄지 않고): 설정은 켜 둔 채, 도장 설치가 도장 메시마다 도장 머티리얼을 단 MeshRenderer 하나씩을 지킴이 `ACO_PaintMeshKeep`(E형 프리팹 ACO_Paint 아래 메시 20개 · 격납고 샘플 기체 아래 14개, 크기 0.001)으로 둔다 — 빌드는 그 메시를 쓰는 렌더러의 셰이더를 보고 데이터를 남긴다. 게임이 시작되면 `ACO_VehiclePaint.MeshKeep` · `ACO_PaintPicker.SampleMeshKeep`(Bake가 잇는다)이 꺼서 화면 · 비용이 없다. 도장 설치의 부품 찾기 · Bake의 샘플 연결 · 데칼 샘플 콜라이더 검사는 지킴이를 뺀다. Setup Check: 설정이 켜져 있는데 지킴이가 메시를 다 덮지 못하면 오류([고치기] = 도장 설치 + Bake). 기본 머티리얼을 도장 머티리얼로 바꾸는 안은 기체 몸통 머티리얼을 찾는 도구 다섯 개(형식 설치 · F 빌더 · Bake 샘플 연결 · 보급 상자 모델 · 도장 설치)가 깨져 버렸다. (같은 날 사용자 요청) 가챠 레전드를 50 wingL_red 대신 55 wingR_red로, 파랑 BLUE · SKY를 채도 낮은 군청 하나로(처음 (0.25, 0.32, 0.52) → "너무 연해, 중간 정도" → (0.15, 0.22, 0.47) — 참고 사진 날개 색 — 불꽃 파랑은 그대로, 27개). (2) 보급 상자 [뽑기]가 동기화 칸 _dup에 이번 판정 대신 지난 뽑기 값(_myLastDup — 결과 숨기기 뒤로 룰렛이 멈출 때 갱신)을 보내, 배너(모두의 화면)의 NEW/중복이 한 번씩 밀렸다. 이번 판정(_pendDup)을 보낸다. 단말 카드 · 저장 · [장착]은 원래 맞았다.

## 데칼·라운델

### 6-54. 데칼(엠블럼) — URL 이미지 + 격납고 샘플 기체에 배치

- **이미지 = URL만**(VRChat 이미지 로딩 `VRCImageDownloader`): 스튜디오 URL 입력 칸(`VRCUrlInputField` — VRChat 키보드)에 붙여 넣고 LOAD. VRChat 제약: 스크립트가 문자열로 URL을 만들 수 없어 **URL은 저장 불가 — 접속마다 다시 넣는다**(바뀜 6-153: Player Object 저장소에 저장). 허용 호스트(Imgur·GitHub 등) 밖은 보는 사람이 "신뢰하지 않는 URL 허용"을 켜야 보인다. PNG·JPG, 최대 2048. 월드 전체 5초에 1장 — 스튜디오 하나가 **모든 데칼의 받기를 맡는다**(캐시 16칸 — 같은 URL은 한 번, 대기열을 `DownloadGap` 5.5초 간격으로). 실패하면 그 데칼은 끈다(스튜디오에 이유 표시).
- **이미지 2개**: LOAD는 지금 고른 데칼의 이미지를 바꾼다. 이미지를 넣지 않은 데칼은 다른 데칼의 이미지를 쓰고, MIRROR는 이미지도 복사한다. 실기체는 URL 두 개를 동기화한다(`_url`, `_url1`).
- **데칼 셰이더**(`ACO/Decal`, Unity 프로젝터 — 기체 UV와 상관없이 표면에 비춘다): 직교 정사각 틀 6m(데칼 최대 크기), 깊이 0.6m. 크기·좌우 뒤집기·켜기는 **머티리얼 값**(`_Size`·`_Flip`·`_Visible`)이라 Udon은 프로젝터 컴포넌트를 건드리지 않고 위치와 머티리얼만 바꾼다(프로젝터마다 머티리얼이 따로 — `Generated/Decals`). 프로젝터를 마주 보는 면만·비스듬할수록 흐리게(비추는 방향 = `unity_ProjectorClip` 첫 줄(깊이 축)과 노멀로 판정 — 처음엔 투영 행렬 z 부호로 판정해 부호가 어긋나면 모든 면이 버려져 데칼이 통째로 안 보였다), 깊이 끝에서 흐리게 → 날개 반대쪽·갑판엔 안 묻는다. 비추지 않는 레이어: 물·UI·PlayerLocal·UiMenu·MirrorReflection·InternalUI·FX. 비용: 비추는 범위의 기체 메시를 한 번 더 그린다(데칼 하나 = 기체 한 번).
- **배치(격납고 샘플 기체)**: 프리팹 `ACO_DecalStudio`(패널 + 데칼 건 + 미리보기 프로젝터 2개). 씬에서 `SampleRoot`(샘플 기체 기준점 — **실기체 SaccEntity 루트와 같은 자리·같은 모델**이어야 상대 자리가 그대로 옮겨진다)와 `DecalKey`(기종)를 넣고 Bake. 데칼 건(VRC Pickup, 로컬 도구 — 각자 자기 화면)을 들고 샘플을 겨누면 겨누는 선이 맞은 곳까지 늘어나고, **방아쇠를 누르는 순간** 맞은 표면에 고른 데칼이 바로 찍히고 저장된다(건의 위쪽 = 데칼 위쪽, 표면 노멀 방향으로 비춘다 — 겨누는 동안 따라다니는 미리보기는 없다. 플레이어 데이터를 받기 전 접속 직후엔 화면에만 찍힌다). 미리보기 프로젝터는 SampleRoot 기준 상대값을 월드 자리로 바꿔 놓는다(부모가 SampleRoot가 아니어도 샘플에 찍힌다). 놓으면 받침대로 돌아간다. 패널: DECAL 1/2(편집할 데칼), SIZE ±(×1.15, 0.2~6m), ROT ±(15°), FLIP(좌우), **MIRROR 1 > 2**(1을 샘플 기준 X = 0 면 대칭 자리로 — 위치 x 반대, 회전 거울 반사(qx, −qy, −qz, qw), 좌우 뒤집기 반대 → 반대쪽에서도 밖에서 바로 읽힌다), CLEAR(고른 데칼 끄기), HIDE OTHERS.
- **저장**(플레이어 영구 저장, 기종별): `aco_decal_<DecalKey>_<0|1>_on/px/py/pz/rx/ry/rz/rw/size/flip` — 샘플 기준 상대값(= 실기체 기준점 기준). 다른 사람 숨기기 `aco_decal_hide_others`. 키는 바꾸지 않는다.
- **실기체**(`ACO_VehicleDecal`, Bake가 플레이어 기체 SaccEntity 루트 아래 `ACO_Decals` + 프로젝터 2개, 수동 동기화 — 오너 = 조종사): 조종석에 앉으면(`ACO_VehicleUpgrades` → `LocalPilotEnter`) 내 URL(이번 접속)과 내 저장 자리 2개(그 기체 `DecalKey`)를 동기화 값으로 보낸다 — URL이 없거나 자리가 없으면 끈다. 내리면 끈다. 모든 클라이언트가 받은 자리에 프로젝터를 놓고 스튜디오에 이미지를 부탁해 받으면 켠다(0.5초마다 확인). 늦게 들어온 사람도 받는다. 다른 사람 데칼은 HIDE OTHERS면 내 화면에서 숨긴다(바꾸면 바로 — 스튜디오 `VehicleDecals`).
- 이미지: VRChat 이미지 로딩은 **PNG·JPG 직접 링크만**(WebP·HTML 페이지 링크는 실패 — 예: 나무위키 `.webp` 주소는 404). 확인 필요: VRChat에서 URL 입력 칸 키보드.

### 6-65. 데칼 스튜디오 개선

- **아이콘**: 제목·LOAD·DECAL 1/2·RESET GUN·SIZE·ROT·FLIP·MIRROR·CLEAR·HIDE OTHERS.
- **찍는 소리·이미지 창**: 데칼을 찍으면 건에서 스프레이 소리(`ACO_Decal_Spray.wav`, 합성 — 건의 `StampSound`, 로컬). 패널 오른쪽 아래 작은 창(`LoadedImage`)에 불러온 이미지를 비율대로 보인다(받는 동안엔 이전 이미지, 없으면 NO IMAGE).
- **데칼 건**: `VRCPickup.orientation = Gun`(`ExactGun` = Grip)이라 집으면 총구가 앞을 본다. 놓은 자리에 그대로 떠 있고(자동으로 돌아가지 않는다), 패널 RESET GUN이 시작 자리로 돌려놓는다(`ResetToHome` — 들고 있으면 먼저 놓는다, 로컬).
- **이미지 받기 고침**: (1) 이미 받은 URL을 다시 LOAD하면 받기 응답이 없어 LOADING에 멈추고 미리보기도 안 바뀌었다 → 바로 적용. (2) 실패한 URL은 캐시에 남아 다시 받지 않았다 → 자동 1회 재시도, LOAD로 다시 받기. (3) 응답이 안 오면 대기열 전체가 멈췄다 → `DownloadTimeout`(30초). (4) 칸이 다 차면 가장 앞 칸을 지워 패널이 쓰는 이미지나 대기 중인 요청이 사라졌다 → 실패 → 받아 둠 → 대기 순으로 돌려 쓰고 패널 이미지는 지운 칸에서 뺀다. (5) 패널에서 고른 이미지가 대기열 맨 앞(5초에 1장 제한 안내 표시).
- **잡는 방향**: Gun 방향 픽업의 `ExactGun`은 +X가 총구, +Z가 총의 위쪽이다(SAV 그래플링 훅 프리팹과 같다). 회전 없이 두면 총구가 위를 봐서, `Grip`을 Euler(-90, -90, 0)으로 돌렸다.

### 6-149. 데칼 건 모델 — 스프레이건 + 도료 안개
- 모델: `Tools/aco_decal_gun_model.py`(Blender) → `Models/DecalGun/ACO_DecalGun.fbx` + 텍스처 512(`ACO_DecalGun_Albedo.png`), 약 1천 삼각형. 예전엔 초록 상자(5×9×24cm)였다.
  - 에어 도장용 스프레이건(길이 약 25cm): 팔각 몸통(금속 은색), 앞 노즐·공기캡(초록 띠)·뿔 둘·노즐 끝, 뒤 조절 손잡이 둘(널링 — 뒤에서 볼 때 몸통 팔각 윤곽 안), 몸통 앞 이음 고리, 위 걸이 고리, 공기 밸브 핀, 권총 손잡이(뒤로 15도 — 윗부분은 몸통과 같은 금속으로 윗면을 수평하게 몸통 안에 묻고, 그 아래 검정 고무 덮개. 기울어진 단면이 몸통 밑으로 삐져나오지 않게) + 끝 금속 마감 + 아래 공기 호스 연결구(황동 육각 너트·꼭지),
    두 손가락 방아쇠(크롬), 위 도료 컵(흰 플라스틱, 양옆 초록 라벨 "ACO DECAL" — 글자는 텍스처에 칠함)·뚜껑(옆 홈)·숨구멍 꼭지.
  - 메시는 FBX 자식 변환을 구워 `Generated/ACO_DecalGun_Mesh.asset`(노즐 +Z), 머티리얼 `ACO_DecalGun_Model`(Standard — 격납고 빛을 받는다). 충돌 상자 = 메시 크기.
  - Grip(ExactGun)은 손잡이 가운데, Muzzle은 노즐 끝(조준선·찍기 레이가 여기서). 놓인 높이는 예전 상자 밑면에 손잡이 끝을 맞췄다.
- 도료 안개(`ACO_DecalGun.Mist`): 방아쇠를 누를 때마다(샘플에 안 맞아도) 노즐 앞 6도 원뿔로 10개, 3~4m/s로 나가 금방 느려지고 0.3~0.45초 동안 3cm → 약 10cm로 커지며 옅어진다(옅은 흰 회색, 고른 데칼 색과 상관없음).
  기본 파티클 텍스처 대신 직접 만든 부드러운 점(`ACO_SprayMist.png`, ACO/FxParticle 알파). 월드 공간·로컬. 분사 소리도 방아쇠마다(예전엔 찍혔을 때만). 데칼은 예전처럼 샘플에 맞았을 때만 찍힌다.
- 설치: 프리팹 판 `ACO_DecalStudio` 2(생성기로 다시 만든다) → Bake.

### 6-153. URL 영구 저장소 — Player Object (데칼 이미지 URL 저장)
- PlayerData는 VRCUrl을 못 담고 스크립트는 문자열로 URL을 만들 수 없다. 대신 **Player Object**(`VRCPlayerObject` — 플레이어마다 VRChat이 템플릿을 복제) + `VRCEnablePersistence`(그 오브젝트의 동기화 변수를 영구 저장)에 `[UdonSynced] VRCUrl[]`을 둔다(`ACO_UrlStore`, 수동 동기화, 오너 = 그 플레이어).
- **칸은 처음부터 16칸 고정**(나중에 동기화 필드를 더하면 저장 데이터가 깨진다는 제보). 칸 번호 = 저장 ID(바꾸거나 다른 용도로 다시 쓰지 않는다): 0~3 데칼 이미지(지금 0·1), 4~15 비워 둠(개인 BGM·선원실 TV 등 나중 용도). 빈 칸은 `VRCUrl.Empty`(null이면 ClientSim 오류 제보).
- 흐름: LOAD → 스튜디오가 이미지를 받고 저장소 칸에 넣어 동기화(복원 뒤에만 — 그 전엔 화면에만). 다음 접속: 저장소 `OnPlayerRestored` → 스튜디오 `OnUrlStoreRestored`가 저장된 URL을 다시 받는다("SAVED IMAGES RESTORED") → 조종석에 앉으면 예전처럼 기체가 URL·자리를 보낸다. 이번 접속에 이미 넣은 칸은 덮지 않는다. CLEAR는 데칼만 끄고 URL은 남긴다. 받기 실패면 예전처럼 이유 표시(저장 값은 새로 LOAD하면 바뀐다).
- 설치: Setup Check "씬 부품" URL 저장소 [고치기](`CreateUrlStore` — 씬에 템플릿 하나) → Bake(저장소 → 스튜디오). 에디터(ClientSim)에선 저장이 흉내라 실제 확인은 업로드 뒤 다시 접속해서.
- 용량: 플레이어당 Player Object 100KB 한도 중 URL 16칸은 아주 작다. PlayerData가 이미 모두에게 보내 주는 값(콜사인·헐넘버·킬마크·최고 보상 등)은 옮기지 않는다 — Player Object만의 쓸모는 VRCUrl 저장.

### 6-191. 라운델 — URL 이미지, 고정 4곳 판
- **이미지**(바뀜 — 6-193 탭): 데칼 스튜디오 라운델 탭에서 URL을 넣고 불러오기를 하면 라운델 이미지가 되고 URL 저장소 2번 칸(`ACO_UrlStore.SLOT_DECAL + 2` — 저장 ID, 바꾸지 않는다)에 남아 다음 접속에 되살아난다. 받기는 데칼과 같은 스튜디오 대기열 · 캐시(5초에 1장). CLEAR = 라운델 지우기(저장 칸도 비움). 라운델 탭에서는 데칼 건이 아무것도 하지 않는다(6-193). **이미지가 없으면 안 보인다**(데칼 이미지를 빌리지 않는다). 투명 PNG면 모양만 보인다(원으로 자르지 않는다 — 둥글지 않은 라운델도 있다).
- **자리(고정 4곳, FA-18E)**: 동체 양옆(캐노피 아래 앞동체 — 기수 헐넘버 뒤, LEX 앞끝 앞, 오른쪽은 킬마크 아래, 0.52m — 실기 사진처럼, 사용자 요청. 처음엔 흡입구 덕트 옆이었다 → Setup Check `roundel-2`가 다시 굽는다), 왼쪽 바깥 날개 윗면 · 오른쪽 바깥 날개 아랫면(접히는 날개 `Wing.L` · `Wing.R` 본에 붙어 함께 움직인다, 가운데, 1.0m, 앞전 뒤젖힘 약 21°에 맞춰 비스듬히 — 사용자 요청). 이미지 위쪽 = 동체는 하늘, 날개는 앞전 쪽. 밖에서 보면 바로 읽힌다(거울상 아님). 켜고 끄기는 나중에.
- **판 방식**(헐넘버 · 킬마크처럼 — 프로젝터 아님): 판마다 9 × 9 격자의 각 점을 기체 메시 표면에 쏘아 붙인 메시(편집기에서 굽는다 — 스킨 메시를 쉬는 자세로 구워 CPU 광선, 프리팹 편집에서도 됨, `Generated/Roundel/ACO_Roundel_*.asset`)라 곡면을 따라간다. 셰이더 `ACO/MarkImage`(MarkText와 같은 카메라 쪽 당김 · 1500 → 1800m 페이드, 이미지 알파). 비용은 판 4장뿐(프로젝터처럼 기체를 다시 그리지 않는다).
- **동기화**: `ACO_VehicleDecal`에 `_url2`(라운델 URL) + 플래그 32. 조종석에 앉으면 내 라운델 URL을 보내고, 모두가 스튜디오에 이미지를 부탁해 받으면 판 4장(`Roundels`)을 켠다. 판들은 처음 켤 때 첫 판 머티리얼을 복제해 같이 쓴다(기체마다 하나 — 프리팹 머티리얼을 건드리지 않는다). 내리면 · HIDE OTHERS면 끈다. 늦게 들어온 사람도 받는다.
- **격납고 샘플**: SampleRoot 아래 `ACO_Roundels`(동체) · 날개 본 아래 판(같은 메시), 스튜디오 `PreviewRoundels` — 이미지를 받으면 바로 보인다.
- **설치**: `ACO_RoundelBuilder`(새 기체는 `InstallDecal`이 같이), Setup Check `roundel-1` · 빠지면 경고 [고치기]. 번역 키 `decal.editroundel` · `decal.noimageshort` · `decal.roundelspots` · `decal.msg.roundel*`, `decal.btn.select` · `decal.msg.start` 문구 바꿈.

### 6-193. 데칼 스튜디오 탭 — 데칼 / 라운델
- **탭**: 제목 아래 [데칼] [라운델](고른 탭은 밝게, 처음엔 데칼, 로컬 — 저장 안 함) + 탭마다 다른 안내 한 줄. URL 칸 · 불러오기 · 안내 줄 · 이미지 창 · 남의 데칼 글자는 같이 쓴다. 불러오기(입력 끝 포함)는 지금 탭에 넣는다 — 데칼 탭 = 고른 데칼 1/2, 라운델 탭 = 라운델. 이미지 창은 지금 탭의 이미지.
- **데칼 탭**: 예전 버튼 그대로(고르기는 다시 데칼 1 / 2만 — 6-191의 1 → 2 → 라운델 순환 · "자리가 고정" 거절은 지웠다).
- **라운델 탭**: 고정 자리 안내, 상태(`라운델: 없음 · 불러오는 중 · 표시 중 · 실패`), [라운델 지우기], [남의 데칼 숨기기](데칼 탭과 같은 기능 — 라운델도 숨긴다). **라운델 탭에서는 데칼 건을 쏴도 아무 일도 없다**(분사 · 소리 · 찍기 모두 — `ACO_DecalGun`이 `IsDecalTab`을 먼저 본다, 사용자 요청).
- 패널 크기(1.6 × 0.98m) · 저장 칸(URL 저장소 2번) · 기체 동기화는 그대로. 프리팹 판 6(`ACO_PrefabVersions`) — 다시 만든 뒤 Bake(번역 라벨 연결은 번역 표를 넣은 뒤의 Bake가 한다).

### 6-347. 데칼 스튜디오 미리보기 기체 E/F 전환
- **사용자 결정(2026-11-21)**: 데칼 스튜디오 탭 줄 오른쪽 끝에 `F/A-18E` / `F/A-18F` 버튼. 처음은 E형, 누를 때마다 미리보기 기체만 바뀐다(실제 기체 형식은 명단 카드 — 저장 없음, 로컬).
- **미리보기 모델**: 설치 도구 `Install In Decal Studio Preview`가 SampleRoot 아래 미리보기 모델(Main.E가 있는 것)에 E형 프리팹과 같은 F 부품(동체 · 캐노피 · 조종석 · 착륙장치 · 좌석 · 뒷자리 좌석, 꺼 둠)을 넣고 `PreviewEObjects` · `PreviewFObjects`에 잇는다. 복사본의 충돌체는 지운다(데칼 건은 미리보기의 단순화 충돌체 FA-18F_corrider를 그대로 겨눈다).
- 데칼 · 라운델 · 헐 넘버 · 격추 마크는 기준점이 같아 E/F 같은 자리. F에만 있는 면(뒷캐노피 부근)에 찍으면 E에서 떠 보일 수 있다.

### 6-371. 데칼 미러 사본 · 데칼 건 미니 패널 · 하이스코어판 프레스티지 칸 (`ACO_DecalStudio`, `ACO_DecalGun.Panel`, `ACO_VehicleDecal._mirrorBits`, `ACO_MissionLog.RefreshBest`)
- **요청(2026-11-27 사용자)**: "데칼 미러 다른 슬롯 안 쓰게", "위치 크기 슬라이드 조정", "하이스코어판 프레스티지 겹침" → 슬라이더는 사용자 "데칼건에 작은 패널 하나", "회전도 슬라이더", "데스크톱도 똑같이(확인해 보고 지우든가 말든가)".
- **미러**: 예전 [MIRROR 1 > 2]는 데칼 1을 데칼 2 자리에 복사해 슬롯 하나를 썼다. 이제 고른 데칼의 **[미러 켬/끔]** — 기체 반대편 대칭 자리(샘플 · 기체 기준 X = 0 면: 위치 x 반대, 회전 거울 반사(qx, -qy, -qz, qw), 좌우 뒤집기)에 같은 이미지 사본. 사본은 원본의 크기 · 회전 · 위치 · 뒤집기를 그대로 따라가고 저장은 켬/끔(`aco_decal_<기종>_<i>_mirror`)뿐. 데칼 1 · 2가 각자 켤 수 있어 최대 4장. 가운데 선 5 cm 안(`MirrorCenterSkip`)이면 원본과 겹치니 사본을 그리지 않는다. 예전 방식으로 만든 데칼 2는 평범한 데칼 2로 남는다.
  - 프로젝터 4개(0 · 1 데칼, 2 · 3 그 사본) — 샘플(프리팹 빌더, 판 22)과 기체(`InstallDecal`, 기존 기체는 Setup Check [고치기] `InstallDecalMirrorProjectors` — 데칼이 기체 프리팹 안이면 프리팹 파일에 Decal_3 · 4를 더하고 `SplitDecalMaterials`로 기체마다 머티리얼). 사본 프로젝터는 미러를 켠 조종사가 탈 때만 켜진다(꺼진 프로젝터는 비용 없음).
  - 동기화: `_mirrorBits` 1바이트(1 데칼1, 2 데칼2). 사본 자리는 받는 쪽이 계산. 프로젝터가 2개뿐인 예전 기체는 사본을 그리지 않을 뿐 그대로 동작.
- **미세 조정**: 데칼 건이 찍은 자리(`px..` · `rx..` — 기준)는 그대로 두고 좌우 · 상하 밀기(`ox` · `oy`, ±0.5 m `OffsetRange`)와 회전 각(`ang`, −180 ~ 180°)을 따로 저장한다. 실제 자리 = 기준 + 오른쪽 축 × ox + 위 축 × oy, 실제 회전 = 기준 회전 × Z(−ang). 기체가 받는 값(`GetPos` · `GetRot`)은 실제 값.
  - 밀기 축: 데칼이 비추는 방향에 수직인 면에서 "위" = 기체 위쪽(위 · 아래를 보는 데칼 — 날개 위 · 배 아래 — 이면 기수 쪽), "오른쪽" = 데칼을 마주 본 사람의 오른쪽. 회전 각과 상관없다(돌려도 미는 방향이 그대로).
  - 큰 패널 ROT < > 는 회전 각 ±15°, SIZE ± 는 그대로. 데칼을 새로 찍으면 밀기 · 회전 각은 0, 크기 · 뒤집기 · 미러는 그대로.
- **데칼 건 미니 패널**(`ACO_HUDBuilder.BuildDecalGunPanel`): 건 뒤 위(쥔 사람 쪽을 보고 위로 35° 젖힘), 16 x 13 cm. 맨 위 [1 / 2] · "데칼 n · 크기 m", 슬라이더 4줄(크기 — 0.2 ~ 6 m 로그 눈금, 회전, 좌우, 상하), 아래 [미러]. 한 번 집으면 켜지고 놓아도 건에 붙은 채 남는다 — RESET GUN이면 꺼진다(같은 날 사용자 "한번이라도 들면 뜨게, 리셋시키면 사라지고"). 집을 때마다 고른 데칼의 값으로 맞춘다(알림 없이 — `SetValueWithoutNotify`). 끄는 동안 미리보기가 바로 바뀌고 저장은 마지막 움직임 0.5초 뒤 한 번(`_FlushSave`). 콜라이더는 트리거(건의 조준 레이캐스트는 트리거를 무시).
  - 데스크톱: 건을 든 동안 왼쪽 클릭은 발사로도 들어간다 → 건은 방아쇠를 2프레임 뒤에 처리하고, 그 사이(0.35초 안) 패널(큰 패널 · 미니 패널)이 눌렸으면 쏘지 않는다(`PanelTouchedRecently` — UI 이벤트가 먼저든 나중이든). 사용자가 데스크톱에서 써 보고 남길지 정한다.
- **하이스코어판**: LV 칸(47 ~ 62%)이 좁아 "★1" + 레벨이 "★1310"처럼 붙어 점수 칸까지 밀렸다. ★n을 75% 크기 + 0.15em 띄움, 칸을 이름 0 ~ 52% · LV 52 ~ 75% · 점수 75% ~로(렌더 확인 — 44 / 64%로는 한글 12자 · 넓은 글자 이름이 LV 칸을 침범했다)(`log.bestcol` 세 언어도), 프레스티지 표기는 "★II-148"(금색 ★ + 로마 숫자 + 하이픈, 2026-11-27 사용자 — `ACO_PlayerProgress.Roman` · `PrestigePrefix`; 이름표 · 조종사 기록판 · 프레스티지 버튼(★II-248/310, 전엔 ★ 248/310) · 확인 창 · 무장 잠금 "★I 필요"도 같은 로마 숫자, ★VIII처럼 길어도 들어가게 점수 칸 75%), 하이스코어판 이름만 12자(`BestNameLength` — 킬 로그 등은 `NameLength` 14 그대로).

**수정 기록** — 아래는 버그 고침 · 값 조정 · 정리 기록이다.

### 6-114. 데칼에 다른 사람 이미지가 보이던 문제

- **원인**: 기체 데칼은 이미지·크기·뒤집기·켜짐을 프로젝터 **머티리얼 값**으로 넣는다(Udon이 프로젝터 컴포넌트를 건드리지 않으려고). 그래서 머티리얼은 기체마다 따로여야 한다. 그런데 `ACO_Decals`가 기체 프리팹(`Pit-bool/FA-18E Main_ACO`) 안에 들어가 있어, 씬의 FA-18E 4대가 모두 같은 머티리얼 2개(`ACO_Decal_V0_0/1`)를 가리켰다. 한 기체가 이미지를 넣으면 4대 모두 그 이미지로 바뀌고, 누가 내리면 다 같이 꺼졌다(자리는 프로젝터마다 따로라 이미지만 섞인다).
- **고침**: Setup Check가 다른 기체와 데칼 머티리얼을 같이 쓰는 기체를 오류로 잡고, 고치기(`ACO_SceneBaker.SplitDecalMaterials`)가 첫 기체만 그대로 두고 나머지에 아무도 안 쓰는 `ACO_Decal_V<n>_<i>`를 씬 인스턴스 오버라이드로 준다(프로젝터 머티리얼 + `ACO_VehicleDecal.Materials`). 기체를 더 놓아도 같은 검사가 잡는다.

### 6-267. 데칼 · 라운델 — 다른 사람 이미지 다시 받기 · 실패 로그
- 테스트 플레이: 서로의 엠블럼(라운델)이 안 보였다. 구조상 URL만 동기화되고 각 화면이 이미지를 직접 받으므로, 내 화면에선 받아지고 남의 화면에선 실패할 수 있다.
  원인 후보: VRChat 이미지 허용 호스트 밖 주소(보는 사람이 Allow Untrusted URLs를 안 켰으면 그 사람 화면만 실패), 디스코드 링크 만료(저장된 예전 URL), 일시 실패(렉 · 시간 초과 30초).
- 고친 것(사용자 "3 넣어 줘" — 조용한 영구 실패): 예전엔 받기가 두 번(처음 + 바로 한 번 더) 실패하면 그 접속 내내 꺼진 채였고, 다른 사람 이미지라 메시지도 없었다.
  - 스튜디오(`ACO_DecalStudio.RetryOthers`): 다른 사람 이미지(내 스튜디오 URL이 아닌 것)가 실패로 남으면 `OtherRetryDelay`(30초) × 2^번째 뒤(30 → 60 → 120초) 다시 대기열에, `OtherRetryRounds`(3)번까지. 허용 안 되는 호스트처럼 계속 실패하는 주소를 끝없이 받지 않는다. 내 이미지는 예전처럼 LOAD로.
  - 기체 데칼(`ACO_VehicleDecal`): 이미지가 실패해도 기다리기를 멈추지 않고 0.5초마다 확인 — 다시 받아지면 그때 켠다. 캐시(16칸)에서 밀려난 이미지는 다시 부탁한다(예전엔 밀려나면 영영 기다렸다).
  - 로그: 실패할 때마다 `[ACO] 데칼 이미지 실패: 내/다른 사람 이미지, 호스트 …, 오류 …, 받기 n번째, 자동 재시도 n/3` — 전체 주소는 남기지 않고 호스트만. 다시 받을 때도 로그.
- 남은 것: 허용 호스트 밖 주소는 보는 사람 설정 문제라 고칠 수 없다(로그의 오류 종류로 확인 — 스튜디오에서 경고하는 2번 안은 보류).

### 6-370. 데칼 · 라운델 이미지 메모리 해제 (`ACO_DecalStudio` 캐시, `ACO_VehicleDecal.UsesUrl`)
- **문제(2026-11-26 사용자 "불러온 이미지 필요없어지면 dispose되고 있어?" — VRChat 문서: 다 쓴 이미지는 Dispose하지 않으면 오래 머문 사람이 메모리 부족으로 튕긴다)**: 전엔 월드를 나갈 때(OnDestroy → 받기 도구 Dispose)만 풀었다. 캐시 16칸이 차서 칸을 다시 쓸 때도 텍스처를 놓기만 해 메모리에 남았고, 시간 초과 뒤 늦게 온 응답 · 칸이 바뀐 뒤 온 응답은 어디에도 없이 남았다(2048² + 밉맵 = 한 장 약 20MB).
- **지금**: 칸마다 받기 결과(`IVRCImageDownload`)를 들고 있다가 그 칸을 다른 이미지로 쓸 때 Dispose. 자리가 없는 응답 · 이미 받은 이미지의 중복 응답은 받자마자 Dispose.
- **보이는 이미지는 건드리지 않는다**: 칸을 비울 때 내 패널 URL(데칼 2 · 라운델) · 기체 데칼(`VehicleDecals` — Bake가 넣는다)의 `UsesUrl`(켜진 데칼 · 라운델 URL)이면 건너뛴다. 모두 쓰는 중이면 새 부탁은 받지 않는다(기체 데칼이 0.5초마다 다시 부탁 — 자리가 나면 받는다). 예전엔 0 · 1번 칸을 억지로 덮어 보이던 이미지가 사라질 수 있었다.
- **캐시 16 → 48칸**(16명 × 데칼 2 + 라운델 1). **안 보이는 이미지는 최근 8장까지만**(`IDLE_KEEP`) — 5초마다 `TrimIdle`이 가장 오래 안 보인 것부터 Dispose하고 칸을 비운다(디버깅에서 찾음: 그 전엔 캐시가 찰 때까지 안 쓰는 이미지가 최대 48장 남았다). 메모리 = 보이는 이미지 + 최근 8장.
- **편집기 시나리오 시험(2026-11-26, 가짜 받기 결과로 실제 코드 실행)**: 60장 받기 → 48장 · 정리 후 8장 / 기체 데칼 · 라운델이 쓰는 이미지는 80장 교체에도 유지 / 캐시에 없는 늦은 응답 · 중복 응답 해제 / 데칼을 끄면 그 이미지도 정리 / 다시 켜면 다시 받기 / 48칸 모두 쓰는 중이면 새 부탁 안 받음(예외 없음) / 내 패널 이미지 3장 유지 / 시간 초과 뒤 늦은 응답 받기 · 재시도 응답 중복 해제 / 실패 칸 재사용 뒤 늦은 응답 해제 — 모두 통과.
- **기체 데칼**: `Prepare`가 받아 둔 적이 있어도 스튜디오에 텍스처가 없으면(안 보이는 동안 내려감) 다시 부탁한다 — 내려간 텍스처를 그대로 쓰지 않게.

## CIC 작전 지원

### 6-275. CIC 도구 — 웨이포인트 · 지역 편대 · 정찰 드론 · 1인칭 고글 (`ACO_CicConsole`, `ACO_CicGoggles`)
- 사용자 요청(2026-11-18): 비행하지 않는 사람도 CIC에서 작전에 참여한다. 처음 기획한 "관제관 역할"(표적 지정 · 경보)은 무겁다는 판단으로, CIC 지도를 찍어 쓰는 지역 지정식 도구로 바꿨다("cic에 지도가있으니까 여기에서 찍어서 쓰는 지역지정식은 어때?"). 순항미사일은 보류(벙커버스터와 겹침 · 지상 페이즈를 쉽게 만듦).
- **자리**(2026-11-18 받침대를 없애고 둘로 나눔 — 사용자 "받침대는 치워주고 고글이랑 도구패널 분리하자"):
  - 도구 패널 `ACO_CicConsole`: 전술 테이블 동쪽(테이블 축 +X) 윗면 테두리(가운데에서 1.25m)에 물린 비스듬한 조작판(0.3 × 0.21m — 처음 0.6 × 0.42에서 사용자 "훨씬 작게", 윗변이 안쪽으로 35°) — 테이블 바깥에 선 사람을 향한다. 도구는 3행(왼쪽 아이콘 버튼, 오른쪽 상태 · 설명) — 아이콘 `cic_waypoint` · `cic_wingmen` · `cic_drone`(`Tools/aco_icons.py`).
  - 고글 자리 `ACO_CicGogglesStation`: CIC 남쪽 벽 동쪽 책상의 첫 모니터(x 11.95) 화면을 덮는 패널(0.67 × 0.39m — 사용자 "모니터를 가리듯", UAV · 기체 1~4 · 고글 회수, 기존 관전 패널과 따로)과 두 모니터 사이 책상 위 고글 2개.
  - 설치 · 자리 맞춤은 Setup Check(`ACO_CicSetup.Install` — 어긋나 있으면 다시 놓는다), 연결은 Bake(`ACO_SceneBaker.BakeCic`). 정찰 드론 `ACO_CicUav`는 씬 루트에 하나(꺼진 채).
- **공통**:
  - 미션 중에만 작동한다. 밖에서는 버튼이 모두 꺼지고 `NO OPERATION`, 찍어도 커서가 생기지 않는다.
  - 미션이 끝나면 모두 회수: 웨이포인트 · 드론은 동기화 값에 작전 시작 시각을 같이 넣어 두고 지금 작전과 다르면 없는 것으로 본다(지우는 사람이 없어도 모든 화면이 같은 답). CIC 편대는 기존 규칙대로 작전이 끝나면 돌아간다. 쿨타임도 작전마다 처음부터.
  - CIC에 있는 누구나 쓴다. 쿨타임은 도구마다 따로, 모두가 같이 쓴다.
- **찍기**(로컬): 테이블 가운데에서 4m 안에서 VR은 손(트리거를 누른 손), 데스크톱은 시선으로 지도 바닥(MapRoot 높이 평면 — 산이 있어도 바닥 자리)을 가리키면 손에서 지도까지 노란 선이 보이고, 트리거(클릭)로 찍으면 그 자리에 빛기둥 커서가 선다. 공역 밖은 안쪽으로 당긴다. 물건을 든 손의 트리거는 무시(고글). 그다음 패널 버튼을 누르면 커서 자리로 실행한다.
- **WAYPOINT**: 모든 조종사 HUD에 `CIC WP` 목적지 마름모 + 거리를 30초(거리 제한 없음), CIC 테이블에 마름모. 한 번에 하나(새로 누르면 옮겨짐), 쿨타임 10초.
- **WINGMEN(지역 편대)**: 지원 관리자 `CallWingmenArea` — 호출권 없음, 같은 풀(8 → 10기, 5편대 — 기체 4대가 모두 호출권 편대를 불러도 CIC 편대가 뜬다).
  - 구역 중심 = 커서 자리 지형 + 1,000m. 항모 → 구역 선 위, 구역 3km 앞(항모가 더 가까우면 항모 자리)에서 나타난다.
  - 구역 반경 3km 안의 적만 노린다(AI `AreaLimit` — 적 AI는 꺼 둔다, 공중 먼저 없으면 지상). 표적이 없으면 중심 둘레 1.5km를 돌고, 중심에서 4km를 넘으면 돌아온다.
  - 60초, 한 번에 1편대. 쿨타임 20초는 돌아가기 시작한 뒤부터 각 화면이 센다. 개인 호출권 쿨타임은 시작하지 않는다.
  - 누른 사람이 두 기를 계산하고 격추 점수도 받는다. 동시에 눌러 경합하면 기존 편대와 같은 규칙(번호가 작은 사람이 이김 — 진 CIC 편대는 조용히 지워진다).
  - HUD: 구역 중심에 `CIC CAP` 경유점 마름모 + 거리, CIC 테이블에 파란 고리(반경 3km).
- **정찰 드론(UAV)**: 하나, 공유. 격추되지 않는다(표적 · 충돌 · 스크립트 없음). 모델은 Synty PolygonMilitary `SM_Veh_Drone_01`(무인 정찰기, 날개폭 19.4m — 바퀴 뺌, 2026-11-18 사용자 "synth쪽에 무인기 모델"). 도장은 회색 단색 Synty `Jet_01_A`를 우리 Standard 머티리얼 `ACO_CicUav_Gray`에 붙여 쓴다(Synty 머티리얼은 VR에서 이상하게 보였다 — 사용자). 고글 UAV 시점 카메라는 기수 아래 카메라 포드 앞(0, −1, 4.4).
  - 잘 보이게: 조종사 HUD에 아군 테두리 + `RECON UAV`(다른 지원기처럼 150m 안은 숨김), CIC 테이블 UAV 표시 위에 이름표 `정찰 UAV`(플레이어 이름표와 같은 모양, 내 머리 쪽을 본다).
  - 처음 누르면 항모에서 나와 커서 자리로 300m/s로 곧게 날아가 그 자리 지형 + 600m에서 반경 300m를 60초에 한 바퀴 돈다(수평 선회 — 기울지 않는다: 2026-11-18 사용자 "uav기울기를 없에자 수평으로 선회하게", 고글 VR 시점 수평선이 기울어 멀미 나지 않게. 도착 뒤 3초 동안 진행 방향이 선회 방향으로). 이동 쿨타임 10초, 이동 중 화면을 어둡게 하지 않는다.
  - 동기화는 출발점 · 목표 · 시각 · 작전뿐이고 자리는 서버 시각으로 모든 화면이 같게 계산한다.
  - 기능은 차량 식별 하나: 시가지 정밀 타격(6-270)에서 드론 아래 수평 300m 안에 3초 이어서 머문 차량을 식별한다(관리자 오너 판정 — 지금 공유 식별에 조건을 더함). 가림은 따지지 않는다.
- **1인칭 고글**(로컬 시점): 픽업 2개(VRCObjectSync — 다른 사람에겐 쓰고 있는 모습만).
  - 모양(2026-11-18 사용자 "군용관측장비 같은느낌으로 머리띠없는디자인" → "너무 동글동글, 실사장비 참고해서 그럴듯하게" — FPV 고글 · VR 헤드셋 · 둥근 쌍안경 시안은 버림): 실제 휴대용 열상 · 레이저 거리측정 쌍안경 계열의 상자형 장비. 모델 `Models/CicGoggles/ACO_FpvGoggles.fbx`(`Tools/aco_fpv_goggles_model.py`, 약 5천 삼각형, 텍스처 없이 Standard 재질 5개 `ACO_FpvGoggles_Body/Front/Foam/Accent/Metal`) — 모서리를 깎은(챔퍼) 국방색 하우징(16 × 11.6 × 7.5cm, 위가 살짝 좁다), 한 단 작은 앞 광학부 판(왼쪽 깊은 후드 안 주 대물렌즈 + 테, 오른쪽 위 주간 카메라, 오른쪽 아래 레이저 창, 나사 넷), 뒤 접안 판(널링 시도 조절 링 + 경통 + 속 빈 고무 눈컵 둘), 위 액세서리 레일 · 고무 버튼 판(버튼 셋 + 큰 버튼) · 널링 전원 스위치 · 초록 표시등, 양옆 고무 손잡이(가로 홈), 한쪽 배터리 캡(널링), 밑 삼각대 소켓. 머리끈 · 안테나 없음. 잡는 콜라이더 = 전체(0.173 × 0.085 × 0.187m).
  - 텍스처(2026-11-18 사용자 "텍스쳐 그려줘" — 메모리 규칙대로 표기는 텍스처에 직접): `Textures/CicGoggles/ACO_FpvGoggles_Albedo.png` 2048² 한 장을 모든 재질이 같이 쓴다(재질은 광택 · 금속감만 다름). 같은 스크립트가 UV를 펴고(글자가 있는 하우징 섬은 크게, 작은 부품 섬은 작게) Cycles "선택 → 활성" EMIT 굽기로 칠한다 — 모서리 칠 벗겨짐(국방색 → 밝은 바탕, 검은 금속 → 은색), 틈 때(AO), 얼룩(노이즈), 표기(위 TOV-7 / OBSERVATION VIEWER / ACO NAVAL CIC 흰 스텐실, 금속 명판 MODEL · SER NO · LOT, 전원 스위치 옆 PWR, 앞 레이저 창 옆 노란 LASER APERTURE 라벨, 뒤 눈컵 아래 − DIOPT +, 옆 배터리 캡 위 BATT). 위 · 뒤 글자는 접안부 쪽(조작하는 사람)에서 바로 읽힌다. 표기는 실제 장비처럼 영어만(번역 대상 아님).
  - 놓는 자리: 두 근무석 사이 책상(첫 키보드 끝 ~ 둘째 트랙볼, 폭 29cm) 가운데에 바로 세워 접안부가 앉는 사람 쪽, 앞뒤로 둘 — 안쪽 것은 공책 위(174°), 바깥 것은 책상 앞쪽(187°).
  - VR: 얼굴 가까이(22cm) 가져가면 쓴다, 떼거나 놓으면 벗는다. 데스크톱: 집으면 바로 쓰고 놓으면 벗는다(2026-11-18 — 사용자 "데스크톱은 픽업하는걸로").
  - **UAV 시점 커서 찍기**(로컬): 고글을 쓴 채 트리거(데스크톱 클릭)를 당기면 화면 한가운데 조준선(노란 십자 + 어두운 테두리, 가운데 점 없음 — 겨눈 표적이 가려지지 않게, 2026-11-18 — `_Reticle`)이 가리키는 지면(물이면 해수면)에 CIC 커서가 찍힌다(`ACO_CicConsole.DesignateFromView` — 카메라 자리 · 정면으로 광선, 플레이 모드에서 해수면 교점과 오차 0m 확인). 찍히면 테이블 커서와 함께 그 지면에 높이 400m · 폭 12m 빛기둥이 3초 선다(`CicWorldBeam` — 고글 화면에서 보인다, 테이블에서 찍어도 선다).
  - **빛기둥 모양**(2026-11-18 사용자 "그럴듯하게, 반투명하게, 위로가면 흐려지도록"): 셰이더 `ACO/LightBeam`(기본 원기둥용) — 반투명(미리 곱한 알파 + 약한 더하기 빛), 바닥에서 진하고 위로 갈수록 (1 − 높이)^p로 흐려진다, 가장자리로 갈수록 옅어지고 가운데는 흰 심, 앞 · 뒷면을 다 그려 가운데가 겹쳐 밝다, 위 · 아래 뚜껑 면은 안 그린다, 위로 흐르는 옅은 띠와 약한 맥동, 안개는 받지 않는다(멀리서도 위치가 보여야 함). 둘레에 옅고 넓은 빛무리(큰 기둥 폭 40m, 테이블 커서 5.5cm). 테이블 커서 기둥(폭 1.8cm)도 같은 셰이더. 커서 받침(지름 7cm)은 반투명 빛 고리 `ACO/LightDisc`(가운데는 비움, 같은 맥동 — 2026-11-18 사용자 "받침도 반투명하게").
  - **찍은 자리를 가리지 않게**(2026-11-18 적 마커를 빛기둥 아래 두고 확인 — 사용자 "그렇게해줘"): 기둥 바닥을 비운다(`_BaseSoft` · `_BaseFloor` — 큰 기둥은 지면 위 15m, 테이블 기둥은 지도 위 2.5cm까지 거의 투명하게 차오름), 흰 심은 덜 하얗고 덜 진하게(큰 기둥 세기 0.65 → 0.5, 테이블 0.85 → 0.6), 위에서 내려다볼수록 옅게(`_TopFade` — 시선의 수평 비율^p: 큰 기둥 1, 빛무리 2, 테이블 0.4 · 0.8), 빛무리는 높이 10~15%에 걸쳐 차오름(위에서 볼 때 바닥이 원판처럼 안 보이게). 확인: 테이블 — 빛기둥 아래 적 지상 마커와 기둥 속 적 공중 마커가 보인다. 바깥 — 대공포가 옆 · 위 · UAV 거리에서 모두 보인다. 조종사 HUD 마커는 원래 맨 위(Overlay, ZTest Always)라 가려질 수 없고, 빛기둥은 로컬이라 조종사 화면에 없다. 그 뒤 고글을 벗고 도구 패널 버튼을 누르면 그 자리로 실행된다. 고글 사용 글자 = MARK.
  - 고글을 든 손의 트리거(데스크톱은 고글을 든 동안의 클릭)는 테이블 찍기로 쓰이지 않는다.
  - 대상: 고글 관전 패널의 `UAV` / 참가자 기체 1~4(선택은 로컬). 기체는 조종사 머리 뒤 0.8m · 위 0.3m(기체 축).
  - 방향: 대상 자세(롤 · 피치 포함 — 콕핏 고정) × 내 머리가 기준에서 돌아간 각도. 기준 = 쓰는 순간(또는 대상을 바꾼 순간) 내 머리의 좌우 방향. 줌 없음.
  - 미션 밖에서도 기체 시점은 된다(UAV는 미션 중에만). 대상이 없으면(드론 없음 · 슬롯 빔 · 격추) `NO SIGNAL`.
  - ~~놓인 채 10초가 지나면 책상 위 처음 자리로 돌아간다.~~ → 6-287: 함 안에 놓인 고글은 그 자리에 둔다(자동 복귀 없음), 함 밖으로 나가면 거치대로.
  - 고글 회수(RESET GOGGLES — 고글 패널): 두 고글을 처음 자리로 돌려놓는다. 누가 쓰고 있어도 그 오너 화면에서 놓게 한다(`NetReset` — 고글은 이 이벤트 때문에 NoVariableSync).
  - 화면: 관전 카메라(`ACO_SpectatorCam`)를 빌려 쓴다(`ExternalBegin/Pose/End` — 하늘 안개 돔 · 체적 구름 · 비 · 컬링을 그대로). 고글 렌더 텍스처는 정사각형, 세로 화각 100°(그대로 — 넓은 헤드셋에서 가장자리가 검은 편이 멀미 예방에 좋다, 사용자). 화질은 관전 카메라 HD/FHD처럼 고글 패널 화질 버튼으로 고른다(로컬, 처음 HD): HD 1024² ↔ FHD 1536²(렌더 텍스처 두 장을 미리 만든다 — Udon은 실행 중에 못 만든다. FHD는 고른 뒤에만 그린다 — 1024²의 2.25배). 쓰는 중에 바꿔도 바로 바뀐다(`ACO_CicGoggles.ResolutionChanged`). 셰이더 `ACO/GogglesView`가 각 눈의 투영 행렬로 시선 방향을 구해 텍스처를 붙인다(머리에 붙은 평면 화면, 두 눈 같은 그림). 내 눈에만(VRChat 손 카메라 · 거울 제외), FX 레이어(고글 카메라 자신은 안 그린다). 고글을 쓰는 동안 관전 스크린은 쉰다.
- **카메라 기준 안개**: 내 머리가 함내 격실 안이고 관전 화면 · 고글 카메라가 그리는 중이면 전역 안개(구름 속 · 층 · 갑판 안개 · 번개)를 그 카메라 자리로 잰다(`ACO_CloudField.SetFogViewer`). 물속 안개는 넣지 않고, 머리를 덮는 물안개 막은 끈다. 격실 안 가장 긴 시선(브리핑실 → 복도 끝 약 21m)에서도 구름 속 안개가 가리는 정도는 1.6%라 방이 뿌옇게 보이지 않는다(지수 제곱 안개).
- **CIC 테이블 높이 과장** 3 → 1.5배(튜닝 `cic-table-exag-1`, 생성 코드도 1.5) — 지도 바닥을 찍을 때 산 때문에 어긋나는 걸 줄인다. 브리핑실 테이블은 그대로.
- **보상**: 미션 중 비행은 안 하고 CIC 도구만 썼으면 보상의 20%(`ACO_PlayerProgress.CicOnlyShare` — 실패 · 격추 감액은 그대로 곱함, 보상 줄에 `CIC ONLY`). 한 번이라도 비행했으면 100%, 아무것도 안 했으면 0.

| 상황 | 처리 |
|---|---|
| 미션 밖 | 버튼 꺼짐 · `NO OPERATION`, 커서 없음, 드론 없음(고글 기체 시점만 됨) |
| 미션 종료(성공 · 실패 · 제한 시간) | 웨이포인트 · 드론 · 커서 사라짐, CIC 편대 귀환, 쿨타임 초기화 |
| 커서 없이 버튼 | 거부음 |
| 쿨타임 중 / CIC 편대 떠 있음 | 그 버튼 회색, 남은 초 또는 `ON STATION n초` |
| 두 사람이 동시에 WAYPOINT · DRONE | 나중에 동기화된 쪽이 덮어쓴다(마지막 값) |
| 두 사람이 동시에 WINGMEN | 번호가 작은 사람만 남는다 |
| 커서는 각자 | 누른 사람의 커서 자리로 실행 |
| 편대를 부른 사람이 나감 | 소유권이 넘어가 남은 시간을 채우고 돌아간다(기존 규칙) |
| 늦게 들어온 사람 | 웨이포인트 · 드론 · CIC 편대(부른 사람이 다시 알림)가 바로 보인다. CIC 편대 쿨타임은 모른다(바로 가능으로 보임) |
| 드론 아래 차량이 건물에 가려짐 | 가림은 따지지 않는다 |
| 고글을 쓴 채 CIC 밖으로 걸어감 | 함 안이면 계속 보인다. 함 밖(갑판 등)으로 나가면 놓이고 거치대로(6-287) |
| 고글을 쓴 사람이 나감 | 그 자리에 남는다(6-278 D · 6-287 — RESET GOGGLES로 돌린다) |
| 고글이 어딘가 걸려 안 돌아옴 · 누가 들고 안 놓음 | 고글 패널 RESET GOGGLES — 쓰는 중이어도 회수 |
| VRChat 카메라 촬영 | 고글 덮개는 내 눈에만 — 촬영 화면은 그대로 |

### 6-276. CIC 순항미사일 — 아군 순양함 VLS 일제 발사 + 적 대공 미끼 (`ACO_CicStrike`, `ACO_CicCruiseMissile`)
- **사용자 요청(2026-11-18)**: "순양함에서 쏘는 순항미사일" → "훨씬 약한 미사일을 여러 발, 대신 쿨타임을 줄이고" → 대공 격추 고려 사항 검토 뒤 "약간 미끼 효과도 노리고 싶다" → "일단 그렇게 해줘".
- **쓰는 법**: CIC 테이블(또는 고글 UAV 시점)에서 커서를 찍고 도구 패널 4행째 **CRUISE MSL**(아이콘 `cic_cruise`)을 누른다. 미션 중에만. 모항(항모) 3km(`MinHomeDistance`) 안은 쏘지 않는다(패널에 TOO CLOSE TO FLEET).
- **일제 발사**: `SalvoSize` 4발을 아군 순양함(SpawnEnv/Ticonderoga) VLS 칸(MissileLauncher/Cell_* — Bake가 `LaunchPoints`로 잇는다, 없으면 항모 자리)에서 `LaunchInterval` 0.4초 간격으로 쏜다. 1발은 커서 자리, 나머지 3발은 커서 둘레 `SpreadRadius` 80m에 고르게(날아오는 방향 기준으로 돌린 정삼각 배치).
- **쿨타임**: `Cooldown` 40초, 모두가 함께(발사 순간부터). 비행이 쿨타임보다 길어 일제 발사 두 번(칸 `SlotCount` 2 · 미사일 8발)이 함께 날 수 있다. 두 칸이 다 날고 있으면 못 쏜다.
- **비행**(`ACO_CicCruiseMissile` — 서버 시간 함수, 위치 동기화 없음, SLCM 6-202 방식): VLS에서 1.2초 수직 상승(40m) → 4초 동안 꺾어 오르며 순항 높이 · 속도로 → 300m/s 순항(높이 = 쏜 사람이 잰 항로 최고 지형 + 150m, 동기화) → 3km 앞부터 명중 자리 지면 + 400m로 → 1km 앞부터 600m/s까지 가속하며 급강하. 거리 20km면 약 70초.
- **피해**: 미사일마다 명중 자리에서 중심 600 · 반경 100m, 가장자리 25%(`SplashDamage` · `SplashRadius` · `SplashMinFraction`). 판정 규칙은 벙커버스터(6-142 `ACO_SupportManager.ApplySplash`)와 같다 — 유닛마다 가장 가까운 콜라이더 한 번, 아군 호위 대상 · 편대 제외, 함선 부위 배율(함선은 거의 안 아프다), 터널 너머 막힘. **미사일 오너 화면만 판정**(오너 = 쏜 사람 — 나가면 VRChat이 마스터에게 넘기고, 그때는 마스터 몫으로 센다). 격추 점수는 판정한 사람(SAV LastHitByPlayer). 출격 안 하고 CIC만 쓰면 20% 규칙(6-275)이 그대로.
- **연출**: 발사 — VLS 칸 위 작은 폭발 + 발사음, 연기 궤적. 명중 — LASM 폭발 둘(땅 · 10m 위), 물이면 물기둥. 격추 — 폭발 + 날던 방향으로 파편(`ACO_WreckFx_Missile`). 탄체는 LASM 탄체 × 1.8(약 6m). 바뀜(6-312): 발사 때는 소리 없는 불꽃 · 연기, 발사음은 미사일마다 VLS 소리 하나(볼륨 0.7).
- **보이는 것(모두에게)**: 비행 중 미사일 · 연기, 조종사 HUD 아군 마커 "LACM"(`ACO_TargetMarkers.CicLacmLabel` — 2026-11-18 "CRUISE MSL"에서 바꿈), CIC 테이블 파란 점(`CicCruiseMarks` 8개 — 2026-11-18 주황에서 바꿈). 도구 패널 상태: 비행 중 → 첫 명중까지(지나면 마지막 명중까지) 남은 초, 끝난 뒤 15초 결과 "명중 n · 격추 m", 그 밖엔 쿨타임 · 준비.
- **적 대공 미끼**:
  - 미사일마다 체력 SaccTarget 20(장갑 1 — SAM 한 발 45~150, 대공포 · CIWS 1~2초). 루트는 레이어 0 · 콜라이더 없음(플레이어 기총 · 범위 피해에 안 맞는다).
  - 적 대공 표적 자리 `CruiseAim`(레이어 25 트리거 반경 6m — 수송기 · 건쉽 AAMTarget과 같은 레이어, 나는 동안만 켠다): SaccFlight 빌드 콜백(`SetEntityTargets`)이 레이어 25를 노리는 적 대공포 · SAM · VLS의 `AAMTargets`에 넣는다. 아군 대공(29 · 30)과 플레이어 락온 목록엔 없다.
  - **미끼 세기** `DecoyPriority` 1000m: 적 대공포 · SAM의 `PriorityOf`가 순항미사일을 1km 더 가깝다고 친다 — 사거리 안에 조종사와 같이 있으면 미사일을 먼저 노린다(그동안 조종사를 덜 쏜다). 우선순위가 높은 표적이 탐지 거리에 들어오면 교전 중이어도 다시 고르는 기존 규칙(`PriorityBeats`) 그대로.
  - 적 전투기는 쫓지 않는다(`ACO_NPCFighterAI.PriorityOf`에서 제외 — 미끼가 너무 세지 않게).
  - 대공은 조종 중인 기체가 없어도 깨어난다(부모 SaccEntity가 없는 표적은 깨우는 이유 — 기존 규칙). 지형이 가리면(LOS) 못 쏜다.
  - 판정: 대공포는 표적 오너(= 미사일 오너) 화면, SAM 미사일은 맞는 쪽(같음). 체력 0이면 SaccTarget이 모든 화면에 Explode → 그 자리에서 터지고 지상 피해 없음. 늦게 들어온 사람은 동기화된 체력 0으로 격추된 미사일을 안 본다.
  - SAM이 쫓던 미사일이 먼저 사라지면 그 SAM은 표적을 잃고 곧게 날다 터진다(기존). 아군 호위 대공(25 · 26 보호)은 순항미사일을 노린 적 SAM을 요격할 수 있다(기존 규칙 그대로).
- **경우별 처리**

| 경우 | 처리 |
|---|---|
| 미션 밖 · 커서 없음 · 쿨타임 · 두 칸 다 비행 중 | 버튼 꺼짐(쿨타임은 남은 초) |
| 모항 3km 안을 찍음 | 쏘지 않음(TOO CLOSE TO FLEET) |
| 비행 중 미션 끝(작전 시작 시각이 바뀜) | 미사일이 터지지 않고 사라진다 |
| 쏜 사람이 나감 | 미사일 오너가 마스터로 넘어가 마스터가 판정 · 점수 |
| 늦게 들어온 사람 | 동기화 값(칸마다 작전 · 발사 시각 · 커서 · 순항 높이)으로 날아가는 중간부터 보인다 |
| 둘이 동시에 누름 | 동기화가 늦게 온 쪽 값이 남는다(드물다 — 같은 칸이면 나중 것) |
| 움직이는 함선 | 찍은 자리로 간다(고정점 타격) |
| 정밀 타격의 민간 차량 | 다른 무기처럼 민간 피해로 친다 |
| 산 너머 표적 | 순항 높이가 항로 최고 지형 + 150m라 넘어간다 |

- **동기화**(Manual, `ACO_CicStrike` — 쏜 사람이 오너가 되어 보낸다): 칸마다 작전 · 발사 시각(+0.3초 — 체력 채울 틈) · 커서 자리 · 순항 높이, 마지막 발사(쿨타임). 미사일 8발의 오브젝트 오너도 쏜 사람이 가져간다(체력 판정자).
- **설치**: 프리팹 `ACO_CicStrike`(씬 루트 — Setup Check CIC 도구 [고치기]가 놓는다, `ACO_PrefabBuilder.CreateCicStrikePrefab`). Bake가 콘솔 · 미션 · 항모 · 지면 · 해수면 · 피해/물 레이어(지원 관리자 값) · 순양함 VLS 칸을 잇는다. 도구 패널은 1000 × 850으로 커졌다(CicConsole 판 10).
- **ClientSim 확인(2026-11-18)**: 미션 시작 → 커서를 찍고 CRUISE MSL → 확정 팝업("4발 · 약 52초 / 거리 13.9km") → 확정 → 4발이 순항 높이 459m(항로 최고 지형 + 150m)로 날아 커서 · 둘레 80m 세 곳에 명중, 폭발 연출. 움직이던 전차 무리는 그새 700m 비켜 나 피해 없음(고정점 타격 그대로). 두 번째 일제 발사를 18km 밖 SAM 사이트(탐지 3km, 잠들어 있음)에 → 미사일 7km 앞에서 SAM이 깨어남(조종사 없이), 3km 안에서 순항미사일을 표적으로 잡아 VLS 3발 발사 → 1발 격추(높이 630m, 지상 피해 없음), 3발 명중으로 SAM 격파(체력 180 → 0). 패널: 비행 중 남은 초(초록) → "명중 3 · 격추 1". 편대 확정 팝업 취소 · 10초 자동 닫힘, 모항 1.5km 커서는 순항미사일 거부("함대에 너무 가까움"). Udon 예외 없음.

### 6-277. CIC 도구 패널 D안(하드웨어 버튼) · 확정 팝업 (`ACO_CicConsole`, `ACO_HUDBuilder.CreateCicConsolePrefab`)
- **사용자 요청(2026-11-18)**: "패널 디자인 좀 그럴듯하게" → 시안 A(앰버 콘솔) · B(전술 디스플레이) · C(큰 타일) · D(하드웨어 버튼)를 이미지로 비교 → "D안으로, 아이콘은 기존 것과 비슷하게", "선택하면 확정 · 취소 팝업" → 팝업은 되돌릴 수 없는 순항미사일 · 아군 편대만(추천대로).
- **모양**(캔버스 1000 × 850 그대로): 금속 판(`CicMetal`) + 어두운 틀(`CicFrame`) · 위 LCD 머리(왼쪽 제목, 오른쪽 커서 거리 `CursorText` "CURSOR 34.2 km" — 항모에서 커서까지 수평 거리, 아래 안내 줄 `StatusText`) · 도구 4행(웨이포인트 · 정찰 UAV · 아군 편대 · 순항미사일 순 — 사용자가 편대와 UAV 자리를 바꿈): 왼쪽 백라이트 키(도구마다 색 — 웨이포인트 초록 · 편대 파랑 · UAV 회색 · 순항미사일 갈색, LED 점(UI Knob), 기존 아이콘, 이름) + 오른쪽 LCD 표시창(상태 큰 글자 · 설명 작은 글자).
- **상태 표시**: 준비면 키 원래 색 + LED 켬(도구 색), 아니면 키 60%(`KeyDim`) + LED 꺼짐(`LedOffColor`). LCD 상태 글자 색 — 준비 · 작전 중 · 비행 중 초록(`LcdReadyColor`), 쿨타임 앰버(`LcdWaitColor`), 작전 아님 · 커서 없음 흐린 초록(`LcdOffColor`).
- **확정 팝업**(로컬, `ConfirmPopup`): 아군 편대 · 순항미사일을 누르면 바로 실행하지 않고 패널 전체를 어둡게 덮는 판(뒤 키는 눌리지 않는다) 위에 금속 판 + LCD(도구 이름 · 내용 · 거리 — 편대 "아군 2기 · 반경 3km · 60초", 순항미사일 "4발 · 약 n초"(`ACO_CicStrike.EstimateFlight`) · "거리 n km") + 확정(빨강) · 취소. 확정 = 그때 다시 확인하고 실행(쿨타임 시작), 취소 = 닫기. 웨이포인트 · UAV는 팝업 없이 바로(자주 쓰고 금방 다시 할 수 있다).
- **팝업 경우별 처리**

| 경우 | 처리 |
|---|---|
| 10초(`ConfirmTimeout`) 동안 그대로 | 저절로 닫힘(취소) |
| 팝업이 뜬 동안 커서를 새로 찍음 | 거리 · 비행 시간이 새 커서로 바뀐다(닫지 않음) |
| 팝업이 뜬 동안 다른 사람이 써서 쿨타임 | 확정하면 거부음, 쿨타임이 보인다 |
| 작전 끝 · 테이블에서 4m 밖 | 저절로 닫힘 |
| 쿨타임 · 커서 없음 · 함대에 너무 가까움 | 팝업 없이 거부음(전과 같다) |

- 글자 키: `cic.lcd.cursor` · `cic.confirm.ok` · `cic.confirm.cancel` · `cic.confirm.wm` · `cic.confirm.cm` · `cic.confirm.dist`(한 · 영 · 일). CicConsole 판 11.

### 6-282. CIC 도구 무전 (`ACO_CicConsole`, `ACO_CicStrike`, `ACO_SupportManager.CicLine*`, `ACO_Chatter.SayLow`)
- **사용자 요청(2026-11-18)**: "미사일이나 핑 아군 윙맨 호출할 때 대사 있어?"(편대만 지원 호출 대사 "Forming up on you"를 같이 썼다) → "CIC 전용 대사 글로벌로, UAV는 로컬로. 웨이포인트는 데이터링크로 좌표 수신, 순항미사일은 크루 목소리로 '아이아이 서, 크루즈 미사일 어웨이' 같은 느낌으로" → "이대로 가자, 우선순위는 잡담 수준으로".

| 상황 | 듣는 사람 | 목소리 | 대사 |
|---|---|---|---|
| 웨이포인트 지정 | 글로벌 | 관제기(AWACS) | "Datalink. Coordinates received." |
| 순항미사일 발사 | 글로벌 | 아군 함정 승조원(`allycrew`, 이름 CREW · 아군 채널) | "Aye aye, sir! Cruise missiles away!" |
| 아군 편대 호출(CIC) | 글로벌 | 관제기 | "Wingmen inbound to the marked area. Holding CAP." |
| 아군 편대 격추(CIC) | 글로벌 | 관제기 | "Wingman down!"(지원 편대 음성 그대로) |
| 아군 편대 복귀(CIC) | 글로벌 | 관제기 | "Wingmen bingo fuel. Leaving the area." |
| 정찰 UAV 보냄 | 로컬(보낸 사람) | 관제기 | "UAV en route to your mark." |

- **우선순위**: 잡담 급(`ACO_Chatter.SayLow` / `SayControlLow` 새로 — 페이즈 · 보스 대사 뒤에 나오고 `LineMaxDelay` 4초보다 밀리면 버린다).
- **글로벌 방식(네트워크 추가 없음)**: 이미 모두에게 동기화되는 값이 새로 바뀐 걸 각 화면이 보고 한 번 말한다 — 웨이포인트(`_wpMs`, 콘솔 Update — 테이블에서 멀어도), 순항미사일(일제 발사 칸 `_sMs`, 칸마다 말한 시각 `_saidMs`), 편대(`NetWingmenAreaStart`의 fresh — 늦게 들어온 사람에게 다시 보내는 것은 말하지 않음, 격추 `OnWingmanDown` · 복귀 `EndFlight`는 원래 모든 화면). 부른 사람도 같이 한 번만.
- **지난 일**: 일어난 지 `LineFreshMs`(5초) 넘은 웨이포인트 · 일제 발사는 말하지 않는다(늦게 들어온 사람). 작전이 끝났거나 다른 작전이면 없음.
- 조종석 지원 호출 편대는 그대로(부른 사람만, "Forming up on you").
- 음성: `Tools/aco_voice_lines.json`의 `cic_*`(관제기 eleven_v4, 승조원 eleven_v4) → `Audio/AWACSVoiceLines/Cic/`. Bake가 채터와 빈 음성 칸을 잇는다(편대 격추는 `Support/Support_WingmenDown`).
- **ClientSim 확인**: 웨이포인트 자막 "Datalink. Coordinates received." 표시, UAV · 편대 호출 · 편대 복귀가 잡담 급으로 음성과 함께 대기열에 들어감(무전을 잠시 막아 확인), 순항미사일 발사 칸이 말한 것으로 표시됨. Udon 예외 없음(플레이 시작 때 SDK의 IsNetworkingSupported 예외는 예전부터 있던 것).
- **번역(2026-11-18 추가)**: CIC 무전 5줄을 번역 표에 더했다(`radio.supportmanager.13`·`14`, `radio.cicconsole.01`·`02`, `radio.cicstrike.01` — 자막은 영어 원문을 열쇠로 바뀐다). 빠진 무전 검사(`ACO_LocalizationSetup.MissingRadioLines`)가 CIC 콘솔 · 순항미사일 스크립트도 보게 했다. 검사 결과 0줄.

### 6-287. CIC 고글 함 밖 금지 · 놓아도 자동 복귀 없음 · 조준선 빈칸 넓힘 (`ACO_CicGoggles.Interior/OutsideGrace`, `ACO/GogglesView`)
- **사용자 요청(2026-11-18)**: "크로스헤어 중간에 너무 모여 있어서 조금 거리를 벌려줘. 그리고 고글을 들고 밖으로 못 나가게 해 주고, 나가면 고글을 원래 위치로 강제 리스폰" → 설계 → "10초 대기는 없었던 걸로 했어"(놓인 고글 10초 복귀 삭제) → "ㄱㄱ".
- **함 밖 금지**: 오너 화면(들고 있으면 든 사람)이 0.25초(`InteriorCheckInterval`)마다 고글 자리를 함내 구역(`ACO_InteriorZone` — 표적 마커 · 비 · 안전지대와 같은 상자)과 비교한다.
  - 들고 함 밖에 `OutsideGrace`(0.5초) 넘게 있으면 놓게 하고 거치대로 리스폰(`NetReset` — VRCObjectSync로 모두 같이). 데스크톱은 들면 쓰는 것이라 들고 갑판에 나가면 바로 벗겨진다.
  - 놓인 고글이 함 밖이면(던짐 · 떨어뜨림) 바로 리스폰.
  - 함 안이면 어디든(CIC 밖 복도 포함) 그대로.
- **자동 복귀 삭제**: 놓인 고글을 10초 뒤 거치대로 돌리던 것(`ReturnDelay`)을 뺐다 — 손에서 놓고 둘러볼 수도 있다(6-278 D와 같은 생각). 돌릴 때는 고글 패널 RESET GOGGLES.
- 연결: Bake(`ACO_SceneBaker.Cic`)가 고글에 함내 구역을 넣는다. 시작할 때 거치대 자리가 구역 밖이면 규칙을 끄고 경고 로그(계속 튕기지 않게).
- **조준선**(UAV 시점): 가운데 빈칸 0.008 → 0.016(tan — 약 0.46° → 0.92°), 팔 길이 0.032는 그대로(바깥 끝 0.048). 셰이더만 바뀜.

| 경우 | 결과 |
|---|---|
| 함 안에서 놓음 | 그 자리에 그대로(자동 복귀 없음) |
| 함 안 복도로 들고 감 | 그대로 |
| 들고 갑판 · 함 밖으로 나감 | 0.5초 뒤 놓이고 거치대로 |
| 함 밖으로 던짐 · 떨어뜨림 | 바로 거치대로 |
| 든 채 텔레포트 · 리스폰 | 함 밖이면 거치대로 |
| 문간에서 손만 잠깐 밖 | 0.5초 안에 들어오면 그대로 |
| 거치대가 구역 밖(잘못 놓임) | 규칙 끔 + 경고 로그 |
| 고글을 든 사람이 월드를 나감 | 그 자리에 남는다(전과 같음, RESET으로) |

- **ClientSim 확인**: Bake 뒤 두 고글 모두 구역 연결 · 거치대 구역 안. 고글을 쥔 채 함 안 → 그대로, 플레이어를 함 위 200m로 옮기니 놓이고 거치대 자리(벗음)로 돌아왔다. 함 안 다른 자리에 놓은 고글은 10초 넘게 그대로.

### 6-292. 정찰 UAV 이동 중 지형 넘기 (`ACO_CicConsole.DroneClearance/DroneClimbAngle/DroneDescentTime`)
- **사용자 보고(2026-11-18)**: "UAV 이동할 때 지형 관통해서 가던데 개선해 줘" → 설계 → "그렇게 해줘".
- **원인**: 출발점(항모 옆 해수면 + 40m 또는 지금 드론 자리) → 선회 원에 들어가는 점까지 높이도 곧게 보간해, 사이의 산을 뚫었다.
- **방식**: 경로가 바뀌면(또 `DroneRouteRefresh` 5초마다 — 늦게 들어와 지형이 만들어지는 중이었어도 맞춰진다) 각 화면이 경로 아래 지면을 `DroneSampleStep`(300m)마다, 선회 원 둘레 12곳을 아래로 잰다(`GroundHeight`). 출발점 · 목표 · 지형이 같아 모든 화면이 같은 결과.
  - 선회 고도 = max(목표 고도(찍은 지면 + 600m), 원 둘레 지면 최고 + `DroneClearance` 300m).
  - 순항 고도 = max(선회 고도, 경로 아래 지면 최고 + 300m).
  - 상승: 기본 `DroneClimbAngle` 30°. 출발점 앞 지형(+300m)이 그 선보다 높으면 그것을 넘을 만큼, 짧은 경로는 끝에서 순항 고도에 닿을 만큼 가파르게. 출발이 더 높으면 같은 기울기로 순항 고도까지 내려온다.
  - 하강: 선회 원에 들어간 뒤 `DroneDescentTime` 15초 동안 경로 끝 고도에서 선회 고도로 부드럽게(SmoothStep).
  - 수평 속도 450m/s · 도착 시간 · 수평 자세(기울지 않음)는 그대로. 정찰 식별(드론 아래 수평 700m)도 그대로.
- **ClientSim 확인**: 항모에서 맵 최고점(1,520m) 너머 지면 1,319m 자리로 보냄 — 상승 기울기 0.87(약 41°, 앞 지형 때문에 30°보다 가파름), 순항 1,919m. 경로 25m 간격 재검사: 예전 곧은 경로는 5.45km 지점에서 지면 아래 1,022m, 새 경로는 출발 200m 뒤부터 최소 여유 214m(바다 위 상승 구간), 선회 원 둘레 최소 여유 520m. Udon 오류 없음.

### 6-326. CIC 테이블 지도 찍기 = VRChat UI 레이저 (`ACO_CicConsole.TouchCanvas` · `TouchRows` · `TableTouch`, CIC 콘솔 판 18)
- **사용자 보고 · 결정(2026-11-19)**: VR 스크린숏 — 청록 VRChat 레이저는 도구 패널 키, 노란 조준선은 테이블 쪽으로 틀어져 "툴이랑 테이블 좌표 지정이 동시에 눌려" → 원인(두 레이 · 패널 판정은 노란 레이 기준) · 되돌리기 안 → "UI로 찍히는 좌표를 가져올 수는 없어?" → 슬라이더 줄 안 → "그렇게 진행해 줘".
- **원인**: 지도 찍기는 손목 위치에서 `손 회전 × Y 60°`(6-290)로 쏜 자체 레이, 패널 키는 VRChat UI 레이저(손끝 · 컨트롤러마다 다른 방향). 패널 막기(6-278)는 자체 레이로 재서, 레이저는 패널 위인데 자체 레이는 패널을 비켜 지도에 닿으면 트리거 한 번에 둘 다 됐다. Udon은 VRChat 레이저가 닿은 자리를 읽을 수 없다.
- **방법**: 지도 바닥에 보이지 않는 UI 판(`TouchCanvas` — 캔버스 · GraphicRaycaster · VRCUiShape · 트리거 BoxCollider)을 깔고, 가로 슬라이더 **240줄**(아래 → 위)을 쌓는다. 슬라이더는 누른 자리로 값이 바로 옮겨진다 → 값이 바뀐 줄 번호 = 세로(지도 +Z), 값 = 가로(지도 +X). 줄마다 onValueChanged → `TableTouch`.
  - 시작할 때 판을 MapRoot 아래로 옮겨 눕힌다: 높이 0.5mm(`TouchLift` — 바다 판 −2mm 위, 땅 1mm 아래, 격자와 같은 높이), 회전 Euler(90, 0, 0)(앞면이 아래 — 위에서 누르는 레이저에 앞면), 크기 = 지도 지름 × 1.1(2.42m — 예전 레이와 같은 공역 밖 여유), 판 1단위 = 1mm. 콜라이더 크기도 같이.
  - `TableTouch`: 최솟값(−0.01 = 판 왼쪽 끝, 공역 원 밖이라 누를 일이 없다)보다 큰 줄을 찾아 읽고 곧바로 최솟값으로 되돌린다(`SetValueWithoutNotify` — 같은 자리를 또 눌러도 바뀐다). 작전 중 · 테이블 TouchRange(4m) 안 · 데스크톱은 오른손에 든 물건이 없을 때만. 공역 원 × 1.1 밖(판 귀퉁이)은 무시, 원 밖은 예전처럼 안쪽으로 당긴다(SetCursor). 끌면 커서가 따라오고 클릭음은 0.15초에 한 번.
  - 투명 줄(Image 알파 0)은 투명 메시 컬링(cullTransparentMesh)을 끈다 — 켜면 UI 레이캐스트에서도 빠진다(처음 빌드에서 겪음).
  - 세로는 줄 간격만큼 끊긴다: 2.42m / 240 = 1cm(실제 약 230m, 가운데 기준 ±0.5cm).
- **없앤 것**: 노란 손 조준선(`CicAimLine` · `ACO_Cic_AimLine` 재질은 안 쓰임), 자체 레이(`UpdateAim` · `InputUse`), 패널 막기(`PanelBlocks` · `ToolPanel` · `ToolPanelMargin`).
- **얻는 것**: 패널과 지도가 같은 레이저 — 레이저는 먼저 닿는 판 하나만 누르므로 패널 키를 누르면 지도는 찍히지 않는다. 보이는 레이저 끝 = 찍히는 자리(컨트롤러 각도와 무관). 데스크톱도 VRChat 기본 UI 조작.

| 경우 | 결과 |
|---|---|
| 패널 키 · 확정 · 취소 누름 | 버튼만(레이저가 패널에서 멈춘다) |
| 지도 누름 | 레이저 끝 자리(세로 ±0.5cm = ±115m) |
| 같은 자리 다시 | 다시 찍힘(줄 값을 되돌려 둠) |
| 누른 채 끎 | 커서가 따라옴(클릭음 0.15초에 한 번) |
| 공역 원 밖(판 안) | 원 안쪽으로 당김 |
| 판 귀퉁이(원 × 1.1 밖) | 무시 |
| 작전 아님 · 테이블에서 멂 | 무시(줄 값은 되돌림) |
| 산 위를 가리킴 | 바다 높이 판 자리(예전 레이와 같다) |
| 고글 UAV 시점 찍기 | 그대로(별개 — `DesignateFromView`) |

- **확인**: 프리팹(줄 240 · onValueChanged → UdonBehaviour.SendCustomEvent "TableTouch") · Bake · 씬 저장. 플레이 모드 — 판이 MapRoot 아래 0.5mm · 회전 90° · 앞 (0, −1, 0)으로 놓이고, 줄 값을 바꾸면 Udon이 받아 최솟값으로 되돌린다(작전 아님). 테이블 동쪽 바깥 · 남쪽 바깥 눈높이 임시 카메라로 지도 네 지점을 UI 레이캐스트 + 슬라이더 누름(pointerDown)까지 흉내 → 줄 · 값으로 되읽은 자리 오차 0.09 ~ 0.52cm(줄 절반 이내). 실제 VR 레이저 · 작전 중 커서는 VR 테스트로.

**수정 기록** — 아래는 버그 고침 · 값 조정 · 정리 기록이다.

### 6-278. CIC 디버깅 수정 — 패널 누름 커서 · UAV 동기화 분리 · 결과 시각 · 늦은 무장 · 관전 해상도 (`ACO_CicConsole`, `ACO_CicDroneSync`, `ACO_CicStrike`, `ACO_CicCruiseMissile`, `ACO_SpectatorCam`)
- **사용자 요청(2026-11-18)**: "에이전트 돌려서 디버깅" → 리뷰 에이전트 3개(순항미사일 · CIC 테이블/고글 · 그 밖의 변경)가 찾은 것을 코드로 다시 확인 → "D는 그냥 내버려두자(손에서 놓고 둘러볼 수도 있다), F도 처리해줘".
- **A. 패널 버튼 누름이 지도 커서를 옮김(높음)**: 지도 찍기는 시선(VR은 손)이 지도 평면에 닿는 곳만 보고, 그 사이의 도구 패널을 보지 않았다. 패널 키 · 확정 버튼을 누르는 트리거(InputUse)가 버튼보다 먼저 커서를 패널 앞 지도 가장자리로 옮겨, CONFIRM을 누르면 미사일 · 편대가 그쪽으로 갔다.
  → 선이 도구 패널 판(`ToolPanel` = ToolCanvas, 둘레 `ToolPanelMargin` 1.2cm — 틀 · 뒤판까지, 팝업도 같은 판 위)에 지도보다 먼저 닿으면 겨누지 않는다(조준선 · 커서 없음). 바뀜(6-326): 지도도 VRChat UI 레이저로 찍어 이 판정은 없앴다.

| 경우 | 처리 |
|---|---|
| 패널 키 · 팝업 확정/취소를 누름 | 커서 그대로, 버튼만 동작 |
| 패널 옆 지도를 누름 | 전과 같이 커서 |
| 패널 너머(뒤) 지도를 패널을 지나 누름 | 판에 가려 안 찍힘 — 옆에서 찍는다 |
| 패널이 꺼져 있음(프리팹에 없음 등) | 막지 않음(전과 같다) |

- **F. 웨이포인트 · UAV가 한 동기화 칸(중간)**: 두 사람이 거의 동시에 각각 웨이포인트와 UAV를 누르면, 나중 오너가 아직 못 받은 옛 웨이포인트를 함께 보내 앞사람 웨이포인트(쿨타임 포함)가 지워졌다.
  → UAV 경로(작전 · 시각 · 출발 · 목표)를 콘솔 자식 `DroneSync`(`ACO_CicDroneSync`, Manual)로 나눴다. 콘솔에는 웨이포인트만 남는다. UAV 모델은 껐다 켰다 하므로 거기 두지 않는다(꺼진 오브젝트는 동기화를 못 받는다). 같은 도구를 두 사람이 동시에 누르는 경우는 전과 같이 나중 값이 남는다.
- **B. 결과 · 남은 초가 서버 시각 음수 구간에서 틀림(중간)**: "가장 늦은 도착"을 0에서 시작해 찾아, 서버 시각이 음수인 동안엔 "HIT n · DOWN m"이 15초 뒤에도 작전 끝까지 남고 비행 중 남은 초가 수백만으로 보였다. → 첫 미사일 값에서 시작해 빼기로 비교(넘어감도 맞다).
- **E. 늦게 무장하면 격추를 명중으로 셈(낮음)**: 이미 끝난 일제 발사를 늦게 무장하는 화면(늦게 들어옴 등)은 체력을 보지 않고 명중으로 셌다. → 체력 0이면 격추로 센다.
- **C. 고글 사용 중 관전 패널 해상도 버튼(중간)**: 카메라가 관전 텍스처로 돌아가 고글 화면이 멈췄다. → 고글이 빌려 쓰는 동안엔 고르기만 기억하고, 돌려받을 때 적용. 돌려받을 텍스처가 하나도 없으면 카메라를 끈다(본 화면에 그리지 않게).
- **D(그대로)**: 고글을 든 채 나간 경우 다음 오너 화면에서 거치대로 돌아가지 않는다(RESET으로 돌린다) — 사용자: 손에서 놓고 둘러볼 수도 있으니 그대로.
- **고치지 않은 것(낮음 · 드묾)**: 지역 편대가 구역 경계에서 목줄과 오락가락할 수 있음(플레이 테스트로 확인), 관전 카메라가 여러 대면 구름 기준이 섞임(지금 한 대), SAM 명중과 착탄이 같은 순간일 때 화면마다 결과가 다를 수 있음, 되살리기 동기화가 1초 넘게 늦으면 한 화면에서 미사일 하나가 안 보일 수 있음, 동시 발사에서 진 쪽 확정음, 고글 두 개 동시 착용, 4m 밖 팝업 즉시 닫힘(설계대로).
- **재검증(에이전트 2개, 2026-11-18)**: A · B · C · E · F 수정이 맞고 새 버그 · Udon 규칙 위반 없음. 남은 두 가지는 표시만 다르고 피해 · 점수 · 격추 판정엔 영향이 없다(사용자 "게임 진행상 문제없지 않아?"): ① 그대로, ② 간단히 고침 — ① 늦게 들어온 사람에게 미사일 체력(0)이 미션 정보보다 늦게 오면 그 화면만 격추를 명중으로 센다, ② 결과 15초를 격추된 미사일의 원래 도착 예정 시각 기준으로 세서, 일찍 다 격추되면 결과 글자가 최대 비행 시간만큼 더 남던 것 → 사용자 "로컬에서 확인된 이후 15초로" — 결과는 둘 중 먼저 끝나는 쪽까지만 보인다: 가장 늦은 도착 예정 + 15초(끝나고 한참 뒤 테이블에 온 사람에겐 안 뜬다), 이 화면 패널이 결과를 처음 본 뒤 15초(`ACO_CicStrike.HasResult` — 일제 발사(칸 · 키)마다 새로 센다, 로컬 표시라 사람마다 조금 달라도 된다). VR 손 레이저와 판정 방향 차이는 VR 테스트(7-332)로 본다.
- **재점검(2026-11-18, 사용자 "이상없는지 다시 한번 체크")**: 오프라인 컴파일 · Setup Check · 플레이(작전 시작 → SAM 기지에 순항미사일 · UAV · 웨이포인트)로 다시 봤다. 새로 찾아 고친 것 두 가지:
  - 순항미사일 체력(SaccTarget)의 미리 보기 격추(`PredictExplosion`)가 켜져 있었다(6-248 규칙 위반 — Setup Check 경고 "NPC · 표적 8곳") → 생성기에서 끄고 CicStrike 판 4.
  - 순항미사일 범위 피해가 표적을 칠 때마다 Udon 오류 로그 "Could not find symbol EntityControl" — SaccTarget이 피해 준 오브젝트의 UdonBehaviour에서 `EntityControl`을 읽는데 `ACO_CicStrike`에 그 칸이 없었다(멈추지는 않음) → `ACO_SupportManager`와 같이 비워 둔 `[NonSerialized] public SaccEntity EntityControl`을 더함. 다시 쏴서 오류가 없어진 것을 확인(명중 4 · 격추 0, SAM 체력 0).
  - 남은 Setup Check 경고 2개(NPC 전투기 6기 플레어 장치, 데칼 샘플 기체 콜라이더)는 오늘 바꾼 것과 관계없는 예전 것.
- CicConsole 판 14.

### 6-280. CIC 순항미사일 · 정찰 UAV 속도 1.5배 (`ACO_CicCruiseMissile.CruiseSpeed/DiveSpeed`, `ACO_CicConsole.DroneSpeed`)
- **사용자 요청(2026-11-18)**: 작전 지역 끝까지 순항미사일 약 85초, UAV 맵 끝에서 끝까지 약 2분 43초라는 계산을 보고 "너무 길다, 한 2배로" → 2배면 적 SAM이 미사일을 볼 시간도 절반이라 미끼 · 격추가 약해진다는 말에 "둘 다 1.5배 정도로".
- 순항미사일 순항 300 → **450m/s**, 급강하 600 → **900m/s**(급강하는 순항보다 빨라야 한다). 상승 1.2초 · 순항 높이까지 4초 · 종말 3km · 급강하 1km는 그대로.
  - 걸리는 시간(첫 발): 3km 약 12초 → 약 9초, 10km 약 35초 → 약 25초, 작전 지역 끝(약 24.8km) 약 85초 → **약 58초**. 확정 팝업의 "약 n초"(거리 ÷ 순항 속도 + 4)도 따라 바뀐다.
  - 적 SAM 3km 교전 구역을 지나는 시간 약 10초 → 약 6초 — 미끼 · 격추가 조금 줄어든다(플레이 테스트로 본다).
- 정찰 UAV 이동 300 → **450m/s**: 항모에서 지역 끝까지 약 81초 → 약 54초, 맵 끝에서 끝까지(약 49km) 약 2분 43초 → **약 1분 49초**. 선회(반지름 300m, 한 바퀴 60초)는 그대로.
- 생성기는 이 값을 따로 넣지 않고 스크립트 기본값을 쓴다 — 기본값을 바꾸고 프리팹을 다시 만든다(CicStrike 판 3, CicConsole 판 16. 판 2 · 15는 잠깐 2배였다).

### 6-283. CIC 지역 편대 구역 5km · 탐지 6.5km (`ACO_SupportManager.CicWingmenRadius`, `ACO_Wingman.Area*`, 프리팹 수치 `cic-wingmen-area-5km-1`)
- **사용자 요청(2026-11-18)**: "윙맨 인식거리가 3km야?" → 구역(수평) 3km · 탐지(직선, 고도 포함) 3km라 실제로 보는 범위가 더 좁다(편대는 좌표 지면 + 1,000m를 돈다) → "3km 너무 짧지 않나" → A안.

| 값 | 전 | 후 | 기준 |
|---|---|---|---|
| 작전 구역 반경 `CicWingmenRadius` | 3km | **5km** | 찍은 좌표, 수평(교전 중엔 ×1.2 = 6km까지 쫓는다) |
| 탐지 `AreaDetectRange` | 3km | **6.5km** | 윙맨 기체, 직선 |
| 표적 놓침 `AreaLoseRange` | 4.5km | **8km** | 윙맨 기체, 직선 |
| 선회 반경 `AreaOrbitRadius` | 1.5km | **2.5km** | 찍은 좌표 |
| 복귀 시작 / 끝 `AreaLeashDistance` × `ReturnFraction` | 4 / 2.4km | **6.5 / 3.9km** | 찍은 좌표, 수평 |

- 탐지 · 놓침 · 복귀는 **지역 편대 동안만**: `SetArea`가 AI 값을 바꾸고 `ClearArea`(복귀 끝 · 다시 출격)가 되돌린다. 지원 호출 편대(목줄 `LeashDistance` 4km)와 적 NPC 전투기(탐지 2.5km 기본)는 그대로.
- 탐지 6.5km = 선회 반경 2.5 + 구역 5km보다 조금 짧지만 고도 차이 1~2km에서도 수평 6.2~6.4km까지 보여 구역 거의 전체를 본다.
- 글자: 패널 설명 · 확정 팝업 "반경 5km"(`cic.help.wm` · `cic.confirm.wm`, 한 · 영 · 일), 오늘 업데이트 노트. 테이블 구역 고리는 `CicWingmenRadius`를 따라 그린다.
- **ClientSim 확인**: 지역 편대 2기가 탐지 6500 · 놓침 8000 · 구역 5000 · 선회 2500으로 바뀌고, 복귀해 꺼진 뒤 3000 · 4500 · 600으로 돌아옴. 패널 "반경 5km · 60초", 팝업 "아군 2기 · 반경 5km · 60초".

### 6-284. CIC 도구 약하게 — 순항미사일 피해 450 · 속도 300, CIC 편대 쿨타임 40초 (`ACO_CicStrike.SplashDamage`, `ACO_CicCruiseMissile.CruiseSpeed`, `ACO_SupportManager.CicWingmenCooldown`)
- **사용자 요청(2026-11-18)**: 편대 5km(6-283) 뒤 "생각보다 세네, 순항미사일 데미지 450에 속도 300으로 하고, 윙맨 쿨타임 40초 하자".
- 순항미사일 한 발 범위 피해 600 → **450**(반경 100m · 가장자리 25%는 그대로). 순항 450 → **300m/s**, 급강하 900 → **600m/s**(6-280에서 올렸던 것을 원래대로 — 작전 지역 끝까지 다시 약 85초, SAM이 미사일을 노릴 시간도 원래대로). 정찰 UAV 450m/s는 그대로. CicStrike 판 5.
- CIC 지역 편대 쿨타임(모두가 같이 쓰는, 편대가 돌아간 뒤부터) 20 → **40초** — 프리팹 수치 `cic-wingmen-cd-40-1`(씬 지원 관리자). 조종석 지원 호출 편대 쿨타임 30초는 그대로.

### 6-290. CIC 고글 VR 지연 · 테이블 손 포인터 · 조종사 시점 자리 · 정밀 타격 식별 거리 · 순항미사일 발사음
- **사용자 요청(2026-11-18)**: "고글 VR로 보니까 머리 돌릴 때 시야가 늦게 따라와서 어지러워", "도시 상공을 날아도 마킹이 안 돼" → 원인 · 설계 → "2번은 고쳐주고 일반 식별 조건은 300m UAV 식별 조건은 700m로 하자. 그리고 테이블 커서 찍는 포인터 방향이 이상해 — 검지가 아니라 엄지(위쪽) 방향. 파일럿 뒤쪽 고글 뷰가 너무 아래라 콕핏 좌석에 묻혀" + "순항미사일 발사 소리는 이걸로 바꿔줘(Simple CAS XQ-9B/FX/VLS_Launchsound.ogg)".
- **고글 VR 지연**(`ACO/GogglesView`, `ACO_CicGoggles._poseHead`): 카메라는 이미 PostLateUpdate에서 돌리고 있었다. 원인은 덮개가 눈 공간 방향을 그대로 써 "머리에 붙은 화면"이었던 것 — 헤드셋은 Udon이 읽은 뒤의 더 새 머리 각도로 그리고, 런타임(SteamVR · Link)이 남은 차이만큼 화면을 다시 돌려 맞추면서 머리에 붙은 그림이 밀렸다 따라왔다.
  → 셰이더가 그리는 순간의 눈 뷰 행렬로 월드 시선을 구하고, Udon이 카메라를 돌릴 때 쓴 머리 각도의 역(`_HeadInvQ`, 매 프레임)으로 되돌려 고글 카메라 안의 방향으로 텍스처를 읽는다. 그림이 실제 시선 방향에 맞게 붙어 늦게 따라오지 않는다. 빨리 돌리면 화각(100° 그대로) 가장자리에 검은 띠가 잠깐 보일 수 있다. 조준선은 고글 카메라 정중앙(트리거로 찍는 방향). 데스크톱은 전과 같다. VR 조합(싱글패스 · 인스턴스드 · 멀티뷰 × 인스턴싱) 16개 컴파일 성공.
- **테이블 손 포인터**(`ACO_CicConsole`): VRChat 손 추적 회전의 앞(+Z)은 엄지(위) 쪽이라 커서가 위로 찍혔다 → SaccFlight 손 조준(DFUNC_Laser · EXT_HandTurret)과 같이 `손 회전 × Euler(0, 60, 0)`의 앞(검지 쪽). 양손 같다. 바뀜(6-326): 손 레이 · 노란 조준선을 없애고 VRChat UI 레이저로 찍는다.
- **조종사 시점 자리**(`ACO_CicGoggles.CockpitOffset`, 프리팹 수치 `goggles-pilot-view-1`): 조종사 머리 기준 위 0.3 · 뒤 0.8m → 위 1.2 · 뒤 1.4m. 에디터에서 F/A-18E 좌석 기준으로 렌더해 비교 — 0.3 · 0.6m는 등받이 속, 0.8 ~ 1.0m는 머리받침이 가운데를 가렸다. 1.2 · 1.4m는 캐노피 위 뒤에서 수평선이 트이고 좌석 · 캐노피가 아래에 보인다.
  - 추가(2026-11-18, 사용자 "고글 조종석 관전 카메라 높이 1m만 높여줄래?"): 위 1.2 → **2.2m**(뒤 1.4m 그대로, 프리팹 수치 `goggles-pilot-view-2`).
  - 추가(2026-11-18, 사용자 "조종사 머리 말고 기체에 상대적 위치로 하자, 이전 위치를 상대적 위치로 해줘"): 조종사 머리(아바타 머리 뼈 — 키 · 자세에 따라 달랐다) 기준 → **기체 원점 기준** `AircraftViewOffset` **(0, 4.66, 3.04)m**(새 칸 — 예전 칸 `CockpitOffset`은 없앰). 머리 기준 위 2.2 · 뒤 1.4m였던 자리를 F/A-18E 좌석(원점 기준 위 1.71 · 앞 4.44m) + 머리 0.75m로 옮겨 잰 값이라 보이는 자리는 같다(참가자 기체 4대 모두 같은 모델). 조종사가 유효한지는 더 보지 않는다(탑승 중 · 격추 안 됨만). 프리팹 수치 `goggles-pilot-view-3`(1 · 2는 할 일 없음으로 바뀜).
  - 추가(2026-11-18, 사용자 "카메라는 지금 위치에서 1미터 아래로"): 기체 기준 위 4.66 → **3.66m**(앞 3.04m 그대로) — 고글 프리팹 판 10(스크립트 기본값, 생성기는 이 칸을 넣지 않는다).
- **정밀 타격 식별**(`ACO_PhasePrecision`, 프리팹 수치 `precision-identify-300-1`): 일반(플레이어 — 직선 거리) 200 → 300m, CIC 정찰 UAV(드론 아래 수평 반경, 3초 머묾) 300 → 700m. 직선 300m라 바로 위에서는 고도 300m 아래로 지나가야 식별된다(고도 150m면 반경 약 260m). 11-17 업데이트 노트의 "200m"는 그날 기록이라 그대로 둔다.
- **순항미사일 발사음**(`ACO_CicStrike.LaunchSound`, CicStrike 판 6): Simple CAS 프로젝트의 `XQ-9B/FX/VLS_Launchsound.ogg`를 `Audio/SFX/VLS_Launchsound.ogg`로 복사해 쓴다(최소 300 · 최대 9000m). 0.4초 간격 연속 발사에서 앞 소리가 끊기지 않게 `PlayOneShot`으로 겹쳐 재생. 바뀜(6-312): 공용 발사음은 없애고 미사일 탄체 쪽 `ACO_CicCruiseMissile.LaunchAudio`로.
- **ClientSim 확인**: 고글 UAV 화면이 바르게(위아래 · 수평선 · 조준선 가운데) 나오고, 플레이어를 40° 돌려도 맞게 따라간다(데스크톱). 식별 300 · 700m, 조종사 시점 1.2 · −1.4(프리팹 · 씬 고글 둘), 씬 순항미사일 발사음 클립 확인. VR 지연 · 손 포인터는 VR 테스트로.

### 6-293. CIC 고글 콜라이더 트리거 (`ACO_HUDBuilder.CicGoggles`, 고글 프리팹 판 10)
- **사용자 보고(2026-11-18)**: "탑승하는 순간 고글을 들고 있으면 콜라이더가 부딪히는 것 같던데, 고글 트리거 콜라이더로 처리 가능해?"
- 고글은 Pickup 레이어 · 키네마틱 · 중력 없음인데 콜라이더가 일반이라, 들고 기체(동적 리지드바디)에 타면 손에 든 고글이 기체 콜라이더를 밀었다.
- → 고글 BoxCollider를 트리거로. 키네마틱 · 중력 없음이라 놓아도 떨어지지 않고(전처럼 놓은 자리에 뜬다), VRChat 픽업은 트리거 콜라이더로도 잡힌다. 함 밖 금지(6-287)는 위치로 보므로 그대로.
- 같이: 조종사 시점 자리 기체 기준 위 3.66 · 앞 3.04m(6-290 추가), 업데이트 노트 11-18에 "시가지 정밀 타격 식별 거리 200 → 300m, UAV 700m" 줄(사용자 "식별 거리 업데이트 넣어줘").

### 6-312. 순항미사일 발사 소리 정리 (`ACO_CicCruiseMissile.LaunchAudio`, `ACO_CicStrike.FxLaunches`, CicStrike 판 7)
- **사용자 보고 · 결정(2026-11-19)**: "순항미사일 발사할 때 폭발음이랑 같이 발사 소리가 들려" → 구조 설명 → "VLS 발사음만 모델 쪽 런치 사운드에 집어넣고 나머지 사운드는 끄자. 그리고 소리는 70% 정도로 낮춰 줘".
- **원인**: 발사 한 발마다 소리가 셋이었다. ① 공용 VLS 발사음(`Fx/LaunchSound`, 6-290) ② 갑판 위 불꽃 · 연기로 켜던 LASM 폭발 복사(`Fx/Blast_*`)의 `ExplosionSound`(SAV MissileExplode.wav, 볼륨 1 · 4km) ③ 탄체로 복사한 LASM 메시에 딸려 온 `LaunchSound`(SAV LaunchMissile.wav, 탄체가 켜질 때 저절로).
- **바뀐 것**:
  - 발사음 = 미사일마다 탄체(Model) 아래 `LaunchSound` 하나 — VLS_Launchsound.ogg, 볼륨 1 → **0.7**, 300 ~ 9000m 선형, 도플러 0. 저절로 재생하지 않고 미사일이 발사 순간(`_launchShown`을 세울 때)에만 `Play` — 늦게 들어와 날던 미사일이 켜질 때는 안 난다. 탄체를 따라 움직인다.
  - LASM에서 딸려 온 LaunchMissile.wav는 빌더가 지운다. 공용 `Fx/LaunchSound`는 만들지 않는다(`ACO_CicStrike.LaunchSound` = 비움 — 코드는 비면 건너뛴다).
  - 발사 불꽃 · 연기 = 새 `FxLaunches`(LASM 폭발 복사 8개, 소리만 뺌). 비어 있으면 예전처럼 `FxBlasts`(판 6 프리팹 그대로일 때).
  - 그대로: 격추(폭발음 + 파편), 명중(폭발 둘 — 폭발음 둘), 물기둥.
- 탄체가 꺼지면(격추 · 명중 · 작전 끝) 발사음도 같이 끊긴다 — 발사 몇 초 안에 격추되는 일은 드물다.
- 적용: 프리팹 판 7 → 다시 만들기 + Bake(2026-11-19 MCP로 했다 — 씬 인스턴스에 발사음 8개 · 볼륨 0.7 · 발사 연출 8개 · 공용 발사음 없음 확인, 씬 저장).

### 6-313. 순항미사일 탄체 모델 = 토마호크 꼴 (`ACO_PrefabBuilder.ReplaceCruiseBody`, CicStrike 판 8)
- **사용자 결정(2026-11-19)**: "에셋 중에 순항미사일에 어울리는 모델 없어?" → 후보 넷(AGM-84 지금 · Kh-59 · CartoonMilitaryModelPack Cruise · Kh-35)을 같은 길이로 렌더 → "왼쪽 아래 걸로 모델 교체하자, 방향 신경 써서 넣어 줘".
- 예전 탄체는 LASM 프리팹에서 복사한 SSY 미사일 세트 AGM-84(하푼) × 1.8 — 플레이어 LASM · 적 잠수함 SLCM과 같은 꼴이라 아군 순항미사일이 적 SLCM과 구별되지 않았다.
- **새 탄체**: `Assets/CartoonMilitaryModelPack/.../Cruise_Prefeb.prefab`의 메시(CruiseMissile_01, 삼각형 540, 재질 CruiseMissile_02 회색) — 긴 원통 몸통 · 가운데 날개 · 꼬리 십자 날개.
- **방향**: 원본 메시는 기수 +Y · 날개 폭 ±Z · 위아래 ±X. 미사일 루트는 +Z가 비행 방향(`ACO_CicCruiseMissile`가 `LookRotation(진행 방향, 위)`)이라 `LookRotation(right, forward)`로 돌린다 — 메시 Y → +Z(기수 앞), Z → +X(날개 수평), X → +Y.
- **자리 · 크기**: LASM에서 복사한 `Model/Mesh`(× 1.8)에서 GM84만 지우고 그 자리에 `Body`를 둔다. 길이 = GM84 길이(약 5.9m), 꼬리 끝 = GM84 꼬리 끝, 굵기 가운데 = GM84 가운데 — 엔진 불꽃(`Effects/EngineFire`) · 연기 궤적(`Trail`) · 적 대공 표적 자리 · 발사음(6-312)은 그대로. 그림자 설정은 GM84 것을 따른다.
- 모델 · GM84를 못 찾으면 경고만 하고 예전 탄체를 쓴다.
- 플레이어 LASM · 잠수함 SLCM은 그대로(하푼 꼴).
- **확인(렌더)**: 오른쪽으로 나는 미사일을 옆 · 위 앞 · 앞 · 뒤에서 — 기수가 진행 방향, 날개 수평, 불꽃이 꼬리 노즐에서 나온다. 씬 인스턴스 8발 모두 새 탄체 · GM84 없음, Bake · 씬 저장.

### 6-315. CIC 도구 패널을 테이블 테두리에 붙임 (`ACO_HUDBuilder.CicRimDistance` · `CicRimDrop`, `ACO_CicSetup`)
- **사용자 보고(2026-11-19)**: "CIC 패널이 지도 테이블에서 살짝 떨어져 있던데 붙여 줘".
- **원인**: 패널 루트가 테이블 가운데에서 1.25m · 유리 윗면 높이(0.652m)였다. 받침(Clamp, 깊이 6cm)이 루트 앞뒤 ±3cm라 테이블 가장자리(강철 테두리 반경 1.2m) 바깥 1.22 ~ 1.28m 허공에, 강철 윗면(0.645m)보다 7mm 위에 떠 있었다(아래에서 보면 틈이 보인다).
- **바뀐 것**: 거리 1.25 → **1.172m**(받침 1.142 ~ 1.202m — 강철 테두리 위, 바깥 끝은 가장자리와 거의 같다), 높이 −7mm(`CicRimDrop` — 받침 바닥 = 강철 윗면). 패널 판은 그만큼 테이블 안쪽으로 약 8cm 들어간다(유리 위 1.01 ~ 1.17m, 유리보다 6mm 위 — 겹치지 않음).
- 셋업 검사: 패널 자리 허용 오차(5cm)보다 많이 옮겨서 예전 자리 씬은 "CIC 도구" [고치기]가 다시 놓는다. 2026-11-19 이 씬은 MCP로 다시 놓고 저장, 렌더로 받침이 테두리 위에 얹힌 것을 확인.
- 받침은 곧은 막대라 양 끝(접선 ±16.5cm)은 둥근 가장자리 밖으로 약 1cm 나온다.
