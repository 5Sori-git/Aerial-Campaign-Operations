# 미션·페이즈 — 생성기·진행·페이즈 모듈·게임 흐름·점수·실패

> 설계 문서의 한 분야. 목차·작성 규칙은 `Docs/DESIGN.md`. 절 번호는 예전 DESIGN.md 그대로(코드 주석의 "DESIGN.md 6-xx"가 가리키는 번호).

분류: 생성기·배치 / 미션 진행·페이즈 관리 / 페이즈 모듈 / 게임 흐름·출격 / 점수·랭크·실패

각 분류는 설계 절 다음에 **수정 기록**(버그 고침 · 값 조정 · 정리)을 둔다. 다른 분야에도 통하는 교훈은 [공통 설계 규칙](00_common.md)에 모았다.

## 생성기·배치

### 6-2. 미션 생성기 ✅ (`ACO_MissionGenerator`)

- **풀 유닛의 SaccTarget 애니메이터**: `Target.controller`의 normal 상태는 클립 없이 Write Defaults로 되살리므로, 격추된 채 꺼졌다가 다시 켜지면 애니메이터가 다시 바인딩하며 파괴된 모습(모델 끔·파괴 모델 켬·락온 표적 끔)을 기본값으로 잡아 부활해도 락온이 안 됐다. Bake(`BakeTargetAnimators`)와 NPC 프리팹 빌더가 SaccTarget 애니메이터의 **Keep Animator State On Disable**을 켠다. 또 부활 때의 `SaccTarget.RespawnTarget()`은 2프레임 뒤에 부른다(막 켠 SaccTarget은 Start 전이라 예외로 멈춘다).

- **스폰 = 풀 재배치.** SAV가 `AAMTargets`를 빌드 때 굽기 때문에(2.3) 런타임 생성 유닛은 락온이 안 된다. `UnitPoolRoot`(비면 생성기 자신) 아래에 NPC를 넉넉히 미리 배치해 두면 빌드 시(또는 `ACO → Bake NPC References`) `Fighters`/`GroundUnits`로 수집된다. 풀 유닛은 씬에서 켜 두든 꺼 두든 된다(2026-12-03 현행화 — 지금 씬은 166기 중 NPC_8294 8기만 켜져 있고 나머지는 꺼짐). 켜진 유닛은 `HidePoolOnStart`가 2프레임 뒤 숨기고, `AddPoolUnits`([고치기])는 꺼서 넣는다. 꺼진 채 처음 켜지면 Start가 그때 돌아 최대 체력을 늦게 잡던 문제는 Bake가 굽는 `BaseHealth`(6-249)로 막는다.
- **흐름**: 월드에 들어오면 모든 클라이언트가 풀 유닛을 숨긴다(`HidePoolOnStart`, 유닛 Start 이후 2프레임) → 게임 진행이 브리핑 미리 배치(`RequestPreviewDeploy`) · 미션 시작(`RequestStartMission()`) → 전체 배치(배경 병력) → 미션 관리자가 페이즈마다 목표 배치 · 목표 지점 증원(`ReinforceAt`). 이미 배치를 받은 유닛은 숨기지 않으므로 늦게 들어와도 안전하다. 숨김 전 2프레임 동안은 편집기 배치 위치에 보일 수 있으니 풀은 눈에 안 띄는 곳에 모아 둔다.
- **진입점** (누구나 호출 → 오너가 실행):
  - `RequestStartMission()` — 풀 전체 부활 + 전체 배치 = 배경 병력만(지상 그룹 `BackgroundGround`, 함대 `BackgroundShipGroups`, 전차 순찰 `BackgroundTankPlatoons`, 전투기 `BackgroundFighters`) — 고가치 표적은 페이즈가 배치한다(6-4). 같은 지형에 미리 배치가 있으면 그 배치를 그대로 확정하고, 지형은 다시 만들지 않는다(6-188).
  - `RequestReinforceAt(목표, 지상 수, 전투기 수, 베테랑 · 에이스 확률)`(미션 관리자) — **파괴된**(SaccTarget `Health <= 0`) 지상 유닛/전투기 중 일부만 같은 규칙으로 목표 근처에 다시 배치(고가치 표적은 제외). 살아 있는 유닛은 그대로. `ReinforceAlsoUsesUnused`면 모자랄 때 꺼져 있던 풀 유닛도 쓴다.
- **권한/동기화**: 오너(기본 인스턴스 마스터)만 배치를 정한다. 유닛별 배열(사용 여부·위치·회전·집결 지점) + **배치 번호(serial)·배치 시각**을 Manual 동기화하고, 각 클라이언트는 serial이 바뀐 유닛만 적용한다 — 부분 재배치가 다른 유닛을 건드리지 않는 이유. 지상 유닛은 위치 동기화가 없으므로 이 배열이 곧 위치다. 늦게 들어온 클라이언트는 **자기가 들어오기 전에 배치된 유닛은 위치만** 맞추고 부활시키지 않는다(유닛별 배치 시각 vs 입장 시각) — 생사는 SaccTarget 체력 동기화가 맞춘다. 늦게 들어온 경우 유닛 Start 이후에 적용하려고 2프레임 늦춘다.
- **동기화 방식 통일**: VRChat은 GameObject 단위로 직렬화하므로, 한 오브젝트의 UdonBehaviour는 모두 같은 방식이어야 한다. SaccTarget/AI(Manual) 옆의 SaccEntity·ACO_StaticTarget 같은 NoVariableSync 컴포넌트가 Continuous로 남으면 오브젝트 전체가 4Hz 비신뢰 전송이 되어, 혼잡할 때 상태가 1~2초 늦게 도착한다(전투기가 튀던 원인). `ACO_SyncModeFixer`가 빌드 직전과 프리팹 생성 시 자동으로 Manual로 맞추고, 메뉴 `ACO/Fix Sync Modes (Scene + Prefabs)`로도 실행할 수 있다. 애드온 컴포넌트가 없는 오브젝트(SAV 기체)는 건드리지 않는다. **에디터 씬만 고쳐서는 안 된다**: UdonSharp의 `UpdateSyncModes`(씬 열기·플레이 모드 전환·빌드 후 정리 때 실행)는 옆에 Manual이 있어도 이미 Manual인 NoVariableSync 컴포넌트를 Continuous로 바꾸는 버그가 있다(else-if 조건). 그래서 실행할 때마다 Manual ↔ Continuous를 오가고, `SyncMethod` 설정자가 같은 오브젝트의 다른 UdonBehaviour까지 같은 값으로 바꾼다. 그래서 빌드되는 씬 사본에 마지막으로(`[PostProcessScene(1000)]`, UdonSharp 다음) 다시 맞춘다. 저장된 씬이 어느 쪽이든 빌드 결과는 Manual이다.
- **네트워크 ID 구성**: 씬 디스크립터는 네트워크 오브젝트마다 컴포넌트 구성을 저장한다. 프리팹에 UdonBehaviour를 더하면(예: 전투기에 `ACO_NPCFighterNet`) 빌드가 "Failed to assign network IDs"(IncompatibleTypes)로 멈춘다. `ACO_NetworkIDFixer`가 빌드 직전에 애드온 오브젝트만 ID는 그대로 두고 구성을 갱신한다(ClientSim·Network ID Utility와 같은 방식). 메뉴: `ACO/Fix Network IDs (after prefab changes)`.
  - **동기화 크기 줄이기**(늦게 들어온 사람에게 한꺼번에 가는 양 — 오너 업로드가 몰린다): 회전은 전부 방위뿐이라 `ushort`(0~65535 = 0~360°, 0.0055° 단위 — 함선의 "정수+0.5도" 방위도 정수 부분이 유지됨), 배치 번호 `byte`(같은지만 비교, 256번째에 한 바퀴), 태그/편대 코드/콘보이 행렬 거리/전차 앞선 거리 `short`(편대 코드 = 기함코드 × 16 + 슬롯, `LEADER_HVT` 1000 — 지상 풀·고가치 표적 각 1000 미만), 경유점 수 `byte`, 전차 항로는 수평 `Vector2`(높이는 전차가 `GroundRayHeight` 5000m에서 쏜 Raycast로 잰다). 유닛당 약 49 → 28바이트, 생성기 전체 약 5KB → 3KB대(40대/16기/전차 15 기준 추정).
  - **적용 나누기**: 바뀐 유닛 적용(스폰/숨김)은 한 프레임에 `ApplyPerFrame`(25)대까지, 나머지는 다음 프레임에 이어서 — 늦게 들어온 클라이언트(100여 대를 한 번에 받음)와 오너의 큰 배치(미션 시작)의 순간 끊김을 나눈다. 적용 전 유닛은 아직 부활 전이라 체력 0으로 보여도 "살아 있는 걸 본 뒤 파괴"가 아니므로 격추로 세지 않는다.
- **지상**: 공역 안 무작위 중심 → `RaycastHeight`에서 아래로 Raycast(`GroundLayers`). 공역 밖·안전지대(콜라이더 바운딩 박스 + `SafeZoneMargin` 5km)·급경사(`MaxGroundSlope`)·너무 낮음(`MinGroundHeight`)이면 다시. 그룹 4~8대: 콘보이(진행 방향 일렬, `ConvoySpacing`, 같은 방향) 또는 부대(반경 `ClusterRadius`, 최소 간격 `MinUnitSpacing`, 무작위 방향). 유닛마다 지면을 다시 잰다. 자리를 못 찾으면 3번 더 시도 후 남은 유닛은 이번 미션에서 끈다.
- **안전지대 여유** `SafeZoneMargin` **5km**(지상 유닛과 적 함선 공통, 예전 기본 500m는 Bake가 5km로): 안전지대(콜라이더 바운딩 박스) 경계에서 이만큼 밖에만 놓는다 — 항모·기지에서 막 이륙한 기체가 대공 무기에 바로 잡히지 않게. 적 함선(전함·구축함 — `SampleSea`)은 순항 원 전체(기함 순항 반경 + 호위 편대 폭)의 중심과 둘레 확인점 모두. 안전지대 근처가 좁은 지형이면 해당 페이즈가 다른 종류로 바뀔 수 있다(그땐 값을 줄인다).
- **고가치 표적**(페이즈 목표 — 타격 페이즈가 플레이어 근처에 놓는다): 서로 `HighValueMinSeparation`(8km) 이상 떨어뜨려 지면에 놓고, `DefenseChance` 확률로 반경 `DefenseRadius`(450m) 원 위에 방공 호위 `DefenseSizeMin~Max`(3~5)대(지상 풀에서, 바깥을 바라보게)를 두른다. 표적은 `ACO_StaticTarget` — 무장 없음, 체력/피격은 SaccTarget, 파괴 시 `HideOnDeath` 숨기고 `ShowOnDeath`(잔해) 켬, 히트박스 끔. `TargetName`/`ScoreValue`/`IsDestroyed()`는 미션 목표 판정용.
  - 프리팹(`ACO → Create Prefabs...`의 공장/벙커): `NPC_Factory`(40x15x30, 체력 300, 장갑 1), `NPC_Bunker`(18x5x18, 체력 400, `ArmorStrength` 4, `NoDamageBelow` 20 — SAV 기총처럼 작은 데미지는 무시, 폭탄/미사일로 부숴야 함 — 바뀜(6-256): 문턱 0, 기총도 2.5씩). SaccEntity 없이 SaccTarget + 레이어 30 마커만으로 락온/피격된다. ⚠ SAV 미사일 기본값(`AAMDamage` 1 = FullHealth의 100%)은 체력과 무관하게 한 발에 부수므로, 여러 발이 필요하게 하려면 플레이어 무장의 `AAMDamage_AbsoluteMode`를 켠다.
- **전투기**: 4기(`FourShipChance`) 또는 2기 편대, 핑거팁 대형(`FormationSpacing`). 편대마다 **임무 지점**:
  - 엄호: 배치돼 있고 살아 있는(이번에 놓은 것 포함) 지상 유닛/고가치 표적 중 하나의 상공 `CoverAltitudeMin~Max`(1.5~3km). 없으면 경계에서 `IngressInset` 안쪽 무작위 지점(CAP 지점 `CapPoints`는 지웠다 — 6-188).
  - 스폰: 전체 배치는 `FullDeploySpawnInside`면 임무 지점에서 `InsideSpawnDistanceMin~Max`(3~8km) 떨어진 공역 안, 증원은 공역 경계 바깥 `SpawnOutsideMin~Max`에서 임무 지점을 향해.
  - AI는 순찰 시 임무 지점으로 직행, 가까워지면 `HoldRadius`로 선회 대기(웨이포인트/대기 지점보다 우선), 타겟을 만나면 평소대로 교전하고 끝나면 돌아간다. 편대 유지 비행은 없다(같은 지점·속도라 대략 뭉쳐 다니고, 분리 기동이 간격을 유지).
- **유닛 계약**: 전투기는 `MissionSpawn(pos, rot, ingress, revive)`/`MissionDespawn()`. 지상 유닛(SAM/대공포/구축함, 향후 탱크)과 고가치 표적(공장/벙커/전함)은 덕 타이핑 — 필드 `MissionSpawnPosition`/`MissionSpawnRotation`/`MissionRevive` + 이벤트 `MissionSpawn`/`MissionDespawn`.
- **실행**: 위 진입점, 생성기 오브젝트 Interact = 미션 시작(`AllowInteract`, 콜라이더 필요), `GenerateOnStart`(배치가 없을 때 오너가 미션 시작).
- 기즈모: 공역(노랑), 집결 범위(주황 점선), 안전지대 + 여유(초록), CAP 지점(하늘색 원 + 고도), 플레이 중 사용된 유닛에 점선과 고가치 표적(★ + 방공 링 반경).
- ⚠ 공역 기본값은 ±200km. 지형(콜라이더)이 없는 곳은 Raycast가 실패해 지상 유닛이 덜 놓인다 — 실제 지형 범위에 맞춘다. 원점에서 수십 km 이상 떨어지면 float 정밀도 때문에 렌더링/물리 떨림이 생길 수 있다.
- **배치 대기열**(생성기, 오너 로컬): 전체 배치 요청(미리 배치/미션)은 `QueueDeploy` 하나로 합쳐 지형이 다 세워진 뒤 한 번만 한다 — 지형 대기 루프는 늘 하나, 대기 중 요청은 종류(미션 우선)·씨앗(나중 것)만 바꾼다, 미션 배치가 이미 대기 중이면 시작 요청을 무시한다. 미리 배치는 명시적인 미션 요청 없이는 절대 미션이 되지 않는다(전체 배치 번호 = 관리자의 미션 시작 신호). 예전엔 대기 중 요청마다 루프가 늘어 두 번째 배치가 미션으로 처리될 수 있었다.
- **미리 배치**(`ACO_MissionGenerator.RequestPreviewDeploy(지형 씨앗)`): 전체 배치와 같지만 전체 배치 번호를 올리지 않아 미션 시작으로 세지 않는다(`_previewSeed` = 그 지형 씨앗, 동기화). 미션 시작(`RequestStartMission` → `StartMissionDeploy`)이 오면 같은 지형이면 **다시 배치하지 않고** 번호만 올려 그대로 확정한다. 미리 배치 도중(지형 대기 중)에 시작이 오면 끝나는 대로 확정. 씨앗을 직접 넘기는 이유: 리롤 직후엔 지형 씨앗이 아직 생성기 오너에게 동기화되지 않았을 수 있다.
- 게임 진행이 요청한다: 월드를 연 오너가 첫 지형에(3초 뒤), 리롤마다, 미션이 끝나고 모두 내린 뒤 새 지형마다. 브리핑 동안 적 전투기는 초계를 돈다(미션 뒤 남은 병력과 같은 상태).

### 6-169. NPC 작전 지역 경계 — 원점 중심 반경 25km 밖으로 나가지 않는다
- 배경: 적기는 공역 정사각형(±20km) 바깥 5~15km(원점에서 최대 약 35km)에서 나타나 들어왔고, 날아다니는 NPC를 막는 장치가 없었다. 플레이어 루프(SAV `RepeatingWorld`)는 원이 아니라 축별 ±30km 정사각형(한 축이 30km를 넘으면 그 축만 반대편으로 60km). 지형 끝(`ACO_HexTerrain.FieldRadius`)은 씬에서 25km.
- **경계**: 원점 중심 반경 25km(지형 끝과 같게). 루프 정사각형의 안쪽 원(30km)보다 안이라 NPC가 루프에 닿지 않는다.
- **배치(생성기 `NpcFieldRadius` 25000 · `NpcFieldMargin` 500)**: 땅 · 바다 · 경로 자리를 고르는 함수(`SampleGround`, `IsSeaAt`, `SampleDryGround`, `RoutePointHeight`)가 24.5km 밖을 거른다 — 지상 유닛 · 시설 · 사일로 · 레일건 자리, 함대 · 바다 자리, 호위 · 콘보이 · 상륙 · 육상전함 항로가 모두 안에서만 만들어진다. 전투기(편대 · 증원 · 보스 에이스 · 형제 · SHADE)는 `MarkFighter`가 나타나는 자리와 진입 목표를 같은 방위의 24.5km 안으로 당긴다 — 바깥에서 날아 들어오던 편대는 경계 안쪽에서 나타나 들어온다. 0이면 끔.
- **비행 중(`ACO_NPCFlightController` — NPC 전투기 · 공격기 · 모든 보스 에이스)**: `FieldRadius` 25000, `FieldSoftMargin` 1500, `FieldTurnBoost` 2.5. 23.5km를 넘어 바깥으로 가면 원하는 수평 방향을 안쪽(원점 쪽)으로 점점 돌리고(경계에서 완전히 안쪽), 25km를 넘으면 곧장 안쪽 + 선회 · 피치 · 롤 속도 ×2.5. 상승각은 그대로, 안쪽으로 가고 있으면 건드리지 않는다. AI 판단 · 에이스 조종 덮어쓰기(MISTER.S 태양 돌진, LUNA 선회 · 이탈, SHADE 코브라 등)보다 먼저 적용되고 지면 회피만 그 위에. 동기화는 그대로(오너가 조종).
- 손대지 않은 것: 플레이어(30km 루프 그대로), 아군 지원 호출 유닛(플레이어를 따라간다 — 자기 이동 스크립트), 풀에 숨은 대기 자리.
- 새 직렬화 칸은 스크립트 기본값으로 이미 있는 프리팹 · 씬에 그대로 들어간다(Setup Check 없음).

**수정 기록** — 아래는 버그 고침 · 값 조정 · 정리 기록이다.

### 6-188. 미션 생성기 정리 — 예전 '한 판 배치' 방식 제거
- 바뀜(6-198): 지운 원점 콜라이더는 지형 제외 구역(스폰 지점 바다 · 바닷길)으로도 쓰이고 있었다 — 이제 기지(HomeBase) 콜라이더가 그 역할을 한다.
- **배경**: 생성기는 처음에 미션 시작 때 고가치 표적 · 방공망 · 병력을 한꺼번에 깔고 다 부수면 끝나는 방식이었다. 페이즈 구조(6-4)를 넣으면서 `PhasedMode` 스위치로 두 방식을 함께 두었는데, 게임 진행 · 페이즈 모듈 · 보스가 모두 페이즈 모드 전제라 옛 방식은 쓰이지 않았다.
- **지운 필드**: `PhasedMode`, `HighValueCount`, `MaxGroundUnits` · `MaxFighters`(배경 병력 수 `BackgroundGround` · `BackgroundFighters`가 정한다 — 음수면 풀 전체), `AllowInteract`, `RegenerateTerrainEachMission`, `GenerateOnStart`, `ReinforceGroundCount` · `ReinforceFighterCount`, `CapPoints` · `CoverGroundChance`(CAP 지점이 없으면 늘 엄호라 확률이 쓰이지 않았다), 동기화 배열 `_objectiveOrder`(아무도 읽지 않았다).
- **지운 메서드**: `Interact`, `RequestGenerate`, `RequestReinforce` · `RequestReinforceDefault` · `NetReinforce` · `Reinforce`, `GenerateIfEmpty`, `PlaceHighValueTargets` · `FarFromPlacedHvts` · `AppendObjective` · `Shuffled`, `CountValidCapPoints` · `PickCapPoint`. 증원은 미션 관리자의 `ReinforceAt` 경로만 남았다.
- **바뀐 동작 없음**: 미션 시작은 늘 지금 지형 그대로(게임 진행이 꺼 두던 지형 재생성 분기를 지움 — 지형은 브리핑 리롤 · 미션 뒤 갱신으로만 바뀐다). 게임 진행이 생성기의 `AllowInteract` · `DisableInteractive` · `RegenerateTerrainEachMission`을 끄던 줄도 지웠다. 편집기 기즈모의 CAP 표시도 지웠다.
- **원점 콜라이더**: 생성기 오브젝트의 박스 콜라이더(원점, 1m — 예전 '눌러서 시작'용)를 Setup Check `generator-collider-1`로 지웠다.
- 확인(ClientSim): 미리 배치(브리핑) #1 — 지상 그룹 5개(19대), 전투기 4기 → 미션 시작 "브리핑 때 미리 배치한 병력을 그대로 씁니다".

