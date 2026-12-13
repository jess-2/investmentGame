using System;

namespace BlackWhale.Shared
{
    /// <summary>
    /// 증강 "저격!" (공격): 실시간 매매 중 왼쪽 전광판에서 다른 플레이어 1명을 골라 쏜다.
    /// 맞은 사람은 BANK를 뺀 모든 보유 주식(매수·매도 포지션 모두)이 그 순간 공개된 종가로 강제 정리되고,
    /// 그 뒤 BlockDays일 동안 BANK 말고는 새로 사거나(매수) 늘릴 수 없다. 파는 것은 언제든 된다.
    /// 턴마다 1번 쓸 수 있다. 교환 턴에는 남의 계좌를 조종 중이라 쓸 수 없다.
    /// 누가 누구를 쐈는지는 모두에게 공개된다(전광판 연출).
    /// </summary>
    public static class SnipeRules
    {
        public const string Id = "SNIPE";
        public const string Use = "USE_SNIPE";
        public const int BlockDays = 5;

        /// <summary>이번 턴에 이 계좌가 저격할 수 있는지(전광판 클릭 가능 표시용).</summary>
        public static bool CanUse(PublicState s, PortfolioState p)
            => s != null && p != null && s.stockSystem && s.phase == Protocol.Investment && !s.swapTurn && !s.paused
               && p.augments != null && Array.IndexOf(p.augments, Id) >= 0
               && p.snipeUsedTurn != s.turn && p.processedDay < 30;

        public static bool CanTarget(PublicState s, PortfolioState p, string self, string target)
            => CanUse(s, p) && !string.IsNullOrEmpty(target) && target != self;

        /// <summary>이번 턴 공개된 저격 기록 중, 이 플레이어가 지금(processedDay) 매수 금지 중이면 남은 일수, 아니면 0.</summary>
        public static int BlockedDaysLeft(PublicState s, string player, int processedDay)
        {
            if (s?.snipes == null || string.IsNullOrEmpty(player)) return 0;
            int until = 0;
            foreach (var e in s.snipes) if (e != null && e.kind == SnipeRules.Id && e.targetId == player && e.blockedUntilDay > until) until = e.blockedUntilDay;
            return Math.Max(0, until - processedDay);
        }
    }

    /// <summary>
    /// 증강 "반토막!" (공격, 저격류): 실시간 매매 중 왼쪽 전광판에서 다른 플레이어 1명을 골라(두 번 클릭) 쏜다.
    /// 맞은 사람은 이번 턴 수익이 플러스로 끝나면 그 수익이 절반(50%)으로 줄어든다. 손실이면 그대로다.
    /// 실시간 순위(평가액)에도 바로 반영된다. 여러 번 맞으면 그만큼 또 절반이 된다(2번 = 25%).
    /// 턴마다 1번 쓸 수 있고, 교환 턴에는 쓸 수 없다. 누가 누구를 쐈는지는 모두에게 공개된다.
    /// </summary>
    public static class HalveRules
    {
        public const string Id = "HALVE";
        public const string Use = "USE_HALVE";
        public const int KeepPercent = 50;

        public static bool CanUse(PublicState s, PortfolioState p)
            => s != null && p != null && s.stockSystem && s.phase == Protocol.Investment && !s.swapTurn && !s.paused
               && p.augments != null && Array.IndexOf(p.augments, Id) >= 0
               && p.halveUsedTurn != s.turn && p.processedDay < 30;

        public static bool CanTarget(PublicState s, PortfolioState p, string self, string target)
            => CanUse(s, p) && !string.IsNullOrEmpty(target) && target != self;

        /// <summary>이번 턴 공개 기록 중 이 플레이어가 반토막을 맞은 횟수.</summary>
        public static int HitsThisTurn(PublicState s, string player)
        {
            if (s?.snipes == null || string.IsNullOrEmpty(player)) return 0;
            int n = 0;
            foreach (var e in s.snipes) if (e != null && e.kind == Id && e.targetId == player) n++;
            return n;
        }

