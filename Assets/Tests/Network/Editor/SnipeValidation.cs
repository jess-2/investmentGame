using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BlackWhale.Flow;
using BlackWhale.Rules;
using BlackWhale.Rules.Information;
using BlackWhale.Shared;
using BlackWhale.UI.State;

namespace BlackWhale.Tests
{
    /// <summary>증강 "저격!" 검증: 전 종목(BANK 제외) 강제 매도, 5일 매수 금지, 턴당 1회, 대상 제한, 공개 기록, 방 명령.</summary>
    public static class SnipeValidation
    {
        private static void Check(bool ok, string message) => RoomValidation.Check(ok, "SNIPE: " + message);
        private static readonly string[] Players = { "P1", "P2", "P3", "P4" };

        public static string[] Run()
        {
            var names = new List<string>();
            Action<string, Action> run = (name, test) => { test(); names.Add("SNIPE/" + name); };
            run("catalog-attack-augment", Catalog);
            run("forces-every-stock-sold-keeps-bank", ForcedSale);
            run("blocks-buys-for-five-days", BuyBlock);
            run("once-per-turn-needs-augment-valid-target", Limits);
            run("room-command-public-record", RoomCommand);
            run("halve-catalog", HalveCatalog);
            run("halve-cuts-positive-profit-in-half-live-and-settled", HalveProfit);
            run("halve-leaves-losses-and-stacks", HalveLossAndStack);
            run("halve-once-per-turn-valid-target-room-command", HalveLimitsAndRoom);
            run("reverse-catalog", ReverseCatalog);
            run("reverse-flips-gains-for-five-days-only", ReverseFlips);
            run("reverse-leaves-losses", ReverseLosses);
            run("reverse-secret-until-result-room", ReverseSecretRoom);
            return names.ToArray();
        }

