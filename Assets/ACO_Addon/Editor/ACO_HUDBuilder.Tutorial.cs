using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UdonSharpEditor;
using TMPro;
using ACO;

/// 튜토리얼(6-160, 브리핑 판으로 옮김 — 6-164): 브리핑 판 머리줄의 튜토리얼 버튼 + 그 위 홀로그램 화살표 + 판을 덮는 7페이지 팝업(6-200 — 기체 꾸미기 · 자유 비행 추가)(ACO_Tutorial 프리팹)과 함내 사진 촬영.
/// 글자는 아래 표(TutorialTexts) 한 곳에 키별로 모은다 — 글자 오브젝트 이름 = 키. 언어를 바꿀 때는 이 표만 바꾼다.
/// 한글 폰트(TutorialFontPath)가 없으면 기본 폰트로 만들고 경고한다(한글이 네모로 나온다).
public static partial class ACO_HUDBuilder
{
    public const string TutorialPrefabName = "ACO_Tutorial";
    public const string TutorialFontPath = "Assets/ACO_Addon/Fonts/ACO_Pretendard SDF.asset";
    public const string TutorialPhotoDir = "Assets/ACO_Addon/Textures/Tutorial";
    public static readonly string[] TutorialMapPhotos = { "briefing", "cic", "corridor", "berth", "hangar", "deck" };

    private const float TutW = 1600f;
    private const float TutH = 1000f;
    // 팝업 = 브리핑 판(작전 콘솔 캔버스 2400 x 1500, 배율 0.001225 = 2.94 x 1.84m)과 같은 크기 — 비율이 같아(16:10) 판을 꼭 맞게 덮는다.
    // 콘솔 판 크기를 바꾸면 이 값과 버튼 자리(TutButtonPos · TutButtonSize)를 함께 고친다.
    private const float TutScale = 2.94f / 1600f;
    private const float TutPopupGap = 0.04f;        // 판 앞으로 띄우는 거리(m)
    private const float BoardUnit = 0.001225f;      // 콘솔 캔버스 한 단위(m)
    private static readonly Vector2 TutButtonPos = new Vector2(840f, 600f);    // 콘솔 캔버스 좌표(가운데 원점, 오른쪽 · 위 +) — 머리줄 오른쪽 빈칸
    private static readonly Vector2 TutButtonSize = new Vector2(520f, 130f);
    private static readonly Color TutBright = new Color(0.37f, 0.88f, 0.56f, 1f);
    private static readonly Color TutBody = new Color(0.78f, 0.94f, 0.83f, 1f);
    private static readonly Color TutDim = new Color(0.5f, 0.75f, 0.58f, 1f);
    private static readonly Color TutCard = new Color(0.05f, 0.12f, 0.08f, 1f);
    private static readonly Color TutLine = new Color(0.12f, 0.27f, 0.18f, 1f);

