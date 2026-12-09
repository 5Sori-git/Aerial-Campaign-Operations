# HUD·UI — 표적 마커·작전판·패널·무전·RWR·레이더·관전·데칼

> 설계 문서의 한 분야. 목차·작성 규칙은 `Docs/DESIGN.md`. 절 번호는 예전 DESIGN.md 그대로(코드 주석의 "DESIGN.md 6-xx"가 가리키는 번호).

### 6-6. HUD / 표적 마커 ✅ (로컬 전용, 동기화 없음)

- **점수 HUD** (`ACO_ScoreHUD`): 셋째 줄은 페이즈(`PHASE 2/4  SEAD  3/5`, 할당량은 점수, 시한 표적은 남은 시간, 페이즈 사이엔 `NEXT PHASE 7s`), 점수 옆에 지금 배율. 페이즈 시작/클리어 때 가운데에 `PhaseBannerTime`(5초) 안내. 머리 기준 `HeadOffset`(왼쪽 위 앞 0.9m)에 패널. 회전만 `FollowSharpness`로 부드럽게 따라가고 **위치는 매 프레임 머리에 고정**(위치까지 늦게 따라가면 300m/s 비행 중 패널이 수십 m 뒤처진다). 4Hz로 갱신: `SCORE  x배율` / `TIME`(남은 시간, 1분 미만 빨강; 제한 없으면 `ELAPSED`) `WAVE` / 페이즈 줄. 끝나면 가운데에 `MISSION COMPLETE / RANK S / 보너스` 또는 `MISSION FAILED / RANK F`를 `ResultDisplayTime`(8초) 동안 띄우고 숨긴다(자세한 결과는 작전판). 미션 전(대기)에는 숨김(`ShowWhenIdle`).
- **표적 마커** (`ACO_TargetMarkers`): 미션 생성기 풀(전투기/지상/고가치 표적/함선 부위) 중 활성이고 살아 있는(SaccTarget 체력 > 0) 유닛을 `MaxDistance`(10km) 안에서 표시. 격침된 함선의 남은 부위는 빠진다.
  - **화면 크기**: 머리에서 유닛 방향으로 `DisplayDistance`(30m)에 놓고, 기본 크기 = `2·30·tan(MarkerAngle/2)`(2.5°). **원근감**: `NearDistance`(1km)까지 1배, `MaxDistance`(10km)에서 `FarScale`(0.45)배, 사이는 log(거리)에 비례해 줄인다 — 거리와 무관하게 같은 크기면 원근감이 애매해서. 셰이더가 ZTest Always라 지형/구름/기체 뒤에서도 보인다. 머리 기울기(롤)에 맞춰 세운다.
  - **반투명**: 테두리 알파 0.55(목표 0.75), 마커 글자 0.9, 점수 HUD 글자 `TextAlpha`(0.85). 테두리 색은 `Generated/ACO_Marker*.mat`의 `_Color`에서 바로 바꿀 수 있다.
  - **아군(호위 대상)**: 파란 테두리(`FriendlyMaterial`, `Generated/ACO_MarkerFriendly.mat`) + 위에 이름(`VIP`), 목표처럼 `ObjectiveMaxDistance`까지 보인다. 예전 HUD 프리팹처럼 머티리얼 칸이 비어 있으면 Bake가 채운다(아군/경유점/목적지).
  - **호위 항로**(`ShowEscortRoute`, 공중 호위/지상 호위 페이즈): 호위 대상이 아직 지나지 않은 경유점 = 옅은 파란 마름모(`WaypointMaterial`, 크기 `WaypointScale` 0.7) + "WP n", 목적지 = 큰 하늘색 마름모(`DestinationMaterial`, `ObjectiveScale`) + "DEST 거리". 목적지에서 `WaypointMinGap`(1.5km) 안의 경유점(착륙 접지점 등)은 생략. 마름모 = 사각형 메시를 45° 돌린 것, 마커 풀을 같이 쓴다(유닛 다음).
  - 모양: 항공기 = 사각형, 지상 = 육각형. **지금 페이즈 목표**(관리자 `GetActiveObjectiveTag`와 태그가 같은 유닛 — 전투기 목표면 빨간 사각형) = 빨간 테두리 + 위에 빨간 `TGT`(`ObjectiveScale` 1.3배), 목표는 `ObjectiveMaxDistance`(60km)까지 보인다. 관리자가 연결되지 않았으면 예전처럼 고가치 표적이 목표.
  - **시선 정보**: 머리 정면에서 `LookAngle`(4°) 안의 유닛 중 가장 가운데 하나에 `종류  거리`(예: `FTR ACE  4.2km`, `SAM  850m`). 전투기는 종류 약어(AI `MarkerLabel` — 전투기 FTR, 공격기 ATK) + 숙련도 `ACE/VET/RKY`(신병 = Rookie)(작전판 격추 기록도 같다, 슈퍼에이스는 이름), 지상/표적은 각 유닛의 `MarkerLabel`(SAM, AAG, FAC, BNK, BB, DD, VLS, GUN, CIWS).
  - **체력 바**: 시선 정보 아래에 남은 체력(`SaccTarget.Health / FullHealth`) 막대. 비율 > `HealthMidThreshold`(0.5) 녹색, 그 이하 노랑, `HealthLowThreshold`(0.25) 이하 빨강. 끄려면 `ShowHealthBar`. 머티리얼 `Generated/ACO_Health*.mat`(배경 큐 4010, 채움 4011 — 둘 다 ZTest Always라 큐로 그리는 순서를 정한다). 원격 NPC 체력은 오너의 SaccTarget 동기화를 따라 약간 늦게 줄 수 있다.
  - **락온 표시**: 내가 조종 중이고 고른 `ACO_DFUNC_Missile`(`Weapons`, Bake가 채움)의 표적을 읽는다. 락온을 시도하는 동안(표적이 잡혔고 아직 락온 전) 그 테두리가 `LockBlinkRate`(8회/초) 일정한 속도로 계속 깜빡이고(락온되면 멈추고 빨갛게 켜진다), 시선 정보(이름표 `종류 거리` + 체력 바)가 시선 대신 **락온 대상에 고정**된다. 조준이 시작될 때마다 무작위 방향을 골라 마름모(`LockDiamond`, 사각 테두리 메시를 45° 회전)가 마커 크기 × `DiamondStartDistance`(2.5)에서 출발해 락온 진행도만큼 중심으로 다가온다(남은 거리 = (1−진행도)², 막바지에 천천히 붙는다). 락온되면 마름모가 테두리에 겹쳐지고(`DiamondScale` 0.8 — 0.71이면 꼭짓점이 변 가운데에 닿는다) 마름모와 테두리가 `LockedMaterial`(빨강)로 바뀐다. 진행도가 0으로 떨어지면(조준 이탈) 마름모를 숨기고 다음 조준은 새 방향에서 시작한다. 예전 HUD 프리팹엔 마름모·머티리얼이 없으므로 Bake가 없으면 만든다(`ACO_HUDBuilder.EnsureLockVisuals`).
    - **락온 표적 테두리 = 락온 지점**: 락온 중인 표적의 테두리는 유닛 기준점이 아니라 락온 표적 오브젝트(마름모가 쫓는 자리)에 그린다 — 둘이 달라 표적 상공에서 테두리와 마름모가 어긋나 보였다. **겹침 순서**: 마커는 모두 같은 표시 거리라 겹치면 그리는 순서가 프레임마다 바뀌어 깜빡였다(z-fighting) — 락온 테두리는 표시 거리 × `LockedFrameNear`(0.97), 마름모·십자는 × `LockMarkNear`(0.94)로 앞에 둔다(크기·출발 거리도 같은 비율 — 화면에선 그대로). 투명 큐는 먼 것부터 그리므로 늘 위에.
  - **특수무장은 십자**: 고른 무기의 `CrossLockIndicator`가 켜져 있으면(특수무장 슬롯 안의 모듈 — Bake가 켠다, 4AAM 프리셋도) 락온 진행 표시를 마름모 대신 세워진 십자(+, 가운데가 빈 팔 4개, `LockCrossMesh`, 크기 `CrossScale`)로 그린다. 같은 표시 오브젝트의 메시만 바꿔 쓴다. 메시는 HUD 빌더/Bake(`EnsureLockVisuals`)가 만든다.
  - 마커 풀 64개(빌더 상수). 상태가 바뀔 때만 SetActive/메시/머티리얼을 바꾼다. 갱신은 `PostLateUpdate`(VRChat에서 머리 위치가 확정된 뒤).
- **프리팹**: `ACO → Create Prefabs...`의 HUD → `Prefabs/ACO_HUD`. 메시(`ACO_MarkerSquare/Hexagon`), 머티리얼(녹색 항공기/지상, 빨강 목표), TMP 오버레이 머티리얼(`TextMeshPro/Distance Field Overlay`)은 `Generated/`에 저장(다시 만들면 내용만 덮어써 참조 유지). 씬에 하나 두면 빌드 시(또는 Bake) 생성기/관리자가 자동 연결된다.
- **바뀜 — 얇게·하늘·안개 대비**: 마커 테두리·락온 마름모 두께를 한 변의 8%에서 4%로(`FrameThickness`). 녹색을 순녹색 (0, 1, 0)로, 불투명하게 — 마커 85%(예전 55%), 마커 글자 95%, 비행 HUD 선·글자 100%(예전 90%), 조준 고리 85%, RWR 100/85%, HUD 레이더 격자 80%. HUD는 안개·구름보다 나중에 그려져 가리진 않지만, 안개 속 밝은 회색 배경과 녹색의 밝기가 비슷해 묻혔다 → **HUD 색을 플레이어가 고른다**(HUD 설정 HUD COLOR — 6-17). **HUD 글자에 은은한 그림자**(TMP 밑깔림 — 오른쪽 아래 흐릿한 짙은 그림자 50%, 외곽선 아님 — `ACO_HUDTextOverlay`·`ACO_FlightHudTextOverlay`). 빨강(목표)·파랑(아군)·경유점·체력 막대는 색 그대로(두께만). 적용: 프리팹 판 ACO_HUD 2·ACO_FlightHud 3·ACO_HudSettings 2 다시 만들기 + Setup Check `hud-sky-1`(이미 만든 재질·글자 그림자·씬 RWR·레이더 색) + Bake.
- 글자 크기는 TMP 3D 기준 추정값(글자 크기 10 ≈ 1단위)이라 실제 VR에서 보고 `fontSize`/패널 스케일을 조정한다.

### 6-7. 작전판 / 디브리핑 ✅ (`ACO_MissionLog`, 로컬 전용, 동기화 없음)

- 월드에 놓는 4m x 2.5m 보드(브리핑 룸 등). 미션 중에는 제목 `OPERATION LOG` + 경과 시간/점수/격추 수/웨이브, 끝나면 `DEBRIEFING - MISSION COMPLETE/FAILED  RANK x` + 점수 내역(격추 + 페이즈 + 클리어 + 시간 보너스)과 소요 시간.
- **격추 기록** 한 줄: `시각(미션 경과)  격자  조종사  무기  표적  +점수`. 최근 것이 위, `MaxRows`(16)줄까지 보이고 나머지는 `... n EARLIER`. 최대 `MaxEntries`(200)개 보관. 자기 격추는 노란색, 주요 목표는 빨간 `TGT FAC`.
- **페이즈 줄**: 페이즈 시작(`PHASE 2/4  SEAD  x1.25`)과 종료(`PHASE 2 COMPLETE  +625`)도 기록에 끼운다. 페이즈 목표였던 유닛(태그 있음)은 빨간 `TGT`. 제목 줄에 지금 페이즈, 디브리핑 점수 내역에 페이즈 보너스.
- **조종사 집계**: 이름별 격추 수/점수를 점수 순으로(`MaxPilots` 12명).
- **판정**: 관리자와 같은 "같은 serial 동안 살아 있는 걸 본 뒤 파괴됨" 규칙을 0.5초마다 로컬로 본다. 점수는 `Manager.GetKillScore`(팀 점수와 같은 표). 미션이 끝나는 순간 한 번 더 보고(마지막 목표), 그 뒤 격추는 점수가 없으므로 기록하지 않는다. 관리자의 미션 시작 시각(`GetMissionStartMs`)이 바뀌면 기록을 지운다.
- **조종사/무기**: SAV `SaccTarget.LastHitByPlayer` / `LastHitWeaponType`(맞은 순간 모든 클라이언트에서 갱신되는 마지막 피격자). 무기 1/8 = GUN, 2 = AAM, 3 = AGM, 4 = BOMB. 피격 기록이 없으면 `UNKNOWN`.
- **격자**: 생성기 작전 구역(`AreaMin/AreaMax`, 또는 `UseCustomGrid`의 `GridMin/GridMax`)을 `GridDivisions`(10)칸으로 — 열 A~(서→동, X), 행 1~(북→남, Z). `UseKeypad`면 칸 안을 키패드식 3x3으로 한 번 더 나눠 `E5-7`(7 = 북서, 9 = 북동, 1 = 남서). 기본 구역 40만 m면 한 칸 40km, 키패드 약 13km — 좁은 전장이면 `UseCustomGrid`로 줄인다.
- **한계(표시용)**: 로컬 기록이라 중간에 들어온 사람은 들어온 뒤 격추만 보이고, 아군 NPC 격추/추락처럼 플레이어 피격이 없던 격추는 이전 피격자나 `UNKNOWN`으로 남는다. 팀 점수의 정본은 관리자 값(제목 줄).
- **프리팹**: `ACO → Create Prefabs...`의 작전판 → `Prefabs/ACO_MissionBoard`. 앞면은 루트 +Z(파란 화살표) 쪽 — 화살표가 관객을 보게 놓는다. 배경은 `Generated/ACO_BoardBackground.mat`(Unlit/Color). 빌드 시(또는 Bake) 관리자/생성기가 자동 연결된다(생성기는 관리자가 쓰는 것과 같게).

### 6-16. 작전 테이블 — Tacview식 3D 미니맵 ✅ (`ACO_TacticalMap`, `ACO → Create Tactical Map`, 로컬 전용)

- **배치 대기열**(생성기, 오너 로컬): 전체 배치 요청(미리 배치/미션)은 `QueueDeploy` 하나로 합쳐 지형이 다 세워진 뒤 한 번만 한다 — 지형 대기 루프는 늘 하나, 대기 중 요청은 종류(미션 우선)·씨앗(나중 것)만 바꾼다, 미션 배치가 이미 대기 중이면 시작 요청을 무시한다. 미리 배치는 명시적인 미션 요청 없이는 절대 미션이 되지 않는다(전체 배치 번호 = 관리자의 미션 시작 신호). 예전엔 대기 중 요청마다 루프가 늘어 두 번째 배치가 미션으로 처리될 수 있었다.
- **미리 배치**(`ACO_MissionGenerator.RequestPreviewDeploy(지형 씨앗)`): 전체 배치와 같지만 전체 배치 번호를 올리지 않아 미션 시작으로 세지 않는다(`_previewSeed` = 그 지형 씨앗, 동기화). 미션 시작(`RequestStartMission` → `StartMissionDeploy`)이 오면 같은 지형이면 **다시 배치하지 않고** 번호만 올려 그대로 확정한다. 미리 배치 도중(지형 대기 중)에 시작이 오면 끝나는 대로 확정. 씨앗을 직접 넘기는 이유: 리롤 직후엔 지형 씨앗이 아직 생성기 오너에게 동기화되지 않았을 수 있다.
- 게임 진행이 요청한다: 월드를 연 오너가 첫 지형에(3초 뒤), 리롤마다, 미션이 끝나고 모두 내린 뒤 새 지형마다. 브리핑 동안 적 전투기는 초계를 돈다(미션 뒤 남은 병력과 같은 상태).
- **테이블**: 둥근 테이블(높이 0.9m, 윗면 = 해수면) + 바다 원판 + 축소 지형 + 마커. 축척 = `MapRadius`(1.4m) / 지형 `FieldRadius`, 높이 `VerticalExaggeration`(3배). MapRoot 로컬 축 = 월드 축(지형 중심 기준).
- **지형 메시**: 지형이 새 씨앗으로 다 세워지면 땅 칸마다 육각 기둥(윗면 꼭짓점 6 + 해수면 꼭짓점 6, 뾰족한 꼭짓점 ±Z — 지형 격자와 같다), 윗면 색 = 높이대(`HeightColors`, 경계는 지형 `HeightThresholds`), 옆면 = × `SideShade`. 런타임 `new Mesh()` 하나(3,000칸 ≈ 정점 36,000, 한도 65,000) — 프레임당 `CellsPerFrame`(150)칸씩 나눠 채우고(약 20프레임) 다 되면 한 번에 바꿔 끼운다(그동안 이전 지도가 보인다, 브리핑실을 나가도 끝까지 만든다), 셰이더 `ACO/MapVertexColor`(정점 색, 조명 없음, 양면).
- **마커**(시작할 때 풀마다 하나씩 복제, 배치된 것만 켬): 참가자 기체 파랑(이름표 = 조종사, 보관 장소에 있으면 숨김) / 적 전투기 빨강 / 지상·함선 주황(페이즈 목표면 노란 TGT 고리) / 고가치 표적 노랑 / 호위 대상 초록 / 기지(`HomeBase`) 파랑. 항공기는 기수 방향 그대로 + 꼬리 궤적 8초(`TrailRenderer`), 지상은 요만. 적도 전부 보인다.
- **비용**: 내가 테이블에서 `ActiveRadius`(15m) 안(브리핑실)에 있을 때만 `UpdateInterval`(0.1초)마다 갱신, 지형 메시도 그때 만든다. 네트워크 사용 없음.
- 조작(확대/회전/추적)은 나중에.
- 바뀜(6-301): 테이블 지도에 좌표 격자(작전 기록판과 같은 A~J · 1~10, 원 밖은 자름, 이름은 원 가장자리).

### 6-17. HUD 설정 패널 / 크로스헤어 ✅ (`ACO_HudSettings`, `ACO_HudSettingButton`, `ACO → Create HUD Settings Panel`, 로컬 전용)

- **크로스헤어**(`ACO_TargetMarkers.Crosshair`): 시선 정면(VR이면 두 눈 사이 정면 = 시선 정보 보기의 기준) `CrosshairDistance`(기본 30m, RWR 링도 같은 거리)에 지름 `CrosshairAngle`(1.2°)의 얇은 원, 항상 맨 위(`ACO/MarkerOverlay`). 미션 중에만(또는 설정 미리보기 중) 보인다. HUD 프리팹에 들어 있고, 없는 HUD는 Bake가 만든다(`EnsureCrosshair`).
- **설정 항목**(−/+, 플레이어별, `PlayerData` `aco_hud_` + 고정 ID(`panel_x`, `panel_y`, `panel_distance`, `panel_scale`, `marker_size`, `info_angle`, `crosshair`, `crosshair_size`)에 저장): 점수 패널 좌우·상하(`HeadOffset.x/y`, 2cm), 거리(`HeadOffset.z`, 5cm), 크기(패널 스케일 배율 0.1), 마커 테두리 크기(`MarkerAngle`, 0.25°), 시선 정보 각도(`LookAngle`, 0.5°), 크로스헤어 켜기/끄기, 크로스헤어 크기(0.2°). 범위는 `Mins/Maxs`. RESET = 시작할 때 HUD에 들어 있던 값(인스펙터 값). 불러오기(OnPlayerRestored) 전에는 저장하지 않는다.
- 바꿀 때마다 `PreviewTime`(6초) 동안 미션 전에도 점수 패널(HUD PREVIEW 예시 글자)과 크로스헤어를 보여 준다(`ACO_ScoreHUD.Preview`, `ACO_TargetMarkers.Preview`). 바뀜(6-306): 미리보기는 조절하는 항목에 맞는 것만 띄운다(비행 HUD 항목은 크로스헤어 없이).
- 패널 1.8 × 1.75m(월드 공간 Canvas + UI 버튼). Bake가 씬의 HUD를 연결한다. 하나만 두는 걸 권한다(같은 저장 값).
- **결과·안내 묶음**(`ACO_ScoreHUD.ResultGroup`): 결과/페이즈 배너(`ResultText`)와 안내(`NoticeText`)를 점수 패널과 따로 머리에 붙인다 — 위치 = `ResultOffset`(x, y, 기본 (0, 0.07) = 시야 가운데 조금 위), 거리는 점수 패널(`HeadOffset.z`)과 같고 패널 거리 비율로 같이 키운다. 설정 항목 `RESULT LEFT / RIGHT`·`RESULT UP / DOWN`(2cm)·`RESULT SIZE`(0.5~2) — 키 `result_x`, `result_y`, `result_scale`. 예전 HUD는 Bake가 빈 묶음을 만들고(`EnsureResultGroup`, ResultOffset = 지금 결과 글자 자리) 두 글자는 실행 중 `ACO_ScoreHUD`가 묶음으로 옮긴다(프리팹 인스턴스라 에디터에서 못 옮긴다). 미리보기 때 결과 예시 글자와 "NOTICE PREVIEW"가 뜬다.
- **크로스헤어·RWR 거리**(`CROSSHAIR / RWR DISTANCE`, 키 `crosshair_distance`, 0.5~60m, 한 단계 = 현재 거리의 15%): `ACO_TargetMarkers.CrosshairDistance` — 크로스헤어와 RWR 링이 같이 움직인다. 크기는 각도 기준이라 화면 크기는 그대로, VR에서 보이는 깊이만 바뀐다(마커는 그대로 `DisplayDistance`). RWR 링 안쪽 반경은 크로스헤어 바깥(반지름 + 0.4°)보다 작아지지 않고 바깥·락온 호도 그만큼 밀려나, 크로스헤어를 키워도 쉐브론이 겹치지 않는다.
- 패널 줄 순서(보이는 순서만, 항목 번호·저장 ID는 그대로): 점수 패널 4 → 결과·안내 3 → 마커 2 → 크로스헤어·RWR 5. 예전 패널(10줄)은 셋업 검사가 경고하고 [고치기]가 프리팹을 다시 만든다. 바뀜(6-303): 분류를 종류별 세 칸(비행 HUD · 그늘 · 색 · 크로스헤어 · 마커 / 점수 · 결과 · 자막 / 레이더 · RWR · 일반 · 언어)으로 다시 묶었다.

- **추가 — HUD COLOR**(`ITEM_HUD_COLOR`, 저장 키 `aco_hud_hud_color`): 프리셋 ◀ ▶ 돌아가며 — GREEN(순녹색, 기본)·YELLOW·CYAN·WHITE·ORANGE·PINK(`HudColors`/`HudColorNames`). 비행 HUD(선·녹색 글자 — 빨강 경고 글자는 그대로), 적 마커(공중·지상 테두리 — 공용 재질을 이 화면 전용 사본으로 바꿔 쓴다, 정보 글자), 조준 고리, RWR(먼 위협·락온 호 — 가까우면 빨강으로 섞이는 건 그대로), HUD 레이더(녹색 선·북쪽 표시). 목표·아군·경유점·체력 막대는 그대로. 알파·밝기·불투명도 설정은 그대로 곱해진다.
- **추가 — TEXT SHADOW**(`ITEM_TEXT_SHADOW`, 저장 키 `aco_hud_text_shadow`, 기본 ON): HUD 글자 그림자(공용 글자 재질 `ACO_HUDTextOverlay`·`ACO_FlightHudTextOverlay`의 밑깔림 알파 — 끄면 0). Bake가 재질을 `TextShadowMaterials`에 넣는다. 재생을 마치면(OnDisable) 원래 값으로 돌려 에디터 재생에서 재질 에셋이 꺼진 채 남지 않게.
- **추가 — 비행 HUD 미리보기**: 값을 바꾸면(PreviewTime 6초) 기체에 타지 않아도 비행 HUD가 시선 앞에 뜬다 — 머리 방향 그대로, 예시 값(속도 450kt·고도 12000ft·방위 = 시선 방향, 피치 사다리·속도 벡터). 크기·밝기·색·그림자를 바꾸며 본다.

### 6-18. 셋업 검사 창 ✅ (`ACO_SetupValidator`, `ACO → Setup Check...`)

- 씬을 훑어 빠진 셋업을 오류(동작 안 함)/경고(일부 기능 꺼짐)/정보(선택 기능)로 보여 준다. [선택]은 그 오브젝트를 고르고, [고치기]는 기존 메뉴(Create ..., 프리팹 다시 만들기·씬에 놓기, Add Upgrade Extension, ExtensionUdonBehaviours 등록, 빈 지점 만들기, MissionSplash 켜기 등)를 부른 뒤 Bake + 다시 검사. [자동 수정 모두]는 하나씩 고치고 다시 검사(고쳐지지 않으면 멈춤). 창에 포커스가 오면 다시 검사.
- 검사 항목: 관리자·생성기(풀)·디렉터·진행도(안전지대)·화면 암전 / 게임 진행(기체, 갑판 위치 수, Briefing·Hangar·Spectate 지점, 기체 원래 위치가 갑판 근처인지, 장소 이동 버튼 Target) / HUD(크로스헤어)·작전 콘솔·격납고(옛 버전 여부)·작전판·작전 테이블(HomeBase)·HUD 설정 패널 / 플레이어 기체(ACO 미사일, 특수무장 슬롯, 강화 확장과 등록, 탄체·TargetLayers·AGM MissileSplash).

### 6-19. 무전 채터 ✅ (`ACO_Chatter` — 예전 무전 자막 `ACO_Radio` + 페이즈 음성 `ACO_MissionVoice`를 합침, `ACO → Create Chatter (Subtitles + Voice)`, 로컬 전용, 네트워크 없음)

- **하나로 합침**: 자막·음성·PTT 소리가 대기열 하나로 차례로 나온다(PTT 누름 → 음성 → PTT 놓음, 자막은 음성이 끝날 때까지 — 겹치지 않는다). 대사 두 종류: **페이즈 대사**(유형 1~10별 `StartTexts`/`SuccessTexts`/`FailTexts` + `*Clips`, 공통 `Default*Text/Clip`, `MissionCompleteText/Clip`, 실패 사유별 `MissionFailedTexts/Clips`(0 시간 초과, 1 도시 폭격, 2 호위 대상, 3 콘보이, 4 시한 표적) — 확률 없이 늘 나오고 `PhaseQueueDelay` 10초까지 기다린다, 화자 `PhaseSpeaker`), **상황 대사**(대사 표 `LineEvent/LineSpeaker/LineText/LineClip` — 미션 시작·증원·격추·빗나감·플레어·미사일 경보·피격·호위 대상, 상황마다 3~5줄 기본, 확률·쿨타임). 화자 4명(SKY EYE, ENEMY, TRANSPORT, WINGMAN). 음성은 칸만 비워 두었다(나중에 같은 칸에 넣으면 그 대사의 음성이 된다 — 자막은 음성 대사와 같게 고쳐 적는다). 이름을 바꿨지만 스크립트 GUID는 그대로라 씬의 컴포넌트·값이 이어진다(다른 스크립트의 `Radio` 필드는 `Chatter`로, 예전 이름을 이어받음). Bake: 대사 표가 예전 무전 기본값 그대로면 새 기본 대사로 바꾼다. **PTT 소리는 채널별**: 화자마다 `SpeakerChannels`(0 관제기 — SKY EYE, 1 아군 — TRANSPORT·WINGMAN, 2 적군 — ENEMY), 채널별 `ControlPttStart/End`(예전 PttStart/End를 이어받음)·`AllyPttStart/End`·`EnemyPttStart/End` — 아군·적군 칸이 비면 관제기 소리. 음성이 있는 대사만 PTT. 슈퍼에이스 대사는 적군 채널(`Say(…, CH_ENEMY)`). 자막 위치(좌우/상하)·크기는 HUD 설정 패널(SUBTITLE 3줄, 거리는 점수 패널과 같다, 키 `chatter_x/y/scale`).

- 상황(`EV_*`)이 생기면 그 상황의 대사 중 하나를 확률(`EventChance`)·쿨타임(`EventCooldown`)에 따라 골라(직전 대사는 피함) 머리를 따라오는 자막 `[화자] 대사`(화자별 색)로 띄우고, 음성 클립이 있으면 함께 튼다. `{name}`은 상황마다 넘긴 이름으로 바뀐다. 겹치면 차례로(대기열 6), `MaxQueueDelay`(6초)보다 밀린 대사는 버린다. 표시 시간 = max(2.5초, 글자 수 × 0.05초) 또는 음성 길이 + 0.3초.
- 대사 = 같은 순서의 배열 `LineEvent`/`LineSpeaker`/`LineText`/`LineClip`(인스펙터). 화자 `SpeakerNames`/`SpeakerColors`(기본 SKY EYE 녹색, ENEMY 빨강, TRANSPORT 파랑). 기본 대사는 영어 — 기본 TMP 폰트(LiberationSans)에 한글이 없어서다. 한국어는 한글 TMP 폰트 에셋을 자막 글자에 넣으면 된다.
- 상황과 출처(모두 각 클라이언트가 스스로 안다):

  | 상황 | 출처 | 기본 확률 / 쿨타임 |
  |---|---|---|
  | 미션 시작·페이즈 시작/성공/실패·증원·미션 완료/실패 | 관리자 상태 폴링(처음 본 상태는 기준만) | 100% (증원 10초) |
  | 내 격추 / 아군 격추(`{name}`) | 작전판 격추 판정(`LastHitByPlayer`) | 50% 6초 / 30% 10초 |
  | 내 미사일 빗나감 / 플레어에 속음 | 쏜 사람 화면의 `ACO_Missile`(락온해 쏜 플레이어 미사일, 범위 피해 미사일은 빗나감 제외, 한 발에 한 번) | 50% 8초 / 70% 8초 |
  | 가까운 적기 플레어 | NPC `NetFlare`(내 머리에서 `FlareCalloutRange` 3km 안) | 35% 12초 |
  | 미사일 경보 | 나를 노린 NPC·SAM 미사일 발사(`_targetEntity.Piloting`) | 60% 6초 |
  | 내가 격추됨 / 아군 격추됨(`{name}`) | 기체 강화 확장 `SFEXT_G_Explode` | 100% / 90% 3초 |
  | 호위 대상 피격 / 격추 | 생성기 호위 유닛 체력 폴링 | 50% 15초 / 100% |

- 잡담(격추 이후 상황)은 미션 중에만. Bake가 관리자·생성기와 알리는 쪽(작전판, `ACO_DFUNC_Missile`, `ACO_MissileLauncher`, NPC 전투기, 강화 확장)에 무전을 넣는다. 페이즈 음성(`ACO_MissionVoice`)과 함께 쓰면 페이즈 대사에 음성이 겹칠 수 있다 — 음성은 한쪽에만 넣는다.
- 보스(네임드 에이스) 대사는 보스를 만들 때 상황을 더한다(오너만 아는 상황은 짧은 네트워크 이벤트로 대사 번호를 알린다).

