using System;
using System.Collections.Generic;
using System.IO;
using BlackWhale.Rules;
using BlackWhale.UI.Dev;
using BlackWhale.UI.Presentation;
using BlackWhale.UI.View;
using UnityEditor;
using UnityEngine;

namespace BlackWhale.UI.EditorTools
{
    public sealed partial class PatternLabWindow
    {
        private const string LibraryPath = "Assets/Resources/StockPatternLibrary.json";
        [SerializeField] private StockPatternLibrary authoringLibrary = new StockPatternLibrary();
        [SerializeField] private CustomStockPattern draft = new CustomStockPattern();
        [SerializeField] private List<Vector2> drawingPoints = new List<Vector2>();
        [SerializeField] private List<int> connectedPoints = new List<int>();
        [SerializeField] private List<int> pointAdditionOrder = new List<int>();
        [SerializeField] private int authorCompany;
        [SerializeField] private int probabilityGroup; // 0: 위험형(AI,BIO,SPACE), 1: 안정형(FOOD,AUTO,BANK)
        [SerializeField] private int modifySubTab; // 0: 변동폭·생성규칙, 1: 패턴 확률 조정(기본·사용자·HIDDEN), 2: 패턴 수정·추가
        private int dragPoint = -1;
        private Vector2 rulesScroll, probScroll, authorScroll, libraryScroll;
        private string authorMessage = "";
        private string volatilityMessage = "";
        private string probabilityMessage = "";
        private int previewCandleCount;

        // Retained for deterministic comparison helpers and existing tests.
        [SerializeField] private int comparisonMode = 2;
        [SerializeField] private int comparisonSeedCount = 6, comparisonSeedStep = 1;
        private bool ComparisonSeedRangeValid => (long)seed + (Mathf.Clamp(comparisonSeedCount, 2, 24) - 1) * (long)Mathf.Clamp(comparisonSeedStep, 1, 1000000) <= int.MaxValue;
        [SerializeField] private int combinationPattern, combinationHidden;
        private static readonly HiddenPatternKind?[] HiddenChoices = { null, HiddenPatternKind.UpDown, HiddenPatternKind.DownUp,
            HiddenPatternKind.Decline, HiddenPatternKind.Lightning, HiddenPatternKind.Crash, HiddenPatternKind.None };
        private static readonly int[] StableHiddenIndices = { 0, 1, 2 };
        private static readonly int[] VolatileHiddenIndices = { 0, 3, 4, 5 };
        private static readonly int[] BankHiddenIndices = { 0, 6 };
        private int[] CompanyHiddenIndices => InvestmentRules.CompanyIds[authorCompany] == "BANK" ? BankHiddenIndices
            : InvestmentRules.CompanyIds[authorCompany] == "FOOD" || InvestmentRules.CompanyIds[authorCompany] == "AUTO"
                ? StableHiddenIndices : VolatileHiddenIndices;
        private void NormalizeHiddenSelection()
        {
            if (Array.IndexOf(CompanyHiddenIndices, combinationHidden) < 0) combinationHidden = 0;
        }

        private int CanvasDays => Math.Max(30, draft.startDay + draft.TotalDays);
        private int DrawingDay(Vector2 point) => Mathf.RoundToInt(point.x * CanvasDays);
        private Vector2 SnapDrawingPoint(Vector2 point)
            => new Vector2(Mathf.Round(Mathf.Clamp01(point.x) * CanvasDays) / CanvasDays, Mathf.Clamp(point.y, -1, 1));

        private void LoadAuthoringLibrary()
        {
            authoringLibrary = StockPatternLibraryResource.Load();
            if (authoringLibrary.volatility == null) authoringLibrary.volatility = new StockVolatilitySettings();
            if (authoringLibrary.baseSettings == null) authoringLibrary.baseSettings = new BasePatternSettings();
            authoringLibrary.baseSettings.EnsureRuleDefaults();
            ClearHiddenPinned();
            if (draft.vertices.Count >= 2 && connectedPoints.Count == drawingPoints.Count) RestoreDrawing();
            Undo.undoRedoPerformed -= AuthoringUndo;
            Undo.undoRedoPerformed += AuthoringUndo;
        }
        private void OnDisable() { Undo.undoRedoPerformed -= AuthoringUndo; }
        private void AuthoringUndo() { dragPoint = -1; Repaint(); }

        private void DrawPatternModifyTab()
        {
            if (authoringLibrary.volatility == null) authoringLibrary.volatility = new StockVolatilitySettings();
            if (authoringLibrary.baseSettings == null) authoringLibrary.baseSettings = new BasePatternSettings();
            authoringLibrary.baseSettings.EnsureRuleDefaults();

            modifySubTab = Mathf.Clamp(modifySubTab, 0, 2);
            modifySubTab = GUILayout.Toolbar(modifySubTab,
                new[] { "변동폭 · 생성 규칙", "패턴 확률 조정 (기본 · 사용자 · HIDDEN)", "패턴 수정 · 추가" },
                GUILayout.Height(28));

            switch (modifySubTab)
            {
                case 0: DrawVolatilityAndRuleSettings(); break;
                case 1: DrawPatternProbabilityTab(); break;
                default: DrawAuthoringEditor(); break;
            }
        }

