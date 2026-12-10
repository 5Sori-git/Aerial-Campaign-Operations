# ACO 새 콘텐츠 체크리스트

새 기체 · 무장 · 페이즈/보스 · NPC 유닛 · UI 패널 · 저장/동기화를 더할 때 순서대로 확인한다. 지금까지 실제로 난 사고(설계 6-xxx · 테스트 7-xxx · 메모리)를 되짚어 만든 목록이다(2026-12-03).

**쓰는 법**
- 먼저 **0. 공통**을 거치고, 해당 분야 절, 마지막으로 **7. 출시 · 커밋**.
- Claude가 직접 확인할 수 있는 항목을 앞에 두었다. 사람이 VRChat에서 봐야 하는 것은 **8. 사용자 확인**에 짧게 모았다.
- 태그
  - **[정적]** grep · 코드 읽기 · git · Python 바이트 검사
  - **[에디터]** Unity MCP `execute_editor_command`(편집 모드) — 프리팹 · 씬 · 에셋 조회
  - **[플레이]** MCP + ClientSim 플레이 모드 — U# 이벤트 호출, 변수 읽기, Stopwatch 측정
  - **[사용자]** 실제 VRChat · VR · 여러 명 · 업로드 빌드
  - **(사고 …)** 실제로 났던 버그. 출처 번호를 붙였다.
- 명령의 경로는 **프로젝트 루트**(`ACO_Claude/`) 기준이다. 설명문에서는 `Assets/ACO_Addon/` 아래 폴더를 줄여 적기도 했다.
- MCP 전제: 호출 전에 `EditorApplication.isPlaying`을 본다. 사용자가 테스트 중이면 읽기만 한다. 프리팹 측정은 `LoadPrefabContents` → 저장하지 않고 `UnloadPrefabContents`.
- 확인 함수 이름은 작성 시점 기준이다. 없어졌으면 코드에서 다시 찾는다.

---

## 0. 공통 — 모든 새 콘텐츠

### 0-1. 설계
- [ ] [정적] 동작 표 + 예외 표(늦게 들어온 사람 · 오너 이탈 · 언어 변경 · 저장 불러오기 전 · 미션 중 · 기체 탑승 중 · 리스폰)를 먼저 보이고 **명시적 승인**을 받는다. 선택지 답은 승인이 아니다. (사고: 2026-11-11 발사 무전 오해)
- [ ] [정적] 범위는 로컬/글로벌(Local/Global, ローカル/グローバル)로 적는다. "내 화면만" 금지. — `grep -n "내 화면만\|自分だけ" Assets/ACO_Addon/Localization/ACO_Strings.tsv` → 0
- [ ] [정적] 용어: 후방석/後席(뒷자리 아님, 칭호 두 개 예외), 아크엔젤/ARCHANGEL(공중 요새 아님).
- [ ] [정적] 저장 키는 **새 고정 문자열 ID**. 기존 ID 이름 변경 · 재사용 금지(은퇴 ID: `stability`, `aco_stat_wso_clears`). 인덱스(`+ i`)로 키를 만들지 않는다. (사고: aco_upg 인덱스 키가 강화 끼워 넣을 때마다 옮겨 붙음)
- [ ] [정적] 동기화는 키 · 숫자만. 화면 문장을 `[UdonSynced] string`으로 보내지 않는다(받는 쪽이 자기 언어로 만든다).

### 0-2. 새 U# 코드 규칙 [정적]
- [ ] static 필드 0(`static readonly` 배열 포함, `const`만 허용 — static **메서드**는 괜찮다). — `grep -nE '\bstatic\b' <파일> | grep -vE 'const|\('` → 0 (사고: 2026-11-09)
- [ ] 구조체 변경 메서드 0. `v = v.normalized`처럼 다시 대입. — `grep -nE '\.(Normalize|Set\w*|Scale)\(' <파일>`의 각 줄 검토(`SetLookRotation` · `SetFromToRotation` · `SetTRS`도 해당, 값을 돌려주는 `Vector3.Scale(a,b)`는 정상) (사고: 피치 래더 눌림, 8294 매복 편대 겹침 6-382)
- [ ] 런타임에 프리팹 에셋(Missile · AAM · Prefab 필드)에 `GetComponent` 0. (사고: 2026-11-03 GetSightKind → 무장 선택 · AGM 락 멈춤)
- [ ] `Physics.Raycast` 마스크에서 플레이어 레이어 9/10을 빼고 `Utilities.IsValid(hit.collider)` 확인.
- [ ] Update · 짧은 주기 안에서 `UdonSharpBehaviour[]` · `SaccTarget[]` 필드를 `!= null`로 비교하거나 삼항으로 복사하지 않는다(원소당 약 0.27µs). (사고: GetUnitPosition 95 → 4µs)
- [ ] 돈을 쓰거나 · 되돌릴 수 없거나 · 저장을 바꾸는 **public 무인자** 메서드 첫 줄: `if (NetworkCalling.InNetworkCall) { return; }` + `using VRC.SDK3.UdonNetworkCalling;`. 내부 전용이면 `_` 접두어. — `grep -nE 'public (void|bool|int) [A-Z]\w*\(\)' <파일>`로 목록을 뽑아 대조.
- [ ] 인자 있는 `[NetworkCallable]`: 오너만 보내야 하면 `NetworkCalling.CallingPlayer`를 확인. 최대 호출 빈도가 한도 안(예: NetLaunch 20/s).
- [ ] 네트워크 이벤트가 Start보다 먼저 와도 멈추지 않게 null/초기화 가드. (사고: 6-274 늦게 들어온 사람 SaccTarget `localPlayer` null)
- [ ] `byte`/`ushort` 카운터 `--`, `-=`에 `> 0` 가드. (사고: 6-274b DFUNC numUsers 언더플로)
- [ ] Update나 0.1초 루프 안의 `SendCustomNetworkEvent`에 쿨다운. (예: HitSyncWatch.NetResync 표적당 5초)
- [ ] Manual 동기화: 고정 크기 `[UdonSynced]` 합(상속 포함)이 약 144B를 넘으면 `[UdonSynced] private int[] _codecPad = new int[0];` + "지우지 말 것" 주석. (사고: HYDRA 180B → 받는 쪽 전부 기본값)
- [ ] 상태는 동기화 필드에서 다시 만든다(`OnDeserialization`). 일회성 `SendCustomNetworkEvent`에만 기대지 않는다. 시간은 서버 시각.
- [ ] 에디터 도구에서 U# 컴포넌트를 `EditorUtility.CopySerialized`로 복사하지 않는다(백킹 UdonBehaviour 참조까지 복사). `ACO_WsoInstaller.CopyWeaponFields` 방식을 쓴다. (사고: 2026-11-24 DFUNC_MSL 오염)
- [ ] 인스펙터 `UdonSharpBehaviour[]` 칸은 생성 코드가 `GetComponent<정확한형식>()`으로 채운다. 드래그하면 SaccEntity가 들어간다. (사고: 7-181 격침 뒤에도 쏘는 포탑)
- [ ] SceneBaker를 늘리면 `public partial class`(static 아님). — `grep -n "static partial class ACO_SceneBaker" Assets/ACO_Addon/Editor/*.cs` → 0
- [ ] SAV 폴더는 고치지 않는다(승인된 `// ACO PATCH`만, 6-274 기록).
- [ ] Python 패치는 `-X utf8`, `newline=''`, 파일별 CRLF/LF 유지. 긴 한국어는 별도 파일로.
- [ ] 서버 시각(`GetServerTimeInMilliseconds`)은 음수 · 넘침이 있다 — 크기를 `a > b`로 바로 비교하지 말고 `(a - b) > 0` 차이로, 최대 · 최소 찾기는 0이 아니라 첫 원소에서 시작. (사고: 6-278B 남은 초 수백만, 7-383 정시 경계에서 비행선 튐)
- [ ] LOD · 거리 건너뛰기 return이 피해 · 명중 · 체류 판정(GunTick, `JudgesTarget` 등)까지 건너뛰지 않는다 — 판정이 LOD 분기보다 앞. [플레이] 로컬 플레이어를 6km 밖에 두고 이 화면이 표적 오너일 때 피해가 가까울 때와 같다. (사고: 6-379 검토 ①)
- [ ] 인스턴스 1회 초기화를 Start의 `IsOwner` · `GetPlayerCount() <= 1` 조건으로 하지 않는다 → `OnPlayerJoined(local)` + `IsMaster` + `OnPostSerialization` 실패 때 다시 보내기. — `grep -n 'GetPlayerCount(' <파일>` 줄마다 검토. (사고: 6-327 여럿이 한꺼번에 들어간 새 인스턴스에서 "다른 버전")
- [ ] 여러 명이 탄 기체에 피해는 조종사(오너) 한 화면에서만 적용(탄 모든 화면에서 깎지 않음). (사고: 7-383 승객 있는 기체가 빔에 두 번 깎임)
- [ ] `VRCImageDownloader`를 쓰면 결과마다 Dispose 경로와 캐시 상한. (사고: 6-370 한 장 약 20MB 누적 → 오래 있으면 튕김)

