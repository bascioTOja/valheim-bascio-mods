using System.Collections.Generic;
using UnityEngine;

namespace CouplesEmotes
{
    /// <summary>
    /// Small floating hearts, drawn as camera-facing sprites. The heart texture is generated in code, so the mod
    /// ships no image files and needs no asset bundle for this effect.
    /// </summary>
    public class HeartsEffect : MonoBehaviour
    {
        public Transform Follow;
        public Vector3 LocalOffset;
        public float SpawnInterval = 0.28f;
        public float Spread = 0.15f;

        private static Sprite _sprite;
        private static Material _material;
        private readonly List<Heart> _hearts = new List<Heart>();
        private float _next;
        private bool _emitting = true;
        private float _emitUntil = float.PositiveInfinity;

        // Effects started by Play, one per player.
        private static readonly Dictionary<Transform, HeartsEffect> Timed = new Dictionary<Transform, HeartsEffect>();

        private class Heart
        {
            public Transform T;
            public SpriteRenderer R;
            public Vector3 Vel;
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

        private void OnDestroy()
        {
            // Follow may already be destroyed, but it is still the key.
            if (!ReferenceEquals(Follow, null) && Timed.TryGetValue(Follow, out var fx) && ReferenceEquals(fx, this)) Timed.Remove(Follow);
        }

        private static void EnsureAssets()
        {
            if (_sprite != null) return;
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                // Heart curve (x^2 + y^2 - 1)^3 - x^2 y^3 <= 0, sampled with 4x supersampling for soft edges.
                int inside = 0;
                for (int sy = 0; sy < 2; sy++)
                for (int sx = 0; sx < 2; sx++)
                {
                    float fx = ((x + 0.25f + sx * 0.5f) / n - 0.5f) * 2.6f;
                    float fy = ((y + 0.25f + sy * 0.5f) / n - 0.45f) * 2.6f;
                    float a = fx * fx + fy * fy - 1f;
                    if (a * a * a - fx * fx * fy * fy * fy <= 0f) inside++;
                }
                float shade = 0.8f + 0.2f * (y / (float)n);
                px[y * n + x] = new Color32((byte)(235 * shade), (byte)(40 * shade), (byte)(80 * shade), (byte)(inside * 255 / 4));
            }
            tex.SetPixels32(px);
            tex.Apply();
            _sprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
            var shader = Shader.Find("Sprites/Default");
            if (shader != null) _material = new Material(shader);
            else Plugin.Log.LogWarning("Shader 'Sprites/Default' not found, hearts use the default sprite material");
        }

        private void Update()
        {
            if (Follow == null || Time.time >= _emitUntil) _emitting = false;
            if (Follow != null) transform.position = Follow.TransformPoint(LocalOffset);

            if (_emitting && Time.time >= _next)
            {
                _next = Time.time + SpawnInterval;
                Spawn();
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
                h.T.position += h.Vel * Time.deltaTime + Vector3.right * (Mathf.Sin(h.Phase + h.Age * 4f) * 0.002f);
                float grow = Mathf.Clamp01(h.Age / 0.25f);
                h.T.localScale = Vector3.one * h.Size * grow;
                var c = h.R.color; c.a = 1f - k * k; h.R.color = c;
                if (cam != null) h.T.rotation = cam.transform.rotation;
            }
            if (!_emitting && _hearts.Count == 0) Destroy(gameObject);
        }

        private void Spawn()
        {
            EnsureAssets();
            var go = new GameObject("Heart");
            go.transform.SetParent(transform, true);
            go.transform.position = transform.position + new Vector3(Random.Range(-Spread, Spread), Random.Range(-0.05f, 0.1f), Random.Range(-Spread, Spread));
            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = _sprite;
            if (_material != null) r.sharedMaterial = _material;
            _hearts.Add(new Heart
            {
                T = go.transform, R = r,
                Vel = new Vector3(Random.Range(-0.05f, 0.05f), Random.Range(0.35f, 0.55f), Random.Range(-0.05f, 0.05f)),
                Life = Random.Range(1.2f, 1.8f), Size = Random.Range(0.12f, 0.2f), Phase = Random.value * 6f,
            });
        }
    }
}