### 6-20. RWR — 위협 방향/거리 링 + 경보음 ✅ (`ACO_RWR`, Bake가 표적 마커 아래에 만든다, 로컬 전용, 네트워크 없음)
- **미사일**: 크로스헤어 둘레에 오는 방향으로 쉐브론(꼭짓점이 가운데). 방향 = 머리(시선) 기준 수평 방위(위 = 보는 쪽, 아래 = 뒤). 거리 = 반경 — `MaxRange`(10km) 이상 바깥 반경 `OuterAngle`, `CloseRange`(300m) 이하 안쪽 반경 `InnerAngle`(크로스헤어 바로 바깥), 사이는 로그 눈금(가까울수록 빨리 다가온다). 가까울수록 빨갛고(`UseColor`) `CloseScale`배까지 커지며, `BlinkRange`(1.5km) 안이면 경보음 박자에 맞춰 깜빡인다. 가까운 순으로 `MaxShown`(4)발.
- **락온**: 락온 중인 적 방향 바깥(`LockArcAngle`)에 얇은 호. 런처 경보(1초 간격)가 끊기고 `LockHoldTime` 뒤 사라진다. 새 락온이면 그 방향에서 락온음 한 번(SAV 기체 자체 락온음은 따로 난다).
- **경보음**: 가장 가까운 미사일 방향(머리에서 1m)에서 3D로. 간격 = 멀면 `MaxBeepInterval`(1초) → 가까우면 `MinBeepInterval`(0.1초). 클립은 Generated의 사인파 WAV(AudioSource 클립만 바꾸면 된다).
- **데이터**: 미사일은 모든 클라이언트가 로컬로 재현하므로 위치를 그대로 읽는다. `ACO_Missile`이 경고를 켤 때(표적 기체에 이 클라이언트가 탐) `AddMissile`, 끌 때 `RemoveMissile`. `ACO_MissileLauncher.LockWarningEvent`가 피해자 클라이언트에서 `ReportLock`. 터짐·회수·하차는 매 프레임 정리(안전장치).
- **비용**: 위협이 없으면 PostLateUpdate가 바로 돌아간다. 있을 때도 최대 8발 + 락온 6개의 거리·각도 계산과 Transform 몇 개 — 표적 마커(64개)보다 훨씬 가볍다. 쉐브론 머티리얼은 시작할 때 8개만 복제한다.
- **HUD 설정**(RWR 카드): `SHOW`(켜기/끄기 — 링과 경보음 모두), `RING SIZE`(링 반경 배율 0.5~2 — 미사일이 놓이는 안쪽·바깥 반경과 락온 호 반경, `SizeScale`), `MISSILE MARK SIZE`(쉐브론 크기 0.5~2.5, `ChevronScale`), `LOCK ARC SIZE`(락온 호 반경 0.9~2, `LockArcScale` — 바깥 반경 + 0.8° 안으로는 안 들어옴). 저장 키 `aco_hud_rwr`, `aco_hud_rwr_size`, `aco_hud_rwr_missile_size`, `aco_hud_rwr_lock_size`. 항목이 늘면 HUD 설정 패널 프리팹을 다시 만들어야 새 줄이 보인다(예전 프리팹도 오류 없이 동작, 새 항목만 안 보임).
- **색**: 먼 미사일 `FarColor` = HUD 초록 → 가까울수록 `CloseColor` 빨강(`UseColor`), 락온 호 `LockColor` 초록(호마다 머티리얼 복사본에 매번 넣는다). 예전 기본색(노랑)인 RWR은 Bake가 초록으로 바꾼다(직접 바꾼 색은 그대로).
- **HUD 설정 패널 배치**: 가로 2.8 × 1.25m, 3열 분류 카드 — SCORE PANEL(좌우·상하·거리·크기) / RESULT·NOTICE TEXT(좌우·상하·크기) | RADIO SUBTITLES(좌우·상하·크기) / TARGET MARKERS(테두리 크기·정보 각도) + RESET ALL | CROSSHAIR(켜기·크기·거리(+RWR)) / RWR(켜기·링·미사일 표시·락온 호). 카드 제목은 노랑, 줄 이름은 카드 안에서 짧게.
- 연결: Bake(`BakeRwr`)가 씬의 RWR을 모든 `ACO_MissileLauncher`·`ACO_DFUNC_Missile`·`ACO_HudSettings`에 넣는다.
- 나중에: 적외선 미사일 늦게 감지(MAWS 거리), RWR 성능 강화(감지 거리·오차) — 미사일 종류는 이미 알고 있어 `AddMissile`에 넘기기만 하면 된다.

### 6-23. 패널 버튼 상태 표시 / 효과음 ✅ (`ACO_UiSound`, Bake가 씬에 하나 만들고 연결, 로컬 전용)
- **회색 = 지금 누를 수 없음**(그래도 누르면 이유를 안내하고 거절음). 게임 진행이 0.5초마다 `ACO_FlowButton.SetState(글자, 가능)`·`ACO_MissionStartButton.SetState(가능, 선택)`로 칠한다(`Buttons`/`PhaseButtons`는 Bake가 모은다, 배경 Image도 채운다).
  - JOIN/LEAVE: 비행 중 LEAVE 불가, 명단이 차면 `ROSTER FULL`. READY: 명단·미션 전·모두 착륙·브리핑 준비 완료일 때(준비 중이면 `PREPARING...`, 준비했으면 `CANCEL READY`). LAUNCH: 미션 중 내 기체가 쉬고 있을 때(`IN FLIGHT`/`RESPAWNING`/`IN USE`), 명단 밖이면 `SPECTATE`.
  - **REROLL: 쿨타임 중엔 `REROLL (23s)`처럼 남은 시간**, 지형을 세우는 중 `GENERATING...`, 출격 카운트다운 중 `TERRAIN LOCKED`.
  - 페이즈 버튼: 고른 수는 밝은 녹색, 미션 중·시작 중·출격 카운트다운 중엔 회색.
  - 격납고: 크레딧이 모자라면 BUY 버튼 회색(이미 있던 강화 줄 회색·잠긴 무장 색과 같은 규칙).
- **효과음**(누른 버튼 자리에서 3D): CLICK = 받아들인 일반 조작(탭·페이지·잠긴 무장 보기·값 조정·리롤·페이즈·장소 이동), CONFIRM = 결정(JOIN/LEAVE·READY·LAUNCH·구매·장착·HUD RESET), DENY = 거절(조건이 안 맞아 안내만 뜸, 크레딧 부족, 최대 단계, 값이 끝에 닿음). 클립은 Generated/`ACO_UiClick`·`ACO_UiConfirm`·`ACO_UiDeny`.wav(사인파 — 클립만 바꿔 끼우면 된다). 결과는 각 동작이 돌려준다(`ACO_GameFlow.ButtonAction/RequestPhases` → bool, `ACO_Loadout.Select/BuyPreview/ChangePage`·`ACO_Shop.BuyRow` → 효과음 종류, `ACO_HudSettings.Adjust` → 바뀌었나).

### 6-30. 레이더 — HUD 레이더 / 조종석 지도 (로컬 전용, 네트워크 없음)

- **접촉 목록**(`ACO_RadarContacts`, 표적 마커 아래 `RADAR`, 씬에 하나): 생성기 풀(전투기·지상·고가치 표적·호위 대상) + 참가자 기체를 처음에 한 번 훑고, 0.5초마다 배치·생존·종류(적/목표/아군 × 공중/지상 — 지상 풀 헬리콥터는 공중)를 다시 본다. 위치는 그리는 쪽이 트랜스폼을 바로 읽는다. NPC 미사일은 런처(`ACO_MissileLauncher.Radar`, Bake 연결)가 쏠 때 `AddMissile` — 날고 있는 동안만(`ACO_Missile.IsFlying`). `LocalVehicle` = 내가 탄 참가자 기체(`SaccEntity.InVehicle`). 아무 기체에도 안 탔고 미리보기도 아니면 쉰다.
- **HUD 레이더**(`ACO_HudRadar`): 기체에 탔을 때 시야 왼쪽 아래(`HeadOffset`, 점수 패널과 같은 거리)에 원형 스코프. 반경 `Range`(표시 거리 — HUD 설정 RANGE로 2~10km, 1km 단위, 최대 `MaxRange` 10km) 안의 **적(노랑)·목표(빨강)**·아군(파랑)·적 미사일(흰색 — 진행 방향으로 긴 막대. 예전 주황은 노랑 적과 헷갈려 바꿨다, Bake가 예전 주황만 바꾼다), 나(흰 쉐브론). 항공기는 진행 방향 **쉐브론**(뒤가 V로 파인 화살촉 — 삼각형은 앞·옆이 헷갈려서 바꿨다, 정점 4개라 점 한 칸 그대로), 지상·함선은 사각형. 점 크기 `BlipSize` 스코프 지름의 4.5%(예전 7% — 10km 스코프에서 점 하나가 1.4km라 편대·지상 유닛이 뭉쳐 보였다), 미사일 막대 길이 `MissileSize` 3.5%(폭은 30%), HUD 설정 BLIP SIZE로 ×0.5~2(`BlipScale`, 북쪽 표시는 그대로). 색을 바꾼 건 목표가 가장 눈에 띄게(빨강) — Bake가 예전 기본값(적 빨강·목표 노랑, 점 7%·미사일 5%)만 바꾸고, 조종석 지도(`ACO_CockpitMap`) 색도 같이 바꾼다. **바라보는 방향이 위** — 점은 북쪽 기준으로 그리고 판(Spin)을 머리 방위만큼 매 프레임 돌린다(테두리 N 표시 = 북쪽, `HeadingFromVehicle`이면 기체 기수). 점 메시는 0.1초마다 정점만 다시 채운다(오브젝트 수 고정). 항상 맨 위(ZTest Always).
  - HUD 설정 패널 `RADAR` 카드(항목 19~23, 저장 ID `radar`/`radar_size`/`radar_x`/`radar_y`/`radar_alpha`): 켜기, 크기, 좌우, 상하, 불투명도(20~100% — 배경·고리·점 머티리얼 알파에 곱한다, `Renderers`). 패널 판이 2.8m × 1.75m로 커졌다(프리팹 다시 만들기).
  - **HUD 따라오는 지연**(SCORE PANEL 카드 FOLLOW DELAY, 항목 24, 저장 ID `hud_follow`): 0~0.5초(0 = 바로 붙음). 점수 패널·결과 글자·무전 자막·HUD 레이더의 `FollowSharpness` = 1 ÷ 지연. 기본 = 점수 패널 값(10 → 0.1초).
- **조종석 지도**(`ACO_CockpitMap`, 기체마다, 메뉴 `ACO → Player Vehicle → Add Cockpit Map to Selected Vehicles`): **북쪽이 위인 고정 방위**로 공역 전체 — 바다 바탕 + 육각 지형 윗면(높이대 색, 처음 탔을 때·지형이 바뀔 때 프레임마다 나눠 만든다) + 공역 테두리 + 적·목표·아군 + 나. 내가 이 기체에 타고 있을 때만 화면(Screen)을 켜고 0.25초마다 갱신한다(다른 기체 화면은 꺼짐 — 테두리만). 깊이 검사(조종석에 가려진다), 겹침 순서는 렌더 큐. 위치는 조종석 의자 앞 대략 자리에 만들어지니 계기판 자리로 옮긴다. 나(흰 삼각형) 밑에 1.45배 어두운 삼각형(`SelfOutlineColor` · `SelfOutlineScale`)을 먼저 그려 테두리를 만든다 — 설산(흰 높이대) 위에서 같은 흰색이라 안 보였다(2026-11-17, 사용자 "설산지역에서 같은흰색이라 안보여").
- 셰이더 `ACO/RadarVertexColor`(정점 색 × _Color, `_ZTest`), 메시·머티리얼 `Generated/ACO_Radar*`.
- 바뀜(6-301): 브리핑실 벽걸이 지도(PlanMap)에도 같은 좌표 격자(A~J · 1~10)와 가장자리 이름.

### 6-46. 디버그 패널 (테스트용)

- **프리팹** `ACO_DebugPanel`(프리팹 생성 창 → 디버그 패널): 월드 UI 판 1.8 x 2.0m, 버튼은 `ACO_DebugButton`(Action·Index·Amount를 패널에 넘긴다). Bake가 미션 관리자·생성기·진행도와 버튼 효과음을 연결한다.
  - **미션 가중치**: 미션 관리자 `Modules`마다 한 줄 — 이름(보너스 전용은 [BONUS], 꺼진 모듈은 [OFF]) · W(가중치) · %(같은 무리 — 일반·보너스 — 안 켜진 모듈 가중치 합에 대한 몫). −/+ = ±0.5(0~20). 0이면 그 종류가 안 나온다. 줄은 14개(남는 줄은 숨긴다).
  - **출현 확률**: 에이스(생성기 `AceChance`) ±5%, 베테랑(`VeteranChance`) ±5%, 보너스 페이즈(슈퍼에이스 등 — 관리자 `BonusPhaseChance`) ±10%.
  - 가중치·확률은 페이즈를 고르는 관리자 오너·적기를 놓는 생성기 오너가 써야 하므로 **네트워크 이벤트로 모든 클라이언트에** 넣는다(`NetSetWeight`/`NetSetAce`/`NetSetVeteran`/`NetSetBonus`). 늦게 들어온 사람은 인스펙터 값 — 디버그용이라 동기화 변수로 남기지 않는다.
  - **내 크레딧**: −100K/−10K/+10K/+100K(0 아래로는 안 간다). 로컬 — 진행도 `DebugSetCredits`로 넣어 저장까지 된다.
  - **날씨**: < > = AUTO(씨앗으로) → 맑음 → 구름 → 안개 → 비. 날씨 `ForcedWeather`를 모든 클라이언트에 넣는다(날씨가 1초 안에 알아채고 전환). 늦게 들어온 사람은 AUTO — 화면 연출뿐이라 괜찮다.
  - **지형**: < > = RANDOM / 프리셋 12종(큰 섬 … 분지) 고르기, GENERATE TERRAIN = 만들기. 프리셋을 강제(`ForcedPreset` — 동기화 안 됨)하면 늦게 들어온 사람만 다른 지형이 되므로, **그 프리셋이 자연스럽게 나오는 씨앗**을 찾아(`ACO_HexTerrain.PresetForSeed`, 최대 4000번) 그 씨앗으로 만든다 — 씨앗만 동기화돼 모두 같은 지형. 게임 진행의 리롤과 같은 흐름(`ACO_GameFlow.DebugRequestTerrain` → 오너 `NetDebugTerrain` — 새 지형 + 브리핑 미리 배치, 준비·카운트다운 해제)이고 명단·리롤 대기 시간만 보지 않는다. 미션 중·출격 카운트다운·기체 탑승 중·지형 생성 중이면 막힌다. 가중치 0인 프리셋은 못 만든다.
- **권한**: `AllowedPlayers`(표시 이름) — 바뀜(6-223): 등록된 사람에게만 보이고, 비우면 아무에게도 안 보인다.
- 바뀜(2026-11-17): 1페이즈 강제(P1) 줄을 20개에서 **30개**로 늘렸다(`ACO_HUDBuilder.DebugModuleRows` 30, 줄 간격 `DebugRowPitch` 50 — 예전 72, 글자 30). 모듈이 22개가 되며 URBAN STRIKE · TUNNEL HIDEOUT 줄이 판에 없던 문제. 남는 줄은 숨기고, 판 높이는 거의 그대로다. 프리팹 버전 `ACO_DebugPanel` 4(Setup Check [고치기] → Bake).

### 6-47. HUD 오버레이 = UI 레이어 (사진에 안 찍히게)

- VRChat 문서: UI 레이어(5)는 VRChat 카메라(사진·스트림)에 찍히지 않는다(카메라에서 "UI"를 켜야 찍힌다). 대신 **VRChat 레이저 포인터가 무시**한다(VRChat 메뉴를 열었을 때만 누른다) — 누르는 패널은 옮기면 안 된다.
- Bake(`BakeUiLayers`)가 머리·시야에 붙는 HUD 오버레이를 UI 레이어로 옮긴다: 점수 HUD·표적 마커(ACO_HUD), HUD 레이더, RWR, 무전 자막 패널, 화면 페이드 구, 물속 물빛 구. 그 안에서도 누르는 캔버스(VRCUiShape) 아래·버튼·콜라이더가 붙은 오브젝트는 건너뛴다.
- 옮기지 않는 것: 격납고·작전 콘솔·HUD 설정·디버그 패널(누르는 패널), 작전판·전술 지도(월드에 놓인 판 — 사진에 나와도 자연스럽다), 기체 조종석 HUD(SAV 것 — CCIP·슬롯 막대 포함).

### 6-49. 관전 패널 — 에이스컴뱃 리플레이식 실시간 관전 (`ACO_SpectatorCam`)

- 진짜 리플레이(녹화·재생)는 기체·NPC·미사일 수십 개 기록 + 재생용 유령 복제본이 필요해 1단계는 **실시간 관전 + 리플레이식 카메라 연출**. 기체·NPC는 이미 동기화돼 있어 **새 동기화 없음**(로컬 전용 — 각자 자기 스크린을 자기가 연출).
- **프리팹** `ACO_SpectatorPanel`(프리팹 생성 창 → 관전 패널): 스크린 3.2 x 1.8m(렌더 텍스처 `Generated/ACO_SpectatorRT` 1280x720, MSAA 2) + 아래 조작 줄 + 관전 카메라(꺼진 채) + 카메라 자식 하늘 안개 돔. 스크린 위에 글자(UI)는 띄우지 않는다.
  - **POWER**: 거리와 상관없이 직접 켜고 끈다 — 조종사가 VRChat 카메라를 스크린 앞에 두고(스트림 카메라 등) 날면서 자기 비행을 녹화할 수 있게. 끄면 카메라를 꺼 비용 0, 스크린은 어두운 판. 비행 중인 조종사가 없어도 카메라를 끈다.
  - **HD / FHD**: 렌더 텍스처 두 장(`Generated/ACO_SpectatorRT` 1280x720 / `ACO_SpectatorRT_FHD` 1920x1080, MSAA 2) 중 하나를 카메라·스크린·스트림 카메라 전체 화면이 같이 쓴다(`TextureHD/FHD`, 처음 값 `StartFHD`). Udon은 실행 중에 렌더 텍스처를 만들 수 없어 미리 두 장. FHD는 GPU 부하가 약 2.25배.
  - **스트림 카메라 전체 화면**(`StreamCameraFullscreen`, 셰이더 `ACO/SpectatorFullscreen`, `Generated/ACO_SpectatorFullscreen.mat`): VRChat 손 카메라(스트림·사진 — 전역 `_VRChatCameraMode` 1·2·3)가 스크린 가운데에서 `_Radius`(4m) 안에 오면 **그 카메라 화면 전체를 관전 화면으로** 덮는다 — 녹화 화면이 곧 관전 화면. 내 눈(모드 0)·거울(`_VRChatMirrorMode`)엔 안 보인다. 정점 셰이더가 쿼드를 클립 공간 화면 전체로 펼치고(아니면 한 점으로 접는다), 메시 경계를 100km로 구워 카메라가 어느 쪽을 봐도 잘리지 않는다. 화면 비율이 다르면 검은 띠(늘이지 않는다). FX 레이어라 관전 카메라 자신은 안 찍는다. 패널이 켜져 있고 찍는 중일 때만 켠다. 에디터 테스트는 머티리얼 `Any camera`를 켠다(에디터에선 모드가 늘 0).
  - **TARGET < >**: AUTO → 조종사 1 → 2 … (비행 중인 조종사만, 플레이어 기체만 — Bake가 `ACO_VehicleUpgrades`가 있는 SaccEntity를 `Vehicles`에). AUTO = 감독: 미사일을 쏜 조종사로 옮기고(미사일·표적 컷 중엔 그대로), 조용하면 `AutoTargetHold`(25초)마다 다음 조종사. 직접 고른 조종사가 내리면 화면이 꺼진 판(“PILOT NOT FLYING”).
  - **SHOT < >**: AUTO → CHASE → FLYBY → TELEPHOTO → SIDE → WINGMAN → COCKPIT → PILOT → MISSILE → TARGET. 보통은 대상은 직접, 컷은 AUTO.
- **컷**(카메라는 지면·해수면 위 `MinGroundClearance` 4m를 지킨다, 컷 사이는 바로 잘라 넘긴다):
  - CHASE: 뒤 32m·위 7m를 기체 자세를 늦게 따라가며(자세 3/초 스무딩, 좌우로 살짝 흔들림), 기수 앞 30m를 본다. 기체 롤도 조금 따라간다.
  - FLYBY: 2.5초 뒤 기체가 올 자리 옆 25~70m(위아래 −5~+20m)에 카메라를 **세워 두고** 지나가는 기체를 눈으로 쫓는다 — 지나가 350m 멀어지거나 5초면 끝(직접 고른 경우 다시 세운다).
  - TELEPHOTO: 옆 0.7~1.4km(위 30~220m)에서 기체와 거의 같이 움직이며, 화면 가로에 45m가 담기게 화각을 줄인다(2~30°) + 손떨림(Perlin).
  - SIDE: 옆 45m에서 앞쪽 55° → 뒤쪽 125°로 돌며 나란히(기체에 붙어 같이 꺾인다).
  - WINGMAN(편대원 시점): 컷이 바뀐 순간의 기체 **속도·방향을 그대로 고정해 직진**하며 옆 30~60m의 기체를 찍는다 — 기체가 선회·상승하면 화면 안에서 흘러가고 멀어진다(편대원이 나란히 날다 대장이 기동하는 느낌). 편대원 기체처럼 위아래·좌우로 몇 m 흔들린다. 내려가며 직진하면 땅·바다 위에서 멈춘다. 기체가 600m 넘게 멀어지면 끝(직접 고른 경우 다시 옆에 붙는다).
  - COCKPIT: 기체 기준 `CockpitOffset`(0, 2.4, −9) — 조종사 어깨 뒤에서 앞을 본다.
  - PILOT: 조종사(기체 오너) 아바타 머리 뼈(없으면 머리 추적) 기준 기체 축 `PilotCamOffset`(±0.45, 0.2, 1.3 — 좌우는 컷마다 무작위) 자리에서 얼굴을 본다, 화각 `PilotFov` 48. 기체에 붙어 같이 움직이고 지면 보정 없음. 머리를 못 찾거나 기체에서 20m 넘게 떨어져 있으면 COCKPIT 자리로 대신. 캐노피 프레임에 가리면 오프셋 조정.
  - MISSILE: 대상이 쏜 미사일 뒤 8m에서 표적을 본다(표적이 없으면 미사일 앞).
  - TARGET: 미사일의 표적 옆 60~120m(미사일 방향에 수직)에서 표적과 거의 같이 움직이며 날아드는 미사일 → 폭발 자리를 본다.
- **감독(AUTO 컷)**: 인스펙터 가중치(`Weight*` — 기본 추적 3 · 플라이바이 3 · 망원 2 · 나란히 2 · 편대원 2 · 조종석 1 · 조종사 1.5, 0이면 안 나옴) 비율로 같은 컷 연속 없이(바로 앞 컷을 빼고 고른다 — 가중치 있는 컷이 하나뿐이면 그대로) 4~7초마다. 30m/s 아래(지상)는 `SlowWeight*`(추적 3 · 조종석 1 · 조종사 1.5)만. 대상이 미사일을 쏘면 `MissileCutChance`(75%, 미사일 컷이 끝나고 4초 안엔 안 감)로 MISSILE → 명중까지 1.1초 남으면 TARGET → 터진 뒤 3초 → 다음 컷. 표적에서 300m 넘게 떨어져 끝나면(CIWS 요격·플레어·회피) TARGET 없이 그 자리에서 `MissHold`(1초) 동안 터진 곳을 보고 다음 컷. TARGET은 최대 15초.
  - 직접 고른 MISSILE·TARGET은 미사일이 없을 때 추적으로 대신하며 기다리고(“WAITING FOR A MISSILE”), 쏘면 그 미사일로 — 터진 자리를 3초 본 뒤 다시 기다린다.
- **미사일 알림**: 플레이어 무장(`ACO_DFUNC_Missile`)이 발사할 때(모든 클라이언트 — 발사 이벤트가 모두에게 온다) `Spectator.NotifyMissile` — 패널이 꺼져 있으면 바로 돌아온다. Bake가 무장에 첫 관전 패널을 넣는다. 미사일은 `ACO_Missile.IsFlying`·`GetTargetTransform`으로 본다. 폭탄·로켓(ACO_Ordnance)은 아직 안 본다.
- **대상 움직임**: 원격 기체는 리지드바디 속도를 믿을 수 없어 위치 차로 잰다(0.5km 넘게 튀면 순간이동으로 보고 새로 잰다). 카메라는 `PostLateUpdate`(기체가 다 움직인 뒤).
- **그리지 않는 것**: UI(5 — HUD·마커), PlayerLocal(10 — 내 1인칭 아바타, 대신 18의 거울용 전신), UiMenu(12), InternalUI(19), **FX 레이어**(`ACO_SceneBaker.FxLayer` = 28) — 내 머리를 따라다니는 화면 효과(하늘 안개 돔·물안개 막·비·물속 물빛 벽)를 Bake가 옮긴다. 사용자 레이어가 모두 이름이 붙어 있어 SAV 경주용 Racing(28)을 같이 쓴다(효과엔 콜라이더가 없어 경주 판정과 무관, 메인·VRChat 카메라엔 그대로 보인다). 관전 카메라의 하늘 안개는 카메라 자식 돔(레이어 18 MirrorReflection — VRChat 메인 카메라는 그리지 않는다, Bake가 하늘 안개 돔 머티리얼을 넣는다)이 따로 맡는다.
- 한계: 소리 없음(오디오 리스너는 플레이어에게). 씬 안개는 전역이라 내가 구름·물속이면 관전 화면도 짙어진다(관전은 보통 로비라 괜찮다). 카메라를 켜면 장면을 한 번 더 그려 GPU 부하가 크다 — 패널은 하나만 권장(여러 개면 Bake가 경고, 미사일 알림은 첫 패널만).
- 다음 단계(설계만): 개인용 스크린, 마지막 격추 다시 보기(기체·표적·미사일 3개만 10Hz 기록 + 단순 유령 모델).

### 6-51. 비행 HUD — SAV HUD 대체 (`ACO_FlightHud`)

- 왜: SAV HUD는 멀리 띄운 판을 캐노피 스텐실로 보는 방식이라 각도에 따라 잘리고, 헤딩이 원형이며 쓸데없는 정보(마하·대지속도 등)가 많다.
- **기체 앞 고정(시준)**: 루트를 매 프레임(PostLateUpdate) 내 머리 위치 + 기체 자세에 두고 `Distance`(20m) 앞 판(Canvas)에 그린다. 판의 1단위 = 시야각 1° × 크기(`BaseScale` 0.5 × `Scale` — HUD 설정 FLIGHT HUD SIZE 0.6~1.6, 예전 ×1.0이 너무 커서 기본을 절반으로). 글자는 빌더에서 × `FlightTextScale` 1.5(배치도 키운 글자에 맞췄다). 글꼴 **Electronic Highway Sign**(TMP 예제 `Examples & Extras/.../Electronic Highway Sign SDF` — 없으면 LiberationSans), 머티리얼 `Generated/ACO_FlightHudTextOverlay.mat`(그 글꼴 아틀라스 + `TextMeshPro/Distance Field Overlay` — 글꼴 기본 머티리얼은 깊이 검사를 해서 조종석 구조물에 가려진다). 예제 글꼴은 동적 아틀라스(글자 20개, 빌드 때 비움)라 빌더가 출력 가능한 ASCII를 넣고 정적으로 굳힌다. 속도 벡터·기총 피퍼는 실제 방향을 판에 **접평면 투영**(기체 기준 x/z, y/z)해 바깥 풍경과 정확히 겹친다. **피치 래더**는 같은 투영 자리를 가운데에서의 각도로 바꿔 1° = `LadderScale`(0.5) 판 단위로 놓는다 — HUD 크기와 상관없이 10°마다 5단위(창 ±10.5에 약 ±21°)로 좁고, 기수를 들어도 천천히 움직인다(실제 수평선과는 안 겹친다 — 겹치게 하려면 1 / (BaseScale × Scale)). 선은 `ACO/MarkerOverlay`(맨 위, 스텐실 없음), 글자는 TMP 오버레이, 모두 UI 레이어(사진에 안 찍힌다). 조종 중일 때만(`Contacts.LocalVehicle.Piloting`).
- **배치**(단위 = °): 위 헤딩 테이프(y 12, 5° 눈금 13개, 10°마다 두 자리 숫자, 가운데 상자에 세 자리 방위) / 왼쪽 속도 테이프(x −13, 10kt 눈금, 50kt마다 숫자, 상자에 지금 속도 — **kt**) + 그 옆 **스로틀**(x −19.6, 높이 8 — 채움 = 엔진 출력, 선 = 애프터버너 시작점, 아래 `THR %`/`AB`) / 오른쪽 고도 테이프(x 13, 100ft 눈금, 500ft마다 숫자, 상자에 지금 고도 — **ft**, 해수면 = SAV `SeaLevel`) + 전파고도 `R ft`(2500ft 아래 — 0.1초마다 아래로 레이캐스트, 바다는 트리거라 트리거도 맞힌다) / 피치 래더(−90~+90°, 10°마다 — ±90 = 천정·천저, 루프로 넘어갈 때 빈 구간을 메운다 — **숫자는 래더 양쪽 끝**, 위 = 실선 + 끝이 아래로 꺾임, 아래 = 점선 + 끝이 위로, 0° = 긴 수평선, 가운데 창(±11 × ±10.5) 밖 칸은 숨긴다) / 속도 벡터(원 + 양 날개 + 위 꼬리 — SAV HUD와 같은 꼴, 창 밖이면 가장자리에 붙는다). **래더 기준 방위** = 기수의 수평 성분 — 수직 가까이(|기수 y| 0.94 → 0.995, 약 70° → 84°)에선 기수의 수평 성분이 0에 가까워 조금만 흔들려도 방위가 빙글 돌므로 기체 위쪽을 빼(fwd − up × fwd.y) 배 쪽 방위로 옮긴다 — 수직에서 머물거나 롤해도 래더가 돌지 않고, 루프 꼭대기를 넘으면 약 73°에서 한 번 뒤집힌다.
  - 왼쪽 아래: G, 받음각(랜딩기어를 내렸을 때만), 상태(GEAR UP/DN · FLAP ON/OFF · HOOK ON/OFF — 켜진 것은 밝게, 꺼진 것은 흐리게, 에어브레이크를 펴면(공중 + 브레이크 입력) **AIRBRAKE** 깜빡임). 바뀜(6-299): 받음각은 30 m/s 아래에서 기수 방향 약한 벡터를 더해 정지 중 튀지 않게.
  - 오른쪽 아래: 잔탄 **한 줄씩** — `GUN`(남은 초 × 초당 발사 수 = 탄 수), `MSL`(ACO 기본 미사일), `SP 무장ID 탄`(특수무장 슬롯 — SAV 모듈이면 `-`), `FLR` — 고른 무장 앞에 `>`. 그 아래 `HP %` + 막대.
  - 오른쪽 아래, 잔탄 글자 왼쪽: 고른 ACO 무장(기본 미사일·특수무장 ACO 모듈)의 **장전 슬롯 막대**(최대 16개 — 바뀜: 8개였어서 MMP 16슬롯 중 8개만 보였다. 슬롯이 `SlotRowMax` 8개를 넘으면 2행으로 나눠 위 줄에 앞 슬롯 절반, 아래 줄(`SlotRowSpacing` 3 아래)에 나머지 — MMP는 2행 8열. 프리팹 판 2(`ACO_FlightHud`). 그 밖은 예전 그대로: 세로 0.34 × 2.6의 얇은 막대를 `SlotSpacing` 0.55 간격으로 잔탄 글자 바로 왼쪽부터 왼쪽으로 늘어놓고, 아래 → 위로 찬다). 잔탄은 세 칸(고른 무장 쉐브론 `>` | 이름 GUN·MSL·특수무장 ID·FLR | 수 — 오른쪽 맞춤)으로 줄을 맞춘다, 글자 10(약 1°), HP 9. 기총 수 = 남은 초 × 파티클 초당 발사 수. SAV HUD를 숨기면 예전 막대도 같이 사라진다.
