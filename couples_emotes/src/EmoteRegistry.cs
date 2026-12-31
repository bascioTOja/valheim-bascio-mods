using System;
using System.Collections.Generic;
using UnityEngine;

namespace CouplesEmotes
{
    /// <summary>How a role's body is posed. Placeholder poses reuse vanilla animator states plus a small procedural overlay.</summary>
    public enum BodyMode
    {
        /// <summary>Stand in place (idle animation). Movement / attack / jump / crouch ends the emote.</summary>
        Stand,
        /// <summary>Valheim's attach system with an animator bool ("attach_bed" = lying on the back, "attach_chair" = sitting
        /// on a seat). The body is held exactly at the target, also above the ground, with no gravity.</summary>
        Attach,
        /// <summary>A vanilla emote ("relax" = lying on the side propped on an elbow, "sit" = sitting on the ground, ...).
        /// Synced to everyone by vanilla. Movement ends it.</summary>
        Emote,
    }

    /// <summary>Procedural overlay applied in LateUpdate on every client that has the mod.</summary>
    public enum ProceduralPose
    {
        None,
        /// <summary>Raises both arms forward and inward around the partner.</summary>
        HugArms,
        /// <summary>Leans the upper body and head forward toward the partner.</summary>
        KissLean,
        /// <summary>Sitting upright with both hands resting forward-down (on the partner's chest).</summary>
        HandsForward,
    }

    public enum EmoteEffect { None, Hearts }

    /// <summary>
    /// Pose for one role. Positions use "pair space": origin = midpoint between the two players on the ground,
    /// +Z = direction from initiator (A) to the other player (B), +X = right of that, +Y = up.
    /// </summary>
    public class RolePose
    {
        public BodyMode Mode = BodyMode.Stand;
        /// <summary>Animator bool for BodyMode.Attach (vanilla: "attach_bed", "attach_chair", "attach_throne"...).</summary>
        public string AttachAnimation = "attach_bed";
        /// <summary>Vanilla emote name for BodyMode.Emote (lower case, as in the /emote chat command: "relax", "sit", "rest"...).</summary>
        public string VanillaEmote;
        /// <summary>Root position in pair space. Y is height above the ground under that point.</summary>
        public Vector3 Offset;
        /// <summary>Yaw in degrees in pair space (0 = facing +Z, i.e. from A toward B).</summary>
        public float Yaw;
        public ProceduralPose Procedural = ProceduralPose.None;
        /// <summary>Weight 0..1 for the procedural overlay.</summary>
        public float ProceduralAmount = 1f;
        /// <summary>Optional custom AnimationClip name in the "couplesemotes" AssetBundle. When found it replaces the placeholder.</summary>
        public string ClipName;
        /// <summary>Mirror the body left/right (humanoid muscle-space mirror, see HumanoidMirror) while posed, on every client with the mod.</summary>
        public bool MirrorVisual;

        public RolePose Clone() => (RolePose)MemberwiseClone();
    }

    public class CoupleEmoteDef
    {
        /// <summary>Stable id used on the network. Never change it after release.</summary>
        public string Id;
        /// <summary>Full name: centre title of the wheel and the text above the initiator's head. Built-in emotes are translated
        /// through LangTable instead and have the English name here.</summary>
        public string Label;
        /// <summary>1-2 short words drawn on the wheel segment. Falls back to Label.</summary>
        public string ShortLabel;
        public RolePose RoleA;
        public RolePose RoleB;
        /// <summary>Seconds; 0 or less = until someone moves. Read through a function so config changes apply live.</summary>
        public Func<float> Duration = () => 0f;
        public EmoteEffect Effect = EmoteEffect.None;
        /// <summary>Symmetric emotes use the same pose for both (mirrored by pair space); informative for UI/tools.</summary>
        public bool Symmetric = true;
        /// <summary>Distance between the two roots used by standing emotes (metres).</summary>
        public float StandDistance = 0.7f;
        /// <summary>How much closer to the partner a player with the female body stands (metres).</summary>
        public float FemaleCloser;

        /// <summary>LangTable key of the full name (short one: + ".short"). Null = Label / ShortLabel are shown as they are.</summary>
        internal string TextKey;

        internal string DisplayName => TextKey != null ? Lang.T(TextKey) : Label;
        public string WheelText => TextKey != null ? Lang.T(TextKey + ".short") : string.IsNullOrEmpty(ShortLabel) ? Label : ShortLabel;
    }

