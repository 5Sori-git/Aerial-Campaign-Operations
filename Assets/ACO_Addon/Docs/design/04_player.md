# 플레이어 — 재화·강화·특수무장·기체 기능·외형

> 설계 문서의 한 분야. 목차·작성 규칙은 `Docs/DESIGN.md`. 절 번호는 예전 DESIGN.md 그대로(코드 주석의 "DESIGN.md 6-xx"가 가리키는 번호).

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

### 6-21. 좌석 눈높이 재조정 ✅ (`ACO_SeatRecenter`, SAV 확장, 로컬 전용)
- VR에서 탑승 중 **점프 버튼 한 번 = 좌석 재조정**, **두 번(0.3초 안) = 내리기**(SAV `SaccEntity.DoubleTapToExit`). 한 번 누른 뒤 0.3초 동안 두 번째 입력이 없을 때만 재조정한다.
- 재조정 = SAV `SaccVehicleSeat`가 탈 때 하는 보정 그대로(높이·앞뒤를 `TargetEyePosition`에, VR이면 방향을 `RotationCalibrationTarget`에, 1~2초). SAV 파일은 그대로 — private `CalibratedY/Z/Yaw`, `AdjustTime`을 `SetProgramVariable`로 되돌리고 `SeatAdjustment()`를 부른다. 탄 직후 보정이 아직 돌고 있으면 겹치지 않게 무시(안내만). SAV가 변수 이름을 바꾸면 경고 한 번 남기고 아무것도 안 한다.
- 안내: 점수 HUD의 `NoticeText`(`ACO_ScoreHUD.ShowNotice`, 미션 상태와 상관없이 2.5초) — "SEAT RECENTERING / SIT UPRIGHT AND LOOK STRAIGHT AHEAD", 보정 중이면 "SEAT ADJUSTING...".
- 셋업: Bake가 강화 확장이 있는 기체(플레이어 기체)마다 확장을 넣어 `ExtensionUdonBehaviours`에 등록하고 `DoubleTapToExit`를 켠다, 점수 HUD에 안내 글자가 없으면 만들고 연결한다. 셋업 검사에도 항목. SAV 메뉴의 Double Tap To Exit 토글을 연결해 뒀다면 플레이어가 끌 수 있다(끄면 점프 한 번에 내린다 — 재조정은 동작 안 함).
- 에디터(ClientSim)에서는 SAV 좌석 보정 자체가 돌지 않는다 — VRChat VR에서 확인.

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

### 6-26. 캐터펄트 — 풀스로틀 유지 사출 ✅ (`ACO_DFUNC_Catapult`, SAV DFUNC_Catapult 대체, `ACO → Player Vehicle → Replace Catapult on Selected Vehicles`)

- SAV `DFUNC_Catapult`를 복사해 같은 방식(물리는 지점 = 이 오브젝트, BoxCollider 트리거, 캐터펄트 레이어 24, 정렬·묶기·네트워크 이벤트·애니메이터 `launch`/`oncatapult`·"speed=" 이름 규칙·사출 속도/각속도)으로 동작한다.
- **풀스로틀 사출**: 캐터펄트에 걸린 채 `ThrottleInput` ≥ `FullThrottleThreshold`(0.95)를 `FullThrottleHoldTime`(2초) 유지하면 사출(중간에 내리면 다시 센다). SAV의 AutoLaunch_FullThrottle은 정확히 1만 보고 트리거 사출을 껐다 — 여기서는 `AllowTriggerLaunch`(다이얼 선택 후 트리거·데스크톱 키)도 함께 된다.
- **표시(선택, 조종사 화면)**: `AttachedObjects`(걸려 있는 동안), `HoldObjects`(풀스로틀 유지 중), `HoldFill`(X 스케일 = 진행도, 피벗 왼쪽 끝).
- **교체 메뉴**: 선택한 기체마다 DFUNC_Catapult가 있는 오브젝트에 새 컴포넌트를 붙여 값(SAVControl·다이얼 표시·소리·각도·레이어·기어·애니 트리거·정렬)을 옮기고, SaccEntity의 Dial_Functions_L/R·ExtensionUdonBehaviours에서 바꾼 뒤 옛 컴포넌트를 지운다. SAV AutoLaunch_FullThrottle이었으면 그 지연을 유지 시간으로(최소 1초). SAV 폴더는 건드리지 않는다.

### 6-27. 기체 자동화(자동 캐노피 / 기어·후크 연동 / 리스폰 복구) ✅ (`ACO_VehicleAutomation` — `Scripts/Vehicle`, 셋업 메뉴 `Editor/ACO_VehicleAutomationSetup`)

- 한 번 지웠다가 다시 들였다(내용 그대로). 자동 캐노피(움직이거나 캐터펄트면 닫고, 지상에서 멈추면 2초 뒤 열기), 기어·후크 연동(공중에서 기어를 따라 후크, 지면 3초면 후크 올림), 리스폰 복구(다시 나타난 뒤 폭발 클립이 끈 오브젝트를 켜고 `Animator.Rebind()` — 기체 애니메이터에 리스폰 애니메이션을 넣었다면 `RebindOnRespawn`을 꺼도 된다). 셋업: `ACO → Player Vehicle → Add Auto Canopy + Gear-Hook Link to Selected Vehicles`(기체 아래 오브젝트 + 확장 목록, 캐노피·후크를 다이얼에서 뺄지 선택). 셋업 스크립트는 UnityEditor를 쓰므로 반드시 Editor 폴더에 둔다(빌드 실패 방지).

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

### 6-39. 특수 대공 무장 3종 — FLAK · CCAA · ADAM

- **FLAK**(무유도 근접 신관 대공 로켓, 9000): 로켓 탄체(`ACO_Rocket`, `ACO_Ordnance`)를 누르고 있는 동안 0.12초마다 연사한다(슬롯 6 / 60발 / 3초, 피해 90, 범위 20m, 900m/s). 락온이 없어 앞을 겨눠 쏜다. 탄이 지나가는 구간에서 적 항공기 락온 마커(레이어 29) 중심이 12m 안에 들면 가장 가까이 지나는 점에서 터진다. 몸체에 닿아도 터진다. 강화는 특수 대공 탭(피해·탄수·장전).
- **CCAA**(Counter-Countermeasure AAM, 16000): 플레어·채프에 속지 않고 노칭에도 표적을 놓치지 않는다(`IgnoreCountermeasures`). 대신 락온이 느리고(2.5초) 좁고(30도) 덜 돈다(70도/초). 슬롯 2 / 12발 / 12초, 피해 200.
- **ADAM**(Area Denial Air Munition, 18000): 파일런에서 투하(0.8초 — 모기체 속도 + 중력, 엔진 꺼짐)한 뒤 점화해 느리게(최고 300m/s, 적기 최고 260m/s보다 조금 빠름) 쫓는다. 락온했으면 그 표적, 아니면 4km 안에서 가장 가까운 적을 방향과 상관없이 고른다(전방위 시커 180도). 적 항공기가 35m 안을 지나면 표적이 아니어도 터지고, 범위 피해 120m(피해 400, 가장자리 50%)로 편대를 한꺼번에 친다. 날아가는 중 표적이 격추되면 그 자리에서 가장 가까운 적으로 옮긴다. 플레어에 속아도 플레어 곁에서 터지므로 범위 안의 표적은 맞는다. 슬롯 1 / 6발 / 18초, 수명 35초.
- **예제 기본값 = F/A-18 설정**: 예제 13종의 성능·미사일 모델은 `Assets/Pit-bool/FA-18E Main_ACO.prefab`의 특수무장 모듈 값을 옮겨 적은 것이다(`ACO_SpecialWeaponCatalog` 프리셋, 4AAM·UGB·RKT는 `ACO_PlayerMissileSetup`). 유도는 모두 직접 추적(0), 미사일 모델은 4AAM = MRAAM, SASM·QAAM = SRAAM, 4AGM = AGM, LAGM = LAGM, 나머지 대공 = AAM이다. FLAK·CCAA·ADAM은 F/A-18에 없어 같은 기준(피해 200~400, 속력 900, 락온 2km·45도·1.5초)에 맞췄다. 기체에서 값을 다시 맞추면 프리셋도 고친다.

