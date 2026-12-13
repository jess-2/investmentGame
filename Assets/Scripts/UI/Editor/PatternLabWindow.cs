using System;
using System.Collections.Generic;
using BlackWhale.Rules;
using BlackWhale.UI.Presentation;
using BlackWhale.UI.View;
using UnityEditor;
using UnityEngine;

namespace BlackWhale.UI.EditorTools
{
    // Independent diagnostic samples. No room, transport, scene switch, or play-mode dependency.
    public sealed partial class PatternLabWindow : EditorWindow
    {
        [SerializeField] private int seed = 20261108, turn = 1, mode = 1;
        [SerializeField] private bool highlight = true;
        [SerializeField] private bool showMarketCloseLine = true;
        [SerializeField] private int randomRevealStartDay = 0, randomRevealEndDay = 25;
        [SerializeField] private int randomRevealCompany; // 0: random company, 1..6: company, 7: all.
        [SerializeField] private int explorationInitialRevealDays = 5;
        [SerializeField] private int explorationMaxCoins = 15;
        [SerializeField] private bool enforceCoinLimit;
        [SerializeField] private bool bankAlwaysVisibleInExploration = true;
        [SerializeField] private bool showHiddenSection = true;
        private int remainingCoins = 15;
        private static readonly string[] RevealTargets = BuildRevealTargets();
        private static string[] BuildRevealTargets()
        {
            var targets = new List<string> { "랜덤 기업" };
            targets.AddRange(InvestmentRules.CompanyIds);
            targets.Add("모두");
            return targets.ToArray();
        }
        private readonly System.Random fogRandom = new System.Random();
        private string randomRevealMessage = "";
        private Vector2 scroll;
        private int selected = -1;
        private readonly HashSet<string> revealedMarketDays = new HashSet<string>();
        private bool marketFog;
        private float marketZoom = 1f;
        private double marketExtentBps = 500;
        private double marketCenterBps;
        private string panningCompany;
        private Rect panningRect;
        private Vector2 panStartMouse;
        private double panStartCenter, panSpan;
        private int renderedCardCount;
        private int renderedMarketCandleCount, renderedCloseLinePointCount;
        private GUIStyle cardTitle, cardNote, badgeStyle;
        private readonly List<StockPatternSample> samples = new List<StockPatternSample>();
        public IReadOnlyList<StockPatternSample> Samples => samples;
        private static readonly string[] PatternNames = { "박스권 · Rectangle", "M자 · Double Top", "W자 · Double Bottom", "깃발형 · Flag" };
        private static readonly string[] Turns = { "1턴", "2턴", "3턴", "4턴", "5턴", "6턴", "7턴", "8턴", "9턴", "10턴" };

        [MenuItem("BlackWhale/패턴 실험실", false, 120)]
        public static void Open()
        {
            var window = GetWindow<PatternLabWindow>("패턴 실험실", true, typeof(SceneView));
            window.minSize = new Vector2(1040, 680);
            window.mode = 1;
            window.Rebuild();
            window.StartExploration();
            window.Show();
        }

        private void OnEnable()
        {
            titleContent = new GUIContent("패턴 실험실");
            wantsMouseMove = true;
            wantsMouseEnterLeaveWindow = true;
            mode = Mathf.Clamp(mode, 1, 2);
            LoadAuthoringLibrary();
            Rebuild();
        }

        public void Configure(int newSeed, int newTurn, bool normalMarket = false)
        {
            seed = newSeed; turn = Math.Max(1, Math.Min(10, newTurn));
            mode = normalMarket ? 1 : 2; selected = -1; Rebuild(); Repaint();
        }

        private int ActiveHiddenStartDay
        {
            get
            {
                if (authoringLibrary?.baseSettings == null) return 26;
                authoringLibrary.baseSettings.EnsureRuleDefaults();
                return authoringLibrary.baseSettings.hiddenStartDay;
            }
        }

        private int ActiveHiddenEndDay
        {
            get
            {
                if (authoringLibrary?.baseSettings == null) return 30;
                authoringLibrary.baseSettings.EnsureRuleDefaults();
                return authoringLibrary.baseSettings.HiddenEndDay;
            }
        }

        private bool IsHiddenSectionDay(int day) => day >= ActiveHiddenStartDay && day <= ActiveHiddenEndDay;