    public static class EmoteRegistry
    {
        private static readonly List<CoupleEmoteDef> _all = new List<CoupleEmoteDef>();
        private static readonly Dictionary<string, CoupleEmoteDef> _byId = new Dictionary<string, CoupleEmoteDef>();

        public static IReadOnlyList<CoupleEmoteDef> All => _all;

        public static CoupleEmoteDef Get(string id) => id != null && _byId.TryGetValue(id, out var d) ? d : null;

        /// <summary>Add a new emote. Call from Plugin.Awake (or from another plugin's Awake after this one loaded).</summary>
        public static void Register(CoupleEmoteDef def)
        {
            if (def == null || string.IsNullOrEmpty(def.Id)) throw new ArgumentException("emote needs an Id");
            if (def.Id.IndexOf('|') >= 0) throw new ArgumentException("emote Id must not contain '|'");
            if (_byId.ContainsKey(def.Id)) { Plugin.Log.LogWarning($"Emote '{def.Id}' registered twice, ignoring the second one"); return; }
            if (def.RoleB == null) def.RoleB = def.RoleA.Clone();
            _all.Add(def);
            _byId[def.Id] = def;
        }

        /// <summary>A built-in emote: its names come from LangTable ("emote.&lt;id&gt;" and "emote.&lt;id&gt;.short").</summary>
        private static void RegisterBuiltIn(CoupleEmoteDef def)
        {
            def.TextKey = "emote." + def.Id;
            def.Label = LangTable.Get(LangTable.Fallback, def.TextKey);
            def.ShortLabel = LangTable.Get(LangTable.Fallback, def.TextKey + ".short");
            Register(def);
        }

