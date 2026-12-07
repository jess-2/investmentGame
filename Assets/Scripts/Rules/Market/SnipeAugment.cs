using System;
using System.Collections.Generic;
using System.Linq;
using BlackWhale.Shared;

namespace BlackWhale.Rules
{
    /// <summary>증강 "저격!". 규칙은 Shared/SnipeRules.cs 참고.
    /// 강제 정리는 맞은 사람이 직접 전부 판 것(SetPosition 목표 0주)과 똑같이 처리한다:
    /// 지금까지의 손익·다른 증강 보너스는 확정되고, 그 기업 보유 기록은 새로 시작한다.</summary>
    public sealed partial class MarketService : ISnipeMarket
    {
        private readonly Dictionary<string, int> snipeUsedTurn = new Dictionary<string, int>();
        private readonly Dictionary<string, int> halveUsedTurn = new Dictionary<string, int>();
        private readonly Dictionary<string, int> reverseUsedTurn = new Dictionary<string, int>();
        private readonly Dictionary<string, (int Turn, int Until)> snipeBlocks = new Dictionary<string, (int, int)>();
        private readonly List<(int Turn, SnipeEvent Event)> snipeLog = new List<(int, SnipeEvent)>();
        private int snipeSeq;

        public SnipeEvent[] SnipesThisTurn(bool includeSecret) => StockEnabled
            ? snipeLog.Where(e => e.Turn == turn && turn > 0 && (includeSecret || e.Event.kind != ReverseRules.Id))
                .Select(e => CopySnipe(e.Event)).ToArray()
            : Array.Empty<SnipeEvent>();

        private static SnipeEvent CopySnipe(SnipeEvent e) => new SnipeEvent { kind = e.kind, shooterId = e.shooterId, targetId = e.targetId,
            day = e.day, closedShares = e.closedShares, blockedUntilDay = e.blockedUntilDay, order = e.order, reversedLoss = e.reversedLoss };

        /// <summary>이 계좌가 지금 저격 때문에 BANK 외 매수가 막혀 있는지.</summary>
        private bool SnipeBuyBlocked(string player)
            => snipeBlocks.TryGetValue(player, out var b) && b.Turn == turn && ProcessedDay < b.Until;

        public RuleResult UseSnipe(RequestContext context, string targetPlayerId)
        {
            string error = CheckContext(context, Protocol.Investment);
            if (error != "") return new RuleResult(error);
            if (!StockEnabled || !liveTrading || allLocked || ProcessedDay >= 30) return new RuleResult("ORDER_LOCKED");
            if (SwapActive) return new RuleResult("SNIPE_SWAP");
            if (!stockPlayers.TryGetValue(context.PlayerId, out var shooter) || !shooter.Augments.Contains(SnipeRules.Id)) return new RuleResult("SNIPE_UNAVAILABLE");
            if (snipeUsedTurn.TryGetValue(context.PlayerId, out int used) && used == turn) return new RuleResult("SNIPE_USED");
            if (string.IsNullOrEmpty(targetPlayerId) || targetPlayerId == context.PlayerId || !stockPlayers.TryGetValue(targetPlayerId, out var target))
                return new RuleResult("SNIPE_INVALID_TARGET");

            int closed = 0;
            foreach (string company in InvestmentRules.CompanyIds)
            {
                if (company == "BANK") continue;
                int current = target.Shares[company];
                if (current == 0) continue;
                RealizeAugmentBonus(target, targetPlayerId, company);
                foreach (var slot in target.Slots.Where(s => s.Claim == company))
                {
                    slot.Active = false; slot.Claim = null; slot.IsShort = false;
                    slot.BoughtDay = -1; slot.EntryBps = 0; slot.Plan = Array.Empty<Interval>();
                }
                target.Shares[company] = 0;
                if (current > 0) target.AugmentSoldCompanies.Add(company);
                target.Streak[company] = 0;
                ResetAugmentHoldingSession(target, company);
                fills[company].Add(new StockFill { playerId = targetPlayerId, day = ProcessedDay, quantity = -current });
                closed += Math.Abs(current);
            }
            int until = Math.Min(31, ProcessedDay + SnipeRules.BlockDays);
            if (!snipeBlocks.TryGetValue(targetPlayerId, out var old) || old.Turn != turn || old.Until < until)
                snipeBlocks[targetPlayerId] = (turn, until);
            snipeUsedTurn[context.PlayerId] = turn;
            snipeLog.Add((turn, new SnipeEvent { shooterId = context.PlayerId, targetId = targetPlayerId, day = ProcessedDay,
                closedShares = closed, blockedUntilDay = until, order = ++snipeSeq }));
            return new RuleResult();
        }

        /// <summary>반토막!: 이번 턴에 이 계좌가 맞은 횟수(정산·실시간 평가액에서 플러스 수익을 그만큼 절반씩 줄인다).</summary>
        private int HalveHits(string player)
            => StockEnabled && turn > 0 ? snipeLog.Count(e => e.Turn == turn && e.Event.kind == HalveRules.Id && e.Event.targetId == player) : 0;

