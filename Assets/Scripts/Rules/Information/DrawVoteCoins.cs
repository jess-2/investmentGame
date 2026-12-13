using BlackWhale.Shared;

namespace BlackWhale.Rules.Information
{
    /// <summary>[실험] 그리기 턴: 투표 적중 코인 보너스, 공개 힌트 없는 정보 준비.</summary>
    public sealed partial class SharedInformationService : IDrawInformation
    {
        public void GrantBonusCoins(RequestContext context, string playerId, string key, int amount)
        {
            lock (gate)
                if (rooms.TryGetValue(context.RoomId, out var room) && room.Players.Contains(playerId))
                    room.Service.RewardCoins(playerId, context.Turn, key, amount);
        }

        public void PrepareWithoutHints(RequestContext context)
        {
            if (!RandomInformation) return;
            lock (gate)
            {
                var state = Windows(context);
                if (state.RandomPrepared) return;
                // BANK(예금)는 평소처럼 전부 공개, 다른 기업은 공개 날짜 없음.
                AddWindow(context, "BANK", 0, "PUBLIC", 0, true, 31);
                state.RandomPrepared = true;
            }
        }
    }
}