        // Partner placement is derived from PoseGeometry (where head / hips / thighs end up in each vanilla pose).
        internal static void RegisterBuiltIns()
        {
            var g = PoseGeometry.Current;

            // 1. Lying side by side on the back. Both bodies parallel along pair X, heads on the same side.
            RegisterBuiltIn(new CoupleEmoteDef
            {
                Id = "lie_back",
                RoleA = new RolePose { Mode = BodyMode.Attach, AttachAnimation = "attach_bed", Offset = new Vector3(0f, 0f, -0.35f), Yaw = 90f, ClipName = "CE_lie_back_A" },
                RoleB = new RolePose { Mode = BodyMode.Attach, AttachAnimation = "attach_bed", Offset = new Vector3(0f, 0f, 0.35f), Yaw = 90f, ClipName = "CE_lie_back_B" },
            });

            // 2. Lying on the side facing each other: vanilla "relax" emote (lies on the side, head propped on a hand)
            //    for both. The relax body extends along its own local axis g.RelaxBodyDir; both are turned so their
            //    bodies run parallel along pair X and their fronts face each other across pair Z.
            RegisterBuiltIn(new CoupleEmoteDef
            {
                Id = "lie_side",
                RoleA = new RolePose { Mode = BodyMode.Emote, VanillaEmote = "relax", Offset = new Vector3(0f, 0f, -g.RelaxGap * 0.5f), Yaw = g.RelaxFaceYaw, ClipName = "CE_lie_side_A" },
                // B is mirrored left/right so both heads are on the same side; without it the two relax poses
                // lie head-to-feet (seen live 2026-11-21).
                RoleB = new RolePose { Mode = BodyMode.Emote, VanillaEmote = "relax", Offset = new Vector3(0f, 0f, g.RelaxGap * 0.5f), Yaw = g.RelaxFaceYaw + 180f, MirrorVisual = true, ClipName = "CE_lie_side_B" },
            });

            // 3. T-shape: A lies flat along pair X, B lies along pair Z with the head on A's belly.
            RegisterBuiltIn(new CoupleEmoteDef
            {
                Id = "lie_t", Symmetric = false,
                // Both use the vanilla "rest" emote ("Odpocznij", key hud_emotes_rest): lying on the back.
                RoleA = new RolePose { Mode = BodyMode.Emote, VanillaEmote = "rest", Offset = Vector3.zero, Yaw = 90f, ClipName = "CE_lie_t_A" },
                // B faces +Z; its head (rest pose) sits at g.RestHead in its own space -> put that head on A's belly.
                RoleB = new RolePose { Mode = BodyMode.Emote, VanillaEmote = "rest", Offset = HeadOnto(g.RestHead, g.RestBellyInPair(90f), 0f) + new Vector3(0f, 0f, g.TBackOff), Yaw = 0f, ClipName = "CE_lie_t_B" },
            });

            // 4. Hug: standing face to face, arms around the partner.
            RegisterBuiltIn(new CoupleEmoteDef
            {
                // Round 3 (user request): hug and kiss swapped poses/distances. Hug = close, leaning in.
                Id = "hug", StandDistance = 0.42f,
                Duration = () => Plugin.HugDuration.Value,
                RoleA = new RolePose { Mode = BodyMode.Stand, Procedural = ProceduralPose.KissLean, ClipName = "CE_hug_A" },
                RoleB = new RolePose { Mode = BodyMode.Stand, Procedural = ProceduralPose.KissLean, ClipName = "CE_hug_B" },
            });

            // 5. Kiss: standing very close, leaning in, hearts above.
            RegisterBuiltIn(new CoupleEmoteDef
            {
                // Kiss = the former hug pose/distance (arms around), plus hearts.
                Id = "kiss", StandDistance = 0.5f,
                FemaleCloser = 0.0105f, // her lips are that much further back in the face, so that they meet for every couple
                Effect = EmoteEffect.Hearts,
                Duration = () => Mathf.Max(1f, Plugin.KissDuration.Value),
                RoleA = new RolePose { Mode = BodyMode.Stand, Procedural = ProceduralPose.HugArms, ClipName = "CE_kiss_A" },
                RoleB = new RolePose { Mode = BodyMode.Stand, Procedural = ProceduralPose.HugArms, ClipName = "CE_kiss_B" },
            });

            // 6. Head in the lap: A sits on the ground (vanilla "sit"), B lies on the back with the head on A's thighs.
            RegisterBuiltIn(new CoupleEmoteDef
            {
                Id = "lap", Symmetric = false,
                RoleA = new RolePose { Mode = BodyMode.Emote, VanillaEmote = "sit", Offset = Vector3.zero, Yaw = 0f, ClipName = "CE_lap_A" },
                // B lies along pair Z, head toward A: B faces +Z so its head (at -Z of its root) points back to A.
                RoleB = new RolePose { Mode = BodyMode.Emote, VanillaEmote = "rest", Offset = HeadOnto(g.RestHead, g.SitLap, 0f), Yaw = 0f, ClipName = "CE_lap_B" },
            });

            // 7. Face to face: A lies on the back, B sits upright on A's thighs facing A, hands on A's chest.
            //    Tender, non-explicit: B is upright and seated, nothing else.
            RegisterBuiltIn(new CoupleEmoteDef
            {
                Id = "face", Symmetric = false,
                // Round 4 (user request): roles swapped, layout unchanged. The initiator (A) now sits upright on the
                // partner's thighs; the partner (B) lies flat. Both poses keep exactly the pair-space offsets/yaws
                // they had before, only assigned to the other role.
                // A: seat over B's thighs, facing B's head (yaw 0 = +Z).
                RoleA = new RolePose
                {
                    Mode = BodyMode.Attach, AttachAnimation = "attach_chair",
                    Offset = g.FaceSeatOffset(),
                    Yaw = 0f, Procedural = ProceduralPose.HandsForward, ClipName = "CE_face_A",
                },
                // B lies at the pair origin facing -Z (yaw 180), so its head points to +Z, toward where A's face is.
                RoleB = new RolePose { Mode = BodyMode.Attach, AttachAnimation = "attach_bed", Offset = Vector3.zero, Yaw = 180f, ClipName = "CE_face_B" },
            });
        }

        /// <summary>Root offset (pair space) for a lying role with yaw 'yaw' whose head (local 'head') lands on 'target'.
        /// No lift: emote poses stand on the ground (gravity), so only X/Z matter.</summary>
        private static Vector3 HeadOnto(Vector3 head, Vector3 target, float yaw)
        {
            Vector3 headWorld = Quaternion.Euler(0f, yaw, 0f) * head;
            return new Vector3(target.x - headWorld.x, 0f, target.z - headWorld.z);
        }

        /// <summary>Fill in the standing positions (A at -d/2 facing B, B at +d/2 facing A).</summary>
        internal static RolePose ResolvePose(CoupleEmoteDef def, bool isA)
        {
            var p = isA ? def.RoleA : def.RoleB;
            if (p.Mode == BodyMode.Stand && p.Offset == Vector3.zero)
            {
                p = p.Clone();
                p.Offset = new Vector3(0f, 0f, (isA ? -0.5f : 0.5f) * def.StandDistance);
                p.Yaw = isA ? 0f : 180f;
            }
            return p;
        }
    }

