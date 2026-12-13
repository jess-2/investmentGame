using UnityEngine;
using UnityEngine.UI;

namespace BlackWhale.UI.View
{
    /// <summary>
    /// 저격! 연출(도트 테마): 맞은 플레이어 칸 위로 빨간 도트 조준선이 크게 나타났다가 칸에 '탁' 하고 조여지고,
    /// 칸이 빨갛게 세 번 번쩍인 뒤 사라진다. 애니메이션은 계단식(도트 느낌)으로 움직인다.
    /// </summary>
    public sealed class SnipeHitFx : MonoBehaviour
    {
        private static readonly Color32 Red = new Color32(0xFF, 0x3B, 0x3B, 0xFF);
        private static readonly Color32 Dark = new Color32(0x2A, 0x06, 0x08, 0xFF);
        private const float AimSeconds = 0.35f, FlashSeconds = 0.6f, FadeSeconds = 0.35f;
        private RectTransform _aim;
        private Image _flash;
        private CanvasGroup _group;
        private float _t;

        public static void Play(RectTransform slot)
        {
            if (slot == null) return;
            var old = slot.Find("SnipeHitFx");
            if (old != null) Destroy(old.gameObject);
            var root = UiKit.Rect(slot, "SnipeHitFx");
            UiKit.Stretch(root);
            root.SetAsLastSibling();
            root.gameObject.AddComponent<SnipeHitFx>().Build(root);
        }

        private void Build(RectTransform root)
        {
            _group = root.gameObject.AddComponent<CanvasGroup>();
            _group.blocksRaycasts = false; _group.interactable = false;
            _flash = UiKit.Panel(root, "Flash", new Color32(0xFF, 0x30, 0x30, 0x00));
            _flash.raycastTarget = false;
            UiKit.Stretch(_flash.rectTransform);
            _aim = UiKit.Rect(root, "Crosshair");
            UiKit.Place(_aim, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(64, 64));
            // 십자선 4개(가운데는 비움) + 모서리 꺾쇠 4개 + 가운데 점. 각 막대는 어두운 테두리를 먼저 깔아 도트 외곽선을 만든다.
            Bar(0, 20, 4, 18); Bar(0, -20, 4, 18); Bar(20, 0, 18, 4); Bar(-20, 0, 18, 4);
            foreach (var c in new[] { new Vector2(-1, 1), new Vector2(1, 1), new Vector2(-1, -1), new Vector2(1, -1) })
            {
                Bar(c.x * 26, c.y * 30, 12, 4); Bar(c.x * 30, c.y * 26, 4, 12);
            }
            Bar(0, 0, 6, 6);
            _aim.localScale = Vector3.one * 3f;
        }

        private void Bar(float x, float y, float w, float h)
        {
            var back = UiKit.Panel(_aim, "Edge", Dark); back.raycastTarget = false;
            UiKit.Place(back.rectTransform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(x, y), new Vector2(w + 4, h + 4));
            var bar = UiKit.Panel(_aim, "Bar", Red); bar.raycastTarget = false;
            UiKit.Place(bar.rectTransform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(x, y), new Vector2(w, h));
        }

        private void Update()
        {
            _t += Time.unscaledDeltaTime;
            if (_t < AimSeconds)
            {
                // 계단식으로 3배 → 1배까지 조여든다(6단계)
                float p = Mathf.Floor(_t / AimSeconds * 6f) / 6f;
                _aim.localScale = Vector3.one * Mathf.Lerp(3f, 1f, p * p);
                return;
            }
            _aim.localScale = Vector3.one;
            float f = _t - AimSeconds;
            if (f < FlashSeconds)
            {
                // 빨간 번쩍임 3번(켜짐/꺼짐 계단)
                bool on = Mathf.FloorToInt(f / (FlashSeconds / 6f)) % 2 == 0;
                var c = _flash.color; c.a = on ? 0.55f : 0f; _flash.color = c;
                return;
            }
            float g = f - FlashSeconds;
            var fc = _flash.color; fc.a = 0f; _flash.color = fc;
            _group.alpha = 1f - Mathf.Floor(Mathf.Clamp01(g / FadeSeconds) * 4f) / 4f;
            if (g >= FadeSeconds) Destroy(gameObject);
        }
    }
}
