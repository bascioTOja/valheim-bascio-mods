// Compiled only with: build.ps1 -AutoTest  (msbuild /p:AutoTest=true). The shipped DLL contains none of this.
#if COUPLES_AUTOTEST
using System;
using System.Collections;
using System.IO;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CouplesEmotes
{
    /// <summary>
    /// Self-driving in-game test, OFF unless the environment variable COUPLES_EMOTES_AUTOTEST=1 is set when the game
    /// starts. It loads (or creates) a separate character "cetest" and world "CETest" - never the user's own saves -
    /// then exercises the wheel, validation and every pose in solo mode, writes screenshots + a log to
    /// COUPLES_EMOTES_AUTOTEST_DIR (default: BepInEx/CouplesEmotesTest) and quits. No mouse/keyboard input is sent.
    /// With COUPLES_EMOTES_AUTOTEST_ONLY=effects it tests only the chat effects (AutoTestEffects.cs).
    /// </summary>
    internal static partial class AutoTest
    {
        internal static bool Enabled => Environment.GetEnvironmentVariable("COUPLES_EMOTES_AUTOTEST") == "1";
        private static string OutDir => Environment.GetEnvironmentVariable("COUPLES_EMOTES_AUTOTEST_DIR")
                                        ?? Path.Combine(BepInEx.Paths.BepInExRootPath, "CouplesEmotesTest");
        private static bool PairsOnly => Environment.GetEnvironmentVariable("COUPLES_EMOTES_AUTOTEST_ONLY") == "pairs";
        private static bool _menuStarted, _gameStarted;
        private static StreamWriter _log;

        private static void L(string s)
        {
            Plugin.Log.LogInfo("[AutoTest] " + s);
            try
            {
                if (_log == null)
                {
                    Directory.CreateDirectory(OutDir);
                    _log = new StreamWriter(Path.Combine(OutDir, "autotest.log"), false) { AutoFlush = true };
                }
                _log.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {s}");
            }
            catch { }
        }

        /// <summary>Called from Plugin.Update. Polls for the main menu instead of patching FejdStartup.Start, because
        /// another installed mod (BetterUI) throws inside Start and a postfix there never runs (seen 2026-11-21).</summary>
        internal static void Tick()
        {
            if (!Enabled || _menuStarted) return;
            var fejd = FejdStartup.m_instance;
            if (fejd == null) return;
            _menuStarted = true;
            fejd.StartCoroutine(MenuRoutine(fejd));
        }

        /// <summary>Hard safety guard: the test only ever runs on the dedicated test character in the local test
        /// world with nobody connected. Anything else (the user's own character, a server) = do nothing.</summary>
        private static bool IsSafeTestSession(out string why)
        {
            why = null;
            string name = Game.instance?.GetPlayerProfile()?.GetName();
            if (name != "CETest") why = $"character is '{name}', not 'CETest'";
            else if (ZNet.instance == null || !ZNet.instance.IsServer()) why = "not a local (server) session";
            else if (ZNet.instance.GetWorldName() != "CETest") why = $"world is '{ZNet.instance.GetWorldName()}', not 'CETest'";
            else if (ZNet.instance.GetPeers().Count > 0) why = "other peers are connected";
            return why == null;
        }

        private static IEnumerator MenuRoutine(FejdStartup fejd)
        {
            yield return new WaitForSeconds(4f);
            L("menu: starting test character/world");
            const string profileName = "cetest";
            string charDir = Path.Combine(Application.persistentDataPath, "characters_local");
            if (!File.Exists(Path.Combine(charDir, profileName + ".fch")))
            {
                var prof = new PlayerProfile(profileName, FileHelpers.FileSource.Local);
                prof.SetName("CETest");
                bool ok = prof.Save();
                L($"created test character file: {ok}");
            }
            Game.SetProfile(profileName, FileHelpers.FileSource.Local);
            var world = World.GetCreateWorld("CETest", FileHelpers.FileSource.Local);
            fejd.m_world = world;
            // OnWorldStart picks the backend before SetServer; without it the scene load waits for a backend,
            // times out and returns to the menu ("Max retries reached", seen 2026-11-21 16:06).
            ZNet.m_onlineBackend = OnlineBackendType.Steamworks;
            ZNet.SetServer(true, false, false, "CETest", "", world);
            ZNet.ResetServerHost();
            L($"world {world.m_name} seed {world.m_seedName}; transitioning");
            // LoadMainSceneIfBackendSelected only proceeds when m_startingWorld is set (as OnWorldStart does) or a
            // server host is known; otherwise it retries 50x and returns to the menu (seen twice on 2026-11-21).
            fejd.m_startingWorld = true;
            fejd.TransitionToMainScene();
        }

        [HarmonyPatch(typeof(Player), nameof(Player.OnSpawned))]
        private static class Player_OnSpawned_Patch
        {
            private static void Postfix(Player __instance)
            {
                if (!Enabled || _gameStarted || __instance != Player.m_localPlayer) return;
                _gameStarted = true;
                __instance.StartCoroutine(GameRoutine());
            }
        }

        private static IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            string p = Path.Combine(OutDir, name + ".png");
            ScreenCapture.CaptureScreenshot(p);
            L("screenshot " + p);
            yield return new WaitForSeconds(0.3f);
        }

        private static string State(Player p)
        {
            return $"pos={p.transform.position} yaw={p.transform.eulerAngles.y:0} attached={p.IsAttached()} anim='{p.m_attachAnimation}' " +
                   $"pose='{SessionManager.GetPose(p)}' session={(SessionManager.Current != null ? SessionManager.Current.Def.Id + "/" + SessionManager.Current.Phase : "none")}";
        }

        private static IEnumerator GameRoutine()
        {
            var p = Player.m_localPlayer;
            if (!IsSafeTestSession(out string unsafeWhy))
            {
                L("SKIPPED: " + unsafeWhy + " - autotest only runs on character CETest in local world CETest");
                yield break;
            }
            L($"spawned {p.GetPlayerName()} at {p.transform.position}; collider r={p.m_collider.radius:0.00} h={p.m_collider.height:0.00}");
            yield return new WaitForSeconds(8f);
            p = Player.m_localPlayer;
            if (p == null) { L("no player"); yield break; }
            p.m_godMode = true;
            if (GameCamera.instance != null) GameCamera.instance.m_distance = 4.5f;
            if (EffectsOnly)
            {
                yield return Guarded(EffectsRoutine(), CleanUpEffects);
                yield return Quit();
                yield break;
            }

            SetTime(0.5f);
            _self = p;
            BepInEx.Logging.Logger.Listeners.Add(new ProblemListener());
            Application.logMessageReceived += OnUnityLog;
            // Grass would hide the lying bodies (only in memory, the settings stay as they are).
            ClutterSystem.instance.m_quality = ClutterSystem.Quality.Off;
            ClutterSystem.instance.ClearAll();

            // 1. Find a flat, dry, empty spot (the spawn has stones and the altar).
            var lie = EmoteRegistry.Get("lie_t");
            Vector3 best = p.transform.position;
            bool found = false;
            for (int ring = 0; ring <= 12 && !found; ring++)
            for (int i = 0; i < Mathf.Max(1, ring * 8) && !found; i++)
            {
                float ang = i * Mathf.PI * 2f / Mathf.Max(1, ring * 8);
                Vector3 c = p.transform.position + new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * ring * 4f;
                c.y = ZoneSystem.instance.GetSolidHeight(c);
                var frame = Quaternion.identity;
                bool ok = true;
                foreach (var def in EmoteRegistry.All)
                    if (!SessionManager.PlanRoles(def, c, frame, out _, out _, out _, out _, out _)) { ok = false; break; }
                if (ok) { best = c; found = true; }
            }
            L($"flat spot found={found} at {best}");
            if (found)
            {
                p.transform.position = best + Vector3.up * 0.3f;
                p.transform.rotation = Quaternion.identity;
                p.m_body.position = p.transform.position;
                p.m_body.linearVelocity = Vector3.zero;
                yield return new WaitForSeconds(3f);
            }
            L("start " + State(p));
            yield return Shot("00_standing");

            if (!PairsOnly)
            {
            // 2. Wheel opens on the hotkey path.
            CoupleWheel.OpenWheel();
            yield return new WaitForSeconds(1.2f);
            var radial = Hud.instance.m_radialMenu;
            L($"wheel: inRadial={Hud.InRadial()} config={(radial.CurrentConfig as UnityEngine.Object)?.name ?? radial.CurrentConfig?.GetType().Name} title='{radial.m_elementInfo?.m_title?.text}'");
            yield return Shot("01_wheel");
            radial.QueuedClose();
            yield return new WaitForSeconds(1f);
            L($"wheel closed: inRadial={Hud.InRadial()}");

            // 3. Real start with nobody around -> validation message.
            SessionManager.TryStart(EmoteRegistry.Get("hug"));
            L("TryStart(hug) alone -> last message: '" + SessionManager.LastMessage + "', session=" + (SessionManager.Current != null));
            yield return Shot("02_no_partner_msg");

            // 3b. Pose calibration: where do head/hips/knees end up in the vanilla poses (root space)?
            foreach (var (mode, name) in new[] { ("attach", "attach_bed"), ("attach", "attach_chair"), ("emote", "sit"), ("emote", "relax"), ("emote", "rest") })
            {
                p.transform.rotation = Quaternion.identity;
                GameObject anchor = null;
                if (mode == "attach")
                {
                    anchor = new GameObject("CE_calib");
                    anchor.transform.SetPositionAndRotation(p.transform.position, Quaternion.identity);
                    p.AttachStart(anchor.transform, null, true, false, false, name, Vector3.up * 0.1f, null);
                }
                else p.StartEmote(name, false);
                yield return new WaitForSeconds(name == "attach_bed" ? 4f : 2.5f); // leaving the bed pose earlier freezes the character (vanilla)
                L($"calib {name}: {Commands.Measure(p)}");
                yield return Shot("calib_" + name);
                if (anchor != null) { p.AttachStop(); Object.Destroy(anchor); }
                else p.StopEmote();
                yield return new WaitForSeconds(1.2f);
            }

            }
            yield return PairShots(p);
            if (PairsOnly) { L($"RESULT: {_passed} passed, {_failed} failed"); yield return Quit(); yield break; }
            if (found) { p.transform.position = best + Vector3.up * 0.2f; p.m_body.position = p.transform.position; }
            var driver = p.GetComponent<PoseDriver>();

            // 4. Every pose in solo mode, both roles; then end it the vanilla way (movement input).
            int n = 3;
            foreach (var def in EmoteRegistry.All)
            foreach (bool asA in new[] { true, false })
            {
                string tag = $"{n:00}_{def.Id}_{(asA ? "A" : "B")}";
                n++;
                p.transform.rotation = Quaternion.identity;
                yield return new WaitForSeconds(0.5f);
                string r = SessionManager.StartSolo(def, asA);
                L($"{tag}: {r}");
                yield return new WaitForSeconds(Plugin.AlignTime.Value + 1.8f);
                L($"{tag} active: {State(p)} inEmote={p.InEmote()} body: {Commands.Measure(p)}");
                Check(SessionManager.Current != null && SessionManager.Current.Def == def, tag + ": the pose is active");
                int hearts = Object.FindObjectsByType<HeartsEffect>(FindObjectsSortMode.None).Length;
                Check(hearts > 0 == (asA && def.Effect == EmoteEffect.Hearts), tag + ": hearts only above A of an emote with hearts", hearts.ToString());
                bool custom = AnimationBundle.GetClip((asA ? def.RoleA : def.RoleB).ClipName) != null;
                Check(driver.ClipWeight == (custom ? 1f : -1f), tag + (custom ? ": own animation fully blended in" : ": no own animation"), driver.ClipWeight.ToString("0.00"));
                yield return Shot(tag);
                // Movement input, exactly as PlayerController would send it.
                p.SetControls(Vector3.forward, false, false, false, false, false, false, false, false, false, false, false);
                yield return null;
                p.SetControls(Vector3.zero, false, false, false, false, false, false, false, false, false, false, false);
                // A lying pose ends only after the character has lain down (SessionManager.MinBedTime).
                float asked = Time.time;
                while (SessionManager.Current != null && Time.time - asked < 6f) yield return null;
                Check(SessionManager.Current == null, tag + ": movement ends it", $"after {Time.time - asked:0.0} s");
                if (custom) Check(driver.ClipWeight > 0f && driver.ClipWeight <= 1f, tag + ": starts to blend out", driver.ClipWeight.ToString("0.00"));
                asked = Time.time;
                while (!(p.CanMove() && !p.IsAttached()) && Time.time - asked < 6f) yield return null;
                Check(p.CanMove() && !p.IsAttached(), tag + ": gets up and is free to move", $"after {Time.time - asked:0.0} s");
                L($"{tag} after move: {State(p)}");
                SessionManager.End("cleanup", false);
                yield return new WaitForSeconds(0.6f);
                Check(driver.ClipWeight == -1f, tag + ": the own animation is gone afterwards", driver.ClipWeight.ToString("0.00"));
                if (found)
                {
                    p.transform.position = best + Vector3.up * 0.2f;
                    p.m_body.position = p.transform.position;
                }
                yield return new WaitForSeconds(0.8f);
            }

            // 4b. Interrupted while blending in, and a new emote while the old one blends out.
            foreach (string first in new[] { "hug", "lie_t", "lie_back" })
            {
                SessionManager.StartSolo(EmoteRegistry.Get(first), true);
                yield return new WaitForSeconds(0.25f);
                Check(driver.ClipWeight > 0f && driver.ClipWeight < 1f, first + ": half blended in after 0.25 s", driver.ClipWeight.ToString("0.00"));
                SessionManager.End(null, false);
                for (float t = 0f; SessionManager.Current != null && t < 6f; t += Time.deltaTime) yield return null;
                yield return new WaitForSeconds(0.1f);
                L($"{first} interrupted, then kiss: {SessionManager.StartSolo(EmoteRegistry.Get("kiss"), true)}");
                yield return new WaitForSeconds(0.3f);
                SessionManager.End(null, false);
                yield return new WaitForSeconds(4f);
                Check(driver.ClipWeight == -1f && p.CanMove() && !p.IsAttached(), first + ": free after an interrupted start", $"{driver.ClipWeight:0.00} canMove={p.CanMove()}");
            }

            // 5. Timeout of a short emote (kiss) without moving.
            p.transform.rotation = Quaternion.identity;
            string k = SessionManager.StartSolo(EmoteRegistry.Get("kiss"), true);
            L("kiss timeout test: " + k);
            float t0 = Time.time;
            while (SessionManager.Current != null && Time.time - t0 < 15f) yield return null;
            Check(SessionManager.Current == null, "the kiss ends by itself");
            L($"kiss ended by itself after {Time.time - t0:0.0}s (configured {Plugin.KissDuration.Value}s + align {Plugin.AlignTime.Value}s)");
            Check(Problems.Count == 0, "no exceptions or warnings of this mod", string.Join(" | ", Problems));
            L($"RESULT: {_passed} passed, {_failed} failed");

            yield return Quit();
        }

        /// <summary>Both roles at once: the player as A and a stand-in as B, posed only through its ZDO, as on another computer.</summary>
        private static IEnumerator PairShots(Player p)
        {
            // A flat floor as in a house: only a collider and a mesh on the layer of building pieces, not a real piece.
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "CETest_Floor";
            floor.layer = LayerMask.NameToLayer("piece");
            floor.transform.position = OnGround(p.transform.position) + Vector3.up * 0.4f;
            floor.transform.localScale = new Vector3(9f, 0.6f, 9f);
            floor.GetComponent<MeshRenderer>().sharedMaterial = new Material(Shader.Find("Sprites/Default")) { color = new Color(0.45f, 0.4f, 0.35f) };
            p.transform.position = floor.transform.position + Vector3.up * 0.4f;
            p.m_body.position = p.transform.position;
            yield return new WaitForSeconds(1.5f);
            yield return LogMuscles("standing", "A", p);
            // Every emote as a man and a woman, the kiss also as the other couples: the lips have to meet for all of them.
            var couples = new System.Collections.Generic.List<(CoupleEmoteDef def, int a, int b)>();
            foreach (var def in EmoteRegistry.All) couples.Add((def, 0, 1));
            foreach (var (a, b) in new[] { (0, 0), (1, 0), (1, 1) }) couples.Add((EmoteRegistry.Get("kiss"), a, b));
            foreach (var (def, modelA, modelB) in couples)
            {
                if (AnimationBundle.GetClip(def.RoleA.ClipName) == null) continue; // placeholders did not change
                string shots = (modelA, modelB) == (0, 1) ? def.Id : $"{def.Id}{"mf"[modelA]}{"mf"[modelB]}";
                p.m_nview.GetZDO().Set(ZDOVars.s_modelIndex, modelA);
                p.transform.rotation = Quaternion.identity;
                Vector3 start = p.transform.position, middle = start + Vector3.forward * 0.4f;
                _other = CreateStandIn(start + Vector3.forward * 0.9f, Vector3.back);
                _other.m_nview.GetZDO().Set(ZDOVars.s_modelIndex, modelB); // 1 = the female body
                yield return new WaitForSeconds(1.5f);
                Physics.IgnoreCollision(p.m_collider, _other.m_collider, true);
                // As StartSolo plans it, from where the player stands now.
                p.transform.rotation = Quaternion.identity;
                middle = p.transform.position + Vector3.forward * 0.4f;
                if (!SessionManager.PlanRoles(def, middle, Quaternion.identity, out _, out _, out var posB, out var rotB, out string why, p, _other)) { Check(false, def.Id + ": room for both", why); RemoveStandIn(); continue; }
                bool low = def.RoleA.Mode != BodyMode.Stand;
                _viewAt = middle + Vector3.up * (low ? 0.3f : 1.1f);
                Vector3 side = middle + new Vector3(low ? 2.1f : 1.9f, low ? 1.3f : 1.5f, low ? 1.2f : 0.7f), other = middle + new Vector3(-2.0f, low ? 1.6f : 1.7f, -0.6f);
                _viewFrom = side;
                string r = SessionManager.StartSolo(def, true);
                if (SessionManager.Current != null) SessionManager.Current.Duration = 0f; // the pictures take longer than a kiss
                var zdo = _other.m_nview.GetZDO();
                Vector3 from = _other.transform.position;
                Quaternion turned = _other.transform.rotation;
                zdo.Set(SessionManager.PoseKey, $"{def.Id}|B|0|1");
                L($"pair {shots}: {r}; B at {posB}");
                float t = 0f;
                int shot = 0;
                while (t < 3f)
                {
                    float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / Plugin.AlignTime.Value));
                    PinOther(zdo, Vector3.Lerp(from, posB, k), Quaternion.Slerp(turned, rotB, k));
                    if (shot < 4 && t >= new[] { 0.15f, 0.3f, 0.6f, 2.2f }[shot]) Snap($"pair_{shots}_{++shot}in");
                    if (shot == 4 && t > 2.4f) _viewFrom = other;
                    if (shot == 4 && t > 2.6f) { shot++; Snap($"pair_{shots}_5other"); }
                    yield return null;
                    t += Time.deltaTime;
                }
                if (def.Id == "kiss")
                {
                    yield return new WaitForEndOfFrame();
                    Vector3 lipsA = Lips(p, modelA), lipsB = Lips(_other, modelB), apart = lipsB - lipsA;
                    L($"LIPS {shots}: A {(lipsA - middle).ToString("F4")} B {(lipsB - middle).ToString("F4")} apart {(apart * 1000f).ToString("F1")} mm");
                    L($"LIPS {shots}: heads A {(Bone(p, HumanBodyBones.Head) - p.transform.position).ToString("F4")} B {(Bone(_other, HumanBodyBones.Head) - _other.transform.position).ToString("F4")}"
                        + $", hips A {(Bone(p, HumanBodyBones.Hips) - p.transform.position).ToString("F4")} B {(Bone(_other, HumanBodyBones.Hips) - _other.transform.position).ToString("F4")}"
                        + $", roots A {(p.transform.position - middle).ToString("F4")} B {(_other.transform.position - middle).ToString("F4")}");
                    Check(apart.magnitude < 0.006f, shots + ": the lips meet", (apart * 1000f).ToString("F1") + " mm");
                }
                // Close-ups of the feet and the faces, with the muscles as they really are in the game.
                foreach (var who in new[] { p, _other })
                {
                    string role = who == p ? "A" : "B";
                    yield return LogMuscles(shots, role, who);
                    foreach (string part in new[] { "feet", "face" })
                    {
                        var anim = who.m_animator;
                        Vector3 head = anim.GetBoneTransform(HumanBodyBones.Head).position, hips = anim.GetBoneTransform(HumanBodyBones.Hips).position;
                        Vector3 feet = (anim.GetBoneTransform(HumanBodyBones.LeftFoot).position + anim.GetBoneTransform(HumanBodyBones.RightFoot).position) * 0.5f;
                        if (part == "feet")
                        {
                            Vector3 way = Vector3.ProjectOnPlane(low ? feet - hips : who.transform.forward, Vector3.up).normalized;
                            _viewAt = feet;
                            _viewFrom = feet + way * 2f + Vector3.Cross(Vector3.up, way) * 2f + Vector3.up * 1.7f;
                        }
                        else
                        {
                            Vector3 way = Vector3.ProjectOnPlane(hips - head, Vector3.up);
                            bool lies = way.magnitude > 0.4f;
                            _viewAt = head + (lies ? Vector3.up * 0.05f : Vector3.up * 0.08f + who.transform.forward * 0.08f);
                            _viewFrom = head + (lies ? Vector3.up * 2.8f + way.normalized * 1.2f
                                : low ? who.transform.forward * 2.4f + who.transform.right * 1.8f - Vector3.up * 0.1f : who.transform.forward * 0.6f + who.transform.right * 3f);
                        }
                        _viewFov = part == "feet" ? 22f : 12f;
                        for (float until = t + 0.35f; t < until; t += Time.deltaTime) { PinOther(zdo, posB, rotB); yield return null; }
                        Snap($"close_{shots}_{role}_{part}");
                        yield return null;
                    }
                }
                _viewFov = 0f;
                _viewAt = middle + Vector3.up * (low ? 0.3f : 1.1f);
                Check(p.GetComponent<PoseDriver>().ClipWeight == 1f && _other.GetComponent<PoseDriver>().ClipWeight == 1f, def.Id + ": both play the own animation");
                _viewFrom = side;
                SessionManager.End(null, false);
                while (SessionManager.Current != null && t < 12f) { PinOther(zdo, posB, rotB); yield return null; t += Time.deltaTime; }
                zdo.Set(SessionManager.PoseKey, "");
                for (t = 0f, shot = 0; t < 3f; t += Time.deltaTime)
                {
                    PinOther(zdo, posB, rotB);
                    if (shot < 3 && t >= new[] { 0.15f, 0.3f, 0.8f }[shot]) Snap($"pair_{shots}_{6 + shot++}out");
                    yield return null;
                }
                Check(p.GetComponent<PoseDriver>().ClipWeight == -1f && _other.GetComponent<PoseDriver>().ClipWeight == -1f, def.Id + ": both blended out");
                RemoveStandIn();
                _viewFrom = null;
                p.transform.position = start;
                p.m_body.position = start;
                yield return new WaitForSeconds(1f);
            }
            p.m_nview.GetZDO().Set(ZDOVars.s_modelIndex, 0);
            Object.Destroy(floor);
            yield return null;
        }

        /// <summary>The legs and the jaw as the game draws them, to compare with unity/Poses/*.json.</summary>
        private static IEnumerator LogMuscles(string id, string role, Player who)
        {
            yield return new WaitForEndOfFrame();
            var anim = who.m_animator;
            var pose = new HumanPose();
            using (var handler = new HumanPoseHandler(anim.avatar, anim.transform)) handler.GetHumanPose(ref pose);
            var names = HumanTrait.MuscleName;
            for (int i = 0; i < names.Length; i++)
                if (names[i].Contains("Leg") || names[i].Contains("Foot") || names[i].Contains("Toes") || names[i].Contains("Jaw"))
                    L(string.Format(System.Globalization.CultureInfo.InvariantCulture, "MUSCLE;{0};{1};{2};{3:0.000}", id, role, names[i], pose.muscles[i]));
        }

        private static Vector3 Bone(Player p, HumanBodyBones bone) => p.m_animator.GetBoneTransform(bone).position;

        /// <summary>The middle of the closed lips, measured on both bodies from the head bone in the T-pose (x right, y up, z forward).</summary>
        private static Vector3 Lips(Player p, int model)
        {
            var head = p.m_animator.GetBoneTransform(HumanBodyBones.Head);
            var lips = model == 1 ? new Vector3(0.005f, 0.062f, 0.1525f) : new Vector3(0.005f, 0.066f, 0.1625f);
            return head.position + head.rotation * Quaternion.Inverse(HeadInTPose) * lips;
        }
        private static readonly Quaternion HeadInTPose = Quaternion.Euler(0.6f, 90f, 15.4f);

        private static void PinOther(ZDO zdo, Vector3 position, Quaternion rotation)
        {
            zdo.SetPosition(position);
            zdo.SetRotation(rotation);
            _other.transform.SetPositionAndRotation(position, rotation);
            _other.m_body.position = position;
            _other.m_body.rotation = rotation;
            _other.m_body.linearVelocity = Vector3.zero;
        }

        private static IEnumerator Quit()
        {
            L("done; quitting");
            yield return new WaitForSeconds(1f);
            if (Environment.GetEnvironmentVariable("COUPLES_EMOTES_AUTOTEST_NOQUIT") != "1") Application.Quit();
        }
    }
}

#endif
