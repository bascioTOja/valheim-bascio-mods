using System.Linq;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace CouplesEmotes
{
    /// <summary>Console (F5) commands for testing and for authoring animations.</summary>
    internal static class Commands
    {
        [HarmonyPatch(typeof(Terminal), nameof(Terminal.InitTerminal))]
        private static class Terminal_InitTerminal_Patch
        {
            private static void Postfix() => Register();
        }

        private static bool _done;

        private static void Register()
        {
            if (_done) return;
            _done = true;

            // The other names carry the mod's prefix; these could belong to another mod, whose command is left alone.
            foreach (var command in ChatCommands.All)
            {
                if (command.IsGameEmote) continue;
                if (Terminal.commands.ContainsKey(command.Name))
                    Plugin.Log.LogWarning($"Another mod already has the console command '{command.Name}'; ;{command.Name} in chat still works");
                else
                    new Terminal.ConsoleCommand(command.Name, "[Couples Emotes] " + command.Help,
                        args => ChatCommands.RunFromConsole(command, args.Context));
            }

            new Terminal.ConsoleCommand("ce_list", "[Couples Emotes] list registered couple emotes", args =>
            {
                foreach (var d in EmoteRegistry.All)
                    args.Context.AddString($"{d.Id}  \"{d.DisplayName}\"  A:{d.RoleA.Mode}/{d.RoleA.Procedural}  B:{d.RoleB.Mode}/{d.RoleB.Procedural}  duration:{(d.Duration() > 0 ? d.Duration() + "s" : "until move")}");
                args.Context.AddString($"animation bundle clips: {AnimationBundle.Count}");
            });

            new Terminal.ConsoleCommand("ce_solo", "[Couples Emotes] ce_solo <id> [A|B] - pose yourself alone against an imaginary partner 0.8 m ahead", args =>
            {
                if (args.Length < 2) { args.Context.AddString("usage: ce_solo <id> [A|B]   ids: " + string.Join(", ", EmoteRegistry.All.Select(d => d.Id))); return; }
                var def = EmoteRegistry.Get(args[1]);
                if (def == null) { args.Context.AddString("unknown id " + args[1]); return; }
                bool asA = args.Length < 3 || args[2].ToUpperInvariant() != "B";
                string r = SessionManager.StartSolo(def, asA);
                args.Context.AddString(r);
                Plugin.Log.LogInfo("ce_solo: " + r);
            }, optionsFetcher: () => EmoteRegistry.All.Select(d => d.Id).ToList());

            new Terminal.ConsoleCommand("ce_stop", "[Couples Emotes] end the current couple emote", args =>
            {
                SessionManager.End("stop", notifyPartner: true);
            });

            new Terminal.ConsoleCommand("ce_check", "[Couples Emotes] ce_check <id> - run partner + space validation without starting", args =>
            {
                var self = Player.m_localPlayer;
                if (self == null) return;
                var sb = new StringBuilder();
                sb.Append(SessionManager.CanPose(self, out var why) ? "self ok" : "self: " + Lang.T(why));
                var partner = SessionManager.FindPartner(self, out why);
                sb.Append(partner != null ? $"; partner {partner.GetPlayerName()}" : "; partner: " + why);
                if (args.Length >= 2 && EmoteRegistry.Get(args[1]) is CoupleEmoteDef def)
                {
                    Vector3 fwd = self.transform.forward; fwd.y = 0; fwd.Normalize();
                    Vector3 a = self.transform.position, b = partner != null ? partner.transform.position : a + fwd * 0.8f;
                    var frame = Quaternion.LookRotation((b - a).normalized, Vector3.up);
                    bool ok = SessionManager.PlanRoles(def, (a + b) * 0.5f, frame, out _, out _, out _, out _, out why);
                    sb.Append($"; space for {def.Id}: {(ok ? "ok" : why)}");
                }
                args.Context.AddString(sb.ToString());
                Plugin.Log.LogInfo("ce_check: " + sb);
            }, optionsFetcher: () => EmoteRegistry.All.Select(d => d.Id).ToList());

            new Terminal.ConsoleCommand("ce_bones", "[Couples Emotes] log the local player's skeleton (for animation authoring)", args =>
            {
                var p = Player.m_localPlayer;
                if (p == null || p.m_visual == null) return;
                var sb = new StringBuilder();
                var anim = p.m_animator;
                sb.AppendLine($"animator: human={anim?.isHuman} avatar={anim?.avatar?.name} controller={anim?.runtimeAnimatorController?.name} updateMode={anim?.updateMode}");
                Dump(p.m_visual.transform, 0, sb);
                Plugin.Log.LogInfo(sb.ToString());
                args.Context.AddString("skeleton written to BepInEx/LogOutput.log");
            });

            new Terminal.ConsoleCommand("ce_measure", "[Couples Emotes] log body landmarks of your current pose (root space)", args =>
            {
                string m = Measure(Player.m_localPlayer);
                Plugin.Log.LogInfo("ce_measure: " + m);
                args.Context.AddString(m);
            });

            new Terminal.ConsoleCommand("ce_clips", "[Couples Emotes] log the animator's clip names", args =>
            {
                var anim = Player.m_localPlayer?.m_animator;
                if (anim?.runtimeAnimatorController == null) return;
                var names = anim.runtimeAnimatorController.animationClips.Select(c => $"{c.name} ({c.length:0.00}s)").Distinct();
                Plugin.Log.LogInfo("animator clips: " + string.Join(", ", names));
                args.Context.AddString("clip list written to BepInEx/LogOutput.log");
            });
        }

        /// <summary>Body landmarks of a player in its own root space (x right, y up, z forward) + the chest's facing.</summary>
        internal static string Measure(Player p)
        {
            var anim = p?.m_animator;
            if (anim == null || !anim.isHuman) return "no humanoid animator";
            var root = p.transform;
            string L(HumanBodyBones b)
            {
                var t = anim.GetBoneTransform(b);
                if (t == null) return b + "=?";
                var v = root.InverseTransformPoint(t.position);
                return $"{b}=({v.x:0.00},{v.y:0.00},{v.z:0.00})";
            }
            Vector3 hips = anim.GetBoneTransform(HumanBodyBones.Hips).position;
            Vector3 head = anim.GetBoneTransform(HumanBodyBones.Head).position;
            Vector3 across = anim.GetBoneTransform(HumanBodyBones.RightUpperArm).position - anim.GetBoneTransform(HumanBodyBones.LeftUpperArm).position;
            Vector3 front = root.InverseTransformDirection(Vector3.Cross(across, head - hips).normalized);
            return string.Join(" ", L(HumanBodyBones.Head), L(HumanBodyBones.Chest), L(HumanBodyBones.Hips),
                L(HumanBodyBones.LeftUpperLeg), L(HumanBodyBones.LeftLowerLeg), L(HumanBodyBones.RightLowerLeg),
                L(HumanBodyBones.LeftFoot), L(HumanBodyBones.LeftHand), $"front=({front.x:0.00},{front.y:0.00},{front.z:0.00})");
        }

        private static void Dump(Transform t, int depth, StringBuilder sb)
        {
            sb.Append(' ', depth * 2).Append(t.name).AppendLine();
            for (int i = 0; i < t.childCount; i++) Dump(t.GetChild(i), depth + 1, sb);
        }
    }
}
