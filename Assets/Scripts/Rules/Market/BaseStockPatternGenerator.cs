using System;
using System.Collections.Generic;

namespace BlackWhale.Rules
{
    public enum BasePatternShape { Authored, M, W, Rectangle, Flag }
    public enum HiddenPatternKind { None, StableReversal, Decline, Lightning, Crash, UpDown, DownUp }

    [Serializable]
    public sealed class BasePatternSettings
    {
        public const int CurrentRulesVersion = 3;
        public int rulesVersion = CurrentRulesVersion;

        public double surgeMultiplier = 3;
        public double quietMultiplier = 0.1;
        public double stableHiddenMultiplier = 1.5;
        public double volatileHiddenMultiplier = 2.0;

        public int baseStartMinDay = 0;
        public int baseStartMaxDay = 5;
        public int baseDurationMin = 10;
        public int baseDurationMax = 25;

        public int mwMinSegmentDays = 2;
        public int mwMaxSegmentDays = 8;
        public int rectMinVertices = 6;
        public int rectMaxVertices = 10;
        public int rectMinSegmentDays = 1;
        public int rectMinReversalDays = 1;
        public int rectMaxReversalDays = 2;
        public int flagMinCount = 1;
        public int flagMaxCount = 3;
        public int flagMinPlateauDays = 4;
        public int flagMaxPlateauDays = 8;
        public int flagMinSurgeDays = 1;
        public int flagMaxSurgeDays = 2;

        public int hiddenStartDay = 26;
        public int hiddenLength = 5;
        public int hiddenPreludeDays = 4;
        public int lightningMinDays = 1;
        public int lightningMaxDays = 1;
        public int crashMinDays = 2;
        public int crashMaxDays = 3;
        public int stableSplitMinDays = 1;
        public int stableSplitMaxDays = 4;

        // BANK 전용 2종 패턴(횡보 + 우상향 / 횡보 + 우하향) 규칙
        public double bankUptrendPercent = 60;
        public int bankTurnMinDay = 8;
        public int bankTurnMaxDay = 20;
        public int bankFlatWaveMinBps = 20;
        public int bankFlatWaveMaxBps = 50;
        public int bankTrendMinTotalBps = 800;
        public int bankTrendMaxTotalBps = 1400;

        // 안정형(FOOD · AUTO) 상승 패턴/구간 강화 규칙 (2안)
        public double stableRectUpPercent = 50;
        public double stableRectFlatPercent = 30;
        public double stableRectUpReversalPercent = 15;
        public double stableRectDownReversalPercent = 30;
        public double stableFlagUpStartPercent = 65;
        public double stableDownUpEarlySplitPercent = 65;

        public List<HiddenPatternProbabilities> hiddenProbabilities = new List<HiddenPatternProbabilities>();

        public int HiddenEndDay => Math.Min(30, Math.Max(hiddenStartDay, hiddenStartDay + hiddenLength - 1));

        public void EnsureRuleDefaults()
        {
            if (rulesVersion >= CurrentRulesVersion) return;
            if (rulesVersion < 1)
            {
                if (double.IsNaN(surgeMultiplier) || double.IsInfinity(surgeMultiplier) || surgeMultiplier < 1 || surgeMultiplier > 10)
                    surgeMultiplier = 3;
                ResetRulesToDefault(keepSurgeMultiplier: true);
                return;
            }
            if (rulesVersion < 2)
            {
                ResetBankRulesToDefault();
            }
            if (rulesVersion < 3)
            {
                ResetStableTrendRulesToDefault();
                rulesVersion = CurrentRulesVersion;
            }
        }

        public void ResetStableTrendRulesToDefault()
        {
            stableRectUpPercent = 50;
            stableRectFlatPercent = 30;
            stableRectUpReversalPercent = 15;
            stableRectDownReversalPercent = 30;
            stableFlagUpStartPercent = 65;
            stableDownUpEarlySplitPercent = 65;
        }

        public void ResetBankRulesToDefault()
        {
            bankUptrendPercent = 60;
            bankTurnMinDay = 8;
            bankTurnMaxDay = 20;
            bankFlatWaveMinBps = 20;
            bankFlatWaveMaxBps = 50;
            bankTrendMinTotalBps = 800;
            bankTrendMaxTotalBps = 1400;
        }

        public void ResetRulesToDefault(bool keepSurgeMultiplier = false)
        {
            rulesVersion = CurrentRulesVersion;
            if (!keepSurgeMultiplier) surgeMultiplier = 3;
            quietMultiplier = 0.1;
            stableHiddenMultiplier = 1.5;
            volatileHiddenMultiplier = 2.0;
            baseStartMinDay = 0;
            baseStartMaxDay = 5;
            baseDurationMin = 10;
            baseDurationMax = 25;
            mwMinSegmentDays = 2;
            mwMaxSegmentDays = 8;
            rectMinVertices = 6;
            rectMaxVertices = 10;
            rectMinSegmentDays = 1;
            rectMinReversalDays = 1;
            rectMaxReversalDays = 2;
            flagMinCount = 1;
            flagMaxCount = 3;
            flagMinPlateauDays = 4;
            flagMaxPlateauDays = 8;
            flagMinSurgeDays = 1;
            flagMaxSurgeDays = 2;
            hiddenStartDay = 26;
            hiddenLength = 5;
            hiddenPreludeDays = 4;
            lightningMinDays = 1;
            lightningMaxDays = 1;
            crashMinDays = 2;
            crashMaxDays = 3;
            stableSplitMinDays = 1;
            stableSplitMaxDays = 4;
            ResetBankRulesToDefault();
            ResetStableTrendRulesToDefault();
        }