        private static List<string> OwnedAugments(MarketService market, string id)
        {
            var dictionary = (IDictionary)typeof(MarketService).GetField("stockPlayers", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(market);
            var player = dictionary[id]; return (List<string>)player.GetType().GetField("Augments").GetValue(player);
        }
        private static MarketService Live(int seed)
        {
            var m = MarketService.CreateStockSystem(seed);
            m.BeginTurn(new RequestContext("S", 1, Protocol.Info), Players);
            m.BeginLiveTrading();
            OwnedAugments(m, "P1").Add(SnipeRules.Id);
            return m;
        }
        private static RequestContext Ctx(string player, int turn = 1) => new RequestContext("S", turn, Protocol.Investment, player);
        private static ShareOrder Order(string company, int shares) => new ShareOrder { companyId = company, targetShares = shares };
        private static int Shares(MarketService m, string player, string company) => m.GetPortfolio(player).holdings.Single(h => h.companyId == company).shares;

        private static void Catalog()
        {
            Check(StockRules.Augments.Contains(SnipeRules.Id), "in the augment pool");
            Check(StockRules.Name(SnipeRules.Id) == "저격!" && StockRules.Category(SnipeRules.Id) == StockRules.AttackCategory, "name and attack category");
            Check(StockRules.Description(SnipeRules.Id).Contains("5일") && StockRules.Description(SnipeRules.Id).Contains("턴당 1회"), "description says five days and once per turn");
        }

        private static void ForcedSale()
        {
            var m = Live(61);
            Check(m.SetPosition(Ctx("P2"), Order("AI", 6)).Success && m.SetPosition(Ctx("P2"), Order("FOOD", 4)).Success
                  && m.SetPosition(Ctx("P2"), Order("BANK", 5)).Success, "P2 buys AI, FOOD and BANK");
            for (int d = 0; d < 3; d++) m.SimulateDay();
            Check(m.UseSnipe(Ctx("P1"), "P2").Success, "P1 snipes P2 on day 3");
            Check(Shares(m, "P2", "AI") == 0 && Shares(m, "P2", "FOOD") == 0, "every stock is sold");
            Check(Shares(m, "P2", "BANK") == 5, "BANK deposit is kept");
            var market = m.GetShareMarket();
            Check(market.Single(c => c.companyId == "AI").fills.Any(f => f.playerId == "P2" && f.day == 3 && f.quantity == -6)
                  && market.Single(c => c.companyId == "FOOD").fills.Any(f => f.playerId == "P2" && f.day == 3 && f.quantity == -4), "forced sales are public fills on the snipe day");
            var e = m.SnipesThisTurn(true).Single();
            Check(e.shooterId == "P1" && e.targetId == "P2" && e.day == 3 && e.closedShares == 10 && e.blockedUntilDay == 3 + SnipeRules.BlockDays, "public record");
            m.LockPortfolios(); m.SettleTurn(new RequestContext("S", 1, Protocol.Reveal));
            Check(m.GetSettlementDetail(1).Any(p => p.playerId == "P2"), "turn still settles");
        }

        private static void BuyBlock()
        {
            var m = Live(62);
            m.SetPosition(Ctx("P2"), Order("AI", 5));
            m.SimulateDay();
            Check(m.UseSnipe(Ctx("P1"), "P2").Success, "snipe on day 1");
            Check(m.GetPortfolio("P2").buyBlockedUntilDay == 1 + SnipeRules.BlockDays, "P2's own portfolio shows the block");
            Check(m.GetPortfolio("P3").buyBlockedUntilDay == 0, "others are not blocked");
            Check(m.SetPosition(Ctx("P2"), Order("AI", 1)).ErrorCode == "SNIPE_BLOCKED", "cannot buy right after");
            Check(m.SetPosition(Ctx("P2"), Order("BANK", 3)).Success, "BANK is still allowed");
            Check(m.SetPosition(Ctx("P2"), Order("BANK", 0)).Success, "selling is allowed");
            for (int d = 2; d <= 5; d++) { m.SimulateDay(); Check(m.SetPosition(Ctx("P2"), Order("BIO", 1)).ErrorCode == "SNIPE_BLOCKED", "still blocked on day " + d); }
            m.SimulateDay(); // day 6 = 1 + 5
            Check(m.GetPortfolio("P2").buyBlockedUntilDay == 0 && m.SetPosition(Ctx("P2"), Order("BIO", 1)).Success, "buying works again after five days");
            var s = new PublicState { stockSystem = true, phase = Protocol.Investment, turn = 1, snipes = m.SnipesThisTurn(true) };
            Check(SnipeRules.BlockedDaysLeft(s, "P2", 3) == 3 && SnipeRules.BlockedDaysLeft(s, "P2", 6) == 0 && SnipeRules.BlockedDaysLeft(s, "P3", 3) == 0, "client counts days left");
            // 다음 턴에는 금지가 남지 않는다.
            m.LockPortfolios(); m.SettleTurn(new RequestContext("S", 1, Protocol.Reveal));
            var n = Live(63);
            n.SimulateDay(); n.UseSnipe(Ctx("P1"), "P2");
            n.LockPortfolios(); n.SettleTurn(new RequestContext("S", 1, Protocol.Reveal));
            n.BeginTurn(new RequestContext("S", 2, Protocol.Info), Players); n.BeginLiveTrading();
            Check(n.SetPosition(Ctx("P2", 2), Order("AI", 1)).Success, "block does not carry into the next turn");
        }

        private static void Limits()
        {
            var m = Live(64);
            Check(m.UseSnipe(Ctx("P2"), "P1").ErrorCode == "SNIPE_UNAVAILABLE", "needs the augment");
            Check(m.UseSnipe(Ctx("P1"), "P1").ErrorCode == "SNIPE_INVALID_TARGET", "cannot snipe yourself");
            Check(m.UseSnipe(Ctx("P1"), "NOPE").ErrorCode == "SNIPE_INVALID_TARGET", "unknown player");
            Check(m.UseSnipe(Ctx("P1"), "P3").Success, "first snipe");
            Check(m.UseSnipe(Ctx("P1"), "P4").ErrorCode == "SNIPE_USED", "only once per turn");
            var s1 = new PublicState { turn = 1, stockSystem = true, phase = Protocol.Investment };
            Check(!SnipeRules.CanUse(s1, m.GetPortfolio("P1")), "client hides it after use");
            m.LockPortfolios(); m.SettleTurn(new RequestContext("S", 1, Protocol.Reveal));
            m.BeginTurn(new RequestContext("S", 2, Protocol.Info), Players); m.BeginLiveTrading();
            Check(m.UseSnipe(Ctx("P1", 2), "P4").Success, "usable again next turn");
            var s2 = new PublicState { turn = 2, stockSystem = true, phase = Protocol.Investment };
            var fresh = new PortfolioState { augments = new[] { SnipeRules.Id } };
            Check(SnipeRules.CanTarget(s2, fresh, "P1", "P2") && !SnipeRules.CanTarget(s2, fresh, "P1", "P1"), "client: others yes, self no");
            s2.swapTurn = true; Check(!SnipeRules.CanUse(s2, fresh), "client hides it in the swap turn");
        }

        // ───────── 반토막! ─────────
        private static MarketService LiveWith(int seed, string augment)
        {
            var m = MarketService.CreateStockSystem(seed);
            m.BeginTurn(new RequestContext("S", 1, Protocol.Info), Players);
            m.BeginLiveTrading();
            OwnedAugments(m, "P1").Add(augment);
            return m;
        }
        /// <summary>AI가 30일 동안 곧게 오르거나 내리는 시장(이번 턴 AI 주가를 바꿔 끼운다).</summary>
        private static MarketService Line(int seed, int amplitudeBps, bool down)
        {
            var m = LiveWith(seed, HalveRules.Id);
            var path = Enumerable.Range(0, 31).Select(d => (down ? -1 : 1) * amplitudeBps * d / 30).ToArray();
            typeof(MarketService).GetMethod("ApplyDrawnMarket", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(m, new object[] { "AI", path, new int[31] });
            return m;
        }
        private static long Profit(MarketService m, string player) => m.GetSettlementDetail(1).Single(p => p.playerId == player).profit;
        private static long Live(MarketService m, string player) => m.GetLiveAssets().Single(a => a.playerId == player).totalAssets - m.GetLiveAssets().Single(a => a.playerId == player).startingAssets;

        private static void HalveCatalog()
        {
            Check(StockRules.Augments.Contains(HalveRules.Id), "in the augment pool");
            Check(StockRules.Name(HalveRules.Id) == "반토막!" && StockRules.Category(HalveRules.Id) == StockRules.AttackCategory, "name and attack category");
            Check(StockRules.Description(HalveRules.Id).Contains("50%") && StockRules.Description(HalveRules.Id).Contains("턴당 1회"), "description");
            Check(HalveRules.Apply(1000, 1) == 500 && HalveRules.Apply(1000, 2) == 250 && HalveRules.Apply(-1000, 1) == -1000 && HalveRules.Apply(1000, 0) == 1000, "apply rule");
        }

        private static void HalveProfit()
        {
            var m = Line(71, 3000, false);
            foreach (var p in new[] { "P2", "P3" }) Check(m.SetPosition(Ctx(p), Order("AI", 10)).Success, "buy");
            for (int d = 0; d < 10; d++) m.SimulateDay();
            long before = Live(m, "P2");
            Check(before > 0 && before == Live(m, "P3"), "P2 and P3 are equal and in profit");
            Check(m.UseHalve(Ctx("P1"), "P2").Success, "P1 halves P2 on day 10");
            Check(Math.Abs(Live(m, "P2") - before / 2) <= 1, "live ranking shows the halved profit at once");
            Check(m.GetPortfolio("P2").halvedHits == 1 && m.GetPortfolio("P3").halvedHits == 0, "portfolio shows the hit");
            while (m.ProcessedDay < 30) m.SimulateDay();
            m.LockPortfolios(); m.SettleTurn(new RequestContext("S", 1, Protocol.Reveal));
            long full = Profit(m, "P3"), cut = Profit(m, "P2");
            Check(full > 0 && Math.Abs(cut - full / 2) <= 2, "settled profit is half (" + cut + " vs " + full + ")");
            var detail = m.GetSettlementDetail(1).Single(p => p.playerId == "P2");
            Check(Math.Abs(detail.companyProfits.Sum(c => c.profit) - detail.profit) <= 2, "company profits add up to the halved total");
            Check(detail.baseProfit == m.GetSettlementDetail(1).Single(p => p.playerId == "P3").baseProfit && detail.augmentBonus < 0, "the cut shows as a negative augment effect");
        }

        private static void HalveLossAndStack()
        {
            var down = Line(72, 3000, true);
            foreach (var p in new[] { "P2", "P3" }) down.SetPosition(Ctx(p), Order("AI", 10));
            down.SimulateDay();
            Check(down.UseHalve(Ctx("P1"), "P2").Success, "halve a loser");
            while (down.ProcessedDay < 30) down.SimulateDay();
            down.LockPortfolios(); down.SettleTurn(new RequestContext("S", 1, Protocol.Reveal));
            Check(Profit(down, "P2") < 0 && Profit(down, "P2") == Profit(down, "P3"), "a loss is left as it is");

            var up = Line(73, 3000, false);
            OwnedAugments(up, "P4").Add(HalveRules.Id);
            foreach (var p in new[] { "P2", "P3" }) up.SetPosition(Ctx(p), Order("AI", 10));
            up.SimulateDay();
            Check(up.UseHalve(Ctx("P1"), "P2").Success && up.UseHalve(Ctx("P4"), "P2").Success, "two players halve P2");
            while (up.ProcessedDay < 30) up.SimulateDay();
            up.LockPortfolios(); up.SettleTurn(new RequestContext("S", 1, Protocol.Reveal));
            Check(Math.Abs(Profit(up, "P2") - Profit(up, "P3") / 4) <= 2, "two hits keep a quarter");
        }

        private static void HalveLimitsAndRoom()
        {
            var m = LiveWith(74, HalveRules.Id);
            Check(m.UseHalve(Ctx("P2"), "P1").ErrorCode == "HALVE_UNAVAILABLE", "needs the augment");
            Check(m.UseSnipe(Ctx("P1"), "P2").ErrorCode == "SNIPE_UNAVAILABLE", "halve does not grant snipe");
            Check(m.UseHalve(Ctx("P1"), "P1").ErrorCode == "HALVE_INVALID_TARGET", "not yourself");
            Check(m.UseHalve(Ctx("P1"), "P3").Success, "first use");
            Check(m.UseHalve(Ctx("P1"), "P4").ErrorCode == "HALVE_USED", "once per turn");
            var e = m.SnipesThisTurn(true).Single();
            Check(e.kind == HalveRules.Id && e.closedShares == 0 && e.blockedUntilDay == 0, "public record is a halve, no block");
            var s = new PublicState { turn = 1, stockSystem = true, phase = Protocol.Investment, snipes = m.SnipesThisTurn(true) };
            Check(HalveRules.HitsThisTurn(s, "P3") == 1 && SnipeRules.BlockedDaysLeft(s, "P3", 0) == 0, "client counts the hit, no buy block");
            Check(m.SetPosition(Ctx("P3"), Order("AI", 1)).Success, "the target can still buy");
            Check(!HalveRules.CanUse(s, m.GetPortfolio("P1")), "client hides it after use");

            var g = new Game(7743);
            g.Until(Protocol.Investment);
            OwnedAugments(g.Market, "P1").Add(HalveRules.Id);
            Check(g.Send(1, HalveRules.Use, new CommandPayload { targetPlayerId = "P2" }).success, "P1 halves P2 by command");
            var snap = g.Room.Snapshot();
            Check(snap.snipes != null && snap.snipes.Length == 1 && snap.snipes[0].kind == HalveRules.Id && snap.snipes[0].targetId == "P2", "everyone sees the halve");
            Check(DtoCopy.Copy(snap).snipes[0].kind == HalveRules.Id, "client copy keeps the kind");
            Check(g.Send(1, HalveRules.Use, new CommandPayload { targetPlayerId = "P3" }).errorCode == "HALVE_USED", "second use refused");
        }

        // ───────── 뒤집기! ─────────
        private static MarketService ReverseLine(int seed, int amplitudeBps, bool down)
        {
            var m = LiveWith(seed, ReverseRules.Id);
            var path = Enumerable.Range(0, 31).Select(d => (down ? -1 : 1) * amplitudeBps * d / 30).ToArray();
            typeof(MarketService).GetMethod("ApplyDrawnMarket", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(m, new object[] { "AI", path, new int[31] });
            return m;
        }

        private static void ReverseCatalog()
        {
            Check(StockRules.Augments.Contains(ReverseRules.Id), "in the augment pool");
            Check(StockRules.Name(ReverseRules.Id) == "뒤집기!" && StockRules.Category(ReverseRules.Id) == StockRules.AttackCategory, "name and attack category");
            Check(StockRules.Description(ReverseRules.Id).Contains("5일") && StockRules.Description(ReverseRules.Id).Contains("결과 화면"), "description");
        }

        private static void ReverseFlips()
        {
            var m = ReverseLine(81, 3000, false); // AI +1%p per day
            foreach (var p in new[] { "P2", "P3" }) Check(m.SetPosition(Ctx(p), Order("AI", 10)).Success, "buy");
            for (int d = 0; d < 10; d++) m.SimulateDay();
            long before = Live(m, "P2");
            Check(before > 0 && before == Live(m, "P3"), "equal profit before the reverse");
            Check(m.UseReverse(Ctx("P1"), "P2").Success, "P1 reverses P2 on day 10");
            var mine = m.GetPortfolio("P1");
            Check(mine.reverseUsedTurn == 1 && mine.reverseTargetId == "P2" && mine.reverseStartDay == 10, "shooter's own portfolio shows the target");
            Check(m.GetPortfolio("P2").reverseTargetId == null && m.GetPortfolio("P3").reverseTargetId == null, "nobody else's portfolio shows it");
            for (int d = 0; d < ReverseRules.Days; d++) m.SimulateDay(); // days 11..15 reversed
            long daily = before / 10;
            Check(Math.Abs(Live(m, "P2") - (before - daily * ReverseRules.Days)) <= 20, "five rising days became five falling days (" + Live(m, "P2") + ")");
            Check(Math.Abs(Live(m, "P3") - (before + daily * ReverseRules.Days)) <= 20, "the other player kept rising");
            m.SimulateDay(); // day 16 normal again
            Check(Math.Abs(Live(m, "P2") - (before - daily * ReverseRules.Days + daily)) <= 20, "day sixteen counts as a gain again");
            var e = m.SnipesThisTurn(true).Single();
            Check(Math.Abs(e.reversedLoss - daily * 2 * ReverseRules.Days) <= 100, "record keeps the lost amount (" + e.reversedLoss + ")");
            Check(m.SnipesThisTurn(false).Length == 0, "public list hides it");
            Check(m.UseReverse(Ctx("P1"), "P3").ErrorCode == "REVERSE_USED", "once per turn");
            Check(m.UseReverse(Ctx("P2"), "P1").ErrorCode == "REVERSE_UNAVAILABLE" && m.UseReverse(Ctx("P1"), "P1").ErrorCode == "REVERSE_USED", "needs augment; used");
            while (m.ProcessedDay < 30) m.SimulateDay();
            m.LockPortfolios(); m.SettleTurn(new RequestContext("S", 1, Protocol.Reveal));
            Check(Math.Abs((Profit(m, "P3") - Profit(m, "P2")) - daily * 2 * ReverseRules.Days) <= 100, "settlement reflects the reversed days");
        }

        private static void ReverseLosses()
        {
            var m = ReverseLine(82, 3000, true);
            foreach (var p in new[] { "P2", "P3" }) m.SetPosition(Ctx(p), Order("AI", 10));
            m.SimulateDay();
            Check(m.UseReverse(Ctx("P1"), "P2").Success, "reverse a loser");
            while (m.ProcessedDay < 30) m.SimulateDay();
            m.LockPortfolios(); m.SettleTurn(new RequestContext("S", 1, Protocol.Reveal));
            Check(Profit(m, "P2") == Profit(m, "P3") && Profit(m, "P2") < 0, "falling days stay losses, never turn into gains");
            Check(m.SnipesThisTurn(true).Single().reversedLoss == 0, "nothing was reversed");
            var fresh = LiveWith(83, ReverseRules.Id);
            Check(fresh.UseReverse(Ctx("P1"), "P1").ErrorCode == "REVERSE_INVALID_TARGET" && fresh.UseReverse(Ctx("P1"), "NOPE").ErrorCode == "REVERSE_INVALID_TARGET", "target rules");
        }

        private static void ReverseSecretRoom()
        {
            var g = new Game(7744);
            g.Until(Protocol.Investment);
            OwnedAugments(g.Market, "P1").Add(ReverseRules.Id);
            g.Room.DrainMessages();
            Check(g.Send(1, ReverseRules.Use, new CommandPayload { targetPlayerId = "P2" }).success, "P1 reverses P2 by command");
            var during = g.Room.Snapshot();
            Check(during.snipes == null || during.snipes.All(e => e.kind != ReverseRules.Id), "nobody sees it during trading");
            var sent = g.Room.DrainMessages();
            Check(!sent.Any(d => d.PlayerId == "P2" && d.Message.type == "PLAYER_VIEW" && !string.IsNullOrEmpty(d.Message.playerView?.portfolio?.reverseTargetId)), "the target's view says nothing");
            Check(sent.Any(d => d.PlayerId == "P1" && d.Message.type == "PLAYER_VIEW" && d.Message.playerView.portfolio.reverseTargetId == "P2"), "the shooter's view shows it");
            Check(g.Send(1, ReverseRules.Use, new CommandPayload { targetPlayerId = "P3" }).errorCode == "REVERSE_USED", "second use refused");
            g.Until(Protocol.Result);
            var after = g.Room.Snapshot();
            Check(after.snipes != null && after.snipes.Any(e => e.kind == ReverseRules.Id && e.shooterId == "P1" && e.targetId == "P2"), "revealed to everyone at the result phase");
            Check(DtoCopy.Copy(after).snipes.Any(e => e.kind == ReverseRules.Id), "client copy keeps it");
        }

        private sealed class Game
        {
            public TestClock Clock = new TestClock();
            public MarketService Market;
            public GameRoom Room;
            private int seq;
            public Game(int seed)
            {
                Market = MarketService.CreateStockSystem(seed);
                Room = new GameRoom("SNP" + seed, Market, new SharedInformationService(Market), Clock, fixedOrderForFixture: true,
                    settings: new GameSettings(5, 6, 2, enableProgressionFeatures: false));
                for (int i = 1; i <= 4; i++) Room.Join("c" + i, "Player " + i);
                for (int i = 1; i <= 4; i++) Send(i, "SET_READY", new CommandPayload { ready = true });
                Check(Send(1, "START_GAME", null).success, "start");
            }
            public CommandResult Send(int p, string type, CommandPayload payload)
                => Room.ProcessCommand("c" + p, new Command { type = type, turn = Room.Snapshot().turn, requestId = "s" + (++seq),
                    developerRevision = Room.Snapshot().developerRevision, payload = payload });
            public void Deadline() { var s = Room.Snapshot(); Clock.Seconds = s.phaseEndsAtServerSeconds; Room.Tick(); }
            public void Until(string phase) { for (int g = 0; g < 50 && Room.Snapshot().phase != phase; g++) Deadline(); }
        }

        private static void RoomCommand()
        {
            var g = new Game(7742);
            g.Until(Protocol.Investment);
            Check(g.Room.Snapshot().phase == Protocol.Investment, "trading starts");
            OwnedAugments(g.Market, "P1").Add(SnipeRules.Id);
            OwnedAugments(g.Market, "P2").Clear(); // 자동 선택된 증강(예: 매도 전용)이 매수를 막지 않게
            Check(g.Send(2, StockRules.Position, new CommandPayload { shareOrders = new[] { Order("AI", 3) } }).success, "P2 buys");
            Check(g.Send(1, SnipeRules.Use, new CommandPayload { targetPlayerId = "P2" }).success, "P1 snipes P2 by command");
            var s = g.Room.Snapshot();
            Check(s.snipes != null && s.snipes.Length == 1 && s.snipes[0].shooterId == "P1" && s.snipes[0].targetId == "P2" && s.snipes[0].closedShares == 3, "everyone sees who sniped whom");
            Check(g.Send(1, SnipeRules.Use, new CommandPayload { targetPlayerId = "P3" }).errorCode == "SNIPE_USED", "second snipe refused");
            Check(g.Send(2, StockRules.Position, new CommandPayload { shareOrders = new[] { Order("AI", 1) } }).errorCode == "SNIPE_BLOCKED", "P2 cannot buy back");
            var copy = DtoCopy.Copy(s);
            Check(copy.snipes != null && copy.snipes.Length == 1 && copy.snipes[0].targetId == "P2" && copy.snipes[0].blockedUntilDay == s.snipes[0].blockedUntilDay, "client copy keeps the record");
            var views = g.Room.DrainMessages().Where(d => d.Message.type == "PLAYER_VIEW").GroupBy(d => d.PlayerId).ToDictionary(x => x.Key, x => x.Last().Message.playerView);
            Check(views["P2"].portfolio.buyBlockedUntilDay > 0 && views["P1"].portfolio.snipeUsedTurn == s.turn, "views carry the block and the used turn");
            Check(DtoCopy.Copy(views["P2"].portfolio).buyBlockedUntilDay == views["P2"].portfolio.buyBlockedUntilDay, "portfolio copy keeps the block");
            while (g.Room.Snapshot().phase != Protocol.Ended) g.Deadline();
            Check(g.Market.GetScoreboard(6)?.gameComplete == true, "game finishes");
        }
    }
}