        private void Rebuild()
        {
            samples.Clear();
            revealedMarketDays.Clear();
            randomRevealMessage = "";
            marketExtentBps = 50;
            if (mode == 1)
                foreach (string id in UiRules.CompanyIds)
                {
                    var sample = PatternMarketGenerator.Inspect(seed, turn, id, library: authoringLibrary);
                    samples.Add(sample);
                    foreach (int value in sample.DailyChangesBps)
                        marketExtentBps = Math.Max(marketExtentBps, Math.Abs((double)value));
                }
            marketExtentBps *= 1.24;
            if (mode == 1 && enforceCoinLimit && marketFog)
                ApplyExplorationInitialState();
        }

        private void StartExploration()
        {
            marketFog = true;
            showHiddenSection = false;
            enforceCoinLimit = true;
            ApplyExplorationInitialState();
            Repaint();
        }

        private void ApplyExplorationInitialState()
        {
            revealedMarketDays.Clear();
            explorationMaxCoins = Mathf.Clamp(explorationMaxCoins, 0, 100);
            explorationInitialRevealDays = Mathf.Clamp(explorationInitialRevealDays, 0, 25);
            remainingCoins = explorationMaxCoins;
            int first = Mathf.Clamp(Math.Max(1, Math.Min(randomRevealStartDay, randomRevealEndDay)), 1, 30);
            int last = Mathf.Clamp(Math.Max(randomRevealStartDay, randomRevealEndDay), first, 30);
            foreach (var sample in samples)
            {
                if (bankAlwaysVisibleInExploration && sample.CompanyId == "BANK")
                {
                    for (int day = 1; day <= 30; day++)
                        revealedMarketDays.Add(sample.CompanyId + ":" + day);
                    continue;
                }
                var pool = new List<int>();
                for (int day = first; day <= last; day++)
                    if (!IsHiddenSectionDay(day)) pool.Add(day);
                int count = Math.Min(explorationInitialRevealDays, pool.Count);
                for (int i = 0; i < count; i++)
                {
                    int pick = fogRandom.Next(pool.Count);
                    revealedMarketDays.Add(sample.CompanyId + ":" + pool[pick]);
                    pool.RemoveAt(pick);
                }
            }
            randomRevealMessage = $"정보탐색 초기화 · 기업당 {explorationInitialRevealDays}일 랜덤 공개 · 남은 코인 {remainingCoins}/{explorationMaxCoins}";
        }

        private void SetMarketFog(bool covered)
        {
            marketFog = covered;
            showHiddenSection = !covered;
            enforceCoinLimit = false;
            remainingCoins = explorationMaxCoins;
            revealedMarketDays.Clear();
            randomRevealMessage = covered ? "모든 안개를 씌웠습니다." : "모든 안개를 없앴습니다.";
            Repaint();
        }

        private void SetHiddenSectionVisible(bool visible)
        {
            showHiddenSection = visible;
            if (!visible)
            {
                foreach (var sample in samples)
                    for (int day = ActiveHiddenStartDay; day <= ActiveHiddenEndDay; day++)
                        revealedMarketDays.Remove(sample.CompanyId + ":" + day);
            }
            randomRevealMessage = visible
                ? $"HIDDEN 구간({ActiveHiddenStartDay}~{ActiveHiddenEndDay}일)을 표시합니다."
                : $"HIDDEN 구간({ActiveHiddenStartDay}~{ActiveHiddenEndDay}일)을 숨겼습니다.";
            Repaint();
        }

        private bool IsMarketDayHidden(string companyId, int day)
        {
            if (day <= 0) return false;
            if (revealedMarketDays.Contains(companyId + ":" + day)) return false;
            if (companyId != "BANK" && IsHiddenSectionDay(day)) return !showHiddenSection;
            return marketFog;
        }

        private bool TryRevealSpecificDay(string companyId, int day)
        {
            if (!IsMarketDayHidden(companyId, day)) return false;
            if (enforceCoinLimit)
            {
                if (remainingCoins <= 0)
                {
                    randomRevealMessage = "남은 코인이 없습니다. 정보탐색 초기화 또는 코인 제한 해제를 사용해 주세요.";
                    Repaint();
                    return false;
                }
                remainingCoins--;
            }
            revealedMarketDays.Add(companyId + ":" + day);
            randomRevealMessage = enforceCoinLimit
                ? $"{companyId} · {day}일차 공개 (남은 코인 {remainingCoins}/{explorationMaxCoins})"
                : $"{companyId} · {day}일차 공개";
            Repaint();
            return true;
        }

