using UnityEngine;

namespace SpatialWealth
{
    /// <summary>
    /// Procedural PCM synthesizer providing spatial hover ticks, selection chords, UI clicks, and a subtle ambient bed.
    /// </summary>
    public class SpatialAudioSynth : MonoBehaviour
    {
        private AudioSource _uiSource;
        private AudioSource _ambientSource;
        private AudioClip _hoverClip;
        private AudioClip _selectClip;
        private AudioClip _clickClip;
        private AudioClip _ambientClip;

        public bool IsMuted { get; private set; }

        private void Awake()
        {
            _uiSource = gameObject.AddComponent<AudioSource>();
            _uiSource.spatialBlend = 0f;
            _uiSource.playOnAwake = false;
            _uiSource.volume = 0.45f;

            _ambientSource = gameObject.AddComponent<AudioSource>();
            _ambientSource.spatialBlend = 0f;
            _ambientSource.loop = true;
            _ambientSource.volume = 0.14f;

            BuildClips();
            _ambientSource.clip = _ambientClip;
            _ambientSource.Play();
        }

        public void ToggleMute()
        {
            IsMuted = !IsMuted;
            _uiSource.mute = IsMuted;
            _ambientSource.mute = IsMuted;
        }

        public void PlayHover(Vector3 worldPos)
        {
            if (IsMuted || _hoverClip == null) return;
            _uiSource.pitch = Random.Range(0.95f, 1.07f);
            _uiSource.PlayOneShot(_hoverClip, 0.35f);
        }

        public void PlaySelect()
        {
            if (IsMuted || _selectClip == null) return;
            _uiSource.pitch = 1f;
            _uiSource.PlayOneShot(_selectClip, 0.55f);
        }

        public void PlayClick()
        {
            if (IsMuted || _clickClip == null) return;
            _uiSource.pitch = Random.Range(0.96f, 1.04f);
            _uiSource.PlayOneShot(_clickClip, 0.4f);
        }

        private void BuildClips()
        {
            const int sr = 44100;
            _hoverClip = CreateSweepClip("SW_Hover", sr, 0.085f, 740f, 1110f, 0.30f);
            _selectClip = CreateTriadClip("SW_Select", sr, new[] { 523.25f, 659.25f, 783.99f }, 0.36f, 0.28f);
            _clickClip = CreateSweepClip("SW_Click", sr, 0.045f, 920f, 520f, 0.25f);
            _ambientClip = CreateAmbientBed("SW_Ambient", sr, 4.0f, 0.15f);
        }

        private static AudioClip CreateSweepClip(string name, int sr, float duration, float fStart, float fEnd, float amp)
        {
            int count = Mathf.CeilToInt(sr * duration);
            float[] samples = new float[count];
            float phase = 0f;
            int fadeSamples = Mathf.Min(count / 4, Mathf.RoundToInt(sr * 0.005f));

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / count;
                float freq = Mathf.Lerp(fStart, fEnd, t);
                phase += (2f * Mathf.PI * freq) / sr;
                float env = (1f - t) * (1f - t);
                if (i < fadeSamples) env *= (float)i / fadeSamples;
                if (i > count - fadeSamples) env *= (float)(count - i) / fadeSamples;
                samples[i] = Mathf.Sin(phase) * env * amp;
            }

            var clip = AudioClip.Create(name, count, 1, sr, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip CreateTriadClip(string name, int sr, float[] freqs, float duration, float amp)
        {
            int count = Mathf.CeilToInt(sr * duration);
            float[] samples = new float[count];
            int fadeSamples = Mathf.RoundToInt(sr * 0.006f);
            float step = duration / (freqs.Length + 1.2f);

            for (int n = 0; n < freqs.Length; n++)
            {
                int startIdx = Mathf.RoundToInt(n * step * sr);
                float phase = 0f;
                for (int i = startIdx; i < count; i++)
                {
                    float localT = (float)(i - startIdx) / Mathf.Max(1, count - startIdx);
                    phase += (2f * Mathf.PI * freqs[n]) / sr;
                    float env = Mathf.Exp(-localT * 3.5f);
                    if (i - startIdx < fadeSamples) env *= (float)(i - startIdx) / fadeSamples;
                    if (i > count - fadeSamples) env *= (float)(count - i) / fadeSamples;
                    samples[i] += Mathf.Sin(phase) * env * (amp / freqs.Length);
                }
            }

            var clip = AudioClip.Create(name, count, 1, sr, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip CreateAmbientBed(string name, int sr, float duration, float amp)
        {
            int count = Mathf.CeilToInt(sr * duration);
            float[] samples = new float[count];
            // Seamless integer-cycle harmonics + warm low-passed swell
            float f1 = 55f;
            float f2 = 110f;
            float f3 = 165f;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sr;
                float mod = 0.65f + 0.35f * Mathf.Sin(2f * Mathf.PI * (t / duration));
                float s = Mathf.Sin(2f * Mathf.PI * f1 * t) * 0.50f
                        + Mathf.Sin(2f * Mathf.PI * f2 * t) * 0.30f
                        + Mathf.Sin(2f * Mathf.PI * f3 * t) * 0.15f;
                samples[i] = s * mod * amp;
            }

            var clip = AudioClip.Create(name, count, 1, sr, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
