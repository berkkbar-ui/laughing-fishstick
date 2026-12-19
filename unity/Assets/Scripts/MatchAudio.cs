#if FOOTBALL_READY
using UnityEngine;

namespace FootballSim.Unity
{
    [RequireComponent(typeof(AudioSource))]
    public sealed class MatchAudio : MonoBehaviour
    {
        AudioSource source;
        AudioClip boot, whistle, roar;
        public event System.Action<Touch> Contact;
        void Awake()
        {
            source = GetComponent<AudioSource>();
            boot = Make("Leather", .14f, 108, .4f);
            whistle = Make("Whistle", .65f, 1940, .02f);
            roar = Make("Terrace", 2.6f, 0, 1);
        }

        static AudioClip Make(string name, float duration, float hz, float noise)
        {
            var rng = new System.Random(64);
            var samples = new float[(int)(24000 * duration)];
            float filtered = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / 24000f, u = t / duration;
                filtered = Mathf.Lerp(filtered, (float)rng.NextDouble() * 2 - 1, .16f);
                samples[i] = (filtered * noise + (1 - noise) * Mathf.Sin(6.283f * hz * t + Mathf.Sin(t * 56))) * Mathf.Min(1, t * 190) * Mathf.Pow(1 - u, hz > 1000 ? .4f : 2);
            }

            var clip = AudioClip.Create(name, samples.Length, 1, 24000, false);
            clip.SetData(samples, 0);
            return clip;
        }

        public void Play(Match m, Phase old, int goals)
        {
            if (goals < m.Teams[0].Goals + m.Teams[1].Goals)
                source.PlayOneShot(roar);
            if (old != m.State && (m.State == Phase.Play || m.State == Phase.Interval || m.State == Phase.Finished))
                source.PlayOneShot(whistle, .13f);
            var p = m.Players[m.Last];
            if (p.LastAction != m.Tick)
                return;
            Contact?.Invoke(p.Contact);
            source.PlayOneShot(boot, p.Contact == Touch.Control ? .045f : .38f);
        }
    }
}
#endif
