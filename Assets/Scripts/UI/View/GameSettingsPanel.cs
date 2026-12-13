using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BlackWhale.UI.View
{
    public sealed class GameSettingsPanel : MonoBehaviour
    {
        private static readonly Vector2Int[] Sizes =
        {
            new Vector2Int(1280, 720), new Vector2Int(1600, 900), new Vector2Int(1920, 1080)
        };
        private Action onClose;
        private Button windowedButton, fullscreenButton;
        private readonly Button[] sizeButtons = new Button[Sizes.Length];
        private Text volumeValue, screenValue;
        private Slider volumeSlider;
        private Slider effectsSlider;
        private bool closed;

        public static GameSettingsPanel Create(RectTransform parent, Action onClose, bool gameContinues = false)
        {
            var root = UiKit.Panel(parent, "GameSettingsScreen", Palette.Background, raycast: true).rectTransform;
            UiKit.Stretch(root);
            var panel = root.gameObject.AddComponent<GameSettingsPanel>();
            panel.onClose = onClose;
            panel.Build(root);
            if (gameContinues)
            {
                var card = root.Find("SettingsFrame/SettingsCard") as RectTransform;
                Caption(card, "설정 중에도 게임은 계속 진행됩니다.", 12, -552, 24, Palette.SubText);
            }
            return panel;
        }

        public static Button CreateSettingsButton(Transform parent, Action onClick)
        {
            var button = UiKit.Button(parent, "", 14, Palette.AccentSoft, Palette.Accent, onClick);
            button.name = "OpenSettings";
            // Draw the pixel gear directly so it does not depend on font glyph support.
            string[] pixels =
            {
                "....###....", "..#.###.#..", ".#########.", "..#######..",
                "####...####", "####...####", "####...####", "..#######..",
                ".#########.", "..#.###.#..", "....###...."
            };
            var icon = UiKit.Rect(button.transform, "GearIcon");
            UiKit.Place(icon, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(24, 24));
            for (int y = 0; y < pixels.Length; y++)
            for (int x = 0; x < pixels[y].Length; x++)
            {
                if (pixels[y][x] != '#') continue;
                var pixel = UiKit.Panel(icon, "Pixel", Palette.Accent);
                UiKit.Anchor(pixel.rectTransform, x / 11f, (10 - y) / 11f, (x + 1) / 11f, (11 - y) / 11f);
            }
            return button;
        }

        private void Build(RectTransform root)
        {
            var frame = UiKit.Panel(root, "SettingsFrame", Palette.CardBorder, rounded: true);
            UiKit.Place(frame.rectTransform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(680, 660));
            var card = UiKit.Panel(frame.transform, "SettingsCard", Palette.Screen, rounded: true).rectTransform;
            UiKit.Stretch(card, 2, 2, 2, 2);
            Caption(card, "설정", 28, -54, 48, Palette.Accent);
            var close = UiKit.Button(card, "X", 18, Palette.AccentSoft, Palette.Accent, Close);
            close.name = "CloseSettings";
            UiKit.Place((RectTransform)close.transform, Vector2.one, Vector2.one, new Vector2(-18, -18), new Vector2(40, 40));

            Caption(card, "배경음악", 19, -112, 32, Palette.Text);
            volumeValue = Caption(card, "", 16, -146, 28, Palette.Accent);
            BuildVolumeSlider(card);
            Caption(card, "효과음", 19, -230, 32, Palette.Text);
            var effectsValue = Caption(card, "", 16, -264, 28, Palette.Accent);
            effectsSlider = BuildAudioSlider(card, "EffectsVolumeSlider", -302, UiSound.Volume, value =>
            {
                UiSound.SetVolume(value);
                effectsValue.text = Mathf.RoundToInt(value * 100) + "%";
            });
            effectsValue.text = Mathf.RoundToInt(effectsSlider.value * 100) + "%";
            Caption(card, "화면 크기", 19, -354, 32, Palette.Text);
#if UNITY_EDITOR
            const string windowedLabel = "기본 보기", fullscreenLabel = "게임 뷰 최대화";
#else
            const string windowedLabel = "창 모드", fullscreenLabel = "전체화면";
#endif
            windowedButton = UiKit.Button(card, windowedLabel, 16, Palette.AccentSoft, Palette.Accent, () => SetFullscreen(false));
            fullscreenButton = UiKit.Button(card, fullscreenLabel, 16, Palette.AccentSoft, Palette.Accent, () => SetFullscreen(true));
            windowedButton.name = "WindowedMode";
            fullscreenButton.name = "FullscreenMode";
            Place(windowedButton, -132, -398, 252, 44);
            Place(fullscreenButton, 132, -398, 252, 44);
            for (int i = 0; i < Sizes.Length; i++)
            {
                int index = i;
                var size = Sizes[i];
                sizeButtons[i] = UiKit.Button(card, size.x + " × " + size.y, 14, Palette.AccentSoft, Palette.Accent, () => SetSize(index));
                sizeButtons[i].name = "Resolution" + size.x + "x" + size.y;
                Place(sizeButtons[i], (i - 1) * 176, -452, 164, 40);
            }
            screenValue = Caption(card, "", 13, -496, 26, Palette.SubText);
#if UNITY_EDITOR
            Caption(card, "최대화는 편집기의 Game 뷰에 적용됩니다.", 13, -522, 28, Palette.SubText);
#else
            Caption(card, "변경한 화면 설정은 자동으로 저장됩니다.", 13, -522, 28, Palette.SubText);
#endif
            var back = UiKit.Button(card, "돌아가기", 18, Palette.Accent, Palette.OnAccent, Close);
            back.name = "BackFromSettings";
            Place(back, 0, -602, 260, 48);
            RefreshDisplay();
        }

        private void BuildVolumeSlider(RectTransform card)
        {
            volumeSlider = BuildAudioSlider(card, "BgmVolumeSlider", -184, UiBgm.Volume, value =>
            {
                UiBgm.SetVolume(value);
                RefreshVolume();
            });
            RefreshVolume();
        }

        private static Slider BuildAudioSlider(RectTransform card, string name, float y, float initial, UnityEngine.Events.UnityAction<float> changed)
        {
            var root = UiKit.Rect(card, name);
            UiKit.Place(root, new Vector2(.5f, 1), new Vector2(.5f, .5f), new Vector2(0, y), new Vector2(520, 40));
            var hitArea = root.gameObject.AddComponent<Image>();
            hitArea.color = Color.clear;
            var track = UiKit.Panel(root, "Track", Palette.CardBorder);
            UiKit.Anchor(track.rectTransform, 0, .38f, 1, .62f);
            var fillArea = UiKit.Rect(root, "FillArea");
            UiKit.Stretch(fillArea, 10, 15, 10, 15);
            var fill = UiKit.Panel(fillArea, "Fill", Palette.Accent);
            UiKit.Stretch(fill.rectTransform);
            var handleArea = UiKit.Rect(root, "HandleArea");
            UiKit.Stretch(handleArea, 10, 0, 10, 0);
            var handle = UiKit.Panel(handleArea, "Handle", Palette.Text, rounded: true, raycast: true);
            handle.rectTransform.sizeDelta = new Vector2(20, 32);
            var slider = root.gameObject.AddComponent<Slider>();
            slider.direction = Slider.Direction.LeftToRight;
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.minValue = 0;
            slider.maxValue = 1;
            slider.SetValueWithoutNotify(initial);
            slider.onValueChanged.AddListener(changed);
            return slider;
        }

        private void RefreshVolume() => volumeValue.text = Mathf.RoundToInt(volumeSlider.value * 100) + "%";

        private static void Place(Button button, float x, float y, float width, float height)
        {
            UiKit.Place((RectTransform)button.transform, new Vector2(.5f, 1), new Vector2(.5f, .5f), new Vector2(x, y), new Vector2(width, height));
        }

        private static Text Caption(RectTransform parent, string text, int size, float y, float height, Color color)
        {
            var label = UiKit.Label(parent, text, size, color);
            UiKit.Place(label.rectTransform, new Vector2(.5f, 1), new Vector2(.5f, .5f), new Vector2(0, y), new Vector2(540, height));
            return label;
        }

        private static bool IsFullscreen
        {
            get
            {
#if UNITY_EDITOR
                var gameView = FindGameView();
                return gameView != null && gameView.maximized;
#else
                return Screen.fullScreen;
#endif
            }
        }

#if UNITY_EDITOR
        private static UnityEditor.EditorWindow FindGameView()
        {
            foreach (var window in Resources.FindObjectsOfTypeAll<UnityEditor.EditorWindow>())
                if (window.GetType().FullName == "UnityEditor.GameView") return window;
            return null;
        }
#endif

        private void SetFullscreen(bool fullscreen)
        {
#if UNITY_EDITOR
            // Change the editor layout after the UI click has finished dispatching.
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this == null) return;
                var gameView = FindGameView();
                if (gameView != null) { gameView.maximized = fullscreen; gameView.Focus(); }
            };
#else
            Screen.fullScreenMode = fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
#endif
        }

        private void SetSize(int index)
        {
            var size = Sizes[index];
            Screen.SetResolution(size.x, size.y, Screen.fullScreenMode);
        }

        private void RefreshDisplay()
        {
            bool fullscreen = IsFullscreen;
            Highlight(windowedButton, !fullscreen);
            Highlight(fullscreenButton, fullscreen);
            for (int i = 0; i < Sizes.Length; i++)
                Highlight(sizeButtons[i], Screen.width == Sizes[i].x && Screen.height == Sizes[i].y);
            screenValue.text = "현재 화면  " + Screen.width + " × " + Screen.height;
        }

        private static void Highlight(Button button, bool selected)
        {
            UiKit.SetButton(button, UiKit.LabelOf(button).text, true,
                selected ? Palette.Accent : Palette.AccentSoft, selected ? Palette.OnAccent : Palette.Accent);
        }

        private void Update()
        {
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true) { Close(); return; }
            RefreshDisplay();
        }

        public void Close()
        {
            if (closed) return;
            closed = true;
            PlayerPrefs.Save();
            gameObject.SetActive(false);
            onClose?.Invoke();
            if (Application.isPlaying) Destroy(gameObject);
            else DestroyImmediate(gameObject);
        }
    }
}
