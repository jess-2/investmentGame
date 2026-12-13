using System.Linq;
using BlackWhale.Shared;

namespace BlackWhale.Flow
{
    /// <summary>
    /// [실험] 그래프 그리기 턴 진행(A). 규칙은 <see cref="DrawRules"/>, 주가 적용은 시장(B)의 <see cref="IDrawMarket"/>.
    /// 그리기 턴: (증강 선택) → 그래프 그리기 → 그림 투표 → 정보 탐색 → 실시간 매매 → 시장 공개(정답 발표) → 결과
    /// </summary>
    public sealed partial class GameRoom
    {
        private IDrawMarket Draw => market as IDrawMarket;
        private bool DrawTurnActive => StockMode && Draw?.DrawingTurn == true;

        /// <summary>턴 시작 직후(시장이 새 턴을 연 다음) 호출. 그리기 턴이면 그림을 받기 시작한다.</summary>
        private void BeginDrawTurn()
        {
            if (StockMode && Draw != null && DrawRules.IsDrawTurn(turn)) Draw.BeginDrawing();
        }

        /// <summary>정보 탐색으로 가는 길목. 그리기 턴이면 아직 안 한 단계(그리기 → 투표)부터.</summary>
        private void EnterInfoOrDraw(double now)
        {
            if (DrawTurnActive && !Draw.DrawingClosed) Enter(DrawRules.Phase, now, DrawRules.Seconds);
            else if (DrawTurnActive && !Draw.DrawingApplied) Enter(DrawRules.VotePhase, now, DrawRules.VoteSeconds);
            else Enter(Protocol.Info, now, settings.InfoSeconds);
        }

        /// <summary>그리기 마감: 못 그린 사람은 자동 그림 → 그림 4장 공개 → 투표.</summary>
        private void CompleteDrawPhase(double now)
        {
            Draw.CloseDrawing();
            Enter(DrawRules.VotePhase, now, DrawRules.VoteSeconds);
            SendAllViews();
        }

        /// <summary>투표 마감: 당선 그림·기업 추첨 → 주가 적용 → 적중 코인 → 정보 탐색.</summary>
        private void CompleteVotePhase(double now)
        {
            var hits = Draw.CompleteVote();
            if (information is IDrawInformation bonus)
                foreach (var id in hits) bonus.GrantBonusCoins(Context(), id, "draw-vote-hit", DrawRules.VoteBonusCoins);
            Enter(Protocol.Info, now, settings.InfoSeconds);
            SendAllViews();
        }

        private CommandResult ExecuteDrawCommand(string player, Command command, double now)
        {
            if (!DrawTurnActive) return CommandResult.Fail(command, "WRONG_PHASE");
            if (phase == DrawRules.Phase && command.type == DrawRules.Submit)
            {
                var points = command.payload?.drawing;
                if (points == null) return CommandResult.Fail(command, "INVALID_REQUEST");
                var result = Draw.SubmitDrawing(Context(player, command.requestId), points);
                if (!result.Success) return CommandResult.Fail(command, result.ErrorCode);
                if (Draw.AllDrawingsSubmitted) CompleteDrawPhase(now);
                else { PublishState(); SendView(player); }
                return Success(command);
            }
            if (phase == DrawRules.VotePhase && command.type == DrawRules.Vote)
            {
                var label = command.payload?.drawLabel;
                if (string.IsNullOrEmpty(label)) return CommandResult.Fail(command, "INVALID_REQUEST");
                var result = Draw.VoteDrawing(Context(player, command.requestId), label);
                if (!result.Success) return CommandResult.Fail(command, result.ErrorCode);
                if (Draw.AllVoted) CompleteVotePhase(now);
                else { PublishState(); SendView(player); }
                return Success(command);
            }
            return CommandResult.Fail(command, "WRONG_PHASE");
        }

        private DrawTurnState DrawState()
        {
            if (!DrawTurnActive) return new DrawTurnState { active = false, submittedIds = new string[0], votedIds = new string[0], cards = new DrawingCard[0], votes = new DrawVote[0], voteCounts = new int[0] };
            bool revealed = Draw.DrawingApplied && (phase == Protocol.Reveal || phase == Protocol.Result);
            return new DrawTurnState {
                active = true, revealed = revealed,
                submittedIds = Draw.DrawingSubmitters, votedIds = Draw.Voters, voteCounts = Draw.VoteCounts, noHints = true,
                cards = phase == DrawRules.Phase ? new DrawingCard[0] : Draw.DrawingCards,
                winnerLabel = Draw.WinnerLabel, winnerVotes = Draw.WinnerVotes, amplifyPercent = Draw.AmplifyPercent,
                votes = revealed ? Draw.Votes : new DrawVote[0],
                authorId = revealed ? Draw.DrawAuthor : null, companyId = revealed ? Draw.DrawCompany : null,
                authorLabel = revealed ? Draw.DrawAuthorLabel : null,
                authorDrawing = revealed ? Draw.OwnDrawing(Draw.DrawAuthor) : null };
        }

        /// <summary>내 그림은 나에게만. 그리기·투표 단계에는 아직 바뀌기 전 주가가 새지 않게 차트 정보를 비운다.</summary>
        private void DecorateDrawView(string player, PlayerView view)
        {
            if (!DrawTurnActive || view == null) return;
            view.drawing = Draw.OwnDrawing(player);
            view.drawOwnLabel = Draw.OwnDrawingLabel(player);
            view.drawVote = Draw.Votes.FirstOrDefault(v => v.playerId == player)?.label;
            if ((phase != DrawRules.Phase && phase != DrawRules.VotePhase) || view.companies == null) return;
            foreach (var company in view.companies.Where(c => c != null))
            {
                company.visibleWindows = new VisibleInformationWindow[0];
                company.visibleBundles = new VisibleBundle[0];
            }
        }

        /// <summary>그리기 턴은 공개 힌트 날짜 없이 시작한다(정보 구매만).</summary>
        private void PrepareTurnInformation()
        {
            if (DrawTurnActive && information is IDrawInformation drawInfo) drawInfo.PrepareWithoutHints(Context());
            else WindowInfo.PrepareRandomInformation(Context());
        }

        private static bool IsDrawCommand(string type) => type == DrawRules.Submit || type == DrawRules.Vote;

        /// <summary>녹화용 시작 턴: 그리기 미리 보기가 켜져 있으면 그쪽, 아니면 교환 미리 보기.</summary>
        private static int PreviewStartTurn => DrawRules.StartTurn > 1 ? DrawRules.StartTurn : SwapRules.StartTurn;
    }
}
