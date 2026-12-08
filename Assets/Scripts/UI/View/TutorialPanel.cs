using System;
using UnityEngine;
using UnityEngine.UI;

namespace BlackWhale.UI.View
{
    // Coach marks over the actual TabletView; only the highlighted control receives pointer input.
    public sealed class TutorialPanel : MonoBehaviour
    {
        private RectTransform root, bubble, highlight, line, arrow;
        private readonly RectTransform[] shades = new RectTransform[4];
        private Text heading, body, hint;
        private Button next;
        private Func<RectTransform> locate;
        private Action advance;
        public RectTransform Target { get; private set; }

        public static TutorialPanel Create(RectTransform parent, Action close, Action restart)
        {
            var root = UiKit.Rect(parent, "TutorialCoach"); UiKit.Stretch(root);
            var coach = root.gameObject.AddComponent<TutorialPanel>(); coach.root = root;
            for (int i = 0; i < 4; i++) coach.shades[i] = UiKit.Panel(root, "TutorialShade" + i, new Color(0, 0, 0, .58f), raycast: true).rectTransform;
            var frame = UiKit.Panel(root, "TutorialTarget", Palette.Accent);
            frame.sprite = UiKit.PixelFrame; frame.type = Image.Type.Sliced; coach.highlight = frame.rectTransform;
            coach.line = UiKit.Panel(root, "TutorialPointerLine", Palette.Accent).rectTransform;
            coach.arrow = UiKit.Rect(root, "TutorialArrow"); coach.arrow.gameObject.AddComponent<TutorialArrowGraphic>().color = Palette.Accent;
            coach.bubble = UiKit.Panel(root, "TutorialSpeechBubble", Palette.Card, rounded: true, raycast: true).rectTransform;
            UiKit.AddFrame(coach.bubble.GetComponent<Image>(), Palette.Accent);
            coach.heading = Label(coach.bubble, "TutorialHeading", 17, 14, 30);
            coach.body = Label(coach.bubble, "TutorialExplanation", 15, 50, 126);
            coach.body.resizeTextForBestFit = true; coach.body.resizeTextMinSize = 11; coach.body.resizeTextMaxSize = 15;
            coach.hint = Label(coach.bubble, "TutorialHint", 11, 177, 20); coach.hint.color = Palette.SubText;
            coach.next = UiKit.Button(coach.bubble, "다음", 13, Palette.AccentSoft, Palette.Accent, () => coach.advance?.Invoke());
            coach.next.name = "TutorialNext";
            UiKit.Place((RectTransform)coach.next.transform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-14, 12), new Vector2(138, 30));
            var toolbar = UiKit.Panel(root, "TutorialToolbar", Palette.Screen, raycast: true).rectTransform;
            toolbar.anchorMin = new Vector2(0, 1); toolbar.anchorMax = Vector2.one;
            toolbar.offsetMin = new Vector2(0, -38); toolbar.offsetMax = Vector2.zero;
            var status = UiKit.Label(toolbar, "튜토리얼 · 실제 화면에서 기본 조작 · 증강 2종 · 특수턴 연습 · 설명 중 시간 정지", 12, Palette.Text);
            UiKit.Stretch(status.rectTransform, 16, 5, 280, 5);
            var reset = UiKit.Button(toolbar, "처음부터", 12, Palette.Card, Palette.Text, () => restart()); reset.name = "TutorialRestart";
            UiKit.Place((RectTransform)reset.transform, new Vector2(1, .5f), new Vector2(1, .5f), new Vector2(-146, 0), new Vector2(118, 28));
            var exit = UiKit.Button(toolbar, "연습 종료", 12, Palette.Card, Palette.Text, () => close()); exit.name = "CloseTutorial";
            UiKit.Place((RectTransform)exit.transform, new Vector2(1, .5f), new Vector2(1, .5f), new Vector2(-16, 0), new Vector2(118, 28));
            return coach;
        }
        public void Show(int index, int count, string title, string message, Func<RectTransform> target, bool waiting, Action next, string label = "다음")
        {
            heading.text = (index + 1) + "/" + count + "  " + title; body.text = message;
            locate = target; advance = next;
            this.next.interactable = !waiting; this.next.GetComponentInChildren<Text>().text = waiting ? "화면에서 직접 해보기" : label;
            hint.text = waiting ? "화살표가 가리키는 실제 화면을 조작하세요." : "대상을 확인한 뒤 다음을 눌러주세요.";
            RefreshPosition();
        }
        private void LateUpdate() { transform.SetAsLastSibling(); RefreshPosition(); }
        private void OnEnable() { Canvas.willRenderCanvases += RefreshPosition; }
        private void OnDisable() { Canvas.willRenderCanvases -= RefreshPosition; }
        private void RefreshPosition()
        {
            if (root == null || bubble == null) return;
            Target = locate?.Invoke(); var bounds = root.rect;
            Rect hole = new Rect(bounds.center - new Vector2(2, 2), new Vector2(4, 4));
            if (Target != null && Target.gameObject.activeInHierarchy) {
                var corners = new Vector3[4]; Target.GetWorldCorners(corners);
                Vector2 min = root.InverseTransformPoint(corners[0]), max = root.InverseTransformPoint(corners[2]);
                hole = Rect.MinMaxRect(Mathf.Clamp(min.x - 6, bounds.xMin, bounds.xMax), Mathf.Clamp(min.y - 6, bounds.yMin, bounds.yMax),
                    Mathf.Clamp(max.x + 6, bounds.xMin, bounds.xMax), Mathf.Clamp(max.y + 6, bounds.yMin, bounds.yMax));
            }
            SetRect(highlight, hole);
            SetRect(shades[0], Rect.MinMaxRect(bounds.xMin, bounds.yMin, hole.xMin, bounds.yMax));
            SetRect(shades[1], Rect.MinMaxRect(hole.xMax, bounds.yMin, bounds.xMax, bounds.yMax));
            SetRect(shades[2], Rect.MinMaxRect(hole.xMin, bounds.yMin, hole.xMax, hole.yMin));
            SetRect(shades[3], Rect.MinMaxRect(hole.xMin, hole.yMax, hole.xMax, bounds.yMax));
            var size = new Vector2(Mathf.Min(420, bounds.width - 32), 246); Vector2 position;
            if (bounds.xMax - hole.xMax > size.x + 22) position = new Vector2(hole.xMax + 18 + size.x / 2, hole.center.y);
            else if (hole.xMin - bounds.xMin > size.x + 22) position = new Vector2(hole.xMin - 18 - size.x / 2, hole.center.y);
            else if (hole.yMin - bounds.yMin > size.y + 22) position = new Vector2(hole.center.x, hole.yMin - 18 - size.y / 2);
            else position = new Vector2(hole.center.x, hole.yMax + 18 + size.y / 2);
            position.x = Mathf.Clamp(position.x, bounds.xMin + size.x / 2 + 12, bounds.xMax - size.x / 2 - 12);
            position.y = Mathf.Clamp(position.y, bounds.yMin + size.y / 2 + 12, bounds.yMax - size.y / 2 - 48);
            SetRect(bubble, new Rect(position - size / 2, size));
            var bubbleRect = new Rect(position - size / 2, size);
            Vector2 start = new Vector2(Mathf.Clamp(hole.center.x, bubbleRect.xMin, bubbleRect.xMax), Mathf.Clamp(hole.center.y, bubbleRect.yMin, bubbleRect.yMax));
            Vector2 end = new Vector2(Mathf.Clamp(start.x, hole.xMin, hole.xMax), Mathf.Clamp(start.y, hole.yMin, hole.yMax));
            var delta = end - start; float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
            UiKit.Place(line, new Vector2(.5f, .5f), new Vector2(0, .5f), start, new Vector2(delta.magnitude, 2)); line.localEulerAngles = new Vector3(0, 0, angle);
            UiKit.Place(arrow, new Vector2(.5f, .5f), new Vector2(1, .5f), end, new Vector2(14, 14)); arrow.localEulerAngles = new Vector3(0, 0, angle);
            highlight.gameObject.SetActive(Target != null); line.gameObject.SetActive(Target != null && delta.magnitude > 4); arrow.gameObject.SetActive(Target != null && delta.magnitude > 4);
        }
        private static void SetRect(RectTransform rt, Rect r) => UiKit.Place(rt, new Vector2(.5f, .5f), new Vector2(.5f, .5f), r.center, r.size);
        private static Text Label(RectTransform parent, string name, int size, float top, float height)
        {
            var text = UiKit.Label(parent, "", size, Palette.Text, TextAnchor.UpperLeft); text.name = name;
            text.rectTransform.anchorMin = new Vector2(0, 1); text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(16, -top - height); text.rectTransform.offsetMax = new Vector2(-16, -top); return text;
        }
    }
    public sealed class TutorialArrowGraphic : MaskableGraphic
    {
        protected override void Awake() { base.Awake(); raycastTarget = false; }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); var r = rectTransform.rect;
            vh.AddVert(new Vector3(r.xMax, r.center.y), color, Vector2.zero);
            vh.AddVert(new Vector3(r.xMin, r.yMax), color, Vector2.zero);
            vh.AddVert(new Vector3(r.xMin, r.yMin), color, Vector2.zero); vh.AddTriangle(0, 1, 2);
        }
    }
}
