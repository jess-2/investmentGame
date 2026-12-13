using System;
using System.Collections.Generic;
using System.Linq;
using BlackWhale.Flow;
using BlackWhale.Rules;
using BlackWhale.Rules.Information;
using BlackWhale.Shared;
using BlackWhale.UI.State;
using BlackWhale.UI.View;
using UnityEngine;
using UnityEngine.UI;

namespace BlackWhale.UI.Dev
{
    // A private in-memory game using the production room, rules, controller and TabletView.
    // No socket, multiplayer session, or developer-mode controls are created.
    public sealed class GuidedTutorial : MonoBehaviour
    {
        private sealed class Clock : IServerClock { public double Seconds { get; set; } }
        private sealed class Lesson
        {
            public string Title;
            public Func<string> Text;
            public Func<RectTransform> Target;
            public Func<bool> Done;
            public Action Enter;
            public float Speed;
            public bool RequiresZoom;
        }
        private LocalRoomHost host;
        private MarketService market;
        private readonly List<LocalGameClient> actors = new List<LocalGameClient>();
        private readonly HashSet<string> peerActions = new HashSet<string>();
        private readonly List<Lesson> lessons = new List<Lesson>();
        private Clock clock;
        private GameClientController controller;
        private TabletView view;
        private TutorialPanel coach;
        private Action onClose;
        private RectTransform parent;
        private int sequence, step, startingCoins;
        private string initialCandidate;
        private string recoveryName = "";
        private string downturnCompany = "AI";
        private int downturnCheckDay = 10;
        private bool stopped, recovering;
        public int Step => step;
        public int LessonCount => lessons.Count;
        public bool IsRecovering => recovering;
        public string DownturnCompany => downturnCompany;
        public GameClientController Controller => controller;
        public GameRoom Room => host?.Room;
        public TutorialPanel Coach => coach;

