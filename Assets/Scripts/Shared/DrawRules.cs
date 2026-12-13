using System;
using System.Linq;

namespace BlackWhale.Shared
{
    /// <summary>
    /// [실험] 그래프 그리기 턴.
    ///
    /// 흐름 (기본 3턴)
    /// 1. 턴이 시작되면 '그래프 그리기' 단계(Seconds초). 모두 30일짜리 주가 그래프를 손으로 그린다.
    ///    시간 안에 못 그리면 서버가 대신 그럴듯한 그래프를 그려 준다.
    /// 2. '그림 투표'(VoteSeconds초): 4장(A~D)이 누가 그렸는지 모르게 공개된다. 단 1~VisibleDays(25)일만.
    ///    26~30일(hidden 구간) 결말은 그린 사람만 안다. 각자 "진짜 주가가 될 그림"에 1표(내 그림에는 못 함).
    ///    표 수는 실시간으로 보이고(누가 찍었는지는 비밀), 마감 전에는 바꿀 수 있다.
    /// 3. 1등 그림이 당선(동률·무투표면 추첨). 몰표일수록 그래프가 커진다: 1표 ×1, 2표 ×1.5, 3표(만장일치) ×2.
    ///    당선 그림에 투표한 사람은 정보 코인 VoteBonusCoins개.
    /// 4. 몰래 섞기: BANK(예금, 안전 자산)를 뺀 기업 1곳을 아무도 모르게(작가도 모름) 뽑아 그 기업의 이번 턴 주가가
    ///    당선 그림대로 움직인다. 모양은 그대로, 크기는 기업 성격에 맞게, 하루하루 작은 흔들림.
    ///    나머지 기업들도 처음 BlendDays일은 당선 그림과 비슷하게 움직이다가 점점 원래 주가로 돌아간다(바로 티 나지 않게).
    /// 5. 정보 탐색: 이번 턴은 공개 힌트 날짜가 없다. 코인으로 산 정보만 보인다(이전 턴에 코인을 아낀 사람이 유리).
    /// 6. 실시간 매매: 하루씩 공개되며 먼저 알아챈 사람이 자리를 차지. 26~30일 결말은 작가만 안다.
    /// 7. 시장 공개 때 정답(어느 기업, 진짜 작가, 누가 무엇에 투표했는지)과 그림·실제 주가 겹쳐 보기.
    ///
    /// 조정하려면 Turns, Seconds, VoteSeconds, VoteBonusCoins, AmplifyPercent 값만 바꾸면 된다.
    /// </summary>
    public static class DrawRules
    {
        public const string Phase = "DRAW_GRAPH";
        public const string Submit = "SUBMIT_DRAWING";
        public const string VotePhase = "VOTE_DRAWING";
        public const string Vote = "VOTE_DRAWING";
        /// <summary>투표 단계 길이(초).</summary>
        public const double VoteSeconds = 15;
        /// <summary>당선 그림에 투표한 사람이 받는 정보 코인.</summary>
        public const int VoteBonusCoins = 2;
        /// <summary>몰표 배율(%): 당선 그림이 받은 표 수에 따라 그래프 위아래 크기를 키운다.</summary>
        public static int AmplifyPercent(int votes) => votes >= 3 ? 200 : votes == 2 ? 150 : 100;
        /// <summary>다른 기업들이 당선 그림을 닮는 초반 일수와 첫날 닮는 정도(%). 그 뒤로 점점 원래 주가로.</summary>
        public const int BlendDays = 10, BlendPercent = 80;
        public static double BlendWeight(int day) => day < 1 || day > BlendDays ? 0 : BlendPercent / 100.0 * (BlendDays + 1 - day) / BlendDays;
        /// <summary>당선 그림이 들어갈 수 있는 기업(BANK 제외).</summary>
        public static bool CanHost(string company) => company != null && company != "BANK";
        /// <summary>그리기 턴 번호(기본값). 비우면 꺼진다. 교환 턴과 겹치면 교환 턴이 우선.</summary>
        public static readonly int[] DefaultTurns = { 3 };
        public static int[] Turns = (int[])DefaultTurns.Clone();
        /// <summary>그리기 단계 길이(초).</summary>
        public const double Seconds = 25;
        /// <summary>그림 한 점의 범위: -Scale ~ +Scale (가운데 0 = 시작 가격).</summary>
        public const int Scale = 1000;
        public const int Days = 30;
        /// <summary>다른 사람에게 보이는 마지막 날. 그 뒤(26~30일)는 그린 사람만 안다.</summary>
        public const int VisibleDays = 25;
        /// <summary>게임 시작 턴. 녹화용 메뉴 'BlackWhale/그리기 턴 바로 보기'를 켜면 3턴부터.</summary>
        public static int StartTurn = 1;
        public const string PreviewPrefKey = "BlackWhale.DrawPreview";
        public static void UsePreview(bool on) { Turns = (int[])DefaultTurns.Clone(); StartTurn = on && DefaultTurns.Length > 0 ? DefaultTurns.Min() : 1; }
        public static bool IsDrawTurn(int turn) => Turns.Contains(turn) && !SwapRules.IsSwapTurn(turn);
        public static readonly string[] Labels = { "A", "B", "C", "D" };