- **조준 표시**(고른 무장 — 오른쪽 다이얼 먼저, 없으면 왼쪽): 기총 = 작은 십자 + **기총 피퍼**, 유도무기·폭탄(ACO 미사일, ACO 폭탄·유도 로켓, SAV AAM/AGM/폭탄) = **W**, 무유도 로켓(추진하는 탄체 + 락온 표시 없음 — `ACO_DFUNC_Missile.GetSightKind`) = 큰 **십자**. 아무것도 아니면 작은 십자.
- **기총 피퍼**: 0.25초마다 기수에서 12° 안·1.5km 안의 적 항공기(레이더 접촉 목록) 중 기수에 가장 가까운 것을 고르고, 위치 차로 속도를 잰다. 탄이 닿는 시간 t = 거리 / 월드 탄 속력(탄속 + 내 속도 × 물려받기), 그 시간 뒤 표적 자리로 한 번 고친다. **피퍼 = 지금 쏜 탄의 t초 뒤 자리(+ ½ g × 중력 배수 × t²) − 표적 속도 × t** — 적기를 피퍼에 겹치면 맞는다. 표적이 없으면 700m의 탄 자리. 표적 거리를 피퍼 옆에 적는다(거리 단위 설정). 탄속·중력·물려받기·발사 속도는 Bake가 SAV 기총 데미지 파티클(`GunDamageParticle`)에서 읽는다.
- **거리 단위**(`ACO_Units`, HUD 설정 FLIGHT HUD → DISTANCE UNIT: M / KM ↔ NM, 저장 키 `distance_unit`): 비행 HUD 피퍼 거리, 표적 마커 거리, 페이즈 진행 글자(콘보이·호위·요격·상륙전의 남은 거리 — `ACO_PhaseModule.Dist`). 속도·고도는 kt·ft 고정.
- **HUD 설정 FLIGHT HUD 카드**: SHOW(`flight_hud`), SIZE ×0.6~1.6(`flight_hud_size`), BRIGHTNESS 30~100%(`flight_hud_bright`), DISTANCE UNIT. 기존 ACO 크로스헤어(시선 고정)는 CROSSHAIR 카드에서 따로 켜고 끈다.
- **SAV HUD 숨기기**: Bake가 플레이어 기체의 `SAV_HUDController` **자식**(SF-2·FA-18의 `bigstuff` 등)을 끈다(끈 것은 `HiddenSavHudParts`에 적어 둔다). 크기를 줄이는 방식은 안 된다 — SAV HUD는 머리에서 멀리 띄운 큰 판(FA-18 bigstuff 크기 500×500×740)이라 부모를 줄이면 거리와 크기가 같이 줄어 보이는 크기가 그대로다(0으로 줄이면 SAV 속도 벡터 계산이 0 벡터가 돼 매 프레임 경고). 컨트롤러는 켠 채 크기 1로 둔다(무장 스크립트가 위치·`distance_from_head`를 읽는다 — 예전 Bake의 크기 0.001은 되돌린다). 꺼진 자식 안에서 기능이 켜고 끄는 HUD 요소도 안 보인다. `HideSavHud`를 끄고 Bake하면 Bake가 껐던 것만 다시 켠다. SAV 파일은 건드리지 않는다.
- 글자는 0.1초마다만 바꾼다(문자열을 줄인다), 눈금 숫자는 값이 바뀐 칸만. 위치는 매 프레임. 프리팹 생성 창 "비행 HUD"로 만들어 씬에 하나 둔다.
- 바뀜(6-302 · 6-303): HUD 뒤 그늘(크기 · 진하기, 기본 끔)과 건 피퍼 크기(×0.2 ~ ×2)를 HUD 설정에서 바꾼다.
- 바뀜(6-320): 속도 벡터가 창 밖이면 방향을 지킨 채 테두리에 붙어 깜빡이고, 90° 넘게 벌어져도(옆 · 뒤 미끄러짐, 후진) 가운데로 튀지 않는다. 바뀜(6-321): 건 피퍼는 크기를 바꿔도 선 굵기 그대로.

### 6-52. 작전판 스크롤

- 왜: 기록은 최근 16줄(`MaxRows`)만 보여 누가 누굴 잡았는지 밀리면 확인할 수 없었다(보관은 `MaxEntries` 200줄).
- 판 아래 띠에 버튼 셋(`ACO_LogScrollButton`, 콜라이더 Interact — VR 레이저·데스크톱 클릭): **NEWER**(최근 쪽으로 반 쪽 = `MaxRows`/2줄), **OLDER**(오래된 쪽으로 반 쪽), **LATEST**(맨 위 = 최신). 끝에 닿으면 거절음. 로컬 — 각자 자기 화면만.
- 기록은 최근 것이 위. 스크롤 중이면 맨 위에 `^ n NEWER (LATEST)`, 맨 아래에 `v n EARLIER`(200줄을 넘어 버린 줄이 있으면 `(n NOT KEPT)`). 지난 기록을 보는 동안 새 격추가 와도 보던 줄이 밀리지 않는다(새 줄만큼 함께 내려간다). 새 미션이면 맨 위로.
- 설치: 작전판 프리팹 생성이 월드 UI 버튼을 만든다(`ACO_LogScrollButton.Click`). Bake는 버튼 효과음만 연결한다.

### 6-53. TAC 네임(콜사인)

- 다른 플레이어가 탄 아군기 테두리 위 글자(예전 `WINGMAN n`)를 각자 정한 콜사인으로. 비어 있으면 예전처럼 `WINGMAN 칸 번호`.
- **저장·공유**: 플레이어 영구 저장(PlayerData) 고정 키 `aco_tac_name`(절대 바꾸지 않는다). PlayerData는 VRChat이 모든 플레이어에게 보내 주므로 동기화 코드가 없다 — 다른 화면은 `PlayerData.TryGetString(그 플레이어, 키)`로 읽는다. 다음 접속에도 남는다.
- **입력**: 프리팹 `ACO_TacNamePanel`(프리팹 생성 창 → TAC 네임 패널, 월드 UI 1.4 x 0.6m) — 입력 칸(UI InputField — VRChat 키보드, 입력이 끝나면 바로 저장) · SET · CLEAR, 지금 콜사인과 실제로 보이는 이름. 대문자로, 영문·숫자·공백·`-`만(기본 글꼴), 최대 12자. 저장 값을 불러오기 전엔 거절.
- **중복**: 인스턴스 안 같은 이름 중 플레이어 번호가 작은(먼저 들어온) 사람은 그대로, 다음부터 뒤에 2, 3… — 모든 화면이 같은 규칙이라 같은 결과. `ACO_TacName`이 1초마다 플레이어 목록·이름을 다시 읽어 표시 이름을 정해 두고(`GetLabel`), 표적 마커는 그 값을 쓴다(매 프레임 PlayerData를 읽지 않는다).
- Bake: 표적 마커 `TacNames` ← 씬의 `ACO_TacName`, 패널 효과음. 작전판·관전 패널의 조종사 이름은 아직 VRChat 이름.

### 6-54. 데칼(엠블럼) — URL 이미지 + 격납고 샘플 기체에 배치

- **이미지 = URL만**(VRChat 이미지 로딩 `VRCImageDownloader`): 스튜디오 URL 입력 칸(`VRCUrlInputField` — VRChat 키보드)에 붙여 넣고 LOAD. VRChat 제약: 스크립트가 문자열로 URL을 만들 수 없어 **URL은 저장 불가 — 접속마다 다시 넣는다**(바뀜 6-153: Player Object 저장소에 저장). 허용 호스트(Imgur·GitHub 등) 밖은 보는 사람이 "신뢰하지 않는 URL 허용"을 켜야 보인다. PNG·JPG, 최대 2048. 월드 전체 5초에 1장 — 스튜디오 하나가 **모든 데칼의 받기를 맡는다**(캐시 16칸 — 같은 URL은 한 번, 대기열을 `DownloadGap` 5.5초 간격으로). 실패하면 그 데칼은 끈다(스튜디오에 이유 표시).
- **이미지 2개**: LOAD는 지금 고른 데칼의 이미지를 바꾼다. 이미지를 넣지 않은 데칼은 다른 데칼의 이미지를 쓰고, MIRROR는 이미지도 복사한다. 실기체는 URL 두 개를 동기화한다(`_url`, `_url1`).
- **데칼 셰이더**(`ACO/Decal`, Unity 프로젝터 — 기체 UV와 상관없이 표면에 비춘다): 직교 정사각 틀 6m(데칼 최대 크기), 깊이 0.6m. 크기·좌우 뒤집기·켜기는 **머티리얼 값**(`_Size`·`_Flip`·`_Visible`)이라 Udon은 프로젝터 컴포넌트를 건드리지 않고 위치와 머티리얼만 바꾼다(프로젝터마다 머티리얼이 따로 — `Generated/Decals`). 프로젝터를 마주 보는 면만·비스듬할수록 흐리게(비추는 방향 = `unity_ProjectorClip` 첫 줄(깊이 축)과 노멀로 판정 — 처음엔 투영 행렬 z 부호로 판정해 부호가 어긋나면 모든 면이 버려져 데칼이 통째로 안 보였다), 깊이 끝에서 흐리게 → 날개 반대쪽·갑판엔 안 묻는다. 비추지 않는 레이어: 물·UI·PlayerLocal·UiMenu·MirrorReflection·InternalUI·FX. 비용: 비추는 범위의 기체 메시를 한 번 더 그린다(데칼 하나 = 기체 한 번).
- **배치(격납고 샘플 기체)**: 프리팹 `ACO_DecalStudio`(패널 + 데칼 건 + 미리보기 프로젝터 2개). 씬에서 `SampleRoot`(샘플 기체 기준점 — **실기체 SaccEntity 루트와 같은 자리·같은 모델**이어야 상대 자리가 그대로 옮겨진다)와 `DecalKey`(기종)를 넣고 Bake. 데칼 건(VRC Pickup, 로컬 도구 — 각자 자기 화면)을 들고 샘플을 겨누면 겨누는 선이 맞은 곳까지 늘어나고, **방아쇠를 누르는 순간** 맞은 표면에 고른 데칼이 바로 찍히고 저장된다(건의 위쪽 = 데칼 위쪽, 표면 노멀 방향으로 비춘다 — 겨누는 동안 따라다니는 미리보기는 없다. 플레이어 데이터를 받기 전 접속 직후엔 화면에만 찍힌다). 미리보기 프로젝터는 SampleRoot 기준 상대값을 월드 자리로 바꿔 놓는다(부모가 SampleRoot가 아니어도 샘플에 찍힌다). 놓으면 받침대로 돌아간다. 패널: DECAL 1/2(편집할 데칼), SIZE ±(×1.15, 0.2~6m), ROT ±(15°), FLIP(좌우), **MIRROR 1 > 2**(1을 샘플 기준 X = 0 면 대칭 자리로 — 위치 x 반대, 회전 거울 반사(qx, −qy, −qz, qw), 좌우 뒤집기 반대 → 반대쪽에서도 밖에서 바로 읽힌다), CLEAR(고른 데칼 끄기), HIDE OTHERS.
- **저장**(플레이어 영구 저장, 기종별): `aco_decal_<DecalKey>_<0|1>_on/px/py/pz/rx/ry/rz/rw/size/flip` — 샘플 기준 상대값(= 실기체 기준점 기준). 다른 사람 숨기기 `aco_decal_hide_others`. 키는 바꾸지 않는다.
- **실기체**(`ACO_VehicleDecal`, Bake가 플레이어 기체 SaccEntity 루트 아래 `ACO_Decals` + 프로젝터 2개, 수동 동기화 — 오너 = 조종사): 조종석에 앉으면(`ACO_VehicleUpgrades` → `LocalPilotEnter`) 내 URL(이번 접속)과 내 저장 자리 2개(그 기체 `DecalKey`)를 동기화 값으로 보낸다 — URL이 없거나 자리가 없으면 끈다. 내리면 끈다. 모든 클라이언트가 받은 자리에 프로젝터를 놓고 스튜디오에 이미지를 부탁해 받으면 켠다(0.5초마다 확인). 늦게 들어온 사람도 받는다. 다른 사람 데칼은 HIDE OTHERS면 내 화면에서 숨긴다(바꾸면 바로 — 스튜디오 `VehicleDecals`).
- 이미지: VRChat 이미지 로딩은 **PNG·JPG 직접 링크만**(WebP·HTML 페이지 링크는 실패 — 예: 나무위키 `.webp` 주소는 404). 확인 필요: VRChat에서 URL 입력 칸 키보드.

### 6-61. 관전 패널: 슬롯 선택·비

- **슬롯 선택**: TARGET 버튼은 AUTO → 슬롯 1 → 2 … 순으로 돌고 비어 있는 슬롯도 고른다. 조종사가 없으면 화면은 꺼지고 `WAITING FOR PILOT`, 타면 찍기 시작한다(자기 슬롯을 골라 두고 타러 갈 수 있다 — 세워 둔 기체는 보관 장소에 있어 찍지 않는다). 글자는 슬롯 이름 + 명단의 참가자. Bake가 `Vehicles`를 게임 흐름의 칸 순서로 넣는다.
- **체적 구름**: `CloudVolume`은 FX 레이어(28)라 관전 카메라에 찍히지 않고, 체적 품질에서는 판도 꺼져 층운이 안개로만 보였다. 카메라 자식 `SpectatorCloudVolume`(레이어 18)이 같은 머티리얼 인스턴스로 그린다. 시선을 깊이로 멈추므로 관전 카메라는 `depthTextureMode = Depth`를 켠다.
- **비**: 비는 머리를 따라다니는 FX 레이어(28)라 관전 카메라가 그리지 않았고, 머리가 격납고·구름 위면 꺼졌다. 카메라 자식 `SpectatorRain`(같은 메시·머티리얼, 레이어 18 — Bake가 만든다)을 따로 두고, 구름 위·지붕 아래를 카메라 자리로 판단한다. 빗줄기는 카메라 속도로 늘어난다.

### 6-62. 격납고 가시성

- **보유 크레딧**: 위쪽 금색 테두리 판에 동전 아이콘 + 큰 금색 숫자(`ACO_Shop.CreditsText`), 그 아래 지난 미션 보상(`LastRewardText` — 비면 예전처럼 둘째 줄).
- **구획**: 특수무장·강화·출격을 옅은 카드로 나누고, 제목 띠에 아이콘을 붙였다. 아이콘 hangar(제목), tab_missile(특수무장), upgrade(강화), roster(명단), ready·launch(버튼), credits(구매 버튼), 무장 분류는 `ACO_Loadout.PageIcon`이 분류에 맞게 바꾼다.
- 새 아이콘은 `Tools/aco_icons.py`. 프리팹 생성 창에서 격납고를 다시 만들어야 반영된다(`CreateHangarPrefab`).

### 6-63. 콘솔·관전 패널·작전판 아이콘

- **페이즈 난이도**: 콘솔의 큰 숫자 옆에 새 아이콘(`phase_1~5` — 병아리, 참새, 매, 독수리, 왕관 쓴 독수리). 숫자·아이콘·난이도 글자가 초록 → 빨강으로 함께 바뀐다(`ACO_GameFlow.PhaseLevelColors`, `PhaseLevelNames` EASY ~ ACE — 표시만, 실제 난이도 값을 바꾸지 않는다). 아이콘은 이름(`FlowPhaseIconName`)으로 Bake가 찾는다.
- **콘솔**: 상태 배너, 작전·페이즈·지형·명단 제목, NEW TERRAIN(순환 화살표 + 산), 슬롯 카드, 내 행동 버튼, LEAVE. **관전 패널**: POWER, HD/FHD, TARGET(이름을 SLOT으로), SHOT. **작전판**: 제목(지도), SCORE(우승컵, 월드 판이라 SpriteRenderer — `MakeWorldIcon`).
- 아이콘은 프리팹 빌더가 붙인다 — 프리팹 생성 창에서 작전 콘솔·관전 패널·작전판을 다시 만들어야 반영된다.

### 6-65. 데칼 스튜디오 개선

- **아이콘**: 제목·LOAD·DECAL 1/2·RESET GUN·SIZE·ROT·FLIP·MIRROR·CLEAR·HIDE OTHERS.
- **찍는 소리·이미지 창**: 데칼을 찍으면 건에서 스프레이 소리(`ACO_Decal_Spray.wav`, 합성 — 건의 `StampSound`, 로컬). 패널 오른쪽 아래 작은 창(`LoadedImage`)에 불러온 이미지를 비율대로 보인다(받는 동안엔 이전 이미지, 없으면 NO IMAGE).
- **데칼 건**: `VRCPickup.orientation = Gun`(`ExactGun` = Grip)이라 집으면 총구가 앞을 본다. 놓은 자리에 그대로 떠 있고(자동으로 돌아가지 않는다), 패널 RESET GUN이 시작 자리로 돌려놓는다(`ResetToHome` — 들고 있으면 먼저 놓는다, 로컬).
- **이미지 받기 고침**: (1) 이미 받은 URL을 다시 LOAD하면 받기 응답이 없어 LOADING에 멈추고 미리보기도 안 바뀌었다 → 바로 적용. (2) 실패한 URL은 캐시에 남아 다시 받지 않았다 → 자동 1회 재시도, LOAD로 다시 받기. (3) 응답이 안 오면 대기열 전체가 멈췄다 → `DownloadTimeout`(30초). (4) 칸이 다 차면 가장 앞 칸을 지워 패널이 쓰는 이미지나 대기 중인 요청이 사라졌다 → 실패 → 받아 둠 → 대기 순으로 돌려 쓰고 패널 이미지는 지운 칸에서 뺀다. (5) 패널에서 고른 이미지가 대기열 맨 앞(5초에 1장 제한 안내 표시).
- **잡는 방향**: Gun 방향 픽업의 `ExactGun`은 +X가 총구, +Z가 총의 위쪽이다(SAV 그래플링 훅 프리팹과 같다). 회전 없이 두면 총구가 위를 봐서, `Grip`을 Euler(-90, -90, 0)으로 돌렸다.

### 6-82. 비행 HUD 값 상자 위치

- 속도·고도 값 상자가 흘러가는 테이프 숫자와 겹쳐, 상자를 테이프 바깥(x ±21.6)으로, 스로틀을 x -26으로 옮겼다. 먼저 만든 프리팹은 Bake(`EnsureFlightHudLayout`)가 옮긴다.

### 6-90. 작전판 순위와 패널 정리

- **최고 획득 순위**: `ACO_PlayerProgress`가 미션 끝(`GrantReward`)에 그 미션 보상의 최고 기록을 `PlayerData` `aco_best_reward`에 저장한다. 작전판 `BestText`가 3초마다 인스턴스의 사람들 값을 읽어 높은 순으로 8명을 보여 준다. 다른 사람 값은 같은 인스턴스에서만 읽히므로 전 세계 순위가 아니다. 키는 절대 바꾸지 않는다.
- **작전판**: 프리팹 크기 0.7배(2.8 x 1.75m). 제목 칸은 줄바꿈 + 자동 글자 크기로 칸을 넘지 않는다. 조종사 집계는 8명까지. 먼저 만든 프리팹은 `EnsureBoardLayout`.
- **격납고**: 층을 판 < 항목 < 카드로 정했다 — 항목은 카드 안에 파인 어두운 칸이고 왼쪽 끝 가는 선으로 눌리는 곳을 보여 준다. 상태는 채도(보유 초록, 장착 진한 초록, 고름 금색)로만 나타내고 구매 버튼만 밝다. `ApplyHangarStyle`, 먼저 만든 프리팹은 `EnsureHangarStyle`.
- **관전 패널**: 아이콘 버튼의 글자를 아이콘 오른쪽 남은 칸 가운데에 두고 넘치면 줄인다(`SetIconGap`, 간격 18). 다른 패널의 새 버튼도 같다. 제목 아이콘도 띄웠다.

### 6-114. 데칼에 다른 사람 이미지가 보이던 문제

- **원인**: 기체 데칼은 이미지·크기·뒤집기·켜짐을 프로젝터 **머티리얼 값**으로 넣는다(Udon이 프로젝터 컴포넌트를 건드리지 않으려고). 그래서 머티리얼은 기체마다 따로여야 한다. 그런데 `ACO_Decals`가 기체 프리팹(`Pit-bool/FA-18E Main_ACO`) 안에 들어가 있어, 씬의 FA-18E 4대가 모두 같은 머티리얼 2개(`ACO_Decal_V0_0/1`)를 가리켰다. 한 기체가 이미지를 넣으면 4대 모두 그 이미지로 바뀌고, 누가 내리면 다 같이 꺼졌다(자리는 프로젝터마다 따로라 이미지만 섞인다).
- **고침**: Setup Check가 다른 기체와 데칼 머티리얼을 같이 쓰는 기체를 오류로 잡고, 고치기(`ACO_SceneBaker.SplitDecalMaterials`)가 첫 기체만 그대로 두고 나머지에 아무도 안 쓰는 `ACO_Decal_V<n>_<i>`를 씬 인스턴스 오버라이드로 준다(프로젝터 머티리얼 + `ACO_VehicleDecal.Materials`). 기체를 더 놓아도 같은 검사가 잡는다.

### 6-115. TGT 마커: 앞에 그리기, 보스 코어 자리

- **겹침 깜빡임**: 마커는 모두 머리에서 30m(`DisplayDistance`)에 같은 화면 크기로 놓여, 보스 TGT 테두리와 부위 마커가 겹치면 그리는 순서가 프레임마다 바뀌어 깜빡였다(z-fighting). 지금 페이즈 목표(빨간 TGT)는 `ObjectiveFrameNear`(0.985)만큼 가까이 놓고 크기도 같은 비율로 줄인다(화면에선 그대로). 락온 테두리(`LockedFrameNear` 0.97)·락온 마름모(0.94)는 그보다도 앞.
- **보스 코어 단계의 TGT 자리**: `ACO_Warship.MarkerAnchor`(동기화 없음 — 각 클라이언트가 단계로 정한다)가 있으면 마커를 유닛 기준점 대신 그 자리에 그린다. 공중 요새·육상전함은 코어 단계에 코어 락온 마커(`CoreMarkers[0]`), 랜스 포대는 코어 단계 내내 `Core`(덮개가 닫혀 있어도 열릴 자리를 보여 준다). 단계가 바뀌거나 다시 스폰되면 비운다. 락온 중이면 예전처럼 락온 지점이 먼저다.

### 6-131. 조종석 음성 경고 — `ACO_VoiceWarning` (로컬 전용, 씬에 하나)
- **경고 9종**(급한 정도 — 작을수록 급하다, 급한 음성이 덜 급한 음성을 끊는다):
  - PULL UP(0, 2초마다): 지금 하강 속도로 지면까지 3초 안, 또는 진행 방향 앞 지형까지 3초 안.
  - RAILGUN WARNING·LASER WARNING(1, 4·5초마다): 다른 스크립트가 상황이 이어지는 동안 `Warn(종류)` — 랜스 포대 사선 경고 중 내 기체가 사선 반경의 1.5배(240m) 안(`ACO_Railgun.UpdateWarn`), 소형 레일건이 나를 조준·고정(`ACO_MiniRailgun.UpdateLaser`), 레이저 에이스가 나를 비춤(`ACO_Borderless.UpdateLaser` — 기존 삑 경보와 함께).
  - STALL(1, 3초마다): 속도 55m/s 아래 또는 받음각이 기체 한계(SAV `MaxAngleOfAttackPitch`)의 90% 넘음.
  - DAMAGE CRITICAL(1, 한 번): 체력이 30% 아래로 떨어지는 순간(35% 위로 오르면 다시 센다).
  - ALTITUDE(2, 4초마다): 지면 위 150m 아래로 초속 2m 넘게 내려가는 중.
  - FLARES EMPTY(2): 플레어가 0이 되는 순간 한 번 + 0인데 쏘려 할 때(SAV 플레어와 같은 입력 — 키 X 또는 플레어를 고른 쪽 트리거, 누르는 순간마다) + 0인 플레어로 바꿨을 때.
  - AMMUNITION ZERO(2, 한 번): 탄이 다 떨어진 무장으로 바꿨을 때 — 기총(`GunAmmoInSeconds`)·ACO 미사일(`GetAmmo`)·특수무장 슬롯의 지금 모듈(슬롯 안 모듈 바꿈도 센다)·SAV AAM/AGM/폭탄. 탈 때 고른 무장은 세지 않는다.
  - BINGO FUEL(3, 한 번): 연료가 20% 아래로 떨어지는 순간(25% 위로 오르면 다시 센다).
- **재생**: 한 번에 한 음성. 이어지는 경고는 간격(`Repeat`)마다 다시, 끊겼다(0.6초) 다시 시작하면 바로. 한 번만 말하는 경고가 밀리면 3초 안에 자리가 나면 말한다.
- **끄기**: PULL UP·ALTITUDE·STALL은 기어 내림·지상(`Taxiing`)·안전지대(항모 갑판 등 — 안전지대가 정해져 있을 때만) 안에서, 고도 둘은 60m/s 아래에서도. 지면 판정 층 Default·Environment·Water.
- **음성**: `Tools/aco_make_voice.py` — Windows 기본 음성(Microsoft Zira, 영어 여성, 다운로드 없음)으로 "Pull up. Pull up." "Railgun warning." "Laser warning." "Altitude. Altitude." "Damage critical." "Stall. Stall." "Flares empty." "Bingo fuel." "Ammunition zero."를 읽고 무전 필터를 약하게(찌그러짐 1.0, 잡음 0.004) 입혀 앞뒤 무음을 자른다 → `Audio/Generated/ACO_Voice_*.wav`. 클립은 `Clips` 배열(순서 = `W_*`). 녹음한 음성으로 바꾸려면 같은 이름으로 덮어쓰거나 칸에 넣는다. **바뀜(2026-11-10)**: ElevenLabs Betty1(목소리 `N06kq0AB9NaDyfgAAiF9`, eleven_v3, 태그 없이 안정도 1.0)로 같은 파일 이름(wav, 24kHz)을 덮어쓴다 — `Tools/aco_elevenlabs.py`, 목록의 `warn_*` 줄(앞뒤 무음·끝 잡음을 자르고 반복 사이 0.25초로 다듬는다). 예전 Zira 음성은 aco_make_voice.py를 다시 돌리면 돌아온다.
- **설치**: Setup Check "조종석 음성 경고" [고치기](2D AudioSource + 스크립트 + 클립 9개) → Bake가 비행 HUD(기체·기어·플레어·기총·미사일·특수무장 목록)·레이더 연락·진행도와, 랜스 포대·소형 레일건·레이저 에이스의 `Voice`를 잇는다.

### 6-133. 무전 대기열 우선순위 — 페이즈 대사 먼저 (`ACO_Chatter`)
- **두 급**: 잡담 = 대사 표의 EV_KILL 이후 상황(격추·아군 격추·미사일 빗나감/속음·적 플레어·미사일 경보·피격·호위/콘보이 피격·연막·CIWS 등, `Report`). 우선 = 나머지 전부(페이즈 시작·성공·실패, 미션 완료·실패, 미션 시작·증원 웨이브, 보스 대사 표 `SayVoice`/`SayControl`, 에이스·유닛 고유 대사 `Say`).
- **차례**: 대기열에 우선 대사가 있으면 그것부터 낸다(같은 급끼리는 넣은 차례). 지금 나오는 대사는 끊지 않는다 — 잡담 한 줄이 나오는 중이면 끝난 뒤 바로 페이즈 대사.
- **가득 차면**(8줄): 가장 오래된 잡담부터 버린다. 잡담이 없을 때 새 잡담은 넣지 않고, 새 우선 대사는 가장 오래된 대사를 밀어낸다.
- 밀린 대사를 버리는 시간(잡담 `MaxQueueDelay` 6초, 페이즈 `PhaseQueueDelay` 10초)과 보스 페이즈의 `ClearQueue`는 그대로.
- **우선 대사는 버리지 않는다**: 대기열에서 밀린 대사를 버리는 시간(각 대사의 maxDelay — 보스 모듈 VoiceQueueDelay 8초 등)을 우선 대사는 최소 `HighPriorityKeep`(60초)로 늘린다. 레이저 에이스 2단계 전환처럼 긴 대사 다섯 줄(약 27초)이 한꺼번에 들어와도 차례로 다 나온다. 잡담(격추·미사일 경고 등)은 그대로 MaxQueueDelay·자기 시간이 지나면 버린다.
- **에이스 고유 대사는 잡담 급**(`ACO_Chatter.SayAce` — 레이저 에이스·형제·SHADE의 등장·기술·격추·편대원 대사): 우선 대사가 아니다 — 페이즈 대사 뒤에 나오고, `AceLineKeep`(3초)보다 밀리면 버린다(기술을 쓴 지 한참 뒤에 그 대사가 나오던 것). 에이스가 격추되면 그 에이스의 밀린 대사를 버린다(`DropQueued`) — 격추 뒤에 기술 대사가 나오지 않게. 격추 대사는 나오던 대사(페이즈 대사 포함)를 끊고 바로 나온다(`SayAceNow` — 음성·PTT를 멈추고 띄운다, 끊긴 대사는 다시 나오지 않는다). 다른 격추 대사가 나오는 중이면 끊지 않고 바로 뒤에(8초 안). 우선 대사는 페이즈 모듈 대사(시작·성공·실패·상황별 대사 표)와 미션 진행뿐.

### 6-144. 발사 무전 — 무장별 코드 (`ACO_Chatter.CallLaunch`, `ACO_DFUNC_Missile.LaunchCall`)
> 바뀜(6-158): 자막 화자를 AWACS로, Spear·Drive 음성을 담담하게.
- **쏜 사람 화면만**(네트워크 없음): 발사 입력 한 번에 한 마디 — 자막 `[내 콜사인] 코드`(콜사인은 TAC 네임 `ACO_TacName.GetLabel`, 없으면 VRChat 이름 — Bake가 무전에 TAC 네임을 잇는다), 음성은 관제기(AWACS) 목소리로 코드만(관제 채널 PTT).
- **언제**: 새로 누른 입력에서 실제로 쐈을 때만(누르고 있는 로켓·폭탄 연사, MMP 연사 다음 발은 아님). ECM은 켤 때. 같은 코드는 `LaunchCooldown`(3초) 안에 다시 내지 않는다.
- **다른 무전과 겹칠 때**: 아무것도 안 나오면 바로. 대기열에 기다리는 대사가 있으면 버린다. 다른 대사가 나오는 중(자막·음성·PTT·대사 사이 간격)이어도 버린다 — 버린 발사 무전은 나중에 나오지 않는다.
- **코드**(무장 모듈 `LaunchCall` — 드롭다운, 글자·음성은 무전의 `LaunchTexts`/`LaunchClips` 같은 번호): Fox Two(일반 미사일·QAAM·SASM·HPAA·CCAA), Fox Three(4AAM·LAAM·HVAA·ADAM), Drive! Drive!(MMP), Rifle(4AGM), Magnum(LAGM), Greyhound(SCM), Bruiser(LASM), Pickle(UGB·LGB), Rockets away(RKT·LGR·FLAK), Spear!(RGP), Music on(ECM). 예제 무장은 만들 때 넣고(`LaunchCallFor`), 이미 있는 무장은 Setup Check `launch-call-1`(정의 프리팹·기체 슬롯 모듈·일반 미사일, 이미 코드가 있으면 그대로). 복제해 만든 무장은 모듈에서 고른다(None = 무전 없음).
- **음성**: ElevenLabs AWACS(`Launch/Launch_*.mp3`, 목록 `launch_*`) — 무전 칸은 Setup Check `launch-voice-1`이 빈 칸만 채운다.

