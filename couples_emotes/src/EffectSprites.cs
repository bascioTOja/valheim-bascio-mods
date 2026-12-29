using System;
using UnityEngine;

namespace CouplesEmotes
{
    /// <summary>Small sprites generated in code, so the mod ships no image files.</summary>
    internal static class EffectSprites
    {
        private const int Size = 64;
        private static Sprite _heart, _petal, _glow;
        private static Material _material;

        internal static Sprite Heart => _heart != null ? _heart : _heart = Draw((x, y) =>
        {
            // Heart curve (x^2 + y^2 - 1)^3 - x^2 y^3 <= 0, sampled with 4x supersampling for soft edges.
            int inside = Coverage(x, y, 0.45f, (fx, fy) =>
            {
                float a = fx * fx + fy * fy - 1f;
                return a * a * a - fx * fx * fy * fy * fy <= 0f;
            });
            float shade = 0.8f + 0.2f * (y / (float)Size);
            return new Color32((byte)(235 * shade), (byte)(40 * shade), (byte)(80 * shade), (byte)(inside * 255 / 4));
        });

        /// <summary>A rose petal: narrow at the bottom, wide at the top, lighter towards the edge.</summary>
        internal static Sprite Petal => _petal != null ? _petal : _petal = Draw((x, y) =>
        {
            int inside = Coverage(x, y, 0.5f, (fx, fy) =>
            {
                float half = 0.85f * Mathf.Sqrt(Mathf.Max(0f, 1f - fy * fy)) * (0.62f + 0.38f * fy);
                return Mathf.Abs(fx) <= half;
            });
            float shade = 0.7f + 0.3f * (y / (float)Size);
            return new Color32((byte)(225 * shade), (byte)(45 * shade), (byte)(80 * shade), (byte)(inside * 255 / 4));
        });

        /// <summary>A bright point in a soft halo; white, coloured by the renderer.</summary>
        internal static Sprite Glow => _glow != null ? _glow : _glow = Draw((x, y) =>
        {
            float dx = (x + 0.5f) / Size * 2f - 1f, dy = (y + 0.5f) / Size * 2f - 1f;
            float d = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
            float alpha = Mathf.Clamp01(d * d * 0.55f + Mathf.Clamp01((d - 0.72f) * 6f));
            return new Color32(255, 255, 255, (byte)(255 * alpha));
        });

        /// <summary>How many of the pixel's 4 samples are inside a shape drawn in about -1.3..1.3.</summary>
        private static int Coverage(int x, int y, float centerY, Func<float, float, bool> inside)
        {
            int count = 0;
            for (int sy = 0; sy < 2; sy++)
            for (int sx = 0; sx < 2; sx++)
            {
                float fx = ((x + 0.25f + sx * 0.5f) / Size - 0.5f) * 2.6f;
                float fy = ((y + 0.25f + sy * 0.5f) / Size - centerY) * 2.6f;
                if (inside(fx, fy)) count++;
            }
            return count;
        }

        private static Sprite Draw(Func<int, int, Color32> pixel)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                px[y * Size + x] = pixel(x, y);
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), Size);
        }

        internal static SpriteRenderer Create(string name, Transform parent, Vector3 position, Sprite sprite)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, true);
            go.transform.position = position;
            go.transform.localScale = Vector3.zero; // the effect sets the size, before or in its next Update
            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = sprite;
            if (_material == null)
            {
                var shader = Shader.Find("Sprites/Default");
                if (shader != null) _material = new Material(shader);
                else Plugin.Log.LogWarning("Shader 'Sprites/Default' not found, effects use the default sprite material");
            }
            if (_material != null) r.sharedMaterial = _material;
            return r;
        }
    }
}
