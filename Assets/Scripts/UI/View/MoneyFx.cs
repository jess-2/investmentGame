// 실시간 매매 중 돈이 늘거나 줄 때의 화면 효과(D, 보이는 효과만).
// - Gain: 도트 초록 화살표 몇 개가 화면 아래쪽에서 위로 칸칸이 올라가며 사라진다.
// - Loss: 화면 가장자리가 도트 계단 모양으로 붉게 번쩍이고, 화면이 짧게 흔들린다.
using UnityEngine;
using UnityEngine.UI;

namespace BlackWhale.UI.View
{
    public static class MoneyFx
    {
        private static Sprite _arrow;
        private static Texture2D _vignette;

        private static Sprite Arrow
        {
            get
            {
                if (_arrow != null) return _arrow;
                string[] art =
                {
                    "....#....",
                    "...###...",
                    "..#####..",
                    ".#######.",
                    "#########",
                    "...###...",
                    "...###...",
                    "...###...",
                    "...###...",
                    "...###...",
                };
                int w = art[0].Length, h = art.Length;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                    px[y * w + x] = art[h - 1 - y][x] == '#' ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
                tex.SetPixels32(px); tex.Apply();
                _arrow = Sprite.Create(tex, new UnityEngine.Rect(0, 0, w, h), new Vector2(.5f, .5f), 100f);
                _arrow.hideFlags = HideFlags.DontSave;
                return _arrow;
            }
        }

        // 가장자리일수록 진한 빨강(4단계 계단, 도트 느낌)
        private static Texture2D Vignette
        {
            get
            {
                if (_vignette != null) return _vignette;
                const int w = 192, h = 108; // 한 칸이 작아져 빨간 테두리가 얇아짐
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    int d = Mathf.Min(Mathf.Min(x, w - 1 - x), Mathf.Min(y, h - 1 - y)); // 가장자리까지 칸 수
                    byte a = d == 0 ? (byte)105 : d == 1 ? (byte)72 : d == 2 ? (byte)42 : d == 3 ? (byte)20 : (byte)0; // 연하게
                    if (d == 3 && ((x + y) & 1) == 1) a = 0; // 마지막 단계는 체크무늬로 흐리게
                    px[y * w + x] = new Color32(0xFF, 0x2A, 0x3A, a);
                }
                tex.SetPixels32(px); tex.Apply();
                _vignette = tex;
                return tex;
            }
        }

        /// <summary>돈을 얻었을 때: 초록 도트 화살표가 위로.</summary>
        public static void Gain(RectTransform fx)
        {
            if (fx == null) return;
            var root = UiKit.Rect(fx, "MoneyGainFx");
            UiKit.Stretch(root);
            root.gameObject.AddComponent<GainArrows>().Build(root, Arrow);
            if (Application.isPlaying) Object.Destroy(root.gameObject, GainArrows.Seconds + 0.2f);
        }

        /// <summary>돈을 잃었을 때: 가장자리 빨간 번쩍임 + 화면 흔들림.</summary>
        public static void Loss(RectTransform fx, RectTransform shakeTarget)
        {
            if (fx == null) return;
            var old = fx.Find("MoneyLossFx");
            if (old != null) Object.Destroy(old.gameObject);
            var root = UiKit.Rect(fx, "MoneyLossFx");
            UiKit.Stretch(root);
            var raw = root.gameObject.AddComponent<RawImage>();
            raw.texture = Vignette; raw.raycastTarget = false;
            root.gameObject.AddComponent<LossFlash>().Init(raw, shakeTarget);
            if (Application.isPlaying) Object.Destroy(root.gameObject, LossFlash.Seconds + 0.1f);
        }

        private sealed class GainArrows : MonoBehaviour
        {
            public const float Seconds = 1.1f;
            private const float MaxAlpha = 0.4f; // 더 투명하게
            private RectTransform[] _arrows;
            private Image[] _images;
            private float[] _delay;
            private Vector2[] _start;
            private float _t;

            public void Build(RectTransform root, Sprite sprite)
            {
                const int count = 5;
                _arrows = new RectTransform[count]; _images = new Image[count]; _delay = new float[count]; _start = new Vector2[count];
                var rng = new System.Random();
                for (int i = 0; i < count; i++)
                {
                    var img = UiKit.Panel(root, "Arrow" + i, new Color(0.36f, 0.82f, 0.48f, MaxAlpha)); // 반투명 초록
                    img.sprite = sprite; img.raycastTarget = false;
                    var rt = img.rectTransform;
                    // 나올 때마다 화면 전체에 무작위로: 가로는 화면을 5칸으로 나눠 칸마다 1개(골고루), 칸 안 위치·높이는 무작위
                    float cell = 1f / count;
                    float x = cell * i + cell * (0.15f + 0.7f * (float)rng.NextDouble());
                    float y = 0.1f + 0.55f * (float)rng.NextDouble();
                    rt.anchorMin = rt.anchorMax = new Vector2(x, y);
                    float size = 10f;                                         // 도트 한 칸 크기(px)
                    rt.sizeDelta = new Vector2(9 * size, 10 * size);
                    _start[i] = Vector2.zero;
                    _delay[i] = i * 0.08f + (float)rng.NextDouble() * 0.06f;
                    _arrows[i] = rt; _images[i] = img;
                }
                Step();
            }

