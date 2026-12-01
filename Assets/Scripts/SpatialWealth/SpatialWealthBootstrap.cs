using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

namespace SpatialWealth
{
    /// <summary>
    /// Root scene bootstrapper for Spatial Wealth VR:
    /// Configures observatory lighting, post-processing, central Net Worth core, orbital nodes,
    /// 3D historical spline chart, spatial HUDs, audio synth, and desktop orbit fallback.
    /// </summary>
    public class SpatialWealthBootstrap : MonoBehaviour
    {
        private PortfolioSnapshot _snapshot;
        private readonly List<AssetNodeController> _nodes = new();
        private readonly List<Transform> _gyroRings = new();

        private Transform _coreCenter;
        private Transform _coreCrystal;
        private SplineChart3D _splineChart;
        private SpatialHudController _hud;
        private SpatialAudioSynth _audio;
        private AiVoiceNarrator _narrator;
        private DesktopOrbitFallback _desktopFallback;

        private int _selectedIndex;
        private TimeframeRange _timeframe = TimeframeRange.OneYear;
        private MarketScenario _scenario = MarketScenario.Neutral;
        private bool _orbitPaused;
        private bool _budgetMode;

        private void Start()
        {
            _snapshot = PortfolioRepository.LoadPortfolio();

            ConfigureLightingAndPost();
            BuildObservatoryEnvironment();
            BuildNetWorthCore();

            _audio = gameObject.AddComponent<SpatialAudioSynth>();
            _narrator = gameObject.AddComponent<AiVoiceNarrator>();
            _splineChart = CreateSplineChart();
            _hud = CreateHudController();
            _narrator.CaptionUpdated += _hud.SetVoiceCaption;

            SpawnOrbitalNodes();

            var rig = FindFirstObjectByType<XROrigin>();
            _desktopFallback = gameObject.AddComponent<DesktopOrbitFallback>();
            if (rig != null)
            {
                _desktopFallback.Initialize(rig.transform, _coreCenter, () => _narrator?.PlayWelcomeTour());
            }

            if (_nodes.Count > 0)
            {
                SelectNode(_nodes[0], playAudio: false, speakVoice: false);
            }

            Invoke(nameof(StartWelcomeTour), 0.8f);
        }

        private void StartWelcomeTour()
        {
            _narrator?.PlayWelcomeTour();
        }

        private void Update()
        {
            if (_coreCrystal != null)
            {
                _coreCrystal.Rotate(Vector3.up, Time.deltaTime * 18f, Space.Self);
                _coreCrystal.Rotate(Vector3.right, Time.deltaTime * 7f, Space.Self);
            }

            for (int i = 0; i < _gyroRings.Count; i++)
            {
                float speed = (i % 2 == 0 ? 1f : -1f) * (10f + i * 6f);
                _gyroRings[i].Rotate(new Vector3(0.4f, 1f, 0.25f).normalized, Time.deltaTime * speed, Space.Self);
            }
        }

        private void ConfigureLightingAndPost()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Palette.AmbientSky;
            RenderSettings.ambientEquatorColor = Palette.AmbientEquator;
            RenderSettings.ambientGroundColor = Palette.AmbientGround;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = Palette.AbyssBg;
            RenderSettings.fogDensity = 0.038f;

            var dirLight = FindFirstObjectByType<Light>();
            if (dirLight != null && dirLight.type == LightType.Directional)
            {
                dirLight.color = Palette.KeyLight;
                dirLight.intensity = 0.95f;
                dirLight.transform.rotation = Quaternion.Euler(46f, -32f, 0f);
            }

            var vol = FindFirstObjectByType<Volume>();
            if (vol == null)
            {
                var volGo = new GameObject("Global Volume");
                vol = volGo.AddComponent<Volume>();
                vol.isGlobal = true;
            }
            if (vol.profile == null)
            {
                vol.profile = ScriptableObject.CreateInstance<VolumeProfile>();
            }
            var profile = vol.profile;

            if (!profile.TryGet<Tonemapping>(out var tone)) tone = profile.Add<Tonemapping>(true);
            tone.mode.overrideState = true;
            tone.mode.value = TonemappingMode.Neutral;