        /// <summary>그림 크기(Scale)가 실제 주가에서 몇 bps인지. 기업 성격(평소 변동 폭)에 맞춘다.</summary>
        public static int RangeBps(string company)
        {
            switch (company)
            {
                case "FOOD": return 3000;
                case "AUTO": return 4500;
                case "AI": return 8000;
                case "SPACE": return 12000;
                case "BIO": return 10000;
                default: return 1000;
            }
        }

        /// <summary>올바른 그림인지: 31개(0~30일), 0일은 0, 모든 점이 ±Scale 안.</summary>
        public static bool IsValid(int[] points)
            => points != null && points.Length == Days + 1 && points[0] == 0 && points.All(p => p >= -Scale && p <= Scale);

        /// <summary>그림 → 실제 주가(0~30일, 0일 = 0 bps). 모양은 그대로, 크기는 기업에 맞게, 하루하루 작은 흔들림.</summary>
        public static int[] ToPath(int[] points, string company, int seed, int amplifyPercent = 100)
        {
            int range = RangeBps(company) * Math.Max(100, amplifyPercent) / 100, noise = Math.Max(1, range / 30), maxStep = range * 6 / 10;
            var random = new Random(seed);
            var path = new int[Days + 1];
            for (int d = 1; d <= Days; d++)
            {
                int target = (int)Math.Round((double)points[d] * range / Scale) + random.Next(-noise, noise + 1);
                // 한 번에 세로로 뚝 떨어지게 그려도 하루 변동은 너무 크지 않게.
                path[d] = Math.Max(path[d - 1] - maxStep, Math.Min(path[d - 1] + maxStep, target));
            }
            return path;
        }

        /// <summary>봇·자동 그림. 몇 가지 그럴듯한 모양 중 하나에 크기·흔들림을 섞는다.</summary>
        public static int[] AutoDrawing(int seed)
        {
            var random = new Random(seed);
            int shape = random.Next(6);
            double amp = 0.45 + random.NextDouble() * 0.45, turnDay = 14 + random.Next(10);
            var points = new int[Days + 1];
            for (int d = 1; d <= Days; d++)
            {
                double t = d / (double)Days, v;
                switch (shape)
                {
                    case 0: v = d <= 25 ? t * 1.2 : 1.2 * 25 / Days - (d - 25) * 0.25; break;          // 오르다가 결말에 급락
                    case 1: v = -Math.Sin(Math.PI * t) * 0.9 + t * 0.4; break;                          // V자 반등
                    case 2: v = Math.Sin(Math.PI * t) * 0.9 - t * 0.3; break;                           // 산 모양
                    case 3: v = Math.Floor(d / 6.0) * 0.18; break;                                      // 계단식 상승
                    case 4: v = d < turnDay ? -t * 0.6 : -turnDay / Days * 0.6 + (d - turnDay) * 0.09; break; // 바닥 다지고 반등
                    default: v = Math.Sin(t * Math.PI * 2) * 0.6 + (d > 25 ? 0.5 : 0); break;          // 출렁이다 결말에 급등
                }
                v = v * amp + (random.NextDouble() - 0.5) * 0.08;
                points[d] = Math.Max(-Scale, Math.Min(Scale, (int)Math.Round(v * Scale)));
            }
            return points;
        }

