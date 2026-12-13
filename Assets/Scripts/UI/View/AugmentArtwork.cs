using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BlackWhale.UI.View
{
    /// <summary>
    /// 증강 ID에 대응하는 PNG를 Resources에서 읽어 UI에 표시하는 공통 도우미입니다.
    /// 이미지가 없더라도 기존 텍스트 UI가 계속 동작하도록 null을 허용합니다.
    /// </summary>
    public static class AugmentArtwork
    {
        private const string ResourcePrefix = "Augments/";
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();
        private static readonly Dictionary<string, string> ImagePathOverrides = new Dictionary<string, string>();

        public static void SetImageOverride(string augmentId, string resourcePath)
        {
            if (string.IsNullOrEmpty(augmentId)) return;
            ImagePathOverrides[augmentId] = resourcePath;
            Cache.Remove(augmentId);
        }

        public static void ClearImageOverride(string augmentId)
        {
            if (string.IsNullOrEmpty(augmentId)) return;
            ImagePathOverrides.Remove(augmentId);
            Cache.Remove(augmentId);
        }

        public static string ResourcePathOf(string augmentId)
        {
            if (string.IsNullOrEmpty(augmentId)) return "";
            return ImagePathOverrides.TryGetValue(augmentId, out var path) ? path : ResourcePrefix + augmentId;
        }

        public static Sprite SpriteOf(string augmentId)
        {
            if (string.IsNullOrEmpty(augmentId)) return null;
            if (Cache.TryGetValue(augmentId, out var cached)) return cached;

            var path = ResourcePathOf(augmentId);
            var sprite = LoadSprite(path);
            if (sprite == null && augmentId == "MAJOR_SHAREHOLDER" && !ImagePathOverrides.ContainsKey(augmentId))
                sprite = LoadSprite(ResourcePrefix + "CONCENTRATION");
            Cache[augmentId] = sprite;
            return sprite;
        }

        private static Sprite LoadSprite(string path)
        {
            var sprite = Resources.Load<Sprite>(path);
            if (sprite == null)
            {
                var texture = Resources.Load<Texture2D>(path);
                if (texture != null)
                {
                    sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                        new Vector2(0.5f, 0.5f), 100f);
                    sprite.name = "Augment_" + path;
                }
            }
            return sprite;
        }

        public static RectTransform Create(Transform parent, string augmentId, float size)
        {
            var frame = UiKit.Panel(parent, "AugmentArtwork_" + augmentId, Palette.CardBorder, rounded: true);
            frame.rectTransform.sizeDelta = new Vector2(size, size);

            var image = UiKit.Panel(frame.transform, "Image", Color.white);
            image.sprite = SpriteOf(augmentId);
            image.preserveAspect = true;
            UiKit.Stretch(image.rectTransform, 2, 2, 2, 2);
            if (augmentId == "DOWNTURN_EXPLORER" && image.sprite == null)
            {
                image.color = Palette.Card;
                var symbol = UiKit.Label(image.transform, "▼", Mathf.RoundToInt(size * .45f), Palette.Bad,
                    TextAnchor.MiddleCenter, FontStyle.Bold);
                UiKit.Stretch(symbol.rectTransform, 4, 4, 4, 4);
            }
            return frame.rectTransform;
        }
    }
}
