using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using BlackWhale.Network;
using BlackWhale.Flow;
using BlackWhale.Bots;
using BotDifficulty = BlackWhale.Bots.BotDifficulty;
using BlackWhale.Rules;
using BlackWhale.Rules.Information;
using BlackWhale.Shared;
using BlackWhale.UI.State;
using BlackWhale.UI.Presentation;
using BlackWhale.UI.View;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace BlackWhale.UI.Dev
{
    // Scene composition root: only the host owns B/C services and bot clients.
    // Preserve the existing component GUID so DevTabletUI opens this screen directly.
    public sealed class DevTabletBootstrap : MonoBehaviour
    {
        [SerializeField] private float botThinkSeconds = 1.2f;
        private RectTransform canvasRoot, connectionPanel;
        private InputField nickname, address, port;
        private Button hostButton, joinButton, cancelButton, normalTab, developerTab;
        private Text modeHint;
        private bool developerMode;
        private Text connectionStatus;
        private NetworkSession session;
        private GameClientController controller;
        private TabletView view;
        private LobbyActions lobby;
        private readonly List<DevBot> bots = new List<DevBot>();
        private CancellationTokenSource operation;
        private bool connecting, destroyed;
        private string endpoint;
        private BotDifficulty botDifficulty = BotDifficulty.Normal;
        private GuidedTutorial tutorial;
        private Button tutorialButton;
        private RectTransform connectionCard;
        private Button augmentLabButton;
        private AugmentLabPanel augmentLab;
        private AugmentPracticeRound augmentPractice;
        private GameSettingsPanel settingsPanel;

        // The story is shown before any room connection is created.
        private static readonly string[] PrologueCaptions =
        {
            "세계 금융시장을 집어삼키던 거대 증권사, 블랙웨일(Black Whale).",
            "어둠 속에서 거대한 자금을 움직이던 그들이, 외부와 단절된 비밀 시설의 문을 열었다.",
            "초대받은 이들은 모두 빚에 쫓겨 갈 곳을 잃은 패배자들.",
            "단 한 명의 최종 승자에게, 모든 빚의 청산과 거액의 상금을 지급한다.",
            "심연 속 거대한 고래가 다시 움직이기 시작했다. 살아남아 모든 것을 되찾아라.",
            ""
        };
        private RectTransform prologueRoot;
        private Image prologueImage;
        private Text prologueTitle, prologueCaption, prologueHint;
        private Sprite[] prologueSprites;
        private int prologueCut = -1;
        private bool prologueFinished;
        // Default for future bots. Registered bots have independent profiles.
        public bool SetBotDifficulty(BotDifficulty difficulty)
        {
            if (!Enum.IsDefined(typeof(BotDifficulty), difficulty) || session?.IsHost != true ||
                !session.SetBotDifficulty(difficulty.ToString())) return false;
            botDifficulty = difficulty;
            // This setting is the default for future bots; existing profiles are independent.
            return true;
        }

        private void Start()
        {
            // [실험] 녹화용: 메뉴 'BlackWhale/교환 턴 바로 보기'가 켜져 있으면 5턴(교환 턴)부터 시작. 꺼져 있으면 1턴부터 원래대로.
            // (도메인 리로드가 꺼져 있어서 static 값이 남으므로 매번 Play할 때 다시 정한다.)
            SwapRules.UsePreview(PlayerPrefs.GetInt(SwapRules.PreviewPrefKey, 0) == 1);
            if (SwapRules.StartTurn > 1) Debug.Log("[BlackWhale] 교환 턴 바로 보기: " + SwapRules.StartTurn + "턴(교환 턴)부터 시작합니다. 끄려면 BlackWhale 메뉴에서 다시 누르세요.");
            // [실험] 녹화용: 메뉴 'BlackWhale/그리기 턴 바로 보기'가 켜져 있으면 3턴(그래프 그리기 턴)부터 시작(두 메뉴가 다 켜져 있으면 이쪽이 우선).
            DrawRules.UsePreview(PlayerPrefs.GetInt(DrawRules.PreviewPrefKey, 0) == 1);
            if (DrawRules.StartTurn > 1) Debug.Log("[BlackWhale] 그리기 턴 바로 보기: " + DrawRules.StartTurn + "턴(그래프 그리기 턴)부터 시작합니다. 끄려면 BlackWhale 메뉴에서 다시 누르세요.");
            // [실험] 녹화용: 메뉴 'BlackWhale/레버리지 증강 바로 보기'가 켜져 있으면 1턴 증강 후보 맨 앞에 풀베팅이 나오고 봇도 고른다.
            LeverageRules.UsePreview(PlayerPrefs.GetInt(LeverageRules.PreviewPrefKey, 0) == 1);
            if (LeverageRules.Preview) Debug.Log("[BlackWhale] 레버리지 증강 바로 보기: 1턴 증강 후보 맨 앞에 '풀베팅 (위험)'이 나옵니다. 끄려면 BlackWhale 메뉴에서 다시 누르세요.");
            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var events = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(transform, false);
                events.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }
            var go = new GameObject("TabletCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.layer = 5;
            go.transform.SetParent(transform, false);
            go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; // 모든 모니터·노트북·TV 비율에서 최소 1280×720 보장(채팅·카드 찌그러짐 방지)
            canvasRoot = (RectTransform)go.transform;
            BuildConnectionScreen();
            BuildPrologueScreen();
            tutorialButton = UiKit.Button(connectionCard, "튜토리얼", 15, Palette.AccentSoft, Palette.Accent, OpenTutorial);
            tutorialButton.name = "OpenTutorial";
            UiKit.Place((RectTransform)tutorialButton.transform, new Vector2(.25f, 0), new Vector2(.25f, 0), new Vector2(0, 24), new Vector2(200, 42));
            augmentLabButton = UiKit.Button(connectionCard, "증강 실험실", 15, Palette.AccentSoft, Palette.Accent, OpenAugmentLab);
            augmentLabButton.name = "OpenAugmentLab";
            UiKit.Place((RectTransform)augmentLabButton.transform, new Vector2(.75f, 0), new Vector2(.75f, 0), new Vector2(0, 24), new Vector2(200, 42));
        }

        private void OpenTutorial()
        {
            if (connecting || session != null || tutorial != null) return;
            bool showConnection = connectionPanel.gameObject.activeSelf;
            bool showPrologue = prologueRoot.gameObject.activeSelf;
            connectionPanel.gameObject.SetActive(false); prologueRoot.gameObject.SetActive(false);
            tutorialButton.gameObject.SetActive(false);
            TrackTutorial(GuidedTutorial.StartTutorial(canvasRoot, () => {
                tutorial = null;
                if (destroyed) return;
                connectionPanel.gameObject.SetActive(showConnection); prologueRoot.gameObject.SetActive(showPrologue);
                tutorialButton.gameObject.SetActive(true); tutorialButton.transform.SetAsLastSibling();
                UiBgm.Play(showPrologue ? UiBgm.Track.Prologue : UiBgm.Track.Lobby);
            }));
        }
        private void TrackTutorial(GuidedTutorial replacement)
        {
            tutorial = replacement; tutorial.Restarted += TrackTutorial;
        }

        private void OpenAugmentLab()
        {
            if (connecting || session != null || tutorial != null || augmentLab != null) return;
            connectionPanel.gameObject.SetActive(false);
            augmentLab = AugmentLabPanel.Create(canvasRoot,
                onClose: () => { augmentLab = null; if (!destroyed) connectionPanel.gameObject.SetActive(true); },
                onStartPractice: id => {
                    augmentLab?.gameObject.SetActive(false);
                    if (!destroyed) OpenAugmentPractice(id);
                });
        }

        private void OpenAugmentPractice(string augmentId)
        {
            connectionPanel.gameObject.SetActive(false);
            augmentPractice = AugmentPracticeRound.Start(canvasRoot, augmentId, () => {
                augmentPractice = null;
                if (destroyed) return;
                UiBgm.Play(UiBgm.Track.Lobby);
                if (augmentLab != null) { augmentLab.gameObject.SetActive(true); augmentLab.transform.SetAsLastSibling(); }
                else OpenAugmentLab();
            });
        }

        /// <summary>
        /// Builds the title screen shown before the room-creation screen.
        /// The first click starts the six-cut story, and the room controls are
        /// enabled only after the final cut has finished.
        /// </summary>
        private void BuildPrologueScreen()
        {
            prologueRoot = UiKit.Panel(canvasRoot, "PrologueIntro", Color.black, raycast: true).rectTransform;
            UiKit.Stretch(prologueRoot);

            // Keep the black background and the image on separate objects so
            // Unity's UI renderer cannot hide the title behind a second Image.
            var imageRoot = UiKit.Rect(prologueRoot, "PrologueImage");
            prologueImage = imageRoot.gameObject.AddComponent<Image>();
            prologueImage.color = Color.white;
            prologueImage.preserveAspect = false;
            prologueImage.raycastTarget = false;
            UiKit.Stretch(imageRoot);
            var aspect = imageRoot.gameObject.AddComponent<AspectRatioFitter>();
            aspect.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            aspect.aspectRatio = 16f / 9f;

            prologueTitle = UiKit.Label(prologueRoot, "Black Whale", 54, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UiKit.Place(prologueTitle.rectTransform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, 0), new Vector2(900, 100));

            prologueCaption = UiKit.Label(prologueRoot, "", 22, Color.white, TextAnchor.MiddleCenter);
            UiKit.Place(prologueCaption.rectTransform, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 76), new Vector2(1120, 80));

            prologueHint = UiKit.Label(prologueRoot, "화면을 클릭해 시작", 15, new Color(1, 1, 1, .8f), TextAnchor.MiddleCenter);
            UiKit.Place(prologueHint.rectTransform, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 30), new Vector2(500, 30));

            UiKit.Click(prologueRoot.gameObject, AdvancePrologue);
            prologueSprites = LoadPrologueSprites();
            prologueCut = -1;
            prologueFinished = false;
            connectionPanel.gameObject.SetActive(false);
            ShowPrologueTitle();
        }

        /// <summary>Loads the six PNG files from Resources/Prologue.</summary>
        private static Sprite[] LoadPrologueSprites()
        {
            var sprites = new Sprite[6];
            for (int i = 0; i < sprites.Length; i++)
            {
                string path = "Prologue/Prologue_" + (i + 1).ToString("00");
                // Support both Unity importer modes: Sprite and Texture2D.
                sprites[i] = Resources.Load<Sprite>(path);
                if (sprites[i] != null) continue;

                var texture = Resources.Load<Texture2D>(path);
                if (texture == null) continue;
                try
                {
                    sprites[i] = Sprite.Create(texture, new UnityEngine.Rect(0, 0, texture.width, texture.height),
                        new Vector2(.5f, .5f), 100f);
                }
                catch (Exception)
                {
                    // A missing or unsupported image must not hide the title screen.
                    sprites[i] = null;
                }
            }
            return sprites;
        }

        /// <summary>Shows the initial title over the first image.</summary>
        private void ShowPrologueTitle()
        {
            prologueImage.sprite = prologueSprites != null && prologueSprites.Length > 0 ? prologueSprites[0] : null;
            prologueTitle.gameObject.SetActive(true);
            prologueCaption.gameObject.SetActive(false);
            prologueHint.text = "클릭 또는 아무 키나 눌러 시작";
            prologueHint.gameObject.SetActive(true);
            UiBgm.Play(UiBgm.Track.Prologue);
        }

        /// <summary>Advances one cut, or closes the story after cut six.</summary>
        private void AdvancePrologue()
        {
            if (prologueFinished) return;
            if (prologueCut < 0) prologueCut = 0;
            else if (prologueCut < prologueSprites.Length - 1) prologueCut++;
            else
            {
                FinishPrologue();
                return;
            }
            ShowPrologueCut();
        }

        /// <summary>Displays the current image and its matching narration.</summary>
        private void ShowPrologueCut()
        {
            if (prologueSprites == null || prologueCut < 0 || prologueCut >= prologueSprites.Length)
            {
                FinishPrologue();
                return;
            }
            prologueImage.sprite = prologueSprites[prologueCut];
            prologueTitle.gameObject.SetActive(false);
            prologueCaption.gameObject.SetActive(!string.IsNullOrEmpty(PrologueCaptions[prologueCut]));
            prologueCaption.text = PrologueCaptions[prologueCut];
            prologueHint.text = prologueCut == prologueSprites.Length - 1
                ? "클릭 또는 아무 키나 눌러 방 만들기로 이동"
                : "클릭 또는 아무 키나 눌러 다음 장면";
            prologueHint.gameObject.SetActive(true);
        }

        /// <summary>Reveals the room-creation controls after the prologue.</summary>
        private void FinishPrologue()
        {
            prologueFinished = true;
            prologueRoot.gameObject.SetActive(false);
            connectionPanel.gameObject.SetActive(true);
            connectionPanel.SetAsLastSibling();
            UiBgm.Play(UiBgm.Track.Lobby);
        }

        private void BuildConnectionScreen()
        {
            connectionPanel = UiKit.Panel(canvasRoot, "ConnectionScreen", Palette.Background, raycast: true).rectTransform;
            UiKit.Stretch(connectionPanel);
            // 회색 네모 대신 가장자리로 갈수록 바탕(검정)에 녹아드는 넓고 어두운 그라데이션(내용 칸보다 크게)
            PixelBackdrop.Create(connectionPanel); // 도트 글리치 배경 효과
            PixelClickSparks.Attach(connectionPanel); // 클릭할 때 도트 파편
            PrologueExitFx.Attach(connectionPanel);   // 초대장 → 방 만들기로 넘어갈 때 확대·흐려지며 입장
            // 도트 테마: 내용 칸을 황토 테두리 + 어두운 갈색 카드로 감싼다
            var frame = UiKit.Panel(connectionPanel, "ConnectionFrame", Palette.CardBorder, rounded: true);
            UiKit.Place(frame.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(680, 680));
            var glow = UiKit.Panel(frame.transform, "ConnectionGlow", Palette.Screen, rounded: true);
            UiKit.Stretch(glow.rectTransform, 2, 2, 2, 2);
            var card = UiKit.Panel(connectionPanel, "ConnectionCard", Color.clear).rectTransform; // 내용 배치용(투명)
            connectionCard = card;
            UiKit.Place(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(640, 650));
            var settingsButton = GameSettingsPanel.CreateSettingsButton(frame.transform, OpenSettings);
            UiKit.Place((RectTransform)settingsButton.transform, Vector2.one, Vector2.one, new Vector2(-18, -18), new Vector2(44, 44));
            Label(card, "BLACK WHALE", 30, -26, 50, Palette.Accent);
            normalTab = UiKit.Button(card, "일반 플레이", 15, Palette.Accent, Color.white, () => SelectMode(false));
            normalTab.name = "NormalPlayTab";
            developerTab = UiKit.Button(card, "개발자", 15, Palette.AccentSoft, Palette.Accent, () => SelectMode(true));
            developerTab.name = "DeveloperPlayTab";
            UiKit.Place((RectTransform)normalTab.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(-135, -126), new Vector2(250, 32));
            UiKit.Place((RectTransform)developerTab.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(135, -126), new Vector2(250, 32));
            modeHint = Label(card, "", 12, -162, 28, Palette.SubText);
            SelectMode(false);
            nickname = Field(card, "Nickname", "이름", "플레이어", -206, 32);
            address = Field(card, "HostAddress", "방장 주소 (참가할 때)", "127.0.0.1", -278, 253);
            port = Field(card, "Port", "포트", "7777", -350, 5);
            port.contentType = InputField.ContentType.IntegerNumber;
            hostButton = UiKit.Button(card, "방 만들기", 18, Palette.Accent, Color.white, () => BeginConnection(true));
            hostButton.name = "Host";
            UiKit.Place((RectTransform)hostButton.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-135, -436), new Vector2(250, 48));
            joinButton = UiKit.Button(card, "참가", 18, Palette.AccentSoft, Palette.Accent, () => BeginConnection(false));
            joinButton.name = "Join";
            UiKit.Place((RectTransform)joinButton.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(135, -436), new Vector2(250, 48));
            connectionStatus = Label(card, "", 14, -498, 66, Palette.SubText);
            cancelButton = UiKit.Button(card, "연결 취소", 13, Palette.Card, Palette.Text, Leave);
            cancelButton.name = "CancelConnection";
            UiKit.Place((RectTransform)cancelButton.transform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 22), new Vector2(180, 32));
            cancelButton.gameObject.SetActive(false);
        }

        private void SelectMode(bool developer)
        {
            developerMode = developer;
            UiKit.SetButton(normalTab, "일반 플레이", true, developer ? Palette.AccentSoft : Palette.Accent, developer ? Palette.Accent : Color.white);
            UiKit.SetButton(developerTab, "개발자", true, developer ? Palette.Accent : Palette.AccentSoft, developer ? Color.white : Palette.Accent);
            modeHint.text = ""; // 모드 안내 문구는 표시하지 않음
        }

        private void OpenSettings()
        {
            if (connecting || session != null || settingsPanel != null) return;
            connectionPanel.gameObject.SetActive(false);
            settingsPanel = GameSettingsPanel.Create(canvasRoot, () =>
            {
                settingsPanel = null;
                if (!destroyed) connectionPanel.gameObject.SetActive(true);
            });
        }

        private static Text Label(RectTransform parent, string text, int size, float y, float height, Color color)
        {
            var label = UiKit.Label(parent, text, size, color);
            UiKit.Place(label.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, y), new Vector2(560, height));
            return label;
        }

        private static InputField Field(RectTransform parent, string name, string label, string value, float y, int limit)
        {
            var caption = UiKit.Label(parent, label, 14, Palette.SubText, TextAnchor.MiddleLeft);
            UiKit.Place(caption.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, y), new Vector2(520, 24));
            var field = UiKit.NumberInput(parent, "", 18);
            field.name = name;
            field.contentType = InputField.ContentType.Standard;
            field.characterLimit = limit;
            field.text = value;
            ((Text)field.placeholder).text = label;
            UiKit.Place((RectTransform)field.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, y - 26), new Vector2(520, 36));
            return field;
        }

        private void SetConnecting(bool value)
        {
            connecting = value;
            hostButton.interactable = joinButton.interactable = !value;
            nickname.interactable = address.interactable = port.interactable = !value;
            normalTab.interactable = developerTab.interactable = !value;
            cancelButton.gameObject.SetActive(value);
        }

        private async void BeginConnection(bool host)
        {
            if (connecting || session != null) return;
            if (!int.TryParse(port.text, out int number) || number < 1 || number > 65535)
            { connectionStatus.text = "포트는 1~65535 사이의 숫자로 입력해 주세요."; return; }
            if (string.IsNullOrWhiteSpace(nickname.text) || (!host && string.IsNullOrWhiteSpace(address.text)))
            { connectionStatus.text = "이름과 방장 주소를 확인해 주세요."; return; }

            SetConnecting(true);
            connectionStatus.text = host ? "방을 만드는 중…" : "방에 연결하는 중…";
            var current = operation = new CancellationTokenSource();
            var go = new GameObject("NetworkSession");
            go.transform.SetParent(transform, false);
            var active = session = go.AddComponent<NetworkSession>();
            try
            {
                if (host)
                {
                    var service = MarketService.CreateStockSystem(RandomMarketGenerator.NewSeed(), StockPatternLibraryResource.Load());
                    await active.Host(service, new SharedInformationService(service), nickname.text.Trim(), number, allowLan: true,
                        mode: developerMode ? TimerMode.Developer : TimerMode.Realtime);
                    endpoint = "접속 주소: " + HostAddresses() + "  ·  포트 " + active.ListeningPort;
                }
                else
                {
                    await active.Connect(address.text.Trim(), nickname.text.Trim(), number);
                    endpoint = "방장: " + address.text.Trim() + ":" + number;
                }
                current.Token.ThrowIfCancellationRequested();
                controller = new GameClientController(active.Client);
                await WaitForWelcome(active.Client, active, current.Token);
                if (host && !active.IsHost) throw new InvalidOperationException("방장 입장에 실패했습니다. 다시 방을 만들어 주세요.");
                lobby = new LobbyActions { FillBots = FillBots, RemoveBots = RemoveBots, Leave = Leave, Status = LobbyStatus(host),
                    SetBotProfile = (id, difficulty, personality) => session?.SetBotProfile(id, difficulty, personality) == true,
                    KickPlayer = host ? (Func<string, bool>)KickPlayer : null,
                    SetDifficulty = value => Enum.TryParse(value.ToString(), out BotDifficulty selected) && SetBotDifficulty(selected),
                    SetPaused = active.SetGamePaused };
                view = TabletView.Create(canvasRoot, controller, lobby);
                connectionPanel.gameObject.SetActive(false);
                SetConnecting(false);
            }
            catch (Exception ex)
            {
                if (!destroyed && operation == current)
                {
                    Teardown();
                    connectionPanel.gameObject.SetActive(true);
                    SetConnecting(false);
                    connectionStatus.text = ConnectionError(ex);
                    UiBgm.Play(UiBgm.Track.Lobby);
                }
            }
        }

        private static async Task WaitForWelcome(TcpGameClient client, NetworkSession active, CancellationToken token)
        {
            string rejection = null;
            Action<ServerMessage> onMessage = m =>
            {
                if (m.type == "JOIN_REJECTED") rejection = m.errorCode;
                if (m.type == "DISCONNECTED" || m.type == "ROOM_ENDED") rejection = "서버와 연결이 끊겼습니다.";
            };
            client.MessageReceived += onMessage;
            var deadline = DateTime.UtcNow.AddSeconds(10);
            try
            {
                while (string.IsNullOrEmpty(client.PlayerId))
                {
                    token.ThrowIfCancellationRequested();
                    active.Pump();
                    client.Pump();
                    if (rejection != null) throw new InvalidOperationException(rejection);
                    if (DateTime.UtcNow >= deadline) throw new TimeoutException();
                    await Task.Yield();
                }
                token.ThrowIfCancellationRequested();
            }
            finally { client.MessageReceived -= onMessage; }
        }

        private string LobbyStatus(bool host) => ""; // 대기실에 접속 주소·포트 문구는 표시하지 않음

        private async void FillBots()
        {
            if (lobby == null || lobby.Busy || session?.IsHost != true || controller.Store.Public?.phase != Protocol.Lobby) return;
            var active = session;
            var current = operation;
            lobby.Busy = true;
            lobby.Status = "BOT을 입장시키는 중…";
            view.Refresh();
            DevBot pending = null;
            try
            {
                // Explicitly filling seats releases disconnected lobby members' reconnect reservations.
                active.ReleaseDisconnectedLobbySlots();
                for (int i = 0; i < 3 && active.LobbyPlayerCount < 4; i++)
                {
                    var client = await TcpGameClient.Connect("127.0.0.1", active.ListeningPort, "BOT " + (bots.Count + 1), new UnityWireCodec(), cancellationToken: current.Token);
                    pending = new DevBot(client, botThinkSeconds, bots.Count + 1, botDifficulty);
                    await WaitForWelcome(client, active, current.Token);
                    if (!active.RegisterLocalBot(client.PlayerId)) throw new InvalidOperationException("대기실에서만 BOT을 추가할 수 있습니다.");
                    bots.Add(pending);
                    pending = null;
                }
                lobby.Status = LobbyStatus(true);
            }
            catch (Exception ex)
            {
                if (!destroyed && operation == current)
                    lobby.Status = ConnectionError(ex);
            }
            finally
            {
                if (pending != null)
                {
                    active.RemoveLobbyBot(pending.Controller.LocalPlayerId);
                    pending.Dispose();
                }
                if (!destroyed && operation == current)
                {
                    lobby.Busy = false;
                    view.Refresh();
                }
            }
        }

        private bool KickPlayer(string playerId)
        {
            if (lobby == null || lobby.Busy || session?.IsHost != true || controller?.Store.Public?.phase != Protocol.Lobby) return false;
            if (string.IsNullOrEmpty(playerId) || playerId == "P1") return false;
            if (!session.KickLobbyPlayer(playerId)) return false;
            var bot = bots.FirstOrDefault(b => b.Controller.LocalPlayerId == playerId);
            if (bot != null)
            {
                bots.Remove(bot);
                bot.Dispose();
            }
            session.Pump();
            view?.Refresh();
            return true;
        }

        private void RemoveBots()
        {
            if (lobby == null || lobby.Busy || session?.IsHost != true || controller.Store.Public?.phase != Protocol.Lobby) return;
            foreach (var bot in bots)
            {
                session.RemoveLobbyBot(bot.Controller.LocalPlayerId);
                bot.Dispose();
            }
            bots.Clear();
            lobby.Status = LobbyStatus(true);
            session.Pump();
            view.Refresh();
        }

        private void Update()
        {
            if (tutorial != null) return;
            if (augmentLab != null) return;
            if (tutorialButton != null) {
                bool showButtons = session == null && !connecting && connectionPanel.gameObject.activeSelf;
                tutorialButton.gameObject.SetActive(showButtons);
                augmentLabButton?.gameObject.SetActive(showButtons);
                tutorialButton.transform.SetAsLastSibling();
                augmentLabButton?.transform.SetAsLastSibling();
            }
            // Cuts advance only on explicit user input (mouse click via ClickRelay or any keyboard key here).
            if (!prologueFinished && prologueRoot.gameObject.activeSelf && Keyboard.current?.anyKey.wasPressedThisFrame == true)
                AdvancePrologue();

            if (controller != null && controller.Store.EndReason == ErrorCodes.Kicked)
            {
                LeaveWithMessage(ErrorMessages.ToKorean(ErrorCodes.Kicked));
                return;
            }
            foreach (var bot in bots)
            {
                bot.Client.Pump();
                bot.Update(Time.unscaledTime);
            }
        }

        private void Leave() => LeaveWithMessage("방에서 나왔습니다. 새 방을 만들거나 다시 참가할 수 있습니다.");

        private void LeaveWithMessage(string message)
        {
            Teardown();
            if (destroyed) return;
            connectionPanel.gameObject.SetActive(true);
            SetConnecting(false);
            connectionStatus.text = message;
            UiBgm.Play(UiBgm.Track.Lobby);
        }

        private void Teardown()
        {
            operation?.Cancel(); operation = null;
            if (view != null) { view.gameObject.SetActive(false); Destroy(view.gameObject); }
            view = null;
            controller?.Dispose(); controller = null;
            foreach (var bot in bots) bot.Dispose();
            bots.Clear();
            if (session != null) { session.Close(); Destroy(session.gameObject); }
            session = null; lobby = null;
        }

        private void OnDestroy() { destroyed = true; settingsPanel?.Close(); tutorial?.Close(); augmentPractice?.Close(); augmentLab?.Close(); Teardown(); }

        private static string HostAddresses()
        {
            try
            {
                var addresses = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                    .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(a => a.Address.ToString()).Where(a => !a.StartsWith("169.254.")).Distinct().ToArray();
                return addresses.Length == 0 ? "127.0.0.1 (이 PC)" : string.Join(" / ", addresses);
            }
            catch (NetworkInformationException) { return "이 PC의 IPv4 주소"; }
        }

        private static string ConnectionError(Exception ex)
        {
            if (ex is OperationCanceledException || ex is TimeoutException) return "연결 시간이 초과되었습니다. 방장 주소·포트와 네트워크 연결을 확인해 주세요.";
            if (ex is SocketException socket)
                return socket.SocketErrorCode == SocketError.AddressAlreadyInUse
                    ? "이 포트는 사용 중입니다. 기존 방을 닫거나 다른 포트를 입력해 주세요."
                    : "방에 연결하지 못했습니다. 방장 주소·포트와 방화벽 허용을 확인해 주세요.";
            if (ex.Message == ErrorCodes.RoomFull) return "방이 가득 찼습니다. 방장이 BOT을 내보낸 뒤 다시 참가해 주세요.";
            if (ex.Message == ErrorCodes.GameStarted || ex.Message == ErrorCodes.RoomEnded || ex.Message == ErrorCodes.InvalidName)
                return ErrorMessages.ToKorean(ex.Message);
            return "입장하지 못했습니다: " + ex.Message;
        }
    }
}
