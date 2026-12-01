using System;
using System.Collections;
using UnityEngine;

namespace SpatialWealth
{
    /// <summary>
    /// Single-source color palette and unscaled easing helpers for Spatial Wealth.
    /// </summary>
    public static class Palette
    {
        public static readonly Color AbyssBg = Hex("#070B14");
        public static readonly Color SlatePlatform = Hex("#121A2B");
        public static readonly Color HoloGlass = Hex("#162138");
        public static readonly Color HoloBorder = Hex("#2B3F66");
        public static readonly Color PrimaryCyan = Hex("#22D3EE");
        public static readonly Color GainEmerald = Hex("#10B981");
        public static readonly Color LossCoral = Hex("#F43F5E");
        public static readonly Color GoldAmber = Hex("#F59E0B");
        public static readonly Color DebtViolet = Hex("#8B5CF6");
        public static readonly Color TextPrimary = Hex("#F1F5F9");
        public static readonly Color TextMuted = Hex("#94A3B8");
        public static readonly Color KeyLight = Hex("#BFD8FF");
        public static readonly Color AmbientSky = Hex("#182844");
        public static readonly Color AmbientEquator = Hex("#0D1526");
        public static readonly Color AmbientGround = Hex("#060911");

        public static Color Hex(string hex)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out var color))
                return color;
            return PrimaryCyan;
        }
    }

    public static class Ease
    {
        public static float OutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            float inv = 1f - t;
            return 1f - inv * inv * inv;
        }

        public static float OutBack(float t)
        {
            t = Mathf.Clamp01(t);
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        public static IEnumerator Tween(float duration, Action<float> apply, Func<float, float> ease, bool unscaled = true)
        {
            if (duration <= 0.0001f)
            {
                apply?.Invoke(1f);
                yield break;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += unscaled ? Time.unscaledDeltaTime : Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                apply?.Invoke(ease(t));
                yield return null;
            }
            apply?.Invoke(1f);
        }
    }
}