- **구현** — 무장 모듈(`ACO_DFUNC_Missile`) [특수 동작] 칸. 강화와 무관해 발사 이벤트로 보내지 않고, 받는 화면마다 자기 무장 값을 쓴다. 풀은 무장마다 따로라서 발사마다 넣어도 다른 무장에 섞이지 않는다.
  - `IgnoreCountermeasures` → `ACO_Missile`이 플레어·채프 판정과 노칭을 건너뛴다.
  - `ProximityAnyEnemy` → 미사일과 로켓 모두 '아무 적 항공기' 근접 신관. 이동 구간 가운데에 구 하나(`OverlapSphereNonAlloc`, 반경 = 신관 + 구간 절반)를 두고 레이어 29 트리거를 모은다. 그다음 마커 중심까지의 선분 최단 거리로 판정한다. 마커 부모의 `SaccTarget`이 살아 있는 적만 세고, 아군 호위 대상과 떼어 낸 슈퍼에이스 기만체는 뺀다. 미사일은 표적을 놓친 뒤에도 동작한다. 피해는 범위 피해로 준다(유도 미사일은 `MissileSplash`).
  - `AutoTargetNearest` → 락온이 없으면 가장 가까운 표적 번호를 정해 보낸다(모든 화면이 같은 표적). 표적이 격추되면 `RetargetPool`(무장의 Targets)에서 다시 고른다 — 화면마다 따로 고르지만 피해는 쏜 사람 화면만 준다.
  - `DropTime` → 콜드 런치(사출 속도 0, 기수 고정, 중력 1). `SeekerAngle` → 시커 범위 기본값(강화 SEEKER CONE이 키운다), `MissileLifetime` → 수명.
- 기존 근접 신관(락온 표적 중심까지 거리, 표적을 놓치면 꺼짐)은 그대로다. 예제 정의는 프리팹 생성 창 "플레이어 특수무장"(예제를 모두 다시 만든다) 또는 새 메뉴 `ACO → Weapons → Add Missing Special Weapon Examples`(없는 것만)로 만든다. 아이콘은 `aco_icon_weapon_flak/ccaa/adam`.

### 6-40. CIWS 미사일 요격(구역 방어, 시간 방식) + LASM

- **대상**: 유도 미사일(`ACO_Missile`)만. 폭탄·로켓(`ACO_Ordnance`)은 막지 않는다. 표적을 놓친(플레어·빗나감) 미사일도 위협이 아니라 막지 않는다.
- **판정은 미사일 쪽**: 플레이어 미사일은 위치를 동기화하지 않고 화면마다 재현되므로, CIWS가 미사일을 찾지 않고 미사일이 CIWS를 확인한다.
  - 미사일은 0.1초마다 런처가 넘겨준 요격 CIWS 목록(`InterceptSites`)에서 자기를 덮는 CIWS를 고른다(`ACO_AAGunSite.CanIntercept`). 덮는다 = 살아 있음, 지키는 레이어(`InterceptProtectLayers`)의 표적, 미사일이 요격 사거리 안, 표적이 자기 유닛이거나 방어 반경(`DefenseRadius`) 안(함대 방어).
  - 매 프레임 맡은 CIWS 하나에 `InterceptTick`. CIWS는 한 번에 한 발만 상대한다(다른 미사일을 쏘는 중이면 거절 → 미사일은 다음 CIWS). 필요 시간 = (1초 넘게 쉬었으면 반응 시간 +) 격추 시간, 자기 유닛이 아닌 표적이면 × `OtherDefenseFactor`. 다 차면 `Intercept()` — 피해·범위 피해 없이 터진다.
  - 동기화 0개: 미사일 궤적·함선 위치(서버 시간 순항)·CIWS 생사(SaccTarget 체력)가 모든 화면에서 같다. 결과는 피해 판정자 화면 — 플레이어 미사일 = 쏜 사람, NPC 미사일 = 맞는 쪽.
  - CIWS 포탑은 요격 중이면 비행기보다 미사일을 먼저 겨누고 예광탄만 쏜다(`ACO_NPCGun.InterceptFire`, 피해 없음). 잠들어 있어도 깬다(LAGM 사거리 6.5km > 잠재우기 거리).
- **기본값**(`ACO_SceneBaker.ApplyInterceptDefaults` — 프리팹 빌더와 Bake가 한 번 넣고, 그 뒤 직접 바꾼 값은 그대로):
  - 적 CIWS(함선 부위, MarkerLabel "CIWS"): 적 항공기·지상(29, 30)을 노린 미사일, 사거리 1.2km, 방어 반경 600m, 반응 0.5 + 격추 0.5초, 다른 함선 ×2.
  - 아군 CIWS(아군 호위 유닛의 대공포, 이름에 "AAGun" — 상륙전 호위함 2문): 아군 항공기·지상(25, 26)을 노린 적 미사일, 사거리·반경 1.5km, 배수 1.
  - Bake가 요격 CIWS 목록을 모든 무장(`ACO_DFUNC_Missile`)·NPC 런처(`ACO_MissileLauncher`)에 굽는다.
- **시뮬레이션**(`Tools/aco_ciws_sim.py`, 400회): LAGM 1발 → 전함 0/1 명중, 4AGM → 전함 2/4, → 구축함 3/4, HVAA(1900m/s) 1/1, LASM 2/2. 혼자 쏘면 모든 화면의 명중 수가 같다(일제 발사에서 어느 한 발이 떨어지는지만 다르다 — 같은 미사일이라 티가 안 난다). 여러 명이 동시에 같은 함선을 쏘면 구경꾼 화면의 명중 수가 실제(판정자 기준)와 다를 수 있다(피해는 맞다). '표적에 가까운 미사일부터' 순서도 시험했지만 차이가 없어 쓰지 않았다.
- **무전**: `EV_MISSILE_INTERCEPTED`(내 미사일이 요격됨, 쏜 사람), `EV_CIWS_SAVE`(나를 노린 미사일을 아군 CIWS가 막음). Bake가 씬 무전 표에 대사를 더한다.
- **LASM**(대함 미사일, 12000): LAGM과 같은 사거리·피해(6.5km, 400), 범위 피해가 작다(10m — LAGM 100m). 표적이 함선(`ACO_Warship` — 부위를 노려도)이면 시스키밍: 해수면(함선 기준점) + 8m를 겨눠 최대 12도로 완만히 내려가고(600m 앞 목표 고도를 겨눠 해면에 꽂히지 않는다), 앞쪽 지형이 높으면 40m 위로 넘는다. 수평 500m 안에서 보통 유도로 꽂힌다. 함선을 노리는 동안 격추되지 않지만 CIWS는 그대로 쏜다 — 사거리 안에 있는 동안 CIWS 한 문을 붙잡으므로(`InterceptTick`의 `noKill`), 그 틈에 다른 미사일이 들어간다. 무장 칸 `SeaSkim`·`SkimAltitude`·`SkimTerminalDistance`.

### 6-41. 유도 폭탄 LGB · 유도 로켓 LGR

- 무유도 UGB·RKT와 같은 탄체(`ACO_Bomb`, `ACO_Rocket` — `ACO_Ordnance`)와 같은 피해·연사·탄수. 차이는 셋: 지상 표적(레이어 30) 락온으로 유도된다, 장전이 느리다, 범위 피해가 좁다.
  - **LGB**(11000): 락온 5km·45도·1초, 선회 초당 10도, 장전 10초(UGB 4초), 범위 60m(UGB 200m), 표적 근접 폭발 5m. CCIP 표시는 그대로(락온 없이 떨어뜨리면 UGB처럼 자유 낙하).
    - **락온 기준 = CCIP**(`ACO_DFUNC_Missile.LockFromCcip`, 기본 켬): CCIP가 보이는 동안 락온 탐색 원의 가운데가 기수가 아니라 **눈 → CCIP 지점 방향** — 폭탄이 떨어질 자리 둘레(45°) 표적을 잡는다(내려다보며 수평 비행해도 앞쪽 먼 표적이 아니라 떨어질 곳의 표적). CCIP가 안 보이면(지상·계산 실패) 기수 방향. CCIP가 없는 무장(미사일·로켓)은 영향 없음.
  - **LGR**(11000): 락온 3km·30도·1초, 선회 초당 30도, 0.15초 연사(누르고 있으면 락온한 한 표적에 연달아), 장전 8초(RKT 3초), 범위 15m(RKT 50m), 표적 근접 폭발 4m. 락온 없이 쏘면 RKT처럼 곧게.