### 6-298. 상륙 지점 마른 땅 확인 · 호위 대체 도착점 육지 · 전차 조 산개 (`ACO_MissionGenerator`)
- **사용자 보고(2026-11-19)**: "상륙 지점이 공역 끄트머리 바다 위로 나왔었어. 상륙정이 육지가 아닌, 근처에 육지가 없는 곳에서 멈추고 임무 성공 판정이 났어" · "호위는 도착점 30번 안에 안 되면 공역 안 육지로 해 줘" · "경계 밖이랑 마른 땅만 체크해도 되지 않을까?" · 전차 "150m로 하자, 너무 붙여 두니까 폭탄에 몰살당하더라고".
- **원인(상륙)**: 해안 찾기(`FindCoastNear`, 2 · 3순위)는 `IsSeaAt`이 아닌 곳을 땅으로 본다. 그런데 `IsSeaAt`은 해저가 `MinSeaDepth`(15m)보다 얕은 바다(물에 잠긴 육각 기둥, 해저 −3~−12m)와 NPC 경계 밖도 '바다 아님'으로 돌려준다. 그 경계가 해안선으로 잡히고, 절벽 검사(`IsGentleBeach`)는 수면 아래 지면을 해수면 높이로 보아 평지로 통과 → LCAC 정지점이 물 위, 도착하면 상륙 성공. 지도 하나에서 3순위 해안 201곳 중 164곳이 물 위였다(항구 1순위는 정지점이 모두 육지).
- **마른 땅**(`IsDryLandAt`): 공역(NpcField) 안 + 물 레이어가 아닌 지면에 맞음 + 높이 해수면 + 1m 이상.
- **상륙 지점**: 모든 순위에서 LCAC 정지점(해안선에서 `LcacBeachInland` 안쪽)이 마른 땅이어야 한다 — 아니면 그 후보를 버린다. 해안 찾기 자체는 그대로. 버리는 후보가 늘어 `LandingCoastAttempts` 12 → 30. 모두 실패하면 지금처럼 다른 페이즈.
- **호위 대체 도착점**: 도착점 시도(사이트 근처)가 모두 안 되면 공역 안 무작위 점 — 공중 · 지상 호위는 마른 땅만(해상 호위는 바다에서 끝나야 하므로 그대로).
- **전차 조 산개**: `TankSpacing` 40 → 150m. 매복조 · 상륙 해안 전차는 진행 방향 옆으로 (m − 가운데) × 150m + 앞뒤 ±`TankStagger`(50m) 무작위 — 대마다 출발 · 정지점이 마른 땅이고 길이 열려 있어야 한다(`TankSlot`). 안 되면 간격 1/2 → 1/4, 그래도 안 되면 옆 40m(예전 방식). 순찰 소대는 같은 고리를 150m 간격으로. 곡사포 · 헬기는 그대로.
- 씬 값: Tuning `amph-landing-tank-spread-1`(TankSpacing 40 → 150, LandingCoastAttempts 12 → 30 — 이전 값일 때만).

| 경우 | 처리 |
|---|---|
| 정지점이 얕은 바다 · 공역 밖 | 그 후보 버림 → 다음 후보 |
| 항구 | 지금처럼(정지점이 원래 육지, 높이 8~13m) |
| 상륙 후보 모두 실패 | 다른 페이즈(기존 사전 확인) |
| 공중 · 지상 호위 대체 도착점이 얕은 바다 | 다시 뽑음 |
| 산개 자리가 물 · 막힌 길 | 간격 1/2 → 1/4 → 40m |
| 조원 1대 | 가운데(엇갈림 없음) |

- **ClientSim 확인**: 상륙 항로 사전 확인 200회(정상) · 200회(자리 없음 = 3순위만) — 성공 198 · 195, LCAC 정지점이 물 위인 경우 0(최저 높이 1.0m). 전차 3대 조 5곳 — 정지점 간격 150~175m(앞뒤 엇갈림), 자리가 없던 1곳은 40m.

## 미션 진행·페이즈 관리

### 6-4. 미션 진행 — 페이즈 ✅ (`ACO_MissionManager`)

- **미션 = 페이즈 1~5개**. 페이즈 수는 시작할 때 고른다: 작전 콘솔(`ACO_MissionConsole`, 버튼마다 `ACO_MissionStartButton.PhaseCount`) → `RequestStartMissionPhases(n)`. 생성기 클릭/`GenerateOnStart`/관리자 Interact로 시작하면 `DefaultPhaseCount`(3).
- **페이즈 종류는 무작위**(`PhaseTypeWeights` 가중치, 0이면 제외), **직전 페이즈와 같은 종류는 나오지 않는다**. 보스는 `BossMinPhase`(3) 페이즈부터, 시한 표적(긴급)은 `TstMinPhase`(2) 페이즈부터(첫 페이즈에는 안 나옴). 종류는 **각 페이즈가 시작되는 순간** 고르고(그때의 풀/플레이어 위치로 판단해야 하므로) 동기화한다(`_phaseTypes`).
- **배치 가능 확인**(`IsPhaseFeasible`): 뽑힌 종류가 지금 안 되면 빼고 다시 뽑는다. 생성기의 동기화된 배치 상태와 정적인 지형만 보므로 관리자 오너가 확인한다.

  | 종류 | 확인 |
  |---|---|
  | 타격 | 쓸 수 있는 육상 고가치 표적 + 근처(`TargetDistance`) 지면, 또는 함선 + 근처 바다(함대째) |
  | 방공망 제압 | 지상 유닛 3대 이상 + 근처 지면 |
  | 점수 할당량 | (지상 3대 + 근처 지면) 또는 전투기 2기 |
  | 시한 표적 | 지상 1대 + `TstDistance` 안 지면 |
  | 제공권/보스 | 전투기 2기 |
  | 호위 | 공중 호위 대상 1기 + 항로 |
  | 지상 호위 | 지상 호위 대상 1대 + 전차 1대 + 지상 항로(행렬 길이 포함) |

  생성기 조회: `CountFreeLandGround/CountFreeHvt(ships)/CountFreeFighterUnits/CountFreeMobileUnits/CountFreeEscorts(moveMode)`, `HasGroundNear/HasShipSiteNear/CanBuildEscortRoute`("쓸 수 있는" = 쓰지 않던 것 + 파괴된 것).
- **확인한 그대로 배치**: 확인이 찾은 결과를 배치 계획(`_plan*`)으로 남기고, 그 종류로 시작할 때 그대로 넘긴다 — 같은 클라이언트(기본: 둘 다 인스턴스 오너)에서는 **확인이 통과하면 배치도 반드시 성공**한다.
  - 자리(타격/방공망/사냥터/첫 시한 표적): 확인이 찾은 좌표(`GetCheckedPoint`)를 **정한 자리**로 넘긴다 — `RequestDeployObjective`의 `minDist < 0`이면 생성기는 그 자리만 같은 Raycast로 다시 확인해 놓는다. 타격은 `tier` 칸에 첫 표적 종류(0 육상 / 1 함선)를 싣고, 두 번째 표적부터는 첫 표적 근처(`HighValueMinSeparation` 0.5~1.5배)에서 찾는다.
  - 항로(호위/지상 호위): 6점 항로는 네트워크 이벤트에 못 실으므로 **무작위 씨앗**을 넘긴다. 확인(`CanBuildEscortRoute(…, seed)`)과 배치(`RequestDeployEscort(…, routeSeed)`)가 같은 씨앗으로 `Random.InitState` 후 같은 함수·같은 인자로 항로를 만들므로 같은 항로가 나온다(항로 앞에 다른 무작위 호출이 끼면 안 된다). 쓴 뒤엔 서버 시각으로 무작위를 다시 흩뜨린다.
  - 계획은 한 번만 쓴다. 마지막 수단(가중치로만 고름)은 계획 없이 예전처럼 무작위로 찾는다.

| 종류 | 목표 | 배치(생성기 `RequestDeployObjective`) | 클리어 |
|---|---|---|---|
| STRIKE 타격 | 고가치 표적 `StrikeTargets`(2)개 | `OBJ_HVT` — 표적 + 방공 호위 링(링은 목표 아님) | 표적 전부 파괴 |
| SEAD 방공망 제압 | 방공 시설 `SeadUnitsBase + PerPhase·(n−1)`대 | `OBJ_SITE` — 한 지점 둘레 링(반경 `DefenseRadius × SiteRadiusScale`) | 시설 전부 파괴 |
| SCORE ATTACK 점수 할당량 | 이 페이즈에서 `QuotaScore × 배율` 획득(바뀜(6-307): 기본 3,000 · 지상 14 · 전투기 4) | `OBJ_HUNT` 사냥터(지상 `QuotaGround`) + `OBJ_FLIGHT`(`QuotaFighters`) | 페이즈 점수 ≥ 할당량(대상 자유) |
| TIME SENSITIVE 시한 표적 | 표적 `TstCount`(3)개가 하나씩 등장 | `OBJ_GROUND` 1대씩, 플레이어 `TstDistanceMin~Max`(5~12km) | 표적마다 처음 보인 순간부터 `TstTimeLimit`(90초), 못 잡으면 도주(철수). `TstInterval`(8초) 뒤 다음. 다 지나가면 종료 — 잡은 수 × `TstBonus`. **하나라도 도주하면 그 즉시 미션 실패**(`FAIL_TARGET_ESCAPED` → HUD "TIME-SENSITIVE TARGET ESCAPED", 디브리핑 "(TARGET ESCAPED)"). 배치 실패로 건너뛴 표적은 놓친 것으로 치지 않는다 |
| AIR SUPERIORITY 제공권 | 적 편대 `AirFightersBase + PerPhase·(n−1)`기 | `OBJ_FLIGHT` — 플레이어 쪽으로 진입, 숙련도 무작위 | 전부 격추 |
| ACE SQUADRON 보스 | 이름 붙은 에이스 `BossFighters`(4)기(`BossNames` 무작위) | `OBJ_FLIGHT` 숙련도 에이스 고정, 4기 편대 | 전부 격추 |
| CONVOY 지상 호위 | 아군 콘보이 `ConvoySize`(3)대를 지상 항로 끝(`ConvoyRouteLength` 6km)까지 | `RequestDeployEscort`(지상, 여러 대) — 항로 옆 전차 매복조 `ConvoyAmbushBase + PerPhase·(n−1)`곳 + 방공 시설 `ConvoySites`(1) (바뀜(6-265): 매복은 처음에 깔지 않고 웨이포인트마다 차례로) | 살아남은 차량이 모두 도착 = 클리어(+ `ConvoyBonus` × 생존 비율 × 배율), 전멸 = **미션 실패**(`FAIL_CONVOY_LOST` → "CONVOY DESTROYED", 6-10) |
| ESCORT 호위 | 아군 수송기를 항로 끝(`EscortRouteLength` 32km)까지 | `RequestDeployEscort` — 항로 + 항로 아래 방공 시설 `EscortSites`(2, 지면이 있는 곳만), 진행에 맞춰 요격 편대 | 도착 = 클리어(+ `EscortBonus` × 남은 체력 × 배율), 격추 = **미션 실패**(`FAIL_VIP_LOST` → "ESCORT TARGET SHOT DOWN", 6-9) |

- **흐름**: 미션 시작 = 생성기 전체 배치(고가치 표적 없이 배경 병력 `BackgroundGround`(12)/`BackgroundFighters`(4)만) → `FirstPhaseDelay`(5초) → 페이즈 시작(목표 배치) → 클리어 → `PhaseTransitionDelay`(10초) → 다음 페이즈 … 마지막 페이즈 클리어 = 미션 클리어.
- **목표 위치**: 페이즈 시작 순간 **플레이어들의 평균 위치** 기준. 지상 목표는 `TargetDistanceMin~Max`(12~30km), 편대는 `FlightDistanceMin~Max`(15~25km)에서 나타나 플레이어 상공으로 온다 — 공역이 40만 m여도 페이즈마다 이동 시간이 일정하다.
- **목표 태그**: 생성기가 목표 유닛에 태그(`(페이즈+1)×100 + 하위번호`, 동기화 배열 `_groundTag/_hvtTag/_fighterTag`)를 단다. 관리자는 `GetActiveObjectiveTag()`와 태그가 같은 유닛을 세고, 마커/작전판도 같은 태그로 목표를 표시한다. 마지막 목표 태그(`_protectTag`)의 유닛은 파괴돼도 증원이 재사용하지 않는다(판정 전에 사라지지 않게). 목표 후보는 쓰지 않던 풀 유닛 → 파괴된 유닛 순(살아 있는 유닛은 건드리지 않음).
- **달성 판정**: 태그 유닛이 체력 0이고 (이번 배치에서 살아 있는 걸 봤거나 배치 후 `ObjectiveSettleTime`(10초) 경과) — 부활 동기화 전 체력 0 오판과, 오너가 바뀐 직후 "살아 있는 걸 못 봄"으로 영영 안 끝나는 문제를 둘 다 막는다.
- **대체**(비상용): 확인을 통과했는데도 목표가 `DeployTimeout`(20초) 안에 하나도 안 보이면 — 관리자와 생성기의 오너가 갈라졌는데(마스터가 나가면 오브젝트마다 따로 넘어간다) 배치 요청이 오너 이전과 겹쳐 사라지는 등 — 페이즈를 건너뛰지 않고 **그 종류를 막은 채(`_phaseBlocked`) 다른 종류로 같은 페이즈를 다시 시작한다**(시도마다 태그 하위 번호 20+시도 — 이전 시도의 유닛과 섞이지 않게, 이전 태그는 거둬들임, 페이즈 시작 웨이브는 다시 보내지 않음). HUD 배너와 작전판에 바뀐 종류가 다시 뜬다. 시한 표적은 첫 표적부터 못 놓을 때만 대체하고, 이후 표적은 그 표적만 건너뛴다. 확인을 통과한 종류가 하나도 없으면 가중치로만 고르고, 바꿀 종류가 전혀 없을 때만 보너스 없이 넘어간다(마지막 수단).
- **웨이브**: ① 페이즈 시작(2페이즈부터, `WaveOnPhaseStart`, 시한 표적 제외) ② 교착(적 전력 ≤ `StallStrengthRatio`이고 `StallTime` 동안 진전 없음). 목적지는 지금 목표 중 살아 있는 하나(없으면 페이즈 기준점). `WaveCooldown`/`MaxWaves`, 규모/숙련도 자동 규칙과 수동 목록은 이전과 같다.
- **추적 시작**: 생성기 전체 배치 번호(`GetFullDeployCount`)가 바뀌면 새 미션(동기화된 `_trackedFullDeploy` 기준이라 관리자 오너가 바뀌어도 진행 중인 미션을 새로 시작하지 않는다).
- **이벤트**(모든 클라이언트, 한 번씩): `ACO_OnMissionStart`, `ACO_OnPhaseStart`, `ACO_OnObjectiveDestroyed`(목표 하나/시한 표적 하나), `ACO_OnPhaseComplete`, `ACO_OnWaveIncoming`, `ACO_OnScoreChanged`, `ACO_OnMissionComplete`, `ACO_OnMissionFailed`. 늦게 들어온 클라이언트는 지난 이벤트를 몰아서 받지 않는다.
- **조회**: `GetPhaseCount/GetPhaseIndex/GetPhaseType(k)/GetCurrentPhaseType/IsPhaseActive/GetPhasesCleared/GetNextPhaseSeconds`, `GetPhaseName(type)/GetPhaseDescription(type)`, `GetObjectivesDone/Total`(종류별: 파괴 수, 얻은 점수/할당량, 잡은 시한 표적), `GetTstHits/GetTstCount/GetTstRemainingSeconds`, `GetBossName`, `GetActiveObjectiveTag`, `GetPhaseMultiplier(k)/GetScoreMultiplier`, `GetLastPhaseBonus/GetPhaseBonusTotal`.
- 생성기 API 추가: `RequestDeployObjective(종류, 태그, 수, 숙련도(-1 = 무작위), 기준점, 최소 거리, 최대 거리)`, `RequestReleaseTag(태그)`, 유닛별 `GetUnitTag/GetUnitDeployTimeMs/GetUnitPosition`.
- 페이즈 종류 가중치 `PhaseTypeWeights`는 8칸 [타격, 방공망, 할당량, 시한 표적, 제공권, 보스, 호위, 지상 호위] — 씬에 예전 짧은 배열이 남아 있으면 빠진 종류는 1로 친다.
- **풀 크기 기준**: 지상 = 배경 12 + 방공망 4~8 + 타격 호위 링 3~5×2 + 사냥터 8 + 웨이브(파괴된 유닛 재사용) → 30대 이상 권장. 전투기 = 배경 4 + 제공권 4~8 + 보스 4 → 12기 이상(호위 요격 편대 2~4기 × 3회는 파괴된 전투기 재사용). 호위 대상 = 수송기 1기 + 콘보이 차량 `ConvoySize`(3)대 이상. 전차 = 순찰 소대 `BackgroundTankPlatoons × TankGroupSize`(6) + 매복조 최대 3~4곳 × 3대 → 15대 이상 권장(파괴된 전차 재사용). 고가치 표적 = `StrikeTargets`(2) 이상(파괴된 표적은 다음 타격 페이즈에 재사용). 함선은 지상 30대에 포함하지 않는다(별도, 6-8).

### 6-33. 호위 이동 시간 = 보너스 제한 시간

- 호위(공중 수송기)·지상 호위(콘보이)·모듈 중 `GrantTravelTime`을 켠 것(상륙전 — 추가 메뉴가 켠다)은, 지켜야 하는 대상(`ROLE_VIP`)이 출발한 게 관리자 오너 화면에 보이면 가장 늦게 도착하는 대상의 남은 시간(`ACO_EscortUnit.GetArrivalSeconds` — 같은 시간 함수, 정차·착륙 감속 포함) + `EscortTimeMargin`(15초)을 미션 제한 시간에 한 번 더한다.
- 제한 시간 = `TimeLimitPerPhase` × 페이즈 수 + `_timeExtensionMs`(동기화, 미션마다 0부터). 배치가 아직 이 클라이언트에 적용되지 않았으면(유닛 출발 시각 ≠ 생성기 배치 시각) 다음 틱에 다시 본다. 페이즈가 바뀌면(교체 포함) 다시 한 번.
- HUD 안내 "TIME EXTENDED +m:ss"(늘어난 값이 보이면, 처음 본 값은 기준만). `EscortTimeMargin`을 음수로 두면 끈다. 요격(폭격기)은 대상이 아니다.

### 6-64. 난이도 곡선

- **페이즈 수**: 5로 유지한다. 페이즈 가중치는 페이즈 번호 기준이라 함대전·요새는 페이즈를 많이 고른 판에서만 나온다(난이도 선택의 보상).
- **임무 순서**: 기본 모듈의 `PhaseWeights`를 앞은 타격·제압·제공권, 중간은 호위·콘보이·상륙전, 4는 함대전, 5는 요새 위주로 둔다. 비어 있는 모듈에만 Bake가 넣는다(`ApplyDefaultWeights` — ACO → Missions → Phase Weights에서 직접 바꾼 값은 유지).
- **숙련도**: `ACO_MissionGenerator.PhaseVeteranChance`·`PhaseAceChance`(1~5: 베테랑 15→50%, 에이스 0→25%)를 전투기 편대와 지상 유닛이 함께 쓴다. 웨이브 증원은 웨이브 값과 페이즈 값 중 높은 쪽.
- **지상 유닛**: 유닛마다 숙련도를 굴려(`RollUnitTier` — 배치의 시드 난수를 건드리지 않는 해시) `_groundTier`·`_hvtTier`로 동기화하고, 스폰할 때 `ApplyUnitTier`가 넣는다. 함선은 부위마다, 전차·곡사포는 포마다. 기준은 프리팹 값(베테랑 1.0)이고 신병은 약해지고 에이스는 강해진다: 포 조준·체류·사격 간격, SAM·VLS 락온·재장전, 곡사포 간격·산포, 최대 체력(신병 ×0.9, 에이스 ×1.3 — 플레이어 피해 강화와 맞물린다, `Ground*Multiplier`). 체력 기준은 Bake가 채운 `BaseHealth`이고, 값은 스폰 2프레임 뒤 `SaccTarget.FullHealth`에 넣는다(전투기와 같은 방식 — 부활이 새 체력으로 채운다). 건물·TEL·공중 요새 코어·엔진은 체력 대상이 아니다(요새 포대는 대상). 아군 함선·호위 유닛은 아무것도 대상이 아니다.
- **보너스**: 페이즈를 많이 고를수록 보너스 페이즈가 잘 붙는다(1~5페이즈: 5·10·25·50·100%, `BonusChanceByPhases`). > 바뀜(6-161): 일단 폐지 — 확률을 모두 0으로 둔다(Setup Check `bonus-off-1`). 디버그 패널의 ACE·VETERAN·BONUS 버튼은 표 대신 고정 값을 쓰게 만든다(`DebugFixedChance`, `DebugBonusChance` — 표시는 그전까지 BY PHASE).