            if (!profile.TryGet<Bloom>(out var bloom)) bloom = profile.Add<Bloom>(true);
            bloom.threshold.overrideState = true;
            bloom.threshold.value = 0.85f;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = 0.38f;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = 0.65f;

            if (!profile.TryGet<Vignette>(out var vig)) vig = profile.Add<Vignette>(true);
            vig.intensity.overrideState = true;
            vig.intensity.value = 0.20f;
            vig.color.overrideState = true;
            vig.color.value = Palette.AbyssBg;

            if (!profile.TryGet<ColorAdjustments>(out var ca)) ca = profile.Add<ColorAdjustments>(true);
            ca.contrast.overrideState = true;
            ca.contrast.value = 8f;
            ca.saturation.overrideState = true;
            ca.saturation.value = 10f;
        }

        private void BuildObservatoryEnvironment()
        {
            var floorGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            floorGo.name = "ObservatoryFloor";
            floorGo.transform.position = new Vector3(0f, -0.05f, 0f);
            floorGo.transform.localScale = new Vector3(13f, 0.05f, 13f);

            var floorShader = Shader.Find("SpatialWealth/SpatialGridFloor") ?? Shader.Find("Universal Render Pipeline/Unlit");
            var floorMat = new Material(floorShader);
            floorMat.SetColor("_FloorColor", Palette.SlatePlatform);
            floorMat.SetColor("_GridColor", new Color(Palette.PrimaryCyan.r, Palette.PrimaryCyan.g, Palette.PrimaryCyan.b, 0.42f));
            floorMat.SetFloat("_RingRadius", 6.2f);
            floorGo.GetComponent<MeshRenderer>().sharedMaterial = floorMat;

            // Allow VR teleportation across the observatory floor
            var tpArea = floorGo.AddComponent<TeleportationArea>();
            tpArea.interactionLayers = UnityEngine.XR.Interaction.Toolkit.InteractionLayerMask.GetMask("Teleport");

            // Subtle ambient dust motes matching palette
            var motesGo = new GameObject("AmbientMotes");
            motesGo.transform.position = new Vector3(0f, 1.5f, 0f);
            var ps = motesGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.maxParticles = 40;
            main.startLifetime = 6f;
            main.startSpeed = 0.06f;
            main.startSize = 0.018f;
            main.startColor = new Color(Palette.PrimaryCyan.r, Palette.PrimaryCyan.g, Palette.PrimaryCyan.b, 0.35f);
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(6f, 2.5f, 6f);
            var psRend = motesGo.GetComponent<ParticleSystemRenderer>();
            var moteMat = new Material(Shader.Find("Sprites/Default"));
            moteMat.color = Palette.PrimaryCyan;
            psRend.sharedMaterial = moteMat;
        }

        private void BuildNetWorthCore()
        {
            var coreRoot = new GameObject("NetWorthCore");
            coreRoot.transform.position = new Vector3(0f, 1.38f, 0f);
            _coreCenter = coreRoot.transform;

            var coreCol = coreRoot.AddComponent<SphereCollider>();
            coreCol.radius = 0.28f;
            var coreInteractable = coreRoot.AddComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRSimpleInteractable>();
            var coreTrigger = coreRoot.AddComponent<NetWorthCoreTrigger>();
            coreTrigger.Initialize(() =>
            {
                _audio?.PlaySelect();
                _narrator?.PlayWelcomeTour();
            });
            coreInteractable.selectEntered.AddListener(_ => coreTrigger.TriggerTour());

            var crystal = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crystal.name = "CoreCrystal";
            crystal.transform.SetParent(_coreCenter, false);
            crystal.transform.localScale = Vector3.one * 0.28f;
            crystal.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
            Destroy(crystal.GetComponent<Collider>());

            var nodeShader = Shader.Find("SpatialWealth/SpatialAssetNode") ?? Shader.Find("Universal Render Pipeline/Lit");
            var coreMat = new Material(nodeShader);
            coreMat.SetColor("_BaseColor", Palette.PrimaryCyan);
            coreMat.SetColor("_GainColor", Palette.GainEmerald);
            coreMat.SetFloat("_ProfitLoss", 0.65f);
            coreMat.SetFloat("_Volatility", 0.25f);
            coreMat.SetFloat("_EmissionStrength", 1.8f);
            crystal.GetComponent<MeshRenderer>().sharedMaterial = coreMat;
            _coreCrystal = crystal.transform;

            // Concentric gyroscope rings
            var lineShader = Shader.Find("Sprites/Default");
            float[] radii = { 0.34f, 0.44f, 0.54f };
            for (int i = 0; i < radii.Length; i++)
            {
                var ringGo = new GameObject($"GyroRing_{i}");
                ringGo.transform.SetParent(_coreCenter, false);
                ringGo.transform.localRotation = Quaternion.Euler(25f * (i + 1), 35f * i, 15f * i);
                var lr = ringGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.loop = true;
                lr.widthMultiplier = 0.007f;
                var mat = new Material(lineShader);
                mat.color = i == 1 ? Palette.GoldAmber : Palette.PrimaryCyan;
                lr.sharedMaterial = mat;
                BuildCirclePoints(lr, radii[i], 56);
                _gyroRings.Add(ringGo.transform);
            }
        }