        private bool RevealRandomDayForCompany(string companyId)
        {
            if (enforceCoinLimit && remainingCoins <= 0)
            {
                randomRevealMessage = "남은 코인이 없습니다.";
                Repaint();
                return false;
            }
            int first = Mathf.Clamp(Math.Max(1, Math.Min(randomRevealStartDay, randomRevealEndDay)), 1, 30);
            int last = Mathf.Clamp(Math.Max(randomRevealStartDay, randomRevealEndDay), first, 30);
            var candidates = new List<int>();
            for (int day = first; day <= last; day++)
                if (IsMarketDayHidden(companyId, day)) candidates.Add(day);
            if (candidates.Count == 0)
            {
                randomRevealMessage = $"{companyId}: {first}~{last}일 범위에 남은 안개가 없습니다.";
                Repaint();
                return false;
            }
            int chosenDay = candidates[fogRandom.Next(candidates.Count)];
            return TryRevealSpecificDay(companyId, chosenDay);
        }

        private bool RevealRandomMarketFog()
        {
            if (enforceCoinLimit && remainingCoins <= 0)
            {
                randomRevealMessage = "남은 코인이 없습니다.";
                Repaint();
                return false;
            }
            int first = Mathf.Clamp(Math.Min(randomRevealStartDay, randomRevealEndDay), 0, 30);
            int last = Mathf.Clamp(Math.Max(randomRevealStartDay, randomRevealEndDay), 0, 30);
            var candidates = new List<KeyValuePair<string, int>>();
            bool all = randomRevealCompany == RevealTargets.Length - 1;
            var revealed = new List<string>();
            foreach (var sample in samples)
            {
                if (!all && randomRevealCompany > 0 && sample.CompanyId != InvestmentRules.CompanyIds[randomRevealCompany - 1]) continue;
                var companyCandidates = new List<KeyValuePair<string, int>>();
                for (int day = first; day <= last; day++)
                    if (IsMarketDayHidden(sample.CompanyId, day))
                        companyCandidates.Add(new KeyValuePair<string, int>(sample.CompanyId, day));
                if (all && companyCandidates.Count > 0)
                {
                    if (enforceCoinLimit && remainingCoins <= 0) break;
                    var chosenDay = companyCandidates[fogRandom.Next(companyCandidates.Count)];
                    revealedMarketDays.Add(chosenDay.Key + ":" + chosenDay.Value);
                    if (enforceCoinLimit) remainingCoins--;
                    revealed.Add($"{chosenDay.Key} · {chosenDay.Value}일");
                }
                else candidates.AddRange(companyCandidates);
            }
            if (all && revealed.Count > 0)
            {
                randomRevealMessage = string.Join(", ", revealed) + " 공개" +
                    (enforceCoinLimit ? $" (남은 코인 {remainingCoins}/{explorationMaxCoins})" : "");
                Repaint(); return true;
            }
            // Sampling only remaining fog is equivalent to retrying revealed days, without an unbounded loop.
            if (candidates.Count == 0)
            {
                randomRevealMessage = $"{first}~{last}일 범위에 남은 안개가 없습니다.";
                Repaint(); return false;
            }
            var chosen = candidates[fogRandom.Next(candidates.Count)];
            revealedMarketDays.Add(chosen.Key + ":" + chosen.Value);
            if (enforceCoinLimit) remainingCoins--;
            randomRevealMessage = $"{chosen.Key} · {chosen.Value}일차 공개" +
                (enforceCoinLimit ? $" (남은 코인 {remainingCoins}/{explorationMaxCoins})" : "");
            Repaint(); return true;
        }

        private int RemainingHiddenCount(string companyId, int first, int last)
        {
            int count = 0;
            for (int day = first; day <= last; day++)
                if (IsMarketDayHidden(companyId, day)) count++;
            return count;
        }

        private ChartVerticalRange MarketRange()
        {
            double extent = marketExtentBps / marketZoom;
            // Four equal intervals, with the same readable percentage ticks on every company.
            double roughStep = extent / 2;
            double magnitude = Math.Pow(10, Math.Floor(Math.Log10(roughStep)));
            double step = Math.Ceiling(roughStep / magnitude) * magnitude;
            return new ChartVerticalRange { MinBps = marketCenterBps - step * 2, MaxBps = marketCenterBps + step * 2 };
        }