        /// <summary>
        /// 아는 날(공개·구매 정보)이 그림과 얼마나 맞는지. 맞으면 true.
        /// known[d]는 d일 종가(bps), 모르면 null. 아는 날이 3일 미만이면 판단하지 않는다.
        /// </summary>
        public static bool Matches(int[] points, int?[] known, string company, int amplifyPercent = 100)
        {
            if (points == null || points.Length < 2 || known == null) return false;
            int range = RangeBps(company) * Math.Max(100, amplifyPercent) / 100, count = 0; double error = 0;
            for (int d = 1; d <= Math.Min(Math.Min(Days, known.Length - 1), points.Length - 1); d++)
            {
                if (!known[d].HasValue) continue;
                double expected = (double)points[d] * range / Scale, diff = known[d].Value - expected;
                error += diff * diff; count++;
            }
            return count >= 3 && Math.Sqrt(error / count) <= range * 0.12;
        }

        /// <summary>
        /// 봇용: 아는 날이 어떤 그림과 맞으면, 모르는 날을 그 그림 값으로 채운다.
        /// 내 그림(30일 전부)을 먼저 보고, 없으면 공개된 그림(1~25일)을 본다. 맞는 그림이 없으면 그대로.
        /// </summary>
        public static int?[] WithDrawing(int?[] known, string company, int[] ownDrawing, DrawingCard[] cards, int amplifyPercent = 100)
        {
            if (known == null || company == "BANK") return known;
            var candidates = new[] { ownDrawing }.Concat((cards ?? new DrawingCard[0]).Select(c => c?.points)).Where(p => p != null && p.Length > 1);
            var match = candidates.FirstOrDefault(p => Matches(p, known, company, amplifyPercent));
            if (match == null) return known;
            var filled = (int?[])known.Clone();
            int range = RangeBps(company) * Math.Max(100, amplifyPercent) / 100;
            for (int d = 1; d < Math.Min(filled.Length, match.Length); d++)
                if (!filled[d].HasValue) filled[d] = (int)Math.Round((double)match[d] * range / Scale);
            return filled;
        }

        /// <summary>남에게 보여 줄 부분(0~VisibleDays일).</summary>
        public static int[] VisiblePart(int[] points) => points == null ? new int[0] : points.Take(VisibleDays + 1).ToArray();

        public static DrawTurnState Copy(DrawTurnState s) => s == null ? null : new DrawTurnState {
            active = s.active, revealed = s.revealed, visibleDays = s.visibleDays,
            submittedIds = (string[])s.submittedIds?.Clone(), votedIds = (string[])s.votedIds?.Clone(),
            voteCounts = (int[])s.voteCounts?.Clone(), noHints = s.noHints,
            winnerLabel = NullIfEmpty(s.winnerLabel), winnerVotes = s.winnerVotes, amplifyPercent = s.amplifyPercent, voteBonusCoins = s.voteBonusCoins,
            votes = s.votes?.Select(v => v == null ? null : new DrawVote { playerId = v.playerId, label = v.label }).ToArray(),
            cards = s.cards?.Select(c => c == null ? null : new DrawingCard { label = c.label, points = (int[])c.points?.Clone() }).ToArray(),
            authorId = NullIfEmpty(s.authorId), companyId = NullIfEmpty(s.companyId), authorLabel = NullIfEmpty(s.authorLabel), authorDrawing = NullIfEmpty(s.authorDrawing) };