### 6-149. 데칼 건 모델 — 스프레이건 + 도료 안개
- 모델: `Tools/aco_decal_gun_model.py`(Blender) → `Models/DecalGun/ACO_DecalGun.fbx` + 텍스처 512(`ACO_DecalGun_Albedo.png`), 약 1천 삼각형. 예전엔 초록 상자(5×9×24cm)였다.
  - 에어 도장용 스프레이건(길이 약 25cm): 팔각 몸통(금속 은색), 앞 노즐·공기캡(초록 띠)·뿔 둘·노즐 끝, 뒤 조절 손잡이 둘(널링 — 뒤에서 볼 때 몸통 팔각 윤곽 안), 몸통 앞 이음 고리, 위 걸이 고리, 공기 밸브 핀, 권총 손잡이(뒤로 15도 — 윗부분은 몸통과 같은 금속으로 윗면을 수평하게 몸통 안에 묻고, 그 아래 검정 고무 덮개. 기울어진 단면이 몸통 밑으로 삐져나오지 않게) + 끝 금속 마감 + 아래 공기 호스 연결구(황동 육각 너트·꼭지),
    두 손가락 방아쇠(크롬), 위 도료 컵(흰 플라스틱, 양옆 초록 라벨 "ACO DECAL" — 글자는 텍스처에 칠함)·뚜껑(옆 홈)·숨구멍 꼭지.
  - 메시는 FBX 자식 변환을 구워 `Generated/ACO_DecalGun_Mesh.asset`(노즐 +Z), 머티리얼 `ACO_DecalGun_Model`(Standard — 격납고 빛을 받는다). 충돌 상자 = 메시 크기.
  - Grip(ExactGun)은 손잡이 가운데, Muzzle은 노즐 끝(조준선·찍기 레이가 여기서). 놓인 높이는 예전 상자 밑면에 손잡이 끝을 맞췄다.
- 도료 안개(`ACO_DecalGun.Mist`): 방아쇠를 누를 때마다(샘플에 안 맞아도) 노즐 앞 6도 원뿔로 10개, 3~4m/s로 나가 금방 느려지고 0.3~0.45초 동안 3cm → 약 10cm로 커지며 옅어진다(옅은 흰 회색, 고른 데칼 색과 상관없음).
  기본 파티클 텍스처 대신 직접 만든 부드러운 점(`ACO_SprayMist.png`, ACO/FxParticle 알파). 월드 공간·로컬. 분사 소리도 방아쇠마다(예전엔 찍혔을 때만). 데칼은 예전처럼 샘플에 맞았을 때만 찍힌다.
- 설치: 프리팹 판 `ACO_DecalStudio` 2(생성기로 다시 만든다) → Bake.

### 6-151. 격납고 새 배치 — 머리줄 하나 · 상세 칸 · JOIN · 문구 새로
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

### 6-153. URL 영구 저장소 — Player Object (데칼 이미지 URL 저장)
- PlayerData는 VRCUrl을 못 담고 스크립트는 문자열로 URL을 만들 수 없다. 대신 **Player Object**(`VRCPlayerObject` — 플레이어마다 VRChat이 템플릿을 복제) + `VRCEnablePersistence`(그 오브젝트의 동기화 변수를 영구 저장)에 `[UdonSynced] VRCUrl[]`을 둔다(`ACO_UrlStore`, 수동 동기화, 오너 = 그 플레이어).
- **칸은 처음부터 16칸 고정**(나중에 동기화 필드를 더하면 저장 데이터가 깨진다는 제보). 칸 번호 = 저장 ID(바꾸거나 다른 용도로 다시 쓰지 않는다): 0~3 데칼 이미지(지금 0·1), 4~15 비워 둠(개인 BGM·선원실 TV 등 나중 용도). 빈 칸은 `VRCUrl.Empty`(null이면 ClientSim 오류 제보).
- 흐름: LOAD → 스튜디오가 이미지를 받고 저장소 칸에 넣어 동기화(복원 뒤에만 — 그 전엔 화면에만). 다음 접속: 저장소 `OnPlayerRestored` → 스튜디오 `OnUrlStoreRestored`가 저장된 URL을 다시 받는다("SAVED IMAGES RESTORED") → 조종석에 앉으면 예전처럼 기체가 URL·자리를 보낸다. 이번 접속에 이미 넣은 칸은 덮지 않는다. CLEAR는 데칼만 끄고 URL은 남긴다. 받기 실패면 예전처럼 이유 표시(저장 값은 새로 LOAD하면 바뀐다).
- 설치: Setup Check "씬 부품" URL 저장소 [고치기](`CreateUrlStore` — 씬에 템플릿 하나) → Bake(저장소 → 스튜디오). 에디터(ClientSim)에선 저장이 흉내라 실제 확인은 업로드 뒤 다시 접속해서.
- 용량: 플레이어당 Player Object 100KB 한도 중 URL 16칸은 아주 작다. PlayerData가 이미 모두에게 보내 주는 값(콜사인·헐넘버·킬마크·최고 보상 등)은 옮기지 않는다 — Player Object만의 쓸모는 VRCUrl 저장.

### 6-158. 발사 무전 자막 — 화자 AWACS · Spear/Drive 음성 담담하게
- 자막: `[AWACS] 내 콜사인, 코드`(예: `[AWACS] VIPER, Fox two.`) — 말하는 쪽이 관제기라서. 틀은 `ACO_Chatter.LaunchFormat`("{name}, {call}" — 언어 전환 때 틀만 바꾼다), 화자 이름·색은 SpeakerNames/Colors 0번(AWACS). 코드 글자(LaunchTexts)는 그대로 — Spear!·Drive! Drive!의 느낌표 유지.
- 음성: Spear·Drive만 감정이 많이 들어가 있어 다른 코드처럼 `[crisp, calm]`으로 다시 만들었다("Spear." · "Drive, drive.").

### 6-160. 튜토리얼 — 책장 위 표식 + 눈앞 팝업 (`ACO_TutorialPopup`, 프리팹 `ACO_Tutorial`)
> 바뀜(6-164): 책장 표식 · 눈앞 팝업을 없애고 브리핑 판으로 옮겼다 — 판 머리줄 버튼 + 홀로그램 화살표 + 판을 덮는 팝업, 마지막 페이지엔 다음 버튼이 없다(다음 = 닫기 아님).
- **왜**: 콘솔 배너가 "다음 할 일"은 알려 주지만, 처음 온 사람은 이 월드가 무엇인지, 무장 패널(오른쪽 벽 — 스폰 자리에서 시야 밖)이 어디인지, ACO 조작(SAV 기본 안내와 다른 키)을 모른다.
- **표식**: 브리핑실 책장 위 30cm에 "튜토리얼" 글자 + 아래 쉐브론 둘(월드 Canvas, 누를 수 없음). 내가 10m(`ActiveRange`) 안에 있을 때만 움직인다 — 글자판은 좌우로만 돌아 나를 향하고 쉐브론은 위아래로 흔들린다. 아직 열지 않았으면 밝게 깜빡이고(PlayerData 새 고정 키 `aco_tutorial_seen` — 처음 연 순간 저장), 연 뒤로는 은은한 밝기.
- **열기**: 루트의 트리거 상자(책장 앞면 + 표식, 몸에 부딪히지 않음)를 Interact("Tutorial"). 팝업(0.96 x 0.6m)은 머리에서 수평 앞으로 1.1m, 눈높이에 나타나 나를 향하고 그 자리에 고정된다. 앞에 벽·가구가 있으면 그 15cm 앞(최소 0.5m) — 선을 쏘기 전에 열린 팝업을 꺼서 자기 UI 콜라이더에 걸리지 않게. 열린 채 다시 누르면 눈앞으로 옮긴다(페이지 유지).
- **페이지 5장**(바뀜(6-200): 7장 — 5 기체 꾸미기 · 6 자유 비행을 넣고 함내 지도는 7): 1 개요(표지 사진 + 카드 4장 — 바뀜(6-163): 표지 전체 배경 + 아래 카드 한 줄: 매번 새로운 전장 · 다양한 적과 작전 · 캠페인과 난이도(연속 임무 수 — 길수록 플레이 시간이 늘고 강한 적이 나올 확률이 오른다) · 크레딧과 성장 — 개수는 쓰지 않는다, 업데이트로 늘어나므로. 보너스 작전은 말하지 않는다), 2 출격 방법(JOIN → 무장 → READY → 함께 출격 + 콘솔 맨 위에 할 일이 나온다 + 격추되면 LAUNCH로 재출격), 3 비행 중(데스크톱 | VR — 내리기: 데스크톱 Enter 두 번, VR 점프 한 번 = 좌석 높이 맞추기(6-21) · 두 번 = 내리기 + 미사일 슬롯 장전 · 지원 호출(격납고에서 고른 지원 — 위치가 필요한 지원만 바라본 곳 지정, 이름을 들지 않는다) · 캐터펄트(유도요원 신호로 캐터펄트에 올라 고정 → 사출장교 신호에 애프터버너 → 점검 뒤 사출, 갑판 요원을 끄면 풀스로틀 2초) · 착함 불필요 — SAV 기본 안내와 다른 ACO 키 기준: 3 특수무장, 4 지원 호출), 4 크레딧과 강화(격추 페널티는 "보상이 줄어든다"만), 5 함내 지도(가운데 위에서 본 도면 `tut_plan.png`, 위아래에 방 사진 6장 — 도면의 그 자리(지금 위치 = 흰 점·흰 테두리)에서 사진까지 선으로 잇는다. 위 줄 = 복도·격납고 문·갑판 문(갑판은 "관전"만 — 갑판에 간다고 탈 수 있지 않다), 아래 줄 = 브리핑실·CIC·선원실 — 선이 엇갈리지 않게 같은 순서. 오른쪽에 "격납고와 비행갑판은 복도 끝 문을 눌러(Interact) 이동" 안내 — 문은 지나가는 것이 아니라 눌러야 순간이동한다. 자리는 생성 코드의 월드 좌표).
  - 처음 열면 1페이지, 같은 접속 중 다시 열면 마지막 페이지. 마지막 페이지의 `>` = 닫기. 닫힘: X · 마지막 `>` · 팝업에서 3m 넘게 멀어짐(걷기·출격·귀환).
- **글자**: 생성 코드(`ACO_HUDBuilder.Tutorial.cs`)의 표 `TutorialTexts` 한 곳에 키별로(`tut.p1.title` 등, 글자 오브젝트 이름 = 키). 언어 전환 때 이 표만 언어별로 늘린다.
- **폰트**(범용 패널 폰트 — 앞으로 한글을 쓰는 패널도 같이 쓴다): Pretendard(SIL OFL 1.1, `Fonts/Pretendard-OFL.txt` — GitHub orioncactus/pretendard v1.3.9의 `Pretendard-Medium.ttf`·`PretendardJP-Medium.ttf`). **동적 TMP 폰트** `Fonts/ACO_Pretendard SDF.asset`(1024 아틀라스, 여러 장 허용) + 일본어 보조 `ACO_PretendardJP SDF.asset`(Fallback) — 어떤 글자든 쓸 때 그린다(언어 전환 대비). 빌드에 TTF 두 개(약 8MB, 압축 전)가 들어가고, 에디터에서 채운 글자는 빌드 때 지운다(`m_ClearDynamicDataOnBuild`). Setup Check [고치기] = `EnsureTutorialFonts`. 폰트가 없으면 기본 폰트로 만들고 경고한다(한글이 네모). 기존 패널(LiberationSans)은 그대로 — 전환은 따로.
- **사진**: `Textures/Tutorial/` — 방 사진 6장 `tut_{briefing,cic,corridor,berth,hangar,deck}.png`(512), `tut_plan.png`(함내 도면: 천장 보·배관 아래(y −247.9)에서 아래로 찍은 직교 촬영, 가로 22m × 세로 11m, 2048 x 1024)와 `tut_cover.png`(표지). Setup Check [고치기]가 찍는다(범위·경로는 생성 코드 값 — 함내 배치를 옮기면 고친다). 표지는 있으면 그대로 둔다(전투 장면 스크린샷으로 바꿔 넣고 프리팹을 다시 만든다).
- **설치**: Setup Check — 사진 찍기, 튜토리얼 놓기(내부 가구 콜라이더 `Int_Bookcase` 자리, 루트 = 책장 바닥 가운데 · +Z = 앞면). 프리팹 판 번호 `ACO_Tutorial` 1. Bake 연결 없음(동기화 없음, 혼자 돈다).
- **같이 바꾼 것**: 콘솔 안내 `NEXT: PICK YOUR LOADOUT ON THE HANGAR PANEL (RIGHT WALL), THEN PRESS READY`(진짜 격납고로 찾아가지 않게). 데스크톱 캐노피 키(Z) 끊기 — 캐노피는 기체 자동화(6-27)가 여닫는다(Setup Check `canopy-key-off-1`, 기체 프리팹 SAV_KeyboardControls).

> 바뀜(6-160): 설정 패널(`ACO_HudSettings`) 제목을 HUD SETTINGS → SETTINGS(판 번호 4) — HUD 말고도 갑판 요원 등 설정이 있어 튜토리얼과 같이 "설정"으로 부른다.

### 6-162. 격납고 패널 → 로드아웃 패널 (화면 이름만)
- 왜: "격납고"가 무장·강화 패널(브리핑실 오른쪽 벽 사본 포함)과 데칼·콜사인이 있는 진짜 격납고 방을 함께 가리켜, 처음 온 사람이 "격납고에서 무장을 고르라"를 듣고 방으로 찾아갔다.
- 바꾼 것(보이는 글자만): 패널 제목 HANGAR → **LOADOUT**(`ACO_Hangar` 판 번호 7 — 브리핑실 사본과 격납고 방 패널이 함께), 콘솔 안내 `...ON THE LOADOUT PANEL (RIGHT WALL)...`, 지원 칸 HUD `NONE - PICK IN LOADOUT`, 튜토리얼 "로드아웃 패널"(2·3·4페이지). 방 이름 "격납고"(5페이지 사진, 복도 문 TO HANGAR)는 그대로.
- 그대로 둔 것: 코드·프리팹·오브젝트 이름(`ACO_Hangar`, `ACO_HangarButton` 등), 저장 키, 설계 문서의 기존 "격납고 패널" 표현(같은 것을 가리킨다).

### 6-163. 튜토리얼 표지 — 영화풍 편대 사진, 1페이지 전체 배경
- **표지 사진** `Textures/Tutorial/tut_cover.png`: F/A-18 4기가 해안 육각 지형(도시 3블록 · 육상전함) 위로 상승하는 장면. 흐린 낮, 망원(화각 22°), 기체 위에서 내려다보는 각도, 살짝 왼쪽 롤, 기어 업, SAV 애프터버너 · 날개 끝 트레일. 배경만 흐리게(피사계 심도) + 청록 그림자 · 주황 밝은 곳 + 비네팅 · 그레인, 기체는 원래 밝기. 튜토리얼에는 타이틀 없는 판을 쓴다(이름 줄이 페이지에 따로 있다).
- **만든 방법**(다시 뽑을 때): Unity에서 임시 오브젝트로 장면을 세워(씬에 남기지 않음) 기체 없는 배경 + 기체·이펙트만(검은/흰 배경 두 번 찍어 알파 계산)으로 나눠 찍고, HTML(`Promo/source/poster3.html`)로 합성한다. 원본 층과 최종 이미지는 프로젝트 루트 `Promo/`(git 밖): `ACO_Thumbnail_1200x900.png`(VRChat 업로드 썸네일 — 템플릿의 인게임·확대 범위 안에 타이틀), `ACO_Cover_1920x1080.png`(타이틀 포함), `ACO_Cover_NoTitle_1920x1080.png`(= tut_cover).
- **1페이지 배치**(`ACO_Tutorial` 판 번호 2): 사진을 팝업 전체(1600 x 1000)에 깔고 가운데 기준으로 자른다 — UV는 사진 원본 비율로 계산(텍스처가 2의 거듭제곱으로 늘어나도 맞게, 표지가 없어 항모 사진을 찍은 경우도 같다). 위 330 · 아래 520을 어두운 띠로 덮고, 위 = 페이지 제목 · 이름(54) · 한 줄 소개(31), 아래 = 반투명 카드(불투명도 0.78, 위쪽 초록 선) 4장 한 줄(356 x 250, 제목 34 · 본문 26). 2 x 2로 두면 기체 대부분을 가려서 한 줄로 바꿨다. 카드는 기체 꼬리 · 애프터버너 일부를 덮는다(받아들임).
- 표지 텍스처는 그대로 최대 1024.

### 6-164. 튜토리얼을 브리핑 판으로 — 머리줄 버튼 · 홀로그램 화살표 · 판을 덮는 팝업
- 왜: 책장은 왼쪽 옆벽 앞 구석이라 스폰에서 정면(앞벽)을 보면 화면 끝에 걸리고, 떠 있는 글자 표식은 보기 좋지 않았다. 팝업이 일부만 가리는 것도 어색했다.
- **자리**: 프리팹 루트 = 작전 콘솔(`ACO_MissionConsole`) 캔버스 가운데, +Z = 방 쪽. Setup Check가 놓고, 예전 책장 자리 인스턴스는 "판 자리로 옮기기"로 옮긴다. 책장 클릭 · 열기 콜라이더는 없앴다(책장은 소품).
- **버튼**: 판 머리줄 오른쪽 빈칸(콘솔 캔버스 좌표 (840, 600), 520 x 130)에 "?  튜토리얼" — 판 앞 1.2cm에 따로 놓은 캔버스(VRC UI Shape) → `Open`. PC는 화면 가운데 커서, VR은 레이저. 콘솔 판 배치를 바꾸면 생성 코드의 TutButtonPos · TutButtonSize를 함께 고친다.
- **홀로그램 화살표**(`Marker`): 버튼 바로 위, 판 앞 0.18m에서 아래를 가리키는 3D 화살표(길이 0.42m — 천장 3.2m에 닿지 않게) + 화살 머리 위 링 2개. 가산(Legacy Particles/Additive) 녹색 두 겹(`Generated/ACO_TutHoloFill · ACO_TutHoloGlow`, 메시 `ACO_TutArrow · ACO_TutRing`). 세로축으로 돌고(45°/s) 위아래로 흔들리며 링 크기가 맥박친다. **한 번도 열지 않은 사람에게만** 보인다(PlayerData `aco_tutorial_seen`) — 열면 끄고 다시 켜지 않는다. 팝업이 열려 있는 동안도 끈다.
- **팝업**: 판 앞 4cm에 판과 같은 크기(1600 x 1000 캔버스 x 2.94/1600 = 2.94 x 1.84m, 비율이 같아 꼭 맞게 덮는다). 움직이지 않는다. 판은 뒤에서 계속 갱신되고 닫으면 최신 상태가 보인다. 팝업은 연 사람 화면에만.
- **페이지**: 마지막 페이지에서 다음 버튼을 숨긴다(다음 = 닫기를 없앰 — 두 번 눌러 실수로 닫히지 않게). 닫기는 X 또는 팝업에서 7m 넘게 멀어질 때(브리핑실 뒷자리에서도 열려 있게 방 깊이보다 크게).
- 표지 텍스처 최대 크기 2048(판 크기 전체에 깔려서).

### 6-165. 튜토리얼 한국어 · 영어 · 일본어
- **글자 표**: `ACO_HUDBuilder.Tutorial.cs`의 TutorialTexts — 키 하나에 한국어 · 영어 · 일본어 세 칸. 글자 오브젝트 이름 = 키. 생성기가 프리팹 안의 키 이름 글자(판 버튼 포함)를 모아 `ACO_TutorialPopup.LocTexts`와 언어별 문장 배열(LocKo · LocEn · LocJa)에 넣고, 실행 중엔 문장만 바꿔 끼운다(문자열 이어 붙이기 없음). 게임 용어(JOIN · READY · LAUNCH · LOADOUT 패널 · SETTINGS)는 패널 글자 그대로.
- **언어 정하기**: 처음엔 VRChat 클라이언트 언어(`VRCPlayerApi.GetCurrentLanguage` — ko → 한국어, ja → 일본어, 그 밖 → 영어), 게임 중 바꾸면 따라간다(`OnLanguageChanged`). 팝업 아래 띠 X 옆 버튼(한 · EN · 日 — 각 언어로 적어 바꾸지 않는다)으로 고르면 PlayerData `aco_tutorial_lang`(고정 ID, 0 한국어 · 1 영어 · 2 일본어)에 남고 그 뒤로는 VRChat 언어를 따르지 않는다. 열린 채 바꾸면 보던 페이지에서 글자만 바뀐다. 동기화 없음(각자 화면).
- **넘침**: 튜토리얼 글자는 모두 TMP 자동 크기(지정 크기 ~ 75%) — 영어가 길어도 칸 안에 맞춘다.
- **글꼴**: Pretendard(한글 · 영문) + Pretendard JP 보조(가나 · 한자) 동적 폰트.
- 같이 바꾼 것: 5페이지 격납고 이름 "데칼, 콜사인" → "커스터마이징"(Customization / カスタマイズ).
- 언어를 늘리려면: 표에 칸 추가 → 스크립트 언어 번호 · 배열 · 버튼 추가.

### 6-166. 패널 번역 — 번역 장치 · 문장 표 · 설정 LANGUAGE (1단계)
- **번역 장치** `ACO_Localization`(씬에 하나, 동기화 없음 — 각자 자기 언어): 문장 표(Keys · Ko · En · Ja)는 Setup Check가 `Localization/ACO_Strings.tsv`에서 넣는다. Bake는 연결만 — 이름이 표의 키인 TMP 글자(Labels/LabelKeys)와, `Loc` 필드가 있는 스크립트(Listeners, Loc = 장치)를 모은다. 언어가 바뀌면 라벨을 한꺼번에 바꾸고 듣는 스크립트의 `LocalizationChanged`를 부른다.
- **문장 표** `Localization/ACO_Strings.tsv`: 줄마다 `키 \t 한국어 \t 영어 \t 일본어`(UTF-8, 첫 줄 머리, `#` 주석, 칸 안 줄바꿈은 `\n`). 스프레드시트로 고쳐도 된다. 키 규칙 = `패널.분류.이름`(설정 `set.*`). 한 번 쓴 키는 이름을 바꾸지 않는다(라벨 오브젝트 이름 = 키). 그 언어 칸이 비면 영어, 표에 없으면 키 그대로.
- **스크립트 문장**: `Loc.Get(키)`, 값이 들어가면 `Get1/Get2/Get3(키, 값…)` — 문장 안 `{0} {1} {2}`를 바꾼다(이어 붙이지 않는다 — 언어마다 어순이 다르다). 장치가 없으면 영어 그대로(`T(키, 영어)`).
- **생성기**: 라벨 이름 = 키, 기본 글자 = `ACO_LocalizationSetup.English(키)`(표의 영어), 칸을 넘으면 70%까지 자동 축소(`LocFit`).
- **언어 설정**: 설정 패널 LANGUAGE 항목(`ITEM_LANGUAGE` 35, 저장 ID `language` — 값 0 AUTO · 1 한국어 · 2 영어 · 3 일본어). AUTO = VRChat 클라이언트 언어(ko → 한국어, ja → 일본어, 그 밖 → 영어)를 따르고 게임 중 바뀌면 따라간다(`OnLanguageChanged`). 언어 이름은 그 언어로 적는다(한국어 · ENGLISH · 日本語 — 지금 글자를 못 읽어도 찾게), 카드 제목도 `LANGUAGE · 언어 · 言語`.
- **튜토리얼**(6-165): 팝업의 한 · EN · 日 버튼을 없애고 장치를 따른다(튜토리얼 문장은 그대로 튜토리얼 생성기 표). 저장 키 `aco_tutorial_lang`은 올린 적이 없어 버린다(다시 쓰지 않는다).
- **글꼴**: 패널 글꼴 LiberationSans SDF의 보조 글꼴에 Pretendard(한글, 그 뒤 Pretendard JP 보조)를 붙인다(Setup Check) — 영어 모양은 그대로, 한글 · 가나 · 한자만 Pretendard.
- **동기화 규칙**: 네트워크로는 문장이 아니라 상태 번호를 보내고 받는 쪽이 자기 언어로 만든다(1단계에서 점검).
- **로드아웃 패널**(ACO_Hangar 판 8): 키 `load.*`(무장 목록 · 지원 줄), `shop.*`(상점 탭 설명 · 상세 칸 · 구매 버튼 · 안내), `prog.*`(진행도 이름 — 강화 `prog.up.<저장 ID>` · 설명 `prog.updesc.<저장 ID>`, 장비 `prog.eq/eqfx/eqdesc.<저장 ID>`, 지원 호출권 `prog.call/callfx/calldesc/callnote.<저장 ID>`, 분류 `prog.cat.*`, 보상 요약 `prog.reward.*`), 무장 설명 `wpn.<무장 ID>`(첫 줄 = 부제), 공통 `common.*`. 진행도(ACO_PlayerProgress)의 이름 함수가 지금 언어로 돌려주므로 상점 · 로드아웃 · 미션 기록이 같이 바뀐다. 표에 없는 키는 스크립트 · 인스펙터의 영어 그대로(새 무장은 `wpn.` 줄을 더하기 전까지 영어 설명).
  안내 한 줄은 언어가 바뀌면 상점은 처음 안내(`shop.hint`)로 되돌리고, 로드아웃은 키로 들고 있어 새 언어로 다시 쓴다. 상세 칸 문장 틀(DetailLevel 등 인스펙터 칸)은 없애고 표로 옮겼다. 한국어 · 일본어 문장의 "SUPPORT"는 화면 이름에 맞춰 지원/支援으로 쓴다. 강화를 산 뒤 안내는 분류 이름 없이 `강화 이름 LV n - 다음 출격부터 적용`.
- **브리핑 작전 콘솔 · 출격 명단**(ACO_GameFlow, ACO_MissionConsole 판 2): 키 `flow.*` — 거절 안내 `flow.msg.*`, 버튼 `flow.btn.*`(참가 · 준비 · 출격 · 관전 · 나가기 · 새 지형 · 자유 비행), 명단 `flow.roster.*` · 상태 `flow.state.*`, 상태 배너 `flow.ban.*`, 작전 카드 `flow.card.*` · 카드 제목 `flow.title.*`, 명단 칸 `flow.slot.*`, 출격 카운트다운 판 `flow.cd.*`, 자동 시작 HUD 안내. 지형 이름 `flow.terrain.<프리셋 번호>`, 난이도 `flow.level.<페이즈 수 - 1>`, 날씨 `flow.wx.<WX_*>`(표에 없으면 인스펙터 이름 — 지형 프리셋을 더하면 표에도 한 줄).
  동기화 점검: 게임 진행이 보내는 값은 숫자 · 참거짓뿐(명단 playerId, 준비 비트, 시각, 씨앗)이라 고칠 것이 없었다. 문장은 각자 자기 언어로 만든다. 거절 안내는 키 + 값으로 들고 있다가 그릴 때 만든다(언어를 바꾸면 0.5초 안에 다시 쓴다). 플레이어 이름 · 기체 이름은 번역하지 않는다. 디버그 패널이 받는 거절 문장은 영어 그대로.
  상태 배너는 오른쪽 튜토리얼 버튼 밑으로 글자가 들어가지 않게 오른쪽을 비우고(넘치면 70%까지 줄임), 영어 "다음: 로드아웃 고르기" 문장을 줄였다.
- **2단계 패널**: 키 `log.*`(작전판 머리글 · 기록 표 · 조종사 표 · 내 미션 · 하이스코어), `bgm.*`, `tac.*`(콜사인 · 헐넘버), `decal.*`(버튼 · 칸 · 안내), `spec.*`(전원 · 대상 · 촬영 이름 9개 · 상태), `credits.title`. 판 번호: 작전판 6, 하이스코어판 2(새 판 항목), BGM 3, TAC 네임 2, 데칼 3→4, 관전 3, 크레딧 2.
  - 3D 판(작전판 · 하이스코어판 — Canvas 없는 TextMeshPro): 번역 장치에 `Labels3D/Label3DKeys`를 더해 Bake가 이름이 키인 3D 글자도 모은다.
  - 작전판 기록 줄은 번역할 말을 `[[키|값]]`으로 넣어 두고 그릴 때 바꾼다 — 언어를 바꾸면 이미 쌓인 줄(페이즈 완료/실패, 아군 유닛, 알 수 없음)도 바뀐다. 플레이어 이름의 `[[ ]]`는 끊어 둔다. 무장 약어(GUN · AAM · AGM · BOMB), 유닛 표지(FTR · TGT · 기종), 격자 좌표는 그대로.
  - 머리글 칸 높이 9.4 → 8.6(기록 표 첫 줄을 덮지 않게 — 길면 칸 안에서 줄어든다).
  - 데칼 · TAC 안내 한 줄은 키 + 값으로 들고 있다가 다시 쓴다(데칼). TAC은 언어를 바꾸면 안내를 지운다. BGM 패널은 마지막 음량 · 곡 상태로 다시 쓴다.
  - 번역 안 함: 곡 이름, 콜사인 · 헐넘버 값, 크레딧 본문(출처 표기), 입력 칸 안내 글자(옛 UI Text — ENTER CALLSIGN 등), 데칼 건 잡기 안내(VRC Pickup 글자), 해상도 이름(HD / FHD).
  - 페이즈 이름 · 실패 이유(작전판 머리글 · 기록 줄)는 페이즈 모듈 18개가 내는 글자로 비행 중 배너와 같이 쓰므로 3단계에서 한다.
- **범위**: 1단계 = 장치 · 설정 LANGUAGE · 튜토리얼 · 설정 패널 · 로드아웃 패널 · 브리핑 작전 콘솔(모두 완료). 2단계 = 작전판 · 하이스코어 · BGM · TAC 네임/헐넘버 · 데칼 스튜디오 · 관전 패널 · 크레딧 제목(완료). 2단계 = 작전판 · 하이스코어 · 크레딧 · BGM · TAC 이름 · 데칼 · 관전. 3단계 = 비행 중 화면(점수 HUD · 지원 다이얼 · 무전 자막 · 경고 — 계기 글자는 그때 정한다). 번역 안 함: 디버그 패널, 무장 · 유닛 이름, 콜사인, 작전 지역 이름, 게임 제목.

### 6-172. 로드아웃 패널 특수무장 순서 통일 · 데칼 건 홀로그램 화살표
- **특수무장 순서**: 격납고(`ACO_Hangar`)와 브리핑실(`ACO_Hangar_Briefing`) 로드아웃 패널의 특수무장 목록 순서가 달랐다 — 카탈로그 동기화(`ACO_SpecialWeaponCatalog.AddToLoadout`)가 패널마다 없는 ID를 끝에 따로 붙였기 때문.
  - 이제 동기화가 모든 패널 목록(ID · 이름 · 설명 · 가격 · 아이콘 · 분류)을 정의 순서(`SortOrder`)로 정렬한다(정의에 없는 ID는 끝에 원래 순서로).
  - 정의 순서는 격납고 패널 기준: 4AAM 10, UGB 20, RKT 30, 4AGM 40, LAGM 50, LAAM 60, SASM 70, QAAM 80, HVAA 90, HPAA 100, LGB 110, LGR 120, LASM 130, FLAK 140, CCAA 150, ADAM 160, SCM 170, ECM 180, MMP 190, RGP 200(정의 프리팹 · 예시 코드 둘 다).
  - 해금 · 선택은 ID로 저장하므로 기록은 그대로. 기체 다이얼의 기존 모듈 순서는 바뀌지 않는다(새 모듈만 이 순서로 붙는다).
  - 무장 미리보기 모형(`PreviewVisuals`)은 격납고 패널에만 있다(브리핑실엔 모형이 없음 — 그대로).