**수정 기록** — 아래는 버그 고침 · 값 조정 · 정리 기록이다.

### 6-161. 보너스 작전 끄기 (일단 폐지)
- 결정: 보너스 작전은 일단 쓰지 않는다. 대신 "연속 임무(캠페인) 수가 길수록 플레이 시간이 늘고 강한 적이 나올 확률이 오른다"가 난이도 선택의 보상이다(튜토리얼 6-160 1페이지 문구).
- 방법: 설정만 바꾼다 — 씬 미션 관리자의 `BonusChanceByPhases`를 모두 0(Setup Check `bonus-off-1`). 보너스 전용 모듈(`BonusOnly` — 지금 씬의 `BONUS - {ACE}`)과 코드는 남겨 두어, 확률만 되돌리면 다시 켜진다.
- 디버그 패널 BONUS 버튼(`DebugBonusChance`, 테스트용 고정 확률)은 그대로 둔다 — 테스트할 때만 붙는다.

### 6-334. 보스 추가 시간 정리
- **사용자 결정(2026-11-20)**: "페이즈당 시간 이미 정해져 있잖아? 호위랑 시간 제한 있는 임무들 빼곤 다 빼자" → 남길 것: 레이저 에이스 · LUNA(착탄 · 폭격 카운트다운).
- 페이즈 시작 때 고정으로 더하던 `ExtraTime`: 함대전 300 · 공중 요새 600 · 육상전함 720 · 랜스 포대 480 · 잠수함 900초 → 0(스크립트 기본값 · 씬 — 튜닝 `extra-time-off-1`). 레이저 에이스 · LUNA 600초는 그대로.
- 그대로: 호위 · 지상 호위 · 상륙전의 이동 시간(지킬 대상 도착 시간 + 여유), 격파 연출 대기 · 브레이킹 포인트 물러남 시간 빼기(미션 시간에 안 셈). 칼리번 · 브레이킹 포인트는 처음부터 추가 시간 없음.

## 페이즈 모듈

### 6-25. 폭격기 요격 페이즈 ✅ (`PHASE_INTERCEPT`, 프리팹 `NPC_Bomber`, `ACO_EscortUnit.Hostile`)
- **흐름**: 호위 페이즈를 뒤집은 것. 적 폭격기 `InterceptBombersBase`(3) + `InterceptBombersPerPhase`(0.5) × 페이즈 번호 대가 **삼각 대형**으로 도시 상공을 향해 날아온다(선두 뒤로 줄마다 좌우 한 대씩 — 생성기 `BomberFormationBack` 90m 뒤, `BomberFormationSide` 80m 옆; 유닛별 동기화 `_escortLateral`, `ACO_EscortUnit`이 진행 방향 오른쪽으로 그만큼 비켜 난다. 콘보이는 그대로 한 줄)(항로 `InterceptRouteLength` 18km, 폭격기 110m/s → 약 2분 40초). 처음 폭격기가 보이면 선두 둘레에 적 호위 전투기 `InterceptEscortsBase`(2) + `InterceptEscortsPerPhase`(1) × 페이즈 번호 기(목표 아님). **전부 격추하면 클리어**(페이즈 클리어 보너스), **한 대라도 도시 상공(항로 끝)에 닿아 폭탄을 떨어뜨리면 그 즉시 미션 실패**(`GetFailReason` = `FAIL_CITY_BOMBED` → HUD "THE CITY HAS BEEN BOMBED", 디브리핑 "(CITY BOMBED)"). 실패 사유 글자는 `ACO_MissionManager.GetFailReasonText`가 정한다. **실패 조건이 있는 페이즈(호위·지상 호위·시한 표적·요격)는 모두 실패하면 미션 자체가 실패한다** — 보너스 없이 넘어가는 실패는 보너스 페이즈 시간 초과(슈퍼에이스가 물러남, 미션은 이미 클리어)뿐.
- **폭격기** = 호위 대상과 같은 항로 비행 유닛(`ACO_EscortUnit`)에 `Hostile` 켬: 락온 마커는 적 항공기 레이어(29), 기총 막기 없음, 플레이어 범위 피해를 받는다(아군 호위 대상만 범위 피해에서 빠진다). 격추 점수 `BomberKillScore`(400) × 배율, 전투기 격추 수에 센다. HUD 마커 "BMR"(목표 = 빨강), 작전 테이블은 적 항공기 색, 무전의 호위 대사 대상 아님.
- **항로**: 생성기 `RequestDeployEscort`에 `MOVE_AIR | ESCORT_HOSTILE`(네트워크 인자 8개 제한이라 이동 방식에 표시를 더한다) → 적 폭격기만 고르고, 목적지는 **도시만**(늘 도시로 — 없으면 공역 아무 곳), 비행장 착륙·저공 투하 없음(순항 고도에서 투하). 아군 호위는 이제 적 폭격기를 고르지 않는다(`CountFreeEscorts`도 구분). 사전 확인(`CanBuildEscortRoute`)도 같은 표시로 같은 항로.
- **HUD**: 페이즈 줄 "INTERCEPT  BMR 남은/전체  CITY 6.3km"(5km 아래면 빨강), 배너 지역 "DEFEND: 도시 이름", 항로 표시선이 폭격기 항로(도시까지).
- **페이즈 번호**: `PHASE_INTERCEPT` = 9(무작위 선택 대상, 가중치 배열 9번째 — 씬 배열이 짧으면 1), 보너스는 `PHASE_BONUS` = 10으로 옮김.
- **방어**: 폭격기·수송기 모두 **플레어**(`ACO_FlareDispenser` — NPC 전투기 AI 플레어와 같은 규칙: 나를 쫓는 미사일이 1.5km 안이면 미사일마다 한 번 50% 확률로 뿌리고, 켜진 2.5초 동안 나를 쫓는 미사일은 100% 속는다, 출격당 6번, 4초 간격. 오너가 판단해 모두에게 `NetFlare`, 미사일은 표적 마커에서 부모 쪽으로 장치를 찾는다 — `ACO_Missile`이 AI 플레어처럼 다룬다). 수송기 플레어는 적 미사일을 막아 준다. 폭격기는 **방어 기총 2문**(상부 전방위·꼬리 후방, `ACO_EscortUnit.DefenseGuns` = 작은 `ACO_AAGunSite`: 사거리 1.2km, 약한 연사, −60°까지 내려 쏜다) — 자체 콜라이더·락온 마커·체력 판정 없음(맞히면 폭격기가 맞는다), 폭격기가 출격하면 `AttachedSpawn`으로 같이 살아나고 격추·회수되면 멈춘다. Bake는 호위 대상/폭격기에 붙은 기총을 지상 풀에 넣지 않는다.
- **셋업**: 프리팹 생성 창 → **적 폭격기** → `NPC_Bomber`를 생성기 풀 아래에 4~6대(셋업 검사 [고치기]가 4대 놓는다). 수송기 플레어는 **아군 수송기** 프리팹을 다시 만들면 붙는다. 모델은 상자 — 바꿔 끼운다.

### 6-32. 페이즈 모듈 / 상륙전 호위

- **페이즈 모듈**(`ACO_PhaseModule` — 추상 기반 클래스, 동기화 없음): 새 페이즈 종류를 미션 관리자 밖에 만든다. 관리자 자식에 두면 Bake(`BakePhaseModules`)가 `ACO_MissionManager.Modules`에 순서대로 넣는다 — 종류 번호 = `PHASE_MODULE_BASE`(20) + 순서. 기존 9종은 그대로(옮기지 않음 — 이후 6-35에서 모두 모듈로 옮기고 6-38에서 기본 코드를 지웠다).
  - 관리자가 맡는 것: 무작위 선택(모듈 `Enabled`/`Weight`/`MinPhase`, 막은 종류 비트는 11번째부터 — 모듈 최대 20개), 점수 배율, 웨이브, 보너스 페이즈, 제한 시간, 페이즈 교체, 미션 끝.
  - 모듈이 채우는 것(오너): `IsFeasible`(사전 확인 — 자리·씨앗을 들고 있다가) → `Begin`(생성기 공개 API로 배치) → `Tick`(RESULT_RUNNING / CLEAR / FAIL / REPLACE) → `End`. 진행 값은 `Manager.SetModuleProgress`, 작전 지역은 `SetModuleSite`, 도착한 호위 대상 거두기는 `ScheduleModuleRelease`.
  - 모든 클라이언트: `GetName`/`GetDescription`/`GetProgressText`(HUD 페이즈 줄)/`GetLocation`(배너)/`GetFailText`(배너·작전판 — `GetPhaseFailText`, 미션 실패 사유 `FAIL_MODULE`)/`GetClearBonus`, 무전 대사(모듈 인스펙터 Start/Success/Fail 텍스트·음성, 비면 무전 기본 대사). 동기화된 값(관리자 진행 값, 생성기 배치)만 읽는다.
  - 오너가 바뀌면 모듈 지역 상태는 처음부터 다시 본다(콘보이와 같은 '배치 직후 체력 0은 기다림' 규칙).
- **상륙전 — 초수평선 상륙**(`ACO_PhaseAmphibious`, 메뉴 `ACO → Missions → Add Amphibious Assault Phase`, 기본 `MinPhase` 2, 보너스 1500 × LCAC 생존 비율):
  - **상륙 지점**(`ACO_MissionGenerator.BuildAmphibiousRoute`) — 항구가 아니어도 된다. 순위: **1) 항구**(`MaxPlacementAttempts`번) → **2) 도시 근처 해안**(도시 둘레 `CityCoastRadius` 3km 안, `LandingCoastAttempts` 12번) → **3) 아무 해변**(지도 아무 곳에서 `AnyCoastRadius` 4km 안, 12번). 2·3순위 해안선 찾기: 무작위 방향으로 100m씩 걸어가며 땅 ↔ 바다가 바뀌는 곳(그 앞 `LandingStandoff`까지 바다여야 — 작은 만·호수 제외, 방향 4번). **절벽 아님**(`IsGentleBeach` — 항구는 보지 않는다): 해안선에서 바다 쪽 100m → 육지 쪽 `LcacBeachInland` + 60m를 20m마다, 지면이 해수면 위 `BeachMaxHeight`(25m) 이하이고 이웃 점 사이 경사 `BeachMaxGrade`(30°) 이하. 그 뒤는 항구와 같다(바다 쪽 방향 → 항로, 해안 방어는 상륙 지점 뒤). 배너 이름: 항구·도시는 그 이름, 해변은 3km 안의 가장 가까운 자리(없으면 이름 없음). 공격기는 상륙 지점(`GetLastLandingPoint`) 쪽에서 들어온다. 바뀜(6-298): 모든 순위에서 LCAC 정지점이 마른 땅이어야 한다(얕은 바다 · 공역 경계를 해안으로 잡던 것).
  - 부대(생성기 유닛 풀의 아군 호위 대상, 이동 방식 × 역할로 고른다 — 프리팹 생성 창 "상륙전 부대"):
    - 강습상륙함 `NPC_AssaultShip`(해상, `ROLE_MOTHERSHIP`, 무장 없음) `AssaultShips`(1) — 상륙 지점에서 `RouteLength`(10km) 떨어진 후방 바다(LCAC 항로 출발점)에 와서 대기.
    - 호위함 `NPC_GuardShip`(해상, `ROLE_GUARD`, 함포 1 — 적 항공기·적 지상 / 대공포 2 — 적 항공기) `GuardShips`(2) — 상륙함 좌우 `AmphibiousGuardLateral`(450m)에서 대기하며 지원.
    - **LCAC** `NPC_LCAC`(새 이동 방식 `MOVE_HOVER` — 바다 위는 `HoverSeaLevel`, 해변에 올라서면 지면(지상·공기부양 호위 유닛은 지형만 따른다 — 구조물은 Environment라 `GroundLayers`에 맞지 않는다), `ROLE_VIP` = 지켜야 하는 대상, 30m/s, 체력 450) `LandingCraft`(3) — 상륙함 자리에서 횡대(`LcacSpacing` 70m)로 바다를 건너 해변(상륙 지점 안쪽 `LcacBeachInland` 60m)에 올라가 멈춘다.
    - 아군 공격헬기 `NPC_FriendlyGunship`(공중, `ROLE_GUARD`, 55m/s — LCAC보다 먼저 닿는다, 턱 밑 기관포 — 적 지상·적 항공기, 플레어, 락온 마커 아군 항공기 25 — 적 방공·전투기가 노린다) `AttackHelicopters`(2) — LCAC 항로를 해수면/지면 위 `HeliAltitude`(90m)로 날아가 해안 안쪽 `HeliHoverInland`(700m) 상공에 멈춰 싸운다.
    - 모두 행렬 앞선 거리 0, 대형은 옆 거리로만(앞선 거리가 섞이면 정지 거리가 어긋난다). 기존 호위·지상 호위·요격은 `ROLE_VIP`만 고르고, 공기부양은 상륙전만 쓴다. 무전 피격/격추 대사는 `ROLE_VIP`만.
  - 항로: 지형 장식의 **항구**(`SITE_PORT` — 도시가 바다에 닿을 때)를 골라, 16방향 중 바다가 `LandingApproachCheck`(3km) 넘게 이어지는 방향을 '바다 쪽'으로 잡고 항구 앞 `LandingStandoff`(800m)까지 바다 항로를 거꾸로 만든 뒤(바다 쪽 반대 ±35°, 마지막 구간 곧게, 경유점·곡선 모두 바다) 해변 한 점을 더한다. 경유점 = 바다 `EscortRoutePoints`(최대 5) + 해변 1.
  - 해안 방어(목표 아님): 항구 뒤 방공 시설 링, 해안 전차(내륙 1.5km → 해안선 250m — 바뀜(6-298): 대 간격 150m + 앞뒤 ±50m), 곡사포(상륙 지점 뒤 1.2~2.5km, 좌우로는 `ShoreSpread`의 60% 안 — LCAC가 앞바다부터 사거리에 들어온다. 처음엔 2~3.5km였는데 LCAC가 사거리에 잘 안 들어와 당겼다(Bake가 예전 기본값만 바꾼다). 자리가 안 나면 시도마다 조금씩 더 해안 쪽으로(최대 40%) — 멀리 밀려나지 않는다. 상륙함 대기 자리 10km는 사거리 밖), 적 헬리콥터(내륙 4km → 앞바다 상공), 항로 가운데 옆 2.5~4.5km 바다에 적 함대. 수는 모듈 인스펙터(Base + PerPhase × 페이즈 번호, 각 최대 15).
  - 성공: 살아 있는 LCAC가 모두 해변에 정지. 실패: LCAC 전부 격파 → 미션 실패("LANDING CRAFT LOST"). 상륙함·호위함·공격헬기는 잃어도 된다. HUD `LCAC 살아 있는/전체  남은 거리`, 배너 "LANDING: 항구·도시·가까운 자리 이름". 성공 뒤 `EscortLingerTime` 지나 부대를 거둔다.
  - 생성기 API: `CanBuildAmphibiousRoute(길이, seed)` / `RequestDeployAmphibious(tag, 길이, units, defense, seed)` — 수는 4비트씩(units = LCAC | 상륙함 << 4 | 호위함 << 8 | 공격헬기 << 12, defense = 방공 | 전차 << 4 | 곡사포 << 8 | 적 헬리콥터 << 12 | 함대 << 16).

### 6-34. 동기화 시뮬레이션 (`Tools/aco_sync_sim.py`) — 모듈 자체 동기화 규칙

- VRChat 동작을 흉내 낸 몬테카를로: 오브젝트별 Manual 동기화(최신 값만, 오브젝트끼리 순서 무보장), 0~0.2초 전송 대기(그 전에 오너가 나가면 유실), 지연 로그정규 120ms + 3% 1~4초 끊김, 오너 이탈 시 0.5~3초 뒤 새 마스터(그때까지 받은 값으로), Owner 대상 이벤트는 받는 쪽 오너가 없으면 유실, 서버 시각 ±40ms, SaccTarget 피해 = 쏜 사람 → 표적 오너 이벤트(살아 보이면 3초 뒤 다시 쏨). 실행: `python Tools/aco_sync_sim.py [반복]`.
- 결과(시한 표적 3개, 시나리오마다 3000회):
  - 지금 코드의 **거짓 도주**(마감 직전에 맞혔는데 피해가 오너에게 늦게 와서 도주 판정 → 미션 실패) 0.7~1%/미션, 배치 직후 마스터가 나가면 3.5%. 개선(마감 = 생성기 배치 시각 + 제한, 도주 판정 유예 `TstEscapeGrace`)으로 유예 0초 0.9%, 1초 0.2%, 2초 0.13%, **3초 0%**(기본 3초). 유예 때문에 마감 뒤 인정되는 격파는 미션당 0.1개 정도(플레이어에게 유리한 쪽).
  - **표적 중복**: 배치 직후 마스터가 나가면(생성기 상태는 나갔는데 관리자 '배치함'은 유실) 새 오너가 같은 태그로 다시 요청 → 지금 코드는 4% 확률로 같은 표적이 둘(하나만 부숴서는 안 끝나 도주로 실패하기도 한다) → 생성기가 같은 태그·같은 분류를 다시 놓지 않게 막아 0%(`HasTaggedUnits` — 목표·호위·상륙전 배치 모두).
  - 멈춤(페이즈가 끝나지 않음) 0%, 늦게 들어온 사람의 HUD 어긋남 평균 0.6초 / p95 2.3초(관리자 값과 생성기·체력 값이 따로 도착 — 보이기만).
  - 관리자와 모듈이 다른 오브젝트면 새 페이즈 직후 이전 페이즈 값이 보인다(43%, 평균 0.13초·최대 4초) → 모듈 동기화 값에 페이즈 번호를 찍어 다르면 무시하면 0%.
  - 호위 이동 시간 보너스: 더한 값과 '더했음'이 같은 관리자 오브젝트라 함께 오간다 — 오너 교체로 두 번 더해지는 일 0%, 새 오너가 다시 더할 때 지난 만큼 덜 더해진다(평균 0.85초, 최대 4초).
- 모듈 자체 동기화 규칙(`ACO_PhaseModule` 설명에 적었다): 판정은 관리자 오너만(모듈 오너가 아니면 가져온다), 상태 전이는 동기화 값 + 생성기 상태의 결정적 함수, 목표마다 다른 태그, 동기화 값에 페이즈 번호, 시각은 생성기 배치 시각 기준, 마감 판정엔 유예. 기반 클래스에는 동기화 방식을 붙이지 않고 모듈마다 붙인다.
- 남은 드문 경우: 페이즈 시작 0.2초 안에 마스터가 나가 새 오너가 **다른 종류**를 고르면 이전 종류 목표(같은 태그)가 함께 남는다 — 둘 다 부수면 끝난다. 확률이 매우 낮아(페이즈마다 0.1% 미만 추정) 두었다.

### 6-35. 기본 페이즈 9종 모듈화 (`ACO → Missions → Convert Built-in Phases to Modules`)

> 이 절의 변환 메뉴·`ReplacesBuiltin`·기본 코드 유지는 중간 단계다 — 6-38에서 기본 코드와 `ReplacesBuiltin`을 지웠고 메뉴는 `Create Default Phase Modules`로 바뀌었다.