    // 키 → 글자: 한국어 · 영어 · 일본어(6-165). 글자 오브젝트 이름 = 키 — 생성기가 오브젝트와 세 언어 문장을 스크립트에 넣고 실행 중 바꿔 끼운다.
    // 언어를 늘리면 칸을 하나 더하고 ACO_TutorialPopup의 언어 번호 · 버튼을 함께 늘린다.
    private static readonly string[,] TutorialTexts =
    {
        { "tut.button", "?  튜토리얼", "?  TUTORIAL", "?  チュートリアル" },
        { "tut.p1.title", "1 / 10   개요", "1 / 10   Overview", "1 / 10   概要" },
        { "tut.p1.name", "AERIAL CAMPAIGN OPERATIONS", "AERIAL CAMPAIGN OPERATIONS", "AERIAL CAMPAIGN OPERATIONS" },
        { "tut.p1.tagline", "최대 4명이 함께하는 협동 공중전", "Co-op air combat for up to 4 pilots", "最大4人で挑む協力空戦" },
        { "tut.p1.c1.title", "매번 새로운 전장", "Fresh Battlefields", "毎回新しい戦場" },
        { "tut.p1.c1.body", "미션마다 섬 지형이 새로 만들어집니다. 군도, 협곡, 환초, 화산섬처럼 매번 다른 전장", "Island terrain is generated fresh for every mission: archipelagos, canyons, atolls, volcanic islands and more", "ミッションごとに島の地形が新しく生成されます。群島、峡谷、環礁、火山島など毎回違う戦場" },
        { "tut.p1.c2.title", "다양한 적과 작전", "Varied Missions", "多彩な敵と作戦" },
        { "tut.p1.c2.body", "제공권 장악, 호위, 상륙전, 함대전부터 공중 요새, 육상전함, 에이스 편대까지", "From air superiority, escorts, landings and fleet battles to flying fortresses, land battleships and ace squadrons", "制空権の確保、護衛、上陸戦、艦隊戦から空中要塞、陸上戦艦、エース編隊まで" },
        { "tut.p1.c3.title", "캠페인과 난이도", "Campaigns & Difficulty", "キャンペーンと難易度" },
        { "tut.p1.c3.body", "작전 콘솔에서 연속 임무 수를 고릅니다. 길게 이어갈수록 플레이 시간이 늘고 강한 적이 나올 확률이 높아집니다", "Choose how many missions to chain on the operations console. Longer campaigns take more time and bring stronger enemies more often", "作戦コンソールで連続ミッション数を選びます。長く続けるほどプレイ時間が延び、強敵の出現率が上がります" },
        { "tut.p1.c4.title", "크레딧과 성장", "Credits & Upgrades", "クレジットと強化" },
        { "tut.p1.c4.body", "보상으로 다양한 특수무장을 해금하고 기체와 무장을 강화합니다. 출격 중에 부를 수 있는 지원도 있습니다", "Spend rewards to unlock special weapons and upgrade your aircraft and weapons. You can also call in support mid-sortie", "報酬で様々な特殊兵装を解放し、機体と兵装を強化します。出撃中に呼べる支援もあります" },

        { "tut.p2.title", "2 / 10   출격 방법", "2 / 10   How to Sortie", "2 / 10   出撃の手順" },
        { "tut.p2.s1.label", "참가", "Join", "参加" },
        { "tut.p2.s1.text", "정면 브리핑 콘솔에서 빈 칸(JOIN)을 누르세요", "Tap an open slot (JOIN) on the briefing console in front", "正面のブリーフィングコンソールで空き枠(JOIN)を押します" },
        { "tut.p2.s2.label", "무장", "Arm", "兵装" },
        { "tut.p2.s2.text", "오른쪽 벽 로드아웃 패널에서 특수무장, 지원 호출, 강화를 고르세요", "Pick special weapons, support and upgrades on the LOADOUT panel (right wall)", "右壁のロードアウトパネルで特殊兵装、支援要請、強化を選びます" },
        { "tut.p2.s3.label", "준비", "Ready", "準備" },
        { "tut.p2.s3.text", "모두 READY를 누르면 10초 카운트다운이 시작됩니다", "When everyone presses READY, a 10-second countdown starts", "全員がREADYを押すと10秒のカウントダウンが始まります" },
        { "tut.p2.s4.label", "출격", "Launch", "出撃" },
        { "tut.p2.s4.text", "모든 조종사가 비행갑판에서 함께 출격합니다", "All pilots launch together from the flight deck", "全パイロットが飛行甲板から一緒に出撃します" },
        { "tut.p2.tip", "작전 콘솔 맨 위에 지금 할 일이 표시됩니다", "The top of the operations console shows what to do next", "作戦コンソールの一番上に今やることが表示されます" },
        { "tut.p2.tip2", "격추되면 로드아웃 패널의 LAUNCH로 다시 출격합니다", "If you are shot down, press LAUNCH on the LOADOUT panel to sortie again", "撃墜されたらロードアウトパネルのLAUNCHで再出撃します" },

        { "tut.p3.title", "3 / 10   조종 방법", "3 / 10   How to Fly", "3 / 10   操縦方法" },
        { "tut.p3.desktop", "데스크톱", "Desktop", "デスクトップ" },
        { "tut.p3.d1", "스로틀  <color=#F0FFF4><b>Shift / Ctrl</b></color>", "Throttle  <color=#F0FFF4><b>Shift / Ctrl</b></color>", "スロットル  <color=#F0FFF4><b>Shift / Ctrl</b></color>" },
        { "tut.p3.d2", "피치·롤  <color=#F0FFF4><b>W A S D</b></color>    요  <color=#F0FFF4><b>Q E</b></color>", "Pitch/Roll  <color=#F0FFF4><b>W A S D</b></color>    Yaw  <color=#F0FFF4><b>Q E</b></color>", "ピッチ・ロール  <color=#F0FFF4><b>W A S D</b></color>    ヨー  <color=#F0FFF4><b>Q E</b></color>" },
        { "tut.p3.d3", "<color=#F0FFF4><b>1</b></color> 기관포    <color=#F0FFF4><b>2</b></color> 미사일", "<color=#F0FFF4><b>1</b></color> Gun    <color=#F0FFF4><b>2</b></color> Missiles", "<color=#F0FFF4><b>1</b></color> 機関砲    <color=#F0FFF4><b>2</b></color> ミサイル" },
        { "tut.p3.d4", "<color=#F0FFF4><b>3</b></color> 특수무장    <color=#F0FFF4><b>4</b></color> 지원 호출", "<color=#F0FFF4><b>3</b></color> Special    <color=#F0FFF4><b>4</b></color> Support", "<color=#F0FFF4><b>3</b></color> 特殊兵装    <color=#F0FFF4><b>4</b></color> 支援要請" },
        { "tut.p3.d5", "발사  <color=#F0FFF4><b>Space</b></color>    플레어  <color=#F0FFF4><b>X</b></color>", "Fire  <color=#F0FFF4><b>Space</b></color>    Flares  <color=#F0FFF4><b>X</b></color>", "発射  <color=#F0FFF4><b>Space</b></color>    フレア  <color=#F0FFF4><b>X</b></color>" },
        { "tut.p3.d6", "내리기  <color=#F0FFF4><b>Enter</b></color> 두 번", "Exit  <color=#F0FFF4><b>Enter</b></color> twice", "降機  <color=#F0FFF4><b>Enter</b></color> を2回" },
        { "tut.p3.d7", "애프터버너 켜기·끄기  <color=#F0FFF4><b>T</b></color>", "Afterburner on/off  <color=#F0FFF4><b>T</b></color>", "アフターバーナー オン/オフ  <color=#F0FFF4><b>T</b></color>" },
        { "tut.p3.d8", "기어  <color=#F0FFF4><b>G</b></color>    플랩  <color=#F0FFF4><b>F</b></color>", "Gear  <color=#F0FFF4><b>G</b></color>    Flaps  <color=#F0FFF4><b>F</b></color>", "ギア  <color=#F0FFF4><b>G</b></color>    フラップ  <color=#F0FFF4><b>F</b></color>" },
        { "tut.p3.d9", "브레이크  <color=#F0FFF4><b>B</b></color> (누르는 동안)", "Brake  <color=#F0FFF4><b>B</b></color> (hold)", "ブレーキ  <color=#F0FFF4><b>B</b></color>(押している間)" },
        { "tut.p3.vr", "VR", "VR", "VR" },
        { "tut.p3.v1", "왼손 그립 = 스로틀 (손을 앞뒤로)", "Left grip = throttle (move hand fore/aft)", "左グリップ = スロットル(手を前後に)" },
        { "tut.p3.v2", "오른손 그립 = 조종간 (손을 기울이기)", "Right grip = stick (tilt your hand)", "右グリップ = 操縦桿(手を傾ける)" },
        { "tut.p3.v3", "오른쪽 다이얼: 기관포, 미사일, 특수무장, 지원", "Right dial: gun, missiles, special, support", "右ダイヤル：機関砲、ミサイル、特殊兵装、支援" },
        { "tut.p3.v4", "왼쪽 다이얼: 플랩, 플레어, 브레이크, 기어", "Left dial: flaps, flares, brake, gear", "左ダイヤル：フラップ、フレア、ブレーキ、ギア" },
        { "tut.p3.v5", "스틱으로 고르고 트리거로 사용", "Select with the stick, use with the trigger", "スティックで選び、トリガーで使用" },
        { "tut.p3.v6", "점프 한 번 = 좌석 높이 맞추기, 두 번 = 내리기", "Jump once = adjust seat height, twice = exit", "ジャンプ1回 = 座席の高さ調整、2回 = 降機" },
        { "tut.p3.v7", "스로틀 끝까지 앞으로 = 애프터버너", "Throttle fully forward = afterburner", "スロットルを最前まで = アフターバーナー" },
        { "tut.p3.n1", "미사일·특수무장: 기수 앞의 적을 자동으로 조준합니다. 락온 마커가 빨갛게 바뀌면 발사하세요. 쏜 칸은 몇 초 뒤 다시 장전됩니다", "Missiles and special weapons aim at enemies ahead of your nose automatically. Fire when the lock-on marker turns red. Fired slots reload after a few seconds", "ミサイル・特殊兵装：機首前方の敵を自動で狙います。ロックオンマーカーが赤くなったら発射。撃った枠は数秒後に再装填されます" },
        { "tut.p3.n2", "지원 호출: 로드아웃 패널에서 고른 지원을 부릅니다. 위치가 필요한 지원은 바라보는 곳을 지정합니다", "Support: calls the support picked on the LOADOUT panel. Support that needs a location targets where you are looking", "支援要請：ロードアウトパネルで選んだ支援を呼びます。位置が必要な支援は視線の先を指定します" },
        { "tut.p3.n3", "캐터펄트: 노란 옷 유도요원의 신호를 따라 캐터펄트에 오르고, 사출장교가 신호하면 스로틀을 끝까지(애프터버너) 올리세요. 점검이 끝나면 사출됩니다(설정에서 갑판 요원을 끄면 풀스로틀 2초)", "Catapult: follow the yellow-shirt director onto the catapult. When the shooter signals, push the throttle all the way (afterburner). You launch after the final check (with deck crew off in Settings: full throttle for 2 s)", "カタパルト：黄色い服の誘導員の合図でカタパルトに乗り、射出士官の合図でスロットルを最大(アフターバーナー)に。点検後に射出されます(設定で甲板要員をオフにすると全開2秒)" },
        { "tut.p3.n4", "착함하지 않아도 미션이 끝나면 브리핑실로 돌아옵니다", "No need to land: when the mission ends, you return to the briefing room", "着艦しなくても、ミッションが終わるとブリーフィングルームに戻ります" },

        { "tut.p4.title", "4 / 10   크레딧 · 강화 · 조종사 기록", "4 / 10   Credits, Upgrades and Pilot Record", "4 / 10   クレジット・強化・パイロット記録" },
        { "tut.p4.r1", "미션이 끝나면 보상을 받습니다: 팀 점수의 절반 + 내 격추 점수", "Rewards are paid when a mission ends: half the team score + your kill score", "ミッション終了時に報酬を獲得：チームスコアの半分 + 自分の撃墜スコア" },
        { "tut.p4.r2", "격추되거나 함선 밖에서 조종석을 내리면 보상이 줄어듭니다", "Getting shot down or leaving the cockpit away from the ship reduces your reward", "撃墜されたり、艦の外で降機すると報酬が減ります" },
        { "tut.p4.r3", "로드아웃 패널에서 특수무장 해금, 기체와 무장 강화, 장비(미션 1회 적용), 지원 호출권(쓸 때까지 보관)", "On the LOADOUT panel: unlock special weapons, upgrade aircraft and weapons, buy equipment (lasts one mission) and support tickets (kept until used)", "ロードアウトパネルで特殊兵装の解放、機体と兵装の強化、装備(ミッション1回分)、支援要請券(使うまで保管)" },
        { "tut.p4.r4", "진행은 VRChat 계정에 저장되어 다음에도 이어집니다", "Progress is saved to your VRChat account and carries over", "進行状況はVRChatアカウントに保存され、次回も引き継がれます" },
        { "tut.p4.r5", "강화한 단계 수를 모두 더한 값이 조종사 레벨입니다. 머리 위 이름표(칭호 · 레벨 · 콜사인)로 다른 조종사에게 보이며, 설정의 PILOT TAGS로 끌 수 있습니다",
            "Your pilot level is the total of your upgrade steps. Other pilots see it on the tag above your head (title, level, callsign); turn it off with PILOT TAGS in settings",
            "強化段階の合計がパイロットレベルです。頭上のタグ（称号・レベル・コールサイン）で他のパイロットに見え、設定のPILOT TAGSで消せます" },
        { "tut.p4.r6", "선원실 조종사 기록판에서 내 기록(미션 성공 · 격추 · 비행 시간 등)을 보고, 기록으로 얻은 칭호를 눌러 장착합니다. 강화 분류를 모두 올리거나, 보스를 잡거나, F형 후방석에서 활약해 얻는 칭호도 있고, 아직 만나지 않은 보스의 칭호는 가려져 있습니다",
            "Check your records (clears, kills, flight time and more) on the pilot record board in the crew quarters, and tap a title you have earned to wear it. Some come from maxing an upgrade category, defeating bosses or flying in the F/A-18F back seat; titles for bosses you have not met yet stay hidden",
            "船員室のパイロット記録ボードで自分の記録（ミッション成功・撃墜・飛行時間など）を確認し、記録で得た称号を押して装備します。強化カテゴリーをすべて上げたり、ボスを倒したり、F型の後席で活躍したりして得る称号もあり、まだ出会っていないボスの称号は隠れています" },

        { "tut.pk.title", "5 / 10   CIC 작전 지원", "5 / 10   CIC Operations Support", "5 / 10   CIC作戦支援" },
        { "tut.pk.where", "CIC · 작전 테이블", "CIC · Operations table", "CIC · 作戦テーブル" },
        { "tut.pk.i1.title", "좌표 찍기", "Mark Coordinates", "座標の指定" },
        { "tut.pk.i1.body", "작전 중 테이블 지도를 가리키고 트리거(클릭)로 찍으면 빛기둥이 섭니다. 테이블 옆 패널에서 도구를 고릅니다", "During an operation, point at the table map and pull the trigger (click) to place a light beam. Then pick a tool on the panel beside the table", "作戦中にテーブルの地図を指してトリガー(クリック)で指定すると光の柱が立ちます。テーブル横のパネルでツールを選びます" },
        { "tut.pk.i2.title", "웨이포인트 · 정찰 UAV", "Waypoint · Recon UAV", "ウェイポイント · 偵察UAV" },
        { "tut.pk.i2.body", "웨이포인트는 모든 조종사 HUD에 30초 표시됩니다. 정찰 UAV는 찍은 좌표 상공을 선회하며 정찰합니다(정밀 타격 임무의 타겟도 식별 가능합니다)", "A waypoint shows on every pilot's HUD for 30 seconds. The recon UAV circles over the marked coordinates to scout them (it can also identify Urban Strike targets)", "ウェイポイントは全パイロットのHUDに30秒表示されます。偵察UAVは指定した座標の上空を旋回して偵察します(精密攻撃任務の目標も識別できます)" },
        { "tut.pk.i3.title", "아군 편대 · 순항미사일", "Wingmen · Cruise Missiles", "僚機編隊 · 巡航ミサイル" },
        { "tut.pk.i3.body", "편대는 AI 전투기 2기가 60초, 순항미사일은 4발 일제 발사로 적 방공망에 격추될 수 있습니다", "Wingmen send 2 AI fighters for 60 seconds. Cruise missiles fire a salvo of 4 that enemy air defenses can shoot down", "僚機はAI戦闘機2機が60秒、巡航ミサイルは4発の一斉発射で、敵の防空網に撃墜されることがあります" },
        { "tut.pk.i4.title", "1인칭 고글", "First-Person Goggles", "一人称ゴーグル" },
        { "tut.pk.i4.body", "책상 위 고글을 얼굴에 대면(데스크톱은 집기) UAV나 조종사 시점으로 봅니다. UAV 시점에서는 트리거로 바라보는 지점의 좌표를 찍을 수 있습니다", "Bring the goggles on the desk to your face (desktop: pick them up) to watch from the UAV or a pilot. In the UAV view, pull the trigger to mark the coordinates you are looking at", "机の上のゴーグルを顔に近づけると(デスクトップは持つだけ)UAVやパイロットの視点で見られます。UAV視点ではトリガーで見ている地点の座標を指定できます" },
        { "tut.pk.note", "비행하지 않고 CIC 도구만 써도 보상의 20%를 받습니다. 도구의 쿨타임은 모두가 함께 씁니다", "Players who only use the CIC tools without flying still get 20% of the reward. Tool cooldowns are shared by everyone", "出撃せずCICツールだけを使っても報酬の20%を受け取れます。ツールのクールタイムは全員共通です" },

        { "tut.pw.title", "6 / 10   후방석 (F/A-18F · F-14)", "6 / 10   Back Seat (F/A-18F · F-14)", "6 / 10   後席（F/A-18F · F-14）" },
        { "tut.pw.where", "브리핑실 명단 카드 · 2인승 후방석", "Briefing roster card · two-seater back seat", "ブリーフィング名簿カード · 複座の後席" },
        { "tut.pw.i1.title", "후방석 타기", "Ride in the Back Seat", "後席に乗る" },
        { "tut.pw.i1.body", "명단 카드의 기체 버튼으로 내 슬롯을 2인승(F/A-18F · F-14)으로 바꿀 수 있습니다. 2인승이 출격하면 명단에 없는 사람이 그 카드를 눌러 후방석에 탑니다(비행 중에도). 공중이나 항모 밖에서 내리면 브리핑실로 돌아옵니다", "Use the aircraft button on your roster card to switch your slot to a two-seater (F/A-18F · F-14). Once it launches, a player not on the roster can tap its card to ride in the back seat, even in flight. Leaving in the air or away from the carrier returns you to the briefing room", "名簿カードの機体ボタンで自分のスロットを複座（F/A-18F · F-14）に切り替えられます。複座が出撃したら、名簿に入っていない人がそのカードを押して後席に乗れます（飛行中でも）。空中や空母の外で降りるとブリーフィングルームに戻ります" },
        { "tut.pw.i2.title", "F/A-18F 후방석 미사일", "F/A-18F Back-Seat Missiles", "F/A-18F 後席ミサイル" },
        { "tut.pw.i2.body", "바라보는 방향으로 락온하고 왼쪽 트리거(데스크톱 F)로 다른 적으로 바꾸며, 오른쪽 트리거(데스크톱 스페이스)로 쏩니다. 쏜 뒤 2초 동안은 락온 각도 밖의 표적도 쫓아갑니다. 일반 미사일 강화가 적용됩니다", "Lock on wherever you look, switch to another enemy with the left trigger (F on desktop), and fire with the right trigger (Space on desktop). For 2 seconds after launch the missile also chases targets outside the lock angle. Standard missile upgrades apply", "見ている方向にロックオンし、左トリガー（デスクトップはF）で別の敵に切り替え、右トリガー（デスクトップはスペース）で発射します。発射後2秒間はロックオン角度の外の目標も追いかけます。通常ミサイル強化が適用されます" },
        { "tut.pw.i3.title", "F-14 피닉스", "F-14 Phoenix", "F-14 フェニックス" },
        { "tut.pw.i3.body", "위 화면 레이더 스코프에서 왼쪽 스틱(데스크톱 WASD)으로 커서를 옮기고 왼쪽 트리거(F)로 락온 · 전환, 오른쪽 트리거(스페이스)로 쏩니다. 30 km까지 닿지만 스스로 추적하기 전까지 표적을 기수 45° 원 안에 둬야 합니다. 특수 대공 강화가 적용됩니다", "Move the cursor on the upper radar scope with the left stick (WASD on desktop), lock and switch with the left trigger (F), and fire with the right trigger (Space). Range is 30 km, but keep the target in the 45° nose circle until the missile tracks on its own. Special anti-air upgrades apply", "上の画面のレーダースコープで左スティック（デスクトップはWASD）でカーソルを動かし、左トリガー（F）でロックオン・切り替え、右トリガー（スペース）で発射します。射程30 km、自分で追尾するまで目標を機首45°の円の中に保ちます。特殊対空強化が適用されます" },
        { "tut.pw.i4.title", "후방석 화면", "Back-Seat Displays", "後席の画面" },
        { "tut.pw.i4.body", "앞을 보면 HUD가 보이고, 계기판에 작전 지도 · RWR이 나옵니다. F/A-18F는 전방 카메라, F-14는 레이더 스코프가 함께 나옵니다. 후방석에 앉은 사람에게만 보입니다", "Look ahead to see the HUD. The panels show the tactical map and RWR, plus a forward camera on the F/A-18F or the radar scope on the F-14. Only the back-seat rider sees them", "前を見るとHUDが見え、計器盤には作戦地図・RWRが表示されます。F/A-18Fは前方カメラ、F-14はレーダースコープも表示されます。後席に座った人にだけ見えます" },
        { "tut.pw.note", "후방석만 타도 보상의 50%를 받습니다(격추 패널티 없음). 후방석 격추는 누적 격추와 후방석 칭호에 기록됩니다.\n<color=#F0FFF4>후방석 조작법은 로드아웃 패널 기종 탭에서 특성 옆 <b>?</b>를 누르면 볼 수 있습니다</color>", "Riding only in the back seat still earns 50% of the reward, with no shoot-down penalty. Back-seat kills count toward your total kills and the back-seat titles.\n<color=#F0FFF4>For back-seat controls, press <b>?</b> next to the traits on the LOADOUT panel's aircraft tab</color>", "後席に乗るだけでも報酬の50%を受け取れます（被撃墜ペナルティなし）。後席での撃墜は累計撃墜と後席の称号に記録されます。\n<color=#F0FFF4>後席の操作方法は、ロードアウトパネルの機種タブで特性の横の<b>?</b>を押すと確認できます</color>" },

        { "tut.pc.title", "7 / 10   기체 꾸미기", "7 / 10   Customize Your Aircraft", "7 / 10   機体のカスタマイズ" },
        { "tut.pc.where", "격납고 · 꾸미기 코너", "Hangar · Customization corner", "格納庫 · カスタマイズコーナー" },
        { "tut.pc.i1.title", "콜사인 · 헐넘버", "Callsign · Hull Number", "コールサイン · 機体番号" },
        { "tut.pc.i1.body", "격납고 TAC 네임 패널에서 정합니다. 콜사인(영문 · 숫자 12자)은 아군 마커와 기체 옆면에, 헐넘버(6자)는 기수와 플랩에 표시됩니다", "Set them on the TAC NAME panel in the hangar. Your callsign (12 letters or digits) shows on friendly markers and the fuselage, the hull number (6 characters) on the nose and flaps", "格納庫のTACネームパネルで設定します。コールサイン(英数字12文字)は味方マーカーと機体側面に、機体番号(6文字)は機首とフラップに表示されます" },
        { "tut.pc.i2.title", "데칼", "Decals", "デカール" },
        { "tut.pc.i2.body", "데칼 스튜디오에 PNG · JPG 이미지 주소를 넣고 LOAD, 데칼 건으로 샘플 기체에 찍습니다. 2장까지, 크기 · 회전 · 좌우 뒤집기", "Paste a PNG or JPG image link into the Decal Studio, press LOAD, then stamp it on the sample jet with the decal gun. Up to 2, with size, rotation and flip", "デカールスタジオにPNG・JPG画像のURLを入れてLOAD、デカールガンでサンプル機に貼ります。2枚まで、サイズ・回転・左右反転" },
        { "tut.pc.i3.title", "라운델", "Roundels", "ラウンデル" },
        { "tut.pc.i3.body", "데칼 스튜디오 ROUNDEL 탭에서 이미지를 불러오면 동체 양옆과 날개의 정해진 4곳에 붙습니다", "Load an image on the Decal Studio's ROUNDEL tab to place it on four fixed spots on the fuselage sides and wings", "デカールスタジオのROUNDELタブで画像を読み込むと、胴体の両側と主翼の決まった4か所に付きます" },
        { "tut.pc.i4.title", "킬마크", "Kill Marks", "キルマーク" },
        { "tut.pc.i4.body", "한 미션에서 쓰러뜨린 수의 최고 기록이 기체에 마크로 표시됩니다(자동)", "Your best kill count in a single mission appears on your aircraft as marks (automatic)", "1回のミッションで倒した数の最高記録が機体にマークで表示されます(自動)" },
        { "tut.pc.note", "꾸민 내용은 VRChat 계정에 저장되어 내가 탄 기체에 적용됩니다. 다른 사람 데칼은 HIDE OTHERS로 숨길 수 있습니다", "Your customization is saved to your VRChat account and applied to whichever jet you fly. Hide other pilots' decals with HIDE OTHERS", "カスタマイズはVRChatアカウントに保存され、搭乗した機体に適用されます。他の人のデカールはHIDE OTHERSで非表示にできます" },

        { "tut.pf.title", "8 / 10   자유 비행", "8 / 10   Free Flight", "8 / 10   フリーフライト" },
        { "tut.pf.s1.label", "켜기", "Turn On", "オン" },
        { "tut.pf.s1.text", "작전 콘솔의 FREE FLIGHT 버튼으로 켭니다. 인스턴스 주인만 바꿀 수 있고, 버튼 아래에 바꿀 수 있는 사람이 표시됩니다", "Turn it on with the FREE FLIGHT button on the operations console. Only the instance owner can switch it, and their name is shown under the button", "作戦コンソールのFREE FLIGHTボタンでオンにします。切り替えられるのはインスタンスのオーナーだけで、ボタンの下に名前が表示されます" },
        { "tut.pf.s2.label", "타기", "Board", "搭乗" },
        { "tut.pf.s2.text", "명단에 참가했다면 로드아웃 패널의 LAUNCH로 비행갑판에 가고, 아니면 빈 기체 조종석을 눌러 바로 탑니다", "If you joined the roster, press LAUNCH on the LOADOUT panel to go to the flight deck. Otherwise, tap an empty jet's cockpit to climb in", "名簿に参加していればロードアウトパネルのLAUNCHで飛行甲板へ、そうでなければ空いている機体のコックピットを押してそのまま乗ります" },
        { "tut.pf.s3.label", "비행", "Fly", "飛行" },
        { "tut.pf.s3.text", "적과 미션이 없습니다. 내려도 기체가 그 자리에 남고 무장 · 강화 · 꾸미기도 그대로라, 다시 타면 이어서 납니다", "No enemies, no missions. Your jet stays where you leave it with its weapons, upgrades and customization, so you can hop back in and keep flying", "敵もミッションもありません。降りても機体はその場に残り、兵装・強化・カスタマイズもそのままなので、また乗って続けられます" },
        { "tut.pf.s4.label", "끄기", "Turn Off", "オフ" },
        { "tut.pf.s4.text", "끄면 모두 내려 브리핑실로 돌아가고 지형이 새로 만들어집니다", "Turning it off returns everyone to the briefing room and generates new terrain", "オフにすると全員が降りてブリーフィングルームに戻り、地形が新しく生成されます" },
        { "tut.pf.tip", "자유 비행 중에는 보상이 없습니다. 지형 새로 만들기(NEW TERRAIN)는 됩니다", "Free flight gives no rewards. You can still generate new terrain (NEW TERRAIN)", "フリーフライト中は報酬がありません。地形の再生成(NEW TERRAIN)はできます" },
        { "tut.pf.tip2", "켜고 끄는 데 10초 대기 시간이 있습니다", "There is a 10-second cooldown between switching on and off", "オン・オフの切り替えには10秒の待ち時間があります" },

        { "tut.pb.title", "9 / 10   BGM", "9 / 10   BGM", "9 / 10   BGM" },
        { "tut.pb.where1", "브리핑실 · BGM 패널", "Briefing · BGM panel", "ブリーフィング · BGMパネル" },
        { "tut.pb.where2", "선원실 · 영상 플레이어", "Crew quarters · Video player", "船員室 · 動画プレイヤー" },
        { "tut.pb.i1.title", "상황별 BGM", "Dynamic BGM", "ダイナミックBGM" },
        { "tut.pb.i1.body", "제작자가 미리 설정해 놓은, 임무 상황(대기실 · 페이즈 · 보스전)에 맞는 트랙을 스트리밍해서 들려드립니다. 모두 같은 곡을 듣습니다(글로벌)", "We stream tracks the creator has preset to match each part of the mission (lobby, phases, boss fights). Everyone hears the same track (global)", "制作者があらかじめ設定した、任務の状況(待機中・フェーズ・ボス戦)に合ったトラックをストリーミングでお届けします。全員が同じ曲を聴きます(グローバル)" },
        { "tut.pb.i2.title", "볼륨 · 지금 곡", "Volume · Now Playing", "音量 · 再生中の曲" },
        { "tut.pb.i2.body", "브리핑실 BGM 패널의 − / + 로 볼륨을 바꾸고 지금 흐르는 곡 이름을 봅니다. 로컬 설정이며 저장됩니다", "Change the volume with − / + on the BGM panel in the briefing room and see the current track. Local setting, saved", "ブリーフィングルームのBGMパネルの − / + で音量を変え、再生中の曲名を確認できます。ローカル設定で、保存されます" },
        { "tut.pb.i3.title", "BGM 켜기 · 끄기", "BGM On · Off", "BGMのオン・オフ" },
        { "tut.pb.i3.body", "DYNAMIC BGM 버튼으로 끌 수 있습니다(로컬). 끄면 곡을 불러오지도 않습니다", "Turn it off with the DYNAMIC BGM button (local). While off, no music is loaded", "DYNAMIC BGMボタンでオフにできます(ローカル)。オフの間は曲を読み込みません" },
        { "tut.pb.i4.title", "선원실 영상 플레이어", "Crew Quarters Video Player", "船員室の動画プレイヤー" },
        { "tut.pb.i4.body", "TV에 영상 주소를 넣어 다 같이 보고 들을 수 있습니다(글로벌). 아래 셋톱박스 버튼으로 NEAR(선원실 안에서만) · GLOBAL(출격 중에도 어디서나)을 고릅니다(로컬 설정)", "Paste a video link into the TV to watch and listen together (global). The set-top box button below switches between NEAR (crew quarters only) and GLOBAL (everywhere, even in flight) — a local setting", "TVに動画のURLを入れて一緒に視聴できます(グローバル)。下のセットトップボックスのボタンでNEAR(船員室の中だけ)・GLOBAL(出撃中もどこでも)を切り替えます(ローカル設定)" },
        { "tut.pb.note", "영상을 GLOBAL로 들을 때는 DYNAMIC BGM을 꺼 두면 소리가 겹치지 않습니다", "When listening to the video GLOBAL, turn DYNAMIC BGM off so the two don't overlap", "動画をGLOBALで聴くときは、DYNAMIC BGMをオフにすると音が重なりません" },

        { "tut.p5.title", "10 / 10   함내 지도", "10 / 10   Ship Map", "10 / 10   艦内マップ" },
        { "tut.p5.briefing", "브리핑실 · 지금 위치", "Briefing · You are here", "ブリーフィング · 現在地" },
        { "tut.p5.cic", "CIC · 작전 테이블 · 관전", "CIC · Ops table · Spectate", "CIC · 作戦テーブル · 観戦" },
        { "tut.p5.corridor", "복도 · 하이스코어", "Corridor · High scores", "廊下 · ハイスコア" },
        { "tut.p5.berth", "선원실 · 설정 · 조종사 기록", "Crew quarters · Settings · Pilot record", "船員室 · 設定 · パイロット記録" },
        { "tut.p5.hangar", "격납고 · 커스터마이징", "Hangar · Customization", "格納庫 · カスタマイズ" },
        { "tut.p5.deck", "비행갑판 · 관전", "Flight deck · Spectate", "飛行甲板 · 観戦" },
        { "tut.p5.note", "격납고와 비행갑판은 복도 끝 문을 눌러(Interact) 이동합니다", "Reach the hangar and flight deck by pressing (Interact) the doors at the end of the corridor", "格納庫と飛行甲板へは廊下の端のドアを押して(Interact)移動します" },
    };

