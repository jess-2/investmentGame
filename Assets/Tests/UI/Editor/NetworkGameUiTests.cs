using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.IO;
using BlackWhale.Network;
using BlackWhale.Flow;
using BlackWhale.Rules;
using BlackWhale.Rules.Information;
using BlackWhale.Shared;
using BlackWhale.UI.Dev;
using BlackWhale.UI.Presentation;
using BlackWhale.UI.State;
using BlackWhale.UI.View;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace BlackWhale.UI.Tests
{
    public class NetworkGameUiTests
    {
        [Test]
        public void BankShowsAverageEntryLineAndAllAugmentProgressLines()
        {
            var go = new GameObject("BankChartAvgEntryTest", typeof(RectTransform), typeof(CanvasRenderer), typeof(BarChartGraphic));
            try
            {
                var chart = go.GetComponent<BarChartGraphic>();
                var state = new PublicState { stockSystem = true, phase = Protocol.Investment };
                var bankHolding = new PortfolioHolding
                {
                    companyId = "BANK", shares = 10, activeShares = 10,
                    averageEntryBps = 350, entryDay = 12, buyDays = 2, heldDays = 14,
                    steadyBuyReady = true, holdToEndReady = false, majorShareholderReady = false,
                    liveReturnBps = 800, liveProfit = 2666667
                };
                var portfolio = new PortfolioState { processedDay = 26, holdings = new[] { bankHolding }, augments = new[] { "LONG_TERM" } };
                chart.ShowAverageEntry(state, portfolio, "BANK", revealed: false, currentCloseBps: 750);

                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                Assert.AreEqual(350, typeof(BarChartGraphic).GetField("_averageEntryBps", flags).GetValue(chart));
                Assert.AreEqual(12, typeof(BarChartGraphic).GetField("_averageEntryDay", flags).GetValue(chart));
                Assert.AreEqual(750, typeof(BarChartGraphic).GetField("_livePriceBps", flags).GetValue(chart));

                var progressLine = typeof(TabletView).GetMethod("AugmentProgressLine", BindingFlags.Static | BindingFlags.NonPublic);
                StringAssert.Contains("BANK", (string)progressLine.Invoke(null, new object[] { "LONG_TERM", portfolio.holdings, 26 }));
                StringAssert.Contains("BANK", (string)progressLine.Invoke(null, new object[] { "STEADY_BUY", portfolio.holdings, 26 }));
                StringAssert.Contains("BANK", (string)progressLine.Invoke(null, new object[] { "HOLD_TO_END", portfolio.holdings, 26 }));
                StringAssert.Contains("10/15주", (string)progressLine.Invoke(null, new object[] { "MAJOR_SHAREHOLDER", portfolio.holdings, 26 }));
                StringAssert.Contains("1/3기업", (string)progressLine.Invoke(null, new object[] { "DIVERSIFY", portfolio.holdings, 26 }));
                StringAssert.Contains("BANK", (string)progressLine.Invoke(null, new object[] { "HIDDEN_LOSS_CONTROL", portfolio.holdings, 26 }));

                var shortHolding = new PortfolioHolding { companyId = "BANK", shares = -7, activeShares = -7 };
                StringAssert.Contains("BANK 7/7주", (string)progressLine.Invoke(null, new object[] { "DOWNTURN_EXPLORER", new[] { shortHolding }, 10 }));
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [Test]
        public void PositionStreakRampsByConsecutiveProfitOrLossDaysSinceEntry()
        {
            // 진입일(0일차, 평단 0) 이후 연속 수익 상승: +1 -> +2 -> +3 -> +4(상한)
            int?[] rising = { 0, 150, 320, 540, 800, 1100 };
            Assert.AreEqual(0, StockSystemPage.ComputePositionStreak(rising, processedDay: 0, activeShares: 5, entryDay: 0, averageEntryBps: 0));
            Assert.AreEqual(1, StockSystemPage.ComputePositionStreak(rising, processedDay: 1, activeShares: 5, entryDay: 0, averageEntryBps: 0));
            Assert.AreEqual(2, StockSystemPage.ComputePositionStreak(rising, processedDay: 2, activeShares: 5, entryDay: 0, averageEntryBps: 0));
            Assert.AreEqual(3, StockSystemPage.ComputePositionStreak(rising, processedDay: 3, activeShares: 5, entryDay: 0, averageEntryBps: 0));
            Assert.AreEqual(StockSystemPage.MaxStreakLevel, StockSystemPage.ComputePositionStreak(rising, processedDay: 4, activeShares: 5, entryDay: 0, averageEntryBps: 0));
            Assert.AreEqual(StockSystemPage.MaxStreakLevel, StockSystemPage.ComputePositionStreak(rising, processedDay: 5, activeShares: 5, entryDay: 0, averageEntryBps: 0));

            // 미보유(0주)면 즉시 0
            Assert.AreEqual(0, StockSystemPage.ComputePositionStreak(rising, processedDay: 4, activeShares: 0, entryDay: 0, averageEntryBps: 0));

            // 진입일(2일차, 평단 +320) 이후 연속 손실 하락: -1 -> -2 -> -3
            int?[] falling = { 0, 150, 320, 200, 50, -100 };
            Assert.AreEqual(-1, StockSystemPage.ComputePositionStreak(falling, processedDay: 3, activeShares: 3, entryDay: 2, averageEntryBps: 320));
            Assert.AreEqual(-2, StockSystemPage.ComputePositionStreak(falling, processedDay: 4, activeShares: 3, entryDay: 2, averageEntryBps: 320));
            Assert.AreEqual(-3, StockSystemPage.ComputePositionStreak(falling, processedDay: 5, activeShares: 3, entryDay: 2, averageEntryBps: 320));

            // 숏 포지션(하락장 탐색기, activeShares < 0): 주가 하락이 연속 수익(+)
            Assert.AreEqual(1, StockSystemPage.ComputePositionStreak(falling, processedDay: 3, activeShares: -5, entryDay: 2, averageEntryBps: 320));
            Assert.AreEqual(2, StockSystemPage.ComputePositionStreak(falling, processedDay: 4, activeShares: -5, entryDay: 2, averageEntryBps: 320));
            Assert.AreEqual(3, StockSystemPage.ComputePositionStreak(falling, processedDay: 5, activeShares: -5, entryDay: 2, averageEntryBps: 320));

            // 수익 중 소폭 눌림(여전히 진입가 위)은 빨강으로 뒤집히지 않고 강도만 완만히 낮춤
            int?[] pullback = { 0, 200, 500, 400, 650 };
            Assert.AreEqual(2, StockSystemPage.ComputePositionStreak(pullback, processedDay: 2, activeShares: 4, entryDay: 0, averageEntryBps: 0));
            Assert.AreEqual(1, StockSystemPage.ComputePositionStreak(pullback, processedDay: 3, activeShares: 4, entryDay: 0, averageEntryBps: 0));
            Assert.AreEqual(2, StockSystemPage.ComputePositionStreak(pullback, processedDay: 4, activeShares: 4, entryDay: 0, averageEntryBps: 0));
        }

        [Test]
        public void CardStreakFxIntensifiesBorderWithoutShakingCard()
        {
            var canvas = new GameObject("CardStreakFxTest", typeof(RectTransform), typeof(Canvas));
            try
            {
                var card = UiKit.Panel((RectTransform)canvas.transform, "ShareCardBackground", Palette.Card, rounded: true).rectTransform;
                card.anchoredPosition = new Vector2(120f, -80f);
                var fx = CardStreakFx.Attach(card, "AI");

                Assert.IsFalse(fx.IsActive);
                fx.SetStreak(1, triggerStepAction: true);
                Assert.IsTrue(fx.IsActive);
                float alpha1 = fx.BorderAlpha;
                float glow1 = fx.GlowAlpha;
                Assert.IsFalse(fx.GlintActive, "1단계는 깔끔한 기본 테두리");

                fx.SetStreak(3, triggerStepAction: true);
                Assert.Greater(fx.BorderAlpha, alpha1, "연속 수익이 쌓일수록 테두리가 선명해집니다");
                Assert.Greater(fx.GlowAlpha, glow1, "연속 수익이 쌓일수록 글로우가 강해집니다");
                Assert.IsTrue(fx.GlintActive, "2연속 이상부터 테두리 글린트 모션 활성");
                Assert.AreEqual(new Vector2(120f, -80f), card.anchoredPosition, "카드 위치 흔들림 없음");

                fx.SetStreak(-4, triggerStepAction: true);
                Assert.AreEqual(-4, fx.Streak);
                Assert.IsTrue(fx.GlintActive);
                Assert.AreEqual(new Vector2(120f, -80f), card.anchoredPosition, "연속 손실에서도 카드 위치 흔들림 없음");

                fx.SetStreak(0, triggerStepAction: false);
                Assert.IsFalse(fx.IsActive);

                // +20% 이상: 황금빛 테두리 활성(코인 낙하는 아직 미발동)
                fx.SetState(streak: 2, liveReturnBps: 2100, holdingActive: true, triggerStepAction: true);
                Assert.IsTrue(fx.IsGoldActive, "+20% 이상이면 황금빛 테두리 활성");
                Assert.IsFalse(fx.IsCoinRainPlaying, "+40% 미만에서는 코인 낙하 미발동");
                Assert.IsFalse(fx.IsTearActive);
                Assert.Greater(fx.BorderColor.r, 0.9f, "황금빛 테두리는 높은 R 채널을 가집니다");
                Assert.Greater(fx.BorderColor.g, 0.7f, "황금빛 테두리는 높은 G 채널을 가집니다");

                // +40% 이상: 1초 동안 코인 낙하 발동 + 황금빛 테두리 유지
                fx.SetState(streak: 3, liveReturnBps: 4200, holdingActive: true, triggerStepAction: true);
                Assert.IsTrue(fx.IsGoldActive);
                Assert.IsTrue(fx.IsCoinRainPlaying, "+40% 이상이면 1초 코인 낙하 발동");
                Assert.IsNotNull(card.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "CoinRainBurst"));

                // -20% 이하: 눈물 이모티콘 활성(벼락은 아직 미발동)
                fx.SetState(streak: -2, liveReturnBps: -2200, holdingActive: true, triggerStepAction: true);
                Assert.IsFalse(fx.IsGoldActive);
                Assert.IsTrue(fx.IsTearActive, "-20% 이하이면 눈물 이모티콘 활성");
                Assert.IsFalse(fx.IsLightningPlaying, "-40% 미만 손실에서는 벼락 미발동");
                var tearEmote = card.GetComponentsInChildren<Transform>(true).Single(t => t.name == "LossTearEmote");
                Assert.IsTrue(tearEmote.gameObject.activeSelf);

                // -40% 이하: 벼락 효과 발동 + 눈물 유지 + 카드 위치 흔들림 없음
                fx.SetState(streak: -4, liveReturnBps: -4300, holdingActive: true, triggerStepAction: true);
                Assert.IsTrue(fx.IsTearActive);
                Assert.IsTrue(fx.IsLightningPlaying, "-40% 이하이면 벼락 효과 발동");
                Assert.IsNotNull(card.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "LightningStrikeBurst"));
                Assert.AreEqual(new Vector2(120f, -80f), card.anchoredPosition, "벼락 시에도 카드 위치 흔들림 없음");

                // 전량 청산 시 모든 효과 즉시 해제
                fx.SetState(streak: 0, liveReturnBps: 0, holdingActive: false, triggerStepAction: false);
                Assert.IsFalse(fx.IsActive);
                Assert.IsFalse(fx.IsGoldActive);
                Assert.IsFalse(fx.IsTearActive);
                Assert.IsFalse(fx.IsCoinRainPlaying);
                Assert.IsFalse(fx.IsLightningPlaying);
            }
            finally { UnityEngine.Object.DestroyImmediate(canvas); }
        }

        [Test]
        public void AugmentLabGroupsAugmentsByCategoryHierarchyWithoutItemCategory()
        {
            var canvas = new GameObject("AugmentLabCategoryTest", typeof(RectTransform), typeof(Canvas));
            try
            {
                var panel = AugmentLabPanel.Create((RectTransform)canvas.transform, null, null);
                var content = panel.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Content");
                var names = Enumerable.Range(0, content.childCount).Select(i => content.GetChild(i).name).ToList();

                int idxRisk = names.IndexOf("CategoryHeader_위험");
                int idxLong = names.IndexOf("CategoryHeader_장기");
                int idxDiv = names.IndexOf("CategoryHeader_분산");
                int idxAttack = names.IndexOf("CategoryHeader_공격");

                Assert.GreaterOrEqual(idxRisk, 0);
                Assert.Greater(idxLong, idxRisk);
                Assert.Greater(idxDiv, idxLong);
                Assert.Greater(idxAttack, idxDiv);
                Assert.AreEqual(-1, names.IndexOf("CategoryHeader_아이템"), "아이템 분류 헤더는 제거되어야 합니다");
                Assert.AreEqual(-1, names.IndexOf("CategoryEmpty_아이템"), "아이템 빈 섹션도 제거되어야 합니다");

                foreach (string id in StockRules.Augments)
                {
                    int rowIdx = names.IndexOf("AugmentRow_" + id);
                    Assert.Greater(rowIdx, 0, "row exists for " + id);
                    string cat = StockRules.Category(id);
                    if (cat == StockRules.RiskCategory) Assert.That(rowIdx, Is.InRange(idxRisk + 1, idxLong - 1));
                    else if (cat == StockRules.LongTermCategory) Assert.That(rowIdx, Is.InRange(idxLong + 1, idxDiv - 1));
                    else if (cat == StockRules.DiversifyCategory) Assert.That(rowIdx, Is.InRange(idxDiv + 1, idxAttack - 1));
                    else if (cat == StockRules.AttackCategory) Assert.Greater(rowIdx, idxAttack);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(canvas); }
        }

        [Test]
        public void ChatSubmissionPreservesKoreanImeCompositionWithoutDuplication()
        {
            // 1) 입력창 포커스 상태에서 마지막 한글 음절이 조합 중일 때(끝 위치)
            Assert.AreEqual("안녕하세요", TabletView.ResolveChatSubmissionText(
                currentText: "안녕하세", liveComposition: "요", caretPosition: 5, inputFocused: true,
                cachedBaseText: "안녕하세", cachedComposition: "요", cachedCaret: 4, canUseCachedComposition: true));

            // 2) 한글 한 글자만 조합 중일 때(_chatInput.text == "")
            Assert.AreEqual("ㅋ", TabletView.ResolveChatSubmissionText(
                currentText: "", liveComposition: "ㅋ", caretPosition: 1, inputFocused: true,
                cachedBaseText: "", cachedComposition: "ㅋ", cachedCaret: 0, canUseCachedComposition: true));

            // 3) 문장 중간에서 한글을 조합 중일 때
            Assert.AreEqual("안녕하세요", TabletView.ResolveChatSubmissionText(
                currentText: "안녕세요", liveComposition: "하", caretPosition: 3, inputFocused: true,
                cachedBaseText: "안녕세요", cachedComposition: "하", cachedCaret: 2, canUseCachedComposition: true));

            // 4) DeactivateInputField가 caretPosition을 0으로 초기화한 직후에도 캐시된 커서 위치에 삽입
            Assert.AreEqual("안녕하세요", TabletView.ResolveChatSubmissionText(
                currentText: "안녕하세", liveComposition: "요", caretPosition: 0, inputFocused: false,
                cachedBaseText: "안녕하세", cachedComposition: "요", cachedCaret: 4, canUseCachedComposition: true));

            // 5) Enter 프레임에서 compositionString이 먼저 비워졌으나 text에 반영되지 않은 경우 직전 프레임 조합 복원
            Assert.AreEqual("안녕하세요", TabletView.ResolveChatSubmissionText(
                currentText: "안녕하세", liveComposition: "", caretPosition: 0, inputFocused: false,
                cachedBaseText: "안녕하세", cachedComposition: "요", cachedCaret: 4, canUseCachedComposition: true));

            // 6) OS IME가 이미 text에 마지막 글자를 확정한 경우 중복 삽입하지 않음
            Assert.AreEqual("안녕하세요", TabletView.ResolveChatSubmissionText(
                currentText: "안녕하세요", liveComposition: "", caretPosition: 5, inputFocused: true,
                cachedBaseText: "안녕하세", cachedComposition: "요", cachedCaret: 4, canUseCachedComposition: true));

            // 7) 백스페이스 등으로 조합을 지웠거나 오래된 캐시는 되살리지 않음
            Assert.AreEqual("안녕하세", TabletView.ResolveChatSubmissionText(
                currentText: "안녕하세", liveComposition: "", caretPosition: 4, inputFocused: true,
                cachedBaseText: "안녕하세", cachedComposition: "요", cachedCaret: 4, canUseCachedComposition: false));
        }

        [UnityTest]
        public IEnumerator SwapKeepsPlayerColorsAndRanksControlledAccountLossRates()
        {
            var client = new PlanningClient(); var controller = new GameClientController(client);
            var canvas = new GameObject("Swap identity UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvas.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);
            try
            {
                var ids = new[] { "P1", "P2", "P3", "P4" };
                client.Receive(new ServerMessage { type = "WELCOME", session = new Session { playerId = "P1" } });
                var state = new PublicState { turn = 5, totalTurns = 6, stockSystem = true, windowInformation = true, phase = Protocol.Info,
                    swapTurn = true, swapControllerIds = ids, swapAccountIds = new[] { "P2", "P3", "P4", "P1" }, swapBonusPercent = 50,
                    initialPlayerOrder = ids, phaseEndsAtServerSeconds = 60,
                    players = ids.Select(id => new Player { playerId = id, displayName = id, connected = true }).ToArray(),
                    liveAssets = new[] {
                        new LiveAssetRow { playerId = "P1", startingAssets = 1000000000, totalAssets = 950000000, turnReturnBps = -500 },
                        new LiveAssetRow { playerId = "P2", startingAssets = 200000000, totalAssets = 160000000, turnReturnBps = -2000 },
                        new LiveAssetRow { playerId = "P3", startingAssets = 100000000, totalAssets = 50000000, turnReturnBps = -5000 },
                        new LiveAssetRow { playerId = "P4", startingAssets = 50000000, totalAssets = 55000000, turnReturnBps = 1000 } },
                    shareMarket = UiRules.CompanyIds.Select(id => new CompanyShareState { companyId = id,
                        owners = ids.Select(p => new ShareOwner { playerId = p, shares = id == "AI" && p == "P2" ? 10 : 0 }).ToArray(),
                        fills = id == "AI" ? new[] { new StockFill { playerId = "P2", day = 0, quantity = 10 } } : Array.Empty<StockFill>() }).ToArray() };
                var portfolio = new PortfolioState { usedSlots = 10, augmentChosen = true, augments = Array.Empty<string>(), candidates = Array.Empty<string>(),
                    holdings = UiRules.CompanyIds.Select(id => new PortfolioHolding { companyId = id, shares = id == "AI" ? 10 : 0, activeShares = id == "AI" ? 10 : 0 }).ToArray() };
                var view = new PlayerView { turn = 5, phase = state.phase, recipientPlayerId = "P1", assets = 200000000, coins = 15, portfolio = portfolio,
                    companies = UiRules.CompanyIds.Select(id => new VisibleCompany { companyId = id }).ToArray() };
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state }); client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                TabletView.Create((RectTransform)canvas.transform, controller);
                yield return new WaitForSecondsRealtime(1.2f); Canvas.ForceUpdateCanvases();
                Assert.AreEqual(Palette.Player("P1"), canvas.GetComponentsInChildren<Image>().Single(i => i.name == "SwapOwnAssets").color, "own asset card uses local player color");
                Assert.AreEqual(Palette.Player("P2"), canvas.GetComponentsInChildren<Image>().Single(i => i.name == "SwapTargetAssets").color, "target account card uses target player color");
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "swap-assets-change-intro");
                canvas.GetComponentsInChildren<ClickRelay>().Single(r => r.name == "SwapIntro").OnPointerClick(new PointerEventData(null));
                yield return null;
                state.phase = Protocol.Investment; view.phase = state.phase;
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state }); client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                yield return new WaitForSecondsRealtime(.5f);
                var expected = new[] { "P1", "P2", "P4", "P3" };
                for (int i = 0; i < 4; i++) {
                    var slot = canvas.GetComponentsInChildren<RectTransform>().Single(r => r.name == "RankSlot" + (i + 1));
                    Assert.AreEqual(Palette.Player(expected[i]), slot.GetComponentsInChildren<Image>().Single(img => img.name == "PlayerFace").color);
                    StringAssert.Contains(expected[i], string.Join(" ", slot.GetComponentsInChildren<Text>().Select(t => t.text)));
                }
                var slot4Gap = canvas.GetComponentsInChildren<RectTransform>().Single(r => r.name == "RankSlot4")
                    .GetComponentsInChildren<Text>().Single(t => t.name == "RankGap").text;
                StringAssert.Contains("P2", slot4Gap);
                StringAssert.Contains("50% 하락", slot4Gap);
                var inventory = canvas.GetComponentsInChildren<RectTransform>().Single(r => r.name == "ShareInventory_AI");
                Assert.AreEqual(10, inventory.GetComponentsInChildren<Image>().Count(i => i.name.StartsWith("ShareUnit_") && i.color == Palette.Player("P1")), "controlled holdings retain my teal color");
                Assert.AreEqual(10, state.shareMarket.Single(c => c.companyId == "AI").owners.Single(o => o.playerId == "P2").shares, "presentation never changes account ownership");
                state.liveAssets[1].totalAssets = 80000000; state.liveAssets[1].turnReturnBps = -6000;
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                yield return null;
                var second = canvas.GetComponentsInChildren<RectTransform>().Single(r => r.name == "RankSlot2");
                StringAssert.Contains("P2", string.Join(" ", second.GetComponentsInChildren<Text>().Select(t => t.text)));
                StringAssert.Contains("P1", second.GetComponentsInChildren<Text>().Single(t => t.name == "RankGap").text);
                StringAssert.Contains("60% 하락", second.GetComponentsInChildren<Text>().Single(t => t.name == "RankGap").text);
                yield return new WaitForSecondsRealtime(3f); Canvas.ForceUpdateCanvases();
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "swap-player-colors-and-loss-ranking");
                ClickPlanning(canvas, "ExpandShare_AI"); yield return new WaitForSecondsRealtime(.4f);
                var chart = canvas.GetComponentsInChildren<BarChartGraphic>().Single(c => c.name == "ZoomChart_AI");
                var fills = (StockFill[])typeof(BarChartGraphic).GetField("fills", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(chart);
                Assert.AreEqual("P2", fills.Single().playerId, "my fills come from the account I control");
                ClickPlanning(canvas, "ShrinkChart");
                state.swapTurn = false; state.turn = 6; view.turn = 6;
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state }); client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                yield return null;
                Assert.IsFalse(canvas.GetComponentsInChildren<Text>().Any(t => t.name == "RankGap" && t.text.Contains("운용")), "normal turn restores standard rank gap display");
            }
            finally { controller.Dispose(); UnityEngine.Object.DestroyImmediate(canvas); }
        }

        [UnityTest]
        public IEnumerator PreRoomTutorialGuidesRealRoundWithPointedControls()
        {
            var ui = Create("Guided tutorial entry");
            try
            {
                yield return null; yield return null;
                Assert.IsFalse(ui.GetComponentsInChildren<Button>().Any(b => b.name == "OpenTutorial"), "tutorial button is hidden during prologue");
                typeof(DevTabletBootstrap).GetMethod("FinishPrologue", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(ui, null);
                yield return null;
                var canvas = ui.GetComponentInChildren<Canvas>();
                var entry = ui.GetComponentsInChildren<Button>().Single(b => b.name == "OpenTutorial");
                Assert.AreEqual("ConnectionCard", entry.transform.parent.name, "tutorial button is inside the connection card");
                var labEntry = ui.GetComponentsInChildren<Button>().Single(b => b.name == "OpenAugmentLab");
                Assert.AreEqual("ConnectionCard", labEntry.transform.parent.name, "augment lab button is inside the connection card");
                Assert.IsNotNull(entry, "tutorial is available before creating a room");
                Assert.IsNull(ui.GetComponentInChildren<NetworkSession>(), "no network room exists at the entry screen");
                entry.onClick.Invoke();
                yield return null;
                var tutorial = ui.GetComponentInChildren<GuidedTutorial>();
                Assert.IsNotNull(tutorial);
                Assert.AreEqual(1, tutorial.Room.Snapshot().turn);
                Assert.IsFalse(tutorial.Room.Snapshot().developerMode);
                Assert.IsNotNull(tutorial.GetComponentInChildren<TabletView>(), "uses the actual game view");
                bool verifiedSnipe = false, verifiedDownturnProfit = false, verifiedDrawExplain = false, verifiedSwapExplain = false;
                while (tutorial.Step < tutorial.LessonCount - 1)
                {
                    int step = tutorial.Step;
                    yield return new WaitForSecondsRealtime(.55f);
                    if (tutorial.Step != step) continue;
                    if (step == 9)
                    {
                        tutorial.GetComponentsInChildren<Button>().Single(b => b.name == "ShrinkChart").onClick.Invoke();
                        yield return new WaitForSecondsRealtime(.3f);
                        Assert.IsTrue(tutorial.IsRecovering);
                        Assert.AreEqual("Expand_AI", tutorial.Coach.Target.name);
                        tutorial.Coach.Target.GetComponent<Button>().onClick.Invoke();
                        yield return new WaitForSecondsRealtime(.3f);
                        Assert.IsFalse(tutorial.IsRecovering); Assert.AreEqual(step, tutorial.Step);
                    }
                    if (step == 15)
                    {
                        // Regression: an enlarged chart can obscure a required trading control.
                        var card = tutorial.GetComponentsInChildren<RectTransform>().Single(t => t.name == "ShareCard_AI");
                        card.GetComponentsInChildren<Button>().Single(b => b.name == "ExpandShare_AI").onClick.Invoke();
                        yield return new WaitForSecondsRealtime(.4f);
                        Assert.IsTrue(tutorial.IsRecovering);
                        Assert.AreEqual("ShrinkChart", tutorial.Coach.Target.name);
                        Assert.AreEqual(step, tutorial.Step, "opening another screen does not skip the current lesson");
                        var shrink = tutorial.Coach.Target.GetComponent<Button>();
                        var pointer = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(null, tutorial.Coach.Target.position) };
                        var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(pointer, hits);
                        Assert.IsTrue(hits.Count > 0 && (hits[0].gameObject.transform == shrink.transform || hits[0].gameObject.transform.IsChildOf(shrink.transform)), "shrink is clickable through tutorial shading");
                        CapturePlanningScreen(canvas, "guided-tutorial-zoom-recovery");
                        shrink.onClick.Invoke();
                        yield return new WaitForSecondsRealtime(.4f);
                        Assert.IsFalse(tutorial.IsRecovering);
                        Assert.AreEqual(step, tutorial.Step, "shrinking does not count as pressing the buy button");
                        Assert.AreEqual("LiveOrder_AI_1", tutorial.Coach.Target.name);
                    }
                    if (step == 23)
                    {
                        tutorial.GetComponentsInChildren<ClickRelay>().Single(c => c.name == "OwnJob").OnPointerClick(new PointerEventData(null));
                        yield return new WaitForSecondsRealtime(.3f);
                        Assert.IsTrue(tutorial.IsRecovering);
                        Assert.AreEqual("CloseGameScreen", tutorial.Coach.Target.name);
                        tutorial.Coach.Target.GetComponent<Button>().onClick.Invoke();
                        yield return new WaitForSecondsRealtime(.3f);
                        Assert.IsFalse(tutorial.IsRecovering);
                        Assert.AreEqual(step, tutorial.Step);
                        Assert.AreEqual("AugmentList", tutorial.Coach.Target.name);
                    }
                    var target = tutorial.Coach.Target;
                    Assert.IsNotNull(target, "real target is present at lesson " + step);
                    var next = tutorial.GetComponentsInChildren<Button>().Single(b => b.name == "TutorialNext");
                    var headingText = tutorial.GetComponentsInChildren<Text>().Single(t => t.name == "TutorialHeading").text;
                    if (headingText.Contains("그래프 그리기")) verifiedDrawExplain = true;
                    if (headingText.Contains("계좌 교환")) verifiedSwapExplain = true;
                    if (step == 20)
                    {
                        var snipe = tutorial.Room.Snapshot().snipes?.FirstOrDefault(e => e.kind == SnipeRules.Id && e.shooterId == "P1" && e.targetId == "P2");
                        Assert.IsNotNull(snipe, "P1 sniped P2 in Round 1");
                        Assert.AreEqual(6, snipe.closedShares, "P2's 6 AI shares were forcibly liquidated");
                        verifiedSnipe = true;
                    }
                    if (step == 32)
                    {
                        var shortHolding = tutorial.Controller.Store.View?.portfolio?.holdings?.FirstOrDefault(h => h.companyId == tutorial.DownturnCompany);
                        Assert.IsNotNull(shortHolding);
                        Assert.Less(shortHolding.activeShares, 0, "short position active in Round 2");
                        Assert.Greater(shortHolding.shortReturnBps, 0, "downturn explorer shows positive 2.5x short profit");
                        verifiedDownturnProfit = true;
                    }
                    if (step == 5 || step == 9 || step == 15 || step == 25)
                    {
                        if (step == 25) yield return new WaitForSecondsRealtime(1.2f);
                        Canvas.ForceUpdateCanvases();
                        CapturePlanningScreen(canvas, "guided-tutorial-" + step);
                    }
                    var speech = tutorial.GetComponentsInChildren<RectTransform>().Single(t => t.name == "TutorialSpeechBubble");
                    var corners = new Vector3[4]; speech.GetWorldCorners(corners);
                    foreach (var corner in corners) {
                        var pixel = RectTransformUtility.WorldToScreenPoint(null, corner);
                        Assert.That(pixel.x, Is.InRange(-1f, Screen.width + 1f), "bubble remains horizontally on screen at " + step);
                        Assert.That(pixel.y, Is.InRange(-1f, Screen.height + 1f), "bubble remains vertically on screen at " + step);
                    }
                    if (next.interactable) next.onClick.Invoke();
                    else if (step == 16 || step == 21 || step == 31 || step == 33)
                    {
                        float deadline = Time.realtimeSinceStartup + 25;
                        while (tutorial.Step == step && Time.realtimeSinceStartup < deadline) yield return null;
                        Assert.AreNotEqual(step, tutorial.Step, "actual market days advance in timed lesson " + step);
                    }
                    else
                    {
                        var pointer = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(null, target.TransformPoint(target.rect.center)) };
                        var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(pointer, hits);
                        Assert.IsTrue(hits.Count > 0 && (hits[0].gameObject.transform == target || hits[0].gameObject.transform.IsChildOf(target)),
                            "speech bubble and shading leave the highlighted control clickable at " + step + ": " + (hits.Count > 0 ? hits[0].gameObject.name : "no hit"));
                        var button = target.GetComponent<Button>();
                        if (button != null)
                        {
                            Assert.IsTrue(button.interactable, "real action is allowed at " + step);
                            button.onClick.Invoke();
                        }
                        else
                        {
                            var relay = target.GetComponent<ClickRelay>();
                            Assert.IsNotNull(relay, "highlight points to a clickable Button or ClickRelay at " + step);
                            relay.OnPointerClick(pointer);
                            yield return null;
                            relay.OnPointerClick(pointer);
                        }
                        float deadline = Time.realtimeSinceStartup + 3;
                        while (tutorial.Step == step && Time.realtimeSinceStartup < deadline) yield return null;
                        Assert.AreNotEqual(step, tutorial.Step, "actual action advances lesson " + step);
                    }
                }
                Assert.IsTrue(verifiedSnipe, "tutorial verified (공격) 저격! augment");
                Assert.IsTrue(verifiedDownturnProfit, "tutorial verified (분산) 하락장 탐색기 augment");
                Assert.IsTrue(verifiedDrawExplain, "tutorial explained Round 3 draw turn");
                Assert.IsTrue(verifiedSwapExplain, "tutorial explained Round 5 swap turn");
                Assert.AreEqual(Protocol.Ended, tutorial.Room.Snapshot().phase);
                Assert.IsNotNull(tutorial.Controller.Store.Scoreboard, "actual market settled the round");
                Assert.IsNull(ui.GetComponentInChildren<NetworkSession>(), "tutorial never opens a network listener");
                tutorial.GetComponentsInChildren<Button>().Single(b => b.name == "TutorialNext").onClick.Invoke();
                yield return null;
                Assert.IsNotNull(ui.GetComponentsInChildren<Button>().Single(b => b.name == "OpenTutorial"));
                Assert.IsNull(ui.GetComponentInChildren<GuidedTutorial>());
                ui.GetComponentsInChildren<Button>().Single(b => b.name == "OpenTutorial").onClick.Invoke();
                yield return null;
                Assert.AreEqual(0, ui.GetComponentInChildren<GuidedTutorial>().Step, "reopening creates a fresh real round");
                var old = ui.GetComponentInChildren<GuidedTutorial>();
                old.GetComponentsInChildren<Button>().Single(b => b.name == "TutorialRestart").onClick.Invoke();
                yield return null;
                var fresh = ui.GetComponentInChildren<GuidedTutorial>();
                Assert.IsNotNull(fresh); Assert.AreNotSame(old, fresh); Assert.AreEqual(0, fresh.Step);
                Assert.AreEqual(StockRules.AugmentPhase, fresh.Room.Snapshot().phase);
                fresh.GetComponentsInChildren<Button>().Single(b => b.name == "CloseTutorial").onClick.Invoke();
                yield return null;
                Assert.IsNotNull(ui.GetComponentsInChildren<Button>().Single(b => b.name == "OpenTutorial"));
            }
            finally { UnityEngine.Object.DestroyImmediate(ui.gameObject); }
        }
        [UnityTest]
        public IEnumerator AugmentTextArtworkAndConfirmationHaveSeparateSpace()
        {
            var client = new PlanningClient(); var controller = new GameClientController(client);
            var canvas = new GameObject("Augment layout regression", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvas.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);
            Func<RectTransform, Rect> bounds = rt => {
                var points = new Vector3[4]; rt.GetWorldCorners(points);
                return Rect.MinMaxRect(points[0].x, points[0].y, points[2].x, points[2].y);
            };
            try
            {
                client.Receive(new ServerMessage { type = "WELCOME", session = new Session { playerId = "P1" } });
                var state = new PublicState { turn = 1, totalTurns = 6, stockSystem = true, windowInformation = true, phase = StockRules.AugmentPhase, phaseEndsAtServerSeconds = 20,
                    players = new[] { "P1", "P2", "P3", "P4" }.Select(id => new Player { playerId = id, displayName = id, connected = true }).ToArray(),
                    liveAssets = new[] { "P1", "P2", "P3", "P4" }.Select(id => new LiveAssetRow { playerId = id, totalAssets = StockRules.InitialAssets }).ToArray(),
                    shareMarket = UiRules.CompanyIds.Select(id => new CompanyShareState { companyId = id, owners = Array.Empty<ShareOwner>() }).ToArray() };
                var portfolio = new PortfolioState { augments = Array.Empty<string>(), candidates = new[] { "HIDDEN_LOSS_CONTROL", "BIO_RESEARCH", "CONCENTRATION" }, candidateRerolled = new bool[3],
                    holdings = UiRules.CompanyIds.Select(id => new PortfolioHolding { companyId = id }).ToArray() };
                var view = new PlayerView { turn = 1, phase = state.phase, recipientPlayerId = "P1", assets = StockRules.InitialAssets, coins = 15, portfolio = portfolio,
                    companies = UiRules.CompanyIds.Select(id => new VisibleCompany { companyId = id }).ToArray() };
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state }); client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                var tablet = TabletView.Create((RectTransform)canvas.transform, controller);
                yield return new WaitForSecondsRealtime(.7f); Canvas.ForceUpdateCanvases();
                var viewport = canvas.GetComponentsInChildren<RectTransform>().Single(t => t.name == "AugmentDescriptionViewport_HIDDEN_LOSS_CONTROL");
                var artwork = canvas.GetComponentsInChildren<RectTransform>().Single(t => t.name == "AugmentArtwork_HIDDEN_LOSS_CONTROL");
                Assert.IsFalse(bounds(viewport).Overlaps(bounds(artwork)), "description and artwork regions never overlap");
                Assert.IsNotNull(viewport.GetComponent<RectMask2D>(), "long text is clipped to its own scroll viewport");
                Assert.IsNotNull(viewport.GetComponent<ScrollRect>(), "the entire long description can be read by scrolling");
                var text = canvas.GetComponentsInChildren<Text>().Single(t => t.name == "AugmentDescription_HIDDEN_LOSS_CONTROL");
                Assert.GreaterOrEqual(text.rectTransform.rect.height + 1, text.preferredHeight, "scroll content contains the full description");
                yield return new WaitForSecondsRealtime(3.5f);
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "augment-description-separated-from-artwork");
                state.phase = Protocol.Info; state.phaseEndsAtServerSeconds = 60; view.phase = state.phase; portfolio.augmentChosen = true; portfolio.augments = new[] { "SPACE_PIONEER" };
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state }); client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                foreach (bool developer in new[] { false, true })
                foreach (var size in new[] { new Vector2(1280, 720), new Vector2(1024, 600) }) {
                    state.developerMode = developer;
                    client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                    UiKit.Place(tablet.Root, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, size);
                    yield return null; Canvas.ForceUpdateCanvases(); yield return null;
                    var job = canvas.GetComponentsInChildren<RectTransform>().Single(t => t.name == "OwnJob");
                    var done = canvas.GetComponentsInChildren<Button>().Single(b => b.name == (developer ? "DeveloperNext" : "PhaseComplete"));
                    Assert.IsFalse(bounds(job).Overlaps(bounds((RectTransform)done.transform)), "augment panel does not cover confirmation at " + size + " developer=" + developer);
                    Assert.IsNotNull(canvas.GetComponentsInChildren<RectTransform>().Single(t => t.name == "AugmentList").GetComponent<RectMask2D>());
                }
                state.developerMode = false; client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                UiKit.Stretch(tablet.Root); yield return new WaitForSecondsRealtime(3.5f); Canvas.ForceUpdateCanvases();
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "confirmation-above-augment-panel");
            }
            finally { controller.Dispose(); UnityEngine.Object.DestroyImmediate(canvas); }
        }
        [UnityTest]
        public IEnumerator AugmentLab_DisplaysEditsAndLaunchesFullPracticeRound()
        {
            var ui = Create("Augment lab entry");
            try
            {
                yield return null; yield return null;
                typeof(DevTabletBootstrap).GetMethod("FinishPrologue", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(ui, null);
                yield return null;
                ui.GetComponentsInChildren<Button>().Single(b => b.name == "OpenAugmentLab").onClick.Invoke();
                yield return null;
                var lab = ui.GetComponentInChildren<AugmentLabPanel>();
                Assert.IsNotNull(lab, "augment lab opens from connection card");
                Assert.IsNotNull(lab.GetComponentInChildren<RectMask2D>(), "augment list uses RectMask2D so rows are visible");
                Assert.IsNull(lab.GetComponentInChildren<Mask>(), "augment list must not use zero-alpha Mask");
                var rows = lab.GetComponentsInChildren<Button>().Where(b => b.name.StartsWith("AugmentRow_", StringComparison.Ordinal)).ToArray();
                Assert.AreEqual(StockRules.Augments.Length, rows.Length);
                Assert.IsTrue(rows.All(r => ((RectTransform)r.transform).rect.height > 0f), "all augment rows have positive height");
                Assert.IsNotNull(lab.GetComponentsInChildren<RectTransform>().Single(t => t.name == "AugmentEffectBox"));

                lab.GetComponentsInChildren<Button>().Single(b => b.name == "AugmentRow_MAJOR_SHAREHOLDER").onClick.Invoke();
                yield return null;
                lab.GetComponentsInChildren<Button>().Single(b => b.name == "TabEdit").onClick.Invoke();
                yield return null;
                var inputs = lab.GetComponentsInChildren<InputField>();
                inputs[1].text = "테스트 대주주";
                lab.GetComponentsInChildren<Button>().Single(b => b.name == "SaveAugmentEdit").onClick.Invoke();
                yield return null;
                Assert.AreEqual("테스트 대주주", StockRules.Name("MAJOR_SHAREHOLDER"));
                lab.GetComponentsInChildren<Button>().Single(b => b.name == "TabEdit").onClick.Invoke();
                yield return null;
                lab.GetComponentsInChildren<Button>().Single(b => b.name == "ResetAugmentEdit").onClick.Invoke();
                yield return null;
                Assert.AreEqual("대주주", StockRules.Name("MAJOR_SHAREHOLDER"));

                lab.GetComponentsInChildren<Button>().Single(b => b.name == "TabDetail").onClick.Invoke();
                yield return null;
                lab.GetComponentsInChildren<Button>().Single(b => b.name == "StartAugmentPractice").onClick.Invoke();
                yield return null;
                var practice = ui.GetComponentInChildren<AugmentPracticeRound>();
                Assert.IsNotNull(practice, "practice round launches for selected augment");
                Assert.IsNotNull(practice.GetComponentInChildren<TabletView>(), "uses the real game view");
                var augmentRow = practice.GetComponentsInChildren<RectTransform>().Single(t => t.name == "Augment_MAJOR_SHAREHOLDER");
                Assert.IsNotNull(augmentRow.GetComponentsInChildren<Image>().FirstOrDefault(img => img.name == "GaugeFill"), "all augments display radial progress gauge");
                practice.GetComponentsInChildren<Button>().Single(b => b.name == "ClosePracticeRound").onClick.Invoke();
                yield return null;
                var returned = ui.GetComponentInChildren<AugmentLabPanel>();
                Assert.AreSame(lab, returned, "return to the same list and selected augment");
                Assert.IsFalse(ui.GetComponentsInChildren<Button>().Any(b => b.name == "OpenAugmentLab"), "practice exit does not return to connection screen");
                Assert.IsTrue(returned.GetComponentsInChildren<Button>().Any(b => b.name == "AugmentRow_SPACE_PIONEER"));
                returned.GetComponentsInChildren<Button>().Single(b => b.name == "CloseAugmentLab").onClick.Invoke();
                yield return null;
                Assert.IsNotNull(ui.GetComponentsInChildren<Button>().Single(b => b.name == "OpenAugmentLab"));
            }
            finally
            {
                StockRules.ClearOverrides("MAJOR_SHAREHOLDER");
                AugmentArtwork.ClearImageOverride("MAJOR_SHAREHOLDER");
                UnityEngine.Object.DestroyImmediate(ui.gameObject);
            }
        }
        [UnityTest]
        public IEnumerator AugmentCategoriesAndIndividualRerollsFollowServerState()
        {
            var client = new PlanningClient(); var controller = new GameClientController(client);
            var canvas = new GameObject("Augment choice UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvas.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);
            try
            {
                client.Receive(new ServerMessage { type = "WELCOME", session = new Session { playerId = "P1" } });
                var state = new PublicState { turn = 1, stockSystem = true, phase = StockRules.AugmentPhase, phaseEndsAtServerSeconds = 20 };
                var portfolio = new PortfolioState { augments = Array.Empty<string>(), candidates = new[] { "MAJOR_SHAREHOLDER", "LONG_TERM", "DOWNTURN_EXPLORER" }, candidateRerolled = new bool[3] };
                var view = new PlayerView { turn = 1, phase = StockRules.AugmentPhase, recipientPlayerId = "P1", portfolio = portfolio };
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                var root = UiKit.Rect(canvas.transform, "AugmentChoice"); UiKit.Stretch(root, 230, 80, 230, 40);
                var page = new StockSystemPage(root, controller); page.Build();
                yield return null; Canvas.ForceUpdateCanvases();
                Assert.AreEqual(3, root.GetComponentsInChildren<Button>().Count(b => b.name.StartsWith("RerollAugment_")));
                foreach (string category in new[] { "(위험)", "(장기)", "(분산)" })
                    Assert.IsTrue(root.GetComponentsInChildren<Text>().Any(t => t.text == category), "category is displayed above each card");
                root.GetComponentsInChildren<Button>().Single(b => b.name == "RerollAugment_MAJOR_SHAREHOLDER").onClick.Invoke();
                Assert.AreEqual(StockRules.Reroll, client.Sent.Last().type);
                Assert.AreEqual("MAJOR_SHAREHOLDER", client.Sent.Last().payload.augmentId);
                int sent = client.Sent.Count;
                controller.ChooseAugment("LONG_TERM"); controller.RerollAugment("LONG_TERM");
                Assert.AreEqual(sent, client.Sent.Count, "selection waits for the pending reroll result");
                var request = client.Sent.Last();
                portfolio.candidates[0] = LeverageRules.Id; portfolio.candidateRerolled[0] = true;
                client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                client.Receive(new ServerMessage { type = "COMMAND_RESULT", response = new CommandResult {
                    type = StockRules.Reroll + "_RESULT", requestId = request.requestId, turn = 1, success = true } });
                UiKit.Clear(root); page.Build();
                Assert.IsFalse(root.GetComponentsInChildren<Button>().Single(b => b.name == "RerollAugment_" + LeverageRules.Id).interactable);
                Assert.IsTrue(root.GetComponentsInChildren<Button>().Single(b => b.name == "RerollAugment_LONG_TERM").interactable);
                Assert.AreEqual(20, state.phaseEndsAtServerSeconds);
                yield return new WaitForSecondsRealtime(0.9f); Canvas.ForceUpdateCanvases();
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "augment-categories-and-individual-rerolls");
                root.GetComponentsInChildren<Button>().Single(b => b.name == "ChooseAugment_DOWNTURN_EXPLORER").onClick.Invoke();
                Assert.AreEqual(StockRules.Choose, client.Sent.Last().type);
                Assert.AreEqual("DOWNTURN_EXPLORER", client.Sent.Last().payload.augmentId);
            }
            finally { controller.Dispose(); UnityEngine.Object.DestroyImmediate(canvas); }
        }

        [UnityTest]
        public IEnumerator BotReadyDropdownsBuildWithInactiveTemplatesAndOpenOptions()
        {
            var client = new PlanningClient(); var controller = new GameClientController(client);
            var canvas = new GameObject("Bot ready UI", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var events = EventSystem.current == null ? new GameObject("Bot ready events", typeof(EventSystem)) : null;
            try
            {
                client.Receive(new ServerMessage { type = "WELCOME", session = new Session { playerId = "P1" } });
                controller.Store.SetPublicState(new PublicState { phase = Protocol.Lobby, stockSystem = true, windowInformation = true,
                    players = new[] {
                        new Player { playerId = "P1", displayName = "Host", connected = true },
                        new Player { playerId = "P2", displayName = "BOT 1", connected = true, ready = true, isBot = true,
                            botPersonality = "Adventurous", botDifficulty = "Normal" }
                    } });
                int profileChanges = 0;
                var lobby = new LobbyActions { SetBotProfile = (id, level, style) => { profileChanges++; return true; } };
                var page = new InvestmentPage(UiKit.Rect(canvas.transform, "Ready page"), controller, lobby);
                Assert.DoesNotThrow(() => page.Refresh(), "building the inactive option template must not throw");
                var dropdowns = canvas.GetComponentsInChildren<Dropdown>();
                Assert.AreEqual(2, dropdowns.Length);
                foreach (var dropdown in dropdowns)
                {
                    Canvas.ForceUpdateCanvases();
                    Assert.IsFalse(string.IsNullOrEmpty(dropdown.captionText.text));
                    Assert.GreaterOrEqual(dropdown.captionText.rectTransform.rect.height, dropdown.captionText.preferredHeight,
                        "the closed selector must have room to draw its Korean selection");
                    Assert.IsFalse(dropdown.template.gameObject.activeSelf);
                    Assert.IsNotNull(dropdown.itemText.GetComponentInParent<Toggle>(true));
                    Assert.IsTrue(dropdown.interactable);
                    dropdown.Show();
                    var list = dropdown.transform.Find("Dropdown List");
                    Assert.IsNotNull(list, "the selector opens its options");
                    Assert.AreEqual(3, list.GetComponentsInChildren<Toggle>().Length);
                    dropdown.Hide();
                    yield return new WaitForSecondsRealtime(.2f);
                }
                Assert.AreEqual(0, profileChanges, "building and opening do not change the bot profile");
                dropdowns.Single(d => d.name == "BotDifficulty_P2").value = 2;
                Assert.AreEqual(1, profileChanges);
            }
            finally
            {
                controller.Dispose(); UnityEngine.Object.DestroyImmediate(canvas);
                if (events != null) UnityEngine.Object.DestroyImmediate(events);
            }
        }

        [UnityTest]
        public IEnumerator DeveloperStockControlsAndPublicAugmentPopupUseServerState()
        {
            var client = new PlanningClient(); var controller = new GameClientController(client);
            var canvas = new GameObject("Developer stock UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvas.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);
            try
            {
                client.Receive(new ServerMessage { type = "WELCOME", session = new Session { playerId = "P1" } });
                var state = new PublicState { turn = 1, phase = Protocol.Investment, totalTurns = 6, stockSystem = true,
                    windowInformation = true, developerMode = true, developerCanGoBack = true, developerRevision = 2,
                    players = new[] { "P1", "P2", "P3", "P4" }.Select(id => new Player { playerId = id, displayName = id,
                        augments = id == "P2" ? new[] { "HIDDEN_LOSS_CONTROL" } : Array.Empty<string>() }).ToArray(),
                    shareMarket = UiRules.CompanyIds.Select(id => new CompanyShareState { companyId = id, owners = new ShareOwner[0] }).ToArray() };
                var view = new PlayerView { turn = 1, phase = Protocol.Investment, recipientPlayerId = "P1", assets = 10000,
                    companies = UiRules.CompanyIds.Select(id => new VisibleCompany { companyId = id, visibleWindows = new VisibleInformationWindow[0] }).ToArray(),
                    portfolio = new PortfolioState { processedDay = 7, holdings = UiRules.CompanyIds.Select(id => new PortfolioHolding { companyId = id }).ToArray(),
                        augments = new string[0], candidates = new string[0] } };
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state }); client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                TabletView.Create((RectTransform)canvas.transform, controller);
                yield return null; Canvas.ForceUpdateCanvases();
                ClickPlanning(canvas, "DeveloperNext");
                Assert.AreEqual("DEV_NEXT", client.Sent.Last().type); Assert.AreEqual(2, client.Sent.Last().developerRevision);
                ClickPlanning(canvas, "DeveloperTimer"); Assert.AreEqual("DEV_TIMER", client.Sent.Last().type);
                ClickPlanning(canvas, "DeveloperPrevious"); Assert.AreEqual("DEV_PREVIOUS", client.Sent.Last().type);
                ClickPlanning(canvas, "DeveloperReset"); Assert.AreEqual("DEV_RESET", client.Sent.Last().type);
                var icon = canvas.GetComponentsInChildren<HoverRelay>().Single(c => c.name == "RankSlot2");
                icon.OnPointerEnter(new PointerEventData(null));
                string popup = string.Join("\n", canvas.GetComponentsInChildren<Text>().Select(t => t.text));
                StringAssert.Contains("(분산)", popup);
                StringAssert.Contains("보유 증강 (1/1)", popup);
                StringAssert.Contains("HIDDEN 손실 제어", popup);
                StringAssert.Contains(StockRules.Description("HIDDEN_LOSS_CONTROL"), popup);
            }
            finally { controller.Dispose(); UnityEngine.Object.DestroyImmediate(canvas); }
        }

        [UnityTest]
        public IEnumerator LobbySettingsAreEditableByHostAndVisibleToGuests()
        {
            foreach (string player in new[] { "P1", "P2" }) {
                var client = new PlanningClient(); var controller = new GameClientController(client);
                var canvas = new GameObject("Lobby options " + player, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                canvas.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);
                try {
                    client.Receive(new ServerMessage { type = "WELCOME", session = new Session { playerId = player } });
                    var state = new PublicState { phase = Protocol.Lobby, stockSystem = true, windowInformation = true,
                        lobbySettings = new LobbySettings(), players = new[] { "P1", "P2", "P3", "P4" }.Select(id =>
                            new Player { playerId = id, displayName = "플레이어 " + id, connected = true, ready = true }).ToArray() };
                    client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                    TabletView.Create((RectTransform)canvas.transform, controller);
                    yield return null; Canvas.ForceUpdateCanvases();
                    var fields = canvas.GetComponentsInChildren<InputField>();
                    Assert.AreEqual(6, fields.Length);
                    Assert.IsTrue(fields.All(f => f.interactable == (player == "P1")));
                    Assert.AreEqual("15", fields.Single(f => f.name == "EarlyTurnCoins").text);
                    Assert.AreEqual("25", fields.Single(f => f.name == "LateTurnCoins").text);
                    Assert.AreEqual("5", fields.Single(f => f.name == "PublicRevealDays").text);
                    Assert.AreEqual("2", fields.Single(f => f.name == "DaySeconds").text);
                    Assert.AreEqual(3, fields.Single(f => f.name == "EarlyTurnCoins").characterLimit);
                    if (player == "P1") {
                        fields.Single(f => f.name == "EarlyTurnCoins").text = "7";
                        fields.Single(f => f.name == "LateTurnCoins").text = "11";
                        fields.Single(f => f.name == "PublicRevealDays").text = "8";
                        fields.Single(f => f.name == "DaySeconds").text = "5";
                        Assert.IsFalse(canvas.GetComponentsInChildren<Button>().Single(b => b.name == "StartGame").interactable, "unapplied settings cannot accidentally start the old rules");
                        Assert.AreEqual("0", fields.Single(f => f.name == "InformationStartDay").text);
                        Assert.AreEqual("25", fields.Single(f => f.name == "InformationEndDay").text);
                        Assert.AreEqual("7", canvas.GetComponentsInChildren<InputField>().Single(f => f.name == "EarlyTurnCoins").text, "mode change preserves numeric draft");
                        ClickPlanning(canvas, "ApplyLobbySettings");
                        var command = client.Sent.Single(c => c.type == CommandTypes.SetLobbySettings);
                        Assert.IsTrue(command.payload.lobbySettings.SameAs(new LobbySettings {
                            earlyTurnCoins = 7, lateTurnCoins = 11, publicRevealDays = 8, scatteredPublicDays = true, daySeconds = 5 }));
                        state.lobbySettings = command.payload.lobbySettings.Copy();
                        client.Receive(new ServerMessage { type = "COMMAND_RESULT", response = new CommandResult {
                            type = CommandTypes.SetLobbySettings + "_RESULT", requestId = command.requestId, success = true } });
                    }
                    else {
                        Assert.IsFalse(canvas.GetComponentsInChildren<Button>().Any(b => b.name == "ApplyLobbySettings"));
                        Assert.IsFalse(canvas.GetComponentsInChildren<InputField>().Single(f => f.name == "InformationStartDay").interactable);
                        Assert.IsFalse(canvas.GetComponentsInChildren<InputField>().Single(f => f.name == "InformationEndDay").interactable);
                        state.lobbySettings = new LobbySettings { earlyTurnCoins = 7, lateTurnCoins = 11, publicRevealDays = 8, scatteredPublicDays = true, daySeconds = 5 };
                    }
                    client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                    yield return null; Canvas.ForceUpdateCanvases();
                    Assert.AreEqual("8", canvas.GetComponentsInChildren<InputField>().Single(f => f.name == "PublicRevealDays").text);
                    Assert.AreEqual("5", canvas.GetComponentsInChildren<InputField>().Single(f => f.name == "DaySeconds").text);
                    CapturePlanningScreen(canvas.GetComponent<Canvas>(), "lobby-settings-" + player);
                }
                finally { controller.Dispose(); UnityEngine.Object.DestroyImmediate(canvas); }
            }
        }

        [UnityTest]
        public IEnumerator StockDraftAutoBuysColoredInventoryAndShowsLargeReservedCharts()
        {
            var client = new PlanningClient(); var controller = new GameClientController(client);
            var canvas = new GameObject("Stock System UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvas.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);
            try
            {
                client.Receive(new ServerMessage { type = "WELCOME", session = new Session { playerId = "P1" } });
                var state = new PublicState { turn = 2, totalTurns = 6, stockSystem = true, windowInformation = true, phase = Protocol.Selection,
                    currentPlayerId = "P1", selectionDeadlineAtServerSeconds = 7, phaseEndsAtServerSeconds = 56,
                    draftOrder = new[] { "P1", "P2", "P3", "P4", "P1", "P2", "P3", "P4" },
                    players = new[] { "P1", "P2", "P3", "P4" }.Select(id => new Player { playerId = id, displayName = id, connected = true }).ToArray(),
                    shareMarket = UiRules.CompanyIds.Select(id => new CompanyShareState { companyId = id, totalShares = id == "BANK" ? 120 : 20, owners = new[] { 10, 4, 3, 2 }.Select((q, n) => new ShareOwner { playerId = "P" + (n + 1), shares = id == "AI" ? q : id == "BANK" ? 30 - q : 0 }).ToArray() }).ToArray() };
                var portfolio = new PortfolioState { usedSlots = 10, augmentChosen = true, augments = new string[0], candidates = new string[0], insights = new StockInsight[0],
                    holdings = UiRules.CompanyIds.Select(id => new PortfolioHolding { companyId = id, shares = id == "AI" ? 10 : 0 }).ToArray() };
                var view = new PlayerView { turn = 2, phase = Protocol.Selection, entryAtOpen = true, recipientPlayerId = "P1", assets = 10000, portfolio = portfolio, reservedInvestments = new[] { new Investment { companyId = "AI", intervals = new[] { new Interval { entryDay = 3, exitDay = 5 } } } },
                    companies = UiRules.CompanyIds.Select(id => new VisibleCompany { companyId = id }).ToArray() };
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state }); client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                var tablet = TabletView.Create((RectTransform)canvas.transform, controller);
                yield return new WaitForSecondsRealtime(.4f); Canvas.ForceUpdateCanvases();
                var ai = canvas.GetComponentsInChildren<RectTransform>().Single(r => r.name == "ShareCard_AI");
                Assert.AreEqual(6, canvas.GetComponentsInChildren<BarChartGraphic>().Count(c => c.name.StartsWith("TradeChart_")));
                StringAssert.Contains("P1", ai.GetComponentsInChildren<Text>().Single(t => t.name == "ShareOwners_AI").text);
                Assert.IsFalse(canvas.GetComponentsInChildren<Text>().Any(t => t.name.StartsWith("ShareTarget_")), "ratio text below the quantity control is removed");
                Assert.IsFalse(canvas.GetComponentsInChildren<RectTransform>().Any(r => r.name.StartsWith("PortfolioSlot_")), "the bottom gold slot row is removed");
                Assert.IsFalse(canvas.GetComponentsInChildren<Button>().Any(b => b.name == "ApplyShareDraft"), "quantity changes do not require an apply button");
                var chart = ai.GetComponentInChildren<BarChartGraphic>();
                Assert.Greater(chart.rectTransform.rect.width, ai.rect.width * .85f, "the card chart uses the full width");
                Assert.Contains(new Vector2Int(3, 5), Field<List<Vector2Int>>(chart, "_bands"), "saved reservation appears on the purchase chart");
                ClickPlanning(canvas, "ExpandShare_AI");
                yield return new WaitForSecondsRealtime(.4f); Canvas.ForceUpdateCanvases();
                var zoom = canvas.GetComponentsInChildren<BarChartGraphic>().Single(c => c.name == "ZoomChart_AI");
                Assert.Greater(zoom.rectTransform.rect.width, chart.rectTransform.rect.width * 2);
                Assert.Contains(new Vector2Int(3, 5), Field<List<Vector2Int>>(zoom, "_bands"));
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "stock-auto-buy-zoom");
                ClickPlanning(canvas, "ShrinkChart"); tablet.ShowPage(0);
                yield return new WaitForSecondsRealtime(.4f);
                var slider = ai.GetComponentInChildren<Slider>();
                var pointer = new PointerEventData(null) { button = PointerEventData.InputButton.Left };
                slider.GetComponent<EventTrigger>().OnPointerDown(pointer); slider.value = 5;
                Assert.AreEqual(0, client.Sent.Count, "dragging can preview an exact quantity before release");
                Assert.AreEqual(5, ai.GetComponentsInChildren<Image>().Count(i => i.name.StartsWith("ShareUnit_") && i.color == Palette.Player("P1")));
                slider.GetComponent<EventTrigger>().OnPointerUp(pointer);
                Assert.AreEqual(StockRules.Trade, client.Sent.Single().type); Assert.AreEqual(5, client.Sent[0].payload.shareOrders.Single().targetShares);
                Action<string, int, int> acknowledge = (company, quantity, budget) => {
                    state.shareMarket.Single(c => c.companyId == company).owners.Single(o => o.playerId == "P1").shares = quantity;
                    portfolio.holdings.Single(h => h.companyId == company).shares = quantity;
                    portfolio.usedSlots = portfolio.holdings.Sum(h => h.shares); portfolio.draftSharesRemaining = budget;
                    state.shareMarket.Single(c => c.companyId == "BANK").owners.Single(o => o.playerId == "P1").shares = 30 - portfolio.usedSlots;
                    client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state }); client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                    var last = client.Sent.Last(c => c.type == StockRules.Trade);
                    client.Receive(new ServerMessage { type = "COMMAND_RESULT", response = new CommandResult { type = StockRules.Trade + "_RESULT", requestId = last.requestId, turn = 2, success = true } });
                };
                acknowledge("AI", 5, 15);
                Assert.AreSame(slider, ai.GetComponentInChildren<Slider>(), "network replies do not destroy an active quantity control");
                canvas.GetComponentsInChildren<Slider>().Single(s => s.name == "ShareSlider_FOOD").value = 10;
                acknowledge("FOOD", 10, 5);
                canvas.GetComponentsInChildren<Slider>().Single(s => s.name == "ShareSlider_SPACE").value = 10;
                Assert.AreEqual(5, client.Sent.Last().payload.shareOrders.Single().targetShares, "auto-buy clamps to the remaining five-share allowance");
                acknowledge("SPACE", 5, 0);
                Assert.IsFalse(canvas.GetComponentsInChildren<Slider>().Single(s => s.name == "ShareSlider_BIO").interactable, "spent budget prevents further purchases");
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "stock-auto-buy-inventory");
                state.selectionIndex = 4; state.selectionDeadlineAtServerSeconds = 35; portfolio.draftSharesRemaining = 15;
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state }); client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                Assert.IsTrue(canvas.GetComponentsInChildren<RectTransform>().Any(r => r.name == "StockDraftSlot_4"));
                Assert.IsTrue(canvas.GetComponentsInChildren<Slider>().Single(s => s.name == "ShareSlider_BIO").interactable);
                Assert.GreaterOrEqual(canvas.GetComponentsInChildren<Text>().Single(t => t.name == "StockDraftPlayer_4").fontSize, 20);
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "stock-system-second-round");
                state.phase = StockRules.AugmentPhase; state.turn = 4; state.phaseEndsAtServerSeconds = 20;
                view.turn = 4; view.phase = StockRules.AugmentPhase; portfolio.augmentChosen = false;
                portfolio.candidates = new[] { "CONCENTRATION", "DIVERSIFY", "DOWNTURN_EXPLORER" };
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state }); client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                yield return null; Canvas.ForceUpdateCanvases();
                Assert.AreEqual(3, canvas.GetComponentsInChildren<Button>().Count(b => b.name.StartsWith("ChooseAugment_")));
                Assert.IsFalse(canvas.GetComponentsInChildren<Button>().Any(b => b.name.StartsWith("FocusCompany_")));
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "stock-system-augment-choice");
                ClickPlanning(canvas, "ChooseAugment_CONCENTRATION");
                Assert.AreEqual(StockRules.Choose, client.Sent.Last().type); Assert.AreEqual("CONCENTRATION", client.Sent.Last().payload.augmentId);
            }
            finally { controller.Dispose(); UnityEngine.Object.DestroyImmediate(canvas); }
        }

        [UnityTest]
        public IEnumerator NewTurnRefreshesTimerAndControlsWhenPrivateViewAndChangeNotificationAreDelayed()
        {
            var client = new PlanningClient(); var controller = new GameClientController(client);
            var canvas = new GameObject("Delayed turn UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvas.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);
            try
            {
                client.Receive(new ServerMessage { type = "WELCOME", session = new Session { playerId = "P1" } });
                var state = new PublicState { turn = 1, totalTurns = 6, phase = Protocol.Result, stockSystem = true, windowInformation = true,
                    serverElapsedSeconds = 100, phaseEndsAtServerSeconds = 105, players = new[] { "P1", "P2", "P3", "P4" }.Select(id => new Player { playerId = id, displayName = id }).ToArray(),
                    draftOrder = new[] { "P1", "P2", "P3", "P4", "P1", "P2", "P3", "P4" },
                    shareMarket = UiRules.CompanyIds.Select(id => new CompanyShareState { companyId = id, totalShares = id == "BANK" ? 120 : 20,
                        owners = new[] { new ShareOwner { playerId = "P1", shares = id == "BANK" ? 30 : 0 } } }).ToArray() };
                var view = new PlayerView { turn = 1, phase = Protocol.Result, recipientPlayerId = "P1", entryAtOpen = true,
                    companies = UiRules.CompanyIds.Select(id => new VisibleCompany { companyId = id }).ToArray(),
                    ownInvestments = new[] { new Investment { companyId = "AI", intervals = new[] { new Interval { entryDay = 3, exitDay = 5 } } } },
                    portfolio = new PortfolioState { augments = Array.Empty<string>(), candidates = Array.Empty<string>(), holdings = UiRules.CompanyIds.Select(id => new PortfolioHolding { companyId = id }).ToArray() } };
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state }); client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                var tablet = TabletView.Create((RectTransform)canvas.transform, controller);
                // Simulate a missed notification; the frame loop must recover independently.
                controller.Store.Changed -= tablet.Refresh;
                state.turn = 2; state.phase = Protocol.Info; state.serverElapsedSeconds = 105; state.phaseEndsAtServerSeconds = 165;
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                Assert.IsNull(controller.Store.View, "previous-turn holdings and locked buttons must disappear immediately");
                Assert.IsFalse(controller.HasCurrentPlayerView); Assert.IsFalse(controller.CanPlanTrade("AI"));
                yield return new WaitForSecondsRealtime(.65f);
                StringAssert.Contains("2/6", Field<Text>(tablet, "_turnLabel").text);
                Assert.Greater(Field<PhaseClock>(tablet, "_clock").RemainingSeconds(controller.Store.Public, Time.realtimeSinceStartup), 50);
                Assert.AreEqual(1, client.Sent.Count(c => c.type == "GET_PLAYER_VIEW"), "missing private snapshot triggers one resynchronization request");
                view.turn = 2; view.phase = Protocol.Info; view.coins = 15; view.ownInvestments = Array.Empty<Investment>();
                client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                yield return null;
                Assert.IsTrue(controller.CanPlanTrade("AI")); Assert.IsFalse(controller.Store.OrderLocked);
                int before = Field<PhaseClock>(tablet, "_clock").RemainingSeconds(controller.Store.Public, Time.realtimeSinceStartup);
                yield return new WaitForSecondsRealtime(1.1f);
                Assert.Less(Field<PhaseClock>(tablet, "_clock").RemainingSeconds(controller.Store.Public, Time.realtimeSinceStartup), before);
                Assert.AreEqual(CommandStatus.Sent, controller.SelectInformationWindow("BIO", 10, 12));
                Assert.AreEqual("", controller.Store.TradePlans.TryAddInterval("AI", 3, 5));
                state.phase = Protocol.Selection; state.currentPlayerId = "P1"; state.serverElapsedSeconds = 165;
                state.phaseEndsAtServerSeconds = 221; state.selectionDeadlineAtServerSeconds = 172;
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                yield return null;
                Assert.AreEqual(7, Field<PhaseClock>(tablet, "_clock").RemainingSeconds(controller.Store.Public, Time.realtimeSinceStartup));
                var slider = canvas.GetComponentsInChildren<Slider>().Single(s => s.name == "ShareSlider_AI");
                Assert.IsTrue(slider.interactable); slider.value = 5;
                Assert.IsTrue(client.Sent.Any(c => c.type == StockRules.Trade && c.payload.shareOrders[0].targetShares == 5));
                state.phase = Protocol.Investment; state.currentPlayerId = ""; state.serverElapsedSeconds = 221; state.phaseEndsAtServerSeconds = 281;
                view.phase = Protocol.Investment; view.portfolio.usedSlots = 5; view.portfolio.holdings.Single(h => h.companyId == "AI").shares = 5;
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state }); client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                yield return null;
                Assert.AreEqual(60, Field<PhaseClock>(tablet, "_clock").RemainingSeconds(controller.Store.Public, Time.realtimeSinceStartup));
                ClickPlanning(canvas, "LiveOrder_AI_0");
                Assert.AreEqual(10, client.Sent.Last(c => c.type == StockRules.Position).payload.shareOrders.Single().targetShares);
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "next-turn-timer-recovered");
            }
            finally { controller.Dispose(); UnityEngine.Object.DestroyImmediate(canvas); }
        }

        private sealed class UiClock : IServerClock { public double Seconds { get; set; } }

        [UnityTest]
        public IEnumerator SixStockTurnsKeepTimersPurchasesAndLiveOrdersWorking()
        {
            var market = MarketService.CreateStockSystem(7741);
            var clock = new UiClock();
            using (var host = new LocalRoomHost(market, new SharedInformationService(market), TimerMode.Realtime, settings: GameSettings.StockGame, clock: clock))
            {
                var controllers = new List<GameClientController>();
                var canvas = new GameObject("Multi turn timer UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                canvas.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);
                try
                {
                    for (int i = 1; i <= 4; i++) controllers.Add(new GameClientController(host.Join("Timer " + i)));
                    host.Pump(); foreach (var c in controllers) c.SetReady(true); host.Pump();
                    controllers[0].StartGame(); host.Pump();
                    var tablet = TabletView.Create((RectTransform)canvas.transform, controllers[0]);
                    var displayClock = Field<PhaseClock>(tablet, "_clock");
                    Func<int> remaining = () => displayClock.RemainingSeconds(controllers[0].Store.Public, Time.realtimeSinceStartup);
                    for (int turn = 1; turn <= 6; turn++)
                    {
                        if (host.Room.Snapshot().phase == StockRules.AugmentPhase)
                        {
                            foreach (var c in controllers) c.ChooseAugment(c.Store.View.portfolio.candidates.First(a => a != "CONCENTRATION"));
                            host.Pump();
                        }
                        Assert.AreEqual(Protocol.Info, host.Room.Snapshot().phase, "turn " + turn + " info");
                        Assert.IsTrue(controllers.All(c => c.Store.View.portfolio.usedSlots == 0 && c.Store.View.portfolio.CashSlots == 30), "turn " + turn + " resets every player's holdings to BANK");
                        Assert.IsTrue(host.Room.Snapshot().shareMarket.Where(c => c.companyId != "BANK").All(c => c.owners.All(o => o.shares == 0 && o.reserved == 0)), "turn " + turn + " restores all company supply");
                        Assert.Greater(remaining(), 0, "turn " + turn + " public selection timer");
                        while (host.Room.Snapshot().publicSelectionActive)
                        {
                            var state = host.Room.Snapshot();
                            var selector = controllers.Single(c => c.LocalPlayerId == state.publicSelectionPlayerId);
                            selector.SelectInformationWindow(new[] { "AI", "BANK", "FOOD", "AUTO" }[state.publicSelectionIndex], 1);
                            host.Pump();
                        }
                        Assert.IsFalse(controllers[0].Store.OrderLocked, "turn " + turn + " previous order lock resets");
                        int before = remaining();
                        yield return new WaitForSecondsRealtime(1.1f);
                        Assert.Less(remaining(), before, "turn " + turn + " timer must actually count down");
                        controllers[0].SelectInformationWindow("BIO", 10, 12); host.Pump();
                        Assert.IsNull(controllers[0].Store.LastError, "turn " + turn + " information purchase");
                        Assert.IsTrue(controllers[0].CanPlanTrade("AI"));
                        Assert.AreEqual("", controllers[0].Store.TradePlans.TryAddInterval("AI", 3, 5)); host.Pump();
                        foreach (var c in controllers) c.FinishPhase(); host.Pump();
                        Assert.AreEqual(Protocol.Investment, host.Room.Snapshot().phase);
                        Assert.Greater(remaining(), 0, "turn " + turn + " interval timer");
                        controllers[0].SetStockPosition("AI", 10); host.Pump();
                        clock.Seconds += 2; host.Pump();
                        Assert.AreEqual(1, controllers[0].Store.View.portfolio.processedDay);
                        controllers[0].SetStockPosition("AI", 0); host.Pump();
                        clock.Seconds += 58; host.Pump();
                        Assert.AreEqual(30, controllers[0].Store.View.portfolio.processedDay);
                        Assert.AreEqual(Protocol.Investment, host.Room.Snapshot().phase, "day 30 pauses before market reveal");
                        clock.Seconds += StockRules.FinalDayPauseSeconds; host.Pump();
                        Assert.AreEqual(Protocol.Reveal, host.Room.Snapshot().phase);
                        Assert.AreEqual(0, market.GetPortfolio("P1").usedSlots);
                        foreach (var c in controllers) c.FinishPhase(); host.Pump();
                        yield return null;
                        foreach (var c in controllers) c.FinishPhase(); host.Pump();
                        yield return null;
                    }
                    Assert.AreEqual(Protocol.Ended, host.Room.Snapshot().phase);
                }
                finally { foreach (var c in controllers) c.Dispose(); UnityEngine.Object.DestroyImmediate(canvas); }
            }
        }

        [UnityTest]
        public IEnumerator StockRandomInformationPurchaseNeedsOnlyACompany()
        {
            var client = new PlanningClient(); var controller = new GameClientController(client);
            var events = new GameObject("Stock reservation events", typeof(EventSystem));
            var canvas = new GameObject("Stock Planning UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvas.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);
            try
            {
                client.Receive(new ServerMessage { type = "WELCOME", session = new Session { playerId = "P1" } });
                var state = new PublicState { turn = 1, totalTurns = 6, phase = Protocol.Info, stockSystem = true, windowInformation = true, phaseEndsAtServerSeconds = 30,
                    draftOrder = new[] { "P1", "P2", "P3", "P4", "P1", "P2", "P3", "P4" },
                    players = new[] { "P1", "P2", "P3", "P4" }.Select(id => new Player { playerId = id, displayName = id }).ToArray(),
                    shareMarket = UiRules.CompanyIds.Select(id => new CompanyShareState { companyId = id, totalShares = id == "BANK" ? 120 : 20,
                        owners = new[] { new ShareOwner { playerId = "P1", shares = id == "BANK" ? 30 : 0 } } }).ToArray() };
                var view = new PlayerView { turn = 1, phase = Protocol.Info, entryAtOpen = true, recipientPlayerId = "P1", coins = 15, assets = 10000,
                    companies = UiRules.CompanyIds.Select(id => new VisibleCompany { companyId = id }).ToArray(),
                    portfolio = new PortfolioState { augments = new string[0], candidates = new string[0], holdings = UiRules.CompanyIds.Select(id => new PortfolioHolding { companyId = id }).ToArray() } };
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state }); client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                var tablet = TabletView.Create((RectTransform)canvas.transform, controller); tablet.ShowPage(1);
                yield return new WaitForSecondsRealtime(.4f); ClickPlanning(canvas, "Expand_AI"); Canvas.ForceUpdateCanvases();
                ClickPlanning(canvas, "ConfirmInformationWindow");
                var reveal = client.Sent.Single(c => c.type == CommandTypes.BuyInformationWindow);
                Assert.AreEqual("AI", reveal.payload.companyId);
                Assert.AreEqual(0, reveal.payload.startDay);
                Assert.AreEqual(1, reveal.payload.informationDays);
            }
            finally { controller.Dispose(); UnityEngine.Object.DestroyImmediate(canvas); UnityEngine.Object.DestroyImmediate(events); }
        }

        [UnityTest]
        public IEnumerator LiveOrdersSupportPartialAndFullEntryAndExit()
        {
            var client = new PlanningClient(); var controller = new GameClientController(client);
            var events = new GameObject("Stock interval events", typeof(EventSystem));
            var canvas = new GameObject("Stock Interval UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvas.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);
            try
            {
                client.Receive(new ServerMessage { type = "WELCOME", session = new Session { playerId = "P1" } });
                var state = new PublicState { turn = 1, totalTurns = 6, phase = Protocol.Investment, stockSystem = true, windowInformation = true,
                    phaseEndsAtServerSeconds = 23, selectionIndex = 8, draftOrder = new[] { "P1", "P2", "P3", "P4", "P1", "P2", "P3", "P4" },
                    players = new[] { "P1", "P2", "P3", "P4" }.Select(id => new Player { playerId = id, displayName = id }).ToArray(),
                    shareMarket = UiRules.CompanyIds.Select(id => new CompanyShareState { companyId = id, totalShares = id == "BANK" ? 120 : 20,
                        owners = new[] { new ShareOwner { playerId = "P1", shares = id == "AI" ? 10 : id == "BANK" ? 20 : 0 },
                            new ShareOwner { playerId = "P2", shares = id == "AI" ? 4 : 0 } } }).ToArray() };
                var view = new PlayerView { turn = 1, phase = Protocol.Investment, entryAtOpen = true, recipientPlayerId = "P1", assets = 10000,
                    companies = UiRules.CompanyIds.Select(id => new VisibleCompany { companyId = id }).ToArray(),
                    portfolio = new PortfolioState { usedSlots = 10, augments = new string[0], candidates = new string[0],
                        holdings = UiRules.CompanyIds.Select(id => new PortfolioHolding { companyId = id, shares = id == "AI" ? 10 : 0 }).ToArray() } };
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state }); client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                var tablet = TabletView.Create((RectTransform)canvas.transform, controller);
                yield return null; Canvas.ForceUpdateCanvases();
                var inventory = canvas.GetComponentsInChildren<RectTransform>().Single(r => r.name == "ShareInventory_AI");
                Assert.IsTrue(canvas.GetComponentsInChildren<BarChartGraphic>().Where(c => c.name.StartsWith("TradeChart_") || c.name.StartsWith("Chart_"))
                    .All(c => !c.CurrentDay.HasValue), "no day is highlighted before day one reveals");
                var units = inventory.GetComponentsInChildren<Image>().Where(i => i.name.StartsWith("ShareUnit_")).ToArray();
                Assert.AreEqual(StockRules.Supply, units.Length);
                Assert.AreEqual(10, units.Count(i => i.color == Palette.Player("P1")));
                Assert.AreEqual(4, units.Count(i => i.color == Palette.Player("P2")));
                Assert.IsNull(inventory.GetComponentInChildren<Slider>(), "live inventory is a display; order buttons control trading");
                Assert.IsTrue(canvas.GetComponentsInChildren<Text>().Any(t => t.name == "ShareOwners_AI"), "remaining supply and player positions stay visible");
                Assert.AreNotEqual(BarChartGraphic.BandColor, BarChartGraphic.CurrentDayColor, "current day highlight uses a distinct color from reserved bands");
                Assert.AreNotEqual(BarChartGraphic.BandEdgeColor, BarChartGraphic.CurrentDayEdgeColor, "current day outline uses a distinct color from reserved bands");
                var chart = canvas.GetComponentsInChildren<RectTransform>().Single(r => r.name == "TradeChart_AI");
                var controls = canvas.GetComponentsInChildren<RectTransform>().Single(r => r.name == "LiveOrders_AI");
                Assert.AreEqual(6, controls.GetComponentsInChildren<Button>().Length, "four trade buttons and two quantity buttons remain");
                Assert.IsTrue(controls.GetComponentsInChildren<Button>().Any(b => b.name == "LiveOrder_AI_5"), "quantity can be increased");
                Assert.IsTrue(controls.GetComponentsInChildren<Text>().Any(t => t.text.Contains("주문")), "order quantity stays visible");
                Assert.GreaterOrEqual(chart.offsetMin.y, inventory.offsetMax.y, "the chart leaves room for inventory");
                Assert.Greater(inventory.offsetMin.y - 17, controls.offsetMax.y, "inventory marks clear the order buttons");
                Assert.IsTrue(canvas.GetComponentsInChildren<Button>().Single(b => b.name == "LiveOrder_FOOD_0").interactable);
                int[] actions = { 1, 0, 2, 3 }, targets = { 1, 10, 9, 0 };
                for (int i = 0; i < actions.Length; i++) {
                    ClickPlanning(canvas, "LiveOrder_AI_" + actions[i]);
                    var order = client.Sent.Last(c => c.type == StockRules.Position);
                    Assert.AreEqual(targets[i], order.payload.shareOrders.Single().targetShares);
                    view.portfolio.holdings.Single(h => h.companyId == "AI").activeShares = targets[i];
                    state.shareMarket.Single(c => c.companyId == "AI").owners.Single(o => o.playerId == "P1").shares = targets[i];
                    client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                    client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                    client.Receive(new ServerMessage { type = "COMMAND_RESULT", response = new CommandResult {
                        type = StockRules.Position + "_RESULT", requestId = order.requestId, turn = 1, success = true } });
                    yield return null;
                    Assert.AreSame(inventory, canvas.GetComponentsInChildren<RectTransform>().Single(r => r.name == "ShareInventory_AI"));
                    Assert.AreEqual(targets[i], units.Count(u => u.color == Palette.Player("P1")), "entry fills cells and exit clears them");
                    Assert.AreEqual(4, units.Count(u => u.color == Palette.Player("P2")));
                    Assert.AreEqual(StockRules.Supply - targets[i] - 4, units.Count(u => u.color != Palette.Player("P1") && u.color != Palette.Player("P2")));
                }
                Assert.AreEqual(1f, StockSystemPage.LiveTradeFadeSeconds, "trade card border flash fades out over one second");
                var aiOutline = canvas.GetComponentsInChildren<RectTransform>().Single(r => r.name == "ShareCard_AI").GetComponent<Outline>();
                Assert.IsTrue(aiOutline.enabled, "trade flash border activates immediately after a live order");
                var liveChart = canvas.GetComponentsInChildren<BarChartGraphic>().Single(c => c.name == "TradeChart_AI");
                liveChart.SetInformationRange(new Vector2Int(4, 9));
                tablet.ShowBanner("지난 일차의 대기 알림");
                view.portfolio.processedDay = 14;
                foreach (var company in view.companies)
                    company.visibleWindows = new[] { new VisibleInformationWindow { startDay = 1, source = "PUBLIC",
                        dailyChangesBps = Enumerable.Range(1, 14).Select(d => (int)(System.Math.Sin(d * .7) * 500 + d * 75)).ToArray() } };
                client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                Assert.AreEqual(14, liveChart.CurrentDay);
                Assert.AreEqual(14, Field<int?>(liveChart, "_trendThroughDay"));
                Assert.AreEqual(new Vector2Int(4, 9), Field<Vector2Int?>(liveChart, "_informationRange"), "current day does not replace the user's selected range");
                Assert.IsFalse(canvas.GetComponentsInChildren<Text>().Any(t => t.name == "CurrentDayLabel"), "day labels must not cover charts");
                Assert.IsTrue(Field<Queue<string>>(tablet, "_bannerQueue").Any(m => m.Contains("지난 일차")), "day changes preserve pending notices");
                Assert.IsFalse(Field<Text>(tablet, "_bannerText").text.Contains("14일차"), "day changes do not create banner spam");
                yield return null;
                Assert.IsFalse(Field<Text>(tablet, "_bannerText").text.Contains("14일차"));
                tablet.ShowBanner("같은 일차의 안내");
                client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                Assert.IsTrue(Field<Queue<string>>(tablet, "_bannerQueue").Contains("같은 일차의 안내"), "same-day refreshes preserve pending notices");
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "stock-live-current-day");
                ClickPlanning(canvas, "ExpandShare_AI");
                yield return null; Canvas.ForceUpdateCanvases();
                var zoom = canvas.GetComponentsInChildren<BarChartGraphic>().Single(c => c.name == "ZoomChart_AI");
                Assert.AreEqual(14, zoom.CurrentDay, "zoom and trading charts share the current day");
                Assert.AreEqual(14, Field<int?>(zoom, "_trendThroughDay"), "zoom shares the last publicly closed day");
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "stock-live-current-day-zoom");
                view.portfolio.processedDay = 29;
                client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                Assert.AreEqual(29, zoom.CurrentDay);
                Assert.AreEqual(29, liveChart.CurrentDay);
                Assert.AreEqual(29, Field<int?>(liveChart, "_trendThroughDay"));
                view.portfolio.processedDay = 30;
                client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                Assert.AreEqual(30, zoom.CurrentDay, "day 30 pause keeps day 30 highlighted");
                Assert.AreEqual(30, liveChart.CurrentDay);
                Assert.IsTrue(controls.GetComponentsInChildren<Button>().All(b => !b.interactable), "orders lock during day 30 pause");
                state.paused = true; client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                Assert.AreEqual(30, zoom.CurrentDay, "pause retains the active day");
                state.paused = false; state.phase = Protocol.Reveal; view.phase = Protocol.Reveal;
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                Assert.IsTrue(canvas.GetComponentsInChildren<BarChartGraphic>().All(c => !c.CurrentDay.HasValue), "current day clears outside live trading");
            }
            finally { controller.Dispose(); UnityEngine.Object.DestroyImmediate(canvas); UnityEngine.Object.DestroyImmediate(events); }
        }

        [UnityTest]
        public IEnumerator MarketRevealShowsEveryPlayersColoredRangesAndScrollableReturns()
        {
            var client = new PlanningClient(); var controller = new GameClientController(client);
            var canvas = new GameObject("Public trade UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvas.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);
            try
            {
                client.Receive(new ServerMessage { type = "WELCOME", session = new Session { playerId = "P1" } });
                var state = new PublicState { turn = 1, phase = Protocol.Reveal, windowInformation = true, phaseEndsAtServerSeconds = 10,
                    players = new[] { "P1", "P2", "P3", "P4" }.Select(id => new Player { playerId = id, displayName = id, connected = true }).ToArray(), companySeats = new CompanySeat[0] };
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = new PlayerView { turn = 1, phase = Protocol.Reveal, entryAtOpen = true,
                    recipientPlayerId = "P1", assets = 10000, selectedCompanies = new[] { "AI", "BANK" },
                    ownInvestments = new[] { new Investment { companyId = "AI", weightBps = 5000, intervals = new[] { new Interval { entryDay = 1, exitDay = 3 } } } },
                    companies = UiRules.CompanyIds.Select(id => new VisibleCompany { companyId = id }).ToArray() } });
                var tablet = TabletView.Create((RectTransform)canvas.transform, controller); tablet.ShowPage(1);
                var positions = new[] {
                    new RevealedInvestment { playerId = "P1", returnBps = 1800, intervals = new[] {
                        new RevealedTrade { entryDay = 1, exitDay = 3, returnBps = 300 },
                        new RevealedTrade { entryDay = 9, exitDay = 9, returnBps = 100 },
                        new RevealedTrade { entryDay = 17, exitDay = 30, returnBps = 1400 } } },
                    new RevealedInvestment { playerId = "P2", returnBps = 1000, intervals = new[] {
                        new RevealedTrade { entryDay = 2, exitDay = 8, returnBps = 700 },
                        new RevealedTrade { entryDay = 20, exitDay = 22, returnBps = 300 } } }
                };
                client.Receive(new ServerMessage { type = "MARKET_REVEAL", revealedMarket = UiRules.CompanyIds.Select(id => new RevealedCompany {
                    companyId = id, dailyChangesBps = Enumerable.Range(0, 31).Select(d => d * 100).ToArray(),
                    investments = id == "AI" ? positions : new RevealedInvestment[0] }).ToArray() });
                yield return new WaitForSecondsRealtime(.4f); Canvas.ForceUpdateCanvases();
                var badge = canvas.GetComponentsInChildren<Text>().Single(t => t.name == "PlanBadge_AI").text;
                Assert.AreEqual("", badge, "market reveal cards show prices only, no per-player returns");
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "trading-reveal-all-companies");
                ClickPlanning(canvas, "Expand_AI"); Canvas.ForceUpdateCanvases();
                var chart = canvas.GetComponentsInChildren<BarChartGraphic>().Single(c => c.name == "ZoomChart_AI");
                Assert.AreEqual(0, Field<RevealedInvestment[]>(chart, "_revealedInvestments").Length, "market reveal chart has no entry/exit overlays");
                Assert.IsFalse(chart.GetComponentsInChildren<Text>().Any(t => t.name.StartsWith("RevealedPlayer_")), "market reveal chart has no return labels");
                var rows = canvas.GetComponentsInChildren<RectTransform>().Single(r => r.name == "PlannedIntervals");
                var labels = rows.GetComponentsInChildren<Text>();
                Assert.AreEqual(7, labels.Length, "both player totals and all five trades are accessible");
                Assert.IsTrue(labels.Any(t => t.text.Contains("9일 시가 → 9일 종가") && t.text.Contains("+1%")));
                Assert.IsTrue(labels.Any(t => t.text.Contains("P1") && t.text.Contains("+18%")));
                Assert.Greater(rows.sizeDelta.y, ((RectTransform)rows.parent).rect.height, "returns scroll instead of being clipped away");
                Assert.IsFalse(canvas.GetComponentsInChildren<Button>().Where(b => b.name == "ReserveRange").Any(b => b.interactable));
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "trading-reveal-colored-intervals");
            }
            finally { controller.Dispose(); UnityEngine.Object.DestroyImmediate(canvas); }
        }

        [UnityTest]
        public IEnumerator MouseRanges_BuyPerDay_ReserveMoveResize_DeleteWithKeyboard_AndOpenPrice()
        {
            var client = new PlanningClient(); var controller = new GameClientController(client);
            var events = new GameObject("Range test events", typeof(EventSystem));
            var previousInputMode = InputSystem.settings.updateMode;
            var previousBackground = InputSystem.settings.backgroundBehavior;
            var previousEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            InputSystem.EnableDevice(keyboard);
            var canvas = new GameObject("Mouse Range UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvas.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);
            try
            {
                client.Receive(new ServerMessage { type = "WELCOME", session = new Session { playerId = "P1" } });
                var state = new PublicState { turn = 1, phase = Protocol.Info, windowInformation = true, phaseEndsAtServerSeconds = 90,
                    players = new[] { new Player { playerId = "P1", displayName = "Range", connected = true } }, companySeats = new CompanySeat[0] };
                var view = new PlayerView { turn = 1, phase = Protocol.Info, entryAtOpen = true, recipientPlayerId = "P1", coins = 15, assets = 10000,
                    selectedCompanies = new string[0], ownInvestments = new Investment[0],
                    companies = UiRules.CompanyIds.Select(id => new VisibleCompany { companyId = id, visibleWindows = new VisibleInformationWindow[0] }).ToArray() };
                view.companies[0].visibleWindows = new[] { new VisibleInformationWindow { recordId = "public", source = "PUBLIC", startDay = 1,
                    dailyChangesBps = new[] { 100, 200, 300, 400, 500 }, dailyOpenBps = new[] { 0, 100, 200, 300, 400 } } };
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state }); client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                var tablet = TabletView.Create((RectTransform)canvas.transform, controller); tablet.ShowPage(1);
                yield return null; ClickPlanning(canvas, "Expand_AI"); Canvas.ForceUpdateCanvases();
                var pointer = canvas.GetComponentsInChildren<ChartPointerLayer>().Single(p => p.name == "ZoomChart_AI");
                Assert.AreEqual(0, canvas.GetComponentsInChildren<Slider>().Length, "no range sliders");
                DragChart(pointer, 3, 9);
                Assert.AreEqual(0, client.Sent.Count); Assert.AreEqual(0, controller.Store.TradePlans.Get("AI").Intervals.Length);
                StringAssert.Contains("4코인", canvas.GetComponentsInChildren<Text>().Single(t => t.name == "InformationRangeCost").text);
                ClickPlanning(canvas, "ReserveRange");
                Assert.AreEqual(3, controller.Store.TradePlans.Get("AI").Intervals[0].entryDay);
                Assert.AreEqual(CommandTypes.SaveTradePlan, client.Sent.Single().type, "reservation is saved privately for automatic execution, without buying information or locking an order");
                DragChart(pointer, 6, 8);
                Assert.AreEqual(5, controller.Store.TradePlans.Get("AI").Intervals[0].entryDay);
                Assert.AreEqual(11, controller.Store.TradePlans.Get("AI").Intervals[0].exitDay);
                DragChart(pointer, 11, 13);
                Assert.AreEqual(13, controller.Store.TradePlans.Get("AI").Intervals[0].exitDay);
                DragChart(pointer, 13, 20);
                Assert.AreEqual(20, controller.Store.TradePlans.Get("AI").Intervals[0].exitDay, "holding longer than ten days is allowed");
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "mouse-range-reservation");
                EventSystem.current.SetSelectedGameObject(pointer.gameObject);
                Assert.AreSame(pointer.gameObject, EventSystem.current.currentSelectedGameObject);
                Assert.AreEqual(0, pointer.RangeSelection.SelectedIndex);
                Assert.IsTrue(Field<InputAction>(pointer, "_deleteAction").enabled);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Delete)); InputSystem.Update();
                var deleteAction = Field<InputAction>(pointer, "_deleteAction");
                Assert.IsTrue(deleteAction.triggered, "Delete invokes the chart input action");
                Assert.IsTrue(keyboard.deleteKey.isPressed, "queued Delete reaches the test keyboard"); yield return null;
                Assert.AreEqual(0, controller.Store.TradePlans.Get("AI").Intervals.Length, "Delete removes selected reservation");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState()); InputSystem.Update(); yield return null;
                DragChart(pointer, 3, 9); ClickPlanning(canvas, "ReserveRange");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Backspace)); InputSystem.Update(); yield return null;
                Assert.AreEqual(0, controller.Store.TradePlans.Get("AI").Intervals.Length, "Backspace removes selected reservation");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState()); InputSystem.Update(); yield return null;
                DragChart(pointer, 30, 30); ClickPlanning(canvas, "ConfirmInformationWindow");
                var buy = client.Sent.Single(c => c.type == CommandTypes.BuyInformationWindow); Assert.AreEqual(30, buy.payload.startDay); Assert.AreEqual(30, buy.payload.endDay);
                client.Receive(new ServerMessage { type = "COMMAND_RESULT", response = new CommandResult { type = "BUY_INFORMATION_WINDOW_RESULT", turn = 1,
                    requestId = buy.requestId, success = true, payload = new ResultPayload { recordId = "day30", companyId = "AI", startDay = 30,
                        dailyChangesBps = new[] { 1000 }, dailyOpenBps = new[] { 950 }, paidCoins = 1, remainingCoins = 14, source = "PURCHASED" } } });
                Assert.AreEqual(14, controller.Store.View.coins);
                var bars = Field<DayBar[]>(pointer.GetComponent<BarChartGraphic>(), "_bars");
                Assert.IsNull(bars[29].Bps); Assert.AreEqual(950, bars[30].OpenBps); Assert.AreEqual(1000, bars[30].Bps);
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "mouse-range-day-purchase");
                state.phase = Protocol.Selection; state.currentPlayerId = "P1"; state.phaseEndsAtServerSeconds = 122; state.selectionDeadlineAtServerSeconds = 94;
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                view.selectedCompanies = new[] { "AI", "BANK" }; client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                state.phase = Protocol.Investment; client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                Canvas.ForceUpdateCanvases();
                pointer = canvas.GetComponentsInChildren<ChartPointerLayer>().Single(p => p.GetComponentsInParent<RectTransform>().Any(r => r.name == "Col_AI"));
                DragChart(pointer, 3, 9); ClickPlanning(canvas, "ReserveOrderRange_AI");
                pointer = canvas.GetComponentsInChildren<ChartPointerLayer>().Single(p => p.GetComponentsInParent<RectTransform>().Any(r => r.name == "Col_AI"));
                DragChart(pointer, 9, 10);
                var draft = Field<InvestmentDraft>(Field<InvestmentPage>(tablet, "_investmentPage"), "_draft");
                Assert.AreEqual(10, draft.FirstIntervals[0].exitDay, "order intervals can be resized by mouse too");
                pointer = canvas.GetComponentsInChildren<ChartPointerLayer>().Single(p => p.GetComponentsInParent<RectTransform>().Any(r => r.name == "Col_AI"));
                DragChart(pointer, 6, 6); EventSystem.current.SetSelectedGameObject(pointer.gameObject);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Delete)); InputSystem.Update(); yield return null;
                Assert.AreEqual(0, draft.FirstIntervals.Count, "keyboard deletion works in the investment draft");
            }
            finally {
                InputSystem.RemoveDevice(keyboard); InputSystem.settings.updateMode = previousInputMode; InputSystem.settings.backgroundBehavior = previousBackground;
                InputSystem.settings.editorInputBehaviorInPlayMode = previousEditorInput;
                controller.Dispose(); UnityEngine.Object.DestroyImmediate(canvas); UnityEngine.Object.DestroyImmediate(events);
            }
        }
        [UnityTest]
        public IEnumerator CompanyCardClick_SelectsImmediately_AndBlocksPendingFullExpiredAndOtherTurns()
        {
            var client = new PlanningClient(); var controller = new GameClientController(client);
            var canvas = new GameObject("Direct Selection UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvas.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);
            try
            {
                client.Receive(new ServerMessage { type = "WELCOME", session = new Session { playerId = "P1" } });
                var state = new PublicState { turn = 1, phase = Protocol.Selection, currentPlayerId = "P1", serverElapsedSeconds = 90,
                    phaseEndsAtServerSeconds = 122, selectionDeadlineAtServerSeconds = 94,
                    players = new[] { new Player { playerId = "P1", displayName = "Selector", connected = true } },
                    companySeats = UiRules.CompanyIds.Select(id => new CompanySeat { companyId = id, remainingSeats = id == "BANK" ? 0 : 2 }).ToArray() };
                var view = new PlayerView { turn = 1, phase = Protocol.Selection, recipientPlayerId = "P1", coins = 3,
                    selectedCompanies = new string[0], ownInvestments = new Investment[0],
                    companies = UiRules.CompanyIds.Select(id => new VisibleCompany { companyId = id, visibleWindows = new VisibleInformationWindow[0] }).ToArray() };
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                var tablet = TabletView.Create((RectTransform)canvas.transform, controller);
                yield return null; Canvas.ForceUpdateCanvases();
                Assert.IsFalse(canvas.GetComponentsInChildren<Button>().Any(b => b.name == "ConfirmSelection" || b.name == "CancelCandidate"));
                var full = canvas.GetComponentsInChildren<Button>().Single(b => b.name == "SelectCompany_BANK");
                Assert.IsFalse(full.interactable); full.onClick.Invoke(); Assert.AreEqual(0, client.Sent.Count);
                var ai = canvas.GetComponentsInChildren<Button>().Single(b => b.name == "SelectCompany_AI");
                Assert.IsTrue(ai.interactable); ai.onClick.Invoke(); ai.onClick.Invoke();
                Assert.AreEqual(1, client.Sent.Count, "one card click sends one command immediately, pending click cannot duplicate it");
                Assert.AreEqual(CommandTypes.SelectCompany, client.Sent[0].type); Assert.AreEqual("AI", client.Sent[0].payload.companyId);
                Assert.AreEqual(0, controller.Store.OwnSelections.Count, "confirmed selections still come from the server");
                client.Receive(new ServerMessage { type = "COMMAND_RESULT", response = new CommandResult { type = "SELECT_COMPANY_RESULT",
                    turn = 1, requestId = client.Sent[0].requestId, success = true, payload = new ResultPayload { companyId = "AI" } } });
                CollectionAssert.AreEqual(new[] { "AI" }, controller.Store.OwnSelections);
                state.currentPlayerId = "P2"; state.selectionIndex = 1;
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                var space = canvas.GetComponentsInChildren<Button>().Single(b => b.name == "SelectCompany_SPACE");
                Assert.IsFalse(space.interactable); space.onClick.Invoke(); Assert.AreEqual(1, client.Sent.Count);
                state.currentPlayerId = "P1"; state.selectionIndex = 7; state.serverElapsedSeconds = 120; state.selectionDeadlineAtServerSeconds = 119;
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                space = canvas.GetComponentsInChildren<Button>().Single(b => b.name == "SelectCompany_SPACE");
                Assert.IsFalse(space.interactable); space.onClick.Invoke(); Assert.AreEqual(1, client.Sent.Count);
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "company-click-selection");
            }
            finally { controller.Dispose(); UnityEngine.Object.DestroyImmediate(canvas); }
        }
        [UnityTest]
        public IEnumerator InformationWindowZoom_KeepsTimerVisible_AndConfirmsOnlyAfterClick()
        {
            var client = new PlanningClient(); var controller = new GameClientController(client);
            var canvas = new GameObject("Window UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvas.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);
            try
            {
                client.Receive(new ServerMessage { type = "WELCOME", session = new Session { playerId = "P1" } });
                var state = new PublicState { turn = 1, phase = Protocol.Info, windowInformation = true, publicSelectionActive = true,
                    publicSelectionPlayerId = "P1", publicSelectionDeadlineAtServerSeconds = 10, phaseEndsAtServerSeconds = 90,
                    players = new[] { "P1", "P2", "P3", "P4" }.Select(id => new Player { playerId = id, displayName = id, connected = true }).ToArray(),
                    publicInformation = new PublicInformationChoice[0], companySeats = new CompanySeat[0] };
                var view = new PlayerView { turn = 1, phase = Protocol.Info, recipientPlayerId = "P1", coins = 3, assets = 10000,
                    selectedCompanies = new string[0], ownInvestments = new Investment[0],
                    companies = UiRules.CompanyIds.Select(id => new VisibleCompany { companyId = id, visibleWindows = new VisibleInformationWindow[0] }).ToArray() };
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                var tablet = TabletView.Create((RectTransform)canvas.transform, controller); tablet.ShowPage(1);
                yield return new WaitForSecondsRealtime(.35f); Canvas.ForceUpdateCanvases();
                Assert.IsTrue(Field<RectTransform>(tablet, "_turnHighlight").gameObject.activeInHierarchy);
                StringAssert.Contains("지금 내 차례", Field<Text>(tablet, "_turnNoticeText").text);
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "stock-window-six-companies");
                yield return new WaitForSecondsRealtime(5.1f);
                Assert.IsTrue(Field<RectTransform>(tablet, "_turnNotice").gameObject.activeInHierarchy, "turn notice persists after the transient banner expires");
                Assert.IsTrue(Field<RectTransform>(tablet, "_turnHighlight").gameObject.activeInHierarchy);
                ClickPlanning(canvas, "Expand_AI"); yield return null; Canvas.ForceUpdateCanvases();
                var zoom = canvas.GetComponentsInChildren<RectTransform>().Single(t => t.name == "ZoomCompanyPanel");
                Assert.IsFalse(canvas.GetComponentsInChildren<Text>().Any(t => t.text == DisplayFormat.Percent(5000) || t.text == DisplayFormat.Percent(-5000)), "stock charts have no upper/lower percentage labels");
                var timer = Field<Text>(tablet, "_timerText");
                var zoomCorners = new Vector3[4]; var timerCorners = new Vector3[4];
                zoom.GetWorldCorners(zoomCorners); timer.rectTransform.GetWorldCorners(timerCorners);
                Assert.Less(zoomCorners[2].y, timerCorners[0].y, "the timer stays above the enlarged chart");
                Assert.AreSame(tablet.ScreenRect, timer.transform.parent.parent, "timer belongs to the top HUD, outside the right column");
                Assert.IsTrue(timer.gameObject.activeInHierarchy);
                StringAssert.Contains("공용 공개", timer.text); StringAssert.Contains("P1", timer.text);
                Assert.AreEqual(0, zoom.GetComponentsInChildren<Slider>().Length);
                var mouseChart = zoom.GetComponentInChildren<ChartPointerLayer>();
                DragChart(mouseChart, 26, 26);
                Assert.AreEqual(0, client.Sent.Count, "moving the window never spends or reveals");
                ClickPlanning(canvas, "ConfirmInformationWindow");
                Assert.AreEqual(CommandTypes.RevealInformationWindow, client.Sent.Single().type);
                Assert.AreEqual(26, client.Sent.Single().payload.startDay);
                Assert.IsFalse(controller.CanFinishPhase(), "cannot finish before all public picks");
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "public-my-turn-highlight-zoom");
                state.publicSelectionIndex = 1; state.publicSelectionPlayerId = "P2"; state.publicSelectionDeadlineAtServerSeconds = 20;
                state.publicInformation = new[] { new PublicInformationChoice { playerId = "P1", companyId = "AI", startDay = 26 } };
                view.companies.Single(c => c.companyId == "AI").visibleWindows = new[] { new VisibleInformationWindow {
                    recordId = "public-1", source = "PUBLIC", startDay = 26, dailyChangesBps = new[] { 100, 200, 300, 250, 350 } } };
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                yield return null;
                StringAssert.Contains("P2", timer.text);
                Assert.IsFalse(Field<RectTransform>(tablet, "_turnHighlight").gameObject.activeInHierarchy);
                StringAssert.Contains("P2", Field<Text>(tablet, "_turnNoticeText").text);
                Assert.IsTrue(zoom.gameObject.activeInHierarchy, "public turns preserve the enlarged chart");
                var bars = Field<DayBar[]>(zoom.GetComponentInChildren<BarChartGraphic>(), "_bars");
                Assert.IsNull(bars[25].Bps); Assert.AreEqual(350, bars[30].Bps);
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "stock-window-public-timer");
                state.publicSelectionActive = false; state.publicSelectionIndex = 4;
                state.publicSelectionPlayerId = ""; state.publicSelectionDeadlineAtServerSeconds = 0;
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                client.Receive(new ServerMessage { type = "COMMAND_RESULT", response = new CommandResult { type = "REVEAL_INFORMATION_WINDOW_RESULT",
                    requestId = client.Sent[0].requestId, turn = 1, success = true } });
                yield return null;
                StringAssert.DoesNotContain("공용 공개", timer.text);
                Assert.IsFalse(Field<RectTransform>(tablet, "_turnNotice").gameObject.activeInHierarchy);
                DragChart(mouseChart, 24, 28);
                ClickPlanning(canvas, "ConfirmInformationWindow");
                Assert.AreEqual(CommandTypes.BuyInformationWindow, client.Sent.Last().type);
                Assert.AreEqual(24, client.Sent.Last().payload.startDay);
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "stock-window-private-timer");
            }
            finally { controller.Dispose(); UnityEngine.Object.DestroyImmediate(canvas); }
        }
        private sealed class PlanningClient : IGameClient
        {
            public readonly List<Command> Sent = new List<Command>();
            public event Action<ServerMessage> MessageReceived;
            public void SendCommand(Command command) => Sent.Add(command);
            public void Receive(ServerMessage message) => MessageReceived?.Invoke(message);
            public void Pump() { }
            public void Dispose() { }
        }
        [UnitySetUp] public IEnumerator Enter() { yield return new EnterPlayMode(); }

        [UnityTearDown] public IEnumerator Exit()
        {
            foreach (var root in UnityEngine.Object.FindObjectsByType<DevTabletBootstrap>(FindObjectsSortMode.None))
                UnityEngine.Object.Destroy(root.gameObject);
            yield return null;
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator HostAndGuestUi_BotSeats_PersonalInformation_FullSettlement_LeaveAndRehost()
        {
            int number = FreePort();
            var host = Create("Host UI");
            yield return null;
            Port(host, number);
            Click(host, "Host");
            yield return Until(() => C(host)?.Store.Public?.players.Length == 1, "host lobby");
            Assert.IsFalse(host.GetComponentsInChildren<Text>().Any(t => t.text.Contains("사람이 입장한 뒤") || t.text.Contains("혼자 테스트할 때는")), "lobby has no small setup instructions");
            Assert.AreEqual("P1", C(host).LocalPlayerId);
            Assert.IsFalse(C(host).Store.Public.players[0].isBot);
            Click(host, "FillBots");
            yield return Until(() => C(host).Store.Public.players.Length == 4 && C(host).Store.Public.players.Skip(1).All(p => p.isBot && p.ready), "three bot clients ready");
            Assert.AreEqual(Protocol.Lobby, C(host).Store.Public.phase, "host chooses when to start");
            CollectionAssert.AreEqual(new[] { "Adventurous", "Stable", "Strategic" }, C(host).Store.Public.players.Skip(1).Select(p => p.botPersonality));
            Assert.IsFalse(host.GetComponentsInChildren<Button>().Any(b => b.name == "OpenDifficulty"), "bot settings are inline in the ready roster");
            var difficultyDropdown = host.GetComponentsInChildren<Dropdown>().Single(d => d.name == "BotDifficulty_P2");
            Assert.AreEqual("Player2", difficultyDropdown.transform.parent.name);
            CollectionAssert.AreEqual(new[] { "난이도: 쉬움", "난이도: 보통", "난이도: 어려움" }, difficultyDropdown.options.Select(o => o.text));
            difficultyDropdown.value = 2;
            yield return Until(() => C(host).Store.Public.players.Single(p => p.playerId == "P2").botDifficulty == "Hard", "individual bot difficulty");
            host.GetComponentsInChildren<Dropdown>().Single(d => d.name == "BotPersonality_P2").value = 1;
            yield return Until(() => C(host).Store.Public.players.Single(p => p.playerId == "P2").botPersonality == "Stable", "individual bot personality");
            Assert.IsTrue(C(host).Store.Public.players.Skip(2).All(p => p.botDifficulty == "Normal"), "other bots keep difficulty");
            Click(host, "RemoveBots");
            yield return Until(() => C(host).Store.Public.players.Length == 1, "remove all bots");

            var guest = Create("Guest UI");
            yield return null;
            Port(guest, number);
            Click(guest, "Join");
            yield return Until(() => C(guest)?.Store.Public?.players.Length == 2, "human reuses released P2 slot");
            Assert.AreEqual("P2", C(guest).LocalPlayerId);
            Assert.IsFalse(guest.GetComponentsInChildren<Button>().Any(b => b.name == "OpenDifficulty"), "guest has no separate bot settings tab");
            Assert.IsFalse(guest.GetComponentsInChildren<Button>().Any(b => b.name == "FillBots" || b.name == "RemoveBots"), "guest has no host controls");
            Click(host, "FillBots");
            yield return Until(() => C(host).Store.Public.players.Length == 4 && C(host).Store.Public.players.Count(p => p.isBot && p.ready) == 2, "two humans and two bots");
            CollectionAssert.AreEqual(new[] { "P1", "P2", "P3", "P4" }, C(host).Store.Public.players.Select(p => p.playerId));
            var guestBotOptions = guest.GetComponentsInChildren<Dropdown>().Where(d => d.name.StartsWith("BotDifficulty_") || d.name.StartsWith("BotPersonality_")).ToArray();
            Assert.AreEqual(4, guestBotOptions.Length, "guest sees two dropdowns per bot in the ready roster");
            Assert.IsTrue(guestBotOptions.All(b => !b.interactable), "guest cannot edit individual bot profiles");

            var extra = Create("Full room UI");
            yield return null;
            Port(extra, number);
            Click(extra, "Join");
            yield return Until(() => extra.GetComponentsInChildren<Text>().Any(t => t.text.Contains("방이 가득")), "full-room error shown in UI");
            Assert.IsNull(Field<NetworkSession>(extra, "session"));
            UnityEngine.Object.Destroy(extra.gameObject);

            Click(host, "Ready");
            Click(guest, "Ready");
            yield return Until(() => C(host).AllPlayersReady, "all players ready");
            Click(host, "StartGame");
            yield return Until(() => C(host).Store.View?.portfolio?.candidates?.Length > 0 && C(guest).Store.View?.portfolio?.candidates?.Length > 0, "augment selection");
            DriveHuman(C(host)); DriveHuman(C(guest));
            yield return Until(() => C(guest).Store.View?.turn == 1 && C(host).Store.Public.phase == Protocol.Info, "six-turn stock game starts with information");
            Assert.IsTrue(C(host).Store.Public.stockSystem);
            Assert.AreEqual(6, C(host).Store.Public.totalTurns);
            var hostSession = Field<NetworkSession>(host, "session");
            var guestSession = Field<NetworkSession>(guest, "session");
            var hostedRoom = Field<BlackWhale.Flow.GameRoom>(hostSession, "hostedRoom");
            Assert.IsFalse(guestSession.SetGamePaused(true), "guest cannot pause the host's room");
            Assert.IsFalse(guest.GetComponentsInChildren<Button>().Any(b => b.name == "PauseGame"));
            Click(host, "PauseGame");
            yield return Until(() => C(host).Store.Public.paused && C(guest).Store.Public.paused, "pause broadcast to both actual TCP clients");
            Assert.IsTrue(guest.GetComponentsInChildren<RectTransform>().Any(r => r.name == "GamePausedOverlay"));
            double pausedTime = hostedRoom.Snapshot().serverElapsedSeconds;
            int pausedCoins = C(guest).Store.View.coins;
            Assert.AreEqual(CommandStatus.BlockedLocally, C(guest).BuyInformation("AI", 0));
            guestSession.Client.SendCommand(new Command { type = "COMPLETE_PHASE", requestId = "while-paused", turn = 1, payload = new CommandPayload() });
            yield return Until(() => C(guest).Store.LastError?.RequestId == "while-paused", "paused server rejects raw TCP command");
            Assert.AreEqual(ErrorCodes.GamePaused, C(guest).Store.LastError.ErrorCode);
            C(guest).Store.ClearError();
            yield return new WaitForSecondsRealtime(.3f);
            Assert.AreEqual(pausedTime, hostedRoom.Snapshot().serverElapsedSeconds, "real clock stays frozen");
            Assert.AreEqual(pausedCoins, C(guest).Store.View.coins);
            CapturePlanningScreen(host.GetComponentInChildren<Canvas>(), "game-paused");
            var editorPause = typeof(NetworkSession).GetMethod("OnEditorPauseChanged", BindingFlags.Instance | BindingFlags.NonPublic);
            editorPause.Invoke(hostSession, new object[] { UnityEditor.PauseState.Paused });
            editorPause.Invoke(hostSession, new object[] { UnityEditor.PauseState.Unpaused });
            Assert.IsTrue(hostedRoom.Snapshot().paused, "editor unpause preserves manual game pause");
            Click(host, "ResumeGame");
            yield return Until(() => !C(host).Store.Public.paused && !C(guest).Store.Public.paused, "resume broadcast");
            editorPause.Invoke(hostSession, new object[] { UnityEditor.PauseState.Paused });
            pausedTime = hostedRoom.Snapshot().serverElapsedSeconds;
            yield return new WaitForSecondsRealtime(.3f);
            Assert.AreEqual(pausedTime, hostedRoom.Snapshot().serverElapsedSeconds, "editor pause hook freezes server time");
            editorPause.Invoke(hostSession, new object[] { UnityEditor.PauseState.Unpaused });
            Assert.Less(hostedRoom.Snapshot().serverElapsedSeconds - pausedTime, .1, "editor resume does not catch up elapsed wall time");
            yield return Until(() => !C(guest).Store.Public.paused, "guest sees editor resume");
            Assert.IsFalse(host.GetComponentsInChildren<Button>().Any(b => b.name == "OpenShop"), "stock mode uses augments and share competition");
            Assert.IsFalse(host.GetComponentsInChildren<Button>().Any(b => b.name == "RemoveBots"), "cannot remove bots mid-game");
            float publicDeadline = Time.realtimeSinceStartup + 20;
            while (C(guest).Store.Public.publicSelectionActive || C(host).Store.Public.publicSelectionActive)
            {
                RevealPublic(C(host)); RevealPublic(C(guest));
                Assert.Less(Time.realtimeSinceStartup, publicDeadline, "public selections finish in INFO");
                yield return null;
            }
            int startDay = Enumerable.Range(1, 26).First(d => InformationWindowRules.NewDays(C(guest).Store.View.companies.Single(c => c.companyId == "AI"), d) > 0);
            int guestBefore = C(guest).Store.View.coins;
            int cost = Math.Max(0, InformationWindowRules.NewDays(C(guest).Store.View.companies.Single(c => c.companyId == "AI"), startDay) - (C(guest).Store.View.ability?.freeInformationCredits ?? 0));
            Click(guest, "Expand_AI");
            DragChart(guest.GetComponentsInChildren<ChartPointerLayer>().Single(p => p.name == "ZoomChart_AI"), startDay, startDay + 4);
            Click(guest, "ConfirmInformationWindow");
            yield return Until(() => InformationWindowRules.NewDays(C(guest).Store.View.companies.Single(c => c.companyId == "AI"), startDay) == 0, "private C purchase result");
            Assert.IsTrue(guest.GetComponentsInChildren<ChartPointerLayer>().Any(p => p.name == "ZoomChart_AI"), "purchase keeps graph enlarged");
            Assert.IsFalse(guest.GetComponentsInChildren<Button>().Single(b => b.name == "ConfirmInformationWindow").interactable, "purchased window cannot be bought twice");
            CapturePlanningScreen(guest.GetComponentInChildren<Canvas>(), "zoom-purchase");
            Click(guest, "ShrinkChart");
            Assert.AreEqual(guestBefore - cost, C(guest).Store.View.coins);
            Assert.Greater(InformationWindowRules.NewDays(C(host).Store.View.companies.Single(c => c.companyId == "AI"), startDay), 0);
            Assert.AreEqual(15, C(host).Store.View.coins);

            var deadline = Time.realtimeSinceStartup + 240;
            while (C(host).Store.Scoreboard == null || C(guest).Store.Scoreboard == null)
            {
                Assert.Less(Time.realtimeSinceStartup, deadline, "B settlement reaches both UIs");
                DriveHuman(C(host)); DriveHuman(C(guest));
                yield return null;
            }
            Assert.AreEqual(4, C(host).Store.Scoreboard.rows.Length);
            CollectionAssert.AreEqual(C(host).Store.Scoreboard.rows.Select(r => r.totalAssets), C(guest).Store.Scoreboard.rows.Select(r => r.totalAssets));
            Assert.Greater(C(guest).Store.View.portfolio.usedSlots, 0);
            Assert.Greater(C(host).Store.View.portfolio.usedSlots, 0);
            Click(host, "LeaveRoom");
            yield return Until(() => !string.IsNullOrEmpty(C(guest).Store.EndReason), "host leaving closes the room");
            Assert.IsNotNull(C(guest).Store.Scoreboard, "settled history remains visible after disconnect");
            Click(guest, "LeaveRoom");
            Assert.IsNull(C(guest));
            Click(host, "Host");
            yield return Until(() => C(host)?.Store.Public?.players.Length == 1, "same port can host again");
        }

        [UnityTest]
        public IEnumerator ChartZoom_PersonalPlans_PersistIntoOrder_AndConfirmedRangesSurviveReveal()
        {
            var client = new PlanningClient(); var controller = new GameClientController(client);
            var canvas = new GameObject("Planning UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvas.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);
            try
            {
                client.Receive(new ServerMessage { type = "WELCOME", session = new Session { playerId = "P1" } });
                var state = new PublicState { turn = 1, phase = Protocol.Info, phaseEndsAtServerSeconds = 90,
                    players = new[] { new Player { playerId = "P1", displayName = "Planner", connected = true } },
                    companySeats = UiRules.CompanyIds.Select(id => new CompanySeat { companyId = id, remainingSeats = 2 }).ToArray() };
                var privateView = new PlayerView { turn = 1, phase = Protocol.Info, recipientPlayerId = "P1", assets = 10000, coins = 3,
                    selectedCompanies = new string[0], ownInvestments = new Investment[0],
                    companies = UiRules.CompanyIds.Select(id => new VisibleCompany { companyId = id, visibleBundles = new[] {
                        new VisibleBundle { bundleIndex = 1, startDay = 6, source = "PUBLIC", dailyChangesBps = new[] { 60, 70, 80, 90, 100 } },
                        new VisibleBundle { bundleIndex = 2, startDay = 11, source = "PURCHASED", dailyChangesBps = new[] { 110, 120, 130, 140, 150 } } } }).ToArray() };
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = privateView });
                var tablet = TabletView.Create((RectTransform)canvas.transform, controller); tablet.ShowPage(1);
                yield return null; Canvas.ForceUpdateCanvases();
                float smallWidth = canvas.GetComponentsInChildren<BarChartGraphic>().First(c => c.name == "Chart").rectTransform.rect.width;
                Assert.IsFalse(canvas.GetComponentsInChildren<Text>().Any(t => t.name == "HiddenTailLabel"), "hidden tail is shaded only, with no 'hidden' text over the % axis");
                ClickPlanning(canvas, "Expand_AI"); Canvas.ForceUpdateCanvases();
                var chart = canvas.GetComponentsInChildren<ChartPointerLayer>().Single(c => c.name == "ZoomChart_AI");
                var ticks = chart.GetComponentsInChildren<Text>().Where(t => t.name.StartsWith("AxisTick_")).Select(t => t.rectTransform.anchoredPosition.y).OrderBy(y => y).ToArray();
                for (int i = 1; i < ticks.Length; i++)
                    Assert.GreaterOrEqual(ticks[i] - ticks[i - 1], BarChartGraphic.AxisLabelHeight, "axis % labels never overlap");
                Assert.Greater(chart.GetComponent<BarChartGraphic>().rectTransform.rect.width, smallWidth * 2, "enlarged chart fills central tablet outside the pager mask");
                Assert.IsFalse(chart.GetComponentsInParent<RectMask2D>().Any(), "large graph is not clipped to a company card or page");
                Assert.IsNull(Field<DayBar[]>(chart.GetComponent<BarChartGraphic>(), "_bars")[20].Bps, "zoom never reveals hidden prices");
                ClickPlanning(canvas, "FavoriteCompany"); ClickPlanning(canvas, "PlanRank_1");
                chart.Clicked(10, false); chart.Clicked(15, false);
                Assert.AreEqual(10, controller.Store.TradePlans.Get("AI").Intervals.Single().entryDay);
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "zoom-plan");
                ClickPlanning(canvas, "ShrinkChart");
                Assert.AreEqual(6, canvas.GetComponentsInChildren<Button>().Count(b => b.name.StartsWith("Expand_")));
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "six-companies");
                ClickPlanning(canvas, "Expand_SPACE");
                chart = canvas.GetComponentsInChildren<ChartPointerLayer>().Single(c => c.name == "ZoomChart_SPACE");
                chart.Clicked(0, false); chart.Clicked(5, false); ClickPlanning(canvas, "ShrinkChart");
                Assert.AreEqual(0, client.Sent.Count, "favorite, priority, zoom and planned dates send no server commands");
                Assert.AreEqual(3, controller.Store.View.coins);
                tablet.ShowBanner("이전 정보 탐색 안내");
                state.phase = Protocol.Selection; state.currentPlayerId = "P1";
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                Assert.IsFalse(canvas.GetComponentsInChildren<Text>().Any(t => t.name == "HiddenTailLabel"), "hidden tail labels only appear during information purchase");
                Assert.IsFalse(Field<Queue<string>>(tablet, "_bannerQueue").Any(m => m.Contains("이전 정보 탐색")), "queued messages expire on phase change");
                Assert.AreEqual("", Field<Text>(tablet, "_bannerText").text, "visible old-phase message disappears immediately");
                yield return null;
                StringAssert.Contains("내 차례", Field<Text>(tablet, "_bannerText").text);
                state.paused = true; client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                Assert.IsFalse(canvas.GetComponentsInChildren<Button>().Single(b => b.name == "SelectCompany_AI").interactable, "pause blocks immediate selection");
                state.paused = false; client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                Assert.IsTrue(canvas.GetComponentsInChildren<Button>().Single(b => b.name == "SelectCompany_AI").interactable, "resume allows selection before its original deadline");
                tablet.ShowBanner("지난 선택 차례 안내");
                state.currentPlayerId = "P2"; state.selectionIndex = 1;
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                Assert.AreEqual("", Field<Text>(tablet, "_bannerText").text, "my-turn notice disappears when next player selects");
                Assert.AreEqual(0, Field<Queue<string>>(tablet, "_bannerQueue").Count);
                StringAssert.Contains("1순위", canvas.GetComponentsInChildren<Text>().Single(t => t.name == "SelectionPlan_AI").text);
                privateView.selectedCompanies = new[] { "AI", "SPACE" };
                client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = privateView });
                state.phase = Protocol.Investment; state.currentPlayerId = "";
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                var investmentPage = Field<InvestmentPage>(tablet, "_investmentPage");
                var draft = Field<InvestmentDraft>(investmentPage, "_draft");
                Assert.AreEqual(10, draft.FirstIntervals.Single().entryDay, "selected-company plan prepopulates real investment form");
                ClickPlanning(canvas, "RemoveInterval_AI_0");
                var orderChart = canvas.GetComponentsInChildren<ChartPointerLayer>().Single(p => p.GetComponentsInParent<RectTransform>().Any(r => r.name == "Col_AI"));
                orderChart.Clicked(6, false);
                orderChart = canvas.GetComponentsInChildren<ChartPointerLayer>().Single(p => p.GetComponentsInParent<RectTransform>().Any(r => r.name == "Col_AI"));
                orderChart.Clicked(11, false);
                ClickPlanning(canvas, "SubmitOrder");
                Assert.AreEqual(1, client.Sent.Count);
                var command = client.Sent.Single();
                Assert.AreEqual(6, command.payload.investments.Single(i => i.companyId == "AI").intervals.Single().entryDay);
                client.Receive(new ServerMessage { type = "COMMAND_RESULT", response = new CommandResult {
                    type = "SUBMIT_INVESTMENT_RESULT", requestId = command.requestId, turn = 1, success = true,
                    payload = new ResultPayload { locked = true, investments = command.payload.investments } } });
                state.phase = Protocol.Reveal;
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                client.Receive(new ServerMessage { type = "MARKET_REVEAL", revealedMarket = UiRules.CompanyIds.Select(id => new RevealedCompany {
                    companyId = id, dailyChangesBps = Enumerable.Range(0, 31).Select(d => d * 10).ToArray() }).ToArray() });
                ClickPlanning(canvas, "Expand_AI");
                chart = canvas.GetComponentsInChildren<ChartPointerLayer>().Single(c => c.name == "ZoomChart_AI");
                Assert.IsFalse(chart.GetComponentsInChildren<Text>().Any(t => t.name.StartsWith("EntryMarker_") || t.name.StartsWith("ExitMarker_")), "market reveal chart has no entry/exit markers");
                Assert.IsTrue(Field<DayBar[]>(chart.GetComponent<BarChartGraphic>(), "_bars")[20].Bps.HasValue, "full prices appear only after reveal");
                Assert.IsFalse(canvas.GetComponentsInChildren<Button>().Single(b => b.name == "PlanRank_1").interactable);
                Assert.AreEqual(10, controller.Store.TradePlans.Get("AI").Intervals.Single().entryDay, "confirmed markers supersede the original plan without overwriting it");
                CapturePlanningScreen(canvas.GetComponent<Canvas>(), "reveal-confirmed-order");
                client.Receive(new ServerMessage { type = "SCOREBOARD", scoreboard = new Scoreboard { turn = 1,
                    rows = new[] { new ScoreRow { playerId = "P1", rank = 1, totalAssets = 10000, returnHistory = new ReturnPoint[0] } } } });
                state.phase = Protocol.Result;
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                Assert.IsTrue(Field<Queue<string>>(tablet, "_bannerQueue").Any(m => m.Contains("정산 완료")), "scoreboard received before result phase is announced when that phase starts");
                yield return null;
                state.turn = 2; state.phase = Protocol.Info;
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                Assert.AreEqual("", Field<Text>(tablet, "_bannerText").text, "previous turn result banner vanishes immediately");
                Assert.IsFalse(Field<Queue<string>>(tablet, "_bannerQueue").Any(m => m.Contains("정산 완료") || m.Contains("1턴")), "no prior turn result remains queued");
            }
            finally { UnityEngine.Object.Destroy(canvas); controller.Dispose(); }
            yield return null;
        }
        private static void ClickPlanning(GameObject root, string name)
        {
            var button = root.GetComponentsInChildren<Button>().Single(b => b.name == name);
            Assert.IsTrue(button.interactable, name + " enabled"); button.onClick.Invoke();
        }
        [UnityTest]
        public IEnumerator ZoomPurchase_FreeCredit_Pending_Response_AndPhaseGuard()
        {
            var client = new PlanningClient(); var controller = new GameClientController(client);
            var canvas = new GameObject("Zoom purchase UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvas.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1280, 720);
            try
            {
                client.Receive(new ServerMessage { type = "WELCOME", session = new Session { playerId = "P1" } });
                var state = new PublicState { turn = 1, phase = Protocol.Info, phaseEndsAtServerSeconds = 90,
                    players = new[] { new Player { playerId = "P1", connected = true } } };
                var view = new PlayerView { turn = 1, phase = Protocol.Info, recipientPlayerId = "P1", coins = 0,
                    ability = new AbilityState { freeInformationCredits = 1 },
                    companies = UiRules.CompanyIds.Select(id => new VisibleCompany { companyId = id, visibleBundles = new VisibleBundle[0] }).ToArray() };
                client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                TabletView.Create((RectTransform)canvas.transform, controller);
                ClickPlanning(canvas, "Expand_AI");
                var buy = canvas.GetComponentsInChildren<Button>().Single(b => b.name == "ZoomBuyBundle_0");
                Assert.IsTrue(buy.interactable, "free credit enables enlarged purchase at zero coins");
                ClickPlanning(canvas, "ZoomBuyBundle_0");
                Assert.IsFalse(buy.interactable, "pending purchase immediately disables duplicate input");
                Assert.AreEqual(0, controller.Store.View.coins, "no optimistic charge");
                Assert.AreEqual(CommandStatus.AlreadyPending, controller.BuyInformation("AI", 0));
                Assert.AreEqual(1, client.Sent.Count);
                var command = client.Sent.Single();
                Assert.AreEqual("AI", command.payload.companyId); Assert.AreEqual(0, command.payload.bundleIndex);
                client.Receive(new ServerMessage { type = "COMMAND_RESULT", response = new CommandResult {
                    type = "BUY_INFORMATION_RESULT", requestId = command.requestId, turn = 1, success = true,
                    payload = new ResultPayload { companyId = "AI", bundleIndex = 0, startDay = 1,
                        remainingCoins = 0, source = BundleSources.Purchased, dailyChangesBps = new[] { 100, 200, 300, 400, 500 } } } });
                var chart = canvas.GetComponentsInChildren<BarChartGraphic>().Single(c => c.name == "ZoomChart_AI");
                Assert.IsTrue(Field<DayBar[]>(chart, "_bars")[5].Bps.HasValue, "purchased prices update without collapsing");
                StringAssert.Contains("구매함", buy.GetComponentInChildren<Text>().text);
                view = DtoCopy.Copy(controller.Store.View); view.ability.freeInformationCredits = 0;
                client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                Assert.IsTrue(canvas.GetComponentsInChildren<Button>().Where(b => b.name.StartsWith("ZoomBuyBundle_")).All(b => !b.interactable), "no coins or credits disables every remaining bundle");
                state.phase = Protocol.Reveal; client.Receive(new ServerMessage { type = "PUBLIC_STATE", state = state });
                ClickPlanning(canvas, "Expand_AI");
                view.coins = 3; client.Receive(new ServerMessage { type = "PLAYER_VIEW", playerView = view });
                Assert.IsTrue(canvas.GetComponentsInChildren<Button>().Where(b => b.name.StartsWith("ZoomBuyBundle_")).All(b => !b.interactable), "coins cannot enable purchases outside information phase");
                yield return null;
            }
            finally { controller.Dispose(); UnityEngine.Object.Destroy(canvas); }
        }

        private static void CapturePlanningScreen(Canvas canvas, string name)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var cameraObject = new GameObject("Planning capture", typeof(Camera));
            var camera = cameraObject.GetComponent<Camera>(); camera.enabled = false;
            camera.transform.position = new Vector3(0, 0, -10); camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Palette.Background;
            var target = new RenderTexture(1280, 720, 24); target.Create(); camera.targetTexture = target;
            var previousMode = canvas.renderMode; var previousCamera = canvas.worldCamera; float previousDistance = canvas.planeDistance;
            var previousTarget = RenderTexture.active; Texture2D image = null;
            try
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
                Canvas.ForceUpdateCanvases();
                if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline == null) camera.Render();
                else
                {
                    var request = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = target };
                    Assert.IsTrue(UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(camera, request));
                    UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera, request);
                }
                RenderTexture.active = target; image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply();
                string directory = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs", "PlanningScreens");
                Directory.CreateDirectory(directory); File.WriteAllBytes(Path.Combine(directory, name + ".png"), image.EncodeToPNG());
            }
            finally
            {
                canvas.renderMode = previousMode; canvas.worldCamera = previousCamera; canvas.planeDistance = previousDistance;
                Canvas.ForceUpdateCanvases(); RenderTexture.active = previousTarget; camera.targetTexture = null;
                if (image != null) UnityEngine.Object.Destroy(image);
                target.Release(); UnityEngine.Object.Destroy(target); UnityEngine.Object.Destroy(cameraObject);
            }
        }

        [UnityTest]
        public IEnumerator InvalidPort_ConnectionCancellation_CanHostAfterCancelledHandshake()
        {
            var ui = Create("Cancel UI");
            yield return null;
            Port(ui, 0);
            Click(ui, "Host");
            Assert.IsNull(Field<NetworkSession>(ui, "session"));
            Assert.IsTrue(ui.GetComponentsInChildren<Text>().Any(t => t.text.Contains("1~65535")));
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                Port(ui, ((IPEndPoint)listener.LocalEndpoint).Port);
                Click(ui, "Join");
                yield return Until(() => Field<NetworkSession>(ui, "session")?.Client != null, "TCP connected, waiting for WELCOME");
                Click(ui, "CancelConnection");
                Port(ui, FreePort());
                Click(ui, "Host");
                yield return Until(() => C(ui)?.Store.Public?.players.Length == 1, "cancelled operation cannot tear down new host");
                Assert.AreEqual("P1", C(ui).LocalPlayerId);
            }
            finally { listener?.Stop(); }
        }

        private static void DragChart(ChartPointerLayer pointer, int start, int end)
        {
            var rect = (RectTransform)pointer.transform;
            Vector2 Point(int day) => RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(new Vector3(DayAxis.CenterX(day, rect.rect.xMin, rect.rect.width), rect.rect.center.y)));
            var e = new PointerEventData(EventSystem.current) { position = Point(start), button = PointerEventData.InputButton.Left };
            pointer.OnPointerDown(e); e.position = Point(end); pointer.OnDrag(e); pointer.OnPointerUp(e);
        }
        private static void RevealPublic(GameClientController c)
        {
            var state = c.Store.Public;
            if (state?.publicSelectionActive != true || state.publicSelectionPlayerId != c.LocalPlayerId || c.Store.HasPending(CommandTypes.RevealInformationWindow)) return;
            foreach (var company in c.Store.View.companies)
            {
                int start = Enumerable.Range(1, 26).FirstOrDefault(d => !InformationWindowRules.OverlapsPublic(state, company.companyId, d));
                if (start > 0) { c.SelectInformationWindow(company.companyId, start); return; }
            }
        }
        private static void DriveHuman(GameClientController c)
        {
            if (c.Store.Public?.publicSelectionActive == true) { RevealPublic(c); return; }
            var state = c.Store.Public;
            if (state.stockSystem && state.phase == StockRules.AugmentPhase)
            {
                var p = c.Store.View?.portfolio;
                if (p?.augmentChosen == false && p.candidates?.Length > 0) c.ChooseAugment(p.candidates[0]);
                return;
            }
            if (state.stockSystem && state.phase == Protocol.Selection)
            {
                if (!c.CanDraftShares()) return;
                var p = c.Store.View.portfolio;
                foreach (var company in state.shareMarket.Where(v => v.companyId != "BANK"))
                {
                    int own = company.owners.Single(v => v.playerId == c.LocalPlayerId).shares;
                    int available = 20 - company.owners.Sum(v => v.shares);
                    int target = Math.Min(p.LimitFor(company.companyId), own + Math.Min(available, Math.Min(p.CashSlots, p.draftSharesRemaining)));
                    if (target > own) { c.TradeShares(new[] { new ShareOrder { companyId = company.companyId, targetShares = target } }); return; }
                }
                c.PassStockDraft(); return;
            }
            if (state.stockSystem && state.phase == Protocol.Investment)
            {
                if (!c.Store.OrderLocked && !c.Store.HasPending(CommandTypes.SubmitInvestment)) c.SubmitInvestment(c.CurrentTradeReservations());
                return;
            }
            if (state.phase == Protocol.Info || state.phase == Protocol.Reveal)
            { if (c.CanFinishPhase()) c.FinishPhase(); }
            else if (state.phase == Protocol.Selection && c.IsMyTurnToSelect() && !c.Store.HasPending(CommandTypes.SelectCompany))
            {
                var pick = new[] { "BANK", "FOOD", "AUTO", "AI", "SPACE", "BIO" }.FirstOrDefault(c.CanSelect);
                if (pick != null) c.SelectCompany(pick);
            }
            else if (state.phase == Protocol.Investment && !c.Store.OrderLocked && !c.Store.HasPending(CommandTypes.SubmitInvestment))
            {
                var draft = InvestmentDraft.FromSelections(c.Store.OwnSelections);
                if (draft == null) return;
                draft.TryAddInterval(draft.FirstCompanyId, 10, 15);
                draft.TryAddInterval(draft.SecondCompanyId, 5, 10);
                c.SubmitInvestment(draft.ToInvestments());
            }
        }

        private static DevTabletBootstrap Create(string name) => new GameObject(name).AddComponent<DevTabletBootstrap>();
        private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        private static GameClientController C(DevTabletBootstrap root) => Field<GameClientController>(root, "controller");
        private static void Port(DevTabletBootstrap root, int number) => root.GetComponentsInChildren<InputField>().Single(f => f.name == "Port").text = number.ToString();
        private static void Click(DevTabletBootstrap root, string name)
        {
            var button = root.GetComponentsInChildren<Button>().Single(b => b.name == name);
            Assert.IsTrue(button.interactable, name + " enabled");
            button.onClick.Invoke();
        }
        private static IEnumerator Until(Func<bool> predicate, string message)
        {
            var deadline = Time.realtimeSinceStartup + 15;
            while (!predicate())
            {
                Assert.Less(Time.realtimeSinceStartup, deadline, message);
                yield return null;
            }
            // One frame for a just-created view to consume the remaining state messages.
            yield return null;
        }
        private static int FreePort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int number = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return number;
        }
    }
}