        /// <summary>플러스 수익에만 적용: 맞은 횟수만큼 절반씩 줄인다.</summary>
        public static long Apply(long profit, int hits)
        {
            if (profit <= 0 || hits <= 0) return profit;
            decimal kept = profit;
            for (int i = 0; i < hits; i++) kept = kept * KeepPercent / 100m;
            return (long)Math.Round(kept, MidpointRounding.AwayFromZero);
        }
    }

    /// <summary>
    /// 증강 "뒤집기!" (공격, 저격류, 비밀): 실시간 매매 중 왼쪽 전광판에서 다른 플레이어 1명을 골라(두 번 클릭) 쏜다.
    /// 쏜 다음 날부터 Days일 동안, 맞은 사람이 들고 있는 종목이 그날 '벌어 줄' 등락(수익)이 같은 크기의 손실로 뒤집힌다.
    /// 원래 손실인 날은 그대로 손실이다(손실이 수익으로 바뀌지는 않는다).
    /// 쏜 사람 말고는 아무도 모른다(맞은 사람도 모름). 결과 단계(정산)가 되면 모두에게 공개된다.
    /// 턴마다 1번 쓸 수 있고, 교환 턴에는 쓸 수 없다.
    /// </summary>
    public static class ReverseRules
    {
        public const string Id = "REVERSE";
        public const string Use = "USE_REVERSE";
        public const int Days = 5;

        public static bool CanUse(PublicState s, PortfolioState p)
            => s != null && p != null && s.stockSystem && s.phase == Protocol.Investment && !s.swapTurn && !s.paused
               && p.augments != null && Array.IndexOf(p.augments, Id) >= 0
               && p.reverseUsedTurn != s.turn && p.processedDay < 30;

        public static bool CanTarget(PublicState s, PortfolioState p, string self, string target)
            => CanUse(s, p) && !string.IsNullOrEmpty(target) && target != self;

        /// <summary>쏜 사람 화면용: 이 대상에게 건 뒤집기가 지금(processedDay) 며칠 남았는지(0 = 끝났거나 없음).</summary>
        public static int DaysLeft(PortfolioState mine, PublicState s, string target)
        {
            if (mine == null || s == null || mine.reverseUsedTurn != s.turn || mine.reverseTargetId != target) return 0;
            return Math.Max(0, mine.reverseStartDay + Days - mine.processedDay);
        }

        /// <summary>결과 단계에서 정산과 함께 공개되는 단계인지(그 전에는 뒤집기 기록을 모두에게 숨긴다).</summary>
        public static bool Revealed(string phase) => phase == Protocol.Result || phase == Protocol.Ended;
    }

    /// <summary>저격류 공격 한 번의 공개 기록. kind = SNIPE(저격!) 또는 HALVE(반토막!), day = 쏜 시점의 공개 일차,
    /// closedShares = 강제 정리된 주식 수(BANK 제외, 저격만), blockedUntilDay = 이 일차가 공개될 때부터 다시 매수할 수 있다(저격만).</summary>
    [Serializable] public sealed class SnipeEvent
    {
        public string kind = SnipeRules.Id;
        public string shooterId, targetId;
        public int day, closedShares, blockedUntilDay, order;
        /// <summary>뒤집기!: 손실로 뒤집힌 수익 때문에 줄어든 금액(원, 양수). 결과 단계에서만 공개된다.</summary>
        public long reversedLoss;
    }

    public interface ISnipeMarket
    {
        RuleResult UseSnipe(RequestContext context, string targetPlayerId);
        RuleResult UseHalve(RequestContext context, string targetPlayerId);
        RuleResult UseReverse(RequestContext context, string targetPlayerId);
        /// <summary>이번 턴에 일어난 저격류 공격(쏜 순서대로). includeSecret = false면 뒤집기!(비밀)는 뺀다.</summary>
        SnipeEvent[] SnipesThisTurn(bool includeSecret);
    }
}
