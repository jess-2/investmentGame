using System;
using System.Collections.Generic;
using BlackWhale.Rules;
using UnityEditor;
using UnityEngine;

namespace BlackWhale.UI.EditorTools
{
    public sealed partial class PatternLabWindow
    {
        private static readonly string[] RiskyGroupCompanies = { "AI", "BIO", "SPACE" };
        private static readonly string[] StableGroupCompanies = { "FOOD", "AUTO", "BANK" };
        private static readonly string[] StableHiddenGroupCompanies = { "FOOD", "AUTO" };

        private readonly Dictionary<string, List<HiddenPatternKind>> hiddenPinnedByCompany = new Dictionary<string, List<HiddenPatternKind>>();

        private List<HiddenPatternKind> HiddenPinnedFor(string key)
        {
            if (!hiddenPinnedByCompany.TryGetValue(key, out var list))
                hiddenPinnedByCompany[key] = list = new List<HiddenPatternKind>();
            return list;
        }

        private void ClearHiddenPinned(string key = null)
        {
            if (string.IsNullOrEmpty(key)) hiddenPinnedByCompany.Clear();
            else hiddenPinnedByCompany.Remove(key);
        }

        private void ApplyHiddenProbabilityEdit(string company, HiddenPatternKind kind, double value)
        {
            if (authoringLibrary.baseSettings == null) authoringLibrary.baseSettings = new BasePatternSettings();
            var probabilities = authoringLibrary.baseSettings.HiddenFor(company);
            var kinds = probabilities.Kinds;
            if (Array.IndexOf(kinds, kind) < 0 || kind == HiddenPatternKind.None) return;

            int requiredPins = Math.Max(1, kinds.Length - 1);
            var pinned = HiddenPinnedFor(company);
            pinned.RemoveAll(k => Array.IndexOf(kinds, k) < 0);
            if (pinned.Contains(kind))
            {
                pinned.Remove(kind);
                pinned.Add(kind);
            }
            else
            {
                while (pinned.Count >= requiredPins) pinned.RemoveAt(0);
                pinned.Add(kind);
            }

            if (pinned.Count < requiredPins)
            {
                // 첫 번째 패턴만 조정할 때는 나머지 패턴 확률을 건드리지 않는다.
                probabilities.SetDirectPercent(kind, value);
                return;
            }

            // (N-1)개 패턴이 정해지면 그 패턴들은 유지하고, 남은 마지막 1개 패턴만 (100 - 지정 합계)로 자동 조정한다.
            double otherPinnedSum = 0;
            foreach (var p in pinned)
                if (p != kind) otherPinnedSum += probabilities.Percent(p);
            double clamped = Math.Round(Math.Max(0, Math.Min(Math.Max(0, 100 - otherPinnedSum), value)), 2);
            probabilities.SetDirectPercent(kind, clamped);

            foreach (var candidate in kinds)
            {
                if (!pinned.Contains(candidate))
                {
                    double remainder = Math.Round(Math.Max(0, 100 - (otherPinnedSum + clamped)), 2);
                    probabilities.SetDirectPercent(candidate, remainder);
                    break;
                }
            }
        }

        private void ApplyGroupHiddenProbabilityEdit(bool riskyGroup, HiddenPatternKind kind, double value)
        {
            string[] targets = riskyGroup ? RiskyGroupCompanies : StableHiddenGroupCompanies;
            string rep = targets[0];
            ApplyHiddenProbabilityEdit(rep, kind, value);
            var source = authoringLibrary.baseSettings.HiddenFor(rep);
            for (int i = 1; i < targets.Length; i++)
            {
                var dest = authoringLibrary.baseSettings.HiddenFor(targets[i]);
                dest.upDown = source.upDown;
                dest.downUp = source.downUp;
                dest.decline = source.decline;
                dest.lightning = source.lightning;
                dest.crash = source.crash;
            }
        }

        private void ResetGroupHiddenProbabilities(bool riskyGroup)
        {
            if (authoringLibrary.baseSettings == null) authoringLibrary.baseSettings = new BasePatternSettings();
            string[] targets = riskyGroup ? RiskyGroupCompanies : StableHiddenGroupCompanies;
            foreach (string c in targets)
            {
                authoringLibrary.baseSettings.hiddenProbabilities.RemoveAll(p => p.companyId == c);
                ClearHiddenPinned(c);
            }
        }

