// [실험] 그래프 그리기 턴 화면.
// - DrawTurnPanel: 그리기 단계. 마우스로 끌어서 30일 그래프를 그리고 '이 그림으로 제출'.
// - DrawVotePanel: 그림 투표 단계. 4장(A~D, 누가 그렸는지 모름, 1~25일만)에 실시간 표 수와 투표 버튼. 내 그림은 못 찍음.
// - DrawFx.Winner: 정보 탐색 시작에 투표 결과(동점이면 룰렛). 위쪽 '당선 그림 다시 보기'로 다시 열 수 있다.
// - DrawFx.Reveal: 시장 공개 때 작가 공개(어느 기업 = 누구의 그림) + 투표 내역 + 그림과 실제 주가 겹쳐 보기.
// 값과 판정은 모두 서버(DrawRules·IDrawMarket). 여기서는 보여 주기와 입력만 한다.
using System;
using System.Collections.Generic;
using System.Linq;
using BlackWhale.Shared;
using BlackWhale.UI.Presentation;
using BlackWhale.UI.State;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BlackWhale.UI.View
{
    /// <summary>끌어서 그리는 칸. 하루에 한 점, 빠르게 끌어도 지나간 날은 사이 값으로 채운다.</summary>
    public sealed class DrawPad : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        private readonly int?[] _points = new int?[DrawRules.Days + 1];
        private LineChartGraphic _chart;
        private RectTransform _rect;
        private int _lastDay = -1;
        public Action Changed;
        public bool Locked;

        public static DrawPad Create(RectTransform parent)
        {
            var hit = UiKit.Panel(parent, "DrawPad", new Color(0, 0, 0, 0.001f), raycast: true);
            UiKit.Stretch(hit.rectTransform);
            var chartRoot = UiKit.Rect(hit.transform, "DrawChart");
            UiKit.Stretch(chartRoot);
            var pad = hit.gameObject.AddComponent<DrawPad>();
            pad._rect = hit.rectTransform;
            pad._chart = chartRoot.gameObject.AddComponent<LineChartGraphic>();
            pad._points[0] = 0;
            pad.Redraw();
            return pad;
        }

        public bool HasDrawing => _points.Skip(1).Any(p => p.HasValue);

        public void Clear()
        {
            for (int d = 1; d <= DrawRules.Days; d++) _points[d] = null;
            Redraw(); Changed?.Invoke();
        }

        public void Load(int[] points)
        {
            if (!DrawRules.IsValid(points)) return;
            for (int d = 1; d <= DrawRules.Days; d++) _points[d] = points[d];
            Redraw();
        }

        /// <summary>제출할 그림: 안 그린 날은 앞뒤 점 사이 값, 마지막 점 뒤는 그 값 그대로.</summary>
        public int[] Filled() => Fill(_points);

        public static int[] Fill(int?[] points)
        {
            var result = new int[DrawRules.Days + 1];
            int prevDay = 0, prevValue = 0;
            for (int d = 1; d <= DrawRules.Days; d++)
            {
                if (points[d].HasValue) { result[d] = points[d].Value; prevDay = d; prevValue = points[d].Value; continue; }
                int next = Enumerable.Range(d + 1, DrawRules.Days - d).FirstOrDefault(k => points[k].HasValue);
                result[d] = next == 0 ? prevValue : prevValue + (points[next].Value - prevValue) * (d - prevDay) / (next - prevDay);
            }
            return result;
        }

        public void OnPointerDown(PointerEventData e) { _lastDay = -1; Paint(e); }
        public void OnDrag(PointerEventData e) => Paint(e);
        public void OnPointerUp(PointerEventData e) { _lastDay = -1; Changed?.Invoke(); }

        private void Paint(PointerEventData e)
        {
            if (Locked || _rect == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_rect, e.position, e.pressEventCamera, out var local)) return;
            var r = _rect.rect;
            float fx = Mathf.Clamp01((local.x - r.xMin) / Mathf.Max(1f, r.width)), fy = Mathf.Clamp01((local.y - r.yMin) / Mathf.Max(1f, r.height));
            int day = Mathf.Clamp(Mathf.RoundToInt(fx * DrawRules.Days), 1, DrawRules.Days);
            int value = Mathf.Clamp(Mathf.RoundToInt((fy * 2f - 1f) * DrawRules.Scale), -DrawRules.Scale, DrawRules.Scale);
            if (_lastDay > 0 && _lastDay != day && _points[_lastDay].HasValue)
            {
                int from = _points[_lastDay].Value, step = day > _lastDay ? 1 : -1;
                for (int d = _lastDay + step; d != day; d += step)
                    _points[d] = from + (value - from) * (d - _lastDay) / (day - _lastDay);
            }
            _points[day] = value; _lastDay = day;
            Redraw();
        }

        private void Redraw()
        {
            if (_chart == null) return;
            DrawFx.Grid(_chart, true);
            if (!HasDrawing) return;
            var filled = Filled();
            _chart.AddSeries(Enumerable.Range(0, DrawRules.Days + 1).Select(d => new Vector2(d, filled[d])).ToList(), Palette.Accent, 3f);
            _chart.AddSeries(Enumerable.Range(1, DrawRules.Days).Where(d => _points[d].HasValue).Select(d => new Vector2(d, _points[d].Value)).ToList(),
                new Color(1, 1, 1, 0.5f), 0f, 4f);
        }
    }

    /// <summary>그리기 단계 화면(StockSystemPage 안). 같은 단계에서는 다시 만들지 않아 그리던 그림이 지워지지 않는다.</summary>
    public sealed class DrawTurnPanel
    {
        private readonly GameClientController _c;
        private DrawPad _pad;
        private Text _status;
        private Button _submit;
        private int[] _sent;
        private bool _autoSent;
        public string Key { get; private set; }

        public DrawTurnPanel(GameClientController controller) { _c = controller; }

        public void Build(RectTransform root, string key)
        {
            Key = key; _sent = null; _autoSent = false;
            var s = _c.Store.Public;
            var title = UiKit.Label(root, "<b>그래프 그리기</b>  <size=15>" + s.turn + "턴 이벤트</size>", 24, Palette.Text, TextAnchor.UpperLeft);
            UiKit.Stretch(title.rectTransform, 8, 2, 8, 0); title.rectTransform.anchorMin = new Vector2(0, 1); title.rectTransform.offsetMin = new Vector2(8, -34);
            var rule = UiKit.Label(root, "이번 턴 주가를 직접 그려 보세요. 다 그리면 4장이 이름 없이 공개되고 <b>투표 1등</b> 그림이 몰래 한 기업의 실제 주가가 됩니다.\n"
                + "다른 사람에게는 <b>1~" + DrawRules.VisibleDays + "일만</b> 보입니다. <color=#E8892B><b>26~30일 결말은 나만</b></color> 압니다 · 예쁘게 그려 표를 모으고 결말에 함정을 숨겨 보세요.",
                14, Palette.SubText, TextAnchor.UpperLeft);
            UiKit.Stretch(rule.rectTransform); rule.rectTransform.anchorMin = new Vector2(0, 1); rule.rectTransform.offsetMin = new Vector2(8, -78); rule.rectTransform.offsetMax = new Vector2(-8, -36);

            var frame = UiKit.Panel(root, "DrawFrame", Palette.Card, rounded: true);
            UiKit.Stretch(frame.rectTransform, 40, 84, 8, 56);
            UiKit.AddFrame(frame, Palette.CardBorder);
            var area = UiKit.Rect(frame.transform, "DrawArea"); UiKit.Stretch(area, 10, 10, 10, 22);
            _pad = DrawPad.Create(area);
            _pad.Changed = RefreshStatus;
            if (DrawRules.IsValid(_c.Store.View?.drawing) && s.draw?.submittedIds?.Contains(_c.LocalPlayerId) == true)
            { _pad.Load(_c.Store.View.drawing); _sent = (int[])_c.Store.View.drawing.Clone(); }
            DrawFx.AxisLabels(frame.rectTransform, area, true);

            var clear = UiKit.Button(root, "지우기", 14, Palette.AccentSoft, Palette.Accent, () => { _pad.Clear(); });
            clear.name = "ClearDrawing";
            UiKit.Place((RectTransform)clear.transform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(40, 10), new Vector2(110, 36));
            foreach (var preset in new[] { ("급등", 0), ("V자", 1), ("결말 급락", 2) })
            {
                int kind = preset.Item2;
                var b = UiKit.Button(root, preset.Item1, 13, Palette.Card, Palette.Text, () => { _pad.Load(Preset(kind)); RefreshStatus(); });
                b.name = "DrawPreset_" + kind;
                UiKit.Place((RectTransform)b.transform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(160 + kind * 96, 10), new Vector2(88, 36));
            }
            _submit = UiKit.Button(root, "이 그림으로 제출", 15, Palette.Accent, Palette.OnAccent, Submit);
            _submit.name = "SubmitDrawing";
            UiKit.Place((RectTransform)_submit.transform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-8, 10), new Vector2(180, 36));
            _status = UiKit.Label(root, "", 13, Palette.SubText, TextAnchor.MiddleRight);
            UiKit.Place(_status.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-196, 10), new Vector2(380, 36));
            RefreshStatus();
        }

        private static int[] Preset(int kind)
        {
            var p = new int[DrawRules.Days + 1];
            for (int d = 1; d <= DrawRules.Days; d++)
            {
                float t = d / (float)DrawRules.Days;
                float v = kind == 0 ? t * 0.8f + Mathf.Sin(d * 1.3f) * 0.05f
                    : kind == 1 ? -Mathf.Sin(Mathf.PI * t) * 0.7f + t * 0.3f
                    : d <= 25 ? d / 25f * 0.6f : 0.6f - (d - 25) * 0.3f;
                p[d] = Mathf.Clamp(Mathf.RoundToInt(v * DrawRules.Scale), -DrawRules.Scale, DrawRules.Scale);
            }
            return p;
        }

        private void Submit()
        {
            if (_pad == null || !_pad.HasDrawing) return;
            var points = _pad.Filled();
            if (_c.SubmitDrawing(points) == CommandStatus.Sent) { _sent = points; UiSound.Play(UiSound.Kind.Coin); }
            RefreshStatus();
        }

        /// <summary>매 화면 갱신·매 프레임: 제출 현황, 마감 직전 자동 제출.</summary>
        public void Refresh(double remainingSeconds)
        {
            var s = _c.Store.Public;
            if (s == null || _pad == null) return;
            // 그려 놓고 제출을 안 눌렀으면 마감 1.5초 전에 지금 그림을 보낸다(안 그렸으면 서버가 대신 그림).
            if (!_autoSent && !s.paused && !s.developerMode && remainingSeconds > 0 && remainingSeconds < 1.5 && _pad.HasDrawing && !Same(_pad.Filled(), _sent))
            { _autoSent = true; Submit(); }
            RefreshStatus();
        }

        private static bool Same(int[] a, int[] b) => a != null && b != null && a.SequenceEqual(b);

        private void RefreshStatus()
        {
            var s = _c.Store.Public;
            if (_status == null || s == null) return;
            var done = s.draw?.submittedIds ?? new string[0];
            string others = string.Join("  ", (s.players ?? new Player[0]).Select(p => (done.Contains(p.playerId) ? "<color=#5CD17A>✔</color>" : "<color=#7A6748>…</color>") + p.playerId));
            bool mineSent = done.Contains(_c.LocalPlayerId) && _sent != null;
            bool changed = mineSent && _pad.HasDrawing && !Same(_pad.Filled(), _sent);
            string mine = !_pad.HasDrawing ? (mineSent ? "제출함" : "아직 안 그림 · 안 그리면 자동으로 그려집니다")
                : !mineSent ? "그렸으면 제출을 누르세요" : changed ? "<color=#E8892B>고친 그림은 다시 제출해야 반영</color>" : "<color=#5CD17A>제출 완료</color> · 고쳐서 다시 제출 가능";
            string text = mine + "\n" + others;
            if (_status.text != text) _status.text = text;
            bool can = _pad.HasDrawing && !s.paused && !_c.Store.HasPending(DrawRules.Submit) && (!mineSent || changed);
            UiKit.SetButton(_submit, mineSent && !changed ? "제출함" : "이 그림으로 제출", can, can ? Palette.Accent : Palette.Disabled, can ? Palette.OnAccent : Palette.DisabledText);
        }
    }

    /// <summary>동점 룰렛: 후보 이름을 빠르게 돌리다가 점점 느려지며 당선 그림에서 멈춘다.</summary>
    public sealed class DrawRoulette : MonoBehaviour
    {
        private Text _text; private string[] _labels; private string _winner; private float _seconds, _t, _next; private int _i; private Action _done;
        public static void Run(Text text, string[] labels, string winner, float seconds, Action done)
        {
            var r = text.gameObject.AddComponent<DrawRoulette>();
            r._text = text; r._labels = labels; r._winner = winner; r._seconds = seconds; r._done = done;
        }
        private void Update()
        {
            _t += Time.unscaledDeltaTime;
            if (_t >= _seconds) { _text.text = "그림 " + _winner; _done?.Invoke(); Destroy(this); return; }
            if (_t < _next) return;
            _next = _t + 0.05f + 0.25f * (_t / _seconds) * (_t / _seconds); // 점점 느리게
            _i = (_i + 1) % _labels.Length;
            _text.text = "동점! 룰렛 · <b>그림 " + _labels[_i] + "</b>";
            UiSound.Play(UiSound.Kind.Click);
        }
    }

    /// <summary>그림 투표 단계 화면(StockSystemPage 안). 4장을 2×2로, 카드마다 실시간 표 수와 투표 버튼.</summary>
    public sealed class DrawVotePanel
    {
        private readonly GameClientController _c;
        private readonly List<(string label, Text count, Button button, bool own)> _cards = new List<(string, Text, Button, bool)>();
        private Text _status;
        public string Key { get; private set; }
        public DrawVotePanel(GameClientController controller) { _c = controller; }

        public void Build(RectTransform root, string key)
        {
            Key = key; _cards.Clear();
            var s = _c.Store.Public; var mine = _c.Store.View?.drawing;
            string ownLabel = DrawRules.NullIfEmpty(_c.Store.View?.drawOwnLabel);
            var title = UiKit.Label(root, "<b>그림 투표</b>  <size=15>진짜 주가가 될 그림 1장에 투표 · 내 그림은 못 찍음</size>", 24, Palette.Text, TextAnchor.UpperLeft);
            UiKit.Stretch(title.rectTransform); title.rectTransform.anchorMin = new Vector2(0, 1); title.rectTransform.offsetMin = new Vector2(8, -34); title.rectTransform.offsetMax = new Vector2(-8, -2);
            var rule = UiKit.Label(root, "1등 그림이 당선 · 몰표일수록 크게 요동(1표 ×1 · 2표 ×1.5 · 3표 ×2) · 동점이면 룰렛 · <color=#5CD17A>당선 그림을 찍으면 정보 코인 +" + DrawRules.VoteBonusCoins + "</color>"
                + "\n누가 그렸는지는 비밀, 1~25일만 보입니다. <color=#E8892B>26~30일 결말은 작가만</color> 압니다. 예쁜 그림일수록 함정일 수도?", 13, Palette.SubText, TextAnchor.UpperLeft);
            UiKit.Stretch(rule.rectTransform); rule.rectTransform.anchorMin = new Vector2(0, 1); rule.rectTransform.offsetMin = new Vector2(8, -74); rule.rectTransform.offsetMax = new Vector2(-8, -36);
            var grid = UiKit.Rect(root, "VoteGrid"); UiKit.Stretch(grid, 0, 78, 0, 30);
            var cards = s.draw?.cards ?? new DrawingCard[0];
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i]; bool own = DrawFx.IsMineCard(card, mine, ownLabel);
                var cell = UiKit.Rect(grid, "VoteCard_" + card.label);
                UiKit.Anchor(cell, i % 2 / 2f, i < 2 ? .5f : 0, (i % 2 + 1) / 2f, i < 2 ? 1 : .5f, 4, 4);
                var chartBox = UiKit.Rect(cell, "Chart"); UiKit.Stretch(chartBox, 0, 0, 150, 0);
                DrawFx.MiniCard(chartBox, "그림 " + card.label + (own ? "  <size=12>· 내 그림</size>" : ""), own ? mine : card.points, own ? new Color32(0xE8, 0x89, 0x2B, 0xFF) : Palette.Accent, own);
                var side = UiKit.Panel(cell, "VoteSide", Palette.Card, rounded: true);
                UiKit.Stretch(side.rectTransform); side.rectTransform.anchorMin = new Vector2(1, 0); side.rectTransform.offsetMin = new Vector2(-144, 0); side.rectTransform.offsetMax = Vector2.zero;
                UiKit.AddFrame(side, Palette.CardBorder);
                var count = UiKit.Label(side.transform, "0", 40, Palette.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
                UiKit.Stretch(count.rectTransform, 0, 8, 0, 52);
                string label = card.label;
                var button = UiKit.Button(side.transform, own ? "내 그림" : "투표", 15, Palette.Accent, Palette.OnAccent, () => _c.VoteDrawing(label));
                button.name = "VoteDrawing_" + label;
                UiKit.Place((RectTransform)button.transform, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 8), new Vector2(120, 36));
                _cards.Add((label, count, button, own));
                UiAnim.FlipIn(cell, "draw-vote:" + s.turn + ":" + label, 0.05f + i * 0.1f, 0.3f);
            }
            _status = UiKit.Label(root, "", 13, Palette.SubText, TextAnchor.MiddleRight);
            UiKit.Stretch(_status.rectTransform); _status.rectTransform.anchorMax = new Vector2(1, 0); _status.rectTransform.offsetMin = new Vector2(8, 2); _status.rectTransform.offsetMax = new Vector2(-8, 28);
            Refresh();
        }

        public void Refresh()
        {
            var s = _c.Store.Public;
            if (s?.draw == null || _status == null) return;
            string myVote = DrawRules.NullIfEmpty(_c.Store.View?.drawVote);
            for (int i = 0; i < _cards.Count; i++)
            {
                var (label, count, button, own) = _cards[i];
                int n = s.draw.voteCounts != null && i < s.draw.voteCounts.Length ? s.draw.voteCounts[i] : 0;
                string text = n + "<size=16>표</size>";
                if (count.text != text) { if (count.text != "0" || n > 0) UiAnim.Pulse(count.rectTransform, 0f, 1.25f); count.text = text; }
                bool mineVote = myVote == label;
                bool can = !own && !mineVote && !s.paused && !_c.Store.HasPending(DrawRules.Vote);
                UiKit.SetButton(button, own ? "내 그림" : mineVote ? "내 표 ✔" : myVote == null ? "투표" : "여기로 바꾸기", can,
                    mineVote ? Palette.Maroon : can ? Palette.Accent : Palette.Disabled, mineVote ? Palette.MaroonText : can ? Palette.OnAccent : Palette.DisabledText);
            }
            var voted = s.draw.votedIds ?? new string[0];
            string who = string.Join("  ", (s.players ?? new Player[0]).Select(p => (voted.Contains(p.playerId) ? "<color=#5CD17A>✔</color>" : "<color=#7A6748>…</color>") + p.playerId));
            string text2 = (myVote == null ? "아직 투표 안 함 · 마감 전에는 바꿀 수 있음" : "그림 " + myVote + "에 투표함 · 마감 전에는 바꿀 수 있음") + "   " + who;
            if (_status.text != text2) _status.text = text2;
        }
    }

    public static class DrawFx
    {
        private static readonly Color Orange = new Color32(0xE8, 0x89, 0x2B, 0xFF);
        private static readonly Color Hidden = new Color32(0xE8, 0x89, 0x2B, 0x22);

        /// <summary>그리기·작은 그림 공통 배경: 0선, 5일 눈금, 26~30일(결말) 음영.</summary>
        public static void Grid(LineChartGraphic chart, bool big)
        {
            chart.Clear();
            chart.SetRange(0, DrawRules.Days, -DrawRules.Scale, DrawRules.Scale);
            chart.AddBand(DrawRules.VisibleDays, DrawRules.Days, Hidden);
            for (int d = 5; d < DrawRules.Days; d += 5) chart.AddVLine(d, Palette.Grid, 1f);
            if (big) { chart.AddHLine(DrawRules.Scale / 2, Palette.Grid, 1f); chart.AddHLine(-DrawRules.Scale / 2, Palette.Grid, 1f); }
            chart.AddHLine(0, Palette.SubText, big ? 2f : 1f);
            chart.AddVLine(DrawRules.VisibleDays, Orange, big ? 2f : 1f);
        }

        public static void AxisLabels(RectTransform frame, RectTransform area, bool big)
        {
            int size = big ? 12 : 10;
            var up = UiKit.Label(frame, big ? "상승 ▲" : "▲", size, Palette.Up, TextAnchor.UpperLeft); UiKit.Stretch(up.rectTransform, 4, 2, 4, 2);
            var down = UiKit.Label(frame, big ? "하락 ▼" : "▼", size, Palette.Down, TextAnchor.LowerLeft); UiKit.Stretch(down.rectTransform, 4, 2, 4, 2);
            var start = UiKit.Label(frame, "0일", size, Palette.SubText, TextAnchor.LowerLeft); UiKit.Stretch(start.rectTransform, big ? 12 : 6, 0, 0, 2);
            start.rectTransform.offsetMin = new Vector2(big ? 60 : 18, 2);
            var end = UiKit.Label(frame, (big ? "결말 · 나만 앎  " : "") + "30일", size, Orange, TextAnchor.LowerRight); UiKit.Stretch(end.rectTransform, 0, 0, 8, 2);
            if (big)
            {
                var mark = UiKit.Label(frame, DrawRules.VisibleDays + "일", size, Orange, TextAnchor.UpperCenter);
                UiKit.Place(mark.rectTransform, new Vector2(DrawRules.VisibleDays / (float)DrawRules.Days, 1), new Vector2(.5f, 1), new Vector2(0, -2), new Vector2(60, 16));
                var hint = UiKit.Label(area, "<color=#B39C74>여기를 마우스로 누른 채 왼쪽에서 오른쪽으로 끌어 그리세요</color>", 13, Palette.SubText, TextAnchor.UpperCenter);
                UiKit.Stretch(hint.rectTransform, 0, 4, 0, 0);
            }
        }

        private static RectTransform Overlay(RectTransform screen, string name, float autoClose)
        {
            var old = screen.Find(name);
            if (old != null) UnityEngine.Object.Destroy(old.gameObject);
            var dim = UiKit.Panel(screen, name, new Color(0, 0, 0, 0.9f), raycast: true);
            UiKit.Stretch(dim.rectTransform);
            dim.transform.SetAsLastSibling();
            var root = dim.rectTransform;
            UiKit.Click(dim.gameObject, () => { if (root != null) UnityEngine.Object.Destroy(root.gameObject); });
            if (Application.isPlaying && autoClose > 0) UnityEngine.Object.Destroy(root.gameObject, autoClose);
            return root;
        }

        private static Text Line(RectTransform parent, string text, int size, float y, float height, Color? color = null)
        {
            var box = UiKit.Rect(parent, "Line");
            UiKit.Place(box, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, y), new Vector2(1100, height));
            return UiKit.Label(box, text, size, color ?? Color.white, TextAnchor.MiddleCenter);
        }

        /// <summary>작은 그림 카드 하나. points가 25일까지면 26~30일은 '?'로.</summary>
        private static RectTransform Card(RectTransform parent, string title, int[] points, Color lineColor, bool highlight, Vector2 pos, Vector2 size, int[] actualBps = null, string company = null, int amplifyPercent = 100)
        {
            var holder = UiKit.Rect(parent, "DrawingCardHolder");
            UiKit.Place(holder, new Vector2(.5f, .5f), new Vector2(.5f, .5f), pos, size);
            MiniCard(holder, title, points, lineColor, highlight, actualBps, company, amplifyPercent);
            return holder;
        }

        /// <summary>parent를 꽉 채우는 그림 카드. points가 25일까지면 26~30일은 '?'로.</summary>
        public static RectTransform MiniCard(RectTransform parent, string title, int[] points, Color lineColor, bool highlight, int[] actualBps = null, string company = null, int amplifyPercent = 100)
        {
            var panel = UiKit.Panel(parent, "DrawingCard", highlight ? Palette.Maroon : Palette.Card, rounded: true);
            UiKit.Stretch(panel.rectTransform);
            UiKit.AddFrame(panel, highlight ? Palette.MaroonBorder : Palette.CardBorder);
            var head = UiKit.Label(panel.transform, title, 18, highlight ? Palette.MaroonText : Palette.Text, TextAnchor.UpperLeft);
            UiKit.Stretch(head.rectTransform, 10, 6, 10, 0);
            var area = UiKit.Rect(panel.transform, "Mini"); UiKit.Stretch(area, 10, 34, 10, 18);
            var chart = area.gameObject.AddComponent<LineChartGraphic>();
            Grid(chart, false);
            if (actualBps != null && company != null)
            {
                float range = DrawRules.RangeBps(company) * Mathf.Max(100, amplifyPercent) / 100f;
                chart.AddSeries(Enumerable.Range(0, Math.Min(actualBps.Length, DrawRules.Days + 1)).Select(d => new Vector2(d, actualBps[d] * DrawRules.Scale / range)).ToList(), new Color(1, 1, 1, 0.85f), 2f);
            }
            if (points != null && points.Length > 1)
                chart.AddSeries(Enumerable.Range(0, Math.Min(points.Length, DrawRules.Days + 1)).Select(d => new Vector2(d, points[d])).ToList(), lineColor, 3f);
            if (points != null && points.Length <= DrawRules.VisibleDays + 1)
            {
                var q = UiKit.Label(area, "?", 26, Orange, TextAnchor.MiddleCenter, FontStyle.Bold);
                q.rectTransform.anchorMin = new Vector2(DrawRules.VisibleDays / (float)DrawRules.Days, 0); q.rectTransform.anchorMax = Vector2.one;
                q.rectTransform.offsetMin = q.rectTransform.offsetMax = Vector2.zero;
            }
            AxisLabels(panel.rectTransform, area, false);
            return panel.rectTransform;
        }

        private static bool IsMine(DrawingCard card, int[] mine, string ownLabel = null)
        {
            if (card == null) return false;
            if (!string.IsNullOrEmpty(ownLabel)) return card.label == ownLabel;
            return mine != null && card.points != null && DrawRules.VisiblePart(mine).SequenceEqual(card.points);
        }

        public static bool IsMineCard(DrawingCard card, int[] mine, string ownLabel = null) => IsMine(card, mine, ownLabel);

        /// <summary>
        /// 투표 결과 발표(정보 탐색 시작). 동점이었으면 룰렛이 돌다가 당선 그림에서 멈춘다(roulette = true일 때만).
        /// 당선 그림을 크게, 나머지는 작게. 어느 기업인지는 비밀.
        /// </summary>
        public static void Winner(RectTransform screen, DrawTurnState draw, int[] mine, string myVote, bool roulette, string ownLabel = null)
        {
            if (screen == null || draw?.cards == null || draw.cards.Length == 0 || string.IsNullOrEmpty(draw.winnerLabel)) return;
            myVote = DrawRules.NullIfEmpty(myVote); mine = DrawRules.NullIfEmpty(mine); ownLabel = DrawRules.NullIfEmpty(ownLabel);
            var root = Overlay(screen, "DrawWinner", 0);
            var winner = draw.cards.FirstOrDefault(c => c.label == draw.winnerLabel);
            int[] counts = draw.voteCounts ?? new int[0];
            int top = counts.Length == 0 ? 0 : counts.Max();
            var tied = draw.cards.Where((c, i) => i < counts.Length && counts[i] == top).Select(c => c.label).ToArray();
            bool own = IsMine(winner, mine, ownLabel);
            string swing = draw.amplifyPercent > 100 ? " → 흔들림 <color=#E8892B><b>×" + (draw.amplifyPercent / 100f).ToString("0.#") + "</b></color>" : "";
            var title = Line(root, "<color=#E8892B><b>투표 결과</b></color>", 44, 260, 56);
            var result = Line(root, "", 34, 205, 50);
            string final = "<b>그림 " + draw.winnerLabel + "</b> 당선!  " + draw.winnerVotes + "표" + swing + (own ? "  <color=#E8892B>(내 그림!)</color>" : "");
            if (roulette && tied.Length > 1 && Application.isPlaying)
                DrawRoulette.Run(result, tied, draw.winnerLabel, 1.6f, () => result.text = final);
            else result.text = final;
            string hit = myVote == null ? "투표하지 않았습니다" : myVote == draw.winnerLabel
                ? "<color=#5CD17A>적중! 정보 코인 +" + draw.voteBonusCoins + "개</color>" : "내 표(그림 " + myVote + ")는 떨어졌습니다";
            Line(root, hit, 20, 165, 30);
            Line(root, "6개 기업 중 <b>1곳</b>(BANK 제외)이 이 그림대로 움직입니다 · 어디인지는 <b>아무도 모릅니다</b>", 20, 130, 30);
            Line(root, "<color=#B39C74>처음 며칠은 다른 기업들도 비슷하게 움직입니다 · 이번 턴은 공개 힌트 없음, 산 정보만 보입니다 · 26~30일 결말(?)은 작가만 압니다</color>", 14, 100, 24);
            var big = Card(root, "당선 그림 " + draw.winnerLabel + (own ? "  <size=13>· 내 그림 (결말까지 보임)</size>" : ""), own ? mine : winner?.points,
                own ? Orange : Palette.Accent, own, new Vector2(-150, -70), new Vector2(620, 260));
            UiAnim.Rise(big, roulette ? 1.7f : 0.1f);
            for (int i = 0, k = 0; i < draw.cards.Length; i++)
            {
                if (draw.cards[i].label == draw.winnerLabel) continue;
                var small = Card(root, "그림 " + draw.cards[i].label + "  <size=12>" + (i < counts.Length ? counts[i] : 0) + "표</size>", draw.cards[i].points,
                    new Color(1, 1, 1, 0.5f), false, new Vector2(330, 15 - k * 92), new Vector2(300, 86));
                k++;
            }
            Line(root, "<color=#9A9A9A>화면을 누르면 닫힘 · 위쪽 가운데 '당선 그림 다시 보기'로 다시 열 수 있습니다</color>", 15, -250, 26);
            UiSound.Play(UiSound.Kind.Turn);
        }

        /// <summary>정답 발표: 어느 기업이 누구의 그림이었는지 + 그림과 실제 주가 겹쳐 보기.</summary>
        public static void Reveal(RectTransform screen, DrawTurnState draw, RevealedCompany[] market, string me, Func<string, string> nameOf)
        {
            if (screen == null || draw == null || !draw.revealed || string.IsNullOrEmpty(draw.companyId)) return;
            var root = Overlay(screen, "DrawReveal", 9f);
            var company = CompanyCatalog.Get(draw.companyId);
            string companyName = company != null ? company.Label : draw.companyId;
            string author = draw.authorId == me ? "<color=#E8892B>나(" + me + ")</color>" : nameOf?.Invoke(draw.authorId) ?? draw.authorId;
            Line(root, "<color=#E8892B><b>정답 공개</b></color>", 46, 240, 60);
            var main = Line(root, "<b>" + companyName + "</b>의 이번 턴 주가는 <b>그림 " + draw.authorLabel + "</b>였습니다", 28, 170, 44);
            var who = Line(root, "그린 사람: <b>" + author + "</b>", 26, 128, 40);
            string votes = draw.votes == null || draw.votes.Length == 0 ? "투표 없음 (추첨)" : string.Join("   ", draw.votes.Select(v =>
                (v.playerId == me ? "나" : v.playerId) + " → " + (v.label == draw.authorLabel ? "<color=#5CD17A>" + v.label + "</color>" : v.label)));
            var voteLine = Line(root, "<color=#B39C74>투표:</color> " + votes, 18, 92, 28);
            var actual = market?.FirstOrDefault(c => c.companyId == draw.companyId)?.dailyChangesBps;
            var card = Card(root, "주황 = 그림 · 흰색 = 실제 " + draw.companyId + " 주가" + (draw.amplifyPercent > 100 ? " (몰표 ×" + (draw.amplifyPercent / 100f).ToString("0.#") + ")" : ""),
                draw.authorDrawing, Orange, false, new Vector2(0, -80), new Vector2(760, 260), actual, draw.companyId, draw.amplifyPercent);
            UiAnim.Rise(main.rectTransform.parent as RectTransform, 0.2f);
            UiAnim.Rise(who.rectTransform.parent as RectTransform, 0.9f);
            UiAnim.Rise(voteLine.rectTransform.parent as RectTransform, 1.1f);
            UiAnim.Rise(card, 1.3f);
            Line(root, "<color=#9A9A9A>화면을 누르면 닫힘</color>", 15, -230, 26);
            UiSound.Play(UiSound.Kind.Turn);
        }
    }
}
