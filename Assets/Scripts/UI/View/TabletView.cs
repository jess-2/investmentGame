// 태블릿형 게임 화면(REQ-018). 배치는 팀 스케치 기준:
//  - 위 가장자리: 없음(아이템이 기획에서 빠져 상점 열기를 제거)
//  - 왼쪽 가장자리: 매수 창으로 넘김 / 오른쪽 가장자리: 정보 구매 창으로 넘김
//  - 튜토리얼은 방 생성 전 화면에서 실행
//  - 상단 중앙: 전광판 주요 알림(5초 표시 후 사라짐)
//  - 왼쪽 열: 1~4등 칸. 마우스를 올리면 그 플레이어의 이번 턴 수익률·누적 손익·추이(주변 암전)
//  - 상단 오른쪽: 남은 시간 / 오른쪽: 완료 버튼 / 오른쪽 아래: 내 능력 상태 카드
// 화면은 저장소(ClientStateStore) 값만 표시하고, 버튼은 GameClientController로 의도만 보낸다.
using System;
using System.Collections.Generic;
using System.Linq;
using BlackWhale.Shared;
using BlackWhale.UI.Presentation;
using BlackWhale.UI.State;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BlackWhale.UI.View
{
    public sealed class TabletView : MonoBehaviour
    {
        private const float EdgeSize = 34f;
        private const float BannerSeconds = 5f;
        private const float LeftEdge = 164f; // 왼쪽 플레이어 열 오른쪽 끝(창 내용이 시작하는 x)

        private GameClientController _c;
        private LobbyActions _lobby;
        private ProgressionPanel _features;
        private GameSettingsPanel _settings;
        private Text _abilityLabel, _abilityTitle;
        private ClientStateStore Store => _c.Store;

        public RectTransform Root { get; private set; }
        public RectTransform ScreenRect { get; private set; }
        public Func<float> TimeSource;
        private float UiTime => TimeSource?.Invoke() ?? Time.realtimeSinceStartup;

        // 페이지
        private RectTransform _pager;
        private RectTransform _pageViewport, _rightColumn, _timerBox, _ownAugmentPanel;
        private float _pageT, _pageTarget;
        private Button _augmentBack;
        private InvestmentPage _investmentPage;
        private InfoPurchasePage _infoPage;
        private Text _pageHint;

        // 전광판
        private CanvasGroup _bannerGroup;
        private Text _bannerText;
        private Image _bannerLine, _turnNoticeLine;
        private RectTransform _augmentList;
        private string _augmentKey;
        private AugmentReadyFx _augmentFx;
        private readonly HashSet<string> _readyAugmentKeys = new HashSet<string>();
        private readonly HashSet<string> _failedAugmentKeys = new HashSet<string>();
        private string _augmentReadyScope = "";

        /// <summary>글자 폭만큼의 밑줄을 영역 아래 가운데에 맞춘다.</summary>
        private static void FitUnderline(Image line, Text text)
        {
            if (line == null || text == null) return;
            var rt = line.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0); rt.pivot = new Vector2(0.5f, 0);
            float max = ((RectTransform)line.transform.parent).rect.width - 24f;
            float w = text.preferredWidth;
            rt.sizeDelta = new Vector2(Mathf.Clamp(w, 8f, max > 8f ? max : w), 1.5f);
            rt.anchoredPosition = new Vector2(0, 2f);
        }
        /// <summary>도트 테마: 알림 글자 크기에 맞춰 자주색 상자(테두리 포함)를 가운데에 맞춘다.</summary>
        private static void FitBox(RectTransform box, Text text, float minWidth = 120f)
        {
            if (box == null || text == null) return;
            float max = ((RectTransform)box.parent).rect.width;
            float w = Mathf.Clamp(text.preferredWidth + 48f, minWidth, max > minWidth ? max : minWidth);
            box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f); box.pivot = new Vector2(0.5f, 0.5f);
            box.anchoredPosition = Vector2.zero;
            box.sizeDelta = new Vector2(w, Mathf.Max(40f, text.preferredHeight + 18f));
        }

        /// <summary>도트 테마 패널: 황토 테두리 + 갈색 바탕(테두리 두께 2px). 반환 = 안쪽.</summary>
        internal static RectTransform PixelPanel(Transform parent, string name, Color border, Color fill, out Image frame, bool raycast = false)
        {
            frame = UiKit.Panel(parent, name, border, rounded: true, raycast: raycast);
            var body = UiKit.Panel(frame.transform, "Fill", fill, rounded: true);
            UiKit.Stretch(body.rectTransform, 2, 2, 2, 2);
            return body.rectTransform;
        }
        private RectTransform _bannerBox, _turnNoticeBox;
        private Image _timerBar;
        private float _timerMax; private string _timerKey;
        private int _lastTimerSecond = -1;
        private readonly Queue<string> _bannerQueue = new Queue<string>();
        // [실험] 교환 턴 안내 띠: 일반 전광판이 비어 있을 때 같은 자리에 항상 보인다.
        private CanvasGroup _swapGroup;
        private Text _swapText;
        private Image _swapLine;
        private const string SwapColor = "#FF6B6B";
        private float _bannerLeft;

        // 순위
        private readonly List<RankSlot> _slots = new List<RankSlot>();
        private Text _turnLabel;

        // 타이머
        private readonly PhaseClock _clock = new PhaseClock();
        private UrgencyEdges _urgency;
        private readonly Dictionary<string, long> _fxAssets = new Dictionary<string, long>(); // 정산 연출용 직전 총자산
        private readonly Dictionary<string, int> _fxRanks = new Dictionary<string, int>();    // 역전 판단용 직전 순위
        private string _clockKey = "";
        private PublicState _renderedPublic;
        private PlayerView _renderedView;
        private int _viewRefreshTurn;
        private float _missingViewSince = -1;
        private Text _timerText;
        private RectTransform _turnHighlight, _turnNotice;
        private Text _turnNoticeText;
        private Image _turnNoticeBackground;
        private string _lastPublicSelector = "";
        // [실험] 풀베팅 알림: 이번 턴에 본 레버리지·청산 수, 일차 알림 대신 보여 줄 남은 횟수
        private string _leverageKey = "";
        private int _lastLeverageCount, _lastLiquidationCount, _leverageAlertDays;
        private string _leverageAlert = "";
        private Button _doneButton;
        private Button _developerTimer, _developerPrevious, _developerReset;
        private RectTransform _chatPanel, _chatInputRow;
        private Button _chatPromptBar;
        private InputField _chatInput;
        private Text _chatLogText;
        private bool _chatOpen;
        private string _chatImeBaseText = "";
        private string _chatImeComposition = "";
        private int _chatImeCaret;
        private int _chatImeFrame = -100;
        private int _chatClosedFrame = -100;
        private readonly Dictionary<string, SpeechBubbleFx> _chatBubbles = new Dictionary<string, SpeechBubbleFx>();
        private string _lastLeaderId = "";
        private Button _pauseButton;
        private RectTransform _pauseOverlay;

        // 오버레이
        private Image _dim;
        private RectTransform _popup;
        private string _popupPlayerId;
        private RectTransform _popupAnchor;

        // 알림 감지용 이전 값
        private string _lastPhaseKey = "";
        private float _phaseEnteredAt = -10f;
        private int? _lastDay;
        private int _lastCoins = -1;
        private int _lastActiveShares;
        private bool _hasActiveShares;
        private int _lastMoneyDay = -1;
        private long _lastMoneyTotal;     // 실시간 매매: 마지막으로 돈 효과를 계산한 일차
        private RectTransform _edgeFxLayer; // 화면 가장자리까지 덮는 효과층(손실 시 빨간 가장자리)
        private bool _lastLocked;
        private int _lastBoardTurn = -1;
        private string _lastSelector = "";

        public static TabletView Create(RectTransform parent, GameClientController controller, LobbyActions lobby = null, Func<float> timeSource = null)
        {
            var root = UiKit.Rect(parent, "TabletView");
            UiKit.Stretch(root);
            var view = root.gameObject.AddComponent<TabletView>();
            view._lobby = lobby;
            view.TimeSource = timeSource;
            view.Init(root, controller);
            return view;
        }

        private void Init(RectTransform root, GameClientController controller)
        {
            _c = controller;
            Root = root;
            Build();
            Store.Changed += Refresh;
            Store.ErrorReceived += OnError;
            Store.AutomaticActionReceived += OnAutomatic;
            Store.ChatReceived += OnChatReceived;
            Refresh();
        }

        private void OnDestroy()
        {
            if (_c == null) return;
            Store.Changed -= Refresh;
            Store.ErrorReceived -= OnError;
            Store.AutomaticActionReceived -= OnAutomatic;
            Store.ChatReceived -= OnChatReceived;
        }

        private void OnChatReceived(ChatMessage msg)
        {
            if (msg == null || string.IsNullOrEmpty(msg.text)) return;
            string pid = msg.playerId;
            if (!string.IsNullOrEmpty(pid) && FxLayer != null)
            {
                if (_chatBubbles.TryGetValue(pid, out var prev) && prev != null) Destroy(prev.gameObject);
                _chatBubbles[pid] = SpeechBubbleFx.Spawn(FxLayer, () => FindSlotRect(pid), msg.text, Palette.Player(pid));
            }
            RefreshChatLog();
            UiSound.Play(UiSound.Kind.Click);
        }

        private RectTransform FindSlotRect(string playerId)
            => _slots.FirstOrDefault(s => s.PlayerId == playerId)?.Rect;

        private void RefreshChatLog()
        {
            if (_chatLogText == null) return;
            var list = Store.RecentChats;
            if (list == null || list.Count == 0)
            {
                _chatLogText.text = "<color=#8E7A5B>Enter를 눌러\n견제 채팅을 보내보세요</color>";
                return;
            }
            var lines = list.Skip(Math.Max(0, list.Count - 10)).Select(m =>
            {
                string hex = ColorUtility.ToHtmlStringRGB(Palette.Player(m.playerId));
                string who = LiveScreenModels.Name(Store.Public, m.playerId);
                return "<color=#" + hex + "><b>" + who + "</b></color> " + LiveScreenModels.Safe(m.text);
            });
            _chatLogText.text = string.Join("\n", lines);
        }

        // ------------------------------------------------------------------
        // 구성
        // ------------------------------------------------------------------

        private void Build()
        {
            var bg = UiKit.Panel(Root, "Background", Palette.Background);
            UiKit.Stretch(bg.rectTransform);
            PixelBackdrop.Create(bg.transform); // 도트 글리치 배경 효과
            PixelClickSparks.Attach(Root);      // 클릭할 때 도트 파편

            BuildEdges();

            var bezel = UiKit.Panel(Root, "Bezel", Color.clear, rounded: true); // 도트 테마: 바탕 효과가 보이게 투명
            UiKit.Stretch(bezel.rectTransform, EdgeSize + 8, EdgeSize + 4, EdgeSize + 8, EdgeSize + 4);
            var screen = UiKit.Panel(bezel.transform, "Screen", Color.clear, rounded: true);
            UiKit.Stretch(screen.rectTransform, 12, 12, 12, 12);
            ScreenRect = screen.rectTransform;

            BuildRankColumn();
            BuildPages();
            BuildRightColumn();
            BuildTimer();
            BuildBanner();
            BuildSwapRibbon();
            BuildDrawButton();
            _urgency = null; // 주변 테두리 효과(마감 10초 전 붉은 가장자리)는 쓰지 않음
            BuildOverlays();
            BuildTurnIndicator();
            _features = ProgressionPanel.Create(Root, _c, _lobby);
            BuildPauseControls();
            if (_lobby?.Leave != null)
            {
                var leave = UiKit.Button(Root, "방 나가기", 12, Palette.Card, Palette.Text, _lobby.Leave);
                leave.name = "LeaveRoom";
                UiKit.Place((RectTransform)leave.transform, Vector2.zero, Vector2.zero, new Vector2(42, 2), new Vector2(100, 30));
            }
            // 결과 발표·정산 카드·역전 연출 전용 맨 위 레이어.
            // 결과 단계에서는 '전광판' 창(ProgressionPanel)이 자동으로 열려 화면 전체를 덮기 때문에, 연출을 화면(Screen) 안에 그리면 그 창 뒤에 가려진다.
            _fxLayer = UiKit.Rect(Root, "ResultFxLayer");
            UiKit.Stretch(_fxLayer, EdgeSize + 20, EdgeSize + 16, EdgeSize + 20, EdgeSize + 16);
            var settingsLayer = UiKit.Rect(Root, "SettingsLayer");
            UiKit.Stretch(settingsLayer);
            var settingsCanvas = settingsLayer.gameObject.AddComponent<Canvas>();
            settingsCanvas.overrideSorting = true;
            settingsCanvas.sortingOrder = 1000;
            settingsLayer.gameObject.AddComponent<GraphicRaycaster>();
            var settingsButton = GameSettingsPanel.CreateSettingsButton(settingsLayer, () =>
            {
                if (_settings != null) return;
                _settings = GameSettingsPanel.Create(settingsLayer, () => _settings = null, gameContinues: true);
            });
            UiKit.Place((RectTransform)settingsButton.transform, Vector2.one, Vector2.one, new Vector2(-8, -4), new Vector2(32, 32));
        }

        private RectTransform _fxLayer;
        /// <summary>연출을 그릴 곳: 항상 모든 창보다 위(맨 마지막 자식).</summary>
        /// <summary>화면 가장자리까지 꽉 차는 효과층(띠가 양옆에서 끊기지 않게).</summary>
        private RectTransform FullFxLayer
        {
            get
            {
                if (_edgeFxLayer == null) { _edgeFxLayer = UiKit.Rect(Root, "EdgeFxLayer"); UiKit.Stretch(_edgeFxLayer); }
                _edgeFxLayer.SetAsLastSibling();
                return _edgeFxLayer;
            }
        }

        private RectTransform FxLayer
        {
            get
            {
                if (_fxLayer == null) return ScreenRect;
                _fxLayer.SetAsLastSibling();
                return _fxLayer;
            }
        }

        /// <summary>
        /// 실시간 매매 중 수익·손실 연출은 화면 전체 흔들림/화살표 대신
        /// 각 기업 카드의 연속 수익·손실 테두리 하이라이팅(CardStreakFx)으로 표시한다.
        /// (공격 증강 피격 연출인 DetectSnipe의 MoneyFx.Loss는 그대로 유지한다.)
        /// </summary>
        public const double BigMovePercent = 2.0;
        private void DetectMoneyChange(PublicState s, PlayerView v)
        {
            if (s == null || !s.stockSystem || s.phase != Protocol.Investment || v.portfolio?.holdings == null) { _lastMoneyDay = -1; return; }
            int day = v.portfolio.processedDay;
            long total = s.liveAssets?.FirstOrDefault(a => a.playerId == SwapRules.ActingAccount(s, _c.LocalPlayerId))?.totalAssets ?? 0;
            _lastMoneyTotal = total;
            _lastMoneyDay = day;
        }

        private void BuildEdges()
        {
            Edge("Edge_Left", 0, 0, 0, 1, new Vector2(0, EdgeSize), new Vector2(EdgeSize, -EdgeSize), "매수 창으로", () => ShowPage(0));
            Edge("Edge_Right", 1, 0, 1, 1, new Vector2(-EdgeSize, EdgeSize), new Vector2(0, -EdgeSize), "정보 구매 창으로", () => ShowPage(1));
        }

        private void BuildPauseControls()
        {
            _pauseOverlay = UiKit.Panel(Root, "GamePausedOverlay", new Color(0f, 0f, 0f, .85f), raycast: true).rectTransform;
            UiKit.Stretch(_pauseOverlay, 42, 40, 42, 40);
            var boxFrame = UiKit.Panel(_pauseOverlay, "PauseMessage", Palette.CardBorder, rounded: true).rectTransform;
            UiKit.Place(boxFrame, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(480, 180));
            var box = UiKit.Panel(boxFrame, "Fill", Palette.Card, rounded: true).rectTransform; UiKit.Stretch(box, 2, 2, 2, 2);
            var message = UiKit.Label(box, "<b>게임 일시정지</b>\n\n모든 참가자의 타이머와 게임 진행이 멈췄습니다.\n방장이 재개하면 이어서 진행합니다.", 17, Palette.Text);
            UiKit.Stretch(message.rectTransform, 16, 12, 16, 60);
            if (_c.IsHost && _lobby?.SetPaused != null)
            {
                var resume = UiKit.Button(box, "게임 재개", 15, Palette.Accent, Color.white, () => _lobby.SetPaused(false));
                resume.name = "ResumeGame";
                UiKit.Place((RectTransform)resume.transform, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 14), new Vector2(160, 34));
                _pauseButton = UiKit.Button(Root, "일시정지", 12, Palette.Card, Palette.Text, () => _lobby.SetPaused(!Store.Public.paused));
                _pauseButton.name = "PauseGame";
                UiKit.Place((RectTransform)_pauseButton.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(42, -3), new Vector2(100, 30));
            }
            _pauseOverlay.gameObject.SetActive(false);
        }

        private void Edge(string name, float aMinX, float aMinY, float aMaxX, float aMaxY,
            Vector2 offMin, Vector2 offMax, string purpose, System.Action onClick)
        {
            // 보이지 않는 클릭 영역. 색은 투명(알파 0)이지만 raycastTarget이 켜져 있어 클릭을 받는다.
            var img = UiKit.Panel(Root, name, Color.clear, raycast: true);
            var rt = img.rectTransform;
            rt.anchorMin = new Vector2(aMinX, aMinY);
            rt.anchorMax = new Vector2(aMaxX, aMaxY);
            rt.offsetMin = offMin;
            rt.offsetMax = offMax;
            UiKit.Click(img.gameObject, onClick);
        }

        private void BuildRankColumn()
        {
            var col = UiKit.Rect(ScreenRect, "RankColumn");
            col.anchorMin = new Vector2(0, 0);
            col.anchorMax = new Vector2(0, 1);
            col.pivot = new Vector2(0, 1);
            col.offsetMin = new Vector2(12, 12);
            col.offsetMax = new Vector2(152, -12); // 도트 테마: 레퍼런스처럼 넓은 플레이어 칸

            // 턴 표시: 베이지 상자 + 진한 갈색 굵은 글자(도트 테마)
            var turnInner = PixelPanel(col, "TurnBox", new Color32(0x5A, 0x43, 0x26, 0xFF), Palette.Accent, out var turnFrame);
            UiKit.Place(turnFrame.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -2), new Vector2(140, 56));
            turnInner.GetComponent<Image>().sprite = UiKit.PixelBevel;
            _turnLabel = UiKit.Label(turnInner, "", 15, Palette.OnAccent, TextAnchor.MiddleCenter, FontStyle.Bold);
            UiKit.Stretch(_turnLabel.rectTransform, 2, 2, 2, 4);

            for (int i = 0; i < 4; i++)
            {
                var slot = new RankSlot(col, i, this);
                _slots.Add(slot);
            }

            // 왼쪽 플레이어 카드 맨 아래 빈 공간에 실시간 채팅 · 퀵 리액션 배치
            BuildChatPanel(col);

            var sep = UiKit.Panel(ScreenRect, "Separator", Color.clear); // 도트 테마: 구분선 없음(칸마다 테두리)
            sep.rectTransform.anchorMin = new Vector2(0, 0);
            sep.rectTransform.anchorMax = new Vector2(0, 1);
            sep.rectTransform.offsetMin = new Vector2(158, 16);
            sep.rectTransform.offsetMax = new Vector2(159, -16);
        }

        private void BuildPages()
        {
            var viewport = UiKit.Rect(ScreenRect, "PageViewport");
            _pageViewport = viewport;
            UiKit.Stretch(viewport, LeftEdge, 76, 168, 10);
            viewport.gameObject.AddComponent<RectMask2D>();

            _pager = UiKit.Rect(viewport, "Pager");
            _pager.anchorMin = new Vector2(0, 0);
            _pager.anchorMax = new Vector2(2, 1);
            _pager.offsetMin = Vector2.zero;
            _pager.offsetMax = Vector2.zero;

            var invest = UiKit.Rect(_pager, "Page_Investment");
            UiKit.Anchor(invest, 0, 0, 0.5f, 1, 4, 0);
            var info = UiKit.Rect(_pager, "Page_Info");
            UiKit.Anchor(info, 0.5f, 0, 1, 1, 4, 0);

            _investmentPage = new InvestmentPage(invest, _c, _lobby);
            // 기업 선택 차례의 서버 마감으로 남은 시간을 표시한다. 진행 판정은 서버.
            _investmentPage.RemainingSeconds = () => _clock.RemainingSeconds(Store.Public, UiTime);
            _investmentPage.RemainingExact = () => _clock.RemainingExact(Store.Public, UiTime);
            _infoPage = new InfoPurchasePage(info, _c, ScreenRect);
            // 진입·청산(매매) 화면에서 확대했으면, 축소할 때 다시 매매 화면으로 돌아간다.
            _investmentPage.OpenStockPlan = id => { _zoomFromTrade = true; ShowPage(1); _infoPage.OpenCompany(id); };
            // 증강 선택 중 차트 보기: 차트 창으로 넘어가고, 차트 창 아래 버튼으로 증강 선택에 돌아온다.
            _investmentPage.ShowChart = () => ShowPage(1);
            _investmentPage.ShowAlertBanner = ShowBannerAlways;
            _augmentBack = UiKit.Button(info, "◀ 증강 선택으로 돌아가기", 13, Palette.Accent, Color.white, () => ShowPage(0));
            _augmentBack.name = "AugmentBackFromChart";
            UiKit.Place((RectTransform)_augmentBack.transform, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 6), new Vector2(230, 34));
            _augmentBack.gameObject.SetActive(false);
            _infoPage.Shrunk = () => {
                bool trading = _zoomFromTrade || Store.Public?.phase == Protocol.Investment;
                _zoomFromTrade = false; if (trading) ShowPage(0);
            };

            _pageHint = UiKit.Label(ScreenRect, "", 11, Palette.SubText, TextAnchor.LowerCenter);
            _pageHint.rectTransform.anchorMin = new Vector2(0, 0);
            _pageHint.rectTransform.anchorMax = new Vector2(1, 0);
            _pageHint.rectTransform.offsetMin = new Vector2(LeftEdge, -2);
            _pageHint.rectTransform.offsetMax = new Vector2(-168, 12);
        }

        private void BuildRightColumn()
        {
            var col = UiKit.Rect(ScreenRect, "RightColumn");
            _rightColumn = col;
            col.anchorMin = new Vector2(1, 0);
            col.anchorMax = new Vector2(1, 1);
            col.pivot = new Vector2(1, 0.5f);
            col.offsetMin = new Vector2(-160, 12);
            col.offsetMax = new Vector2(-12, -76);

            _doneButton = UiKit.Button(col, "완료", 16, Palette.Accent, Color.white, OnDoneClicked);
            UiKit.Place((RectTransform)_doneButton.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -12), new Vector2(140, 44));
            _developerTimer = UiKit.Button(col, "현재 일차부터 타이머 적용", 11, Palette.AccentSoft, Palette.Accent, () => _c.DeveloperControl("DEV_TIMER"));
            _developerPrevious = UiKit.Button(col, "이전 단계", 13, Palette.AccentSoft, Palette.Accent, () => _c.DeveloperControl("DEV_PREVIOUS"));
            _developerReset = UiKit.Button(col, "현재 단계 초기화", 13, Palette.AccentSoft, Palette.Accent, () => _c.DeveloperControl("DEV_RESET"));
            _developerTimer.name = "DeveloperTimer"; _developerPrevious.name = "DeveloperPrevious"; _developerReset.name = "DeveloperReset";
            UiKit.Place((RectTransform)_developerTimer.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -100), new Vector2(146, 38));
            UiKit.Place((RectTransform)_developerPrevious.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -146), new Vector2(140, 36));
            UiKit.Place((RectTransform)_developerReset.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -190), new Vector2(140, 36));

            // 본인 직업 카드
            // 네모 칸 대신 흰 밑줄만(방송 화면 스타일). 투명 바탕은 클릭·마우스 판정용.
            // 도트 테마: 황토 테두리 카드
            var jobFill = PixelPanel(col, "OwnJob", Palette.CardBorder, Palette.Card, out var job, raycast: true);
            _ownAugmentPanel = job.rectTransform;
            // 3개 기업 진행도가 한눈에 보이고 4~5개 기업은 스크롤로 볼 수 있도록 위로 확장한다.
            UiKit.Place(job.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(12, 0), new Vector2(148, 296));
            _augmentFx = job.gameObject.AddComponent<AugmentReadyFx>();
            _augmentFx.Init(job.rectTransform, job, jobFill.GetComponent<Image>());
            var inner = UiKit.Rect(job.transform, "Inner");
            UiKit.Stretch(inner, 2, 2, 2, 4);
            // 제목은 위에 고정, 목록은 아래부터 쌓인다(새 증강이 생기면 기존 것 위에 하나씩 추가).
            _abilityTitle = UiKit.Label(inner, "", 14, Palette.Text, TextAnchor.UpperLeft, FontStyle.Bold);
            UiKit.Stretch(_abilityTitle.rectTransform, 10, 6, 4, 4);
            _abilityLabel = UiKit.Label(inner, "", 13, Palette.Text, TextAnchor.LowerLeft);
            UiKit.Stretch(_abilityLabel.rectTransform, 10, 26, 6, 4);
            // 주식 모드 증강 목록: 내 증강 제목 바로 아래부터 위에서 아래로 표시.
            var augmentViewport = UiKit.Rect(inner, "AugmentList");
            UiKit.Stretch(augmentViewport, 6, 30, 6, 8);
            _augmentList = UiKit.ScrollContent(augmentViewport, "AugmentRows");
            // 주식 모드에서는 증강 목록 스크롤 시 옆 기업 차트를 가리지 않도록 호버 팝업을 띄우지 않고 클릭으로만 상세 창을 연다.
            UiKit.Hover(job.gameObject, () => {
                if (Store.Public?.stockSystem != true) ShowAllPlayersPopup(job.rectTransform);
            }, HidePopup);
            UiKit.Click(job.gameObject, () => { HidePopup(); _features?.OpenAbility(); });
        }

        private void BuildChatPanel(RectTransform col)
        {
            var body = PixelPanel(col, "QuickChatPanel", Palette.CardBorder, Palette.Card, out var frame, raycast: true);
            _chatPanel = frame.rectTransform;
            // 4번 플레이어 카드(-354) 아래 여백을 침범 없이 채우도록 배치
            _chatPanel.anchorMin = Vector2.zero;
            _chatPanel.anchorMax = Vector2.one;
            _chatPanel.offsetMin = new Vector2(0, 0);
            _chatPanel.offsetMax = new Vector2(0, -364);

            var title = UiKit.Label(body, "채팅 · 견제", 10, Palette.Accent, TextAnchor.UpperLeft, FontStyle.Bold);
            title.rectTransform.anchorMin = new Vector2(0, 1); title.rectTransform.anchorMax = Vector2.one;
            title.rectTransform.offsetMin = new Vector2(6, -16); title.rectTransform.offsetMax = new Vector2(-6, -2);

            // 최근 채팅 로그(상단 제목과 하단 퀵버튼 사이 남은 공간을 모두 사용)
            var logBox = UiKit.Panel(body, "ChatLogBg", new Color32(0x16, 0x10, 0x0A, 0xE8), rounded: true);
            logBox.gameObject.AddComponent<RectMask2D>();
            UiKit.Stretch(logBox.rectTransform, 5, 18, 5, 76);
            _chatLogText = UiKit.Label(logBox.transform, "", 10, Palette.Text, TextAnchor.LowerLeft);
            _chatLogText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _chatLogText.verticalOverflow = VerticalWrapMode.Overflow; // RectMask2D와 함께 쓰면 새 채팅이 하단에 즉시 붙고 옛 줄이 위로 밀려남
            UiKit.Stretch(_chatLogText.rectTransform, 5, 4, 5, 4);
            RefreshChatLog();

            // 원클릭 퀵 리액션 4개(2x2, 하단 고정)
            string[] quickLabels = { "가즈아!", "매진이다!", "1등 견제!", "폭락 주의!" };
            Color[] quickColors = {
                new Color32(0x1A, 0xB3, 0x6E, 0xFF),
                new Color32(0xD6, 0x9E, 0x2E, 0xFF),
                new Color32(0xE5, 0x45, 0x52, 0xFF),
                new Color32(0xE8, 0x7A, 0x2B, 0xFF)
            };
            for (int i = 0; i < quickLabels.Length; i++)
            {
                string msg = quickLabels[i];
                var btn = UiKit.Button(body, msg, 10, Palette.AccentSoft, quickColors[i], () => _c.SendChat(msg));
                btn.name = "QuickChat_" + i;
                int colIdx = i % 2, rowIdx = i / 2;
                float x = 5 + colIdx * 64;
                float y = rowIdx == 0 ? 52f : 30f;
                UiKit.Place((RectTransform)btn.transform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(x, y), new Vector2(61, 20));
            }

            // 평소(닫힘 상태): [Enter] 채팅 버튼
            _chatPromptBar = UiKit.Button(body, "[Enter] 채팅 입력", 10, Palette.AccentSoft, Palette.SubText, OpenChatInput);
            _chatPromptBar.name = "ChatPromptBar";
            UiKit.Place((RectTransform)_chatPromptBar.transform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(5, 4), new Vector2(126, 23));

            // 열림 상태: 입력창 + 전송 버튼
            _chatInputRow = UiKit.Rect(body, "ChatInputRow");
            UiKit.Place(_chatInputRow, new Vector2(0, 0), new Vector2(0, 0), new Vector2(5, 4), new Vector2(126, 23));
            var inputBg = UiKit.Panel(_chatInputRow, "ChatInputBg", new Color32(0x1A, 0x12, 0x0C, 0xFF), rounded: true, raycast: true);
            UiKit.AddFrame(inputBg, Palette.Accent);
            UiKit.Place(inputBg.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0), new Vector2(88, 23));
            var txt = UiKit.Label(inputBg.transform, "", 10, Palette.Text, TextAnchor.MiddleLeft);
            txt.supportRichText = false;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Stretch(txt.rectTransform, 5, 2, 5, 2);
            var ph = UiKit.Label(inputBg.transform, "메시지...", 10, Palette.DisabledText, TextAnchor.MiddleLeft);
            UiKit.Stretch(ph.rectTransform, 5, 2, 5, 2);
            _chatInput = inputBg.gameObject.AddComponent<InputField>();
            _chatInput.targetGraphic = inputBg;
            _chatInput.textComponent = txt;
            _chatInput.placeholder = ph;
            _chatInput.lineType = InputField.LineType.SingleLine;
            _chatInput.characterLimit = 40;
            _chatInput.onSubmit.AddListener(_ =>
            {
                if (_chatOpen) SubmitAndCloseChat();
            });

            var sendBtn = UiKit.Button(_chatInputRow, "전송", 10, Palette.Accent, Color.white, SubmitAndCloseChat);
            sendBtn.name = "SendChatButton";
            UiKit.Place((RectTransform)sendBtn.transform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(0, 0), new Vector2(34, 23));
            _chatInputRow.gameObject.SetActive(false);
        }

        private void OpenChatInput()
        {
            if (_chatInputRow == null || _chatInput == null) return;
            _chatOpen = true;
            ClearChatImeCache();
            _chatPromptBar.gameObject.SetActive(false);
            _chatInputRow.gameObject.SetActive(true);
            _chatInput.text = "";
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(_chatInput.gameObject);
            _chatInput.Select();
            _chatInput.ActivateInputField();
        }

        private void CloseChatInput()
        {
            _chatOpen = false;
            _chatClosedFrame = Time.frameCount;
            ClearChatImeCache();
            var uiInput = GetActiveUiInput();
            if (_chatInput != null)
            {
                _chatInput.text = "";
                _chatInput.DeactivateInputField();
            }
            if (uiInput != null && !string.IsNullOrEmpty(uiInput.compositionString))
            {
                // 전송·닫기 시점의 미완성 한글 조합이 다음 채팅 입력에 남지 않도록 OS IME 조합 버퍼를 비운다
                uiInput.imeCompositionMode = IMECompositionMode.Off;
                uiInput.imeCompositionMode = IMECompositionMode.Auto;
            }
            if (_chatInputRow != null) _chatInputRow.gameObject.SetActive(false);
            if (_chatPromptBar != null) _chatPromptBar.gameObject.SetActive(true);
            if (EventSystem.current != null && _chatInput != null && EventSystem.current.currentSelectedGameObject == _chatInput.gameObject)
                EventSystem.current.SetSelectedGameObject(null);
        }

        private void SubmitAndCloseChat()
        {
            if (!_chatOpen) return;
            if (_chatInput != null)
            {
                var kb = UnityEngine.InputSystem.Keyboard.current;
                bool backspacePressed = kb != null && kb.backspaceKey.wasPressedThisFrame;
                bool canUseCached = !backspacePressed && (Time.frameCount - _chatImeFrame) <= 1;
                string composed = ResolveChatSubmissionText(
                    _chatInput.text,
                    GetActiveCompositionString(),
                    _chatInput.caretPosition,
                    _chatInput.isFocused,
                    _chatImeBaseText,
                    _chatImeComposition,
                    _chatImeCaret,
                    canUseCached);
                string text = composed.Trim();
                if (text.Length > 0) _c.SendChat(text);
            }
            CloseChatInput();
        }

        private void TrackChatIme()
        {
            if (!_chatOpen || _chatInput == null || !_chatInput.isFocused) return;
            string comp = GetActiveCompositionString();
            if (!string.IsNullOrEmpty(comp))
            {
                string raw = _chatInput.text ?? "";
                _chatImeBaseText = raw;
                _chatImeComposition = comp;
                _chatImeCaret = Mathf.Clamp(_chatInput.caretPosition - comp.Length, 0, raw.Length);
                _chatImeFrame = Time.frameCount;
            }
            else
            {
                ClearChatImeCache();
            }
        }

        private void ClearChatImeCache()
        {
            _chatImeBaseText = "";
            _chatImeComposition = "";
            _chatImeCaret = 0;
            _chatImeFrame = -100;
        }

        private static BaseInput GetActiveUiInput()
        {
            return EventSystem.current != null && EventSystem.current.currentInputModule != null
                ? EventSystem.current.currentInputModule.input
                : null;
        }

        private static string GetActiveCompositionString()
        {
            var uiInput = GetActiveUiInput();
            return uiInput != null ? (uiInput.compositionString ?? "") : "";
        }

        public static string MergeChatComposition(string committedText, string composition, int caretIndex)
        {
            string raw = committedText ?? "";
            if (string.IsNullOrEmpty(composition)) return raw;
            int pos = Mathf.Clamp(caretIndex, 0, raw.Length);
            return raw.Insert(pos, composition);
        }

        public static string ResolveChatSubmissionText(
            string currentText,
            string liveComposition,
            int caretPosition,
            bool inputFocused,
            string cachedBaseText,
            string cachedComposition,
            int cachedCaret,
            bool canUseCachedComposition)
        {
            string raw = currentText ?? "";
            if (!string.IsNullOrEmpty(liveComposition))
            {
                int caret = inputFocused
                    ? Mathf.Clamp(caretPosition - liveComposition.Length, 0, raw.Length)
                    : (!string.IsNullOrEmpty(cachedComposition) ? Mathf.Clamp(cachedCaret, 0, raw.Length) : raw.Length);
                return MergeChatComposition(raw, liveComposition, caret);
            }

            if (canUseCachedComposition
                && !string.IsNullOrEmpty(cachedComposition)
                && string.Equals(raw, cachedBaseText ?? "", StringComparison.Ordinal))
            {
                return MergeChatComposition(raw, cachedComposition, cachedCaret);
            }

            return raw;
        }

        private void HandleChatHotkeys()
        {
            if (_settings != null) return;
            if (_chatPanel == null || !_chatPanel.gameObject.activeInHierarchy) return;
            if (_chatClosedFrame == Time.frameCount) return;
            bool modalOpen = (_pauseOverlay != null && _pauseOverlay.gameObject.activeSelf)
                || (_features != null && _features.IsOpen)
                || (_infoPage != null && _infoPage.IsZoomed)
                || (_dim != null && _dim.gameObject.activeSelf);
            if (modalOpen)
            {
                if (_chatOpen) CloseChatInput();
                return;
            }
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null) return;
            if (_chatOpen && kb.escapeKey.wasPressedThisFrame)
            {
                CloseChatInput();
                return;
            }
            if (!kb.enterKey.wasPressedThisFrame && !kb.numpadEnterKey.wasPressedThisFrame) return;
            if (!_chatOpen)
            {
                // 다른 입력창(닉네임·설정 등)을 편집 중일 때는 채팅을 가로채지 않는다
                var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
                if (selected != null && selected.GetComponent<InputField>() != null) return;
                OpenChatInput();
            }
            else if (_chatInput != null && !_chatInput.isFocused && string.IsNullOrEmpty(GetActiveCompositionString()))
            {
                // 채팅창이 열린 채 다른 버튼을 클릭해 포커스가 빠진 상태에서 Enter를 누르면 재포커스한다
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(_chatInput.gameObject);
                _chatInput.Select();
                _chatInput.ActivateInputField();
            }
            else
            {
                SubmitAndCloseChat();
            }
        }

        private void BuildTimer()
        {
            var timerInner = PixelPanel(ScreenRect, "Timer", Palette.CardBorder, Palette.Card, out var timerBox);
            _timerBox = timerBox.rectTransform;
            // 남은 시간 막대(빨강)
            var track = UiKit.Panel(timerInner, "TimerTrack", new Color32(0x1A, 0x12, 0x0C, 0xFF));
            track.rectTransform.anchorMin = new Vector2(0, 0); track.rectTransform.anchorMax = new Vector2(1, 0);
            track.rectTransform.offsetMin = new Vector2(10, 6); track.rectTransform.offsetMax = new Vector2(-10, 11);
            _timerBar = UiKit.Panel(track.transform, "TimerBar", Palette.TimerRed);
            _timerBar.rectTransform.anchorMin = Vector2.zero; _timerBar.rectTransform.anchorMax = new Vector2(1, 1);
            _timerBar.rectTransform.offsetMin = new Vector2(1, 1); _timerBar.rectTransform.offsetMax = new Vector2(-1, -1);
            // 가운데를 오른쪽 열(완료 버튼)의 가운데에 맞춘다(오른쪽 열 폭은 모드마다 달라서 갱신 때 다시 맞춤)
            UiKit.Place(_timerBox, Vector2.one, new Vector2(0.5f, 1f), new Vector2(-86, -6), new Vector2(148, 64));
            _timerText = UiKit.Label(timerInner, "", 14, Palette.Text);
            UiKit.Stretch(_timerText.rectTransform, 6, 2, 6, 12);
        }

        private void BuildBanner()
        {
            var banner = UiKit.Panel(ScreenRect, "Banner", Color.clear); // 도트 테마: 글자 크기에 맞춘 자주색 상자
            var rt = banner.rectTransform;
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.offsetMin = new Vector2(LeftEdge, -64);
            rt.offsetMax = new Vector2(-168, -12);
            var boxFill = PixelPanel(rt, "BannerBox", Palette.MaroonBorder, Palette.Maroon, out var boxFrame);
            _bannerBox = boxFrame.rectTransform;
            _bannerText = UiKit.Label(rt, "", 16, Palette.MaroonText);
            UiKit.Stretch(_bannerText.rectTransform, 12, 4, 12, 4);
            _bannerLine = UiKit.Panel(rt, "Underline", Color.clear);
            _bannerGroup = banner.gameObject.AddComponent<CanvasGroup>();
            _bannerGroup.alpha = 0f;
            _bannerGroup.blocksRaycasts = false;
        }

        private void BuildSwapRibbon()
        {
            var ribbon = UiKit.Panel(ScreenRect, "SwapRibbon", Color.clear);
            var rt = ribbon.rectTransform;
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(0.5f, 1);
            rt.offsetMin = new Vector2(116, -66); rt.offsetMax = new Vector2(-168, -8);
            _swapText = UiKit.Label(rt, "", 20, Palette.Text, TextAnchor.MiddleCenter);
            _swapText.name = "SwapRibbonText";
            UiKit.Stretch(_swapText.rectTransform, 12, 4, 12, 8);
            _swapLine = UiKit.Panel(rt, "Underline", new Color32(0xFF, 0x6B, 0x6B, 0xFF));
            _swapGroup = ribbon.gameObject.AddComponent<CanvasGroup>();
            _swapGroup.alpha = 0f; _swapGroup.blocksRaycasts = false;
        }

        /// <summary>[실험] 교환 턴이면 누구 계좌를 조종 중인지, 내 계좌는 누가 조종 중인지 보여 준다.</summary>
        private void RefreshSwapRibbon()
        {
            var s = Store.Public;
            bool show = s?.swapTurn == true && (s.phase == Protocol.Info || s.phase == Protocol.Investment || s.phase == Protocol.Reveal);
            if (!show) { _swapText.text = ""; return; }
            string me = _c.LocalPlayerId, target = SwapRules.ActingAccount(s, me), hunter = SwapRules.ControllerOf(s, me);
            string targetName = LiveScreenModels.Name(s, target), hunterName = string.IsNullOrEmpty(hunter) ? "없음" : LiveScreenModels.Name(s, hunter);
            string targetHex = ColorUtility.ToHtmlStringRGB(Palette.Player(target));
            string hunterHex = string.IsNullOrEmpty(hunter) ? "BBBBBB" : ColorUtility.ToHtmlStringRGB(Palette.Player(hunter));
            string text = "<color=" + SwapColor + "><b>교환 턴</b></color>  지금 <color=#" + targetHex + "><b>" + targetName + "</b></color> 계좌를 운용 중 · 목표: <color=#" + targetHex + "><b>" + targetName + "</b></color> <b>계좌를 최대한 떨어뜨리기</b>"
                + "\n<size=14><color=#BBBBBB>견제왕(가장 많이 떨어뜨린 1명)은 하락률의 " + s.swapBonusPercent + "%를 보너스 수익률로 획득 · 내 계좌는 <color=#" + hunterHex + "><b>" + hunterName + "</b></color> 운용 중</color></size>";
            if (_swapText.text != text) { _swapText.text = text; FitUnderline(_swapLine, _swapText); }
        }

        // [실험] 그리기 턴: 정보 탐색·실시간 매매 중 그림 4장을 다시 여는 버튼
        private Button _drawButton;
        private void BuildDrawButton()
        {
            _drawButton = UiKit.Button(ScreenRect, "당선 그림 다시 보기", 13, Palette.Maroon, Palette.MaroonText,
                () => DrawFx.Winner(FxLayer, Store.Public?.draw, Store.View?.drawing, Store.View?.drawVote, false, Store.View?.drawOwnLabel));
            _drawButton.name = "DrawGalleryButton";
            UiKit.Place((RectTransform)_drawButton.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -6), new Vector2(190, 26));
            _drawButton.gameObject.SetActive(false);
        }
        private void RefreshDrawButton()
        {
            var s = Store.Public;
            bool show = s?.draw?.active == true && s.draw.cards?.Length > 0 && (s.phase == Protocol.Info || s.phase == Protocol.Investment);
            if (_drawButton != null && _drawButton.gameObject.activeSelf != show) _drawButton.gameObject.SetActive(show);
        }
        private string PlayerName(string id)
        {
            var p = Store.Public?.players?.FirstOrDefault(x => x.playerId == id);
            return p == null || string.IsNullOrEmpty(p.displayName) ? id : p.displayName + "(" + id + ")";
        }

        private void BuildOverlays()
        {
            // 암전 + 팝업
            // 어둡게 덮는 층은 화면 전체(위쪽 탭·일시정지·방 나가기까지)를 덮도록 Root에 두고,
            // 정렬 순서를 따로 줘서 다른 요소보다 위에, 팝업은 그보다 한 단계 더 위에 그린다.
            _dim = UiKit.Panel(Root, "Dim", Palette.Dim);
            UiKit.Stretch(_dim.rectTransform);
            var dimCanvas = _dim.gameObject.AddComponent<Canvas>();
            dimCanvas.overrideSorting = true; dimCanvas.sortingOrder = 50;
            _dim.gameObject.SetActive(false);

            _popup = UiKit.Rect(ScreenRect, "Popup");
            var popupCanvas = _popup.gameObject.AddComponent<Canvas>();
            popupCanvas.overrideSorting = true; popupCanvas.sortingOrder = 51;
            _popup.gameObject.AddComponent<GraphicRaycaster>(); // 따로 정렬되는 캔버스도 마우스·클릭을 받게
            _popup.gameObject.SetActive(false);
        }

        private void BuildTurnIndicator()
        {
            _turnHighlight = UiKit.Rect(ScreenRect, "MyTurnHighlight"); UiKit.Stretch(_turnHighlight);
            foreach (bool horizontal in new[] { true, false })
                foreach (int side in new[] { 0, 1 })
                {
                    var edge = UiKit.Panel(_turnHighlight, "TurnEdge", Palette.Accent).rectTransform;
                    edge.anchorMin = horizontal ? new Vector2(0, side) : new Vector2(side, 0);
                    edge.anchorMax = horizontal ? new Vector2(1, side) : new Vector2(side, 1);
                    edge.pivot = horizontal ? new Vector2(.5f, side) : new Vector2(side, .5f);
                    edge.sizeDelta = horizontal ? new Vector2(0, 5) : new Vector2(5, 0);
                    edge.anchoredPosition = Vector2.zero;
                }
            _turnNoticeBackground = UiKit.Panel(ScreenRect, "PublicTurnNotice", Color.clear); // 네모 없이 글자 + 밑줄
            _turnNotice = _turnNoticeBackground.rectTransform;
            _turnNotice.anchorMin = new Vector2(0, 1); _turnNotice.anchorMax = Vector2.one;
            _turnNotice.offsetMin = new Vector2(LeftEdge, -68); _turnNotice.offsetMax = new Vector2(-168, -8);
            PixelPanel(_turnNotice, "NoticeBox", Palette.MaroonBorder, Palette.Maroon, out var noticeFrame);
            _turnNoticeBox = noticeFrame.rectTransform;
            _turnNoticeText = UiKit.Label(_turnNotice, "", 20, Palette.MaroonText, TextAnchor.MiddleCenter, FontStyle.Bold);
            _turnNoticeText.name = "PublicTurnNoticeText";
            UiKit.Stretch(_turnNoticeText.rectTransform, 12, 4, 12, 8);
            _turnNoticeLine = UiKit.Panel(_turnNotice, "Underline", Color.clear);
            _turnHighlight.gameObject.SetActive(false); _turnNotice.gameObject.SetActive(false);
        }

        private void RefreshTurnIndicator()
        {
            var state = Store.Public;
            bool active = state?.publicSelectionActive == true && !state.paused && string.IsNullOrEmpty(Store.EndReason);
            bool mine = active && state.publicSelectionPlayerId == _c.LocalPlayerId;
            _turnHighlight.gameObject.SetActive(false); _turnNotice.gameObject.SetActive(active); // 화면 테두리 강조는 쓰지 않음
            if (!active) return;
            _turnNoticeBackground.color = Color.clear;
            _turnNoticeText.color = mine ? Palette.MaroonText : Palette.Text;
            _turnNoticeText.text = mine
                ? "<size=23>지금 내 차례입니다!</size>  공용 정보 선택\n<size=13>공개할 기업을 선택하세요.</size>"
                : "<size=20>" + state.publicSelectionPlayerId + " 님의 공용 정보 선택 차례</size>\n<size=13>다음 차례까지 공개되는 정보를 확인하세요.</size>";
            if (!mine) _turnNoticeText.text = _turnNoticeText.text.Replace(state.publicSelectionPlayerId, LiveScreenModels.Name(state, state.publicSelectionPlayerId));
            FitBox(_turnNoticeBox, _turnNoticeText);
            _turnHighlight.SetAsLastSibling(); _turnNotice.SetAsLastSibling();
        }

        // ------------------------------------------------------------------
        // 갱신
        // ------------------------------------------------------------------

        public void Refresh()
        {
            var s = Store.Public;
            bool stock = s?.stockSystem == true && s.phase != Protocol.Lobby;
            bool stockDraft = stock && s.phase == Protocol.Selection;
            UiKit.Stretch(_pageViewport, LeftEdge, stock ? 70 : 76, stockDraft ? 12 : stock ? 136 : 168, 10);
            bool lobby = s?.phase == Protocol.Lobby; // 대기실: 대기실 상자와 '방 나가기' 외 버튼은 숨김
            _rightColumn.gameObject.SetActive(!stockDraft && !lobby);
            _pageHint.gameObject.SetActive(!stockDraft);
            _rightColumn.offsetMin = new Vector2(stock ? -140 : -160, 12);
            _rightColumn.offsetMax = new Vector2(stock ? -2 : -12, -76);
            ((RectTransform)_doneButton.transform).sizeDelta = new Vector2(stock ? 130 : 140, 44);
            // 타이머를 완료 버튼(오른쪽 열) 가운데에 맞춤
            if (_timerBox != null) _timerBox.anchoredPosition = new Vector2((_rightColumn.offsetMin.x + _rightColumn.offsetMax.x) * 0.5f, -8);
            // Sync before rebuilding clickable cards so a new turn uses its current deadline.
            if (s != null)
            {
                string key = s.turn + "|" + s.phase + "|" + s.selectionIndex + "|" + s.publicSelectionIndex + "|" + s.serverElapsedSeconds + "|" + s.paused;
                if (key != _clockKey)
                {
                    _clockKey = key;
                    _clock.Sync(s.serverElapsedSeconds, UiTime);
                }
            }
            DetectNotifications();
            bool paused = s?.paused == true && string.IsNullOrEmpty(Store.EndReason) && s.phase != Protocol.Ended;
            _pauseOverlay.gameObject.SetActive(paused);
            if (_pauseButton != null)
            {
                _pauseButton.gameObject.SetActive(s?.phase != Protocol.Lobby);
                bool can = s != null && s.phase != Protocol.Lobby && s.phase != Protocol.Ended && string.IsNullOrEmpty(Store.EndReason);
                UiKit.SetButton(_pauseButton, paused ? "게임 재개" : "일시정지", can, paused ? Palette.AccentSoft : Palette.Card, Palette.Text);
            }

            _turnLabel.text = s == null ? "" : "<size=19>TURN " + s.turn + (s.stockSystem ? "/" + s.totalTurns : "") + "</size>\n<size=12>" + PhaseNames.ForState(s) + "</size>";
            RefreshRanks();
            RefreshOpenPlayerPopup();
            _investmentPage.Refresh();
            _infoPage.Refresh();
            RefreshTurnIndicator();
            RefreshSwapRibbon();
            RefreshDrawButton();
            var ability = LiveScreenModels.AbilityId(Store.View?.ability?.selectedId);
            _abilityTitle.text = s?.stockSystem == true ? (s.swapTurn ? SwapRules.ActingAccount(s, _c.LocalPlayerId) + " 증강" : "내 증강") : "내 고유능력";
            _abilityLabel.text = (AbilityCatalog.Get(ability)?.Name ?? "선택 대기") + "\n<size=11>클릭하여 상태 보기</size>";
            // 새로 얻은 증강이 맨 아래에 붙고, 기존 증강은 위로 밀려 올라간다. 왼쪽 정렬 + 앞에 '-'.
            if (s?.stockSystem == true) { _abilityLabel.text = ""; RefreshAugmentList(Store.View?.portfolio); }
            else
            {
                if (_augmentList != null && _augmentList.childCount > 0) { UiKit.Clear(_augmentList); _augmentKey = null; }
                _augmentFx?.SetReady(false);
            }
            UpdateTimer();
            _renderedPublic = Store.Public; _renderedView = Store.View;
        }

        /// <summary>[실험] 풀베팅: 누가 걸었는지는 숨기고, 어느 기업에 걸었는지 / 강제 종료됐는지를 모두에게 알린다.</summary>
        private void DetectLeverage(PublicState s)
        {
            string key = s.turn + "|" + s.developerRevision;
            if (key != _leverageKey) { _leverageKey = key; _lastLeverageCount = s.leverageCount; _lastLiquidationCount = s.liquidationCount; _leverageAlertDays = 0; _mineLeverageAnnouncedTurn = 0; return; }
            if (s.phase != Protocol.Investment) return;
            var p = Store.View?.portfolio;
            string message = null;
            int liqPct = -LeverageRules.LiquidationBps / 100;
            if (s.liquidationCount > _lastLiquidationCount)
            {
                string liqCo = NewestCompany(s.liquidatedCompanies, _lastLiquidationCount);
                string liqTag = string.IsNullOrEmpty(liqCo) ? "" : "[" + liqCo + "] ";
                message = p != null && p.leverageTurn == s.turn && p.leverageLiquidated && !s.swapTurn
                    ? Palette.BadText("<b>강제 종료!</b>") + " 투자금 손실이 -" + liqPct + "% 이상이 되어 [" + p.leverageCompany + "] 레버리지 투자가 강제 종료되었습니다."
                    : Palette.BadText("<b>누군가의 " + liqTag + "레버리지 투자가 강제 종료되었다!</b>");
            }
            else if (s.leverageCount > _lastLeverageCount)
            {
                string levCo = NewestCompany(s.leverageCompanies, _lastLeverageCount);
                string levTag = string.IsNullOrEmpty(levCo) ? "" : "[" + levCo + "]에 ";
                string myCo = !string.IsNullOrEmpty(p?.leverageCompany) ? p.leverageCompany : levCo;
                string myTag = string.IsNullOrEmpty(myCo) ? "" : "[" + myCo + "] ";
                message = !s.swapTurn && MineJustLevered(s, p)
                    ? "<color=#FF6B6B><b>" + myTag + "레버리지 ×" + LeverageRules.Multiplier + "</b></color>를 걸었습니다. 투자금 손실이 -" + liqPct + "% 이상이 되면 투자가 강제 종료됩니다."
                    : "<color=#FF6B6B><b>누군가 " + levTag + LeverageRules.Multiplier + "배 레버리지를 걸었다!</b></color> (해당 플레이어 본인 수익·손실만 " + LeverageRules.Multiplier + "배)";
            }
            _lastLeverageCount = s.leverageCount; _lastLiquidationCount = s.liquidationCount;
            if (message == null) return;
            _leverageAlert = message; _leverageAlertDays = 1;
            ShowBannerAlways(message); UiSound.Play(UiSound.Kind.Turn);
        }
        // ───────── 저격! ─────────
        private const float SnipeArmSeconds = 3f;
        private string _snipeArmed, _snipeKey;
        private float _snipeArmedAt;
        private int _lastSnipeCount, _reverseAnnouncedTurn;
        private readonly HashSet<int> _seenSnipes = new HashSet<int>();

        /// <summary>지금 쓸 수 있는 저격류 증강: 저격!(SNIPE) 또는 반토막!(HALVE). 없으면 null.</summary>
        private string ReadyAttack(PublicState s, PortfolioState p)
        {
            if (SnipeRules.CanUse(s, p) && !Store.HasPending(SnipeRules.Use)) return SnipeRules.Id;
            if (HalveRules.CanUse(s, p) && !Store.HasPending(HalveRules.Use)) return HalveRules.Id;
            if (ReverseRules.CanUse(s, p) && !Store.HasPending(ReverseRules.Use)) return ReverseRules.Id;
            return null;
        }
        private static string AttackName(string id) => id == HalveRules.Id ? "반토막" : id == ReverseRules.Id ? "뒤집기" : "저격";

        /// <summary>전광판에서 특정 플레이어 칸의 RectTransform을 찾는다(튜토리얼 강조용).</summary>
        public RectTransform RankSlotRect(string playerId) => _slots.FirstOrDefault(s => s.PlayerId == playerId)?.Rect;

        /// <summary>전광판 칸 클릭: 저격류 증강을 쓸 수 있으면 첫 클릭은 조준(3초), 같은 칸을 한 번 더 누르면 발사.</summary>
        public void OnRankSlotClicked(string playerId)
        {
            var s = Store.Public; var p = Store.View?.portfolio;
            string attack = ReadyAttack(s, p);
            if (attack == null || string.IsNullOrEmpty(playerId) || playerId == _c.LocalPlayerId) return;
            if (_snipeArmed == playerId && Time.unscaledTime - _snipeArmedAt <= SnipeArmSeconds)
            {
                _snipeArmed = null;
                var sent = attack == HalveRules.Id ? _c.UseHalve(playerId) : attack == ReverseRules.Id ? _c.UseReverse(playerId) : _c.UseSnipe(playerId);
                if (sent == CommandStatus.Sent) UiSound.Play(UiSound.Kind.Sell);
                return;
            }
            _snipeArmed = playerId; _snipeArmedAt = Time.unscaledTime;
            UiSound.Play(UiSound.Kind.Turn); // 조준 안내는 칸 위의 '한 번 더 눌러' 표시로만(상단 알림 띠 없음)
        }

        /// <summary>매 프레임: 전광판 칸마다 조준 가능/조준 중/매수 금지 일수를 맞춘다.</summary>
        private void UpdateSnipeSlots()
        {
            var s = Store.Public; var p = Store.View?.portfolio;
            if (_snipeArmed != null && Time.unscaledTime - _snipeArmedAt > SnipeArmSeconds) _snipeArmed = null;
            bool live = s?.stockSystem == true && s.phase == Protocol.Investment;
            string attack = live ? ReadyAttack(s, p) : null;
            string attackName = AttackName(attack);
            int day = p?.processedDay ?? 0;
            foreach (var slot in _slots)
            {
                string id = slot.PlayerId;
                bool aimable = attack != null && !string.IsNullOrEmpty(id) && id != _c.LocalPlayerId;
                slot.SetSnipe(aimable, aimable && _snipeArmed == id, live ? SnipeRules.BlockedDaysLeft(s, id, day) : 0,
                    attackName, live ? HalveRules.HitsThisTurn(s, id) : 0);
            }
            // 뒤집기!는 공개 기록이 없으므로, 내 포트폴리오에 이번 턴 사용이 보이면 나에게만 성공을 알린다.
            if (live && p != null && p.reverseUsedTurn == s.turn && !string.IsNullOrEmpty(p.reverseTargetId) && _reverseAnnouncedTurn != s.turn)
            {
                _reverseAnnouncedTurn = s.turn; // 알림 띠는 띄우지 않고 조준선 연출·효과음만
                UiSound.Play(UiSound.Kind.Warning);
                var target = _slots.FirstOrDefault(x => x.PlayerId == p.reverseTargetId);
                if (target != null) SnipeHitFx.Play(target.Rect);
            }
        }

        /// <summary>새 저격이 공개되면 모두에게 알리고, 맞은 칸에 조준선 연출, 내가 맞았으면 화면을 흔든다.
        /// 저격 증강이 있으면 매매가 시작될 때 사용법을 한 번 알려 준다.</summary>
        private void DetectSnipe(PublicState s)
        {
            string key = s.turn + "|" + s.developerRevision;
            int count = s.snipes?.Length ?? 0;
            if (key != _snipeKey)
            {
                _snipeKey = key; _lastSnipeCount = count; _snipeArmed = null; _seenSnipes.Clear();
                if (s.snipes != null) foreach (var old in s.snipes) if (old != null) _seenSnipes.Add(old.order);
                return;
            }
            // 결과 단계에서 비밀(뒤집기) 기록이 중간 순서로 끼어들 수 있어서, 개수가 아니라 기록 번호로 새 것을 찾는다.
            var fresh = (s.snipes ?? new SnipeEvent[0]).Where(e => e != null && !_seenSnipes.Contains(e.order)).OrderBy(e => e.order).ToArray();
            _lastSnipeCount = count;
            foreach (var e in fresh)
            {
                _seenSnipes.Add(e.order);
                bool meShot = e.shooterId == _c.LocalPlayerId, meHit = e.targetId == _c.LocalPlayerId;
                if (e.kind == ReverseRules.Id)
                {
                    // 결과 공개: 누가 누구에게 뒤집기를 썼는지, 며칠, 얼마나 줄었는지
                    string span = (e.day + 1) + "~" + Math.Min(30, e.day + ReverseRules.Days) + "일";
                    string loss = e.reversedLoss > 0 ? " · 수익 " + DisplayFormat.Money(e.reversedLoss) + " 감소" : " · 뒤집힌 수익 없음";
                    ShowBannerAlways(meHit
                        ? "<color=#C084FC><b>결과 공개: " + PlayerName(e.shooterId) + "에게 뒤집기!를 당했었다!</b></color> " + span + " 수익→손실" + loss
                        : meShot
                        ? "<color=#C084FC><b>결과 공개: " + PlayerName(e.targetId) + " 뒤집기!</b></color> " + span + " 수익→손실" + loss
                        : "<color=#C084FC><b>결과 공개: " + PlayerName(e.shooterId) + " → " + PlayerName(e.targetId) + " 뒤집기!</b></color> " + span + " 수익→손실" + loss);
                    UiSound.Play(UiSound.Kind.Warning);
                    var revealed = _slots.FirstOrDefault(x => x.PlayerId == e.targetId);
                    if (revealed != null) SnipeHitFx.Play(revealed.Rect);
                    if (meHit) MoneyFx.Loss(FullFxLayer, ScreenRect);
                    continue;
                }
                if (e.kind == HalveRules.Id)
                {
                    const string effect = "이번 턴 수익 50% 감소 (손실이면 그대로)";
                    // 쏜 사람에게는 '성공!' 알림을 띄우지 않는다(조준선 연출·효과음만).
                    if (!meShot) ShowBannerAlways(meHit
                        ? "<color=#FF5A5A><b>" + PlayerName(e.shooterId) + "에게 반토막당했다!</b></color> " + effect
                        : "<color=#FF5A5A><b>" + PlayerName(e.shooterId) + " → " + PlayerName(e.targetId) + " 반토막!</b></color> " + effect);
                    UiSound.Play(UiSound.Kind.Warning);
                    var hitSlot = _slots.FirstOrDefault(x => x.PlayerId == e.targetId);
                    if (hitSlot != null) SnipeHitFx.Play(hitSlot.Rect);
                    if (meHit) MoneyFx.Loss(FullFxLayer, ScreenRect);
                    continue;
                }
                string shares = e.closedShares > 0 ? "보유 주식 " + e.closedShares + "주 강제 매도" : "보유 주식 없음";
                string msg = meHit
                    ? "<color=#FF5A5A><b>" + PlayerName(e.shooterId) + "에게 저격당했다!</b></color> " + shares + " · " + SnipeRules.BlockDays + "일 동안 매수 금지 (BANK·매도는 가능)"
                    : "<color=#FF5A5A><b>" + PlayerName(e.shooterId) + " → " + PlayerName(e.targetId) + " 저격!</b></color> " + shares + " · " + SnipeRules.BlockDays + "일 매수 금지";
                if (!meShot) ShowBannerAlways(msg); // 쏜 사람에게는 '성공!' 알림 없음(조준선 연출·효과음만)
                UiSound.Play(UiSound.Kind.Warning);
                var slot = _slots.FirstOrDefault(x => x.PlayerId == e.targetId);
                if (slot != null) SnipeHitFx.Play(slot.Rect);
                if (meHit) MoneyFx.Loss(FullFxLayer, ScreenRect);
            }
            _lastSnipeCount = count;
        }

        private static string NewestCompany(string[] companies, int previousCount)
        {
            if (companies == null || companies.Length == 0) return "";
            int start = Math.Max(0, Math.Min(previousCount, companies.Length - 1));
            var added = companies.Skip(start).Where(c => !string.IsNullOrEmpty(c)).Distinct().ToArray();
            return added.Length > 0 ? string.Join(", ", added) : "";
        }
        private int _mineLeverageAnnouncedTurn;
        /// <summary>방금 늘어난 레버리지가 내 것인지: 보낸 명령이 아직 처리 중이거나, 내 포트폴리오에 이번 턴 레버리지가 처음 보이면 내 것.</summary>
        private bool MineJustLevered(PublicState s, PortfolioState p)
        {
            if (_mineLeverageAnnouncedTurn == s.turn) return false;
            bool mine = Store.HasPending(LeverageRules.Use) || p != null && p.leverageTurn == s.turn && !string.IsNullOrEmpty(p.leverageCompany);
            if (mine) _mineLeverageAnnouncedTurn = s.turn;
            return mine;
        }

        private static UiBgm.Track BgmTrackFor(PublicState s)
        {
            if (s == null || s.phase == Protocol.Lobby) return UiBgm.Track.Lobby;
            if (s.phase == Protocol.Info) return UiBgm.Track.Info;
            if (s.phase == Protocol.Investment || s.phase == Protocol.Reveal) return UiBgm.Track.Market;
            return UiBgm.Track.Info;
        }

        private void DetectNotifications()
        {
            var s = Store.Public;
            UiBgm.Play(BgmTrackFor(s));
            if (s != null)
            {
                string phaseKey = s.turn + "|" + s.phase + "|" + s.developerRevision;
                var day = _c.HasCurrentPlayerView ? StockRules.CurrentDay(s, Store.View?.portfolio) : null;
                bool contextChanged = phaseKey != _lastPhaseKey || day != _lastDay;
                if (phaseKey != _lastPhaseKey) ClearBanners(); // 일차 변경으로 오류/레버리지 배너를 지우지 않는다
                if (phaseKey != _lastPhaseKey)
                {
                    _lastCoins = -1;
                    _lastActiveShares = 0;
                    _hasActiveShares = false;
                    _lastMoneyDay = -1;
                    _lastSelector = "";
                    _lastPhaseKey = phaseKey;
                    _phaseEnteredAt = Time.unscaledTime;
                    if (s.phase == Protocol.Lobby) ShowBanner("대기실에 입장했습니다. 준비를 누르세요.");
                    else if (s.phase == Protocol.Ended && !string.IsNullOrEmpty(Store.EndReason)) ShowBanner(ErrorMessages.ToKorean(Store.EndReason));
                    else if (s.phase != Protocol.Ended && !day.HasValue && !(s.swapTurn && s.phase == Protocol.Info)) ShowBanner("<b>" + s.turn + "턴 · " + PhaseNames.ForState(s) + "</b> 단계가 시작되었습니다.");
                    if (s.phase != Protocol.Lobby && s.phase != Protocol.Ended) UiSound.Play(UiSound.Kind.Turn); // 새 단계 시작음
                    // Keep identity colors while briefly showing the exchanged operating balance.
                    if (s.swapTurn && s.phase == Protocol.Info)
                    {
                        string swapTargetId = SwapRules.ActingAccount(s, _c.LocalPlayerId);
                        string swapHunterId = SwapRules.ControllerOf(s, _c.LocalPlayerId);
                        SwapFx.Intro(FxLayer, LiveScreenModels.Name(s, swapTargetId),
                            LiveScreenModels.Name(s, swapHunterId), s.swapBonusPercent,
                            _c.LocalPlayerId, LiveScreenModels.Name(s, _c.LocalPlayerId),
                            s.liveAssets?.FirstOrDefault(a => a.playerId == _c.LocalPlayerId)?.totalAssets ?? 0,
                            s.liveAssets?.FirstOrDefault(a => a.playerId == swapTargetId)?.totalAssets ?? 0,
                            swapTargetId, swapHunterId);
                    }
                    // 화면 전환 효과: 도트 글리치 띠(대기실·종료·정산 결과 제외, 교환 턴 안내 카드가 뜨는 때도 제외)
                    else if (s.phase != Protocol.Lobby && s.phase != Protocol.Ended && s.phase != Protocol.Result)
                        PhaseTransitionFx.Play(FullFxLayer, (s.stockSystem ? s.turn + "/" + s.totalTurns : s.turn.ToString()) + "턴", PhaseNames.ForState(s));
                    if (s.phase == Protocol.Info || s.phase == Protocol.Reveal) ShowPage(1);
                    if (s.phase == Protocol.Lobby || s.phase == Protocol.Selection || s.phase == StockRules.AugmentPhase || s.phase == DrawRules.Phase || s.phase == DrawRules.VotePhase || s.phase == Protocol.Investment || s.phase == Protocol.Result) ShowPage(0);
                    // 단계가 바뀔 때 이전 단계의 교환 턴 오버레이(Intro/Ceremony)가 남아 다음 턴을 가리지 않게 정리
                    if (_fxLayer != null)
                    {
                        if (s.phase != Protocol.Info) { var staleIntro = _fxLayer.Find("SwapIntro"); if (staleIntro != null) Destroy(staleIntro.gameObject); }
                        if (s.phase != Protocol.Result && s.phase != Protocol.Ended) { var staleCeremony = _fxLayer.Find("SwapCeremony"); if (staleCeremony != null) Destroy(staleCeremony.gameObject); }
                    }
                    // [실험] 그리기 턴: 정보 탐색 시작에 투표 결과 발표(동점이면 룰렛), 시장 공개 때 정답 발표(내 그림·공개 주가가 도착한 뒤에 띄움)
                    if (s.draw?.active == true && s.phase == Protocol.Info)
                        DelayedAction.Run(FxLayer, 0.7f, () => DrawFx.Winner(FxLayer, Store.Public?.draw, Store.View?.drawing, Store.View?.drawVote, true, Store.View?.drawOwnLabel));
                    if (s.draw?.revealed == true && s.phase == Protocol.Reveal)
                        DelayedAction.Run(FxLayer, 0.8f, () => DrawFx.Reveal(FxLayer, Store.Public?.draw, Store.Revealed, _c.LocalPlayerId, PlayerName));
                }
                if (s.phase == Protocol.Selection && s.currentPlayerId != _lastSelector)
                {
                    ClearBanners();
                    _lastSelector = s.currentPlayerId;
                    if (s.currentPlayerId == _c.LocalPlayerId) UiSound.Play(UiSound.Kind.Turn); // 내 차례 알림음
                    if (s.currentPlayerId == _c.LocalPlayerId) ShowBanner(Palette.GoodText("<b>내 차례입니다.</b>") + " " + (s.stockSystem ? "주식 보유량을 정하세요." : "기업을 선택하세요."));
                }
                string publicSelector = s.publicSelectionActive ? s.turn + "|" + s.publicSelectionIndex + "|" + s.publicSelectionPlayerId : "";
                if (publicSelector != _lastPublicSelector)
                {
                    ClearBanners();
                    _lastPublicSelector = publicSelector;
                    if (s.publicSelectionActive)
                    {
                        if (s.publicSelectionPlayerId == _c.LocalPlayerId) ShowPage(1);
                    }
                }
                if (contextChanged && day.HasValue && !s.swapTurn && _leverageAlertDays > 0 && s.phase == Protocol.Investment)
                { _leverageAlertDays--; ShowBannerAlways(_leverageAlert); } // 레버리지 알림만 강조 표시(2초 일차 배너 스팸 제거)
                DetectLeverage(s);
                DetectSnipe(s);
                _lastDay = day;
            }

            var v = Store.View;
            if (v != null)
            {
                // 코인으로 정보를 살 때마다 뜨던 알림은 너무 자주 나와서 띄우지 않는다(남은 코인은 정보 구매 창 위쪽에 항상 표시됨)
                // 효과음: 같은 단계 안에서 코인이 줄면(정보 구매) 짤랑, 보유 주식이 늘면 매수음·줄면 매도음
                if (_lastCoins >= 0 && v.coins < _lastCoins) UiSound.Play(UiSound.Kind.Coin);
                _lastCoins = v.coins;
                int activeShares = v.portfolio?.holdings?.Sum(h => Math.Abs(h.activeShares)) ?? 0;
                if (_hasActiveShares && activeShares != _lastActiveShares)
                    UiSound.Play(activeShares > _lastActiveShares ? UiSound.Kind.Buy : UiSound.Kind.Sell);
                _lastActiveShares = activeShares;
                _hasActiveShares = true;
                DetectMoneyChange(s, v);
            }

            if (Store.EndReason != _lastEndReason)
            {
                _lastEndReason = Store.EndReason;
                if (!string.IsNullOrEmpty(_lastEndReason)) { ClearBanners(); ShowBanner(Palette.BadText(ErrorMessages.ToKorean(_lastEndReason))); }
            }

            if (Store.OrderLocked && !_lastLocked && (s?.phase == Protocol.Investment || s?.phase == Protocol.Reveal)) ShowBanner(Palette.GoodText("주문이 확정되었습니다."));
            _lastLocked = Store.OrderLocked;

            var board = Store.Scoreboard;
            if (board != null && board.turn != _lastBoardTurn && board.rows != null && board.rows.Length > 0
                && board.turn == s?.turn && (s.phase == Protocol.Result || s.phase == Protocol.Ended))
            {
                _lastBoardTurn = board.turn;
                var top = board.rows.OrderBy(r => r.rank).First();
                var mine = board.rows.FirstOrDefault(r => r.playerId == _c.LocalPlayerId);
                // 차트(시장 공개)를 다 본 뒤 최종 결과가 나오는 순간: 매 턴 크게 '결과 발표' → 이어서 내 정산 카드·역전 표시
                var fx = FxLayer;
                // [실험] 교환 턴: 먼저 '견제왕 발표'를 보여 주고, 끝난 뒤 평소 결과 연출을 이어서 보여 준다.
                bool swapBoard = board.rows.Any(r => r != null && !string.IsNullOrEmpty(r.swapAccountId));
                float lead = swapBoard ? SwapCeremonySeconds(board) : 0f;
                if (swapBoard) SwapFx.Ceremony(fx, board.rows, _c.LocalPlayerId, id => LiveScreenModels.Name(Store.Public, id));
                int announceTurn = board.turn; bool announceFinal = board.gameComplete;
                bool StillOnResult() => Store.Public != null && Store.Public.turn == announceTurn
                    && (Store.Public.phase == Protocol.Result || Store.Public.phase == Protocol.Ended);
                DelayedAction.Run(fx, lead, () => { if (StillOnResult()) ResultAnnouncement.Play(FullFxLayer, announceTurn, announceFinal); });
                float afterAnnouncement = lead + 1.8f;
                if (mine != null)
                {
                    long before = _fxAssets.TryGetValue(mine.playerId, out var b) ? b : mine.totalAssets - mine.cumulativeProfit;
                    int turnNo = board.turn, rank = mine.rank, ret = mine.turnReturnBps; long now = mine.totalAssets; bool complete = board.gameComplete;
                    DelayedAction.Run(fx, afterAnnouncement, () => { if (StillOnResult()) SettlementFx.Play(FullFxLayer, turnNo, complete, rank, ret, before, now); });
                }
                // 역전: 직전 순위와 비교해 누가 누구를 제쳤는지
                var reversal = ReversalFx.Describe(_fxRanks, board.rows.Where(r => r != null).Select(r => new KeyValuePair<string, int>(r.playerId, r.rank)),
                    id => LiveScreenModels.Name(s, id), out bool reversalMine, _c.LocalPlayerId);
                if (reversal != null) DelayedAction.Run(fx, afterAnnouncement + 0.8f, () => { if (StillOnResult()) ReversalFx.Play(fx, reversal, reversalMine, 0f); });
                foreach (var row in board.rows) if (row != null) { _fxAssets[row.playerId] = row.totalAssets; _fxRanks[row.playerId] = row.rank; }
                ShowBanner(board.gameComplete ? (s.totalTurns > 0 ? s.totalTurns : 10) + "턴 최종 승자 · " + LiveScreenModels.Name(s, board.winnerPlayerId) :
                    board.turn + "턴 정산 완료 · 1위 " + LiveScreenModels.Name(s, top.playerId) + " (" + DisplayFormat.Percent(top.turnReturnBps) + ")");
            }
        }

        private string _lastEndReason = "";

        private void OnAutomatic(string resultType)
        {
            if (resultType == CommandTypes.ResultOf(CommandTypes.SelectCompany) && Store.Public?.phase == Protocol.Selection)
                ShowBanner("<color=#E0D2B4>시간이 초과되어 기업이 자동 선택되었습니다.</color>");
            else if (resultType == CommandTypes.ResultOf(CommandTypes.SubmitInvestment) && (Store.Public?.phase == Protocol.Investment || Store.Public?.phase == Protocol.Reveal))
                ShowBanner("<color=#E0D2B4>투자 시간이 끝나 주문이 자동 확정되었습니다. 적용된 구간과 비중은 확정 주문에서 확인하세요.</color>");
        }

        private void OnError(ClientError error)
        {
            ShowBannerAlways(Palette.BadText(ErrorMessages.ToKorean(error.ErrorCode)));
        }

        // 순위 칸 애니메이션용: 직전에 보여 준 순서와 총자산
        private List<string> _shownOrder = new List<string>();
        private readonly Dictionary<string, long> _shownAssets = new Dictionary<string, long>();
        private int _rankBaselineTurn = -1;

        /// <summary>정산 결과로 순서가 바뀌면 각 칸이 이전 자리에서 새 자리로 미끄러지듯 이동하고,
        /// 총자산은 이전 값에서 새 값으로 세어 올라간다(표시 효과만, 값은 서버 결과 그대로).</summary>
        private void RefreshRanks()
        {
            var rows = RankRows();
            var order = rows.Select(r => r.PlayerId).ToList();
            bool reordered = _shownOrder.Count > 0 && !order.SequenceEqual(_shownOrder);
            int currentTurn = Store.Public?.turn ?? 0;
            bool suppressRankDelta = currentTurn != _rankBaselineTurn || currentTurn <= 0 || Store.Public?.phase == Protocol.Lobby;
            long leaderAssets = rows.Where(r => r != null && r.HasAssets).Select(r => r.DisplayAssets).DefaultIfEmpty(0L).Max();
            var topRow = rows.FirstOrDefault(r => r != null && r.Rank == 1 && r.HasAssets);
            bool leaderChanged = !suppressRankDelta && topRow != null && !string.IsNullOrEmpty(_lastLeaderId) && topRow.PlayerId != _lastLeaderId;
            for (int i = 0; i < _slots.Count; i++)
            {
                var row = i < rows.Count ? rows[i] : null;
                int from = !suppressRankDelta && reordered && row != null ? _shownOrder.IndexOf(row.PlayerId) : -1;
                long? prevAssets = null;
                if (row != null && row.HasAssets && _shownAssets.TryGetValue(row.PlayerId, out var before)) prevAssets = before;
                _slots[i].Set(row, _c.LocalPlayerId, from, prevAssets, i * 0.08f, leaderAssets);
            }
            if (leaderChanged)
            {
                _slots[0].PlayLeaderTakeover();
                UiSound.Play(UiSound.Kind.ResultGood);
                ShowBanner("<color=#F2C94C><b>★ " + (string.IsNullOrEmpty(topRow.Name) ? topRow.PlayerId : topRow.Name) + " 1등 탈환!</b></color>");
            }
            if (topRow != null) _lastLeaderId = topRow.PlayerId;
            else if (Store.Public?.phase == Protocol.Lobby) _lastLeaderId = "";
            _shownOrder = order;
            _rankBaselineTurn = currentTurn;
            foreach (var r in rows)
                if (r.HasAssets) _shownAssets[r.PlayerId] = r.DisplayAssets;
        }

        /// <summary>정산 결과가 있으면 순위대로, 없으면 참가자 순서대로.</summary>
        internal List<RankRow> RankRows()
        {
            var board = Store.Scoreboard;
            bool liveStock = Store.Public?.stockSystem == true && Store.Public.turn > 0 && Store.Public.phase != Protocol.Lobby;
            bool currentBoard = board?.rows != null && board.rows.Length > 0 && Store.Public != null
                && board.turn == Store.Public.turn && (Store.Public.phase == Protocol.Result || Store.Public.phase == Protocol.Ended);
            if (currentBoard)
                return board.rows.Where(r => Store.Public.players == null || Store.Public.players.Any(p => p.playerId == r.playerId))
                    .OrderBy(r => r.rank).ThenBy(r => r.playerId)
                    .Select(r => {
                        var owner = Store.Public.players?.FirstOrDefault(p => p.playerId == r.playerId);
                        string opId = null, opName = null;
                        int? opReturnBps = null;
                        if (liveStock && Store.Public.swapTurn && Store.Public.phase != Protocol.Ended)
                        {
                            var opRow = board.rows.FirstOrDefault(x => x != null && x.swapAccountId == r.playerId);
                            string candidate = opRow?.playerId ?? SwapRules.ControllerOf(Store.Public, r.playerId);
                            if (!string.IsNullOrEmpty(candidate) && candidate != r.playerId)
                            {
                                opId = candidate;
                                opName = LiveScreenModels.Name(Store.Public, candidate);
                                opReturnBps = opRow != null ? opRow.swapAccountReturnBps : r.turnReturnBps;
                            }
                        }
                        return new RankRow { PlayerId = r.playerId, Name = LiveScreenModels.Name(Store.Public, r.playerId), Rank = r.rank,
                            Connected = owner?.connected ?? true, Score = r,
                            SwapOperatorId = opId, SwapOperatorName = opName, SwapOperatedReturnBps = opReturnBps,
                            AugmentProgress = owner?.augmentProgress,
                            RealizedAugmentBonus = owner?.realizedAugmentBonus ?? 0 };
                    }).ToList();

            var players = Store.Public?.players;
            if (players == null) return new List<RankRow>();
            var initial = (Store.Public.initialPlayerOrder ?? players.Select(p => p.playerId).ToArray())
                .Select((id, index) => new { id, index }).ToDictionary(x => x.id, x => x.index);
            var live = (Store.Public.liveAssets ?? new LiveAssetRow[0]).ToDictionary(x => x.playerId);
            bool swapLive = liveStock && Store.Public.swapTurn;
            bool hasChanged = swapLive || (liveStock && live.Values.Any(v => v.totalAssets != StockRules.InitialAssets));
            var rows = players.Select(p => {
                live.TryGetValue(p.playerId, out var balance);
                string opId = null, opName = null;
                int? opReturnBps = null;
                if (swapLive)
                {
                    string candidate = SwapRules.ControllerOf(Store.Public, p.playerId);
                    if (!string.IsNullOrEmpty(candidate) && candidate != p.playerId)
                    {
                        opId = candidate;
                        opName = LiveScreenModels.Name(Store.Public, candidate);
                        opReturnBps = balance?.turnReturnBps ?? 0;
                    }
                }
                return new RankRow {
                    PlayerId = p.playerId, Name = LiveScreenModels.Name(Store.Public, p.playerId), Rank = 0, Connected = p.connected,
                    LiveAssets = balance?.totalAssets, StartingAssets = balance?.startingAssets,
                    SwapOperatorId = opId, SwapOperatorName = opName, SwapOperatedReturnBps = opReturnBps,
                    AugmentProgress = p.augmentProgress, RealizedAugmentBonus = p.realizedAugmentBonus
                };
            });
            return (hasChanged ? rows.OrderByDescending(r => r.DisplayAssets).ThenBy(r => initial.TryGetValue(r.PlayerId, out var i) ? i : int.MaxValue)
                : rows.OrderBy(r => initial.TryGetValue(r.PlayerId, out var i) ? i : int.MaxValue))
                .Select((r, index) => { r.Rank = hasChanged ? index + 1 : 0; return r; }).ToList();
        }

        // ------------------------------------------------------------------
        // 매 프레임: 타이머·전광판·슬라이드
        // ------------------------------------------------------------------

        private void Update()
        {
            if (_c == null) return;
            // A missed change callback must not leave the new turn using an old timer/UI.
            if (!ReferenceEquals(_renderedPublic, Store.Public) || !ReferenceEquals(_renderedView, Store.View)) Refresh();
            if (Store.Public?.turn > 0 && !_c.HasCurrentPlayerView && string.IsNullOrEmpty(Store.EndReason))
            {
                if (_missingViewSince < 0) _missingViewSince = Time.realtimeSinceStartup;
                if (Time.realtimeSinceStartup - _missingViewSince >= .5f && _viewRefreshTurn != Store.Public.turn)
                { _viewRefreshTurn = Store.Public.turn; _c.RefreshPlayerView(); }
            }
            else _missingViewSince = -1;
            UpdateTimer();
            UpdateUrgency();
            ClearDraftsOnOutsideClick();
            if (Store.Public?.phase == Protocol.Selection) _investmentPage.Tick();
            UpdateBanner();
            if (_swapGroup != null) // 교환 턴 안내 띠: 전광판 알림·공용 정보 차례 안내가 없을 때만 보인다
                _swapGroup.alpha = string.IsNullOrEmpty(_swapText.text) || _turnNotice.gameObject.activeSelf ? 0f : 1f - _bannerGroup.alpha;

            bool augmentPeek = Store.Public?.stockSystem == true && Store.Public.phase == StockRules.AugmentPhase;
            if (_augmentBack != null && _augmentBack.gameObject.activeSelf != augmentPeek)
            {
                _augmentBack.gameObject.SetActive(augmentPeek);
                if (augmentPeek) _augmentBack.transform.SetAsLastSibling(); // 차트 위에 보이게
            }
            _pageT = Mathf.MoveTowards(_pageT, _pageTarget, Time.unscaledDeltaTime * 4f);
            float e = Mathf.SmoothStep(0, 1, _pageT);
            _pager.anchorMin = new Vector2(-e, 0);
            _pager.anchorMax = new Vector2(2 - e, 1);
            // 마우스 클릭 후 버튼이 EventSystem 선택 상태로 남으면 Enter(채팅 열기)로 재실행되는 문제를 원천 차단
            if (!_chatOpen && EventSystem.current != null)
            {
                var sel = EventSystem.current.currentSelectedGameObject;
                if (sel != null && sel.GetComponent<Button>() != null && sel.GetComponent<InputField>() == null)
                    EventSystem.current.SetSelectedGameObject(null);
            }
            HandleChatHotkeys();
            UpdateSnipeSlots();
            _pageHint.text = ""; // 화면 아래 안내 문구는 표시하지 않음(가장자리 클릭 이동은 그대로 동작)


        }

        private void LateUpdate()
        {
            TrackChatIme();
        }

        private readonly List<RaycastResult> _clickHits = new List<RaycastResult>();

        /// <summary>차트·버튼이 아닌 곳을 누르면 확정(예약·구매)하지 않은 구간 선택 표시를 지운다.</summary>
        private void ClearDraftsOnOutsideClick()
        {
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (_infoPage == null || mouse == null || !mouse.leftButton.wasPressedThisFrame || EventSystem.current == null) return;
            var data = new PointerEventData(EventSystem.current) { position = mouse.position.ReadValue() };
            _clickHits.Clear();
            EventSystem.current.RaycastAll(data, _clickHits);
            if (_clickHits.Count > 0 && _clickHits[0].gameObject != null)
            {
                var hit = _clickHits[0].gameObject;
                if (hit.GetComponentInParent<Selectable>() != null || hit.GetComponentInParent<ChartPointerLayer>() != null
                    || hit.GetComponentInParent<BarChartGraphic>() != null) return; // 차트·버튼·입력칸을 누른 것
            }
            _infoPage.ClearUnconfirmed();
        }

        /// <summary>단계 마감 10초 전부터 가장자리를 붉게(남을수록 진하게). 시장 공개·정산·대기실·종료·일시정지는 제외.</summary>
        private void UpdateUrgency()
        {
            if (_urgency == null) return;
            var s = Store.Public;
            float level = 0f;
            if (s != null && !s.paused && s.phaseEndsAtServerSeconds > 0
                && s.phase != Protocol.Lobby && s.phase != Protocol.Ended && s.phase != Protocol.Reveal && s.phase != Protocol.Result)
            {
                double remain = s.phaseEndsAtServerSeconds - _clock.EstimatedServerSeconds(UiTime);
                if (remain > 0 && remain <= 10) level = 0.45f + 0.55f * (float)(1 - remain / 10);
            }
            _urgency.SetLevel(level);
            _urgency.Update();
        }

        private void UpdateTimer()
        {
            var s = Store.Public;
            bool developer = s?.developerMode == true && s.stockSystem && _c.IsHost && s.turn > 0 && s.phase != Protocol.Ended;
            _developerTimer.gameObject.SetActive(developer && s.phase == Protocol.Investment);
            _developerPrevious.gameObject.SetActive(developer); _developerReset.gameObject.SetActive(developer);
            UiKit.SetButton(_developerTimer, s?.developerTimerRunning == true ? "타이머 중지 · 수동 전환" : "현재 일차부터 타이머 적용",
                developer && !s.paused, Palette.AccentSoft, Palette.Accent);
            _developerPrevious.interactable = developer && !s.paused && s.developerCanGoBack;
            _developerReset.interactable = developer && !s.paused;
            // The action area stays at the top. The augment panel is confined below it.
            UiKit.Place((RectTransform)_doneButton.transform, new Vector2(.5f, 1), new Vector2(.5f, 1),
                new Vector2(0, developer ? -48 : -8), new Vector2(s?.stockSystem == true ? 130 : 140, 44));
            float reserved = developer ? 244 : 74;
            float augmentHeight = Mathf.Max(0, Mathf.Min(230, _rightColumn.rect.height - reserved));
            _ownAugmentPanel.anchorMin = Vector2.zero; _ownAugmentPanel.anchorMax = new Vector2(1, 0);
            _ownAugmentPanel.pivot = new Vector2(.5f, 0);
            _ownAugmentPanel.offsetMin = Vector2.zero; _ownAugmentPanel.offsetMax = new Vector2(0, augmentHeight);
            _ownAugmentPanel.gameObject.SetActive(augmentHeight >= 42);
            _doneButton.gameObject.SetActive(true);
            if (_chatPanel != null) _chatPanel.gameObject.SetActive(s != null && s.phase != Protocol.Lobby && s.phase != Protocol.Ended);
            if (s == null)
            {
                _timerText.text = "접속 대기";
                UiKit.SetButton(_doneButton, "상태 갱신 중", false, Palette.Disabled, Palette.DisabledText);
                return;
            }

            if (!PhaseClock.HasDeadline(s) && !s.developerMode)
            {
                _timerText.text = ""; // '시간 제한 없음' 문구는 표시하지 않음
                _timerText.color = Palette.Text;
                UiKit.SetButton(_doneButton, "완료", false, Palette.Disabled, Palette.DisabledText);
                return;
            }

            if (s.paused)
            {
                _timerText.text = "<size=11>일시정지</size>\n<size=28><b>" + DisplayFormat.Clock(_clock.RemainingSeconds(s, UiTime)) + "</b></size>";
                _timerText.color = Palette.Text;
                UiKit.SetButton(_doneButton, "일시정지 중", false, Palette.Disabled, Palette.DisabledText);
                return;
            }

            int remain = _clock.RemainingSeconds(s, UiTime);
            string what = s.publicSelectionActive ? "공용 공개 " + (s.publicSelectionIndex + 1) + "/4 · " + s.publicSelectionPlayerId
                : s.phase == Protocol.Selection
                ? (string.IsNullOrEmpty(s.currentPlayerId) ? "선택" : s.currentPlayerId + " 차례")
                : PhaseNames.Korean(s.phase);
            _timerText.text = "<size=11>" + (remain == 0 ? "서버 진행 대기" : what) + "</size>\n<size=26><color=#" + ColorUtility.ToHtmlStringRGB(Palette.TimerRed) + ">" + DisplayFormat.Clock(remain) + "</color></size>";
            UpdateTimerBar(s);
            // 시간 숫자에 남아 있는 고정 빨간색 Rich Text 태그를 제거해 시간대별 색상이 적용되게 한다.
            _timerText.text = _timerText.text.Replace("<color=#" + ColorUtility.ToHtmlStringRGB(Palette.TimerRed) + ">", "").Replace("</color>", "");
            if (s.developerMode && !PhaseClock.HasDeadline(s)) _timerText.text = "<size=11>개발자 모드 · " + what + "</size>\n<size=22><b>수동 진행</b></size>";
            int timerBand = remain <= 3 ? 3 : remain <= 5 ? 2 : remain <= 15 ? 1 : 0;
            Color timerWarning = new Color32(0xFF, 0xD1, 0x54, 0xFF);
            Color timerColor = timerBand >= 2 ? Palette.Bad : timerBand == 1 ? timerWarning : Palette.Text;
            if (timerBand == 3)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 11f);
                _timerText.transform.localScale = Vector3.one * Mathf.Lerp(1f, 1.12f, pulse);
                timerColor.a = Mathf.Lerp(0.45f, 1f, pulse);
            }
            else
            {
                _timerText.transform.localScale = Vector3.one;
            }
            _timerText.color = timerColor;
            bool tensionPhase = (s.phase == Protocol.Selection || s.phase == Protocol.Investment)
                && !s.publicSelectionActive;
            if (tensionPhase && remain > 0 && remain <= 5 && remain != _lastTimerSecond)
                UiSound.Play(UiSound.Kind.Warning);
            _lastTimerSecond = remain;

            bool can = _c.CanCompleteStep();
            bool done = _c.IsDoneForCurrentPhase;
            string label = done ? "완료함 · 대기 중"
                : s.phase == Protocol.Investment ? (Store.OrderLocked ? "다른 참가자 대기" : s.stockSystem ? "실시간 매매 중" : "주문 확정 시 진행")
                : s.phase == Protocol.Selection ? (s.stockSystem ? "매수 완료 시 진행" : "선택 시 자동 진행")
                : s.phase == DrawRules.Phase ? "모두 제출 시 진행"
                : s.phase == DrawRules.VotePhase ? "모두 투표 시 진행"
                : "완료";
            if (!can && s.phase == DrawRules.Phase && !done) label = "그림 제출 시 진행";
            if (!can && s.phase == DrawRules.VotePhase && !done) label = "투표 시 진행";
            if (s.developerMode && can) label = s.stockSystem && s.phase == Protocol.Investment ? "확인 · 다음 일차" : "확인 · 다음 단계";
            _doneButton.name = developer ? "DeveloperNext" : s.stockSystem && s.phase == Protocol.Investment ? "LiveTradingStatus" : "PhaseComplete";
            bool hidePassiveLiveButton = s.stockSystem && s.phase == Protocol.Investment && !s.developerMode && !can;
            _doneButton.gameObject.SetActive(!hidePassiveLiveButton);
            if (!hidePassiveLiveButton)
                UiKit.SetButton(_doneButton, label, can, can ? Palette.Accent : Palette.Disabled, can ? Color.white : Palette.DisabledText);
            if (_chatPanel != null)
            {
                bool showChat = s.phase != Protocol.Lobby && s.phase != Protocol.Ended;
                _chatPanel.gameObject.SetActive(showChat);
                if (!showChat && _chatOpen) CloseChatInput();
            }
        }

        /// <summary>남은 시간 막대: 이번 단계에서 본 가장 긴 남은 시간을 100%로 본다.</summary>
        private void UpdateTimerBar(PublicState s)
        {
            if (_timerBar == null || s == null) return;
            string key = s.turn + "|" + s.phase + "|" + s.selectionIndex + "|" + s.publicSelectionIndex + "|" + s.developerRevision;
            float left = (float)_clock.RemainingExact(s, UiTime);
            if (key != _timerKey) { _timerKey = key; _timerMax = 0f; }
            _timerMax = Mathf.Max(_timerMax, left);
            float f = _timerMax > 0f ? Mathf.Clamp01(left / _timerMax) : 0f;
            _timerBar.rectTransform.anchorMax = new Vector2(f, 1);
        }

        private void RefreshAugmentList(PortfolioState portfolio)
        {
            string[] augments = portfolio?.augments ?? new string[0];
            string scope = (Store.Public?.turn ?? 0) + "|" + string.Join(",", augments);
            bool scopeReset = scope != _augmentReadyScope;
            if (scopeReset)
            {
                _augmentReadyScope = scope;
                _readyAugmentKeys.Clear();
                _failedAugmentKeys.Clear();
            }
            string key = scope + "|" + (portfolio?.processedDay ?? 0) + "|" + (portfolio?.downturnEntries ?? 0) + "|" + (portfolio?.diversifyDays ?? 0)
                + "|" + (portfolio?.leverageTurn ?? 0) + ":" + (portfolio?.leverageUses ?? 0) + ":" + portfolio?.leverageCompany + ":" + (portfolio?.leverageLiquidated ?? false) + ":" + (portfolio?.leverageReturnBps ?? 0)
                + "|" + string.Join(";", (portfolio?.holdings ?? new PortfolioHolding[0]).Select(h =>
                h.companyId + ":" + h.shares + ":" + h.activeShares + ":" + h.buyDays + ":" + h.heldDays + ":" + h.totalHeldDays + ":" + h.shortReturnBps + ":" + h.soldInTurn + ":" + h.shortLiquidated + ":" + h.steadyBuyReady + ":" + h.holdToEndReady + ":" + h.longTermReady + ":" + h.majorShareholderReady + ":" + h.majorShareholderBanked + ":" + h.estimatedAugmentBonus));
            if (key == _augmentKey) return;
            _augmentKey = key; UiKit.Clear(_augmentList);
            var nextReady = new HashSet<string>();
            var nextFailed = new HashSet<string>();
            bool canBurst = !scopeReset && Store.Public?.phase == Protocol.Investment;
            float totalHeight = 0f;
            for (int i = 0; i < augments.Length; i++)
            {
                var row = UiKit.Rect(_augmentList, "Augment_" + augments[i]);
                row.anchorMin = new Vector2(0, 1); row.anchorMax = new Vector2(1, 1); row.pivot = new Vector2(0, 1);
                float h = BuildAugmentProgressRow(row, augments[i], portfolio, nextReady, nextFailed, canBurst);
                row.offsetMin = new Vector2(0, -(totalHeight + h)); row.offsetMax = new Vector2(0, -totalHeight);
                totalHeight += h;
            }
            _augmentList.sizeDelta = new Vector2(0, totalHeight);
            float viewHeight = ((RectTransform)_augmentList.parent).rect.height;
            if (viewHeight > 0f && totalHeight <= viewHeight)
                _augmentList.anchoredPosition = new Vector2(_augmentList.anchoredPosition.x, 0f);
            bool anyJustReady = canBurst && nextReady.Any(k => !_readyAugmentKeys.Contains(k));
            bool anyJustFailed = canBurst && nextFailed.Any(k => !_failedAugmentKeys.Contains(k));
            var newlyShortLiq = canBurst
                ? nextFailed.Where(k => k.StartsWith("DOWNTURN_EXPLORER:liq:") && !_failedAugmentKeys.Contains(k))
                    .Select(k => k.Substring("DOWNTURN_EXPLORER:liq:".Length)).ToArray()
                : Array.Empty<string>();
            _readyAugmentKeys.Clear();
            foreach (var rk in nextReady) _readyAugmentKeys.Add(rk);
            _failedAugmentKeys.Clear();
            foreach (var fk in nextFailed) _failedAugmentKeys.Add(fk);

            if (_augmentFx != null)
            {
                _augmentFx.SetReady(nextReady.Count > 0);
                if (anyJustReady)
                {
                    _augmentFx.PlayUltReadyBurst("★ 증강 발동!");
                    UiSound.Play(UiSound.Kind.ResultGood);
                }
                if (anyJustFailed)
                {
                    _augmentFx.PlayFailFlash();
                    UiSound.Play(UiSound.Kind.Warning);
                }
            }
            if (newlyShortLiq.Length > 0)
                ShowBannerAlways(Palette.BadText("<b>하락장 탐색기 강제 종료!</b>") + " [" + string.Join(", ", newlyShortLiq) + "] 투자금 손실이 -50% 이상이 되어 매도 투자가 강제 종료되었습니다.");
        }

        private float BuildAugmentProgressRow(
            RectTransform row, string id, PortfolioState portfolio,
            HashSet<string> nextReady, HashSet<string> nextFailed, bool canBurst)
        {
            var holdings = portfolio?.holdings ?? new PortfolioHolding[0];
            var active = holdings.Where(h => h.shares > 0).ToArray();
            var augmentName = UiKit.Label(row,
                "<color=#B39C74><size=10>" + StockRules.Category(id) + "</size></color>\n<b>" + StockRules.Name(id) + "</b>",
                12, Palette.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            augmentName.lineSpacing = 1.05f;
            UiKit.Place(augmentName.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(2, -2), new Vector2(134, 34));

            int emittedCount = 0;
            void Emit(string itemKey, string name, float progress, bool ready, string labelText, int index, bool failed = false)
            {
                emittedCount = Math.Max(emittedCount, index + 1);
                bool justReady = false;
                if (ready)
                {
                    nextReady.Add(itemKey);
                    if (canBurst && !_readyAugmentKeys.Contains(itemKey)) justReady = true;
                }
                if (failed) nextFailed.Add(itemKey);
                BuildSingleGaugeRow(row, name, progress, ready, labelText, index, failed, justReady);
            }
            float RowHeight() => 44f + Math.Max(1, emittedCount) * 68f;

            if (id == "STEADY_BUY" || id == "HOLD_TO_END")
            {
                var targets = (id == "STEADY_BUY"
                    ? active.OrderByDescending(v => v.steadyBuyReady ? 2 : (v.buyDays >= StockRules.SteadyBuyMinDays && v.heldDays >= StockRules.SteadyBuyMinHeldDays ? 1 : 0))
                        .ThenByDescending(v => v.liveProfit > 0 ? 1 : 0).ThenByDescending(v => v.liveProfit)
                        .ThenByDescending(v => v.shares).ThenByDescending(v => v.heldDays).ThenBy(v => v.companyId)
                    : active.OrderByDescending(v => v.holdToEndReady ? 3 : (!v.soldInTurn && v.heldDays >= StockRules.HoldToEndMinHeldDays ? 2 : (!v.soldInTurn ? 1 : 0)))
                        .ThenByDescending(v => v.liveProfit > 0 ? 1 : 0).ThenByDescending(v => v.liveProfit)
                        .ThenByDescending(v => v.shares).ThenByDescending(v => v.heldDays).ThenBy(v => v.companyId))
                    .ToArray();
                if (targets.Length == 0)
                {
                    string waitDesc = id == "STEADY_BUY"
                        ? "최대 2기업 · 3회/15일"
                        : "1기업 한정 · 20일+미매도";
                    Emit(id + ":empty", "CompanyProgress_Empty", 0f, false, "<b>진행 대기</b>\n<size=10>" + waitDesc + "</size>", 0);
                    return RowHeight();
                }
                for (int i = 0; i < targets.Length; i++)
                {
                    var h = targets[i];
                    if (id == "STEADY_BUY")
                    {
                        float progress = (Mathf.Clamp01(h.buyDays / (float)StockRules.SteadyBuyMinDays) + Mathf.Clamp01(h.heldDays / (float)StockRules.SteadyBuyMinHeldDays)) * .5f;
                        bool ready = h.steadyBuyReady;
                        bool met = h.buyDays >= StockRules.SteadyBuyMinDays && h.heldDays >= StockRules.SteadyBuyMinHeldDays;
                        string detail = "매수 " + Math.Min(StockRules.SteadyBuyMinDays, h.buyDays) + "/" + StockRules.SteadyBuyMinDays
                            + " · 보유 " + Math.Min(StockRules.SteadyBuyMinHeldDays, h.heldDays) + "/" + StockRules.SteadyBuyMinHeldDays
                            + (ready ? "\n<color=#7DD3FC>수익 3배 발동</color>" : met ? "\n<color=#B39C74>2기업 한도 도달</color>" : "\n충족 시 3배");
                        Emit(id + ":" + h.companyId, "CompanyProgress_" + h.companyId, progress, ready, "<b>" + h.companyId + "</b>\n<size=10>" + detail + "</size>", i);
                    }
                    else
                    {
                        bool failed = h.soldInTurn;
                        bool ready = !failed && h.holdToEndReady;
                        bool capped = !failed && !ready && i >= StockRules.HoldToEndMaxCompanies && h.heldDays >= StockRules.HoldToEndMinHeldDays && (portfolio?.processedDay ?? 0) >= 30;
                        float progress = failed ? 0f : Mathf.Clamp01(h.heldDays / (float)StockRules.HoldToEndMinHeldDays);
                        string detail = failed
                            ? "<color=#FF6B6B>중간 매도 실격</color>\n전량 청산 후 재도전"
                            : ready
                                ? "보유 " + Math.Min(StockRules.HoldToEndMinHeldDays, h.heldDays) + "/" + StockRules.HoldToEndMinHeldDays + "일\n<color=#7DD3FC>수익 4배 발동</color>"
                                : capped
                                    ? "보유 20/20일\n<color=#B39C74>1기업 한도 도달</color>"
                                    : h.heldDays >= StockRules.HoldToEndMinHeldDays
                                        ? "보유 20/20일\n30일까지 미매도 (1기업)"
                                        : "보유 " + h.heldDays + "/20일\n마지막 날까지 (1기업)";
                        Emit(id + ":" + h.companyId, "CompanyProgress_" + h.companyId, progress, ready, "<b>" + h.companyId + "</b>\n<size=10>" + detail + "</size>", i, failed);
                    }
                }
                return RowHeight();
            }

            if (id == "LONG_TERM")
            {
                var targets = active
                    .OrderByDescending(h => h.longTermReady ? 2 : (h.heldDays >= 10 ? 1 : 0))
                    .ThenByDescending(h => h.liveProfit > 0 ? 1 : 0).ThenByDescending(h => h.liveProfit)
                    .ThenByDescending(h => h.shares)
                    .ThenByDescending(h => h.heldDays)
                    .ThenBy(h => h.companyId)
                    .ToArray();
                if (targets.Length == 0)
                {
                    Emit(id + ":empty", "CompanyProgress_Empty", 0f, false, "<b>진행 대기</b>\n<size=10>최대 2기업 · 10일 2배</size>", 0);
                    return RowHeight();
                }
                for (int i = 0; i < targets.Length; i++)
                {
                    var h = targets[i];
                    int days = h.heldDays;
                    bool ready = h.longTermReady;
                    float progress = Mathf.Clamp01(days / 10f);
                    string detail = ready
                        ? "연속 " + Math.Min(10, days) + "/10일\n<color=#7DD3FC>수익 2배 발동</color>"
                        : days >= 10
                            ? "연속 10/10일\n<color=#B39C74>2기업 한도 도달</color>"
                            : "연속 " + days + "/10일\n최대 2기업 · 2배";
                    Emit(id + ":" + h.companyId, "CompanyProgress_" + h.companyId, progress, ready, "<b>" + h.companyId + "</b>\n<size=10>" + detail + "</size>", i);
                }
                return RowHeight();
            }

            if (id == "MAJOR_SHAREHOLDER")
            {
                var top = holdings.Where(h => h.shares > 0 || h.majorShareholderBanked)
                    .OrderByDescending(h => h.shares > StockRules.PersonalLimit ? 2 : (h.majorShareholderBanked ? 1 : 0))
                    .ThenByDescending(h => h.shares)
                    .ThenBy(h => h.companyId)
                    .ToArray();
                if (top.Length == 0)
                {
                    Emit(id + ":empty", "ConditionProgress", 0f, false, "<b>최대 15주 보유</b>\n<size=10>초과분 4배 (15주 2배)</size>", 0);
                    return RowHeight();
                }
                for (int i = 0; i < top.Length; i++)
                {
                    var h = top[i];
                    bool ready = h.shares > StockRules.PersonalLimit;
                    int excess = Math.Max(0, h.shares - StockRules.PersonalLimit);
                    float prog = h.shares == 0 && h.majorShareholderBanked ? 1f : Mathf.Clamp01(h.shares / 11f);
                    string label = ready
                        ? "<b>" + h.companyId + " " + h.shares + "/15주</b>\n<size=10><color=#7DD3FC>초과 " + excess + "주 4배</color></size>"
                        : h.majorShareholderBanked
                            ? (h.shares > 0
                                ? "<b>" + h.companyId + " " + h.shares + "/15주</b>\n<size=10><color=#5CF28F>초과분 4배 확보</color>\n11주+ 재발동</size>"
                                : "<b>" + h.companyId + " 청산</b>\n<size=10><color=#5CF28F>초과분 4배 확보</color></size>")
                            : "<b>" + h.companyId + " " + h.shares + "/15주</b>\n<size=10>10주 초과 시 4배</size>";
                    Emit(id + ":" + h.companyId, "CompanyProgress_" + h.companyId, prog, ready, label, i);
                }
                return RowHeight();
            }

            if (id == "DIVERSIFY")
            {
                int count = holdings.Count(h => Math.Abs(h.shares) >= StockRules.DiversifyMinShares);
                int days = portfolio?.diversifyDays ?? 0;
                bool ready = days >= StockRules.DiversifyTargetDays;
                float prog = Mathf.Clamp01((float)days / StockRules.DiversifyTargetDays);
                string label = ready
                    ? "<b>3기업 " + Math.Min(StockRules.DiversifyTargetDays, days) + "/" + StockRules.DiversifyTargetDays + "일</b>\n<size=10><color=#7DD3FC>수익1.5배·손실-40%</color></size>"
                    : "<b>3기업 " + days + "/" + StockRules.DiversifyTargetDays + "일</b>\n<size=10>충족 " + Math.Min(3, count) + "/3 · 손실-40%</size>";
                Emit(id + ":all", "ConditionProgress", prog, ready, label, 0);
                return RowHeight();
            }

            if (id == "HIDDEN_LOSS_CONTROL")
            {
                int curDay = Math.Min(30, Math.Max(1, (portfolio?.processedDay ?? 0) + 1));
                bool inHidden = curDay >= 26;
                if (!inHidden)
                {
                    int leftDays = 26 - curDay;
                    // 26일 보유 조건으로 오해하지 않도록 게이지는 0% 대기 상태로 두고, 발동까지 남은 일수만 안내
                    Emit(id + ":wait", "ConditionProgress", 0f, false,
                        "<b>26일차 대기</b>\n<size=10>D-" + leftDays + "일 · 0.5/2배</size>", 0);
                    return RowHeight();
                }
                var hiddenTargets = holdings.Where(h => h.shares != 0 || h.estimatedAugmentBonus != 0)
                    .OrderByDescending(h => Math.Abs(h.shares))
                    .ThenBy(h => h.companyId)
                    .ToArray();
                if (hiddenTargets.Length == 0)
                {
                    Emit(id + ":none", "ConditionProgress", 0f, false,
                        "<b>HIDDEN " + curDay + "/30</b>\n<size=10>종목 보유 시 발동</size>", 0);
                    return RowHeight();
                }
                for (int i = 0; i < hiddenTargets.Length; i++)
                {
                    var h = hiddenTargets[i];
                    Emit(id + ":" + h.companyId, "CompanyProgress_" + h.companyId, 1f, true,
                        "<b>" + h.companyId + "</b>\n<size=10><color=#7DD3FC>손실0.5·수익2배</color></size>", i);
                }
                return RowHeight();
            }

            if (id == "DOWNTURN_EXPLORER")
            {
                // 3개 기업 동시 매도 중 3번째가 강제 종료되어도 배너·경고가 누락/지연되지 않도록 전체 강제 종료 키를 먼저 등록한다
                foreach (var liq in holdings.Where(h => h.shortLiquidated))
                    nextFailed.Add(id + ":liq:" + liq.companyId);
                var shorts = holdings.Where(h => h.activeShares < 0 || h.shortLiquidated)
                    .OrderByDescending(h => h.activeShares < 0 ? 1 : 0)
                    .ThenByDescending(h => -h.activeShares)
                    .ThenBy(h => h.companyId)
                    .ToArray();
                if (shorts.Length == 0)
                {
                    Emit(id + ":wait", "ConditionProgress", 0f, false, "<b>하락 매도 대기</b>\n<size=10>최대 10주 · 수익·손실 ×2.5\n손실 -50% 시 종료</size>", 0);
                    return RowHeight();
                }
                for (int i = 0; i < shorts.Length; i++)
                {
                    var h = shorts[i];
                    if (h.shortLiquidated)
                    {
                        Emit(id + ":liq:" + h.companyId, "CompanyProgress_" + h.companyId, 0f, false,
                            "<b>" + h.companyId + " 종료</b>\n<size=10><color=#FF6B6B>손실 -50% 종료</color>\n이번 턴 재매도 불가</size>", i, failed: true);
                        continue;
                    }
                    int qty = -h.activeShares;
                    string sPct = (h.shortReturnBps >= 0 ? "+" : "") + (h.shortReturnBps / 100f).ToString("0.0") + "%";
                    string sCol = h.shortReturnBps < 0 ? "#FF6B6B" : "#5CF28F";
                    Emit(id + ":" + h.companyId, "CompanyProgress_" + h.companyId, Mathf.Clamp01(qty / (float)StockRules.DownturnShareLimit), true,
                        "<b>" + h.companyId + " " + qty + "/" + StockRules.DownturnShareLimit + "주</b>\n<size=10><color=" + sCol + ">" + sPct + "</color> · ×2.5</size>", i);
                }
                return RowHeight();
            }

            if (id == LeverageRules.Id)
            {
                int remain = LeverageRules.RemainingUses(portfolio);
                bool activeThisTurn = !string.IsNullOrEmpty(portfolio?.leverageCompany);
                bool liquidated = portfolio?.leverageLiquidated == true;
                int levBps = portfolio?.leverageReturnBps ?? 0;
                string levPct = (levBps >= 0 ? "+" : "") + (levBps / 100f).ToString("0.0") + "%";
                if (activeThisTurn && liquidated)
                {
                    string text = "<b>" + portfolio.leverageCompany + " 종료</b>\n<size=10><color=#FF6B6B>손실 -60% 종료</color>\n남은 " + remain + "/" + LeverageRules.MaxUses + "회</size>";
                    Emit(id + ":liq:" + portfolio.leverageCompany, "ConditionProgress", 0f, false, text, 0, failed: true);
                }
                else if (activeThisTurn)
                {
                    string retColor = levBps < 0 ? "#FF6B6B" : "#5CF28F";
                    string text = "<b>" + portfolio.leverageCompany + " ×" + LeverageRules.Multiplier + "</b>\n<size=10><color=" + retColor + ">" + levPct + "</color> · 남은 " + remain + "/" + LeverageRules.MaxUses + "</size>";
                    Emit(id + ":on:" + portfolio.leverageCompany, "ConditionProgress", 1f, true, text, 0);
                }
                else
                {
                    float prog = Mathf.Clamp01((float)remain / LeverageRules.MaxUses);
                    string text = remain > 0
                        ? "<b>남은 " + remain + "/" + LeverageRules.MaxUses + "회</b>\n<size=10>1기업 ×" + LeverageRules.Multiplier + " · 손실-60% 종료</size>"
                        : "<b>사용 완료 (0/" + LeverageRules.MaxUses + ")</b>\n<size=10>남은 횟수 없음</size>";
                    Emit(id + ":idle", "ConditionProgress", prog, false, text, 0);
                }
                return RowHeight();
            }

            if (id == ReverseRules.Id)
            {
                // 발동 순간에만 연출을 보여 주고, 5일 동안 남은 일수를 계속 세지는 않는다.
                bool usedNow = portfolio != null && Store.Public != null && portfolio.reverseUsedTurn == Store.Public.turn;
                string text = usedNow
                    ? "<b>이번 턴 사용 완료</b>\n<size=10>결과 화면에서 공개</size>"
                    : "<b>사용 가능 1/1</b>\n<size=10>전광판 칸 두 번 클릭 · 몰래</size>";
                Emit(id + (usedNow ? ":used" : ":ready"), "ConditionProgress", usedNow ? 0f : 1f, !usedNow, text, 0);
                return RowHeight();
            }
            if (id == HalveRules.Id)
            {
                bool usedNow = portfolio != null && Store.Public != null && portfolio.halveUsedTurn == Store.Public.turn;
                string text = usedNow
                    ? "<b>이번 턴 사용 완료</b>\n<size=10>다음 턴에 다시 1회</size>"
                    : "<b>사용 가능 1/1</b>\n<size=10>전광판 칸 두 번 클릭</size>";
                Emit(id + (usedNow ? ":used" : ":ready"), "ConditionProgress", usedNow ? 0f : 1f, !usedNow, text, 0);
                return RowHeight();
            }
            if (id == SnipeRules.Id)
            {
                bool usedNow = portfolio != null && Store.Public != null && portfolio.snipeUsedTurn == Store.Public.turn;
                string text = usedNow
                    ? "<b>이번 턴 사용 완료</b>\n<size=10>다음 턴에 다시 1회</size>"
                    : "<b>사용 가능 1/1</b>\n<size=10>전광판 칸 두 번 클릭</size>";
                Emit(id + (usedNow ? ":used" : ":ready"), "ConditionProgress", usedNow ? 0f : 1f, !usedNow, text, 0);
                return RowHeight();
            }

            Emit(id + ":default", "ConditionProgress", 1f, true, "<b>효과 적용 중</b>\n<size=10>조건 활성</size>", 0);
            return RowHeight();
        }

        private static void BuildSingleGaugeRow(RectTransform row, string name, float progress, bool ready, string labelText, int index, bool failed = false, bool justReady = false)
        {
            var item = UiKit.Rect(row, name);
            item.anchorMin = new Vector2(0, 1); item.anchorMax = new Vector2(1, 1); item.pivot = new Vector2(0, 1);
            const float rowH = 58f;
            const float firstTop = 44f;
            float itemTop = firstTop + index * 68f;
            item.offsetMin = new Vector2(0, -itemTop - rowH); item.offsetMax = new Vector2(0, -itemTop);

            if (ready || failed)
            {
                var strip = UiKit.Panel(item, "RowGlow",
                    ready ? new Color32(0x16, 0x4E, 0x7A, 0x88) : new Color32(0x6B, 0x16, 0x1E, 0x80), rounded: true);
                UiKit.Stretch(strip.rectTransform, 0, 2, 0, 2);
            }

            const float gaugeSize = 38f;
            const float gaugeX = 3f;
            if (ready)
            {
                // 궁극기 찼을 때 원형 링 뒤쪽 맥동 광채
                var halo = UiKit.Panel(item, "UltHalo", new Color32(0x38, 0xBD, 0xF8, 0x66));
                UiKit.Place(halo.rectTransform, new Vector2(0, .5f), new Vector2(.5f, .5f), new Vector2(gaugeX + gaugeSize * 0.5f, 0), new Vector2(gaugeSize + 10f, gaugeSize + 10f));
                halo.sprite = ProgressRing; halo.type = Image.Type.Simple; halo.preserveAspect = true;
                halo.gameObject.AddComponent<UltRingPulseFx>().Init(halo);
            }

            var back = UiKit.Panel(item, "GaugeBack", new Color(0.08f, 0.07f, 0.06f, .95f));
            UiKit.Place(back.rectTransform, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(gaugeX, 0), new Vector2(gaugeSize, gaugeSize));
            back.sprite = ProgressRing; back.type = Image.Type.Simple; back.preserveAspect = true;

            Color ringColor = failed ? new Color32(0xEF, 0x44, 0x44, 0xFF)
                : ready ? new Color32(0x38, 0xBD, 0xF8, 0xFF)
                : (progress > 0f ? new Color32(0xEA, 0xB3, 0x08, 0xFF) : new Color32(0x8A, 0x70, 0x43, 0xFF));
            var fill = UiKit.Panel(item, "GaugeFill", ringColor);
            UiKit.Place(fill.rectTransform, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(gaugeX, 0), new Vector2(gaugeSize, gaugeSize));
            fill.sprite = ProgressRing; fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Radial360;
            fill.fillOrigin = 2; fill.fillClockwise = true; fill.fillAmount = (ready || failed) ? 1f : Mathf.Clamp01(progress); fill.preserveAspect = true;

            string centerText = failed ? "×" : ready ? "✓" : Mathf.RoundToInt(Mathf.Clamp01(progress) * 100f) + "%";
            Color centerColor = failed ? new Color32(0xFE, 0xCA, 0xCA, 0xFF)
                : ready ? new Color32(0xE0, 0xF2, 0xFE, 0xFF)
                : (progress > 0f ? Palette.Text : Palette.SubText);
            var percent = UiKit.Label(item, centerText, (ready || failed) ? 18 : 10, centerColor, TextAnchor.MiddleCenter, FontStyle.Bold);
            UiKit.Place(percent.rectTransform, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(gaugeX, 0), new Vector2(gaugeSize, gaugeSize));

            if (justReady)
                UltWaveFx.Spawn(item, new Vector2(gaugeX + gaugeSize * 0.5f, 0f), gaugeSize, ProgressRing);

            var text = UiKit.Label(item, labelText, 11, Palette.Text, TextAnchor.MiddleLeft);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.lineSpacing = 1.05f;
            UiKit.Stretch(text.rectTransform, 46, 2, 2, 2);
        }

        private static string AugmentProgressLine(string id, PortfolioHolding[] holdings, int processedDay)
        {
            var all = holdings ?? new PortfolioHolding[0];
            var active = all.Where(h => h.shares > 0).ToArray();
            if (id == "STEADY_BUY")
            {
                var rows = active.OrderByDescending(v => v.steadyBuyReady ? 1 : 0).ThenByDescending(v => v.shares).ThenByDescending(v => v.heldDays).ThenBy(v => v.companyId).Take(StockRules.SteadyBuyMaxCompanies).ToArray();
                if (rows.Length == 0) return "아직 매수 전 (최대 2기업 · 3회/15일)";
                return string.Join("\n", rows.Select(h => h.companyId + " · 매수 " + Math.Min(StockRules.SteadyBuyMinDays, h.buyDays) + "/" + StockRules.SteadyBuyMinDays + " · 보유 " + Math.Min(StockRules.SteadyBuyMinHeldDays, h.heldDays) + "/" + StockRules.SteadyBuyMinHeldDays + (h.steadyBuyReady ? " ✓" : "")));
            }
            if (id == "HOLD_TO_END")
            {
                var rows = active.OrderByDescending(v => v.holdToEndReady ? 3 : (!v.soldInTurn && v.heldDays >= StockRules.HoldToEndMinHeldDays ? 2 : (!v.soldInTurn ? 1 : 0)))
                    .ThenByDescending(v => v.liveProfit > 0 ? 1 : 0).ThenByDescending(v => v.liveProfit)
                    .ThenByDescending(v => v.shares).ThenByDescending(v => v.heldDays).ThenBy(v => v.companyId).Take(StockRules.HoldToEndMaxCompanies).ToArray();
                if (rows.Length == 0) return "아직 보유 전 (1기업 한정)";
                return string.Join("\n", rows.Select(h => h.companyId + " · " + (h.soldInTurn ? "<color=#FF6B6B>중간 매도 실격</color>" : "보유 " + Math.Min(StockRules.HoldToEndMinHeldDays, h.heldDays) + "/" + StockRules.HoldToEndMinHeldDays + (h.holdToEndReady ? " ✓" : " · 30일까지 미매도 필요"))));
            }
            if (id == "LONG_TERM")
            {
                var rows = active.OrderByDescending(v => v.longTermReady ? 1 : 0).ThenByDescending(v => v.heldDays).ThenBy(v => v.companyId).Take(StockRules.LongTermMaxCompanies).ToArray();
                if (rows.Length == 0) return "아직 보유 전 (턴당 최대 2기업)";
                return string.Join("\n", rows.Select(h => h.companyId + " · 연속 보유 " + Math.Min(10, h.heldDays) + "/10일" + (h.longTermReady ? " ✓" : "")));
            }
            if (id == "MAJOR_SHAREHOLDER")
            {
                int maxShares = all.Select(h => h.shares).DefaultIfEmpty(0).Max();
                bool ready = maxShares > StockRules.PersonalLimit;
                bool banked = all.Any(h => h.majorShareholderBanked);
                return "현재 최대 " + maxShares + "/15주"
                    + (ready ? " · 초과 " + (maxShares - StockRules.PersonalLimit) + "주 4배 발동 ✓" : banked ? " · 이전 초과분 4배 확보" : " · 10주 초과분 4배(15주 시 전체 2배)");
            }
            if (id == "DIVERSIFY")
            {
                int count = all.Count(h => Math.Abs(h.shares) >= StockRules.DiversifyMinShares);
                return "3주+ 보유 " + count + "/3기업 · 손실 -40%" + (count >= StockRules.DiversifyMinCompanies ? " · 8일 시 1.5배" : "");
            }
            if (id == "HIDDEN_LOSS_CONTROL")
            {
                int curDay = Math.Min(30, Math.Max(1, processedDay + 1));
                if (curDay < 26)
                    return "26일차 발동 대기 (D-" + (26 - curDay) + "일) · 26~30일 보유 종목 손실 0.5배 / 수익 2배";
                var held = all.Where(h => h.shares != 0 || h.estimatedAugmentBonus != 0).ToArray();
                if (held.Length == 0)
                    return "HIDDEN 구간 (" + curDay + "/30일) · 종목 보유 시 적용";
                return "HIDDEN 구간 적용 중 (" + string.Join(", ", held.Select(h => h.companyId)) + ") ✓";
            }
            if (id == "DOWNTURN_EXPLORER")
            {
                var shorts = all.Where(h => h.activeShares < 0).ToArray();
                var liqs = all.Where(h => h.shortLiquidated).Select(h => h.companyId).ToArray();
                string liqText = liqs.Length > 0 ? " · <color=#FF6B6B>강제종료(" + string.Join(",", liqs) + ")</color>" : "";
                return (shorts.Length == 0 ? "하락 매도 대기 (최대 10주 · 수익·손실 ×2.5 · 투자금 손실 -50% 종료)" : "매도 보유: " + string.Join(", ", shorts.Select(h => h.companyId + " " + (-h.activeShares) + "/10주"))) + liqText;
            }
            if (id == LeverageRules.Id)
            {
                return "지정 1기업(" + LeverageRules.MaxUses + "회) · 수익·손실 ×" + LeverageRules.Multiplier + " · 투자금 손실 -60% 강제 종료";
            }
            return "효과 적용 중";
        }

        private static Sprite _progressRing;
        private static Sprite ProgressRing
        {
            get
            {
                if (_progressRing != null) return _progressRing;
                const int size = 128;
                const float outer = 62f;
                const float inner = 49f;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.DontSave
                };
                var pixels = new Color32[size * size];
                Vector2 center = new Vector2(size * .5f, size * .5f);
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x + .5f, y + .5f), center);
                    float alpha = Mathf.Clamp01(Mathf.Min(outer - distance, distance - inner) + 1f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
                texture.SetPixels32(pixels);
                texture.Apply();
                _progressRing = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
                _progressRing.hideFlags = HideFlags.DontSave;
                return _progressRing;
            }
        }

        private void UpdateBanner()
        {
            // 공용 정보 차례 안내가 같은 자리에 떠 있으면 알림은 잠시 기다린다(바탕이 없어 글자가 겹치지 않게)
            if (_turnNotice != null && _turnNotice.gameObject.activeSelf) { _bannerGroup.alpha = 0f; return; }
            if (_bannerLeft <= 0f && _bannerQueue.Count > 0)
            {
                _bannerText.text = _bannerQueue.Dequeue();
                FitBox(_bannerBox, _bannerText);
                _bannerLeft = _bannerQueue.Count > 2 ? 1.5f : BannerSeconds; // 밀려 있으면 빨리 넘김
            }
            if (_bannerLeft > 0f)
            {
                _bannerLeft -= Time.unscaledDeltaTime;
                _bannerGroup.alpha = Mathf.Clamp01(_bannerLeft / 0.4f);
            }
            else
            {
                _bannerGroup.alpha = 0f;
            }
        }

        // ------------------------------------------------------------------
        // 동작
        // ------------------------------------------------------------------

        /// <summary>교환 턴 동안은 위쪽 안내 띠가 가려지지 않게 일반 알림을 띄우지 않는다(오류 알림은 띄움).</summary>
        private bool SwapQuiet => Store.Public?.swapTurn == true && (Store.Public.phase == Protocol.Info || Store.Public.phase == Protocol.Investment || Store.Public.phase == Protocol.Reveal);
        private static float SwapCeremonySeconds(Scoreboard board) => 1.2f + board.rows.Count(r => r != null && !string.IsNullOrEmpty(r.swapAccountId)) * 1.3f + 4.5f;

        public void ShowBanner(string message) { if (!SwapQuiet) ShowBannerAlways(message); }
        public void ShowBannerAlways(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            _bannerQueue.Enqueue(message);
        }

        private void ClearBanners()
        {
            _bannerQueue.Clear(); _bannerLeft = 0f;
            _bannerText.text = ""; _bannerGroup.alpha = 0f;
        }

        /// <summary>0 = 매수 창, 1 = 정보 구매 창.</summary>
        private bool _zoomFromTrade;
        public void ShowPage(int index)
        {
            _pageTarget = Mathf.Clamp01(index);
            if (index == 0) _zoomFromTrade = false;
            if (_pageTarget < .5f) _infoPage?.Collapse();
        }

        private void OnDoneClicked()
        {
            var pub = Store.Public;
            if (Application.isPlaying && pub != null && !pub.developerMode
                && (pub.phase == Protocol.Result || pub.phase == Protocol.Reveal)
                && Time.unscaledTime - _phaseEnteredAt < 0.8f)
                return;
            var status = _c.CompleteStep();
            if (status == CommandStatus.Sent && Store.Public?.developerMode != true)
                ShowBanner(Store.Public?.phase == Protocol.Investment ? Palette.GoodText("주문을 확정했습니다.") : Palette.GoodText("완료했습니다.") + " 다른 참가자를 기다립니다.");
        }

        // ------------------------------------------------------------------
        // 팝업(마우스 올림)
        // ------------------------------------------------------------------

        internal void ShowPlayerPopup(RankRow row, RectTransform slot)
        {
            if (row == null) return;
            _popupPlayerId = row.PlayerId;
            _popupAnchor = slot;
            bool stock = Store.Public?.stockSystem == true;
            var popup = OpenPopup(stock ? new Vector2(460, 540) : new Vector2(320, 230));
            PositionNextTo(popup, slot, rightSide: true);

            var r = row.Score;
            if (stock)
            {
                ShowStockPlayerPopup(popup, row, r);
                return;
            }
            string displayName = string.IsNullOrEmpty(row.Name) ? row.PlayerId : row.Name;
            string title = "<b>" + displayName + "</b>";
            string body = r == null
                ? "\n<color=#B39C74>아직 정산 결과가 없습니다.</color>"
                : "\n이번 턴 수익률  <b><color=#" + ColorUtility.ToHtmlStringRGB(Palette.ForBps(r.turnReturnBps)) + ">" + DisplayFormat.Percent(r.turnReturnBps) + "</color></b>"
                  + "\n누적 손익  <b>" + DisplayFormat.SignedMoney(r.cumulativeProfit) + "</b>   ·   누적 수익률  <b>" + DisplayFormat.Percent(r.cumulativeReturnBps) + "</b>"
                  + "\n총자산  <b>" + DisplayFormat.Money(r.totalAssets) + "</b>";
            if (stock)
            {
                var augments = Store.Public.players?.FirstOrDefault(p => p.playerId == row.PlayerId)?.augments ?? System.Array.Empty<string>();
                body += "\n\n<b>보유 증강 (" + augments.Length + "/1)</b>\n" + (augments.Length == 0 ? "선택한 증강이 없습니다." :
                    string.Join("\n\n", augments.Select(id => StockRules.Category(id) + "\n<b>" + StockRules.Name(id) + "</b> · " + StockRules.Description(id))));
            }
            var text = UiKit.Label(popup, title + body, 14, Palette.Text, TextAnchor.UpperLeft);
            UiKit.Stretch(text.rectTransform, 14, 10, 14, stock ? 112 : (r?.returnHistory?.Length > 0 ? 112 : 10));

            if (stock)
            {
                var augmentIds = Store.Public.players?.FirstOrDefault(p => p.playerId == row.PlayerId)?.augments ?? System.Array.Empty<string>();
                float gap = 84f;
                float start = -(augmentIds.Length - 1) * gap * 0.5f;
                for (int i = 0; i < augmentIds.Length; i++)
                {
                    var artwork = AugmentArtwork.Create(popup, augmentIds[i], 72);
                    UiKit.Place(artwork, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(start + i * gap, 20), new Vector2(72, 72));
                }
            }

            if (r?.returnHistory != null && r.returnHistory.Length > 0)
                AddTrendChart(popup, new[] { r }, new Vector2(14, stock ? 108 : 12), 92);
        }

        private void ShowStockPlayerPopup(RectTransform popup, RankRow row, ScoreRow score)
        {
            string displayName = string.IsNullOrEmpty(row.Name) ? row.PlayerId : row.Name;
            string title = "<b>" + displayName + "</b>";
            string summary;
            if (score == null && row.LiveAssets.HasValue)
            {
                long liveAssets = row.LiveAssets.Value;
                long cumulativeProfit = liveAssets - StockRules.InitialAssets;
                double returnBps = StockRules.InitialAssets <= 0 ? 0d
                    : (double)cumulativeProfit * 10000d / StockRules.InitialAssets;
                int cumulativeReturnBps = returnBps <= int.MinValue ? int.MinValue
                    : returnBps >= int.MaxValue ? int.MaxValue : (int)returnBps;
                summary = "\n누적 손익 <b>" + DisplayFormat.SignedMoney(cumulativeProfit) + "</b> · 누적 수익률 <b>"
                    + DisplayFormat.Percent(cumulativeReturnBps) + "</b>"
                    + "\n총자산 <b>" + DisplayFormat.Money(liveAssets) + "</b>";
            }
            else
                summary = score == null && !row.LiveAssets.HasValue
                ? "\n<color=#7A6748>아직 정산 결과가 없습니다.</color>"
                : "\n이번 턴 수익률 <b><color=#" + ColorUtility.ToHtmlStringRGB(Palette.ForBps(score.turnReturnBps)) + ">" + DisplayFormat.Percent(score.turnReturnBps) + "</color></b>"
                  + "\n누적 손익 <b>" + DisplayFormat.SignedMoney(score.cumulativeProfit) + "</b> · 누적 수익률 <b>" + DisplayFormat.Percent(score.cumulativeReturnBps) + "</b>"
                  + "\n총자산 <b>" + DisplayFormat.Money(score.totalAssets) + "</b>";
            if (row.HasSwapOperator)
            {
                string opHex = ColorUtility.ToHtmlStringRGB(Palette.Player(row.SwapOperatorId));
                string opName = string.IsNullOrEmpty(row.SwapOperatorName) ? row.SwapOperatorId : row.SwapOperatorName;
                int opBps = row.SwapOperatedReturnBps.Value;
                string deltaText = opBps < 0
                    ? "<color=#EF4444><b>" + DisplayFormat.Percent(-opBps, false) + " 하락</b></color>"
                    : opBps > 0
                        ? "<color=#22C55E><b>" + DisplayFormat.Percent(opBps, false) + " 상승</b></color>"
                        : "<b>0% 변동 없음</b>";
                summary += "\n교환 턴 운용 <b><color=#" + opHex + ">" + opName + "</color></b> · " + deltaText;
            }
            if (score != null && score.swapBonus > 0)
                summary += "\n<color=#FFD84D><b>★ 견제왕 보너스</b></color> <b>+" + DisplayFormat.Money(score.swapBonus) + "</b>";
            if (score != null && (score.turnBaseProfit != 0 || score.augmentBonus != 0))
                summary += "\n기본 수익 <b>" + DisplayFormat.SignedMoney(score.turnBaseProfit) + "</b> · 증강 보너스 <b>" + DisplayFormat.SignedMoney(score.augmentBonus) + "</b> (" + DisplayFormat.Percent(score.augmentBonusReturnBps) + ")";
            else if (score == null && row.AugmentProgress != null)
            {
                long estimatedBonus = row.RealizedAugmentBonus + row.AugmentProgress.Sum(h => h.estimatedAugmentBonus);
                long basis = row.StartingAssets.GetValueOrDefault() > 0 ? row.StartingAssets.Value : StockRules.InitialAssets;
                int estimatedBps = basis <= 0 ? 0 : (int)(estimatedBonus * 10000L / basis);
                if (estimatedBonus != 0)
                {
                    string bonusLabel = row.RealizedAugmentBonus != 0 && row.AugmentProgress.All(h => h.estimatedAugmentBonus == 0)
                        ? "증강 보너스" : "예상 증강 보너스";
                    summary += "\n" + bonusLabel + " <b>" + DisplayFormat.SignedMoney(estimatedBonus) + "</b> (" + DisplayFormat.Percent(estimatedBps) + ")";
                }
            }
            var summaryText = UiKit.Label(popup, title + summary, 14, Palette.Text, TextAnchor.UpperLeft);
            // 총자산 아래에 바로 증강 영역이 이어지도록 요약 영역의 하단 여백을 줄입니다.
            UiKit.Stretch(summaryText.rectTransform, 14, 10, 14, 130);

            var augmentIds = Store.Public.players?.FirstOrDefault(p => p.playerId == row.PlayerId)?.augments ?? System.Array.Empty<string>();
            var heading = UiKit.Label(popup, "<b>보유 증강 (" + augmentIds.Length + "/1)</b>", 14, Palette.Text, TextAnchor.UpperLeft);
            UiKit.Place(heading.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(14, -134), new Vector2(300, 24));

            for (int i = 0; i < augmentIds.Length; i++)
            {
                string id = augmentIds[i];
                var item = UiKit.Panel(popup, "PlayerAugment_" + id, Palette.Card, rounded: true);
                var itemTransform = item.rectTransform;
                itemTransform.anchorMin = new Vector2(0, 1);
                itemTransform.anchorMax = new Vector2(1, 1);
                itemTransform.pivot = new Vector2(.5f, 1);
                float top = 162 + i * 152;
                itemTransform.offsetMin = new Vector2(14, -top - 136);
                itemTransform.offsetMax = new Vector2(-14, -top);

                var artwork = AugmentArtwork.Create(item.transform, id, 82);
                UiKit.Place(artwork, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(8, 0), new Vector2(82, 82));
                string progress = AugmentProgressLine(id, row.AugmentProgress, Store.View?.portfolio?.processedDay ?? 0);
                var detail = UiKit.Label(item.transform,
                    StockRules.Category(id) + "\n<b>" + StockRules.Name(id) + "</b>\n" + progress + "\n" + StockRules.Description(id),
                    13, Palette.Text, TextAnchor.MiddleLeft);
                UiKit.Stretch(detail.rectTransform, 104, 8, 8, 8);
            }

            if (augmentIds.Length == 0)
            {
                var none = UiKit.Label(popup, "선택한 증강이 없습니다.", 13, Palette.SubText, TextAnchor.UpperLeft);
                UiKit.Place(none.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(14, -162), new Vector2(300, 24));
            }

            if (score?.returnHistory != null && score.returnHistory.Length > 0)
                AddTrendChart(popup, new[] { score }, new Vector2(14, 14), 92);
        }

        private void ShowAllPlayersPopup(RectTransform anchor)
        {
            var popup = OpenPopup(new Vector2(380, 250));
            PositionNextTo(popup, anchor, rightSide: false);
            var board = Store.Scoreboard;

            var title = UiKit.Label(popup, "<b>플레이어별 수익률 추이</b>   <size=12>클릭: 내 고유능력 상태 보기</size>", 14, Palette.Text, TextAnchor.UpperLeft);
            UiKit.Stretch(title.rectTransform, 14, 10, 14, 10);

            if (board?.rows == null || board.rows.Length == 0)
            {
                var none = UiKit.Label(popup, "아직 정산 결과가 없습니다.", 14, Palette.SubText);
                UiKit.Stretch(none.rectTransform, 14, 40, 14, 14);
                return;
            }

            var legend = string.Join("    ", board.rows.OrderBy(r => r.playerId).Select(r =>
                "<color=#" + ColorUtility.ToHtmlStringRGB(Palette.Player(r.playerId)) + ">■</color> " + LiveScreenModels.Name(Store.Public, r.playerId) + " " + DisplayFormat.Percent(r.cumulativeReturnBps)));
            var legendText = UiKit.Label(popup, legend, 12, Palette.Text, TextAnchor.UpperLeft);
            UiKit.Stretch(legendText.rectTransform, 14, 34, 14, 10);
            AddTrendChart(popup, board.rows, new Vector2(14, 14), 160);
        }

        private void AddTrendChart(RectTransform popup, IEnumerable<ScoreRow> rows, Vector2 margin, float height)
        {
            var list = rows.ToList();
            int maxAbs = 1000;
            int maxTurn = 10;
            foreach (var r in list)
                foreach (var p in r.returnHistory ?? new ReturnPoint[0])
                {
                    maxAbs = Mathf.Max(maxAbs, Mathf.Abs(p.returnBps));
                    maxTurn = Mathf.Max(maxTurn, p.turn);
                }
            float range = maxAbs * 1.2f;

            var rt = UiKit.Rect(popup, "Trend");
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(1, 0);
            rt.pivot = new Vector2(0.5f, 0);
            rt.offsetMin = new Vector2(margin.x + 30, margin.y + 12);
            rt.offsetMax = new Vector2(-margin.x, margin.y + height);
            var chart = rt.gameObject.AddComponent<LineChartGraphic>();
            chart.SetRange(0, maxTurn, -range, range);
            chart.AddHLine(0, Palette.Grid);
            foreach (var r in list)
            {
                var pts = (r.returnHistory ?? new ReturnPoint[0]).Where(p => p != null && p.turn > 0).OrderBy(p => p.turn).Select(p => new Vector2(p.turn, p.returnBps)).ToList();
                pts.Insert(0, Vector2.zero); // 시작 지점: 0턴 0%
                chart.AddSeries(pts, Palette.Player(r.playerId), 2.5f, 5f);
            }

            var top = UiKit.Label(rt, DisplayFormat.Percent((int)range), 9, Palette.SubText, TextAnchor.UpperRight);
            UiKit.Place(top.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(-2, 0), new Vector2(40, 12));
            var bottom = UiKit.Label(rt, DisplayFormat.Percent(-(int)range), 9, Palette.SubText, TextAnchor.LowerRight);
            UiKit.Place(bottom.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(-2, 0), new Vector2(40, 12));
            var xLabel = UiKit.Label(rt, "0턴" + new string(' ', 40) + maxTurn + "턴", 9, Palette.SubText, TextAnchor.UpperCenter);
            UiKit.Place(xLabel.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 1), new Vector2(0, -1), new Vector2(300, 12));
        }

        private RectTransform OpenPopup(Vector2 size)
        {
            UiKit.Clear(_popup);
            _dim.gameObject.SetActive(true);
            _dim.transform.SetAsLastSibling();
            _popup.SetAsLastSibling();
            _popup.gameObject.SetActive(true);

            var shadow = UiKit.Panel(_popup, "Shadow", new Color(0, 0, 0, 0.25f), rounded: true);
            UiKit.Stretch(shadow.rectTransform, -3, -1, -3, -5);
            var panel = UiKit.Panel(_popup, "Panel", Palette.Card, rounded: true);
            UiKit.Stretch(panel.rectTransform);
            _popup.sizeDelta = size;
            return panel.rectTransform;
        }

        private void PositionNextTo(RectTransform popup, RectTransform target, bool rightSide)
        {
            // 대상의 화면 위치를 Screen 좌표계로 옮겨 옆에 붙인다.
            var corners = new Vector3[4];
            target.GetWorldCorners(corners);
            var local = ScreenRect.InverseTransformPoint(rightSide ? corners[2] : corners[1]); // 오른쪽 위 / 왼쪽 위
            _popup.anchorMin = _popup.anchorMax = new Vector2(0.5f, 0.5f);
            _popup.pivot = rightSide ? new Vector2(0, 1) : new Vector2(1, 0);
            var pos = new Vector2(local.x + (rightSide ? 10 : -10), local.y);
            if (!rightSide) pos.y = ScreenRect.InverseTransformPoint(corners[0]).y; // 왼쪽 아래 기준으로 위로 펼침
            // 화면 밖으로 나가지 않게 보정
            var half = ScreenRect.rect.size * 0.5f;
            if (rightSide) pos.y = Mathf.Clamp(pos.y, -half.y + _popup.sizeDelta.y + 8, half.y - 8);
            _popup.anchoredPosition = pos;
        }

        internal void HidePopup()
        {
            _popupPlayerId = null;
            _popupAnchor = null;
            _dim.gameObject.SetActive(false);
            _popup.gameObject.SetActive(false);
        }

        private void RefreshOpenPlayerPopup()
        {
            if (_popup == null || !_popup.gameObject.activeSelf || string.IsNullOrEmpty(_popupPlayerId) || _popupAnchor == null)
                return;
            var row = RankRows().FirstOrDefault(r => r.PlayerId == _popupPlayerId);
            if (row == null) { HidePopup(); return; }
            ShowPlayerPopup(row, _popupAnchor);
        }
    }

    internal sealed class RankRow
    {
        public string PlayerId;
        public string SwapOperatorId;
        public string SwapOperatorName;
        public int? SwapOperatedReturnBps;
        public string Name;
        public int Rank;
        public bool Connected = true;
        public ScoreRow Score;
        public long? LiveAssets;
        public long? StartingAssets;
        public PortfolioHolding[] AugmentProgress;
        public long RealizedAugmentBonus;
        public bool HasSwapOperator => !string.IsNullOrEmpty(SwapOperatorId) && SwapOperatedReturnBps.HasValue;
        public bool HasAssets => LiveAssets.HasValue || Score != null;
        public long DisplayAssets => LiveAssets ?? Score?.totalAssets ?? 0;
    }

    internal sealed class RankSlot
    {
        private readonly int _index;
        private readonly Image _frame, _border, _inner, _icon, _iconFrame, _crown;
        public static readonly Color MineFrame = new Color32(0xF2, 0xE6, 0xCC, 0xFF); // 내 칸 = 밝은 크림 테두리(1등 골드와 구분)
        public static readonly Color LeaderFrame = new Color32(0xFF, 0xD2, 0x4C, 0xFF); // 1등 = 황금 오라
        public static readonly Color SwapTargetFrame = new Color32(0xEF, 0x44, 0x44, 0xFF); // 교환 턴에 내가 운용 중인 상대 계좌 = 빨간 테두리 강조
        private readonly Text _text, _assets, _gap, _rank, _rankDelta;
        private readonly RectTransform _rt;
        private readonly LeaderCrownFx _leaderFx;
        private RankRow _row;
        private string _delta = "";
        public string PlayerId => _row?.PlayerId;
        public RectTransform Rect => _rt;

        // 도트 테마(레퍼런스): 가로로 긴 상자 = 왼쪽 플레이어 얼굴 아이콘 + 이름(굵게) + 아래 작은 줄(총자산), 오른쪽 위 순위
        public static Vector2 PositionOf(int index) => new Vector2(0, -66 - index * 74);

        public RankSlot(RectTransform column, int index, TabletView owner)
        {
            _index = index;
            var bg = UiKit.Panel(column, "RankSlot" + (index + 1), Palette.CardBorder, rounded: true, raycast: true);
            _frame = bg;
            _rt = bg.rectTransform;
            UiKit.Place(_rt, new Vector2(0.5f, 1), new Vector2(0.5f, 1), PositionOf(index), new Vector2(140, 66));
            _border = UiKit.Panel(_rt, "Fill", Palette.Card, rounded: true);
            UiKit.Stretch(_border.rectTransform, 2, 2, 2, 2);
            var inner = UiKit.Panel(_rt, "Inner", Color.clear);
            _inner = inner;
            UiKit.Stretch(inner.rectTransform, 2, 2, 2, 2);

            // 얼굴 아이콘(플레이어 색으로 물든 도트 얼굴) + 어두운 받침
            var iconBack = UiKit.Panel(inner.transform, "IconBack", new Color32(0x1A, 0x12, 0x0C, 0xFF), rounded: true);
            UiKit.Place(iconBack.rectTransform, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(8, 0), new Vector2(36, 36));
            _iconFrame = iconBack;
            _icon = UiKit.Panel(iconBack.transform, "PlayerFace", Color.white);
            _icon.sprite = UiKit.PixelFace; _icon.preserveAspect = true;
            UiKit.Stretch(_icon.rectTransform, 3, 3, 3, 3);

            // 1등 도트 황금 왕관(플레이어 얼굴 머리 위에 둥실둥실)
            _crown = UiKit.Panel(iconBack.transform, "LeaderCrown", Color.white);
            _crown.sprite = UiKit.PixelCrown; _crown.preserveAspect = true;
            UiKit.Place(_crown.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 0f), new Vector2(0, -3f), new Vector2(26, 19));
            _crown.gameObject.SetActive(false);

            _leaderFx = bg.gameObject.AddComponent<LeaderCrownFx>();
            _leaderFx.Init(_rt, _frame, _border, _crown.rectTransform);

            // 이름(굵게) + 연결 끊김
            _text = UiKit.Label(inner.transform, "", 15, Palette.Text, TextAnchor.LowerLeft, FontStyle.Bold);
            _text.horizontalOverflow = HorizontalWrapMode.Overflow;
            _text.rectTransform.anchorMin = new Vector2(0, .5f); _text.rectTransform.anchorMax = new Vector2(1, 1);
            _text.rectTransform.offsetMin = new Vector2(52, 0); _text.rectTransform.offsetMax = new Vector2(-4, -6);
            // 순위(오른쪽 위, 작게)
            _rank = UiKit.Label(inner.transform, "", 11, Palette.SubText, TextAnchor.UpperRight);
            _rank.horizontalOverflow = HorizontalWrapMode.Overflow;
            _rank.rectTransform.anchorMin = new Vector2(1, 1); _rank.rectTransform.anchorMax = new Vector2(1, 1);
            _rank.rectTransform.pivot = new Vector2(1, 1);
            _rank.rectTransform.anchoredPosition = new Vector2(-32, -4); _rank.rectTransform.sizeDelta = new Vector2(34, 14);
            _rankDelta = UiKit.Label(inner.transform, "", 11, Palette.SubText, TextAnchor.UpperRight);
            _rankDelta.horizontalOverflow = HorizontalWrapMode.Overflow;
            _rankDelta.rectTransform.anchorMin = new Vector2(1, 1); _rankDelta.rectTransform.anchorMax = new Vector2(1, 1);
            _rankDelta.rectTransform.pivot = new Vector2(1, 1);
            _rankDelta.rectTransform.anchoredPosition = new Vector2(-6, -4); _rankDelta.rectTransform.sizeDelta = new Vector2(26, 14);
            // 아래 작은 줄: 총자산(왼쪽) + 1등과의 격차(아래)
            _assets = UiKit.Label(inner.transform, "", 10, Palette.SubText, TextAnchor.UpperLeft);
            _assets.name = "RankAssets";
            _assets.horizontalOverflow = HorizontalWrapMode.Overflow;
            _assets.rectTransform.anchorMin = new Vector2(0, 0); _assets.rectTransform.anchorMax = new Vector2(1, .5f);
            _assets.rectTransform.offsetMin = new Vector2(52, 12); _assets.rectTransform.offsetMax = new Vector2(-4, -1);

            _gap = UiKit.Label(inner.transform, "", 9, Palette.SubText, TextAnchor.LowerLeft);
            _gap.name = "RankGap";
            _gap.horizontalOverflow = HorizontalWrapMode.Wrap;
            _gap.verticalOverflow = VerticalWrapMode.Truncate;
            _gap.lineSpacing = 1.8f; // 1줄 유지하면서 긴 닉네임·운용 표시만 자동 축소
            _gap.resizeTextForBestFit = true;
            _gap.resizeTextMinSize = 7;
            _gap.resizeTextMaxSize = 9;
            _gap.rectTransform.anchorMin = new Vector2(0, 0); _gap.rectTransform.anchorMax = new Vector2(1, .5f);
            _gap.rectTransform.offsetMin = new Vector2(52, 2); _gap.rectTransform.offsetMax = new Vector2(-4, -10);

            // 저격! 조준 표시: 저격할 수 있을 때 마우스를 올리면 빨간 조준 칸이 뜨고, 한 번 누르면 '한 번 더!'로 바뀐다.
            _aim = UiKit.Panel(_rt, "SnipeAim", new Color32(0x4A, 0x0C, 0x10, 0xEC));
            UiKit.Stretch(_aim.rectTransform);
            UiKit.AddFrame(_aim, new Color32(0xFF, 0x3B, 0x3B, 0xFF));
            _aimText = UiKit.Label(_aim.transform, "", 13, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UiKit.Stretch(_aimText.rectTransform, 2, 2, 2, 2);
            _aimText.raycastTarget = false;
            _aim.gameObject.SetActive(false);

            // 플레이어 칸을 클릭해서 팝업을 고정하지 않고, 마우스가 칸 위에 있을 때만 표시합니다.
            // 칸에서 마우스가 벗어나면 즉시 숨겨서 이전처럼 팝업이 화면에 남지 않게 합니다.
            UiKit.Hover(bg.gameObject, () => { _hover = true; ApplySnipe(); owner.ShowPlayerPopup(_row, _rt); }, () => { _hover = false; ApplySnipe(); owner.HidePopup(); });
            // 저격!: 실시간 매매 중 저격 증강이 있으면 칸을 눌러 그 사람을 쏜다(두 번 눌러 확정).
            UiKit.Click(bg.gameObject, () => owner.OnRankSlotClicked(_row?.PlayerId));
        }

        private readonly Image _aim;
        private readonly Text _aimText;
        private bool _hover, _aimable, _armed;
        private int _blockedDays, _halvedHits, _reverseDays;
        private string _attackName = "저격";
        /// <summary>저격류 표시: aimable = 이 칸을 쏠 수 있음, armed = 한 번 눌러 둔 상태, attackName = 쏠 증강 이름(저격/반토막),
        /// blockedDays = 저격당해 매수 금지 남은 일수, halvedHits = 이번 턴 반토막 맞은 횟수.</summary>
        /// <param name="reverseDays">뒤집기!를 내가 이 사람에게 걸었을 때만: 남은 일수(내 화면에만 보임)</param>
        public void SetSnipe(bool aimable, bool armed, int blockedDays, string attackName = "저격", int halvedHits = 0, int reverseDays = 0)
        {
            if (_aimable == aimable && _armed == armed && _blockedDays == blockedDays && _attackName == attackName && _halvedHits == halvedHits && _reverseDays == reverseDays) return;
            _aimable = aimable; _armed = armed; _blockedDays = blockedDays; _attackName = attackName; _halvedHits = halvedHits; _reverseDays = reverseDays;
            ApplySnipe();
        }
        private string StatusBadge()
        {
            if (_blockedDays > 0) return "<color=#FF5A5A><b>매수 금지 " + _blockedDays + "일</b></color>";
            if (_halvedHits > 0) return "<color=#FF5A5A><b>수익 반토막" + (_halvedHits > 1 ? " ×" + _halvedHits : "") + "</b></color>";
            return null;
        }
        private void ApplySnipe()
        {
            bool show = _row != null && _aimable && (_hover || _armed);
            if (_aim.gameObject.activeSelf != show) _aim.gameObject.SetActive(show);
            if (show)
            {
                _aim.transform.SetAsLastSibling();
                // 아래 이름 글자가 비치지 않게 진한 바탕으로 덮는다(조준 중이면 더 밝은 빨강).
                _aim.color = _armed ? new Color32(0xA8, 0x16, 0x1C, 0xF5) : new Color32(0x4A, 0x0C, 0x10, 0xEC);
                _aimText.text = _armed ? "한 번 더 눌러\n<size=16>" + _attackName + "!</size>" : "<size=16>◎ " + _attackName + "</size>\n<size=10>클릭해서 조준</size>";
            }
            if (_row != null && StatusBadge() is string badge) _gap.text = badge;
        }

        /// <param name="fromIndex">이번에 순서가 바뀌었으면 이 플레이어가 있던 칸 번호, 아니면 -1</param>
        /// <param name="prevAssets">직전에 보여 준 총자산(없으면 null → 세는 효과 없음)</param>
        public void Set(RankRow row, string localPlayerId, int fromIndex = -1, long? prevAssets = null, float delay = 0f, long leaderAssets = 0L)
        {
            bool samePlayer = _row != null && row != null && _row.PlayerId == row.PlayerId;
            if (_row != null && (!samePlayer || row == null)) RankRiseFlameFx.Stop(_iconFrame.rectTransform);
            _row = row;
            _rt.gameObject.SetActive(row != null);
            if (row == null) return;

            if (fromIndex >= 0 && fromIndex != _index)
            {
                bool up = fromIndex > _index;
                _delta = up ? " <color=#22C55E>▲" + (fromIndex - _index) + "</color>" : " <color=#EF4444>▼" + (_index - fromIndex) + "</color>";
                if (up) _rt.SetAsLastSibling(); // 올라오는 칸이 위에 보이게
                UiAnim.Slide(_rt, PositionOf(fromIndex), PositionOf(_index), UiAnim.SlideSeconds, delay);
                if (up) {
                    UiAnim.Pulse(_rt, delay + UiAnim.SlideSeconds * 0.8f, 1.1f);
                    if (row.PlayerId == localPlayerId) RankRiseFlameFx.Play(_iconFrame.rectTransform, delay + UiAnim.SlideSeconds * 0.75f);
                }
                else if (row.PlayerId == localPlayerId) RankRiseFlameFx.Stop(_iconFrame.rectTransform);
            }
            else if (fromIndex >= 0 || !samePlayer) _delta = "";

            // 누구인지는 왼쪽 얼굴 아이콘 색으로 구분
            bool isLeader = row.Rank == 1 && row.HasAssets;
            bool mine = row.PlayerId == localPlayerId;
            bool isMySwapTarget = row.HasSwapOperator && row.SwapOperatorId == localPlayerId;
            _icon.color = Palette.Player(row.PlayerId);
            _rank.text = isLeader ? "<color=#FFD84D><b>1등</b></color>" : row.Rank > 0 ? row.Rank + "등" : "";
            _rankDelta.text = _delta;
            string dot = "<color=#" + ColorUtility.ToHtmlStringRGB(Palette.Player(row.PlayerId)) + ">●</color> ";
            _text.text = dot + (string.IsNullOrEmpty(row.Name) ? row.PlayerId : row.Name)
                + (row.Connected ? "" : " " + Palette.BadText("<size=10>끊김</size>"));
            // 교환 턴에 내가 운용 중인 카드는 빨간 테두리 우선 강조, 그 외 1등은 황금 테두리, 내 카드는 크림 테두리
            _frame.color = isMySwapTarget ? SwapTargetFrame : isLeader ? LeaderFrame : mine ? MineFrame : Palette.CardBorder;
            float edge = isMySwapTarget || isLeader || mine ? 3 : 2;
            UiKit.Stretch(_border.rectTransform, edge, edge, edge, edge);
            UiKit.Stretch(_inner.rectTransform, edge, edge, edge, edge);
            _border.color = isMySwapTarget ? new Color32(0x33, 0x16, 0x18, 0xFF)
                : isLeader ? new Color32(0x36, 0x26, 0x13, 0xFF) : Palette.Card;
            _crown.gameObject.SetActive(isLeader);
            _leaderFx.SetActive(isLeader, preserveFrameColor: isMySwapTarget);
            if (row.HasSwapOperator)
            {
                string opHex = ColorUtility.ToHtmlStringRGB(Palette.Player(row.SwapOperatorId));
                string opName = string.IsNullOrEmpty(row.SwapOperatorName) ? row.SwapOperatorId : row.SwapOperatorName;
                int rate = row.SwapOperatedReturnBps.Value;
                string move = rate < 0
                    ? "<color=#EF4444>" + DisplayFormat.Percent(-rate, false) + " 하락</color>"
                    : rate > 0
                        ? "<color=#22C55E>" + DisplayFormat.Percent(rate, false) + " 상승</color>"
                        : "<color=#B39C74>0%</color>";
                _gap.text = "<color=#" + opHex + "><b>" + opName + "</b></color> 운용 " + move;
            }
            else if (row.HasAssets && leaderAssets > 0)
            {
                long diff = row.DisplayAssets - leaderAssets;
                _gap.text = row.Rank == 1 ? "<color=#F2C94C>★ 선두</color>"
                    : diff == 0 ? "<color=#F2C94C>공동 선두</color>"
                    : "<color=#EF4444>1등과 " + FormatCompactWon(diff) + "</color>";
            }
            else _gap.text = "";
            if (StatusBadge() is string badge) _gap.text = badge;
            if (row.LiveAssets.HasValue)
            {
                long liveNow = row.LiveAssets.Value;
                UiAnim.Count(_assets, prevAssets ?? liveNow, liveNow, v => DisplayFormat.Money(v), UiAnim.CountSeconds, delay);
                return;
            }
            if (row.Score == null) { _assets.text = row.Connected ? "대기 중" : Palette.BadText("연결 끊김"); return; }
            long now = row.DisplayAssets;
            UiAnim.Count(_assets, prevAssets ?? now, now, v => DisplayFormat.Money(v), UiAnim.CountSeconds, delay);
        }

        public void PlayLeaderTakeover()
        {
            _leaderFx?.TriggerTakeoverBurst();
        }

        private static string FormatCompactWon(long delta)
        {
            string sign = delta < 0 ? "-" : "+";
            long abs = Math.Abs(delta);
            if (abs >= 100000000L) return sign + (abs / 100000000.0).ToString("0.#") + "억";
            if (abs >= 10000L) return sign + (abs / 10000L).ToString("N0") + "만";
            return sign + abs.ToString("N0") + "원";
        }
    }

    /// <summary>1등 플레이어 카드 전용 연출: 둥실 뜨는 도트 왕관 + 오버워치 스타일 좌측 수평 황금 화염 오라.</summary>
    internal sealed class LeaderCrownFx : MonoBehaviour
    {
        private static Sprite _glowSprite;
        private const int TexW = 64, TexH = 48;
        private RectTransform _card, _crown, _fireRoot;
        private Image _frame, _fill, _auraImg, _leftGlow;
        private Texture2D _auraTex;
        private Sprite _auraSprite;
        private Color32[] _auraPixels;
        private bool _active;
        private bool _preserveFrameColor;
        private float _t, _burst, _nextEmber, _texTimer;
        private readonly List<Ember> _embers = new List<Ember>();
        private readonly System.Random _rng = new System.Random();

        private struct Ember
        {
            public Image Img;
            public Vector2 Start, Velocity;
            public Color BaseColor;
            public float Age, Life;
        }

        private static Sprite GlowSprite
        {
            get
            {
                if (_glowSprite != null) return _glowSprite;
                const int s = 48;
                var tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.DontSave
                };
                var px = new Color32[s * s];
                for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float dx = (x - (s - 1) * 0.5f) / (s * 0.5f);
                    float dy = (y - (s - 1) * 0.5f) / (s * 0.5f);
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Pow(Mathf.Clamp01(1f - d), 2.0f);
                    px[y * s + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
                tex.SetPixels32(px);
                tex.Apply();
                _glowSprite = Sprite.Create(tex, new UnityEngine.Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f);
                _glowSprite.hideFlags = HideFlags.DontSave;
                return _glowSprite;
            }
        }

        private static float Smooth(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        public void Init(RectTransform card, Image frame, Image fill, RectTransform crown)
        {
            _card = card; _frame = frame; _fill = fill; _crown = crown;
            BuildLeftAura();
        }

        private void BuildLeftAura()
        {
            if (_card == null || _fireRoot != null) return;
            _fireRoot = UiKit.Rect(_card, "LeaderLeftAura");
            _fireRoot.anchorMin = _fireRoot.anchorMax = new Vector2(0f, 0.5f);
            _fireRoot.pivot = new Vector2(1f, 0.5f);
            _fireRoot.anchoredPosition = new Vector2(2f, 0f); // 카드 좌측 테두리에 딱 맞닿게 배치
            _fireRoot.sizeDelta = new Vector2(66f, 84f);
            _fireRoot.SetAsFirstSibling();

            // 외곽 넓은 앰버·황금 배광
            _leftGlow = UiKit.Panel(_fireRoot, "GoldBloom", new Color(1f, 0.56f, 0.08f, 0.52f), rounded: false, raycast: false);
            _leftGlow.sprite = GlowSprite;
            UiKit.Place(_leftGlow.rectTransform, new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-18f, 0f), new Vector2(76f, 84f));

            // 수평 제트 스트림 황금 화염 오라 텍스처(딥앰버 -> 밝은 골드 -> 백금 코어)
            _auraTex = new Texture2D(TexW, TexH, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
            _auraPixels = new Color32[TexW * TexH];
            _auraSprite = Sprite.Create(_auraTex, new UnityEngine.Rect(0, 0, TexW, TexH), new Vector2(0.5f, 0.5f), 100f);
            _auraSprite.hideFlags = HideFlags.DontSave;

            _auraImg = UiKit.Panel(_fireRoot, "FlowingAura", Color.white, rounded: false, raycast: false);
            _auraImg.sprite = _auraSprite;
            UiKit.Stretch(_auraImg.rectTransform);

            _fireRoot.gameObject.SetActive(false);
        }

        private void RenderAuraTexture(float time, float boost)
        {
            if (_auraTex == null || _auraPixels == null) return;
            for (int y = 0; y < TexH; y++)
            {
                float v = y / (float)(TexH - 1); // 0 = 아래, 1 = 위
                float cy = v - 0.5f;
                float outerV = Smooth(0.0f, 0.14f, v) * Smooth(1.0f, 0.86f, v);
                for (int x = 0; x < TexW; x++)
                {
                    float u = x / (float)(TexW - 1); // 0 = 맨 좌측 끝, 1 = 카드 좌측 테두리
                    float outerU = Smooth(0.0f, 0.18f, u);

                    // 1) 외곽 넓은 앰버 글로우(좌측으로 갈수록 자연스럽게 좁아지며 사라짐)
                    float outerHalfH = Mathf.Lerp(0.24f, 0.48f, Mathf.Pow(u, 0.55f));
                    float outerMask = Smooth(1.05f, 0.10f, Mathf.Abs(cy) / outerHalfH) * Mathf.Pow(u, 0.85f);

                    // 2) 수평 방향으로 강하게 늘어진 이방성(Anisotropic) 제트 불꽃 줄기
                    float jetHalfH = Mathf.Lerp(0.14f, 0.40f, Mathf.Pow(u, 0.62f));
                    float ripple = Mathf.Sin(u * 4.5f + time * 4.2f) * 0.032f * (1f - u);
                    float jetMask = Smooth(1.02f, 0.12f, Mathf.Abs(cy - ripple) / jetHalfH) * Mathf.Pow(u, 0.72f);

                    float wx = u * 2.1f + time * 4.6f;
                    float wy = cy * 13.5f;
                    float warp = Mathf.Sin(wx * 1.4f + Mathf.Cos(wy * 0.45f)) * 0.55f;
                    float s1 = 0.5f + 0.5f * Mathf.Sin(wy * 0.85f + Mathf.Sin(wx * 1.35f + warp) * 1.8f);
                    float s2 = 0.5f + 0.5f * Mathf.Sin(wy * 1.65f - wx * 1.15f + warp * 1.4f);
                    float s3 = 0.5f + 0.5f * Mathf.Cos(wy * 2.75f + wx * 1.95f);
                    float streaks = s1 * 0.50f + s2 * 0.34f + s3 * 0.16f;

                    // 카드 좌측 테두리 바로 옆 밝은 황금·화이트 코어
                    float core = Smooth(0.55f, 1.0f, u) * Smooth(0.36f, 0.0f, Mathf.Abs(cy)) * (0.72f + 0.28f * s1);

                    float outerGlow = outerMask * (0.52f + 0.48f * streaks) * boost;
                    float jetFlame = Mathf.Clamp01(jetMask * (0.35f + streaks * 1.35f) * boost - (1f - u) * 0.22f);
                    float d = Mathf.Clamp01(Mathf.Max(outerGlow * 0.65f, jetFlame) + core * 0.55f) * outerU * outerV;

                    if (d <= 0.01f)
                    {
                        _auraPixels[y * TexW + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    // 황금 화염 그라데이션: 딥앰버·주황(외곽) -> 밝은 노랑·골드(줄기) -> 백금·화이트(코어)
                    float r, g, b;
                    if (d < 0.38f)
                    {
                        float k = d / 0.38f;
                        r = Mathf.Lerp(0.90f, 1.00f, k);
                        g = Mathf.Lerp(0.28f, 0.60f, k);
                        b = Mathf.Lerp(0.02f, 0.08f, k);
                    }
                    else if (d < 0.74f)
                    {
                        float k = (d - 0.38f) / 0.36f;
                        r = 1.00f;
                        g = Mathf.Lerp(0.60f, 0.88f, k);
                        b = Mathf.Lerp(0.08f, 0.34f, k);
                    }
                    else
                    {
                        float k = (d - 0.74f) / 0.26f;
                        r = 1.00f;
                        g = Mathf.Lerp(0.88f, 0.99f, k);
                        b = Mathf.Lerp(0.34f, 0.84f, k);
                    }

                    float alpha = Mathf.Clamp01(Mathf.Pow(d, 0.78f) * 0.96f);
                    _auraPixels[y * TexW + x] = new Color32(
                        (byte)Mathf.RoundToInt(r * 255f),
                        (byte)Mathf.RoundToInt(g * 255f),
                        (byte)Mathf.RoundToInt(b * 255f),
                        (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }
            _auraTex.SetPixels32(_auraPixels);
            _auraTex.Apply(false);
        }

        public void SetActive(bool on, bool preserveFrameColor = false)
        {
            _preserveFrameColor = preserveFrameColor;
            if (_active == on) return;
            _active = on;
            if (_fireRoot != null) _fireRoot.gameObject.SetActive(on);
            if (on) RenderAuraTexture(_t, 1f);
            else
            {
                for (int i = 0; i < _embers.Count; i++) if (_embers[i].Img != null) Destroy(_embers[i].Img.gameObject);
                _embers.Clear();
            }
        }

        public void TriggerTakeoverBurst()
        {
            _burst = 0.85f;
            if (_card != null) UiAnim.Pulse(_card, 0f, 1.12f);
            for (int i = 0; i < 8; i++) SpawnEmber(0.65f, burst: true);
        }

        private void SpawnEmber(float life, bool burst = false)
        {
            if (_fireRoot == null) return;
            bool hot = _rng.NextDouble() < 0.55;
            Color col = hot ? new Color32(0xFE, 0xF3, 0xB8, 0xFF) : new Color32(0xFB, 0x92, 0x3C, 0xFF);
            var img = UiKit.Panel(_fireRoot, "FireEmber", col, rounded: false, raycast: false);
            img.sprite = GlowSprite;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            float sx = (float)(_rng.NextDouble() * -14.0 - 4.0);
            float sy = (float)(_rng.NextDouble() * 34.0 - 17.0);
            rt.anchoredPosition = new Vector2(sx, sy);
            float sz = burst ? (float)(_rng.NextDouble() * 3.0 + 5.0) : (float)(_rng.NextDouble() * 2.5 + 3.5);
            rt.sizeDelta = new Vector2(sz * 1.4f, sz);
            float vx = -(float)(_rng.NextDouble() * (burst ? 58.0 : 38.0) + (burst ? 26.0 : 18.0));
            float vy = (float)(_rng.NextDouble() * 10.0 - 5.0);
            _embers.Add(new Ember
            {
                Img = img, Start = rt.anchoredPosition, Velocity = new Vector2(vx, vy),
                BaseColor = col, Age = 0f, Life = life
            });
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _t += dt;
            if (_active)
            {
                float wave = 0.5f + 0.5f * Mathf.Sin(_t * 4.2f);
                if (_crown != null)
                {
                    _crown.anchoredPosition = new Vector2(0f, -3f + Mathf.Sin(_t * 4.8f) * 2.2f);
                    float cs = 1f + (_burst > 0f ? _burst * 0.32f : wave * 0.06f);
                    _crown.localScale = Vector3.one * cs;
                }

                // 약 30fps 주기로 수평 제트 화염 갱신
                _texTimer -= dt;
                if (_texTimer <= 0f)
                {
                    _texTimer = 0.033f;
                    float boost = 1f + (_burst > 0f ? (_burst / 0.85f) * 0.45f : wave * 0.10f);
                    RenderAuraTexture(_t, boost);
                }

                if (_leftGlow != null)
                {
                    float gWave = 0.5f + 0.5f * Mathf.Sin(_t * 5.6f);
                    float gBoost = _burst > 0f ? 1f + (_burst / 0.85f) * 0.35f : 1f;
                    _leftGlow.rectTransform.localScale = Vector3.one * (Mathf.Lerp(0.95f, 1.08f, gWave) * gBoost);
                    _leftGlow.color = new Color(1f, Mathf.Lerp(0.52f, 0.74f, gWave), 0.10f, Mathf.Lerp(0.42f, 0.64f, gWave));
                }

                Color goldLo = new Color32(0xD9, 0x82, 0x16, 0xFF);
                Color goldHi = new Color32(0xFF, 0xE2, 0x6A, 0xFF);
                if (_frame != null && !_preserveFrameColor)
                {
                    Color glow = Color.Lerp(goldLo, goldHi, wave);
                    if (_burst > 0f) glow = Color.Lerp(glow, Color.white, Mathf.Clamp01(_burst * 1.1f));
                    _frame.color = glow;
                }
                if (_fill != null)
                {
                    Color baseFill = new Color32(0x36, 0x24, 0x12, 0xFF);
                    _fill.color = _burst > 0f ? Color.Lerp(baseFill, new Color32(0x6B, 0x45, 0x1A, 0xFF), Mathf.Clamp01(_burst)) : baseFill;
                }

                _nextEmber -= dt;
                if (_nextEmber <= 0f && _embers.Count < 6)
                {
                    _nextEmber = 0.22f;
                    SpawnEmber((float)(_rng.NextDouble() * 0.4 + 0.55));
                }
            }
            if (_burst > 0f) _burst = Mathf.Max(0f, _burst - dt);
            for (int i = _embers.Count - 1; i >= 0; i--)
            {
                var e = _embers[i];
                e.Age += dt;
                if (e.Img == null || e.Age >= e.Life)
                {
                    if (e.Img != null) Destroy(e.Img.gameObject);
                    _embers.RemoveAt(i);
                    continue;
                }
                float p = e.Age / e.Life;
                float sway = Mathf.Sin(_t * 7f + i * 2.1f) * 2.2f * p;
                e.Img.rectTransform.anchoredPosition = e.Start + e.Velocity * e.Age + new Vector2(0f, sway);
                e.Img.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 0.25f, p);
                float a = p < 0.15f ? p / 0.15f : (1f - p) / 0.85f;
                e.Img.color = new Color(e.BaseColor.r, e.BaseColor.g, e.BaseColor.b, Mathf.Clamp01(a * 0.85f));
                _embers[i] = e;
            }
        }

        private void OnDestroy()
        {
            if (_auraSprite != null) Destroy(_auraSprite);
            if (_auraTex != null) Destroy(_auraTex);
        }
    }

    /// <summary>왼쪽 플레이어 순위 카드 오른쪽에 톡 뜨며, 순위가 바뀌어도 말한 플레이어를 따라 움직이는 말풍선.</summary>
    internal sealed class SpeechBubbleFx : MonoBehaviour
    {
        private CanvasGroup _cg;
        private RectTransform _rt;
        private Func<RectTransform> _resolveAnchor;
        private float _t;
        private const float LifeSeconds = 1.35f; // 옆 기업 차트를 거의 가리지 않도록 짧고 경쾌하게 표시

        public static SpeechBubbleFx Spawn(RectTransform parent, Func<RectTransform> resolveAnchor, string text, Color accent)
        {
            string safe = LiveScreenModels.Safe(text);
            var box = UiKit.Panel(parent, "ChatBubble", accent, rounded: true);
            var rt = box.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            var inner = UiKit.Panel(rt, "Inner", new Color32(0x1E, 0x15, 0x0E, 0xF5), rounded: true);
            UiKit.Stretch(inner.rectTransform, 2, 2, 2, 2);
            inner.gameObject.AddComponent<RectMask2D>();
            var label = UiKit.Label(inner.transform, safe, 11, Palette.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            label.supportRichText = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Stretch(label.rectTransform, 8, 3, 8, 3);
            const float maxInnerTextWidth = 150f;
            if (label.preferredWidth > maxInnerTextWidth && safe.Length > 2)
            {
                string trimmed = safe;
                while (trimmed.Length > 1 && label.preferredWidth > maxInnerTextWidth)
                {
                    int cut = trimmed.Length - 1;
                    if (cut > 0 && char.IsLowSurrogate(trimmed[cut]) && char.IsHighSurrogate(trimmed[cut - 1])) cut--;
                    trimmed = trimmed.Substring(0, cut);
                    label.text = trimmed + "…";
                }
            }
            float w = Mathf.Clamp(label.preferredWidth + 20f, 52f, 170f);
            rt.sizeDelta = new Vector2(w, 25f);

            var fx = box.gameObject.AddComponent<SpeechBubbleFx>();
            fx._rt = rt;
            fx._resolveAnchor = resolveAnchor;
            fx._cg = box.gameObject.AddComponent<CanvasGroup>();
            fx._cg.blocksRaycasts = false;
            fx.SyncPosition();
            return fx;
        }

        private bool SyncPosition()
        {
            var anchor = _resolveAnchor?.Invoke();
            if (anchor == null || !anchor.gameObject.activeInHierarchy || _rt == null) return false;
            var corners = new Vector3[4];
            anchor.GetWorldCorners(corners);
            // corners[2] = 우상단, corners[3] = 우하단 -> 해당 플레이어 카드 우측 중앙 바로 옆
            Vector3 worldRight = (corners[2] + corners[3]) * 0.5f;
            _rt.position = worldRight;
            _rt.anchoredPosition += new Vector2(8f, 0f);
            return true;
        }

        private void Update()
        {
            _t += Time.unscaledDeltaTime;
            if (!SyncPosition()) { Destroy(gameObject); return; }
            if (_t < 0.10f)
            {
                float p = _t / 0.10f;
                float s = Mathf.Lerp(0.78f, 1.05f, p);
                _rt.localScale = Vector3.one * s;
                _cg.alpha = p;
            }
            else if (_t < 0.16f)
            {
                float p = (_t - 0.10f) / 0.06f;
                _rt.localScale = Vector3.one * Mathf.Lerp(1.05f, 1f, p);
                _cg.alpha = 1f;
            }
            else if (_t > LifeSeconds - 0.25f)
            {
                _cg.alpha = Mathf.Clamp01((LifeSeconds - _t) / 0.25f);
            }
            else
            {
                _rt.localScale = Vector3.one;
                _cg.alpha = 1f;
            }
            if (_t >= LifeSeconds) Destroy(gameObject);
        }
    }

    /// <summary>본인 순위가 상승할 때 초상화 외곽을 감싸며 위로 타오르는 실시간 절차적 청색 화염 오라.</summary>
    internal sealed class RankRiseFlameFx : MonoBehaviour
    {
        private const int TexW = 56, TexH = 68;
        private Image _aura;
        private Texture2D _auraTex;
        private Sprite _auraSprite;
        private Color32[] _auraPixels;
        private readonly List<Image> _lightning = new List<Image>();
        private float _elapsed, _texTimer;
        private static readonly Vector2[] LightningPoints = {
            new Vector2(-14, 12), new Vector2(-9, 16),
            new Vector2(14, 11), new Vector2(10, 16),
            new Vector2(-14, -10), new Vector2(-8, -15),
            new Vector2(14, -11), new Vector2(9, -15)
        };
        private static readonly float[] LightningAngles = { 32f, -48f, -32f, 48f, -42f, 38f, 42f, -38f };

        public static void Play(RectTransform target, float delay)
        {
            var old = target.GetComponent<RankRiseFlameFx>();
            if (old != null) Destroy(old);
            var fx = target.gameObject.AddComponent<RankRiseFlameFx>();
            fx._elapsed = -delay;
            fx.Build(target);
        }

        public static void Stop(RectTransform target)
        {
            var fx = target != null ? target.GetComponent<RankRiseFlameFx>() : null;
            if (fx != null) Destroy(fx);
        }

        private static float Smooth(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private void Build(RectTransform target)
        {
            _auraTex = new Texture2D(TexW, TexH, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
            _auraPixels = new Color32[TexW * TexH];
            _auraSprite = Sprite.Create(_auraTex, new UnityEngine.Rect(0, 0, TexW, TexH), new Vector2(0.5f, 0.5f), 100f);
            _auraSprite.hideFlags = HideFlags.DontSave;

            _aura = UiKit.Panel(target, "RankRiseBlueAura", new Color(1f, 1f, 1f, 0f), rounded: false, raycast: false);
            _aura.sprite = _auraSprite;
            // 넉넉한 캔버스(76x92) 안에서 사각 경계 없이 둥글게 감싸고 위로 불꽃 혀가 피어오르도록 배치
            UiKit.Place(_aura.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 13f), new Vector2(76f, 92f));
            _aura.transform.SetAsFirstSibling();
            RenderBlueAura(0f);

            for (int i = 0; i < LightningPoints.Length; i++)
            {
                var bolt = UiKit.Panel(target, "RankRiseLightning" + i,
                    new Color(0.52f, 0.9f, 1f, 0f), rounded: true, raycast: false);
                UiKit.Place(bolt.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    LightningPoints[i], new Vector2(2.2f, 7f));
                bolt.rectTransform.localRotation = Quaternion.Euler(0, 0, LightningAngles[i]);
                bolt.transform.SetAsLastSibling();
                _lightning.Add(bolt);
            }
        }

        private void RenderBlueAura(float time)
        {
            if (_auraTex == null || _auraPixels == null) return;
            const float cx = 0.50f, cy = 0.35f; // 초상화 중심(아래쪽에 둥근 불꽃 몸체, 위쪽에 피어오르는 불꽃 혀)
            const float aspect = (float)TexH / TexW;
            const float innerR = 0.22f; // 초상화 외곽 원형 반경
            for (int y = 0; y < TexH; y++)
            {
                float v = y / (float)(TexH - 1);
                float outerV = Smooth(0.0f, 0.12f, v) * Smooth(1.0f, 0.88f, v);
                float up = Mathf.Clamp01((v - (cy - 0.05f)) / (0.94f - (cy - 0.05f)));
                for (int x = 0; x < TexW; x++)
                {
                    float u = x / (float)(TexW - 1);
                    float outerU = Smooth(0.0f, 0.12f, u) * Smooth(1.0f, 0.88f, u);

                    float dx = u - cx;
                    float dy = (v - cy) * aspect;
                    float rad = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);

                    // 1) 사각형이 아닌 유기적으로 일렁이는 원형 불꽃 고리(원래 blue_aura처럼 둥글게 감쌈)
                    float swirl = Mathf.Sin(ang * 3f - time * 3.6f + rad * 4.5f) * 0.036f
                        + Mathf.Sin(ang * 5f + time * 4.8f) * 0.018f;
                    float rDist = rad + swirl;
                    float holeCut = Smooth(innerR * 0.78f, innerR * 1.06f, rad);
                    float halo = Smooth(innerR + 0.18f, innerR * 0.92f, rDist) * holeCut;

                    // 2) 위쪽으로 굽이치며 가늘어지는 2~3갈래 푸른 불꽃 혀(물방울·화염 실루엣)
                    float halfW = 0.30f * Mathf.Pow(1f - up, 0.78f) + 0.015f;
                    float sway = Mathf.Sin(up * 5.4f - time * 5.2f) * 0.062f * up
                        + Mathf.Sin(up * 9.5f - time * 7.6f) * 0.022f * up;
                    float nx = (dx - sway) / halfW;
                    float body = Smooth(1.05f, 0.08f, Mathf.Abs(nx)) * Smooth(0.02f, 0.22f, up) * Smooth(1.0f, 0.12f, up);

                    // 위로 빠르게 흐르는 S자 화염 갈래 노이즈
                    float fx = (dx - sway) * 15.0f;
                    float fy = v * 3.0f - time * 5.6f;
                    float warp = Mathf.Sin(fy * 1.5f + Mathf.Cos(fx * 0.42f)) * 0.65f;
                    float t1 = 0.5f + 0.5f * Mathf.Sin(fx * 0.85f + Mathf.Sin(fy * 1.4f + warp) * 1.9f);
                    float t2 = 0.5f + 0.5f * Mathf.Sin(fx * 1.75f - fy * 1.25f + warp * 1.3f);
                    float flames = t1 * 0.60f + t2 * 0.40f;

                    float risingTongues = Mathf.Clamp01(body * (0.34f + flames * 1.38f) - up * 0.22f);
                    float d = Mathf.Clamp01(Mathf.Max(halo * (0.76f + 0.24f * flames), risingTongues) * holeCut) * outerU * outerV;

                    if (d <= 0.01f)
                    {
                        _auraPixels[y * TexW + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    // blue_aura와 동일한 청색 화염 그라데이션: 외곽(로열 블루) -> 중간(일렉트릭 시안) -> 테두리 코어(아이스 화이트)
                    float r, g, b;
                    if (d < 0.40f)
                    {
                        float k = d / 0.40f;
                        r = Mathf.Lerp(0.08f, 0.10f, k);
                        g = Mathf.Lerp(0.28f, 0.62f, k);
                        b = Mathf.Lerp(0.95f, 1.00f, k);
                    }
                    else if (d < 0.76f)
                    {
                        float k = (d - 0.40f) / 0.36f;
                        r = Mathf.Lerp(0.10f, 0.42f, k);
                        g = Mathf.Lerp(0.62f, 0.94f, k);
                        b = 1.00f;
                    }
                    else
                    {
                        float k = (d - 0.76f) / 0.24f;
                        r = Mathf.Lerp(0.42f, 0.95f, k);
                        g = Mathf.Lerp(0.94f, 1.00f, k);
                        b = 1.00f;
                    }

                    float alpha = Mathf.Clamp01(Mathf.Pow(d, 0.82f) * 0.92f);
                    _auraPixels[y * TexW + x] = new Color32(
                        (byte)Mathf.RoundToInt(r * 255f),
                        (byte)Mathf.RoundToInt(g * 255f),
                        (byte)Mathf.RoundToInt(b * 255f),
                        (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }
            _auraTex.SetPixels32(_auraPixels);
            _auraTex.Apply(false);
        }

        private void Update()
        {
            _elapsed += Time.unscaledDeltaTime;
            if (_elapsed < 0) return;
            float fade = Mathf.Clamp01(_elapsed / 0.35f);
            _texTimer -= Time.unscaledDeltaTime;
            if (_texTimer <= 0f)
            {
                _texTimer = 0.033f;
                RenderBlueAura(_elapsed);
            }
            if (_aura != null)
            {
                _aura.color = new Color(1f, 1f, 1f, fade * 0.95f);
            }
            for (int i = 0; i < _lightning.Count; i++)
            {
                var bolt = _lightning[i];
                if (bolt == null) continue;
                float phase = _elapsed * (7.5f + i * 0.35f) + i * 1.9f;
                float flicker = Mathf.Pow((Mathf.Sin(phase) + 1f) * 0.5f, 4f);
                float driftX = Mathf.Sin(_elapsed * (1.8f + i * 0.12f) + i) * 1.1f;
                float driftY = Mathf.Cos(_elapsed * (2.2f + i * 0.09f) + i * 0.7f) * 0.8f;
                bolt.color = new Color(0.52f, 0.9f, 1f, fade * (0.08f + flicker * 0.92f));
                bolt.rectTransform.anchoredPosition = LightningPoints[i] + new Vector2(driftX, driftY);
                bolt.rectTransform.localRotation = Quaternion.Euler(0, 0,
                    LightningAngles[i] + Mathf.Sin(_elapsed * 2.4f + i) * 8f);
            }
        }

        private void OnDestroy()
        {
            if (_aura != null) Destroy(_aura.gameObject);
            if (_auraSprite != null) Destroy(_auraSprite);
            if (_auraTex != null) Destroy(_auraTex);
            foreach (var bolt in _lightning) if (bolt != null) Destroy(bolt.gameObject);
        }
    }

    /// <summary>증강 조건이 충족됐을 때 게임 궁극기 충전 완료처럼 카드 발광·대각선 광택 스윕·스파크·버스트 연출을 담당.</summary>
    internal sealed class AugmentReadyFx : MonoBehaviour
    {
        private RectTransform _card;
        private Image _frame, _fill, _sheen, _flash;
        private bool _ready;
        private float _t, _burst, _failFlash, _nextSpark, _sheenPhase;
        private readonly List<Spark> _sparks = new List<Spark>();

        private struct Spark
        {
            public Image Img;
            public Vector2 Start, Velocity;
            public Color BaseColor;
            public float Age, Life;
        }

        public void Init(RectTransform card, Image frame, Image fill)
        {
            _card = card;
            _frame = frame;
            _fill = fill;
            if (_fill != null)
            {
                var maskGo = UiKit.Rect(_fill.transform, "UltSheenMask");
                UiKit.Stretch(maskGo);
                maskGo.gameObject.AddComponent<RectMask2D>();
                _sheen = UiKit.Panel(maskGo, "UltSheen", new Color(0.55f, 0.92f, 1f, 0f), rounded: false, raycast: false);
                var srt = _sheen.rectTransform;
                srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 0.5f);
                srt.pivot = new Vector2(0.5f, 0.5f);
                srt.sizeDelta = new Vector2(36f, 320f);
                srt.localRotation = Quaternion.Euler(0f, 0f, -24f);
                srt.anchoredPosition = new Vector2(-140f, 0f);

                _flash = UiKit.Panel(maskGo, "UltBurstFlash", new Color(0.75f, 0.97f, 1f, 0f), rounded: false, raycast: false);
                UiKit.Stretch(_flash.rectTransform);
            }
        }

        public void SetReady(bool ready)
        {
            if (_ready == ready) return;
            _ready = ready;
            if (!ready)
            {
                if (_frame != null) _frame.color = Palette.CardBorder;
                if (_fill != null) _fill.color = Palette.Card;
                if (_sheen != null) _sheen.color = new Color(0.55f, 0.92f, 1f, 0f);
                if (_card != null) _card.localScale = Vector3.one;
            }
        }

        public void PlayUltReadyBurst(string tagText)
        {
            _burst = 0.85f;
            _sheenPhase = 0f;
            if (_card == null) return;
            for (int i = 0; i < 12; i++) SpawnBurstSpark();
            SpawnBannerChip(tagText);
        }

        public void PlayFailFlash()
        {
            _failFlash = 0.7f;
        }

        private void SpawnBurstSpark()
        {
            if (_card == null) return;
            float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            float speed = UnityEngine.Random.Range(38f, 92f);
            bool gold = UnityEngine.Random.value < 0.35f;
            Color col = gold ? new Color32(0xFD, 0xE0, 0x47, 0xFF) : new Color32(0x7D, 0xD3, 0xFC, 0xFF);
            var img = UiKit.Panel(_card, "UltBurstSpark", col, rounded: false, raycast: false);
            float sz = UnityEngine.Random.Range(4f, 6.5f);
            Vector2 start = new Vector2(UnityEngine.Random.Range(-48f, 48f), UnityEngine.Random.Range(-70f, 70f));
            UiKit.Place(img.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), start, new Vector2(sz, sz));
            _sparks.Add(new Spark
            {
                Img = img, Start = start,
                Velocity = new Vector2(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed + 24f),
                BaseColor = col, Age = 0f, Life = UnityEngine.Random.Range(0.45f, 0.75f)
            });
        }

        private void SpawnAmbientSpark()
        {
            if (_card == null) return;
            bool gold = UnityEngine.Random.value < 0.25f;
            Color col = gold ? new Color32(0xFD, 0xE0, 0x47, 0xFF) : new Color32(0x38, 0xBD, 0xF8, 0xFF);
            var img = UiKit.Panel(_card, "UltAmbientSpark", col, rounded: false, raycast: false);
            float sz = UnityEngine.Random.Range(3f, 4.5f);
            Vector2 start = new Vector2(UnityEngine.Random.Range(-64f, 64f), UnityEngine.Random.Range(-105f, -40f));
            UiKit.Place(img.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), start, new Vector2(sz, sz));
            _sparks.Add(new Spark
            {
                Img = img, Start = start,
                Velocity = new Vector2(UnityEngine.Random.Range(-8f, 8f), UnityEngine.Random.Range(26f, 44f)),
                BaseColor = col, Age = 0f, Life = UnityEngine.Random.Range(0.8f, 1.25f)
            });
        }

        private void SpawnBannerChip(string text)
        {
            if (_card == null || string.IsNullOrEmpty(text)) return;
            var chip = UiKit.Panel(_card, "UltReadyChip", new Color32(0x0C, 0x4A, 0x6E, 0xF2), rounded: true, raycast: false);
            UiKit.AddFrame(chip, new Color32(0x7D, 0xD3, 0xFC, 0xFF));
            var rt = chip.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 6f);
            rt.sizeDelta = new Vector2(124f, 24f);
            var lbl = UiKit.Label(chip.transform, text, 11, new Color32(0xE0, 0xF2, 0xFE, 0xFF), TextAnchor.MiddleCenter, FontStyle.Bold);
            UiKit.Stretch(lbl.rectTransform, 4, 1, 4, 1);
            var cg = chip.gameObject.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            chip.gameObject.AddComponent<UltChipRiseFx>().Init(rt, cg);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _t += dt;

            if (_burst > 0f)
            {
                _burst = Mathf.Max(0f, _burst - dt);
                float p = _burst / 0.85f;
                if (_card != null)
                {
                    float pop = p > 0.7f ? Mathf.Lerp(1.11f, 1f, (1f - p) / 0.3f) : 1f + p * 0.04f;
                    _card.localScale = Vector3.one * pop;
                }
                if (_flash != null) _flash.color = new Color(0.82f, 0.98f, 1f, p * 0.45f);
            }
            else
            {
                if (_card != null) _card.localScale = Vector3.one;
                if (_flash != null) _flash.color = new Color(0.82f, 0.98f, 1f, 0f);
            }

            if (_failFlash > 0f)
            {
                _failFlash = Mathf.Max(0f, _failFlash - dt);
                float fp = _failFlash / 0.7f;
                if (_frame != null) _frame.color = Color.Lerp(_ready ? new Color32(0x38, 0xBD, 0xF8, 0xFF) : Palette.CardBorder, new Color32(0xEF, 0x44, 0x44, 0xFF), fp);
            }
            else if (_ready)
            {
                float wave = 0.5f + 0.5f * Mathf.Sin(_t * 4.2f);
                Color lo = new Color32(0x0E, 0xA5, 0xE9, 0xFF);
                Color hi = new Color32(0xBA, 0xE6, 0xFD, 0xFF);
                Color border = Color.Lerp(lo, hi, wave);
                if (_burst > 0f) border = Color.Lerp(border, Color.white, Mathf.Clamp01(_burst * 1.2f));
                if (_frame != null) _frame.color = border;
                if (_fill != null)
                {
                    Color energized = new Color32(0x16, 0x26, 0x36, 0xFF);
                    _fill.color = _burst > 0f ? Color.Lerp(energized, new Color32(0x28, 0x52, 0x72, 0xFF), Mathf.Clamp01(_burst)) : energized;
                }

                // 궁극기 충전 완료 카드 특유의 주기적 대각선 빛 스윕(2.4초 주기)
                if (_sheen != null)
                {
                    _sheenPhase = (_sheenPhase + dt) % 2.4f;
                    if (_sheenPhase < 0.72f)
                    {
                        float sp = _sheenPhase / 0.72f;
                        _sheen.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-135f, 135f, sp), 0f);
                        float alpha = Mathf.Sin(sp * Mathf.PI) * 0.24f;
                        _sheen.color = new Color(0.65f, 0.95f, 1f, alpha);
                    }
                    else
                    {
                        _sheen.color = new Color(0.65f, 0.95f, 1f, 0f);
                    }
                }

                _nextSpark -= dt;
                if (_nextSpark <= 0f && _sparks.Count < 6)
                {
                    _nextSpark = 0.34f;
                    SpawnAmbientSpark();
                }
            }

            for (int i = _sparks.Count - 1; i >= 0; i--)
            {
                var s = _sparks[i];
                s.Age += dt;
                if (s.Img == null || s.Age >= s.Life)
                {
                    if (s.Img != null) Destroy(s.Img.gameObject);
                    _sparks.RemoveAt(i);
                    continue;
                }
                float p = s.Age / s.Life;
                s.Img.rectTransform.anchoredPosition = s.Start + s.Velocity * s.Age;
                float a = p < 0.2f ? p / 0.2f : (1f - p) / 0.8f;
                s.Img.color = new Color(s.BaseColor.r, s.BaseColor.g, s.BaseColor.b, Mathf.Clamp01(a));
                _sparks[i] = s;
            }
        }
    }

    /// <summary>충족된 증강 원형 게이지 뒤에서 숨 쉬듯 맥동하는 궁극기 광채 링.</summary>
    internal sealed class UltRingPulseFx : MonoBehaviour
    {
        private Image _img;
        private float _t;
        public void Init(Image img) => _img = img;
        private void Update()
        {
            if (_img == null) return;
            _t += Time.unscaledDeltaTime;
            float w = 0.5f + 0.5f * Mathf.Sin(_t * 5.2f);
            _img.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.95f, 1.12f, w);
            _img.color = new Color(0.22f, 0.78f, 1f, Mathf.Lerp(0.22f, 0.62f, w));
        }
    }

    /// <summary>증강 조건 최초 달성 순간 링에서 바깥으로 퍼져나가는 충격파 이펙트.</summary>
    internal sealed class UltWaveFx : MonoBehaviour
    {
        private Image _img;
        private float _t;
        private const float Life = 0.48f;

        public static void Spawn(RectTransform parent, Vector2 centerPos, float baseSize, Sprite ringSprite)
        {
            var img = UiKit.Panel(parent, "UltShockwave", new Color(0.8f, 0.97f, 1f, 0.95f), rounded: false, raycast: false);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = centerPos;
            rt.sizeDelta = new Vector2(baseSize, baseSize);
            img.sprite = ringSprite; img.type = Image.Type.Simple; img.preserveAspect = true;
            img.gameObject.AddComponent<UltWaveFx>()._img = img;
        }

        private void Update()
        {
            _t += Time.unscaledDeltaTime;
            if (_t >= Life || _img == null) { Destroy(gameObject); return; }
            float p = _t / Life;
            float eased = 1f - (1f - p) * (1f - p);
            _img.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 2.25f, eased);
            _img.color = new Color(0.75f, 0.96f, 1f, (1f - p) * 0.92f);
        }
    }

    /// <summary>증강 발동 순간 카드 위로 톡 떠올랐다 사라지는 알림 칩.</summary>
    internal sealed class UltChipRiseFx : MonoBehaviour
    {
        private RectTransform _rt;
        private CanvasGroup _cg;
        private float _t;
        private const float Life = 1.65f;

        public void Init(RectTransform rt, CanvasGroup cg) { _rt = rt; _cg = cg; }

        private void Update()
        {
            _t += Time.unscaledDeltaTime;
            if (_t >= Life || _rt == null || _cg == null) { Destroy(gameObject); return; }
            float p = _t / Life;
            _rt.anchoredPosition = new Vector2(0f, 6f + p * 22f);
            _cg.alpha = p < 0.15f ? p / 0.15f : (p > 0.7f ? (1f - p) / 0.3f : 1f);
        }
    }
}
