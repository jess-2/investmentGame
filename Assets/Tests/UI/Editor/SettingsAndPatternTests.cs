using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using BlackWhale.Flow;
using BlackWhale.Network;
using BlackWhale.Rules;
using BlackWhale.Rules.Information;
using BlackWhale.Shared;
using BlackWhale.UI.Dev;
using BlackWhale.UI.EditorTools;
using BlackWhale.UI.Presentation;
using BlackWhale.UI.State;
using BlackWhale.UI.View;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BlackWhale.UI.Tests
{
    public class SettingsAndPatternTests
    {
        [TestCase(Protocol.Info, UiBgm.Track.Info)]
        [TestCase(Protocol.Selection, UiBgm.Track.Info)]
        [TestCase(Protocol.Result, UiBgm.Track.Info)]
        [TestCase(Protocol.AbilitySelection, UiBgm.Track.Info)]
        [TestCase(StockRules.AugmentPhase, UiBgm.Track.Info)]
        [TestCase(Protocol.Investment, UiBgm.Track.Market)]
        [TestCase(Protocol.Reveal, UiBgm.Track.Market)]
        [TestCase(Protocol.Lobby, UiBgm.Track.Lobby)]
        public void PhaseMusicRetainsMarketTrackAndContinuesInfoElsewhere(string phase, UiBgm.Track expected)
        {
            var method = typeof(TabletView).GetMethod("BgmTrackFor", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.AreEqual(expected, method.Invoke(null, new object[] { new PublicState { phase = phase } }));
        }

        [Test]
        public void GameSettingsStayOpenDuringStateUpdatesAndEffectsAreIndependent()
        {
            float bgm = UiBgm.Volume, effects = UiSound.Volume;
            bool hadPref = PlayerPrefs.HasKey(UiSound.VolumePreferenceKey);
            float saved = PlayerPrefs.GetFloat(UiSound.VolumePreferenceKey);
            var canvas = new GameObject("InGameSettingsTest", typeof(RectTransform), typeof(Canvas));
            var market = MarketService.CreateStockSystem(123);
            using (var host = new LocalRoomHost(market, new SharedInformationService(market), settings: GameSettings.StockGame))
            {
                var client = host.Join("방장");
                using (var controller = new GameClientController(client))
                try
                {
                    host.Pump(); client.Pump();
                    var tablet = TabletView.Create((RectTransform)canvas.transform, controller);
                    var gear = tablet.GetComponentsInChildren<Button>().Single(b => b.name == "OpenSettings");
                    gear.onClick.Invoke();
                    var panel = tablet.GetComponentInChildren<GameSettingsPanel>();
                    Assert.IsNotNull(panel);
                    var slider = panel.GetComponentsInChildren<Slider>().Single(s => s.name == "EffectsVolumeSlider");
                    slider.value = .23f;
                    Assert.AreEqual(.23f, UiSound.Volume, .001);
                    Assert.AreEqual(bgm, UiBgm.Volume);
                    Assert.AreEqual(.23f, PlayerPrefs.GetFloat(UiSound.VolumePreferenceKey), .001);
                    host.Join("참가자"); host.Pump(); client.Pump(); tablet.Refresh();
                    Assert.IsTrue(panel.gameObject.activeInHierarchy);
                    panel.Close();
                    gear.onClick.Invoke();
                    panel = tablet.GetComponentInChildren<GameSettingsPanel>();
                    Assert.AreEqual(.23f, panel.GetComponentsInChildren<Slider>().Single(s => s.name == "EffectsVolumeSlider").value, .001);
                    panel.Close();
                    Assert.AreEqual(1000, gear.GetComponentInParent<Canvas>().sortingOrder);
                }
                finally
                {
                    Object.DestroyImmediate(canvas);
                    UiSound.Volume = effects;
                    if (hadPref) PlayerPrefs.SetFloat(UiSound.VolumePreferenceKey, saved);
                    else PlayerPrefs.DeleteKey(UiSound.VolumePreferenceKey);
                    PlayerPrefs.Save();
                }
            }
        }

        [Test]
        public void LeavingReleasesLobbySlotAndInvalidatesTokenWhileDisconnectCanReconnect()
        {
            var market = MarketService.CreateStockSystem(123);
            var room = new GameRoom("leave-test", market, new SharedInformationService(market), new MonotonicClock());
            room.Join("host", "방장"); room.Join("guest", "참가자");
            string token = room.DrainMessages().First(d => d.PlayerId == "P2" && d.Message.type == "WELCOME").Message.session.reconnectToken;
            room.Disconnect("guest");
            Assert.AreEqual("", room.Join("rejoined", "참가자", token));
            room.Leave("rejoined");
            Assert.AreEqual(1, room.Snapshot().players.Length);
            Assert.AreEqual("INVALID_RECONNECT_TOKEN", room.Join("stale", "참가자", token));
            Assert.AreEqual("", room.Join("replacement", "새 참가자"));
            Assert.AreEqual("P2", room.PlayerForConnection("replacement"));
            room.Disconnect("guest"); // A late socket close cannot remove the replacement.
            Assert.AreEqual(2, room.Snapshot().players.Length);
        }

        [Test]
        public async Task GracefulSocketLeaveRemovesGuestBeforeReplacementJoins()
        {
            var market = MarketService.CreateStockSystem(123);
            var clock = new MonotonicClock();
            var room = new GameRoom("socket-leave", market, new SharedInformationService(market), clock);
            var codec = new UnityWireCodec();
            using (var server = new TcpGameServer(room, codec, clock, 0))
            using (var host = await TcpGameClient.Connect("127.0.0.1", server.Port, "방장", codec))
            {
                await PumpUntil(server, host, () => host.PlayerId != null);
                using (var guest = await TcpGameClient.Connect("127.0.0.1", server.Port, "참가자", codec))
                {
                    await PumpUntil(server, guest, () => guest.PlayerId != null);
                    Assert.AreEqual(2, room.Snapshot().players.Length);
                    guest.Leave();
                    await PumpUntil(server, host, () => room.Snapshot().players.Length == 1);
                }
                using (var replacement = await TcpGameClient.Connect("127.0.0.1", server.Port, "새 참가자", codec))
                {
                    await PumpUntil(server, replacement, () => replacement.PlayerId != null);
                    Assert.AreEqual("P2", replacement.PlayerId);
                }
            }
        }

        private static async Task PumpUntil(TcpGameServer server, TcpGameClient client, Func<bool> condition)
        {
            var deadline = DateTime.UtcNow.AddSeconds(8);
            while (!condition())
            {
                if (DateTime.UtcNow > deadline) Assert.Fail("소켓 상태 변경 시간이 초과되었습니다.");
                server.Pump(); client.Pump();
                await Task.Delay(10);
            }
        }

        [Test]
        public void InGameLeaveHidesPlayerAndKeepsSettlementAccount()
        {
            var market = MarketService.CreateStockSystem(123);
            var room = new GameRoom("in-game-leave", market, new SharedInformationService(market), new MonotonicClock(),
                TimerMode.ManualForFixture, settings: GameSettings.StockGame);
            for (int i = 1; i <= 4; i++)
            {
                string connection = "c" + i;
                room.Join(connection, "Player " + i);
                Assert.IsTrue(room.ProcessCommand(connection, new Command { type = "SET_READY", requestId = "ready" + i,
                    payload = new CommandPayload { ready = true } }).success);
            }
            Assert.IsTrue(room.ProcessCommand("c1", new Command { type = "START_GAME", requestId = "start", payload = new CommandPayload() }).success);
            Assert.AreNotEqual(Protocol.Lobby, room.Snapshot().phase);
            room.Leave("c2");
            Assert.IsFalse(room.Snapshot().players.Any(p => p.playerId == "P2"));
            for (int i = 0; i < 8; i++) room.AdvanceManualPhase();
            Assert.IsFalse(room.Snapshot().players.Any(p => p.playerId == "P2"));
        }

        [Test]
        public void HiddenProbabilitiesRoundTripAndControlGeneratedOutcomesPerCompany()
        {
            var library = StockPatternLibrary.CreateDefault();
            var ai = library.baseSettings.HiddenFor("AI");
            ai.SetPercent(HiddenPatternKind.Lightning, 100);
            var food = library.baseSettings.HiddenFor("FOOD");
            food.SetPercent(HiddenPatternKind.UpDown, 100);
            var restored = JsonUtility.FromJson<StockPatternLibrary>(JsonUtility.ToJson(library)).Copy();
            foreach (string company in new[] { "AI", "FOOD", "BANK" })
                for (int seed = 0; seed < 40; seed++)
                {
                    var sample = new StockPatternSample();
                    restored.GenerateSelected(restored.patterns.First(), seed, 1, company, sample);
                    Assert.AreEqual(company == "AI" ? HiddenPatternKind.Lightning : company == "FOOD" ? HiddenPatternKind.UpDown : HiddenPatternKind.None, sample.Hidden);
                }
            Assert.AreEqual(60, restored.baseSettings.HiddenFor("BIO").decline);
            ai.SetPercent(HiddenPatternKind.Lightning, 35);
            Assert.AreEqual(100, ai.Kinds.Sum(k => ai.Percent(k)), .0001);
            var clone = library.Copy();
            clone.baseSettings.HiddenFor("AI").SetPercent(HiddenPatternKind.Crash, 100);
            Assert.AreEqual(35, ai.lightning);
        }

        [Test]
        public void HiddenPreviewIsSeparateAndMarketCardsFollowGameCompanyOrder()
        {
            var lab = ScriptableObject.CreateInstance<PatternLabWindow>();
            try
            {
                lab.Configure(123, 1, normalMarket: true);
                CollectionAssert.AreEqual(new[] { "AI", "BIO", "SPACE", "BANK", "FOOD", "AUTO" }, lab.Samples.Select(s => s.CompanyId));
                var method = typeof(PatternLabWindow).GetMethod("GenerateHiddenPreview", BindingFlags.Instance | BindingFlags.NonPublic);
                var sample = (StockPatternSample)method.Invoke(lab, new object[] { "AI", HiddenPatternKind.Crash });
                Assert.AreEqual(HiddenPatternKind.Crash, sample.Hidden);
                Assert.AreEqual(31, sample.DailyChangesBps.Length);
            }
            finally { Object.DestroyImmediate(lab); }
        }
    }
}
