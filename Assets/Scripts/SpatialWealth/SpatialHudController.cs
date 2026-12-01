using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace SpatialWealth
{
    /// <summary>
    /// Builds and updates the world-space VR/Desktop HUD:
    /// 1) Top Net Worth Summary Banner
    /// 2) Floating Asset Detail Card (with animated budget & volatility bars + sub-holdings)
    /// 3) Ergonomic Presenter Control Dock (asset tabs, timeframe, scenario simulator, toggles)
    /// </summary>
    public class SpatialHudController : MonoBehaviour
    {
        private TextMeshProUGUI _bannerNetWorth;
        private TextMeshProUGUI _bannerMeta;
        private TextMeshProUGUI _voiceCaption;
        private Image _voiceBadgeBg;

        private Canvas _detailCanvas;
        private TextMeshProUGUI _detailTitle;
        private TextMeshProUGUI _detailSubtitle;
        private TextMeshProUGUI _detailValue;
        private TextMeshProUGUI _detailAlloc;
        private TextMeshProUGUI _detailGainLoss;
        private TextMeshProUGUI _detailVolatility;
        private TextMeshProUGUI _detailBudgetText;
        private TextMeshProUGUI _detailHoldingsText;
        private Image _volatilityFill;
        private Image _budgetFill;
        private Image _detailAccentBar;
        private Coroutine _detailPopRoutine;

        private readonly List<(Button btn, Image bg, TextMeshProUGUI label)> _assetButtons = new();
        private readonly List<(Button btn, Image bg, TimeframeRange tf)> _timeframeButtons = new();
        private readonly List<(Button btn, Image bg, MarketScenario sc)> _scenarioButtons = new();
        private TextMeshProUGUI _orbitBtnLabel;
        private TextMeshProUGUI _budgetBtnLabel;
        private TextMeshProUGUI _muteBtnLabel;
        private TextMeshProUGUI _voiceBtnLabel;

        private Sprite _whiteSprite;

        public event Action<int> AssetQuickSelected;
        public event Action<TimeframeRange> TimeframeChanged;
        public event Action<MarketScenario> ScenarioChanged;
        public event Action OrbitToggleClicked;
        public event Action BudgetModeClicked;
        public event Action MuteClicked;
        public event Action ResetViewClicked;
        public event Action AiGuideClicked;
        public event Action VoiceToggleClicked;

        public void Initialize(PortfolioSnapshot snapshot)
        {
            EnsureWhiteSprite();
            BuildTopBanner();
            BuildDetailCard();
            BuildControlDock(snapshot);
            RefreshBanner(snapshot, MarketScenario.Neutral);
        }

        public void RefreshBanner(PortfolioSnapshot snapshot, MarketScenario scenario)
        {
            if (snapshot == null || _bannerNetWorth == null) return;
            float net = snapshot.TotalNetWorth;
            float pnl = snapshot.TotalGainLossPercent;
            string sign = pnl >= 0f ? "+" : "";
            string scenLabel = scenario switch
            {
                MarketScenario.BullRally => "BULL RALLY",
                MarketScenario.HighVolatilityDip => "VOLATILITY SHOCK",
                _ => "LIVE PORTFOLIO"
            };

            _bannerNetWorth.text = $"{snapshot.currencySymbol}{net:N0}";
            _bannerMeta.text = $"{scenLabel}   ·   P&L {sign}{pnl:0.0}%   ·   BUDGET ${snapshot.monthlySpendTotal:N0} / ${snapshot.monthlyBudgetTotal:N0}";
            _bannerMeta.color = pnl >= 0f ? Palette.GainEmerald : Palette.LossCoral;
        }

        public void ShowAssetDetail(AssetClassData asset, int selectedIndex, TimeframeRange timeframe, MarketScenario scenario)
        {
            if (asset == null) return;
            Color accent = Palette.Hex(asset.accentHex);

            _detailTitle.text = asset.name.ToUpperInvariant();
            _detailSubtitle.text = asset.subtitle;
            _detailValue.text = $"${asset.currentValue:N0}";
            _detailAlloc.text = $"{asset.allocationPercent:0.0}% OF PORTFOLIO";

            string sign = asset.gainLossPercent >= 0f ? "+" : "";
            _detailGainLoss.text = $"RETURN  {sign}{asset.gainLossPercent:0.00}%";
            _detailGainLoss.color = asset.gainLossPercent >= 0f ? Palette.GainEmerald : Palette.LossCoral;

            _detailVolatility.text = $"VOLATILITY INDEX  {asset.volatilityIndex:0.00}";
            _detailAccentBar.color = accent;

            float targetBudgetRatio = asset.monthlyBudgetTarget > 0f
                ? Mathf.Clamp01(asset.monthlyActual / asset.monthlyBudgetTarget)
                : 0f;
            _detailBudgetText.text = $"MONTHLY BUDGET  ${asset.monthlyActual:N0} / ${asset.monthlyBudgetTarget:N0}";
            _budgetFill.color = targetBudgetRatio > 0.95f ? Palette.GoldAmber : Palette.PrimaryCyan;
            _volatilityFill.color = Color.Lerp(Palette.GainEmerald, Palette.LossCoral, asset.volatilityIndex);

            var holdingsSb = new System.Text.StringBuilder();
            holdingsSb.AppendLine("TOP HOLDINGS");
            if (asset.subHoldings != null)
            {
                foreach (var h in asset.subHoldings)
                {
                    string hs = h.changePct >= 0f ? "+" : "";
                    holdingsSb.AppendLine($"• {h.ticker}  —  ${h.value:N0}  ({hs}{h.changePct:0.0}%)");
                }
            }
            _detailHoldingsText.text = holdingsSb.ToString();

            UpdateDockHighlights(selectedIndex, timeframe, scenario);

            if (_detailPopRoutine != null) StopCoroutine(_detailPopRoutine);
            _detailPopRoutine = StartCoroutine(AnimateDetailCard(asset.volatilityIndex, targetBudgetRatio));
        }

        public void UpdateToggleLabels(bool orbitPaused, bool budgetMode, bool isMuted, bool voiceEnabled = true)
        {
            if (_orbitBtnLabel != null) _orbitBtnLabel.text = orbitPaused ? "RESUME ORBIT" : "PAUSE ORBIT";
            if (_budgetBtnLabel != null) _budgetBtnLabel.text = budgetMode ? "PORTFOLIO" : "BUDGET VIEW";
            if (_muteBtnLabel != null) _muteBtnLabel.text = isMuted ? "UNMUTE SFX" : "MUTE SFX";
            if (_voiceBtnLabel != null) _voiceBtnLabel.text = voiceEnabled ? "VOICE: ON" : "VOICE: OFF";
        }

        public void SetVoiceCaption(string caption, bool isSpeaking)
        {
            if (_voiceCaption == null || _voiceBadgeBg == null) return;
            _voiceCaption.text = caption;
            _voiceBadgeBg.color = isSpeaking
                ? new Color(Palette.PrimaryCyan.r * 0.25f, Palette.PrimaryCyan.g * 0.28f, Palette.PrimaryCyan.b * 0.35f, 0.92f)
                : new Color(Palette.HoloGlass.r, Palette.HoloGlass.g, Palette.HoloGlass.b, 0.85f);
            _voiceCaption.color = isSpeaking ? Palette.PrimaryCyan : Palette.TextMuted;
        }

        private IEnumerator AnimateDetailCard(float targetVol, float targetBudget)
        {
            float startVol = _volatilityFill.fillAmount;
            float startBudget = _budgetFill.fillAmount;
            Transform t = _detailCanvas.transform;
            Vector3 baseScale = Vector3.one * 0.00105f;

            yield return Ease.Tween(0.30f, p =>
            {
                float s = Mathf.LerpUnclamped(0.92f, 1f, p);
                t.localScale = baseScale * s;
                _volatilityFill.fillAmount = Mathf.Lerp(startVol, targetVol, p);
                _budgetFill.fillAmount = Mathf.Lerp(startBudget, targetBudget, p);
            }, Ease.OutBack);
        }

        private void UpdateDockHighlights(int selectedIndex, TimeframeRange timeframe, MarketScenario scenario)
        {
            for (int i = 0; i < _assetButtons.Count; i++)
            {
                bool active = i == selectedIndex;
                _assetButtons[i].bg.color = active ? Palette.PrimaryCyan : Palette.HoloGlass;
                _assetButtons[i].label.color = active ? Palette.AbyssBg : Palette.TextPrimary;
            }
            foreach (var item in _timeframeButtons)
            {
                bool active = item.tf == timeframe;
                item.bg.color = active ? Palette.PrimaryCyan : Palette.HoloGlass;
            }
            foreach (var item in _scenarioButtons)
            {
                bool active = item.sc == scenario;
                item.bg.color = active ? Palette.GoldAmber : Palette.HoloGlass;
            }
        }

        private void BuildTopBanner()
        {
            var canvas = CreateWorldCanvas("TopSummaryBanner", new Vector3(0f, 2.38f, 0f), Quaternion.identity, new Vector2(1080f, 245f), 0.0011f);
            var bg = AddPanel(canvas.transform, Palette.HoloGlass, 0.88f);
            AddBorderBar(bg.transform, Palette.PrimaryCyan, top: true);

            _bannerNetWorth = CreateTmp(bg.transform, "NetWorth", new Vector2(0f, 52f), new Vector2(1000f, 82f), 62f, FontStyles.Bold, TextAlignmentOptions.Center, Palette.TextPrimary);
            _bannerMeta = CreateTmp(bg.transform, "Meta", new Vector2(0f, -18f), new Vector2(1000f, 42f), 24f, FontStyles.Bold, TextAlignmentOptions.Center, Palette.GainEmerald);

            // Live AI Voice subtitle strip
            var voiceBarGo = new GameObject("VoiceCaptionBar");
            voiceBarGo.transform.SetParent(bg.transform, false);
            var vrt = voiceBarGo.AddComponent<RectTransform>();
            vrt.anchoredPosition = new Vector2(0f, -84f);
            vrt.sizeDelta = new Vector2(1030f, 48f);
            _voiceBadgeBg = voiceBarGo.AddComponent<Image>();
            _voiceBadgeBg.sprite = _whiteSprite;
            _voiceBadgeBg.color = new Color(Palette.HoloGlass.r, Palette.HoloGlass.g, Palette.HoloGlass.b, 0.85f);
            _voiceBadgeBg.raycastTarget = false;

            _voiceCaption = CreateTmp(voiceBarGo.transform, "VoiceCaption", Vector2.zero, new Vector2(1000f, 42f), 19f, FontStyles.Bold, TextAlignmentOptions.Center, Palette.TextMuted);
            _voiceCaption.text = "CLICK ANY PLANET OR THE CENTER CORE FOR AI VOICE INFO";
        }

        private void BuildDetailCard()
        {
            Vector3 pos = new Vector3(-1.36f, 1.38f, -0.62f);
            Vector3 lookDir = pos - new Vector3(0f, 1.38f, -2.8f);
            _detailCanvas = CreateWorldCanvas(
                "AssetDetailHUD",
                pos,
                Quaternion.LookRotation(lookDir.normalized, Vector3.up),
                new Vector2(680f, 780f),
                0.00108f);

            var bg = AddPanel(_detailCanvas.transform, Palette.HoloGlass, 0.92f);
            _detailAccentBar = AddBorderBar(bg.transform, Palette.PrimaryCyan, top: true);

            _detailTitle = CreateTmp(bg.transform, "Title", new Vector2(0f, 325f), new Vector2(600f, 56f), 42f, FontStyles.Bold, TextAlignmentOptions.Left, Palette.TextPrimary);
            _detailSubtitle = CreateTmp(bg.transform, "Subtitle", new Vector2(0f, 276f), new Vector2(600f, 36f), 24f, FontStyles.Normal, TextAlignmentOptions.Left, Palette.TextMuted);

            _detailValue = CreateTmp(bg.transform, "Value", new Vector2(0f, 200f), new Vector2(600f, 74f), 58f, FontStyles.Bold, TextAlignmentOptions.Left, Palette.TextPrimary);
            _detailAlloc = CreateTmp(bg.transform, "Alloc", new Vector2(0f, 144f), new Vector2(600f, 36f), 22f, FontStyles.Bold, TextAlignmentOptions.Left, Palette.PrimaryCyan);
            _detailGainLoss = CreateTmp(bg.transform, "GainLoss", new Vector2(0f, 96f), new Vector2(600f, 40f), 28f, FontStyles.Bold, TextAlignmentOptions.Left, Palette.GainEmerald);

            _detailVolatility = CreateTmp(bg.transform, "VolLabel", new Vector2(0f, 26f), new Vector2(600f, 34f), 22f, FontStyles.Bold, TextAlignmentOptions.Left, Palette.TextMuted);
            _volatilityFill = CreateProgressBar(bg.transform, "VolBar", new Vector2(0f, -10f), new Vector2(600f, 22f), Palette.LossCoral);

            _detailBudgetText = CreateTmp(bg.transform, "BudgetLabel", new Vector2(0f, -66f), new Vector2(600f, 34f), 22f, FontStyles.Bold, TextAlignmentOptions.Left, Palette.TextMuted);
            _budgetFill = CreateProgressBar(bg.transform, "BudgetBar", new Vector2(0f, -102f), new Vector2(600f, 22f), Palette.PrimaryCyan);

            _detailHoldingsText = CreateTmp(bg.transform, "Holdings", new Vector2(0f, -245f), new Vector2(600f, 220f), 22f, FontStyles.Normal, TextAlignmentOptions.TopLeft, Palette.TextPrimary);
        }

        private void BuildControlDock(PortfolioSnapshot snapshot)
        {
            var dock = CreateWorldCanvas(
                "PresenterControlDock",
                new Vector3(0f, 0.96f, -1.42f),
                Quaternion.Euler(26f, 0f, 0f),
                new Vector2(1140f, 340f),
                0.00086f);

            var bg = AddPanel(dock.transform, Palette.HoloGlass, 0.94f);
            AddBorderBar(bg.transform, Palette.HoloBorder, top: true);

            CreateTmp(bg.transform, "DockHint", new Vector2(0f, 136f), new Vector2(1060f, 32f), 20f, FontStyles.Bold, TextAlignmentOptions.Center, Palette.TextMuted)
                .text = "SPATIAL WEALTH CONSOLE  ·  VR RAY / HAND PINCH / MOUSE CLICK";

            // Row 1: Asset quick-select tabs
            if (snapshot?.assets != null)
            {
                int count = snapshot.assets.Length;
                float spacing = 204f;
                float startX = -((count - 1) * spacing) * 0.5f;
                for (int i = 0; i < count; i++)
                {
                    int idx = i;
                    var btnTuple = CreateButton(bg.transform, snapshot.assets[i].name.ToUpperInvariant(), new Vector2(startX + i * spacing, 76f), new Vector2(190f, 58f), 20f, () => AssetQuickSelected?.Invoke(idx));
                    _assetButtons.Add(btnTuple);
                }
            }

            // Row 2: Timeframes + Scenarios
            var tfs = new[] { ("3M", TimeframeRange.ThreeMonths), ("6M", TimeframeRange.SixMonths), ("1Y", TimeframeRange.OneYear) };
            for (int i = 0; i < tfs.Length; i++)
            {
                var tf = tfs[i].Item2;
                var b = CreateButton(bg.transform, tfs[i].Item1, new Vector2(-430f + i * 110f, -4f), new Vector2(98f, 54f), 22f, () => TimeframeChanged?.Invoke(tf));
                _timeframeButtons.Add((b.btn, b.bg, tf));
            }

            var scenarios = new[] { ("NEUTRAL", MarketScenario.Neutral), ("BULL +18%", MarketScenario.BullRally), ("VOLATILE DIP", MarketScenario.HighVolatilityDip) };
            for (int i = 0; i < scenarios.Length; i++)
            {
                var sc = scenarios[i].Item2;
                var b = CreateButton(bg.transform, scenarios[i].Item1, new Vector2(40f + i * 195f, -4f), new Vector2(182f, 54f), 19f, () => ScenarioChanged?.Invoke(sc));
                _scenarioButtons.Add((b.btn, b.bg, sc));
            }

            // Row 3: Utility + AI Voice toggles
            var guideBtn = CreateButton(bg.transform, "AI GUIDE", new Vector2(-455f, -86f), new Vector2(168f, 54f), 18f, () => AiGuideClicked?.Invoke());
            guideBtn.bg.color = Palette.DebtViolet;
            _voiceBtnLabel = CreateButton(bg.transform, "VOICE: ON", new Vector2(-273f, -86f), new Vector2(168f, 54f), 18f, () => VoiceToggleClicked?.Invoke()).label;
            _orbitBtnLabel = CreateButton(bg.transform, "PAUSE ORBIT", new Vector2(-91f, -86f), new Vector2(168f, 54f), 18f, () => OrbitToggleClicked?.Invoke()).label;
            _budgetBtnLabel = CreateButton(bg.transform, "BUDGET VIEW", new Vector2(91f, -86f), new Vector2(168f, 54f), 18f, () => BudgetModeClicked?.Invoke()).label;
            _muteBtnLabel = CreateButton(bg.transform, "MUTE SFX", new Vector2(273f, -86f), new Vector2(168f, 54f), 18f, () => MuteClicked?.Invoke()).label;
            CreateButton(bg.transform, "RESET VIEW", new Vector2(455f, -86f), new Vector2(168f, 54f), 18f, () => ResetViewClicked?.Invoke());
        }

        private Canvas CreateWorldCanvas(string name, Vector3 pos, Quaternion rot, Vector2 size, float scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = Vector3.one * scale;

            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            go.GetComponent<RectTransform>().sizeDelta = size;
            go.AddComponent<TrackedDeviceGraphicRaycaster>();
            go.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        private Image AddPanel(Transform parent, Color color, float alpha)
        {
            var go = new GameObject("Panel");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var img = go.AddComponent<Image>();
            img.sprite = _whiteSprite;
            img.color = new Color(color.r, color.g, color.b, alpha);
            img.raycastTarget = false;
            return img;
        }

        private Image AddBorderBar(Transform parent, Color color, bool top)
        {
            var go = new GameObject("AccentBorder");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, top ? 1f : 0f);
            rt.anchorMax = new Vector2(1f, top ? 1f : 0f);
            rt.pivot = new Vector2(0.5f, top ? 1f : 0f);
            rt.sizeDelta = new Vector2(0f, 8f);
            var img = go.AddComponent<Image>();
            img.sprite = _whiteSprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private Image CreateProgressBar(Transform parent, string name, Vector2 pos, Vector2 size, Color fillColor)
        {
            var bgGo = new GameObject(name);
            bgGo.transform.SetParent(parent, false);
            var rt = bgGo.AddComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var bg = bgGo.AddComponent<Image>();
            bg.sprite = _whiteSprite;
            bg.color = Palette.SlatePlatform;
            bg.raycastTarget = false;

            var fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(bgGo.transform, false);
            var frt = fillGo.AddComponent<RectTransform>();
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;

            var fill = fillGo.AddComponent<Image>();
            fill.sprite = _whiteSprite;
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillAmount = 0.5f;
            fill.color = fillColor;
            fill.raycastTarget = false;
            return fill;
        }

        private (Button btn, Image bg, TextMeshProUGUI label) CreateButton(Transform parent, string text, Vector2 pos, Vector2 size, float fontSize, Action onClick)
        {
            var go = new GameObject($"Btn_{text}");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var img = go.AddComponent<Image>();
            img.sprite = _whiteSprite;
            img.color = Palette.HoloBorder;

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.2f, 1.2f, 1.2f, 1f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            btn.colors = colors;
            btn.onClick.AddListener(() => onClick?.Invoke());

            var lbl = CreateTmp(go.transform, "Label", Vector2.zero, size, fontSize, FontStyles.Bold, TextAlignmentOptions.Center, Palette.TextPrimary);
            lbl.text = text;
            return (btn, img, lbl);
        }

        private static TextMeshProUGUI CreateTmp(Transform parent, string name, Vector2 pos, Vector2 size, float fontSize, FontStyles style, TextAlignmentOptions align, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.alignment = align;
            tmp.color = color;
            tmp.raycastTarget = false;
            return tmp;
        }

        private void EnsureWhiteSprite()
        {
            if (_whiteSprite != null) return;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
            tex.Apply();
            _whiteSprite = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f));
        }
    }
}
