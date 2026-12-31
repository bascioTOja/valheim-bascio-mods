// Compiled only with: build.ps1 -AutoTest. The shipped DLL contains none of this.
#if COUPLES_AUTOTEST
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CouplesEmotes
{
    /// <summary>
    /// The chat effects, with COUPLES_EMOTES_AUTOTEST_ONLY=effects. The second player is a stand-in: a player object with a ZDO
    /// that belongs to a peer who does not exist, so the game treats it like a remote player. It is not persistent (never saved)
    /// and is removed at the end. Commands go through the real chat input; every check logs a PASS or FAIL line.
    /// </summary>
    internal static partial class AutoTest
    {
        private const long StandInOwner = 987654321L;
        private const string EffectPrefix = "CouplesEmotes_";

        private static bool EffectsOnly => Environment.GetEnvironmentVariable("COUPLES_EMOTES_AUTOTEST_ONLY") == "effects";

        private static int _passed, _failed;
        private static readonly List<string> Problems = new List<string>(); // exceptions and warnings of this mod
        private static Player _self, _other;
        private static GameObject _wall;
        private static Vector3 _spot, _lane, _side; // where the player stands, the clear direction, and across it
        private static Vector3? _aimAt;             // the player looks there while the camera is the normal one
        private static Vector3? _viewFrom;          // camera override for the screenshots
        private static Vector3 _viewAt;
        private static float _viewFov;              // 0 = the game's own; a zoom, because from nearby the camera cuts into the body

        private static void Check(bool ok, string what, string detail = "")
        {
            if (ok) _passed++; else _failed++;
            L((ok ? "PASS " : "FAIL ") + what + (detail == "" ? "" : "  [" + detail + "]"));
        }

        // ---------------------------------------------------------------- plumbing

        [HarmonyPatch(typeof(GameCamera), nameof(GameCamera.LateUpdate))]
        private static class GameCamera_LateUpdate_Patch
        {
            private static void Postfix(GameCamera __instance)
            {
                if (_viewFrom == null) return;
                __instance.transform.position = _viewFrom.Value;
                __instance.transform.rotation = Quaternion.LookRotation(_viewAt - _viewFrom.Value);
                if (_viewFov > 0f) __instance.m_camera.fieldOfView = _viewFov;
            }
        }

        private static bool _makingStandIn;
        private static readonly List<ZDO> OwnZdos = new List<ZDO>(); // created by this mod, whatever the kind and the place

        [HarmonyPatch]
        private static class ZDOMan_CreateNewZDO_Patch
        {
            private static IEnumerable<System.Reflection.MethodBase> TargetMethods() =>
                AccessTools.GetDeclaredMethods(typeof(ZDOMan)).Where(m => m.Name == nameof(ZDOMan.CreateNewZDO));

            private static void Postfix(ZDO __result)
            {
                if (!Enabled || _self == null || _makingStandIn) return;
                foreach (var frame in new System.Diagnostics.StackTrace(1).GetFrames())
                {
                    string type = frame.GetMethod()?.DeclaringType?.FullName ?? "";
                    if (type.StartsWith("CouplesEmotes.") && !type.StartsWith("CouplesEmotes.AutoTest")) { OwnZdos.Add(__result); return; }
                }
            }
        }

        private static int _hits;

        /// <summary>The health alone proves nothing: the test player is in god mode and the stand-in has no real owner.</summary>
        [HarmonyPatch(typeof(Character), nameof(Character.Damage))]
        private static class Character_Damage_Patch
        {
            private static void Prefix(Character __instance)
            {
                if (__instance == _self || __instance == _other) _hits++;
            }
        }

        private sealed class ProblemListener : ILogListener
        {
            public void LogEvent(object sender, LogEventArgs e)
            {
                if (e.Source == Plugin.Log && (e.Level & (LogLevel.Warning | LogLevel.Error | LogLevel.Fatal)) != 0) Problems.Add(e.Data?.ToString());
            }

            public void Dispose() { }
        }

        private static void OnUnityLog(string message, string stack, LogType type)
        {
            if (type != LogType.Exception) return;
            if ((message + stack).Contains("CouplesEmotes")) Problems.Add(message + " " + stack);
            else L("exception elsewhere (not counted): " + message);
        }

        /// <summary>Runs nested routines so that an exception anywhere ends the test but still reaches the clean-up.</summary>
        private static IEnumerator Guarded(IEnumerator routine, Action cleanUp)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(routine);
            while (stack.Count > 0)
            {
                object current;
                try
                {
                    if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    current = stack.Peek().Current;
                }
                catch (Exception e)
                {
                    Check(false, "the test itself threw", e.ToString());
                    break;
                }
                if (current is IEnumerator inner) stack.Push(inner);
                else yield return current;
            }
            cleanUp();
        }

        private static IEnumerator AimLoop()
        {
            while (_self != null)
            {
                if (_aimAt != null && _viewFrom == null && GameCamera.instance != null)
                {
                    Vector3 way = (_aimAt.Value - GameCamera.instance.transform.position).normalized;
                    _self.m_lookYaw = Quaternion.LookRotation(new Vector3(way.x, 0f, way.z));
                    _self.m_lookPitch = -Mathf.Asin(way.y) * Mathf.Rad2Deg;
                }
                yield return null;
            }
        }

        private static void Say(string text)
        {
            Chat.instance.m_input.text = text;
            Chat.instance.InputText();
            Chat.instance.m_input.text = "";
        }

        /// <summary>Without waiting, unlike Shot: the picture is taken at the end of this frame.</summary>
        private static void Snap(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(OutDir, name + ".png"));
            L("screenshot " + name);
        }

        private static Vector3 OnGround(Vector3 p)
        {
            p.y = ZoneSystem.instance.GetSolidHeight(p);
            return p;
        }

        private static void PutSelf(Vector3 position, Vector3 forward)
        {
            _self.transform.SetPositionAndRotation(position + Vector3.up * 0.1f, Quaternion.LookRotation(forward));
            _self.m_body.position = _self.transform.position;
            _self.m_body.rotation = _self.transform.rotation;
            _self.m_body.linearVelocity = Vector3.zero;
        }

        // ---------------------------------------------------------------- the stand-in

        private static Player CreateStandIn(Vector3 position, Vector3 forward)
        {
            var prefab = Game.instance.m_playerPrefab;
            var view = prefab.GetComponent<ZNetView>();
            int hash = prefab.name.GetStableHashCode();
            _makingStandIn = true;
            var zdo = ZDOMan.instance.CreateNewZDO(position, hash);
            _makingStandIn = false;
            zdo.Persistent = false;
            zdo.Type = view.m_type;
            zdo.Distant = view.m_distant;
            zdo.SetPrefab(hash);
            zdo.SetRotation(Quaternion.LookRotation(forward));
            zdo.Set(ZDOVars.s_playerName, "Stand-in");
            zdo.Set(ZDOVars.s_playerID, StandInOwner);
            zdo.Set(ZDOVars.s_maxHealth, 100f);
            zdo.Set(ZDOVars.s_health, 100f);
            zdo.SetOwner(StandInOwner); // before the object exists: an own player who is not the local one is destroyed by the game
            return ZNetScene.instance.CreateObject(zdo).GetComponent<Player>();
        }

        private static void RemoveStandIn()
        {
            if (_other == null) return;
            _other.m_nview.GetZDO()?.SetOwner(ZDOMan.GetSessionID()); // only the owner can remove it
            ZNetScene.instance.Destroy(_other.gameObject);
            _other = null;
        }

        private static void PutOther(Vector3 position)
        {
            position = OnGround(position);
            var zdo = _other.m_nview.GetZDO();
            zdo.SetPosition(position);
            if (Vector3.Distance(_other.transform.position, position) > 2f) _other.transform.position = position;
            Vector3 toSelf = _self.transform.position - position;
            toSelf.y = 0f;
            if (toSelf.sqrMagnitude > 0.01f) zdo.SetRotation(Quaternion.LookRotation(toSelf));
        }

        // ---------------------------------------------------------------- what is on screen and in the world

        /// <summary>By component, because looking through all objects of the world in every frame would slow the game down.</summary>
        private static List<Transform> Effects(string name = "") =>
            Object.FindObjectsByType<EffectFlight>(FindObjectsSortMode.None).Cast<MonoBehaviour>()
                .Concat(Object.FindObjectsByType<HeartsEffect>(FindObjectsSortMode.None))
                .Concat(Object.FindObjectsByType<AmbientEffect>(FindObjectsSortMode.None))
                .Select(c => c.transform).Where(t => t.name.StartsWith(EffectPrefix + name)).ToList();

        /// <summary>Slow, but finds objects without a component too.</summary>
        private static List<Transform> Leftovers() =>
            Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => t.name.StartsWith(EffectPrefix)).ToList();

        private sealed class Snapshot
        {
            private readonly HashSet<ZDOID> _ids = new HashSet<ZDOID>(ZDOMan.instance.m_objectsByID.Keys);
            private readonly int _items = NearItems();
            private readonly float _health = _other != null ? _other.GetHealth() : 0f, _ownHealth = _self.GetHealth();
            private readonly int _problems = Problems.Count, _hitsBefore = _hits, _ownZdos = OwnZdos.Count;

            private static bool Near(Vector3 p) => Vector3.Distance(p, _self.transform.position) < 25f;
            private static int NearItems() => ItemDrop.s_instances.Count(i => i != null && Near(i.transform.position));

            /// <summary>Compares with now. Animals passing by make ZDOs too (sounds), so what counts is who created them, and as a
            /// second line of defence no new item, projectile or player may be near, whoever created it.</summary>
            internal void CheckUnchanged(string tag)
            {
                var left = Leftovers();
                Check(left.Count == 0, tag + ": no effect objects left", string.Join(", ", left.Select(t => t.name)));
                var added = ZDOMan.instance.m_objectsByID.Values.Where(z => !_ids.Contains(z.m_uid) && Near(z.GetPosition()))
                    .Select(z => ZNetScene.instance.GetPrefab(z.GetPrefab())).ToList();
                Check(OwnZdos.Count == _ownZdos, tag + ": the mod created no ZDOs", (OwnZdos.Count - _ownZdos).ToString());
                Check(!added.Any(g => g == null || g.GetComponent<ItemDrop>() || g.GetComponent<Projectile>() || g.GetComponent<Player>()),
                    tag + ": no new item, projectile or player ZDOs nearby", $"all {_ids.Count} -> {ZDOMan.instance.NrOfObjects()} {string.Join(", ", added.Select(g => g != null ? g.name : "unknown"))}");
                Check(NearItems() <= _items, tag + ": no new items", $"{_items} -> {NearItems()}");
                if (_other != null) Check(_other.GetHealth() == _health, tag + ": target health unchanged", $"{_health} -> {_other.GetHealth()}");
                Check(_self.GetHealth() >= _ownHealth, tag + ": own health unchanged", $"{_ownHealth} -> {_self.GetHealth()}");
                Check(_hits == _hitsBefore, tag + ": nobody was hit by an attack", $"{_hits - _hitsBefore}");
                Check(Problems.Count == _problems, tag + ": no exceptions or warnings", string.Join(" | ", Problems.Skip(_problems)));
            }
        }

        private static Vector3 CameraSpot(Vector3 middle, float distance)
        {
            Vector3 from = middle + _side * distance;
            from.y = Mathf.Max(middle.y, ZoneSystem.instance.GetGroundHeight(from)) + 1.8f;
            return from;
        }

        private static void SideView(Vector3 middle, float distance)
        {
            Vector3 from = CameraSpot(middle, distance);
            _viewAt = middle + Vector3.up * 1.3f;
            _viewFrom = from;
        }

        // ---------------------------------------------------------------- the flying effects

        private enum Expect { Hit, Free, Wall, Lost }
        private enum Doing { Standing, Walking, Sitting, Interrupted }

        private static Vector3? _walk; // the movement keys, relative to where the player looks

        [HarmonyPatch(typeof(Player), nameof(Player.SetControls))]
        private static class Player_SetControls_Patch
        {
            private static void Prefix(Player __instance, ref Vector3 movedir)
            {
                if (_walk != null && __instance == _self) movedir = _walk.Value;
            }
        }

        private static bool HoldsItems() =>
            _self.m_visEquipment.m_leftItemInstance != null && _self.m_visEquipment.m_leftItemInstance.activeInHierarchy
            && _self.m_visEquipment.m_rightItemInstance != null && _self.m_visEquipment.m_rightItemInstance.activeInHierarchy;

        private static bool BowShown(Player p) => p.m_visEquipment.m_leftHand.Find("CouplesEmotes_InHand") != null;

        /// <summary>From the chat command to the launch of the flight.</summary>
        private static IEnumerator BeforeFlight(string command, string tag, Doing doing)
        {
            bool cupid = command == "cupid";
            Vector3 stood = _self.transform.position;
            Check(Gesture.IsActive(_self) && Effects("Flight").Count == 0, tag + ": the animation starts, nothing flies yet");
            _viewAt = _self.transform.position + _lane * 0.4f + Vector3.up * 1.2f;
            _viewFrom = _viewAt + _side * 3.4f + Vector3.up * 0.2f;
            float t = 0f;
            bool held = false, snapped = false, bow = false, hidden = true;
            while (Gesture.IsActive(_self) && Effects("Flight").Count == 0 && t < 4f)
            {
                yield return null;
                t += Time.deltaTime;
                if (doing == Doing.Interrupted && t > 0.5f) _walk = Vector3.right;
                if (t > 0.45f && !snapped) { snapped = true; Snap(tag + "_0_gesture"); }
                if (t > 0.45f) { bow |= BowShown(_self); hidden &= !HoldsItems(); }
                held |= _self.InEmote();
            }
            var flight = Effects("Flight").FirstOrDefault();
            float expected = doing == Doing.Interrupted ? 0.55f : cupid ? 0.97f : 1f;
            var visual = _self.m_visEquipment;
            var hand = cupid ? visual.m_leftHand : visual.m_rightHand;
            Vector3 way = (_other != null && _aimAt != null ? _aimAt.Value : _self.transform.position + _lane) - _self.transform.position;
            way.y = 0f;
            float off = Vector3.Angle(way, _self.transform.forward);
            float fromHand = flight != null ? Vector3.Distance(flight.GetComponent<EffectFlight>().StartPoint, hand.position) : 99f;
            string seen = $"after {t:0.00} s, {fromHand:0.00} m from the hand {_self.transform.InverseTransformPoint(hand.position).ToString("0.00")}, {off:0} degrees off, moved {Vector3.Distance(stood, _self.transform.position):0.00} m";
            Check(flight != null && Mathf.Abs(t - expected) < 0.15f, tag + ": it flies at the right moment", seen);
            if (doing == Doing.Standing)
            {
                Check(fromHand < 0.6f && off < 10f && Vector3.Distance(stood, _self.transform.position) < 0.1f,
                    tag + ": from the hand, towards the target, without sliding", seen);
                Snap(tag + "_0_launch");
                yield return null;
            }
            if (cupid) Check(bow && hidden, tag + ": the bow replaces what the player holds");
            else Check(held, tag + ": the game's own emote plays");
        }

        private static IEnumerator Turns()
        {
            // A quarter turn away from the target, which the camera still looks at.
            foreach (string command in new[] { "blowkiss", "cupid" }) yield return Flight(command, "turned", Expect.Hit, null, Doing.Standing, 90f);
        }

        /// <summary>The bow of another player, and an emote for two that begins while the bow is drawn.</summary>
        private static IEnumerator OtherGestures()
        {
            _viewFrom = null;
            PutOther(_spot + _lane * 5f);
            yield return new WaitForSeconds(1.5f);
            var world = new Snapshot();
            Check(Gesture.Begin(ChatEffect.Cupid, _other, _self, ChatEffects.Head(_self)), "another player's bow: starts");
            _viewAt = _other.transform.position + Vector3.up * 1.2f;
            _viewFrom = _viewAt + _side * 3.4f;
            yield return new WaitForSeconds(0.6f);
            Snap("cupid_other");
            Check(BowShown(_other), "another player's bow: shown");
            yield return new WaitForSeconds(4f);
            Check(!BowShown(_other) && !Gesture.IsActive(_other), "another player's bow: gone afterwards");
            world.CheckUnchanged("another player's bow");

            _viewFrom = null;
            _aimAt = ChatEffects.Body(_other);
            yield return new WaitForSeconds(1.2f);
            Say(";cupid");
            yield return new WaitForSeconds(0.4f);
            Check(Gesture.IsActive(_self), "a hug during the shot: the shot had started");
            L(SessionManager.StartSolo(EmoteRegistry.Get("hug"), true));
            yield return new WaitForSeconds(0.2f);
            Check(!Gesture.IsActive(_self) && !BowShown(_self) && HoldsItems() && Effects("Flight").Count == 1, "a hug during the shot: ends it, the arrow flies");
            yield return new WaitForSeconds(1f);
            Check(_self.GetComponent<PoseDriver>().ClipWeight > 0.95f, "a hug during the shot: the hug plays");
            Say(";cupid");
            Check(!Gesture.IsActive(_self) && Effects("Flight").Count == 1, "during a hug the arrow flies at once");
            yield return new WaitForSeconds(0.5f);
            SessionManager.End("test", false);
            yield return new WaitForSeconds(3f);
        }

        private static IEnumerator Flight(string command, string variant, Expect expect, Action<float> eachFrame = null,
            Doing doing = Doing.Standing, float turned = 0f)
        {
            string tag = command + "_" + variant;
            _viewFrom = null;
            PutSelf(_spot, _lane);
            bool free = expect == Expect.Free;
            PutOther(_spot + _lane * (free ? -6f : 8f));
            if (expect == Expect.Wall)
            {
                // Only a collider and a mesh on the layer of building pieces, not a real piece.
                _wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _wall.name = "CETest_Wall";
                _wall.layer = LayerMask.NameToLayer("piece");
                _wall.transform.SetPositionAndRotation(OnGround(_spot + _lane * 4f) + Vector3.up * 1.5f, Quaternion.LookRotation(_lane));
                _wall.transform.localScale = new Vector3(5f, 5f, 0.3f);
                _wall.GetComponent<MeshRenderer>().sharedMaterial = new Material(Shader.Find("Sprites/Default")) { color = Color.gray };
            }
            _aimAt = free ? ChatEffects.Head(_self) + _lane * 20f : ChatEffects.Body(_other);
            yield return new WaitForSeconds(1.1f); // the camera settles, and the cooldown passes
            if (!free) _aimAt = ChatEffects.Body(_other);
            yield return new WaitForSeconds(0.2f);

            if (doing == Doing.Walking) { _walk = Vector3.right; yield return new WaitForSeconds(0.3f); }
            if (doing == Doing.Sitting) { _self.StartEmote("sit", false); yield return new WaitForSeconds(1.5f); }
            if (turned != 0f) { PutSelf(_spot, Quaternion.Euler(0f, turned, 0f) * _lane); yield return null; }
            var world = new Snapshot();
            Say(";" + command);
            if (doing == Doing.Standing || doing == Doing.Interrupted) yield return BeforeFlight(command, tag, doing);
            else Check(!Gesture.IsActive(_self) && !BowShown(_self), tag + ": no animation");
            _walk = null;
            Check(Effects("Flight").Count == 1, tag + ": the chat command starts one flight", Effects("Flight").Count.ToString());
            if (doing == Doing.Sitting) Check(_self.m_nview.GetZDO().GetString(ZDOVars.s_emote) == "sit", tag + ": the player stays seated");
            SideView(_spot + _lane * (free ? 7f : 4f), free ? 9f : 6.5f);

            int frames = 0;
            float t = 0f, furthest = 0f, arrived = -1f, midway = command == "cupid" ? 0.15f : 0.55f;
            var bursts = new HashSet<int>();
            bool atOther = false, atSelf = false, midShot = false, hitShot = false, lateShot = false;
            while (t < 14f)
            {
                eachFrame?.Invoke(t);
                var all = Effects(); // once per frame, it is slow
                if (all.Count == 0) break;
                foreach (var f in all.Where(e => e.name == EffectPrefix + "Flight"))
                {
                    furthest = Mathf.Max(furthest, Vector3.Distance(f.position, ChatEffects.Head(_self)));
                }
                foreach (var b in all.Where(e => e.name == EffectPrefix + "HeartBurst"))
                {
                    if (!bursts.Add(b.GetInstanceID())) continue;
                    atOther |= _other != null && Vector3.Distance(b.position, ChatEffects.Head(_other)) < 1f;
                    atSelf |= Vector3.Distance(b.position, ChatEffects.Head(_self)) < 1f;
                }
                if (arrived < 0f && bursts.Count > 0) arrived = t;
                if (!midShot && t >= midway) { midShot = true; Snap(tag + "_1_flying"); }
                else if (!hitShot && arrived >= 0f && t >= arrived + 0.2f) { hitShot = true; Snap(tag + "_2_arrived"); }
                else if (!lateShot && arrived >= 0f && t >= arrived + 2.5f) { lateShot = true; Snap(tag + "_3_later"); }
                yield return null;
                t += Time.deltaTime;
                frames++;
            }
            while (Gesture.IsActive(_self) && t < 20f) { yield return null; t += Time.deltaTime; }
            if (doing == Doing.Sitting) { _self.StopEmote(); yield return new WaitForSeconds(1.5f); }
            Snap(tag + "_4_end");
            yield return null;
            Check(!BowShown(_self) && HoldsItems(), tag + ": the player holds the same things again");

            string seen = $"{t:0.0} s, {frames / t:0} fps, up to {furthest:0.0} m away, {bursts.Count} burst(s)";
            if (expect == Expect.Hit && command == "cupid") Check(atOther && atSelf && bursts.Count == 2, tag + ": hearts burst above both", seen);
            else if (expect == Expect.Hit) Check(atOther && bursts.Count == 1, tag + ": hearts burst above the target", seen);
            else Check(bursts.Count == 0, tag + ": no burst and nobody is hit", seen);
            if (free) Check(furthest > 3f && furthest <= Plugin.EffectRange.Value + 0.5f, tag + ": flies ahead within the range", seen);
            if (expect == Expect.Wall) Check(furthest < 4.8f, tag + ": stops at the wall", seen);
            world.CheckUnchanged(tag);
            if (_wall != null) Object.Destroy(_wall);
        }

        // ---------------------------------------------------------------- the effects around players

        private static IEnumerator Around(string command, string variant, string effect, float distance, bool otherToo)
        {
            string tag = command + "_" + variant;
            _viewFrom = null;
            PutOther(_spot + _lane * distance);
            yield return new WaitForSeconds(1.3f);
            var world = new Snapshot();
            Say(";" + command);
            int count = Effects(effect).Count;
            Check(count == (otherToo ? 2 : 1), tag + (otherToo ? ": around both players" : ": only around the player"), count + " effect(s)");
            SideView(_spot + _lane * (distance * 0.5f), 4f + distance * 0.4f);

            float t = 0f;
            int shots = 0;
            var times = command == "kiss" ? new[] { 1f } : new[] { 1.5f, 4f, 7f };
            while (Effects().Count > 0 && t < 30f)
            {
                if (shots < times.Length && t >= times[shots]) Snap($"{tag}_{++shots}");
                yield return null;
                t += Time.deltaTime;
            }
            Snap(tag + "_end");
            yield return null;
            L($"{tag}: over after {t:0.0} s");
            world.CheckUnchanged(tag);
        }

        // ---------------------------------------------------------------- the run

        /// <summary>A dry, even strip of 16 m without obstacles at head height, as near as possible.</summary>
        private static bool FindLane(Vector3 center)
        {
            float best = float.MaxValue;
            Vector3 bestSide = Vector3.zero;
            for (int ring = 0; ring <= 8; ring++)
            for (int i = 0; i < Mathf.Max(1, ring * 6); i++)
            {
                float a = i * Mathf.PI * 2f / Mathf.Max(1, ring * 6);
                Vector3 spot = OnGround(center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * ring * 5f);
                for (int d = 0; d < 12; d++)
                {
                    Vector3 lane = Quaternion.Euler(0f, d * 30f, 0f) * Vector3.forward;
                    float rough = ring * 0.03f;
                    bool ok = true;
                    for (int m = -6; m <= 16 && ok; m += 2)
                    {
                        float height = OnGround(spot + lane * m).y;
                        rough = Mathf.Max(rough, Mathf.Abs(height - spot.y));
                        ok = height > ZoneSystem.instance.m_waterLevel + 0.3f && rough < best;
                    }
                    if (!ok || Physics.SphereCast(spot + Vector3.up * 1.7f - lane * 6f, 0.5f, lane, out _, 22f, SessionManager.GroundMask, QueryTriggerInteraction.Ignore)) continue;
                    // The camera stands on one side and must see the whole strip.
                    Vector3 side = Vector3.zero;
                    foreach (float sign in new[] { 1f, -1f })
                    {
                        _side = Vector3.Cross(Vector3.up, lane) * sign;
                        Vector3 eye = CameraSpot(spot + lane * 4f, 6.5f);
                        bool clear = !Physics.CheckSphere(eye, 1f, SessionManager.GroundMask, QueryTriggerInteraction.Ignore);
                        for (int m = 0; m <= 8 && clear; m += 2)
                            clear = !Physics.SphereCast(eye, 0.3f, spot + lane * m + Vector3.up * 1.6f - eye, out _, 6.3f, SessionManager.GroundMask, QueryTriggerInteraction.Ignore);
                        // The moving target walks away from the camera there.
                        for (int m = 1; m <= 4 && clear; m++)
                            clear = Mathf.Abs(OnGround(spot + lane * 8f - _side * m).y - spot.y) < 0.6f;
                        if (clear) side = _side;
                    }
                    if (side == Vector3.zero) continue;
                    best = rough;
                    _spot = spot;
                    _lane = lane;
                    bestSide = side;
                }
            }
            _side = bestSide;
            L($"lane: from {_spot} towards {_lane}, uneven by {best:0.00} m");
            return best < 1.5f;
        }

        private static IEnumerator EffectsRoutine()
        {
            _self = Player.m_localPlayer;
            BepInEx.Logging.Logger.Listeners.Add(new ProblemListener());
            Application.logMessageReceived += OnUnityLog;
            Player.m_enableAutoPickup = false;
            SetTime(0.5f);
            _self.Heal(1000f, false);
            foreach (var c in ChatCommands.All)
                if (Terminal.commands.TryGetValue(c.Name, out var owner)) L($"console command {c.Name}: '{owner.Description}'");
            L($"settings: range {Plugin.EffectRange.Value} m, radius {Plugin.EffectRadius.Value} m, petals {Plugin.PetalsSeconds.Value} s, fireflies {Plugin.FirefliesSeconds.Value} s");
            foreach (var c in ChatCommands.All) Check(Terminal.commands.ContainsKey(c.Name), "console command " + c.Name);

            Check(FindLane(_self.transform.position), "found a clear strip for the flights");
            PutSelf(_spot, _lane);
            _self.StartCoroutine(AimLoop());
            // Only pictures of a sword and a shield, to see them disappear and come back.
            _self.HideHandItems();
            _self.m_visEquipment.SetRightItem("SwordBronze".GetStableHashCode(), 1);
            _self.m_visEquipment.SetLeftItem("ShieldWood".GetStableHashCode(), 0, 1);
            _other = CreateStandIn(OnGround(_spot + _lane * 8f), -_lane);
            yield return new WaitForSeconds(2.5f);
            Check(_other != null && Player.m_localPlayer == _self && Player.GetAllPlayers().Count == 2 && !_other.m_nview.IsOwner(),
                "the stand-in exists and is not the local player");

            foreach (string command in new[] { "blowkiss", "cupid" })
            {
                yield return Flight(command, "target", Expect.Hit);
                yield return Flight(command, "close", Expect.Hit, t =>
                {
                    // A camera flying along, to see the model itself.
                    var f = Effects("Flight").FirstOrDefault();
                    if (f == null) return;
                    _viewAt = f.position;
                    _viewFrom = f.position + _side * 1.8f + Vector3.up * 0.3f;
                });
                yield return Flight(command, "moving", Expect.Hit, t => PutOther(_spot + _lane * 8f - _side * Mathf.Min(3f * t, 4f)));
                yield return Flight(command, "free", Expect.Free);
                yield return Flight(command, "wall", Expect.Wall);
                yield return Flight(command, "walking", Expect.Hit, null, Doing.Walking);
                yield return Flight(command, "sitting", Expect.Hit, null, Doing.Sitting);
                yield return Flight(command, "interrupted", Expect.Hit, null, Doing.Interrupted);
            }
            yield return Turns();
            yield return OtherGestures();
            PutSelf(_spot, _lane);
            yield return Flight("blowkiss", "teleported", Expect.Lost, t => { if (t > 0.4f) PutOther(_spot - _lane * 25f); });

            yield return Around("petals", "near", "PetalsEffect", 3f, true);
            yield return Around("petals", "far", "PetalsEffect", Plugin.EffectRadius.Value + 3f, false);
            yield return Around("fireflies", "day", "FirefliesEffect", 3f, true);
            SetTime(0f);
            yield return new WaitForSeconds(2f);
            yield return Around("fireflies", "night", "FirefliesEffect", 3f, true);
            SetTime(0.5f);
            yield return Around("kiss", "near", "KissHearts", Plugin.KissRadius.Value * 0.8f, true);
            yield return Around("kiss", "far", "KissHearts", Plugin.KissRadius.Value + 2f, false);

            yield return Fps("nothing");
            Say(";petals");
            yield return new WaitForSeconds(1.1f);
            Say(";fireflies");
            yield return new WaitForSeconds(1f);
            yield return Fps("petals and fireflies around two players");
            yield return new WaitForSeconds(12f);

            Say("/blowkiss");
            yield return new WaitForSeconds(0.3f);
            string emote = _self.m_nview.GetZDO().GetString(ZDOVars.s_emote);
            Check(Effects("Flight").Count == 0 && string.Equals(emote, "blowkiss", StringComparison.OrdinalIgnoreCase),
                "/blowkiss plays the game's own emote", $"{Effects("Flight").Count} flight(s), emote '{emote}'");
            Snap("slash_blowkiss");
            yield return new WaitForSeconds(4f);
            Say(";kiss");
            Say(";blowkiss");
            Check(Effects("KissHearts").Count > 0 && Effects("Flight").Count == 0, "the cooldown is shared by all commands");
            yield return new WaitForSeconds(5f);

            yield return Flight("blowkiss", "logout", Expect.Lost, t => { if (t > 0.4f) RemoveStandIn(); });
            yield return new WaitForSeconds(0.5f);
            Check(Player.m_localPlayer == _self && Player.GetAllPlayers().Count == 1, "the stand-in is gone, the local player is not");
        }

        private static IEnumerator Fps(string what)
        {
            int frames = Time.frameCount;
            float since = Time.realtimeSinceStartup;
            yield return new WaitForSeconds(2.5f);
            L($"speed with {what}: {(Time.frameCount - frames) / (Time.realtimeSinceStartup - since):0} fps, focused {Application.isFocused}");
        }

        private static void SetTime(float dayFraction)
        {
            EnvMan.instance.m_debugTimeOfDay = true;
            EnvMan.instance.m_debugTime = dayFraction;
            EnvMan.instance.m_debugEnv = "Clear";
        }

        private static void CleanUpEffects()
        {
            RemoveStandIn();
            if (_wall != null) Object.Destroy(_wall);
            _viewFrom = _aimAt = _walk = null;
            if (_self != null)
            {
                _self.m_visEquipment.SetRightItem(0, 1);
                _self.m_visEquipment.SetLeftItem(0, 0, 1);
            }
            EnvMan.instance.m_debugTimeOfDay = false;
            EnvMan.instance.m_debugEnv = "";
            Application.logMessageReceived -= OnUnityLog;
            L($"RESULT: {_passed} passed, {_failed} failed");
        }
    }
}
#endif
