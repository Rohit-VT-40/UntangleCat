using UnityEngine;
using UntangleCat.Core;
using UntangleCat.Data;

namespace UntangleCat.Audio
{
    /// <summary>
    /// Synthesizes cozy UI, pop, buzz, and victory audio clips at runtime with zero external clip dependencies.
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        private const int SampleRate = 44100;

        private GameSettings _settings;
        private AudioSource _sfxSource;
        private AudioClip _popClip;
        private AudioClip _buzzClip;
        private AudioClip _clickClip;
        private AudioClip _winClip;
        private AudioClip _failClip;

        private int _comboCount;

        private float MasterVolume => _settings != null ? _settings.masterSfxVolume : 1f;

        public void Initialize(GameSettings settings = null)
        {
            _settings = settings;
            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.spatialBlend = 0f;

            _popClip = BuildPopClip();
            _buzzClip = BuildBuzzClip();
            _clickClip = BuildClickClip();
            _winClip = BuildWinClip();
            _failClip = BuildFailClip();
        }

        public void ResetCombo() => _comboCount = 0;

        public void PlayValidClear()
        {
            if (!ProgressService.SoundEnabled || _popClip == null) return;
            _sfxSource.pitch = Mathf.Clamp(1.0f + _comboCount * 0.05f, 1.0f, 1.40f);
            float vol = _settings != null ? _settings.clearSfxVolume : 0.72f;
            _sfxSource.PlayOneShot(_popClip, vol * MasterVolume);
            _comboCount++;
        }

        public void PlayBlockedBuzz()
        {
            _comboCount = 0;
            if (!ProgressService.SoundEnabled || _buzzClip == null) return;
            _sfxSource.pitch = 1.0f;
            float vol = _settings != null ? _settings.blockedSfxVolume : 0.55f;
            _sfxSource.PlayOneShot(_buzzClip, vol * MasterVolume);
        }

        public void PlayButtonClick()
        {
            if (!ProgressService.SoundEnabled || _clickClip == null) return;
            _sfxSource.pitch = Random.Range(0.96f, 1.05f);
            float vol = _settings != null ? _settings.clickSfxVolume : 0.45f;
            _sfxSource.PlayOneShot(_clickClip, vol * MasterVolume);
        }

        public void PlayStageWin()
        {
            _comboCount = 0;
            if (!ProgressService.SoundEnabled || _winClip == null) return;
            _sfxSource.pitch = 1.0f;
            float vol = _settings != null ? _settings.winSfxVolume : 0.75f;
            _sfxSource.PlayOneShot(_winClip, vol * MasterVolume);
        }

        public void PlayStarPop(int starIndex)
        {
            if (!ProgressService.SoundEnabled || _popClip == null) return;
            _sfxSource.pitch = 1.05f + Mathf.Clamp(starIndex, 0, 2) * 0.14f;
            float vol = _settings != null ? _settings.starSfxVolume : 0.58f;
            _sfxSource.PlayOneShot(_popClip, vol * MasterVolume);
        }

        public void PlayOutOfLives()
        {
            _comboCount = 0;
            if (!ProgressService.SoundEnabled || _failClip == null) return;
            _sfxSource.pitch = 1.0f;
            float vol = _settings != null ? _settings.failSfxVolume : 0.60f;
            _sfxSource.PlayOneShot(_failClip, vol * MasterVolume);
        }

        private static AudioClip BuildPopClip()
        {
            float duration = 0.22f;
            int samples = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[samples];

            float phase = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float u = t / duration;
                // Cute two-step upward bubble-chime
                float freq = u < 0.38f ? Mathf.Lerp(460f, 760f, u / 0.38f) : Mathf.Lerp(860f, 1140f, (u - 0.38f) / 0.62f);
                phase += (2f * Mathf.PI * freq) / SampleRate;
                float env = Mathf.Sin(Mathf.Min(1f, u * 12f) * Mathf.PI * 0.5f) * Mathf.Exp(-u * 5.5f);
                data[i] = (Mathf.Sin(phase) * 0.75f + Mathf.Sin(phase * 2f) * 0.18f) * env;
            }

            var clip = AudioClip.Create("SFX_Pop", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildBuzzClip()
        {
            float duration = 0.24f;
            int samples = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[samples];

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float u = t / duration;
                // Soft double thud
                float pulse = u < 0.45f
                    ? Mathf.Exp(-u * 16f)
                    : (u > 0.50f ? Mathf.Exp(-(u - 0.50f) * 16f) : 0f);
                float tone = Mathf.Sin(2f * Mathf.PI * 165f * t) * 0.65f + Mathf.Sin(2f * Mathf.PI * 112f * t) * 0.35f;
                data[i] = tone * pulse * 0.75f;
            }

            var clip = AudioClip.Create("SFX_Buzz", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildClickClip()
        {
            float duration = 0.06f;
            int samples = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[samples];

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float u = t / duration;
                float env = Mathf.Exp(-u * 22f);
                data[i] = Mathf.Sin(2f * Mathf.PI * 680f * t) * env * 0.6f;
            }

            var clip = AudioClip.Create("SFX_Click", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildWinClip()
        {
            float duration = 0.62f;
            int samples = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[samples];
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.50f }; // C5 E5 G5 C6

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float sample = 0f;
                for (int n = 0; n < notes.Length; n++)
                {
                    float start = n * 0.095f;
                    if (t < start) continue;
                    float lt = t - start;
                    float env = Mathf.Min(1f, lt * 60f) * Mathf.Exp(-lt * 6.5f);
                    sample += (Mathf.Sin(2f * Mathf.PI * notes[n] * lt) * 0.7f +
                               Mathf.Sin(2f * Mathf.PI * notes[n] * 2f * lt) * 0.2f) * env;
                }
                data[i] = Mathf.Clamp(sample * 0.45f, -0.95f, 0.95f);
            }

            var clip = AudioClip.Create("SFX_Win", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildFailClip()
        {
            float duration = 0.48f;
            int samples = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[samples];
            float[] notes = { 329.63f, 261.63f }; // E4 -> C4

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float sample = 0f;
                for (int n = 0; n < notes.Length; n++)
                {
                    float start = n * 0.18f;
                    if (t < start) continue;
                    float lt = t - start;
                    float env = Mathf.Min(1f, lt * 40f) * Mathf.Exp(-lt * 7.0f);
                    sample += Mathf.Sin(2f * Mathf.PI * notes[n] * lt) * env;
                }
                data[i] = Mathf.Clamp(sample * 0.55f, -0.95f, 0.95f);
            }

            var clip = AudioClip.Create("SFX_Fail", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
