// Developer-only diagnostics channel for a supervised live test. Compiled only with build.ps1 -Remote
// (msbuild /p:Remote=true). The shipped DLL contains none of this. It changes nothing on the network:
// same plugin GUID/version, same RPCs.
//
// The test driver writes commands, one per line, to <BepInEx>/CouplesEmotesTest/cmd.txt; the mod picks the file
// up (and deletes it), runs each line on the main thread and appends results to out.log in the same folder.
// Commands (all gentle: no god mode, no teleport, no items, no world changes):
//   state                  local + nearby players: position, yaw, pose string, attached/emote, distance/facing
//   wheel | wheelclose     open / close the couples wheel
//   start <id>             same as clicking the emote on the wheel (real two-player start)
//   solo <id> A|B | stop   solo pose / end the current session (notifies partner)
//   check <id>             partner + space validation, no start
//   measure                landmarks of every nearby player's current pose, in world space and in A's frame
//   shot <name>            screenshot to <name>.png
//   move <sec>             hold "forward" input for <sec> seconds (like pressing W)
//   turn <deg>             rotate own yaw by <deg> (like moving the mouse)
//   faceplayer             turn to face the nearest other player
//   cam <dist>             third-person camera distance (local view only)
//   msg <text>             log a marker line
#if COUPLES_REMOTE
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace CouplesEmotes
{
    internal static class RemoteControl
    {
        private static readonly string Dir = Path.Combine(BepInEx.Paths.BepInExRootPath, "CouplesEmotesTest");
        private static readonly string CmdFile = Path.Combine(Dir, "cmd.txt");
        private static readonly string OutFile = Path.Combine(Dir, "out.log");
        private static float _nextPoll;
        private static float _moveUntil;
        private static readonly Queue<string> _queue = new Queue<string>();
        private static float _waitUntil;

        private static void Out(string s)
        {
            string line = $"{DateTime.Now:HH:mm:ss.fff} {s}";
            Plugin.Log.LogInfo("[Remote] " + s);
            try { Directory.CreateDirectory(Dir); File.AppendAllText(OutFile, line + Environment.NewLine, Encoding.UTF8); } catch { }
        }

        internal static void Tick()
        {
            if (Time.unscaledTime >= _nextPoll)
            {
                _nextPoll = Time.unscaledTime + 0.5f;
                try
                {
                    if (File.Exists(CmdFile))
                    {
                        var lines = File.ReadAllLines(CmdFile, Encoding.UTF8);
                        File.Delete(CmdFile);
                        foreach (var l in lines) if (!string.IsNullOrWhiteSpace(l)) _queue.Enqueue(l.Trim());
                    }
                }
                catch (Exception e) { Out("cmd read error: " + e.Message); }
            }
            while (_queue.Count > 0 && Time.unscaledTime >= _waitUntil)
            {
                string c = _queue.Dequeue();
                try { Run(c); } catch (Exception e) { Out($"ERROR in '{c}': {e}"); }
            }
        }

        private static void Run(string line)
        {
            var parts = line.Split(new[] { ' ' }, 2);
            string cmd = parts[0].ToLowerInvariant(), arg = parts.Length > 1 ? parts[1].Trim() : "";
            var p = Player.m_localPlayer;
            Out("> " + line);
            switch (cmd)
            {
                case "msg": break;
                case "wait": _waitUntil = Time.unscaledTime + float.Parse(arg, System.Globalization.CultureInfo.InvariantCulture); break;
                case "state": Out(State()); break;
                case "wheel":
                    if (p == null) { Out("no player"); break; }
                    CoupleWheel.OpenWheel();
                    Out($"inRadial={Hud.InRadial()} title='{Hud.instance?.m_radialMenu?.m_elementInfo?.m_title?.text}'");
                    break;
                case "wheelclose": Hud.instance?.m_radialMenu?.QueuedClose(); break;
                case "start":
                {
                    var def = EmoteRegistry.Get(arg);
                    if (def == null) { Out("unknown id"); break; }
                    SessionManager.LastMessage = "";
                    SessionManager.TryStart(def);
                    Out($"started={SessionManager.Current != null} msg='{SessionManager.LastMessage}'");
                    break;
                }
                case "solo":
                {
                    var a = arg.Split(' ');
                    var def = EmoteRegistry.Get(a[0]);
                    if (def == null) { Out("unknown id"); break; }
                    Out(SessionManager.StartSolo(def, a.Length < 2 || a[1].ToUpperInvariant() != "B"));
                    break;
                }
                case "stop": SessionManager.End("stop", true); break;
                case "check":
                {
                    if (p == null) break;
                    var sb = new StringBuilder();
                    sb.Append(SessionManager.CanPose(p, out var why) ? "self ok" : "self: " + why);
                    var partner = SessionManager.FindPartner(p, out why);
                    sb.Append(partner != null ? $"; partner {partner.GetPlayerName()}" : "; partner: " + why);
                    var def = EmoteRegistry.Get(arg);
                    if (def != null && partner != null)
                    {
                        Vector3 a = p.transform.position, b = partner.transform.position;
                        var frame = Quaternion.LookRotation(Flat(b - a).normalized, Vector3.up);
                        bool ok = SessionManager.PlanRoles(def, (a + b) * 0.5f, frame, out _, out _, out _, out _, out why);
                        sb.Append($"; space: {(ok ? "ok" : why)}");
                    }
                    Out(sb.ToString());
                    break;
                }
                case "measure": Out(MeasureAll()); break;
                case "shot":
                {
                    Directory.CreateDirectory(Dir);
                    string f = Path.Combine(Dir, (string.IsNullOrEmpty(arg) ? "shot" : arg) + ".png");
                    ScreenCapture.CaptureScreenshot(f);
                    Out("screenshot " + f);
                    break;
                }
                case "move":
                    _moveUntil = Time.time + Mathf.Clamp(float.Parse(arg, System.Globalization.CultureInfo.InvariantCulture), 0f, 2f);
                    break;
                case "turn":
                    if (p == null) break;
                    Turn(p, p.transform.eulerAngles.y + float.Parse(arg, System.Globalization.CultureInfo.InvariantCulture));
                    break;
                case "faceplayer":
                {
                    if (p == null) break;
                    var o = Others(p).OrderBy(x => Vector3.Distance(x.transform.position, p.transform.position)).FirstOrDefault();
                    if (o == null) { Out("nobody"); break; }
                    Vector3 d = Flat(o.transform.position - p.transform.position);
                    Turn(p, Quaternion.LookRotation(d.normalized).eulerAngles.y);
                    break;
                }
                case "cam":
                    if (GameCamera.instance != null) GameCamera.instance.m_distance = float.Parse(arg, System.Globalization.CultureInfo.InvariantCulture);
                    break;
                case "emote":
                    if (p == null) break;
                    Out($"StartEmote({arg}) -> {p.StartEmote(arg, false)}");
                    break;
                case "emotestop": p?.StopEmote(); break;
                case "trigger": p?.m_zanim?.SetTrigger(arg); break;
                case "setbool":
                {
                    var a = arg.Split(' ');
                    p?.m_animator?.SetBool(a[0], a.Length > 1 && a[1] == "1");
                    break;
                }
                case "anim": Out(AnimInfo(arg == "other" ? Others(p).FirstOrDefault() : p)); break;
                case "freecam":
                {
                    float yaw0 = p.m_lookYaw.eulerAngles.y, pitch0 = p.m_lookPitch;
                    FreeLook.ForceToggle = true;
                    FreeLook.Update();
                    Out($"freecam on={FreeLook.On} lookYaw={yaw0:0.0}->{p.m_lookYaw.eulerAngles.y:0.0} pitch={pitch0:0.0}->{p.m_lookPitch:0.0} bodyYaw={p.transform.eulerAngles.y:0.0}");
                    break;
                }
                case "mouselook":
                {
                    var a2 = arg.Split(' ');
                    var ci = System.Globalization.CultureInfo.InvariantCulture;
                    float yaw0 = p.m_lookYaw.eulerAngles.y;
                    p.SetMouseLook(new Vector2(float.Parse(a2[0], ci), float.Parse(a2[1], ci)));
                    Out($"mouselook freecam={FreeLook.On} lookYaw {yaw0:0.0}->{p.m_lookYaw.eulerAngles.y:0.0} pitch={p.m_lookPitch:0.0} bodyYaw={p.transform.eulerAngles.y:0.0}");
                    break;
                }
                default: Out("unknown command"); break;
            }
        }

        private static void Turn(Player p, float yaw)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            p.m_lookYaw = q;
            p.transform.rotation = q;
            if (p.m_body != null) p.m_body.rotation = q;
            Out($"yaw -> {yaw:0}");
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        private static IEnumerable<Player> Others(Player self) =>
            Player.GetAllPlayers().Where(x => x != null && x != self && Vector3.Distance(x.transform.position, self.transform.position) < 30f);

        private static string Describe(Player x, Player self)
        {
            string s = $"{x.GetPlayerName()} id={x.GetPlayerID()} pos={x.transform.position} yaw={x.transform.eulerAngles.y:0} " +
                       $"pose='{SessionManager.GetPose(x)}' inBed/attachAnim={(x == self ? self.m_attachAnimation + "/" + self.IsAttached() : "?")} " +
                       $"emote='{x.m_nview?.GetZDO()?.GetString(ZDOVars.s_emote, "")}' inEmote={x.InEmote()}";
            if (x != self && self != null)
            {
                Vector3 d = Flat(x.transform.position - self.transform.position);
                float ang1 = Vector3.Angle(Flat(self.transform.forward), d), ang2 = Vector3.Angle(Flat(x.transform.forward), -d);
                bool ignored = self.m_collider != null && x.m_collider != null && Physics.GetIgnoreCollision(self.m_collider, x.m_collider);
                s += $" dist={d.magnitude:0.00} meFacing={ang1:0} theyFacing={ang2:0} collisionIgnored={ignored}";
            }
            return s;
        }

        private static string State()
        {
            var p = Player.m_localPlayer;
            if (p == null) return "no local player";
            var sb = new StringBuilder();
            sb.Append("ME ").Append(Describe(p, p));
            sb.Append($" session={(SessionManager.Current != null ? SessionManager.Current.Def.Id + "/" + (SessionManager.Current.IsA ? "A" : "B") + "/" + SessionManager.Current.Phase : "none")}");
            foreach (var o in Others(p)) sb.Append(" || OTHER ").Append(Describe(o, p));
            return sb.ToString();
        }

        private static string AnimInfo(Player x)
        {
            var a = x?.m_animator;
            if (a == null) return "no animator";
            var sb = new StringBuilder($"[{x.GetPlayerName()}] ");
            for (int l = 0; l < a.layerCount; l++)
            {
                var st = a.GetCurrentAnimatorStateInfo(l);
                var clips = a.GetCurrentAnimatorClipInfo(l);
                sb.Append($"L{l} w={a.GetLayerWeight(l):0.00} state={st.fullPathHash} tag={st.tagHash} trans={a.IsInTransition(l)} clips={string.Join("+", clips.Select(c => c.clip.name + ":" + c.weight.ToString("0.0")))}; ");
            }
            foreach (var prm in a.parameters)
            {
                switch (prm.type)
                {
                    case AnimatorControllerParameterType.Bool: if (a.GetBool(prm.nameHash)) sb.Append(prm.name).Append("=true "); break;
                    case AnimatorControllerParameterType.Trigger: if (a.GetBool(prm.nameHash)) sb.Append(prm.name).Append("(trig) "); break;
                    case AnimatorControllerParameterType.Int: if (a.GetInteger(prm.nameHash) != 0) sb.Append(prm.name).Append('=').Append(a.GetInteger(prm.nameHash)).Append(' '); break;
                    case AnimatorControllerParameterType.Float: if (Mathf.Abs(a.GetFloat(prm.nameHash)) > 0.001f) sb.Append(prm.name).Append('=').Append(a.GetFloat(prm.nameHash).ToString("0.00")).Append(' '); break;
                }
            }
            sb.Append($" InEmote={x.InEmote()} IsAttached={x.IsAttached()} CanMove={x.CanMove()}");
            return sb.ToString();
        }

        private static string MeasureAll()
        {
            var p = Player.m_localPlayer;
            if (p == null) return "no local player";
            var sb = new StringBuilder();
            foreach (var x in new[] { p }.Concat(Others(p)))
            {
                var anim = x.m_animator;
                if (anim == null || !anim.isHuman) continue;
                sb.Append($"[{x.GetPlayerName()}] local: {Commands.Measure(x)} world:");
                foreach (var b in new[] { HumanBodyBones.Head, HumanBodyBones.Chest, HumanBodyBones.Hips, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg })
                {
                    var t = anim.GetBoneTransform(b);
                    if (t != null) sb.Append($" {b}={t.position.x:0.00},{t.position.y:0.00},{t.position.z:0.00}");
                }
                sb.Append(" ");
            }
            return sb.ToString();
        }

        /// <summary>"move" command: inject forward input exactly where PlayerController's input arrives.</summary>
        [HarmonyPatch(typeof(Player), nameof(Player.SetControls))]
        [HarmonyPriority(Priority.First)]
        private static class InjectMove
        {
            private static void Prefix(Player __instance, ref Vector3 movedir)
            {
                if (__instance == Player.m_localPlayer && Time.time < _moveUntil) movedir = Vector3.forward;
            }
        }
    }
}
#endif