        public static GuidedTutorial StartTutorial(RectTransform parent, Action onClose)
        {
            var root = UiKit.Panel(parent, "GuidedTutorial", Palette.Background, raycast: true).rectTransform; UiKit.Stretch(root);
            var tutorial = root.gameObject.AddComponent<GuidedTutorial>(); tutorial.parent = parent; tutorial.onClose = onClose;
            tutorial.Begin(root); return tutorial;
        }
        private void Begin(RectTransform root)
        {
            clock = new Clock();
            int seed = PickTutorialSeedAndDownturnTarget(out downturnCompany, out downturnCheckDay);
            market = MarketService.CreateStockSystem(seed);
            // 1라운드: (공격) 저격!, 2라운드: (분산) 하락장 탐색기를 2번 슬롯에 고정 배치(1번 슬롯은 다시 뽑기 실습용 유지)
            market.PinAugmentCandidate(1, "P1", SnipeRules.Id, slotIndex: 1);
            market.PinAugmentCandidate(2, "P1", "DOWNTURN_EXPLORER", slotIndex: 1);
            host = new LocalRoomHost(market, new SharedInformationService(market, randomSeed: 17), settings: new GameSettings(60, 2, 20, false), clock: clock);
            for (int i = 0; i < 4; i++) actors.Add(host.Join(i == 0 ? "나" : "연습 참가자 " + i));
            controller = new GameClientController(actors[0]); host.Pump();
            for (int i = 0; i < 4; i++) Send(i, "SET_READY", new CommandPayload { ready = true });
            Send(0, "START_GAME"); host.Pump();
            view = TabletView.Create(root, controller, timeSource: () => (float)clock.Seconds);
            coach = TutorialPanel.Create(root, Close, Restart);
            BuildLessons(); SetLesson(0);
        }
        private static int PickTutorialSeedAndDownturnTarget(out string companyId, out int checkDay)
        {
            var library = StockPatternLibrary.CreateDefault();
            for (int offset = 0; offset < 300; offset++)
            {
                int candidateSeed = 7741 + offset;
                var turn2 = PatternMarketGenerator.Generate(candidateSeed, 2, library: library);
                string bestCompany = null;
                int bestDay = 10;
                int deepestBps = -599; // 최소 -6.0%p 이상 하락 구간(2.5배 시 +15% 이상) 확보
                foreach (var c in turn2.companies)
                {
                    if (c.companyId == "BANK") continue;
                    var bps = c.dailyChangesBps;
                    int maxUp = 0;
                    for (int d = 1; d <= 30; d++) if (bps[d] > maxUp) maxUp = bps[d];
                    if (maxUp >= 1500) continue; // +20%p 상승(-50% 강제 종료) 위험 회피
                    if (bps[30] > -300) continue; // 30일차 마감도 하락 수익으로 마무리
                    int localDay = -1, localMin = 0;
                    for (int d = 5; d <= 18; d++)
                    {
                        if (bps[d] < localMin) { localMin = bps[d]; localDay = d; }
                    }
                    if (localDay > 0 && localMin < deepestBps)
                    {
                        deepestBps = localMin;
                        bestCompany = c.companyId;
                        bestDay = localDay;
                    }
                }
                if (bestCompany != null)
                {
                    companyId = bestCompany;
                    checkDay = bestDay;
                    return candidateSeed;
                }
            }
            companyId = "AI";
            checkDay = 10;
            return 7741;
        }
        private string Phase => host.Room.Snapshot().phase;
        private int Turn => host.Room.Snapshot().turn;
        private PortfolioState Portfolio => controller.Store.View?.portfolio;
        private int Shares(string company) => Portfolio?.holdings?.FirstOrDefault(h => h.companyId == company)?.activeShares ?? 0;
        private bool HasSniped(string targetId)
            => host.Room.Snapshot().snipes?.Any(e => e != null && e.kind == SnipeRules.Id && e.shooterId == "P1" && e.targetId == targetId) == true;
        private RectTransform Find(string name) => view.Root.GetComponentsInChildren<RectTransform>().FirstOrDefault(t => t.name == name);
        private RectTransform Within(string parentName, string name) => Find(parentName)?.GetComponentsInChildren<RectTransform>().FirstOrDefault(t => t.name == name);
        private RectTransform First(string prefix) => view.Root.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name.StartsWith(prefix, StringComparison.Ordinal))?.transform as RectTransform;
        private RectTransform Chart(string card) => Find(card)?.GetComponentInChildren<BarChartGraphic>()?.rectTransform;
        private bool ZoomOpen => Find("ZoomCompanyPanel") != null;
        private RectTransform RecoveryTarget()
        {
            var target = lessons[step].Target?.Invoke();
            var zoom = Find("ZoomCompanyPanel");
            if (target == null && zoom == null && lessons[step].RequiresZoom) return Within("Card_AI", "Expand_AI");
            if (zoom != null && (target == null || !target.IsChildOf(zoom))) return Find("ShrinkChart");
            var modal = Find("LiveGameScreen");
            if (modal != null && Phase != Protocol.Result && Phase != Protocol.Ended
                && (target == null || !target.IsChildOf(modal))) return Find("CloseGameScreen");
            return null;
        }
        private RectTransform GuideTarget() => RecoveryTarget() ?? lessons[step].Target?.Invoke();
        private void RefreshGuide()
        {
            var lesson = lessons[step]; var recovery = RecoveryTarget();
            recovering = recovery != null;
            recoveryName = recovery?.name ?? "";
            bool zoom = recovery != null && recovery.name == "ShrinkChart";
            bool reopen = recovery != null && recovery.name == "Expand_AI";
            coach.Show(step, lessons.Count, recovering ? "현재 화면에서 돌아가기" : lesson.Title,
                recovering ? reopen
                    ? "현재 실습은 확대 차트 안에서 진행합니다. AI의 <b>‘확대하기’</b>를 눌러 다시 열면 진행 상태를 유지한 채 이어갈 수 있습니다."
                    : zoom
                    ? "확대 차트에서는 현재 단계에 필요한 버튼이 보이지 않습니다. <b>‘축소하기’</b>를 눌러 돌아오세요. 진행한 실습은 유지되고, 원래 안내를 이어갑니다."
                    : "증강·상세 화면이 열려 있습니다. <b>‘게임 화면으로’</b>를 눌러 돌아오면 현재 연습을 이어갈 수 있습니다."
                : lesson.Text(), GuideTarget, recovering || lesson.Done != null, Advance,
                step == lessons.Count - 1 ? "마치기" : "다음");
        }
        private void Add(string title, string text, Func<RectTransform> target, Func<bool> done = null, Action enter = null, float speed = 0, bool requiresZoom = false)
            => lessons.Add(new Lesson { Title = title, Text = () => text, Target = target, Done = done, Enter = enter, Speed = speed, RequiresZoom = requiresZoom });
        private void Add(string title, Func<string> text, Func<RectTransform> target, Func<bool> done = null, Action enter = null, float speed = 0, bool requiresZoom = false)
            => lessons.Add(new Lesson { Title = title, Text = text, Target = target, Done = done, Enter = enter, Speed = speed, RequiresZoom = requiresZoom });
        private void BuildLessons()
        {
            // ── 1라운드: 기본 버튼 조작 전체 + 핵심 증강 체험 ① (공격) 저격! ──
            Add("실제 게임 튜토리얼 시작",
                "지금부터 실제 게임 화면에서 <b>2라운드</b>를 진행하며 기본 조작, 핵심 증강 2종, 특수턴 규칙을 익힙니다.\n<color=#D9C7A0>증강 → 정보 탐색 → 실시간 매매 → 시장 공개 → 결과</color> 순서이며 본 게임은 총 6라운드입니다.",
                () => Find("TurnBox"));
            Add("증강 카드와 4가지 분류",
                "증강은 <color=#D9C7A0>(위험)</color>·<color=#D9C7A0>(장기)</color>·<color=#D9C7A0>(분산)</color>·<color=#FF5A5A>(공격)</color> 4가지 분류가 있습니다. <b>5라운드(교환 턴)를 제외한 매 턴</b> 새로 고르며, 고른 그 턴에만 적용되고 이전 증강은 후보에서 제외됩니다.",
                () => First("ChooseAugment_")?.parent as RectTransform);
            Add("다시 뽑기",
                "첫 번째 카드의 <b>‘다시 뽑기’</b>를 눌러보세요. 각 카드마다 <b>한 번만</b> 바꿀 수 있으며 다른 두 후보는 유지됩니다. 최대 6개 후보를 보고 최종 하나를 선택합니다. <color=#CC9966>이전 후보로 되돌릴 수 없습니다.</color>",
                () => First("RerollAugment_"),
                () => Portfolio?.candidates?[0] != initialCandidate, () => initialCandidate = Portfolio.candidates[0]);
            Add("공격 증강 ‘저격!’ 선택",
                "1라운드에서는 사용법이 독특한 <color=#FF5A5A><b>(공격) 저격!</b></color>을 체험해 봅니다. 가리키는 <b>‘이 증강 선택’</b>을 눌러 획득하고 정보 탐색으로 넘어가세요.",
                () => Find("ChooseAugment_" + SnipeRules.Id) ?? First("ChooseAugment_"),
                () => Phase == Protocol.Info);
            Add("정보 탐색은 60초",
                "이 타이머가 단계의 남은 시간입니다. 정보 탐색은 <b>60초</b>이며, 전원이 ‘완료’를 누르면 일찍 끝납니다. 튜토리얼에서는 설명을 읽는 동안 <color=#D9C7A0>연습 시간이 멈춥니다.</color>",
                () => Find("Timer"));
            Add("일봉 그래프의 원리",
                "가로축은 날짜, 세로축은 <b>0일차 대비 수익률</b>입니다. <color=#5CD17A>초록 봉은 전날보다 상승</color>, <color=#FF5A5A>빨간 봉은 하락</color>입니다. <color=#666666>음영 칸은 아직 모르는 날짜</color>입니다.",
                () => Chart("Card_AI"));
            Add("정보와 코인",
                "공개된 날짜는 모두가 볼 수 있지만, <b>코인으로 산 추가 정보는 나만 봅니다.</b> 새 정보 하루는 <color=#D9C7A0>1코인</color>입니다. 투자 자산과 코인은 <b>별도</b>이며 정보 구매로 투자 원금이 줄어들지 않습니다.",
                () => Find("HeaderCoinBadge"));
            Add("차트 확대하기",
                "AI 카드의 <b>‘확대하기’</b>를 눌러보세요. 같은 실제 차트를 크게 보면서 일별 값과 정보 구매 버튼을 확인할 수 있습니다.",
                () => Within("Card_AI", "Expand_AI"), () => ZoomOpen);
            Add("확대 차트와 HIDDEN",
                "봉이나 날짜에 마우스를 올리면 해당 날짜의 값을 확인할 수 있습니다. <color=#CC9966><b>26–30일은 HIDDEN으로 미리 구매할 수 없습니다.</b></color> BANK 차트는 <b>횡보+우상향/우하향</b> 2종으로 전체 공개됩니다.",
                () => Find("ZoomChart_AI"), requiresZoom: true);
            Add("실제 정보 구매",
                "<b>‘랜덤 1일 · 1코인’</b>을 눌러보세요. 이 기업의 구매 가능한 미공개 날짜 중 <b>하루가 무작위로 공개</b>되고 코인이 1개 줄어듭니다. <color=#CC9966>차트에서 원하는 날짜를 선택해 사는 방식은 아닙니다.</color>",
                () => Within("ZoomCompanyPanel", "ConfirmInformationWindow"),
                () => controller.Store.View.coins < startingCoins, () => startingCoins = controller.Store.View.coins, requiresZoom: true);
            Add("차트 알람 설정",
                "차트를 클릭하거나 드래그해 날짜나 구간을 고른 뒤 <b>‘알람 설정’</b>을 누르면 매매 중 해당 날짜(시작·종료)에 도달할 때 <b>알림음과 카드 강조</b>로 알려줍니다. <color=#CC9966>자동 매수·매도 주문은 아닙니다.</color>",
                () => Within("ZoomCompanyPanel", "ReserveRange"), requiresZoom: true);
            Add("원래 화면으로",
                "<b>‘축소하기’</b>를 눌러 기업 목록으로 돌아가세요. 매매 화면에서 확대했다면 매매 화면으로 돌아가는 버튼입니다.",
                () => Find("ShrinkChart"), () => !ZoomOpen);
            Add("정보 탐색 완료",
                "이제 오른쪽 <b>‘완료’</b>를 눌러보세요. 다른 참가자들도 완료하면 실시간 매매가 시작됩니다. <color=#CC9966>매매가 시작된 뒤에는 정보를 추가 구매할 수 없습니다.</color>",
                () => Find("PhaseComplete"), () => Phase == Protocol.Investment);
            Add("모두 동시에 거래",
                "현재 일차와 총 보유량을 확인하세요. <b>1–30일 동안 모두 동시에 거래합니다.</b> 기본 하루 2초, 총 60초이며, <color=#D9C7A0>기업을 한 명씩 골라가는 별도 차례는 없습니다.</color>",
                () => Find("StockPurchaseSummary"));
            Add("보유량과 잔여 물량",
                "기업 카드의 20칸 막대에서 내 보유량과 잔여 주식을 확인할 수 있습니다. 기본 기업당 <color=#D9C7A0>개인 한도 10주(BANK 포함)</color>, 시장 전체 <color=#D9C7A0>20주</color>, 합계 <color=#D9C7A0>30칸</color>입니다. 지금 <b>연습 참가자 1</b>이 AI 6주를 보유 중입니다!",
                () => Find("ShareCard_AI"));
            Add("실제 매수",
                "AI의 <b>‘매수’</b>를 눌러보세요. 1주를 실제 연습 계좌에 매수합니다. <color=#D9C7A0>‘모두 매수’는 지금 살 수 있는 최대 수량</color>을 삽니다.",
                () => Find("LiveOrder_AI_1"), () => Shares("AI") > 0);
            Add("보유한 날의 변동",
                "이제 실제 시간이 흐릅니다. <b>2초마다 하루가 마감</b>되며 차트와 총자산이 바뀝니다. 보유한 날의 변동 %p가 반영되며 <color=#D9C7A0>실선은 매수(평단가)</color>, 점선은 매도 표시입니다.",
                () => Chart("ShareCard_AI"), () => Portfolio.processedDay >= 2, speed: 1);
            Add("실제 청산",
                "AI의 <b>‘모두 청산’</b>을 눌러보세요. 해당 기업만 전량 청산하고 다른 기업은 유지됩니다. ‘청산’은 주문 수량만 정리합니다. <color=#D9C7A0>청산하면 보유 칸과 시장 잔여 물량이 다시 늘어납니다.</color>",
                () => Find("LiveOrder_AI_3"), () => Shares("AI") == 0);
            Add("현금과 BANK 예금",
                "BANK의 <b>‘모두 매수’</b>를 눌러 예금(최대 10주)해 보세요. 아무것도 사지 않은 칸은 <b>현금 대기</b>이며, <color=#CC9966>BANK에도 모든 증강 효과와 평단가·수익률이 적용됩니다.</color>",
                () => Find("LiveOrder_BANK_0"), () => Shares("BANK") > 0);
            Add("증강 체험 ①: ‘저격!’ 발사",
                "이제 <color=#FF5A5A><b>(공격) 저격!</b></color>을 써봅시다! <b>연습 참가자 1</b>이 AI 6주를 들고 있습니다. 왼쪽 전광판의 연습 참가자 1 칸을 <b>두 번 클릭</b>(첫 클릭: 조준 → 두 번째 클릭: 발사)해 보세요!",
                () => view.RankSlotRect("P2"), () => HasSniped("P2"));
            Add("‘저격!’ 효과 확인",
                "<b>저격 성공!</b> 연습 참가자 1의 AI 주식 6주가 그 자리에서 <b>강제 매도</b>되고 전광판에 <color=#FF5A5A><b>매수 금지 5일</b></color>이 걸렸습니다. 5일간 BANK 외 매수가 차단됩니다. <color=#D9C7A0>(반토막!·뒤집기!도 전광판 두 번 클릭으로 발동합니다.)</color>",
                () => view.RankSlotRect("P2"));
            Add("30일차까지 진행",
                "30일차가 마감되면 <b>자동으로 시장을 공개</b>합니다. <color=#CC9966>‘실시간 매매 중’은 상태 표시이며 조기 마감 버튼이 아닙니다.</color> 남은 날짜는 연습에서 6배속으로 진행합니다.",
                () => Find("Timer"), () => Phase == Protocol.Reveal, speed: 6);
            Add("전체 시장 공개",
                "이제 <color=#D9C7A0>HIDDEN을 포함한 전체 차트가 공개</color>되었습니다. 연습 참가자 1이 저격당한 시점에 강제 매도된 흔적도 차트에서 볼 수 있습니다. <color=#CC9966>차트 구간 수익률은 증강 적용 전 값</color>입니다.",
                () => Chart("Card_AI"));
            Add("증강 진행도 · 적용 확인",
                "오른쪽 ‘내 증강’ 칸에서 <b>원형 게이지와 사용 상태</b>를 확인하세요. 저격!이 ‘이번 턴 사용 완료’로 바뀌어 있습니다. 매매·시장 공개·정산 중에도 증강 상태를 바로 볼 수 있습니다.",
                () => Find("AugmentList"));
            Add("공개 결과 확인 완료",
                "오른쪽 <b>‘완료’</b>를 누르면 실제 정산으로 넘어갑니다. 전원이 완료하거나 <b>10초</b>가 지나면 정산합니다. 설명을 읽는 동안은 <color=#D9C7A0>연습 타이머가 멈춰 있습니다.</color>",
                () => Find("PhaseComplete"), () => Phase == Protocol.Result);
            Add("1라운드 정산",
                "실제 보유한 날의 일별 변동과 증강을 적용한 <b>최종 손익</b>입니다. 차트가 +20%에서 +25%로 움직였다면 그날의 변동은 <color=#D9C7A0>+5%p</color>입니다. 투자한 칸의 배정 금액에 적용합니다.",
                () => Find("LiveFeatureContent"));
            Add("2라운드로 이동",
                "<b>‘정산 확인 · 완료’</b>를 누르면 정산된 자산을 넘기고 보유 주식·예금은 초기화됩니다. 이제 <b>2라운드</b>로 이동해 두 번째 핵심 증강을 체험해 봅시다!",
                () => Find("CompleteResult"), () => Turn == 2 && Phase == StockRules.AugmentPhase);

            // ── 2라운드: 핵심 증강 체험 ② (분산) 하락장 탐색기 + 특수턴 안내 ──
            Add("증강 체험 ②: ‘하락장 탐색기’",
                "2라운드에는 <color=#2BB89C><b>(분산) 하락장 탐색기</b></color>를 체험합니다! 방금 쓴 ‘저격!’은 후보에서 제외됐고 매 턴 새 증강을 고릅니다. <b>‘이 증강 선택’</b>을 눌러 하락 전용 모드를 시작하세요.",
                () => Find("ChooseAugment_DOWNTURN_EXPLORER") ?? First("ChooseAugment_"),
                () => Phase == Protocol.Info);
            Add("하락 종목 확인하기",
                () => "<b>하락장 탐색기</b>는 주가가 <b>떨어질수록 수익</b>을 얻는 하락 전용 증강입니다(수익·손실 <color=#D9C7A0>2.5배</color>). 이번 라운드에서는 하락 구간이 뚜렷한 <b>" + downturnCompany + "</b>를 노려보겠습니다.",
                () => Chart("Card_" + downturnCompany));
            Add("2라운드 정보 탐색 완료",
                "오른쪽 <b>‘완료’</b>를 눌러 2라운드 실시간 매매로 들어가세요. 하락 전용 모드에서 주문 버튼이 어떻게 달라지는지 확인해 봅시다.",
                () => Find("PhaseComplete"), () => Phase == Protocol.Investment);
            Add("하락 전용 ‘모두 매도’ 진입",
                () => "<b>하락장 탐색기</b>를 고르면 왼쪽 버튼이 <b>‘모두 매도 / 매도’</b>(하락 베팅)로 바뀝니다! <b>" + downturnCompany + "</b>의 <b>‘모두 매도’</b>를 눌러 10주 하락 포지션에 진입하세요. <color=#CC9966>손실이 -50%에 닿으면 강제 종료됩니다.</color>",
                () => Find("LiveOrder_" + downturnCompany + "_0"),
                () => Shares(downturnCompany) < 0);
            Add("하락 구간 수익 2.5배 확인",
                () => "시간을 빠르게 돌려 <b>" + downturnCompany + "</b> 주가가 내려갈 때 수익이 어떻게 쌓이는지 확인합니다. 하락 폭의 <color=#5CD17A>2.5배</color>가 실시간 수익으로 반영됩니다!",
                () => Chart("ShareCard_" + downturnCompany),
                () => Portfolio.processedDay >= downturnCheckDay, speed: 5);
            Add("하락장 탐색기 효과 확인",
                () => "오른쪽 ‘내 증강’ 칸을 보세요! <b>" + downturnCompany + "</b> 주가가 떨어졌지만 <color=#5CD17A><b>+수익률 · ×2.5</b></color>가 실시간 적용되고 있습니다. 하락장에서도 역으로 큰 수익을 낼 수 있습니다.",
                () => Find("AugmentList"));
            Add("2라운드 30일차 마감",
                "나머지 날짜를 6배속으로 마무리하고 시장 공개로 넘어갑니다.",
                () => Find("Timer"), () => Phase == Protocol.Reveal, speed: 6);
            Add("2라운드 공개 완료",
                () => "전체 차트에서 <b>" + downturnCompany + "</b>의 하락 구간과 매도 포지션을 확인한 뒤 오른쪽 <b>‘완료’</b>를 눌러 정산으로 넘어가세요.",
                () => Find("PhaseComplete"), () => Phase == Protocol.Result);
            Add("2라운드 정산 확인",
                "<b>하락장 탐색기</b>의 <color=#5CD17A><b>2.5배 하락 수익</b></color>이 정산에 반영되었습니다! 이제 본 게임의 특수 규칙인 <b>특수턴 2종(3·5라운드)</b>을 알아보고 마칩니다.",
                () => Find("LiveFeatureContent"));
            Add("특수턴 ① 3라운드: 그래프 그리기",
                "<b>3라운드</b>는 <color=#D9C7A0><b>그래프 그리기 턴</b></color>입니다!\n① 정보 탐색 대신 <b>25초</b> 동안 1–30일 주가 그래프를 직접 그립니다.\n② <b>15초 익명 투표</b>(1–25일만 공개 · 결말 26–30일은 작가만 앎 · 몰표 배율 ×1.5–×2 · 적중 시 +2코인).\n③ 당선 그래프는 <b>BANK 제외 1개 기업에 비밀 적용</b>됩니다(공개 힌트 없음).",
                () => Find("TurnBox"));
            Add("특수턴 ② 5라운드: 계좌 교환(견제)",
                "<b>5라운드</b>는 <color=#FF5A5A><b>계좌 교환(견제) 턴</b></color>입니다!\n① <b>증강 선택 없이</b> 다음 자리 플레이어의 계좌를 대신 조종합니다.\n② 매매 손익은 원래 계좌 주인에게 귀속되므로 상대 수익률을 떨어뜨려 견제하세요.\n③ 수익률을 가장 크게 떨어뜨린 <b>견제왕</b>은 <color=#D9C7A0>내 시작 자산 × 하락률 × 50%</color> 보너스를 받습니다.",
                () => Find("TurnBox"));
            Add("튜토리얼 정산 마무리",
                "<b>‘정산 확인 · 완료’</b>를 눌러 2라운드 연습을 마무리하세요.",
                () => Find("CompleteResult"), () => Phase == Protocol.Ended);
            Add("튜토리얼 완료",
                "기본 조작, <b>저격!</b>, <b>하락장 탐색기</b>, <b>3·5라운드 특수턴</b>까지 모두 익혔습니다! 본 게임은 <color=#D9C7A0>6라운드 종료 후 총자산으로 순위</color>를 결정합니다. ‘마치기’를 누르면 처음 화면으로 돌아갑니다.",
                () => Find("LiveFeatureContent"));
        }
        private void SetLesson(int index)
        {
            step = index; lessons[step].Enter?.Invoke();
            RefreshGuide();
        }
        private void Advance() { if (step == lessons.Count - 1) Close(); else SetLesson(step + 1); }
        private void Update()
        {
            if (stopped || host == null) return;
            // An intended screen change (e.g. the lesson's Expand action) completes
            // its lesson before it can be mistaken for an unrelated overlay.
            if (!recovering && lessons[step].Done?.Invoke() == true) { Advance(); return; }
            string currentRecovery = RecoveryTarget()?.name ?? "";
            if (currentRecovery != recoveryName) RefreshGuide();
            if (!recovering) clock.Seconds += Time.unscaledDeltaTime * lessons[step].Speed;
            host.Pump(); CompletePeers(); host.Pump();
            if (!recovering && lessons[step].Done?.Invoke() == true) Advance();
        }
        private void CompletePeers()
        {
            int turn = Turn;
            string phase = Phase;
            for (int i = 1; i < 4; i++) {
                string key = turn + ":" + phase + ":" + i;
                if (peerActions.Contains(key)) continue;
                if (phase == StockRules.AugmentPhase) {
                    var candidates = market.GetPortfolio("P" + (i + 1)).candidates;
                    string pick = candidates.FirstOrDefault(a => a != "DOWNTURN_EXPLORER") ?? candidates[0];
                    Send(i, StockRules.Choose, new CommandPayload { augmentId = pick });
                }
                else if (phase == Protocol.Info || phase == Protocol.Reveal || phase == Protocol.Result) {
                    Send(i, "COMPLETE_PHASE");
                }
                else if (phase == Protocol.Investment) {
                    // 1라운드: 연습 참가자 1이 AI 6주 매수(저격! 체험 대상), 연습 참가자 2가 FOOD 4주 매수
                    if (turn == 1 && i == 1) SendPosition(i, "AI", 6);
                    else if (turn == 1 && i == 2) SendPosition(i, "FOOD", 4);
                    // 2라운드: 하락 대상 기업 잔여 물량을 충분히 남기고 다른 종목에 분산 매수
                    else if (turn == 2 && i == 1) SendPosition(i, downturnCompany == "AI" ? "FOOD" : "AI", 4);
                    else if (turn == 2 && i == 2) SendPosition(i, "BANK", 4);
                    else { peerActions.Add(key); continue; }
                }
                else continue;
                peerActions.Add(key);
            }
        }
        private void SendPosition(int actor, string company, int target)
            => Send(actor, StockRules.Position, new CommandPayload { shareOrders = new[] { new ShareOrder { companyId = company, targetShares = target } } });
        private void Send(int actor, string type, CommandPayload payload = null)
            => actors[actor].SendCommand(new Command { type = type, requestId = "tutorial-" + (++sequence), turn = host.Room.Snapshot().turn, payload = payload });
        public void Close()
        {
            if (stopped) return; stopped = true; Cleanup(); gameObject.SetActive(false); Destroy(gameObject); onClose?.Invoke();
        }
        private void Restart()
        {
            var container = parent; var callback = onClose;
            stopped = true; Cleanup(); gameObject.SetActive(false); Destroy(gameObject);
            var replacement = StartTutorial(container, callback);
            Restarted?.Invoke(replacement);
        }
        public event Action<GuidedTutorial> Restarted;
        private void Cleanup() { controller?.Dispose(); controller = null; host?.Dispose(); host = null; }
        private void OnDestroy() { Cleanup(); }
    }
}