        private void SpawnOrbitalNodes()
        {
            var nodeShader = Shader.Find("SpatialWealth/SpatialAssetNode") ?? Shader.Find("Universal Render Pipeline/Lit");
            var sharedNodeMat = new Material(nodeShader);
            var lineShader = Shader.Find("Sprites/Default");

            foreach (var asset in _snapshot.assets)
            {
                // Orbital path ring
                var pathGo = new GameObject($"OrbitPath_{asset.id}");
                pathGo.transform.SetParent(_coreCenter, false);
                var lr = pathGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.loop = true;
                lr.widthMultiplier = 0.004f;
                var pathMat = new Material(lineShader);
                Color ac = Palette.Hex(asset.accentHex);
                pathMat.color = new Color(ac.r, ac.g, ac.b, 0.28f);
                lr.sharedMaterial = pathMat;

                const int segs = 72;
                lr.positionCount = segs;
                float incRad = asset.orbitInclinationDeg * Mathf.Deg2Rad;
                for (int i = 0; i < segs; i++)
                {
                    float a = (i / (float)segs) * Mathf.PI * 2f;
                    float x = Mathf.Cos(a) * asset.orbitRadius;
                    float z = Mathf.Sin(a) * asset.orbitRadius;
                    float y = Mathf.Sin(a) * asset.orbitRadius * Mathf.Sin(incRad) * 0.35f;
                    lr.SetPosition(i, new Vector3(x, y, z));
                }

                // Planetary node
                var nodeGo = new GameObject($"AssetNode_{asset.id}");
                var node = nodeGo.AddComponent<AssetNodeController>();
                node.Initialize(asset, _coreCenter, sharedNodeMat, lineShader, _audio, n => SelectNode(n, playAudio: true));
                _nodes.Add(node);
            }
        }

        private SplineChart3D CreateSplineChart()
        {
            var go = new GameObject("SplineChart3D");
            Vector3 pos = new Vector3(1.36f, 1.05f, -0.62f);
            Vector3 lookDir = pos - new Vector3(0f, 1.38f, -2.8f);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.LookRotation(new Vector3(lookDir.x, 0f, lookDir.z).normalized, Vector3.up);
            return go.AddComponent<SplineChart3D>();
        }

