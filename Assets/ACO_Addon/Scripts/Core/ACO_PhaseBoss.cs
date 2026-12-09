using UdonSharp;
using UnityEngine;

namespace ACO
{
    /// 상황별 대사 표를 쓰는 페이즈의 공통 부모(공중 요새, 랜스 포대, 함대전): 무전 참조와 대사 표 재생.
    /// 대사 표는 모듈마다 자기 배열(LineEvent·LineSpeaker·LineText·LineClip — 같은 순서, 한 줄 = 대사 하나)을 갖고 SayTable로 넘긴다.
    /// 같은 상황의 줄은 위에서 아래로 차례로 나온다 — 적 줄 뒤에 AWACS 줄을 두면 이어서 설명한다. 인스펙터는 ACO_PhaseFortressEditor가 한 줄씩 보여 준다.
    public abstract class ACO_PhaseBoss : ACO_PhaseModule
    {
        public const int SPEAKER_ENEMY = 0;
        public const int SPEAKER_AWACS = 1;
        public const int SPEAKER_ALLY = 2;
        public const int SPEAKER_CREW = 3;     // 적 선원(육상전함 — 적 채널)
        public const int SPEAKER_SYSTEM = 4;   // 적 자동 시스템 안내(육상전함 자동 사통 — 적 채널)
        public const int SPEAKER_ALLY_CREW = 5;   // 아군 승무원(아군 지휘관의 명령에 대답 — 아군 채널, 6-209)
        public const int SPEAKER_UNKNOWN = 6;     // 정체를 숨긴 적(이름 "???" · 적 색 · 적 채널 — 스칼렛1 실소, 6-407)

        [Header("대사 — 공통")]
        [Tooltip("Bake가 넣는다")]
        public ACO_Chatter Chatter;
        [Tooltip("적 지휘관 대사의 이름·색")]
        public string EnemyName = "FORTRESS COMMAND";
        public Color EnemyColor = new Color(1f, 0.35f, 0.3f, 1f);
        [Tooltip("아군 지휘관 대사의 이름·색(화자 2번 — 함대전 함대장)")]
        public string AllyName = "FLAGSHIP";
        public Color AllyColor = new Color(0.5f, 0.8f, 1f, 1f);
        [Tooltip("적 선원 대사의 이름·색(화자 3번)")]
        public string CrewName = "CREW";
        public Color CrewColor = new Color(1f, 0.62f, 0.35f, 1f);
        [Tooltip("적 자동 시스템 대사의 이름·색(화자 4번)")]
        public string SystemName = "SYSTEM";
        public Color SystemColor = new Color(0.7f, 0.85f, 0.9f, 1f);
        [Tooltip("아군 승무원 대사의 이름·색(화자 5번 — 아군 지휘관의 명령에 \"Aye aye\"로 대답)")]
        public string AllyCrewName = "CREW";
        public Color AllyCrewColor = new Color(0.6f, 0.88f, 1f, 1f);
        [Tooltip("음성이 이 시간(초)보다 오래 밀리면 버린다")]
        public float VoiceQueueDelay = 8f;

        public override bool IsBossPhase() { return true; }

        /// 이 상황의 줄을 모두 말하는 데 걸리는 시간(초) — 다음 일을 대사가 끝난 뒤로 미룰 때 쓴다.
        protected float TableTime(int situation, int[] events, string[] texts, AudioClip[] clips)
        {
            if (Chatter == null || events == null || texts == null) { return 0f; }
            float total = 0f;
            int n = Mathf.Min(events.Length, texts.Length);
            for (int i = 0; i < n; i++)
            {
                if (events[i] != situation) { continue; }
                AudioClip clip = clips != null && i < clips.Length ? clips[i] : null;
                if (string.IsNullOrEmpty(texts[i]) && clip == null) { continue; }
                total += Chatter.GetLineTime(texts[i], clip);
            }
            return total;
        }

        // SayTableAs 우선순위(2026-12-02 — 8294SQ 표를 다른 보스와 같은 형식으로 옮기며)
        public const int SAY_VOICE = 0;   // 보통(페이즈 · 보스 대사 — VoiceQueueDelay)
        public const int SAY_LOW = 1;     // 잡담 급(페이즈 대사 뒤, keep초보다 밀리면 버림)
        public const int SAY_ACE = 2;     // 에이스 잡담(잡담 급 + 최대 AceLineKeep초)

        /// 표에서 이 상황의 줄을 위에서 아래로 차례로 넣는다. 글자·음성이 모두 빈 줄은 건너뛴다. {left} = left.
        protected void SayTable(int situation, string left, int[] events, int[] speakers, string[] texts, AudioClip[] clips)
        {
            SayTableAs(situation, left, events, speakers, texts, clips, SAY_VOICE, VoiceQueueDelay);
        }

        /// SayTable과 같고 우선순위(SAY_*)와 밀려도 되는 시간(keep초)을 고른다.
        protected void SayTableAs(int situation, string left, int[] events, int[] speakers, string[] texts, AudioClip[] clips, int mode, float keep)
        {
            if (Chatter == null || events == null || texts == null) { return; }
            int n = Mathf.Min(events.Length, texts.Length);
            for (int i = 0; i < n; i++)
            {
                if (events[i] != situation) { continue; }
                AudioClip clip = clips != null && i < clips.Length ? clips[i] : null;
                string text = texts[i];
                if (string.IsNullOrEmpty(text) && clip == null) { continue; }
                if (!string.IsNullOrEmpty(text) && text.Contains("{left}")) { text = Chatter.Tr(text).Replace("{left}", left); }   // 숫자가 들어가는 줄은 넣기 전에 번역(6-175)
                int speaker = speakers != null && i < speakers.Length ? speakers[i] : SPEAKER_AWACS;
                if (speaker == SPEAKER_ENEMY) { SayAs(mode, EnemyName, EnemyColor, text, clip, keep, ACO_Chatter.CH_ENEMY); }
                else if (speaker == SPEAKER_ALLY) { SayAs(mode, AllyName, AllyColor, text, clip, keep, ACO_Chatter.CH_ALLY); }
                else if (speaker == SPEAKER_CREW) { SayAs(mode, CrewName, CrewColor, text, clip, keep, ACO_Chatter.CH_ENEMY); }
                else if (speaker == SPEAKER_SYSTEM) { SayAs(mode, SystemName, SystemColor, text, clip, keep, ACO_Chatter.CH_ENEMY); }
                else if (speaker == SPEAKER_ALLY_CREW) { SayAs(mode, AllyCrewName, AllyCrewColor, text, clip, keep, ACO_Chatter.CH_ALLY); }
                else if (speaker == SPEAKER_UNKNOWN) { SayAs(mode, "???", EnemyColor, text, clip, keep, ACO_Chatter.CH_ENEMY); }
                else if (mode == SAY_VOICE) { Chatter.SayControl(text, clip, keep); }
                else { Chatter.SayControlLow(text, clip, keep); }
            }
        }

        private void SayAs(int mode, string who, Color color, string text, AudioClip clip, float keep, int channel)
        {
            if (mode == SAY_LOW) { Chatter.SayLow(who, color, text, clip, keep, channel); }
            else if (mode == SAY_ACE) { Chatter.SayAce(who, color, text, clip, keep, channel); }
            else { Chatter.SayVoice(who, color, text, clip, keep, channel); }
        }
    }
}