        private static int ClampedIntRow(string label, int value, int min, int max, string suffix = "")
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                int next = EditorGUILayout.IntField(label, value);
                if (!string.IsNullOrEmpty(suffix)) GUILayout.Label(suffix, EditorStyles.miniLabel, GUILayout.Width(80));
                return Mathf.Clamp(next, min, max);
            }
        }

        private static void ClampedRangeRow(string label, ref int minVal, ref int maxVal, int absMin, int absMax, string unit)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(label, GUILayout.Width(210));
                int nextMin = Mathf.Clamp(EditorGUILayout.IntField(minVal, GUILayout.Width(55)), absMin, absMax);
                GUILayout.Label("~", GUILayout.Width(14));
                int nextMax = Mathf.Clamp(EditorGUILayout.IntField(maxVal, GUILayout.Width(55)), nextMin, absMax);
                GUILayout.Label($"{unit}  (허용 {absMin}~{absMax}{unit})", EditorStyles.miniLabel);
                minVal = nextMin;
                maxVal = nextMax;
            }
        }

        private static void ClampedBpsRangeRow(string label, ref int minBps, ref int maxBps, float absMinPct, float absMaxPct)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(label, GUILayout.Width(210));
                float nextMin = EditorGUILayout.FloatField(minBps / 100f, GUILayout.Width(55));
                GUILayout.Label("~", GUILayout.Width(14));
                float nextMax = EditorGUILayout.FloatField(maxBps / 100f, GUILayout.Width(55));
                GUILayout.Label($"%p  (허용 {absMinPct:0.##}~{absMaxPct:0.##}%p)", EditorStyles.miniLabel);
                if (!float.IsNaN(nextMin) && !float.IsInfinity(nextMin))
                    minBps = Mathf.RoundToInt(Mathf.Clamp(nextMin, absMinPct, absMaxPct) * 100f);
                if (!float.IsNaN(nextMax) && !float.IsInfinity(nextMax))
                    maxBps = Mathf.RoundToInt(Mathf.Clamp(nextMax, minBps / 100f, absMaxPct) * 100f);
            }
        }

        private void DrawVolatilityAndRuleSettings()
        {
            Undo.RecordObject(this, "변동폭 및 패턴 생성 규칙 편집");
            var vol = authoringLibrary.volatility;
            var cfg = authoringLibrary.baseSettings;
            cfg.EnsureRuleDefaults();

            rulesScroll = EditorGUILayout.BeginScrollView(rulesScroll);
            EditorGUI.BeginChangeCheck();

            // 1) 기업별 1일 변동폭 (%p)
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("1. 기업별 1일 변동폭 (%p)", cardTitle);
                EditorGUILayout.LabelField("각 기업의 통상 1일 최대 변동폭을 %p 단위로 조정합니다(100 bps = 1%p). 실제 게임과 미리보기에 동일하게 적용됩니다.", EditorStyles.wordWrappedMiniLabel);
                string[] companies = UiRules.CompanyIds;
                float oldLabelWidth = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 105;
                try
                {
                    for (int row = 0; row < 2; row++)
                        using (new EditorGUILayout.HorizontalScope())
                            for (int column = 0; column < 3; column++)
                            {
                                string company = companies[row * 3 + column];
                                float value = EditorGUILayout.FloatField(company + " ± (%p)", vol.DailyLimitBps(company) / 100f);
                                if (!float.IsNaN(value) && !float.IsInfinity(value))
                                    vol.SetDailyLimitBps(company, Mathf.RoundToInt(Mathf.Clamp(value, .01f, 100) * 100));
                            }
                }
                finally { EditorGUIUtility.labelWidth = oldLabelWidth; }

                EditorGUILayout.Space(4);
                using (new EditorGUILayout.HorizontalScope())
                {
                    double surge = EditorGUILayout.DoubleField("기본 급등락 배율 (×)", cfg.surgeMultiplier);
                    if (!double.IsNaN(surge) && !double.IsInfinity(surge)) cfg.surgeMultiplier = Math.Max(1, Math.Min(10, surge));
                    double quiet = EditorGUILayout.DoubleField("전조·평온 배율 (×)", cfg.quietMultiplier);
                    if (!double.IsNaN(quiet) && !double.IsInfinity(quiet)) cfg.quietMultiplier = Math.Max(0.01, Math.Min(1, quiet));
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    double stableMul = EditorGUILayout.DoubleField("안정형 HIDDEN 배율 (FOOD/AUTO ×)", cfg.stableHiddenMultiplier);
                    if (!double.IsNaN(stableMul) && !double.IsInfinity(stableMul)) cfg.stableHiddenMultiplier = Math.Max(0.5, Math.Min(10, stableMul));
                    double volMul = EditorGUILayout.DoubleField("변동형 HIDDEN 배율 (AI/BIO/SPACE ×)", cfg.volatileHiddenMultiplier);
                    if (!double.IsNaN(volMul) && !double.IsInfinity(volMul)) cfg.volatileHiddenMultiplier = Math.Max(0.5, Math.Min(10, volMul));
                }
            }

            EditorGUILayout.Space(4);

            // 2) 기본 패턴 시스템 생성 규칙
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("2. 기본 패턴 시작일 · 구간 길이 · 구간 내 길이 규칙", cardTitle);
                EditorGUILayout.LabelField("시스템이 기본 패턴(M / W / 박스권 / FLAG)을 배치할 때 사용하는 시작일, 전체 구간 길이, 세부 구간 길이를 조정합니다.", EditorStyles.wordWrappedMiniLabel);
                ClampedRangeRow("기본 패턴 시작일 범위", ref cfg.baseStartMinDay, ref cfg.baseStartMaxDay, 0, 25, "일");
                ClampedRangeRow("기본 패턴 전체 구간 길이", ref cfg.baseDurationMin, ref cfg.baseDurationMax, 4, 30, "일");
                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField("유형별 구간 내 길이", EditorStyles.boldLabel);
                ClampedRangeRow("M / W · 각 구간 길이 (4구간)", ref cfg.mwMinSegmentDays, ref cfg.mwMaxSegmentDays, 1, 20, "일");
                ClampedRangeRow("박스권 · 꼭짓점 개수", ref cfg.rectMinVertices, ref cfg.rectMaxVertices, 3, 20, "개");
                cfg.rectMinSegmentDays = ClampedIntRow("박스권 · 구간 내 최소 길이", cfg.rectMinSegmentDays, 1, 10, "일");
                ClampedRangeRow("박스권 · 끝부분 반전 급등락 일수", ref cfg.rectMinReversalDays, ref cfg.rectMaxReversalDays, 0, 5, "일");
                ClampedRangeRow("FLAG · 깃발(횡보대) 개수", ref cfg.flagMinCount, ref cfg.flagMaxCount, 1, 5, "개");
                ClampedRangeRow("FLAG · 횡보 구간 내 길이", ref cfg.flagMinPlateauDays, ref cfg.flagMaxPlateauDays, 1, 20, "일");
                ClampedRangeRow("FLAG · 급등락 구간 내 길이", ref cfg.flagMinSurgeDays, ref cfg.flagMaxSurgeDays, 1, 10, "일");
            }

            EditorGUILayout.Space(4);

            // 3) HIDDEN 패턴 시스템 생성 규칙
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("3. HIDDEN 패턴 시작일 · 구간 길이 · 구간 내 길이 규칙", cardTitle);
                EditorGUILayout.LabelField("HIDDEN 이벤트가 시작되는 날짜, 전체 HIDDEN 길이, 전조 길이 및 유형별 이벤트 길이를 조정합니다.", EditorStyles.wordWrappedMiniLabel);
                cfg.hiddenStartDay = ClampedIntRow("HIDDEN 시작일", cfg.hiddenStartDay, 15, 30, "일 (15~30)");
                int maxHiddenLen = 31 - cfg.hiddenStartDay;
                cfg.hiddenLength = ClampedIntRow("HIDDEN 구간 길이", cfg.hiddenLength, 1, maxHiddenLen, $"일 → {cfg.hiddenStartDay}~{cfg.HiddenEndDay}일");
                int maxPrelude = Math.Min(10, cfg.hiddenStartDay - 1);
                cfg.hiddenPreludeDays = ClampedIntRow("전조(Prelude) 길이 (Lightning/Crash)", cfg.hiddenPreludeDays, 0, maxPrelude,
                    cfg.hiddenPreludeDays > 0 ? $"일 → {cfg.hiddenStartDay - cfg.hiddenPreludeDays}~{cfg.hiddenStartDay - 1}일" : "없음");
                ClampedRangeRow("Lightning · 급등 구간 내 길이", ref cfg.lightningMinDays, ref cfg.lightningMaxDays, 1, cfg.hiddenLength, "일");
                ClampedRangeRow("Crash · 급락 구간 내 길이", ref cfg.crashMinDays, ref cfg.crashMaxDays, 1, cfg.hiddenLength, "일");
                int maxSplit = Math.Max(1, cfg.hiddenLength - 1);
                ClampedRangeRow("UpDown/DownUp · 전환점(1차 구간 길이)", ref cfg.stableSplitMinDays, ref cfg.stableSplitMaxDays, 1, maxSplit, "일");
            }

            EditorGUILayout.Space(4);

            // 4) BANK 전용 2종 패턴 규칙 (횡보 + 우상향 / 횡보 + 우하향)
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("4. BANK 전용 2종 패턴 규칙 (횡보 + 우상향 / 횡보 + 우하향)", cardTitle);
                EditorGUILayout.LabelField("BANK는 기존 4종 패턴 대신 초반 잔파동 횡보 후 완만한 우상향 또는 우하향으로 진행합니다. 전체 공개를 유지하는 대신 누적 변동폭을 작게 유지합니다.", EditorStyles.wordWrappedMiniLabel);
                ClampedRangeRow("횡보 → 추세 전환일 범위", ref cfg.bankTurnMinDay, ref cfg.bankTurnMaxDay, 1, 29, "일");
                ClampedBpsRangeRow("횡보 구간 잔파동 범위", ref cfg.bankFlatWaveMinBps, ref cfg.bankFlatWaveMaxBps, 0.01f, 5f);
                ClampedBpsRangeRow("추세 구간 누적 변동폭", ref cfg.bankTrendMinTotalBps, ref cfg.bankTrendMaxTotalBps, 1f, 60f);
            }

            EditorGUILayout.Space(4);

            // 5) 안정형(FOOD · AUTO) 상승 패턴·구간 강화 규칙
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("5. 안정형(FOOD · AUTO) 내부 상승 방향 확률", cardTitle);
                EditorGUILayout.LabelField("FOOD · AUTO의 박스권 방향(상승/수평/하강), 끝단 반전, FLAG 상승 시작, DownUp 초반 전환(1~2일) 우대 확률을 조정합니다.", EditorStyles.wordWrappedMiniLabel);
                float rectUp = EditorGUILayout.Slider("박스권 · 상승 방향 (%)", (float)cfg.stableRectUpPercent, 0f, 100f);
                cfg.stableRectUpPercent = Math.Round(rectUp, 2);
                float maxFlat = (float)Math.Max(0, 100 - cfg.stableRectUpPercent);
                float rectFlat = EditorGUILayout.Slider("박스권 · 수평 방향 (%)", Mathf.Min((float)cfg.stableRectFlatPercent, maxFlat), 0f, maxFlat);
                cfg.stableRectFlatPercent = Math.Round(rectFlat, 2);
                double rectDown = Math.Round(Math.Max(0, 100 - cfg.stableRectUpPercent - cfg.stableRectFlatPercent), 2);
                EditorGUILayout.LabelField($"박스권 · 하강 방향 (자동): {rectDown:0.##}%", EditorStyles.miniLabel);
                cfg.stableRectUpReversalPercent = Math.Round(EditorGUILayout.Slider("박스권 · 상승 끝 급락 반전 (%)", (float)cfg.stableRectUpReversalPercent, 0f, 100f), 2);
                cfg.stableRectDownReversalPercent = Math.Round(EditorGUILayout.Slider("박스권 · 하강 끝 급등 반전 (%)", (float)cfg.stableRectDownReversalPercent, 0f, 100f), 2);
                cfg.stableFlagUpStartPercent = Math.Round(EditorGUILayout.Slider("FLAG · 상승 시작 확률 (%)", (float)cfg.stableFlagUpStartPercent, 0f, 100f), 2);
                cfg.stableDownUpEarlySplitPercent = Math.Round(EditorGUILayout.Slider("DownUp · 1~2일 초반 전환 우대 (%)", (float)cfg.stableDownUpEarlySplitPercent, 0f, 100f), 2);
            }

            if (EditorGUI.EndChangeCheck())
            {
                volatilityMessage = "변경한 변동폭·규칙이 미리보기에 반영되었습니다. '저장'을 눌러야 새 게임부터 적용됩니다.";
                Repaint();
            }

            EditorGUILayout.EndScrollView();

            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                if (GUILayout.Button("변동폭 기본값 복원", GUILayout.Height(30)))
                {
                    Undo.RecordObject(this, "변동폭 기본값 복원");
                    authoringLibrary.volatility = new StockVolatilitySettings();
                    volatilityMessage = "기업별 1일 변동폭을 기본값으로 복원했습니다. 저장하면 적용됩니다.";
                    Repaint();
                }
                if (GUILayout.Button("생성 규칙 기본값 복원", GUILayout.Height(30)))
                {
                    Undo.RecordObject(this, "생성 규칙 기본값 복원");
                    authoringLibrary.baseSettings.ResetRulesToDefault();
                    volatilityMessage = "기본/HIDDEN 생성 규칙을 기본값으로 복원했습니다. 저장하면 적용됩니다.";
                    Repaint();
                }
                if (GUILayout.Button("변동폭 · 규칙 저장", GUILayout.Height(30)))
                {
                    volatilityMessage = WriteLibrary() ? "변동폭·규칙 저장 완료 · 새 게임부터 적용됩니다." : authorMessage;
                    Repaint(); GUIUtility.ExitGUI();
                }
            }
            if (!string.IsNullOrEmpty(volatilityMessage))
                EditorGUILayout.LabelField(volatilityMessage, EditorStyles.miniLabel);
        }

        private void DrawPatternProbabilityTab()
        {
            probabilityGroup = Mathf.Clamp(probabilityGroup, 0, 1);
            bool riskyGroup = probabilityGroup == 0;
            string[] groupCompanies = riskyGroup ? RiskyGroupCompanies : StableGroupCompanies;
            string groupTitle = riskyGroup ? "위험형 (AI · BIO · SPACE)" : "안정형 (FOOD · AUTO · BANK)";

            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                GUILayout.Label("기업 묶음", EditorStyles.boldLabel, GUILayout.Width(64));
                int nextGroup = GUILayout.Toolbar(probabilityGroup,
                    new[] { "위험형 (AI · BIO · SPACE)", "안정형 (FOOD · AUTO · BANK)" }, GUILayout.Height(24));
                if (nextGroup != probabilityGroup)
                {
                    probabilityGroup = nextGroup;
                    riskyGroup = probabilityGroup == 0;
                    groupCompanies = riskyGroup ? RiskyGroupCompanies : StableGroupCompanies;
                    groupTitle = riskyGroup ? "위험형 (AI · BIO · SPACE)" : "안정형 (FOOD · AUTO · BANK)";
                    probabilityMessage = "";
                }
                if (GUILayout.Button("이 묶음 기본·사용자 균등 복원", GUILayout.Width(185), GUILayout.Height(24)))
                {
                    Undo.RecordObject(this, "묶음 패턴 확률 균등 복원");
                    foreach (var p in authoringLibrary.patterns)
                    {
                        if (p.isBasePattern) p.SetGroupProbability(riskyGroup, false, 0);
                        else if (Array.IndexOf(groupCompanies, p.companyId) >= 0) { p.useCustomProbability = false; p.probabilityPercent = 0; }
                    }
                    probabilityMessage = groupTitle + "의 기본·사용자 지정 확률을 균등 분배로 복원했습니다. 저장하면 적용됩니다.";
                    Repaint();
                }
            }

            EditorGUILayout.HelpBox(
                $"{groupTitle} 묶음의 기본 패턴, 사용자 패턴, HIDDEN 패턴 확률을 각각 별도로 조정합니다. "
                + "기본 패턴은 선택한 묶음(위험형 / 안정형)마다 서로 다른 확률을 가질 수 있으며, '확률 지정'을 꺼둔 패턴들이 나머지(100% − 지정 합계)를 균등 분배합니다.",
                MessageType.Info);

            probScroll = EditorGUILayout.BeginScrollView(probScroll);
            DrawGroupPatternProbabilities(riskyGroup, groupCompanies, groupTitle);
            if (!riskyGroup)
            {
                EditorGUILayout.Space(8);
                DrawBankProbabilitySection();
            }
            EditorGUILayout.Space(8);
            DrawGroupHiddenProbabilitySection(riskyGroup);
            EditorGUILayout.EndScrollView();

            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                string repCompany = groupCompanies[0];
                var available = authoringLibrary.AvailablePatterns(repCompany);
                double specifiedSum = 0;
                int autoCount = 0;
                foreach (var p in available)
                {
                    if (!p.isBasePattern) continue;
                    if (p.HasCustomProbabilityFor(repCompany)) specifiedSum += p.CustomProbabilityFor(repCompany);
                    else autoCount++;
                }
                EditorGUILayout.LabelField($"{groupTitle} 기본 지정 합계: {specifiedSum:0.##}% · 자동 분배 기본 패턴: {autoCount}개", EditorStyles.boldLabel);
                if (GUILayout.Button("패턴 · HIDDEN 확률 저장", GUILayout.Width(185), GUILayout.Height(30)))
                {
                    probabilityMessage = WriteLibrary() ? "패턴 및 HIDDEN 확률 저장 완료 · 새 게임부터 적용됩니다." : authorMessage;
                    Repaint(); GUIUtility.ExitGUI();
                }
            }
            if (!string.IsNullOrEmpty(probabilityMessage))
                EditorGUILayout.LabelField(probabilityMessage, EditorStyles.wordWrappedMiniLabel);
        }

        private void DrawGroupPatternProbabilities(bool riskyGroup, string[] groupCompanies, string groupTitle)
        {
            string repCompany = groupCompanies[0];
            var repAvailable = authoringLibrary.AvailablePatterns(repCompany);
            double[] repProbabilities;
            string probError = null;
            try
            {
                repProbabilities = authoringLibrary.Probabilities(repCompany);
                foreach (string c in groupCompanies) authoringLibrary.Probabilities(c);
            }
            catch (Exception ex) { repProbabilities = new double[repAvailable.Count]; probError = ex.Message; }

            int baseCount = authoringLibrary.BasePatternCount(repCompany);
            string baseSectionLabel = riskyGroup
                ? $"기본 패턴 확률 · {groupTitle} ({baseCount}개)"
                : $"기본 패턴 확률 · FOOD · AUTO ({baseCount}개 · BANK는 아래 전용 2종 사용)";
            EditorGUILayout.LabelField(baseSectionLabel, cardTitle);
            foreach (var pattern in authoringLibrary.patterns)
            {
                if (!pattern.isBasePattern) continue;
                int index = repAvailable.IndexOf(pattern);
                double effective = index >= 0 && index < repProbabilities.Length ? repProbabilities[index] : 0;
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        string label = pattern.name + "  ·  " + (index >= 0 ? effective.ToString("0.##") + "%" : "후보 제외");
                        if (GUILayout.Button(label, GUILayout.Height(26)))
                        {
                            pointAdditionOrder.Clear();
                            draft = pattern.Copy();
                            RestoreDrawing();
                            authorMessage = "저장된 패턴을 불러왔습니다.";
                            modifySubTab = 2;
                            Repaint(); GUIUtility.ExitGUI();
                        }
                        bool nextEnabled = GUILayout.Toggle(pattern.enabled, "활성", GUILayout.Width(48));
                        if (nextEnabled != pattern.enabled)
                        {
                            Undo.RecordObject(this, "패턴 활성 전환");
                            pattern.enabled = nextEnabled;
                            probabilityMessage = "미리보기 중 · 저장하면 적용됩니다.";
                            Repaint(); GUIUtility.ExitGUI();
                        }
                    }
                    if (index < 0)
                    {
                        EditorGUILayout.LabelField("후보 제외 (비활성 또는 30일 초과)", EditorStyles.miniLabel);
                        continue;
                    }
                    bool hasSpecified = pattern.HasCustomProbabilityFor(repCompany);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        bool specified = EditorGUILayout.ToggleLeft("확률 지정", hasSpecified, GUILayout.Width(82));
                        if (specified != hasSpecified)
                        {
                            Undo.RecordObject(this, "묶음 기본 패턴 확률 지정 전환");
                            pattern.SetGroupProbability(riskyGroup, specified, Math.Round(effective, 2));
                            probabilityMessage = "미리보기 중 · 저장하면 적용됩니다.";
                            Repaint(); GUIUtility.ExitGUI();
                        }
                        if (specified)
                        {
                            double maxAllowed = 100;
                            foreach (string c in groupCompanies)
                            {
                                double other = 0;
                                foreach (var candidate in authoringLibrary.AvailablePatterns(c))
                                    if (candidate != pattern && candidate.HasCustomProbabilityFor(c))
                                        other += candidate.CustomProbabilityFor(c);
                                maxAllowed = Math.Min(maxAllowed, Math.Max(0, 100 - other));
                            }
                            double currentVal = pattern.CustomProbabilityFor(repCompany);
                            double value = EditorGUILayout.Slider((float)currentVal, 0, (float)maxAllowed);
                            if (!double.IsNaN(value) && !double.IsInfinity(value))
                            {
                                value = Math.Round(Math.Max(0, Math.Min(maxAllowed, value)), 2);
                                if (Math.Abs(value - currentVal) > 0.0001)
                                {
                                    Undo.RecordObject(this, "묶음 기본 패턴 확률 변경");
                                    pattern.SetGroupProbability(riskyGroup, true, value);
                                    probabilityMessage = "미리보기 중 · 저장하면 적용됩니다.";
                                    Repaint(); GUIUtility.ExitGUI();
                                }
                            }
                            GUILayout.Label("%", GUILayout.Width(16));
                        }
                        else
                        {
                            GUILayout.Label("자동 분배 " + effective.ToString("0.##") + "%", EditorStyles.miniLabel);
                        }
                    }
                }
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField($"사용자 패턴 확률 · {groupTitle}", cardTitle);
            bool anyUser = false;
            foreach (var pattern in authoringLibrary.patterns)
            {
                if (pattern.isBasePattern || Array.IndexOf(groupCompanies, pattern.companyId) < 0) continue;
                anyUser = true;
                string c = pattern.companyId;
                var cAvailable = authoringLibrary.AvailablePatterns(c);
                double[] cProbs;
                try { cProbs = authoringLibrary.Probabilities(c); }
                catch { cProbs = new double[cAvailable.Count]; }
                int index = cAvailable.IndexOf(pattern);
                double effective = index >= 0 && index < cProbs.Length ? cProbs[index] : 0;
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        string label = $"[{c}] {pattern.name}  ·  " + (index >= 0 ? effective.ToString("0.##") + "%" : "후보 제외");
                        if (GUILayout.Button(label, GUILayout.Height(26)))
                        {
                            SelectAuthorCompany(Array.IndexOf(InvestmentRules.CompanyIds, c));
                            pointAdditionOrder.Clear();
                            draft = pattern.Copy();
                            RestoreDrawing();
                            authorMessage = "저장된 패턴을 불러왔습니다.";
                            modifySubTab = 2;
                            Repaint(); GUIUtility.ExitGUI();
                        }
                        bool nextEnabled = GUILayout.Toggle(pattern.enabled, "활성", GUILayout.Width(48));
                        if (nextEnabled != pattern.enabled)
                        {
                            Undo.RecordObject(this, "사용자 패턴 활성 전환");
                            pattern.enabled = nextEnabled;
                            probabilityMessage = "미리보기 중 · 저장하면 적용됩니다.";
                            Repaint(); GUIUtility.ExitGUI();
                        }
                    }
                    if (index < 0)
                    {
                        EditorGUILayout.LabelField("후보 제외 (비활성 또는 30일 초과)", EditorStyles.miniLabel);
                        continue;
                    }
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        bool specified = EditorGUILayout.ToggleLeft("확률 지정", pattern.useCustomProbability, GUILayout.Width(82));
                        if (specified != pattern.useCustomProbability)
                        {
                            Undo.RecordObject(this, "사용자 패턴 확률 지정 전환");
                            pattern.useCustomProbability = specified;
                            if (specified) pattern.probabilityPercent = Math.Round(effective, 2);
                            probabilityMessage = "미리보기 중 · 저장하면 적용됩니다.";
                            Repaint(); GUIUtility.ExitGUI();
                        }
                        if (specified)
                        {
                            double other = 0;
                            foreach (var candidate in cAvailable)
                                if (candidate != pattern && candidate.HasCustomProbabilityFor(c))
                                    other += candidate.CustomProbabilityFor(c);
                            double maxAllowed = Math.Max(0, 100 - other);
                            double value = EditorGUILayout.Slider((float)pattern.probabilityPercent, 0, (float)maxAllowed);
                            if (!double.IsNaN(value) && !double.IsInfinity(value))
                            {
                                value = Math.Round(Math.Max(0, Math.Min(maxAllowed, value)), 2);
                                if (Math.Abs(value - pattern.probabilityPercent) > 0.0001)
                                {
                                    Undo.RecordObject(this, "사용자 패턴 확률 변경");
                                    pattern.probabilityPercent = value;
                                    probabilityMessage = "미리보기 중 · 저장하면 적용됩니다.";
                                    Repaint(); GUIUtility.ExitGUI();
                                }
                            }
                            GUILayout.Label("%", GUILayout.Width(16));
                        }
                        else
                        {
                            GUILayout.Label("자동 분배 " + effective.ToString("0.##") + "%", EditorStyles.miniLabel);
                        }
                    }
                }
            }
            if (!anyUser)
                EditorGUILayout.LabelField("이 묶음에 저장된 사용자 패턴 없음", EditorStyles.miniLabel);
            if (!string.IsNullOrEmpty(probError))
                EditorGUILayout.HelpBox(probError, MessageType.Warning);
        }

        private void DrawBankProbabilitySection()
        {
            if (authoringLibrary.baseSettings == null) authoringLibrary.baseSettings = new BasePatternSettings();
            authoringLibrary.baseSettings.EnsureRuleDefaults();
            var cfg = authoringLibrary.baseSettings;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"BANK 전용 2종 패턴 확률 (전환 {cfg.bankTurnMinDay}~{cfg.bankTurnMaxDay}일 · 누적 {cfg.bankTrendMinTotalBps / 100f:0.##}~{cfg.bankTrendMaxTotalBps / 100f:0.##}%p)", cardTitle);
                    if (GUILayout.Button("BANK 기본값 복원 (60/40)", GUILayout.Width(175)))
                    {
                        Undo.RecordObject(this, "BANK 확률 복원");
                        cfg.bankUptrendPercent = 60;
                        probabilityMessage = "BANK 우상향/우하향 확률을 기본값(60% / 40%)으로 복원했습니다. 저장하면 적용됩니다.";
                        Repaint();
                    }
                }
                EditorGUILayout.LabelField("BANK는 기존 4종 패턴 대신 '횡보 + 우상향'과 '횡보 + 우하향' 2가지 패턴으로만 생성됩니다(최대 10주 · 모든 증강 적용).", EditorStyles.wordWrappedMiniLabel);
                EditorGUI.BeginChangeCheck();
                float up = EditorGUILayout.Slider("횡보 + 우상향 (%)", (float)cfg.bankUptrendPercent, 0, 100);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(this, "BANK 우상향 확률 변경");
                    cfg.bankUptrendPercent = Math.Round(up, 2);
                    probabilityMessage = "미리보기 중 · 저장하면 새 게임부터 적용됩니다.";
                    Repaint();
                }
                double down = Math.Round(100 - cfg.bankUptrendPercent, 2);
                EditorGUILayout.LabelField($"횡보 + 우하향 (%): {down:0.##}%  (자동 맞춤)", EditorStyles.miniLabel);
            }
        }

        private void NewDrawing(int preset = -1)
        {
            string company = InvestmentRules.CompanyIds[authorCompany];
            modifySubTab = 2;
            pointAdditionOrder.Clear();
            draft = preset < 0 ? new CustomStockPattern { companyId = company } : CustomStockPattern.Preset(company, preset);
            draft.isBasePattern = preset >= 0;
            RestoreDrawing();
            authorMessage = "";
        }

        private void SelectAuthorCompany(int company)
        {
            authorCompany = Math.Max(0, Math.Min(InvestmentRules.CompanyIds.Length - 1, company));
            draft.companyId = InvestmentRules.CompanyIds[authorCompany];
            probabilityMessage = "";
        }

        private void ShowBasePatternMenu()
        {
            var menu = new GenericMenu();
            string[] names = { "M", "W", "FLAG", "박스권" };
            for (int i = 0; i < names.Length; i++)
            {
                int preset = i;
                menu.AddItem(new GUIContent(names[i]), false, () =>
                {
                    Undo.RecordObject(this, "기본 패턴 추가");
                    NewDrawing(preset); Repaint();
                });
            }
            menu.ShowAsContext();
        }

        private void DrawPatternProbabilities(bool allowOpenInEditor = false)
        {
            string company = InvestmentRules.CompanyIds[authorCompany];
            var available = authoringLibrary.AvailablePatterns(company);
            double[] probabilities;
            string probError = null;
            try { probabilities = authoringLibrary.Probabilities(company); }
            catch (Exception ex) { probabilities = new double[available.Count]; probError = ex.Message; }

            int baseCount = authoringLibrary.BasePatternCount(company);
            EditorGUILayout.LabelField("기본 패턴 (" + baseCount + "개 · 모든 기업 공유)", cardTitle);
            DrawSavedPatternGroup(true, company, available, probabilities, allowOpenInEditor);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField($"사용자 패턴 ({company} 전용)", cardTitle);
            if (!authoringLibrary.patterns.Exists(p => p.companyId == company && !p.isBasePattern))
                EditorGUILayout.LabelField("저장된 사용자 패턴 없음", EditorStyles.miniLabel);
            DrawSavedPatternGroup(false, company, available, probabilities, allowOpenInEditor);
            if (!string.IsNullOrEmpty(probError))
                EditorGUILayout.HelpBox(probError, MessageType.Warning);
        }

        private void DrawSavedPatternGroup(bool basic, string company, List<CustomStockPattern> available, double[] probabilities, bool allowOpenInEditor)
        {
            foreach (var pattern in authoringLibrary.patterns)
            {
                if (pattern.isBasePattern != basic || (!basic && pattern.companyId != company)) continue;
                int index = available.IndexOf(pattern);
                double effective = index >= 0 && index < probabilities.Length ? probabilities[index] : 0;
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        string label = pattern.name + "  ·  " + (index >= 0 ? effective.ToString("0.##") + "%" : "후보 제외");
                        if (GUILayout.Button(label, GUILayout.Height(26)))
                        {
                            pointAdditionOrder.Clear();
                            draft = pattern.Copy();
                            RestoreDrawing();
                            authorMessage = "저장된 패턴을 불러왔습니다.";
                            if (allowOpenInEditor) modifySubTab = 2;
                            Repaint(); GUIUtility.ExitGUI();
                        }
                        if (allowOpenInEditor)
                        {
                            bool nextEnabled = GUILayout.Toggle(pattern.enabled, "활성", GUILayout.Width(48));
                            if (nextEnabled != pattern.enabled)
                            {
                                Undo.RecordObject(this, "패턴 활성 전환");
                                pattern.enabled = nextEnabled;
                                probabilityMessage = "미리보기 중 · 저장하면 적용됩니다.";
                                Repaint(); GUIUtility.ExitGUI();
                            }
                        }
                    }
                    if (index < 0)
                    {
                        EditorGUILayout.LabelField("후보 제외 (비활성 또는 30일 초과)", EditorStyles.miniLabel);
                        continue;
                    }
                    bool riskyGroup = CustomStockPattern.IsRiskyCompany(company);
                    bool hasSpecified = pattern.HasCustomProbabilityFor(company);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        bool specified = EditorGUILayout.ToggleLeft("확률 지정", hasSpecified, GUILayout.Width(82));
                        if (specified != hasSpecified)
                        {
                            Undo.RecordObject(this, "패턴 확률 지정 전환");
                            pattern.SetGroupProbability(riskyGroup, specified, Math.Round(effective, 2));
                            probabilityMessage = "미리보기 중 · 저장하면 적용됩니다.";
                            Repaint(); GUIUtility.ExitGUI();
                        }
                        if (specified)
                        {
                            double other = 0;
                            foreach (var candidate in available)
                                if (candidate != pattern && candidate.HasCustomProbabilityFor(company)) other += candidate.CustomProbabilityFor(company);
                            double maxAllowed = Math.Max(0, 100 - other);
                            double currentVal = pattern.CustomProbabilityFor(company);
                            double value = allowOpenInEditor
                                ? EditorGUILayout.Slider((float)currentVal, 0, (float)maxAllowed)
                                : EditorGUILayout.DoubleField(currentVal);
                            if (!double.IsNaN(value) && !double.IsInfinity(value))
                            {
                                value = Math.Round(Math.Max(0, Math.Min(maxAllowed, value)), 2);
                                if (Math.Abs(value - currentVal) > 0.0001)
                                {
                                    Undo.RecordObject(this, "패턴 확률 변경");
                                    pattern.SetGroupProbability(riskyGroup, true, value);
                                    probabilityMessage = "미리보기 중 · 저장하면 적용됩니다.";
                                    Repaint(); GUIUtility.ExitGUI();
                                }
                            }
                            GUILayout.Label("%", GUILayout.Width(16));
                        }
                        else
                        {
                            GUILayout.Label("자동 분배 " + effective.ToString("0.##") + "%", EditorStyles.miniLabel);
                        }
                    }
                }
            }
        }

        private void RestoreDrawing()
        {
            var restoredOrder = new List<int>();
            foreach (int index in pointAdditionOrder)
            {
                int order = connectedPoints.IndexOf(index);
                if (order >= 0 && order < draft.vertices.Count) restoredOrder.Add(order);
            }
            drawingPoints.Clear(); connectedPoints.Clear(); pointAdditionOrder.Clear(); dragPoint = -1;
            if (draft.vertices.Count == 0) return;
            double low = draft.vertices[0], high = low;
            foreach (double value in draft.vertices) { low = Math.Min(low, value); high = Math.Max(high, value); }
            int day = 0;
            for (int i = 0; i < draft.vertices.Count; i++)
            {
                if (i > 0) day += draft.segmentDays[i - 1];
                float x = (float)(draft.startDay + day) / CanvasDays;
                float y = high > low ? (float)((draft.vertices[i] - low) / (high - low) * 1.6 - .8) : 0;
                drawingPoints.Add(new Vector2(x, y)); connectedPoints.Add(i);
            }
            if (restoredOrder.Count == drawingPoints.Count) pointAdditionOrder.AddRange(restoredOrder);
            else for (int i = 0; i < drawingPoints.Count; i++) pointAdditionOrder.Add(i);
        }

        private void ResetGraph()
        {
            drawingPoints.Clear(); connectedPoints.Clear(); pointAdditionOrder.Clear();
            draft.vertices.Clear(); draft.segmentDays.Clear(); draft.startDay = 0;
            dragPoint = -1; authorMessage = "";
        }

        private void DeleteLastPoint()
        {
            if (connectedPoints.Count > 0) RemoveDrawingPoint(connectedPoints[connectedPoints.Count - 1]);
        }

        private void DeleteLastAddedPoint()
        {
            if (pointAdditionOrder.Count > 0) RemoveDrawingPoint(pointAdditionOrder[pointAdditionOrder.Count - 1]);
            else if (drawingPoints.Count > 0) RemoveDrawingPoint(drawingPoints.Count - 1);
        }

        private void RemoveDrawingPoint(int index)
        {
            connectedPoints.Remove(index); pointAdditionOrder.Remove(index); drawingPoints.RemoveAt(index);
            for (int i = 0; i < connectedPoints.Count; i++) if (connectedPoints[i] > index) connectedPoints[i]--;
            for (int i = 0; i < pointAdditionOrder.Count; i++) if (pointAdditionOrder[i] > index) pointAdditionOrder[i]--;
            dragPoint = -1; authorMessage = "";
            SynchronizeCurve();
            if (connectedPoints.Count == 0) draft.startDay = 0;
        }

        private void SynchronizeCurve()
        {
            int axisDays = CanvasDays;
            draft.vertices.Clear(); draft.segmentDays.Clear();
            if (connectedPoints.Count > 0) draft.startDay = Mathf.RoundToInt(drawingPoints[connectedPoints[0]].x * axisDays);
            foreach (int index in connectedPoints) draft.vertices.Add(drawingPoints[index].y);
            for (int i = 1; i < connectedPoints.Count; i++)
                draft.segmentDays.Add(Math.Max(1, Mathf.RoundToInt(drawingPoints[connectedPoints[i]].x * axisDays) - Mathf.RoundToInt(drawingPoints[connectedPoints[i - 1]].x * axisDays)));
            if (CanvasDays != axisDays)
                for (int i = 0; i < drawingPoints.Count; i++)
                    drawingPoints[i] = new Vector2(drawingPoints[i].x * axisDays / CanvasDays, drawingPoints[i].y);
        }

        private void DrawAuthoringEditor()
        {
            Undo.RecordObject(this, "주가 패턴 편집");
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                int displayIndex = Array.IndexOf(UiRules.CompanyIds, InvestmentRules.CompanyIds[authorCompany]);
                int chosen = EditorGUILayout.Popup("기업", displayIndex, UiRules.CompanyIds, GUILayout.Width(270));
                if (chosen != displayIndex)
                {
                    SelectAuthorCompany(Array.IndexOf(InvestmentRules.CompanyIds, UiRules.CompanyIds[chosen]));
                    Repaint(); GUIUtility.ExitGUI();
                }
                GUILayout.FlexibleSpace();
            }
            EditorGUILayout.HelpBox("왼쪽 목록에서 기존 패턴을 클릭해 수정하거나 새 패턴을 추가하세요. 1칸 = 1일 · 빈 곳 클릭: 점 추가·연결 · 점 드래그: 이동 · 기본 패턴은 모든 기업에, 사용자 패턴은 선택 기업에만 적용됩니다.", MessageType.Info);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(250)))
                {
                    EditorGUILayout.LabelField("패턴 추가", EditorStyles.boldLabel);
                    if (GUILayout.Button("빈 그래프 · 사용자 패턴 추가", GUILayout.Height(30)))
                    { NewDrawing(); Repaint(); GUIUtility.ExitGUI(); }
                    if (GUILayout.Button("기본 패턴 추가 (M/W/FLAG/박스권)", GUILayout.Height(28))) ShowBasePatternMenu();
                    EditorGUILayout.Space();
                    libraryScroll = EditorGUILayout.BeginScrollView(libraryScroll);
                    DrawPatternProbabilities(allowOpenInEditor: false);
                    EditorGUILayout.EndScrollView();
                    if (GUILayout.Button("확률 변경 저장", GUILayout.Height(26)))
                    {
                        probabilityMessage = WriteLibrary() ? "확률 저장 완료 · 새 게임부터 적용됩니다." : authorMessage;
                        Repaint(); GUIUtility.ExitGUI();
                    }
                    if (!string.IsNullOrEmpty(probabilityMessage)) EditorGUILayout.LabelField(probabilityMessage, EditorStyles.wordWrappedMiniLabel);
                }
                using (new EditorGUILayout.VerticalScope())
                {
                    authorScroll = EditorGUILayout.BeginScrollView(authorScroll);
                    draft.companyId = InvestmentRules.CompanyIds[authorCompany];
                    EditorGUILayout.LabelField("패턴 종류", draft.isBasePattern ? "기본 패턴 · 모든 기업 공유" : "사용자 패턴 · 선택 기업 전용");
                    draft.name = EditorGUILayout.TextField("패턴 이름", draft.name);
                    draft.enabled = EditorGUILayout.Toggle("게임 후보에 포함", draft.enabled);
                    if (draft.isBasePattern)
                    {
                        draft.baseShape = (BasePatternShape)EditorGUILayout.Popup("생성 규칙", (int)BaseStockPatternGenerator.Shape(draft),
                            new[] { "직접 그린 모양 유지", "M", "W", "박스권", "FLAG" });
                        if (draft.baseShape != BasePatternShape.Authored)
                        {
                            using (new EditorGUILayout.HorizontalScope())
                            {
                                seed = EditorGUILayout.IntField("미리보기 시드", seed);
                                if (GUILayout.Button("새 시드로 변형 미리보기", GUILayout.Width(160))) seed = RandomMarketGenerator.NewSeed();
                            }
                            EditorGUILayout.HelpBox("시작일·구간 길이·구간 내 길이는 '변동폭 · 생성 규칙' 탭의 설정을 따릅니다. M/W는 아래 첫 5점의 높이를 사용합니다.", MessageType.Info);
                        }
                    }
                    Rect canvas = GUILayoutUtility.GetRect(200, 270, GUILayout.ExpandWidth(true));
                    DrawAuthorCanvas(canvas);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("그래프 초기화")) { ResetGraph(); Repaint(); GUIUtility.ExitGUI(); }
                        using (new EditorGUI.DisabledScope(drawingPoints.Count == 0))
                        {
                            if (GUILayout.Button("마지막 점 삭제")) { DeleteLastPoint(); Repaint(); GUIUtility.ExitGUI(); }
                            if (GUILayout.Button("방금 추가한 점 삭제")) { DeleteLastAddedPoint(); Repaint(); GUIUtility.ExitGUI(); }
                        }
                    }
                    string firstDay = connectedPoints.Count > 0 ? draft.startDay + "일" : "—";
                    string lastDay = connectedPoints.Count > 0 ? (draft.startDay + draft.TotalDays) + "일" : "—";
                    EditorGUILayout.LabelField("점 " + drawingPoints.Count + "개 · 시작 " + firstDay + " · 종료 " + lastDay);
                    Rect preview = GUILayoutUtility.GetRect(100, 160, GUILayout.ExpandWidth(true));
                    DrawAuthoredPreview(preview);
                    if (BaseStockPatternGenerator.Shape(draft) == BasePatternShape.Authored && draft.startDay + draft.TotalDays > 30)
                        EditorGUILayout.HelpBox("마지막 점이 30일을 초과하면 저장·미리보기만 가능하며 게임 후보에서 제외됩니다.", MessageType.Warning);
                    var shape = BaseStockPatternGenerator.Shape(draft);
                    int requiredPoints = shape == BasePatternShape.M || shape == BasePatternShape.W ? 5 : 2;
                    bool connected = draft.vertices.Count >= requiredPoints && connectedPoints.Count == drawingPoints.Count;
                    using (new EditorGUI.DisabledScope(!connected || string.IsNullOrWhiteSpace(draft.name)))
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button(draft.isBasePattern ? "저장 · 모든 기업 반영" : "저장 · 게임 후보 반영", GUILayout.Height(30))) { SaveDraft(false); Repaint(); GUIUtility.ExitGUI(); }
                        if (GUILayout.Button("복사본으로 저장", GUILayout.Height(30))) { SaveDraft(true); Repaint(); GUIUtility.ExitGUI(); }
                    }
                    using (new EditorGUI.DisabledScope(!authoringLibrary.patterns.Exists(p => p.id == draft.id && (p.isBasePattern || p.companyId == InvestmentRules.CompanyIds[authorCompany]))))
                        if (GUILayout.Button("저장 목록에서 삭제"))
                        {
                            var previous = authoringLibrary.Copy();
                            authoringLibrary.patterns.RemoveAll(p => p.id == draft.id && (p.isBasePattern || p.companyId == InvestmentRules.CompanyIds[authorCompany]));
                            if (WriteLibrary()) { draft.id = ""; authorMessage = "저장 목록에서 삭제했습니다. 현재 그림은 유지됩니다."; }
                            else authoringLibrary = previous;
                            Repaint(); GUIUtility.ExitGUI();
                        }
                    if (!connected) EditorGUILayout.HelpBox($"저장하려면 모든 점을 하나의 꺾은선으로 연결하세요 (최소 {requiredPoints}점).", MessageType.None);
                    if (!string.IsNullOrEmpty(authorMessage)) EditorGUILayout.HelpBox(authorMessage, MessageType.Info);
                    EditorGUILayout.EndScrollView();
                }
            }
        }

        // Pure helper methods kept for programmatic/test verification without cluttering the 2-tab UI.
        private StockPatternSample GenerateCombinationPreview(CustomStockPattern pattern, HiddenPatternKind? hidden)
            => GenerateSeedPreview(pattern, hidden, seed);

        private StockPatternSample GenerateSeedPreview(CustomStockPattern pattern, HiddenPatternKind? hidden, int previewSeed)
        {
            string company = InvestmentRules.CompanyIds[authorCompany];
            if (!Array.Exists(CompanyHiddenIndices, index => HiddenChoices[index] == hidden)) hidden = null;
            var sample = new StockPatternSample { Seed = previewSeed, Turn = turn, CompanyId = company };
            sample.DailyChangesBps = authoringLibrary.GenerateSelected(pattern, previewSeed, turn, company, sample, hiddenOverride: hidden);
            return sample;
        }

        private List<StockPatternSample> GenerateComparisonSamples()
        {
            var patterns = authoringLibrary.patterns.FindAll(p => p.isBasePattern && BaseStockPatternGenerator.Shape(p) != BasePatternShape.Authored);
            var result = new List<StockPatternSample>();
            if (patterns.Count == 0) return result;
            combinationPattern = Mathf.Clamp(combinationPattern, 0, patterns.Count - 1);
            NormalizeHiddenSelection();
            if (comparisonMode == 3)
            {
                if (!ComparisonSeedRangeValid) return result;
                int count = Mathf.Clamp(comparisonSeedCount, 2, 24), step = Mathf.Clamp(comparisonSeedStep, 1, 1000000);
                for (int i = 0; i < count; i++)
                    result.Add(GenerateSeedPreview(patterns[combinationPattern], HiddenChoices[combinationHidden], seed + i * step));
                return result;
            }
            foreach (var pattern in patterns)
            {
                if (comparisonMode == 1 && pattern != patterns[combinationPattern]) continue;
                if (comparisonMode == 0)
                    result.Add(GenerateCombinationPreview(pattern, HiddenChoices[combinationHidden]));
                else
                    foreach (int hidden in CompanyHiddenIndices)
                        if (hidden != 0) result.Add(GenerateCombinationPreview(pattern, HiddenChoices[hidden]));
            }
            return result;
        }

        private void FitComparisonRange(IReadOnlyList<StockPatternSample> comparison)
        {
            marketExtentBps = 50;
            foreach (var sample in comparison)
                foreach (int value in sample.DailyChangesBps)
                    marketExtentBps = Math.Max(marketExtentBps, Math.Abs((double)value));
            marketExtentBps *= 1.24;
        }

        private void SaveDraft(bool duplicate)
        {
            var previous = authoringLibrary.Copy();
            try
            {
                var saved = PrepareSavedDraft(duplicate);
                int index = authoringLibrary.patterns.FindIndex(p => p.id == saved.id);
                if (index < 0) authoringLibrary.patterns.Add(saved); else authoringLibrary.patterns[index] = saved;
                if (WriteLibrary()) { draft = saved.Copy(); authorMessage = "저장 완료 · " + LibraryPath; }
                else authoringLibrary = previous;
            }
            catch (Exception exception) { authoringLibrary = previous; authorMessage = exception.Message; }
        }

        private CustomStockPattern PrepareSavedDraft(bool duplicate)
        {
            if (string.IsNullOrWhiteSpace(draft.name)) throw new ArgumentException("패턴 이름을 입력하세요.");
            var saved = draft.Copy();
            saved.companyId = saved.isBasePattern ? "AI" : InvestmentRules.CompanyIds[authorCompany];
            saved.name = saved.name.Trim(); saved.Validate();
            var existing = authoringLibrary.patterns.Find(p => p.id == saved.id && (p.isBasePattern || p.companyId == saved.companyId));
            if (duplicate || existing == null)
            {
                saved.id = Guid.NewGuid().ToString("N");
                saved.useCustomProbability = false; saved.probabilityPercent = 0;
                saved.useRiskyProbability = false; saved.riskyProbabilityPercent = 0;
                saved.useStableProbability = false; saved.stableProbabilityPercent = 0;
            }
            else
            {
                saved.useCustomProbability = existing.useCustomProbability; saved.probabilityPercent = existing.probabilityPercent;
                saved.useRiskyProbability = existing.useRiskyProbability; saved.riskyProbabilityPercent = existing.riskyProbabilityPercent;
                saved.useStableProbability = existing.useStableProbability; saved.stableProbabilityPercent = existing.stableProbabilityPercent;
            }
            return saved;
        }

        private bool WriteLibrary()
        {
            try
            {
                authoringLibrary.Copy(); // Validate every company and rule before persisting.
                Directory.CreateDirectory(Path.GetDirectoryName(LibraryPath));
                string json = JsonUtility.ToJson(authoringLibrary, true);
                File.WriteAllText(LibraryPath, json, new System.Text.UTF8Encoding(false));
                AssetDatabase.ImportAsset(LibraryPath, ImportAssetOptions.ForceUpdate);
                return true;
            }
            catch (Exception exception) { authorMessage = "저장 실패: " + exception.Message; return false; }
        }

        private void DrawAuthorCanvas(Rect outer)
        {
            EditorGUI.DrawRect(outer, Palette.Background);
            Rect rect = new Rect(outer.x + 24, outer.y + 24, outer.width - 48, outer.height - 70);
            Vector2 Screen(Vector2 p) => new Vector2(rect.x + p.x * rect.width, rect.center.y - p.y * rect.height / 2);
            Vector2 Local(Vector2 p) => SnapDrawingPoint(new Vector2((p.x - rect.x) / rect.width, (rect.center.y - p.y) * 2 / rect.height));
            Handles.BeginGUI();
            Handles.color = Palette.Grid;
            int tickStep = Math.Max(1, Mathf.CeilToInt(CanvasDays / 120f));
            for (int day = 0; day <= CanvasDays; day += tickStep)
            {
                Handles.color = day % 5 == 0 ? Palette.CardBorder : Palette.Grid;
                float x = rect.x + rect.width * day / CanvasDays;
                Handles.DrawLine(new Vector2(x, rect.y), new Vector2(x, rect.yMax));
            }
            Handles.DrawLine(new Vector2(rect.x, rect.center.y), new Vector2(rect.xMax, rect.center.y));
            Handles.color = Palette.Accent;
            for (int i = 1; i < connectedPoints.Count; i++) Handles.DrawAAPolyLine(3, Screen(drawingPoints[connectedPoints[i - 1]]), Screen(drawingPoints[connectedPoints[i]]));
            Handles.EndGUI();
            int labelStep = CanvasDays <= 30 ? 1 : Math.Max(5, Mathf.CeilToInt(CanvasDays / 30f));
            for (int day = 0; day <= CanvasDays; day += labelStep)
            {
                float x = rect.x + rect.width * day / CanvasDays;
                GUI.Label(new Rect(x - 12, rect.yMax + 3, 30, 18), day.ToString(), EditorStyles.whiteMiniLabel);
            }
            for (int i = 1; i < connectedPoints.Count; i++)
            {
                Vector2 a = Screen(drawingPoints[connectedPoints[i - 1]]), b = Screen(drawingPoints[connectedPoints[i]]);
                int days = DrawingDay(drawingPoints[connectedPoints[i]]) - DrawingDay(drawingPoints[connectedPoints[i - 1]]);
                GUI.Label(new Rect((a.x + b.x) / 2 - 20, (a.y + b.y) / 2 + 5, 55, 18), days + "일 간격", EditorStyles.whiteMiniLabel);
            }
            for (int i = 0; i < drawingPoints.Count; i++)
            {
                Vector2 p = Screen(drawingPoints[i]);
                EditorGUI.DrawRect(new Rect(p.x - 4, p.y - 4, 8, 8), Color.cyan);
                int order = connectedPoints.IndexOf(i);
                string label = (order >= 0 ? "점 " + (order + 1) : "미연결") + " · " + DrawingDay(drawingPoints[i]) + "일";
                GUI.Label(new Rect(Mathf.Clamp(p.x - 20, outer.x, outer.xMax - 95), p.y - 21, 95, 20), label, EditorStyles.whiteMiniLabel);
            }
            GUI.Label(new Rect(rect.x, outer.yMax - 20, rect.width, 20), "날짜 →  1칸=1일 · 왼쪽 클릭: 점 추가·자동 연결 · Ctrl+Z: 실행 취소", EditorStyles.whiteMiniLabel);
            Event e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape || e.type == EventType.MouseDown && e.button == 1 && outer.Contains(e.mousePosition))
            { dragPoint = -1; e.Use(); Repaint(); return; }
            int hit = -1;
            for (int i = 0; i < drawingPoints.Count; i++) if (Vector2.Distance(Screen(drawingPoints[i]), e.mousePosition) <= 10) { hit = i; break; }
            if (e.type == EventType.MouseDown && e.button == 0 && (rect.Contains(e.mousePosition) || hit >= 0 && outer.Contains(e.mousePosition)))
            {
                int previousVertexCount = draft.vertices.Count;
                GUIUtility.keyboardControl = 0;
                if (hit >= 0) dragPoint = hit;
                else CompleteDrawingClick(hit, Local(e.mousePosition));
                e.Use(); Repaint();
                if (draft.vertices.Count != previousVertexCount) GUIUtility.ExitGUI();
            }
            else if (e.type == EventType.MouseDrag && dragPoint >= 0)
            {
                Vector2 point = Local(e.mousePosition);
                int order = connectedPoints.IndexOf(dragPoint);
                float min = order > 0 ? drawingPoints[connectedPoints[order - 1]].x + 1f / CanvasDays : 0;
                float max = order >= 0 && order < connectedPoints.Count - 1 ? drawingPoints[connectedPoints[order + 1]].x - 1f / CanvasDays : 1;
                point.x = Mathf.Clamp(point.x, min, max);
                drawingPoints[dragPoint] = point; SynchronizeCurve(); e.Use(); Repaint();
            }
            else if (e.type == EventType.MouseUp && dragPoint >= 0)
            {
                dragPoint = -1; e.Use(); Repaint();
            }
            if (e.type == EventType.MouseMove) Repaint();
        }

        private void CompleteDrawingClick(int hit, Vector2 point)
        {
            if (hit >= 0) return; // Existing vertices are moved by dragging; clicks never duplicate them.
            point = SnapDrawingPoint(point);
            int insertion = 0;
            while (insertion < connectedPoints.Count && DrawingDay(drawingPoints[connectedPoints[insertion]]) < DrawingDay(point)) insertion++;
            if (insertion < connectedPoints.Count && DrawingDay(drawingPoints[connectedPoints[insertion]]) == DrawingDay(point))
            { authorMessage = "해당 날짜에는 이미 점이 있습니다. 기존 점을 드래그로 이동하세요."; return; }
            int index = drawingPoints.Count;
            drawingPoints.Add(point); connectedPoints.Insert(insertion, index); pointAdditionOrder.Add(index);
            SynchronizeCurve();
            authorMessage = connectedPoints.Count == 1 ? "첫 점 추가 · 다른 날짜를 클릭하면 자동으로 연결됩니다." : "날짜 순서로 점을 추가하고 선분을 연결했습니다.";
        }

        private void DrawAuthoredPreview(Rect rect)
        {
            var shape = BaseStockPatternGenerator.Shape(draft);
            int requiredPoints = shape == BasePatternShape.M || shape == BasePatternShape.W ? 5 : 2;
            if (draft.vertices.Count < requiredPoints)
            {
                if (Event.current.type == EventType.Repaint) previewCandleCount = 0;
                EditorGUI.DrawRect(rect, Palette.Background);
                GUI.Label(new Rect(rect.x + 12, rect.y + 12, rect.width - 24, 22), $"점을 {requiredPoints}개 이상 추가하면 일봉 미리보기가 표시됩니다.", EditorStyles.whiteMiniLabel);
                return;
            }
            bool generated = BaseStockPatternGenerator.Shape(draft) != BasePatternShape.Authored;
            double scale = 1;
            var sample = new StockPatternSample();
            var values = generated ? authoringLibrary.GenerateSelected(draft, seed, turn, InvestmentRules.CompanyIds[authorCompany], sample)
                : draft.GenerateTimeline(InvestmentRules.CompanyIds[authorCompany], turn, authoringLibrary.volatility, out scale);
            var bars = DailyBarModel.FromDailyChanges(values);
            if (Event.current.type == EventType.Repaint) previewCandleCount = bars.Length;
            var range = ChartVerticalRange.FromVisibleValues(values);
            EditorGUI.DrawRect(rect, Palette.Background);
            Rect plot = new Rect(rect.x + 50, rect.y + 8, rect.width - 58, rect.height - 32);
            float Y(int value) => plot.yMax - (float)range.Fraction(value) * plot.height;
            float slot = plot.width / bars.Length;
            float width = Math.Max(1, slot * .62f);
            Handles.BeginGUI();
            Handles.color = Palette.SubText;
            Handles.DrawDottedLine(new Vector2(plot.x, Y(0)), new Vector2(plot.xMax, Y(0)), 4);
            Handles.EndGUI();
            foreach (var bar in bars)
            {
                float x = plot.x + (bar.Day + .5f) * slot;
                float openY = Y(bar.OpenBps.Value), closeY = Y(bar.Bps.Value);
                Color color = bar.Move == CandleMove.Rise ? BarChartGraphic.UpColor : bar.Move == CandleMove.Fall ? BarChartGraphic.DownColor : BarChartGraphic.FlatColor;
                float height = Math.Max(2, Math.Abs(openY - closeY));
                EditorGUI.DrawRect(new Rect(x - width / 2, (openY + closeY) / 2 - height / 2, width, height), color);
            }
            foreach (float fraction in new[] { 0f, .5f, 1f })
            {
                double value = range.MinBps + range.Span * fraction;
                GUI.Label(new Rect(rect.x + 3, plot.yMax - fraction * plot.height - 8, 48, 18), (value / 100).ToString("0.##") + "%", EditorStyles.whiteMiniLabel);
            }
            int previewDays = generated ? 30 : CanvasDays;
            for (int day = 0; day <= previewDays; day += Math.Max(1, Mathf.CeilToInt(previewDays / 15f)))
                GUI.Label(new Rect(plot.x + (day + .5f) * slot - 10, plot.yMax + 3, 40, 18), day + "일", EditorStyles.whiteMiniLabel);
            EditorGUILayout.LabelField(generated
                ? $"규칙 생성 · 기본 {sample.StartDay}~{sample.EndDay}일 · HIDDEN {sample.Hidden} ({sample.HiddenStartDay}~{sample.HiddenEndDay}일) · 시드 {seed}"
                : "실제 게임과 동일한 가격 데이터 · 초록: 양봉 · 빨강: 음봉 · 적용 배율 " + scale.ToString("P1"), EditorStyles.miniLabel);
        }
    }
}