            private void Update() { _t += Time.unscaledDeltaTime; Step(); }

            private void Step()
            {
                for (int i = 0; i < _arrows.Length; i++)
                {
                    float p = Mathf.Clamp01((_t - _delay[i]) / (Seconds - 0.3f));
                    float rise = Mathf.Round(p * 220f / 6f) * 6f;              // 6px 칸씩 올라감
                    _arrows[i].anchoredPosition = _start[i] + new Vector2(0, rise);
                    var c = _images[i].color;
                    c.a = MaxAlpha * (p <= 0f ? 0f : p < 0.7f ? 1f : Mathf.Floor((1f - (p - 0.7f) / 0.3f) * 4f) / 4f); // 끝에 계단식으로 흐려짐
                    _images[i].color = c;
                }
            }
        }

        private sealed class LossFlash : MonoBehaviour
        {
            public const float Seconds = 0.6f;
            private const float ShakeSeconds = 0.25f, ShakePx = 4f, ShakeStep = 0.06f; // 버튼 오클릭 방지를 위해 미세 타격 진동만 적용
            private RawImage _raw;
            private RectTransform _shake;
            private Vector2 _home;
            private float _t, _nextShake;
            private readonly System.Random _rng = new System.Random();

            public void Init(RawImage raw, RectTransform shake)
            {
                _raw = raw; _shake = shake;
                if (_shake != null)
                {
                    if (!_shake.TryGetComponent<ShakeHome>(out var holder)) holder = _shake.gameObject.AddComponent<ShakeHome>();
                    if (!holder.Shaking) { holder.Home = _shake.anchoredPosition; }
                    holder.Shaking = true;
                    _home = holder.Home;
                }
                Step();
            }

            private void Update() { _t += Time.unscaledDeltaTime; Step(); }

            private void Step()
            {
                float p = Mathf.Clamp01(_t / Seconds);
                float a = p < 0.15f ? p / 0.15f : 1f - (p - 0.15f) / 0.85f;
                _raw.color = new Color(1, 1, 1, Mathf.Floor(a * 5f) / 5f);    // 계단식 번쩍임
                if (_shake == null) return;
                if (_t < ShakeSeconds)
                {
                    if (_t >= _nextShake)
                    {
                        _nextShake = _t + ShakeStep;
                        float k = ShakePx * (1f - _t / ShakeSeconds);
                        _shake.anchoredPosition = _home + new Vector2(Mathf.Round((float)(_rng.NextDouble() * 2 - 1) * k / 2f) * 2f,
                                                                      Mathf.Round((float)(_rng.NextDouble() * 2 - 1) * k / 2f) * 2f);
                    }
                }
                else Restore();
            }

            private void OnDestroy() => Restore();

            private void Restore()
            {
                if (_shake == null) return;
                _shake.anchoredPosition = _home;
                if (_shake.TryGetComponent<ShakeHome>(out var holder)) holder.Shaking = false;
            }
        }

