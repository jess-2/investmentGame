using System;
using System.Collections.Generic;
using System.Linq;
using BlackWhale.Shared;

namespace BlackWhale.Rules
{
    /// <summary>
    /// [실험] 그래프 그리기 턴. 규칙과 조정값은 <see cref="DrawRules"/> 참고.
    /// 그림을 모으고(그리기) → 투표로 1장을 뽑아(투표) → 6개 기업 중 1곳(BANK 제외)의 이번 턴 주가를 그 그림으로 바꾼다.
    /// 바꾸는 시점은 정보 탐색 전이라 공개 날짜·정보 구매·실시간 매매·정산이 모두 바뀐 주가를 그대로 쓴다.
    /// </summary>
    public sealed partial class MarketService : IDrawMarket
    {
        private readonly Dictionary<string, int[]> drawings = new Dictionary<string, int[]>();
        private readonly HashSet<string> drawnByHand = new HashSet<string>();
        private readonly Dictionary<string, string> drawVotes = new Dictionary<string, string>(); // 투표한 사람 → 카드 이름(A~D)
        private string[] drawOrder = new string[0]; // 공개 카드 순서(A, B, C, D) = 이 순서의 플레이어 그림
        private string drawAuthor, drawCompany;
        private int drawWinnerVotes, drawAmplify = 100;
        private bool drawingTurn, drawingClosed, drawingApplied;

        public bool DrawingTurn => drawingTurn;
        public bool DrawingClosed => drawingClosed;
        public bool DrawingApplied => drawingApplied;

        private void ClearDrawing()
        {
            drawings.Clear(); drawnByHand.Clear(); drawVotes.Clear(); drawOrder = new string[0];
            drawAuthor = drawCompany = null; drawWinnerVotes = 0; drawAmplify = 100;
            drawingTurn = drawingClosed = drawingApplied = false;
        }

        public void BeginDrawing()
        {
            ClearDrawing();
            drawingTurn = true;
        }

        public RuleResult SubmitDrawing(RequestContext context, int[] points)
        {
            string error = CheckContext(context, DrawRules.Phase);
            if (error != "") return new RuleResult(error);
            if (!drawingTurn || drawingClosed) return new RuleResult(ErrorCodes.WrongPhase);
            if (!DrawRules.IsValid(points)) return new RuleResult("INVALID_DRAWING");
            // 마감 전에는 다시 그려서 바꿀 수 있다.
            drawings[context.PlayerId] = (int[])points.Clone();
            drawnByHand.Add(context.PlayerId);
            return new RuleResult();
        }

        public bool AllDrawingsSubmitted => drawingTurn && players.All(drawnByHand.Contains);
        public string[] DrawingSubmitters => players.Where(drawnByHand.Contains).ToArray();

        private Random DrawRandom(int salt) => new Random(unchecked(stockSeed * 31 + turn * 92821 + salt));

        public void CloseDrawing()
        {
            if (!drawingTurn || drawingClosed) return;
            for (int i = 0; i < players.Length; i++)
                if (!drawings.ContainsKey(players[i]))
                    drawings[players[i]] = DrawRules.AutoDrawing(unchecked(stockSeed ^ turn * 7349 ^ (i + 1) * 104729));
            // 카드 순서는 섞는다: 자리 순서로 누가 그렸는지 알 수 없게.
            var random = DrawRandom(17);
            drawOrder = players.OrderBy(id => random.Next()).ToArray();
            drawingClosed = true;
        }

        private string LabelOf(string player)
        {
            int i = Array.IndexOf(drawOrder, player);
            return i < 0 ? null : DrawRules.Labels[i % DrawRules.Labels.Length];
        }
        private string AuthorOf(string label)
        {
            int i = Array.IndexOf(DrawRules.Labels, label);
            return i < 0 || i >= drawOrder.Length ? null : drawOrder[i];
        }

        public RuleResult VoteDrawing(RequestContext context, string label)
        {
            string error = CheckContext(context, DrawRules.VotePhase);
            if (error != "") return new RuleResult(error);
            if (!drawingClosed || drawingApplied) return new RuleResult(ErrorCodes.WrongPhase);
            if (AuthorOf(label) == null) return new RuleResult("INVALID_DRAWING");
            if (AuthorOf(label) == context.PlayerId) return new RuleResult("OWN_DRAWING");
            drawVotes[context.PlayerId] = label; // 마감 전에는 바꿀 수 있다.
            return new RuleResult();
        }

        public bool AllVoted => drawingClosed && players.All(drawVotes.ContainsKey);
        public string[] Voters => players.Where(drawVotes.ContainsKey).ToArray();