    // ───────────── 폰트 (Pretendard — SIL OFL 1.1, Fonts/Pretendard-OFL.txt) ─────────────
    // 범용 패널 폰트(튜토리얼과 앞으로 한글을 쓰는 패널이 같이 쓴다): 동적 TMP 폰트 — 어떤 글자든 쓸 때 아틀라스에 그린다.
    // 빌드에는 TTF가 들어가고, 에디터에서 채운 글자는 빌드 때 지운다(m_ClearDynamicDataOnBuild — 실행 중 다시 그린다).
    // 한글 폰트가 기본, 일본어(Pretendard JP)는 그 보조 폰트(Fallback).
    public const string PanelFontPath = TutorialFontPath;
    public const string TutorialFontSource = "Assets/ACO_Addon/Fonts/Pretendard-Medium.ttf";
    public const string TutorialJpFontPath = "Assets/ACO_Addon/Fonts/ACO_PretendardJP SDF.asset";
    public const string TutorialJpFontSource = "Assets/ACO_Addon/Fonts/PretendardJP-Medium.ttf";

    /// 범용 폰트가 준비됐는가: 한글 · 일본어 폰트가 있고, 둘 다 동적이고, 일본어가 한글의 보조 폰트다.
    public static bool PanelFontsReady()
    {
        TMP_FontAsset kr = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TutorialFontPath);
        TMP_FontAsset jp = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TutorialJpFontPath);
        return kr != null && jp != null && kr.atlasPopulationMode == AtlasPopulationMode.Dynamic && jp.atlasPopulationMode == AtlasPopulationMode.Dynamic
            && kr.fallbackFontAssetTable != null && kr.fallbackFontAssetTable.Contains(jp);
    }

    /// 한글(Pretendard) · 일본어(Pretendard JP, 보조) 동적 TMP 폰트를 만들거나 맞춘다.
    public static void EnsureTutorialFonts()
    {
        TMP_FontAsset kr = EnsureDynamicFont(TutorialFontPath, TutorialFontSource, "ACO_Pretendard");
        TMP_FontAsset jp = EnsureDynamicFont(TutorialJpFontPath, TutorialJpFontSource, "ACO_PretendardJP");
        if (kr != null && jp != null)
        {
            if (kr.fallbackFontAssetTable == null) { kr.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset>(); }
            if (!kr.fallbackFontAssetTable.Contains(jp)) { kr.fallbackFontAssetTable.Add(jp); EditorUtility.SetDirty(kr); }
        }
        AssetDatabase.SaveAssets();
        Debug.Log(PanelFontsReady() ? "[ACO] 범용 패널 폰트(Pretendard 한글 + 일본어 보조, 동적)를 맞췄습니다." : "[ACO] 범용 패널 폰트를 다 맞추지 못했습니다 — Fonts의 TTF를 확인하세요.");
    }

    private static TMP_FontAsset EnsureDynamicFont(string path, string sourcePath, string name)
    {
        TMP_FontAsset asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        if (asset == null)
        {
            Font source = AssetDatabase.LoadAssetAtPath<Font>(sourcePath);
            if (source == null) { Debug.LogWarning($"[ACO] 폰트 파일이 없습니다: {sourcePath}"); return null; }
            asset = TMP_FontAsset.CreateFontAsset(source, 64, 7, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            if (asset == null) { Debug.LogWarning($"[ACO] 폰트를 만들지 못했습니다: {sourcePath}"); return null; }
            asset.name = name;
            AssetDatabase.CreateAsset(asset, path);
            // 아틀라스와 머티리얼은 폰트 에셋 안에 넣어야 저장된다
            asset.atlasTexture.name = name + " Atlas";
            AssetDatabase.AddObjectToAsset(asset.atlasTexture, asset);
            asset.material.name = name + " Material";
            AssetDatabase.AddObjectToAsset(asset.material, asset);
        }
        if (asset.atlasPopulationMode != AtlasPopulationMode.Dynamic) { asset.atlasPopulationMode = AtlasPopulationMode.Dynamic; }
        var so = new SerializedObject(asset);
        SerializedProperty clear = so.FindProperty("m_ClearDynamicDataOnBuild");
        if (clear != null && !clear.boolValue) { clear.boolValue = true; so.ApplyModifiedPropertiesWithoutUndo(); }
        EditorUtility.SetDirty(asset);
        return asset;
    }

    /// 키의 글자(lang: 0 한국어, 1 영어, 2 일본어). 만들 때는 한국어로 넣고, 실행 중 ACO_TutorialPopup이 언어에 맞게 바꾼다.
    private static string Tut(string key, int lang = 0)
    {
        for (int i = 0; i < TutorialTexts.GetLength(0); i++) { if (TutorialTexts[i, 0] == key) { return TutorialTexts[i, 1 + lang]; } }
        Debug.LogWarning($"[ACO] 튜토리얼 글자 키가 없습니다: {key}");
        return key;
    }

    private static bool TutHasKey(string key)
    {
        for (int i = 0; i < TutorialTexts.GetLength(0); i++) { if (TutorialTexts[i, 0] == key) { return true; } }
        return false;
    }

    /// 프리팹 안의 글자 오브젝트(이름 = 키)를 모아 세 언어 문장과 함께 스크립트에 넣는다.
    private static void BindTutorialLanguages(GameObject root, ACO_TutorialPopup pop)
    {
        var texts = new System.Collections.Generic.List<TextMeshProUGUI>();
        foreach (TextMeshProUGUI t in root.GetComponentsInChildren<TextMeshProUGUI>(true)) { if (TutHasKey(t.name)) { texts.Add(t); } }
        pop.LocTexts = texts.ToArray();
        pop.LocKo = new string[texts.Count];
        pop.LocEn = new string[texts.Count];
        pop.LocJa = new string[texts.Count];
        for (int i = 0; i < texts.Count; i++)
        {
            pop.LocKo[i] = Tut(texts[i].name, 0);
            pop.LocEn[i] = Tut(texts[i].name, 1);
            pop.LocJa[i] = Tut(texts[i].name, 2);
        }
    }

    private static TMP_FontAsset TutorialFont()
    {
        TMP_FontAsset kr = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TutorialFontPath);
        if (kr != null) { return kr; }
        Debug.LogWarning($"[ACO] 튜토리얼: 한글 폰트({TutorialFontPath})가 없어 기본 폰트로 만듭니다 — 한글이 네모로 나옵니다. 폰트를 만든 뒤 Setup Check [고치기]로 다시 만드세요.");
        return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
    }

    /// 튜토리얼 프리팹(ACO_Tutorial): 루트 = 브리핑 판(작전 콘솔 캔버스) 가운데, +Z = 방 쪽. Setup Check가 판 자리에 놓는다.
    /// 자식: 판 머리줄 오른쪽 튜토리얼 버튼(OpenButton), 그 위 홀로그램 화살표(Marker), 판을 덮는 팝업(Popup).
    public static void CreateTutorialPrefab()
    {
        EnsureFolder("Assets/ACO_Addon", "Prefabs");
        EnsureFolder("Assets/ACO_Addon", "Generated");
        TMP_FontAsset font = TutorialFont();
        if (font == null) { Debug.LogError("[ACO] 튜토리얼: TMP 폰트를 찾지 못했습니다."); return; }

        GameObject root = new GameObject(TutorialPrefabName);
        ACO_TutorialPopup pop = root.AddUdonSharpComponent<ACO_TutorialPopup>();

        BuildTutorialOpenButton(root.transform, pop, font);
        BuildTutorialHologram(root.transform, pop);
        BuildTutorialPopup(root.transform, pop, font);
        BindTutorialLanguages(root, pop);

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{TutorialPrefabName}.prefab");
        ACO_PrefabVersions.Stamp(TutorialPrefabName);
        ACO_PrefabBuilder.DestroyAfterSetup(root);
        AssetDatabase.SaveAssets();
        Debug.Log($"[ACO] 튜토리얼 프리팹 생성 완료: {AssetDatabase.GetAssetPath(prefab)} — Setup Check가 브리핑 판 자리에 놓습니다.");
        Selection.activeObject = prefab;
    }

    /// 판 캔버스 좌표(가운데 원점, 오른쪽 · 위 +)를 루트 로컬로. 방에서 보면 오른쪽 = 루트 -X(+Z가 방 쪽이라).
    private static Vector3 TutBoardPoint(Vector2 boardPos, float forward)
    {
        return new Vector3(-boardPos.x * BoardUnit, boardPos.y * BoardUnit, forward);
    }

    // 판 머리줄 오른쪽 빈칸에 붙는 튜토리얼 버튼(판 앞 3cm — 판 화면 앞면보다 앞, 팝업(4cm)보다 뒤라 열면 팝업에 가려진다)
    private static void BuildTutorialOpenButton(Transform root, ACO_TutorialPopup pop, TMP_FontAsset font)
    {
        var holder = new GameObject("OpenButton").transform;
        holder.SetParent(root, false);
        holder.localPosition = TutBoardPoint(TutButtonPos, 0.03f);
        RectTransform canvas = MakeUiPanel(holder, TutButtonSize.x, TutButtonSize.y);
        canvas.localScale = Vector3.one * BoardUnit;
        // 월드 UI는 캔버스 가운데까지 거리로 그리는 순서를 정한다 — 버튼 캔버스 가운데가 판 가운데보다 멀어 판에 덮이므로 순서를 올린다
        canvas.GetComponent<Canvas>().sortingOrder = 1;
        Image bg = canvas.Find("Background").GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0f);
        Image btn = MakeUiButton(canvas, "Open", Vector2.zero, TutButtonSize, font, Tut("tut.button"), 64f);
        btn.color = new Color(0.12f, 0.45f, 0.24f, 1f);
        TextMeshProUGUI label = btn.GetComponentInChildren<TextMeshProUGUI>();
        label.name = "tut.button";
        label.color = new Color(0.85f, 1f, 0.9f, 1f);
        label.fontStyle = FontStyles.Bold;
        label.enableAutoSizing = true;   // 언어마다 길이가 달라(일본어 チュートリアル) 버튼 안에 맞춘다
        label.fontSizeMax = 64f;
        label.fontSizeMin = 36f;
        label.margin = new Vector4(16f, 0f, 16f, 0f);
        WireEvent(btn.GetComponent<Button>(), pop, nameof(ACO_TutorialPopup.Open));
    }

    // 홀로그램 화살표: 버튼 바로 위(판 앞 0.18m)에서 아래를 가리킨다. 천장(판 가운데 위 약 1.4m)에 닿지 않게 길이 0.42m.
    // 가산(Additive) 녹색 두 겹(속 = 진하게, 겉 = 조금 크게 옅게) + 화살 머리 위 링 두 개. 재질은 Unity 기본 셰이더(Legacy Particles/Additive).
    private static void BuildTutorialHologram(Transform root, ACO_TutorialPopup pop)
    {
        const float len = 0.42f;
        Mesh arrow = SaveMesh(TutArrowMesh(len, len * 0.22f, len * 0.62f, len * 0.44f), "ACO_TutArrow");
        Mesh ring = SaveMesh(TutRingMesh(len * 0.36f, len * 0.42f, 48), "ACO_TutRing");
        Material fill = TutHoloMaterial("ACO_TutHoloFill", new Color(0.08f, 0.5f, 0.18f, 0.45f));
        Material glow = TutHoloMaterial("ACO_TutHoloGlow", new Color(0.15f, 0.9f, 0.32f, 0.28f));

        var marker = new GameObject("Marker").transform;
        marker.SetParent(root, false);
        Vector3 tip = TutBoardPoint(TutButtonPos, 0.18f);
        tip.y += TutButtonSize.y * 0.5f * BoardUnit + 0.05f;
        marker.localPosition = tip;
        for (int k = 0; k < 3; k++)
        {
            GameObject g = TutMeshObject(marker, k == 0 ? "ArrowCore" : $"ArrowGlow{k}", arrow, k == 0 ? fill : glow);
            g.transform.localPosition = Vector3.up * (-0.01f * k);
            g.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            g.transform.localScale = Vector3.one * (1f + 0.06f * k);
        }
        var rings = new Transform[2];
        for (int k = 0; k < 2; k++)
        {
            GameObject g = TutMeshObject(marker, $"Ring{k + 1}", ring, glow);
            g.transform.localPosition = Vector3.up * (len * 0.16f + len * 0.2f * k);
            g.transform.localScale = new Vector3(1f - 0.25f * k, 1f, 1f - 0.25f * k);
            rings[k] = g.transform;
        }
        pop.Marker = marker;
        pop.Rings = rings;
    }

    private static GameObject TutMeshObject(Transform parent, string name, Mesh mesh, Material mat)
    {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer r = g.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return g;
    }

    private static Material TutHoloMaterial(string name, Color tint)
    {
        Shader s = Shader.Find("Legacy Shaders/Particles/Additive");
        var m = new Material(s) { name = name };
        m.SetColor("_TintColor", tint);
        return SaveAsset(m, $"{GeneratedDir}/{name}.mat");
    }

    /// 아래를 가리키는 3D 화살표(사각 기둥 + 사각뿔). 원점 = 화살 끝, 위로 len.
    private static Mesh TutArrowMesh(float len, float shaftW, float headW, float headL)
    {
        var v = new System.Collections.Generic.List<Vector3>();
        var t = new System.Collections.Generic.List<int>();
        float s = shaftW * 0.5f, h = headW * 0.5f;
        Vector3[] q = { new Vector3(-s, headL, -s), new Vector3(s, headL, -s), new Vector3(s, headL, s), new Vector3(-s, headL, s) };
        Vector3[] u = { new Vector3(-s, len, -s), new Vector3(s, len, -s), new Vector3(s, len, s), new Vector3(-s, len, s) };
        for (int i = 0; i < 4; i++)
        {
            int j = (i + 1) % 4, b = v.Count;
            v.Add(q[i]); v.Add(q[j]); v.Add(u[j]); v.Add(u[i]);
            t.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
        }
        { int b = v.Count; v.AddRange(u); t.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 }); }
        Vector3[] hb = { new Vector3(-h, headL, -h), new Vector3(h, headL, -h), new Vector3(h, headL, h), new Vector3(-h, headL, h) };
        for (int i = 0; i < 4; i++)
        {
            int j = (i + 1) % 4, b = v.Count;
            v.Add(hb[i]); v.Add(hb[j]); v.Add(Vector3.zero);
            t.AddRange(new[] { b, b + 1, b + 2 });
        }
        { int b = v.Count; v.AddRange(hb); t.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 }); }
        var m = new Mesh { name = "ACO_TutArrow" };
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    /// 얇은 링(양면, 높이 1cm 띠).
    private static Mesh TutRingMesh(float r0, float r1, int seg)
    {
        var v = new System.Collections.Generic.List<Vector3>();
        var t = new System.Collections.Generic.List<int>();
        for (int i = 0; i <= seg; i++)
        {
            float a = i * Mathf.PI * 2f / seg;
            v.Add(new Vector3(Mathf.Cos(a) * r0, 0f, Mathf.Sin(a) * r0));
            v.Add(new Vector3(Mathf.Cos(a) * r1, 0.01f, Mathf.Sin(a) * r1));
        }
        for (int i = 0; i < seg; i++)
        {
            int b = i * 2;
            t.AddRange(new[] { b, b + 1, b + 2, b + 1, b + 3, b + 2, b, b + 2, b + 1, b + 1, b + 2, b + 3 });
        }
        var m = new Mesh { name = "ACO_TutRing" };
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        m.RecalculateBounds();
        return m;
    }

    private static void BuildTutorialPopup(Transform root, ACO_TutorialPopup pop, TMP_FontAsset font)
    {
        var popupRoot = new GameObject("Popup");
        popupRoot.transform.SetParent(root, false);
        popupRoot.transform.localPosition = new Vector3(0f, 0f, TutPopupGap);   // 판 바로 앞(판 전체를 덮는다)
        RectTransform canvas = MakeUiPanel(popupRoot.transform, TutW, TutH);
        canvas.localScale = Vector3.one * TutScale;
        canvas.GetComponent<Canvas>().sortingOrder = 2;   // 판(0)과 튜토리얼 버튼(1) 위에 그린다
        Image frame = MakeUiBox(canvas, "Frame", Vector2.zero, new Vector2(TutW + 8f, TutH + 8f), new Color(0.18f, 0.42f, 0.27f, 1f));
        // 창 전체가 클릭을 받아 막는다(6-291): 예전엔 닫기 · 이전 · 다음 버튼만 받아, 나머지 자리를 누르면 뒤 작전 콘솔 버튼이 눌렸다
        // (VRChat UI는 겹친 캔버스마다 따로 찾는다 — 앞 창에서 잡힌 게 없으면 뒤 캔버스 버튼이 잡힌다)
        frame.raycastTarget = true;
        frame.transform.SetAsFirstSibling();

        // 쪽 순서(6-200 · 6-220 · 6-279 · 6-366): 개요 · 출격 방법 · 조종 방법 · 크레딧과 강화 · CIC 작전 지원 · F/A-18F 후방석 · 기체 꾸미기 · 자유 비행 · BGM · 함내 지도(참고용이라 맨 끝)
        string[] titleKeys = { "tut.p1.title", "tut.p2.title", "tut.p3.title", "tut.p4.title", "tut.pk.title", "tut.pw.title", "tut.pc.title", "tut.pf.title", "tut.pb.title", "tut.p5.title" };
        var pages = new GameObject[titleKeys.Length];
        for (int i = 0; i < pages.Length; i++)
        {
            RectTransform p = new GameObject($"Page{i + 1}", typeof(RectTransform)).GetComponent<RectTransform>();
            p.SetParent(canvas, false);
            p.sizeDelta = new Vector2(TutW, TutH);
            pages[i] = p.gameObject;
            TutTitle(p, titleKeys[i], font);
        }
        BuildTutPage1((RectTransform)pages[0].transform, font);
        BuildTutPage2((RectTransform)pages[1].transform, font);
        BuildTutPage3((RectTransform)pages[2].transform, font);
        BuildTutPage4((RectTransform)pages[3].transform, font);
        BuildTutPageCic((RectTransform)pages[4].transform, font);
        BuildTutPageWso((RectTransform)pages[5].transform, font);
        BuildTutPageCustom((RectTransform)pages[6].transform, font);
        BuildTutPageFree((RectTransform)pages[7].transform, font);
        BuildTutPageBgm((RectTransform)pages[8].transform, font);
        BuildTutPage5((RectTransform)pages[9].transform, font);
        for (int i = 1; i < pages.Length; i++) { pages[i].SetActive(false); }

        // 아래 띠: X · 페이지 점 · < >
        MakeUiBox(canvas, "FooterLine", new Vector2(0f, -398f), new Vector2(1520f, 3f), TutLine);
        Image close = MakeUiButton(canvas, "Close", new Vector2(-705f, -450f), new Vector2(120f, 76f), font, "X", 46f);
        WireEvent(close.GetComponent<Button>(), pop, nameof(ACO_TutorialPopup.ClosePopup));
        // 언어는 설정 패널 LANGUAGE(6-166) — 팝업에 언어 버튼을 두지 않는다
        Image prev = MakeUiButton(canvas, "Prev", new Vector2(575f, -450f), new Vector2(120f, 76f), font, "<", 50f);
        WireEvent(prev.GetComponent<Button>(), pop, nameof(ACO_TutorialPopup.PrevPage));
        Image next = MakeUiButton(canvas, "Next", new Vector2(705f, -450f), new Vector2(120f, 76f), font, ">", 50f);
        WireEvent(next.GetComponent<Button>(), pop, nameof(ACO_TutorialPopup.NextPage));
        pop.NextButton = next.gameObject;   // 마지막 페이지에선 숨긴다(다음 = 닫기 아님 — 두 번 눌러 실수로 닫히지 않게)
        var dots = new Image[pages.Length];
        for (int i = 0; i < dots.Length; i++)
        {
            dots[i] = MakeUiBox(canvas, $"Dot{i + 1}", new Vector2((i - (dots.Length - 1) * 0.5f) * 44f, -450f), new Vector2(24f, 24f), i == 0 ? pop.DotOn : pop.DotOff);
        }

        pop.Popup = popupRoot;
        pop.Pages = pages;
        pop.Dots = dots;
        popupRoot.SetActive(false);
    }

    private static TextMeshProUGUI TutTitle(RectTransform page, string key, TMP_FontAsset font)
    {
        TextMeshProUGUI t = TutText(page, key, new Vector2(0f, 438f), new Vector2(1520f, 80f), 56f, font, TutBright, TextAlignmentOptions.Left);
        t.fontStyle = FontStyles.Bold;
        return t;
    }

    private static TextMeshProUGUI TutText(RectTransform parent, string key, Vector2 pos, Vector2 size, float fontSize, TMP_FontAsset font, Color color, TextAlignmentOptions align, bool wrap = false)
    {
        TextMeshProUGUI t = MakeUiText(parent, key, pos, size, fontSize, font, Tut(key));
        t.color = color;
        t.alignment = align;
        t.enableWordWrapping = wrap;
        // 언어마다 길이가 달라(영어가 길다) 칸을 넘으면 75%까지 줄인다
        t.enableAutoSizing = true;
        t.fontSizeMax = fontSize;
        t.fontSizeMin = fontSize * 0.75f;
        return t;
    }

    // 1 개요(6-160, 표지 배경 — 6-163): 표지 사진을 페이지 전체(팝업 1600 x 1000)에 깔고, 위아래를 어둡게 덮은 뒤
    // 위 = 페이지 제목 · 이름 · 한 줄 소개, 아래 = 반투명 카드 4장 한 줄(기체가 화면 가운데·위를 지나가므로 카드는 아래 흐린 땅 위에).
    private static void BuildTutPage1(RectTransform p, TMP_FontAsset font)
    {
        RawImage cover = TutPhoto(p, "Cover", "cover", Vector2.zero, new Vector2(TutW, TutH));
        cover.uvRect = TutCoverUv(TutW / TutH);
        // 위아래 어둡게(띠를 겹쳐 그라데이션처럼). 페이지 제목(먼저 만들어진 첫 자식)은 사진·그늘 위로 올린다
        Transform pageTitle = p.childCount > 0 ? p.GetChild(0) : null;
        TutShade(p, "ShadeTop", TutH * 0.5f, -330f, 0.85f, 18);
        TutShade(p, "ShadeBottom", -TutH * 0.5f, 520f, 0.9f, 24);
        cover.transform.SetAsFirstSibling();
        if (pageTitle != null) { pageTitle.SetAsLastSibling(); }

        TextMeshProUGUI name = TutText(p, "tut.p1.name", new Vector2(0f, 360f), new Vector2(1520f, 66f), 54f, font, new Color(0.92f, 1f, 0.94f, 1f), TextAlignmentOptions.Left);
        name.fontStyle = FontStyles.Bold;
        TutText(p, "tut.p1.tagline", new Vector2(0f, 302f), new Vector2(1520f, 44f), 31f, font, TutBright, TextAlignmentOptions.Left);

        Color card = new Color(TutCard.r, TutCard.g, TutCard.b, 0.78f);
        Color accent = new Color(TutBright.r, TutBright.g, TutBright.b, 0.8f);
        for (int i = 0; i < 4; i++)
        {
            float cx = -582f + i * 382f;
            const float cy = -250f, cw = 356f, ch = 250f;
            MakeUiBox(p, $"Card{i + 1}", new Vector2(cx, cy), new Vector2(cw, ch), card);
            MakeUiBox(p, $"CardLine{i + 1}", new Vector2(cx, cy + ch * 0.5f - 1.5f), new Vector2(cw, 3f), accent);
            TutText(p, $"tut.p1.c{i + 1}.title", new Vector2(cx, cy + 82f), new Vector2(cw - 40f, 48f), 34f, font, TutBright, TextAlignmentOptions.Left).fontStyle = FontStyles.Bold;
            TutText(p, $"tut.p1.c{i + 1}.body", new Vector2(cx, cy - 28f), new Vector2(cw - 40f, 158f), 26f, font, TutBody, TextAlignmentOptions.TopLeft, true);
        }
    }

    /// 표지 사진을 가로세로 비율 aspect 칸에 꽉 채우도록 가운데 기준으로 자르는 UV(사진 원본 크기로 계산 — 2의 거듭제곱으로 늘어난 텍스처 크기가 아니라).
    private static Rect TutCoverUv(float aspect)
    {
        float src = 16f / 9f;
        var importer = AssetImporter.GetAtPath(TutorialPhotoPath("cover")) as TextureImporter;
        if (importer != null)
        {
            importer.GetSourceTextureWidthAndHeight(out int w, out int h);
            if (w > 0 && h > 0) { src = (float)w / h; }
        }
        if (src > aspect) { float u = aspect / src; return new Rect((1f - u) * 0.5f, 0f, u, 1f); }
        float v = src / aspect;
        return new Rect(0f, (1f - v) * 0.5f, 1f, v);
    }

    /// edgeY(페이지 가장자리)에서 안쪽으로 length만큼(+ = 위로, - = 아래로) 검은 띠를 steps장 겹쳐 가장자리 maxAlpha → 안쪽 0 그라데이션을 만든다.
    private static void TutShade(RectTransform p, string name, float edgeY, float length, float maxAlpha, int steps)
    {
        float step = Mathf.Abs(length) / steps;
        float dir = Mathf.Sign(length);
        for (int i = 0; i < steps; i++)
        {
            // 띠 i는 가장자리에서 (i+1)*step까지 덮는다 — 겹친 수가 가장자리일수록 많아 진하다
            float len = (i + 1) * step;
            float a = 1f - Mathf.Pow(1f - maxAlpha, 1f / steps);
            MakeUiBox(p, $"{name}{i}", new Vector2(0f, edgeY + dir * len * 0.5f), new Vector2(TutW, len), new Color(0.012f, 0.03f, 0.02f, a));
        }
    }

    // 2 출격 방법: 4단계 + 안내
    private static void BuildTutPage2(RectTransform p, TMP_FontAsset font)
    {
        for (int i = 0; i < 4; i++)
        {
            float y = 300f - i * 115f;
            TextMeshProUGUI n = MakeUiText(p, $"Num{i + 1}", new Vector2(-730f, y), new Vector2(60f, 70f), 46f, font, (i + 1).ToString());
            n.color = TutBright;
            TutText(p, $"tut.p2.s{i + 1}.label", new Vector2(-570f, y), new Vector2(200f, 70f), 46f, font, new Color(0.94f, 1f, 0.96f, 1f), TextAlignmentOptions.Left).fontStyle = FontStyles.Bold;
            TutText(p, $"tut.p2.s{i + 1}.text", new Vector2(150f, y), new Vector2(1220f, 70f), 42f, font, TutBody, TextAlignmentOptions.Left);
        }
        TutText(p, "tut.p2.tip", new Vector2(0f, -195f), new Vector2(1520f, 60f), 36f, font, TutDim, TextAlignmentOptions.Left);
        TutText(p, "tut.p2.tip2", new Vector2(0f, -255f), new Vector2(1520f, 60f), 36f, font, TutDim, TextAlignmentOptions.Left);
    }

    // 3 조종 방법: 데스크톱 | VR 두 칸 + 아래 다섯 줄
    private static void BuildTutPage3(RectTransform p, TMP_FontAsset font)
    {
        TutText(p, "tut.p3.desktop", new Vector2(-390f, 355f), new Vector2(740f, 50f), 34f, font, TutDim, TextAlignmentOptions.Left);
        TutText(p, "tut.p3.vr", new Vector2(400f, 355f), new Vector2(740f, 50f), 34f, font, TutDim, TextAlignmentOptions.Left);
        // 데스크톱 9줄(6-311 — 기어 G · 플랩 F · 브레이크 B를 더함) · VR 7줄: 간격 47 → 40, 글자 37/35 → 34/33, 아래 구분선 y 2 → -40, 아래 네 줄도 그만큼 내린다
        for (int i = 0; i < 9; i++)
        {
            float y = 305f - i * 40f;
            TutText(p, $"tut.p3.d{i + 1}", new Vector2(-390f, y), new Vector2(740f, 46f), 34f, font, TutBody, TextAlignmentOptions.Left);
            if (i < 7) { TutText(p, $"tut.p3.v{i + 1}", new Vector2(400f, y), new Vector2(740f, 46f), 33f, font, TutBody, TextAlignmentOptions.Left); }
        }
        MakeUiBox(p, "Divider", new Vector2(0f, -40f), new Vector2(1520f, 3f), TutLine);
        float[] ys = { -95f, -172f, -252f, -332f };
        float[] hs = { 92f, 54f, 92f, 54f };
        for (int i = 0; i < ys.Length; i++)
        {
            TutText(p, $"tut.p3.n{i + 1}", new Vector2(0f, ys[i]), new Vector2(1520f, hs[i]), 33f, font, TutBody, TextAlignmentOptions.Left, hs[i] > 60f);
        }
    }

    // 4 크레딧과 강화
    private static void BuildTutPage4(RectTransform p, TMP_FontAsset font)
    {
        // 5 · 6줄(6-355): 조종사 레벨 · 이름표, 조종사 기록판 · 칭호 — 두세 줄까지 들어가게 높게
        string[] marks = { "+", "-", "•", "•", "★", "★" };
        float[] ys = { 330f, 240f, 135f, 15f, -110f, -270f };   // 6줄 아래끝(-365)이 구분선(-385) 위
        for (int i = 0; i < marks.Length; i++)
        {
            bool tall = i == 2 || i >= 4;
            float h = i >= 4 ? (i == 5 ? 190f : 130f) : (tall ? 120f : 64f);
            TextMeshProUGUI m = MakeUiText(p, $"Mark{i + 1}", new Vector2(-730f, ys[i] + (tall ? h * 0.5f - 32f : 2f)), new Vector2(60f, 60f), 44f, font, marks[i]);
            m.color = TutBright;
            TutText(p, $"tut.p4.r{i + 1}", new Vector2(70f, ys[i]), new Vector2(1380f, h), 40f, font, TutBody, TextAlignmentOptions.Left, tall);
        }
    }

    // 5 CIC 작전 지원(6-279): 기체 꾸미기 쪽과 같은 짜임 — 왼쪽 CIC 작전 테이블 · 도구 패널 사진(tut_cicops.png) + 아래 안내, 오른쪽 항목 4개
    private static void BuildTutPageCic(RectTransform p, TMP_FontAsset font) { BuildTutPagePhotoItems(p, font, "tut.pk", "cicops"); }

    // 6 후방석(6-366 · F-14 함께 6-439): 왼쪽 후방석 시점 사진(tut_wso.png — 플레이 중 후방석에 앉아 찍은 것) + 아래 안내, 오른쪽 항목 4개(5쪽과 같은 짜임)
    private static void BuildTutPageWso(RectTransform p, TMP_FontAsset font) { BuildTutPagePhotoItems(p, font, "tut.pw", "wso"); }

    // 6 기체 꾸미기(사용자 요청): 왼쪽 격납고 꾸미기 코너 사진(tut_custom.png) + 아래 안내, 오른쪽 항목 4개(굵은 이름 + 설명)
    private static void BuildTutPageCustom(RectTransform p, TMP_FontAsset font) { BuildTutPagePhotoItems(p, font, "tut.pc", "custom"); }

    /// 사진 하나 + 위치 이름표 + 아래 안내, 오른쪽 항목 4개(키: {prefix}.where · .note · .i1~4.title/body).
    private static void BuildTutPagePhotoItems(RectTransform p, TMP_FontAsset font, string prefix, string photo)
    {
        Vector2 photoPos = new Vector2(-385f, 150f);
        Vector2 photoSize = new Vector2(690f, 388f);
        MakeUiBox(p, $"Frame_{photo}", photoPos, photoSize + new Vector2(6f, 6f), new Color(0.45f, 1f, 0.6f, 0.95f));
        TutPhoto(p, $"Photo_{photo}", photo, photoPos, photoSize);
        Vector2 tag = photoPos + new Vector2(0f, -photoSize.y * 0.5f + 24f);
        MakeUiBox(p, $"TagPlate_{photo}", tag, new Vector2(photoSize.x, 48f), new Color(0f, 0f, 0f, 0.72f));
        TutText(p, $"{prefix}.where", tag + new Vector2(6f, 0f), new Vector2(photoSize.x - 24f, 48f), 28f, font, new Color(0.94f, 1f, 0.96f, 1f), TextAlignmentOptions.Left).fontStyle = FontStyles.Bold;
        TutText(p, $"{prefix}.note", new Vector2(-385f, -190f), new Vector2(690f, 200f), 30f, font, TutDim, TextAlignmentOptions.TopLeft, true);
        for (int i = 0; i < 4; i++)
        {
            float y = 335f - i * 178f;
            MakeUiBox(p, $"ItemLine{i + 1}", new Vector2(398f, y + 30f), new Vector2(720f, 3f), TutLine);
            TutText(p, $"{prefix}.i{i + 1}.title", new Vector2(398f, y), new Vector2(720f, 50f), 36f, font, TutBright, TextAlignmentOptions.Left).fontStyle = FontStyles.Bold;
            TutText(p, $"{prefix}.i{i + 1}.body", new Vector2(398f, y - 82f), new Vector2(720f, 112f), 28f, font, TutBody, TextAlignmentOptions.TopLeft, true);
        }
    }

    // 7 자유 비행: 2쪽(출격 방법)처럼 번호 단계 4개 + 아래 안내 두 줄. 단계 설명이 두 줄까지 들어가게 줄바꿈
    private static void BuildTutPageFree(RectTransform p, TMP_FontAsset font)
    {
        for (int i = 0; i < 4; i++)
        {
            float y = 310f - i * 130f;
            TextMeshProUGUI n = MakeUiText(p, $"Num{i + 1}", new Vector2(-730f, y), new Vector2(60f, 70f), 46f, font, (i + 1).ToString());
            n.color = TutBright;
            TutText(p, $"tut.pf.s{i + 1}.label", new Vector2(-570f, y), new Vector2(200f, 70f), 44f, font, new Color(0.94f, 1f, 0.96f, 1f), TextAlignmentOptions.Left).fontStyle = FontStyles.Bold;
            TutText(p, $"tut.pf.s{i + 1}.text", new Vector2(150f, y), new Vector2(1220f, 112f), 34f, font, TutBody, TextAlignmentOptions.Left, true);
        }
        TutText(p, "tut.pf.tip", new Vector2(0f, -235f), new Vector2(1520f, 56f), 34f, font, TutDim, TextAlignmentOptions.Left);
        TutText(p, "tut.pf.tip2", new Vector2(0f, -295f), new Vector2(1520f, 56f), 34f, font, TutDim, TextAlignmentOptions.Left);
    }

    // 8 BGM(6-220): 왼쪽 사진 둘(브리핑실 BGM 패널 tut_bgm.png · 선원실 TV와 셋톱박스 tut_video.png) + 아래 안내, 오른쪽 항목 4개(5쪽과 같은 짜임)
    private static void BuildTutPageBgm(RectTransform p, TMP_FontAsset font)
    {
        Vector2 size = new Vector2(338f, 254f);
        string[] ids = { "bgm", "video" };
        Vector2[] pos = { new Vector2(-560f, 205f), new Vector2(-210f, 205f) };
        for (int i = 0; i < 2; i++)
        {
            MakeUiBox(p, $"Frame_{ids[i]}", pos[i], size + new Vector2(6f, 6f), new Color(0.45f, 1f, 0.6f, 0.95f));
            TutPhoto(p, $"Photo_{ids[i]}", ids[i], pos[i], size);
            Vector2 tag = pos[i] + new Vector2(0f, -size.y * 0.5f + 22f);
            MakeUiBox(p, $"TagPlate_{ids[i]}", tag, new Vector2(size.x, 44f), new Color(0f, 0f, 0f, 0.72f));
            TutText(p, $"tut.pb.where{i + 1}", tag + new Vector2(4f, 0f), new Vector2(size.x - 16f, 44f), 24f, font, new Color(0.94f, 1f, 0.96f, 1f), TextAlignmentOptions.Left).fontStyle = FontStyles.Bold;
        }
        TutText(p, "tut.pb.note", new Vector2(-385f, -110f), new Vector2(690f, 200f), 30f, font, TutDim, TextAlignmentOptions.TopLeft, true);
        for (int i = 0; i < 4; i++)
        {
            float y = 335f - i * 178f;
            MakeUiBox(p, $"ItemLine{i + 1}", new Vector2(398f, y + 30f), new Vector2(720f, 3f), TutLine);
            TutText(p, $"tut.pb.i{i + 1}.title", new Vector2(398f, y), new Vector2(720f, 50f), 36f, font, TutBright, TextAlignmentOptions.Left).fontStyle = FontStyles.Bold;
            TutText(p, $"tut.pb.i{i + 1}.body", new Vector2(398f, y - 82f), new Vector2(720f, 112f), 28f, font, TutBody, TextAlignmentOptions.TopLeft, true);
        }
    }

    // 9 함내 지도(예전 5쪽 — 글자 키는 tut.p5.* 그대로): 가운데 위에서 본 도면(tut_plan.png — 월드 X 오른쪽, Z 위) + 위아래 방 사진 6장, 도면의 그 자리에서 사진까지 선으로 잇는다.
    // 위 줄 = 도면 위쪽(복도 쪽) 시설, 아래 줄 = 아래쪽 시설 — 선이 엇갈리지 않게 왼쪽부터 같은 순서로 둔다.
    // 도면 범위·자리는 지금 함내 배치 기준(월드 좌표) — 배치를 옮기면 이 값과 촬영 범위·카메라 자리를 함께 고친다.
    private const float PlanCenterX = 10.5f;
    private const float PlanWidthM = 22f;     // 도면 가로(m) — 세로는 그 절반(2:1)
    private static readonly Vector2 PlanPos = new Vector2(0f, 10f);
    private const float PlanW = 800f;
    private static readonly Vector2 TutPhotoSize = new Vector2(288f, 162f);

    private static Vector2 PlanPoint(float x, float z)
    {
        float k = PlanW / PlanWidthM;
        return PlanPos + new Vector2((x - PlanCenterX) * k, z * k);
    }

    private static void BuildTutPage5(RectTransform p, TMP_FontAsset font)
    {
        RawImage plan = TutPhoto(p, "Plan", "plan", PlanPos, new Vector2(PlanW, PlanW * 0.5f));
        Color line = new Color(0.45f, 1f, 0.6f, 0.95f);
        // 사진 순서 = TutorialMapPhotos(briefing, cic, corridor, berth, hangar, deck). 도면 자리(월드 X, Z)와 사진 자리
        Vector2[] spots = { PlanPoint(3.6f, 0f), PlanPoint(10.1f, -2.0f), PlanPoint(12.5f, 3.4f), PlanPoint(17.3f, -2.2f), PlanPoint(18.1f, 3.2f), PlanPoint(20.2f, 2.2f) };
        Vector2[] photos = { new Vector2(-400f, -280f), new Vector2(0f, -280f), new Vector2(-400f, 310f), new Vector2(400f, -280f), new Vector2(0f, 310f), new Vector2(400f, 310f) };
        for (int i = 0; i < TutorialMapPhotos.Length; i++)
        {
            string id = TutorialMapPhotos[i];
            bool top = photos[i].y > 0f;
            Vector2 edge = photos[i] + new Vector2(0f, top ? -TutPhotoSize.y * 0.5f : TutPhotoSize.y * 0.5f);
            TutRoute(p, line, spots[i], edge);
            MakeUiBox(p, $"Spot_{id}", spots[i], new Vector2(18f, 18f), i == 0 ? Color.white : line);
            if (i == 0) { MakeUiBox(p, "Here", photos[i], TutPhotoSize + new Vector2(12f, 12f), Color.white); }
            else { MakeUiBox(p, $"Frame_{id}", photos[i], TutPhotoSize + new Vector2(6f, 6f), line); }
            TutPhoto(p, $"Photo_{id}", id, photos[i], TutPhotoSize);
            Vector2 tag = photos[i] + new Vector2(0f, -TutPhotoSize.y * 0.5f + 22f);
            MakeUiBox(p, $"TagPlate_{id}", tag, new Vector2(TutPhotoSize.x, 44f), new Color(0f, 0f, 0f, 0.72f));
            TutText(p, $"tut.p5.{id}", tag + new Vector2(4f, 0f), new Vector2(TutPhotoSize.x - 16f, 44f), 26f, font, new Color(0.94f, 1f, 0.96f, 1f), TextAlignmentOptions.Left).fontStyle = FontStyles.Bold;
        }
        TutText(p, "tut.p5.note", new Vector2(600f, 10f), new Vector2(320f, 200f), 28f, font, TutDim, TextAlignmentOptions.Left, true);
        plan.transform.SetAsFirstSibling();
    }

    /// 꺾인 선(UI 막대). 꺾이는 자리에 작은 사각형을 둬 이음매가 보이지 않게 한다.
    private static void TutRoute(RectTransform p, Color color, params Vector2[] pts)
    {
        for (int i = 0; i < pts.Length - 1; i++)
        {
            Vector2 a = pts[i], b = pts[i + 1];
            Vector2 d = b - a;
            Image seg = MakeUiBox(p, "Line", (a + b) * 0.5f, new Vector2(d.magnitude, 5f), color);
            seg.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        }
    }

    private static RawImage TutPhoto(RectTransform parent, string name, string photo, Vector2 pos, Vector2 size)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = 0;
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        RawImage img = go.AddComponent<RawImage>();
        img.raycastTarget = false;
        img.texture = LoadTutorialPhoto(photo);
        if (img.texture == null) { img.color = TutCard; }
        return img;
    }

    private static string TutorialPhotoPath(string id) { return $"{TutorialPhotoDir}/tut_{id}.png"; }

    private static Texture2D LoadTutorialPhoto(string id)
    {
        string path = TutorialPhotoPath(id);
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) { Debug.LogWarning($"[ACO] 튜토리얼 사진이 없습니다: {path} — Setup Check [고치기]로 찍으세요."); return null; }
        int max = id == "plan" || id == "cover" ? 2048 : 512;   // 표지는 판 크기(2.94m) 전체에 깔려 2048
        if (importer.maxTextureSize != max || !importer.mipmapEnabled || importer.textureCompression != TextureImporterCompression.CompressedHQ)
        {
            importer.textureType = TextureImporterType.Default;
            importer.maxTextureSize = max;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    public static bool TutorialPhotosExist()
    {
        foreach (string id in TutorialMapPhotos) { if (!File.Exists(TutorialPhotoPath(id))) { return false; } }
        return File.Exists(TutorialPhotoPath("plan")) && File.Exists(TutorialPhotoPath("cover")) && File.Exists(TutorialPhotoPath("custom"))
            && File.Exists(TutorialPhotoPath("bgm")) && File.Exists(TutorialPhotoPath("video")) && File.Exists(TutorialPhotoPath("cicops"));
    }

    /// 함내 도면(위에서 본 직교 촬영 — 천장 보·배관 아래에서 찍어 바닥과 가구만), 방 사진 6장, 표지가 없으면 항모 사진을 찍어 Textures/Tutorial에 저장한다.
    /// 표지는 있으면 그대로 둔다(전투 장면 스크린샷으로 바꿔 넣을 수 있게). 범위는 PlanCenterX · PlanWidthM — 함내 배치를 옮기면 고친다.
    public static void CaptureTutorialPhotos()
    {
        EnsureFolder("Assets/ACO_Addon/Textures", "Tutorial");
        TutPlanShot("plan", new Vector3(PlanCenterX, -247.9f, 0f), PlanWidthM * 0.25f);
        Vector3 hp = new Vector3(3.1f, 7.7f, -92.8f);
        Vector3 hf = new Vector3(-0.71f, 0f, -0.71f);
        TutShot("briefing", new Vector3(5.6f, -248.4f, 2.6f), new Vector3(0f, -248.9f, -0.6f), 75f, 300f);
        TutShot("cic", new Vector3(13.6f, -248.3f, 0.4f), new Vector3(8.5f, -249.3f, -3.6f), 75f, 300f);
        TutShot("corridor", new Vector3(6.8f, -248.5f, 2.7f), new Vector3(20f, -248.7f, 2.9f), 70f, 300f);
        TutShot("berth", new Vector3(14.8f, -248.4f, 0.6f), new Vector3(20.2f, -248.8f, -1.8f), 75f, 300f);
        TutShot("hangar", hp + hf * 5.5f + Vector3.up * 0.4f, hp + new Vector3(-2.5f, -0.6f, 1.2f), 75f, 300f);
        TutShot("deck", new Vector3(-15f, 32f, -120f), new Vector3(15f, 21f, 10f), 65f, 20000f);
        // 꾸미기 코너(데칼 스튜디오 · TAC 네임 패널 · 미리보기 기체) — 미리보기 기체는 스킨 메시라 구워서 찍는다(편집 중 렌더는 바꾼 메시를 무시한다)
        TutShot("custom", new Vector3(1.2f, 8.9f, -97.2f), new Vector3(-0.8f, 7.6f, -86.5f), 68f, 300f, true);
        // BGM 쪽(6-220): 브리핑실 BGM 패널(모니터) · 선원실 TV와 셋톱박스(소리 토글)
        TutShot("bgm", new Vector3(0.95f, -248.86f, 2.45f), new Vector3(0.95f, -249.05f, 3.08f), 52f, 300f);
        TutShot("video", new Vector3(19.3f, -248.95f, -1.15f), new Vector3(19.3f, -249.3f, 0.39f), 62f, 300f);
        // CIC 작전 지원 쪽(6-279): CIC 작전 테이블 동쪽 테두리의 도구 패널과 지도
        TutShot("cicops", CicOpsShotPos, CicOpsShotLook, CicOpsShotFov, 300f);
        if (!File.Exists(TutorialPhotoPath("cover"))) { TutShot("cover", new Vector3(150f, 35f, -190f), new Vector3(10f, 15f, 0f), 32f, 20000f); }
        AssetDatabase.Refresh();
        Debug.Log($"[ACO] 튜토리얼 도면·표지를 {TutorialPhotoDir}에 찍었습니다. 표지(tut_cover.png)는 전투 장면 스크린샷으로 바꿔 넣어도 됩니다 — 바꾼 뒤 튜토리얼 프리팹을 다시 만드세요.");
    }

    private static void TutPlanShot(string id, Vector3 pos, float halfHeight)
    {
        var go = new GameObject("ACO_TutorialCamera") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        cam.orthographic = true;
        cam.orthographicSize = halfHeight;
        cam.aspect = 2f;
        cam.nearClipPlane = 0.01f;
        cam.farClipPlane = 10f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.03f, 0.07f, 0.05f, 1f);
        go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(Vector3.down, Vector3.forward));
        var rt = new RenderTexture(2048, 1024, 24);
        var tex = new Texture2D(2048, 1024, TextureFormat.RGB24, false);
        try
        {
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 2048, 1024), 0, 0);
            tex.Apply();
            File.WriteAllBytes(TutorialPhotoPath(id), tex.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(go);
        }
    }

    // CIC 작전 지원 사진 자리(테이블 가운데 (10.1, -249.35, -2), 도구 패널 동쪽 테두리 (11.3, -249.2, -2)) — 테이블을 옮기면 함께 고친다
    private static readonly Vector3 CicOpsShotPos = new Vector3(12.2f, -248.62f, -1.25f);
    private static readonly Vector3 CicOpsShotLook = new Vector3(10.65f, -249.38f, -2.2f);
    private const float CicOpsShotFov = 58f;

    /// tut_cicops.png만 찍는다(다른 사진은 그대로) — Setup Check [고치기]는 전부 다시 찍는다. 지도 지형 · 커서가 보이게 플레이 중(작전 중)에 찍어 둔 것이 있다(6-279).
    public static void CaptureCicOpsPhoto()
    {
        EnsureFolder("Assets/ACO_Addon/Textures", "Tutorial");
        TutShot("cicops", CicOpsShotPos, CicOpsShotLook, CicOpsShotFov, 300f);
        AssetDatabase.Refresh();
    }

    private static void TutShot(string id, Vector3 pos, Vector3 look, float fov, float far, bool bakeSkinned = false)
    {
        // 스킨 메시를 구워 둔다(편집 중 카메라 렌더는 바꿔 끼운 SkinnedMeshRenderer 메시를 무시한다) — 카메라 300m 안의 것만
        var baked = new System.Collections.Generic.List<GameObject>();
        var hidden = new System.Collections.Generic.List<SkinnedMeshRenderer>();
        if (bakeSkinned)
        {
            foreach (SkinnedMeshRenderer smr in Object.FindObjectsOfType<SkinnedMeshRenderer>())
            {
                if (!smr.enabled || (smr.transform.position - pos).sqrMagnitude > 300f * 300f) { continue; }
                var m = new Mesh();
                smr.BakeMesh(m, true);
                var b = new GameObject("ACO_TutorialBaked") { hideFlags = HideFlags.HideAndDontSave };
                b.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
                b.AddComponent<MeshFilter>().sharedMesh = m;
                b.AddComponent<MeshRenderer>().sharedMaterials = smr.sharedMaterials;
                baked.Add(b);
                smr.enabled = false;
                hidden.Add(smr);
            }
        }
        var go = new GameObject("ACO_TutorialCamera") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = far;
        go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos));
        var rt = new RenderTexture(1280, 720, 24);
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        try
        {
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            File.WriteAllBytes(TutorialPhotoPath(id), tex.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(go);
            foreach (GameObject b in baked) { Object.DestroyImmediate(b.GetComponent<MeshFilter>().sharedMesh); Object.DestroyImmediate(b); }
            foreach (SkinnedMeshRenderer smr in hidden) { smr.enabled = true; }
        }
    }
}