### 0-3. 컴파일 · 프로그램 에셋 [정적]/[에디터]
- [ ] [정적] `python Tools/aco_compile_check.py` → 오류 0(Unity가 한 번 컴파일해 rsp가 있어야 함. U# 고유 제약은 못 잡음).
- [ ] [에디터] `AssetDatabase.Refresh()` → 다음 호출에서 `UdonSharpProgramAsset.CompileAllCsPrograms(true)` → `AnyUdonSharpScriptHasError()` false. Console에 `Static fields are not yet supported` 없음.
- [ ] [에디터] 새 스크립트의 `Udon/<Name>.asset`이 있고 연결됨. — `ACO_UdonPrograms.MissingPrograms()` · `BrokenInScene()` · `BrokenPrefabs()` 모두 0, 아니면 `Fix()`. (사고: 2026-11-09 10개가 None)
- [ ] [에디터] private 초기값(키 표 · 인덱스 표)을 바꿨으면 Bake 전에 씬을 다시 연다. 프록시 값과 `RetrieveProgram()` 힙 값을 비교. (사고: 2026-11-16 상점 아이콘 어긋남)

### 0-4. 프리팹 · Setup Check · Bake [에디터]
- [ ] [정적] 구조 변경은 생성기(`Build*`) 코드로. Bake에는 연결과 파생값만, `Ensure*` · 일회성 수치 금지. (사고: 2026-11-06 Bake가 ACO_Sky를 꺼 날씨 고정)
- [ ] [정적] 생성 코드를 바꾼 프리팹은 `ACO_PrefabVersions.Entries`의 Version +1과 Change 메모, 저장 뒤 `Stamp(name)`. 새 Entry(판 1)는 자동 판정이 안 되니 meta userData를 직접 확인.
- [ ] [정적] 수치만 바꿀 때는 `ACO_PrefabTuning.Entries`에 **새 ID**(옛 ID 재사용 금지 — 적용한 ID는 `ACO_AppliedTuning.txt`에 남아 다시 안 돈다). 정의 · 기체 · 씬 덮어쓴 값을 함께 바꾼다.
- [ ] [에디터] MCP에서 `Build*`와 씬 저장 · 재컴파일을 **같은 명령에 넣지 않는다**. 빌드 뒤 `ACO_HiddenOrphanCleaner.FindOrphans().Count == 0`, 아니면 Bake 또는 Remove Hidden Build Orphans. (사고: 6-360 HYDRA 포탑 28개 → AAMTargets null → DFUNC_Gun 멈춤, 2026-11-14 잠수함 Parts 원점)
- [ ] [에디터] UdonBehaviour를 더하거나 뺐으면 `ACO_NetworkIDFixer.FixNetworkIDs()` → 0. (사고: "Failed to assign network IDs")
- [ ] [에디터] 한 GameObject의 UdonBehaviour SyncMethod가 모두 같다(Manual 옆 Continuous 금지). — 씬 UdonBehaviour를 GameObject별로 묶어 종류가 2개 이상이면 출력. (사고: 6-2 전투기 튐)
- [ ] [에디터] Setup Check: `ScriptableObject.CreateInstance<ACO_SetupValidator>()` → private `Run()` 리플렉션 → `_items`에서 ERROR 0, 새 WARN 0. 알려진 상시 경고(NPC 전투기 6기 플레어 없음, NPC 프리팹 3개 파괴 효과 없음)만 남는다. 판 번호 항목은 Manual이라 사용자에게 알린다.
- [ ] [에디터] Bake(`ACO_SceneBaker.BakeNeighbors()`) → **다음 MCP 호출에서** `EditorSceneManager.SaveScene`.
- [ ] [에디터] 지우기 전에 씬 전체 SerializedObject에서 그 대상을 가리키는 참조를 찾는다. (사고: 6-198 "남은" 콜라이더가 지형 제외 구역)
- [ ] [에디터] 런타임에 머티리얼 · 셰이더를 바꿔 끼우는 메시(UV2 · 정점색 사용)는 keeper 렌더러(`ACO_PaintMeshKeep` 방식). Setup Check `ACO_PaintMeshKeep` 줄 OK. (사고: 2026-11-26 업로드 빌드에서만 도장 사라짐)
- [ ] [에디터] 새로 만들거나 고친 셰이더는 `ShaderUtil`/`ShaderData.Pass.CompileVariant`(D3D11)로 FOG_LINEAR/EXP/EXP2 × UNITY_SINGLE_PASS_STEREO/STEREO_INSTANCING_ON 컴파일 → 실패 0. [정적] 프래그먼트에서 `_WorldSpaceCameraPos` 0. (사고: 6-288 업로드 빌드에서만 D3D11 내부 오류)
- [ ] [에디터] 새 효과 프리팹: `ParticleSystem.emission.enabled == false`인 것, 복사한 메시 · 효과 아래 `playOnAwake` AudioSource 목록을 출력해 의도 확인. [플레이] 발동 1초 뒤 `particleCount > 0`, 그 순간 재생 중 AudioSource 수 = 설계 수. (사고: 6-328 물보라 방출 모듈 꺼짐, 6-312 순항미사일 발사음 3중)
- [ ] [에디터] AudioSource 예산: 씬 AudioSource 수 변화와 새 loop 소스 수, BGM · 무전은 `priority == 0` 유지, 새 효과음은 128 이상. (사고: 6-388 교전 중 BGM이 밀려나 꺼짐)
- [ ] [에디터] 동기화 UdonBehaviour(Manual · Continuous)가 씬에서 꺼진 오브젝트나 코드가 SetActive로 끄는 오브젝트 위에 없다(꺼지면 늦게 들어온 사람의 OnDeserialization을 못 받는다). 서로 다른 도구가 쓰는 값을 한 동기화 오브젝트에 섞지 않는다. (사고: 6-372 §9, 6-278F 웨이포인트와 UAV가 서로 지움)
- [ ] [에디터] 새 Camera · RenderTexture: 깊이 ≥ 24비트, near/far 비가 과하지 않게. (사고: 6-363 후방석 카메라 지면 깜빡임 — near 1m, far 60km)
- [ ] [에디터] 함내 메시(재질 묶음)에 겹쳐 놓는 프리팹이 사람 · 픽업과 닿는 물건이면 충돌체를 프리팹에 따로 넣는다(함내 메시에는 충돌체가 없다). 화면 캔버스보다 뒤에 두고 [플레이] 앞에서 쏜 레이캐스트의 첫 충돌이 캔버스인지 본다. (사고: 6-452 놓은 캔이 자판기 몸체를 뚫고 떨어졌다, 사람도 통과)
- [ ] [정적] 기체 근처에서 쓰는 픽업 · 소품(함내 · 갑판)은 콜라이더 트리거 + Rigidbody 키네마틱(중력 없음)인지 — SAV는 충돌 충격량 / 기체 질량으로 피해를 주고, 기체 충돌체와 함내 바닥이 같은 Default 층이라 층으로는 못 가른다. 떨어뜨리기가 필요하면 물리 대신 스크립트로. (사고 아님 — 6-452 음료 캔, 사용자 "기체랑 충돌 판정 나면 큰일")

### 0-5. 성능 [플레이]
- [ ] 매 프레임 비용: 백킹 UdonBehaviour에 `__N_param__param` SetProgramVariable → `__0_<Method>`(또는 `_update`) SendCustomEvent × 200~300 → Stopwatch 평균. 멀리 · 근처 쉬는 중 · 조작 중 세 경우.
- [ ] 순간 비용: 첫 활성 · 배치 · 연출 프레임을 `ProfilerRecorder`(Main Thread)로. 그 프레임에 `Instantiate` 0(풀만). (사고: 6-390 매복 편대 첫 프레임 408ms)
- [ ] 비교 기준: 미사일 1발 약 0.07ms(6-379), 비행 HUD 102µs(6-391), 마커 갱신(7-457).

### 0-6. 문서 · 번역 [정적]/[에디터]
- [ ] [정적] `Docs/design/0x_*.md`의 알맞은 분류(`## 분류`) 끝에 `### 6-NNN.` + `DESIGN.md` 목차의 같은 분류에 한 줄. 버그 고침 · 값 조정이면 그 분류의 "수정 기록" 아래에 두고, 다른 분야에도 통하는 교훈이면 `design/00_common.md`(공통 설계 규칙)에 근거 절과 함께 한 줄. 다음 번호는 목차의 **실제 최대 번호 + 1**(머리의 "다음 절 번호" 줄은 낡을 수 있다).
- [ ] [정적] `TEST_CHECKLIST.md` 해당 분야 · 분류(`### 분류`) 끝에 `#### 7-NNN.` — 새 줄은 `[ ]`, Claude가 직접 확인한 줄만 `[x]` — 번호는 **실제 최대 + 1**(머리의 "다음 번호" 줄은 낡을 수 있다 — 2026-12-03에 7-284로 멈춰 있던 것을 7-470으로 고침). ClientSim으로 확인한 것과 남은 실게임 항목을 나눈다.
- [ ] [정적] `ACO_Strings.tsv` 새 키 6열(키 · 한 · 영 · 일 · 번체 zh_tw · 간체 zh_cn — 6-477/6-478) 모두 채움, 중복 0, `{n}` 자리표시자 다섯 언어 일치. — `awk -F'\t' '{sub(/\r$/,"")} NR>1 && $1!~/^#/ && $1!="" && (NF<6||$2==""||$3==""||$4==""||$5==""||$6=="")' Assets/ACO_Addon/Localization/ACO_Strings.tsv` → 0줄(TSV는 CRLF라 `sub`가 먼저 있어야 마지막 빈 칸을 잡는다). 튜토리얼 표(`TutorialTexts`)도 한 줄 6칸, 업데이트 노트는 `Credits/ACO_Updates_{ko,en,ja,zh_tw,zh_cn}.txt` 다섯 파일.
- [ ] [에디터] 중국어를 넣었으면 메뉴 `ACO/Check Traditional Chinese` · `ACO/Check Simplified Chinese` → 빈칸 0 · 다른 줄 0 · 글꼴에 없는 글자 0.
- [ ] [정적] 번역 문장은 `Get1/2/3` 템플릿. `Loc.Get(...) +` 이어 붙이기 금지.
- [ ] [에디터] TSV를 고쳤으면 Setup Check "번역 표" [고치기](`ACO_LocalizationSetup.ApplyTable`) → Bake. `ManagerUpToDate(FindManager())` true.
- [ ] [에디터] `ACO_FontAtlasGuard.FindBroken()` → 0. 글자 측정(`ForceMeshUpdate`)은 동적 아틀라스를 키워 `Fonts/ACO_Pretendard*SDF.asset`을 수정 상태로 만든다 — 측정 뒤 다시 확인하고, 이 두 파일을 되돌릴지 커밋할지 정한다. (사고: 6-356 JP 아틀라스 빈 장 → TMP 전부 멈춤)
- [ ] [에디터] 새 글자(기호 ✓ ★ ▲▼ ◀▶ — … 포함)가 Pretendard/PretendardJP 원본 폰트에 있는지 `Font.HasCharacter`로(`TryAddCharacters`는 아틀라스를 오염시키니 쓰지 않는다). 비행 HUD 글자는 ASCII만(`[^\x20-\x7E]` → 0).

---

## 1. 새 기체(에어프레임)

전제: 새 형식은 F-35B처럼 E 프리팹(`Assets/Pit-bool/FA-18E Main_ACO.prefab`, git 밖) 안의 `Profile_X`로 들어간다(`ACO_AirframeVariant` · `ACO_AirframeProfile` · `ACO_AnimatorMirror`). 형식 번호는 F-35B(2) 다음.

### 1-1. 모델 애니메이터 — 꺼졌다 켜질 때 [에디터]/[플레이]
- [ ] [에디터] `Profile_X` 안 **모든** Animator `writeDefaultValuesOnDisable == true`(`ApplyGearResetOnDisable`은 `AnimatorMirror.Target`만 고친다 — 계기판 · 파티클용 Animator는 따로). (사고: 7-469 기어 올린 채 재출격 → 올라간 채 보임)
- [ ] [에디터] 모델 프리팹을 **중립 자세**로 저장(기어 클립 0초 · 문 닫힘 · 캐노피 닫힘 · 노즐 0과 뼈 각도 차 < 0.5°). `writeDefaultValuesOnDisable`은 저장된 자세로 되돌린다.
- [ ] [에디터] 모든 레이어에서 `motion == null && writeDefaultValues`인 빈 상태를 뽑아, 그 레이어가 움직이는 뼈가 중립 자세 검사에 들어 있는지.
- [ ] [에디터] 모델 컨트롤러의 **Trigger 조건 전환 0**. 미러(`ACO_AnimatorMirror.Build`)는 트리거를 옮기지 않는다(`instantgeardown` · `explode` · `reappear` · `gearup/geardown` · `launch` …). bool · float 또는 `AliasFrom/AliasTo`로.
- [ ] [에디터] 기어 바로 내리기: 모델 컨트롤러에 층 `Gear` · 상태 `GearDown`(끝 = 내린 자세)이 있다 — 미러가 SAV `instantgeardown` 상태를 보고 그 상태 끝으로 보낸다(없으면 조용히 건너뜀). 기어 층 처음 상태는 내린 자세(`instantgeardown`). [플레이] SAV `gearup = true` → 다 올라간 뒤 `DFUNC_Gear.SFEXT_G_RespawnButton` → 0.1초 뒤 기어 뼈가 내린 자세. (사고: 6-415 F-14 스폰 때 접힌 채 · 기어 올린 채 LAUNCH 때 천천히 내려옴)
- [ ] [에디터] SAV · 모델 컨트롤러 `parameters`를 나란히 표로 — 이름이 같아도 타입이 다르면 조용히 빠진다. 별칭 전례: `PROBE → probe`(6-380), `EngineOn → EngineStarting`(6-374).
- [ ] [에디터] 모델 클립 바인딩 경로 ∩ (설치 도구가 숨긴 대상 ∪ 모든 프로필 `Renderers`) = ∅. (사고: 6-372 HF "stovl on" 레이어가 일반 문 묶음을 숨김)
- [ ] [에디터] SAV(E) `FA-18F.controller` 바인딩 ∩ 모든 프로필 `Objects` · `Renderers` = ∅. (사고: Respawn 상태가 PassengerSeat를 켬)
- [ ] [에디터] 모델 클립의 `material.*` 바인딩 ∩ `ACO_VehiclePaint.Renderers` = ∅, `ACO_AnimatorMirror.Paint` != null. [플레이] 도장 장착 → 모델 끄고 켜기 → 3프레임 뒤 MPB `_Mode` 그대로. (사고: 6-372 재바인딩으로 도장 MPB 지워짐)
- [ ] [에디터] 모델 Animator `cullingMode == AlwaysAnimate`. (사고: 6-374 무장창 문 안 열림)
- [ ] [플레이] 재현: 탑승 → SAV `gearup = true` → 3초 → `Model.SetActive(false/true)` → `gearup = false` → 1초 뒤 앞바퀴 뼈 `localRotation`이 프리팹 값과 0.5° 이내. 무장창 문 · 레일(`aco_raildeploy`) · 캐노피 · 사다리 · 프로브 · 노즐도 같은 방법.
- [ ] [플레이] 문 열림 · 레일 다 내림 상태에서 모델 끄고 켜기 → 1초 안에 문 닫힘, `_railP = 0`(01_units 업로드 전 검토 ⑧). 새 전용 레이어가 있으면 `ACO_AnimatorMirror.OnEnable`에 초기화 추가.

### 1-2. 설치 도구 · 프리팹 구조 [에디터]/[정적]
- [ ] [에디터] **설치 도구끼리 덮어쓰지 않는지**: `ACO_F35BInstaller.Install`은 `SharedParts` · E/F `Anchors` · `Renderers` · `ProbeTip` · `SpecialVisuals` · `HideOnExplode` · `stovl.BodyColliders`를 통째로 다시 쓴다(Setup Check가 무장 모형 변경 때 F-35B를 재설치한다). 새 형식 설치 → F-35B 재설치 → 모든 프로필 `Anchors.Length ∈ {0, SharedParts.Length}`, 새 프로필 `Anchors[i]` 부품 이름 불변, `HideOnExplode`에 두 모델 모두.
- [ ] [에디터] 프로필 `Objects`는 꺼진 채 저장(`activeSelf == false`), 원본 모델에서 원래 꺼져 있던 것은 넣지 않는다. (사고: 6-374 켜진 채 저장 → 첫 프레임 E 포드 이동, 7-444 pyron → 기본 무장 보임)
- [ ] [에디터] 형식 번호는 뒤에만: `Profiles[i].TypeId == i`, `ACO_AirframeInstaller.ProfileProblems()` 오류 0(동기화 byte `_type`, 저장 `aco_pref_aircraft`가 이 번호를 쓴다).
- [ ] [에디터] 새 프로필 `Anchors` 중 null 칸을 이름으로 뽑아 하나씩 의도인지(좌석 · HUD · StickDisplayCanvas · 지도 · GunParticle · CenterOfMass · GroundEffectEmpty · 바퀴 · DFUNC_Catapult · 후크 · AAMTarget · CameraPositions · 엔진 소리). null이면 조용히 E 자리로 돌아간다.
- [ ] [에디터] 씬 기체 4대 `GetPropertyModifications`에 `Profiles` · `SharedParts` · `LaunchPoints` · `ExtensionUdonBehaviours` · `HideOnExplode` 경로 0.
- [ ] [에디터] 새 Model 아래 `UdonBehaviour` · Missing Script 0, 유료 폴더 스크립트 참조 컴포넌트 0. (사고: 6-372 HF 프리팹 Udon 54개 "Could not load the program")
- [ ] [에디터] Model 아래 Transform 경로 중복 0, 레일 부품 `activeSelf == false`. (사고: 6-380 레일을 켜 두면 데칼 스튜디오 부품 20 → 128)
- [ ] [에디터] 복사한 U# 컴포넌트의 백킹 UdonBehaviour가 서로 다르고 원본 publicVariables 불변(특히 `DFUNC_MSL.HeadAim == false`). (사고: 6-362 WSO CopySerialized)
- [ ] [에디터] `AddUdonSharpComponent`는 Continuous로 붙으니 동기화 모드 명시. 프로필에는 배열 안 배열 대신 펼친 배열(`LaunchPointsFlat` 방식).
- [ ] [에디터] 전용 확장은 `SaccEntity.ExtensionUdonBehaviours`에. 동기화하는 컴포넌트는 프로필 `Objects` 밖 늘 켜진 곳(꺼진 오브젝트는 늦게 들어온 사람의 OnDeserialization을 못 받는다, 6-372 §9).
- [ ] [정적] E 프리팹을 `GetComponentsInChildren`으로 훑는 Setup Check 검사(`ACO_PrefabBuilder.*Missing`, 데칼 샘플 콜라이더)에 `Profile_` · `(preview)` 제외가 있는지. 설치 뒤 MMP · RGP · MSMC · 데칼 경고 0. (사고: 7-452 F-35B 사본을 세어 E에 사본 셀 섞음)
- [ ] [정적] `.F35B` 접미사 고정: `ACO_RoundelBuilder` · `ACO_HUDBuilder` · `MarkPicker`가 `ACO_F35BMarks.Suffix` 판만 남긴다 → 새 형식 판이 재생성 때 지워진다. 라운델 Ensure 재실행 뒤 새 형식 판 수 그대로.
- [ ] [정적] 표시 판 목록을 다시 쓰는 생성기(`ACO_HUDBuilder.EnsureFlapMarks` 등)가 **모든** 형식 접미사를 남기는지 — 새 형식 접미사를 조건에 더한다. 설치 뒤 실기체 · 스튜디오 `FlapTexts`에 새 형식 판 수 그대로. (사고: 6-416 `.F14` 판이 빠져 스튜디오 플랩 헐넘버가 안 보임 · 6-448 Bake의 `EnsureFinMarks`가 `.F14` 꼬리 판을 버려 스튜디오 꼬리 헐넘버가 빈 글자 — **설치 직후가 아니라 Bake 뒤**에 목록을 확인한다. `ACO_RoundelBuilder` 재생성 두 곳도 같은 때 고침)
- [ ] [에디터] 새 형식으로 **옮긴 공용 부품**(계기 · 막대 · 화면)이 다른 형식 프로필 `Objects`에 들어 있지 않은지 — 들어 있으면 형식 적용이 꺼 버린다. 확인 렌더는 손으로 켜지 말고 런타임 순서(다른 형식 끔 → 내 형식 켬 → 앵커)를 흉내 낸 미리보기 씬에서. (사고: 6-449 F-14 RPM 막대 — 6-440 렌더가 손으로 켜고 찍어 놓침)
- [ ] [정적] 형식 수 · F-35B가 박힌 곳을 N종으로: `ACO_DecalStudio` 미리보기 순환 · `PreviewF35Objects`, `ACO_Loadout.PreviewVisualsF35/PreviewBayOpen/PreviewBayClosed`, `ACO_DebugPanel` "f35b", `ACO_F35BInstaller.TypeF35B = 2`, Setup Check `Installed/WeaponVisCurrent/LaunchPointsOk`(2번만 봄), `ACO_Shop.AircraftCards`(카드 3장).

### 1-3. 형식 전환 · 물리 [플레이]/[에디터]
- [ ] [플레이] E → X → F → X → E 5회 뒤 처음과 같음: `PERF_COUNT` 27개, SAV 시작값(ThrottleStrengthAB · FuelConsumptionAB · VelLiftStart · vtolangledif · VTOLAngleDivider), `rb.inertiaTensor/inertiaTensorRotation`, `centerOfMass`, 바퀴 반지름, 모듈 `LaunchPoints`. (사고: 6-380 관성 회전이 전환마다 쌓임)
- [ ] [에디터] 원본 모델 SAV와 E SAV의 public 필드 전체 비교 — 성능 27개 밖 차이(GroundEffectStrength · EnterVTOLEvent_Angle · DFUNC_Limits 받음각/G · 실속 · 질량)를 하나씩 정한다. 프로필에 없으면 E 값이 그대로 들어간다.
- [ ] [에디터] `rb.mass == 19000`(E와 같음). `ApplyWheels`는 반지름만 바꾼다 — 서스펜션이 다르면 기록.
- [ ] [플레이] 강화 적용 → 내림 → X → E: 체력 · 추력 = 맨 값 × 강화 한 번(01_units 업로드 전 검토 ①). `Entity.Initialized == false`에서 형식 적용 → `_RetryPerformance` 뒤 체력 · 연료 0 아님(01_units 업로드 전 검토 ②).
- [ ] [플레이] `rb.centerOfMass` = CenterOfMass 앵커(높이 1.50m), 롤 축 눈 아래 약 1.6m.
- [ ] [플레이] LAUNCH 순간이동 직후 `WheelCollider.isGrounded` 3개 true, 바퀴 아랫면 갑판 ±2cm, 동체 콜라이더 비접촉. (사고: 바퀴 12/16cm 묻힘 → ModelLift · 6-417 F-14가 동체로 주저앉음 — 출격 지점은 갑판 위 0.63 m뿐이라 `ACO_StovlControl.LiftOntoWheels`가 올려 준다. 새 형식마다 ClientSim 출격 흉내로 직접 잰다, 격납 구역에서 서 있는 것만 보고 넘기지 않는다)
- [ ] [플레이] 캐터펄트 · 후크 막기: `HasCatapult/HasHook`은 `ACO_StovlControl` 안에서만, 후크 막기는 Stovl 프로필일 때만 돈다 — STOVL이 아닌 새 형식은 직접 확인(`Catapult.Blocked`).
- [ ] [플레이] 총구 뒤 5m ~ 앞 12m `Physics.OverlapSphere(r=0.05)` ∩ 새 형식 콜라이더 = 0, 탑승 뒤 새 콜라이더 층 = 31(OnboardVehicleLayer). (사고: 7-448 기총 탄이 자기 콜라이더에 막힘)
- [ ] [에디터] 모델 파티클 `collision.collidesWith`에 17번 비트 없음, 모양 회전 확인. (사고: 7-444 리프트팬 먼지가 배 밑에)
- [ ] [에디터] Bake 뒤 `ACO_VehicleUpgrades.BodyColliders`에 새 콜라이더(7-434). Editor.log "Ignore collision failed" 반복 없음.
- [ ] [플레이] X 전환 뒤 기체 아래 켜진 Renderer · ParticleSystem · Light 중 새 프로필 · 공용 허용 목록 밖 0. (사고: 6-372 AB.L · HazeParticle.L 누락, 6-380 E 날개 AIM-120D 사라짐)
- [ ] [에디터] 앵커가 없는 공용 효과(`AttachedEffects` 아래 섬광등 · 위치등 등)를 새 형식 자세로 렌더 — 기체 밖 허공에 남으면 앵커를 주거나 프로필 `HideShared`로 끄고 새 형식 것을 따로. (사고: 6-416 F-14 등 위 4 m에 흰 섬광등)
- [ ] [에디터] 부모에 축척이 있는 모델(SSY F-14 1.2 등)의 정점을 잴 때는 `BakeMesh(useScale: true)` × localToWorld(`ACO_F14Installer.WorldVertsScaled`) — `ACO_F35BInstaller.WorldVerts`는 축척을 두 번 곱한다. 잰 자리는 렌더로 모델 표면과 겹쳐 본다. (사고: 6-416 글러브 포드, 6-418 날개 끝 등이 1.7 m 바깥)
- [ ] [에디터] 새 기체 모델 컨트롤러의 bool 토글 상태(프로브 · 문 등): 전이에 종료 시간이 걸려 있으면 켜고 끈 뒤 늦게 움직이고, 처음 상태가 거꾸로 재생이면 스폰 때 움직이는 장면이 보인다 — ACO 복사본에서 재생 위치 층 + `ACO_AnimatorMirror`로 바꾼다. (사고: 6-421 F-14 급유 프로브 최대 1초 늦음)
- [ ] [에디터] E 앵커를 새 형식으로 옮길 때 "새 형식 기준점 + (E 앵커 − E 기준점)"은 두 기체의 생김새가 같을 때만 — 날개 끝 레일 · 꼬리 모양이 다르면 새 형식 표면에 직접 놓는다. (사고: 6-418 E 위치등은 날개 끝 정점보다 1.5 m 앞이라 F-14에서 날개 앞 허공)
- [ ] [에디터] 움직이는 면(플랩 · 에일러론 · 문) 위 표시 판: 판 아래 표면을 격자로 쏴서 **한 뼈에 묶인 한 면** 위에만 있는지, 움직인 자세(플랩 내림 등)에서도 글자가 표면 위인지 잰다 — 덮개판 · 스포일러처럼 겹친 면에 걸치면 움직일 때 묻힌다. 곡면 맞춤 어긋남이 0.5cm를 넘으면 겹친 면 · 단차를 의심. (사고: 6-417 F-14 플랩 헐넘버 위 절반이 덮개판 밑 3 ~ 9cm)

### 1-4. 좌석 · HUD · 후방석
- [ ] [에디터] 좌석은 **눈 기준점**으로 맞춤: `TargetEyePosition` 월드 위치 = 모델 눈 기준점 + SeatBack ±1cm. (사고: 6-374 루트끼리 맞춰 눈이 0.68m 높고 0.18m 뒤)
- [ ] [플레이] `TargetEyePosition`에 카메라를 두고 렌더 → HUD · 스틱 표시 · 지도가 칸 안(지도 시차 `MapFitMargin/MapParallaxUp`).
- [ ] [플레이] 원격 기체의 `FloatTexts/FlightTexts` `TMP.enabled == false`(01_units 업로드 전 검토 ⑨).
- [ ] [에디터] 2인승: `PassengerSeat` 앵커, `RearCockpit.ForwardCamera`(E 좌표 고정), 후방석 머리글("F/A-18F" 고정, 6-373), `WSO_MSL` 발사 지점. 1인승: `TwoSeat = false` → `PassengerCollider` 꺼짐.
- [ ] [플레이] F 후방석에 ClientSim 플레이어 → `RequestSet(X)` → 3초 안에 내리고 전환, 못 내리면 `Failed` 안내.

### 1-5. 무장 · 발사 지점
- [ ] [에디터] 새 형식용 발사 지점 검사(지금 `LaunchPointsOk`는 2번만): 모듈마다 `LaunchCount == max(E 지점 수, SlotCount)`, E 지점이 있는 칸 null 0(7-442).
- [ ] [플레이] 전환 뒤 `LaunchPoints[i].position`이 보이는 무장 모형 가운데, 문 무장 `LaunchVehicleForward`, MSMC `KeepLaunchPointDirection`, E로 돌아오면 원래 지점.
- [ ] [에디터] `SpecialVisualsSig` == 현재 E 묶음 시그니처, `*_Mount` 받침 존재, 프로필 `FxIndFlat` 길이 = 모듈 `SlotReadyIndicators` 길이. (사고: 6-380)
- [ ] [에디터] E 포드를 새 형식 파일런에 옮겨 단 묶음마다 아래 · 옆 렌더 — 포드가 파일런 · 옆 레일 미사일 날개를 파고들지 않는지(정점으로 재서 내린다 — `ACO_F14Installer.GloveDrop`). 스킨 메시 정점은 `BakeMesh(useScale: true)` × localToWorld. (사고: 6-416 레일건 · LGR · TLP · SCM)
- [ ] [플레이] 승객 쪽에서 `NetSelOn`을 흉내 내도 문이 열리지 않음, 여러 모듈 OR 묶음에서 바꿔 골라도 문이 닫히지 않음(01_units 업로드 전 검토 ⑥).
- [ ] [에디터] 닫힌 무장창: 모든 정점이 외피에서 ≥ 3cm 안, 7방향 렌더 차이 0, 스킨 무장은 `BakeMesh`(GBU-24), 듀얼 런처는 한 발 단위, 어댑터는 메시 이름(`_adpt`, `LAU-`)(6-376).
- [ ] [플레이] `ACO_DFUNC_Support.ProbeTip/LaserOrigin`이 새 형식 점(드로그 닿는 거리 1.13m, 6-380).
- [ ] [정적] 새 특수무장 순서(AddMissingExamples → Install → 무장 모형 → F-35B · X 설치 → 표시 → 스튜디오 → 도장 → Bake)와 Setup Check 재설치 경고에 새 형식 포함.

### 1-6. 도장 · 표시 · 데칼
- [ ] [에디터] **모든** 도장 마스크(E · F 포함)에 COLOR · UV2 · UV3 · UV4, 마스크 판 번호 +1. (사고: 6-376 E 마스크 UV3 비어 성조기 아랫줄이 F-35B 경로로)
- [ ] [에디터] `ACO_PaintInstaller.MeshKeepCurrent() == true`, `vp.Renderers`에 새 렌더러.
- [ ] [정적] `PaintSupported`는 실행 중 아무도 안 읽는다 — 미지원 형식이면 구현하거나 문서에.
- [ ] [에디터] `RoundelTypeMasks/FlapTypeMasks`의 0 또는 배열 밖 = "모든 형식" → 새 형식 비트 의도대로. `TypeRoots` · `TypeDecalKeys` · `PreviewDecalKeys` 길이 ≥ 형식 수.
- [ ] [플레이] `_decalType` ≠ 현재 형식이면 프로젝터 꺼짐(01_units 업로드 전 검토 ④).
- [ ] [에디터] 스튜디오 미리보기에 몸체 콜라이더(층 17), 굽는 장면에서는 기체 자체 콜라이더 끔. 렌더 검토 시트는 scratchpad에(Assets에 두면 재임포트).
- [ ] [에디터] 기본 알베도에 그려진 표식(라운델 등) 지움(6-376).
- [ ] [에디터] 유료 모델 몸체의 열린 모서리(삼각형 하나만 쓰는 모서리) 줄을 뽑아 뒤 옆 · 아래 3/4 렌더로 틈을 확인 — 틈은 도장 마스크 굽기에서 기존 정점으로 메운다(`ACO_F14Paint.StitchSeams`). 덕트 · 흡입구 안처럼 칠하면 안 되는 안쪽 면은 광선 조건으로 뺀다(`IntakeInside`). 고치면 마스크 판 번호 +1. (사고: 6-416)
- [ ] [에디터] 좌표를 옮겨 칠하는 무늬 중 **동체 옆 띠**는 새 형식 실제 좌표(UV4)로 자리를 정한다 — 옮긴 좌표로는 띠가 엉뚱한 자리에 간다. (사고: 6-416 띠 도장 25 · 26 · 27)

### 1-7. 수명 주기 · 동기화
- [ ] [플레이] `SFEXT_G_Explode` → 새 모델 꺼짐, `ReAppear` → 그 형식 상태 그대로(7-452).
- [ ] [에디터] `ACO_VehicleAutomation.RespawnRestoreObjects` ∩ 모든 프로필 `Objects` = ∅(리스폰 복구는 형식을 모르고 에디터 켜짐 값으로 켠다).
- [ ] [플레이] 기어 올림 → 폭발 → 리스폰 / 재출격 순간이동 / 30초 자동 회수 각각: 기어 내림 · 문 닫힘 · 레일 접힘 · 노즐 0 · 캐노피/사다리 원래대로 · 도장 MPB · 표시 · 발사 지점 유지.
- [ ] [플레이] 주기장(홈 50m) 밖 빈 기체는 `AircraftChangeBlock == 3`(01_units 업로드 전 검토 ⑩).
- [ ] [플레이] X 폭발 → 숨긴 사이 E 적용 → 리스폰: X 모델이 꺼진 채인지(`ShowAfterExplode`가 `_hideWas`로 되살림 — 미확인 위험).
- [ ] [플레이] `DFUNC_Special` Start보다 형식 적용이 먼저 오는 순서 → E 묶음 꺼짐(6-380), 애니메이터 파라미터가 비면 `ACO_AnimatorMirror._ready = false`로 다시 짝지음.
- [ ] [에디터] 4대 Network ID 충돌 0. [정적] 순간이동 · 기체 상태를 바꾸는 public 무인자 메서드 · SFEXT에 `InNetworkCall` 가드.

### 1-8. 저장 · 상점 · 번역
- [ ] [에디터] `UnlockId` 고유 · 불변(`aco_aircraft_<id>`), `Price` · `PrestigeRequired`는 프로필에.
- [ ] [에디터] `ACO_Shop.AircraftCards/AircraftCardFrames` ≥ 형식 수 — 격납고 생성기 + 판 번호. [플레이] 4번째 카드 선택 · 구매, `StatRaw/StatCells`가 프로필 성능과 맞음(E = 7칸).
- [ ] [에디터] TSV `flow.airframe.<x>` · `.trait` · `flow.btn.airframe.*` · `shop.aircraft.trait.*` · `help.*` 3언어 → ApplyTable + Bake.
- [ ] [에디터] `ACO_AircraftSilhouette`(스킨 메시는 BakeMesh bounds), 결과는 gitignore 경로.

### 1-9. 성능
- [ ] [플레이] 새 형식 4대 · 1.5km 밖 애니메이터 미러 대당 ≤ 0.08ms(6-380: 0.44~0.97 → 0.078).
- [ ] [에디터] 삼각형 수 · 텍스처 2048 이하(모델은 4대 모두에 들어간다, 4~5종까지).
- [ ] [플레이] 형식 Apply 1회 Stopwatch, 공용 부품 수(68 → 26 전례).

### 1-10. 커밋 · 문서
- [ ] [정적] 추적 중인 YAML(.prefab · .mat · .asset)에 유료 폴더 파일 GUID 0. 유료 모델 텍스처 파생 그림 · 효과음 제외.
- [ ] [정적] 설계 `01_units.md`, 메모리 갱신.

---

## 2. 새 무장(특수무장 · 모듈)

### 2-1. 정의 · 코드 [정적]
- [ ] ID가 새 고정 문자열(저장 키 `aco_unlock_<ID>`, `aco_special_id`). — `ACO_SpecialWeaponCatalog.Examples()`, 형제 ID로 grep해 새 줄만 늘었는지.
- [ ] ID를 하드코딩한 표 전부에 넣었다: Catalog `Descriptions` · CreateExamples Category=Other 목록 · `LaunchCallFor` · `ACO_DFUNC_SpecialEditor.LabelText`(하이픈 불가) · `ACO_F35BInstaller.RailGroups/BuiltInGroups`(없으면 문 무장) · Catalog `PreviewAlias` · `ACO_FxBuilder.IsMicroMissile/IsSaturationMissile/IsRailSlug`(`name.Contains` — 탄 이름에 RGP/MMP가 들어가면 그 궤적이 붙는다). — 형제 무장 ID로 grep해 같은 곳에 새 ID가 있는지.
- [ ] 파생 무장의 Apply는 부모 Apply 뒤 **다른 값만** 덮는다. (사고: 2026-11-26 ApplyRGPD가 Guided를 다시 불러 무유도 · 근접 · InheritVelocity 덮음)
- [ ] 사양 단위(MaxAmmo · SlotCount · 1회 발사 수)를 사용자 원문과 대조. (사고: 6-381 MSMC 슬롯 24 → 총탄 1.5배)
- [ ] `ACO_Missile`/`ACO_Ordnance`에 새 필드를 더했으면 **발사마다 대입**(풀 재사용). NetLaunch 매개변수는 8개(한도) — 더하지 않는다. slot은 byte, target은 ushort(NO_TARGET 65535).
- [ ] NetworkCallable 한도: NetLaunch 20/s, NetLaunchOrdnance 60, NetLaserAim 10 — 최대 발사율이 한도 안.

### 2-2. 생성 · 설치 [에디터]
- [ ] `Catalog.AddMissingExamples()` → `Install()`(Bake로는 안 생긴다). `SpecialWeapons/ACO_Special_<ID>.prefab` 루트 Def의 Id · Price · PrestigeRequired · SortOrder · Category · Icon, 자식 Module 값 = Apply.
- [ ] 탄 프리팹의 메시 목록 · 삼각형 수. 안 쓰는 원본 메시 삭제, `DisableOnExplode` null 아님. (사고: 2026-12-01 MSMC 탄에 AIM-9X 3m 메시가 켜진 채)
- [ ] 설치는 기체 **프리팹 파일**에. `Catalog.CountSceneSlotOverrides() == 0`, 아니면 `RevertSceneSlotOverrides`. (사고: 2026-11-21 씬 배열 덮어쓰기로 새 모듈 안 보임)
- [ ] 모든 기체의 `Modules`/`ModuleIds` 길이가 같고 새 모듈이 **맨 끝**. — `IndexOf(ModuleIds, "<ID>") == Modules.Length - 1`, 다른 번호 불변(NetEquip이 번호를 byte로 보낸다 — 구버전 인스턴스와 섞임).
- [ ] 배열 항목이 SaccEntity가 아닌 ACO 모듈 형식.
- [ ] 모듈 참조가 E 프리팹 4슬롯 각각에서 채워짐: SAVControl · HUDControl · TargetingTransform · FireKey · ObstacleLayers · WorldParent · LaunchPoints(≥ 슬롯 수) · LaunchSound · AmmoText/AmmoTextTMPUGUI.
- [ ] `Catalog.CountMissingLabels() == 0`, `ACO_MissileSlotBars_Module_<ID>` 존재, **SlotCount ≤ 16**(HUD SlotBars 16칸 고정 — 넘으면 말없이 잘리고 Setup Check 경고도 없다). (사고: 2026-11-26 RGP-D 글자 칸 빔, 2026-11-27 MFD "N/A")
- [ ] 외형 `Model/WeaponVis/<ID>`(이름 = ID, 공백 없음) → `ModuleVisuals[k]`, 셀 · 포구 발사 지점과 `LaunchPoints` 1:1, `LaunchFlashes[]`. Setup Check `XMissing()` OK.
- [ ] 원래 꺼진 오브젝트를 "켜는 목록"에 넣지 않는다. 문 · 레일 무장은 빈 `_Mount` 밑. (사고: 2026-11-28 F-35B pylon이 Objects에 들어가 기본 무장 보임, 6-380 E 날개 AIM-120D 사라짐)
- [ ] 도장 대상 새 메시면 PaintInstaller `PartMeshNames` 규칙 · `VehiclePaint.Renderers` 포함 · `MeshKeepCurrent()` true.
- [ ] F-35B: 설치 → 표시 → 스튜디오 → 도장 → Bake를 다시. `WeaponVisCurrent()` · `LaunchPointsOk()` true, 프로필 SpecialVisuals/LaunchModules/LaunchStart/LaunchCount/LaunchPointsFlat 새 칸, `F35B_LP_<ID>_*` 존재. (사고: 7-442 무장 모형 재생성 → F-35B 발사 지점 지워짐, 6-380 사본 셀 섞임)
- [ ] F-35B 무장창: 닫힌 상태 정점이 외피 +3cm 안, 무장창 앞뒤 z −2.84 ~ 1.25(`BayOpenZMin/Max`, Fit, SkinGrid), 스키닝은 `BakeMesh`로 측정. 레일 부품 기본 꺼짐(켜 두면 데칼 스튜디오가 몸체 부품으로 구워 20 → 128개). 7각도 렌더 확인.
- [ ] 셀 축 무장은 `KeepLaunchPointDirection`, `EjectDirection (0,0,1)`.
- [ ] 미리보기 `PreviewRoot/FA-18F(preview)/WeaponVis/<ID>`. Bake 뒤 `ACO_Loadout.PreviewVisuals[i]`와 `PreviewVisualsF35` 순서가 무장 목록과 같다. (사고: 2026-11-26 RGP-D가 끼며 미리보기 한 칸씩 밀림)
- [ ] 탄 없는 모드(ECM · 레이저)는 Missile null · 풀 없음, 레이저는 LaserBeam · LaserSound.

### 2-3. Bake · 링크 [에디터]
- [ ] 모든 `ACO_Loadout`의 SpecialIds/Names/Descriptions/Prices/Icons/Categories/**SpecialPrestige** 길이가 같고 SortOrder 순(7-227). 프레스티지 무장은 가격 0이라 SpecialPrestige가 짧으면 **공짜로 풀린다**.
- [ ] Stat*(Damage/Salvo/Ammo/Reload/LockRange/MaxRange/Speed/Accel/Flags) = 모듈 값(SyncLoadoutStats), CIWS · DECOY 플래그 의도대로.
- [ ] `weapon.Targets` 수 = TargetLayers 씬 오브젝트 수(비활성 포함, 자기 제외), null 0.
- [ ] InterceptHub/InterceptSites, HitWatch, Chatter, Rwr, F-35B BayMirror, **`ACO_VehicleUpgrades.Weapons` 포함**(빠지면 강화 · EXTRA AMMO 안 됨), `ACO_TargetMarkers.Weapons` 포함.
- [ ] 정의 프리팹 값 = 기체 모듈 값(Damage · MaxAmmo · SlotCount · SlotReloadTime · LockRange · MaxSpeed · Acceleration · TurnRate · ProximityRadius · SplashRadius · UpgradeFamily · TakesExtraAmmo · LaunchCall). (사고: 6-263 정의에 옛 값)
- [ ] 씬에 `ACO_SpecialWeaponDef`가 있으면 ERROR.

### 2-4. 실행 · 발사 [플레이]
- [ ] 시작 비용: 풀 사전 생성 = Σ(모듈 × max(NumPreInstantiated,1)) × 기체 수(미장착 모듈도 `SFEXT_L_EntityStart`에 생성). Instantiate 수와 ms 기록.
- [ ] 장착: `ACO_Loadout._special` = 새 인덱스 → `SFEXT_O_PilotEnter` → `ACO_DFUNC_Special._current == k`, 해당 `ModuleVisuals`만 켜짐, HUD · MFD 글자, 예외 0.
- [ ] 해금: 프레스티지 기준 미만 `IsUnlocked` false / 이상 true, 가격 칸 "★n 필요". 일반 무장은 `aco_unlock_<ID>` false면 잠김.
- [ ] 발사: 선택 + 락온 → 탄이 `LaunchPoints[slot]` 위치 · 방향, ConsumeSlot, `GetSlotProgress` 0→1(SlotReloadTime), 잔탄 감소.
- [ ] E → F-35B → F → E 3회: LaunchPoints 형식별 교체, 장착 묶음만, F-35B에서 E 묶음 꺼짐, 예외 0. (사고: 7-452 전환 뒤 AIM-120D 사라짐)
- [ ] `ACO_FlightHud._sight` 종류, 장전 막대 수 = SlotCount(8 넘으면 2줄).
- [ ] 락온 사거리가 표적 마커 표시 거리(`ACO_TargetMarkers.MaxDistance` 10 km)보다 긴 무장: 사거리 끝에서 내 락온 표시 · 다른 좌석의 동료 락온 테두리가 보이는가. (사고: 6-415 피닉스 30 km — 조종사 화면에 10 km 밖 표적 테두리가 없었다 · RIO 본인 화면도 같았다)
- [ ] [정적] 일반 락온 길(`ACO_DFUNC_Missile.IsCandidate` · `UpdateLock`)을 거치지 않고 락온을 넣는 새 길(스코프 지정 `Designate` 등)이 표적의 `ACO_LockGate`(BLOCK · 정면/뒤 원뿔 · 거리)를 같이 묻는가. [플레이] 제한이 켜진 보스(HYDRA 3 km 등)를 그 길로 락온할 수 없다. (사고: 6-415 피닉스 스코프가 HYDRA · BORDERLESS · 잠긴 C.K.W를 30 km에서 락온)
- [ ] 피해: NPC 전투기 · 지상 · 전차/벙커(6-351) · 함선 본체/부위(부위 0.2배, LASM만 FullPartSplash) · 보스 부위(6-255) = Damage × 배율, 아군 호위 · 플레이어 0(6-272).
- [ ] 6-383 무적 의심 복구: SAM `dead=true` + 체력 그대로 → 새 무장 명중 → dead false + `[ACO_SYNC] 무적 의심 복구`. 새 피해 경로면 FixStaleDead · HitWatch.Note를 지난다.
- [ ] CIWS: `InterceptHub.Register` ≥ 0. SeaSkim · 레이저 · Ordnance는 HubNoKill.
- [ ] 유도탄 → `ACO_FlareDispenser.RegisterIncoming`, IgnoreCountermeasures 의도대로.
- [ ] 폭발/리스폰은 미장착 모듈까지(ForwardAll) 탄약 가득 · 레이저 꺼짐, `SFEXT_G_ReSupply`는 장착 모듈만. 폭발 때 WeaponVis 숨고 형식에 맞게 복귀. 급유 드론 보급 뒤 가득.
- [ ] 강화 · EXTRA AMMO: ApplyUpgrades 뒤 MaxAmmo 기대값, UpgradeFamily None → 배율 1, TakesExtraAmmo 1.5배, 다시 타도 안 쌓임(7-448).
- [ ] 특수무장 · 기총 동시 발사 안 됨, 다시 탈 때 선택 안 남음(6-243).
- [ ] DropTime 무장의 저고도 박힘은 의도(MMP/MSMC 약 14m 낙하). 표적 잃으면 ColdFallbackForward.

### 2-5. 문서 [정적]
- [ ] `ACO_Strings.tsv` `wpn.<ID>` 3언어, 프레스티지면 `prestige.reward.N` · `load.prestige.req`.
- [ ] 아이콘 `Textures/Icons/aco_icon_weapon_<id>.png`(없으면 tab_missile). Def의 Icon은 `AddMissingExamples`가 Def를 만들 때만 채운다 — 아이콘을 나중에 그렸으면 `ACO_Special_<ID>.prefab` Def.Icon에 직접 넣고 Bake(SyncLoadouts). (사고: 2026-12-10 GPOD — Def가 먼저 생겨 Icon 비어 상점에 미사일 탭 아이콘)
- [ ] `ACO_PilotRecord` 무기고 칭호 분모에 프레스티지 무장을 넣을지 정했다.
- [ ] 설계는 `04_player.md`, 테스트는 "플레이어 — 무장 · 강화 · 기체" 묶음 끝.

---

## 3. 새 미션 페이즈 · 보스

### 3-1. 모듈 코드 계약 [정적]
- [ ] 판정(상태 변경)은 관리자 오너의 `IsFeasible`/`Begin`/`Tick`/`End`에서만. 글자 함수(`GetName`/`GetDescription`/`GetProgressText`)와 대사는 **동기화된 값만** 읽는다(6-34).
- [ ] 자체 동기화 값에 페이즈 도장 `CurrentStamp()`를 넣고, 읽을 때 `_stamp == CurrentStamp()`가 아니면 무시. 예: `ACO_Phase8294.IsLive/IsRevealed`. (사고: 6-34 새 페이즈 직후 이전 값이 43% 확률로 보임)
- [ ] 화면별 연출은 `IsLive()`(미션 진행 중 && `Manager.GetActiveModule()==this`)로 막고 `Update` 첫 줄에서 return. (사고: HYDRA ① 로비에서도 화재 · 대사 · 미사일 처리)
- [ ] 값을 못 받은 새 오너(`_stamp != CurrentStamp()`)는 생성기 상태로 다시 정하고 진행된 단계를 되돌리지 않는다.
- [ ] 시간은 동기화된 배치 시각 + 서버 시각, 마감 판정에 유예(6-34: 유예 3초로 거짓 도주 0%). `Time.time`은 대사 간격 같은 로컬 용도만.
- [ ] `IsFeasible`이 풀 여유를 실제로 확인(`Generator.CanDeployAce` 같은 함수), `Tick`에 `total == 0` → `RESULT_REPLACE` 분기.
- [ ] 기본 동작 함수 선택을 예외 표와 맞춘다: `WaveOnStart`(기본 true) · `WaveAroundSite` · `MarksObjectiveTag` · `HoldsResult` · `GetBannerRevision` · `GetBgmStage` · `HasZone` · `IsBossPhase`.
- [ ] 풀에서 다시 쓰는 보스: 스폰 1초 안 격파는 보류(`SPAWN_DOWN_GRACE`), 5초 넘게 0이면 확정(`DOWN_CONFIRM`), 오판으로 기록한 `_downMs` 같은 값은 되살아나면 0. (사고: 6-125, 6-268, 6-338)
- [ ] 한 번뿐인 플래그(`_said*` · `_done*` 등)를 `Begin`에서 다시 대입한다(둘째 판에서 단계 대사 · 연출이 안 나오는 원인).
- [ ] 미뤄 세거나 나눠 세는 값(주기 집계, `_pending*`)은 `End` · `ReleaseTag` · `HoldsResult` 경로에서 Flush. (사고: 6-379 ② 태그를 놓기 직전 1초 격추가 빠짐, FlushKills)
- [ ] 공통 스크립트의 보스 전용 분기를 빠짐없이: 8294는 `ACO_Chatter.Blackout` · `ACO_FlightHud.Iff8294` · `ACO_TargetMarkers`/`ACO_RadarContacts`/`ACO_TacticalMap`(`IsDisguised`) · `ACO_NPCFighterAI.IsBossAce` · `ACO_MissionGenerator`. — `grep -rln "ACO_Phase8294\|IsDisguised"`로 축 비교.

### 3-2. 생성기 · 목표 종류 [정적]
- [ ] 새 `OBJ_*`는 끝 번호(2026-12-03 마지막 `OBJ_AMBUSH = 27`). **세 곳**: 상수 선언 · `DeployObjective` 분기 · `ObjectiveCategory`(공중 `CAT_FIGHTER`, 거대 보스 `CAT_HVT`). — `grep -n "OBJ_<NEW>" ACO_MissionGenerator.cs` ≥ 3(OBJ_8294 예: 선언 · 분기 · 분류 세 줄). 빠지면 맨 끝 `else`가 **조용히 일반 편대**를 놓고 분류 기본값은 `CAT_GROUND`다.
- [ ] 목표 유닛이 일반 증원으로 섞이지 않게(에이스는 `AI.Ace`, 거대 보스는 HVT 분류).
- [ ] 마커 · 레이더 · 작전판 표시 분기(공중 보스 모양 · `IsUnitSuppressed` · `KIND_*`). HYDRA 6-359 ⑦ 연결 목록과 비교.
- [ ] 태그 0으로 부른 유닛(매복 편대 등)의 정리 시점을 설계에 적었다.

### 3-3. 등록 · Bake [에디터]
- [ ] 모듈 수 ≤ 30(2026-12-03 기준 26). — `FindObjectOfType<ACO_MissionManager>(true).GetComponentsInChildren<ACO_PhaseModule>(true).Length`. 넘으면 `MAX_MODULES` · `_phaseBlocked`(int 비트) · `ACO_HUDBuilder.DebugModuleRows`를 함께 고친다.
- [ ] 새 모듈은 관리자 자식 **맨 끝**(종류 번호 = 20 + Hierarchy 순서). Bake 전후 `manager.Modules` 이름 순서 비교 — 앞 순서 불변.
- [ ] `ACO_PhaseModuleSetup.Ensure<New>`(있으면 return) · `MissingBossModules` · `AddBossModules`에 추가. [고치기]를 두 번 눌러도 모듈이 하나.
- [ ] `PhaseWeights` 5칸 명시 + `MinPhase`. 비워 두면 Weight 1이 모든 페이즈에 적용돼 1페이즈에도 나온다(8294: `{0,0,1,1,0}`).
- [ ] 풀 사본 수 ≥ 빌더 상수(`*Pool*` — 예: `ACO_8294Builder.Pool8294`, `ACO_PrefabBuilder.ShadePoolSize`), Bake 경고 "풀(Fighters)에 없습니다" 없음.
- [ ] Bake 연결 null 0: Manager · Generator · Units · `ACO_PhaseBoss.Chatter`(null이면 `SayTableAs`가 말없이 return) · Flow · 편대/부위 목록 · 공통 스크립트 역참조. 새 모듈의 public 참조 필드를 리플렉션으로 훑어 null 목록 출력.
- [ ] `ACO_ShipParts.FindWrong()` → 0(부위 배열에 SaccEntity 없음).

### 3-4. 대사 · 음성 · BGM [에디터]/[정적]
- [ ] `LineEvent`/`LineSpeaker`/`LineText`/`LineClip` 길이 같음, Speaker 0~5, Event는 `SIT_*` 안. 인스펙터 라벨(`ACO_PhaseFortressEditor`의 `XxxSituations`/`XxxSpeakers`)이 SIT 순서와 맞음.
- [ ] `ACO_LocalizationSetup.MissingRadioLines().Count == 0`. 번역은 영어 원문(Trim) 전체로 찾으므로 한 글자만 고쳐도 영어로 나온다. 대사 필드 이름이 `Line*` · `*Text` · `*Texts` · `Awacs*` 꼴이 아니면 검사에서 빠진다.
- [ ] 숫자가 들어가는 줄은 `SayTable`의 `{left}` 경로로만(이어 붙이면 번역 안 됨, 6-175).
- [ ] 음성: `Tools/aco_voice_lines.json` id · 글자와 `ACO_VoiceLines` 클립 표 순서 1:1, `LineClip[i].name == <Prefix>_<Clips[i]>`. 글자를 바꾼 줄은 **클립 칸을 비우고** 다시 채운다(`Fill`은 빈 칸만).
- [ ] ElevenLabs: AWACS · 아군 `eleven_v4`, 키는 환경 변수만, 약어는 소문자, 군중 태그 금지.
- [ ] 시작 직후 대사가 큐(`VoiceQueueDelay` 8초)에서 버려지지 않는지 `TableTime` 합 대비 keep 확인(8294 합류 대사 `CheckInKeep` 20초).
- [ ] BGM: `BgmUrls`/`BgmNames`/`BgmGains` 같은 길이, 단계는 `BgmUrls2/3` + `GetBgmStage`. 정체를 숨기는 보스는 0단계에 보스 곡 금지, `IsBossPhase`는 공개 뒤에만 true.

### 3-5. 칭호 · 기록 [정적]
- [ ] `GetAchievementId()` 문자열을 `ACO_PlayerProgress._bossIds` **끝**에(키 `aco_boss_<id>_kills/_flags`). `_pendingBoss`가 int 비트 → 보스 31개 이하(지금 12).
- [ ] 기록판 보스 탭 = 보스 수 × 5줄 ≤ `ACO_HUDBuilder.PilotRecordRows`(80) — 17보스부터 넘친다(16 × 5 = 80).
- [ ] TSV `title.boss.<id>` · `title.boss_<id>_kill/_s/_solo/_party` 3언어 + `Docs/TITLE_LIST.md`.
- [ ] `ClearBonus`는 기존 보스 범위(1만 ~ 1.6만), `ExtraTime`은 시간 제한 페이즈만(6-334).

### 3-6. ClientSim 진행 [플레이]
- 준비: 백킹 UB에 `DebugFirstModule` = 모듈 인덱스 → `__0_phases__param` → `__0_StartMission`(export 이름 확인). 서버 시각은 timeScale을 따르지 않으니 시간 조건은 필드값(예: `RevealTimeout`)을 줄여 시험. "날고 있는 플레이어"는 `EditorApplication.update`로 `Flow.Aircraft[0]`을 매 프레임 이동(0.5초에 12.5m 이상).
- [ ] 로그 "디버그 1페이즈 강제: <이름>", "배치 불가 — 평소대로 고름" 없음, `GetActiveModule() == newModule`.
- [ ] "목표 배치(<라벨>) #n: placed/count"에서 placed == count. **"목표 배치(편대)"가 나오면 3-2 첫 항목 실패.**
- [ ] 페이즈 전체 뒤 로그에 `halted` · `Exception` · `GetComponentShim` · `OnDeserialization event failed` 0건.
- [ ] 배너 · 진행 글자, `GetBannerRevision` 변화 때 배너 재표시, 한/일로 바꿔 무전 자막 번역.
- [ ] 상황을 강제로 만들어(체력 · 거리 조작) 대사가 순서대로 **한 번씩**, 화자 이름 · 색 · 채널(7-466 방식).
- [ ] 목표 격파 → "<이름> 성공, 보너스 n", 성공 대사, 다음 페이즈. (`ObjectiveSettleTime` 10초 안 격파는 늦게 셀 수 있음, 6-338)
- [ ] **같은 보스 연속 두 판**(첫 판을 끝까지 진행한 뒤): 둘째 스폰 체력 가득, 출현 때 격파 · 격추 대사 없음, `_downMs` 등 0, **둘째 판에서도** SIT 대사가 각각 1회 · 부위 마커 수가 첫 판과 같음 · 셔터 · 코어 폭발 연출이 나옴. (사고: 7-383 대사 9종, 03_bosses 육상전함 둘째 판 방장 화면에 마커 · 셔터 · 폭발 없음)
- [ ] 페이즈 끝 · 보스 격파 뒤 남는 것: 보스 탄이 날고 있을 때 · 격파 직후 · 과열 연출 중에 각각 End 또는 `AbortMission` 강제 → 1초 뒤 켜진 보스 탄 0, 그 모듈 AudioSource `isPlaying` · Light 0, 30초 동안 그 보스 대사 0, 격파 전에 쏜 탄이 이긴 결과를 실패로 바꾸지 않음. (사고: 6-359 HYDRA ②④⑤, 7-402 BORDERLESS 카운트다운, 7-383 칼리번 과열 빛 · 충전음)
- [ ] 실패 · 시간 초과(`TimeLimitPerPhase` 축소) → 로비 뒤 연출 플래그(예: `Chatter.IsControlBlocked()`) false, 태그 · 태그 0 유닛 `IsUnitUsed` 0, 다음 미션 AWACS 정상(7-458).
- [ ] 풀 사본을 꺼서 배치 불가 → `IsFeasible` false면 평소대로, 배치 0이면 20초 안에 "모듈 배치 실패"로 교체(멈춤 없음).
- [ ] 보스 기록: `RequireSortie` false → 클리어 → "[ACO] 기록: 보스 페이즈 클리어 <id>", `GetBossKills(b)` +1.
- [ ] 늦게 들어온 사람 흉내: 로컬 대사 기준(`_lineStamp` 등)을 되돌려도 지난 대사가 다시 나오지 않고 현재 상태가 바로 맞음.
- [ ] 오너 변경 흉내: 동기화 `_stamp`를 0으로 → 다음 Tick에서 단계를 되돌리지 않음.
- [ ] 배치 · 공개 · 증원 프레임 최대 ms(7-467 기준), 다른 페이즈 중 새 모듈 Update는 µs 수준.
- [ ] [정적] 마감 · 도주 같은 시간 판정이 있으면 `python Tools/aco_sync_sim.py`에 시나리오를 더해 거짓 실패율 0%.

### 3-7. 문서
- [ ] 설계는 `03_bosses.md`(일반 페이즈 `02_mission.md`), 테스트는 `## 보스` 묶음 끝.
- [ ] 패치노트에 반전(위장 · 두절 · 정체)을 쓰지 않는다 — 보스 이름과 칭호만.

---

## 4. 새 NPC 유닛

### 4-1. 모델 [에디터]
- [ ] 멀리서 보는 유닛은 처음부터 로우폴리(지상 차량 · 발사대 약 3~5k tris, 함선은 같은 급과 비교). 볼트 · 사다리 · 난간 같은 작은 조각 없음. — 프리팹 `MeshFilter` 삼각형 합. (선례: TEL 14,600 → 3,200)
- [ ] 글자 · 표식은 텍스처에 직접(얇은 판 금지). — bounds 한 축 < 0.02m인 렌더러 0. 좌우 거울 방향은 렌더로.

### 4-2. 스크립트 계약 [정적]
- [ ] 생성기와의 덕 타이핑 계약(최소 예: `ACO_StaticTarget`): `MissionSpawnPosition/Rotation/Revive`, `TargetHealth`, `BaseHealth`, `MarkerLabel`, `ScoreValue`, `HideOnDeath/ShowOnDeath/DisableCollidersOnDeath`, 이벤트 `MissionSpawn` · `MissionDespawn` · `Explode` · `_SyncRevive` · `_LocalRefillHealth` · `_RespawnTargetHealth` · `IsDestroyed()`. 이름이 다르면 `GetProgramVariable`이 null → 라벨 "GND"/"TGT", 점수 fallback으로 **조용히** 떨어진다. — 호출 쪽 `ACO_MissionGenerator`의 ApplyGroundLike · _SyncRevive · LocalRefillUnit과 이름 대조.
- [ ] **새 클래스**면 타입을 하드코딩한 목록 약 10곳에서 빠진다 — 가능하면 기존 클래스에 `Kind`를 더한다. 새 클래스로 간다면 전부 확인: `ACO_SceneBaker.Game` BakeMissionGenerators(풀 수집) · `ACO_MissionGenerator` ApplyUnitTier/QueueFixedHealth/LocalRefillUnit/IsGroundMover · `ACO_SceneBaker.Units` BakeTierHealth · `ACO_Missile`/`ACO_Ordnance` ArmorSplash · `ACO_Missile.ApplySplash` 아군 제외 · `ACO_SceneBaker` AirUnitRoots · `ACO_TargetMarkers` 마커 모양 · `ACO_RadarContacts` · `ACO_TacticalMap`. (사고: 6-249 R1 BaseHealth 없음 → 깎인 체력을 최대로)
- [ ] 동기화: 위치는 가능하면 서버 시각의 함수(함선 순항 6-8), NPC 전체 전송량은 초당 20회보다 충분히 낮게.

### 4-3. 프리팹 구조 [에디터]
- [ ] 빌더는 공용 `SaveAndCleanup`으로 저장 → 모든 `SaccTarget.PredictExplosion == false`, `ACO_PrefabTuning.CountPredictOn() == 0`. (사고: 6-248 빌더 4개가 예측 격추를 켠 채 저장)
- [ ] 루트에 layer 17 + 솔리드 Collider + SaccTarget + Animator가 **같은 오브젝트**. 컨트롤러 이름 "Target", `keepAnimatorStateOnDisable` true. 자식 이름 정확히 `AAMTarget`(isTrigger, 적 공중 29 / 적 지상 30 / 아군 25·26)과 `Effects`. 부위 콜라이더는 각 부위 루트에(자식 콜라이더 금지, 6-8). (사고: SaccEntity만 있으면 피해 0)
- [ ] SaccEntity: 적은 `AAMTargetsLayer = 25`(아군 지상도 쏘면 +26). 런처가 있으면 진짜 SaccEntity(NoSaccEntity는 NRE). 기본 `TargetLayers = 1<<25`.
- [ ] SaccTarget: `RespawnDelay == 0`, `ExplodeOther`에 유닛 스크립트(SaccEntity 아님), 루트 `Health == BaseHealth`, 씬 인스턴스 Health 오버라이드 없음. (사고: 6-241 루나 스폰 직후 40%)
- [ ] 부위 배열 원소 형식이 `ACO_AAGunSite`/`ACO_SAMSite`/`ACO_FortressPart`, `ACO_ShipParts.FindWrong()` 빈 목록.
- [ ] `HideOnDeath`에 Model과 엔진 소리, `ShowOnDeath`에 DeathEffects, `DisableCollidersOnDeath` 채움. `ACO_FxBuilder.CountMissingDeathFx()`가 늘지 않음. 에이스는 공중 효과. (사고: 6-227 적 항모 VLS 폭발 없음)
- [ ] NPC 기총 트레이서는 시각 전용: `Gun` 아래 `ParticleSystem.collision.enabled == false`.
- [ ] 항공기 플레어: 루트 `ACO_FlareDispenser` + `AI.Flares`. 일부러 빼면 문서에(일반 전투기 6기 · 아군 건십은 의도).
- [ ] 런처: `AAM` 할당, `NumMissiles`/`NumPreInstantiated`(6-390), LaunchPoint +Z 앞(콜드런치는 위), 함선 VLS는 `ACO_Missile_VLS_HOT`.
- [ ] 항공기 엔진 소리: `ACO_EngineSounds.Names/Volumes/Ranges` **세 배열 길이 같음**(검사 없음). 전투기 · 에이스 0.4/2500m, 폭격기 · 수송기 0.7/3500m, 드론 0.35/1200m(같은 급 기존 값과 비교 — 예외: `NPC_FriendlyGunship` 0.7/2500m). `EngineSound`가 Model 아래, spatialBlend 1, loop. (사고: 2026-12-03 8294SQ가 너무 커서 전투기 · 에이스 전부 0.7 → 0.4)
- [ ] 이미 적용된 Tuning 값이 새 프리팹에도: `NoDamageBelow == 0` · Part/CoreSplashScale · ArmorSplashScale · `ACO_NPCFighterNet.SmoothTime 0.8`/`KeepVelocityOnCorrect`(에이스 0.15s/2.5m/3°) · `MaxAltitude` · Debug* 플래그 전부 false. 같은 급 기존 프리팹과 필드 비교.
- [ ] `NPC_Fortress` · `NPC_Railgun`은 다시 만들지 않는다(손으로 맞춘 스케일 1.667). 부위 추가는 `LoadPrefabContents` + Tuning 항목.

### 4-4. 풀 · Bake [에디터]
- [ ] 생성기 `UnitPoolRoot` 아래, 필요 수는 `MissingPoolUnits` 또는 Setup Check 풀 항목에. 활성 상태는 같은 종류 기존 풀 유닛과 맞춘다.
- [ ] Bake 로그 "미션 생성기 … 전투기 N기, 지상 유닛 N대, 고가치 표적 N개, 호위 대상 N기"의 해당 수 증가, `generator.<List>`에 인스턴스. 부위(함선 · 전차 아래 SAM/대공포)는 GroundUnits에 들어가면 안 된다.
- [ ] `BaseHealth == TargetHealth.Health`, 로그 "기준 체력(BaseHealth)을 채웠습니다"에 포함.
- [ ] 락온 목록: 적이면 모든 플레이어 기체 `ACO_DFUNC_Missile.Targets`에 새 `AAMTarget`, 아군이면 적 NPC `SaccEntity.AAMTargets`에만. 어느 배열에도 null 0.
- [ ] CIWS(`MarkerLabel "CIWS"`)는 `InterceptDefaultsApplied` + BakeCiws 목록. 런처는 `InterceptHub` · `Radar` 연결. 아군 공중은 `ACO_AirCollisionIgnore` + `BodyColliders`.
- [ ] 마커 풀(현재 96) > 한 화면 최대 동시 유닛 + 새 유닛. (사고: 6-270 도시 차량 17대 → 64 → 96)
- [ ] [정적] 배치 규칙: `RejectBelowSeaLevel` · `SeaCheckPoints` · `SafeZoneMargin` 5km. 항모 기준 오프셋에 `HomeBase.TransformPoint` 금지(스케일 100).
- [ ] 아군을 25 · 26에 두면 적 NPC 전원 `AAMTargets`가 늘어난다 — 증가량 × 사이트 수로 탐색량 계산.

### 4-5. 스폰 · 전투 [플레이]
- [ ] 스폰 직후(디버그 페이즈 강제 / `__0_RequestDeployObjective`): 지면 · 수면과 몇 m 이내(공중은 고도 범위), 3프레임 뒤 · 4초 뒤 `Health == FullHealth == BaseHealth × 숙련도 배율`, 로그 `halted` · `GetComponentShim` 0. (사고: 7-33 처음 나온 유닛 안 죽음)
- [ ] 지형 여러 판: 지형 리롤 10회 × 배치 → 지상 유닛 발밑 레이캐스트 차 ≤ 1m, 바다 위 지상 유닛 0, 경사면에서 뜨거나 묻힘 0. (사고: 6-298, 6-269, 7-383 ECM 기지가 바다 위에 뜨고 경사면에 묻힘)
- [ ] 격파 → 다음 미션 부활 **3회**: 격파 때 Hide/Show/콜라이더/`AAMTarget` 꺼짐 · 발사 0 · 부위 Silence, 부활 때 모델 · AAMTarget 켜짐 · 체력 가득 · 다시 쏨. (사고: 7-37, 6-337, 7-181)
- [ ] `MissionDespawn` 뒤 비활성, 지연 이벤트 예외 0, 날던 탄은 풀로.
- [ ] 6-249 R3: 스크립트를 격파 상태로 강제 + `Health > 0` → `_SyncRevive`가 되돌림. 6-383: `dead` true 강제 → 명중 → 복구 로그.
- [ ] 늦게 들어온 사람: `MissionRevive=false`로 `MissionSpawn` → 위치만, 체력 다시 안 채움.
- [ ] 교전: 락온 진행, `FireAt`/`NetLaunch`, `LaunchTarget`, 피락온 경고. `TargetLayers`에 자기 편 없음.
- [ ] 미사일 미리 채우기: 켜진 프레임 Instantiate 0, 0.5~2.5초 뒤부터 한 발씩 `min(NumMissiles,4)`까지.
- [ ] 범위 피해: 아군 근처 폭발 0, 적 장갑 · 함선 비직격 배율 0.1~0.5, 코어 면역 보스 0.
- [ ] 플레어(7-456), CIWS 요격(7-450, 파괴된 CIWS는 요격 안 함), NPC 기총은 표적 오너 화면에서만 0.5초 체류 뒤 피해.
- [ ] 마커: 스폰 뒤 0.25초 안 `ACO_TargetMarkers._activeCount` 포함, 라벨 · 모양 · TGT, 격파 즉시 사라짐. 레이더 · 지도 색. 격추 기록 한 번, `LastHitByPlayer` 채워짐(UNKNOWN 아님, 7-74).
- [ ] 비용: 첫 활성 프레임 유닛당 수 ms 이하, 평소는 멀면 잠/LOD(대공포 4.5km · SAM 7km · 호위 6km · 이동 5km). [정적] Update 안 `Physics.OverlapSphere`(NonAlloc만) · `GetComponent` · 문자열 합치기 · `Instantiate` 0.

### 4-6. 문서
- [ ] 설계 `01_units.md`(보스 `03_bosses.md`). MarkerLabel 같은 짧은 라벨은 영어 그대로, 번역할 이름은 TSV 키.

---

## 5. 새 UI 패널 · HUD 요소 · 설정 항목

### 5-1. 생성 코드 [정적]/[에디터]
- [ ] [에디터] 크기: 캔버스 1단위 = 1mm(`MakeUiPanel` scale 0.001). 버튼 ≥ 120×76, 라벨 글자 ≥ 기존 최소(안내 30). — 모든 Button rect · `TMP_Text.fontSize`(자동이면 fontSizeMin) × 루트 스케일 최솟값 출력.
- [ ] [에디터] 누르는 UI는 Default 레이어(0) + `Canvas(WorldSpace) + GraphicRaycaster + VRCUiShape`. UI 레이어(5)는 VRChat 레이저가 무시(6-47).
- [ ] [에디터] **모든 Selectable `navigation.mode == None`**(Button · InputField · VRCUrlInputField · Scrollbar · Toggle · Slider). `MakeUiButton`은 이미 None, 나머지는 직접. — 씬 · 프리팹 전체에서 None이 아닌 것 0. (사고: 2026-11-26 WASD가 헐넘버 칸에 입력)
- [ ] [에디터] ScrollRect 안 버튼마다 빈 ScrollRect(가로 · 세로 false, content null) sink. — 각 Button의 `GetComponentInParent<ScrollRect>()`가 자기 sink인지. (사고: 2026-11-25 도장 카드가 거의 안 눌림)
- [ ] [에디터] 겹친 창 · 팝업은 바탕 Frame `raycastTarget = true` + sortingOrder가 뒤 판보다 큼(6-291). 장식(아이콘 · 라벨 · 박스)은 `raycastTarget = false`.
- [ ] [에디터] 번역 라벨: 오브젝트 이름 = TSV 키, 기본 글자 `ACO_LocalizationSetup.English(key)`, `LocFit`. 생성 로그에 "번역 표에 키가 없습니다" 0. 키가 아닌 TMP 이름이 우연히 키와 겹치지 않음(Bake가 라벨로 등록해 덮어씀).
- [ ] [정적] 렌더 순서: 불투명 Standard 큐 상한 2449(2650 넣으면 2000으로 돌아감), 격자 2440 · 마커 오버레이 4900과 비교, 캔버스 sortingOrder < 암전 구 32767. (사고: 6-317, 6-187)
- [ ] [에디터] 판과 다른 면 사이 1cm 이상(Z파이팅 · 뒤 글씨 비침 방지, 가챠 단말 케이스 글씨 비침 사례).

### 5-2. 판 번호 · Setup Check [에디터]
- [ ] `ACO_PrefabVersions.Entries` 등록 + 저장 뒤 `Stamp`. 하위 화면(도장 · 표시 탭)은 부모 항목(`ACO_DecalStudio`)을 올린다. 모든 Entry `IsOutdated` false.
- [ ] Setup Check "패널 / HUD"에 `FindOne<새 스크립트>() == null` → `PlacePrefab` 항목(프리팹이 없으면 `IsOutdated`가 false라 아무 경고 없음). 씬 인스턴스가 옛 구조인지 판정하는 항목(예: `ValueTexts.Length < ITEM_COUNT`).
- [ ] 다시 만든 뒤 씬 인스턴스의 `GetPropertyModifications` 중 위치 · 회전 외 남은 것 0(옛 RectTransform · 배열 오버라이드). 함내(ACO_Interior) 자리를 쓰면 Interior 업데이트 뒤 오버라이드 재적용.

### 5-3. Bake 연결 [정적]/[에디터]
- [ ] 새 버튼 클래스를 `ACO_SceneBaker.Ui`의 효과음 연결 목록에 추가(타입을 하나씩 적은 목록 — 빠지면 Sound null, Setup Check도 못 잡음).
- [ ] 번역을 듣는 스크립트는 필드 이름 정확히 `public ACO_Localization Loc;` + `public void LocalizationChanged()`. Bake 로그 "패널 스크립트 N개" 증가, `loc.Listeners`에 포함.
- [ ] 머리 · 시선에 붙는 HUD는 `BakeUiLayers` roots 목록에 추가(UI 레이어 5, 사진에 안 찍힘). Bake 뒤 하위 layer 5, Selectable/Collider가 있는 것만 0.
- [ ] Button onClick 영구 리스너 = 백킹 `UdonBehaviour.SendCustomEvent("Click")`, 그 프로그램 EntryPoints에 `Click`.
- [ ] Bake 뒤 새 패널 public 참조(Progress · Loc · Sound · Flow · Settings …) null 0.

### 5-4. 런타임 [정적]/[플레이]
- [ ] [플레이] 가드를 넣은 뒤에도 로컬 클릭은 동작: `button.onClick.Invoke()` 뒤 크레딧 · 장착 ID 변화.
- [ ] [플레이] 실제 입력 경로: `ExecuteEvents` pointerDown → 0.02px drag → pointerUp → onClick 불림, 목록 ScrollRect `OnBeginDrag` 안 잡힘.
- [ ] [플레이] 새 HUD 요소의 극값: 속도 0, 피치 ±89/91°, 배면, 헤딩 359.9 → 0에서 표시값 NaN/Infinity 0, 한 프레임 튐이 임계값 아래. (사고: 6-299 정지 때 AOA 0~180 튐, 6-320 FPM 90° 넘으면 가운데로, 7-468 래더 90° 근처 튐)
- [ ] [정적][플레이] 저장은 `OnPlayerRestored(local)` 뒤에만(`_restored`). 불러오기 전 Adjust를 불러도 PlayerData 키가 생기지 않는다.
- [ ] [정적] HUD 설정 항목 추가 시 함께: `ITEM_COUNT` + ITEM_ 상수 · `_keys` · `ItemNames` · `Steps/Mins/Maxs` · `_fbSteps/_fbMins/_fbMaxs`(길이 = ITEM_COUNT, 2026-12-03 기준 41) · Adjust 토글 목록 · Start `_defaults` · Apply/PreviewFor · 빌더 카드 줄 · TSV `set.*`. [에디터] 씬 HudSettings 배열 길이 = ITEM_COUNT, `Steps.Array` 오버라이드 없음(6-244).
- [ ] [플레이] 언어 변경이 Start 전에 와도 예외 0(`SetSetting(1)`을 첫 프레임에).
- [ ] [플레이] 저장 왕복: 값 변경 → `PlayerData.TryGetFloat(local, "aco_hud_<id>")`, 플레이 재시작 뒤 유지, RESET이 기본값으로.
- [ ] [정적] 플레이어 이름을 TMP에 넣을 때 `<noparse>` 또는 `<>` 치환(MissionLog.ShortenTo · PilotTag.Clean 방식), 번역 토큰 `[[ ]]`도 끊는다.
- [ ] [플레이] 디버그 UI는 `AllowedPlayers`에만 보임(ClientSim 이름 바꿔 확인).

### 5-5. 글자 · 번역 [에디터]/[플레이]
- [ ] 키 라벨 전부, ko/en/ja/zh_tw/zh_cn 각각 넣고 `ForceMeshUpdate()` → 자동 크기는 `!isTextOverflowing`, 고정은 `GetPreferredValues` < rect. 넘치는 (키, 언어, 필요 폭) 출력. 측정 뒤 0-6 FontAtlasGuard 재확인.
- [ ] 값이 들어가는 문장은 최악값으로(`9,999,999 CR`, 긴 TAC 이름).
- [ ] 패널 글꼴 LiberationSans SDF + 보조 Pretendard(→ JP → NotoSansTC → NotoSansSC): `PanelFallbackReady()` · `PanelFontsReady()` true.
- [ ] 보조 글꼴을 새로 붙이면 줄 높이 · 윗선 · 아랫선(`faceInfo`)을 첫 글꼴과 맞춘다(`MatchLineMetrics`). 다르면 그 글꼴 글자가 한 자라도 든 줄만 높아져 제목이 칸을 넘친다. (사고: 6-478 Noto Sans 줄 높이 21% 큼 → 간체 라벨 32개 넘침)
- [ ] `ACO_Localization.SetSetting(0~5)` → 새 패널 TMP `.text`가 TSV 해당 열과 같음, 키가 그대로 보이는 글자(`^[a-z]+\.[a-z.]+$`) 0.

### 5-6. 성능 [정적]/[플레이]
- [ ] 월드 판은 `Near()`일 때만, 타이머(0.25~0.5초) + 버전 비교(`Progress.GetVersion() != _seen`)로 바뀐 때만 다시 그림. 무거운 목록은 별도 조건(보유 수 변화). (사고: 2026-11-26 [보유만] 200×40 순회 → 1분마다 끊김)
- [ ] 글자는 바뀔 때만 또는 0.1초 간격, 자주 바뀌는 글자에 자동 크기 금지.
- [ ] 미리보기는 `PreviewTime` 뒤 꺼지고 꺼진 뒤 비용 ≈ 0.

### 5-7. 문서
- [ ] 설계 `06_hud_ui.md`(격납고 · 상점은 `04_player.md`). 테스트 첫 줄은 "(먼저) Setup Check … [고치기] → 번역 표 → Bake → 씬 저장", 다섯 언어 · 칸 넘침 · VR/데스크톱 클릭 · 재접속 저장 · (글로벌이면) 다른 사람 화면.

---

## 6. 저장 · 동기화를 바꿀 때

### 6-1. 저장 [정적]
- [ ] 키 표에 새 ID로 추가: `ACO_PlayerProgress` KEY_* · `_upgradeKeys` · `_consumableKeys` · `_callKeys` · `_bossIds`, `ACO_HudSettings._keys`, Catalog `Example.Id`, `ACO_AirframeProfile.UnlockId`. — `git diff HEAD -U0 -- <파일> | grep -E '^[-+].*"[a-z0-9_]+"'`: `-` 줄 ID가 모두 `+` 줄에 그대로.
- [ ] ID 표 길이 = 항목 수(`_upgradeKeys.Length == UPGRADE_COUNT` 등). 다르면 `OnPlayerRestored`가 오류만 남기고 강화를 저장하지 않는다. [에디터] `RetrieveProgram()` 힙에서 길이 확인.
- [ ] **번호로 저장하는 키는 끝에만 붙인다**: 도장 `aco_paint_bits`(비트 = 목록 번호 — `python -I Tools/aco_paint_schemes100.py` assert 없음 — **이 스크립트는 잠금 · 출력 파일과 ACO_PaintCatalog.cs를 LF로 다시 쓴다**, 실행 뒤 줄 끝 확인. 지운 도장은 HIDDEN), `aco_pref_aircraft`(프로필 순서 0 E · 1 F · 2 F-35B), `aco_call_pick`(1 + CALL_*). 앞에 끼우면 저장된 선택이 옮겨 붙는다.
- [ ] PlayerData 100KB 예산 — 수십 개 넘게 늘 수 있으면 bytes 하나로 묶는다(도장 비트 배열 선례).
- [ ] 기존 키의 의미가 바뀌면(int → bool, 단위) `DATA_VERSION`(`aco_ver`) +1과 한 번만 옮기는 분기.
- [ ] `ACO_UrlStore` 16칸 동기화 필드 수 불변(칸 번호 = 저장 ID, 0~3 데칼, 4~15 예약). — `git diff HEAD -- …/ACO_UrlStore.cs | grep UdonSynced` → 0.

### 6-2. 동기화 [정적]/[에디터]
- [ ] [에디터] 새 behaviour의 `UdonSyncedAttribute` 필드를 리플렉션으로 나열(상속 포함) → 0-2의 144B 규칙, `[UdonBehaviourSyncMode(Manual)]` 확인. MissionManager(약 165B) · PhaseSubmarine(약 170B)은 가변 필드가 있어 통과 중 — 그 배열을 지우면 사고가 다시 난다.
- [ ] 늦게 들어온 사람: `OnDeserialization`으로 상태를 다시 만든다. 오너 이탈: 새 오너가 이어받을 값이 동기화돼 있고 0으로 덮지 않는다(6-296).

### 6-3. ClientSim [플레이]
- [ ] 네트워크 가드(가드가 빠졌으면 ClientSim에서 실제로 구매 · 프레스티지가 실행되니 **먼저 크레딧 · 저장 값을 적어 둔다**): 대상 UB에 `SendCustomNetworkEvent(NetworkEventTarget.All, "<메서드>")` → 크레딧 · 프레스티지 · 저장 그대로, 같은 메서드 `SendCustomEvent`는 동작. (ClientSim에서 `InNetworkCall`이 실제처럼 나오는지 먼저 확인)
- [ ] 저장 왕복: `DebugSetCredits` → 구매 → 키 값. `OnPlayerRestored` 전 구매는 `_pending*`로 합산, 전에 부른 버튼은 저장 키를 덮지 않음.
- [ ] `OnPostSerialization`의 `result.byteCount`를 로그로(144 근처인지). 실제 수신은 ClientSim이 재현 못 하니 [사용자].
- [ ] Start 전 이벤트 흉내: 오브젝트를 끈 채 핸들러 SendCustomEvent → `NullReferenceException`/`OverflowException` 0.

---

## 7. 출시 · 커밋

### 7-1. 정리 [정적]
- [ ] 바꾼 파일 줄 끝(CRLF/LF)이 HEAD와 같다 — Python으로 HEAD 바이트와 작업 파일의 CRLF 수 비교(Git Bash `grep -c $'\r'`은 믿지 않는다). 새 파일은 같은 폴더 다수 형식.
- [ ] 플레이어 기체를 고치는 도구는 E 프리팹 에셋(`LoadPrefabContents("Assets/Pit-bool/FA-18E Main_ACO.prefab")`)을 고친다. 기체 오브젝트 이름 변경 금지.
- [ ] [에디터] 빌드 훅 순서: 고아 정리 9 → SAV 10 → SceneBaker 11 → SyncMode 12 → NetworkID 13 → FontAtlas 14. 새 훅은 프로젝트 루트에서 `grep -rn callbackOrder Assets/ACO_Addon/Editor Assets/SaccFlightAndVehicles`로 겹침 확인.
- [ ] [에디터] Main.unity `ACO_VersionGuard` 인스턴스가 켜짐(프리팹 인스턴스라 YAML에서는 `propertyPath: m_IsActive` / `value: 1` 오버라이드 — 에디터에서 `activeSelf`로 보는 게 확실, 6-325에서 한때 꺼짐).
- [ ] [정적] 배포 전 Debug 플래그(DebugFlight · DebugNetwork · DebugHitLog) 꺼짐(TEST_CHECKLIST "배포 전").

### 7-2. 패치노트 [정적]
- [ ] `Credits/ACO_Updates_{ko,en,ja}.txt` 첫 줄이 빈 날짜 머리 `<size=120%><b></b></size>`, 새 줄은 그 아래, 세 언어 줄 수 같음. 머리에 날짜가 있으면 그 위에 새 빈 절. 날짜는 요청할 때만.
- [ ] 스포일러 0: `grep -nE '\bIFF\b|[Ss]py|SPY|스파이|スパイ|위장|偽装|[Dd]isguis' Assets/ACO_Addon/Credits/ACO_Updates_*.txt` → 0(`-i`를 쓰면 different · difficulty가 걸린다). 보스는 아크엔젤/ARCHANGEL.
- [ ] 플레이어가 느끼는 변화만, 로컬/글로벌 · 후방석 용어.
- [ ] 공개(사용자가 패치노트에 날짜를 붙이라고 할 때): 그 판에 든 기능의 `TEST_CHECKLIST.md` 항목 `[ ]`를 `[x]`로 바꾼다(오픈 베타 — 공개 = 확인된 것으로 본다).

### 7-3. 커밋 [정적] — 사용자가 요청할 때만
- [ ] 효과음 제외: `git diff --cached --name-only | grep -iE '\.(ogg|wav|mp3)(\.meta)?$'` → 0(AWACS/적 음성은 따로 판단).
- [ ] 동적 글꼴 에셋(`Fonts/ACO_Pretendard SDF.asset` · `ACO_PretendardJP SDF.asset`)이 수정 상태면 측정 · 에디터 사용으로 글자가 쌓인 것 — `FindBroken()` 0 확인 뒤 되돌릴지 커밋할지 사용자와 정한다.
- [ ] 유료 · 파생 에셋 제외: `Assets/HHI` · `Assets/F-15S_MTD[8492X]` · `Assets/Pit-bool`(이미 git 밖), **gitignore에 없는** `Generated/ACO_SlcmBody_Kh35*` · `Models/Wingman/ACO_WingmanJet*` · Caliburn_L10/L12 wav · HHI 파생(`ACO_F35B_RailDeploy.anim` 등). — `git diff --cached --name-only | grep -E 'Kh35|WingmanJet|Caliburn_L1|FTex|Silhouettes|cockpit_.*_ACO|HHI|F-15S'` → 0.
- [ ] `.prefab`과 `.prefab.meta`(판 번호), TSV, `Udon/*.asset`을 함께. 경로를 하나씩 지정해 스테이징, 보고에 뺀 파일 목록.

---

## 8. [사용자] 실제 VRChat에서 사람이 볼 것

- 두 클라이언트 이상(늦게 들어오는 사람 1명 포함): 방장이 아닌 화면의 장착 외형 · 발사 위치 · 궤적 · 피해 · 격파 · 마커 · 배너 · BGM 단계 · 대사 상태가 같은지, 지난 대사를 다시 듣지 않는지(6-246~6-249, 6-383/6-384).
- 방장이 도중에 나가도 페이즈 · 보스 체력이 튀지 않고 목표가 둘이 되지 않는지.
- 업로드 빌드의 **새 인스턴스**에서만 생기는 문제: 메시 채널 strip(도장 · 새 메시), 일본어 이름 플레이어 입장 뒤 폰트 아틀라스, 네트워크 ID · 동기화 방식.
- 이상한 동기화는 먼저 "이전 버전" 인스턴스였는지 묻고 새 인스턴스에서 재현. "다른 사람 화면에서 빈 기체"는 아바타 좌석(GoGo Loco)부터 의심(월드 쪽 대비책은 다시 제안하지 않음).
- VR 레이저 · 데스크톱 클릭 모두, 목록 끌기 · 스크롤, 입력 칸 뒤 WASD, 작은 아바타(약 150cm)에서 손 · 레이저가 닿고 읽히는지, VRChat 카메라 사진에 HUD가 안 찍히는지.
- 월드를 나갔다 들어와 저장 유지(새 키 · 도장 비트), VRChat 언어 AUTO 따라가는지.
- 새 기체: 원격 화면의 형식 · 기어 · 문 · 레일 · 노즐 · 도장 · 표시가 조종사와 같은지, 기어 올린 채 재출격 · 격추 · 회수 뒤 모든 화면에서 기어 · 문 · 캐노피, 좌석 높이 · 비행 감각(롤 축 · 실속 · 선회), 구매 · 선호 기종 유지.
- 음성 연기 · 크기 · 무전 필터, BGM URL 재생, 엔진 소리 크기, 실전 밸런스 · 프레임 · 체감.

---

## 9. 알려진 빈틈 · 미해결 위험 (2026-12-03 조사)

체크리스트를 만들며 발견했지만 아직 고치지 않은 것. 고칠지는 따로 정한다.

| 분야 | 내용 |
|---|---|
| 네트워크 가드 | 저장을 바꾸는 public 무인자 void 메서드 중 가드 없는 것: `ACO_PlayerProgress.DebugUnlockAllPaints`, `ACO_MarkPicker.ClearCallsign/ClearHull/SubmitCallsign/SubmitHull/T00~T11/H0~H9/W0~W9/V0~V9/N0~N9/K0~K9`, `ACO_HudSettingButton.Click` · `ACO_HudSettings.ResetAll`, `ACO_PilotRecordRow.Click`, `ACO_TacName.ClearName/ClearHull/Submit/SubmitHull`. 반환값 있는 무인자 메서드(`ACO_PlayerProgress.DoPrestige` bool, `ACO_Shop.BuySelected` int, `ACO_Loadout.BuyPreview` int)도 가드가 없다 — 이들이 네트워크로 불리는지는 미확인. 바깥 버튼에만 가드가 있다. |
| 네트워크 | 인자 있는 `[NetworkCallable]` 약 60곳 중 `NetworkCalling.CallingPlayer` 검사는 DebugPanel 선물 · `ACO_GameFlow`(9곳) · `ACO_DFUNC_Missile`(3곳)에만 있다 — 나머지 오너 전용 이벤트가 위조 호출을 받아들이는지, 받는 쪽 빈도 제한이 있는지는 미확인. 유닛 `Explode`/`Respawn` 류도 네트워크로 불릴 수 있다(플레어만 감수하기로 결정됨). |
| UI | 조종사 기록판 `Row_i`(`ACO_HUDBuilder.PilotRecord`)에 ScrollRect 끌기 sink가 없다 — 칭호 장착 클릭이 취소될 수 있다. |
| UI | 플레이어 이름이 이스케이프 없이 TMP에 들어가는 곳: `ACO_SpectatorCam`, `ACO_TacticalMap`, `ACO_CicGogglesPanel`(richText 설정 미확인). |
| UI | 효과음 연결 · UI 레이어 목록이 하드코딩이라 새 클래스를 빠뜨려도 Setup Check가 못 잡는다. HUD 장전 막대 16칸 상한도 경고 없음. |
| 번역 | 첫 언어가 영어면 라벨을 다시 쓰지 않는다 — TSV 영어만 고치고 프리팹을 다시 만들지 않으면 영어 사용자는 옛 문장. 페이즈 배너(`GetName`/`GetDescription`)는 번역을 거치지 않는다(의도인지 미정). |
| 글꼴 | `ACO_Pretendard SDF.asset` · `ACO_PretendardJP SDF.asset`이 작업 트리에서 수정 상태(에디터에서 동적 글자 누적) — 커밋 전 `FindBroken()` 확인 후 되돌릴지 정한다. |
| 페이즈 | 모듈 26/30. 30을 넘으면 `IsModuleType`이 조용히 무시, 비트 31 초과는 int 오버플로 — Setup Check 경고 없음. Hierarchy 순서 = 종류 번호라 순서를 바꾸면 이전 버전 인스턴스와 뜻이 달라진다. |
| 페이즈 | 보스마다 Bake 함수를 손으로 쓰고 `FindObjectOfType` 하나만 잇는다 — Chatter/Flow 연결 누락 위험. 음성 `Fill`이 빈 칸만 채워 자막과 음성이 어긋나도 검사 없음. |
| 유닛 | (현행화함) 풀 유닛 활성 상태: 문서를 "켜든 끄든 된다"로 고침. 지금 NPC_8294 8기만 켜져 있다(Setup Check [고치기]가 SetActive(false)를 안 함) — 동작에는 문제없지만 일관성을 원하면 그 [고치기]도 꺼서 넣게 바꾼다. |
| 유닛 | 새 유닛 클래스는 하드코딩 타입 목록 약 10곳에서 조용히 빠지고, 이미 적용된 Tuning은 새 프리팹에 다시 돌지 않는다 — 둘 다 Setup Check 검사 없음. `ACO_EngineSounds` 평행 배열 길이 검사 없음. |
| 무장 | 구버전 섞인 인스턴스에서 NetEquip(byte) · NetLaunch(ushort target)는 배열 순서 의존이라 다른 무장 · 표적으로 읽힐 수 있다. FLAK · ADAM 근접 신관이 위장 8294SQ 곁에서 터질 수 있는지 미확인. Catalog 예제를 덮어써 재생성하면 6-263 이후 손본 값이 옛 프리셋으로 돌아간다. |
| 기체 | F-35B 재설치가 공용 값(`SharedParts` · `Anchors` · `HideOnExplode` · `BodyColliders`)을 통째로 다시 써서, 다음 형식을 더하면 그 형식 값이 깨질 것으로 보인다(코드상, 실행 확인 안 함). |
| 기체 | 후크 막기는 Stovl 프로필에서만, `PaintSupported`는 아무도 안 읽음, 서스펜션은 프로필로 안 바뀜 — STOVL이 아닌 새 형식에는 E 동작이 조용히 남는다. |
| 기체 | Bake `SolidColliders`가 꺼진 프로필 콜라이더까지 `BodyColliders`에 넣어 "Ignore collision failed"가 날 수 있고, 콜라이더를 껐다 켜면 무시가 풀린다. 리스폰 복구 · `ShowAfterExplode`는 형식을 모른다. 미러는 한 번만 짝짓는다. 2인승 새 형식은 검증한 적 없다(후방석 머리글 · 전방 카메라 · WSO 발사 지점이 F 기준). |
| 저장 | `aco_pref_aircraft` · `aco_call_pick`은 번호 저장 — "끝에만 붙이기" 규칙이 코드 주석에 없다. |
| 문서 | (현행화함 2026-12-03) `TITLE_LIST.md`에 8294SQ 칭호 추가, "다음 번호" 머리 줄 두 개를 6-392 · 7-470으로. |
| 커밋 | Kh35 구운 메시 · WingmanJet 메시/JSON이 .gitignore에 없어 매번 손으로 빼야 한다(`ACO_WingmanJet_Albedo.png`는 이미 추적 중이라 grep에 걸려도 정상). |
| ClientSim 한계 | 직렬화 왕복 · 144B 버그 · 실제 `InNetworkCall` 경로 · 늦게 들어오기 · 오너 이전 · 소유권 넘김은 재현 못 하거나 흉내만 가능 — 끝까지 [사용자] 확인이 필요하다. |