- **유도 방식**(`ACO_Ordnance.Steer`): 계산 간격(0.02초)마다 속도 방향을 표적 쪽으로 `GuideTurnRate`만큼 돌린다(속력은 그대로 — 로켓은 추진, 폭탄은 중력이 계속 더한다). 속도 방향과 표적 방향이 시커 범위(무장 `GetSeekerAngle`, 기본 90도)보다 벌어지거나 표적이 사라지면 유도를 끊는다. 표적 마커 중심이 이동 구간에서 근접 반경 안이면 거기서 터진다(범위 피해로 맞힌다).
- **동기화**: 발사 이벤트 `NetLaunchOrdnance`에 표적 번호·선회율·시커 범위를 더했다(7칸). 모든 화면이 같은 표적을 쫓고, 피해는 쏜 사람 화면만. 무유도 무장(UGB·RKT·FLAK)은 락온이 없어 표적 없음으로 보낸다(그대로 무유도).
- 폭탄·로켓이라 CIWS 요격 대상이 아니다(6-40 — 유도 미사일만). 강화는 특수 폭탄 탭(피해·탄수·폭발 반경·장전).

### 6-42. 지면·수면 폭발 연출, 새 무장 자동 설치, 상점 구매 버튼

- **지면·수면 폭발**(`ACO_Missile`, `ACO_Ordnance` — 플레이어·NPC 미사일, 폭탄·로켓, 곡사포탄 모두): 탄 프리팹의 [지면·수면 폭발] 칸 `GroundExplosionObject`·`GroundExplosionSounds`, `WaterExplosionObject`·`WaterExplosionSounds`, `WaterLayers`(기본 Water 4).
  - 닿은 콜라이더가 물 레이어면 물, 유닛 히트박스(17)면 공중과 같은 연출, 그 밖이면 땅. `ExplosionObject`는 어디서 터지든 켜고 땅·물이면 그 칸의 오브젝트를 더 켠다(파티클 수를 아끼려고 공통 부분을 나눠 쓴다). 소리 칸이 비면 `ExplosionSounds`.
  - 땅·물 연출 오브젝트는 위(+Y)를 닿은 면의 법선으로 돌린다(물기둥·흙먼지가 똑바로 선다). 탄의 자식으로 두고 꺼 둔다(발사·회수 때 끈다).
  - 미사일은 이제 물 레이어에도 닿으면 터진다(예전엔 지형 레이어만 — 바다에 떨어지면 물속으로 들어갔다).
  - **물은 트리거까지 본다**: 씬 바다(`Water`, 레이어 4)는 SAV 기체가 뜨도록 **트리거 상자**(수면 0 ~ -200m)다(SAV_FloatScript도 트리거까지 검사). 그래서 땅·유닛은 트리거를 빼고(락온 마커 등), 물(`WaterLayers`)은 일반 콜라이더와 트리거를 모두 **따로** 검사해 가까운 쪽을 쓴다 — 물 레이어엔 바다만 있어 다른 트리거는 안 걸린다. 적용: 미사일 충돌(`ACO_Missile.CheckHit`), 폭탄·로켓·포탄 충돌(`ACO_Ordnance.Step`), CCIP 낙하 지점(`ACO_DFUNC_Missile.ComputeCcip`), 물보라 수면 찾기(`ACO_WaterFx.Probe`). 예전엔 모두 트리거를 빼서 수면을 지나쳐 해저에서 터지고 물보라가 안 나왔다. (생성기의 물 판정은 해수면 높이 검사가 같이 있어 그대로 동작한다.)
- **새 무장 자동 설치**: Bake(`ACO_SpecialWeaponCatalog.InstallForBake`)가 ① 코드에 새로 더해진 예제 정의(파일이 없고 씬의 어느 격납고 목록에도 없는 ID)를 만들고 ② 기체 특수무장 슬롯에 없는 모듈을 넣고 ③ 격납고 목록을 맞춘다. 일부러 지운 예제는 격납고 목록에 ID가 남아 다시 만들지 않는다. 메뉴 `ACO → Bake NPC References`가 다시 보인다(예전엔 메뉴 표시가 매개변수 있는 함수에 붙어 있어 메뉴가 등록되지 않았다).
- **상점 구매 버튼**(`ACO_Shop`): 강화·소모품 줄을 누르면 고르기만 하고(줄 강조), 아래 구매 버튼(`BuyButton`, 버튼 동작 5 = 상점 구매)에 "BUY 이름 LV3  4,000 CR"이 뜬다 — 눌러야 산다. 고른 줄은 남아 있어 다음 단계는 구매 버튼만 다시 누르면 된다. 탭을 바꾸면 고른 줄이 풀린다. 구매 버튼이 없는 예전 격납고 프리팹이면 줄을 누르자마자 산다(그대로 동작).

### 6-55. SCM (Stand-off Cluster Missile) — 클러스터 미사일

- **역할**: 넓은 지역 제압. 호송대·기지·상륙 지점처럼 모인 표적용. 단일 표적엔 LAGM이 낫다. 격납고 가격 14000, 정렬 58(LASM 다음), 강화는 특수 대지 탭.
- **성능**(`ApplySCM`): 락온 6km·30도·2초, 표적 1개, 슬롯 2 / 8발 / 14초, 느리다(최고 550m/s, 선회 60, 수명 30초), 시커 180도(올라가는 동안 표적을 놓치지 않게). 자탄마다 피해 110 / 범위 30m(가장자리 40%) — 무장 `Damage`·`SplashRadius`라 강화가 자탄마다 적용된다.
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

### 6-83. 스로틀 위치 표시, 지상 기어 잠금, 갑판 택싱 제한

- **스로틀 위치**: 엔진 출력 막대 왼쪽의 `>`가 `ThrottleInput`(목표 출력)을 가리킨다. 막대는 실제 출력이라 `>`를 뒤따라간다. 조종사에게만 보인다.
- **지상 기어 잠금**: `ACO_VehicleAutomation`이 `Taxiing` 동안 `DFUNC_Gear.DisableGearToggle`을 올린다. 갑판뿐 아니라 모든 지면에 적용한다. SAV의 `AllowToggleGrounded`를 끄면 동체 착륙 뒤 기어를 내릴 수 없어(지면 레이 검사) 쓰지 않았다.
- **갑판 택싱 제한**: 갑판(`ACO_PlayerProgress.SafeZones`) 위에 닿아 있고 `DeckTaxiSpeed`(2.6m/s, 약 5kt — 사용자 요청으로 낮춤, 예전 10m/s · 약 19kt, Setup Check `deck-taxi-5kt-1`) 이하이면 제한이 걸려 `FixedUpdate`에서 수평 속도를 그 값으로 묶는다. FA-18의 충돌 사망 속도(30m/s) 아래이고, 스로틀은 건드리지 않아 `>`와 조종사 입력이 그대로 남는다. `ThrottleOverride`는 `PlayerThrottle`까지 덮어써서 쓰지 않았다.
- **걸리지 않는 경우**: 캐터펄트에 걸린 동안, 제한보다 빠른 채로 갑판에 닿은 경우(착함 실패 뒤 재이륙), 비행장 활주로. 갑판에서 활주 이륙은 할 수 없고 캐터펄트로만 뜬다.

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

### 6-96. 격납고 OTHER 탭

- **탭**: 강화 탭에 OTHER를 더해 GUN DAMAGE를 AIRFRAME에서 옮겼다. 탭은 AIRFRAME, MISSILE, SP. AAM, SP. AGM, SP. BOMB, OTHER, ITEMS 순이다. **바뀜(6-142)**: 안정성을 빼 AIRFRAME에 자리가 나서 GUN DAMAGE를 AIRFRAME(6번째 줄)으로 되돌리고, OTHER 자리는 SUPPORT 탭(지원 호출권 구매, `ACO_Shop.TAB_SUPPORT` = `CAT_SUPPORT` 5, 강화 항목 0개)이 됐다.
- **ITEMS**: 소모품 탭의 화면 이름을 SUPPLY에서 바꿨다. 구매한 항목은 EQUIPPED로 표시한다. 코드 상수 `TAB_SUPPLY`는 그대로다.
- **탭 설명**: 탭 아래에 설명 한 줄(`ACO_Shop.TabInfoText`)을 둔다. 강화 탭은 내용을, ITEMS는 한 미션용임을 알린다. 글자는 `ACO_Shop._tabInfo`에 있고, 자리를 내려고 줄 간격을 110에서 100으로 줄였다.
- **저장**: 항목 번호 `UP_GUN` 5와 저장 ID `gun_damage`는 그대로다. `_categoryStarts`, `_categoryLengths`가 탭을 나누므로 강화 레벨과 효과는 바뀌지 않는다.
- **이름**: 탭 이름은 씬 값이 아니라 코드에 둔다. 씬에 옛 5칸 값이 남아 있어도 영향이 없다.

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

