using TMPro;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDKBase;
using VRC.SDK3.UdonNetworkCalling;
using VRC.Udon.Common.Interfaces;

namespace ACO
{
    /// 자판기 음료(6-452): 복도 ACO SUPPLY 자판기 큰 화면의 [음료] 탭과 캔 12개(상품 3종 × 4)를 맡는다.
    ///  - 재고는 글로벌: 캔마다 상태(0 재고 · 1 배출구 · 2 꺼냄), 마신 모금, MMP 여부, 배출구 칸, 마지막으로 든 사람을 이 스크립트 주인이 동기화한다(Manual).
    ///    남은 수 = 그 상품의 재고 상태 캔 수. 다 나가면 그 상품 카드에 매진.
    ///  - 구매: 누른 사람 화면에서 값(후원자 = 0 CR, 그 밖 = Price CR) · 크레딧 · 매진 · 배출구 자리를 먼저 보고 주인에게 요청(NetRequest).
    ///    주인이 재고 캔 하나를 골라 배출구로 옮기고(가끔 1/MmpChance로 MMP 탄두) 모두에게 알린다(NetGranted) — 그때 산 사람 화면에서만 크레딧을 뺀다.
    ///    두 사람이 마지막 캔을 동시에 사면 주인이 먼저 받은 요청만 주고, 다른 사람은 매진(NetDenied, 크레딧 그대로).
    ///  - 캔: 들고 Use = 처음 따기(치익), 그 뒤 세 번 마시기(꿀꺽), 한 번 더 누르면 찌그러뜨림(우지직 — 2026-12-09 사용자 요청). MMP 탄두는 Use = 삐빅. 소리는 모두에게.
    ///  - 회수(주인이 1초마다): 아무도 안 든 캔이 TrayIdleSeconds(2분) 동안 그대로면, 빈 캔이면 EmptyIdleSeconds(10초) 뒤,
    ///    마지막으로 든 사람이 인스턴스를 나갔으면 바로, 조종석에서 놓으면 바로, 자판기보다 FallDepth 아래로 떨어지면 바로 재고로 돌아간다.
    ///  - 1초 틱은 가볍게(6-454): 회수 검사는 나온 캔이 있을 때만(주인), 화면은 바뀐 것(후원 여부 · 크레딧 · 불러오기 · 안내 글 만료)이 있을 때만 다시 그린다.
    ///    재고 · 캔 변화는 그 자리(요청 · 회수 · 동기화 받음)에서 바로 다시 그린다.
    ///  - 버튼은 ACO_SupporterButton(Index 10 + 상품) → ACO_SupporterBoard.Press → Buy. 네트워크 호출은 무시한다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class ACO_VendingDrinks : UdonSharpBehaviour
    {
        public const int PRODUCTS = 3;
        public const int STOCK = 4;                 // 상품마다 캔 수
        public const int TOTAL = PRODUCTS * STOCK;
        public const int SIP_SEALED = 0;
        public const int SIP_OPEN = 1;
        public const int SIP_DRAINED = 4;           // 딴 뒤 세 모금(다 마심 — 아직 캔 모양)
        public const int SIP_EMPTY = 5;             // 한 번 더 Use = 찌그러뜨림
        private const int ST_STOCK = 0;
        private const int ST_TRAY = 1;
        private const int ST_OUT = 2;
        private const int DENY_SOLDOUT = 1;
        private const int DENY_TRAY = 2;

        [Header("값")]
        public int Price = 1000;
        [Tooltip("MMP 탄두가 나올 확률 = 1 / MmpChance (0이면 안 나옴)")]
        public int MmpChance = 50;
        public float TrayIdleSeconds = 120f;
        public float EmptyIdleSeconds = 10f;
        public float ReplyTimeout = 6f;
        public float MessageSeconds = 6f;
        public float FallDepth = 60f;

        [Header("참조 (Bake가 넣는다)")]
        public ACO_SupporterBoard Board;
        public ACO_PlayerProgress Progress;
        [Tooltip("음료 효과(6-455, 로컬) — 세 모금째를 마신 사람 화면에서 시작")]
        public ACO_DrinkEffects Effects;
        public ACO_Localization Loc;

        [Header("캔 (프리팹 빌더가 채운다 — 캔 i의 상품 = i / STOCK)")]
        public ACO_DrinkCan[] Cans;
        public Transform[] TraySlots;
        public Transform Stash;
        public AudioSource TrayAudio;
        public AudioClip DropClip;
        public AudioClip ThudClip;
        public AudioClip OpenClip;
        public AudioClip GulpClip;
        public AudioClip CrushClip;
        public AudioClip BeepClip;

        [Header("화면 (프리팹 빌더가 채운다)")]
        public TextMeshProUGUI StatusText;
        public TextMeshProUGUI WalletText;
        public TextMeshProUGUI[] PriceTexts;
        public TextMeshProUGUI[] StockTexts;
        public TextMeshProUGUI[] BuyLabels;
        public Image[] BuyImages;
        [Tooltip("상품마다 켜진 [구매] 버튼 색(6-456 — 상품 색)")]
        public Color[] BuyColors;
        public GameObject[] SoldOut;
        [Tooltip("상품 p의 칸 k = Pips[p * STOCK + k]")]
        public Image[] Pips;

        [UdonSynced] private int[] _state = new int[TOTAL];
        [UdonSynced] private int[] _sips = new int[TOTAL];
        [UdonSynced] private bool[] _mmp = new bool[TOTAL];
        [UdonSynced] private int[] _slot = new int[TOTAL];
        [UdonSynced] private int[] _holder = new int[TOTAL];

        // 주인만: 회수 시간
        private float[] _idle = new float[TOTAL];
        private Vector3[] _lastPos = new Vector3[TOTAL];

        // 내 구매
        private int _pending = -1;          // 요청 중인 상품(-1 없음)
        private int _pendingPrice;          // 받으면 뺄 값(응답이 늦게 와도 뺀다)
        private int _pendingToken;
        private string _msg = "";
        private float _msgUntil;
        private bool _started;
        private int _outCount;              // 재고가 아닌 캔 수(0이면 주인 회수 검사를 건너뛴다)
        // 마지막으로 그린 값(1초 틱이 바뀌었는지만 본다)
        private bool _drawFree;
        private bool _drawMsg;
        private bool _drawRestored;
        private int _drawCredits = -1;

        void Start()
        {
            _started = true;
            ApplyCans();
            _Redraw();
            SendCustomEventDelayedSeconds(nameof(_Tick), 1f);
        }

        // ───────────── 구매(누른 사람) ─────────────

        /// 상품 카드 [구매]. 반환 = ACO_UiSound 종류(-1 소리 없음).
        public int Buy(int p)
        {
            if (NetworkCalling.InNetworkCall) { return -1; }
            if (p < 0 || p >= PRODUCTS) { return ACO_UiSound.KIND_DENY; }
            if (_pending >= 0) { return ACO_UiSound.KIND_DENY; }
            if (Progress == null || !Progress.IsRestored()) { Say("drinks.msg.notready", "LOADING YOUR RECORD..."); return ACO_UiSound.KIND_DENY; }
            if (CountStock(p) == 0) { Say("drinks.msg.soldout", "SOLD OUT"); return ACO_UiSound.KIND_DENY; }
            if (FreeSlot() < 0) { Say("drinks.msg.tray", "TAKE THE CANS IN THE TRAY FIRST"); return ACO_UiSound.KIND_DENY; }
            int price = IsFree() ? 0 : Price;
            if (Progress.GetCredits() < price) { Say("drinks.msg.nocr", "NOT ENOUGH CR"); return ACO_UiSound.KIND_DENY; }
            _pending = p;
            _pendingPrice = price;
            _pendingToken++;
            Say("drinks.msg.wait", "DISPENSING...");
            SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(NetRequest), p);
            SendCustomEventDelayedSeconds(nameof(_ReplyTimeout), ReplyTimeout);
            return ACO_UiSound.KIND_CONFIRM;
        }