        public string[] CompleteVote()
        {
            if (!drawingClosed) CloseDrawing();
            if (!drawingTurn || drawingApplied) return new string[0];
            var random = DrawRandom(29);
            var counts = drawOrder.Select(LabelOf).ToDictionary(l => l, l => drawVotes.Values.Count(v => v == l));
            int best = counts.Values.Max();
            var top = counts.Where(c => c.Value == best).Select(c => c.Key).ToArray();
            string winner = top[random.Next(top.Length)]; // 동률·무투표면 추첨
            drawAuthor = AuthorOf(winner);
            drawWinnerVotes = best;
            drawAmplify = DrawRules.AmplifyPercent(best);
            var companies = InvestmentRules.CompanyIds.Where(DrawRules.CanHost).ToArray();
            drawCompany = companies[random.Next(companies.Length)];
            ApplyDrawnMarket(drawCompany, DrawRules.ToPath(drawings[drawAuthor], drawCompany, random.Next(), drawAmplify), drawings[drawAuthor]);
            drawingApplied = true;
            return players.Where(id => drawVotes.TryGetValue(id, out var v) && v == winner).ToArray();
        }

        /// <summary>당선 기업은 그림 주가로, 다른 기업(BANK 제외)은 처음 며칠만 그림을 닮았다가 원래 주가로 돌아가게.</summary>
        private void ApplyDrawnMarket(string company, int[] path, int[] drawing)
        {
            var data = new MarketData { turn = turn, companies = InvestmentRules.CompanyIds.Select(id => new CompanyMarketData {
                companyId = id, publicBundleIndices = new int[0],
                dailyChangesBps = id == company ? (int[])path.Clone() : DrawRules.CanHost(id) ? Blend(id, market.AllDays(id), drawing) : market.AllDays(id) }).ToArray() };
            var book = new MarketBook(data, rules);
            market = book; markets[turn] = book;
        }

        private int[] Blend(string company, int[] original, int[] drawing)
        {
            double range = DrawRules.RangeBps(company) * drawAmplify / 100.0 / DrawRules.Scale;
            var result = (int[])original.Clone();
            for (int d = 1; d < result.Length; d++)
            {
                double w = DrawRules.BlendWeight(d);
                if (w > 0) result[d] = (int)Math.Round(w * drawing[d] * range + (1 - w) * original[d]);
            }
            return result;
        }

        public int[] VoteCounts => !drawingClosed ? new int[0] : drawOrder.Select(id => drawVotes.Values.Count(v => v == LabelOf(id))).ToArray();

        public DrawingCard[] DrawingCards => !drawingClosed ? new DrawingCard[0] : drawOrder.Select(id =>
            new DrawingCard { label = LabelOf(id), points = DrawRules.VisiblePart(drawings[id]) }).ToArray();

        public int[] OwnDrawing(string playerId)
            => drawingTurn && playerId != null && drawings.TryGetValue(playerId, out var points) ? (int[])points.Clone() : null;

        public string OwnDrawingLabel(string playerId)
            => drawingTurn && drawingClosed && playerId != null ? LabelOf(playerId) : null;

        public string WinnerLabel => drawingApplied ? LabelOf(drawAuthor) : null;
        public int WinnerVotes => drawingApplied ? drawWinnerVotes : 0;
        public int AmplifyPercent => drawingApplied ? drawAmplify : 100;
        public DrawVote[] Votes => players.Where(drawVotes.ContainsKey).Select(id => new DrawVote { playerId = id, label = drawVotes[id] }).ToArray();
        public string DrawAuthor => drawingApplied ? drawAuthor : null;
        public string DrawCompany => drawingApplied ? drawCompany : null;
        public string DrawAuthorLabel => drawingApplied ? LabelOf(drawAuthor) : null;

        /// <summary>개발자 모드 '이전 단계'용: 그림·투표·정답·바뀐 주가를 함께 되돌린다.</summary>
        private Action CaptureDrawState()
        {
            var savedDrawings = drawings.ToDictionary(p => p.Key, p => (int[])p.Value.Clone());
            var savedHand = new HashSet<string>(drawnByHand);
            var savedVotes = new Dictionary<string, string>(drawVotes);
            var savedOrder = (string[])drawOrder.Clone();
            string savedAuthor = drawAuthor, savedCompany = drawCompany;
            int savedWinnerVotes = drawWinnerVotes, savedAmplify = drawAmplify;
            bool savedTurn = drawingTurn, savedClosed = drawingClosed, savedApplied = drawingApplied;
            var savedBook = market; int savedBookTurn = turn;
            return () =>
            {
                drawings.Clear(); foreach (var p in savedDrawings) drawings[p.Key] = (int[])p.Value.Clone();
                drawnByHand.Clear(); drawnByHand.UnionWith(savedHand);
                drawVotes.Clear(); foreach (var p in savedVotes) drawVotes[p.Key] = p.Value;
                drawOrder = (string[])savedOrder.Clone(); drawAuthor = savedAuthor; drawCompany = savedCompany;
                drawWinnerVotes = savedWinnerVotes; drawAmplify = savedAmplify;
                drawingTurn = savedTurn; drawingClosed = savedClosed; drawingApplied = savedApplied;
                if (savedBook != null && savedBookTurn == turn) { market = savedBook; markets[turn] = savedBook; }
            };
        }
    }
}