- **데칼 건 화살표**: 내가 들고 있지 않을 때 건 위 0.22m에 튜토리얼과 같은 녹색 홀로그램 화살표(길이 0.16m, 가산 두 겹 + 링 두 개)가 아래를 가리키며 돌고 흔들리고 링이 맥박친다(`ACO_DecalGun.Marker`).
  - 화살표는 건의 자식이 아니라 스튜디오 루트 아래 — 건이 어디 어떻게 놓여도 월드 위쪽으로 곧게 선다. 8m 안에 있을 때만 움직인다.
  - 집으면 사라지고 놓으면 다시. 로컬(동기화 없음). `ACO_PrefabVersions` 데칼 스튜디오 5.

### 6-173. 브리핑 명단 카드에 각자의 특수무장 · 서포트
- 화면: 작전 콘솔 명단 칸을 4개(기체 수)로 줄이고 크게(590×395, 2열 × 2줄, 글자 최대 66). 카드 = 기체 · 조종사 · 상태 + 두 줄 `특수무장  LAAM` / `지원  급유 드론 x2`(없으면 없음, 아직 못 받았으면 ...). 번역 키 `flow.slot.special` · `flow.slot.support`(템플릿).
- 동기화(`ACO_GameFlow`): 고른 특수무장 · 서포트는 각자 저장 데이터에만 있다 — 명단에 든 사람은 0.5초마다 자기 값(칸, 특수무장 목록 번호, 서포트 번호, 남은 수)을 보고 바뀌었으면 `NetLoadout`으로 모두에게 알린다.
  - 받는 화면은 칸별로 둔다(동기화 변수 아님, 보낸 사람 playerId로 확인 — 칸이 바뀌면 옛 칸은 지운다). 새 사람이 들어오면 명단의 각자가 0.5~2.5초 뒤 다시 보낸다(`OnPlayerJoined`).
  - 무장 이름은 로드아웃 목록 번호 → `ACO_GameFlow.Loadout`(Bake — 격납고 패널, 두 패널 순서는 같다 6-172)의 표시 이름. 서포트 이름은 진행도 `GetCallName`(번역).
- `ACO_PrefabVersions` 작전 콘솔 3.

### 6-174. 지원 호출(서포트) 전용 아이콘
- 예전엔 일반 아이콘을 빌려 썼다(벙커버스터 = 폭탄 탭, 급유 드론 = 연료, 가디언 드론 = 체력). 전용 아이콘 셋을 `Tools/aco_icons.py`(같은 선 스타일)로 만들었다: `sup_strike`(떨어지는 폭탄 + 땅에 묻힌 벙커 + 충격선), `sup_tanker`(급유 드론 + 점선 급유 호스 + 작은 사다리꼴 드로그), `sup_guardian`(방패 안의 드론 + 방패 모서리에 막힌 미사일과 불꽃).
- 드론은 인게임 모델을 위에서 본 모양: 급유 드론 = 뾰족한 기수 + 넓은 삼각 날개(`TANKER_HALF`, 테두리), 가디언 드론 = 긴 동체 + 가운데 후퇴익 + 꼬리 작은 핀(`GUARD_HALF`, 채움). 급유 드론의 드로그는 작은 사다리꼴. `ACO_HUDBuilder.SupportCallIcons()`(CALL_* 순서)가 쓰고, Bake가 상점 `CallIcons` · 로드아웃 `SupportIcons`에 넣는다.

### 6-175. 무전 자막 번역 (본문만)
- 무전 자막의 **본문만** 한국어 · 일본어로 바꾼다. 음성(영어), 화자 표시(`[AWACS]` · `[MISTER.S]` · 콜사인), 계기 · HUD · 페이즈 이름 · 배너는 그대로. 동기화 없음(각자 자기 언어, 6-166과 같음).
- 번역 표: `Localization/ACO_Strings.tsv`의 `radio.출처.번호` 줄(253줄 — 공통 무전표, 미션 시작 · 성공 · 실패, 보스 페이즈 대사표 7개, 에이스 5명, 지원 호출, TEL). 키는 이름표일 뿐이고 **영어 칸 = 인스펙터 영어 대사 그대로**로 찾는다(`ACO_Localization.Radio(영어)` — radio.* 줄의 영어 칸으로 사전을 만든다). 표에 없거나 그 언어 칸이 비면 영어 그대로.
- 번역 시점: 평문 대사는 `ACO_Chatter.Show`(띄우는 순간 — 줄에 밀려 있는 동안 언어를 바꿔도 따라간다). 이름 · 숫자가 들어가는 줄은 치환 **전에** 문장 틀을 번역(`Chatter.Tr`): `{name}`(무전표 `Report`), `{left}`(`ACO_PhaseBoss.SayTable`), `{k}` · `{n}`(셰이드). 이미 번역된 글자는 표에 없어 다시 바뀌지 않는다.
- 번역하지 않는 것: 발사 무전 코드(`LaunchTexts` — Fox two · Rifle · Magnum …)와 셰이드 응답(`LineReply` "Two.") — 콜사인 같은 짧은 코드. 문장 안의 브레비티 코드는 음역(스플래시 원 / スプラッシュワン).
- 표시 시간은 영어 기준: 띄울 때 번역한 줄은 영어 원문 길이로, 이미 번역돼 온 줄(한글 · 가나 · 한자가 있는 줄)은 글자 수 × 2로 센다 — 언어마다 자막이 떠 있는 시간이 같다.
- 톤: 관제 = 짧은 명령조, MR. S = 노년 몰락귀족(하게체 / ~たまえ), 루나 = 나른한 반말, 트윈즈 = 형(헤즈) 냉정 · 동생(테일즈) 까불이, 셰이드 = 건조, 보더리스 = 담담한 신념가, 적 함선 승무원 = 다급한 보고조.
- Setup Check(정보): 대사 칸(무전기 · 페이즈 모듈 · 에이스 · 지원 호출의 `Line*` · `*Text(s)` · `Awacs*`) 중 표에 없는 줄 수 — 새 대사를 넣었거나 인스펙터에서 영어를 고친 줄. [고치기] = 콘솔에 목록(표에 줄을 더하는 건 사람이).
- 연결: `ACO_Chatter.Loc`(Bake — Loc 필드가 있으면 번역 장치 연결 · 듣는 쪽 등록).

### 6-180. 로드아웃 패널 지원 구획 — 제목 줄 + 테두리 칸 + 비었을 때 안내
- 예전 지원 줄(BUY 밑 `< SUPPORT NONE >` 한 줄, 글자 36)은 제목도 테두리도 없어 눈에 안 띄었고, "없음"이 호출권이 없는 건지 안 고른 건지 알 수 없었다.
- **배치**(`CreateHangarPrefab`, 프리팹 판 `ACO_Hangar` 9 — 격납고 · 브리핑실 사본 같이): 무장 상세 칸 290 → 200(가운데 -265), BUY -540 → -425. 그 아래 특수무장과 같은 제목 띠 `지원`(`load.hdr.support`, 아이콘 = 강화 지원 탭의 `operation`, 띠 높이 76) + 테두리 칸(`SupportFrame` — 칸보다 6 큰 판이 테두리, `SupportBox`): `[<]  아이콘(84)  이름(금색) / 남은 n회  [>]`. 화살표는 무장 분류 넘김처럼 140 × 84, 항목 줄 모양(왼쪽 선).
- **표시**(`ACO_Loadout.RefreshSupport`):
  - 골랐으면 `SupportText` 두 줄 — 이름(금색) / `남은 {0}회`(`load.support.left`), 0회면 빨강 `남은 호출권 없음 — 지원 탭에서 구매`(`load.support.out`).
  - 안 골랐는데 호출권이 있으면 칸 가운데 `SupportHint` 노랑 `호출권 {0}개 보유 — 화살표로 고르세요`(`load.support.pick` — "< >"는 TMP 서식 기호로 읽힐 수 있어 "화살표"로) + 테두리가 금색 ↔ 초록으로 천천히 깜빡인다(`SupportPulseSpeed` 3 rad/s, Update).
  - 호출권이 없으면 흐리게 `호출권 없음 · 오른쪽 지원 탭에서 구매`(`load.support.empty`), 테두리 어둡게. 탭 이름은 언어마다 그 언어의 탭 이름(한국어 지원 · 일본어 支援 · 영어 SUPPORT).
  - 예전 패널(안내 칸이 없는 판)이면 안내를 `SupportText`에 쓴다.

### 6-181. 지원 · 자유 비행 아이콘
- `Tools/aco_icons.py`(같은 선 스타일)에 둘을 더했다: `sup_radio`(휴대 무전기 — 화면 · 스피커 구멍 + 안테나 끝에서 퍼지는 전파 두 줄), `free_flight`(왼쪽 아래에서 S자로 굽이치며 올라온 점선 궤적 끝에서 오른쪽 위로 날아오르는 기체 — 한 바퀴 루프는 원 + 화살표가 ♂ 기호처럼 보여 버렸다). 점선 곡선 도우미 `dashed_path`.
- `sup_radio`: 강화 SUPPORT 탭(`TabIconNames` 5번 — 예전엔 작전 지도 `operation`이라 브리핑 콘솔의 작전과 겹쳤다)과 로드아웃 지원 제목 줄(6-180). 프리팹 판 `ACO_Hangar` 10.
- `free_flight`: 작전 콘솔 자유 비행 버튼(옆 새 지형 버튼처럼 왼쪽 아이콘, 글자는 자동 크기 — 한 · 영 · 일 넘치지 않음). 프리팹 판 `ACO_MissionConsole` 4.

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

### 6-197. 항모 마커 · 지도 표기
- 사용자 요청("항모에도 마커랑 지도 표기, 고정 위치라 지도는 실시간 갱신 안 해도 된다", 글자는 "CVN"): 지금까지 기지 표시는 브리핑실 작전 테이블에만 있었다.
- 기지 위치는 작전 테이블의 `HomeBase`(지금 SafeArea — 항모 HZI_CVN-30 중심) 하나로 정하고, Bake가 HUD 마커(`ACO_TargetMarkers.HomeBase`)와 조종석 · 벽걸이 지도(`ACO_CockpitMap.HomeBase`)에 같은 것을 넣는다. 비면 그리지 않는다(작전 테이블 Setup Check 경고가 이미 있음).
- **HUD 마커**: 아군 색 마름모(경유점처럼 사각 테두리 45°, 목표 크기 ×1.3) + 위 글자 `CVN 12.3km`(`HomeLabel` + 거리). 기지 기준점 위 20m(`HomeHeight`, 갑판 높이). 공역 끝(ObjectiveMaxDistance 60km)까지 보이고 1.5km(`HomeMinDistance`) 안에서는 숨김(갑판 위 · 착함 직전 시야를 가리지 않게). 마커 풀 첫 칸을 써서 풀이 꽉 차도 빠지지 않는다. 시선 정보 · 락온 대상이 아니다. 격실 안에선 다른 마커처럼 꺼진다. 미션 밖(대기 · 자유 비행)에도 보인다(돌아오는 길). 글자는 함종 약어라 번역하지 않는다(WINGMAN · DEST와 같음).
- **조종석 · 벽걸이 지도**: 속 빈 파란 마름모(아군 색 마름모 + 안쪽 바다색 마름모, 점 크기 ×1.7) — 적(노랑 사각 · 삼각) · 목표(빨강) · 아군기(파랑 삼각)와 모양으로 구별. 움직이지 않으니 지도 좌표는 공역(중심 · 축척)이 정해질 때 한 번만 구해 두고 다시 읽지 않는다. 맨 먼저 그려 유닛 · 내 기체 표시 아래에 깔린다.
- 로컬 전용, 동기화 없음.

### 6-200. 튜토리얼 7쪽 — 기체 꾸미기 · 자유 비행
- 사용자 요청("튜토리얼에 프리플라이트나 커스터마이즈에 관련한 내용을 넣고싶어"). 쪽 순서(사용자 OK): 1 개요 → 2 출격 방법 → 3 비행 중 → 4 크레딧과 강화 → **5 기체 꾸미기** → **6 자유 비행** → 7 함내 지도(참고용이라 맨 끝).
- 글자 키: 새 쪽은 `tut.pc.*`(꾸미기) · `tut.pf.*`(자유 비행). 함내 지도는 키 `tut.p5.*` 그대로 두고 제목만 "7 / 7". 1~4쪽 제목은 "n / 7". 팝업 만들기에서 쪽마다 제목 키 표(`titleKeys`)를 쓴다 — 점 · 쪽 넘김은 쪽 수를 따라간다(스크립트 그대로).
- **5 기체 꾸미기**(`BuildTutPageCustom`): 왼쪽 격납고 꾸미기 코너 사진(`tut_custom.png` — 데칼 스튜디오 · TAC 네임 패널 · 미리보기 기체가 같이 보이는 자리, 패널 둘이 바라보는 곳에서 찍음) + 이름표 "격납고 · 꾸미기 코너", 아래 안내(VRChat 계정에 저장 · 내가 탄 기체에 적용 · HIDE OTHERS). 오른쪽 항목 4개: 콜사인 · 헐넘버(TAC 네임 패널 — 콜사인 12자 = 아군 마커 · 동체 옆, 헐넘버 6자 = 기수 · 플랩) / 데칼(PNG · JPG 주소 → LOAD → 데칼 건, 2장, 크기 · 회전 · 뒤집기) / 라운델(ROUNDEL 탭, 고정 4곳) / 킬마크(한 미션 최고 격추 수, 자동).
- **6 자유 비행**(`BuildTutPageFree`): 2쪽처럼 번호 단계 4개(설명은 두 줄까지 줄바꿈) — 켜기(작전 콘솔 FREE FLIGHT, 인스턴스 주인만, 버튼 아래 이름) / 타기(명단 참가 → LOADOUT LAUNCH, 아니면 빈 기체 조종석) / 비행(적 · 미션 없음, 내려도 기체 · 무장 · 강화 · 꾸미기 그대로) / 끄기(모두 브리핑실로, 새 지형). 아래 안내 두 줄: 보상 없음 · NEW TERRAIN은 됨 / 켜고 끄는 데 10초 대기.
- 사진: `TutShot`에 `bakeSkinned`(스킨 메시를 구운 사본으로 바꿔 찍고 되돌림 — 편집 중 렌더는 바꿔 끼운 SMR 메시를 무시한다, 미리보기 기체의 얇은 캐노피 6-195). `TutorialPhotosExist`가 `custom`도 본다 → 없으면 Setup Check 튜토리얼 사진 [고치기]가 찍는다.
- 판 6(`ACO_PrefabVersions`).
- 한국어 줄바꿈 어절 단위(사용자 OK): TMP Settings `m_UseModernHangulLineBreakingRules` 0 → 1(`Assets/TextMesh Pro/Resources/TMP Settings.asset`, 프로젝트 전체 — 패널 · HUD의 한국어도 같이). 전에는 낱자 단위라 "표시됩니/다"처럼 끊겼다. 편집 중 씬의 한국어 줄바꿈 글자 17개는 넘침 · 줄 수 변화 없음(번역 장치가 게임 중 바꾸는 글자는 7-257에서 본다).

### 6-201. 착함 유도 — HUD ICLS 바 (`ACO_FlightHud`)
- 사용자 요청("ils를 만들어볼까?" → 1 HUD 바만 먼저). 갑판 광학 착함 등(미트볼)과 LSO 무전은 설계만 했다(아래 "다음 단계").
- **기준**: 착함 와이어(씬에서 이름이 `ArrestingCable`로 시작 — 지금 3개, 갑판 높이 21.4m)를 Bake가 찾는다(`ACO_SceneBaker.LinkIls`). 가장 먼 두 와이어를 이은 수평 방향(HomeBase 앞과 같은 쪽 = 선미 → 함수)이 착함 방향 `IlsDir`(지금 방위 345° — 각진 갑판 축), 그 방향으로 줄 세운 가운데 와이어(4개면 선미에서 셋째)가 목표점 `IlsAim`. 항모가 움직이지 않아 계산은 각자 화면에서만(동기화 없음).
- **계산**(매 프레임, 기체 기준점): 기준점 = 목표점 + 위로 `IlsHeight`(1m — 접지 때 기체 기준점 높이, FA-18 주기 상태 0.94m). 목표점 뒤로 떨어진 거리 a, 접근 축 오른쪽 거리 l, 높이 h. 좌우 벗어남 = atan2(l, a), 상하 벗어남 = atan2(h, a) − `IlsGlide`(3.5°).
- **표시**(판 단위 — HUD 가운데 기준): 세로 바(접근 축) · 가로 바(글라이드 슬로프), 길이 8 · 두께 0.14(수평선 · 래더보다 굵게 — 접근 자세에서 수평선이 가운데 근처라 헷갈리지 않게). 바는 경로가 있는 쪽으로 간다(축 오른쪽이면 세로 바가 왼쪽, 높으면 가로 바가 아래). 끝까지 = ±`IlsTravel`(4) ↔ 좌우 `IlsLocFull` 4°, 상하 `IlsGsFull` 1.5°. 넘으면 끝에 붙어 깜빡인다(0.25초). 두 바가 가운데에서 십자로 겹치면 경로 위. **가운데 마름모**(사용자 요청 — 중앙을 알기 쉽게): 꼭짓점까지 3.6, 얇은 선(수평선 두께), 바와 같이 켜진다 — 경로 위면 두 바가 꼭짓점을 잇는 십자, 끝까지 벗어나면 바가 마름모 밖. 아래 가운데(y −12.8 — 래더 창 ±10.5 · 속도 벡터 아래) `ICLS 2.1NM`(거리 단위 설정, 목표점까지 접근 축 방향 거리). 속도 벡터에 붙이지 않은 이유: 착함 받음각에서 속도 벡터가 래더 창 아래 끝에 붙는다.
- **보이는 조건**: 기어 내림 + 떠 있음(`Taxiing` 아님) + 목표점 뒤 `IlsMinDistance`(20m) ~ `IlsRange`(18.5km = 10NM) + 접근 축 ±`IlsSector`(35°) + 목표점이 있음. 1.5km 안(CVN 마커가 사라지는 거리)에서도 계속 보인다. 자유 비행 · 대기 중에도. 비행 HUD를 끄면 같이 꺼지고 미리보기엔 없다. 선 · 글자는 HUD 색 · 밝기를 따른다. `ICLS`는 약어라 번역하지 않는다.
- Setup Check: 비행 HUD의 `IlsAim`이 비면 WARN(Bake가 채운다). 프리팹 판 `ACO_FlightHud` 4.
- 다음 단계(설계만): 갑판 좌현 미트볼(IFLOLS — 보는 사람 머리 각도로 공 위치, 3km 안만 계산, 크기 2~3배), LSO 무전(ElevenLabs), 지형 비행장 활주로 ILS.

### 6-220. 선원실 영상 플레이어 소리 범위 토글 · BGM 패널 모니터 크기 · 튜토리얼 BGM 쪽 (`ACO_VideoAudioToggle`, 프리팹 `ACO_VideoAudioToggle`)
- 사용자 요청("튜토리얼에 BGM에 대한 설명을 넣고싶어, 그리고 지금 침실에있는 영상플레이어를 BGM으로 쓸건지 설정하는 옵션도" → "다이나믹 BGM은 따로 건들지말고, 선원실 야마플레이어쪽에서 전역으로 들을건지 아니면 근처에서만 들릴건지 토글하는 버튼" → "영상플레이어 아래 비디오 플레이어같은곳에 버튼을 넣자 … bgm패널 모니터랑 사이즈좀 맞춰줘").
- **영상 소리 토글**(동기화 없음 — 로컬): 선원실 TV 아래 선반 셋톱박스(x 19.06~19.54, 높이 7cm, 앞면 z 0.265) 앞면에 버튼 하나(0.40 × 0.056m) "VIDEO SOUND NEAR / GLOBAL"(번역 `video.sound.*`). NEAR(기본) = YamaPlayer 소리 3D(스피커에서 5m까지 그대로, 10m에서 0 — 선원실 안), GLOBAL = 2D(함내 · 격납고 · 출격 중 조종석 어디서나). 상황별 BGM(`ACO_Bgm`)은 건드리지 않는다. 볼륨 · 재생 · 동기화는 YamaPlayer 그대로(패키지 코드는 고치지 않고 소리 오브젝트의 spatialBlend · 거리만 바꾼다 — Yama는 볼륨 · 음소거만 만진다). 값은 PlayerData `aco_video_global`(bool, 불러오기 전엔 저장 안 함).
  - 전에는 YamaPlayer 소리가 2D(spatialBlend 0)라 어디서나 들려 상황별 BGM과 겹쳤다.
  - YamaPlayer 소리 오브젝트의 VRC Spatial Audio Source는 `UseAudioSourceVolumeCurve` 켬 · `EnableSpatialization` 끔으로(Setup Check [고치기]) — 오디오 소스의 거리 곡선 · spatialBlend가 그대로 먹게. **VRChat에서 실제로 NEAR가 선원실 밖에서 안 들리고 GLOBAL이 어디서나 들리는지는 확인이 필요하다**(ClientSim은 VRC 공간 음향을 흉내 내지 않는다).
  - 설치: Setup Check "선원실 영상 플레이어 소리 범위 토글이 없습니다" [고치기] → 프리팹(`ACO_HUDBuilder.CreateVideoAudioTogglePrefab`, 판 1)을 셋톱박스 앞에 놓고 YamaPlayer 소리를 NEAR로. Bake가 `Targets`(YamaPlayer 컨트롤러의 `_audioSources`) · 효과음 · 번역 장치를 잇는다.
- **BGM 패널 크기**: 브리핑실 모니터 화면(메시에서 잰 값 0.57 × 0.33m, 1.73:1)보다 좁았다(0.45 × 0.31m) → 패널을 1080 × 625로 넓히고(판 4 — 제목 · 지금 곡 상자 · 볼륨 버튼 ±400 · 켜기 버튼 960 폭) 루트 배율 0.528로 화면 크기 · 자리(화면 4mm 앞)에 맞춘다. Setup Check "BGM 패널 크기" [고치기] = `ACO_SceneBaker.FitBgmPanelToMonitor`.
- **튜토리얼 7 / 8 BGM 쪽**(`BuildTutPageBgm`, 키 `tut.pb.*`, 판 7): 왼쪽 사진 둘(브리핑실 BGM 패널 `tut_bgm.png` · 선원실 TV와 셋톱박스 `tut_video.png`) + 안내("GLOBAL로 들을 때는 DYNAMIC BGM을 꺼 두면 겹치지 않는다"), 오른쪽 항목 4개(상황별 BGM · 볼륨과 지금 곡 · 켜기 끄기 · 선원실 영상 플레이어 NEAR/GLOBAL). 상황별 BGM 설명은 저작권 오해가 없게(사용자 요청 — 판 8): "제작자가 미리 설정해 놓은, 임무 상황(대기실 · 페이즈 · 보스전)에 맞는 트랙을 스트리밍해서 들려드립니다"(영 "We stream tracks the creator has preset…", 일 "…トラックをストリーミングでお届けします"). 함내 지도는 8 / 8, 1~6쪽 제목 "n / 8". 사진은 Setup Check 튜토리얼 사진이 찍는다(`TutorialPhotosExist`가 bgm · video도 본다).

### 6-221. 개인 설정 · 공유 요소는 "로컬 · 글로벌"로 설명 (튜토리얼 판 9 · 번역 표)
- 사용자 요청("'내화면만' 보다는 '로컬'이라고 설명하는게 좋을것같아. 다른언어도 똑같이. 이런 개별요소들 설명할때 로컬,글로벌로 통일하자"). 나에게만 적용되는 설정은 **로컬**(Local · ローカル), 모두가 같이 보고 듣는 것은 **글로벌**(Global · グローバル)로 쓴다 — "내 화면만 · 나에게만 · just for you · 自分だけ"는 쓰지 않는다.
- 바꾼 곳: 튜토리얼 BGM 쪽 — 상황별 BGM "모두 같은 곡을 듣습니다(글로벌)", 볼륨 "로컬 설정이며 저장됩니다", DYNAMIC BGM 켜기 끄기 "(로컬)", 영상 플레이어 "다 같이 보고 들을 수 있습니다(글로벌) … NEAR · GLOBAL을 고릅니다(로컬 설정)". BGM 패널 안내 `bgm.hint` "로컬 설정입니다(나에게만 적용)" · "LOCAL SETTINGS (APPLY ONLY TO YOU)" · "ローカル設定です(自分にだけ適用)". 영상 소리 버튼 GLOBAL의 한 · 일 글자 "전역 · 全体" → "글로벌 · グローバル".

### 6-223. 디버그 패널은 등록된 사람에게만 보인다 (`ACO_DebugPanel`)
- 사용자 요청("디버그패널 등록된 유저 아니면 아예안보이게 해줘"). 6-46의 권한(누르면 NOT ALLOWED)을 바꾼다.
- 패널의 자식(Canvas — 글자 · 버튼 · 레이캐스트)은 처음(`Start`)에 모두 꺼 두고, 로컬 플레이어가 준비된 뒤(`Update`에서 한 번) 내 VRChat 표시 이름이 `AllowedPlayers`에 있을 때만 켠다(로컬 — 미등록자에겐 한 프레임도 안 보인다. `Start` 때는 ClientSim 로컬 플레이어가 아직 없어 등록자까지 숨는 것을 확인하고 이렇게 바꿨다). 루트와 컴포넌트는 켜 둔다 — 등록된 사람이 바꾼 확률 · 날씨 · 1페이즈 강제(`Net*` 네트워크 이벤트)는 안 보이는 사람에게도 그대로 들어가야 하기 때문이다. 숨긴 동안은 0.5초 표시 갱신도 하지 않는다.
- `AllowedPlayers`가 비어 있으면 아무에게도 안 보인다(전에는 누구나 누를 수 있었다). Bake는 비어 있을 때 "아무에게도 보이지 않습니다" 경고. 지금 씬 등록: `5Sori`, `[1] Local Player`(ClientSim 테스트용).
- 이름은 들어올 때 한 번만 본다(VRChat 표시 이름은 인스턴스 안에서 바뀌지 않는다). 프리팹 구조는 그대로라 판 올림 · 다시 만들기 없음.

### 6-228. 크레딧 정리 · 선원실 크레딧 보드(사물함 폭, 스크롤) (`ACO_CreditBoard` 판 3, `ACO_CreditScrollButton`)
- 사용자 요청("씬에쓰인것들 크레딧 정리좀해줘, 모르겠는건 나한테 알려주고" → 출처 답변 → "선원실 캐비닛같은곳에 세워두면" → "좀더좁게해서 스크롤기능을 넣어줘" → "폭은 캐비넷크기정도로").
- **내용**(`Credits/ACO_Credits.txt`, 메인 씬 `TEST.unity`가 실제로 쓰는 에셋 기준): 스크립트(SaccFlight · UdonSharp · YamaPlayer · VRChat SDK), 모델(聖重工業(HZI) 항모, Pit-bool F/A-18, ERIOHS ELECTRIC INDUSTRIAL(EEI) 장비 · 갑판 승무원 · 연단 · MLCC, Synty POLYGON, studio symphony 미사일, TUBUBAM TECH Archangel, JC Team 함선, Hipernt 차량, GAPH, 超兵器工房 메카탄, 5Sori 방공 차량), 음악(에이스컴뱃 시리즈 OST — BANDAI NAMCO, YouTube 스트리밍 · 월드에 포함 안 됨), 음성 · 일부 효과음(ElevenLabs), 천둥(BigSoundBank CC0), 글꼴(OFL), 이 월드용 제작물(기획 · 디자인 · 테스트 5Sori, Claude로 만든 모델 · 셰이더 · HUD · 효과음 · 스크립트). 예전 "Shadow 22"와 저작권 없는 총 · 폭발 효과음은 뺐다.
- **보드**: 사물함 폭 0.62 x 0.95m(캔버스 1240 x 1900 x 0.0005), 불투명 판 + 얇은 틀. 제목(`credits.title`)은 고정, 본문(글자 34 고정, 높이는 글에 맞춤 — ContentSizeFitter)은 ScrollRect 안. 조작 = 본문 끌기(레이저 · 마우스) · 오른쪽 스크롤바 · 아래 ▲▼ 버튼(반 화면씩, 효과음 — Bake가 연결). 로컬(동기화 없음). 처음 · 다시 들어올 때 맨 위, 한 화면에 다 들어가면 스크롤바 · 버튼을 숨기고, 맨 위 · 맨 아래에서는 그쪽 버튼을 흐리게(0.2초마다 확인).
- **자리**: 선원실 서쪽 벽 사물함 5개 중 가운데(레이아웃 y −1.17) 앞 바닥에 뒤로 8도 기대 세운다 — 사물함 위(2m)는 150cm 아바타가 읽기 어렵다. Setup Check "크레딧 보드가 없습니다" [고치기] = `ACO_SceneBaker.CreateCreditBoard`.

### 6-236. 무전 정리 — 잠수함 등장 대사를 시작 대사로, 긴 무전 자막 줄바꿈
- 사용자 요청("잠수함 등장대사는 미션시작대사로하자 다른언어도 수정해줘. 그리도 무전대사들 긴거는 줄바꿈좀해줘").
- **잠수함 시작 대사**: 페이즈 시작 대사(StartText)가 비어 있어 공통 기본 시작 대사가 먼저 나오고, 대사 표의 SIT_START(AWACS 소나 접촉 · 항모로 돌아와 CAP)가 이어졌다. 이 대사를 StartText(화자 AWACS, 음성 Submarine_N05)로 옮기고 표에서 뺐다(표 34 → 33줄, 적 함장 "Periscope depth…"는 SIT_START에 남는다). 번역은 영어 원문으로 찾으므로 한 · 일 글자(radio.phasesubmarine.01)가 그대로 붙는다. 적용: Setup Check 프리팹 수치 `submarine-lines-7`(씬 모듈).
- **무전 자막 줄바꿈**: 자막 글자 상자 폭이 50단위(≈1.5m)라 영어 약 180자가 한 줄에 들어가 긴 대사가 한 줄로 길게 늘어졌다(줄바꿈은 켜져 있었다). 폭을 `SubtitleWrapWidth` 22단위(≈0.66m — 영어 약 80자, 한글 · 일본어 약 40자)로 줄였다. 아래 정렬이라 줄이 늘면 위로 쌓인다. 무전 채터는 씬 오브젝트라 Setup Check "무전 자막 폭" [고치기](`ACO_SceneBaker.FitSubtitleWidth`)가 씬 값을 맞춘다.