        /// <summary>Unity JsonUtility는 null 문자열·배열을 ""·빈 배열로 보낸다. 받은 쪽에서 null로 되돌린다.</summary>
        public static string NullIfEmpty(string value) => string.IsNullOrEmpty(value) ? null : value;
        public static int[] NullIfEmpty(int[] value) => value == null || value.Length == 0 ? null : (int[])value.Clone();
    }

    /// <summary>[실험] 그리기 턴의 그림 한 장(누가 그렸는지는 없음). points는 0~VisibleDays일.</summary>
    [Serializable] public sealed class DrawingCard { public string label; public int[] points; }

    [Serializable] public sealed class DrawVote { public string playerId, label; }

    /// <summary>[실험] 그리기 턴 공개 상태. 당선 그림(winnerLabel)은 투표가 끝나면, 정답(작가·기업·투표 내역)은 시장 공개 때부터 채워진다.</summary>
    [Serializable] public sealed class DrawTurnState
    {
        public bool active, revealed;
        public int visibleDays = DrawRules.VisibleDays;
        public string[] submittedIds, votedIds;
        public string winnerLabel;
        public int winnerVotes, amplifyPercent = 100, voteBonusCoins = DrawRules.VoteBonusCoins;
        /// <summary>투표 중 카드(A~D)별 표 수. 누가 찍었는지는 votes에 시장 공개 때만.</summary>
        public int[] voteCounts;
        /// <summary>이번 턴은 공개 힌트 날짜 없음.</summary>
        public bool noHints;
        public DrawVote[] votes;
        public DrawingCard[] cards;
        public string authorId, companyId, authorLabel;
        public int[] authorDrawing;
    }

    /// <summary>[실험] 그리기 턴을 지원하는 시장(B). GameRoom(A)이 단계를 넘긴다.</summary>
    public interface IDrawMarket
    {
        bool DrawingTurn { get; }
        void BeginDrawing();
        RuleResult SubmitDrawing(RequestContext context, int[] points);
        bool AllDrawingsSubmitted { get; }
        string[] DrawingSubmitters { get; }
        /// <summary>그리기 마감: 못 그린 사람은 자동 그림, 카드 순서(A~D)를 섞어 투표를 연다.</summary>
        void CloseDrawing();
        bool DrawingClosed { get; }
        RuleResult VoteDrawing(RequestContext context, string label);
        bool AllVoted { get; }
        string[] Voters { get; }
        /// <summary>투표 마감: 당선 그림·기업을 뽑아 주가에 적용. 당선 그림에 투표한 사람들을 돌려준다.</summary>
        string[] CompleteVote();
        bool DrawingApplied { get; }
        string WinnerLabel { get; }
        int WinnerVotes { get; }
        int AmplifyPercent { get; }
        DrawVote[] Votes { get; }
        int[] VoteCounts { get; }
        DrawingCard[] DrawingCards { get; }
        int[] OwnDrawing(string playerId);
        string OwnDrawingLabel(string playerId);
        string DrawAuthor { get; }
        string DrawCompany { get; }
        string DrawAuthorLabel { get; }
    }

    /// <summary>[실험] 그리기 턴용 정보 서비스(C) 기능.</summary>
    public interface IDrawInformation
    {
        /// <summary>정보 코인 보너스. 같은 턴·같은 key는 한 번만.</summary>
        void GrantBonusCoins(RequestContext context, string playerId, string key, int amount);
        /// <summary>공개 힌트 날짜 없이 이번 턴 정보를 준비한다(BANK만 공개). 정보 구매는 평소처럼 된다.</summary>
        void PrepareWithoutHints(RequestContext context);
    }
}