        public RuleResult UseHalve(RequestContext context, string targetPlayerId)
        {
            string error = CheckContext(context, Protocol.Investment);
            if (error != "") return new RuleResult(error);
            if (!StockEnabled || !liveTrading || allLocked || ProcessedDay >= 30) return new RuleResult("ORDER_LOCKED");
            if (SwapActive) return new RuleResult("HALVE_SWAP");
            if (!stockPlayers.TryGetValue(context.PlayerId, out var shooter) || !shooter.Augments.Contains(HalveRules.Id)) return new RuleResult("HALVE_UNAVAILABLE");
            if (halveUsedTurn.TryGetValue(context.PlayerId, out int used) && used == turn) return new RuleResult("HALVE_USED");
            if (string.IsNullOrEmpty(targetPlayerId) || targetPlayerId == context.PlayerId || !stockPlayers.ContainsKey(targetPlayerId))
                return new RuleResult("HALVE_INVALID_TARGET");
            halveUsedTurn[context.PlayerId] = turn;
            snipeLog.Add((turn, new SnipeEvent { kind = HalveRules.Id, shooterId = context.PlayerId, targetId = targetPlayerId, day = ProcessedDay, order = ++snipeSeq }));
            return new RuleResult();
        }

        public RuleResult UseReverse(RequestContext context, string targetPlayerId)
        {
            string error = CheckContext(context, Protocol.Investment);
            if (error != "") return new RuleResult(error);
            if (!StockEnabled || !liveTrading || allLocked || ProcessedDay >= 30) return new RuleResult("ORDER_LOCKED");
            if (SwapActive) return new RuleResult("REVERSE_SWAP");
            if (!stockPlayers.TryGetValue(context.PlayerId, out var shooter) || !shooter.Augments.Contains(ReverseRules.Id)) return new RuleResult("REVERSE_UNAVAILABLE");
            if (reverseUsedTurn.TryGetValue(context.PlayerId, out int used) && used == turn) return new RuleResult("REVERSE_USED");
            if (string.IsNullOrEmpty(targetPlayerId) || targetPlayerId == context.PlayerId || !stockPlayers.ContainsKey(targetPlayerId))
                return new RuleResult("REVERSE_INVALID_TARGET");
            reverseUsedTurn[context.PlayerId] = turn;
            snipeLog.Add((turn, new SnipeEvent { kind = ReverseRules.Id, shooterId = context.PlayerId, targetId = targetPlayerId, day = ProcessedDay, order = ++snipeSeq }));
            return new RuleResult();
        }

        /// <summary>뒤집기!: 이 계좌가 이 일차에 뒤집기 영향을 받는 기록들(쏜 다음 날부터 Days일). 여러 명이 겹쳐 걸어도 한 번만 뒤집힌다.</summary>
        private SnipeEvent[] ActiveReversals(string player, int day)
            => !StockEnabled || turn <= 0 ? Array.Empty<SnipeEvent>()
                : snipeLog.Where(e => e.Turn == turn && e.Event.kind == ReverseRules.Id && e.Event.targetId == player
                    && e.Event.day < day && day <= e.Event.day + ReverseRules.Days).Select(e => e.Event).ToArray();

        /// <summary>SimulateDay의 칸마다: 뒤집기 중인 날 수익(+)이면 같은 크기의 손실(-)로 바꾼다. 손실은 그대로.
        /// 줄어든 몫(2×수익)을 금액으로 바꿔, 그날 걸려 있는 뒤집기 기록에 나눠 적는다(결과 단계 공개용).</summary>
        private decimal ApplyReversal(string player, int day, decimal change)
        {
            if (change <= 0m) return change;
            var active = ActiveReversals(player, day);
            if (active.Length == 0) return change;
            long investable = turnStartAssets.TryGetValue(player, out var start) ? start : 0;
            long lost = (long)Math.Round(investable * 2m * change / StockRules.Slots, MidpointRounding.AwayFromZero);
            foreach (var e in active) e.reversedLoss += lost / active.Length;
            return -change;
        }

        private void DecorateSnipePortfolio(string player, PortfolioState state)
        {
            if (reverseUsedTurn.TryGetValue(player, out int reversed))
            {
                state.reverseUsedTurn = reversed;
                var mine = snipeLog.LastOrDefault(e => e.Turn == turn && e.Event.kind == ReverseRules.Id && e.Event.shooterId == player).Event;
                if (reversed == turn && mine != null) { state.reverseTargetId = mine.targetId; state.reverseStartDay = mine.day; }
            }
            if (halveUsedTurn.TryGetValue(player, out int halved)) state.halveUsedTurn = halved;
            state.halvedHits = HalveHits(player);
            if (snipeUsedTurn.TryGetValue(player, out int used)) state.snipeUsedTurn = used;
            if (snipeBlocks.TryGetValue(player, out var b) && b.Turn == turn && ProcessedDay < b.Until) state.buyBlockedUntilDay = b.Until;
        }

        private Action CaptureSnipeState()
        {
            var used = new Dictionary<string, int>(snipeUsedTurn);
            var halved = new Dictionary<string, int>(halveUsedTurn);
            var reversedUsed = new Dictionary<string, int>(reverseUsedTurn);
            var blocks = new Dictionary<string, (int, int)>(snipeBlocks);
            var log = snipeLog.Select(e => (e.Turn, CopySnipe(e.Event))).ToList();
            int seq = snipeSeq;
            return () =>
            {
                snipeUsedTurn.Clear(); foreach (var v in used) snipeUsedTurn[v.Key] = v.Value;
                halveUsedTurn.Clear(); foreach (var v in halved) halveUsedTurn[v.Key] = v.Value;
                reverseUsedTurn.Clear(); foreach (var v in reversedUsed) reverseUsedTurn[v.Key] = v.Value;
                snipeBlocks.Clear(); foreach (var v in blocks) snipeBlocks[v.Key] = v.Value;
                snipeLog.Clear(); snipeLog.AddRange(log.Select(e => (e.Item1, CopySnipe(e.Item2))));
                snipeSeq = seq;
            };
        }
    }
}