### 6-238. 관전 화면 — 비, 잠수함 소나 원
- 사용자 요청("관전화면에서 비가안보여, 그리고 잠수함 소나원이 UI레이어가아니야").
- **비**: 관전 카메라는 자기 비(카메라 자식 SpectatorRain, 레이어 18)를 쓰는데(6-49), 씬의 관전 패널 인스턴스에 `RainRenderer` = 없음 오버라이드가 남아 있어(프리팹에는 연결돼 있다) 비가 한 번도 켜지지 않았다. Bake가 관전 패널을 연결할 때 `RainRenderer`가 비어 있으면 카메라 자식 SpectatorRain을 다시 넣는다(없으면 경고 — 패널 다시 만들기).
- **소나 원**: 해면 위 소나 원(NPC_Submarine/Fx/SonarRing, LineRenderer)은 HUD 표시인데 Default 레이어라 관전 화면 · VRChat 카메라(사진 · 스트림)에 찍혔다. UI 레이어(5)로 옮긴다 — HUD 오버레이(6-47)와 같다: 플레이어 눈에는 보이고, 관전 카메라(UI 레이어를 그리지 않음) · VRChat 카메라(UI 끔이 기본)에는 안 찍힌다. 빌더(`SonarRingLayer`)와 기존 프리팹은 Setup Check 프리팹 수치 `sonar-ring-ui-1`.

### 6-239. HUD 설정 기본값 — 개발자 설정값으로
- 사용자 요청("대강 저값들을 기본값으로 정해줘" — ClientSim에 저장된 내 HUD 설정).
- 바뀐 기본값(괄호 = 예전): 점수 패널 좌우 -0.38(-0.28) · 크기 0.7(1.0), 결과 글자 상하 -0.19(0.07 — 씬은 결과 글자 자리) · 크기 0.9(1.0), 무전 자막 상하 +0.2(-0.2 — 시야 위쪽), 레이더 좌우 -0.28(-0.32) · 상하 -0.16(-0.2) · 크기 0.7(1.0) · 표시 거리 5km(10km) · 점 1.6(1.0), RWR 미사일 표시 0.7(1.0) · 락온 호 1.2(1.0), 비행 HUD 크기 1.4(1.0), 따라오는 지연 없음(0.1초 — 점수 패널 · 자막 · 레이더 FollowSharpness 1000).
- 그대로 둔 것: 패널 거리 0.9(저장값 0.87과 거의 같고 한 단계보다 작다), 크로스헤어 거리 30(29.3), 언어 AUTO(저장값은 한국어 — 처음 오는 사람은 VRChat 언어를 따른다), 나머지 켜기/끄기 · 색 · 그림자 · 구름 품질은 이미 같았다.
- 기본값은 HUD 컴포넌트 값이다(ACO_HudSettings 원칙 그대로): 스크립트 초기값 · 빌더 · 프리팹(ACO_HUD · ACO_FlightHud) · 씬 무전 자막. 배율 항목(패널 · 결과 · 레이더 크기)만 ACO_HudSettings 코드 상수 — 프리팹 크기를 줄이면 저장된 배율(예: 0.7)이 두 번 곱해지므로 기준은 그대로 두고 기본값만 바꾼다. 저장된 개인 설정은 그대로다(거리 비율 k = 저장 거리 / 기본 거리라 기본 거리를 바꾸지 않았다).
- 적용: Setup Check 프리팹 수치 `hud-defaults-1`(프리팹 값 + 씬 인스턴스의 같은 칸 오버라이드 지우기 + 씬 자막). HUD 레이더 빌더가 예전 레이더의 범위를 10km로 되돌리던 것은 비었거나 최대를 넘을 때만 고친다.

### 6-244. HUD 설정 한 칸 2 → 1
- 사용자 요청("HUD 설정에서 단위가 2씩인 것들 1로"): −/+ 한 번에 2씩 움직이던 칸을 1로 — 패널 · 결과 글자 · 무전 자막 · 레이더 위치 X · Y 2cm → **1cm**, 따라오는 지연 0.02초 → **0.01초**(`ACO_HudSettings.Steps`). 다른 칸(거리 · 크기 · 각도 등)은 그대로.
- 프리팹 값은 Setup Check 프리팹 수치 `hud-step-1cm-1`(ACO_HudSettings 프리팹 Steps, 씬 Steps 오버라이드는 지움). 저장된 개인 값은 그대로(홀수 cm로도 맞출 수 있게 될 뿐).

### 6-250. 튜토리얼 비행 중 쪽에 애프터버너
- 사용자 요청("튜토리얼에 T 버튼으로 애프터버너 켠다는 것도 알려줘"): 3 / 8 비행 중 쪽 데스크톱 칸에 `애프터버너 켜기·끄기  T`(SAV SaccAirVehicle.AfterBurnerKey 기본 T — 누르면 스로틀 100% ↔ 애프터버너 시작점 80%), 짝으로 VR 칸에 `스로틀 끝까지 앞으로 = 애프터버너`(ThrottleAfterburnerPoint 0.8 넘김). 한 · 영 · 일 세 언어.
- 두 칸이 7줄이 되어 줄 간격 52 → 47, 글자 상자 높이 54 → 50(아래 구분선 y 2 위에서 끝난다). 튜토리얼 프리팹 판 9 → 10. 바뀜(6-311): 데스크톱 9줄(기어 G · 플랩 F · 브레이크 B), 간격 40, 구분선 y −40.

### 6-251. 업데이트 노트 보드
- 사용자 요청("크레딧창처럼 업데이트노트 좀 적어줘"): 크레딧 보드(6-228)와 같은 판(0.62 × 0.95m, 제목 고정 · 본문 스크롤 — 끌기 · 스크롤바 · ▲▼)을 선원실 크레딧 보드 바로 옆 사물함(레이아웃 y −0.51) 앞에 같은 각도로 기대 세운다(`ACO_SceneBaker.CreateUpdateBoard`, Setup Check [고치기]).
- 같은 스크립트(`ACO_CreditBoard`) · 같은 생성 코드(`ACO_HUDBuilder.BuildTextBoard`). 업데이트 노트는 본문이 언어별 파일(`Credits/ACO_Updates_ko · en · ja.txt`, `LanguageSources` = LANG_*)이라 설정 LANGUAGE를 따른다(로컬 — Bake가 Loc을 잇고 언어가 바뀌면 `LocalizationChanged`). 크레딧은 Source 하나(영어) 그대로. 제목 `updates.title`. 한글 · 일본어 때문에 패널 글꼴(Pretendard + JP 폴백).
- 내용은 텍스트 파일만 고치면 된다(실행할 때 읽는다). 맨 위가 최신, 플레이어가 느끼는 것만(공개 전 작업 · 내부 작업 제외 — 사용자 지시). 첫 판 2026-11-15: 투명 · 무적 적, 스폰 체력, 늦게 들어온 사람 체력 바, 소유권 피해 유실, 특수무장 + 기총, JBD, BGM 무음, HUD 1cm · 기본값, 튜토리얼 애프터버너.
- Setup Check는 언어별 파일 유무로 크레딧 · 업데이트 노트 보드를 가른다.
- 자리: 크레딧 보드가 씬에 있으면 그 위치 · 각도 · 크기(지금은 사물함에 세워 붙인 0.8배)를 따라 사물함 한 칸(0.66m, −z) 옆. 없으면 위의 기본 자리.

### 6-370. 데칼 · 라운델 이미지 메모리 해제 (`ACO_DecalStudio` 캐시, `ACO_VehicleDecal.UsesUrl`)
- **문제(2026-11-26 사용자 "불러온 이미지 필요없어지면 dispose되고 있어?" — VRChat 문서: 다 쓴 이미지는 Dispose하지 않으면 오래 머문 사람이 메모리 부족으로 튕긴다)**: 전엔 월드를 나갈 때(OnDestroy → 받기 도구 Dispose)만 풀었다. 캐시 16칸이 차서 칸을 다시 쓸 때도 텍스처를 놓기만 해 메모리에 남았고, 시간 초과 뒤 늦게 온 응답 · 칸이 바뀐 뒤 온 응답은 어디에도 없이 남았다(2048² + 밉맵 = 한 장 약 20MB).
- **지금**: 칸마다 받기 결과(`IVRCImageDownload`)를 들고 있다가 그 칸을 다른 이미지로 쓸 때 Dispose. 자리가 없는 응답 · 이미 받은 이미지의 중복 응답은 받자마자 Dispose.
- **보이는 이미지는 건드리지 않는다**: 칸을 비울 때 내 패널 URL(데칼 2 · 라운델) · 기체 데칼(`VehicleDecals` — Bake가 넣는다)의 `UsesUrl`(켜진 데칼 · 라운델 URL)이면 건너뛴다. 모두 쓰는 중이면 새 부탁은 받지 않는다(기체 데칼이 0.5초마다 다시 부탁 — 자리가 나면 받는다). 예전엔 0 · 1번 칸을 억지로 덮어 보이던 이미지가 사라질 수 있었다.
- **캐시 16 → 48칸**(16명 × 데칼 2 + 라운델 1). **안 보이는 이미지는 최근 8장까지만**(`IDLE_KEEP`) — 5초마다 `TrimIdle`이 가장 오래 안 보인 것부터 Dispose하고 칸을 비운다(디버깅에서 찾음: 그 전엔 캐시가 찰 때까지 안 쓰는 이미지가 최대 48장 남았다). 메모리 = 보이는 이미지 + 최근 8장.
- **편집기 시나리오 시험(2026-11-26, 가짜 받기 결과로 실제 코드 실행)**: 60장 받기 → 48장 · 정리 후 8장 / 기체 데칼 · 라운델이 쓰는 이미지는 80장 교체에도 유지 / 캐시에 없는 늦은 응답 · 중복 응답 해제 / 데칼을 끄면 그 이미지도 정리 / 다시 켜면 다시 받기 / 48칸 모두 쓰는 중이면 새 부탁 안 받음(예외 없음) / 내 패널 이미지 3장 유지 / 시간 초과 뒤 늦은 응답 받기 · 재시도 응답 중복 해제 / 실패 칸 재사용 뒤 늦은 응답 해제 — 모두 통과.
- **기체 데칼**: `Prepare`가 받아 둔 적이 있어도 스튜디오에 텍스처가 없으면(안 보이는 동안 내려감) 다시 부탁한다 — 내려간 텍스처를 그대로 쓰지 않게.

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

### 6-267. 데칼 · 라운델 — 다른 사람 이미지 다시 받기 · 실패 로그
- 테스트 플레이: 서로의 엠블럼(라운델)이 안 보였다. 구조상 URL만 동기화되고 각 화면이 이미지를 직접 받으므로, 내 화면에선 받아지고 남의 화면에선 실패할 수 있다.
  원인 후보: VRChat 이미지 허용 호스트 밖 주소(보는 사람이 Allow Untrusted URLs를 안 켰으면 그 사람 화면만 실패), 디스코드 링크 만료(저장된 예전 URL), 일시 실패(렉 · 시간 초과 30초).
- 고친 것(사용자 "3 넣어 줘" — 조용한 영구 실패): 예전엔 받기가 두 번(처음 + 바로 한 번 더) 실패하면 그 접속 내내 꺼진 채였고, 다른 사람 이미지라 메시지도 없었다.
  - 스튜디오(`ACO_DecalStudio.RetryOthers`): 다른 사람 이미지(내 스튜디오 URL이 아닌 것)가 실패로 남으면 `OtherRetryDelay`(30초) × 2^번째 뒤(30 → 60 → 120초) 다시 대기열에, `OtherRetryRounds`(3)번까지. 허용 안 되는 호스트처럼 계속 실패하는 주소를 끝없이 받지 않는다. 내 이미지는 예전처럼 LOAD로.
  - 기체 데칼(`ACO_VehicleDecal`): 이미지가 실패해도 기다리기를 멈추지 않고 0.5초마다 확인 — 다시 받아지면 그때 켠다. 캐시(16칸)에서 밀려난 이미지는 다시 부탁한다(예전엔 밀려나면 영영 기다렸다).
  - 로그: 실패할 때마다 `[ACO] 데칼 이미지 실패: 내/다른 사람 이미지, 호스트 …, 오류 …, 받기 n번째, 자동 재시도 n/3` — 전체 주소는 남기지 않고 호스트만. 다시 받을 때도 로그.
- 남은 것: 허용 호스트 밖 주소는 보는 사람 설정 문제라 고칠 수 없다(로그의 오류 종류로 확인 — 스튜디오에서 경고하는 2번 안은 보류).

### 6-279. 튜토리얼 CIC 작전 지원 쪽 · 2026-11-18 업데이트 노트 (`ACO_HUDBuilder.Tutorial.cs`, `Credits/ACO_Updates_*.txt`)
- **사용자 요청(2026-11-18)**: "튜토리얼이랑, 오늘자로 업데이트 노트 작성해줘" → 쪽 설계를 보여 줌 → 고침: 1번 이름 "좌표 찍기", 3번은 "적 대공이 미사일을 노린다"가 아니라 "적 방공망에 격추될 수 있다", 4번은 "UAV 시점에서는 트리거로 바라보는 지점의 좌표를 찍을 수 있다". 이어서 2번은 "선회하며 정찰합니다(정밀 타격 임무의 타겟도 식별 가능합니다)", 아래 안내는 "도구와 쿨타임" 대신 "도구의 쿨타임"(판 12). 3번에서 "확정을 눌러야 실행됩니다"는 뺐다 — 보면 안다(판 13). 2번의 "그 자리"는 웨이포인트 지점으로 읽힐 수 있어 "찍은 좌표 상공"으로(판 14).
- **튜토리얼(판 11)**: 크레딧과 강화 다음에 **5 / 9 CIC 작전 지원**을 넣어 9쪽 — 개요 · 출격 방법 · 비행 중 · 크레딧과 강화 · CIC 작전 지원 · 기체 꾸미기 · 자유 비행 · BGM · 함내 지도. 짜임은 기체 꾸미기 쪽과 같다(두 쪽이 `BuildTutPagePhotoItems`를 같이 쓴다): 왼쪽 사진 `tut_cicops.png` + 이름표 "CIC · 작전 테이블" + 아래 안내, 오른쪽 항목 4개.

| 항목 | 한국어 |
|---|---|
| 좌표 찍기 | 작전 중 테이블 지도를 가리키고 트리거(클릭)로 찍으면 빛기둥이 섭니다. 테이블 옆 패널에서 도구를 고릅니다 |
| 웨이포인트 · 정찰 UAV | 웨이포인트는 모든 조종사 HUD에 30초 표시됩니다. 정찰 UAV는 찍은 좌표 상공을 선회하며 정찰합니다(정밀 타격 임무의 타겟도 식별 가능합니다) |
| 아군 편대 · 순항미사일 | 편대는 AI 전투기 2기가 60초, 순항미사일은 4발 일제 발사로 적 방공망에 격추될 수 있습니다 |
| 1인칭 고글 | 책상 위 고글을 얼굴에 대면(데스크톱은 집기) UAV나 조종사 시점으로 봅니다. UAV 시점에서는 트리거로 바라보는 지점의 좌표를 찍을 수 있습니다 |
| 아래 안내 | 비행하지 않고 CIC 도구만 써도 보상의 20%를 받습니다. 도구의 쿨타임은 모두가 함께 씁니다 |

- 글자 키 `tut.pk.*`(영 · 일 같은 뜻), 다른 쪽 번호는 n / 9로. 함내 지도의 CIC 이름표 "CIC · 관전 화면" → "CIC · 작전 테이블 · 관전".
- **사진 `tut_cicops`**: CIC 테이블 동쪽 도구 패널과 지도(`CicOpsShotPos/Look/Fov`). 편집 중엔 지도 지형이 비어 있어, 플레이 중(작전 중 — 커서 빛기둥 · 웨이포인트 · 정찰 UAV, 영어 표시)에 `CaptureCicOpsPhoto()`로 찍어 두었다. Setup Check [고치기](사진이 없을 때 전부 찍기)는 편집 중 모습으로 다시 찍으니, 지우지 않는다.
- 세 언어 모두 칸 안에 들어간다(일본어 설명이 가장 길어 3줄).
- **업데이트 노트(2026-11-18)**: 오늘 칸을 지금 모습으로 다시 정리 — 패널 순서(웨이포인트 · 정찰 UAV · 아군 편대 · 순항미사일), 찍은 자리의 빛기둥, UAV 수평 선회, 순항미사일 격추 가능 · HUD LACM · 테이블 파란 점 · 명중/격추 결과, 확정 · 취소 창(10초 자동 취소), 고글 UAV 시점 조준선 찍기 · HD/FHD(로컬). 오늘 처음 나오는 기능의 디버깅 수정(6-278)은 따로 적지 않는다.

### 6-285. 작전 테이블에 아군 편대 · 아군 호위 VIP 이름표 (`ACO_TacticalMap.Support/VipMarker`, 프리팹 수치 `map-vip-marker-1`)
- **사용자 요청(2026-11-18)**: "작전지도에서 아군 윙맨이 안 보이는 것 같아"(테이블은 플레이어 · 적 · 고가치 표적 · 호위 대상만 모았다 — 아군 편대 풀이 빠져 있었다) → 설계(초록 비행기 마커 + 궤적, 이름표 없음) → "아군 호위만 VIP로 표시해줘".
- **아군 편대**(지원 호출 · CIC 편대, `ACO_SupportManager.Wingmen` 10기): 초록 `FriendlyMarker`(궤적, 이름표 없음). 떠 있는 동안(빠져나가는 중 포함)만, 격추되면 바로 지운다. 위치는 이미 동기화돼 모두 같은 자리.
- **아군 호위 대상**: 새 원본 `VipMarker`(같은 초록 + 이름표 "VIP" — 내 머리 쪽을 본다). 적 호위 대상은 그대로 빨강.
- 연결: Bake가 테이블에 지원 관리자(`Support`)를 잇는다. 씬 테이블의 `VipMarker`는 프리팹 수치 `map-vip-marker-1`(`ACO_HUDBuilder.EnsureMapVipMarker`)이 넣고, 새 테이블은 `CreateTacticalMap`이 같이 만든다.
- **ClientSim 확인**: CIC 편대를 부르니 테이블에 초록 마커 2개와 궤적이 구역 고리 쪽으로 날아갔다(나머지 8기는 숨김).

### 6-286. CIC 고글 시야에 표적 마커 (`ACO_TargetMarkers.Goggles`, `ACO_CicGoggles.GetView*`, `ACO_SpectatorCam.ExternalExtraLayers`)
- **사용자 요청(2026-11-18)**: "정밀타격 임무 대상이 어느 도시인지 함내에서 알 수 있는 방법 있어?" → "갑판에 나갔을 때 볼 수 있는 마커를 그대로 UAV 시야에서 보게 하는 건 어때?" → 설계(UAV 시야, 조종사 시야는 질문) → "같이 켜줘".
- **동작(로컬)**: 고글을 쓰고 UAV · 조종사 시점이 보이는(신호 있음) 동안, 표적 마커가 내 머리 대신 그 고글 카메라를 머리로 삼아 그려진다. 갑판에서 보이는 마커(적 · 도시 표적 "?" · 아군 · 거리 숫자)가 그대로 고글 화면에 나오고, 거리도 카메라 기준.
- 신호 없음(NO SIGNAL) · 고글을 벗은 상태에서는 원래대로 내 머리 기준.
- **같은 자세**: 고글 `ComputePose()`가 프레임당 한 번 카메라 자리 · 방향을 계산하고(Time.frameCount 가드), 카메라(`ExternalPose`)와 마커가 같은 값을 쓴다 — 한 프레임 어긋남 없음.
- **관전 카메라 레이어**: 평소 관전 카메라는 UI 레이어(5)를 빼고 그린다. 고글이 빌려 쓰는 동안만 `ExternalExtraLayers`(기본 1<<5)를 더하고, 돌려받으면 원래 마스크로 되돌린다. 관전 화면 · 다른 사람에게는 영향 없음.
- 실내 판정(`Interior.Contains`)도 카메라 위치 기준 — UAV는 밖이니 실내 숨김에 걸리지 않는다.
- 연결: Bake(`ACO_SceneBaker.Cic`)가 씬의 고글 전부를 `TargetMarkers.Goggles`에 넣는다.

| 경우 | 결과 |
|---|---|
| 고글 안 씀 / 손에만 듦(VR, 얼굴에서 멂) | 마커는 내 머리 기준(변화 없음) |
| 고글 쓰고 UAV 시점, 드론 떠 있음 | 마커가 드론 카메라 기준, 고글 화면에 보임 |
| 고글 쓰고 조종사 시점, 조종사 탑승 중 | 마커가 조종사 카메라 기준 |
| 대상 없음(NO SIGNAL) | 내 머리 기준, 고글엔 NO SIGNAL만 |
| 고글 두 개를 둘 다 쓴 경우(불가능에 가까움) | 앞쪽(배열 순서) 고글 하나만 |
| 고글을 벗음 | 관전 카메라 마스크 원래대로, 마커는 내 머리 기준 |

- **ClientSim 확인**: UAV를 띄우고 고글을 쓰니(데스크톱 손에 듦) 마커 18개가 드론 카메라에서 같은 거리로 그려졌고, 고글 화면에 적 TGT 마커와 "CVN 7.8km"(드론 기준 거리)가 보였다. 조종사 시점은 탑승한 조종사가 없어 확인 못 함.

### 6-291. 튜토리얼 창이 뒤 판 클릭을 막음 · CIC 도구 패널 지나다니기 (`ACO_HUDBuilder.Tutorial` 판 15, `ACO_HUDBuilder.Cic` 판 17)
- **사용자 보고(2026-11-18)**: "튜토리얼 눌렀을 때 튜토리얼 열린 상태에서 뒤쪽 패널이 눌리는데 이유가 뭐야?", "CIC 툴패널 지나다니는데 걸리적거리니까 워크스루 레이어나 트리거 콜라이더로 바꿔줄 수 없어?"
- **튜토리얼 원인**: 창(1600 × 1000, 판 4cm 앞, 작전 콘솔 판과 같은 크기 · 같은 자리)에서 클릭을 받는 그래픽이 닫기 · 이전 · 다음 버튼 3개뿐이었다(바탕 Frame 포함 나머지 raycastTarget 꺼짐). VRChat · Unity UI는 겹친 캔버스마다 따로 그래픽을 찾고, 앞 창에서 잡힌 게 없으면 뒤 캔버스(작전 콘솔)의 버튼이 잡힌다 — 그래서 창의 빈 자리를 누르면 뒤 버튼이 눌렸다. 물리 레이는 창 콜라이더에 먼저 닿는다(ClientSim 확인 — 창 1.499 · 콘솔 1.539m).
  → 창 바탕(Frame, 창 전체 + 4px)이 클릭을 받게(raycastTarget) — 창이 열려 있으면 창 안 어디를 눌러도 뒤로 새지 않는다(창 sortingOrder 2 > 콘솔 0). 창 버튼은 그대로 동작.
- **CIC 도구 패널**: 걸리던 것은 도구 패널 캔버스(ToolCanvas)의 UI 콜라이더 하나(VRCUiShape가 실행 때 넣는 일반 콜라이더) — 패널 몸통(Back)에는 콜라이더가 없다. → 생성기가 ToolCanvas에 트리거 BoxCollider(1000 × 850 × 1)를 미리 넣는다. VRCUiShape는 있는 콜라이더를 크기만 맞춰 쓰고 트리거를 유지하며(ClientSim 시험 — 비활성 복제본에 트리거를 넣고 켜도 트리거 그대로), 상호작용 레이(트리거 포함)도 닿는다. 지도 찍기의 패널 판정(`ToolPanel`)은 평면 계산이라 콜라이더와 무관.
  - 워크스루 레이어 대신 트리거를 고른 이유: VRChat UI 포인터가 워크스루 레이어를 잡는지 확실하지 않다. 트리거는 시험으로 확인.
- 프리팹 판 기록 정리: 튜토리얼 판 14 기록의 닫히지 않은 괄호(판 5 …)를 닫았다.

### 6-294. 작전 테이블 아군 호위 이름표 = HUD 마커 약어 (`ACO_TacticalMap`)
- **사용자 요청(2026-11-19)**: "CIC에서 VIP 표기 대상 확인해줘" → 적이 아닌 호위 유닛이 역할과 상관없이 모두 "VIP"(6-285)였다(아군 호위함 · 공격헬기 · 강습상륙함 모선까지) → "마커에 뜨는 거랑 동일한 이름으로 뜨게 가능할까?" → "둘 중에 코드를 덜 써도 되는 쪽으로"(색 구분 없음).
- 아군 호위 마커(초록, VipMarker 복제)의 이름표를 그 유닛의 `ACO_EscortUnit.MarkerLabel`(HUD 표적 마커와 같은 값)로: 수송기 VIP, 호송 트럭 CVY, 공기부양정 LCAC, 함대전 기함 CG, 아군 호위함 FFG, 아군 공격헬기 HEL, 강습상륙함 LHD. 약어가 비었으면 이름표를 숨긴다(사용자 "약어가 빈 유닛은 태그가 안 나오게"). 적 호위(폭격기)는 그대로 빨강 · 이름표 없음, 윙맨도 그대로.
- 지켜야 하는 대상(VIP · 기함)과 함께 싸우는 아군의 색은 구분하지 않는다(HUD도 같다).

### 6-299. HUD AOA 저속 보정 (`ACO_FlightHud`)
- **사용자 요청(2026-11-19)**: "정지했을 때 AOA 수치가 막 튀는데, 느릴 때 전방으로 아주 약한 벡터를 더하는 게 어때?" → 표시 방식은 "SAV 방식으로 가자"(부호 없음, 피치 · 요 중 큰 쪽).
- **원인**: HUD AOA는 SAV `AngleOfAttack`(기수 축과 공기 속도 사이 각 — 피치 · 요를 따로 구해 절댓값 큰 쪽)을 그대로 보였다. 정지하면 공기 속도가 0에 가까워 미세한 속도(착지 충격 · 흔들림)가 방향이 되어 0~180°로 튄다.
- **표시값**(`DisplayAoa`): SAV와 같은 식에 공기 속도 + 기수 방향 `AoaLowSpeedBias`(2 m/s) × (1 − 속도 / `AoaBiasFadeSpeed`(30 m/s)). 30 m/s(약 58kt) 위는 SAV 값과 같다. 표시만 — 물리 · 리미터 · 실속 경고는 SAV 값 그대로(SAV 수정 없음).
- FA-18E/F(ACO 포함)는 ZeroLiftAoA 0 · 바람 0 → 표시값 = 기수 축과 속도 벡터 사이 실제 각(옆미끄럼이 더 크면 그 값, 부호 없음).

| 경우 | 표시 |
|---|---|
| 정지 · 주기 | 약 0으로 안정 |
| 저속 활주 | 거의 0(약하게 보정) |
| 30 m/s 이상(이륙 후반 · 접근 · 착지) | SAV 값과 같음 |
| 기어 올림 | 지금처럼 숨김 |

### 6-301. 브리핑실 벽 지도 · CIC 작전 테이블 좌표 격자 (`ACO_CockpitMap` 벽걸이, `ACO_TacticalMap`)
- **사용자 요청(2026-11-19)**: "결과판에 좌표 뜨잖아, F6-8이면 어디쯤이야?" → "브리핑실 미리보기 지도랑 CIC 지도에 격자 넣어 줘" → 테이블 선은 "위에 보이게", 키패드 잔선은 "아니".
- **격자 정의 = 작전 기록판**(`ACO_MissionLog.GetGridMin/Max/Divisions` — 생성기 공역 ±20km, 10 × 10칸, 한 칸 4km). 열 A~J 서→동, 행 1~10 북→남. Bake가 지도의 `GridLog`에 작전 기록판을 넣는다(격자 메시가 있는 지도만). 선 메시는 처음 켜질 때 한 번(벽 지도는 공역 중심 · 축척이 바뀌면 다시).
- **벽 지도**(ACO_PlanMap 판 2): 선은 지형 위 · 공역 고리 아래(렌더 큐 3003, 깊이 검사), 이름표 20개 — 위쪽 가장자리 A~J, 왼쪽 1~10(글꼴 머티리얼 사본 큐 3005 — 바다 3001 뒤에 그려야 보인다). 조종석 지도는 격자 없음(GridFilter 없음).
- **작전 테이블**(Setup Check [고치기] = `EnsureTacticalGrid`, 테이블 생성기도): 선은 해수면 높이, ZTest Always(지형 위에 항상 — 렌더 큐 2600: 지형 뒤 · 마커 앞)(바뀜(6-317): 큐 2440 — CIC 도구 패널 금속 2449보다 앞)(바뀜(6-318): 깊이 판정 LessEqual · 높이 0.5mm — 바다 위에만, 섬 · 벽 · 사람에 가려진다), 둥근 테이블 원(MapRadius × `GridClip` 0.97) 안으로 자른다. 이름표 40개 — 북 · 남 A~J, 서 · 동 1~10, 원 둘레 바로 바깥, 보는 사람 쪽으로 돈다(바뀜(6-316): 테이블 면에 눕혀 고정, 모두 지도 북쪽이 위 — 지도 북쪽은 브리핑실 쪽)(유닛 이름표처럼). 네 모서리에서 A · J와 1 · 10이 겹쳐 첫 · 끝 이름표를 안쪽으로 0.3칸 민다.
- 테이블 선은 깊이 검사를 하지 않아 테이블과 눈 사이의 사람(아바타) 위에도 비친다(옅은 선 — 알파 0.35). 바뀜(6-318): 깊이 검사를 해서 더는 비치지 않는다.

| 경우 | 처리 |
|---|---|
| 새 지형 | 격자는 공역 기준이라 그대로 |
| 결과판 격자 설정 변경(칸 수 · 범위) | 두 지도도 같은 격자(이름표는 26칸까지 — 남는 이름표는 숨김) |
| 섬 안쪽(테이블) | 선이 땅 위에 보인다 |
| 테이블 원 밖 칸(모서리) | 선을 원에서 자름 |

- **확인**: 편집 모드에서 격자를 만들어 임시 카메라로 렌더 — 벽 지도(10 × 10, 위 A~J · 왼쪽 1~10, 공역 고리 안팎), 테이블(위 · 비스듬히, 원 안으로 잘림, 모서리 이름표 안 겹침). 실제 지형 · 유닛과 함께는 VR로(7-355).

### 6-302. HUD 그늘 (`ACO_FlightHud`, `ACO_HudSettings`)
- **사용자 요청(2026-11-19)**: "HUD에 선글라스처럼 그림자를 넣는 옵션 만들어 줘" → 흰 안개 · 안개 속 도시 · 비/폭풍 구름 위(아래 35° · 수평) 렌더로 비교 → "그늘은 크기별로 두고 XL 다음 화면 전체, 어두움 강도는 10% 단위로 조정 가능하게".
- **그늘**: 비행 HUD 뒤(Canvas 자식 Shade — ACO/RadarVertexColor, ZTest Always, 렌더 큐 3990: HUD 선 4010 · 글자 4000 앞에 그려 HUD 바로 뒤를 어둡게). 색 (0, 0.02, 0.03), 알파 = 진하기. 비행 HUD가 보일 때(조종 중 · 설정 미리보기)만. 표적 마커 · 레이더 · 점수판 뒤에는 없다.
- **크기**(`ShadeSize`): 0 S(타원 판 단위 26 × 15 + 흐려지는 폭 8) · 1 L(34 × 20 + 11) · 2 XL(40 × 25 + 14, 기본) · 3 화면 전체(판 ±2000 사각형 — 거리 20m에서 약 ±88°. 바뀜(6-324): 머리를 둘러싼 반지름 1m 구 — 옆 · 뒤도 덮는다). 판 단위라 HUD 크기 설정을 따라 커진다. 메시는 크기가 바뀔 때만 스크립트가 만든다.
- **진하기**(`ShadeStrength`): 0 = 끔(기본), 10~90%(0.1 단위). 리니어 색 공간이라 같은 수치가 눈에는 옅다 — 흰 구름 위 70%면 작은 글자 · 노란 경고까지 읽힌다.
- **설정 패널**: "HUD 그늘" 분류(6-303에서 왼쪽 열 비행 HUD 아래로) — 진하기(꺼짐 · 10~90%) · 크기(S · L · XL · 화면 전체). 로컬, 영구 저장 키 `hud_shade` · `hud_shade_size`. 번역 키 `set.cat.shade` · `set.row.darkness` · `set.shade.full`.
- 프리팹: ACO_FlightHud 판 5, ACO_HudSettings 판 6(Bake).