        public void _ReplyTimeout()
        {
            _pendingToken--;
            if (_pendingToken > 0) { return; }
            _pendingToken = 0;
            if (_pending < 0) { return; }
            _pending = -1;
            Say("drinks.msg.noreply", "NO RESPONSE - TRY AGAIN");
        }

        // ───────────── 주인 ─────────────

        [NetworkCallable]
        public void NetRequest(int p)
        {
            if (!Networking.IsOwner(gameObject)) { return; }
            VRCPlayerApi caller = NetworkCalling.CallingPlayer;
            if (!Utilities.IsValid(caller) || p < 0 || p >= PRODUCTS) { return; }
            int can = -1;
            for (int i = p * STOCK; i < (p + 1) * STOCK && i < CanCount(); i++)
            {
                if (_state[i] == ST_STOCK) { can = i; break; }
            }
            if (can < 0) { SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetDenied), caller.playerId, DENY_SOLDOUT); return; }
            int slot = FreeSlot();
            if (slot < 0) { SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetDenied), caller.playerId, DENY_TRAY); return; }
            bool mmp = MmpChance > 0 && Random.Range(0, MmpChance) == 0;
            _state[can] = ST_TRAY;
            _sips[can] = SIP_SEALED;
            _mmp[can] = mmp;
            _slot[can] = slot;
            _holder[can] = caller.playerId;
            _idle[can] = 0f;
            if (Cans[can]) { Cans[can]._Place(TraySlots[slot]); _lastPos[can] = Cans[can].transform.position; }
            RequestSerialization();
            ApplyCans();
            _Redraw();
            SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetGranted), caller.playerId, can, mmp);
        }

        /// 누가 캔을 들었다: 꺼냄 상태, 마지막으로 든 사람.
        [NetworkCallable]
        public void NetHold(int can)
        {
            if (!Networking.IsOwner(gameObject) || !ValidCan(can) || _state[can] == ST_STOCK) { return; }
            VRCPlayerApi caller = NetworkCalling.CallingPlayer;
            if (!Utilities.IsValid(caller)) { return; }
            _state[can] = ST_OUT;
            _holder[can] = caller.playerId;
            _idle[can] = 0f;
            RequestSerialization();
            ApplyCans();
            _Redraw();
        }

        /// 조종석 · 후방석에서 놓은 캔: 바로 재고로.
        [NetworkCallable]
        public void NetReturn(int can)
        {
            if (!Networking.IsOwner(gameObject) || !ValidCan(can) || _state[can] == ST_STOCK) { return; }
            VRCPlayerApi caller = NetworkCalling.CallingPlayer;
            if (!Utilities.IsValid(caller) || caller.playerId != _holder[can]) { return; }
            ReturnCan(can);
        }

        public void _Tick()
        {
            SendCustomEventDelayedSeconds(nameof(_Tick), 1f);
            if (_outCount > 0 && Networking.IsOwner(gameObject)) { OwnerTick(1f); }
            if (DrawStale()) { _Redraw(); }
        }

        /// 1초 틱: 화면에 보이는 값 중 틱으로만 바뀌는 것이 바뀌었나.
        private bool DrawStale()
        {
            bool free = IsFree();
            if (free != _drawFree) { return true; }
            if ((Time.time < _msgUntil) != _drawMsg) { return true; }
            if (free || Progress == null) { return false; }
            bool restored = Progress.IsRestored();
            if (restored != _drawRestored) { return true; }
            return restored && Progress.GetCredits() != _drawCredits;
        }

        private void OwnerTick(float dt)
        {
            int n = CanCount();
            float floor = transform.position.y - FallDepth;
            for (int i = 0; i < n; i++)
            {
                if (_state[i] == ST_STOCK || !Cans[i]) { continue; }
                Vector3 pos = Cans[i].transform.position;
                bool held = Cans[i]._IsHeld();
                if (!held && !Utilities.IsValid(VRCPlayerApi.GetPlayerById(_holder[i]))) { ReturnCan(i); continue; }
                if (!held && pos.y < floor) { ReturnCan(i); continue; }
                if (held || (pos - _lastPos[i]).sqrMagnitude > 0.0025f) { _idle[i] = 0f; }
                else { _idle[i] += dt; }
                _lastPos[i] = pos;
                float limit = _state[i] == ST_OUT && _sips[i] >= SIP_EMPTY ? EmptyIdleSeconds : TrayIdleSeconds;
                if (!held && _idle[i] >= limit) { ReturnCan(i); }
            }
        }

        private void ReturnCan(int i)
        {
            if (Cans[i]) { Cans[i]._Place(Stash); }
            _state[i] = ST_STOCK;
            _sips[i] = SIP_SEALED;
            _mmp[i] = false;
            _slot[i] = -1;
            _holder[i] = 0;
            _idle[i] = 0f;
            RequestSerialization();
            ApplyCans();
            _Redraw();
        }

        public override void OnDeserialization()
        {
            ApplyCans();
            _Redraw();
        }

        // ───────────── 모두 ─────────────

        [NetworkCallable]
        public void NetGranted(int playerId, int can, bool mmp)
        {
            if (TrayAudio)
            {
                AudioClip clip = mmp ? ThudClip : DropClip;
                if (clip) { TrayAudio.PlayOneShot(clip, mmp ? 1f : 0.8f); }
            }
            VRCPlayerApi me = Networking.LocalPlayer;
            if (!Utilities.IsValid(me) || me.playerId != playerId) { return; }
            if (_pendingPrice > 0 && Progress != null) { Progress.SpendCredits(_pendingPrice); }
            _pendingPrice = 0;
            _pending = -1;
            if (mmp) { Say("drinks.msg.mmp", "...AN MMP WARHEAD?!"); }
            else { Say("drinks.msg.take", "GRAB IT FROM THE TRAY!"); }
        }

        [NetworkCallable]
        public void NetDenied(int playerId, int reason)
        {
            VRCPlayerApi me = Networking.LocalPlayer;
            if (!Utilities.IsValid(me) || me.playerId != playerId) { return; }
            _pending = -1;
            _pendingPrice = 0;
            if (reason == DENY_TRAY) { Say("drinks.msg.tray", "TAKE THE CANS IN THE TRAY FIRST"); }
            else { Say("drinks.msg.soldout", "SOLD OUT"); }
        }

        /// 한 모금 앞으로(1 = 따기, 2~4 = 마시기, 5 = 찌그러뜨리기). 든 사람이 모두에게 보낸다 — 소리는 모두, 상태는 주인이 확인하고 쓴다.
        [NetworkCallable]
        public void NetSip(int can, int step)
        {
            if (!ValidCan(can) || step < SIP_OPEN || step > SIP_EMPTY) { return; }
            ACO_DrinkCan c = Cans[can];
            if (c)
            {
                c._PlaySfx(step == SIP_OPEN ? OpenClip : (step == SIP_EMPTY ? CrushClip : GulpClip), 1f);
                if (step == SIP_OPEN) { c._PlayOpen(); }
            }
            if (!Networking.IsOwner(gameObject)) { return; }
            VRCPlayerApi caller = NetworkCalling.CallingPlayer;
            if (!Utilities.IsValid(caller) || caller.playerId != _holder[can] || _state[can] == ST_STOCK || _mmp[can]) { return; }
            if (step != _sips[can] + 1) { return; }
            _sips[can] = step;
            _idle[can] = 0f;
            RequestSerialization();
            ApplyCans();
        }

        [NetworkCallable]
        public void NetBeep(int can)
        {
            if (!ValidCan(can) || !Cans[can]) { return; }
            Cans[can]._PlaySfx(BeepClip, 0.8f);
        }

        // ───────────── 캔이 부른다(든 사람 화면) ─────────────

        public void _CanPicked(int can)
        {
            if (!ValidCan(can)) { return; }
            SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(NetHold), can);
        }

        public void _CanDroppedSeated(int can)
        {
            if (!ValidCan(can)) { return; }
            SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(NetReturn), can);
        }

        public void _CanUse(int can)
        {
            if (!ValidCan(can) || _state[can] == ST_STOCK) { return; }
            if (_mmp[can]) { SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetBeep), can); return; }
            int step = _sips[can] + 1;
            if (step > SIP_EMPTY) { return; }
            SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetSip), can, step);
            if (step == SIP_OPEN && Cans[can]) { Cans[can]._PlayOpen(); }   // 아래 ApplyCans가 딴 자세로 바로 놓기 전에
            if (step == SIP_DRAINED && Effects) { Effects._Drink(can / STOCK); }   // 음료 효과(6-455): 다 마신 사람에게만
            if (!Networking.IsOwner(gameObject))
            {
                // 내 화면은 바로(주인의 동기화가 같은 값으로 덮는다)
                _sips[can] = step;
                ApplyCans();
            }
        }

        /// 조종석 · 후방석에 앉아 있다(놓은 캔을 물리로 떨어뜨리지 않는다).
        public bool _LocalSeated()
        {
            return Progress != null && (Progress.IsPiloting() || Progress.IsRearSeated());
        }

        // ───────────── 상태 ─────────────

        private int CanCount() { return Cans == null ? 0 : Mathf.Min(Cans.Length, TOTAL); }

        private bool ValidCan(int can) { return can >= 0 && can < CanCount(); }

        public int CountStock(int p)
        {
            int n = 0;
            for (int i = p * STOCK; i < (p + 1) * STOCK && i < CanCount(); i++)
            {
                if (_state[i] == ST_STOCK) { n++; }
            }
            return n;
        }

        private int FreeSlot()
        {
            if (TraySlots == null) { return -1; }
            for (int k = 0; k < TraySlots.Length; k++)
            {
                bool used = false;
                for (int i = 0; i < CanCount(); i++)
                {
                    if (_state[i] == ST_TRAY && _slot[i] == k) { used = true; break; }
                }
                if (!used) { return k; }
            }
            return -1;
        }

        private bool IsFree()
        {
            return Board != null && Board.IsSupporter(Networking.LocalPlayer);
        }

        private void ApplyCans()
        {
            int n = CanCount();
            int outCount = 0;
            for (int i = 0; i < n; i++)
            {
                if (_state[i] != ST_STOCK) { outCount++; }
                if (!Cans[i]) { continue; }
                Cans[i]._Apply(_state[i] != ST_STOCK, _mmp[i], _sips[i]);
            }
            _outCount = outCount;
        }

        // ───────────── 화면 ─────────────

        public void LocalizationChanged() { if (_started) { _Redraw(); } }

        private void Say(string key, string english)
        {
            _msg = T(key, english);
            _msgUntil = Time.time + MessageSeconds;
            _Redraw();
        }

        public void _Redraw()
        {
            bool free = IsFree();
            _drawFree = free;
            _drawMsg = Time.time < _msgUntil;
            _drawRestored = Progress != null && Progress.IsRestored();
            _drawCredits = Progress != null ? Progress.GetCredits() : -1;
            string price = free ? "<color=#FFF2CC>" + T("drinks.free", "FREE") + "</color>" : T("drinks.price", "{0} CR").Replace("{0}", Price.ToString("N0"));
            string buy = free ? T("drinks.take", "GET") : T("drinks.buy", "BUY");
            for (int p = 0; p < PRODUCTS; p++)
            {
                int stock = CountStock(p);
                SetText(PriceTexts, p, price);
                SetText(StockTexts, p, T("drinks.stock", "LEFT {0}").Replace("{0}", stock.ToString() + "/" + STOCK.ToString()));
                SetText(BuyLabels, p, buy);
                if (SoldOut != null && p < SoldOut.Length && SoldOut[p] && SoldOut[p].activeSelf != (stock == 0)) { SoldOut[p].SetActive(stock == 0); }
                if (BuyImages != null && p < BuyImages.Length && BuyImages[p])
                {
                    // 둥근 불 들어오는 버튼(6-456): 매진 = 꺼진 회색, 후원자 = 진주색, 그 밖 = 상품 색
                    Color lit = BuyColors != null && p < BuyColors.Length ? BuyColors[p] : new Color(0.1f, 0.45f, 0.25f, 1f);
                    BuyImages[p].color = stock == 0 ? new Color(0.17f, 0.18f, 0.2f, 1f) : (free ? new Color(1f, 0.9f, 0.62f, 1f) : lit);
                    if (BuyLabels != null && p < BuyLabels.Length && BuyLabels[p]) { BuyLabels[p].color = stock == 0 ? new Color(0.42f, 0.44f, 0.48f, 1f) : new Color(0.05f, 0.05f, 0.07f, 1f); }
                }
                if (Pips != null)
                {
                    for (int k = 0; k < STOCK; k++)
                    {
                        int j = p * STOCK + k;
                        if (j < Pips.Length && Pips[j]) { Pips[j].color = k < stock ? new Color(0.45f, 1f, 0.6f, 1f) : new Color(0.2f, 0.25f, 0.3f, 1f); }
                    }
                }
            }
            if (WalletText)
            {
                string w;
                if (free) { w = "<color=#FFF2CC>" + T("drinks.wallet.free", "GUARDIAN ANGEL - DRINKS ARE FREE") + "</color>"; }
                else if (Progress == null || !Progress.IsRestored()) { w = "..."; }
                else { w = T("drinks.wallet", "YOUR CR {0}").Replace("{0}", Progress.GetCredits().ToString("N0")); }
                if (WalletText.text != w) { WalletText.text = w; }
            }
            if (StatusText)
            {
                string s = Time.time < _msgUntil ? _msg : T("drinks.pick", "CHOOSE A DRINK");
                if (StatusText.text != s) { StatusText.text = s; }
            }
        }

        private void SetText(TextMeshProUGUI[] arr, int i, string s)
        {
            if (arr == null || i >= arr.Length || !arr[i]) { return; }
            if (arr[i].text != s) { arr[i].text = s; }
        }

        private string T(string key, string english)
        {
            if (Loc == null) { return english; }
            string s = Loc.Get(key);
            return s == key ? english : s;
        }
    }
}