### 6-124. MMP(마이크로미사일 포드) 특수무장

- **무장**(`ACO_Special_MMP`, `ApplyMMP`): 공중·지상 표적(레이어 29·30)을 8개까지 락온(0.8초씩, 3.5km·40도). 쏘면 장전된 16발이 `SalvoInterval` 0.07초 간격으로 락온한 표적들에 차례로 나뉘어 나간다(`OneMissilePerTarget` 끔 — 8개면 2발씩, 1개면 16발). 한 발은 피해 60, 범위 8m, 근접 8m, 속력 800, 선회 140. 16슬롯 / 64발 / 15초. 락온 없이는 쏘지 않는다. 강화를 받지 않고(`UpgradeFamily` None — 16발이 모두 강화되면 너무 세다) 격납고 분류는 OTHER(`mmp-other-1`).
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

### 6-189. 기체 프리팹의 non-convex MeshCollider 정리
- **문제**: 플레이 모드마다 "Non-convex MeshCollider with non-kinematic Rigidbody" 오류(`ACO_Marks/Marks/Kills_R`). FA-18E 프리팹에 히트박스(동체 · 날개 convex 9개, 레이어 17) 말고 non-convex MeshCollider가 37개 있었다 — 특수무장 외형(`WeaponVis` 파일런 · 포드) 32, 기체 표시(`ACO_Marks` 이름 · 선체번호 · 킬마크) 5. 데칼 스튜디오 미리보기 외형(데칼 건 조준용 콜라이더가 붙어 있다)을 복사해 넣으면서 따라 들어온 것.
- **영향**: 내 기체(오너, non-kinematic)에선 Unity가 무시하고 오류만 남긴다. 남의 기체(SAV가 kinematic으로 둔다)에선 실제 충돌체가 되어 화면마다 기체 충돌 모양이 달랐다(대부분 레이어 0 — 레이어 0을 보는 레이캐스트에 걸릴 수 있었다).
- **처리**: 지웠다(히트박스는 그대로). 다시 복사해 넣어도 Setup Check가 경고하고 [고치기]가 지운다(`ACO_PrefabTuning.PlayerAircraftNonConvexColliders` · `RemovePlayerAircraftNonConvexColliders` — 씬 플레이어 기체의 프리팹에서 Rigidbody 아래 non-convex MeshCollider). 데칼 스튜디오 샘플(`PreviewRoot`)의 콜라이더는 그대로.
- 같이 확인한 것: 플레이 시작 때 한 번 나는 `IsNetworkingSupported cannot be changed` 예외는 ClientSim 자기 오브젝트(`InputController`)가 SDK의 씬 초기화보다 먼저 초기화돼서 난다 — 씬 UdonBehaviour는 모두 네트워크 설정이 켜진 뒤라(2,750개 확인) 월드에는 영향이 없고 VRChat에선 나지 않는다. 고치지 않는다.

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

### 6-216. 갑판 택싱 10노트 (`ACO_VehicleAutomation.DeckTaxiSpeed` 5.14, Setup Check `deck-taxi-10kt-1`)
- 사용자 요청("항모 택싱속도 10노트로 바꿔주고"). 6-83의 갑판 택싱 제한 2.6m/s(약 5노트) → 5.14m/s(10노트). 스크립트 기본값 · 튜닝 상수(`ACO_PrefabTuning.DeckTaxiSpeed`)도 같이. 플레이어 기체 프리팹(FA-18E Main_ACO)에 넣었고 씬 기체 4대가 따라온다(덮어쓴 값 없음).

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

### 6-242. 캐터펄트 JBD가 올라간 채로 남던 것
- 사용자 지적("캐터펄트의 JBD가 올라간 채로 보이는 경우가 있다"): JBD는 그 캐터펄트에 걸린 기체(`OnCatapult`)가 있는 동안 올라간다. 걸린 채 폭발하면 SFEXT_O_Explode(조종사 화면)만 걸림을 풀어, 다른 사람 화면에서는 계속 걸림 → JBD가 올라간 채. 사출 끝의 풀림 알림(CatapultLockOff)을 놓쳐도 같다.
- 고침:
  - `ACO_DFUNC_Catapult`: SFEXT_G_Explode · SFEXT_G_RespawnButton(모든 화면)에서 걸려 있으면 CatapultLockOff.
  - `ACO_CatapultCrew.UpdateJbd`: 사출 시작 뒤 `JbdLaunchHold`(5초)가 지나거나, 사출 전에 기체가 걸림 반경 × 2(16m)보다 멀어지면(텔레포트 · 리스폰) 알림이 없어도 내린다. 정상 사출은 그대로(알림이 먼저 와서 내려간다).

### 6-243. 특수무장이 기총과 같이 발사되던 것
- 사용자 지적("특수무장이 기총이랑 동시 발사되는 경우가 있다"): 기총(DFUNC_Gun)과 특수무장 슬롯(`ACO_DFUNC_Special`)은 같은 오른쪽 다이얼. SAV는 내릴 때 DFUNC_Deselected를 보내지 않아(다이얼 선택만 비운다), 특수무장을 선택한 채 내리면 슬롯의 `_selected`가 남았다. 격납고에서 특수무장을 바꿔 다시 타면 탑승 때 `Equip()`이 그 값을 보고 새 모듈에 DFUNC_Selected를 보내 — 다이얼은 기총인데 특수무장도 선택된 채 → 방아쇠 한 번에 둘 다.
- 고침: 내릴 때(SFEXT_O_PilotExit) 선택돼 있으면 모듈에 DFUNC_Deselected를 보내고 `_selected = false`, 탈 때(SFEXT_O_PilotEnter)도 `_selected = false`로 시작 — 선택은 다이얼이 보내는 DFUNC_Selected만 따른다.

### 6-253. JBD 충돌 없앰 — 갑판에 파인 자리는 고정 바닥으로
- 사용자 요청("JBD 콜라이더 없애 주고 갑판 위를 이동하는 데 문제없게"): JBD 판(항모 모델 `JBD 1` · `JBD 2`)의 MeshCollider를 지운다 — JBD는 모양만 움직이고(6-242), 올라가 있어도 기체 · 사람이 지나간다.
- 함정: 항모 갑판 충돌(모델 `甲板` 메시)은 JBD 자리가 약 1m 파여 있었다(갑판 21.41 · 바닥 20.43, 약 13.4 × 6.2m — 지금까지는 JBD 판 충돌(윗면 21.44)이 덮고 있었다). 충돌만 지우면 바퀴 · 발이 빠진다. 그래서 갑판 높이에 맞춘 납작한 상자 충돌(`JBD 1 Floor` · `JBD 2 Floor`, 두께 0.3m, 가장자리 0.1m씩 갑판에 걸침, 갑판과 같은 레이어)을 JBD와 같은 부모(항모 모델)에 둔다 — 항모와 함께 움직인다. 내려간 JBD는 바닥보다 3cm 위에 그려져 겉보기는 그대로.
- 적용: Setup Check '갑판 요원'이 "JBD 충돌 남음" · "JBD 자리 바닥 없음"을 보고 [고치기](`ACO_SceneBaker.InstallCatapultCrew` → `BakeJbd` → `FixJbdCollision`): 바닥이 없으면 JBD 충돌을 잠깐 끄고 판 둘레(판 크기 + 1.5m)를 0.1m 간격으로 내려 쏴 둘레 갑판보다 0.3m 넘게 낮은 칸을 감싸는 상자를 만든 뒤 JBD와 자식의 충돌을 지운다. 바닥을 못 만들면 충돌을 남긴다(빠지는 것보다 낫다). 여러 번 눌러도 같다.

