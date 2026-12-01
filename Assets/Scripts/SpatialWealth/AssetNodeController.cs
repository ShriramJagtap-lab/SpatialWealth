using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace SpatialWealth
{
    /// <summary>
    /// Interactive orbital planetary node representing one asset class.
    /// Scales dynamically by portfolio allocation and drives the custom volatility shader.
    /// </summary>
    [RequireComponent(typeof(SphereCollider))]
    [RequireComponent(typeof(XRSimpleInteractable))]
    public class AssetNodeController : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int GainColorId = Shader.PropertyToID("_GainColor");
        private static readonly int LossColorId = Shader.PropertyToID("_LossColor");
        private static readonly int ProfitLossId = Shader.PropertyToID("_ProfitLoss");
        private static readonly int VolatilityId = Shader.PropertyToID("_Volatility");
        private static readonly int HoverAmountId = Shader.PropertyToID("_HoverAmount");
        private static readonly int SelectedAmountId = Shader.PropertyToID("_SelectedAmount");

        public AssetClassData Data { get; private set; }
        public Color AccentColor { get; private set; }

        private Transform _orbitCenter;
        private MeshRenderer _planetRenderer;
        private MaterialPropertyBlock _mpb;
        private XRSimpleInteractable _interactable;
        private LineRenderer _haloRing;
        private TextMeshProUGUI _badgeTitle;
        private TextMeshProUGUI _badgeMetrics;
        private Canvas _badgeCanvas;
        private SpatialAudioSynth _audio;

        private Action<AssetNodeController> _onSelected;
        private float _orbitAngleRad;
        private float _targetBaseScale = 0.22f;
        private float _currentScale = 0.22f;
        private float _hoverBlend;
        private float _selectBlend;
        private bool _isHovered;
        private bool _isSelected;
        private bool _orbitPaused;
        private bool _budgetMode;

        public void Initialize(
            AssetClassData data,
            Transform orbitCenter,
            Material sharedNodeMaterial,
            Shader lineShader,
            SpatialAudioSynth audio,
            Action<AssetNodeController> onSelected)
        {
            Data = data;
            _orbitCenter = orbitCenter;
            _audio = audio;
            _onSelected = onSelected;
            AccentColor = Palette.Hex(data.accentHex);
            _orbitAngleRad = data.initialAngleDeg * Mathf.Deg2Rad;

            BuildVisualSphere(sharedNodeMaterial);
            BuildHaloRing(lineShader);
            BuildFloatingBadge();
            SetupInteractable();
            RefreshFromData(immediateScale: true);
            UpdateOrbitPosition(0f);
        }

        public void SetOrbitPaused(bool paused) => _orbitPaused = paused;

        public void SetBudgetMode(bool budgetMode)
        {
            _budgetMode = budgetMode;
            UpdateBadgeText();
        }

        public void SetSelected(bool selected)
        {
            _isSelected = selected;
        }

        public void SetDesktopHovered(bool hovered)
        {
            if (_isHovered == hovered) return;
            _isHovered = hovered;
            if (hovered) _audio?.PlayHover(transform.position);
        }

        public void TriggerSelect()
        {
            _onSelected?.Invoke(this);
        }

        public void RefreshFromData(bool immediateScale = false)
        {
            if (Data == null) return;
            // Balanced cube-root-like scale mapping from allocation % (e.g. 8% -> 0.16m, 45% -> 0.34m)
            float normalizedAlloc = Mathf.Clamp(Data.allocationPercent / 45f, 0.12f, 1.15f);
            _targetBaseScale = Mathf.Lerp(0.15f, 0.35f, Mathf.Pow(normalizedAlloc, 0.55f));
            if (immediateScale) _currentScale = _targetBaseScale;
            UpdateBadgeText();
            ApplyShaderProperties();
        }

        private void Update()
        {
            if (Data == null) return;

            UpdateOrbitPosition(_orbitPaused ? 0f : Time.deltaTime);

            _hoverBlend = Mathf.MoveTowards(_hoverBlend, _isHovered ? 1f : 0f, Time.deltaTime * 7f);
            _selectBlend = Mathf.MoveTowards(_selectBlend, _isSelected ? 1f : 0f, Time.deltaTime * 6f);

            float popMultiplier = 1f + _hoverBlend * 0.14f + _selectBlend * 0.18f;
            float desiredScale = _targetBaseScale * popMultiplier;
            _currentScale = Mathf.Lerp(_currentScale, desiredScale, Time.deltaTime * 10f);

            if (_planetRenderer != null)
            {
                _planetRenderer.transform.localScale = Vector3.one * _currentScale;
                _planetRenderer.transform.Rotate(Vector3.up, Time.deltaTime * (12f + Data.volatilityIndex * 32f), Space.Self);
            }

            if (_haloRing != null)
            {
                float haloScale = _currentScale * (1.42f + 0.08f * Mathf.Sin(Time.time * 2.5f));
                _haloRing.transform.localScale = Vector3.one * haloScale;
                _haloRing.transform.Rotate(Vector3.forward, Time.deltaTime * 18f, Space.Self);
            }

            if (_badgeCanvas != null)
            {
                _badgeCanvas.transform.localPosition = new Vector3(0f, _currentScale * 0.85f + 0.13f, 0f);
                Camera cam = Camera.main;
                if (cam != null)
                {
                    Vector3 toCam = _badgeCanvas.transform.position - cam.transform.position;
                    if (toCam.sqrMagnitude > 0.001f)
                    {
                        _badgeCanvas.transform.rotation = Quaternion.LookRotation(toCam.normalized, Vector3.up);
                    }
                }
            }

            ApplyShaderProperties();
        }

        private void UpdateOrbitPosition(float dt)
        {
            if (_orbitCenter == null) return;
            _orbitAngleRad += Data.orbitSpeed * dt;

            float x = Mathf.Cos(_orbitAngleRad) * Data.orbitRadius;
            float z = Mathf.Sin(_orbitAngleRad) * Data.orbitRadius;
            float incRad = Data.orbitInclinationDeg * Mathf.Deg2Rad;
            float y = Mathf.Sin(_orbitAngleRad) * Data.orbitRadius * Mathf.Sin(incRad) * 0.35f;

            // Gentle levitation bob
            float bob = Mathf.Sin(Time.time * 1.4f + Data.initialAngleDeg) * 0.03f;
            transform.position = _orbitCenter.position + new Vector3(x, y + bob, z);
        }

        private void BuildVisualSphere(Material sharedNodeMaterial)
        {
            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = $"{Data.name}_Sphere";
            sphere.transform.SetParent(transform, false);
            var col = sphere.GetComponent<Collider>();
            if (col != null) Destroy(col);

            _planetRenderer = sphere.GetComponent<MeshRenderer>();
            _planetRenderer.sharedMaterial = sharedNodeMaterial;
            _mpb = new MaterialPropertyBlock();

            var sphereCol = GetComponent<SphereCollider>();
            sphereCol.radius = 0.24f;
            sphereCol.isTrigger = false;
        }

        private void BuildHaloRing(Shader lineShader)
        {
            var ringGo = new GameObject("EquatorialHalo");
            ringGo.transform.SetParent(transform, false);
            ringGo.transform.localRotation = Quaternion.Euler(72f, 15f, 0f);

            _haloRing = ringGo.AddComponent<LineRenderer>();
            _haloRing.useWorldSpace = false;
            _haloRing.loop = true;
            _haloRing.widthMultiplier = 0.008f;
            _haloRing.numCornerVertices = 2;

            var mat = new Material(lineShader != null ? lineShader : Shader.Find("Sprites/Default"));
            mat.color = AccentColor;
            _haloRing.sharedMaterial = mat;

            const int segs = 48;
            _haloRing.positionCount = segs;
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                _haloRing.SetPosition(i, new Vector3(Mathf.Cos(a) * 0.5f, Mathf.Sin(a) * 0.5f, 0f));
            }
        }

        private void BuildFloatingBadge()
        {
            var canvasGo = new GameObject("BadgeCanvas");
            canvasGo.transform.SetParent(transform, false);
            canvasGo.transform.localScale = Vector3.one * 0.0012f;

            _badgeCanvas = canvasGo.AddComponent<Canvas>();
            _badgeCanvas.renderMode = RenderMode.WorldSpace;

            var rect = _badgeCanvas.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(260f, 88f);

            var bgGo = new GameObject("Backing");
            bgGo.transform.SetParent(canvasGo.transform, false);
            var bgRect = bgGo.AddComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;
            var bgImg = bgGo.AddComponent<Image>();
            bgImg.color = new Color(Palette.HoloGlass.r, Palette.HoloGlass.g, Palette.HoloGlass.b, 0.88f);
            bgImg.raycastTarget = false;

            var accentBar = new GameObject("AccentBar");
            accentBar.transform.SetParent(bgGo.transform, false);
            var barRect = accentBar.AddComponent<RectTransform>();
            barRect.anchorMin = new Vector2(0f, 0f);
            barRect.anchorMax = new Vector2(0f, 1f);
            barRect.pivot = new Vector2(0f, 0.5f);
            barRect.sizeDelta = new Vector2(8f, 0f);
            var barImg = accentBar.AddComponent<Image>();
            barImg.color = AccentColor;
            barImg.raycastTarget = false;

            _badgeTitle = CreateLabel(bgGo.transform, "Title", new Vector2(18f, -10f), new Vector2(234f, 34f), 22f, FontStyles.Bold, Palette.TextPrimary);
            _badgeMetrics = CreateLabel(bgGo.transform, "Metrics", new Vector2(18f, -44f), new Vector2(234f, 34f), 18f, FontStyles.Normal, Palette.TextMuted);
        }

        private static TextMeshProUGUI CreateLabel(Transform parent, string name, Vector2 pos, Vector2 size, float fontSize, FontStyles style, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Left;
            tmp.raycastTarget = false;
            return tmp;
        }

        private void SetupInteractable()
        {
            _interactable = GetComponent<XRSimpleInteractable>();
            _interactable.hoverEntered.AddListener(OnHoverEntered);
            _interactable.hoverExited.AddListener(OnHoverExited);
            _interactable.selectEntered.AddListener(OnSelectEntered);
        }

        private void OnHoverEntered(HoverEnterEventArgs args)
        {
            _isHovered = true;
            _audio?.PlayHover(transform.position);
            SendHaptic(args.interactorObject, 0.18f, 0.035f);
        }

        private void OnHoverExited(HoverExitEventArgs args)
        {
            _isHovered = false;
        }

        private void OnSelectEntered(SelectEnterEventArgs args)
        {
            SendHaptic(args.interactorObject, 0.45f, 0.065f);
            _onSelected?.Invoke(this);
        }

        private static void SendHaptic(UnityEngine.XR.Interaction.Toolkit.Interactors.IXRInteractor interactor, float amp, float dur)
        {
            if (interactor?.transform == null) return;
            var haptic = interactor.transform.GetComponentInParent<HapticImpulsePlayer>();
            if (haptic != null) haptic.SendHapticImpulse(amp, dur);
        }

        private void ApplyShaderProperties()
        {
            if (_planetRenderer == null || _mpb == null || Data == null) return;

            float perfSignal = Mathf.Clamp(Data.gainLossPercent / 20f, -1f, 1f);
            _mpb.SetColor(BaseColorId, AccentColor);
            _mpb.SetColor(GainColorId, Palette.GainEmerald);
            _mpb.SetColor(LossColorId, Palette.LossCoral);
            _mpb.SetFloat(ProfitLossId, perfSignal);
            _mpb.SetFloat(VolatilityId, Data.volatilityIndex);
            _mpb.SetFloat(HoverAmountId, _hoverBlend);
            _mpb.SetFloat(SelectedAmountId, _selectBlend);
            _planetRenderer.SetPropertyBlock(_mpb);
        }

        private void UpdateBadgeText()
        {
            if (_badgeTitle == null || _badgeMetrics == null || Data == null) return;
            _badgeTitle.text = Data.name;
            if (_budgetMode)
            {
                float ratio = Data.monthlyBudgetTarget > 0f ? (Data.monthlyActual / Data.monthlyBudgetTarget) * 100f : 0f;
                _badgeMetrics.text = $"${Data.monthlyActual:N0} / ${Data.monthlyBudgetTarget:N0} ({ratio:0}%)";
                _badgeMetrics.color = ratio > 100f ? Palette.LossCoral : Palette.GainEmerald;
            }
            else
            {
                string sign = Data.gainLossPercent >= 0f ? "+" : "";
                _badgeMetrics.text = $"${Data.currentValue:N0}  ({sign}{Data.gainLossPercent:0.0}%)";
                _badgeMetrics.color = Data.gainLossPercent >= 0f ? Palette.GainEmerald : Palette.LossCoral;
            }
        }
    }
}
