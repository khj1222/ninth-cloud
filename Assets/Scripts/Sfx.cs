using UnityEngine;

namespace NinthCloud
{
    /// Tiny synthesized sound effects, generated at start-up (no audio files, nothing licensed).
    public static class Sfx
    {
        public static AudioClip Hit, Boom, Break, Fix, Alarm, Win, Lose;
        static AudioSource _src;
        static float _lastHit;
        const int Rate = 44100;

        public static void Init(GameObject host, bool enabled)
        {
            if (!enabled) return;
            _src = host.AddComponent<AudioSource>();
            _src.playOnAwake = false;
            Hit = Make("hit", 0.06f, t => Noise() * Env(t, 0.06f, 0.002f) * 0.6f + Sq(t, 520f) * Env(t, 0.04f, 0.001f) * 0.3f);
            Boom = Make("boom", 0.5f, t => (Mathf.Sin(2 * Mathf.PI * Mathf.Lerp(140f, 40f, t / 0.5f) * t) * 0.8f + Noise() * 0.4f) * Env(t, 0.5f, 0.005f));
            Break = Make("break", 0.35f, t => Noise() * Env(t, 0.35f, 0.003f) * 0.8f + Mathf.Sin(2 * Mathf.PI * 70f * t) * Env(t, 0.3f, 0.003f) * 0.6f);
            Fix = Make("fix", 0.22f, t => Sq(t, t < 0.11f ? 660f : 990f) * Env(t, 0.22f, 0.004f) * 0.25f);
            Alarm = Make("alarm", 0.9f, t => Sq(t, Mathf.Repeat(t, 0.3f) < 0.15f ? 880f : 660f) * Env(t, 0.9f, 0.01f) * 0.25f);
            Win = Make("win", 0.8f, t => Sq(t, t < 0.2f ? 523f : t < 0.4f ? 659f : 784f) * Env(t, 0.8f, 0.01f) * 0.25f);
            Lose = Make("lose", 0.9f, t => Sq(t, Mathf.Lerp(330f, 110f, t / 0.9f)) * Env(t, 0.9f, 0.01f) * 0.25f);
        }

        public static void Play(AudioClip c, float vol)
        {
            if (_src == null || c == null) return;
            if (c == Hit)
            {
                if (Time.unscaledTime - _lastHit < 0.07f) return; // don't machine-gun
                _lastHit = Time.unscaledTime;
                _src.pitch = Random.Range(0.9f, 1.15f);
            }
            else _src.pitch = 1f;
            _src.PlayOneShot(c, vol);
        }

        static AudioClip Make(string name, float len, System.Func<float, float> f)
        {
            int n = Mathf.CeilToInt(len * Rate);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(f(i / (float)Rate), -1f, 1f);
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static float Env(float t, float len, float attack) => t < attack ? t / attack : Mathf.Clamp01(1f - (t - attack) / (len - attack));
        static float Sq(float t, float f) => Mathf.Repeat(t * f, 1f) < 0.5f ? 1f : -1f;
        static readonly System.Random R = new System.Random(7);
        static float Noise() => (float)(R.NextDouble() * 2 - 1);
    }
}