- 메뉴가 관리자 아래에 모듈 9개를 만들고 관리자 인스펙터 값·`PhaseTypeWeights`·`BossMinPhase`/`TstMinPhase`와 무전 대사(종류별 `StartTexts`/`SuccessTexts`/음성, 실패는 `MissionFailedTexts`의 사유 칸)를 옮긴다. 모듈마다 `ReplacesBuiltin` = 기본 종류 번호 — 켜져 있으면 그 기본 종류는 무작위 선택에서 빠지고 모듈이 나온다. **기본 코드는 그대로** — 모듈을 끄면(`Enabled`) 원래대로. 확인이 끝나면 기본 코드를 지운다(다음 단계).
  | 모듈 | 대신하는 종류 | 동기화 | 판정 근거 |
  |---|---|---|---|
  | `ACO_PhaseDestroy`(Kind 0 타격 / 1 방공망 / 2 제공권 / 3 보스) | STRIKE·SEAD·AIR·BOSS | 없음 | 태그 목표 세기(`Manager.CountTaggedObjectives`) |
  | `ACO_PhaseQuota` | QUOTA | 없음 | 팀 점수 − 페이즈 시작 점수(둘 다 동기화), 목표 표시 안 함 |
  | `ACO_PhaseEscort` | ESCORT | Manual(보낸 요격 편대 수 + 도장) | 호위 대상 생사·도착(생성기) |
  | `ACO_PhaseConvoy` | CONVOY | 없음 | 콘보이 생사·도착(생성기) |
  | `ACO_PhaseIntercept` | INTERCEPT | Manual(호위 편대 보냄 + 도장) | 폭격기 생사·도착(생성기) |
  | `ACO_PhaseTimeSensitive` | TST | Manual(순번·잡은 수·배치함·다음 배치 시각 + 도장) | 표적마다 다른 태그, 마감 = 생성기 배치 시각 + 제한, 유예 3초 |
- **동기화를 줄이는 방법**: 보스 이름은 태그로 정한다(태그 % 이름 수 — 모두 같은 값, 동기화 없음). 시한 표적 마감은 생성기 배치 시각에서 계산한다. 할당량 진행은 이미 동기화되는 팀 점수에서. 꼭 들고 가야 하는 값(보낸 편대 수, 표적 순번)만 모듈이 Manual로 동기화하고 **도장**(관리자 페이즈 시작 서버 시각)을 같이 넣는다.
- **도장이 안 맞을 때(새 오너가 이번 페이즈 값을 못 받음)**: 시한 표적은 생성기 상태에서 순번·잡은 수를 다시 찾고(순번 0부터 배치된 표적을 따라가며 부서진 것은 잡은 것으로), 호위·요격은 '이미 보냈다'고 친다(지금 진행률까지의 요격 편대·호위 편대 — 두 번 보내지 않는다, 하나 빠질 수는 있다).
- 관리자 모듈 API(오너): `CountTaggedObjectives` / `GetTagged*`, `MakePhaseTag(sub)`, `SetModuleActiveTag`, `SetModuleProgress(완료, 전체, 파괴 이벤트로 셀지)`, `SetModuleSite`, `MarkModuleProgress`, `ScheduleModuleRelease`, `GetPlayerCenter`, `GetPhaseScoreStart`, `GetModuleTag`(표시를 숨긴 모듈도 쓰는 진짜 태그). 모듈 virtual: `WaveOnStart`(시한 표적 false), `MarksObjectiveTag`(할당량 false), `ShowsEscortRoute`(호위 계열 true — HUD 항로 표시), `GetClearBonus`.
- 보너스 페이즈(슈퍼에이스)는 관리자에 남는다(무작위 선택 밖, 미션 클리어 뒤에 붙고 제한 시간이 따로다).
- **검증 도구**: `Tools/aco_compile_check.py` — Unity가 마지막 컴파일에 쓴 응답 파일(Library/Bee/.../Assembly-CSharp*.rsp)과 Unity 컴파일러(DotNetSdkRoslyn)로 ACO 스크립트만 컴파일해 C# 오류를 잡는다(U# 고유 제약은 Unity에서). `Tools/aco_sync_sim.py` — 시한 표적 모듈 설계('module': 상태가 관리자와 다른 오브젝트, 도장이 안 맞으면 복구)까지 넣었다.
  - 결과(3000회): 모듈 설계는 기본·마스터 이탈·늦은 입장에서 거짓 도주·표적 중복·멈춤·잡은 수 틀림 모두 0%. 배치 직후 마스터 이탈에서는 16%가 복구 경로를 탔고 잡은 수 틀림 0%, 거짓 도주 0.07%(3000회 중 2회 — 4초 넘는 끊김이 겹친 경우). 지금 기본 코드는 같은 조건에서 거짓 도주 3.5%·표적 중복 4%.

### 6-36. 보너스 페이즈 모듈

> `ReplacesBuiltin`·변환 메뉴 언급은 중간 단계(6-38에서 지움).

- 모듈의 `BonusOnly`를 켜면 보너스 전용: 일반 무작위 선택에서 빠지고, 본 미션 클리어 뒤 보너스(관리자 `BonusPhaseChance`, `BonusMinPhases`)로만 나온다.
- 보너스 종류 고르기(관리자 `PickBonusType`, 오너): 후보 = 기본 슈퍼에이스(대신하는 모듈이 없고 풀에 쉬는 슈퍼에이스가 있으면 가중치 1) + 보너스 모듈(`Enabled`, `MinPhase` ≤ 본 미션 페이즈 수, 가중치 `Weight`). 가중치로 뽑고 모듈은 `IsFeasible`로 확인해 안 되면 빼고 다시. 고른 종류는 동기화 값 `_bonusType`에 남고 다음 페이즈 시작 때 그 종류로 시작한다.
- 보너스 공통 규칙은 관리자가 본다: 모듈 `BonusTimeLimit`(초)이 지나면 물러남(태그 철수, 보너스 없이 미션 클리어 — 배너 "PHASE n FAILED / 모듈 FailText", 무전 페이즈 실패 대사), 모듈이 `RESULT_FAIL`을 돌려줘도 물러남, `RESULT_REPLACE`면 건너뜀. 성공 보너스 = (`PhaseClearBonus` + `GetClearBonus()`) × `BonusScoreMultiplier`. 보너스 페이즈엔 시작 증원 웨이브·교착 웨이브가 없다. HUD 남은 시간은 모듈 `BonusTimeLimit`.
- 슈퍼에이스 보너스 = `ACO_PhaseTwins`(동기화 없음, `ReplacesBuiltin` = PHASE_BONUS) — 변환 메뉴가 관리자 `BonusEscorts`/`BonusTimeLimit`/`BonusClearBonus`와 무전 보너스 대사(시작·성공·페이즈 실패 칸)를 옮겨 만든다. 이름 `BONUS - {ACE}`(슈퍼에이스 이름으로 바뀐다).
- 새 보너스 종류는 `ACO_PhaseModule`을 상속해 `BonusOnly`를 켜고 관리자 아래에 두면 된다(Bake가 모듈 목록에 넣는다). 다음 후보: 에이스 편대, 스텔스·전자전 에이스, 공중 요새·포대 요새 등 슈퍼웨폰.

### 6-37. 페이즈 대사 = 모듈 (무전과의 역할)

- 페이즈 대사(시작·성공·실패)는 **모듈 인스펙터에서만** 정한다 — 기본 9종을 바꾼 모듈도, 앞으로 만들 모듈도 같다. 변환 메뉴는 무전의 종류별 대사를 한 번 모듈로 옮길 뿐이고, 그 뒤 무전의 종류별 칸(`StartTexts` 등)은 기본 코드 전용(모듈을 끈 종류)이다 — 기본 코드를 지울 때 함께 정리한다.
- 모듈 칸이 비면 무전의 공통 기본 대사(`DefaultStartText`/`DefaultSuccessText`/`DefaultFailText`, 미션 실패는 `MissionFailedTexts[0]`).
- 화자: 모듈 `StartSpeaker`/`SuccessSpeaker`/`FailSpeaker`(무전 `SpeakerNames` 순서, -1 = 무전 `PhaseSpeaker`). 이름 색·무전 채널(PTT)은 화자를 따른다.
- 무전이 계속 맡는 것: 언제 말할지(관리자 동기화 상태를 보고 페이즈 시작·끝·미션 끝을 알아챈다), 자막·음성 대기열·PTT, 미션 시작·완료 대사, 상황 대사 표(격추·경보·플레어·호위 피격·증원 — `Line*`).

### 6-57. 시한 표적 — TEL과 탄도탄

- **흐름**(`ACO_PhaseTimeSensitive`): TEL `Count`(3)대가 8초 간격으로 하나씩 나온다. 한 대에 `TimeLimit` 90초 — 앞 `LaunchDelay` 30초는 발사 준비(지상 표적, 공대지), 나머지 60초는 탄도탄 상승(공중 표적, 공대공). 체력은 하나(`NPC_TEL` 200 — 미사일 한 발)라 발사 전이든 후든 부수면 그 표적은 끝. 90초가 지나면 요격 불가 = 미션 실패(MISSILE LAUNCHED).
- **상승**(`ACO_TelUnit`): 등가속. 높이 = 발사 높이 + (천장 − 발사 높이) × (경과 / 60초)². 천장 = 씬 SAV 최대 고도(`AtmosphereThinningEnd` + `SeaLevel` = 19,812m — Bake가 넣는다). 해수면 기준 평균 330m/s, 끝 속도 660m/s, 가속도 11m/s². 10초 550m, 30초 5km, 50초 13.8km. 서버 시간 함수라 위치 동기화가 없다.
- **표적 전환**: 마커 둘(지상 30 / 공중 29)과 히트박스 둘을 시간에 따라 바꾼다. 표적 마커·레이더는 루트를 따라가므로 상승할 때 루트가 탄도탄과 올라가고, 빈 차체(`Chassis`)를 매 프레임 발사 자리로 되돌린다. 표적 마커 모양·약어(TEL → BM)와 레이더 종류도 발사하면 공중으로 바뀐다(`IsTelAirborne`). 공대지 미사일이 날아가던 중 발사되면 마커가 꺼져 표적을 놓친다.
- **사라짐**: 파괴되면(발사 전/후) 차체까지 사라지고 폭발만 `BlastTime`(6초) 남는다. 다음 표적으로 넘어간다는 건 앞 표적이 파괴됐다는 뜻이라 페이즈 변경 때 따로 거두지 않는다. 놓치면 미션 실패라 리셋으로 정리된다.
- **전용 풀**: `GroundUnits`에 있지만 `IsGroundMover`로 일반 지상 배치에서 빠진다(`IsTelUnit`). 배치는 `OBJ_TEL`. 시작 시각은 생성기가 `SetStartTime`으로 넣는다. Bake가 프리팹이 없으면 만들고 풀에 3대를 넣는다(`Count`를 늘리면 `TelPoolSize`도). 모델은 임시 큐브(`ACO_TelBuilder.cs`).
- **표시·대사**: 진행 글자 `2/3  LAUNCH 0:12` → `2/3  INTERCEPT 0:42  ALT 24000ft`. 관제 대사(`LineSpotted`·`LineLaunch`·`LineLimit`(`LimitWarnTime` 15초 전)·`LineTelDown`·`LineMissileDown`, 음성 칸 있음)를 모든 클라이언트가 TEL 상태를 보고 각자 재생한다. 이전 기본 대사는 Bake가 새 문구로 바꾼다.

### 6-58. 함대전 지원

- **흐름**(`ACO_PhaseFleet`, 보너스 5000, 시작할 때 제한 시간 +5분): 아군 기함(순양함)·호위함 2척과 적 항모전단(항모 1, 순양함 2, 구축함 3)이 10km 거리에서 서로 다가가 3.5km에서 멈추고 포격전을 벌인다. 적 항모(태그 목표) 격침 = 성공, 아군 기함 격침 = 미션 실패(FLAGSHIP LOST). 항모가 살아 있는 동안 `LaunchInterval`(50초)마다 전투기 2·공격기 2가 나온다. 끝나고 `ReleaseDelay`(20초) 뒤 함대에 쓴 함선을 모두 거둔다(`RequestReleaseFleet` — 격침 연출이 보이게). 곧은 바다가 없는 지형이면 나오지 않는다.
- **이동**: 위치 동기화 없음. 적 함선은 `ACO_Warship.MissionAdvance`(스폰 방위로 곧게 가서 멈춘다 — 시간 함수), 아군은 `ACO_EscortUnit` 해상 항로(2점, `ARRIVE_STOP`, 함대 속도로 `SetSpeedOverride`). 양쪽 다 `FleetSpeed` 14m/s, (10km − 3.5km) / 2 = 3.25km를 약 3분 50초에 간다(`_fleetContactMs`). 호위함 기본 속도(6)는 함대전에서만 바뀐다.
- **함종 정리**: `BB`로 쓰던 것은 슬라바급이라 순양함으로 바꿨다(`CG`, Cruiser — Bake가 이름을 고친다, 프리팹 이름 NPC_Warship·저장 키는 그대로). 전함은 없다. 구축함(소브레멘니급) `DD`. 순양함·구축함·호위함은 기존 풀을 함께 쓰므로 일반 타격 페이즈에도 나온다. 항모(`ReservedForFleet`, 생성기 `Carrier`)만 함대전 전용. 기함은 `ROLE_FLAGSHIP`이라 다른 호위 페이즈 후보에 섞이지 않는다.
- **무장**: 주포는 전차와 같은 `ACO_AAGunSite` + `ACO_NPCGun`(파티클 탄, 사거리 4~4.5km), VLS는 대공·대함 겸용 — 적 VLS·함포의 표적에 아군 지상 레이어(26)를 더하고 최저 고도를 푼다(Bake가 씬 값을 고친다 — 모델을 직접 바꾼 프리팹을 다시 만들지 않는다). CIWS는 그대로 대공·요격. 상륙전 LCAC도 근처 적 함선이 있으면 노릴 수 있다.
- **기함 우선**: 수송기처럼 표적 쪽 값이다 — 기함 `AttackPriority` 2.5km. 적 전투기뿐 아니라 포대·VLS도 따르도록 `PriorityForSites`를 켰다(표적이 처음 보일 때 부모의 ACO_EscortUnit을 찾아 캐시). 거리에서 이 값을 빼서 고르므로 3.5km 거리의 기함은 약 1km 안의 항공기보다 먼저다 — 플레이어가 바짝 붙으면 플레이어를 쏜다. 수송기(3km)도 켰다 — 호위 페이즈에서 SAM·대공포가 수송기를 먼저 노린다. 나머지 유닛은 꺼져 있다. 기존 프리팹은 Bake가 한 번만 켠다(`PriorityDefaultsApplied` — 그 뒤 체크를 꺼도 유지된다).
- **함재기**: 전용 유닛 없이 일반 전투기·공격기 풀을 쓴다. 항모 발진이면 `ACO_NPCFighterAI.CarrierVisuals`가 켜지고 숙련도 칸(Rookie·Veteran·Ace)이 꺼진다(비우면 숙련도 외형 그대로, 동기화 `_fighterCarrier`). 출격 때마다 전투기 → 공격기 순으로 `LaunchSpacing`(4초)마다 한 기씩, 뱃머리 앞(`CarrierLaunchForward` 165m, 높이 `CarrierLaunchHeight` 40m)에 뱃머리 방향으로 나타나 기함 상공(고도 `SpawnAltitudeMin~Max`)으로 올라간다. 항모가 아군 함대를 보고 있어 곧장 아군 쪽으로 날아간다. 쉬는 기체가 없으면 그 기체는 건너뛴다.
- **잠재우기**: 포대는 플레이어가 멀면 잠들지만, 함선 선체 마커에는 SaccEntity가 없어 '조종 중'으로 치므로 양쪽 함대는 서로 가까우면 깨어 있다. 그래서 플레이어가 멀어도 포격전은 계속되고, 돕지 않으면 기함이 진다(아군만으로 이길 수도 있는지는 균형 확인). 같은 이유로 일반 페이즈에서도 적 함선 포대가 근처의 아군 함선·LCAC가 있으면 깨어 쏜다.
- **모델**: 기함 Ticonderoga, 항모 Kuznetsov(Low Poly Warship Collection, 2.3배 — 172m, 300m), `ACO_FleetBuilder.cs`. 포대 자리는 어림값이다.
- **설치**: Bake가 프리팹이 없으면 만들고 풀에 넣으며, 모듈 `Phase_Fleet`(4페이즈 위주, PhaseWeights {0, 0, 0, 2, 0.5})도 만든다. 호위함 2·순양함 2·구축함 3은 풀에 있는 만큼 나온다.

### 6-75. 함대전 대사 표·항로 검사

- **대사**: `ACO_PhaseFleet`이 `ACO_PhaseBoss`를 물려받아 요새·랜스 포대와 같은 상황별 표를 쓴다(상황 5가지, 적 줄 뒤에 아군 줄). 화자는 셋이다: 적(`EnemyName` "CARRIER GROUP"), AWACS(관제 이름·색), 함대장(`AllyName` "FLAGSHIP"·`AllyColor`, 아군 무전 채널). 기함 입장의 교전 시작·기함 피해 줄은 함대장, 함재기 출격·항모 피해 줄은 AWACS가 말한다. 예전 개별 필드(`LineContact` 등)는 없앴다.
- **섬 통과 원인**: `FindFleetLine`이 가운데·아군 시작·적 시작 세 곳의 바다만 재고, 다가가는 길은 재지 않았다.
- **처리**: 양쪽 함대가 지나는 길을 대열 폭 전체로 `FleetLaneStep`(200m) 간격으로 잰다(`LaneIsSea`, 앞뒤·좌우 여유 `FleetLaneMargin` 200m). 폭은 호위함·순양함·구축함 수로 계산하고, 적 쪽 길은 구축함이 먼저 나가는 `FleetSpacing`까지 포함한다. 멈춘 뒤 두 함대 사이는 지나지 않으므로 섬이 있어도 된다.
- 검사가 엄격해진 만큼 자리 하나에서 방향을 4개(45도 간격) 시험한다. 그래도 못 찾으면 함대전은 그 페이즈에 나오지 않는다.

### 6-265. 호위 페이즈 증원 — 콘보이 웨이포인트 매복 · 상륙전 2차 공습
- 배경(사용자 "콘보이 호위랑 상륙전, 적 한 번 스폰하고 끝이야?"): 두 페이즈는 시작할 때 적을 한 번 배치하고 끝이었다(공통 웨이브 — 2페이즈부터 시작 웨이브, 교착 웨이브 — 만 있었다). 앞쪽을 정리하면 뒤로 갈수록 한산했다.
- **콘보이 웨이포인트 매복**(사용자 "웨이포인트마다 매복이 있으면 좋겠어"): 매복조를 처음에 한꺼번에 깔지 않고(`RequestDeployEscort` 매복 0), 항로의 웨이포인트(중간 경유점들 + 목적지 — 기본 4점 항로면 3곳)마다 차례로 낸다.
  - 웨이포인트 k의 매복은 콘보이 선두(살아 있는 VIP 중 가장 앞선 차량)가 웨이포인트 k − 1을 지나는 순간 출발(첫 웨이포인트 몫은 출발과 함께).
    한 지점 매복의 출발점은 생성기 `PointAmbushApproachDistance`(700m — 일반 매복 1500m의 절반 남짓): 전차(10m/s)가 약 70초에 자리에 닿아, 콘보이(20m/s)가 웨이포인트 사이 약 2~3km(100초 남짓)를 오는 동안 먼저 기다린다(1500m면 150초라 늦었다 — 점검에서 고침). 곡사포는 원래 400m, 헬기는 100m/s라 그대로.
  - 수: 웨이포인트마다 `WaypointAmbushGroups`(1)조, `FinalAmbushExtraFromPhase`(3) 페이즈부터 목적지에 1조 더(예전 2 + 페이즈 총량과 비슷). 종류 · 옆 거리 · 접근 거리는 예전 매복과 같다(생성기 `PlaceAmbushGroups` — 예전 `PlaceAmbushes`도 이걸 쓴다).
  - 새 생성기 API `RequestAmbushAt(점, 방향, 조 수, 이동 방식, 종류 고정)` — 한 지점 옆 매복(태그 없음, 목표 아님). 파괴된 유닛을 다시 쓴다.
  - 무전(AWACS, 음성 `Convoy/Convoy_Ambush` · `Convoy_Final`): 두 번째 매복부터 "Enemy reinforcements inbound! Cover the convoy!", 목적지 매복은 "Enemy reinforcements inbound! Get the convoy home!". 첫 매복은 시작 대사가 대신한다.
    처음엔 "다음 통과 지점에 적이 몰려온다" · "목적지에 적이 집결" · "공격기와 헬기 접근"처럼 무엇이 어디로 오는지 말했는데, 매복이 실제로 놓였는지(풀 · 자리)는 화면마다 알 수 없어 안 오면 틀린 말이 된다 — 사용자 "적이 접근 중이라고 하자, 증원 대사 거의 그대로"로 공통 증원 대사(radio.chatter.06)에 대상만 붙였다(escort-waves-2).
