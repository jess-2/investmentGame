// [실험] 교환(견제) 턴 연출. 값은 서버 결과 그대로이고, 보이는 효과만 담당한다.
// - Intro: 교환 턴이 시작되면 화면 전체를 덮는 카드로 '이번 턴 당신은 P4의 계좌를 운용합니다'를 크게 보여 준다.
//          플레이어 색상은 유지하며 자산 변경을 보여 준 뒤, 클릭하거나 7초가 지나면 닫힌다.
// - Ceremony: 교환 턴 정산 때 '견제왕 발표'. 누가 누구를 몇 % 떨어뜨렸는지 한 줄씩(덜 떨어뜨린 사람부터) 공개하고,
//             마지막에 1등(견제왕)과 보너스 수익률을 발표한다. 클릭하거나 끝나고 6초 뒤 닫힌다.
using System;
using System.Linq;
using BlackWhale.Shared;
using BlackWhale.UI.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace BlackWhale.UI.View
{
    public static class SwapFx
    {
        private static readonly Color Red = new Color32(0xFF, 0x6B, 0x6B, 0xFF);
        private const string RedHex = "#FF6B6B";

        private static RectTransform Overlay(RectTransform screen, string name, float autoClose)
        {
            var old = screen.Find(name);
            if (old != null) UnityEngine.Object.Destroy(old.gameObject);
            var dim = UiKit.Panel(screen, name, new Color(0, 0, 0, 0.92f), raycast: true);
            UiKit.Stretch(dim.rectTransform);
            dim.transform.SetAsLastSibling();
            var root = dim.rectTransform;
            UiKit.Click(dim.gameObject, () => { if (root != null) UnityEngine.Object.Destroy(root.gameObject); });
            if (Application.isPlaying) UnityEngine.Object.Destroy(root.gameObject, autoClose);
            return root;
        }

        private static Text Line(RectTransform parent, string text, int size, float y, float height, FontStyle style = FontStyle.Normal)
        {
            var box = UiKit.Rect(parent, "Line");
            UiKit.Place(box, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, y), new Vector2(1100, height));
            var label = UiKit.Label(box, text, size, Color.white, TextAnchor.MiddleCenter, style);
            return label;
        }

        public static void Intro(RectTransform screen, string target, string hunter, int bonusPercent,
            string playerId = null, string playerName = null, long ownAssets = 0, long targetAssets = 0,
            string targetPlayerId = null, string hunterPlayerId = null)
        {
            if (screen == null) return;
            var root = Overlay(screen, "SwapIntro", 7.0f);
            Line(root, "<color=" + RedHex + ">계좌 교환</color>", 48, 180, 66, FontStyle.Bold);
            Line(root, "이번 턴은 다른 플레이어의 계좌를 대신 운용합니다!", 23, 121, 40);
            Color ownColor = Palette.Player(playerId);
            Color targetColor = !string.IsNullOrEmpty(targetPlayerId) ? Palette.Player(targetPlayerId) : ownColor;
            string targetHex = ColorUtility.ToHtmlStringRGB(targetColor);
            string hunterHex = !string.IsNullOrEmpty(hunterPlayerId) ? ColorUtility.ToHtmlStringRGB(Palette.Player(hunterPlayerId)) : "F2E6CC";
            RectTransform MakeCard(string name, float x, string caption, long assets, Color cardColor)
            {
                var frame = UiKit.Panel(root, name, cardColor, rounded: true).rectTransform;
                UiKit.Place(frame, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(x, 10), new Vector2(350, 130));
                var inside = UiKit.Panel(frame, "Inside", Palette.Card).rectTransform; UiKit.Stretch(inside, 3, 3, 3, 3);
                var label = UiKit.Label(inside, caption, 17, cardColor, TextAnchor.UpperCenter, FontStyle.Bold); UiKit.Stretch(label.rectTransform, 10, 15, 10, 60);
                var amount = UiKit.Label(inside, DisplayFormat.Money(assets), 25, Palette.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
                amount.name = name + "Amount"; UiKit.Stretch(amount.rectTransform, 10, 48, 10, 8);
                if (name == "SwapTargetAssets") UiAnim.Count(amount, ownAssets, targetAssets, v => DisplayFormat.Money(v), .9f, .15f);
                return frame;
            }
            var source = MakeCard("SwapOwnAssets", -210, (playerName ?? "나") + " · 내 자산", ownAssets, ownColor);
            var destination = MakeCard("SwapTargetAssets", 210, target + "의 계좌 · 내가 운용", targetAssets, targetColor);
            Line(root, "→", 36, 10, 60);
            Line(root, "목표: <color=#" + targetHex + "><b>" + target + "</b></color> <color=#FFD84D>계좌의 자산을 최대한 많이 떨어뜨리세요!</color>", 23, -100, 42, FontStyle.Bold);
            Line(root, "내 계좌는 <color=#" + hunterHex + "><b>" + hunter + "</b></color> 운용 · 가장 많이 떨어뜨린 견제왕은 하락률의 " + bonusPercent + "% 보너스 획득", 15, -148, 28);
            Line(root, "<color=#D9C7A0><b>클릭하여 바로 시작</b></color> <size=13><color=#9A9A9A>(7초 후 자동 닫힘)</color></size>", 15, -182, 26);
            UiAnim.Slide(source, new Vector2(-330, 10), new Vector2(-210, 10), .65f);
            UiAnim.Slide(destination, new Vector2(330, 10), new Vector2(210, 10), .65f);
            UiSound.Play(UiSound.Kind.Turn);
        }
        public static void Ceremony(RectTransform screen, ScoreRow[] rows, string me, Func<string, string> displayName = null)
        {
            if (screen == null || rows == null) return;
            var swaps = rows.Where(r => r != null && !string.IsNullOrEmpty(r.swapAccountId))
                .OrderByDescending(r => r.swapAccountReturnBps).ThenBy(r => r.playerId).ToArray(); // 덜 떨어뜨린 사람부터
            if (swaps.Length == 0) return;
            const float step = 1.3f;
            float end = 1.2f + swaps.Length * step + 1.0f;
            var root = Overlay(screen, "SwapCeremony", end + 7f);
            var title = Line(root, "<color=" + RedHex + ">견제왕 발표</color>", 60, 230, 90, FontStyle.Bold);
            UiAnim.Pulse(title.rectTransform.parent as RectTransform, 0f, 1.12f);
            Line(root, "<color=#9A9A9A>누가 누구를 얼마나 떨어뜨렸을까?</color>", 20, 170, 34);
            System.Func<string, string> name = id => id == me ? id + "(나)" : id;
            if (displayName != null) name = id => displayName(id) + (id == me ? "(나)" : "");
            for (int i = 0; i < swaps.Length; i++)
            {
                var r = swaps[i];
                bool aboutMe = r.swapAccountId == me, byMe = r.playerId == me;
                string pct = DisplayFormat.Percent(r.swapAccountReturnBps);
                string text = aboutMe ? "<b>" + name(r.playerId) + "</b>가 <b>" + name(me) + "</b>를 <color=" + RedHex + "><b>" + pct + "</b></color> 떨어뜨렸다"
                    : "<b>" + name(r.playerId) + "</b> → <b>" + name(r.swapAccountId) + "</b> 계좌  <color=" + RedHex + "><b>" + pct + "</b></color>";
                if (r.swapAccountReturnBps >= 0) text = "<b>" + name(r.playerId) + "</b> → <b>" + name(r.swapAccountId) + "</b> 계좌  <color=#9A9A9A>" + pct + " (못 떨어뜨림)</color>";
                var line = Line(root, text, aboutMe || byMe ? 30 : 26, 100 - i * 52, 48);
                float delay = 1.2f + i * step;
                UiAnim.Rise(line.rectTransform.parent as RectTransform, delay);
                DelayedAction.Run(root, delay, () => UiSound.Play(UiSound.Kind.Sell));
            }
            var winners = swaps.Where(r => r.swapBonus > 0).ToArray();
            string crown = winners.Length == 0 ? "아무도 떨어뜨리지 못해 견제왕이 없습니다"
                : "견제왕  <color=" + RedHex + ">" + string.Join(", ", winners.Select(w => name(w.playerId))) + "</color>";
            string bonus = winners.Length == 0 ? "" : string.Join("   ", winners.Select(w => name(w.playerId) + " 보너스 수익률 <b>+"
                + DisplayFormat.Percent(-w.swapAccountReturnBps * SwapRules.BonusPercent / 100, false) + "</b>  (+" + DisplayFormat.Money(w.swapBonus) + ")"));
            var crownLine = Line(root, crown, 46, -130, 70, FontStyle.Bold);
            var bonusLine = Line(root, bonus, 24, -190, 40);
            float last = 1.2f + swaps.Length * step + 0.4f;
            UiAnim.Rise(crownLine.rectTransform.parent as RectTransform, last, 60f, 0.7f);
            UiAnim.Rise(bonusLine.rectTransform.parent as RectTransform, last + 0.5f);
            DelayedAction.Run(root, last, () => { UiSound.Play(UiSound.Kind.Coin); UiSound.Play(UiSound.Kind.Turn); });
            DelayedAction.Run(root, last + 0.2f, () => { if (crownLine != null) UiAnim.Pulse(crownLine.rectTransform.parent as RectTransform, 0f, 1.18f); });
        }
    }
}