### 6-254. LAUNCH 직후 기체가 앞으로 밀려 나가던 것 — 엔진 출력 · 속도 지우기, 기어 즉시 내리기
- 사용자 지적("물에 빠진 비행기를 같은 사람이 LAUNCH로 다시 탔을 때 스폰하자마자 앞으로 날아간다 … 공중에서 가속을 넣은 채 내린 뒤에도 생길 수 있다"): SAV는 내릴 때(EngineOffOnExit) 엔진만 끄고 스로틀 입력만 0으로 한다 — 엔진 출력(`EngineOutput`)은 꺼진 뒤 천천히 줄어(F/A-18: AccelerationResponse 2.5 × EngineSpoolDownSpeedMulti 0.1 → 반감기 약 4초) 그동안 추력이 남는다. LAUNCH(`ACO_GameFlow._LaunchMove`)는 SAV 리스폰을 거치지 않고 갑판으로 옮겨 속도만 0으로 하므로 남은 출력이 그대로 — 격추 · 탈출 5초 뒤 격납고로 와서 바로 누르면 출력이 수십 %. 탈 때 SAV가 엔진을 다시 켜면 그 출력에서 줄어들며 밀어낸다. 또 LAUNCH는 기어를 내리지 않아, 기어를 올린 채 내린 기체는 기어가 접힌 채 갑판에 놓였다(SAV는 기어가 올라가 있으면 땅 감지를 꺼 공중으로 보고, ACO 갑판 택싱 제한도 걸리지 않는다).
- 고침(`ACO_VehicleAutomation.SFEXT_O_VehicleTeleported` — LAUNCH가 옮긴 직후 보내는 신호, 오너 화면): 조종사가 타고 있지 않으면 엔진 출력 · 스로틀 입력 · 조종사 스로틀 0, SAV `CurrentVel` · `LastFrameVel` 0(탈 때 SAV가 기체 속도를 CurrentVel로 덮어쓴다), 강체 속도 · 회전 속도 0, 애프터버너가 켜져 있으면 모두의 화면에서 끔(`SetAfterburnerOff`), 기어가 올라가 있으면 모두의 화면에서 즉시 내림(DFUNC_Gear의 리스폰 처리 — `SetGearDown` + `instantgeardown`). 연료 · 체력 · 탄약은 그대로(LAUNCH는 리스폰이 아니다). 엔진 출력은 동기화 값이라 다른 화면의 소리 · 불꽃도 따라온다.

### 6-257. 기총 탄약 강화 — 최대 5배
- 사용자 요청("기총 탄약량 강화도 넣어 줘, 최대 5배 정도"): 상점 기체(AIRFRAME) 탭에 기관포 탄약량 · GUN AMMO CAPACITY(저장 ID `gun_ammo`, 항목 6 — 기총 피해 바로 뒤)를 더한다. 단계당 +40%, 10단계 ×5. 1단계 1200크레딧(기총 피해 1500보다 조금 싸게), 단계 가격은 다른 항목과 같은 배수(LevelCostScale).
- 항목 번호가 하나씩 밀린다(일반 미사일 7~13, 특수 대공 14~20, 특수 대지 21~26, 특수 폭탄 27~30, UPGRADE_COUNT 31). 저장은 고정 ID라 기존 기록은 그대로. 씬의 강화 배열(이름 · 배수 · 가격)은 Setup Check가 수 불일치를 보고 기본값으로 다시 넣고, Bake가 상점 아이콘을 다시 채운다(기총 탄약 = 새 `aco_icon_gun_ammo` — 탄띠로 묶인 기관포탄 세 발 + 더하기, `Tools/aco_icons.py`의 `i_gun_ammo`. 미사일 탄수 ammo 아이콘은 미사일 세 발이라 헷갈려서 따로 그렸다). 기체 탭은 7줄 — 상점 줄 수(MAX_CATEGORY_LENGTH 7) 안이라 패널은 그대로.
- 적용(`ACO_VehicleUpgrades`, 조종사 화면 — 탑승할 때 · 내릴 때): SAV 기총(DFUNC_Gun — Bake가 `Guns`에 넣는다)의 사격 가능 시간(`FullGunAmmoInSeconds`, F/A-18 12초)을 × 배수. 남은 탄은 같은 비율로(가득이면 가득), 내리면 원래 시간으로. SAV가 시작할 때 계산해 두는 재보급 속도(`reloadspeed`)와 탄 막대 눈금(`FullGunAmmoDivider`)도 같이. 리스폰 · 격추 · 급유 드론 재보급은 SAV가 늘어난 최대치로 채운다. HUD 기총 탄 수(사격 시간 × 발사 속도)도 그대로 따라 늘어난다.

### 6-258. 가디언 드론 요격 강화 — 거의 미사일 면역, 레일건은 못 막음
- 사용자 지적("가디언 드론 성능을 좀 높이자, 거의 미사일 면역이 될 정도로. 유료치곤 성능이 별로 … 레일건 탄은 아주 빠르니까 레일건은 요격 못 할 정도로"): 예전(6-143)은 반응 0.4초 + 격추 0.8초 뒤 2초 쉼이라 약 2.8초에 한 발 — 연달아 두 발이면 둘째가 뚫렸다.
- 값(가디언 프리팹의 `ACO_AAGunSite` — Setup Check 튜닝 guardian-intercept-2, 빌더 `ACO_PrefabBuilder.Guardian*`(ACO_SupportBuilder.cs)도): 반응 0.1초, 격추 0.45초, 쉼 0초, 사거리 1200 → 1500m(미사일이 CIWS를 찾는 거리 1700m 안). 방어 반경 60m · 가격 8,000 · 90초 · 쿨타임 150초는 그대로.
- 레일건은 따로 막지 않는다 — 속도로 갈린다: 레일건 탄(LUNA · MR. S, 4000m/s)은 사거리 1500m를 0.375초에 지나 격추(0.45초, 쉬다 처음이면 0.55초)를 못 채운다. 일반 미사일 600m/s는 사거리 안 2.5초 동안 5발, VLS 900m/s 3발, VLS+ 1200m/s 2발까지. 랜스 소형 레일건은 포탄(요격 대상 아님)이라 원래 못 막는다. 폭탄 · 로켓 · 기총도 그대로 못 막는다.