        private bool HandleMarketPlotInput(Rect rect, string companyId, Event input)
        {
            if (panningCompany == companyId && panningRect == rect)
            {
                if (input.type == EventType.MouseDrag)
                {
                    marketCenterBps = panStartCenter + (input.mousePosition.y - panStartMouse.y) / rect.height * panSpan;
                    input.Use(); Repaint(); return true;
                }
                if (input.type == EventType.MouseUp)
                { panningCompany = null; input.Use(); Repaint(); return true; }
            }
            if (!rect.Contains(input.mousePosition)) return false;
            if (input.type == EventType.MouseDown && (input.button == 2 || input.button == 0 && input.alt))
            {
                panningCompany = companyId; panningRect = rect;
                panStartMouse = input.mousePosition; panStartCenter = marketCenterBps; panSpan = MarketRange().Span;
                input.Use(); return true;
            }
            if (input.type == EventType.ScrollWheel)
            {
                marketZoom = Mathf.Clamp(marketZoom * Mathf.Pow(1.12f, -input.delta.y), .1f, 100f);
                input.Use(); Repaint(); return true;
            }
            if (input.type == EventType.MouseDown && input.button == 0)
            {
                int day = Mathf.Clamp(Mathf.FloorToInt((input.mousePosition.x - rect.x) / rect.width * 31), 0, 30);
                if (IsMarketDayHidden(companyId, day))
                {
                    TryRevealSpecificDay(companyId, day);
                    input.Use(); return true;
                }
            }
            return false;
        }

        private void OnLostFocus() { panningCompany = null; }

        private void OnGUI()
        {
            var oldBackground = GUI.backgroundColor;
            var oldContent = GUI.contentColor;
            try
            {
                EditorGUI.DrawRect(new Rect(0, 0, position.width, position.height), Palette.Background);
                GUI.backgroundColor = Palette.AccentSoft;
                GUI.contentColor = Palette.Text;
                var title = GUILayoutUtility.GetRect(100, 44, GUILayout.ExpandWidth(true));
                EditorGUI.DrawRect(title, Palette.Card);
                GUI.Label(new Rect(title.x + 18, title.y + 7, title.width - 36, 30), "BLACK WHALE  /  패턴 실험실",
                    new GUIStyle(EditorStyles.boldLabel) { font = UiKit.BoldFont ?? UiKit.Font, fontSize = 20, normal = { textColor = Palette.Accent } });
                DrawLabContent();
            }
            finally { GUI.backgroundColor = oldBackground; GUI.contentColor = oldContent; }
        }

        private void DrawLabContent()
        {
            if (Event.current.type == EventType.Repaint) renderedCardCount = renderedMarketCandleCount = renderedCloseLinePointCount = 0;
            if (cardTitle == null)
            {
                cardTitle = new GUIStyle(EditorStyles.boldLabel) { font = UiKit.BoldFont ?? UiKit.Font }; cardTitle.normal.textColor = Palette.Accent;
                cardNote = new GUIStyle(EditorStyles.miniLabel) { font = UiKit.Font }; cardNote.normal.textColor = Palette.SubText;
                badgeStyle = new GUIStyle(EditorStyles.miniBoldLabel) { font = UiKit.BoldFont ?? UiKit.Font, alignment = TextAnchor.MiddleCenter };
                badgeStyle.normal.textColor = Palette.Text;
            }
            mode = Mathf.Clamp(mode, 1, 2);
            EditorGUI.BeginChangeCheck();
            int previousMode = mode;
            mode = GUILayout.Toolbar(mode - 1, new[] { "1. 패턴 보이기", "2. 패턴 수정하기" }, GUILayout.Height(34)) + 1;
            if (mode != previousMode)
            {
                EditorGUI.EndChangeCheck();
                selected = -1;
                Rebuild();
                Repaint();
                GUIUtility.ExitGUI();
            }
            if (mode == 2)
            {
                EditorGUI.EndChangeCheck();
                DrawPatternModifyTab();
                return;
            }
            DrawPatternViewerTab();
        }