    /// <summary>
    /// Where body parts end up in the vanilla poses, relative to the player's root (x right, y up, z forward).
    /// ESTIMATES, not yet measured (the calibration run could not be done safely). Tune with `ce_measure` in game
    /// (it logs these landmarks for the current pose) and edit the numbers here.
    /// </summary>
    public class PoseGeometry
    {
        public static readonly PoseGeometry Current = new PoseGeometry();

        // attach_bed (lying on the back)
        // Measured live 2026-11-21 (ce_measure, both characters, after the 3 s lie-down transition).
        public Vector3 BedHead = new Vector3(0f, 0.09f, -0.58f);
        public Vector3 BedHips = new Vector3(0f, 0.14f, 0.18f);
        public Vector3 BedKnees = new Vector3(0f, 0.25f, 0.50f);
        // emote "sit" (sitting on the ground): middle of the thighs
        public Vector3 SitThighs = new Vector3(0f, 0.20f, 0.30f);
        // attach_chair: the seat point (hips) relative to the root
        public Vector3 ChairSeatLocal = new Vector3(0f, 0.51f, -0.03f);
        public float ThighSeatHeight = 0.12f;
        // emote "relax": yaw that makes the relaxing body's front face pair +Z, and the gap between the two roots
        public float RelaxFaceYaw = 0f;
        // relax: lies on the side with the body along local X (head +0.64 x), front = +Z. Measured live.
        public float RelaxGap = 0.55f;

        // emote "rest" ("Odpocznij"): lying on the back, one knee up. Measured live 2026-11-21 (one sample, ce_measure):
        // head (0,0.17,-0.64), chest (0,0.13,-0.28), hips (0,0.10,0.12), knees z 0.28-0.46, feet z 0.57.
        public Vector3 RestHead = new Vector3(0f, 0.17f, -0.64f);
        public Vector3 RestHips = new Vector3(0f, 0.10f, 0.12f);
        public Vector3 RestChest = new Vector3(0f, 0.13f, -0.28f);
        /// <summary>T pose: where on A's body (local z) B's head rests, and how far B is pulled back so it does not
        /// sink into A (~0.13 m, from the user's annotated screenshot, scaled by body length ~1.6 m).</summary>
        public float TBellyZ = -0.30f;
        public float TBackOff = 0.13f;

        public Vector3 SitLap => new Vector3(SitThighs.x, 0f, SitThighs.z);

        /// <summary>Belly of a 'rest' body (between chest and hips) in pair space for a role at the origin with 'yaw'.</summary>
        public Vector3 RestBellyInPair(float yaw)
        {
            // User feedback (annotated screenshot, live 2026-11-21): B's head was on A's hips and sank into A.
            // Target is the upper belly (about chest level, ~0.22 m further toward A's head than before) ...
            Vector3 belly = new Vector3(0f, RestChest.y, TBellyZ);
            Vector3 w = Quaternion.Euler(0f, yaw, 0f) * belly;
            return new Vector3(w.x, 0f, w.z);
        }

        public Vector3 BedBellyInPair(float yaw)
        {
            Vector3 belly = Vector3.Lerp(BedHips, BedHead, 0.3f);
            Vector3 w = Quaternion.Euler(0f, yaw, 0f) * belly;
            return new Vector3(w.x, 0f, w.z);
        }

        /// <summary>attach_chair root for the sitting role so its seat lands on the lying role's thighs (lying role with
        /// yaw 180 at the origin), sitter facing +Z. Since round 4 the sitter is A and the lying role is B.</summary>
        public Vector3 FaceSeatOffset()
        {
            Vector3 thighs = Vector3.Lerp(BedHips, BedKnees, 0.5f);
            Vector3 t = Quaternion.Euler(0f, 180f, 0f) * thighs;
            return new Vector3(t.x - ChairSeatLocal.x, thighs.y + ThighSeatHeight - ChairSeatLocal.y, t.z - ChairSeatLocal.z);
        }

        public Vector3 BedThighsInPair(float yaw)
        {
            Vector3 thighs = Vector3.Lerp(BedHips, BedKnees, 0.5f);
            Vector3 w = Quaternion.Euler(0f, yaw, 0f) * thighs;
            return new Vector3(w.x, 0f, w.z);
        }
    }
}
