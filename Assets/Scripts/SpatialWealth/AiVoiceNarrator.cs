using System;
using System.Collections.Generic;
using UnityEngine;

namespace SpatialWealth
{
    /// <summary>
    /// Offline AI voice narrator backed by pre-generated Resources/Voice WAV clips.
    /// Speaks the full project overview on launch/demand and reads out asset, chart, budget, and scenario info on click.
    /// </summary>
    public class AiVoiceNarrator : MonoBehaviour
    {
        private AudioSource _voiceSource;
        private readonly Dictionary<string, AudioClip> _clipCache = new();
        private float _captionClearTime;

        public bool VoiceEnabled { get; private set; } = true;
        public bool IsSpeaking => _voiceSource != null && _voiceSource.isPlaying;

        public event Action<string, bool> CaptionUpdated;

        private void Awake()
        {
            _voiceSource = gameObject.AddComponent<AudioSource>();
            _voiceSource.spatialBlend = 0f;
            _voiceSource.playOnAwake = false;
            _voiceSource.volume = 0.94f;
        }

        private void Update()
        {
            if (_captionClearTime > 0f && Time.time >= _captionClearTime && !IsSpeaking)
            {
                _captionClearTime = 0f;
                CaptionUpdated?.Invoke("CLICK ANY PLANET OR THE CENTER CORE FOR AI VOICE INFO", false);
            }
        }

        public void ToggleVoice()
        {
            VoiceEnabled = !VoiceEnabled;
            if (!VoiceEnabled)
            {
                StopSpeaking();
                CaptionUpdated?.Invoke("AI VOICE MUTED", false);
            }
            else
            {
                CaptionUpdated?.Invoke("AI VOICE ENABLED — CLICK ANY PLANET OR 'AI GUIDE'", false);
            }
        }

        public void StopSpeaking()
        {
            if (_voiceSource != null && _voiceSource.isPlaying)
            {
                _voiceSource.Stop();
            }
        }

        public void PlayWelcomeTour()
        {
            PlayClip(
                "welcome_tour",
                "AI GUIDE: Welcome to Spatial Wealth — $355,000 net worth core, 5 scaled asset planets, live P&L/volatility shaders, 3D charts & budgets."
            );
        }

        public void SpeakAsset(AssetClassData asset, MarketScenario scenario, bool budgetMode)
        {
            if (asset == null) return;
            if (budgetMode)
            {
                float ratio = asset.monthlyBudgetTarget > 0f ? (asset.monthlyActual / asset.monthlyBudgetTarget) * 100f : 0f;
                PlayClip(
                    $"budget_{asset.id}",
                    $"AI VOICE: {asset.name} monthly budget — ${asset.monthlyActual:N0} / ${asset.monthlyBudgetTarget:N0} ({ratio:0}%)"
                );
                return;
            }

            string scKey = scenario switch
            {
                MarketScenario.BullRally => "bull",
                MarketScenario.HighVolatilityDip => "dip",
                _ => "neutral"
            };
            string sign = asset.gainLossPercent >= 0f ? "+" : "";
            PlayClip(
                $"asset_{asset.id}_{scKey}",
                $"AI VOICE: {asset.name} — ${asset.currentValue:N0} ({asset.allocationPercent:0.1}% share, {sign}{asset.gainLossPercent:0.1}% return)"
            );
        }

        public void SpeakScenario(MarketScenario scenario, float totalNetWorth)
        {
            string key = scenario switch
            {
                MarketScenario.BullRally => "scenario_bull",
                MarketScenario.HighVolatilityDip => "scenario_dip",
                _ => "scenario_neutral"
            };
            string label = scenario switch
            {
                MarketScenario.BullRally => "Bull Rally (+18% Equities)",
                MarketScenario.HighVolatilityDip => "High Volatility Dip",
                _ => "Neutral Baseline"
            };
            PlayClip(key, $"AI VOICE: {label} active — Total Net Worth ${totalNetWorth:N0}");
        }

        public void SpeakTimeframe(TimeframeRange tf)
        {
            string key = tf switch
            {
                TimeframeRange.ThreeMonths => "tf_3m",
                TimeframeRange.SixMonths => "tf_6m",
                _ => "tf_1y"
            };
            string label = tf switch
            {
                TimeframeRange.ThreeMonths => "3-Month",
                TimeframeRange.SixMonths => "6-Month",
                _ => "1-Year"
            };
            PlayClip(key, $"AI VOICE: Displaying {label} 3D performance spline.");
        }

        public void SpeakBudgetToggle(bool enabled)
        {
            PlayClip(
                enabled ? "budget_on" : "budget_off",
                enabled
                    ? "AI VOICE: Budget View enabled — showing monthly spend vs targets."
                    : "AI VOICE: Portfolio View restored — showing valuations & returns."
            );
        }

        public void SpeakOrbitToggle(bool paused)
        {
            PlayClip(
                paused ? "orbit_pause" : "orbit_resume",
                paused ? "AI VOICE: Planetary orbits paused for inspection." : "AI VOICE: Planetary orbits resumed."
            );
        }

        private void PlayClip(string clipKey, string caption)
        {
            CaptionUpdated?.Invoke(caption, VoiceEnabled);
            if (!VoiceEnabled || _voiceSource == null) return;

            if (!_clipCache.TryGetValue(clipKey, out var clip) || clip == null)
            {
                clip = Resources.Load<AudioClip>($"Voice/{clipKey}");
                if (clip != null) _clipCache[clipKey] = clip;
            }

            if (clip != null)
            {
                _voiceSource.Stop();
                _voiceSource.clip = clip;
                _voiceSource.Play();
                _captionClearTime = Time.time + clip.length + 0.6f;
            }
        }
    }
}