        private void DrawGroupHiddenProbabilitySection(bool riskyGroup)
        {
            if (authoringLibrary.baseSettings == null) authoringLibrary.baseSettings = new BasePatternSettings();
            authoringLibrary.baseSettings.EnsureRuleDefaults();
            var cfg = authoringLibrary.baseSettings;
            string repCompany = riskyGroup ? "AI" : "FOOD";
            string groupLabel = riskyGroup ? "위험형 (AI · BIO · SPACE)" : "안정형 (FOOD · AUTO 적용 · BANK는 HIDDEN 없음)";
            var probabilities = cfg.HiddenFor(repCompany);
            var kinds = probabilities.Kinds;
            int requiredPins = Math.Max(0, kinds.Length - 1);
            var pinned = HiddenPinnedFor(repCompany);
            pinned.RemoveAll(k => Array.IndexOf(kinds, k) < 0);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"HIDDEN 패턴 확률 · {groupLabel} ({cfg.hiddenStartDay}~{cfg.HiddenEndDay}일)", cardTitle);
                    if (GUILayout.Button("이 묶음 HIDDEN 기본값 복원", GUILayout.Width(185)))
                    {
                        Undo.RecordObject(this, "묶음 HIDDEN 확률 복원");
                        ResetGroupHiddenProbabilities(riskyGroup);
                        probabilityMessage = (riskyGroup ? "위험형" : "안정형") + " HIDDEN 확률을 기본값으로 복원했습니다. 저장하면 적용됩니다.";
                        Repaint();
                    }
                }
                EditorGUILayout.LabelField(
                    riskyGroup
                        ? "AI·BIO·SPACE에 동일하게 적용됩니다. 한 패턴을 수정할 때는 다른 패턴이 바뀌지 않으며, 2개 패턴을 정하면 나머지 1개가 100%에 맞춰 자동 조정됩니다."
                        : "FOOD·AUTO에 동일하게 적용됩니다(BANK는 HIDDEN 이벤트 없음). 한 패턴을 정하면 나머지 1개가 100%에 맞춰 자동 조정됩니다.",
                    EditorStyles.wordWrappedMiniLabel);

                double total = 0;
                foreach (var kind in kinds)
                {
                    double current = probabilities.Percent(kind);
                    total += current;
                    bool isPinned = pinned.Contains(kind);
                    bool isAutoTarget = pinned.Count >= requiredPins && !isPinned;
                    string tag = isAutoTarget ? "[자동 조정]" : isPinned ? "[지정됨]" : "";

                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUI.BeginChangeCheck();
                        float next = EditorGUILayout.Slider(HiddenTitle(kind) + " (%)", (float)current, 0, 100);
                        if (EditorGUI.EndChangeCheck())
                        {
                            Undo.RecordObject(this, "묶음 HIDDEN 확률 변경");
                            ApplyGroupHiddenProbabilityEdit(riskyGroup, kind, Math.Round(next, 2));
                            probabilityMessage = "미리보기 중 · 저장하면 새 게임부터 적용됩니다.";
                            Repaint();
                        }
                        GUILayout.Label(tag, cardNote, GUILayout.Width(68));
                    }
                }

                if (kinds.Length >= 3)
                {
                    bool sumOk = Math.Abs(total - 100) <= 0.001;
                    string sumText = sumOk
                        ? $"HIDDEN 합계: {total:0.##}% (저장 가능)"
                        : $"HIDDEN 합계: {total:0.##}% · 다른 패턴 1개를 더 조정하면 마지막 1개가 자동 맞춤됩니다.";
                    EditorGUILayout.LabelField(sumText, sumOk ? EditorStyles.miniLabel : EditorStyles.boldLabel);
                }
            }
        }

        private StockPatternSample GenerateHiddenPreview(string company, HiddenPatternKind kind)
        {
            var pattern = authoringLibrary.patterns.Find(p => p.isBasePattern && BaseStockPatternGenerator.Shape(p) != BasePatternShape.Authored);
            if (pattern == null)
            {
                pattern = CustomStockPattern.Preset(company, 3);
                pattern.isBasePattern = true;
                pattern.baseShape = BasePatternShape.Rectangle;
            }
            var sample = new StockPatternSample { CompanyId = company, Seed = seed, Turn = turn };
            sample.DailyChangesBps = authoringLibrary.GenerateSelected(pattern, seed, turn, company, sample, hiddenOverride: kind);
            return sample;
        }

        private static string HiddenTitle(HiddenPatternKind kind)
        {
            switch (kind)
            {
                case HiddenPatternKind.UpDown: return "UpDown · 상승 후 하락";
                case HiddenPatternKind.DownUp: return "DownUp · 하락 후 상승";
                case HiddenPatternKind.Decline: return "Decline · 하락 우세";
                case HiddenPatternKind.Lightning: return "Lightning · 급등";
                case HiddenPatternKind.Crash: return "Crash · 급락";
                default: return "None · 이벤트 없음";
            }
        }
    }
}