        /// <summary>흔들기 전 원래 위치(여러 번 겹쳐 흔들려도 원래 자리로 돌아오게).</summary>
        private sealed class ShakeHome : MonoBehaviour { public Vector2 Home; public bool Shaking; }
    }

    /// <summary>
    /// 기업 카드 테두리에 연속 수익(초록) / 연속 손실(빨강) 하이라이팅과
    /// ±20% / ±40% 구간 특수 효과(황금 테두리 · 1초 코인 낙하 · 눈물 이모티콘 · 벼락)를 표시한다.
    /// 화면/카드 흔들림과 차트 가림을 최소화하며 모든 오버레이는 raycastTarget=false로 유지한다.
    /// </summary>
    public sealed class CardStreakFx : MonoBehaviour
    {
        public const int ProfitGoldBps = 2000;       // +20% 이상: 황금빛 테두리
        public const int ProfitCoinBps = 4000;       // +40% 이상: 1초 코인 낙하
        public const int LossTearBps = -2000;        // -20% 이하: 눈물 이모티콘
        public const int LossLightningBps = -4000;   // -40% 이하: 벼락 효과
        public const float CoinRainDuration = 1.0f;
        public const float LightningDuration = 1.0f;

        private static readonly Color ProfitColor = new Color32(0x34, 0xE8, 0x8A, 0xFF);
        private static readonly Color ProfitBright = new Color32(0xA7, 0xFF, 0xCE, 0xFF);
        private static readonly Color GoldColor = new Color32(0xFF, 0xC9, 0x3C, 0xFF);
        private static readonly Color GoldBright = new Color32(0xFF, 0xF5, 0xB8, 0xFF);
        private static readonly Color LossColor = new Color32(0xFF, 0x45, 0x57, 0xFF);
        private static readonly Color LossBright = new Color32(0xFF, 0xAD, 0xB5, 0xFF);
        private static readonly Color ElectricColor = new Color32(0xFF, 0xF7, 0x99, 0xFF);

        private static Sprite _coinSprite, _tearFaceSprite, _lightningSprite;

        private RectTransform _root;
        private Image _outerGlow;
        private Image _innerBorder;
        private Image _topRim;
        private Image _bottomRim;
        private Image _glintTop;
        private Image _glintBottom;
        private Text _stepTick;

        // -20% 눈물 이모티콘(차트 우측 상단 모서리, 소형 반투명)
        private RectTransform _tearRoot;
        private Image _tearFace;
        private Image _tearDropLeft;
        private Image _tearDropRight;
        private float _tearPhase;

        // +40% 1초 코인 낙하 & -40% 벼락 효과
        private RectTransform _burstLayer;
        private float _coinTimer;
        private float _lightningTimer;
        private bool _coinTriggered;
        private bool _lightningTriggered;

        private int _streak;
        private int _liveReturnBps;
        private bool _holdingActive;
        private float _phase;
        private float _glintPos;
        private float _popRemaining;
        private float _tickRemaining;
        private bool _tickPositive;

        private const float PopDuration = 0.24f;
        private const float TickDuration = 0.6f;

        public int Streak => _streak;
        public int LiveReturnBps => _liveReturnBps;
        public bool IsActive => _streak != 0 || IsGoldActive || IsTearActive || _coinTimer > 0f || _lightningTimer > 0f;
        public bool IsGoldActive => _holdingActive && _liveReturnBps >= ProfitGoldBps;
        public bool IsTearActive => _holdingActive && _liveReturnBps <= LossTearBps;
        public bool IsCoinRainPlaying => _coinTimer > 0f;
        public bool IsLightningPlaying => _lightningTimer > 0f;
        public Color BorderColor => _innerBorder != null ? _innerBorder.color : Color.clear;
        public float BorderAlpha => _innerBorder != null ? _innerBorder.color.a : 0f;
        public float GlowAlpha => _outerGlow != null ? _outerGlow.color.a : 0f;
        public bool GlintActive => _glintTop != null && _glintTop.gameObject.activeSelf;

        private static Sprite BuildPixelSprite(string[] art, System.Func<char, Color32> palette)
        {
            int h = art.Length, w = art[0].Length;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = palette(art[h - 1 - y][x]);
            tex.SetPixels32(px);
            tex.Apply();
            var sp = Sprite.Create(tex, new UnityEngine.Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            sp.hideFlags = HideFlags.DontSave;
            return sp;
        }

        private static Sprite CoinSprite => _coinSprite != null ? _coinSprite : (_coinSprite = BuildPixelSprite(new[]
        {
            "..OOOOO..",
            ".OGGGGGO.",
            "OGHHGGGGO",
            "OGHGGGGBO",
            "OGHGGGGGO",
            "OGGGGGGBO",
            "OGGGGGGGO",
            ".OGGGGGO.",
            "..OOOOO..",
        }, c => c == 'O' ? new Color32(0xA6, 0x6A, 0x00, 0xFF)
              : c == 'G' ? new Color32(0xFF, 0xCA, 0x28, 0xFF)
              : c == 'H' ? new Color32(0xFF, 0xF8, 0xC4, 0xFF)
              : c == 'B' ? new Color32(0xE0, 0x94, 0x00, 0xFF)
              : new Color32(0, 0, 0, 0)));

        private static Sprite TearFaceSprite => _tearFaceSprite != null ? _tearFaceSprite : (_tearFaceSprite = BuildPixelSprite(new[]
        {
            "...OOOOOOO...",
            "..OFFFFFFFO..",
            ".OFFBFFFBBFO.",
            ".OFFFFFFFFFO.",
            "OFFEFFFFFEFFO",
            "OFFTFFFFFTFFO",
            "OFFTFFFFFTFFO",
            "OFFTFFMFFTFFO",
            "OFFTFMFMFTFFO",
            ".OFFFFFFFFFO.",
            ".OFFTFFFTFFO.",
            "..OFFFFFFFO..",
            "...OOOOOOO...",
        }, c => c == 'O' ? new Color32(0x2B, 0x3A, 0x52, 0xFF)
              : c == 'F' ? new Color32(0xD8, 0xEC, 0xFF, 0xFF)
              : c == 'B' ? new Color32(0x47, 0x5F, 0x82, 0xFF)
              : c == 'E' ? new Color32(0x1E, 0x29, 0x3B, 0xFF)
              : c == 'M' ? new Color32(0x3B, 0x4D, 0x6B, 0xFF)
              : c == 'T' ? new Color32(0x38, 0xBD, 0xF8, 0xFF)
              : new Color32(0, 0, 0, 0)));

        private static Sprite LightningSprite => _lightningSprite != null ? _lightningSprite : (_lightningSprite = BuildPixelSprite(new[]
        {
            "......CCC.......",
            ".....CYYYC......",
            "....CYYYYC......",
            "...CYYYYC.......",
            "..CYYYYC........",
            ".CYYYYYCCCCCC...",
            "CYYYYYYYYYYYYC..",
            "CYYYYYYYYYYYC...",
            ".CCCCCCCYYYYC...",
            ".......CYYYYC...",
            "......CYYYYC....",
            ".....CYYYYC.....",
            "....CYYYYC......",
            "...CYYYYC.......",
            "..CYYYC.........",
            "..CYYC..........",
            "...CC...........",
        }, c => c == 'Y' ? new Color32(0xFF, 0xF8, 0xA8, 0xFF)
              : c == 'C' ? new Color32(0x7D, 0xD3, 0xFC, 0xFF)
              : new Color32(0, 0, 0, 0)));

        public static CardStreakFx Attach(RectTransform cardPanel, string companyId)
        {
            var root = UiKit.Rect(cardPanel, "StreakHighlight_" + companyId);
            UiKit.Stretch(root);
            var fx = root.gameObject.AddComponent<CardStreakFx>();
            fx.Build(root);
            return fx;
        }

        private void Build(RectTransform root)
        {
            _root = root;

            _outerGlow = UiKit.Panel(root, "StreakOuterGlow", Color.clear);
            _outerGlow.sprite = UiKit.PixelFrame;
            _outerGlow.type = Image.Type.Sliced;
            _outerGlow.pixelsPerUnitMultiplier = UiKit.PixelScale;
            _outerGlow.raycastTarget = false;
            UiKit.Stretch(_outerGlow.rectTransform, -3, -3, -3, -3);

            _innerBorder = UiKit.Panel(root, "StreakInnerBorder", Color.clear);
            _innerBorder.sprite = UiKit.PixelFrame;
            _innerBorder.type = Image.Type.Sliced;
            _innerBorder.pixelsPerUnitMultiplier = UiKit.PixelScale;
            _innerBorder.raycastTarget = false;
            UiKit.Stretch(_innerBorder.rectTransform);

            _topRim = UiKit.Panel(root, "StreakTopRim", Color.clear);
            _topRim.raycastTarget = false;
            _topRim.rectTransform.anchorMin = new Vector2(0f, 1f);
            _topRim.rectTransform.anchorMax = new Vector2(1f, 1f);
            _topRim.rectTransform.offsetMin = new Vector2(3f, -3f);
            _topRim.rectTransform.offsetMax = new Vector2(-3f, 0f);

            _bottomRim = UiKit.Panel(root, "StreakBottomRim", Color.clear);
            _bottomRim.raycastTarget = false;
            _bottomRim.rectTransform.anchorMin = new Vector2(0f, 0f);
            _bottomRim.rectTransform.anchorMax = new Vector2(1f, 0f);
            _bottomRim.rectTransform.offsetMin = new Vector2(3f, 0f);
            _bottomRim.rectTransform.offsetMax = new Vector2(-3f, 3f);

            _glintTop = UiKit.Panel(root, "StreakGlintTop", Color.clear);
            _glintTop.raycastTarget = false;
            _glintTop.rectTransform.anchorMin = new Vector2(0f, 1f);
            _glintTop.rectTransform.anchorMax = new Vector2(0f, 1f);
            _glintTop.rectTransform.pivot = new Vector2(0.5f, 1f);
            _glintTop.rectTransform.sizeDelta = new Vector2(38f, 3f);

            _glintBottom = UiKit.Panel(root, "StreakGlintBottom", Color.clear);
            _glintBottom.raycastTarget = false;
            _glintBottom.rectTransform.anchorMin = new Vector2(0f, 0f);
            _glintBottom.rectTransform.anchorMax = new Vector2(0f, 0f);
            _glintBottom.rectTransform.pivot = new Vector2(0.5f, 0f);
            _glintBottom.rectTransform.sizeDelta = new Vector2(38f, 3f);

            _stepTick = UiKit.Label(root, "", 11, Color.clear, TextAnchor.MiddleCenter, FontStyle.Bold);
            _stepTick.name = "StreakStepTick";
            _stepTick.raycastTarget = false;
            UiKit.Place(_stepTick.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-4f, -2f), new Vector2(20f, 16f));
            _stepTick.gameObject.SetActive(false);

            // -20% 이하 눈물 이모티콘: 차트 우측 상단 여백에 소형·반투명으로 배치(차트/버튼 방해 최소화)
            _tearRoot = UiKit.Rect(root, "LossTearEmote");
            UiKit.Place(_tearRoot, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-10f, -55f), new Vector2(24f, 24f));
            _tearFace = UiKit.Panel(_tearRoot, "TearFace", new Color(1f, 1f, 1f, 0.88f));
            _tearFace.sprite = TearFaceSprite;
            _tearFace.preserveAspect = true;
            _tearFace.raycastTarget = false;
            UiKit.Stretch(_tearFace.rectTransform);
            _tearDropLeft = UiKit.Panel(_tearRoot, "TearDropL", new Color32(0x38, 0xBD, 0xF8, 0xE8));
            _tearDropLeft.raycastTarget = false;
            UiKit.Place(_tearDropLeft.rectTransform, new Vector2(0.3f, 0.35f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(3f, 5f));
            _tearDropRight = UiKit.Panel(_tearRoot, "TearDropR", new Color32(0x38, 0xBD, 0xF8, 0xE8));
            _tearDropRight.raycastTarget = false;
            UiKit.Place(_tearDropRight.rectTransform, new Vector2(0.7f, 0.35f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(3f, 5f));
            _tearRoot.gameObject.SetActive(false);

            // 코인 낙하 / 벼락 일시 효과 레이어
            _burstLayer = UiKit.Rect(root, "MilestoneBurstLayer");
            UiKit.Stretch(_burstLayer);

            root.gameObject.SetActive(false);
        }

        /// <summary>연속 수익(+) 또는 연속 손실(-) 단계만 갱신한다(단위 테스트 호환용).</summary>
        public void SetStreak(int streak, bool triggerStepAction)
            => SetState(streak, 0, streak != 0, triggerStepAction);

        /// <summary>연속 수익·손실 단계와 현재 수익률(bps)을 함께 반영해 테두리 및 ±20%·±40% 특수 효과를 제어한다.</summary>
        public void SetState(int streak, int liveReturnBps, bool holdingActive, bool triggerStepAction)
        {
            int clamped = holdingActive ? Mathf.Clamp(streak, -StockSystemPage.MaxStreakLevel, StockSystemPage.MaxStreakLevel) : 0;
            int prevAbs = Mathf.Abs(_streak);
            int nextAbs = Mathf.Abs(clamped);
            bool signChanged = _streak != 0 && clamped != 0 && (_streak > 0) != (clamped > 0);

            _streak = clamped;
            _liveReturnBps = holdingActive ? liveReturnBps : 0;
            _holdingActive = holdingActive;

            if (!holdingActive)
            {
                _coinTriggered = false;
                _lightningTriggered = false;
                _coinTimer = 0f;
                _lightningTimer = 0f;
                ClearBursts();
            }
            else
            {
                if (_liveReturnBps < ProfitCoinBps - 500) _coinTriggered = false;
                if (_liveReturnBps > LossLightningBps + 500) _lightningTriggered = false;

                if (_liveReturnBps >= ProfitCoinBps && !_coinTriggered)
                {
                    _coinTriggered = true;
                    StartCoinRain();
                }
                if (_liveReturnBps <= LossLightningBps && !_lightningTriggered)
                {
                    _lightningTriggered = true;
                    StartLightningStrike();
                }
            }

            if (!IsActive)
            {
                _popRemaining = 0f;
                _tickRemaining = 0f;
                if (_tearRoot != null) _tearRoot.gameObject.SetActive(false);
                if (_root != null)
                {
                    _root.localScale = Vector3.one;
                    _root.gameObject.SetActive(false);
                }
                return;
            }

            if (_root != null)
            {
                if (!_root.gameObject.activeSelf) _root.gameObject.SetActive(true);
                _root.SetAsLastSibling();
            }

            if (triggerStepAction && _streak != 0 && (nextAbs > prevAbs || signChanged))
            {
                _popRemaining = PopDuration;
                _tickRemaining = TickDuration;
                _tickPositive = _streak > 0;
                if (_stepTick != null)
                {
                    _stepTick.text = _tickPositive ? "▲" : "▼";
                    _stepTick.gameObject.SetActive(true);
                }
            }

            ApplyVisuals(0f);
        }

        private void ClearBursts()
        {
            if (_burstLayer == null) return;
            for (int i = _burstLayer.childCount - 1; i >= 0; i--)
            {
                var child = _burstLayer.GetChild(i).gameObject;
                if (Application.isPlaying) Destroy(child);
                else DestroyImmediate(child);
            }
        }

        private void StartCoinRain()
        {
            _coinTimer = CoinRainDuration;
            _popRemaining = Mathf.Max(_popRemaining, PopDuration);
            if (_burstLayer == null) return;
            var host = UiKit.Rect(_burstLayer, "CoinRainBurst");
            UiKit.Stretch(host);
            host.gameObject.AddComponent<CardCoinRain>().Build(host, CoinSprite, CoinRainDuration);
            if (Application.isPlaying) Destroy(host.gameObject, CoinRainDuration + 0.12f);
        }

        private void StartLightningStrike()
        {
            _lightningTimer = LightningDuration;
            _popRemaining = Mathf.Max(_popRemaining, PopDuration);
            if (_burstLayer == null) return;
            var host = UiKit.Rect(_burstLayer, "LightningStrikeBurst");
            UiKit.Stretch(host);
            host.gameObject.AddComponent<CardLightningStrike>().Build(host, LightningSprite, LightningDuration);
            if (Application.isPlaying) Destroy(host.gameObject, LightningDuration + 0.12f);
        }

        private void Update()
        {
            if (!IsActive) return;
            float dt = Time.unscaledDeltaTime;
            if (_coinTimer > 0f) _coinTimer = Mathf.Max(0f, _coinTimer - dt);
            if (_lightningTimer > 0f) _lightningTimer = Mathf.Max(0f, _lightningTimer - dt);
            ApplyVisuals(dt);
            if (!IsActive && _root != null) _root.gameObject.SetActive(false);
        }

        private void ApplyVisuals(float dt)
        {
            bool gold = IsGoldActive;
            bool tear = IsTearActive;
            bool lightningNow = _lightningTimer > 0f;

            // +20% 이상 황금 테두리 / -20% 이하 빨간 테두리는 streak=0이어도 유지
            int effectiveLevel = Mathf.Abs(_streak);
            if (gold) effectiveLevel = Mathf.Max(effectiveLevel, _liveReturnBps >= ProfitCoinBps ? 4 : 3);
            else if (tear) effectiveLevel = Mathf.Max(effectiveLevel, _liveReturnBps <= LossLightningBps ? 4 : 2);
            if (effectiveLevel == 0 && (lightningNow || _coinTimer > 0f)) effectiveLevel = 3;

            bool positive = gold || (_streak > 0) || (_streak == 0 && _liveReturnBps > 0);
            Color baseCol = gold ? GoldColor : positive ? ProfitColor : LossColor;
            Color brightCol = gold ? GoldBright : positive ? ProfitBright : LossBright;

            // 벼락 치는 순간 테두리에 짧은 전기 번쩍임
            float electricFlash = 0f;
            if (lightningNow)
            {
                float lp = 1f - (_lightningTimer / LightningDuration);
                electricFlash = (lp < 0.12f || (lp > 0.22f && lp < 0.34f)) ? 0.85f : Mathf.Max(0f, 1f - lp) * 0.25f;
            }

            float borderAlpha = effectiveLevel == 0 ? 0f : effectiveLevel == 1 ? 0.45f : effectiveLevel == 2 ? 0.68f : effectiveLevel == 3 ? 0.88f : 1.0f;
            float glowBase = effectiveLevel == 0 ? 0f : effectiveLevel == 1 ? 0.10f : effectiveLevel == 2 ? 0.24f : effectiveLevel == 3 ? 0.40f : 0.56f;
            float pulseAmp = effectiveLevel == 1 ? 0.06f : effectiveLevel == 2 ? 0.12f : effectiveLevel == 3 ? 0.18f : 0.24f;
            float pulseSpeed = 2.0f + effectiveLevel * 0.75f + (gold ? 0.5f : 0f);

            _phase += dt * pulseSpeed;
            float wave = 0.5f + 0.5f * Mathf.Sin(_phase);

            // 새 연속 일차/임계 돌파 시 테두리만 미세하게 팝(버튼/카드 위치 흔들림 없음)
            float flashBoost = 0f;
            if (_popRemaining > 0f)
            {
                _popRemaining = Mathf.Max(0f, _popRemaining - dt);
                float t = _popRemaining / PopDuration;
                flashBoost = t * 0.35f;
                float scale = 1f + (0.012f + 0.004f * effectiveLevel) * Mathf.Sin(t * Mathf.PI);
                if (_root != null) _root.localScale = new Vector3(scale, scale, 1f);
            }
            else if (_root != null && _root.localScale != Vector3.one)
            {
                _root.localScale = Vector3.one;
            }

            Color mainBorder = Color.Lerp(baseCol, brightCol, Mathf.Clamp01(wave * (gold ? 0.42f : 0.25f) + flashBoost));
            if (electricFlash > 0f) mainBorder = Color.Lerp(mainBorder, ElectricColor, electricFlash);
            mainBorder.a = Mathf.Clamp01(borderAlpha + flashBoost * 0.4f + electricFlash * 0.3f);
            if (_innerBorder != null) _innerBorder.color = mainBorder;

            Color glowCol = electricFlash > 0f ? Color.Lerp(baseCol, ElectricColor, electricFlash * 0.7f) : baseCol;
            glowCol.a = Mathf.Clamp01(glowBase + wave * pulseAmp + flashBoost * 0.3f + electricFlash * 0.25f);
            if (_outerGlow != null) _outerGlow.color = glowCol;

            float rimAlpha = effectiveLevel == 0 ? 0f : effectiveLevel <= 1 ? 0.18f : Mathf.Clamp01(0.26f + effectiveLevel * 0.14f + wave * 0.15f);
            Color rimCol = Color.Lerp(baseCol, brightCol, wave * 0.35f);
            if (electricFlash > 0f) rimCol = Color.Lerp(rimCol, ElectricColor, electricFlash);
            rimCol.a = rimAlpha;
            if (_topRim != null) _topRim.color = rimCol;
            if (_bottomRim != null) _bottomRim.color = rimCol;

            // 2연속 이상 또는 황금 테두리에서 상단·하단 테두리를 따라 흐르는 빛줄기
            bool showGlint = effectiveLevel >= 2;
            if (_glintTop != null) _glintTop.gameObject.SetActive(showGlint);
            if (_glintBottom != null) _glintBottom.gameObject.SetActive(showGlint);
            if (showGlint && _root != null)
            {
                float glintSpeed = 0.45f + effectiveLevel * 0.18f + (gold ? 0.15f : 0f);
                _glintPos = (_glintPos + dt * glintSpeed) % 1f;
                float w = Mathf.Max(40f, _root.rect.width);
                float barW = 28f + effectiveLevel * 8f;
                float xTop = positive ? Mathf.Lerp(barW * 0.5f, w - barW * 0.5f, _glintPos)
                                      : Mathf.Lerp(w - barW * 0.5f, barW * 0.5f, _glintPos);
                float xBottom = positive ? Mathf.Lerp(w - barW * 0.5f, barW * 0.5f, _glintPos)
                                         : Mathf.Lerp(barW * 0.5f, w - barW * 0.5f, _glintPos);
                float edgeFade = Mathf.Sin(_glintPos * Mathf.PI);
                Color gCol = brightCol;
                gCol.a = Mathf.Clamp01((0.35f + effectiveLevel * 0.15f) * edgeFade);

                _glintTop.rectTransform.sizeDelta = new Vector2(barW, 3f);
                _glintTop.rectTransform.anchoredPosition = new Vector2(xTop, 0f);
                _glintTop.color = gCol;

                _glintBottom.rectTransform.sizeDelta = new Vector2(barW, 3f);
                _glintBottom.rectTransform.anchoredPosition = new Vector2(xBottom, 0f);
                _glintBottom.color = gCol;
            }

            // -20% 이하 눈물 이모티콘 부드러운 둥실거림 + 떨어지는 눈물 방울
            if (_tearRoot != null)
            {
                if (_tearRoot.gameObject.activeSelf != tear) _tearRoot.gameObject.SetActive(tear);
                if (tear)
                {
                    _tearPhase += dt;
                    float bob = Mathf.Sin(_tearPhase * 3.2f) * 1.6f;
                    _tearRoot.anchoredPosition = new Vector2(-10f, -55f + bob);

                    float dropL = (_tearPhase * 1.15f) % 1f;
                    float dropR = (_tearPhase * 1.15f + 0.5f) % 1f;
                    if (_tearDropLeft != null)
                    {
                        _tearDropLeft.rectTransform.anchoredPosition = new Vector2(0f, -dropL * 11f);
                        _tearDropLeft.color = new Color(0.22f, 0.74f, 0.97f, (1f - dropL) * 0.92f);
                    }
                    if (_tearDropRight != null)
                    {
                        _tearDropRight.rectTransform.anchoredPosition = new Vector2(0f, -dropR * 11f);
                        _tearDropRight.color = new Color(0.22f, 0.74f, 0.97f, (1f - dropR) * 0.92f);
                    }
                }
            }

            // 연속 단계 상승 시 우측 모서리 방향 틱(▲/▼)
            if (_stepTick != null)
            {
                if (_tickRemaining > 0f)
                {
                    _tickRemaining = Mathf.Max(0f, _tickRemaining - dt);
                    float progress = 1f - (_tickRemaining / TickDuration);
                    float drift = _tickPositive ? (4f + progress * 12f) : (-4f - progress * 12f);
                    _stepTick.rectTransform.anchorMin = _stepTick.rectTransform.anchorMax = new Vector2(1f, _tickPositive ? 1f : 0f);
                    _stepTick.rectTransform.pivot = new Vector2(1f, _tickPositive ? 1f : 0f);
                    _stepTick.rectTransform.anchoredPosition = new Vector2(-4f, drift);
                    Color tCol = _tickPositive ? (gold ? GoldBright : ProfitBright) : LossBright;
                    tCol.a = 1f - progress;
                    _stepTick.color = tCol;
                }
                else if (_stepTick.gameObject.activeSelf)
                {
                    _stepTick.gameObject.SetActive(false);
                }
            }
        }

        /// <summary>+40% 돌파 시 1초 동안 카드 좌·우 가장자리를 따라 떨어지는 황금 픽셀 코인 연출(중앙 차트 가림 방지).</summary>
        private sealed class CardCoinRain : MonoBehaviour
        {
            private RectTransform _host;
            private RectTransform[] _coins;
            private Image[] _imgs;
            private float[] _delay, _xNorm, _spin, _drift;
            private float _t, _duration;

            public void Build(RectTransform host, Sprite sprite, float duration)
            {
                _host = host;
                _duration = Mathf.Max(0.2f, duration);
                // 좌측(4개)·우측(4개) 가장자리 레인에 배치해 중앙 캔들 차트를 가리지 않음
                float[] lanes = { 0.05f, 0.11f, 0.17f, 0.22f, 0.78f, 0.83f, 0.89f, 0.95f };
                int count = lanes.Length;
                _coins = new RectTransform[count];
                _imgs = new Image[count];
                _delay = new float[count];
                _xNorm = new float[count];
                _spin = new float[count];
                _drift = new float[count];
                for (int i = 0; i < count; i++)
                {
                    var img = UiKit.Panel(host, "GoldCoin_" + i, new Color(1f, 1f, 1f, 0.85f));
                    img.sprite = sprite;
                    img.preserveAspect = true;
                    img.raycastTarget = false;
                    var rt = img.rectTransform;
                    rt.anchorMin = rt.anchorMax = new Vector2(lanes[i], 1f);
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.sizeDelta = new Vector2(13f, 13f);
                    _coins[i] = rt;
                    _imgs[i] = img;
                    _xNorm[i] = lanes[i];
                    _delay[i] = (i % 4) * 0.065f + (i >= 4 ? 0.03f : 0f);
                    _spin[i] = 9f + (i % 3) * 3.5f;
                    _drift[i] = (i < 4 ? -1f : 1f) * (2f + (i % 3) * 2f);
                }
                Step();
            }

            private void Update() { _t += Time.unscaledDeltaTime; Step(); }

            private void Step()
            {
                float h = _host != null ? Mathf.Max(120f, _host.rect.height) : 220f;
                for (int i = 0; i < _coins.Length; i++)
                {
                    float activeSpan = Mathf.Max(0.25f, _duration - _delay[i]);
                    float p = Mathf.Clamp01((_t - _delay[i]) / activeSpan);
                    if (p <= 0f || p >= 1f)
                    {
                        var hidden = _imgs[i].color; hidden.a = 0f; _imgs[i].color = hidden;
                        continue;
                    }
                    // 부드러운 중력 가속 낙하 + 동전 회전(가로 스케일)
                    float fall = (p * p * 0.75f + p * 0.25f) * (h * 0.78f);
                    _coins[i].anchoredPosition = new Vector2(_drift[i] * Mathf.Sin(p * Mathf.PI), -10f - fall);
                    float flip = Mathf.Max(0.25f, Mathf.Abs(Mathf.Cos(_t * _spin[i] + i)));
                    _coins[i].localScale = new Vector3(flip, 1f, 1f);
                    float fade = p < 0.12f ? p / 0.12f : p > 0.72f ? (1f - p) / 0.28f : 1f;
                    _imgs[i].color = new Color(1f, 1f, 1f, 0.85f * Mathf.Clamp01(fade));
                }
            }
        }

        /// <summary>-40% 돌파 시 1초 동안 카드 좌·우 가장자리를 따라 번개가 연달아 떨어지는 연출(황금 코인 효과와 동일 레인 · 중앙 차트 가림 방지).</summary>
        private sealed class CardLightningStrike : MonoBehaviour
        {
            private RectTransform _host;
            private RectTransform[] _bolts;
            private Image[] _imgs;
            private float[] _delay, _flicker, _drift;
            private float _t, _duration;

            public void Build(RectTransform host, Sprite sprite, float duration)
            {
                _host = host;
                _duration = Mathf.Max(0.2f, duration);
                // 좌측(4개)·우측(4개) 가장자리 레인에 배치해 중앙 캔들 차트를 가리지 않음
                float[] lanes = { 0.05f, 0.11f, 0.17f, 0.22f, 0.78f, 0.83f, 0.89f, 0.95f };
                int count = lanes.Length;
                _bolts = new RectTransform[count];
                _imgs = new Image[count];
                _delay = new float[count];
                _flicker = new float[count];
                _drift = new float[count];
                for (int i = 0; i < count; i++)
                {
                    var img = UiKit.Panel(host, "LightningBolt_" + i, new Color(1f, 1f, 1f, 0.88f));
                    img.sprite = sprite;
                    img.preserveAspect = true;
                    img.raycastTarget = false;
                    var rt = img.rectTransform;
                    rt.anchorMin = rt.anchorMax = new Vector2(lanes[i], 1f);
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.sizeDelta = new Vector2(15f, 22f);
                    _bolts[i] = rt;
                    _imgs[i] = img;
                    _delay[i] = (i % 4) * 0.065f + (i >= 4 ? 0.03f : 0f);
                    _flicker[i] = 24f + (i % 3) * 7f;
                    _drift[i] = (i < 4 ? -1f : 1f) * (1.8f + (i % 3) * 1.4f);
                }
                Step();
            }

            private void Update() { _t += Time.unscaledDeltaTime; Step(); }

            private void Step()
            {
                float h = _host != null ? Mathf.Max(120f, _host.rect.height) : 220f;
                for (int i = 0; i < _bolts.Length; i++)
                {
                    float activeSpan = Mathf.Max(0.25f, _duration - _delay[i]);
                    float p = Mathf.Clamp01((_t - _delay[i]) / activeSpan);
                    if (p <= 0f || p >= 1f)
                    {
                        var hidden = _imgs[i].color; hidden.a = 0f; _imgs[i].color = hidden;
                        continue;
                    }
                    // 코인보다 약간 더 날렵하게 가속 낙하 + 지그재그 미세 진동 + 전기 깜빡임
                    float fall = (p * p * 0.80f + p * 0.20f) * (h * 0.80f);
                    float jitterX = _drift[i] * Mathf.Sin(p * Mathf.PI * 3f);
                    _bolts[i].anchoredPosition = new Vector2(jitterX, -10f - fall);
                    float stretch = p < 0.2f ? Mathf.Lerp(0.65f, 1.15f, p / 0.2f) : 1.0f;
                    _bolts[i].localScale = new Vector3(1f, stretch, 1f);
                    float pulse = 0.65f + 0.35f * Mathf.Abs(Mathf.Sin(_t * _flicker[i] + i * 1.3f));
                    float fade = p < 0.10f ? p / 0.10f : p > 0.72f ? (1f - p) / 0.28f : 1f;
                    _imgs[i].color = new Color(1f, 1f, 1f, 0.88f * pulse * Mathf.Clamp01(fade));
                }
            }
        }
    }
}