- **상륙전 2차 공습**(사용자 "10km 중에 3km로"): 선두 LCAC가 해변까지 `StrikeRemaining`(3km — 항로 10km 중 7km 지점)에 들어오면 한 번 — 공격기 `StrikeAttackersBase`(2) + `StrikeAttackersPerPhase`(1) × (페이즈 번호 − 1)기(상륙 해변에서 6~9km 밖에서 진입, 풀에 없으면 헬기만) + 적 헬기 `StrikeHelicopterGroups`(1)조(선두 LCAC 앞 1.2km 항로 옆 바다 위로). 무전 "Enemy reinforcements inbound! Cover the landing craft!"(음성 `Amphibious/Amphibious_Strike`). 처음 제안 해변 2km는 너무 가깝다고 해서 3km.
- 판단은 동기화 값 없이 호위 대상 진행(생성기 배치 시각 기준 — 모든 화면이 같은 값)만으로 — 대사는 각 화면이 0.5초마다 보고 같은 순간에 낸다(이 페이즈를 처음 보는 화면은 지금 상태를 기준으로 삼아 지난 대사를 듣지 않는다).
  - 오너가 바뀌면 새 오너는 이미 지난 웨이포인트 몫(이미 3km 안이면 2차 공습)은 앞 오너가 냈다고 본다 — 넘기는 순간과 겹치면 하나를 놓칠 수 있다(드묾, 중복은 없다).
  - 매복 · 2차 공습을 내면 교착 웨이브 기준 시각을 지금으로(`MarkModuleProgress`) — 새 위협이 나온 직후 엉뚱한 증원이 오지 않게.
  - 풀에 남은 유닛 · 자리가 없으면 그 매복은 건너뛴다(로그). 콘보이 도착 · 전멸 뒤엔 내지 않는다.
- 적용: Setup Check 튜닝 escort-waves-1(씬 모듈 음성 칸 채우기 + 무전 연결 — Bake가 콘보이 · 상륙전 모듈에 `Chatter`를 넣는다), 번역 `radio.phaseconvoy.04 · 05`, `radio.phaseamphibious.04`.

### 6-270. 시가지 정밀 타격 — 민간 차량 사이에 숨은 적 지휘 차량 (`ACO_PhasePrecision`, `ACO_CityVehicle`, 생성기 `OBJ_CITY`)
- 사용자 요청("적고가치표적이 민간인가 섞여있는거야" → 도시 안 주차 · 가까이 가야 식별 · 감점 + 한도 실패, "일부는 도시내 도로를 달렸으면", "실패감점은 1천점, 3대째실패, 팀점수와 파괴한사람 본인 감점, 대공포넣음, 2페이즈부터", "제일높은빌딩의 절반정도 높이에서 지나가면 식별").
- **배치**(생성기 `DeployCity` — 관리자 오너의 요청 `OBJ_CITY`: count = 적, tier 자리 = 민간 태그, minDist 자리 = 민간 수, focus = 도시): 가장 가까운 도시의 블록 칸(지형 `GetCityCellCenter` — 블록 도로 격자 x 86.6m · z 100m) 도로 위에 적 `EnemyCount`(3)대 — 앞 `CityEnemyDrivers`(1)대는 블록 둘레를 돌고 나머지는 도로가 주차, 적마다 둘레 30~80m에 민간 2~4대(범위 무기면 휘말린다), 그다음 주행 민간 `CityCivilianDrivers`(5)대까지, 나머지 민간은 아무 도로가 — 민간 합계 `CivilianCount`(14). 도시 바깥(반경 + 450m)에 대공포 2~4문(태그 없음).
  - 주차: 가까운 도로 가운데선에서 5.25m 옆(작은 길 반폭 6.5m), 교차로에서 12m 넘게, 오른쪽 차선 방향, 서로 14m 이상. 주행: 교차로에서 출발해 앞 1~2칸 × 옆 1~2칸 사각 고리(좌우 회전, 칸 가장자리 30m 안쪽에 다 들어가는 것), 오른쪽 차선(2.5m — 주차 차량과 겹치지 않게) · 모서리 반지름 6m, 초속 10~15.6m. 위치 = (서버 시각 − 배치 시각) × 속도 — 따로 동기화하지 않는다.
  - 차 하나의 역할 · 변형 · 주행 · 고리 · 속도는 정수 코드 하나(지상 동기화의 `_groundLeader` 칸 — 함선만 쓰던 칸)에 싣는다(`ACO_CityVehicle.MakeCode`). 새 동기화 배열 없음.
- **식별**: 처음엔 모두 회색 `?`. 누군가(플레이어 위치 — 관리자 오너가 0.25초마다 본다) 차량에서 직선 `IdentifyDistance`(80m → 바뀜: 200m, 사용자 "정밀타격 인식 한 200m로하자" — 튜닝 `precision-identify-200-1`) 안으로 지나가면 그 차량 식별 → 적 = 빨간 TGT(목표), 민간 = 초록 CIV(락온 막힘 — `ACO_LockGate`). 건물 가림은 따지지 않는다. 식별 값은 32비트 하나(`_ident` — 차량 순번 = 이번 태그 차량의 풀 번호 순)로 모두에게 공유되고 유지된다. 바뀜(같은 날): 처음엔 수평 500m 안 + 도시 바닥 위 "가장 높은 빌딩 × 0.5"(최소 60m) 아래였다 — 사용자 "직선 80m정도로 할까". 빌딩 높이 표(`CityBlockTopHeights`, Bake가 잰다)는 남겨 둔다.
- **점수 · 실패**: 적 차량 +600(페이즈 배율), 민간 차량 −1000(`CivilianScore` — 배율 없음, 팀 점수 + 파괴한 사람 개인 점수 · 격파 수에 안 들어감, 작전 기록 빨간 `CIVILIAN -1000`, 격추 무전 없음). 민간 `CivilianFailCount`(3)대째 = 미션 실패("TOO MANY CIVILIAN CASUALTIES"). 적을 모두 부수면 성공. 개인 보상은 0 아래로 내려가지 않는다(기존).
- **무전**(관제): 시작 · 첫 적 식별 · 민간 피격 · 2대째 마지막 경고 · 적 격파(마지막은 성공 대사) · 성공 · 실패. 늦게 들어온 사람은 지난 대사를 듣지 않는다. 번역 `radio.phaseprecision.01~07`. 음성 `Audio/AWACSVoiceLines/Precision/`(AWACS eleven_v4, 7줄 — `aco_voice_lines.json` precision_*), 모듈 연결은 `ACO_VoiceLines.ApplyPhase`(모듈을 만들 때 · Setup Check 음성 항목).
- **풀 · 설정**: 도시 차량 `NPC_CityVehicle` 20대(지상 풀 — 일반 배치 · 증원에서 뺀다, Setup Check가 넣는다), 모듈 `Phase_Precision`(MinPhase 2, Setup Check 보스 모듈 목록에서 만든다). 모델 `Tools/aco_city_vehicle_model.py`(민간 승용차 4색 · 밴 3색 · 버스 2색, 군용 지휘 · 통신 차량 — 204~364 삼각형, 256px 색 칸 텍스처 하나).
- 표적 마커: 새 종류 미확인(회색 ?) · 민간(초록 CIV — 바뀜(6-304 · 6-305): 민간 하늘색 · 미확인 짙은 노랑, ? · CIV 글자는 숨기고 목표만 TGT) — 목표처럼 멀리서도 보인다. 재질은 Bake(`FillMarkerMaterials`)가 만든다.
- **검토 수정(같은 날 — 사용자 "예외상황이나 버그나 동기화오류등이 발생하는지 전체적으로 확인해줘")**:
  - 파괴 수(실패 판정 · 진행 줄 · 무전)는 관리자 집계와 같은 규칙 — 체력 0이고 이번 배치에서 살아 있는 걸 봤거나 배치 후 `ObjectiveSettleTime`이 지난 것만. 지난 페이즈에 부서진 차를 다시 쓸 때 체력이 차기 전 몇 프레임을 민간 파괴로 세어 바로 실패하던 것.
  - 페이즈가 끝나면(성공 · 실패 · 교체 — 모듈 `End`) 민간 태그 차량을 거둔다. 남겨 두면 다음 페이즈에 맞혀도 감점이고, 같은 페이즈 번호의 시한 표적 태그(`MakePhaseTag(1+k)`)와 겹쳤다. 무전 · 진행 줄은 페이즈가 진행 중일 때만.
  - 레이더 · 전술 지도: 도시 차량은 식별된 적만 보인다(`IsCityContactHidden` — 미확인 · 민간을 빨간 목표로 그리지 않는다).
  - 웨이브 증원은 살아 있는 적 차량 대신 도시 가운데 기준으로 둘레(`FocusGroundRadius` 2500m의 30~100%)에 흩어 놓는다(`WaveAroundSite` — 사용자 "증원웨이브는 그냥 도시주변에 흩뿌리게 해줘").
  - 늦게 들어온 사람: 이미 부서진 차는 탄 모습으로 선다(주행 차는 부서진 자리를 몰라 지금 고리 위치). 도시 차량도 고정 최대 체력(6-249)을 받는다.
  - 진행 줄 · 마지막 격파 대사는 놓인 적 수 기준. 식별은 이번 배치가 적용된 차만 본다(예전 자리로 식별되지 않게). 감점 격파는 조종사 격파 수에 안 넣는다. 작전 기록 `CIVILIAN`은 번역 키 `log.civilian`. 블록 칸 기록에 못 든 도시는 고르지 않는다(`FindVehicleCitySite` — 공중 요새 · 육상전함 · LUNA의 `FindCitySite`는 그대로).
- **2차 검토 수정(같은 날)**:
  - 태그: 적 = 관리자가 시도마다 주는 태그, 민간 = 그 + 20(`CIVILIAN_TAG_OFFSET`), 모듈 동기화 `_tag`. 고정 `MakePhaseTag(1 · 2)`는 같은 페이즈 번호의 시한 표적 TEL 태그와 겹쳐, 교체 순간 오너가 나가면 배치가 "중복"으로 무시되거나 TEL을 적 차량으로 셌다.
  - 파괴 수 · 식별 표시는 이 화면에 이번 배치가 적용된 차만(`GetStartMs` = 배치 시각) — 동기화가 늦게 온 재사용 차의 지난 체력으로 실패하지 않게.
  - 교착 웨이브의 적 전력(`CountAliveEnemies`)에서 민간 도시 차량을 뺀다(세면 잔존 비율이 0.5를 넘어 웨이브가 막혔다). 적을 못 놓으면 도시 방공도 깔지 않는다.
  - 락온: 어디서도 락온되지 않는 표적(`ACO_LockGate` MODE_BLOCK 켜짐 — 식별된 민간 차량)은 무장 후보에서 뺀다(`ACO_DFUNC_Missile.IsCandidate`). 예전엔 칸을 차지해 테두리만 뜨고 옆의 적으로 넘어가지 않았다. 미식별 차량은 테두리 · 락온 그대로. BORDERLESS 정면 원뿔은 그대로.
  - 마지막 적과 세 번째 민간이 한 번에 부서지면 실패(사용자 "같이폭발하면 실패처리로해줘"). 진행 줄 식별 거리는 거리 단위 설정을 따른다.
- **3차 검토 수정(같은 날)**:
  - 적을 모두 부숴도 1.5초(`CLEAR_HOLD`, 관리자 오너 로컬 시각) 동안 민간 수를 더 보고 성공 — 같은 폭발이어도 차마다 소유자가 다르면 체력 동기화가 다른 프레임에 와서 성공이 먼저 났다(그 뒤 민간을 거둬 3대째가 세어지지도 않았다). 보류 중에는 `HoldsResult`가 참이라 미션 제한 시간으로 실패하지 않는다(남은 1~2초에 마지막 적을 잡아도 성공).
  - 늦게 켜진 화면의 무전 기준은 모든 차에 이번 배치가 적용되고 1.5초 뒤에 잡는다. 모듈 값을 못 받은 새 오너가 첫 Tick 전에 끝내면 관리자 목표 태그 + 20으로 민간을 거둔다. 적을 하나도 못 놓으면 민간도 놓지 않는다.
  - HUD 표적 마커 풀 64 → 96(`ACO_HUD` 판 3 — 도시 차량 17대가 함께 뜨면 아군기 · 폭격기 마커가 모자랐다, 사용자 "그냥 갯수를 늘리면돼지않아?").

### 6-271. 터널 은신 발사대 — 터널에서 나와 쏘는 TEL (`ACO_PhaseTunnel`, `ACO_TelUnit` 터널 모드, 생성기 `OBJ_TUNNEL`, 지형 터널 막힘 검사 · 바깥 폭격 차단)
- 사용자 요청("이번엔 터널미션만들자" → 터널 은신 발사대, "발사준비는 10초만에 올려서 쏘는걸로", "터널안에 대공포만 한두대 · 출입구엔 sam도 섞어서", "지형생성때 터널이 막히지않는지 체크", "외부폭격이 내부까지 전달되면안돼" → 터널 전용 차단).
- **흐름**: 터널 랜드마크가 있는 지형, 2페이즈부터. TEL `TelCount`(3)대가 터널 안에 숨어 있다(짝수 순번은 +z 입구, 홀수는 −z 입구로 나간다 — 입구에서 120m 안쪽부터 200m 간격). 페이즈 시작 `FirstDelay`(30초) 뒤부터 `Interval`(90초)마다 하나씩 중심선(곡선 터널은 휜 모양 그대로)을 따라 초속 10m로 나와 입구 밖 150m에 멈추고 `TunnelErectTime`(10초) 만에 레일을 세워 쏜다. 쏜 탄도탄은 시한 표적과 같이 `FlightTime`(60초) 안에 요격해야 하고, 놓치면 미션 실패. 셋 다 부수면(발사 전이든 요격이든) 성공. 터널 안에 숨은 TEL도 칠 수 있다(날아 들어가 기관포 · 로켓).
- **동기화**: 배치 시각은 지금 그대로, 입구 밖에 멈추는 시각(출격 지연 30 + 순번 × 90초 + 주행 시간, 초 — 생성기가 TEL 속도 · 멈춤 거리로 계산) · 터널 번호 · 나갈 입구를 지상 동기화의 `_groundLeader` 칸에 싣는다(`ACO_TelUnit.MakeTunnelCode` — 비트 0 입구, 1~2 터널, 3~ 멈춤 초). 발사 시각 = 배치 + 멈춤 + 10초라 지형과 무관하게 모두 같고, 나오기 시작하는 시각 = 멈춤 − 주행 시간(이 화면 지형으로 잰다). 2차 검토(같은 날): 처음엔 출격 지연을 실었는데, 터널이 아직 없는 화면은 주행 시간을 몰라 출격 시각이 지나면 바로 숨은 자리에서 27~47초 일찍 쏘고 돌아오지 않았다 — 이제 터널이 놓일 때까지 숨은 자리에서 기다리고(놓이는 순간 서버 시각으로 제자리), 이 화면에서 켠 뒤 60초가 지나도 없을 때만 숨은 자리에서 같은 시각에 쏜다(그 뒤에 놓여도 터널 모드로 바꾼다). 바뀜(같은 날 검토): 처음엔 배치 시각 = 출격 시각(미래)이었다 — 나오기 전에 들어온 사람은 그걸 부활로 보고 이미 부서진 TEL을 다시 채웠다. TEL은 이 화면 지형에 터널이 아직 없으면(늦게 들어온 사람 — 생성기는 지형을 기다리지 않고 유닛을 켠다) 숨은 자리가 터널 중심선 위인지(`IsOnTunnelAxis`) 계속 보다가 터널 모드로 들어간다. 출격 시각까지 안 놓이면 숨은 자리에서 쏜다. 이동 · 발사는 서버 시각으로 각자 계산 — 새 동기화 값 없음. 모듈 동기화는 도장 · 터널 번호뿐.
- **방공**(태그 없음): 터널 안 도로 가(축에서 18m) 대공포 1~2문, 양쪽 입구 밖 90m에 대공포 1 · 170m에 SAM 1(축 옆 45m, 바깥을 본다).
- **터널 막힘 검사**(지형 `TunnelClear`): 터널을 놓기 전, 입구 밖 180m부터 반대편 입구 밖 180m까지 중심선을 따라 20m씩 9줄(옆 −15 · 0 · +15m × 바닥 위 6 · 20 · 34m) Linecast로 지형(기둥)에 닿으면 막힘 — 곡선형이 막히면 직선형으로, 그래도 막히면 그 자리에 터널을 놓지 않는다(로그). 지형 기둥(`Terrain` 자식) 콜라이더만 센다 — 같은 층의 기체 · 유닛이 그 순간 지나가면 화면마다 답이 갈려 장소 번호가 어긋나기 때문(도시 매몰 검사 6-269도 같다).
- **바깥 폭격 차단**(`ACO_TerrainFeatures.SplashBlockedByTunnel`): 범위 피해(폭탄 · 로켓 `ACO_Ordnance`, 미사일 `ACO_Missile`, 지원 폭격 `ACO_SupportManager`)를 줄 때 폭발 지점 → 표적 사이에 터널 콜라이더(부모 이름 `ACO_Tunnel…`의 rock · concrete)가 있으면 그 표적은 건너뛴다. 터널 안에서 터지면 그대로 들어가고, 입구 앞에서 입구로 곧게 보이는 자리면 들어간다. 다른 지형(기둥)은 막지 않는다(밸런스 그대로). 직접 맞힌 피해는 그대로. 레이는 양쪽(폭발 → 표적, 표적 → 폭발)으로 쏜다 — 뒷면은 맞지 않아(`QueriesHitBackfaces` 꺼짐) 폭발점이 바위 표면 바로 안쪽이면 한쪽 레이가 바위를 못 맞힌다.
- **검토 수정(같은 날)**: 배치 가능 판정(`CanDeployTunnel`)이 이전 페이즈 목표 보호 태그를 보지 않는다(배치가 시작되면 보호가 이번 태그로 넘어간다 — 시한 표적 바로 다음에 TEL 3대 중 2대만 세던 것, 도시 차량 수도 같다). TEL은 최대 4대(`MAX_TELS`), 하나도 못 놓으면 방공도 깔지 않는다. 진행 줄 분모는 놓인 수. 늦게 켜진 화면의 무전 기준은 배치 1.5초 뒤에 잡는다(다시 쓴 TEL의 체력이 차기 전을 격파로 보지 않게).
- **2차 검토 수정(같은 날)**: 태그는 관리자가 시도마다 주는 태그(모듈 동기화 `_tag` — 고정 `MakePhaseTag(1)`은 시한 표적 첫 TEL 태그와 같았다). 무전 기준 · 진행 줄은 모든 TEL에 이번 배치가 적용된 뒤(`GetStartMs`). 바깥 폭격 차단의 되돌아오는 레이는 폭발점 0.5m 앞에서 멈춘다(폭발점이 바위 겉면 위면 그 면에 맞아 정상 범위 피해까지 막았다), 아무것도 안 맞는 경우는 배열 없이 끝낸다. 발사 뒤에 들어온 화면은 TEL을 출구 방향으로 돌려 놓고, 리롤 중(터널 기록이 빈 동안)에는 TEL을 옮기지 않는다. 도시 매몰 검사(6-269)는 새 최고점이 될 칸만 레이를 쏜다(고르는 칸은 같다).
- **3차 검토 수정(같은 날)**: 요격 실패 판정은 이번 배치가 적용된 TEL만 본다. TEL을 거둘 때(`MissionDespawn`) 발사 상태를 지운다 — 지난 미션에 쏜 TEL을 다시 쓸 때 적용 전 몇 프레임 동안 마감 지난 탄도탄으로 보여 바로 실패할 수 있었다. 터널 막힘 검사는 양 끝(입구 밖 끝, 바닥 위 6m)이 이웃 비탈 속인지 위에서 따로 본다(선분은 이미 들어가 있는 콜라이더를 못 맞힌다).
- **지형 터널 정보**: 놓은 터널마다 가운데 · 방위(곡선 휨 쪽 포함) · 반길이(칸 수 × 346.4 − 20m) · 휨 폭(2칸 50 · 3칸 130m — `TunnelCurve2C/3C`, 모델과 같아야 한다) · 자리를 기록 — `TunnelPoint(k, z, 옆, 위)` · `TunnelForward`.
- **무전**(관제): 시작 · 출격(새 음성 `Tunnel/`), 발사 · 지상 격파 · 요격 · 성공 · 실패는 시한 표적과 같은 문장 · 음성(`TEL/`). 번역 `radio.phasetunnel.01 · 02`. 진행 줄: `TEL 1/3  NEXT 0:42` → 나와 있으면 `LAUNCH 0:07`, 날고 있으면 `INTERCEPT 0:45`(빨강).
- **설정**: 모듈 `Phase_Tunnel`(Setup Check 보스 모듈 목록에서 만든다), TEL 풀은 시한 표적과 같이 3대. Bake가 TEL에 지형(`Features`)을 넣는다.