        private void DrawPatternViewerTab()
        {
            // 1) 시드 · 턴 제어
            EditorGUI.BeginChangeCheck();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                seed = EditorGUILayout.IntField("시드", seed, GUILayout.Width(210));
                if (GUILayout.Button("◀ 이전", GUILayout.Width(58))) { seed--; GUI.changed = true; }
                if (GUILayout.Button("다음 ▶", GUILayout.Width(58))) { seed++; GUI.changed = true; }
                if (GUILayout.Button("새 시드", GUILayout.Width(70))) { seed = RandomMarketGenerator.NewSeed(); GUI.changed = true; }
                turn = EditorGUILayout.Popup(turn - 1, Turns, GUILayout.Width(65)) + 1;
                if (GUILayout.Button("다시 생성", GUILayout.Width(76))) GUI.changed = true;
                GUILayout.FlexibleSpace();
                highlight = GUILayout.Toggle(highlight, "패턴 구간 강조", GUILayout.Width(108));
                showMarketCloseLine = GUILayout.Toggle(showMarketCloseLine, "꺾은선", GUILayout.Width(62));
                if (GUILayout.Button("배율 초기화", GUILayout.Width(82))) { marketZoom = 1f; marketCenterBps = 0; Repaint(); }
            }
            if (EditorGUI.EndChangeCheck()) { selected = -1; Rebuild(); }

            // 2) 안개 · 정보탐색(코인) · HIDDEN 제어
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("정보탐색 초기화 (랜덤 공개 + 코인)", GUILayout.Width(220), GUILayout.Height(24)))
                        StartExploration();
                    if (GUILayout.Button("안개 모두 없애기", GUILayout.Width(115), GUILayout.Height(24)))
                        SetMarketFog(false);
                    if (GUILayout.Button("안개 모두 씌우기", GUILayout.Width(115), GUILayout.Height(24)))
                        SetMarketFog(true);

                    var prevBg = GUI.backgroundColor;
                    GUI.backgroundColor = showHiddenSection ? new Color(.55f, .40f, .88f) : Palette.AccentSoft;
                    if (GUILayout.Button(showHiddenSection ? $"HIDDEN 숨기기 ({ActiveHiddenStartDay}~{ActiveHiddenEndDay}일)" : $"HIDDEN 보기 ({ActiveHiddenStartDay}~{ActiveHiddenEndDay}일)",
                        GUILayout.Width(175), GUILayout.Height(24)))
                        SetHiddenSectionVisible(!showHiddenSection);
                    GUI.backgroundColor = prevBg;

                    GUILayout.FlexibleSpace();
                    string coinLabel = enforceCoinLimit
                        ? $"남은 코인: {remainingCoins} / {explorationMaxCoins}"
                        : $"코인 제한 해제 (최대 {explorationMaxCoins})";
                    GUILayout.Label(coinLabel, cardTitle, GUILayout.Width(180));
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("초기 랜덤 공개", GUILayout.Width(84));
                    explorationInitialRevealDays = Mathf.Clamp(EditorGUILayout.IntField(explorationInitialRevealDays, GUILayout.Width(36)), 0, 25);
                    GUILayout.Label("일 · 최대 코인", GUILayout.Width(76));
                    int nextMaxCoins = Mathf.Clamp(EditorGUILayout.IntField(explorationMaxCoins, GUILayout.Width(38)), 0, 100);
                    if (nextMaxCoins != explorationMaxCoins)
                    {
                        explorationMaxCoins = nextMaxCoins;
                        remainingCoins = Math.Min(remainingCoins, explorationMaxCoins);
                    }
                    enforceCoinLimit = GUILayout.Toggle(enforceCoinLimit, "코인 제한", GUILayout.Width(76));
                    bankAlwaysVisibleInExploration = GUILayout.Toggle(bankAlwaysVisibleInExploration, "BANK 전체 공개", GUILayout.Width(110));

