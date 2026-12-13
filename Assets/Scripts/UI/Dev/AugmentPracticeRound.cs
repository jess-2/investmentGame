using System;
using System.Collections.Generic;
using BlackWhale.Flow;
using BlackWhale.Rules;
using BlackWhale.Rules.Information;
using BlackWhale.Shared;
using BlackWhale.UI.State;
using BlackWhale.UI.View;
using UnityEngine;
using UnityEngine.UI;

namespace BlackWhale.UI.Dev
{
    public sealed class AugmentPracticeRound : MonoBehaviour
    {
        private sealed class Clock : IServerClock { public double Seconds { get; set; } }

        private LocalRoomHost host;
        private MarketService market;
        private readonly List<LocalGameClient> actors = new List<LocalGameClient>();
        private readonly HashSet<string> peerActions = new HashSet<string>();
        private Clock clock;
        private GameClientController controller;
        private TabletView view;
        private string augmentId;
        private Action onClose;
        private bool stopped;
        private int sequence;
        private float speed = 1f;
        private Button speedButton;

        public static AugmentPracticeRound Start(RectTransform parent, string augmentId, Action onClose)
        {
            var root = UiKit.Panel(parent, "AugmentPractice", Palette.Background, raycast: true).rectTransform;
            UiKit.Stretch(root);
            var round = root.gameObject.AddComponent<AugmentPracticeRound>();
            round.augmentId = augmentId;
            round.onClose = onClose;
            round.Begin(root);
            return round;
        }

        private void Begin(RectTransform root)
        {
            clock = new Clock();
            int baseSeed = Mathf.Abs((int)(Time.realtimeSinceStartup * 123456)) + 1;
            bool found = false;
            for (int attempt = 0; attempt < 300; attempt++)
            {
                market = MarketService.CreateStockSystem(baseSeed + attempt);
                host = new LocalRoomHost(market, new SharedInformationService(market, randomSeed: 17),
                    settings: new GameSettings(60, 1, 20, false), clock: clock);
                for (int i = 0; i < 4; i++) actors.Add(host.Join(i == 0 ? "나" : "연습 참가자 " + i));
                controller = new GameClientController(actors[0]);
                host.Pump();
                for (int i = 0; i < 4; i++) Send(i, "SET_READY", new CommandPayload { ready = true });
                Send(0, "START_GAME");
                host.Pump();
                var portfolio = market.GetPortfolio("P1");
                if (portfolio?.candidates != null && Array.IndexOf(portfolio.candidates, augmentId) >= 0)
                {
                    found = true;
                    break;
                }
                Cleanup();
                actors.Clear();
                peerActions.Clear();
                sequence = 0;
            }

            host.Pump();

            if (found)
            {
                Send(0, StockRules.Choose, new CommandPayload { augmentId = augmentId });
                CompletePeers();
                host.Pump();
            }

            var gameContainer = UiKit.Rect(root, "PracticeGameContainer");
            gameContainer.anchorMin = Vector2.zero; gameContainer.anchorMax = Vector2.one;
            gameContainer.offsetMin = Vector2.zero; gameContainer.offsetMax = new Vector2(0, -38);
            view = TabletView.Create(gameContainer, controller, timeSource: () => (float)clock.Seconds);

            BuildTopBar(root);
        }

        private void BuildTopBar(RectTransform root)
        {
            var bar = UiKit.Panel(root, "PracticeTopBar", Palette.Screen, raycast: true).rectTransform;
            bar.anchorMin = new Vector2(0, 1); bar.anchorMax = Vector2.one;
            bar.offsetMin = new Vector2(0, -38); bar.offsetMax = Vector2.zero;

            var info = UiKit.Label(bar,
                "증강 실험실 · " + StockRules.Name(augmentId) + " — " + StockRules.Description(augmentId),
                12, Palette.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            info.rectTransform.anchorMin = Vector2.zero; info.rectTransform.anchorMax = Vector2.one;
            info.rectTransform.offsetMin = new Vector2(12, 2); info.rectTransform.offsetMax = new Vector2(-220, -2);

            speedButton = UiKit.Button(bar, "배속 1x", 12, Palette.AccentSoft, Palette.Accent, ToggleSpeed);
            speedButton.name = "PracticeSpeed";
            UiKit.Place((RectTransform)speedButton.transform, new Vector2(1f, .5f), new Vector2(1f, .5f), new Vector2(-148, 0), new Vector2(86, 26));

            var exitBtn = UiKit.Button(bar, "증강 목록으로", 12, Palette.Card, Palette.Text, Close);
            exitBtn.name = "ClosePracticeRound";
            UiKit.Place((RectTransform)exitBtn.transform, new Vector2(1f, .5f), new Vector2(1f, .5f), new Vector2(-54, 0), new Vector2(96, 26));
        }

        private void ToggleSpeed()
        {
            speed = speed < 2f ? 3f : (speed < 4f ? 6f : 1f);
            UiKit.SetButton(speedButton, "배속 " + Mathf.RoundToInt(speed) + "x", true, Palette.AccentSoft, Palette.Accent);
        }

        private void Update()
        {
            if (stopped || host == null) return;
            clock.Seconds += Time.unscaledDeltaTime * speed;
            host.Pump();
            CompletePeers();
            host.Pump();
        }

        private void CompletePeers()
        {
            string phase = host.Room.Snapshot().phase;
            for (int i = 1; i < 4; i++)
            {
                string key = phase + ":" + i;
                if (peerActions.Contains(key)) continue;
                if (phase == StockRules.AugmentPhase)
                    Send(i, StockRules.Choose, new CommandPayload { augmentId = market.GetPortfolio("P" + (i + 1)).candidates[0] });
                else if (phase == Protocol.Info || phase == Protocol.Reveal || phase == Protocol.Result)
                    Send(i, "COMPLETE_PHASE");
                else
                    continue;
                peerActions.Add(key);
            }
        }

        private void Send(int actor, string type, CommandPayload payload = null)
            => actors[actor].SendCommand(new Command { type = type, requestId = "practice-" + (++sequence), turn = host.Room.Snapshot().turn, payload = payload });

        public void Close()
        {
            if (stopped) return;
            stopped = true;
            Cleanup();
            gameObject.SetActive(false);
            Destroy(gameObject);
            onClose?.Invoke();
        }

        private void Cleanup()
        {
            controller?.Dispose(); controller = null;
            host?.Dispose(); host = null;
        }

        private void OnDestroy()
        {
            Cleanup();
        }
    }
}
