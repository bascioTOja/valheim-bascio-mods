using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace CouplesEmotes.Animation
{
    /// <summary>
    /// Draws both characters playing the built clips, placed as in the mod, without the game. One PNG per emote:
    /// rows = moments (see Moments), columns = from the side, from behind A, from behind B, from above, close-up of the heads.
    /// </summary>
    static class PosePreview
    {
        const int Cell = 420;
        /// <summary>Phase and time (0..1 of its length) of each row.</summary>
        static readonly (string phase, float at)[] Moments = { ("in", 0f), ("in", 0.5f), ("loop", 0f), ("loop", 0.5f), ("out", 0.5f), ("out", 1f) };

        [MenuItem("Couples Emotes/Render Preview", priority = 3)]
        public static void RenderAll()
        {
            foreach (string id in PoseFile.AllIds())
            {
                try { Debug.Log("Couples Emotes: preview " + Render(id)); }
                catch (Exception e) { Debug.LogError($"Couples Emotes: {id}: {e.Message}"); }
            }
        }

        /// <summary>Returns the path of the written PNG.</summary>
        public static string Render(string id)
        {
            var file = PoseFile.Load(id);
            var (a, b) = ValheimRig.CreatePair();
            var preview = new PreviewRenderUtility();
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            var groundMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.45f, 0.5f, 0.42f) };
            const int columns = 5;
            var sheet = new Texture2D(Cell * columns, Cell * Moments.Length, TextureFormat.RGB24, false);
            try
            {
                ValheimRig.Place(a, file.roles["A"]);
                ValheimRig.Place(b, file.roles["B"]);
                preview.lights[0].transform.rotation = Quaternion.Euler(45f, 60f, 0f);
                preview.lights[0].intensity = 1.2f;
                preview.lights[1].transform.rotation = Quaternion.Euler(30f, -120f, 0f);
                preview.lights[1].intensity = 0.7f;
                preview.ambientColor = new Color(0.35f, 0.35f, 0.35f);
                preview.camera.nearClipPlane = 0.05f;
                preview.camera.farClipPlane = 30f;
                preview.camera.fieldOfView = 30f;
                preview.camera.clearFlags = CameraClearFlags.SolidColor;
                preview.camera.backgroundColor = new Color(0.75f, 0.8f, 0.85f);
                var groundMesh = ground.GetComponent<MeshFilter>().sharedMesh;

                for (int row = 0; row < Moments.Length; row++)
                {
                    Pose(a, file, "A", Moments[row]);
                    Pose(b, file, "B", Moments[row]);
                    Vector3 heads = (Head(a) + Head(b)) * 0.5f;
                    float headDistance = Mathf.Max(1.7f, Vector3.Distance(Head(a), Head(b)) * 2.5f); // keeps both heads in view
                    var bounds = BodyBounds(a);
                    bounds.Encapsulate(BodyBounds(b));
                    Vector3 c = bounds.center;
                    float d = Mathf.Max(1f, bounds.extents.magnitude) / Mathf.Sin(15f * Mathf.Deg2Rad);
                    var views = new (Vector3 from, Vector3 target, Vector3 up)[]
                    {
                        (new Vector3(d, d * 0.1f, 0f), c, Vector3.up),
                        (new Vector3(0f, d * 0.1f, -d), c, Vector3.up),
                        (new Vector3(0f, d * 0.1f, d), c, Vector3.up),
                        (new Vector3(0f, d, 0f), c, Vector3.forward),
                        (new Vector3(0.9f, 0.35f, -0.25f).normalized * headDistance, heads, Vector3.up),
                    };
                    for (int col = 0; col < columns; col++)
                    {
                        preview.BeginStaticPreview(new Rect(0, 0, Cell, Cell));
                        preview.DrawMesh(groundMesh, Matrix4x4.identity, groundMaterial, 0);
                        Draw(preview, a);
                        Draw(preview, b);
                        var v = views[col];
                        preview.camera.transform.position = v.target + v.from;
                        preview.camera.transform.rotation = Quaternion.LookRotation(-v.from, v.up);
                        preview.Render(true);
                        var cell = preview.EndStaticPreview();
                        sheet.SetPixels(col * Cell, (Moments.Length - 1 - row) * Cell, Cell, Cell, cell.GetPixels(0, 0, Cell, Cell));
                        UnityEngine.Object.DestroyImmediate(cell);
                    }
                    FreeMeshes();
                }
                sheet.Apply();
                string dir = Path.Combine(CePaths.Preview, id);
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "sheet.png");
                File.WriteAllBytes(path, sheet.EncodeToPNG());
                return path;
            }
            finally
            {
                FreeMeshes();
                preview.Cleanup();
                foreach (var o in new UnityEngine.Object[] { a, b, ground, groundMaterial, sheet }) UnityEngine.Object.DestroyImmediate(o);
            }
        }

        /// <summary>Plays the clip the same way as the mod does (AnimationBundle.ClipPlayer).</summary>
        static void Pose(GameObject player, PoseFile file, string role, (string phase, float at) moment)
        {
            string name = PoseFile.ClipName(file.id, role, moment.phase);
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{CePaths.ClipFolder}/{name}.anim");
            if (clip == null) throw new FileNotFoundException(name + " is missing. Run Couples Emotes > Build Clips first.");
            var animator = player.GetComponentInChildren<Animator>();
            var graph = PlayableGraph.Create(name);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var playable = AnimationClipPlayable.Create(graph, clip);
            playable.SetApplyFootIK(false);
            AnimationPlayableOutput.Create(graph, name, animator).SetSourcePlayable(playable);
            playable.SetTime(moment.at * file.roles[role].phases[moment.phase].length);
            graph.Evaluate(0f);
            graph.Destroy();

            // A baked mesh always shows the pose just set; skinning on the GPU may lag behind within one editor frame.
            foreach (var skin in player.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                skin.BakeMesh(mesh, true);
                mesh.RecalculateBounds();
                Baked.Add((player, mesh, skin.transform.localToWorldMatrix, skin.sharedMaterial));
            }
        }

        static readonly System.Collections.Generic.List<(GameObject player, Mesh mesh, Matrix4x4 matrix, Material material)> Baked =
            new System.Collections.Generic.List<(GameObject, Mesh, Matrix4x4, Material)>();

        static void FreeMeshes()
        {
            foreach (var b in Baked) UnityEngine.Object.DestroyImmediate(b.mesh);
            Baked.Clear();
        }

        static void Draw(PreviewRenderUtility preview, GameObject player)
        {
            foreach (var b in Baked)
                if (b.player == player)
                    for (int s = 0; s < b.mesh.subMeshCount; s++) preview.DrawMesh(b.mesh, b.matrix, b.material, s);
        }

        static Bounds BodyBounds(GameObject player)
        {
            Bounds? all = null;
            foreach (var b in Baked)
            {
                if (b.player != player) continue;
                var w = GeometryUtility.CalculateBounds(new[] { b.mesh.bounds.min, b.mesh.bounds.max }, b.matrix);
                if (all == null) all = w;
                else { var sum = all.Value; sum.Encapsulate(w); all = sum; }
            }
            return all ?? new Bounds(player.transform.position, Vector3.one);
        }

        static Vector3 Head(GameObject player) => player.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Head).position;
    }
}
