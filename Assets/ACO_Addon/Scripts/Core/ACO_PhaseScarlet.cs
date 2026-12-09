using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace ACO
{
    /// 붉은 폭풍 에이스 스칼렛1 페이즈(모듈, 5번째 페이즈 전용 공중 보스) — 설계 6-407.
    /// 등장 연출(2단계): 페이즈가 시작하면 ???의 실소(LaughLineAt) → AWACS 고에너지 경고(WarnLineAt) 뒤 하늘 곳곳에 운석 같은 미사일 MeteorCount발이 떨어져 핵폭발급으로 터지고(피해 없음 — ACO_ScarletIntro가 모든 화면에서 그린다),
    /// 마지막 착탄 WhiteDelay초 뒤 화면이 하얗게 된다(WhiteIn · WhiteHold · WhiteOut). 가장 하얄 때(GetPeakMs):
    ///  - 오너: 생성기가 배치된 병력을 모두 거두고 같은 호출에서 스칼렛1 + 호위 에이스 EscortAces기(목표 아님)를 놓는다(RequestClearFieldDeploy — 플레이어가 부른 지원 · 항모는 남는다).
    ///    자리: 떠 있는 플레이어 기체 중 작전 지역 중심에 가장 가까운 것에서 수평 SpawnDistanceMin~Max(14~16km — NPC 경계 안 방위로), 그 기체 높이(없으면 작전 지역 중심 · 높이 무작위).
    ///    표적이 없으면 스칼렛1 · 호위가 2초마다 가장 가까운 떠 있는 플레이어 기체로 곧장 온다(사용자 2026-12-04).
    ///  - 모든 화면: 날씨가 바로 붉은 폭풍(붉은 구름 · 번개 · 안개 · 땅의 붉은 균열) — ACO_ScarletIntro → ACO_Weather.SetRedStorm. 페이즈가 끝나도 남고, 미션이 끝나 지형을 다시 만들면 10초에 걸쳐 새 날씨로 되돌린다.
    ///  - 성공: 격추. 이 페이즈만의 실패 조건은 없다(미션 제한 시간만).
    ///  - 저격 레일건 · 궤적 · VLS · 마지막 발악 · 무전은 기체 쪽(ACO_ScarletAce)이 맡는다.
    ///
    /// 자체 동기화(Manual): 페이즈 도장, 연출 시작 시각, 연출 씨앗, 정리 · 배치 시각(0 = 아직). 판정은 관리자 오너만.
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class ACO_PhaseScarlet : ACO_PhaseBoss
    {
        /// 보스 칭호 · 기록 ID(6-341).
        public override string GetAchievementId() { return "scarlet"; }

        [Header("배치")]
        [Tooltip("스칼렛1이 나타나는 수평 거리(m) — 기준 플레이어 기체에서(없으면 작전 지역 중심). 탐지 8km 밖 — 레이더에 먼저 보이고, 표적이 없으면 2초마다 가장 가까운 떠 있는 플레이어 기체로 곧장 온다(호위 에이스도 — ACO_NPCFighterAI.SetHunt)")]
        public float SpawnDistanceMin = 14000f;
        public float SpawnDistanceMax = 16000f;
        [Tooltip("함께 나오는 호위 에이스(일반 전투기 · 에이스 등급, 편대 — 목표 아님)")]
        public int EscortAces = 3;
        [Tooltip("기준 플레이어 기체: 이보다 높이 떠 있는 기체 중 작전 지역 중심에 가장 가까운 것(갑판 · 보관 자리 제외)")]
        public float AnchorMinAltitude = 150f;
        [Tooltip("나오는 높이 = 기준 기체 높이를 이 범위로 자른다(m)")]
        public float SpawnAltitudeMin = 1500f;
        public float SpawnAltitudeMax = 10000f;

        [Header("등장 연출 — 운석 미사일")]
        [Tooltip("떨어지는 미사일 수")]
        public int MeteorCount = 12;
        [Tooltip("페이즈 시작에서 첫 착탄까지(초)")]
        public float MeteorFirstImpact = 9.5f;
        [Tooltip("착탄 간격(초)")]
        public float MeteorGap = 0.35f;
        [Tooltip("하늘에서 내려오는 시간(초) — 착탄 이만큼 전부터 보인다")]
        public float MeteorFallTime = 2.5f;
        [Tooltip("착탄 자리: 내 위치에서 이 거리(m) 사이")]
        public float MeteorRadiusMin = 3000f;
        public float MeteorRadiusMax = 11000f;

        [Header("등장 연출 — 화이트아웃")]
        [Tooltip("마지막 착탄에서 화면이 하얘지기 시작할 때까지(초)")]
        public float WhiteDelay = 0.5f;
        [Tooltip("하얘지는 시간 · 가장 하얀 채 머무는 시간 · 걷히는 시간(초)")]
        public float WhiteIn = 0.3f;
        public float WhiteHold = 1f;
        public float WhiteOut = 2f;
        [Tooltip("가장 하얀 순간에서 이만큼(초) 뒤 AWACS 재부팅(LineText의 SIT_REVEAL 줄) → 이어서 스칼렛1 등장 대사(ACO_ScarletAce.LineSpawn)")]
        public float RevealLineDelay = 2.5f;
        [Tooltip("페이즈 시작에서 ???의 실소(SIT_LAUGH)까지(초)")]
        public float LaughLineAt = 0.3f;
        [Tooltip("페이즈 시작에서 AWACS 고에너지 경고(SIT_WARN)까지(초) — 첫 빛줄기는 MeteorFirstImpact − MeteorFallTime")]
        public float WarnLineAt = 2f;
        [Tooltip("AWACS 재부팅 줄(가장 하얀 순간 + RevealLineDelay)에서 정체 공개까지(초) — 재부팅 + 스칼렛1 등장 대사 길이 + 무전 틈 3.5(에디터 적용이 클립 길이로 채운다). " +
            "공개 전엔 이름 · 목표가 ??? · BGM 무음, 공개 때 빨간 배너 · 보스 곡")]
        public float RevealAfterLine = 13f;

        [Header("시간 대사 (ACO_ScarletAce.LineTimed · LineTimedLast — 모든 화면이 서버 시각으로)")]
        [Tooltip("가장 하얀 순간에서 첫 시간 대사까지(초)")]
        public float TimedLineFirst = 45f;
        [Tooltip("시간 대사 간격(초)")]
        public float TimedLineGap = 25f;
        [Tooltip("마지막 발악에서 발악 뒤 목록(LineTimedLast) 첫 줄까지(초)")]
        public float TimedLineAfterLastStand = 20f;
        [Tooltip("격추(성공) 뒤 다음 페이즈를 PhaseTransitionDelay보다 이만큼(초) 더 늦춘다 — 스칼렛1 격추 대사(약 7초) + AWACS 클리어 대사(약 10초)가 끝나고 몇 초 여유(사용자 2026-12-04)")]
        public float ClearHold = 12f;

        [Header("연출")]
        [Tooltip("운석 · 대폭발 · 화이트아웃(이 모듈의 자식 — 빌더가 만든다)")]
        public ACO_ScarletIntro Intro;

        public const int SIT_REVEAL = 0;   // 가장 하얀 순간 뒤 — AWACS 재부팅(그다음 스칼렛1 등장 대사)
        public const int SIT_LAUGH = 1;    // 페이즈 시작 — ???의 실소
        public const int SIT_WARN = 2;     // 운석 전 — AWACS 고에너지 경고

        [Header("상황별 대사 표 (같은 순서의 배열 — 한 줄 = 대사 하나)")]
        // 시작 대사(StartText)는 비운다 — 실소 · 경고는 연출(ScarletIntro)이 시각에 맞춰 이 표에서 부른다. 스칼렛1 대사는 에이스 스크립트(ACO_ScarletAce)에 있다.
        public int[] LineEvent = new int[] { SIT_LAUGH, SIT_WARN, SIT_REVEAL };
        public int[] LineSpeaker = new int[] { SPEAKER_UNKNOWN, SPEAKER_AWACS, SPEAKER_AWACS };
        public string[] LineText = new string[] {
            "...",
            "High-energy signature, coming from above! Brace! Brace!",
            "Agh... what?! Every— dead! Radar, data— all of it! Reboot— come on, come... rebooting now!" };
        public AudioClip[] LineClip = new AudioClip[3];

        [UdonSynced] private int _stamp;
        [UdonSynced] private int _startMs;     // 연출 시작(= 페이즈 시작)
        [UdonSynced] private int _seed;        // 운석 자리 · 방향
        [UdonSynced] private int _clearMs;     // 정리 · 배치를 요청한 시각(0 = 아직)
        [UdonSynced] private int _redTerrain;  // 이 페이즈가 일어난 지형 시드 — 붉은 폭풍은 지형을 다시 만들 때까지 남으므로, 페이즈가 끝난 뒤 들어온 화면도 이걸로 켠다(2026-12-06)

        /// 작전 지역 중심 — 관리자의 동기화 값(오너가 바뀌어도 같다. 예전엔 Begin에서 받은 값을 오너만 들고 있어 새 오너는 원점 기준으로 배치했다 — 리뷰 2026-12-04).
        private Vector3 Focus() { return Manager != null ? Manager.GetPhaseFocus() : Vector3.zero; }

        [Tooltip("기준 기체: 이 거리(m) 안에 플레이어가 있는 표적만(윙맨 · 지원기 제외 — 같은 아군 레이어다)")]
        public float AnchorPlayerRadius = 40f;
        private VRCPlayerApi[] _players = new VRCPlayerApi[100];

        public ACO_ScarletAce GetAce() { return Ace(); }

        private ACO_ScarletAce Ace() { return Generator != null ? (ACO_ScarletAce)Generator.GetAce(ACO_AceBase.KIND_SCARLET) : null; }

        // ───────────── 오너 ─────────────

        public override bool IsFeasible(int phaseIndex, Vector3 focus)
        {
            return Generator != null && Generator.CanDeployAce(ACO_AceBase.KIND_SCARLET);
        }

        /// 연출 동안엔 일반 웨이브를 부르지 않는다(어차피 가장 하얄 때 모두 거둔다).
        public override bool WaveOnStart() { return false; }
        public override float ClearHoldTime() { return ClearHold; }

        /// 교착 증원도 없다 — 스칼렛1 · 호위 에이스와만 싸운다(사용자 2026-12-04).
        public override bool StallWaves() { return false; }

        /// 시작 대사 없음 — 실소 · 경고는 연출이 시각에 맞춰 부른다(기본 "New objective"가 끼어들면 경고가 운석 뒤로 밀린다).
        public override bool NoDefaultStartLine() { return true; }

        public override void Begin(int phaseIndex, int tag, Vector3 focus, int now)
        {
            Manager.SetModuleProgress(0, 100, false);
            Manager.SetModuleSite(-1);
            StartAt(now, 0);
        }

        private void StartAt(int startMs, int clearMs)
        {
            _stamp = CurrentStamp();
            _startMs = startMs;
            _seed = Random.Range(1, 1000000);
            _clearMs = clearMs;
            _redTerrain = Generator != null && Generator.HexTerrain != null ? Generator.HexTerrain.GetSeed() : 0;
            SyncNow();
        }

        public override int Tick(int now)
        {
            int tag = Manager.GetModuleTag();
            Manager.CountTaggedObjectives(tag);
            int total = Manager.GetTaggedTotal();
            if (_stamp != CurrentStamp())
            {
                // 이번 페이즈 값을 못 받은 새 오너: 페이즈 시작 시각으로 다시 잡는다. 스칼렛1이 이미 놓였으면 정리 · 배치는 끝난 것으로 본다
                StartAt(Manager.GetPhaseStartMs(), total > 0 ? now : 0);
            }
            if (_clearMs == 0)
            {
                if (now - GetPeakMs() < 0) { return RESULT_RUNNING; }
                // 가장 하얄 때: 병력을 모두 거두고 스칼렛1 + 호위 에이스를 놓는다(생성기 오너 — 같은 호출이라 순서가 보장된다).
                // 기준은 지금 떠 있는 플레이어 기체(그 높이로) — 없으면 작전 지역 중심 · 높이 무작위
                Vector3 anchor;
                bool found = AnchorAircraft(out anchor);
                Vector3 at = found ? new Vector3(anchor.x, Mathf.Clamp(anchor.y, SpawnAltitudeMin, SpawnAltitudeMax), anchor.z) : Focus();
                Generator.RequestClearFieldDeploy(ACO_MissionGenerator.OBJ_SCARLET, tag, at, SpawnDistanceMin, SpawnDistanceMax, EscortAces, found);
                _clearMs = now;
                SyncNow();
                Debug.Log("[ACO] 스칼렛1: 붉은 폭풍 — 병력 소멸 · 스칼렛1 + 호위 에이스 " + EscortAces + " 배치 요청(기준 " + (found ? "플레이어 기체 " + at : "작전 지역 중심") + ")");
                return RESULT_RUNNING;
            }
            if (total == 0)
            {
                if (now - _clearMs >= Mathf.RoundToInt(Manager.GetDeployTimeout() * 1000f)) { return RESULT_REPLACE; }
                return RESULT_RUNNING;
            }
            if (Manager.GetTaggedDone() >= total) { return RESULT_CLEAR; }
            Manager.SetModuleProgress(Mathf.RoundToInt((1f - HealthRatio()) * 100f), 100, false);
            return RESULT_RUNNING;
        }

        /// 기준 플레이어 기체: 스칼렛1이 노리는 아군 표적 중 플레이어가 타고 있고(AnchorPlayerRadius 안에 플레이어) AnchorMinAltitude보다 높이 떠 있으며 작전 지역 중심에 수평으로 가장 가까운 것.
        private bool AnchorAircraft(out Vector3 pos)
        {
            Vector3 focus = Focus();
            pos = focus;
            ACO_ScarletAce ace = Ace();
            if (ace == null || ace.AI == null || ace.AI.EntityControl == null) { return false; }
            GameObject[] t = ace.AI.EntityControl.AAMTargets;
            if (t == null) { return false; }
            int mask = ace.AI.TargetLayers.value;
            int pc = VRCPlayerApi.GetPlayerCount();
            if (_players == null || _players.Length < pc) { _players = new VRCPlayerApi[pc + 8]; }
            VRCPlayerApi.GetPlayers(_players);
            float pr2 = AnchorPlayerRadius * AnchorPlayerRadius;
            float best = float.MaxValue;
            bool found = false;
            for (int i = 0; i < t.Length; i++)
            {
                GameObject g = t[i];
                if (g == null || !g.activeInHierarchy || ((1 << g.layer) & mask) == 0) { continue; }
                Vector3 p = g.transform.position;
                if (p.y < AnchorMinAltitude) { continue; }   // 갑판 · 격납고 · 보관 자리(-5000m)
                if (!PlayerNear(p, pc, pr2)) { continue; }   // 윙맨 · 지원기(플레이어가 안 탔다)
                float dx = p.x - focus.x;
                float dz = p.z - focus.z;
                float d = dx * dx + dz * dz;
                if (d < best) { best = d; pos = p; found = true; }
            }
            return found;
        }

        private bool PlayerNear(Vector3 p, int count, float r2)
        {
            for (int j = 0; j < count && j < _players.Length; j++)
            {
                VRCPlayerApi pl = _players[j];
                if (Utilities.IsValid(pl) && (pl.GetPosition() - p).sqrMagnitude <= r2) { return true; }
            }
            return false;
        }

        private float HealthRatio()
        {
            ACO_ScarletAce ace = Ace();
            if (ace == null || ace.TargetHealth == null || ace.TargetHealth.FullHealth <= 0f) { return 1f; }
            return Mathf.Clamp01(ace.TargetHealth.Health / ace.TargetHealth.FullHealth);
        }

        // ───────────── 모든 클라이언트 ─────────────

        /// 이번 페이즈 값을 받았고 이 모듈이 지금 진행 중인가(끝나면 붉은 폭풍이 걷힌다).
        public bool IsLive() { return Manager != null && _stamp != 0 && _stamp == CurrentStamp() && Manager.GetActiveModule() == this; }
        public int GetStartMs() { return _startMs; }
        public int GetSeed() { return _seed; }

        /// 붉은 폭풍이 이 지형에 남아 있어야 하는가(페이즈 진행과 상관없이 — 모든 화면): 이 지형(terrainSeed)에서 스칼렛1 페이즈가 가장 하얀 순간을 지났다(_clearMs).
        /// 페이즈가 끝난 뒤 들어온 화면도 붉은 폭풍을 본다. 지형을 다시 만들면(시드가 바뀜) 거짓 — ACO_Weather가 걷는다.
        public bool RedStormHolds(int terrainSeed)
        {
            return _redTerrain != 0 && terrainSeed == _redTerrain && _clearMs != 0;
        }

        /// k번째 운석이 떨어지는 시각.
        public int GetImpactMs(int k) { return _startMs + Mathf.RoundToInt((MeteorFirstImpact + MeteorGap * k) * 1000f); }

        /// 화면이 하얘지기 시작하는 시각.
        public int GetWhiteStartMs() { return GetImpactMs(Mathf.Max(MeteorCount - 1, 0)) + Mathf.RoundToInt(WhiteDelay * 1000f); }

        /// 가장 하얀 순간(병력 소멸 · 붉은 폭풍 · 스칼렛1 배치).
        public int GetPeakMs() { return GetWhiteStartMs() + Mathf.RoundToInt(WhiteIn * 1000f); }

        /// 화면 하얀 정도(0~1) — now(서버 ms) 기준.
        public float GetWhiteAlpha(int now)
        {
            float t = (now - GetWhiteStartMs()) * 0.001f;
            if (t <= 0f) { return 0f; }
            if (t < WhiteIn) { return t / Mathf.Max(WhiteIn, 0.01f); }
            t -= WhiteIn;
            if (t < WhiteHold) { return 1f; }
            t -= WhiteHold;
            if (t < WhiteOut) { return 1f - t / Mathf.Max(WhiteOut, 0.01f); }
            return 0f;
        }

        /// 가장 하얀 순간 뒤 AWACS 재부팅 → 스칼렛1 등장 대사(연출이 한 번 부른다 — 같은 줄에 차례로).
        public void _SayReveal()
        {
            SayTable(SIT_REVEAL, "", LineEvent, LineSpeaker, LineText, LineClip);
            ACO_ScarletAce ace = Ace();
            if (ace != null) { ace._SaySpawnLine(); }
        }

        /// 연출 대사(SIT_LAUGH · SIT_WARN — 연출이 시각에 맞춰 한 번씩 부른다).
        public void SayIntro(int situation) { SayTable(situation, "", LineEvent, LineSpeaker, LineText, LineClip); }

        private string AceName()
        {
            ACO_ScarletAce ace = Ace();
            return ace != null ? ace.AceName : "SCARLET 1";
        }

        /// 정체 공개(모든 클라이언트 — 동기화된 페이즈 시작 시각 기준): 등장 대사가 끝날 즈음. 이 페이즈가 진행 중이 아니면 늘 공개.
        public bool IsRevealed()
        {
            if (Manager == null || Manager.GetActiveModule() != this) { return true; }
            float at = MeteorFirstImpact + MeteorGap * Mathf.Max(MeteorCount - 1, 0) + WhiteDelay + WhiteIn + RevealLineDelay + RevealAfterLine;
            return Networking.GetServerTimeInMilliseconds() - Manager.GetPhaseStartMs() >= Mathf.RoundToInt(at * 1000f);
        }

        /// 보스 곡은 화이트아웃이 걷히기 시작할 때(가장 하얀 순간 + WhiteHold — 붉은 하늘이 드러나는 순간)부터, 그 전엔 무음(사용자 2026-12-04 — 배너 · 이름 공개는 등장 대사 뒤 그대로).
        public override bool IsBgmMuted()
        {
            if (Manager == null || Manager.GetActiveModule() != this) { return false; }
            float at = MeteorFirstImpact + MeteorGap * Mathf.Max(MeteorCount - 1, 0) + WhiteDelay + WhiteIn + WhiteHold;
            return Networking.GetServerTimeInMilliseconds() - Manager.GetPhaseStartMs() < Mathf.RoundToInt(at * 1000f);
        }

        /// 공개 때 HUD가 빨간 배너로 다시 띄운다(6-382 8294SQ와 같은 길).
        public override int GetBannerRevision() { return IsRevealed() ? 1 : 0; }

        public override string GetName()
        {
            if (!IsRevealed()) { return "???"; }
            return PhaseName.Length > 0 && PhaseName != "MODULE" ? PhaseName.Replace("{ACE}", AceName()) : "ACE - " + AceName();
        }

        public override string GetDescription()
        {
            if (!IsRevealed()) { return "???"; }
            return (Description.Length > 0 ? Description : "SHOOT DOWN {ACE}").Replace("{ACE}", AceName());
        }

        /// "SCARLET 1 72%"(공개 전엔 "-").
        public override string GetProgressText()
        {
            if (!IsRevealed()) { return "-"; }
            if (!IsLive() || _clearMs == 0) { return ""; }
            return AceName() + " " + Mathf.RoundToInt(HealthRatio() * 100f) + "%";
        }
    }
}