        private SpatialHudController CreateHudController()
        {
            var go = new GameObject("SpatialHudController");
            var hud = go.AddComponent<SpatialHudController>();
            hud.Initialize(_snapshot);
            hud.AssetQuickSelected += idx =>
            {
                if (idx >= 0 && idx < _nodes.Count) SelectNode(_nodes[idx], playAudio: true, speakVoice: true);
            };
            hud.TimeframeChanged += tf =>
            {
                _timeframe = tf;
                _audio?.PlayClick();
                _narrator?.SpeakTimeframe(tf);
                if (_selectedIndex >= 0 && _selectedIndex < _nodes.Count)
                {
                    var node = _nodes[_selectedIndex];
                    _splineChart.ShowAssetHistory(node.Data, _snapshot.months, _timeframe);
                    _hud.ShowAssetDetail(node.Data, _selectedIndex, _timeframe, _scenario);
                }
            };
            hud.ScenarioChanged += sc =>
            {
                _scenario = sc;
                _audio?.PlayClick();
                PortfolioRepository.ApplyScenario(_snapshot, _scenario);
                foreach (var n in _nodes) n.RefreshFromData();
                _hud.RefreshBanner(_snapshot, _scenario);
                _narrator?.SpeakScenario(_scenario, _snapshot.TotalNetWorth);
                if (_selectedIndex >= 0 && _selectedIndex < _nodes.Count)
                {
                    var node = _nodes[_selectedIndex];
                    _splineChart.ShowAssetHistory(node.Data, _snapshot.months, _timeframe);
                    _hud.ShowAssetDetail(node.Data, _selectedIndex, _timeframe, _scenario);
                }
            };
            hud.OrbitToggleClicked += () =>
            {
                _orbitPaused = !_orbitPaused;
                _audio?.PlayClick();
                _narrator?.SpeakOrbitToggle(_orbitPaused);
                foreach (var n in _nodes) n.SetOrbitPaused(_orbitPaused);
                _hud.UpdateToggleLabels(_orbitPaused, _budgetMode, _audio != null && _audio.IsMuted, _narrator != null && _narrator.VoiceEnabled);
            };
            hud.BudgetModeClicked += () =>
            {
                _budgetMode = !_budgetMode;
                _audio?.PlayClick();
                _narrator?.SpeakBudgetToggle(_budgetMode);
                foreach (var n in _nodes) n.SetBudgetMode(_budgetMode);
                _hud.UpdateToggleLabels(_orbitPaused, _budgetMode, _audio != null && _audio.IsMuted, _narrator != null && _narrator.VoiceEnabled);
            };
            hud.MuteClicked += () =>
            {
                _audio?.ToggleMute();
                _hud.UpdateToggleLabels(_orbitPaused, _budgetMode, _audio != null && _audio.IsMuted, _narrator != null && _narrator.VoiceEnabled);
            };
            hud.AiGuideClicked += () =>
            {
                _audio?.PlaySelect();
                _narrator?.PlayWelcomeTour();
            };
            hud.VoiceToggleClicked += () =>
            {
                _audio?.PlayClick();
                _narrator?.ToggleVoice();
                _hud.UpdateToggleLabels(_orbitPaused, _budgetMode, _audio != null && _audio.IsMuted, _narrator != null && _narrator.VoiceEnabled);
            };
            hud.ResetViewClicked += () =>
            {
                _audio?.PlayClick();
                _desktopFallback?.ResetCameraView();
            };
            return hud;
        }

        private void SelectNode(AssetNodeController selected, bool playAudio, bool speakVoice = true)
        {
            if (selected == null) return;
            _selectedIndex = _nodes.IndexOf(selected);
            for (int i = 0; i < _nodes.Count; i++)
            {
                _nodes[i].SetSelected(i == _selectedIndex);
            }

            if (playAudio) _audio?.PlaySelect();
            if (speakVoice) _narrator?.SpeakAsset(selected.Data, _scenario, _budgetMode);
            _hud.ShowAssetDetail(selected.Data, _selectedIndex, _timeframe, _scenario);
            _splineChart.ShowAssetHistory(selected.Data, _snapshot.months, _timeframe);
        }

        private static void BuildCirclePoints(LineRenderer lr, float radius, int segs)
        {
            lr.positionCount = segs;
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f));
            }
        }
    }

    /// <summary>
    /// Allows clicking the central Net Worth Core in VR or Desktop to replay the AI Voice Guide.
    /// </summary>
    public class NetWorthCoreTrigger : MonoBehaviour
    {
        private System.Action _onTourRequested;

        public void Initialize(System.Action onTourRequested)
        {
            _onTourRequested = onTourRequested;
        }

        public void TriggerTour()
        {
            _onTourRequested?.Invoke();
        }
    }
}
