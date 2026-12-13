using System;
using System.Collections.Generic;
using System.Linq;
using BlackWhale.Shared;

namespace BlackWhale.Rules
{
    /// <summary>[실험] 증강 "풀베팅 (위험)". 규칙은 Shared/LeverageRules.cs 참고.
    /// 원래 수익(Gain)은 그대로 두고 레버리지로 더 붙는 몫(Extra)만 따로 모은다.
    /// 그래서 장기 투자의 힘·위험 분산 같은 다른 증강 계산은 바뀌지 않는다.</summary>
    public sealed partial class MarketService : ILeverageMarket
    {
        private sealed class LeverageState
        {
            public int Uses;
            public int Turn, StartDay, LiquidatedDay;
            public int Order, LiquidatedOrder;
            public string Company;
            public decimal Return, Extra; // Return: 1주 기준 누적 수익률(4배 적용), Extra: 정산에 더할 추가 손익(칸 합계)
            public bool Liquidated;
            public LeverageState Clone() => (LeverageState)MemberwiseClone();
        }
        private readonly Dictionary<string, LeverageState> leverage = new Dictionary<string, LeverageState>();
        private int leverageSeq;

        private void ResetLeverage(string player) => leverage.Remove(player);

        private LeverageState ActiveLeverage(string player)
            => leverage.TryGetValue(player, out var l) && l.Turn == turn && turn > 0 ? l : null;

        public int LeveragedThisTurn => StockEnabled ? leverage.Values.Count(l => l.Turn == turn && turn > 0) : 0;
        public int LiquidatedThisTurn => StockEnabled ? leverage.Values.Count(l => l.Turn == turn && turn > 0 && l.Liquidated) : 0;
        public string[] LeveragedCompaniesThisTurn => StockEnabled
            ? leverage.Values.Where(l => l.Turn == turn && turn > 0).OrderBy(l => l.Order).Select(l => l.Company).ToArray()
            : Array.Empty<string>();
        public string[] LiquidatedCompaniesThisTurn => StockEnabled
            ? leverage.Values.Where(l => l.Turn == turn && turn > 0 && l.Liquidated).OrderBy(l => l.LiquidatedOrder).Select(l => l.Company).ToArray()
            : Array.Empty<string>();

        public RuleResult UseLeverage(RequestContext context, string company)
        {
            string error = CheckContext(context, Protocol.Investment);
            if (error != "") return new RuleResult(error);
            if (!StockEnabled || !liveTrading || allLocked || ProcessedDay >= 30) return new RuleResult("ORDER_LOCKED");
            if (SwapActive) return new RuleResult("LEVERAGE_SWAP");
            if (!stockPlayers.TryGetValue(context.PlayerId, out var p) || !p.Augments.Contains(LeverageRules.Id)) return new RuleResult("LEVERAGE_UNAVAILABLE");
            if (leverage.TryGetValue(context.PlayerId, out var existing) && (existing.Uses >= LeverageRules.MaxUses || existing.Turn == turn))
                return new RuleResult("LEVERAGE_USED");
            if (company == null || !InvestmentRules.CompanyIds.Contains(company)) return new RuleResult("INVALID_COMPANY");
            int prevUses = existing?.Uses ?? 0;
            leverage[context.PlayerId] = new LeverageState { Uses = prevUses + 1, Turn = turn, Company = company, StartDay = ProcessedDay, Order = ++leverageSeq };
            return new RuleResult();
        }

        /// <summary>SimulateDay의 칸마다: 레버리지 기업이면 그 칸의 하루 등락만큼 추가 배수(×3)를 더해 총 4배를 만든다.</summary>
        private bool AddLeverageSlot(string player, string company, decimal change)
        {
            var l = ActiveLeverage(player);
            if (l == null || l.Liquidated || company != l.Company) return false;
            l.Extra += change * (LeverageRules.Multiplier - 1);
            return true;
        }

        /// <summary>SimulateDay의 하루 끝: 레버리지 기업을 들고 있었으면 누적 수익률을 갱신하고, -40% 이하면 강제 청산한다.</summary>
        private void CloseLeverageDay(string player, StockPlayer p, int day, decimal heldChange, bool held)
        {
            var l = ActiveLeverage(player);
            if (l == null || l.Liquidated || !held) return;
            l.Return += heldChange * LeverageRules.Multiplier;
            if (l.Return * 10000m > LeverageRules.LiquidationBps) return;
            l.Liquidated = true; l.LiquidatedDay = day; l.LiquidatedOrder = ++leverageSeq;
            // 직접 전부 판 것과 똑같이 처리(다른 증강 보너스 확정, 보유 기록 초기화)
            if (p.Shares[l.Company] != 0) RealizeAugmentBonus(p, player, l.Company);
            int sold = 0;
            foreach (var slot in p.Slots.Where(s => s.Claim == l.Company)) { slot.Claim = null; slot.Active = false; slot.IsShort = false; slot.Plan = Array.Empty<Interval>(); sold++; }
            p.Shares[l.Company] = 0; p.Streak[l.Company] = 0;
            if (sold > 0) p.AugmentSoldCompanies.Add(l.Company);
            ResetAugmentHoldingSession(p, l.Company);
            if (sold > 0) fills[l.Company].Add(new StockFill { playerId = player, day = day, quantity = -sold });
        }

        private decimal LeverageExtra(string player, string company)
            => ActiveLeverage(player) is LeverageState l && l.Company == company ? l.Extra : 0m;

        private decimal CappedLeverageExtra(string player, string company, int maxQty, decimal baseGain)
        {
            decimal extra = LeverageExtra(player, company);
            if (extra == 0m || maxQty <= 0) return extra;
            decimal floor = -maxQty; // 해당 기업 배분금의 -100%를 초과해 손실이 커지지 않도록 하한 고정
            if (baseGain + extra < floor)
                extra = Math.Min(0m, floor - baseGain);
            return extra;
        }

        private void DecorateLeveragePortfolio(string player, PortfolioState state)
        {
            if (!leverage.TryGetValue(player, out var l)) return;
            state.leverageUses = l.Uses;
            state.leverageTurn = l.Turn;
            if (l.Turn != turn) return; // 지난 턴에 썼고 이번 턴은 아직 미사용
            state.leverageCompany = l.Company; state.leverageStartDay = l.StartDay;
            state.leverageReturnBps = (int)Math.Round(l.Return * 10000m); state.leverageLiquidated = l.Liquidated;
        }

        private Action CaptureLeverageState()
        {
            var saved = leverage.ToDictionary(v => v.Key, v => v.Value.Clone());
            int savedSeq = leverageSeq;
            return () => { leverage.Clear(); foreach (var v in saved) leverage[v.Key] = v.Value.Clone(); leverageSeq = savedSeq; };
        }
    }
}
