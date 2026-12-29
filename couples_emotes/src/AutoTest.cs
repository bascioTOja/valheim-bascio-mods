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

            // 4. Every pose in solo mode, both roles; then end it the vanilla way (movement input).
            int n = 3;
            foreach (var def in EmoteRegistry.All)
            foreach (bool asA in new[] { true, false })
            {
                if (def.Symmetric && !asA && def.RoleA.Procedural == def.RoleB.Procedural && def.RoleA.Mode == BodyMode.Stand) continue;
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
                Check(hearts > 0 == (def.Effect == EmoteEffect.Hearts), tag + ": hearts only for an emote with hearts", hearts.ToString());
                yield return Shot(tag);
                // Movement input, exactly as PlayerController would send it.
                p.SetControls(Vector3.forward, false, false, false, false, false, false, false, false, false, false, false);
                yield return null;
                p.SetControls(Vector3.zero, false, false, false, false, false, false, false, false, false, false, false);
                // A lying pose ends only after the character has lain down (SessionManager.MinBedTime).
                float asked = Time.time;
                while (SessionManager.Current != null && Time.time - asked < 6f) yield return null;
                Check(SessionManager.Current == null, tag + ": movement ends it", $"after {Time.time - asked:0.0} s");
                asked = Time.time;
                while (!(p.CanMove() && !p.IsAttached()) && Time.time - asked < 6f) yield return null;
                Check(p.CanMove() && !p.IsAttached(), tag + ": gets up and is free to move", $"after {Time.time - asked:0.0} s");
                L($"{tag} after move: {State(p)}");
                SessionManager.End("cleanup", false);
                yield return new WaitForSeconds(0.5f);
                if (found)
                {
                    p.transform.position = best + Vector3.up * 0.2f;
                    p.m_body.position = p.transform.position;
                }
                yield return new WaitForSeconds(0.8f);
            }

            // 5. Timeout of a short emote (kiss) without moving.
            p.transform.rotation = Quaternion.identity;
            string k = SessionManager.StartSolo(EmoteRegistry.Get("kiss"), true);
            L("kiss timeout test: " + k);
            float t0 = Time.time;
            while (SessionManager.Current != null && Time.time - t0 < 15f) yield return null;
            Check(SessionManager.Current == null, "the kiss ends by itself");
            L($"kiss ended by itself after {Time.time - t0:0.0}s (configured {Plugin.KissDuration.Value}s + align {Plugin.AlignTime.Value}s)");
            L($"RESULT: {_passed} passed, {_failed} failed");

            yield return Quit();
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