### 6-259. 발함 지휘소 뚜껑 충돌 없앰
- 사용자 지적("캐터펄트 사이 조작하는 장소에 콜라이더가 있어서 걸리면 공중에 뜬 걸로 인식돼 10노트 이상으로 가속된다"): 두 캐터펄트 사이 발함 지휘소(항모 모델 `発艦指揮所`, MeshCollider)는 갑판 위로 테두리 턱 · 돔이 약 0.95m 솟아, 바퀴가 걸려 뜨면 SAV가 공중(Taxiing 아님)으로 보고 갑판 택싱 제한(6-216 — 땅에 닿아 있을 때만)이 풀렸다. 풀린 뒤 제한 속도보다 빨라진 채 내려앉으면 다시 걸리지 않는다(착함 실패 뒤 다시 뜨게 둔 규칙).
- 사용자 결정("뚜껑 쪽만 콜라이더 지워 줘"): 충돌 메시를 둘레 갑판 높이(21.41)에서 잘라 아래(구덩이 벽)만 남긴 메시(`Generated/ACO_LaunchBubbleCollider.asset`)로 바꾼다 — 원본 FBX는 그대로. 겉모습(돔)은 그대로라 기체가 돔을 통과해 지나간다.
- 적용: Setup Check '갑판 요원'이 "발함 지휘소 뚜껑 충돌 남음"을 보고 [고치기](`ACO_SceneBaker.InstallCatapultCrew` → `RemoveLaunchBubbleLid`). 걸치는 삼각형은 갑판 높이에서 자른다(한 평면 Sutherland–Hodgman).
- 구덩이 바닥(사용자: "워크스루 레이어가 아니라 디폴트 레이어로 덮자"): 뚜껑이 없어져 열린 지휘소 아래 구덩이(약 2 × 4.5m · 깊이 3m)를 갑판 높이의 납작한 상자 충돌(`発艦指揮所 Floor`, 두께 0.3m, 가장자리 0.1m씩 갑판에 걸침, 갑판과 같은 Default 레이어 — JBD 자리 바닥 6-253과 같은 방식)로 덮는다. 워크스루 레이어는 SAV 땅 감지 레이(Default · Environment)에 안 잡혀 그 위에선 공중으로 판정되므로 쓰지 않았다. Setup Check '갑판 요원' "발함 지휘소 구덩이 바닥 없음" → [고치기](`FillLaunchBubblePit`).
- 탑승자 전용(사용자: "기체에 탑승한 유저만 디폴트 레이어로 보이게"): 바닥에 `ACO_PilotOnlyColliders`(동기화 없음 — 화면마다)를 붙여, 기체를 조종 중인 사람 화면에서만 충돌을 켠다. 기체 물리는 소유자(조종사) 화면에서만 계산되므로 다른 화면은 바닥이 없어도 기체가 빠지지 않는다. 걸어 다니는 사람은 구덩이(지휘소 자리)로 내려간다.
  - 탈 때 · 내릴 때는 `ACO_VehicleAutomation`이 이벤트로 바로 알린다(`SetLocalPiloting`). 걸어 다니는 동안만 0.5초마다(내린 순간에는 바로) 내가 소유한 플레이어 기체가 15m 안에 있는지 보고, 있으면 켜 둔다 — 지휘소 위에서 내린 빈 기체가 내 화면에서 빠지지 않게(그동안은 나만 구덩이에 못 들어간다).
  - Setup Check "발함 지휘소 바닥이 탑승자 전용이 아님" → [고치기](`MakeLaunchBubbleFloorPilotOnly`), 기체 자동화 · 플레이어 기체 목록 연결은 Bake(`BakePilotOnly`).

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
- CCAA(대에이스): 락온 2.5 → 1.5초(풀업 1.0초), 선회 70 → 90(풀업 135). 대가는 좁은 락온 각도 30도와 장전 12초. 플레어 · MR. S 태양 · SHADE 코브라 미끼에 안 속는 것은 그대로.
- 적용: Setup Check 튜닝 aam-balance-1(F/A-18 프리팹 Module_LAAM · HVAA · CCAA와 특수무장 정의 프리팹 — 새 기체에 설치할 때 복제되는 원본 · 설명, 씬이 덮어쓴 MaxSpeed · Acceleration · TurnRate · LockTime은 지움), 카탈로그 프리셋(`ACO_SpecialWeaponCatalog.Laam* · HvaaAccel · Ccaa*` — 세 무장의 다른 값도 실제 기체 값에 맞춤: LAAM 락온 7km, HVAA 피해 200 · 24발, CCAA 20발), 설명 글자(wpn.LAAM · wpn.HVAA · wpn.CCAA).

### 6-263. FLAK 피해 상향 · 특수무장 정의 프리팹을 기체 값으로
- FLAK: 피해 30 → 50(사용자 "50으로 가자"). 신관(적기 마커 중심 100m)이 반경 안에 드는 첫 순간 터지므로 거의 늘 범위(150m) 가장자리 약 95m에서 터져 표시 피해의 약 절반이 들어간다(MinSplashFraction 0.2). 기본 약 25/발 — 전투기(200) 8발, 에이스(600) 24발, 총 약 1,350(54발, ADAM 1,200과 비슷), 지속 약 50/초. 풀업 약 62/발 · 108발 · 약 250/초 — 무유도라 기동하는 에이스엔 실제로 절반쯤이어서 CCAA(풀업 약 167/초, 플레어 무시) 근처, 대에이스 주력은 CCAA로 남는다. 플레어와 무관한 것은 그대로.
- 특수무장 정의 프리팹(`SpecialWeapons/ACO_Special_*` — 새 기체에 설치할 때 복제되는 원본): 그동안 튜닝 항목이 기체(F/A-18) 프리팹만 바꿔 정의에 옛 값이 남아 있었다(19개 무장, 예: HVAA 최고 속도 800 · 피해 130, FLAK 피해 90 · 신관 12m, LGB 150 · 24발). 사용자 "수정사항들 무장 프리팹에도 적용해 줘"로 정의의 숫자 · 켜기 · 선택 값을 기체 모듈과 같게 맞췄다(참조 · 레이어 마스크는 그대로). 기준은 기체 값.
- 적용: Setup Check 튜닝 flak-damage-1(기체 Module_FLAK, 씬 덮어쓴 값 지움), weapon-defs-sync-1(`ACO_PrefabTuning.SyncWeaponDefsFromAircraft` — 다시 맞출 땐 새 ID로 같은 함수), 카탈로그 FLAK 프리셋을 실제 값으로(50 · 54발 · 신관 100m · 범위 150m · 가장자리 0.2).
- 남은 것(6-263): 카탈로그 프리셋(예제를 다시 만들 때 쓰는 값)은 오늘 손본 무장(RKT · LGB · LGR · LAAM · HVAA · CCAA · FLAK) 말고는 아직 옛 값이다 — 예제를 다시 만들면 정의가 옛 값으로 돌아가므로 다시 만든 뒤엔 weapon-defs-sync를 새 ID로 한 번 더.

### 6-264. 캐노피 앞 프레임 손잡이 · 거울 붙이기(6-195 보완)
- 사용자 지적: 조종석 캐노피 앞 프레임 안쪽의 손잡이(좌우 C자 손잡이)가 공중에 떠 있다. 원본 모델에선 손잡이 팔 끝이 프레임 안쪽 면에 박혀 있다.
- 원인: 6-195의 프레임 안쪽 깊이 줄이기(×0.4)가 안쪽 면을 바깥쪽(유리 쪽)으로 크게 옮기는데, 작은 덩어리(손잡이 2 · 거울 3)는 자기 가장 바깥 정점 — 프레임 속에 박힌 끝이라 바깥면 근처, 변위가 작다 — 의 변위로 옮겨져 안쪽 면과 벌어졌다.
- 고침(`ACO_CanopyThin.GlueParts`, Canopy.E만, 프레임 면에 3mm 안으로 직접 닿은 덩어리만 — 손잡이 2 · 옆 거울 2. 가운데 거울은 면에서 약 7mm 떨어져 매달린 모양이라 붙이면 오히려 벌어져 예전 방식 그대로): 덩어리 정점 둘레 2cm 안의 프레임 면 점 중 안쪽 면(단면 중심에서 가장 가까운 점 + 5mm)의 변위(모으기 · 올리기 · 깊이 줄이기 · 홈 메우기 모두 넣은 값) 평균으로 덩어리를 통째로 옮긴다 — 박힌 깊이가 원본과 같다. 바깥면을 고르지 않는 것은 박힌 끝에서 가장 가까운 면이 바깥면일 수 있어서.
- 적용: Setup Check 튜닝 canopy-thin-4(메시 다시 만들기 — 기체 프리팹 · 격납고 미리보기).

### 6-272. 플레이어 기체끼리 기총 피해 · 충돌 끄기
- 사용자 요청("건이나 무유도무기로 팀킬가능해?" → "막아줘, 그리고 가능하다면 기체끼리 충돌도 끄고싶은데").
- 조사: 무유도 폭탄 · 로켓(`ACO_Ordnance`)은 직격 · 범위 모두 `SaccTarget`(NPC 체력)에만 주고, 유도 미사일은 락온 후보(`Targets`)에 플레이어 기체가 없어 원래 팀킬이 없다. 기총만 SAV 방식(탄 파티클 → 맞은 기체 `SaccEntity.OnParticleCollision`)이라 아군 기체에 들어갔다.
- **기총**: 플레이어 기체(F/A-18E 프리팹)의 `SaccEntity.DisableBulletHitEvent`를 켠다(튜닝 `player-gun-friendly-off-1`). 플레이어 기체가 파티클로 받는 피해는 아군 기총뿐이었다 — 적 기총 · 대공포(`ACO_NPCGun`) · 레일건 · 미사일은 `WeaponDamageVehicle` 직접 피해라 그대로, 보급(`SaccResupplyTrigger`)은 트리거라 영향 없음. 적 전차 탄 파티클(보이기용)이 기체에 닿으면 SAV 기본 피해 10이 한 번 더 들어가던 것도 같이 사라진다.
- **충돌**: `ACO_VehicleUpgrades`가 탑승 중 `PlayerIgnoreInterval`(1초)마다 `PlayerIgnoreDistance`(1500m) 안의 다른 플레이어 기체(`OtherPlayerVehicles`, Bake가 채운다)와 충돌 콜라이더 쌍을 `Physics.IgnoreCollision`으로 끈다. NPC 공중 유닛과 같은 규칙 — 충돌 데미지는 조종사(오너) 화면에서 계산하므로 각자 자기 기체만 건다. 주기적으로 다시 거는 건 상대가 격추 · 부활하며 콜라이더를 껐다 켜면 무시 상태가 풀리기 때문. 기총 · 미사일 · 지형 · 갑판 충돌은 그대로.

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

