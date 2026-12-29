using System.Collections.Generic;
using UnityEngine;

namespace CouplesEmotes
{
    /// <summary>
    /// Small floating hearts, drawn as camera-facing sprites (EffectSprites).
    /// </summary>
    public class HeartsEffect : MonoBehaviour
    {
        public Transform Follow;
        public Vector3 LocalOffset;
        public float SpawnInterval = 0.28f;
        public float Spread = 0.15f;

        private readonly List<Heart> _hearts = new List<Heart>();
        private float _next;
        private bool _emitting = true;
        private float _emitUntil = float.PositiveInfinity;
        private const float TrailSpacing = 0.35f;
        private bool _trail;     // hearts stay where they appeared instead of moving with Follow
        private Vector3 _lastInTrail;
        private Vector3 _source; // where new hearts appear

        // Effects started by Play, one per player.
        private static readonly Dictionary<Transform, HeartsEffect> Timed = new Dictionary<Transform, HeartsEffect>();

        private class Heart
        {
            public Transform T;
            public SpriteRenderer R;
            public Vector3 Vel, Kick; // Kick fades out within about half a second
            public float Age, Life, Size, Phase;
        }

        public void StopEmitting() => _emitting = false;

        /// <summary>Starts (or extends) hearts above <paramref name="target"/> for <paramref name="seconds"/>.</summary>
        public static void Play(Transform target, float seconds)
        {
            float until = Time.time + seconds;
            if (Timed.TryGetValue(target, out var fx) && fx != null && fx._emitting)
            {
                fx._emitUntil = Mathf.Max(fx._emitUntil, until);
                return;
            }
            fx = new GameObject("CouplesEmotes_KissHearts").AddComponent<HeartsEffect>();
            fx.Follow = target;
            fx.LocalOffset = new Vector3(0f, 2f, 0f);
            fx.SpawnInterval = 0.22f;
            fx.Spread = 0.2f;
            fx._emitUntil = until;
            Timed[target] = fx;
        }

        /// <summary>Hearts left behind along the way of <paramref name="target"/>, until it is destroyed.</summary>
        internal static void Trail(Transform target)
        {
            var fx = new GameObject("CouplesEmotes_HeartTrail").AddComponent<HeartsEffect>();
            fx.Follow = target;
            fx.Spread = 0.05f;
            fx._trail = true;
            fx._lastInTrail = target.position;
        }

        /// <summary>Hearts that burst out of one point.</summary>
        internal static void Burst(Vector3 position, int count)
        {
            var fx = new GameObject("CouplesEmotes_HeartBurst").AddComponent<HeartsEffect>();
            fx.transform.position = fx._source = position;
            fx._emitting = false;
            fx.Spread = 0.05f;
            for (int i = 0; i < count; i++) fx.Spawn(Random.onUnitSphere * Random.Range(1.5f, 3f));
        }

        private void OnDestroy()
        {
            // Follow may already be destroyed, but it is still the key.
            if (!ReferenceEquals(Follow, null) && Timed.TryGetValue(Follow, out var fx) && ReferenceEquals(fx, this)) Timed.Remove(Follow);
        }

        private void Update()
        {
            if (Follow == null || Time.time >= _emitUntil) _emitting = false;
            if (Follow != null)
            {
                _source = Follow.TransformPoint(LocalOffset);
                if (!_trail) transform.position = _source;
            }

            if (_emitting && _trail)
            {
                // By distance, so that the trail looks the same at any frame rate.
                for (int i = 0; i < 20 && Vector3.Distance(_lastInTrail, _source) >= TrailSpacing; i++)
                {
                    Vector3 now = _source;
                    _source = _lastInTrail = Vector3.MoveTowards(_lastInTrail, now, TrailSpacing);
                    Spawn(Vector3.zero);
                    _source = now;
                }
            }
            else if (_emitting && Time.time >= _next)
            {
                _next = Time.time + SpawnInterval;
                Spawn(Vector3.zero);
            }

            var cam = Camera.main;
            for (int i = _hearts.Count - 1; i >= 0; i--)
            {
                var h = _hearts[i];
                h.Age += Time.deltaTime;
                if (h.Age >= h.Life || h.T == null)
                {
                    if (h.T != null) Destroy(h.T.gameObject);
                    _hearts.RemoveAt(i);
                    continue;
                }
                float k = h.Age / h.Life;
                h.T.position += (h.Vel + h.Kick * Mathf.Exp(-4f * h.Age)) * Time.deltaTime + Vector3.right * (Mathf.Sin(h.Phase + h.Age * 4f) * 0.002f);
                float grow = Mathf.Clamp01(h.Age / 0.25f);
                h.T.localScale = Vector3.one * h.Size * grow;
                var c = h.R.color; c.a = 1f - k * k; h.R.color = c;
                if (cam != null) h.T.rotation = cam.transform.rotation;
            }
            if (!_emitting && _hearts.Count == 0) Destroy(gameObject);
        }

        private void Spawn(Vector3 kick)
        {
            Vector3 offset = new Vector3(Random.Range(-Spread, Spread), Random.Range(-0.05f, 0.1f), Random.Range(-Spread, Spread));
            var r = EffectSprites.Create("Heart", transform, _source + offset, EffectSprites.Heart);
            _hearts.Add(new Heart
            {
                T = r.transform, R = r, Kick = kick,
                Vel = new Vector3(Random.Range(-0.05f, 0.05f), Random.Range(0.35f, 0.55f), Random.Range(-0.05f, 0.05f)),
                Life = Random.Range(1.2f, 1.8f), Size = Random.Range(0.12f, 0.2f), Phase = Random.value * 6f,
            });
        }
    }
}