| 경우 | 처리 |
|---|---|
| 진하기 0 | Shade 꺼짐(비용 없음) |
| 크기 · 진하기 변경 | 메시는 크기 바뀔 때만, 색은 진하기 바뀔 때만 |
| 밤 · 어두운 하늘 | 이미 어두워 차이 적음(끄면 된다) |
| HUD 밝기 · 색 설정 | 따로 동작 |
| 화면 전체 | 바깥 풍경 전체가 어두워진다(선글라스) |

- **ClientSim 확인**: 실제 Udon 비행 HUD(설정 미리보기)에 화면 전체 70% · S 50%를 넣어 비 날씨 구름 위 머리 시점 렌더 — 메시(4 / 129 정점) · 알파 적용, 화면 전체는 시야 전체가 고르게 어두워짐. 설정 패널 렌더에 HUD 그늘 분류(진하기 · 크기) 줄.

### 6-303. 설정 패널 분류 다시 묶기 · 건 피퍼 크기 (`ACO_HudSettings`, `ACO_FlightHud`)
- **사용자 요청(2026-11-19)**: "종류별로 카테고리 다시 묶어 주고, 건 피퍼 사이즈 조정 기능도 넣어 줘" → 설계 확인 → "그렇게 해 줘".
- **배치**(ACO_HudSettings 판 7): 왼쪽 = 비행 HUD(표시 · 크기 · 밝기 · 건 피퍼 크기) · HUD 그늘 · HUD 색 · 크로스헤어 · 표적 마커 / 가운데 = 점수 패널 · 결과 · 안내 글자 · 무전 자막 + RESET / 오른쪽 = 레이더 · RWR · 일반(거리 단위 · 갑판 요원 · 구름 품질) · LANGUAGE(따로 — 누구나 찾게). 가운데에 레이더까지 넣으면 판 밖으로 넘쳐 오른쪽으로. 예전 '갑판 요원' · '그래픽' 분류는 '일반'으로 합쳤다(키 `set.cat.crew`는 줄 이름으로 다시 씀). 항목 번호 · 저장 키는 그대로라 저장된 설정은 바뀌지 않는다.
- **건 피퍼 크기**(`ITEM_PIPPER_SIZE`, 저장 키 `pipper_size`): x0.2~x2.0(처음 x0.5 → 사용자 "0.2까지 가능하게"), 0.1 단위, 기본 x1.0. `ACO_FlightHud.PipperScale` — 피퍼 고리 · 가운데 점(Pipper)을 키우고, 자식 거리 글자(Range)는 거꾸로 줄여 글자 크기를 지킨다(자리는 고리 가장자리를 따라감). HUD 크기 설정 위에 곱해진다. 기총을 고르지 않으면 피퍼는 원래처럼 숨김. 바뀜(6-321): 고리 반지름만 바뀌고 선 굵기 · 가운데 점은 그대로.
- 번역 키 `set.cat.general`(일반) · `set.row.pipper`(건 피퍼 크기). 번역 표 적용(Setup Check 번역 장치) 후 Bake — 라벨 128개.

| 경우 | 처리 |
|---|---|
| 기존에 저장된 설정 | 그대로(배치만 바뀜) |
| 피퍼 x2.0 | 고리 2배, 거리 글자 크기 그대로 |
| RESET | 피퍼 x1.0 |

- **확인**: 설정 패널 렌더(세 열 배치 · 판 안에 들어감), 피퍼 x2.0 적용 시 고리 2배 · 거리 글자 화면 크기 1.00배(되돌림).

### 6-304. 도시 차량 표시 색 — CIV 하늘색 · 미확인 짙은 노랑 (`ACO_TargetMarkers`)
- **사용자 요청(2026-11-19)**: "CIV 인식되었을 때 녹색 계열이 아니라 푸른색 계열로 해 줘" → 진한 파랑으로 바꾼 뒤 "아군 표시랑 똑같이 하늘색으로 해 주고 미확인은 조금 짙은 노랑색으로 해 줘".
- 시가지 정밀 타격(6-270) 도시 차량 마커 테두리 · 글자: 식별된 민간(CIV) 초록 → 아군과 같은 하늘색(0.4, 0.75, 1), 미확인(?) 회색 → 짙은 노랑(0.9, 0.72, 0.1). 목표(빨강 TGT)는 그대로. 민간과 아군 표시가 같은 색이다(둘 다 쏘면 안 되는 대상).
- 씬 값: Tuning `civ-marker-blue-1`(진한 파랑, 중간 단계) → `city-marker-colors-2`(머티리얼 ACO_MarkerCivilian · ACO_MarkerUnknown, ACO_HUD 프리팹 글자 색 — 이전 값일 때만, 씬 덮어쓴 값 지움). 생성기(`ACO_HUDBuilder.CivilianBlue` · `UnknownYellow`) · 스크립트 기본값도 같은 색.

### 6-305. 도시 차량 태그 숨김 (`ACO_TargetMarkers`)
- **사용자 요청(2026-11-19)**: "그냥 타겟만 남기고 태그는 지워 줘, 눈 아프니까".
- 시가지 정밀 타격의 도시 차량은 글자 없이 테두리 색만: 미확인 = 짙은 노랑 육각형, 식별된 민간 = 하늘색 육각형(6-304). 목표로 식별된 적 지휘 차량만 빨강 TGT 글자. `UnknownLabelColor` · `CivilianLabelColor`는 남겨 두지만 쓰지 않는다(다시 켤 때를 위해).
- **ClientSim 확인**: 정밀 타격 강제 시작 → 도시 상공 렌더: 멀리서 미확인 노랑 육각형 17개(글자 없음), 가까이(약 250m)에서 하늘색 9 · 노랑 6 · 빨강 TGT 글자 2.

### 6-306. 설정 미리보기를 조절 항목별로 (`ACO_HudSettings`)
- **사용자 보고(2026-11-19)**: "HUD 수정할 때 크로스헤어가 HUD랑 겹쳐서 잘 안 보여" → 항목별 미리보기 제안 → "그렇게 해 줘".
- 값을 바꿀 때(`PreviewFor(item)`): 비행 HUD(표시 · 크기 · 밝기 · 건 피퍼) · HUD 그늘 = 비행 HUD만 미리보기, 크로스헤어 미리보기는 바로 끈다. 크로스헤어 · 표적 마커 = 크로스헤어 · 마커 + RWR(같은 거리)만, 비행 HUD 미리보기는 끈다. HUD 색 · 글자 그림자 · 점수 패널 · 자막 · 레이더 · RWR · 일반 · RESET = 지금처럼 전부.
- 미션 중 실제 비행에서는 크로스헤어와 비행 HUD가 그대로 같이 보인다(미리보기만 바뀐다).

### 6-311. 튜토리얼 '비행 중' 쪽에 기어 · 플랩 · 브레이크 키 (`ACO_HUDBuilder.Tutorial`)
- 바뀜(6-322): 이 페이지 한국어 제목은 '조종 방법'.
- **사용자 요청(2026-11-19)**: "기어랑 플랩 브레이크 버튼 설명도 추가해 줘".
- 키는 기체의 SAV_KeyboardControls에서 키마다 연결된 기능(Rfunc5 G → DFUNC_Gear, Rfunc6 F → DFUNC_Flaps)으로 확인 — 처음엔 다이얼 순서로 짐작해 Backspace · C로 잘못 적었다(그 칸은 비어 있다). 브레이크는 DFUNC_Brake의 B(누르는 동안 — 땅에선 바퀴 브레이크, 공중에선 에어브레이크). 플레어 X(DFUNC_Flares LaunchKey)도 맞다.
- 데스크톱 칸에 두 줄 더함(`tut.p3.d8` 기어 G · 플랩 F, `tut.p3.d9` 브레이크 B (누르는 동안)), 한 · 영 · 일. 9줄이 들어가게 줄 간격 47 → 40, 글자 37/35 → 34/33, 아래 구분선 y 2 → -40, 아래 네 줄도 40 내림. VR 칸은 7줄 그대로(왼쪽 다이얼 줄에 플랩 · 브레이크 · 기어가 이미 있다).
- 튜토리얼 프리팹 판 16(Bake).
- **확인**: 한국어 · 일본어 렌더 — 마지막 줄이 구분선 위에 들어가고, 아래 설명 네 줄도 아래 줄 위에서 끝난다.

### 6-316. CIC 테이블 격자 글자 고정 · 지도 북쪽 = 브리핑실 쪽 (`ACO_TacticalMap.BuildGrid`, `ACO_InteriorBuilder.CicMapYaw`, Tuning `cic-map-north-briefing-1`)
- **사용자 결정(2026-11-19)**: "글자들은 고정된 거야? 빌보드야?" → "글자 그냥 격자 위에 고정시켜 줘" → 안 B(모두 북쪽이 위) → "대신 테이블 북쪽을 브리핑실 방향으로 돌려 줘".
- **글자**: 보는 사람 머리 쪽으로 0.1초마다 돌던 것(`FaceGridLabels`)을 없애고, 격자를 만들 때 한 번 테이블 면에 눕혀 놓는다(MapRoot 기준 `Euler(90, 0, 0)` — 위에서 볼 때 글자 위쪽이 지도 북쪽). 자리 · 크기 · 높이(해수면 위 3cm) 그대로.
- **지도 방향**: 브리핑실은 CIC 테이블의 서쪽(내부 모델 −X, 테이블에서 약 10m). CIC 테이블의 MapRoot를 테이블 기준 요 270°로 돌려 지도 북쪽(+Z)이 서쪽 = 브리핑실 쪽을 보게 했다. 동쪽 도구 패널 자리(지도 남쪽)에 서서 브리핑실 쪽을 보면 북쪽이 위, 글자도 바로 읽힌다.
  - 지형 · 바다 · 마커 · 격자 · 북쪽 삼각형 · CIC 커서 · 웨이포인트 · 지역 · UAV · 순항미사일 표시는 모두 MapRoot 기준이라 같이 돈다. CIC 찍기는 `MapRoot.InverseTransformPoint`로 지도 자리를 구해 돌린 지도에서도 맞다. 마커 방향(`localRotation = 대상 회전`)도 MapRoot 기준이라 맞다.
  - 테이블 루트(받침 · 도구 패널 자리 기준)는 돌리지 않는다 — 도구 패널은 동쪽 그대로(6-315).
  - 새로 놓을 때(`FitTacticalMap`)도 같은 방향. 이미 놓인 씬은 Tuning `cic-map-north-briefing-1`(요 0일 때만).
- 브리핑실 쪽(지도 북쪽)에 선 사람에겐 글자가 거꾸로 보인다(안 B의 대가).

| 경우 | 처리 |
|---|---|
| 도구 패널 자리(동쪽)에서 | 북쪽(A~J 줄)이 앞(브리핑실 쪽), 글자 바로 |
| 브리핑실 쪽(서쪽)에서 | 글자 거꾸로 |
| 벽 지도 · 작전 기록판 · 조종석 지도 | 그대로(북쪽 = 월드 북쪽) |
| 유닛 이름표 | 그대로 보는 사람 쪽으로 돈다 |

- **확인(플레이 모드 렌더)**: 위 · 도구 패널 자리 · 남쪽 · 브리핑실 쪽 — 북쪽 삼각형과 A~J 줄이 브리핑실 쪽, 패널 자리에서 글자가 바로 읽힌다, 섬 · 마커가 지도와 같이 돌았다.

### 6-317. CIC 도구 패널이 테이블 격자에 덮이던 것 (렌더 큐 — `ACO_RadarBuilder.TableGridQueue`, `ACO_HUDBuilder.CicSteelQueue`)
- **사용자 보고(2026-11-19)**: "격자가 CIC 도구 패널도 뚫고 보이는 것 같은데".
- **원인**: 테이블 격자는 지형 위에 늘 보이게 깊이 검사 없이(ZTest Always) 렌더 큐 2600에 그린다(6-301). 패널 판 · 받침(ACO_Cic_Steel, Standard 불투명)은 큐 2000이라 먼저 그려지고, 격자가 그 위를 덮었다. 패널 글자 · 버튼(UI, 3000)은 격자 뒤에 그려져 괜찮았고, 금속 테두리 · 판 둘레로 선이 지나갔다.
- **바뀐 것**: 순서를 지형 · 바다 · 마커(2000) → **격자 2440** → **CIC 금속 2449** → UI(3000). 패널이 격자 뒤에 그려지며 깊이 검사로 격자를 가린다.
  - 처음엔 금속을 2650으로 올렸는데, Standard 셰이더 불투명 모드는 큐를 2449까지만 허용해 머티리얼을 볼 때 2000으로 되돌렸다(경고 "Render queue value outside of the allowed range"). 그래서 격자를 2449 아래로 내렸다.
  - 금속 머티리얼은 고글 자리도 같이 쓴다(테이블 격자와 겹치지 않아 차이 없음).
- 적용: Tuning `cic-panel-over-grid-1`(금속 2449) · `cic-panel-over-grid-2`(격자 2440), 빌더도 같은 값. 2026-11-19 적용 — 머티리얼을 선택해 인스펙터 검사 뒤에도 2449 · 2440 유지 확인.
- **그대로인 것**: 격자는 여전히 깊이 검사가 없어 테이블과 눈 사이의 아바타 · 손 위에는 옅게 비친다(6-301에 적은 대로 — 알파 0.35). 바뀜(6-318): 격자가 깊이 검사를 하게 되어 큐 순서가 없어도 패널이 가린다(큐 값은 그대로 둔다).
- **확인(플레이 모드 렌더)**: 서서 · 옆 · 남쪽 · 비스듬히 — 격자선이 패널 테두리에서 끊긴다.

### 6-318. CIC 테이블 격자를 바다 위에만 (`ACO_RadarBuilder.TableGridZTest` · `TableGridLift`, Tuning `table-grid-sea-only-1`)
- **사용자 결정(2026-11-19)**: "벽 뒤에서 보이거나 그러진 않지?" → 확인해 보니 옆방(선원실 사물함 · 브리핑실 문 근처 벽)에서 테이블 격자선이 벽 너머로 옅게 비쳤다(깊이 검사 없음 + 씬에 오클루전 컬링 없음) → 스텐실로 "보이는 지도 위에만" 안을 냈는데 → "그냥 격자만 깔고 지형 위에는 깔지 말자".
- **바뀐 것**: 격자 머티리얼(ACO_MapGrid) 깊이 판정 Always → **LessEqual**, 선 높이 MapRoot 위 1mm → **0.5mm**(바다 판 −2mm보다 위, 가장 낮은 땅 윗면 1mm보다 아래 — 땅 칸 윗면은 최소 1mm, 20m 땅이면 1.65mm). 6-301의 "선은 지형 위에 늘 보이게"를 뒤집었다.
  - 바다 위에만 선이 보이고 섬에 가려진다. 벽 · 아바타 · 손 · CIC 패널 · 테이블 테두리에도 가려진다(벽 너머로 안 비친다). 바뀜(6-319): 섬이 반투명 윗면만이 되어 섬 밑 선이 옅게 비친다.
  - 렌더 큐 2440 · CIC 금속 2449(6-317)는 그대로 둔다(이제는 깊이 검사로 가려져 순서가 꼭 필요하진 않다).
  - 격자 글자(6-316)는 원래 깊이 검사를 해서 그대로.
- 적용: Tuning `table-grid-sea-only-1`(머티리얼 · 씬 선 높이), 빌더도 같은 값. 2026-11-19 적용 · 씬 저장.
- **확인(플레이 모드 렌더)**: 위 · 패널 자리 · 낮은 각도(섬 옆면이 선을 가린다) · 선원실 · 브리핑실 뒤쪽 · 복도 문 — 벽 너머로 선이 안 보인다.

### 6-319. CIC 테이블 지형 = 윗면 육각형만 · 반투명 80% (홀로그램) (`ACO_TacticalMap.TerrainSides`, 재질 `ACO_MapTerrainHolo`, Tuning `table-terrain-holo-1`)
- **사용자 결정(2026-11-19)**: "아니면 지형을 반투명하게 하면 어때?" → 득실 설명 → "기둥의 윗부분 육각형만 그리는 걸로 해 볼래? 반투명하게" → 플레이 모드 임시 렌더(지금 · 윗면 55% · 윗면 80%) → "홀로그램 같아서 꽤 괜찮은데? 80%로 가자".
- **지형 메시**: 칸마다 윗면 육각형(꼭짓점 6 · 삼각형 4)만 만든다 — 옆면(해수면 꼭짓점 6 · 삼각형 12)은 `TerrainSides`(기본 끔)일 때만. 메시가 약 1/2(꼭짓점) · 1/4(삼각형)로 줄고, 같은 꼭짓점 한도(65,000)에 칸을 두 배 담는다.
- **재질** `ACO_MapTerrainHolo`: `ACO/RadarVertexColor`(조명 없음 · 정점 색 × 흰색 알파 **0.8** · 깊이 쓰기 없음), 깊이 판정 LessEqual, 렌더 큐 **2450** — 바다 격자(2440, 6-318) 뒤라 섬 밑 격자가 옅게 비치고, CIC 패널 금속(2449)에는 가려지고, 벽 너머로 안 비친다. 예전 재질 `ACO_MapTerrain`(ACO/MapVertexColor 불투명)은 테이블에서 안 쓴다.
- 비스듬히 보면 높이가 다른 윗면 사이로 바다가 보여 층층이 쌓인 판처럼 보인다(홀로그램 느낌 — 사용자가 고른 모습). 마커 · CIC 표시는 그대로 선명하다(불투명 2000 또는 3000대).
- 적용: Tuning `table-terrain-holo-1`(씬 테이블 지형 렌더러 재질 교체 — 예전 재질일 때만), 테이블 빌더도 홀로그램 재질. 윗면만은 스크립트 기본값. 2026-11-19 적용 · Bake · 씬 저장.
- **확인(플레이 모드 렌더)**: 위 · 도구 패널 자리 · 낮은 각도 — 섬 윗면 반투명, 밑 격자 옅게 보임. 선원실에서 벽 너머로 안 비침. 지형 메시 칸 932개 = 꼭짓점 5,592 · 삼각형 3,728(칸마다 6 · 4).

### 6-320. 속도 벡터(플라이트 패스 마커) — 테두리에 붙이고 깜빡임, 90° 넘어도 가운데로 안 튐 (`ACO_FlightHud.UpdateVelocityMarker`)
- **사용자 결정(2026-11-19)**: "플라이트 패스 마커, 후진하거나 각도가 커지면 어떻게 돼?" → 지금 동작(약 89° 넘으면 가운데로 튐 · 모서리에서 방향 틀어짐) 설명 → "가장자리에 붙이고 깜빡이게" → 설계 → "진행해 줘".
- **창 안**(LadderWindow ±11 × ±10.5 판 단위 — 약 10° 안): 실제 방향, 깜빡임 없음.
- **창 밖**: HUD 가운데에서 속도 방향으로 곧게 뻗어 창 테두리에 닿는 자리(가로 · 세로를 따로 자르지 않고 같은 비율로 줄인다 — 모서리에서도 방향이 맞다).
- **기수에서 90° 넘음**(옆 · 뒤 미끄러짐, 후진, PSM — 투영이 뒤쪽): 예전엔 투영 실패로 (0, 0) — 가운데로 튀었다. 이제 속도의 기수 기준 위 · 아래 · 좌 · 우 성분 방향의 테두리. 정확히 뒤(옆 성분 < 속도의 1%)면 직전에 붙어 있던 방향(`_fpmEdgeDir`, 처음이면 아래 — 테일 슬라이드는 보통 아래로 떨어진다).
- **깜빡임**: 테두리에 붙은 동안 0.25초 켜짐 · 0.25초 꺼짐(`Time.time % 0.5` — ILS 바가 끝에 닿았을 때와 같은 주기). 마커 오브젝트를 켜고 끈다(다른 곳에서 끄고 켜지 않는다).
- **5 m/s 미만**: 가운데, 깜빡임 없음(예전과 같다). HUD 설정 미리보기는 정면 예시 값이라 가운데.

| 경우 | 위치 | 깜빡임 |
|---|---|---|
| 10° 안 | 실제 방향 | 없음 |
| 10° ~ 89° | 그 방향 테두리(모서리도 정확) | 있음 |
| 89° ~ 180° | 속도가 향하는 쪽 테두리 | 있음 |
| 정확히 후진 | 직전 테두리 방향(처음이면 아래) | 있음 |
| 5 m/s 미만 | 가운데 | 없음 |

- **확인(편집 모드에서 HUD 복사본에 함수 호출)**: 받음각 5° → (0, −7.16) 창 안 · 20° → (0, −10.5) 테두리 · 20° + 옆미끄럼 20° → (9.87, −10.5) 방향 유지 · 60° · 95° · 테일 슬라이드 150° → 아래 테두리 · 오른쪽 120° 미끄러짐 → (11, 0) 오른쪽 테두리 · 정확히 뒤 → 직전 아래 테두리 · 3 m/s → 가운데. 테두리 상태는 깜빡임 꺼진 시점에 꺼져 있었다.

### 6-321. 건 피퍼 크기를 바꿔도 선 굵기 그대로 (`ACO_FlightHud.ApplyPipperScale` · `BuildPipperMesh`)
- **사용자 결정(2026-11-19)**: 피퍼 크기 예시(6-303)에서 "×2면 선도 2배로 굵어진다" → "그대로"(선 굵기 고정) → 설계 → "진행해 줘".
- 예전엔 피퍼(`Pipper`)를 통째로 키워 고리 선 · 가운데 점도 같이 굵어졌다. 이제 피퍼 크기는 1로 두고, 고리 메시를 크기마다 한 번 실행 중에 새로 만든다(원본 메시 에셋 `ACO_FHud_Pipper`는 그대로 — 빌더와 같은 꼭짓점 · 삼각형 순서, 고리 36칸 · 점 12칸).
- 고리 반지름 = 1.3 × 크기, 선 굵기 0.13 · 가운데 점 반지름 0.13 고정. 아주 작을 때는 고리와 점이 붙지 않게 선 ≤ 반지름의 1/4, 점 ≤ 반지름의 1/5.
- 거리 글자(자식 `Range`): 크기 1 그대로, 자리만 처음 자리(1.7, −1.9) × 크기 — 고리 오른쪽 아래 가장자리를 따라간다.
- 메시 필터가 없는 예전 구성이면 통째로 키운다(예전 동작).

| 크기 | 고리 반지름 | 선 굵기 | 가운데 점 |
|---|---|---|---|
| ×0.2 | 0.26 | 0.065 | 0.052 |
| ×0.5 | 0.65 | 0.13 | 0.13 |
| ×1.0 | 1.3 | 0.13 | 0.13 |
| ×2.0 | 2.6 | 0.13 | 0.13 |

- **확인**: HUD 복사본에서 ×0.2 · ×1 · ×2 메시 값이 표와 같다(거리 글자 (0.34, −0.38) · (1.7, −1.9) · (3.4, −3.8)), 렌더로 예전(통째 확대)과 나란히 — 새 방식은 굵기가 같고 ×0.2에서도 고리 · 점이 떨어져 있다.

### 6-322. 튜토리얼 3페이지 제목 '비행 중' → '조종 방법' (`tut.p3.title`, 튜토리얼 판 17)
- **사용자 결정(2026-11-19)**: 업데이트 노트 "튜토리얼 비행 중 쪽에" → "쪽을 페이지로 전부 바꿔 줘 · 비행 중이란 단어도 어색" → 안(비행 조작 · 조종 방법) → "조종 방법이라고 하자".
- 제목 `3 / 9   조종 방법` · `How to Fly` · `操縦方法`(2페이지 '출격 방법' · How to Sortie · 出撃の手順과 짝). 처음엔 한국어만 바꿨다가 사용자 "영어 일본어도 맞춰 줘"로 셋 다(튜토리얼 판 18).
- 업데이트 노트(한국어)의 '쪽'(페이지 뜻)은 '페이지'로. 개발 문서의 '쪽' 표기는 그대로 둔다.

### 6-323. 크로스헤어 미리보기는 함내에서도 보임 (`ACO_TargetMarkers.UpdateCrosshair`)
- **사용자 보고(2026-11-19)**: "크로스헤어 설정할 때 미리보기가 안 보여".
- 원인: 크로스헤어는 머리가 함내 영역(`ACO_InteriorZone` Systems) 안이면 숨기는데(`!_inInterior`), 이 조건이 미리보기보다 먼저 걸렸다. HUD 설정 패널이 함내 영역 안에 있어서 6-306(조절한 항목만 미리보기) 이후 크로스헤어 · 크기 · 거리 · 표적 마커 크기를 조절할 때 아무것도 안 보였다.
- 바뀐 것: 미리보기 중(`_previewUntil`)이면 함내에서도 보인다. 미션 중 표시는 예전처럼 함내에서 숨긴다.

| 상황 | 크로스헤어 |
|---|---|
| 함내 · 설정 조절 직후 PreviewTime(6초) | 보임 |
| 함내 · 미션 중 | 숨김(예전과 같다) |
| 함 밖 · 미션 중 | 보임 |
| 크로스헤어 끔(ShowCrosshair) | 미리보기 중에도 숨김 |

### 6-324. HUD 그늘 '화면 전체' = 머리를 둘러싼 구 (`ACO_FlightHud.BuildShade` · `PlaceShade`)
- **사용자 보고(2026-11-19)**: "HUD 그늘 화면 전체로 설정해도 정면 180도밖에 되지 않아".
- 원인: 화면 전체가 HUD 판(기체 정면 20m) 위의 평평한 사각형(±2000 판 단위 ≈ ±88°)이라, 고개를 옆 · 뒤로 돌리면 그늘 밖이었다.
- 바뀐 것: 화면 전체면 그늘 메시를 단위 구(위도 12 × 경도 24, 꼭짓점 325)로 만들고, 그늘 오브젝트를 머리 자리(비행 HUD Root 원점)에 반지름 1m로 놓는다. 판(Canvas)의 크기 · 거리를 거슬러 놓으므로 HUD 크기 · 거리 설정과 상관없이 같다. 셰이더(ACO/RadarVertexColor)가 양면 · ZTest Always · 큐 3990이라 구 안에서는 어느 방향이든 한 겹만 어두워지고, HUD 선 · 글자(4000 · 4010)는 그 위에 그대로 밝다.
- S · L · XL은 예전과 같다(판 위 타원 — 그늘 오브젝트 원래 자리 · 크기로 되돌린다). 다시 놓는 것은 크기 · 판 크기 · 거리가 바뀔 때만.

| 경우 | 처리 |
|---|---|
| 화면 전체 · 정면 | 예전과 같은 진하기 |
| 화면 전체 · 옆 · 뒤 · 위 · 아래 | 같은 진하기로 덮임(예전엔 그늘 없음) |
| HUD 크기 · 거리 바꿈 | 구는 머리 자리 · 반지름 1m 그대로 |
| 화면 전체 → XL 등 | 판 위 타원, 원래 자리로 |
| 설정 미리보기(함내) | 비행 HUD 미리보기 동안 방 전체가 어두워진다(예전엔 앞쪽만) |

- **확인(편집 모드 HUD 복사본)**: 화면 전체 ×1 · 20m, ×2 · 20m, ×0.5 · 8m — 구 중심이 Root에서 0m, 반지름 1.000m. XL로 바꾸면 원래 자리(0.4, −0.6, 0.5) · 크기 1로 돌아감.

### 6-325. 이전 버전 인스턴스 알림(6-296) 일단 끔
- **사용자 결정(2026-11-19)**: "인스턴스 버전 알림 일단 비활성화하자".
- 씬의 `ACO_VersionGuard` 오브젝트(BOARD 아래)를 꺼 두었다 — 작전판 위 알림 띠가 뜨지 않는다. 스크립트 · 프리팹 · 빌드 번호 넣기(빌드 때)는 그대로라 오브젝트를 다시 켜면 예전처럼 동작한다. Setup Check는 꺼진 오브젝트도 찾으므로 "없음" 경고를 내지 않는다(자리 확인만).
- 업데이트 노트(2026-11-19)에서 알림 줄을 뺐다. 업데이트 노트 보드(`ACO_UpdateBoard`)는 다른 것이다.

### 6-327. 버전 확인 — 우르르 들어간 새 인스턴스에서 "다른 버전"이 뜨던 것 (`ACO_VersionGuard`, 프리팹 판 2)
- **사용자 보고(2026-11-20)**: "새로 만든 인스턴스였는데도 버전 다르다고 뜨던데" → 원인 후보(연 사람이 기록 못 함 · 전송 실패) → "인스턴스에 한 번에 우루루 들어가긴 했거든" → 설계 → "고치기만 하고 꺼 둬".
- **원인**: 인스턴스 번호는 연 사람이 `Start`에서 "오너이고 혼자(GetPlayerCount ≤ 1)"일 때만 기록했다. 여럿이 한꺼번에 들어가면 연 사람이 월드를 로딩하는 사이 인원이 늘어 기록을 건너뛰고, 그 뒤로 기록하는 사람이 없어 15초 뒤 모두(연 사람 포함)에게 "다른 버전"이 떴다. `Start`는 네트워크 준비 전일 수 있어 오너 판정 · 보내기도 불안했다.
- **바뀐 것**:
  - 기록하는 사람 = **내 OnPlayerJoined 때 마스터**(`Networking.IsMaster`)이고 번호가 비었을 때. 빈 인스턴스에 처음 들어온 사람만 들어온 순간 마스터다 — 이미 사람이 있는 인스턴스(옛 버전 포함)에 들어온 사람, 나중에 마스터를 넘겨받은 사람은 기록하지 않는다(6-296의 막으려던 경우 그대로). 오너가 아니면 먼저 오너를 가져온다.
  - 보내기 실패(`OnPostSerialization` 실패)면 1초 뒤 다시 보낸다(`ResendStamp`).
  - 기다리는 시간 `CheckTimeout` 15 → **60초**(내 입장 때부터) — 그 전엔 노란 "확인 중". 연 사람이 다른 사람보다 늦게 로딩돼도 빨간 알림이 먼저 뜨지 않는다. 늦게 번호가 오면 곧바로 정상(예전과 같다).
- 씬 오브젝트는 여전히 꺼 둔다(6-325, 사용자 "고치기만 하고 꺼 둬"). 다시 켜면 이 동작.

| 경우 | 결과 |
|---|---|
| 혼자 새 인스턴스 | 정상 |
| 여럿이 우르르 새 인스턴스(연 사람 로딩 느림) | 잠깐 노란 "확인 중" → 연 사람이 기록하면 정상 |
| 업데이트 전 인스턴스에 새 버전으로 | 번호 없음 → 60초 뒤 빨간 알림(의도) |
| 업데이트 전 인스턴스에서 옛 마스터가 나감 | 넘겨받은 사람은 기록 안 함 → 빨간 알림 그대로 |
| 연 사람이 기록 직후 나감 | 번호는 동기화돼 남는다 → 정상 |
| 연 사람이 기록 전에 나감(드묾) | 60초 뒤 빨간 알림 |