### 6-281. ECM 재밍 시간 10 → 20초 (`ACO_DFUNC_Missile.EcmDuration`, 프리팹 수치 `ecm-20s-1`)
- **사용자 요청(2026-11-18)**: ECM 동작(6-81)을 묻고 "재밍시간을 20초로하자".
- 재밍 20초 · 재충전 20초(그대로) — 켜진 시간이 한 주기(40초)의 절반. 반경 5km · 미사일 1초 차단 · 대공포 흔들림 3배 · CIWS 1.5배는 그대로.
- 바꾼 곳: 플레이어 기체 프리팹(`FA-18E Main_ACO`)의 `Module_ECM`, 특수무장 정의 `ACO_Special_ECM`, 예제 생성(`ACO_SpecialWeaponCatalog.ApplyECM` → `ACO_PrefabTuning.EcmDuration`), 스크립트 기본값. 씬 기체 4대의 덮어쓴 값은 지웠다.
- **중복 정리**: 씬 기체 (1) · (2) · (3)에는 프리팹에 없는 `Module_ECM`이 하나씩 더 있다(`ACO_SpecialWeapon` 아래 21번째 — 다이얼 목록 `ACO_DFUNC_Special.Modules`에는 없고 `ACO_VehicleUpgrades.Weapons`에만 걸려 있어 쓰이지 않는다, 값은 10초 그대로) → 사용자 "정리해줘": 씬에서 추가된 오브젝트라 프리팹 쪽으로 되돌려(RevertAddedGameObject) 지우고, 강화 목록 덮어쓰기도 되돌린 뒤 Bake — 네 기체 모두 Weapons 21 · Modules 20 · ECM 1개, 빈 참조 없음(Bake "ECM 모듈 7개 → 4개"). 이어서 같은 중복이 남긴 HUD 탄수 막대 `ACO_MissileSlotBars_Module_ECM`(1 · 2 · 3번, 씬에서 추가 · 아무도 안 가리킴)도 지웠다.
- **기체와 프리팹 차이 점검(사용자 "프리팹이랑 다른 부분", 목록 `Screenshots/jet_prefab_diff.txt`)**: 기체마다 약 4,900~5,000개 — 거의 다 Bake가 거는 씬 참조(무장 표적 · 요격 대상 · AAMTargets · NPC 목록 · 무전/경보/관전)와 기체별 의도(위치 · 이름 · SupportIndex 0~3 · 데칼 머티리얼 V1~V3), Udon 직렬화 기록. 문서로 의도를 확인한 뒤 되돌린 것: ① 1 · 2 · 3번 `ACO_Upgrades` 백킹 UdonBehaviour의 옛 공개 변수 덮어쓰기(serializedPublicVariablesBytesString · publicVariablesUnityEngineObjects 107개 — 문서에 없음, 0번엔 없음), ② 0번 `Module_MMP`의 `_syncMethod` 2(02 "동기화 방식 통일" · `ACO_SyncModeFixer` 주석의 UdonSharp 버그 흔적 — 빌드에서 맞춰진다). 되돌린 뒤 플레이 중 네 기체 모두 Weapons 21 · BodyColliders 9 · NPCFighters 47, 빈 칸 · 오류 없음. 남긴 것: 프리팹 원본 BodyColliders 28칸 중 19칸 빈 칸(씬은 Bake가 9칸으로 채운다), 캐터펄트 Crews 덮어쓰기(값은 프리팹과 같은 2명).
- HUD 잔탄 칸 `ON n`은 남은 재밍 초를 그대로 보여 준다(따로 고칠 것 없음).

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

### 6-289. 아군 편대 플레어 무전 끔 (`ACO_FlareDispenser.RadioCallout`, 프리팹 수치 `wingman-flare-quiet-1`)
- **사용자 보고(2026-11-18)**: "윙맨 공격받을 때 수송기 공격받는 대사랑 플레어 대사가 나오는 것 같은데 원인 좀 찾아줘" → 원인 설명 · 안(A 끄기 / B 전용 대사) → "그냥 지금은 윙맨 대사를 빼자".
- **원인**: 6-274에서 윙맨 플레어 장치를 아군(`Friendly`)으로 달아, 플레어를 뿌리면 무전 "아군 플레어"(EV_ALLY_FLARE)가 났다. 이 상황의 대사 둘("Missile..! Flare! Flare!", "Countermeasures away - we're evading!")은 호위 수송기용 — 화자 TRANSPORT, 수송기 목소리(`Transprot_Flare`, `Transprot_Flare2`) — 라 윙맨이 수송기처럼 들렸다. 씬 대사 표 자체는 맞다. 수송기 피격 대사("Transport under attack!" 등)는 호위 페이즈 수송기 체력이 줄 때만 나온다(윙맨과 무관).
- **수정**: 플레어 장치에 `RadioCallout`(기본 켬)을 더하고, 아군 편대(빌더 · 프리팹 · 씬 편대 10기)만 끈다. 플레어 연출 · 소리 · 미사일 유인은 그대로. 호위 수송기 · 적 플레어 대사는 그대로.
- 나중에 윙맨 전용 플레어 대사(화자 WINGMAN, 아군 목소리)를 넣으려면 새 상황을 만들고 `RadioCallout`을 다시 켠다.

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

### 6-293. CIC 고글 콜라이더 트리거 (`ACO_HUDBuilder.CicGoggles`, 고글 프리팹 판 10)
- **사용자 보고(2026-11-18)**: "탑승하는 순간 고글을 들고 있으면 콜라이더가 부딪히는 것 같던데, 고글 트리거 콜라이더로 처리 가능해?"
- 고글은 Pickup 레이어 · 키네마틱 · 중력 없음인데 콜라이더가 일반이라, 들고 기체(동적 리지드바디)에 타면 손에 든 고글이 기체 콜라이더를 밀었다.
- → 고글 BoxCollider를 트리거로. 키네마틱 · 중력 없음이라 놓아도 떨어지지 않고(전처럼 놓은 자리에 뜬다), VRChat 픽업은 트리거 콜라이더로도 잡힌다. 함 밖 금지(6-287)는 위치로 보므로 그대로.
- 같이: 조종사 시점 자리 기체 기준 위 3.66 · 앞 3.04m(6-290 추가), 업데이트 노트 11-18에 "시가지 정밀 타격 식별 거리 200 → 300m, UAV 700m" 줄(사용자 "식별 거리 업데이트 넣어줘").

### 6-295. PSM 중 조작 뒤집힘 끔 (`ACO_VehicleUpgrades.ApplyHighAlpha`)
- **사용자 보고(2026-11-19)**: "PSM 할 때 조작이 반대가 되는 것 같던데 이유가 뭘까?" → 원인 설명 → "그냥 기본적으로 뒤집히지 않게 하자".
- **원인**: SAV `SetRotInputs`는 기체가 기수 반대로 움직이면(AirVel · forward < 0 — 속도 기준 받음각 90° 넘음, 코브라를 수직 넘게 세우거나 꼬리 미끄러짐) 피치 · 요 · 롤에 `Reversing*StrengthZero`를 곱한다. 이 값은 SAV Start에서 그 축 TVC가 0이면 −`Reversing*StrengthMulti`(−2 · −2.4 · −1.6), 아니면 1로 한 번만 정한다. F/A-18E는 기본 TVC 0이라 음수로 정해졌고, 하이알파 해금(6-179)이 나중에 TVC를 켜도 이 값은 그대로라 PSM 중 받음각 90°를 넘는 순간 조작이 반대로(더 세게) 걸렸다.
- **고침**(SAV 수정 없음): 기체 강화를 적용할 때(탑승 — `ApplyHighAlpha`) 단계 · 축과 상관없이 `Reversing{Pitch,Yaw,Roll}StrengthZero`와 `…Start`(엔진을 켤 때 SAV가 되돌리는 값)를 1로(`SetProgramVariable`). 뒤로 미끄러져도 조작 방향은 그대로, 세기는 앞으로 갈 때와 같다.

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

