# 지난 설계 — 다른 절로 합쳐지거나 바뀐 내용(기록용)

> 설계 문서의 한 분야. 목차·작성 규칙은 `Docs/DESIGN.md`. 절 번호는 예전 DESIGN.md 그대로(코드 주석의 "DESIGN.md 6-xx"가 가리키는 번호).

분류: 지난 설계

## 지난 설계

### 6-13. 페이즈 음성 → 무전 채터(6-19)로 합쳐짐 (`ACO_MissionVoice` 삭제 — 씬에 남은 컴포넌트는 셋업 검사 "프로그램이 빠진 UdonBehaviour" [고치기]로 지운다)

- 로컬 전용(동기화 없음): 관리자의 동기화 상태(페이즈 번호/클리어 수/유형/실패 여부/미션 상태)를 `PollInterval`(0.25초)마다 읽어 바뀐 순간에 튼다. 처음 본 상태(늦게 들어온 클라이언트)는 기준만 잡는다.
- 클립: 유형별 `StartClips`/`SuccessClips`/`FailClips`(칸 순서 = 1 타격, 2 SEAD, 3 점수 할당, 4 시한 표적, 5 제공권, 6 보스, 7 공중 호위, 8 지상 호위), 비면 공통 `DefaultStart/Success/Fail`, 미션 결과 `MissionComplete/MissionFailed`(선택).
- 언제: 페이즈 시작(배치 실패로 유형이 바뀌면 새 유형의 시작만), 페이즈 끝 — 실패(`GetLastPhaseFailed`, 호위 대상 격추/콘보이 전멸/시한 표적 도주)면 실패, 아니면 성공(시작 때 본 유형 기준). 마지막 페이즈 성공 뒤 `MissionComplete`, 제한 시간 실패면 `MissionFailed`.
- 무전 효과(선택): `PttStart`(PTT 누름 소리)를 먼저 틀고 `PttLead`(음수 = 그 소리 길이) 뒤에 음성, 음성이 끝나면 `PttEnd`(PTT 놓음 소리). 크기 `PttVolume`(음성 Volume에 곱함).
- 겹치면 줄을 세워 앞 음성이 끝나고 `Gap`(0.3초) 뒤 차례로, `MaxQueueDelay`(10초)보다 밀린 음성은 버린다. AudioSource는 2D(무전처럼 어디서나 같은 크기) — 메뉴가 만든다, Bake가 관리자/AudioSource를 연결.