### 6-333. 브레이킹 포인트 — 대규모 공중전 (`ACO_PhaseBreakingPoint`, 일반 페이즈)
- **사용자 결정(2026-11-20)**: "적기가 계속 스폰되는 대규모 공중전" → 동기화 한도 검토(VRChat 전달 초당 약 22회, NPC 한 기 도그파이트 초당 약 1회, 교전 상대에게 소유권 넘김) → "동시 생존 상한을 두고 특정 지점으로 모든 항공기를 보내자, 아군도 2대, 특정 킬 수까지 웨이브 지속"
  → "아군 2기는 처음에만, 상한 16 고정, 킬 목표 20 + 인원 × 5(최대 40), 페이즈 아군 격추는 개인 점수 없음, 일반 페이즈" → 이름 "브레이킹 포인트", 대사에 퍼볼(난전) → "물러나다 디스폰, 물러나기 시작하면 락온 안 되게".
- **설정**: 적이 이 공역을 되찾으려고 공군 전력을 쏟아붓는다. 버티지 못할 만큼 떨어뜨리면(킬 목표) 적 공군이 무너져 물러난다.
- **교전 공역(ZONE)**: 플레이어 평균 위치에서 6~12km(NPC 공역 안), 고도 3km, 반경 6km. HUD 마커 `ZONE`(`ACO_TargetMarkers.ZoneLabel`), HUD 레이더 · 조종석 지도에 흰 테두리 원(`ZoneColor`). 모듈 공통 `HasZone/GetZoneCenter/GetZoneRadius`, 관리자 `GetActiveModule`, 레이더 허브 `GetZoneModule`.
- **적**: 공역 중심에서 9~13km 둘레에 2 · 4기 편대(기존 `OBJ_FLIGHT` 배치)로 나타나 공역으로 온다. 처음 8기, 그 뒤 15초마다 최대 4기 보충 — 살아 있는 적 전투기(배경 전투기 포함, `ACO_MissionGenerator.CountAliveFighters`)가 16기 미만일 때, 남은 킬 수보다 많이 띄우지 않는다. 모두 TGT(페이즈 태그).
- **아군 2기**: 페이즈 시작 때만(다시 오지 않는다). 지원 관리자 전용 편대(풀 10 → 12기, 맨 끝 편대 — 지원 호출 · CIC는 쓰지 않는다. 바쁘면 빈 편대)로 공역 가장자리(플레이어 쪽)에서 나타나 CIC 지역 편대처럼 공역 안에서 싸운다(`CallPhaseWingmen` → `NetWingmenPhaseStart`, 부른 사람 = 관리자 오너가 계산). 개인 점수 없음(`ACO_Wingman.SetCredit(false)` — 피격자 판정 · 아군 유닛 격추), 킬 수 · 팀 점수에는 들어간다. 지원 무전 · 쿨타임 없음.
- **킬 수**: 관리자의 적 전투기 격추 수(동기화) − 페이즈 시작 값. 누가 잡든(플레이어 · 지원 호출 아군 · 페이즈 아군 · 배경 전투기 포함). 진행 `KILLS 12/30  AIR 9`(AIR = 떠 있는 적).
- **기존 적도 공역으로**(사용자 "추천대로"): 페이즈 동안 1초마다 살아 있는 적 전투기(배경 전투기 포함 — 동시 생존 상한에 들어간다)의 집결 지점을 공역 중심으로 바꾼다(배치 번호로 한 기에 한 번, 모든 화면). 태그가 없는 배경 전투기는 물러나지 않고 클리어 뒤에도 공역 주변을 돈다.
- **물러남**: 목표에 닿으면(동기화 `_retreatMs`) 이 페이즈 태그의 남은 적이 사격을 멈추고(`HoldFire`) 공역 바깥 위(15km · +3km)로 빠진다. 락온 마커(`AAMTarget`)를 끄고 HUD 마커 · 레이더에서 뺀다(`ACO_NPCFighterAI.Retreating` · `SetRetreat`, 스폰 · 디스폰 때 되돌린다). 12초 뒤 디스폰(태그 해제)하고 클리어 — 물러나는 시간은 미션 시간에서 뺀다(`HoldsResult` · `AddModuleTime`). 그 사이 격추는 킬 수에 안 들어간다(팀 점수는 들어간다). 페이즈 아군도 이때 빠진다.
- **대사**(적 = ENEMY AIR WING, 아군 = WINGMAN, 번역 `radio.phasebreakingpoint.01~13`, 음성 `Audio/AWACSVoiceLines/BreakingPoint/BreakingPoint_L01~09 · Start · Clear`(Tools/aco_voice_lines.json `breakingpoint_*`, 튜닝 `breakingpoint-voice-1` — 카운트 줄은 숫자 없이 "Just a few more kills…") — 퍼볼은 첫 접촉 AWACS 한 줄만, 사용자 "퍼볼이 대사에 너무 많다". 절반 AWACS 줄은 "They're taking losses…"(사용자 "블리딩보다 손실을 입으며가 덜 어색"): 첫 접촉(적 · AWACS) · 새 웨이브(45초 간격) · 절반(적 · AWACS) · 남은 5 · 3 · 1기에 카운트(사용자 "5, 3, 1로") · 아군 격추(한 기마다) · 물러남(적 · AWACS). 아군 합류 · 아군 전멸 대사는 뺐다(사용자 "4인 코옵이라 혼자 남았다는 말이 안 맞아", 튜닝 `breakingpoint-lines-2`). 시작 · 성공은 페이즈 글자.
- **가중치**: 페이즈 1~5 = 0 · 0 · 1 · 3 · 0.01(사용자 결정 — 4번째 위주, 튜닝 `breakingpoint-lines-1`). 이동 시간 · 추가 시간 없음(페이즈당 400초 — 이동 시간은 호위 대상이 있어야 더해져서 처음부터 효과가 없었다). 이 페이즈만의 실패 조건 없음.

- **점검 뒤 수정**(에이전트): 보충은 새 종류 `OBJ_FLIGHT_MORE`(같은 태그로 더 — 생성기의 중복 요청 검사를 건너뛴다; 전에는 첫 웨이브 뒤 보충이 모두 버려져 클리어할 수 없었다). 모듈은 지금 진행 중인 페이즈일 때만 살아 있다(`GetActiveModule() == this` — 끝난 뒤 태그 0 배경 전투기까지 물러나게 하던 것). 물러나는 적의 락온 마커는 SaccTarget 애니메이터가 매 프레임 되돌려서 모듈 PostLateUpdate가 다시 끈다(`KeepLockHidden`). 아군 격추 대사는 격추된 수로 센다(`CountPhaseWingmenDown`). 공역은 Begin에서 focus로 다시 정한다. 적은 공역 뒤쪽(플레이어 반대 8km, 둘레 5km)에서 나타난다.
- **윙맨 대사 빼기**(사용자): 아군 격추는 AWACS "We lost a wingman! Keep fighting!"(BreakingPoint_L07 다시 만듦, 튜닝 `wingman-lines-awacs-1`).
- **바뀜(사용자 "TGT 굳이 안 넣어도 될 것 같아" · "스폰 위치는 zone 훨씬 가까이에서")**: 적기에 TGT를 달지 않는다(`MarksObjectiveTag` false — 태그는 물러남 · 정리에만), 스폰은 공역 중심에서 3 ~ 6km(튜닝 `caliburn-track-2`).
- **사용자 결정 뒤**: 물러나는 적의 락온 마커는 그대로 둔다(사용자 "락온 마커 냅두자" — 애니메이터가 되돌려 끄려면 매 프레임 다시 꺼야 했다). 잠글 수 있으니 HUD 마커 · 레이더에도 그대로 보인다(사격 멈춤 · 이탈만). 스폰은 공역 둘레 9~13km 그대로(사용자 "조금 가까운 건 괜찮아" — 뒤쪽 스폰 되돌림). 아군 편대 풀 12 → 14기, 맨 끝 두 편대가 페이즈 전용(앞 브레이킹 포인트의 편대가 아직 빠지는 중이어도 다른 하나로 — 사용자 "풀을 늘려두면 되지 않을까").

| 경우 | 처리 |
|---|---|
| 적 풀이 모자람 | 있는 만큼, 다음 보충 때 다시 |
| 목표 직전에 적이 많이 남음 | 닿는 순간 물러남 → 12초 뒤 클리어 |
| 아군 2기 격추 | 그대로 진행(다시 오지 않음), AWACS 대사 |
| 아군 편대 풀이 다 참 | 아군 없이 진행 |
| 플레이어가 공역을 떠남 | 벌칙 없음 |
| 오너가 나감 | 새 오너가 다음 보충 주기부터(킬 수 · 공역 · 물러남은 동기화 값) |
| 늦게 들어옴 | 공역 · 킬 수 · 물러남은 동기화, 아군은 부른 사람이 다시 알림, 지난 대사는 안 들음 |
| 미션 실패 · 종료 | 지금처럼 바로 정리(이탈 없음), 아군은 빠짐 |

### 6-348. 스코어 어택 사냥터 보충 (`ACO_PhaseQuota`)
- **사용자 요청(2026-11-22)**: "점수만큼 적이 스폰이 안 될 수 있어?" → 분석(사냥터 지상 14 · 전투기 4를 한 번만 놓음 — 점수 합 약 1,900~4,800점으로 목표 3,000에 모자랄 수 있고, 다 잡으면 교착 증원(전력 50% 이하 + 180초)까지 잡을 게 없음) → A안 "사냥터 보충".
- **보충**: 관리자 오너의 Tick에서 `RefillInterval`(10초)마다 이 페이즈 태그(`GetActiveTag`)의 살아 있는 지상 · 전투기(물러나는 기체 제외) 점수 합(`GetKillScore` — 배율 포함)을 센다. 남은 점수 × `RefillMargin`(1.25)보다 작으면:
  1. 살아 있는 지상 < `GroundUnits`이고 지상 풀이 남으면 사냥터 자리(Begin의 계획 자리 — 모르면 플레이어 평균 위치 둘레에서 다시 찾음)에 지상 `RefillGround`(4)대 — 새 종류 `OBJ_HUNT_MORE`(OBJ_HUNT와 같지만 같은 태그 중복 요청 검사를 건너뜀).
  2. 아니면 살아 있는 전투기 < `Fighters`이고 전투기 풀이 남으면 전투기 `RefillFighters`(2)기 — `OBJ_FLIGHT_MORE`, 사냥터에서 6~12km.
- 보충 유닛도 같은 태그 — 페이즈가 끝나면 남은 적은 예전처럼 배경 병력. 목표 점수 · 진행 표시 · 제한 시간 · 교착/페이즈 시작 증원은 그대로(보충으로 점수가 오르면 교착 증원은 거의 안 나온다).
- 부서진 같은 태그 유닛은 다시 꺼내 쓸 수 있다(`CollectFree` 2순위) — 관리자 Tick이 격추 점수(UpdateKills)를 먼저 세므로 점수가 사라지지 않는다.
- 오너가 바뀌면 새 오너가 타이머를 새로 시작하고 사냥터 자리를 다시 찾는다. 새 동기화 값 없음.

**수정 기록** — 아래는 버그 고침 · 값 조정 · 정리 기록이다.

### 6-38. 기본 페이즈 코드 정리

- 관리자에서 기본 9종 + 기본 슈퍼에이스 보너스의 판정·배치·이름·설명·실패 글자·UI 전용 조회(시한 표적·호위·폭격기·콘보이), 종류 상수(PHASE_STRIKE~PHASE_BONUS), 실패 사유 1~4, 전용 동기화 변수(_tst*, _bossName, _escortWaves), 사전 확인 계획(_plan*)을 지웠다(2200줄 → 1400줄). 페이즈 종류는 이제 모듈뿐(20 + 순서, 최대 30개). 모듈이 없으면 그 페이즈는 건너뛴다. 모듈의 `ReplacesBuiltin`도 지웠다.
- 점수 HUD 페이즈 줄은 모듈 진행 글자(비면 완료/전체), 무전 페이즈 대사는 모듈 대사(비면 공통 기본)뿐이다. 셋업 검사기가 켜진 페이즈 모듈이 없으면 경고한다.
- **씬 값 옮기기(끝남)**: 관리자의 페이즈별 설정과 무전의 종류별 대사·음성을 잠시 숨겨 남겨 모듈 10개로 옮겼고(씬 저장 확인 — 시한 표적 간격 3초·보너스 400, 보스 최소 페이즈 2, 보너스 180초·3000, 요격 편대 위치 0.3, 직접 넣은 대사·음성), 그 뒤 숨긴 값을 지웠다. 메뉴는 `ACO → Missions → Create Default Phase Modules`(기본값·기본 대사로 없는 모듈만 만든다 — 새 씬·지운 모듈 되살리기, 셋업 검사기 [고치기])로 바꿨다. 무전 `MissionFailedTexts`는 0번(시간 초과)만 쓰인다.
- 되돌리기: 모듈화 전 상태는 커밋 `2c24c86`(feature/aco-session-updates).

### 6-93. 함대전 함선 교전 조건

- **적 함선**: 최저 고도(20m) 때문에 해수면의 함선 마커가 걸러졌다. `ACO_PrefabTuning.TuneShip`이 프리팹의 VLS·ASM·함포에 `MinTargetAltitude` -100000, 엔티티 `AAMTargetsLayer`에 26을 넣는다. CIWS는 이름으로 구분해 건드리지 않는다.
- **사거리**: 두 함대는 3.5km에서 멈춘다. 탐지·추적 거리가 4.5km 미만인 무장만 5km·6km로 올린다. 직접 정한 ASM 4.5km는 유지한다.
- **교전 시점**: 시작 거리 10km, 양쪽 14m/s라 5km까지 약 3분 걸린다. 그 전에는 쏘지 않는다.
- **하늘**: 전부 꺼지면 `ACO_Weather`가 돌지 않아 맑음에 멈춘다. Setup Check의 하늘 항목으로 확인한다.

### 6-300. 페이즈 이름 · 목표 문구 통일 (`ACO_PhaseDestroy` · `ACO_PhaseEscort` · `ACO_PhaseConvoy` · `ACO_PhaseIntercept` · `ACO_PhaseTunnel` · `ACO_PhaseTimeSensitive` · `ACO_PhaseLandShip`)
- **사용자 요청(2026-11-19)**: "미션 이름이랑 목표 대상 명칭 등 이상하거나 통일되지 않은 부분 있어?" → 점검 결과 1(표기 불일치) · 2(빈 목표 설명) · 3(오타) → "1, 2, 3부터 해 줘". 4(이름 · 목표 · 실패 배너 번역)는 나중.
- **이름**: 에이스 형식 통일 — 혼자 `ACE - X`, 둘 `ACES - {ACE}`(→ ACES - HEADS & TAILS, 예전 `ACES - Head&Tail`), 편대 `ACE SQUADRON - X`: SHADE(예전 `SHADE SQUADRON`), 에이스 편대는 `ACE SQUADRON - {BOSS}`(이번 편대 이름 — VIPER · SPECTRE …, `ACO_PhaseDestroy.GetName`이 바꾼다. 예전엔 이름만 `ACE SQUADRON`이라 어느 편대인지 몰랐다).
- **실패 배너**: TIME SENSITIVE `INTERCEPT FAILED` → `MISSILE LAUNCHED`(TUNNEL HIDEOUT과 같은 상황 · 같은 무전).
- **목표 문구**: 미사일 발사대는 둘 다 `MISSILE LAUNCHERS`(TIME SENSITIVE의 BALLISTIC 뺌, TUNNEL은 "HIT THEM ON THE GROUND OR INTERCEPT THE MISSILE"로 같은 꼴 — 무전의 TELs는 그대로). 육상 전함 마지막 단계 `DESTROY THE REACTOR CORE BEFORE IT REACHES THE CITY`(무전 reactor · HUD 진행 CORE 잇기).
- **빈 목표 설명 채움**(페이즈 시작 배너 목표 줄): ESCORT `PROTECT THE VIP UNTIL IT REACHES ITS DESTINATION`(실패 VIP LOST · HUD 태그 VIP와 맞춤 — 호위 대상이 공중 · 지상 · 해상이라 transport라 하지 않는다), CONVOY `PROTECT THE CONVOY UNTIL IT REACHES ITS DESTINATION`, INTERCEPT `SHOOT DOWN THE BOMBERS BEFORE THEY REACH THE CITY`. 인스펙터 Description이 있으면 그것.
- **무전 문구 오타**(인스펙터 + 번역표 영어 칸 — 자막은 영어 원문으로 번역을 찾는다): `Tripple A` → `Triple-A`, `! you broke` → `! You broke`, `Hell of a job, guys` 마침표, 공백 두 칸 · 줄바꿈 앞 공백, 둥근 따옴표 ’ → '. 음성 파일은 그대로(낱말은 같다).
- 씬 값: Tuning `phase-names-1`(이전 값일 때만). 생성기 기본값(`ACO_PhaseModuleSetup`)도 새 이름.
- **확인**: 씬 페이즈 무전 문구 58줄이 모두 번역표 영어 칸과 같다. 이름 · 목표 · 실패 문구 출력 확인(위 값).

### 6-307. 스코어 어택 목표 · 사냥터 2배 (`ACO_PhaseQuota`)
- **사용자 요청(2026-11-19)**: "점수 벌기 임무의 점수 지금의 2배 정도 할까 하는데" → 분석(목표만 올리면 사냥터 병력 약 1,600~2,400점으로 모자람) → A안 "목표와 사냥터를 같이".
- 목표 1,500 → 3,000점(× 페이즈 배율 — 격추 점수도 같은 배율), 사냥터 지상 8 → 14대, 전투기 2 → 4기. 사냥터 밀도는 지금과 비슷하고 길이 · 전투가 약 두 배. 클리어 보너스(3,000)는 그대로.
- 풀이 모자라면(정적 지상 30대를 배경 병력 · 다른 목표와 나눠 씀) 있는 만큼만 놓이고, 나머지는 증원 · 배경 병력을 잡아 채운다(무엇을 잡아도 점수).
- 씬 값: Tuning `score-attack-x2-1`(이전 값일 때만). 스크립트 기본값도 같다.

## 게임 흐름·출격

### 6-15. 게임 진행 — 참가 명단 / 출격 준비 / 일제 출격 ✅ (`ACO_GameFlow`, `ACO_FlowButton`, `ACO_Teleporter`, `ACO → Create Game Flow`)

- **출격 카운트다운 잠금**(모두 READY → `AllReadyDelay` 10초): 리롤·페이즈 변경에 더해 **READY 해제, 새 JOIN(LEAVE는 된다), 무장 변경·해금 구매(`ACO_Loadout.Flow`), 강화 구매(`ACO_Shop.Flow`)**를 막는다(`IsLoadoutLocked` = 카운트다운 또는 시작 중 — 버튼은 거절음 + 안내, JOIN은 LOCKED, READY는 LAUNCHING... 회색). 오너 쪽(`NetJoin`, `NetToggleReady`)도 같은 조건으로 거른다. 패널마다 **카운트다운 판**(`ACO_FlowCountdown` — 패널 전체를 덮는 반투명 판 + 가운데 큰 숫자 "ALL READY - LAUNCH IN / 7 / LOADOUT AND UPGRADES LOCKED", 클릭은 막지 않는다)을 Bake가 상태 글자가 있는 캔버스마다 만들고 `CountdownOverlays/CountdownTexts`에 넣는다 — 매 프레임 초가 바뀔 때만 글자를 고친다. 소리(선택): `AllReadySound`(카운트다운이 시작되는 순간 한 번, 늦게 들어온 사람은 안 남), `CountdownTickSound`(마지막 `TickSeconds` 5초 동안 초마다).
- **장소**: 대기실(브리핑 + 격납고 한 방, VRChat 스폰 — 작전 콘솔·격납고 패널·작전 테이블을 함께 둔다) → 필드(항모). 이동은 자유 — `ACO_Teleporter` 버튼(UI 또는 콜라이더)으로 언제든 오간다. 격납고를 따로 두고 싶으면 `HangarPoint`를 넣으면 된다(예전 방식).
- **참가 명단**(수동 동기화, 칸 = 기체 `Aircraft[k]`, 최대 8, 기본 4): 로비 콘솔의 JOIN/LEAVE. 명단 밖은 관전자. 미션 도중에도 빈 칸이면 JOIN(난입). **미션이 끝나면 명단·준비를 비운다.** 나간 플레이어는 지운다. 요청은 `NetworkCalling.CallingPlayer`로 오너가 처리.
- **시작**: 로비 콘솔 페이즈 버튼은 다음 미션의 페이즈 수만 고른다(`ACO_MissionStartButton.Flow`, 게임 진행이 없으면 예전처럼 바로 시작). 무장·강화 후 READY → **명단 전원이 READY면 `AllReadyDelay`(10초) 출격 카운트다운**(`_launchEndMs`, 동기화) — 그동안 리롤·페이즈 변경을 잠그고(버튼은 안내 메시지), 누가 READY를 풀거나 새로 들어오면(전원 준비가 깨지면) 취소 → 끝나면 오너가 미션을 시작하고 `NetLaunchAll`로 일제 출격.
- **출격**(각자 자기 화면): 내 칸 기체의 오너 → SAV가 오너를 알아채면(`EntityControl.IsOwner`) 갑판의 내 칸 위치(`DeckPoints[k]`)로 순간이동(`ShouldTeleport`, `SetNoGsFor`, `SFEXT_O_VehicleTeleported` — SAV `SaccVehicleTeleporter`와 같은 방식) → 조종석(`SaccVehicleSeat.Interact`). 격추되면 SAV가 원래 위치(= 보관 장소)로 리스폰 → 격납고의 LAUNCH로 재출격(RESPAWNING 중엔 대기).
- **지형 리롤**: 브리핑(미션 전)에 명단에 있는 사람이 로비 콘솔의 REROLL TERRAIN으로 지형을 새로 만든다(`RerollCooldown` 30초 — 지형 + 병력 미리 배치라 무겁다, 리롤하면 READY가 풀린다). 명단 제목에 지형 프리셋(`TerrainNames`, 세우는 중이면 GENERATING). 미션은 **지금 지형 그대로** 시작한다 — 생성기는 미션 시작 때 지형을 다시 만들지 않고(6-188), 지형이 다 세워질 때까지 기다렸다 배치한다. 미션이 끝나면 참가자 기체가 모두 내린 뒤 새 지형(`NewTerrainAfterMission`, 비행 중에 섬이 바뀌지 않게).
- **보관**: 참가자 기체의 원래 위치는 안 보이는 보관 장소. 내려서 비어 있는 기체가 보관 장소 밖에 `IdleReturnTime`(30초) 있으면 그 기체의 오너가 `MoveToSpawn`.
- **관전자 탑승 차단**: 참가자 기체의 파일럿 좌석(`SaccVehicleSeat.IsPilotSeat`)은 시작할 때 `DisableInteractive` — 눌러서는 못 타고 LAUNCH(좌석 `Interact()`를 코드로 직접 부름)로만 탄다. 비행 중 명단이 비워져도 내리지 않는다.
- **패널**: 로비 콘솔(`ACO_MissionConsole` 2.4 × 1.5m) — 위 = **상태 배너**(`ACO_FlowBanner`: 큰 상태 "BRIEFING n/m READY"·"ALL READY - LAUNCH IN n"·"MISSION IN PROGRESS" + 내 상황에 맞춘 "NEXT: ..." 한 줄 + 자동 시작 카운트다운 + 거절 안내 빨강 6초), 왼쪽 = **작전 카드**(공용 설정 — 페이즈 −/+ 버튼과 큰 숫자 `ACO_FlowPhases`, "ABOUT n MIN"(`MinutesPerPhase` 5분 × 페이즈) + "SET BY 이름"/LOCKED `ACO_FlowPhaseInfo`, 지형 이름 + "NEW TERRAIN BY 이름" `ACO_FlowTerrain`, NEW TERRAIN 버튼 — 바꾼 사람은 `_phasesBy`/`_terrainBy` 동기화, 미션 뒤 자동 새 지형은 이름 없음), 오른쪽 = **명단 칸 카드** 8장(`ACO_FlowButton` Action 6 + `Slot` — 기체 수보다 많은 카드는 숨김. 칸 이름 = `SlotNames` 또는 기체 오브젝트 이름. 빈 칸 "+ OPEN - TAP TO JOIN"을 누르면 그 칸으로 참가(`NetJoinSlot`), 이미 명단이면 미션 전·기체에서 내린 뒤 칸 바꾸기(준비 풀림). 색: 빈 칸/다른 사람/내 칸(노랑, "(YOU)")/READY(초록)/AIRBORNE(파랑)), 아래 = **내 행동 버튼**(Action 7: 명단 밖 JOIN(미션 중 빈 칸이 없으면 SPECTATE) → 미션 전 READY/CANCEL READY → 미션 중 LAUNCH) + LEAVE(Action 8). 페이즈 −/+ = Action 4/5. 격납고(`ACO_Hangar` 2.8 × 1.9m) 아래 = 명단·준비 글자(`ACO_FlowStatus`) + READY + LAUNCH(그대로). 글자·버튼은 Bake가 이름으로 찾아 게임 진행에 연결하고, 출격 카운트다운 판은 상태 글자·배너가 있는 패널마다 만든다. 옛 콘솔(페이즈 1~5 버튼 + 글자 명단)도 계속 동작한다(셋업 검사가 새 프리팹을 권한다).
- **화면 암전**(`ACO_ScreenFader`, `ACO → Create Screen Fader`, 씬에 하나): 머리를 감싸는 검은 구(`ACO/MarkerOverlay`, 렌더 큐 4900 — 마커·HUD보다 위)의 알파를 0.3초 올리고 → 순간이동 → 0.4초 유지 → 0.5초 내린다. `ACO_Teleporter`, 관전, 브리핑실 귀환, 출격(탑승 전 어두워지고 오너 대기 중엔 유지)이 거친다.
- **귀환**: 미션이 끝나면(성공/실패) `ReturnDelay`(8초) 뒤 각 클라이언트가 자기만 브리핑실(`BriefingPoint`)로 — 단 **걸어서 안전지대(항모·기지 — 진행도 `SafeZones`) 안에 있으면 옮기지 않는다**. 참가자 기체에 탄 사람은 안전지대 안이어도 옮긴다. **기체에 탄 채 옮길 때는 모든 순간이동이 같다**(`TeleportLocal` — 귀환·격추 복귀·관전 자리): 암전을 먼저 시작하고(`Fade`) 다 어두워진 뒤(`FadeOutTime` + `ExitMargin` 0.05초) 내리고, 2프레임 뒤 옮긴다 — 그때 암전은 아직 어두운 채(`HoldTime` 0.4초)라 바로 옮기고 어두운 시간을 다시 센 다음 밝아진다. 내리는 모습·순간이동이 보이지 않는다. 내리기는 한 번만(못 내렸어도 되풀이하지 않는다). 암전이 없으면 바로 내리고 옮긴다.
- **관전**: 미션 중 명단 밖 사람의 격납고 버튼은 LAUNCH 대신 **SPECTATE** — 누르면 갑판(`SpectatePoint`)으로. 관전 카메라 등은 나중에.

- **여러 명 플레이 대비**(6-15 보강):
  - **브리핑 준비 완료일 때만 READY**: 생성기가 `_deploying`(배치 요청 대기 중, 동기화)을 알리고, 게임 진행은 지형이 다 세워지고 미리 배치가 그 지형(마지막으로 요청한 씨앗 `_expectedSeed`)에 끝났을 때만 READY(켜기)·리롤을 받는다. 그동안 버튼은 PREPARING / TERRAIN GENERATING. 전원 READY·카운트다운도 준비가 끝나야 시작. 미리 배치가 없고 생성기가 쉬고 있으면 오너가 15초마다 다시 요청(페일세이프 — 미션 뒤 새 지형을 끈 경우, 생성기 오너가 배치 도중 나간 경우 새 오너가 `_deploying`을 푼다). 그래서 미션 시작 때 다시 배치하는 경로(StartMissionDeploy의 RedeployAll)는 정상 흐름에선 쓰이지 않는다.
  - **입장 직후 리롤 금지**: 월드를 연 오너가 시작할 때 리롤 쿨타임을 센다 — 처음 `RerollCooldown`(30초) 동안 리롤 불가(첫 지형·미리 배치와 겹치지 않게).
  - **시작 잠금**: 시작을 요청하면 미션이 RUNNING이 될 때까지(최대 `StartTimeout` 45초) `_startingMs`(동기화)로 READY·리롤·페이즈 변경을 잠근다 — 중복 시작 방지.
  - **준비 카운트다운**: 명단 전원 READY면 10초 출격 카운트다운, 절반 이상이면 `ReadyCountdown`(60초) 뒤 READY 안 한 사람을 명단에서 빼고(관전자) 남은 전원으로 같은 10초 카운트다운. 밑돌면 취소.
  - **비행 중 잠금**: 참가자 기체가 하나라도 떠 있으면(미션 직후) READY·리롤을 받지 않는다(비행 중에 섬이 바뀌지 않게). 비행 중엔 LEAVE 불가.
  - **JOIN 칸 배정**: 빈 칸 중 기체가 비어 있는 칸을 먼저(명단에서 빠진 사람이 아직 그 기체를 타고 있을 수 있다).
  - **격추·탈출 복귀**: 미션 중 내 기체가 터졌거나 안전지대 밖에서 내렸으면 `ShotDownReturnDelay`(5초) 뒤 `HangarPoint`(비면 `BriefingPoint` = 대기실)로.
  - **보관 복귀 = SAV 전체 리스폰**(`SaccEntity.SendRespawn`, 모든 클라이언트): 탄약·연료·체력까지 다시 채운다(`MoveToSpawn`은 위치·체력만).
  - **명단 밖 시작 차단**: 게임 진행이 시작할 때 미션 관리자·생성기의 `AllowInteract`를 끈다.
  - **오너 교대**: 리롤 쿨타임(`_lastRerollMs`)·미션 뒤 지형 예약(`_terrainPending`)을 동기화해 오너가 바뀌어도 이어진다. 오너가 바뀌는 순간의 JOIN/READY는 사라질 수 있다(다시 누르면 된다).

### 6-28. 플레이 테스트 개선 묶음 (2026-11)

- **아군 유닛 격추 점수**: NPC 무기(ACO_NPCGun, NPC 런처의 ACO_Missile — `FromNpc`)가 SaccTarget에 주는 피해의 무기 종류에 `ACO_Missile.NPC_WEAPON_OFFSET`(100)을 더한다. 작전판은 그 값이면 조종사 칸에 파란 `ALLY UNIT`, 개인 점수·조종사 집계·격추 대사 없음(팀 점수는 관리자가 그대로 센다). 플레이어 기체(SaccEntity)에 주는 피해는 SAV 킬피드 때문에 원래 값 그대로.
- **텔레포트 속도 0**: 게임 진행·텔레포터·화면 암전의 TeleportTo 직후 `SetVelocity(0)` + 다음 프레임 한 번 더(방금 내린 항공기 속도로 튕기지 않게).
- **함선 격침 → 부위 파괴**: 원인 — 격침 때 부위에 보내던 `Silence`는 교전만 잠깐 멈췄고, 부위 SaccTarget 체력이 남아 락온 마커가 살아 있었으며 `_disabled`가 체력(> 0)으로 다시 계산되며 사격이 되살아났다. 이제 `Silence`가 부위 SaccTarget을 터뜨린다(오너, `SaccTarget.Explode`). 본체 부활(AttachedSpawn/NetRespawn) 때 부위도 함께 부활한다.
- **대사 분리**(EV_COUNT 21): `EV_ALLY_FLARE`(아군 플레어 — 장치의 `Friendly`, 호위 유닛이 출발할 때 `!Hostile`), `EV_CONVOY_HIT`/`EV_CONVOY_LOST`(호위 대상 중 지상·해상 = 콘보이, 공중 = 수송기 EV_ESCORT_*), `EV_ALLY_SMOKE`. 새 상황 기본 대사는 Bake가 씬의 대사 표 끝에 더한다(확률·쿨타임 배열도 늘림). 슈퍼에이스는 대사별 음성(`ClipSpawn/Salvo/Decoy/Half/Down`) — 있으면 `SayVoice`. **미사일 빗나감 대사**는 터질 때가 아니라 살아 있는 표적을 시커가 놓친 순간(UnlockTime 연속 무력화·시커 범위 밖)에, 플레어에 속으면 기존 DECOYED.
- **연막**(`ACO_FlareDispenser.SmokeMode`, 지상·해상 호위 유닛): 같은 반응 규칙으로 뿌리고, 미사일이 끌려가는 지점이 뿌린 자리에 머문다. 켜진 동안(`FlareActiveTime` — 6~8초 권장) `IsObscured()` — 적 NPC 기총(ACO_NPCGun)은 조준·사격·피해를 멈추고 NPC 미사일 런처는 락온을 잃는다. FlareParticles에 연막 파티클을 넣는다. **적 기총에 조준당할 때도** 뿌린다: 적 NPC 기총(ACO_NPCGun)이 이 유닛을 유효 각도 안에 넣는 순간(조준 체류 시작 — 조준 한 번에 한 번, 피해는 체류 0.5초 뒤부터라 그 전에) `ReportGunThreat` → 오너가 다음 확인(0.2초) 때 `GunSmokeChance`(0.5)로 굴린다. 횟수·간격(FlareSalvos·FlareCooldown)은 미사일 대응과 같이 쓴다. 기총 피해 판정이 원래 표적 오너 화면에서만 돌고 표적 오너 = 연막을 정하는 쪽이라 네트워크가 더 필요 없다(피해 감지 방식보다 가볍고, 맞기 전에 반응한다). 플레어(SmokeMode 꺼짐)는 기총에 반응하지 않는다.
- **기총 피해 강화**(진행도 `UP_GUN` = 기체 탭 6번째, 저장 ID `gun_damage`, 단계당 +8%, 28항목 — Bake가 27항목 배열을 저장 ID로 옮긴다): SAV 기총 피해는 탄 오브젝트에 묶여 플레이어별로 바꿀 수 없어서, 기총 탄 파티클(충돌 메시지를 보내는 것 — 조종사 화면에서만 충돌)에 `ACO_GunDamageBonus`를 붙여 같은 충돌에 '10 ÷ 표적 장갑'(또는 'd:값')의 (배수 − 1)만큼 덤 피해를 준다. Bake가 플레이어 기체의 탄 파티클에 붙이고 강화 확장(`GunBonuses`)에 연결한다.
- **아군기 표시**(`ACO_TargetMarkers.Flow`, Bake 연결): 다른 플레이어가 탄 참가자 기체에 파란 테두리(아군 항공기 모양) + `WINGMAN 칸 번호`(`WingmanLabel`), 목표처럼 멀리서도 보인다(`ShowWingmen`).

### 6-88. 자유 비행 모드

- **권한**: 작전 콘솔 `FREE FLIGHT` 버튼(`ACTION_FREE_FLIGHT`). 인스턴스 오너만 바꾼다(`Networking.InstanceOwner`, 호출자는 게임 진행 오너가 `NetworkCalling.CallingPlayer`로 다시 확인). 오너가 없거나 나간 인스턴스는 마스터가 맡는다. 버튼 아랫줄에 바꿀 수 있는 사람의 이름을 적는다. 미션·시작·출격 카운트다운 중에는 바꿀 수 없다. 같은 버튼을 다시 누르면 꺼진다.
- **켜면**: READY·준비 카운트다운을 비우고 `ACO_MissionGenerator.ClearAll`로 병력을 모두 거둔다(미리 배치 포함). 켜져 있는 동안 미리 배치·READY·미션 시작이 없다. 지형 리롤은 된다.
- **탑승**: LAUNCH가 바로 갑판으로 보낸다(명단 필요). 조종석 `DisableInteractive`를 풀어 명단 밖이어도 빈 기체를 눌러 탈 수 있다.
- **내릴 때**: 기체 회수(`ReturnIdleAircraft`)와 순간이동이 없다. 격추되면 평소처럼 격납고로 돌아가고 기체는 SAV가 보관 장소로 되돌린다.
- **사양 유지**: `ACO_VehicleUpgrades`가 내릴 때 강화 되돌리기·데칼 끄기·소모품 외형 끄기를 건너뛴다. 다시 타면 그 조종사 값으로 맞춘다. 격추되거나 기체가 회수되면(`SFEXT_G_ReAppear`, `SFEXT_G_RespawnButton`) 지운다.
- **끄면**: 미션이 끝날 때처럼 모든 클라이언트가 `ReturnToBriefing`으로 내려서 브리핑실로 돌아간다(걸어서 안전지대에 있으면 그대로). 기체는 `FreeFlightRecallTime`(20초) 동안 기다리지 않고 바로 회수한다. 모두 내리면 `_terrainPending`으로 새 지형 + 미리 배치(`NewTerrainAfterMission`과 상관없이). 명단은 유지한다.
- **쿨타임**: 켜고 끄는 데 `FreeFlightCooldown`(10초). 동기화된 시각이라 게임 진행 오너가 바뀌어도 이어지고, 버튼 글자에 남은 초를 표시한다.

### 6-89. 과반 READY 자동 시작 표시

- `ReadyCountdown` 60초 → 30초(`ReadyTuneVersion`으로 Bake가 한 번만 바꾼다).
- 콘솔 배너 맨 위가 `AUTO START IN n`으로 바뀌고, READY 안 한 조종사에게는 빨간 안내를 띄운다. 상태 패널도 크게 표시한다.
- 명단에 있는 사람은 머리를 따라오는 안내(`ACO_ScoreHUD.ShowNotice`)로 어디서든 남은 시간을 본다. 시작할 때와 마지막 `TickSeconds`에 `CountdownTickSound`.
- 전 패널을 덮는 판(`CountdownOverlays`)은 쓰지 않는다 — READY를 누르거나 패널을 볼 수 있어야 한다.

### 6-122. 안전지대 안의 아군은 공격받지 않는다

- 안전지대 = `ACO_PlayerProgress.SafeZones`(보급 트리거 — 씬의 `SafeArea`, 레이어 27 = SAV 보급 레이어). 기체 확장 `ACO_VehicleUpgrades`가 모든 클라이언트에서 0.5초마다 기체 위치가 그 콜라이더 안인지 본다(`Collider.ClosestPoint` — 회전한 상자도 맞다).
- 안이면 그 기체의 락온 마커(`LockTarget` — SaccEntity 아래 "AAMTarget", 레이어 25, Bake가 찾아 넣는다)를 끈다. 적 대공포·SAM·전투기·기총은 꺼진 마커를 표적으로 고르지 않고(`activeInHierarchy`), 날아오던 적 미사일도 표적을 잃는다(`ACO_Missile.TargetIsValid`). 나오면 다시 켠다. 위치는 SAV가 동기화하므로 표적을 고르는 오너 화면에서도 같은 답이 나온다.
- 이미 터져 남아 있는 소형 레일건 폭발 지역 같은 범위 피해는 막지 않는다(안전지대 근처로 쏘지 않으므로).

### 6-173. 브리핑 명단 카드에 각자의 특수무장 · 서포트
- 화면: 작전 콘솔 명단 칸을 4개(기체 수)로 줄이고 크게(590×395, 2열 × 2줄, 글자 최대 66). 카드 = 기체 · 조종사 · 상태 + 두 줄 `특수무장  LAAM` / `지원  급유 드론 x2`(없으면 없음, 아직 못 받았으면 ...). 번역 키 `flow.slot.special` · `flow.slot.support`(템플릿).
- 동기화(`ACO_GameFlow`): 고른 특수무장 · 서포트는 각자 저장 데이터에만 있다 — 명단에 든 사람은 0.5초마다 자기 값(칸, 특수무장 목록 번호, 서포트 번호, 남은 수)을 보고 바뀌었으면 `NetLoadout`으로 모두에게 알린다.
  - 받는 화면은 칸별로 둔다(동기화 변수 아님, 보낸 사람 playerId로 확인 — 칸이 바뀌면 옛 칸은 지운다). 새 사람이 들어오면 명단의 각자가 0.5~2.5초 뒤 다시 보낸다(`OnPlayerJoined`).
  - 무장 이름은 로드아웃 목록 번호 → `ACO_GameFlow.Loadout`(Bake — 격납고 패널, 두 패널 순서는 같다 6-172)의 표시 이름. 서포트 이름은 진행도 `GetCallName`(번역).
- `ACO_PrefabVersions` 작전 콘솔 3.

**수정 기록** — 아래는 버그 고침 · 값 조정 · 정리 기록이다.

### 6-187. 화면 암전이 모든 것을 덮게 — 그리기 순서
- **문제**: 암전 구(`ACO_ScreenFader.FadeRenderer`, `ACO/MarkerOverlay` 렌더 큐 4900)가 튜토리얼 버튼을 가리지 못했다. Unity는 반투명을 그릴 때 sorting order를 렌더 큐보다 먼저 본다 — 판에 덮이지 않게 순서를 올린 튜토리얼 버튼 캔버스(1) · 팝업 캔버스(2)와 FA-18 애프터버너 불꽃(AB.L/R, 1)이 순서 0인 암전 구보다 나중에 그려졌다.
- **처리**: 암전 구 렌더러의 sorting order를 32767(최댓값, `ACO_HUDBuilder.ScreenFadeSortingOrder`)로. 버튼 · 팝업 · 기체는 그대로라 평소 보이는 순서는 같고, 앞으로 순서를 올린 UI도 암전에 가려진다.
- 생성 코드(`CreateScreenFadeSphere`) + Setup Check `screen-fade-sort-1`(씬의 암전 구). 확인: 완전 암전에서 버튼 픽셀 순서 0 = (0.47, 0.66, 0.53) → 32767 = 검정.

### 6-122. 보관 자리 기체도 락온 마커를 끈다(2026-12-05)
- **문제**: 출격하지 않은 플레이어 기체 4대가 항모 바다 밑 보관 자리(-4,997m)에 있는데 마커가 켜져 있었다(안전지대 상자는 갑판 높이만 덮는다). 적 전투기는 표적 고도를 따지지 않아, 항모 근처 낮은 고도에 오면 탐지 8km 안에 들어온 빈 기체를 잡고 해면 위에서 항모 주변을 계속 돌았다(스칼렛1 · 호위가 멀리 떠 있는 플레이어를 따라가지 않던 원인).
- **처리**: `ACO_VehicleUpgrades._SafeTick` — 기체 높이가 `StorageBelowY`(-1000m)보다 낮으면 안전지대 안처럼 마커를 끈다(안전지대 판정 `IsInSafeZone`은 그대로). 꺼지면 대공포 · SAM · 전투기가 고르지 않고 날아오던 미사일도 표적을 잃는다.

### 6-458. 안전지대 안에서는 미사일 · 특수무장을 쏠 수 없다 (`ACO_DFUNC_Missile.SafeZoneOf` · `ACO_FlightHud.SafeZones` · 2026-12-09)
- **문제(사용자 제보 2026-12-09)**: F-35B로 항모 위에서 호버링하며 멀리 미사일만 쏘는 사람. 안전지대(약 107 × 79 × 340 m, 해수면 위 약 40 m까지)는 보급 구역(1초마다 탄 10% · 체력 · 연료)이고, 안에서는 락온 마커가 꺼져 적이 노리지 못한다(6-122). 락온 사거리 6 km > 적 전투기 탐지 2.5 km라 일방적으로 쏠 수 있었다.
- **결정(사용자 2026-12-09 "발사만 못하게 막자")**: 안전지대 안에서는 발사만 막는다. 보급 규칙 · 순양함 CIWS(항모 옆 Ticonderoga 2문, 아군 항공기 · 함선 보호 1.5 km)는 그대로.
  - 검토했던 것: 착함(바퀴 접지)해야 미사일 보급 · CIWS 플레이어 보호 조건/제거 — 쓰지 않음.
- **동작**: 무장의 발사 판정(트리거) 직전에 기체의 `ACO_VehicleUpgrades.IsInSafeZone()`(0.5초마다, 6-122와 같은 판정)이 참이면 쏘지 않는다. 미사일 · 특수무장 모듈 · ECM · TLP 레이저 · 후방석(WSO 미사일 · RIO 피닉스) 모두 같은 자리(`ACO_DFUNC_Missile` 104개 — Bake가 기체의 확장을 `SafeZoneOf`에 넣는다).
  - 락온은 그대로 된다. 이미 쏜 탄 · 연사 나머지 · 켜진 레이저는 그대로.
  - 기총(SAV) · 지원 호출은 막지 않는다.
  - HUD 상태 줄에 노란 `WEAPONS HOLD`(안전지대 안인 동안 — 출격 직후 갑판 위에서도 보인다).
  - 갑판에 내려앉아 있으면 원래도 못 쏜다(`Taxiing`). 막힌 것은 떠 있는 동안(호버링 · 낮은 통과).
- **확인(ClientSim 2026-12-09)**: 기체를 상자 안(높이 30 m) → 위(80 m) → 안으로 옮기며 판정 참/거짓/참, 무장 26/26(기체 하나) 연결. 실제 발사 막힘은 조종 입력이 필요해 실기 확인으로 남김.

### 6-459. 안전지대 수리 · 급유를 서서히 (프리팹 수치 `repair-time-30-1` · 2026-12-09)
- **문제(사용자 2026-12-09 "수리할 때 한 번에 100이 되는 경우")**: 플레이어 기체 프리팹(`FA-18E Main_ACO`, Pit-bool 원본 값)의 `SaccAirVehicle.RepairTime` · `RefuelTime`이 1초였다. SAV 보급은 1초마다 체력 `최대 ÷ RepairTime` · 연료 `최대 ÷ RefuelTime`을 채우므로 보급 구역에 들어가 첫 보급(1초 뒤)에 체력 · 연료가 가득 찼다(경계를 한 번 스쳐도).
- **고침(사용자 "변경해줘")**: RepairTime 30 · RefuelTime 25(SAV 기본값) — 1초마다 체력 1/30 · 연료 1/25, 빈 상태에서 다 차는 데 30초 · 25초. F/A-18F · F-35B · F-14도 같은 SaccAirVehicle이라 같이 바뀐다. 씬 기체 4대의 덮어쓴 값은 지움.
  - 급유 드론(지원 호출)은 그대로 한 번에 가득 — 연료 · 체력을 최대로 바로 넣는다(`ACO_SupportManager.NetTankerDone`, RepairTime과 무관).
  - ACO 미사일 · 특수무장은 원래대로 1초마다 10%. 기총 탄은 SAV 기총 재장전 속도 그대로.
- **바뀜(2026-12-10)**: 사용자 "보급수리는 15초로하자" → RepairTime 30 → **15초**(1초마다 체력 1/15), 급유 25초는 그대로. `repair-time-15-1`(같은 `TuneRepairTime` — 상수 `RepairSeconds` · `RefuelSeconds`). 이어서 "급유도 15초로 통일하자" → RefuelTime 25 → **15초**(`refuel-time-15-1`). 업데이트 노트 "수리 · 급유 모두 약 15초".
- 관련: 6-458(안전지대 안 발사 금지).

### 6-479. LAUNCH 때 기체를 그 자리에서 가득 채우기 (`ACO_GameFlow._LaunchMove` · `NetLaunchRearm` · 2026-12-10)
- **문제(사용자 2026-12-10 "가끔 런치로 탑승할때 보급이 안 되어 있거나 체력이 깎여 있던 경우")**: LAUNCH는 내 칸 기체를 지금 상태 그대로 갑판으로 옮겨 태운다. 다시 채우는 길은 회수(`IdleReturnTime` — 씬 3초, 0.5초마다 검사, 기체 오너 화면, 후방석에 사람이 남았으면 내리고 최대 5초 더)와 격추 리스폰뿐이라
  - 내리고 회수 전에 다시 LAUNCH하면(회수 대기도 다시 앉으며 풀린다) 깎인 체력 · 연료 · 쓴 무장이 그대로 나왔다.
  - 자유 비행은 회수 자체가 없어(`ReturnIdleAircraft`가 `_freeFlight`면 돌지 않는다) 늘 그대로 나왔다.
- **고침(사용자 "그렇게해줘" — 급유 드론과 같은 방식)**: `_LaunchMove`가 오너를 확인한 뒤 순간이동 직전에
  - 이 화면(오너): `RefillOwned` — 체력 · 연료를 `FullHealth` · `FullFuel`로(동기화 값이라 오너만).
  - 모든 화면: `NetLaunchRearm(slot)` — `SFEXT_G_ReFuel` · `SFEXT_G_RePair` 한 번(저연료 · 연료 없음 · 부서짐 풀기, 오너가 알린다) + `SFEXT_G_ReArm` 12번(무장은 화면마다 세므로 모두 같은 횟수 — SAV · ACO 무장은 한 번에 10%, 급유 드론 `RearmRepeats` 12와 같다). 조종 중(`Piloting`) · 터진(`dead`) 기체는 받지 않는다.
  - 리스폰(`SFEXT_G_RespawnButton`)은 쓰지 않는다 — 보관 장소로 옮겼다 다시 옮기지 않아 후방석에 남은 사람 화면이 튀지 않고, 엔진 끔 · 무적 2.5초 · 사출기 초기화 같은 부수 효과가 없다.
- **경우**: 이미 회수된 기체 → 같은 상태라 차이 없음. 회수 전 LAUNCH · 자유 비행 LAUNCH → 가득. 자유 비행에서 조종석을 직접 눌러 타면 지금처럼 그대로. 격추 리스폰 중 → 지금처럼 거절. 오너 가져오기 실패 → 채우지도 않는다. 버린 기체 다시 LAUNCH → 지금처럼 한 번만 격추로 센다.
- **특수무장**: `ACO_DFUNC_Special`은 보급 이벤트를 장착된 모듈에만 보낸다(급유 드론 · 항모 보급과 같다). 장착하지 않은 모듈 탄은 그대로.
- **보급 소리**: SAV 사운드 컨트롤러가 `ReArm` 다음 프레임에 재장전 소리를 낸다(무언가 찼을 때만) — 갑판에 옮긴 뒤라 출격 때 한 번 들릴 수 있다(급유 드론과 같다).
- **확인(ClientSim 2026-12-10)**: 칸 1 기체를 체력 30/100 · 연료 600/2000 · 모든 모듈 0발로 만들고 `_LaunchMove` → 체력 100 · 연료 2000, 장착 무장(기본 미사일 · 장착 특수무장 등 4개) 가득, 갑판(28, 23, 4)으로 옮김. 장착하지 않은 모듈 26개는 0발 그대로(위 특수무장 항목).
- 관련: 6-15(출격), 6-459(항모 보급 서서히), 급유 드론(`ACO_SupportManager.NetTankerDone`).

### 6-481. 지상 배치 건물 검사 점검 (2026-12-10 — 기록)
- **질문(사용자 "지상 배치 유닛 중에 검사가 빠진 경우가 있는지 확인해줘")**. 건물 자리 = `ACO_TerrainFeatures.IsBlocked`(시설마다 원 — 도시 블록 380 m · 마을 280 · 레이더 · 통신탑 120 · 유적 160 · 항구 300 · 등대 80 · 비행장 4칸 380). 생성기 `SampleGround`가 이 원 + 경사 · 물 · 안전지대 · 작전 지역을 본다.
- **검사 있음**: 지상 그룹 고리(`PlaceRing` — 방공 · 도시 둘레 대공포 · 호위 기지 · 레일건 방공), 콘보이 · 무리(`_tmpPos` 유닛마다), 순찰 경로 꺾이는 점, 페이즈 목표(`PickPointNear` — TEL · 고가치 표적 · 단독 표적), 사일로 받침(`FindPadSite` 9곳 모두), 칼리번 ECM 기지(6-480부터).
- **의도된 예외**: 도시 차량(도로 격자 위 주차 — 6-270), 터널 입구 대공포 · SAM(입구 정해진 자리), 함선(바다).
- **찾은 빈틈** → 6-482에서 고침:
  - 유닛 중심점만 본다 — 실제 건물 콜라이더가 원 밖으로 도시 블록 모서리 2~5 m, 항구 구조물 하나 31 m 나온다(그 가장자리에 붙은 유닛 히트박스가 건물에 들어갈 수 있음).
  - 레일건(기초판 반경 530 m) · 칼리번 탑(560 m) 자리: 고리 점 중 홀수 번은 높이만 잰다. 건물 검사 점 간격이 바깥 고리 약 210 m라 등대(80 m) · 레이더 · 통신탑(120 m) 원이 기초판 가장자리 점 사이에 걸칠 수 있다.
  - 전차 경로 구간 검사(`PathClear`)가 150 m 간격 — 도시 블록 가장자리를 스치는 구간을 놓칠 수 있다. (처음 보고에서 "구간은 검사하지 않는다"고 한 것은 틀렸다 — 구간도 `PathClear`로 본다.)
- **그대로 둔 것**: 지형이 30초(`TerrainWaitTimeout`) 안에 다 안 세워지면 그대로 배치 — 그때는 건물 목록이 비어 검사가 꺼진다(경고 로그, 드묾).
- 측정: 시설 프리팹 콜라이더를 원과 비교(에디터 2026-12-10).

### 6-482. 지상 유닛 히트박스가 건물에 들어가지 않게 (`ACO_TerrainFeatures.IsBlocked` · `ACO_MissionGenerator.SampleHeightClear` · `PathClear` · 2026-12-10)
- **요구(사용자 "히트박스가 건물 안으로만 안 들어가면 돼")**: 생성기는 유닛 중심점으로 건물 자리를 본다 → 원이 "건물 끝 + 유닛 히트박스"를 덮어야 한다.
- **측정**: 땅 위 유닛 히트박스 수평 반경 — TEL 13 m · 대공포 8 · SAM · 전차 · 곡사포 4 · 도시 차량 3, ECM 기지 트럭 8 · 포대 2~6(헬리콥터 11 m는 떠 있음, 구축함 67 m는 바다). 시설 콜라이더 끝 — 도시 블록 385(원 380) · 항구 331(원 300) · 마을 212(280) · 레이더 52(120) · 통신탑 22(120) · 유적 92(160) · 등대 28(80) · 비행장 원 4개 안. 터널 바위 · 콘크리트는 Default 레이어(땅과 같다 — 위에 놓인다).
- **고침**:
  - `IsBlocked`: 모든 원에 `UNIT_CLEARANCE` 20 m를 더한다(상수). 도시 400 ≥ 385 + 13, 마을 300 ≥ 225 등 전부 덮는다. 생성기 배치 · 전차 경로 · 육상전함 지점 · 칼리번 ECM 기지가 같이 쓴다.
  - 항구 원 300 → 330(330 + 20 ≥ 331 + 13).
  - 레일건 · 칼리번 기초판: 홀수 번 점도 건물 자리를 본다(`SampleHeightClear` — 높이 + 건물, 경사 · 물은 그대로 안 봐서 자리 찾기가 더 까다로워지지 않음).
  - `PathClear`(전차 순찰 · 매복 구간) 150 → 50 m 간격.
- **확인(ClientSim 2026-12-10)**: 칼리번 ECM 기지를 도시 · 마을 · 레이더 등 10곳 쪽으로 겨눠 30번 배치 → 유닛 498개의 히트박스 박스(`Physics.OverlapBox`, Environment 레이어)가 건물 콜라이더와 겹친 것 0, 가장 가까운 건물 31.3 m. 파괴 처리 7곳은 테스트로 탑을 해안에 둔 자리(후보가 거의 다 바다 — 예전 검사로도 같은 결과).
- 관련: 6-480(칼리번 ECM 기지), 6-481(점검).

## 점수·랭크·실패

### 6-5. 실패 조건 / 팀 점수 ✅ (`ACO_MissionManager`)

- **실패**: 제한 시간 = `TimeLimitPerPhase`(420초) × 페이즈 수(0이면 제한 없음)를 넘기면 `STATE_FAILED`, `ACO_OnMissionFailed`.
- **팀 공통 점수**(플레이어별 판정 없음): 오너가 1초마다 파괴를 세어 `_teamScore`를 동기화.
  - 기본 점수: 전투기 `ScoreFighterByTier` [신병 100, 베테랑 200, 에이스 500], 지상/고가치 표적은 각자의 `ScoreValue`(SAM 150, 대공포 100, 공장 500, 벙커 800).
  - **페이즈 배율**: 격추 점수와 페이즈 보너스에 `PhaseScoreMultiplier` [1, 1.25, 1.5, 1.75, 2]를 곱한다(지금 페이즈 기준, 첫 페이즈 전은 1페이즈 배율). 뒤 페이즈일수록 같은 격추가 더 비싸다. 할당량도 배율을 곱하므로 필요한 격추 수는 같다.
  - **페이즈 클리어 보너스** `PhaseClearBonus`(500) × 배율. 시한 표적은 잡은 수 × `TstBonus`(300) × 배율(+ 하나도 놓치지 않으면 클리어 보너스).
  - **중복 방지**: 유닛마다 "살아 있는 걸 본 배치 번호"/"점수를 준 배치 번호" — 같은 배치 번호에서 살아 있다가 파괴됐을 때 한 번만.
- **미션 클리어 보너스**: `ClearBonus`(1000) + 남은 시간 1초당 `TimeBonusPerSecond`(5).
- **랭크**: 기준 = `RankSPerPhase`(2500)/`RankAPerPhase`(1600)/`RankBPerPhase`(800) × 고른 페이즈들의 배율 합(3페이즈면 ×3.75 → S 9375). 이상이면 S/A/B, 그 아래 C, 실패 F — 페이즈 수가 달라도 같은 기준으로 공평하게. 바뀜(6-297): 점수 기준은 지웠다 — 랭크는 팀 격추 수(0 S · 2 이하 A · 4 이하 B · 그 위 C).
- 조회: `GetTeamScore`, `GetFighterKills/GetGroundKills`, `GetClearBonus/GetTimeBonus/GetPhaseBonusTotal`, `GetRankLetter`, `GetRemainingSeconds/GetElapsedSeconds/GetTimeLimitMs`, `GetKillScore(카테고리, i)`(배율 포함, 작전판이 쓴다).

### 6-297. 랭크 = 팀 격추 수 · S 랭크 보상 20% · 작전 기록판 손실 칸 (`ACO_MissionManager`, `ACO_PlayerProgress`, `ACO_MissionLog`)
- **사용자 결정(2026-11-19)**: "랭크 시스템 손 좀 봐야 할 것 같은데 제안 좀" → 안 3(팀 랭크) → "팀 전체 랭크로 가고, 팀 격추 수로 세자. 한 번도 격추 안 되면 S" → 고정 구간 → "점수는 빼 줘, 관련 코드도 삭제해 주고, S 랭크는 20% 보너스" + "작전판 킬 수 옆에 데스 수도 적어 줘".
- **랭크(팀 전체, 모두 같음)**: 미션 중 참가 조종사가 격추당한 횟수의 합(팀 격추 수)만 본다 — 0 = S, `RankAMaxDeaths`(2) 이하 = A, `RankBMaxDeaths`(4) 이하 = B, 그 위 = C, 실패 = F. 점수 기준(예전 `RankS/A/BPerPhase` · 페이즈 배율 합)과 그 계산은 지웠다 — 점수는 표시 · 보상에만 쓴다.
- **팀 격추 수**(`_teamDeaths`, 동기화): 격추 기준은 보상 감액과 같다(`ACO_PlayerProgress.ReportShotDown` — 내 기체 폭발, 미션 중 안전지대 밖에서 내림, 미션 진행 중만). 그때 `ACO_MissionManager.ReportPilotDown` → 모두에게 `NetPilotDown(playerId)`: 오너는 `_teamDeaths`를 올려 보내고(미션 시작 때 0), 모든 화면의 작전 기록판은 그 조종사 줄 손실을 올린다. 오너가 바뀌어도 동기화 값이라 이어서 센다.
- **S 랭크 보상**: 성공 + S면 보상에 `RankSBonus`(20%)를 더한다(`GrantReward` — CIC만 쓴 사람도 받은 보상에 곱함). 보상 요약에 "S 랭크 +20%"(`prog.reward.ranks`).
- **작전 기록판**: 조종사 목록 칸 조종사 · 격추 · 손실 · 점수(`log.pilotcol`). 격추 없이 격추만 당한 조종사도 줄이 생긴다. 디브리핑 머리줄 "등급 A (손실 2)"(`log.rankloss`). 늦게 들어온 사람의 판에는 그 전 손실이 없다(킬 기록과 같음).

| 경우 | 처리 |
|---|---|
| 무격추 클리어 | S, 보상 +20% |
| 팀 격추 1~2 / 3~4 / 5 이상 | A / B / C |
| 미션 실패 | F(보너스 없음) |
| 클리어 뒤 귀환 중 · 자유 비행 격추 | 세지 않음 |
| 미션 중 오너 이탈 | 팀 격추 수 유지(동기화) |
| 알림 유실(드묾) | 한 번 덜 셀 수 있음 |

- **ClientSim 확인**: 작전 시작 뒤 격추 2회 보고 → 팀 격추 수 2, 작전 기록판 "1. [1] Local Play 0 2 0"(격추 0 · 손실 2 · 점수 0). 랭크 · 보너스는 미션을 끝내야 해서 VR · 실제 플레이로 확인(7-351).