### 6-367. 기체 도장 시안 · 가챠 아이디어 (보류 — 시안만 저장, 아직 게임에 넣지 않음)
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
- **뒤 보상(구상만, 아직 안 만듦)**: ★3 이후 — 사용자 확정 전(★2는 6-381 MSMC로 정해짐 — 처음 구상한 ★3 MMP-X를 대신).

### 6-381. 프레스티지 ★2 · 다용도 포화 미사일 캐니스터 MSMC (`ACO_SpecialWeaponCatalog.ApplyMSMC`, `ACO_PrefabBuilder.InstallMsmcCanisters` · `BuildMsmcMissile` — ACO_MsmcModel.cs, 모델 `Tools/aco_msmc_model.py` · `Tools/aco_msmc_missile.py`)
- **결정(2026-12-01 사용자)**: F-35B 무장창에 들어갈 만한 메카물 느낌의 8연장 캐니스터 — "4개는 전방, 4개는 뒤쪽에 앞쪽과 아래쪽 사이 45도" → 모델 반복(옆 폭 단차 없앰 · 하방 2연장을 앞뒤로(바닥 톱니 홈) · 폭을 2×2 셀에 맞춤 · 패트리어트 캐니스터 같은 사각 셀 · 가운데 노랑 · 검정 띠 없앰 · 정면 몸체 = 셀 묶음 크기 · 빈 관 없음 · 보관용 스키드 프레임 · 앞뒤 한 몸체(이음선 없이) · 같은 색) → "이건 mmp의 강화판" → 이름 "다용도 포화 미사일 캐니스터" = **MSMC**(Multi-purpose Saturation Missile Canister) → "역할은 나눌 필요 없어, 방식은 mmp랑 동일" → "프레스티지 2단계, 모든 기종, 발수는 mmp의 1.5배, 피해 110, 재장전 동일" → 미사일 새로(원통에 베벨, 흰 레이돔 캡 — 시커는 안 드러남) → "무장 설치할 때 스키드 프레임은 빼줘", 아이콘은 MMP 재사용, EXTRA AMMO도 받게 → "이걸로 가자" → (처음 슬롯까지 24로 했다가) "장전 막대가 아니라 총 탄약량을 1.5배".
- **성능**: MMP와 같은 방식(공중 · 지상 8표적 락온 0.8초 · 40° — 락온 거리는 5km(MMP 3.5km, 2026-12-01 사용자 "락온거리를 좀 늘리자"), 셀 축으로 사출 14m/s · 0.8초 떨어지며 표적 쪽으로 돈 뒤 점화(MMP 사출 바뀜 2026-12-01 — 위 MMP 항목), 비틀거림 30°) — 한 번에 16발(슬롯 16 — MMP와 같다) · **총 탄약 96(1.5배) · 한 발 피해 100**(MMP 60 — 처음 110, 2026-12-01 사용자 100), 재장전 15초 같음, 폭발 8m. 미사일 비행 시간 14초 · 최고 속도 900m/s · 가속도 506(MMP 7초 · 800 · 450 — 사용자 "비행시간 2배, 속도 1.5배" → "최고속도는 900으로"). 강화 없음, EXTRA AMMO 받음(MMP와 같은 규칙). 출격당 총 피해 2.5배(3,840 → 9,600).
- **얻는 법**: `PrestigeRequired = 2`, 가격 0 · 구매 불가(RGP-D와 같은 방식 — 가격 칸 "★II 필요"), 모든 기종(E · F · F-35B). 정의 `SpecialWeapons/ACO_Special_MSMC.prefab`, 순서 195(MMP 190 다음), OTHER 탭, 발사 무전 Drive(MMP와 같다), 아이콘 weapon_mmp. 프레스티지 창 ★2 보상 문구 `prestige.reward.2`, 격납고 설명 `wpn.MSMC`(3개 언어).
- **캐니스터 모델**(본체 약 2,280 · 스키드 프레임 약 2,440 삼각형, 텍스처 2048): 한 몸체 옆모습 — 꼬리 → 바닥 톱니 홈(45° 뒷벽 · 비스듬한 앞벽) → 앞 45° 면 → 낮은 앞부분(높이 0.30) → 기수. 길이 1.9 · 폭 0.30 · 높이 0.42 m. 셀 8개 = 기수 2×2(앞) + 앞 45° 면 2 + 바닥 홈 45° 면 2(앞 · 아래 45°), 한 변 11.5cm 사각 셀 + 평평한 사각 덮개(X자 홈 · 번호 — 쏴도 사라지지 않는다, 빈 관 없음). 옆 짙은 장갑판(MSMC-8 표기 · 앞쪽 FWD LAUNCH MODULE · LIFT 손잡이), 꼬리 루버 벤트, 윗면 걸이 2. 보관용 스키드 프레임은 따로(`ACO_MSMC_Frame` — 기체엔 달지 않는다: 바닥 레일 · 앞 고리 · 받침대 · 받침판 볼트 · D링 · 고무 받침, 관 굵기 1.4cm 통일, 미사일 길은 비움).
- **미사일**(576 삼각형): 지름 10.4 · 길이 42cm 원통, 꼬리 6mm · 기수 1.4cm 45° 베벨, 흰 레이돔 캡(평평한 기수 면), X자 꼬리 날개 · 앞 카나드. SRAAM 프리팹 복사(엔진 불꽃 · 궤적을 노즐로). SRAAM의 `Model` 아래 원래 미사일 메시(`Model` 캡슐 · `Mesh/AIM-9X` 3m)는 `Effects` 밑 불꽃만 빼고 지운다 — 메시만 있던 오브젝트는 통째로, `Model`은 폭발 때 끄는 목록(`DisableOnExplode`)이 가리켜 메시 컴포넌트만(2026-12-01 검토: 처음 만든 탄에 AIM-9X가 켜진 채 겹쳐 보였다 → 사용자 "안 쓰는 메시는 삭제". MMP 탄은 SRAAM에 AIM-9X가 붙기 전에 만들어져 괜찮다). F-35B는 모든 발사 모듈을 기체 방향으로 쏘지만(`LaunchVehicleForward`, 문과 같이 기우는 지점 때문) MSMC 모듈은 `KeepLaunchPointDirection`을 켜 레일 위에서도 셀 방향 그대로 — 대각 셀은 앞 · 아래 45°(2026-12-01 사용자 "35도 대각선 셀에서 나온 건 대각선으로"). 궤적(후연) 폭 25 — MMP보다 굵고 일반 미사일 50의 절반(사용자 "후연을 약간 굵게" → "25 정도로", `ACO_FxBuilder.IsSaturationMissile`).
- **기체 외형**(`InstallMsmcCanisters` — Setup Check [고치기]): WeaponVis/MSMC = MMP 묶음과 같은 파일런(pyronout.L/R) 복사 + 파일런마다 캐니스터 본체(FBX 인스턴스가 아니라 본체 메시만 — 프레임 제외). 캐니스터 축 = 기체 축, 높이는 윗면 걸이를 파일런 바닥에 2.8cm 겹치게, 앞뒤 · 좌우는 MMP 포드 가운데에(걸이 기준이면 파일런 앞으로 0.4m 나갔다). 셀 발사 지점 `MSMC_Launch_0~7`(앞 = 셀 축), 모듈 LaunchPoints = 두 캐니스터 번갈아 16개(슬롯 16과 1:1), EjectDirection (0,0,1) · LaunchVehicleForward 끔 — 탄이 셀 방향으로 나온다. 격납고 미리보기 기체(씬 복사본)에도 같은 묶음(발사 지점 없이). F-35B는 레일 무장(`RailGroups`에 MSMC) — 복사본 캐니스터의 셀 지점에서 쏜다. 도장 설치가 새 파일런을 칠한다.
- **HUD**: 장전 막대 16칸(MMP와 같다 — 한때 24칸으로 늘렸다가 되돌림, FlightHud 판 9).