        public HiddenPatternProbabilities HiddenFor(string company)
        {
            if (hiddenProbabilities == null) hiddenProbabilities = new List<HiddenPatternProbabilities>();
            var found = hiddenProbabilities.Find(p => p.companyId == company);
            if (found != null) return found;
            found = new HiddenPatternProbabilities { companyId = company };
            hiddenProbabilities.Add(found);
            return found;
        }

        private static void CheckRange(int value, int min, int max, string message)
        {
            if (value < min || value > max) throw new ArgumentException(message);
        }

        private static void CheckRange(double value, double min, double max, string message)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < min || value > max)
                throw new ArgumentException(message);
        }

        public BasePatternSettings Copy()
        {
            EnsureRuleDefaults();
            CheckRange(surgeMultiplier, 1, 10, "급등락 배율은 1~10배입니다.");
            CheckRange(quietMultiplier, 0.01, 1, "전조/평온 변동 배율은 0.01~1배입니다.");
            CheckRange(stableHiddenMultiplier, 0.5, 10, "안정형 HIDDEN 배율은 0.5~10배입니다.");
            CheckRange(volatileHiddenMultiplier, 0.5, 10, "변동형 HIDDEN 배율은 0.5~10배입니다.");
            CheckRange(baseStartMinDay, 0, 25, "기본 패턴 최소 시작일은 0~25일입니다.");
            CheckRange(baseStartMaxDay, baseStartMinDay, 25, "기본 패턴 최대 시작일은 최소 시작일~25일입니다.");
            CheckRange(baseDurationMin, 4, 30, "기본 패턴 최소 길이는 4~30일입니다.");
            CheckRange(baseDurationMax, baseDurationMin, 30, "기본 패턴 최대 길이는 최소 길이~30일입니다.");
            CheckRange(mwMinSegmentDays, 1, 15, "M/W 구간 최소 길이는 1~15일입니다.");
            CheckRange(mwMaxSegmentDays, mwMinSegmentDays, 25, "M/W 구간 최대 길이는 최소 길이~25일입니다.");
            CheckRange(rectMinVertices, 3, 20, "박스권 최소 정점 수는 3~20개입니다.");
            CheckRange(rectMaxVertices, rectMinVertices, 20, "박스권 최대 정점 수는 최소 정점 수~20개입니다.");
            CheckRange(rectMinSegmentDays, 1, 10, "박스권 구간 최소 길이는 1~10일입니다.");
            CheckRange(rectMinReversalDays, 0, 5, "박스권 반전 최소 일수는 0~5일입니다.");
            CheckRange(rectMaxReversalDays, rectMinReversalDays, 5, "박스권 반전 최대 일수는 최소 일수~5일입니다.");
            CheckRange(flagMinCount, 1, 5, "FLAG 최소 깃발 수는 1~5개입니다.");
            CheckRange(flagMaxCount, flagMinCount, 5, "FLAG 최대 깃발 수는 최소 깃발 수~5개입니다.");
            CheckRange(flagMinPlateauDays, 1, 15, "FLAG 횡보 최소 길이는 1~15일입니다.");
            CheckRange(flagMaxPlateauDays, flagMinPlateauDays, 20, "FLAG 횡보 최대 길이는 최소 길이~20일입니다.");
            CheckRange(flagMinSurgeDays, 1, 5, "FLAG 급등락 최소 길이는 1~5일입니다.");
            CheckRange(flagMaxSurgeDays, flagMinSurgeDays, 10, "FLAG 급등락 최대 길이는 최소 길이~10일입니다.");
            CheckRange(hiddenStartDay, 15, 30, "HIDDEN 시작일은 15~30일입니다.");
            CheckRange(hiddenLength, 1, 31 - hiddenStartDay, "HIDDEN 구간 길이는 30일 이내여야 합니다.");
            CheckRange(hiddenPreludeDays, 0, Math.Min(10, hiddenStartDay - 1), "HIDDEN 전조 길이가 허용 범위를 벗어났습니다.");
            CheckRange(lightningMinDays, 1, hiddenLength, "Lightning 최소 길이는 1~HIDDEN 길이입니다.");
            CheckRange(lightningMaxDays, lightningMinDays, hiddenLength, "Lightning 최대 길이는 최소 길이~HIDDEN 길이입니다.");
            CheckRange(crashMinDays, 1, hiddenLength, "Crash 최소 길이는 1~HIDDEN 길이입니다.");
            CheckRange(crashMaxDays, crashMinDays, hiddenLength, "Crash 최대 길이는 최소 길이~HIDDEN 길이입니다.");
            int maxSplit = Math.Max(1, hiddenLength - 1);
            CheckRange(stableSplitMinDays, 1, maxSplit, "UpDown/DownUp 전환 최소 일수는 1~(HIDDEN 길이-1)입니다.");
            CheckRange(stableSplitMaxDays, stableSplitMinDays, maxSplit, "UpDown/DownUp 전환 최대 일수는 최소 일수~(HIDDEN 길이-1)입니다.");
            CheckRange(bankUptrendPercent, 0, 100, "BANK 우상향 확률은 0~100%입니다.");
            CheckRange(bankTurnMinDay, 1, 28, "BANK 추세 전환 최소일은 1~28일입니다.");
            CheckRange(bankTurnMaxDay, bankTurnMinDay, 29, "BANK 추세 전환 최대일은 최소일~29일입니다.");
            CheckRange(bankFlatWaveMinBps, 1, 200, "BANK 횡보 최소 잔파동은 0.01~2%p입니다.");
            CheckRange(bankFlatWaveMaxBps, bankFlatWaveMinBps, 500, "BANK 횡보 최대 잔파동은 최소 잔파동~5%p입니다.");
            CheckRange(bankTrendMinTotalBps, 100, 5000, "BANK 추세 최소 누적폭은 1~50%p입니다.");
            CheckRange(bankTrendMaxTotalBps, bankTrendMinTotalBps, 6000, "BANK 추세 최대 누적폭은 최소 누적폭~60%p입니다.");
            CheckRange(stableRectUpPercent, 0, 100, "FOOD/AUTO 박스권 상승 확률은 0~100%입니다.");
            CheckRange(stableRectFlatPercent, 0, 100 - stableRectUpPercent, "FOOD/AUTO 박스권 상승+수평 확률 합은 100% 이하여야 합니다.");
            CheckRange(stableRectUpReversalPercent, 0, 100, "FOOD/AUTO 상승 박스권 급락 반전 확률은 0~100%입니다.");
            CheckRange(stableRectDownReversalPercent, 0, 100, "FOOD/AUTO 하강 박스권 급등 반전 확률은 0~100%입니다.");
            CheckRange(stableFlagUpStartPercent, 0, 100, "FOOD/AUTO FLAG 상승 시작 확률은 0~100%입니다.");
            CheckRange(stableDownUpEarlySplitPercent, 0, 100, "FOOD/AUTO DownUp 초반 전환(1~2일) 우대 확률은 0~100%입니다.");

            var copy = new BasePatternSettings
            {
                rulesVersion = CurrentRulesVersion,
                surgeMultiplier = surgeMultiplier,
                quietMultiplier = quietMultiplier,
                stableHiddenMultiplier = stableHiddenMultiplier,
                volatileHiddenMultiplier = volatileHiddenMultiplier,
                baseStartMinDay = baseStartMinDay,
                baseStartMaxDay = baseStartMaxDay,
                baseDurationMin = baseDurationMin,
                baseDurationMax = baseDurationMax,
                mwMinSegmentDays = mwMinSegmentDays,
                mwMaxSegmentDays = mwMaxSegmentDays,
                rectMinVertices = rectMinVertices,
                rectMaxVertices = rectMaxVertices,
                rectMinSegmentDays = rectMinSegmentDays,
                rectMinReversalDays = rectMinReversalDays,
                rectMaxReversalDays = rectMaxReversalDays,
                flagMinCount = flagMinCount,
                flagMaxCount = flagMaxCount,
                flagMinPlateauDays = flagMinPlateauDays,
                flagMaxPlateauDays = flagMaxPlateauDays,
                flagMinSurgeDays = flagMinSurgeDays,
                flagMaxSurgeDays = flagMaxSurgeDays,
                hiddenStartDay = hiddenStartDay,
                hiddenLength = hiddenLength,
                hiddenPreludeDays = hiddenPreludeDays,
                lightningMinDays = lightningMinDays,
                lightningMaxDays = lightningMaxDays,
                crashMinDays = crashMinDays,
                crashMaxDays = crashMaxDays,
                stableSplitMinDays = stableSplitMinDays,
                stableSplitMaxDays = stableSplitMaxDays,
                bankUptrendPercent = bankUptrendPercent,
                bankTurnMinDay = bankTurnMinDay,
                bankTurnMaxDay = bankTurnMaxDay,
                bankFlatWaveMinBps = bankFlatWaveMinBps,
                bankFlatWaveMaxBps = bankFlatWaveMaxBps,
                bankTrendMinTotalBps = bankTrendMinTotalBps,
                bankTrendMaxTotalBps = bankTrendMaxTotalBps,
                stableRectUpPercent = stableRectUpPercent,
                stableRectFlatPercent = stableRectFlatPercent,
                stableRectUpReversalPercent = stableRectUpReversalPercent,
                stableRectDownReversalPercent = stableRectDownReversalPercent,
                stableFlagUpStartPercent = stableFlagUpStartPercent,
                stableDownUpEarlySplitPercent = stableDownUpEarlySplitPercent
            };
            foreach (var entry in hiddenProbabilities ?? new List<HiddenPatternProbabilities>())
            {
                entry.Validate();
                if (copy.hiddenProbabilities.Exists(p => p.companyId == entry.companyId))
                    throw new ArgumentException("HIDDEN 기업 설정이 중복됩니다.");
                copy.hiddenProbabilities.Add(entry.Copy());
            }
            return copy;
        }
    }

    [Serializable]
    public sealed class HiddenPatternProbabilities
    {
        public string companyId = "AI";
        public double upDown = 30, downUp = 70, decline = 60, lightning = 10, crash = 30;
        public HiddenPatternKind[] Kinds => companyId == "BANK" ? new[] { HiddenPatternKind.None }
            : companyId == "FOOD" || companyId == "AUTO" ? new[] { HiddenPatternKind.UpDown, HiddenPatternKind.DownUp }
            : new[] { HiddenPatternKind.Decline, HiddenPatternKind.Lightning, HiddenPatternKind.Crash };
        public double Percent(HiddenPatternKind kind)
        {
            switch (kind)
            {
                case HiddenPatternKind.UpDown: return upDown;
                case HiddenPatternKind.DownUp: return downUp;
                case HiddenPatternKind.Decline: return decline;
                case HiddenPatternKind.Lightning: return lightning;
                case HiddenPatternKind.Crash: return crash;
                default: return 100;
            }
        }
        private void Set(HiddenPatternKind kind, double value)
        {
            switch (kind)
            {
                case HiddenPatternKind.UpDown: upDown = value; break;
                case HiddenPatternKind.DownUp: downUp = value; break;
                case HiddenPatternKind.Decline: decline = value; break;
                case HiddenPatternKind.Lightning: lightning = value; break;
                case HiddenPatternKind.Crash: crash = value; break;
            }
        }
        public void SetDirectPercent(HiddenPatternKind kind, double value)
        {
            if (Array.IndexOf(Kinds, kind) < 0 || kind == HiddenPatternKind.None || double.IsNaN(value) || double.IsInfinity(value)) return;
            Set(kind, Math.Round(Math.Max(0, Math.Min(100, value)), 2));
        }

        public void SetPercent(HiddenPatternKind kind, double value)
        {
            if (Array.IndexOf(Kinds, kind) < 0 || kind == HiddenPatternKind.None || double.IsNaN(value) || double.IsInfinity(value)) return;
            value = Math.Max(0, Math.Min(100, value));
            double other = 0;
            foreach (var candidate in Kinds) if (candidate != kind) other += Percent(candidate);
            foreach (var candidate in Kinds)
                if (candidate != kind) Set(candidate, other > 0 ? Percent(candidate) / other * (100 - value) : (100 - value) / (Kinds.Length - 1));
            Set(kind, value);
        }
        public void Validate()
        {
            if (Array.IndexOf(InvestmentRules.CompanyIds, companyId) < 0) throw new ArgumentException("알 수 없는 HIDDEN 기업입니다.");
            double total = 0;
            foreach (var kind in Kinds)
            {
                double value = Percent(kind);
                if (double.IsNaN(value) || double.IsInfinity(value) || value < 0 || value > 100) throw new ArgumentException("HIDDEN 확률은 0~100%입니다.");
                total += value;
            }
            if (Math.Abs(total - 100) > .0001) throw new ArgumentException("HIDDEN 확률 합계는 100%여야 합니다.");
        }
        public HiddenPatternProbabilities Copy() => new HiddenPatternProbabilities
        { companyId = companyId, upDown = upDown, downUp = downUp, decline = decline, lightning = lightning, crash = crash };
    }

    // Server/editor only. All values are cumulative percentage points, never compounded returns.
    public static class BaseStockPatternGenerator
    {
        public static BasePatternShape Shape(CustomStockPattern pattern)
        {
            return pattern.isBasePattern ? pattern.baseShape : BasePatternShape.Authored;
        }

        /// <summary>BANK 전용 2종 패턴: 초반 잔파동 횡보(1~전환일) 후 완만한 우상향 또는 우하향(전환일~30일).</summary>
        public static int[] GenerateBank(int seed, int turn, StockVolatilitySettings volatility,
            BasePatternSettings settings, StockPatternSample sample = null, bool? uptrendOverride = null)
        {
            settings = (settings ?? new BasePatternSettings()).Copy();
            uint hash;
            unchecked
            {
                hash = (uint)seed * 2654435761U ^ (uint)turn * 2246822519U ^
                    (uint)(Array.IndexOf(InvestmentRules.CompanyIds, "BANK") + 1) * 3266489917U;
                hash ^= hash >> 16;
            }
            var random = new Random((int)(hash & 0x7fffffff));
            int limit = (volatility ?? new StockVolatilitySettings()).DailyLimitBps("BANK");
            bool uptrend = uptrendOverride ?? (random.Next(1000000) / 10000d < settings.bankUptrendPercent);

            int turnMin = Math.Max(1, Math.Min(28, settings.bankTurnMinDay));
            int turnMax = Math.Max(turnMin, Math.Min(29, settings.bankTurnMaxDay));
            int turnDay = turnMin == turnMax ? turnMin : random.Next(turnMin, turnMax + 1);

            int waveMin = Math.Max(1, Math.Min(settings.bankFlatWaveMinBps, limit));
            int waveMax = Math.Max(waveMin, Math.Min(settings.bankFlatWaveMaxBps, limit));
            int flatBand = Math.Max(waveMax, waveMin);

            var values = new int[31];
            int flatSign = random.Next(2) == 0 ? 1 : -1;
            for (int day = 1; day <= turnDay; day++)
            {
                int step = waveMin == waveMax ? waveMin : random.Next(waveMin, waveMax + 1);
                if (values[day - 1] >= flatBand) flatSign = -1;
                else if (values[day - 1] <= -flatBand) flatSign = 1;
                else if (random.Next(100) < 65) flatSign = -flatSign;
                values[day] = values[day - 1] + flatSign * step;
            }

            int trendDays = Math.Max(1, 30 - turnDay);
            int maxPossible = Math.Max(1, limit * trendDays);
            int minTotal = Math.Min(settings.bankTrendMinTotalBps, maxPossible);
            int maxTotal = Math.Max(minTotal, Math.Min(settings.bankTrendMaxTotalBps, maxPossible));
            int totalMove = minTotal == maxTotal ? minTotal : random.Next(minTotal, maxTotal + 1);
            int trendSign = uptrend ? 1 : -1;

            // 추세 구간 일별 변동 분배: 합계는 정확히 totalMove를 유지하면서 자연스러운 완만 변동 생성
            var weights = new double[trendDays];
            double weightSum = 0;
            for (int i = 0; i < trendDays; i++)
            {
                weights[i] = 0.55 + random.NextDouble() * 0.9;
                weightSum += weights[i];
            }
            var steps = new int[trendDays];
            int assigned = 0;
            for (int i = 0; i < trendDays; i++)
            {
                int s = (int)Math.Round(totalMove * (weights[i] / weightSum));
                s = Math.Max(0, Math.Min(limit, s));
                steps[i] = s;
                assigned += s;
            }
            // 목표 누적폭에 정확히 맞춤
            int safety = 0;
            while (assigned < totalMove && safety++ < 10000)
            {
                int idx = random.Next(trendDays);
                if (steps[idx] < limit) { steps[idx]++; assigned++; }
            }
            while (assigned > totalMove && safety++ < 20000)
            {
                int idx = random.Next(trendDays);
                if (steps[idx] > 0) { steps[idx]--; assigned--; }
            }
            for (int i = 0; i < trendDays; i++)
                values[turnDay + 1 + i] = values[turnDay + i] + trendSign * steps[i];

            if (sample != null)
            {
                sample.PatternId = uptrend ? "bank-flat-up" : "bank-flat-down";
                sample.CustomPatternName = uptrend ? "횡보 + 우상향" : "횡보 + 우하향";
                sample.IsBasePattern = true;
                sample.Pattern = StockPatternKind.Rectangle;
                sample.Outcome = StockPatternOutcome.Completed;
                sample.StartDay = turnDay;
                sample.EndDay = 30;
                sample.Hidden = HiddenPatternKind.None;
                sample.HiddenStartDay = settings.hiddenStartDay;
                sample.HiddenEndDay = settings.HiddenEndDay;
                sample.HiddenEventStartDay = 0;
                sample.HiddenEventDays = 0;
                sample.VertexDays = new[] { 0, turnDay, 30 };
                sample.FlagPlateauDays = new int[0];
                sample.FlagSurgeDays = new int[0];
                sample.BoxConverging = false;
                sample.BoxDirection = trendSign;
                sample.BoxReversed = false;
            }
            return values;
        }

        public static int[] Generate(CustomStockPattern pattern, int seed, int turn, string company,
            StockVolatilitySettings volatility, BasePatternSettings settings, StockPatternSample sample,
            HiddenPatternKind? hiddenOverride = null)
        {
            settings = (settings ?? new BasePatternSettings()).Copy();
            var shape = Shape(pattern);
            if (shape == BasePatternShape.Authored) throw new ArgumentException("규칙 기반 기본 패턴이 아닙니다.");
            uint hash;
            unchecked
            {
                hash = (uint)seed * 2654435761U ^ (uint)turn * 2246822519U ^
                    (uint)(Array.IndexOf(InvestmentRules.CompanyIds, company) + 1) * 3266489917U;
                hash ^= hash >> 16;
            }
            var random = new Random((int)(hash & 0x7fffffff));
            int limit = volatility.DailyLimitBps(company);
            int surge = (int)Math.Round(limit * settings.surgeMultiplier, MidpointRounding.AwayFromZero);
            bool volatileHidden = company == "AI" || company == "BIO" || company == "SPACE";
            int hiddenSurge = volatileHidden
                ? (int)Math.Round(limit * settings.volatileHiddenMultiplier, MidpointRounding.AwayFromZero)
                : surge;
            int quiet = Math.Max(1, (int)Math.Round(limit * settings.quietMultiplier));

            // Hidden is chosen before any timing or geometry: its prelude owns days before hiddenStartDay.
            HiddenPatternKind hidden = HiddenPatternKind.None;
            if (company == "FOOD" || company == "AUTO") hidden = HiddenPatternKind.StableReversal;
            else if (volatileHidden)
            {
                var probabilities = settings.HiddenFor(company);
                double draw = random.Next(1000000) / 10000d;
                hidden = draw < probabilities.decline ? HiddenPatternKind.Decline
                    : draw < probabilities.decline + probabilities.lightning ? HiddenPatternKind.Lightning : HiddenPatternKind.Crash;
            }
            if (hiddenOverride.HasValue)
            {
                if (!Enum.IsDefined(typeof(HiddenPatternKind), hiddenOverride.Value))
                    throw new ArgumentOutOfRangeException(nameof(hiddenOverride));
                hidden = hiddenOverride.Value;
            }

            int hiddenStart = settings.hiddenStartDay;
            int hiddenEnd = settings.HiddenEndDay;
            int hiddenLen = Math.Max(1, hiddenEnd - hiddenStart + 1);
            int preludeStart = Math.Max(1, hiddenStart - settings.hiddenPreludeDays);
            int last = hidden == HiddenPatternKind.Lightning || hidden == HiddenPatternKind.Crash
                ? Math.Max(1, preludeStart - 1)
                : Math.Max(1, hiddenStart - 1);

            int flags = 0;
            int flagMinP = settings.flagMinPlateauDays, flagMaxP = settings.flagMaxPlateauDays;
            int flagMinS = settings.flagMinSurgeDays, flagMaxS = settings.flagMaxSurgeDays;
            if (shape == BasePatternShape.Flag)
            {
                int maxFittingFlags = settings.flagMaxCount;
                while (maxFittingFlags > 1 && maxFittingFlags * flagMinP + (maxFittingFlags + 1) * flagMinS > last)
                    maxFittingFlags--;
                int minFlags = Math.Min(settings.flagMinCount, maxFittingFlags);
                flags = random.Next(minFlags, maxFittingFlags + 1);
                if (flags * flagMinP + (flags + 1) * flagMinS > last)
                {
                    flagMinP = Math.Max(1, Math.Min(flagMinP, (last - (flags + 1)) / Math.Max(1, flags)));
                    flagMinS = 1;
                    flagMaxP = Math.Max(flagMinP, flagMaxP);
                    flagMaxS = Math.Max(flagMinS, flagMaxS);
                }
            }

            int shapeMinDuration = 4;
            int shapeMaxDuration = 30;
            if (shape == BasePatternShape.M || shape == BasePatternShape.W)
            {
                shapeMinDuration = 4 * settings.mwMinSegmentDays;
                shapeMaxDuration = 4 * settings.mwMaxSegmentDays;
            }
            else if (shape == BasePatternShape.Rectangle)
            {
                shapeMinDuration = (settings.rectMinVertices - 1) * settings.rectMinSegmentDays;
            }
            else if (shape == BasePatternShape.Flag)
            {
                shapeMinDuration = flags * flagMinP + (flags + 1) * flagMinS;
                shapeMaxDuration = flags * flagMaxP + (flags + 1) * flagMaxS;
            }

            int minimum = Math.Max(settings.baseDurationMin, shapeMinDuration);
            if (minimum > last) minimum = Math.Max(1, Math.Min(last, shapeMinDuration));
            int maxAllowedStart = Math.Max(0, last - minimum);
            int startMin = Math.Min(settings.baseStartMinDay, maxAllowedStart);
            int startMax = Math.Max(startMin, Math.Min(settings.baseStartMaxDay, maxAllowedStart));
            int start = random.Next(startMin, startMax + 1);
            int maximum = Math.Min(settings.baseDurationMax, last - start);
            if (shape == BasePatternShape.Flag || shape == BasePatternShape.M || shape == BasePatternShape.W)
                maximum = Math.Min(maximum, shapeMaxDuration);
            if (maximum < minimum) minimum = maximum;
            int duration = random.Next(minimum, maximum + 1);

            var values = new int[31];
            for (int day = 1; day <= 30; day++) values[day] = values[day - 1] + SmallMove(random, quiet);
            var vertexDays = new List<int> { start };
            int[] plateaus = new int[0], surges = new int[0];
            bool converging = false;
            int direction = 0;
            bool reversed = false;

            if (shape == BasePatternShape.M || shape == BasePatternShape.W)
            {
                int mwMin = Math.Min(settings.mwMinSegmentDays, Math.Max(1, duration / 4));
                int mwMax = Math.Max(settings.mwMaxSegmentDays, (duration + 3) / 4);
                int[] gaps = Partition(random, duration, 4, mwMin, mwMax);
                // The first five authored vertices specify relative heights. Legacy sixth points are tails.
                double[] heights = shape == BasePatternShape.M ? new[] { 0d, 1, .25, 1, -.4 }
                    : new[] { 0d, -1, -.25, -1, .4 };
                if (pattern.vertices.Count >= 5) heights = pattern.vertices.GetRange(0, 5).ToArray();
                double largestStep = 0;
                for (int i = 0; i < gaps.Length; i++) largestStep = Math.Max(largestStep, Math.Abs(heights[i + 1] - heights[i]) / gaps[i]);
                double scale = largestStep > 0 ? limit / largestStep : 0;
                int day = start, baseline = values[start];
                for (int i = 0; i < gaps.Length; i++)
                {
                    DrawTo(values, day, gaps[i], baseline + (int)Math.Round((heights[i + 1] - heights[0]) * scale));
                    day += gaps[i]; vertexDays.Add(day);
                }
            }
            else if (shape == BasePatternShape.Rectangle)
            {
                bool stableCompany = company == "AUTO" || company == "FOOD";
                converging = random.Next(2) == 0;
                if (stableCompany)
                {
                    double dirRoll = random.Next(1000000) / 10000d;
                    direction = dirRoll < settings.stableRectUpPercent ? 1
                        : dirRoll < settings.stableRectUpPercent + settings.stableRectFlatPercent ? 0 : -1;
                }
                else
                {
                    direction = random.Next(-1, 2);
                }
                int maxVertsByDuration = Math.Max(2, duration / Math.Max(1, settings.rectMinSegmentDays) + 1);
                int rectMinV = Math.Min(settings.rectMinVertices, maxVertsByDuration);
                int rectMaxV = Math.Max(rectMinV, Math.Min(settings.rectMaxVertices, maxVertsByDuration));
                int count = random.Next(rectMinV, rectMaxV + 1);
                int maxRevByDuration = Math.Max(0, duration - (count - 1) * settings.rectMinSegmentDays);
                int revMin = Math.Min(settings.rectMinReversalDays, maxRevByDuration);
                int revMax = Math.Max(revMin, Math.Min(settings.rectMaxReversalDays, maxRevByDuration));
                double reversalChance = stableCompany
                    ? (direction > 0 ? settings.stableRectUpReversalPercent : settings.stableRectDownReversalPercent)
                    : 50;
                int reversalDays = direction != 0 && company != "BANK" && revMax > 0 && (random.Next(1000000) / 10000d) < reversalChance
                    ? (revMin == revMax ? revMin : random.Next(revMin, revMax + 1)) : 0;
                reversed = reversalDays > 0;
                int body = Math.Max(count - 1, duration - reversalDays);
                if (body + reversalDays > duration) reversalDays = Math.Max(0, duration - body);
                int minSeg = Math.Min(settings.rectMinSegmentDays, Math.Max(1, body / Math.Max(1, count - 1)));
                int[] gaps = Partition(random, body, count - 1, minSeg, body);
                int day = start, baseline = values[start];
                double initial = limit * .65;
                for (int i = 1; i < count; i++)
                {
                    day += gaps[i - 1];
                    double t = (double)(day - start) / body;
                    double width = initial * (converging ? 1 - t : 1);
                    double center = direction * limit * 2 * t;
                    int target = baseline + (int)Math.Round(center + (i % 2 == 0 ? 1 : -1) * width - initial);
                    DrawTo(values, day - gaps[i - 1], gaps[i - 1], target);
                    vertexDays.Add(day);
                }
                for (int i = 0; i < reversalDays; i++) values[++day] = values[day - 1] - direction * surge;
            }
            else
            {
                plateaus = new int[flags]; surges = new int[flags + 1];
                for (int i = 0; i < surges.Length; i++) surges[i] = random.Next(flagMinS, flagMaxS + 1);
                for (int i = 0; i < plateaus.Length; i++) plateaus[i] = random.Next(flagMinP, flagMaxP + 1);
                FitFlagDurations(duration, plateaus, surges, flagMinP, flagMaxP, flagMinS, flagMaxS);
                int day = start;
                int sign = (company == "AUTO" || company == "FOOD")
                    ? ((random.Next(1000000) / 10000d < settings.stableFlagUpStartPercent) ? 1 : -1)
                    : (random.Next(2) == 0 ? -1 : 1);
                for (int i = 0; i <= flags; i++)
                {
                    for (int j = 0; j < surges[i]; j++) { values[day + 1] = values[day] + sign * surge; day++; }
                    vertexDays.Add(day);
                    if (i < flags)
                        for (int j = 0; j < plateaus[i]; j++) { values[day + 1] = values[day] + (j % 2 == 0 ? quiet : -quiet); day++; }
                    sign = -sign; // One shared transition separates adjacent plateaus.
                }
            }
            int end = start + duration;
            for (int day = end + 1; day <= 30; day++) values[day] = values[day - 1] + SmallMove(random, quiet);
            int eventStart = 0, eventLength = 0;
            if (hidden == HiddenPatternKind.Lightning || hidden == HiddenPatternKind.Crash)
            {
                int sign = random.Next(2) == 0 ? -1 : 1;
                int minEvent = Math.Min(hidden == HiddenPatternKind.Lightning ? settings.lightningMinDays : settings.crashMinDays, hiddenLen);
                int maxEvent = Math.Max(minEvent, Math.Min(hidden == HiddenPatternKind.Lightning ? settings.lightningMaxDays : settings.crashMaxDays, hiddenLen));
                eventLength = minEvent == maxEvent ? minEvent : random.Next(minEvent, maxEvent + 1);
                eventStart = random.Next(hiddenStart, hiddenEnd - eventLength + 2);
                for (int day = preludeStart; day <= hiddenEnd; day++)
                {
                    int move = day >= eventStart && day < eventStart + eventLength
                        ? (hidden == HiddenPatternKind.Lightning ? hiddenSurge : -hiddenSurge)
                        : sign * ((day - preludeStart) % 2 == 0 ? quiet : -quiet);
                    values[day] = values[day - 1] + move;
                }
            }
            else if (hidden == HiddenPatternKind.StableReversal || hidden == HiddenPatternKind.UpDown || hidden == HiddenPatternKind.DownUp)
            {
                int sign = random.Next(1000000) / 10000d < settings.HiddenFor(company).downUp ? -1 : 1;
                if (hidden == HiddenPatternKind.UpDown) sign = 1;
                else if (hidden == HiddenPatternKind.DownUp) sign = -1;
                hidden = sign > 0 ? HiddenPatternKind.UpDown : HiddenPatternKind.DownUp;
                int maxSplit = Math.Max(1, hiddenLen - 1);
                int splitMin = Math.Min(settings.stableSplitMinDays, maxSplit);
                int splitMax = Math.Max(splitMin, Math.Min(settings.stableSplitMaxDays, maxSplit));
                int split;
                if (splitMin == splitMax)
                {
                    split = splitMin;
                }
                else if ((company == "FOOD" || company == "AUTO") && hidden == HiddenPatternKind.DownUp)
                {
                    int earlyMax = Math.Min(2, splitMax);
                    if (splitMin <= earlyMax && earlyMax < splitMax)
                    {
                        bool pickEarly = (random.Next(1000000) / 10000d) < settings.stableDownUpEarlySplitPercent;
                        split = pickEarly ? random.Next(splitMin, earlyMax + 1) : random.Next(earlyMax + 1, splitMax + 1);
                    }
                    else
                    {
                        split = random.Next(splitMin, splitMax + 1);
                    }
                }
                else
                {
                    split = random.Next(splitMin, splitMax + 1);
                }
                int reversalMove = company == "FOOD" || company == "AUTO"
                    ? (int)Math.Round(limit * settings.stableHiddenMultiplier, MidpointRounding.AwayFromZero) : 0;
                for (int i = 0; i < hiddenLen; i++)
                    values[hiddenStart + i] = values[hiddenStart - 1 + i] + (i < split ? sign : -sign)
                        * (reversalMove > 0 ? reversalMove : random.Next(1, quiet + 1));
            }
            else if (hidden == HiddenPatternKind.Decline)
            {
                // Two rises and three equal-sized falls (for 5-day hidden) retain a net decline.
                // Starting with a rise also keeps hiddenEnd strictly below hiddenStart.
                int restCount = Math.Max(0, hiddenLen - 1);
                int[] moves;
                if (restCount == 4)
                {
                    moves = volatileHidden ? new[] { hiddenSurge, -hiddenSurge, -hiddenSurge, -hiddenSurge }
                        : new[] { limit, limit, -surge, -surge };
                }
                else
                {
                    moves = new int[restCount];
                    int rises = restCount / 4;
                    for (int i = 0; i < restCount; i++)
                        moves[i] = volatileHidden ? (i < rises ? hiddenSurge : -hiddenSurge)
                            : (i < Math.Max(0, restCount / 2) ? limit : -surge);
                }
                for (int i = moves.Length - 1; i > 0; i--) { int j = random.Next(i + 1); int temp = moves[i]; moves[i] = moves[j]; moves[j] = temp; }
                values[hiddenStart] = values[hiddenStart - 1] + (volatileHidden ? hiddenSurge : (random.Next(2) == 0 ? limit : -limit));
                for (int i = 0; i < moves.Length; i++) values[hiddenStart + 1 + i] = values[hiddenStart + i] + moves[i];
                if (hiddenEnd > hiddenStart && values[hiddenEnd] >= values[hiddenStart]) values[hiddenEnd] = values[hiddenStart] - 1;
            }
            else for (int day = hiddenStart; day <= hiddenEnd; day++) values[day] = values[hiddenStart - 1]; // BANK has no hidden event.
            for (int day = hiddenEnd + 1; day <= 30; day++) values[day] = values[day - 1] + SmallMove(random, quiet);

            if (sample != null)
            {
                sample.StartDay = start; sample.EndDay = end;
                sample.Pattern = shape == BasePatternShape.M ? StockPatternKind.DoubleTop : shape == BasePatternShape.W ? StockPatternKind.DoubleBottom
                    : shape == BasePatternShape.Flag ? StockPatternKind.Flag : StockPatternKind.Rectangle;
                sample.Hidden = hidden; sample.HiddenStartDay = hiddenStart; sample.HiddenEndDay = hiddenEnd;
                sample.HiddenEventStartDay = eventStart; sample.HiddenEventDays = eventLength;
                sample.VertexDays = vertexDays.ToArray(); sample.FlagPlateauDays = plateaus; sample.FlagSurgeDays = surges;
                sample.BoxConverging = converging; sample.BoxDirection = direction; sample.BoxReversed = reversed;
            }
            return values;
        }

        private static int SmallMove(Random random, int quiet) => (random.Next(2) == 0 ? -1 : 1) * random.Next(1, quiet + 1);

        private static void DrawTo(int[] values, int start, int days, int target)
        {
            int from = values[start];
            for (int i = 1; i <= days; i++) values[start + i] = from + (int)Math.Round((target - from) * (double)i / days);
        }

        private static int[] Partition(Random random, int total, int count, int min, int max)
        {
            var result = new int[count];
            for (int i = 0; i < count; i++)
            {
                int remaining = count - i - 1;
                int low = Math.Max(min, total - remaining * max), high = Math.Min(max, total - remaining * min);
                result[i] = random.Next(low, high + 1); total -= result[i];
            }
            return result;
        }

        // Reclaim earlier plateau days first so the last plateau always retains its minimum.
        internal static void FitFlagDurations(int total, int[] plateaus, int[] surges)
            => FitFlagDurations(total, plateaus, surges, 4, 8, 1, 2);

        internal static void FitFlagDurations(int total, int[] plateaus, int[] surges, int minPlateau, int maxPlateau, int minSurge, int maxSurge)
        {
            int used = 0;
            foreach (int days in plateaus) used += days;
            foreach (int days in surges) used += days;
            for (int i = 0; i < plateaus.Length && used > total; i++)
                while (plateaus[i] > minPlateau && used > total) { plateaus[i]--; used--; }
            for (int i = 0; i < surges.Length && used > total; i++)
                while (surges[i] > minSurge && used > total) { surges[i]--; used--; }
            for (int i = 0; i < plateaus.Length && used < total; i++)
                while (plateaus[i] < maxPlateau && used < total) { plateaus[i]++; used++; }
            for (int i = 0; i < surges.Length && used < total; i++)
                while (surges[i] < maxSurge && used < total) { surges[i]++; used++; }
            if (used != total) throw new ArgumentException("FLAG 기간을 주어진 구간에 배치할 수 없습니다.");
        }
    }
}