                    GUILayout.Space(8);
                    GUILayout.Label("탐색 범위", GUILayout.Width(56));
                    randomRevealStartDay = Mathf.Clamp(EditorGUILayout.IntField(randomRevealStartDay, GUILayout.Width(34)), 0, 30);
                    GUILayout.Label("~", GUILayout.Width(12));
                    randomRevealEndDay = Mathf.Clamp(EditorGUILayout.IntField(randomRevealEndDay, GUILayout.Width(34)), 0, 30);
                    GUILayout.Label("일", GUILayout.Width(18));
                    randomRevealCompany = EditorGUILayout.Popup(randomRevealCompany, RevealTargets, GUILayout.Width(82));
                    string revealBtnLabel = enforceCoinLimit ? "랜덤 1칸 제거 (-1코인)" : "랜덤 안개 1칸 제거";
                    if (GUILayout.Button(revealBtnLabel, GUILayout.Width(145)))
                        RevealRandomMarketFog();
                }

                if (!string.IsNullOrEmpty(randomRevealMessage))
                    EditorGUILayout.LabelField(randomRevealMessage, cardNote);
            }

            EditorGUILayout.LabelField(
                $"게임 정보탐색 화면 배치 (상: AI·BIO·SPACE / 하: BANK·FOOD·AUTO) · 안개 칸 클릭 또는 카드 우측 '탐색' 버튼으로 1칸씩 공개 · 카드 제목 클릭: 확대 · 휠: 세로 확대({marketZoom:0.##}배) · 가운데/Alt+드래그: 세로 이동",
                EditorStyles.miniLabel);

            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (selected >= 0 && selected < samples.Count)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label($"선택한 기업 상세 · {samples[selected].CompanyId}", cardTitle);
                    if (GUILayout.Button("상세 닫기", GUILayout.Width(90))) selected = -1;
                }
                if (selected >= 0)
                {
                    Rect detail = GUILayoutUtility.GetRect(100, 300, GUILayout.ExpandWidth(true));
                    DrawCard(detail, samples[selected], true, allowExploreButton: true);
                }
            }

            const int columns = 3;
            int rows = (samples.Count + columns - 1) / columns;
            for (int row = 0; row < rows; row++)
            {
                float cardHeight = Mathf.Max(200, (position.height - 295) / 2);
                Rect strip = GUILayoutUtility.GetRect(100, cardHeight + 8, GUILayout.ExpandWidth(true));
                float width = (strip.width - 16) / columns;
                for (int column = 0; column < columns; column++)
                {
                    int index = row * columns + column; if (index >= samples.Count) continue;
                    Rect card = new Rect(strip.x + column * (width + 8), strip.y, width, cardHeight);
                    DrawCard(card, samples[index], index == selected, allowExploreButton: true);
                    if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && card.Contains(Event.current.mousePosition))
                    { selected = index == selected ? -1 : index; Event.current.Use(); Repaint(); }
                }
            }
            EditorGUILayout.EndScrollView();
            if (Event.current.type == EventType.MouseMove || Event.current.type == EventType.MouseLeaveWindow) Repaint();
        }

        private void DrawCard(Rect card, StockPatternSample sample, bool active, bool allowExploreButton = false)
        {
            if (Event.current.type == EventType.Repaint) renderedCardCount++;
            EditorGUI.DrawRect(card, active ? Palette.Accent : Palette.CardBorder);
            EditorGUI.DrawRect(new Rect(card.x + 2, card.y + 2, card.width - 4, card.height - 4), Palette.Screen);

            float exploreBtnWidth = allowExploreButton ? 96f : 0f;
            var header = new Rect(card.x + 10, card.y + 6, card.width - 20 - exploreBtnWidth, 20);
            bool bankFullyVisible = sample.CompanyId == "BANK" && !IsMarketDayHidden("BANK", 30);
            string patternTitle = (!marketFog || showHiddenSection || bankFullyVisible)
                ? (sample.CustomPatternName ?? PatternNames[(int)sample.Pattern])
                : "정보 탐색 중";
            GUI.Label(header, sample.CompanyId + "   " + patternTitle, cardTitle);

            int limitBps = authoringLibrary?.volatility?.DailyLimitBps(sample.CompanyId) ?? new StockVolatilitySettings().DailyLimitBps(sample.CompanyId);
            int first = Mathf.Clamp(Math.Max(1, Math.Min(randomRevealStartDay, randomRevealEndDay)), 1, 30);
            int last = Mathf.Clamp(Math.Max(randomRevealStartDay, randomRevealEndDay), first, 30);
            int remainFog = RemainingHiddenCount(sample.CompanyId, first, last);
            string subInfo = $"±{limitBps / 100f:0.##}%p · {CompanyInfo.Volatility(sample.CompanyId)}" +
                (marketFog ? $" · 남은 안개 {remainFog}일" : $" · 시드 {sample.Seed}");
            GUI.Label(new Rect(header.x, header.y + 19, card.width - 20 - exploreBtnWidth, 18), subInfo, cardNote);

            if (allowExploreButton)
            {
                Rect btnRect = new Rect(card.xMax - exploreBtnWidth - 6, card.y + 8, exploreBtnWidth, 24);
                bool canExplore = remainFog > 0 && (!enforceCoinLimit || remainingCoins > 0);
                using (new EditorGUI.DisabledScope(!canExplore))
                {
                    if (GUI.Button(btnRect, enforceCoinLimit ? "탐색 (-1코인)" : "랜덤 1칸"))
                    {
                        RevealRandomDayForCompany(sample.CompanyId);
                        GUIUtility.ExitGUI();
                    }
                }
            }

            Rect plot = new Rect(card.x + 57, card.y + 46, card.width - 67, card.height - 72);
            var range = MarketRange();
            for (int tick = 0; tick <= 4; tick++)
            {
                double value = range.MaxBps - range.Span * tick / 4;
                GUI.Label(new Rect(card.x + 3, plot.y + plot.height * tick / 4 - 8, 53, 16),
                    (value / 100).ToString("0.##") + "%", cardNote);
            }
            DrawPlot(plot, sample);

            string footer;
            if (sample.CompanyId == "BANK" && (sample.PatternId == "bank-flat-up" || sample.PatternId == "bank-flat-down"))
            {
                int totalBps = sample.DailyChangesBps[30] - sample.DailyChangesBps[sample.StartDay];
                footer = $"횡보(1~{sample.StartDay}일) → {(sample.BoxDirection >= 0 ? "우상향" : "우하향")}({sample.StartDay + 1}~30일 · {totalBps / 100f:+0.#;-0.#;0}%p) · HIDDEN 없음";
            }
            else
            {
                string hiddenText = showHiddenSection
                    ? "HIDDEN " + sample.Hidden + (sample.HiddenEventDays > 0 ? $" ({sample.HiddenEventStartDay}~{sample.HiddenEventStartDay + sample.HiddenEventDays - 1}일)" : "")
                    : $"HIDDEN 숨김 ({sample.HiddenStartDay}~{sample.HiddenEndDay}일)";
                footer = sample.Outcome == StockPatternOutcome.Unstructured
                    ? "형태 없는 추세·횡보 경로"
                    : ((!marketFog || showHiddenSection)
                        ? $"주 패턴: {sample.StartDay}~{sample.EndDay}일 · {hiddenText}"
                        : $"0일차 기준 · {hiddenText}");
            }
            GUI.Label(new Rect(card.x + 10, card.yMax - 20, card.width - 20, 18), footer, cardNote);
        }

        private void DrawPlot(Rect rect, StockPatternSample sample)
        {
            EditorGUIUtility.AddCursorRect(rect, MouseCursor.Pan);
            HandleMarketPlotInput(rect, sample.CompanyId, Event.current);
            GUI.BeginGroup(rect);
            rect = new Rect(0, 0, rect.width, rect.height);
            EditorGUI.DrawRect(rect, Palette.Background);
            var range = MarketRange();
            float X(int day) => rect.x + (day + .5f) / 31 * rect.width;
            float Y(int bps) => rect.yMax - (float)((bps - range.MinBps) / range.Span) * rect.height;

            if (highlight && !marketFog && sample.Outcome != StockPatternOutcome.Unstructured)
                EditorGUI.DrawRect(new Rect(rect.x + sample.StartDay / 31f * rect.width, rect.y,
                    (sample.EndDay - sample.StartDay + 1) / 31f * rect.width, rect.height), new Color(Palette.Accent.r, Palette.Accent.g, Palette.Accent.b, .08f));

            // HIDDEN 구간 표시(보기 상태일 때 연한 보라색 하이라이트, BANK는 HIDDEN 없음)
            if (showHiddenSection && sample.CompanyId != "BANK")
            {
                int hStart = Mathf.Clamp(sample.HiddenStartDay, 1, 30);
                int hEnd = Mathf.Clamp(sample.HiddenEndDay, hStart, 30);
                EditorGUI.DrawRect(new Rect(rect.x + hStart / 31f * rect.width, rect.y,
                    (hEnd - hStart + 1) / 31f * rect.width, rect.height), new Color(.58f, .38f, .92f, .12f));
            }

            Handles.BeginGUI();
            Handles.color = Palette.Grid;
            foreach (float fraction in new[] { .25f, .5f, .75f })
                Handles.DrawLine(new Vector3(rect.x, rect.y + fraction * rect.height), new Vector3(rect.xMax, rect.y + fraction * rect.height));
            Handles.color = Palette.SubText;
            Handles.DrawDottedLine(new Vector3(rect.x, Y(0)), new Vector3(rect.xMax, Y(0)), 4);
            var points = new Vector3[31];
            for (int day = 0; day <= 30; day++) points[day] = new Vector3(X(day), Y(sample.DailyChangesBps[day]));
            Handles.EndGUI();

            for (int day = 0; day <= 30; day++)
            {
                if (IsMarketDayHidden(sample.CompanyId, day)) continue;
                int open = sample.DailyChangesBps[Math.Max(0, day - 1)], close = sample.DailyChangesBps[day];
                float height = Math.Max(2, Math.Abs(Y(open) - Y(close)));
                EditorGUI.DrawRect(new Rect(X(day) - rect.width / 31 * .31f, (Y(open) + Y(close)) / 2 - height / 2, rect.width / 31 * .62f, height),
                    close > open ? (Color)BarChartGraphic.UpColor : close < open ? (Color)BarChartGraphic.DownColor : (Color)BarChartGraphic.FlatColor);
                if (Event.current.type == EventType.Repaint) renderedMarketCandleCount++;
            }

            if (showMarketCloseLine)
            {
                Handles.BeginGUI();
                Handles.color = new Color(.30f, .82f, .94f);
                // Only join consecutive revealed days; a visible fragment must never point toward a hidden price.
                for (int day = 0; day <= 30; day++)
                {
                    if (IsMarketDayHidden(sample.CompanyId, day)) continue;
                    int start = day;
                    while (day < 30 && !IsMarketDayHidden(sample.CompanyId, day + 1)) day++;
                    int count = day - start + 1;
                    if (count < 2) continue;
                    var visiblePoints = new Vector3[count];
                    Array.Copy(points, start, visiblePoints, 0, count);
                    Handles.DrawAAPolyLine(2, visiblePoints);
                    if (Event.current.type == EventType.Repaint) renderedCloseLinePointCount += count;
                }
                Handles.EndGUI();
            }

            float DayEdge(int day) => Mathf.Round(day / 31f * rect.width * EditorGUIUtility.pixelsPerPoint) / EditorGUIUtility.pixelsPerPoint;
            for (int day = 1; day <= 30; day++)
            {
                if (!IsMarketDayHidden(sample.CompanyId, day)) continue;
                bool isHiddenBand = sample.CompanyId != "BANK" && IsHiddenSectionDay(day);
                int start = day;
                while (day < 30 && IsMarketDayHidden(sample.CompanyId, day + 1) && (sample.CompanyId != "BANK" && IsHiddenSectionDay(day + 1)) == isHiddenBand) day++;
                // Paint adjacent hidden days as one solid, pixel-aligned span to avoid fractional-width seams.
                var fog = new Rect(DayEdge(start), rect.y, DayEdge(day + 1) - DayEdge(start), rect.height);
                EditorGUI.DrawRect(fog, isHiddenBand ? new Color(.24f, .19f, .33f, 1) : new Color(.22f, .25f, .30f, 1));
                EditorGUIUtility.AddCursorRect(fog, MouseCursor.Link);
                if (isHiddenBand && fog.width >= 36)
                    GUI.Label(fog, "HIDDEN", badgeStyle ?? cardNote);
            }

            // Keep the solid cover underneath; day boundaries are strokes, never gaps in the fog.
            float borderWidth = 1f / EditorGUIUtility.pixelsPerPoint;
            for (int day = 1; day <= 30; day++)
            {
                if (!IsMarketDayHidden(sample.CompanyId, day)) continue;
                bool isHiddenBand = sample.CompanyId != "BANK" && IsHiddenSectionDay(day);
                var fog = new Rect(DayEdge(day), rect.y, DayEdge(day + 1) - DayEdge(day), rect.height);
                Color border = isHiddenBand ? new Color(.48f, .36f, .66f, 1) : new Color(.40f, .45f, .52f, 1);
                EditorGUI.DrawRect(new Rect(fog.x, fog.y, borderWidth, fog.height), border);
                if (day == 30 || !IsMarketDayHidden(sample.CompanyId, day + 1))
                    EditorGUI.DrawRect(new Rect(fog.xMax - borderWidth, fog.y, borderWidth, fog.height), border);
                if (fog.Contains(Event.current.mousePosition) && Event.current.type != EventType.MouseLeaveWindow)
                    EditorGUI.DrawRect(fog, new Color(.60f, .78f, 1f, .18f));
                string tip = enforceCoinLimit
                    ? $"{sample.CompanyId} · {day}일차 · 클릭하여 안개 제거 (1코인 소모)"
                    : $"{sample.CompanyId} · {day}일차 · 클릭하여 안개 없애기";
                GUI.Label(fog, new GUIContent("", tip), GUIStyle.none);
            }

            foreach (int day in new[] { 0, 10, 20, 30 })
                GUI.Label(new Rect(Mathf.Clamp(X(day) - 10, rect.x, rect.xMax - 30), rect.yMax - 17, 30, 16), day + "일", cardNote);
            GUI.EndGroup();
        }
    }
}