### 6-336. 락온 중에도 크로스헤어 유닛 이름표
- **사용자(2026-11-20)**: 칼리번 부위에 크로스헤어를 맞춰도 정보가 안 떴다 → 락온 중이라 이름표가 락온 표적에만 고정돼 있었다 → "식별하기 쉽게 크로스헤어에 있는 것 정보도 띄워줘".
- `ACO_TargetMarkers`: 락온 표적(주 표적은 체력 바 + 이름표, 나머지는 이름표)에 더해, 시선 정면(LookAngle 4°) 안의 가장 가운데 유닛에도 이름표(종류 · 거리)를 띄운다. 체력 바는 그대로 주 락온 표적에만. 락온이 없으면 전처럼 크로스헤어 유닛에 이름표 + 체력 바.

### 6-340. 조종사 레벨 · 칭호 표시(1단계) — 하이스코어 · 로스터 · 머리 위 이름표
- **작은 아바타 겹침(2026-11-24, 사용자 "작은 아바타는 이름표가 VRChat 원래 이름표랑 겹치던데")**: 머리 위 높이 · 크기는 눈높이(1.6m 기준)에 비례하는데, VRChat 이름표는 아바타가 작아져도 거의 그대로라 작은 아바타에서 겹쳤다. 높이에 최소값 `MinHeightAboveHead`(0.64m — 보통 아바타 높이와 같음)를 둬서 작은 아바타도 그 아래로 내려가지 않는다. 큰 아바타는 지금처럼 `HeightAboveHead × 크기`. 글자 크기는 그대로(최소 40%).
- **사용자 결정(2026-11-21)**: "자신의 업그레이드 수준을 다른 사람에게 보이게, 총 업그레이드 수를 레벨로" → 숫자(`Lv 87`). 표시는 하이스코어 · 브리핑실 로스터 · 아바타 머리 위(출격하지 않았을 때만), 머리 위는 로컬 설정으로 끄고 켠다(25m). 칭호 · 도전과제는 2단계(목록 `Docs/TITLE_LIST.md`).
- **레벨** = 그 사람의 강화 저장 키 `aco_up_*` 31개 단계 합(0 ~ 310, 최대면 금색). 새 저장 키 없이 계산만 — 다른 사람 화면도 PlayerData로 읽는다(동기화 코드 없음). 저장값이 아직 안 왔으면(`aco_ver` 없음) 비워 둔다.
- **칭호 자리**: 저장 키 `aco_title`(칭호 ID string) → 번역 표 `title.<ID>`. 표에 없는 ID면 숨긴다. 고르기 · 판정은 2단계.
- **읽기**: `ACO_PlayerProgress.GetPlayerLevel(p)` · `GetPlayerLevelMax()` · `GetPlayerTitleText(p)` · `FormatLevel(lv)`(번역 `pilot.lv` = "Lv {0}").
- **하이스코어판**: `PILOT · LV · BEST CR` 칸(`log.bestcol`). **로스터**: `Lv 142  이름  칭호(작게)`.
- **머리 위 이름표**(`ACO_PilotTag`, 프리팹 `ACO_PilotTags` — 글자 32개, Setup Check가 씬에 놓고 Bake가 진행도 · TAC 네임 · 플레이어 기체 · HUD 설정을 잇는다)
  - 두 줄: 칭호(없으면 생략) / `Lv 142  TAC 네임`(없으면 VRChat 이름). 머리 뼈 위 0.32m × 눈높이/1.6, 크기도 눈높이에 비례(0.4 ~ 4배), 나를 향한다.
  - 25m 안 가까운 순 32명. 0.5초마다 고르고, 글자는 그 사람의 저장값이 바뀔 때(`OnPlayerDataUpdated` — 레벨 · 프레스티지 · 칭호) · 저장값이 처음 올 때(`OnPlayerRestored`) · 언어(`LocalizationChanged`) · TAC 이름 변경(`ACO_TacName.GetVersion`) · 새 칸에서만 다시 쓴다(안전 갱신 30초 — 2026-12-01, 예전엔 2초마다 모두). 위치는 매 프레임(보이는 것만). 내 이름표는 그리지 않는다.
  - 플레이어 기체의 SAV 좌석(조종석 · 뒷자리 — `SaccEntity.SeatedPlayers`)에 앉으면 숨긴다. 갑판 · 브리핑실 · CIC는 미션 중에도 보인다.
  - HUD 설정 일반 **PILOT TAGS**(`ITEM_PILOT_TAGS`, 저장 ID `pilot_tags`, 기본 켬, 로컬).
- **경계**: 강화 안 한 사람 Lv 0 · 강화를 사면 2초 안에 반영 · 항목을 더하면 최대도 오른다 · GoGo Loco류 아바타는 좌석 판정이 틀릴 수 있다(아바타 쪽 — 손대지 않기로 함).

### 6-341. 조종사 기록 · 칭호(2단계) — 기록 저장, 칭호 판정, 조종사 기록판
- **사용자 결정(2026-11-21)**: 칭호 71개(목록 `Docs/TITLE_LIST.md`). 단계마다 다른 칭호, 저장은 분류마다 값 하나. 보스(네임드 에이스 5 + 거대 보스 5)마다 사냥꾼 · 정복자 · 처형인(혼자 S랭크) · 공략대. 보스 격추는 **보스 페이즈 클리어**로 판정(킬 수가 아니다). 솔로 · CIC는 지금 보상 판정(출격 / CIC만 20%)과 같은 조건. 비행 시간 자유 비행 포함, CIC만 쓴 미션 격추도 누적 격추에.
- **저장(ACO_PlayerProgress, 내 PlayerData)**: `aco_stat_clears` · `aco_stat_clears5` · `aco_stat_kills` · `aco_stat_flight`(초) · `aco_stat_cic_best` · `aco_stat_cic_kills`, 보스마다 `aco_boss_<ID>_kills` · `aco_boss_<ID>_flags`(1 S · 2 솔로 · 4 4인), 칭호 `aco_title`. 보스 ID: borderless · luna · twins · shade · mrs · fortress · landship · lance · submarine · caliburn(페이즈 모듈 `GetAchievementId`). 불러오기 전에 쌓인 값은 불러온 값에 더한다.
- **세는 때**: 보상 때 한 번, 참가한 미션만(출격 또는 CIC만 — 보상 0인 구경은 아님).
  - 성공 +1, 본 페이즈(보너스 뺀 `GetMainPhaseCount`) 5면 5페이즈 +1, 격추 += 이번 미션 내 격추, CIC만이면 최고 · 누적.
  - 보스: 페이즈가 끝날 때 `WasLastPhaseCleared`(물러남 · 건너뜀 아님, 새 동기화 `_lastPhaseSkipped`)이고 그때 참가 중이었으면 이번 미션 보스 비트 → 보상 때 격추 +1. 미션이 실패해도 센다. 이미 끝난 페이즈(중간 참가)는 세지 않는다.
  - S랭크면 S, 그리고 **미션 시작부터 있었고**(들어온 시각 < 시작) 내가 출격했으면 출격 인원(미션 중 로스터 기체 조종석에 앉은 서로 다른 사람 — `Vehicles` · `SeatedPlayers[PilotSeat]`)이 1명 → 솔로, 4명 이상 → 4인. 뒷자리 · CIC만은 출격이 아니다. 출격 뒤 나간 사람도 센다.
  - 비행 시간: 조종석 + 떠 있음(SAV `Taxiing` 아님), 1분마다 · 내릴 때 저장.
- **칭호 판정 · 기록판(`ACO_PilotRecord`, 프리팹 `ACO_PilotRecord` — Setup Check가 선원실 업데이트 노트 보드 바깥쪽 사물함(레이아웃 y +0.15 — 크레딧 보드 반대쪽은 사물함이 없다)에, Bake가 진행도 · 효과음)**: 얻음 = 분류 값 ≥ 기준(비행은 시간 × 3600초), 보스는 격추 ≥ 1 / 비트.
  - 사용자 결정(2026-11-21): "캐비닛에 붙여서 슬라이드로 확인하고 클릭해서 보이게" → 크레딧 보드와 같은 판(0.62 × 0.95m, 8도 기댐) · 스크롤.
  - 위: 기록 두 줄 · `장착 중: 칭호`. 아래: 목록 스크롤(끌기 · 스크롤바 · ▲▼ 반 화면) — 줄 96개(분류 제목 17 + 칭호 71, 쓰는 만큼 켠다, `ACO_PilotRecordRow`). 칭호 줄 = 이름 · 진행(위) / 조건(아래 작게).
  - 얻은 칭호 줄을 누르면 장착, 장착 중이면 해제(바로 저장). 못 얻은 줄 · ??? · 분류 제목은 거절음. 장착 중 = 노랑 + `*` + 진한 바탕, 얻음 = 초록, 못 얻음 = 흐림.
  - 한 번도 클리어하지 않은 보스는 `???`. 장착 칭호가 조건에 안 맞게 되면(기준을 올림 등) 푼다.
  - **아이콘**(사용자 "기록마다 아이콘, 도전과제마다 아이콘, 등급별로는 색만"): `Textures/Icons/aco_icon_rec_*`(`Tools/aco_icons.py` REC_ICONS — 레벨 쉐브론 · 성공 깃발 · 5페이즈 막대 · 격추 레티클 · 비행 스톱워치 · CIC 최고 레이더+별 · CIC 누적 레이더+막대 · 보스 왕관, 보스 칭호 종류 사냥꾼 레티클+왕관 · 정복자 왕관+S · 단독 왕관+조종사 · 공략대 왕관+조종사 넷). 기록 칸 = 아이콘 · 이름 · 값 2열 × 4줄, 분류 제목 · 칭호 줄 · 장착 중 칭호에 아이콘.
  - 등급 색(`TierColors`): 못 얻음 회색, 분류 안 순서대로 1 동 · 2 은 · 3 금 · 4 하늘 · 5 보라 · 6 빨강. 보스 종류는 사냥꾼 동 · 정복자 은 · 단독 금 · 공략대 하늘(`BossKindTiers`).
  - **칭호 앞 아이콘(머리 위 이름표 · 로스터)**: 사용자 "A(칭호 줄 앞)". 아이콘 12개를 한 장(`Textures/Icons/aco_rec_icons.png`, 4 × 3칸)으로 묶은 TMP 스프라이트 묶음 `aco_rec_icons.asset`(`ACO_HUDBuilder.CreateRecIconSpriteAsset`). `ACO_PlayerProgress.GetPlayerTitleText`가 `ACO_PilotRecord.GetIconTag`(등급 색 `<color><sprite name=… tint=1></color>`)를 앞에 붙인다 — 이름표 글자(프리팹)와 로스터 글자(Bake)에 스프라이트 묶음을 넣는다.
  - 혼자 S랭크 칭호 이름(2026-11-21 사용자): "단독 정복자" → **처형인** / EXECUTIONER / の処刑人(ID `boss_<보스>_solo`는 그대로). 이름표 글자는 전용 재질 `ACO_PilotTagText`(짙은 그림자 + 얇은 외곽선 — "글자가 너무 안 보인다").
  - **전문 분야 칭호 7개**(사용자 "공대공 특수무장 전부 업그레이드하면 전투기 파일럿 …" + 추천 4개): 특수 대공 · 특수 대지 · 폭탄 · 기체 · 일반 미사일 분류 강화 모두 최대, 멀티롤(대공 + 대지), 무기고(특수무장 모두 해금 — `ACO_Loadout.SpecialIds`). 저장값 없음(지금 강화 단계 · 해금으로 판정), 레벨 다음 분류 `GROUP_ROLE`, 금색, 아이콘은 강화 탭 아이콘 + `rec_role_multirole` · `rec_role_arsenal`. 강화 항목 · 특수무장이 늘면 다시 따야 한다(장착도 풀림). 칭호 78개.
- **번역**: `title.<ID>` 71개, `title.boss.<ID>`, `title.cat.*`, `title.cond.*`, `record.*`.
- **경계**: 한 번에 페이즈 둘이 끝난 걸 받으면 마지막만 판정(페이즈 사이 대기가 있어 드묾) · 출격 인원은 0.5초마다 보므로 아주 짧은 탑승은 놓칠 수 있다 · 방장이 바뀌어도 동기화된 결과 · 랭크 · 페이즈 값을 읽는다.

- **6-340 표시 위치 바뀜(2026-11-21, 사용자 결정)**: 레벨 · 칭호는 하이스코어판 · 머리 위 이름표에만. 작전 콘솔 명단 칸 카드는 머리줄 `1번기` 옆에 콜사인(TAC 네임), 격납고 패널 출격 명단은 콜사인 + 닉네임(번호 · 상태는 그대로). 게임 진행 `TacNames`는 Bake가 넣는다.

### 6-345. 출력 · 기동성 적용 단계 — 산 강화는 그대로, 기체에 넣는 단계만 고르기
- **사용자 결정(2026-11-21)**: 기동성 강화가 너무 높아 조종이 어려운 사람을 위해, 상점 설명 칸에서 한 단계씩 고른다. 일단 출력 · 기동성만.
- **저장**: PlayerData `aco_set_mobility` · `aco_set_engine`(int — -1 = 최대(구매 따라감), 0~ = 고정). 보유 단계에 닿으면 -1로 저장(새로 산 단계도 따라간다). 보유보다 큰 값은 보유까지만.
- **적용**: 탑승할 때(`ACO_VehicleUpgrades.Apply`) 출력 = 추력 배수, 기동성 = 롤 · 피치 · 요 · 양력 · 고받음각 · G 리미터를 모두 적용 단계 기준으로. 조종사 레벨 · 칭호 · 상점 단계 표시 · 가격은 보유 단계 그대로. 바꾸면 다음 탑승부터(자유 비행에서 남겨 둔 사양도 탑승 때 다시 계산).
- **UI**: 기체 탭에서 출력 · 기동성을 고르고 한 단계 이상 샀으면 구매 버튼 왼쪽에 `−` `+` `최대`. 설명 칸에 `적용 단계: 최대(구매 따라감) +30%` 또는 노랑 `적용 단계 Lv 7/10 +21%`, 줄의 효과 칸도 낮췄으면 적용 값(노랑). 출격 카운트다운 · 미션 시작 중 잠금.
- 보상 · 점수 · S랭크와 무관. 다른 사람 화면 동기화 없음(세기 값은 조종사 화면에서만 쓴다).

### 6-347. 데칼 스튜디오 미리보기 기체 E/F 전환
- **사용자 결정(2026-11-21)**: 데칼 스튜디오 탭 줄 오른쪽 끝에 `F/A-18E` / `F/A-18F` 버튼. 처음은 E형, 누를 때마다 미리보기 기체만 바뀐다(실제 기체 형식은 명단 카드 — 저장 없음, 로컬).
- **미리보기 모델**: 설치 도구 `Install In Decal Studio Preview`가 SampleRoot 아래 미리보기 모델(Main.E가 있는 것)에 E형 프리팹과 같은 F 부품(동체 · 캐노피 · 조종석 · 착륙장치 · 좌석 · 뒷자리 좌석, 꺼 둠)을 넣고 `PreviewEObjects` · `PreviewFObjects`에 잇는다. 복사본의 충돌체는 지운다(데칼 건은 미리보기의 단순화 충돌체 FA-18F_corrider를 그대로 겨눈다).
- 데칼 · 라운델 · 헐 넘버 · 격추 마크는 기준점이 같아 E/F 같은 자리. F에만 있는 면(뒷캐노피 부근)에 찍으면 E에서 떠 보일 수 있다.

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

### 6-356. 동적 폰트 아틀라스 점검 (`ACO_FontAtlasGuard`)
- **증상(2026-11-22 업로드, 사용자 영상)**: 정찰 UAV 마커에 다른 유저 콜사인, 적 전투기 마커에 JAMMED · FLAK · CLB, ECM 차량을 부숴도 `ECM VEHICLE 0/3`, SCORE · TIME이 29초 동안 그대로.
- **원인**: VRChat 로그 — 22:05:40 일본어 이름 플레이어(草壁 アキラ · アオサノリ)가 들어온 직후부터 `TMP_FontAsset.TryAddCharacterInternal` NullReferenceException이 매 프레임(영상 구간 5,910번). `ACO_PretendardJP SDF`(한국어 폰트의 대체 폰트)의 `m_AtlasTextureIndex`가 3인데 `m_AtlasTextures[3]`이 비어 있었다(텍스처는 0~2번 3장, 커밋 11-19에선 2). 에디터에서 일본어 문장을 그리며 TMP가 글자를 자동으로 더하다 그림판이 차 새 장으로 넘어갔는데 새 텍스처가 저장되지 않은 것. TMP는 `DoRebuilds`에서 글자를 차례로 다시 그리다 예외가 나면 그 뒤 순서는 갱신하지 않고 대기열도 비우지 않아, 마커는 움직이는데 글자는 예전 유닛 것으로 남았다. TMP의 `Clear Dynamic Data On Build`는 VRChat 업로드(에셋 번들 빌드)에서 돌지 않아 에디터 상태가 그대로 올라간다.
- **고침**: 일본어 폰트 에셋을 커밋(11-19) 상태로 되돌렸다(자동으로 쌓인 글자만 사라짐 — 게임 중에 다시 만들어진다).
- **재발 방지**: `ACO_FontAtlasGuard` — ACO 폴더의 동적 TMP 폰트에서 지금 쓰는 장(`atlasTextureCount − 1`)까지 텍스처가 하나라도 비었거나 범위를 넘으면 깨진 것으로 본다.
  - 업로드 · Build & Test 직전(빌드 요청 콜백, 순서 14 — 네트워크 ID 정리 다음): 깨진 폰트를 `ClearFontAssetData(true)`로 비우고 저장, 경고 로그.
  - Setup Check `패널 / HUD`: 오류로 표시, [고치기] = 같은 처리.
  - 정상 폰트는 건드리지 않는다(한국어 `ACO_Pretendard SDF`는 장 번호 4 · 텍스처 5장으로 정상).

### 6-355. 튜토리얼 — 조종사 레벨 · 칭호 (`ACO_HUDBuilder.Tutorial`, 프리팹 v19)
- **사용자 요청(2026-11-22)**: "튜토리얼에 레벨이랑 도전과제에 관한 내용도" + "마지막 페이지 지도에 선원실 칭호 관련 내용도".
- 4쪽 제목 `크레딧과 강화` → `크레딧 · 강화 · 조종사 기록`(사용자: "칭호라 하지 말고 조종사 기록이라 하자"). ★ 두 줄 추가: `tut.p4.r5`(조종사 레벨 = 강화 단계 합, 머리 위 이름표 칭호 · 레벨 · 콜사인, 설정 PILOT TAGS로 끔), `tut.p4.r6`(선원실 조종사 기록판 — 기록, 칭호 장착(개수는 쓰지 않는다), 강화 분류 · 보스 칭호, 만나지 않은 보스는 가림). 줄 자리 330 · 240 · 135 · 15 · −110 · −270(6줄 아래끝이 구분선 위).
- 9쪽 지도 선원실 사진 설명 `선원실 · 설정` → `선원실 · 설정 · 조종사 기록`.

### 6-361. 조종사 기록판 탭 — 일반 칭호 / 보스 칭호
- 사용자: "보스 기록판은 별도의 다른 페이지로" → 셰브론 넘기기 안 → "탭 형식으로 하는 건 어때? 데칼, 라운델처럼" → "ㄱㄱ". 보스가 늘며 목록이 101줄(한도 104)이 되어 나눴다.
- 화면: 제목 · 기록 칸 7개 · 장착 중 칭호는 그대로(두 탭 공통). 장착 중 칭호 아래 · 목록 위 왼쪽에 탭 둘(데칼 스튜디오 탭과 같은 230 × 56, 고른 탭 밝은 초록 · 나머지 어두운 초록): **[일반 칭호]**(레벨 · 전문 분야 · 미션 성공 · 5페이즈 · 격추 · 비행 시간 · CIC — 46줄) / **[보스 칭호]**(보스 11종 × 제목 1 + 칭호 4 — 55줄). 목록 창은 탭 줄만큼 줄였다(위 455 → 390). 목록 줄 104 → 80(긴 쪽 55 + 보스 5종 여유 — UI 오브젝트도 줄어든다).
- 구현: `ACO_PilotRecord` — `_tab`(로컬, 처음 일반), `SetTab`(바뀌면 그 탭 칭호만 다시 그리고 맨 위로), 탭 버튼 색(`TabButtons` · `TabOn` · `TabOff`), 줄 부족 검사는 탭별(일반 칭호 + 분류 제목 / 보스 × 5). `ACO_PilotRecordRow` Index −3 = 일반 탭, −4 = 보스 탭. 번역 `record.tab.general`(일반 칭호 · GENERAL · 一般称号) · `record.tab.boss`(보스 칭호 · BOSS · ボス称号). 프리팹 ACO_PilotRecord 판 4.

| 상황 | 처리 |
|---|---|
| 탭 상태 | 로컬(보는 사람마다 따로), 처음엔 일반 칭호 |
| 탭을 바꿀 때 | 그 탭 목록을 바로 다시 그리고 스크롤 맨 위 |
| 이미 고른 탭을 다시 누름 | 그대로(눌림 소리만) |
| 보스 탭에서 칭호 누르기 | 지금처럼 달기 / 다시 누르면 떼기 — 위 "장착 중"에 바로 보임 |
| 아직 못 본 보스 | 지금처럼 "???" |
| 언어 바꾸기 | 탭 이름은 번역 라벨, 목록은 보고 있는 탭을 새 언어로 다시 그림 |
| 줄이 모자람 | 탭별로 검사해 로그 경고(보스를 많이 늘렸을 때) |
| VR 레이저 / 데스크톱 클릭 | 기존 스크롤 버튼과 같은 UI 버튼 |

### 6-365. 뒷자리 보상 · WSO 칭호 (`ACO_PlayerProgress.ReportRearSeat` · `RearSeatShare`, `ACO_WsoWeapon`, `ACO_PilotRecord`)
- **후방석 성공 → 한 미션 최고(2026-11-24 사용자 "미션성공에서 한미션 최고격추수로 바꾸는게 어때? 어차피 미션성공은 같이 세는거아냐?", 기준 "10기 25기 50기", "CIC도 최고/누적으로 합치는게 어때?" → "ㄱㄱ")**: 후방석 미션 성공(`aco_stat_wso_clears` · `wso_clears_*` 4개)은 일반 미션 성공에 이미 +1이라 겹쳐서 뺐다(이 키 · ID는 다시 쓰지 않는다 — 장착해 둔 사람은 이름표가 빈칸이 된다, 모르는 ID = ""). 대신 `aco_stat_wso_best`(`STAT_WSO_BEST` = 8): 미션마다 `_missionWsoKills`(후방석에 앉아 있던 동안의 격추)의 최고, 실패한 미션도(CIC 최고와 같다). 칭호 `wso_best_10/25/50` = 백시트 드라이버 · 믿음직한 뒷자리 · 명콤비, 목록 순서는 CIC처럼 최고 → 누적. 기록 칸 8 → 7: CIC 최고 / 누적(`record.s.cic`, 아이콘 rec_cickills), 후방석 최고 / 누적(`record.s.wso`, rec_wso_kills), 마지막 자리 비움(`CELL_CIC` · `CELL_WSO`). 분류 아이콘 rec_wso_best(앞뒤 사람 + 별). 칭호 91 → 90. 아래 "뒷자리 미션 성공" 글은 옛 안.
- **사용자 결정(2026-11-24)**: "뒷자리는 격추 패널티 없지? 그럼 50%만 주게 하고. 누적 격추에도 적용해줘" + WSO 칭호(이름 · 순서 사용자 확정: 동승자 → 샷건 → 무장 관제사, 눈 · 시선 계열 이름은 쓰지 않는다, "위저드"는 Wizzo 오역이라 뺐다).
- **전에는**: 뒷자리 사람은 출격(조종석 탑승)이 아니라 미션 보상 0 · 기록 없음(격추 점수 · 킬피드만 뒷자리 사람).
- **뒷자리 출격**: 미션 중 F형 뒷자리에 한 번이라도 앉으면(ACO_WsoWeapon이 0.1초마다 보는 앉음 상태를 `ReportRearSeat`로 알린다, 미션 시작 때 앉아 있어도). 조종석 출격과 같은 규칙.
- **보상 비율**(`SortieShare`): 조종석 출격 1 · 아니면 뒷자리 `RearSeatShare`(0.5) · CIC만 `CicOnlyShare`(0.2) 중 큰 쪽 · 둘 다 아니면 0. 뒷자리는 격추 패널티가 없다(격추 · 위험 하차는 조종사 화면의 ACO_VehicleUpgrades만 센다). S랭크 보너스는 그대로. 보상 줄에 `x50%` + `뒷자리`(`prog.reward.rearseat`). 예상 보상 표시도 같은 비율. 소모품은 조종석 출격만 쓴다.
- **기록**: 참가(비율 > 0)면 `RecordMission` — 미션 성공 · 5페이즈 · 누적 격추(뒷자리 격추 포함)에 더하고, 새 저장 키 `aco_stat_wso_kills`(뒷자리에 앉아 있는 동안 `AddMissionKill`이 온 격추) · `aco_stat_wso_clears`(뒷자리 출격한 성공 미션). CIC 기록(최고 · 누적)은 조종석에 앉지 않고 CIC를 쓴 미션이면 뒷자리에 탔어도 센다 — 이번 미션 격추 − 뒷자리 격추(처음엔 뒷자리에 탄 미션은 아예 빼서, 사용자 요청으로 바꿈). 비행 시간은 조종석만.
  - 보스: 클리어 때 참가 중(뒷자리 포함)이면 사냥꾼 · S면 정복자. 공략대(4명 이상 출격 · 시작부터)는 뒷자리도, 처형인(혼자 출격)은 조종석만 — 그리고 미션 중 참가자 기체 후방석에 누가 탔으면(조종사 + 후방석 2인) 처형인을 주지 않는다(사용자 "주지말자", `_rearRode` — 미션 시작 때 조종석 아닌 좌석을 한 번 보고, 그 뒤는 SAV `SFEXT_G_PassengerEnter`(모든 화면, ACO_VehicleUpgrades → `NoteRearRider`) 이벤트로 — 사용자 "0.5초마다 체크하지 말고 이벤트로", 조건 글자 "(후방석 없이)").
- **칭호**(Docs/TITLE_LIST.md): 일반 탭 끝에 분류 둘 — 뒷자리 격추 30 · 100 · 300 · 1,000 · 3,000(동승자 · 샷건 · 무장 관제사 · 숨은 에이스 · 뒷자리의 사신), 뒷자리 미션 성공 1 · 10 · 50 · 100(첫 동행 · 믿음직한 뒷자리 · 베테랑 크루 · 명콤비). 칭호 ID `wso_kills_<n>` · `wso_clears_<n>`(저장값 — 바꾸지 않는다).
  - 분류 번호 7 · 8 = `STAT_WSO_KILLS` · `STAT_WSO_CLEARS`, 전문 분야 9 · 보스 10 + 번호(분류 번호는 저장하지 않는다). 일반 탭 57줄(줄 80).
  - 아이콘(사용자 "사람 모양을 앞뒤로 배치하고 오른쪽에 깃발이나 조준점"): 채운 사람 모양 둘을 앞뒤로 겹침(뒷사람은 조금 위 · 왼쪽, 앞사람 둘레에 틈 — `Canvas.cut`) + 오른쪽 조준점(격추) / 깃발(성공) — `aco_icon_rec_wso_kills` · `_clears`(`Tools/aco_icons.py`). TMP 스프라이트 묶음(`aco_rec_icons`)은 이름이 모자라면 다시 만든다(`RecIconSpriteAsset`).
  - 기록 칸 8번째(4줄 오른쪽) = `뒷자리 격추 / 성공`(값 `격추 / 성공`).
- **예외**: 내렸다 다시 탐 = 그대로 출격 · 내린 뒤 격추(날아가던 미사일 포함)는 누적 격추만 · 뒷자리에서 내려 명단에 들어가 조종석 출격하면 100% · 형식 전환 · 회수로 강제 하차해도 이미 앉았던 미션은 뒷자리 출격 · 늦게 들어오면 팀 점수 전체 + 들어온 뒤 개인 점수(조종석과 같음) · 민간 차량 오폭은 감점, 격추 수에 안 셈.
- 튜토리얼 4쪽 조종사 기록 줄에 "F형 후방석에서 활약해 얻는 칭호"(프리팹 v20 → v21). 기록판 프리팹 v5.
- **용어 통일(2026-11-24 사용자)**: 게임에 보이는 한국어는 "뒷자리 · 뒷좌석" 대신 **후방석**(명단 카드 · 안내 · 보상 줄 · 기록판 · 칭호 분류 · 튜토리얼 · 패치노트), 일본어는 後席(그대로), 영어는 REAR SEAT · BACKSEATER(그대로). 칭호 이름 둘(뒷자리의 사신 · 믿음직한 뒷자리)은 그대로 둔다. 받침 때문에 조사도 바꿨다(후방석이 · 은 · 을 · 으로 · 과).

### 6-366. 튜토리얼 F/A-18F 후방석 쪽 (`ACO_HUDBuilder.Tutorial` — `tut.pw.*`, 프리팹 v22)
- **사용자 요청(2026-11-24)**: "튜토리얼 추가해줘" → 안 승인("ㄱ"). 용어는 후방석(6-365 용어 통일).
- **쪽 순서**: CIC 작전 지원 다음에 **6 / 10 F/A-18F 후방석(WSO)** — 9쪽 → 10쪽(모든 제목 `n / 10`). 짜임은 5쪽(CIC) · 7쪽(꾸미기)과 같음(왼쪽 사진 + 위치 이름표 + 아래 안내, 오른쪽 항목 4개).
- **항목**: ① 2인승으로 바꾸기(명단 카드 기체 버튼, 무장 · 강화 · 데칼 그대로) ② 후방석 타기(F형 출격 뒤 명단 밖 사람이 카드를 눌러 탑승 · 비행 중에도, 공중 · 항모 밖에서 내리면 브리핑실) ③ 후방석 미사일(시선 락온 · 오른쪽 트리거 / 스페이스 · 2슬롯 · 1초 시커 무시 · 내 일반 미사일 강화) ④ 후방석 화면(HUD · 작전 지도 · RWR · 미션 · 전방 카메라, 후방석 사람만). 아래 안내: 보상 50%(격추 패널티 없음), 후방석 격추 = 누적 격추 + 후방석 칭호.
- **사진 `tut_wso.png`**: 플레이 중(ClientSim) F형을 1,200m에 세워 두고 후방석에 앉은 상태(SaccEntity MySeat · InVehicle)로 머리 위치에서 9° 아래를 본 장면, 영어 표시. 캐노피는 닫힌 채(조종사가 없으면 기본이 열림 — 기체 애니메이터 canopyopen 끔 · occupied · gearup 켬, 사용자 "캐노피가 열려있는데?"로 다시 찍음). `CaptureTutorialPhotos`(Setup Check [고치기])는 이 사진을 찍지 않는다(편집 중엔 후방석 화면이 꺼져 있다) — 지우면 쪽이 빈 칸이 되니 다시 찍을 땐 같은 방법으로.
