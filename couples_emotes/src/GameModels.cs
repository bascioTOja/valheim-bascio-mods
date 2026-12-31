using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CouplesEmotes
{
    /// <summary>
    /// Shows the model of a game item. Only the mesh and the materials are used, on new plain objects: an instance of the item's
    /// prefab would carry a ZNetView and create a real item in the world.
    /// </summary>
    internal static class GameModels
    {
        private struct Part
        {
            public Mesh Mesh;
            public Material[] Materials;
            public Matrix4x4 ToRoot;
        }

        private static readonly HashSet<string> Logged = new HashSet<string>();
        private static readonly Dictionary<Material, Material> Tinted = new Dictionary<Material, Material>();

        /// <summary>The item's model, centred in a new child of <paramref name="parent"/>, scaled so that its longest side has the
        /// given length and turned so that the thicker end (fletching) of <paramref name="axis"/>, a direction in the item's
        /// own model, points to <paramref name="thickEnd"/>.
        /// <paramref name="glow"/> is light of its own, so that the model does not disappear in the shade.
        /// Null if the game has no such model.</summary>
        internal static Transform Create(string item, float length, Vector3 axis, Vector3 thickEnd, Color tint, Color glow, Transform parent)
        {
            var parts = Collect(item);
            if (parts.Count == 0)
            {
                if (Logged.Add(item)) Plugin.Log.LogWarning($"The game has no model '{item}', a heart is shown instead");
                return null;
            }

            Bounds bounds = Measure(parts);
            axis = ThickEnd(parts, bounds, axis, out string note);
            float longest = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z, 0.001f);
            float scale = length / longest;
            Quaternion turn = Quaternion.FromToRotation(axis, thickEnd);
            if (Logged.Add(item)) Plugin.Debug($"Model {item}: {parts.Count} part(s), size {bounds.size.ToString("0.000")}, thick end {axis} ({note}), scale {scale:0.00}, shader(s) {string.Join(", ", parts.ConvertAll(Shaders))}");

            var root = new GameObject("Model").transform;
            root.SetParent(parent, false);
            var inner = new GameObject("Inner").transform;
            inner.SetParent(root, false);
            inner.localRotation = turn;
            inner.localScale = Vector3.one * scale;
            inner.localPosition = -(turn * (bounds.center * scale));
            AddParts(parts, inner, tint, glow);
            return root;
        }

        /// <summary>The item's model where the game puts it when it is held in this hand, in the size of the game.</summary>
        internal static Transform CreateInHand(string item, Transform hand, Color tint, Color glow)
        {
            var parts = hand != null ? Collect(item, "attach") : new List<Part>();
            if (parts.Count == 0)
            {
                if (Logged.Add(item)) Plugin.Log.LogWarning($"The game has no model '{item}' for the hand");
                return null;
            }
            var root = new GameObject("CouplesEmotes_InHand").transform;
            root.SetParent(hand, false);
            AddParts(parts, root, tint, glow);
            return root;
        }

        private static void AddParts(List<Part> parts, Transform parent, Color tint, Color glow)
        {
            foreach (var part in parts)
            {
                var go = new GameObject("Part");
                go.transform.SetParent(parent, false);
                go.transform.localPosition = part.ToRoot.GetColumn(3);
                go.transform.localRotation = part.ToRoot.rotation;
                go.transform.localScale = part.ToRoot.lossyScale;
                go.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.sharedMaterials = System.Array.ConvertAll(part.Materials, m => Tint(m, tint, glow));
            }
        }

        /// <summary>With <paramref name="child"/> only the parts in this child of the item, relative to it.</summary>
        private static List<Part> Collect(string item, string child = null)
        {
            var parts = new List<Part>();
            var prefab = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(item) : null;
            if (prefab == null && ZNetScene.instance != null) prefab = ZNetScene.instance.GetPrefab(item);
            if (prefab == null) return parts;
            var origin = child == null ? prefab.transform : prefab.transform.Find(child);
            if (origin == null) return parts;

            // Of a model with levels of detail only the finest one.
            var coarse = new HashSet<Renderer>();
            foreach (var group in prefab.GetComponentsInChildren<LODGroup>(true))
            {
                var lods = group.GetLODs();
                for (int i = 1; i < lods.Length; i++) coarse.UnionWith(lods[i].renderers);
                if (lods.Length > 0) coarse.ExceptWith(lods[0].renderers);
            }
            foreach (var r in origin.GetComponentsInChildren<MeshRenderer>(true))
            {
                var filter = r.GetComponent<MeshFilter>();
                if (!r.enabled || coarse.Contains(r) || filter == null || filter.sharedMesh == null || !IsActive(r.transform, prefab.transform)) continue;
                parts.Add(new Part
                {
                    Mesh = filter.sharedMesh, Materials = r.sharedMaterials,
                    ToRoot = origin.worldToLocalMatrix * r.transform.localToWorldMatrix,
                });
            }
            return parts;
        }

        /// <summary>activeInHierarchy is always false inside a prefab.</summary>
        private static bool IsActive(Transform t, Transform root)
        {
            for (; t != null && t != root; t = t.parent)
                if (!t.gameObject.activeSelf) return false;
            return true;
        }

        private static Bounds Measure(List<Part> parts)
        {
            var all = new Bounds();
            for (int i = 0; i < parts.Count; i++)
            {
                Bounds b = parts[i].Mesh.bounds;
                for (int c = 0; c < 8; c++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((c & 1) * 2 - 1, (c & 2) - 1, (c & 4) / 2 - 1));
                    corner = parts[i].ToRoot.MultiplyPoint3x4(corner);
                    if (i == 0 && c == 0) all = new Bounds(corner, Vector3.zero);
                    else all.Encapsulate(corner);
                }
            }
            return all;
        }

        /// <summary>The axis (one of x, y, z), turned towards the thicker end of the model.</summary>
        private static Vector3 ThickEnd(List<Part> parts, Bounds bounds, Vector3 axis, out string note)
        {
            Vector3 size = bounds.size;
            int a = axis.x != 0f ? 0 : axis.y != 0f ? 1 : 2;
            float plus = 0f, minus = 0f;
            foreach (var part in parts)
            {
                if (!part.Mesh.isReadable) { note = "end not measured"; return axis; }
                foreach (var vertex in part.Mesh.vertices)
                {
                    Vector3 v = part.ToRoot.MultiplyPoint3x4(vertex) - bounds.center;
                    float along = v[a] / (size[a] * 0.5f);
                    v[a] = 0f;
                    if (along > 0.6f) plus = Mathf.Max(plus, v.magnitude);
                    else if (along < -0.6f) minus = Mathf.Max(minus, v.magnitude);
                }
            }
            note = $"ends +{plus:0.000} -{minus:0.000}";
            return minus > plus ? -axis : axis;
        }

        private static string Shaders(Part part) => string.Join("+", System.Array.ConvertAll(part.Materials,
            m => m == null ? "none" : m.shader.name + (m.HasProperty("_EmissionColor") ? " (can glow)" : "")));

        /// <summary>A coloured copy, made once; the game's own material stays as it is.</summary>
        private static Material Tint(Material source, Color tint, Color glow)
        {
            if (source == null || !source.HasProperty("_Color")) return source;
            if (Tinted.TryGetValue(source, out var copy) && copy != null) return copy;
            copy = new Material(source);
            copy.color = source.color * tint;
            if (copy.HasProperty("_EmissionColor"))
            {
                copy.EnableKeyword("_EMISSION");
                if (copy.HasProperty("_EmissionMap")) copy.SetTexture("_EmissionMap", copy.mainTexture);
                copy.SetColor("_EmissionColor", glow);
            }
            return Tinted[source] = copy;
        }
    }
}
