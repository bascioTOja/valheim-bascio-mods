using HarmonyLib;
using UnityEngine;

namespace CouplesEmotes
{
    /// <summary>
    /// State machine for the local player's side of a couple emote:
    /// Idle -> Validation (initiator only) -> Aligning (smooth slide) -> Active -> End.
    /// Each client only ever moves and animates its OWN player (the owner of that ZDO), which is why both players need
    /// the mod: the initiator sends the start RPC to the partner's client, and that client poses the partner.
    /// What everybody sees is synced by vanilla (transform, attach animation bools) plus one ZDO string per player
    /// (PoseKey) that drives the procedural overlay, hearts and labels on every client with the mod.
    /// </summary>
    public static class SessionManager
    {
        public const string RpcStart = "CouplesEmotes_Start";
        public const string RpcEnd = "CouplesEmotes_End";
        public static readonly int PoseKey = "CouplesEmotes.pose".GetStableHashCode();

        public enum Phase { Aligning, Active }

        public class Session
        {
            public int Id;
            public CoupleEmoteDef Def;
            public RolePose Pose;
            public bool IsA;
            public bool Solo; // test mode without a partner
            public ZDOID PartnerZdo;
            public long PartnerPeer;
            public long PartnerPlayerId;
            public string PartnerName;
            public Vector3 StartPos, TargetPos;
            public Quaternion StartRot, TargetRot;
            public float StartTime;
            public float Duration;
            public Phase Phase;
            public GameObject Anchor;
            public float PartnerMissingSince = -1f;
            public float ActiveSince;
            public bool EndRequested, EndNotify;
            public string EndReason;
        }

        internal static Session Current;
        public static bool LocalInSession => Current != null;

        private static bool _rpcRegistered;

        // ---------------------------------------------------------------- RPC registration

        [HarmonyPatch(typeof(Game), nameof(Game.Start))]
        private static class Game_Start_Patch
        {
            private static void Postfix()
            {
                _rpcRegistered = false;
                RegisterRpcs();
            }
        }

        private static void RegisterRpcs()
        {
            if (_rpcRegistered || ZRoutedRpc.instance == null) return;
            ZRoutedRpc.instance.Register<ZPackage>(RpcStart, OnRpcStart);
            ZRoutedRpc.instance.Register<ZPackage>(RpcEnd, OnRpcEnd);
            KissCommand.RegisterRpc();
            ChatEffects.RegisterRpc();
            _rpcRegistered = true;
            Plugin.Debug("RPCs registered");
        }

        // ---------------------------------------------------------------- validation helpers

        /// <summary>False + the text key of the reason (a key, because the partner's refusal is shown in the initiator's language).</summary>
        internal static bool CanPose(Player p, out string reasonKey)
        {
            reasonKey = null;
            if (p == null) { reasonKey = "why.no_player"; return false; }
            if (p.IsDead()) { reasonKey = "why.dead"; return false; }
            if (p.InPlaceMode()) { reasonKey = "why.building"; return false; }
            if (p.IsAttached() || p.IsAttachedToShip() || p.IsSleeping()) { reasonKey = "why.attached"; return false; }
            if (p.IsSwimming() || p.InWater()) { reasonKey = "why.swimming"; return false; }
            if (!p.IsOnGround()) { reasonKey = "why.airborne"; return false; }
            if (p.InAttack() || p.IsDrawingBow() || p.IsBlocking()) { reasonKey = "why.fighting"; return false; }
            if (p.IsTeleporting() || p.InCutscene() || p.InDebugFlyMode()) { reasonKey = "why.not_now"; return false; }
            return true;
        }

        private static float Angle2D(Vector3 forward, Vector3 toTarget)
        {
            forward.y = 0f; toTarget.y = 0f;
            if (toTarget.sqrMagnitude < 0.0001f) return 0f;
            return Vector3.Angle(forward, toTarget);
        }

        /// <summary>Nearest other player within range that is in front of us and facing us. Null + reason if none.</summary>
        internal static Player FindPartner(Player self, out string reason)
        {
            reason = null;
            Player best = null;
            float bestDist = float.MaxValue;
            bool anyInRange = false, facingFail = false;
            foreach (var other in Player.GetAllPlayers())
            {
                if (other == null || other == self) continue;
                Vector3 d = other.transform.position - self.transform.position;
                if (Mathf.Abs(d.y) > 1.0f) continue;
                d.y = 0f;
                float dist = d.magnitude;
                if (dist > Plugin.MaxDistance.Value) continue;
                anyInRange = true;
                bool aFacesB = Angle2D(self.transform.forward, d) <= Plugin.FacingAngle.Value;
                bool bFacesA = Angle2D(other.transform.forward, -d) <= Plugin.FacingAngle.Value;
                if (!aFacesB || !bFacesA) { facingFail = true; continue; }
                if (dist < bestDist) { bestDist = dist; best = other; }
            }
            if (best == null)
                reason = !anyInRange ? Lang.T("msg.nobody", Plugin.MaxDistance.Value.ToString("0.#"))
                    : Lang.T(facingFail ? "msg.face_each_other" : "msg.no_partner");
            return best;
        }

        internal static string GetPose(Player p)
        {
            var zdo = p?.m_nview?.GetZDO();
            return zdo == null ? "" : zdo.GetString(PoseKey, "");
        }

        /// <summary>World position/rotation of one role, given the pair frame.</summary>
        internal static void RoleWorld(Vector3 origin, Quaternion frame, RolePose pose, out Vector3 pos, out Quaternion rot)
        {
            pos = origin + frame * pose.Offset;
            rot = frame * Quaternion.Euler(0f, pose.Yaw, 0f);
        }

        internal static readonly int GroundMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain", "vehicle");
        internal static readonly int ObstacleMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "vehicle");

        internal static bool GroundHeight(Vector3 p, out float h)
        {
            h = p.y;
            if (Physics.Raycast(p + Vector3.up * 1.2f, Vector3.down, out var hit, 3f, GroundMask, QueryTriggerInteraction.Ignore))
            {
                h = hit.point.y;
                return true;
            }
            return false;
        }

        /// <summary>Snaps the role's root to the ground under it (+ Offset.y) and rejects water and walls between
        /// the pair's centre and the role's spot. There is deliberately no flatness check (user request, round 2).</summary>
        internal static bool ValidateSpace(RolePose pose, Vector3 pairCenter, ref Vector3 pos, out string reason)
        {
            reason = null;
            if (GroundHeight(pos, out float rootH)) pos.y = rootH + pose.Offset.y;
            else rootH = pos.y - pose.Offset.y;
            float water = ZoneSystem.instance != null ? ZoneSystem.instance.m_waterLevel : 30f;
            if (rootH < water + 0.1f) { reason = Lang.T("msg.water"); return false; }
            Vector3 from = pairCenter + Vector3.up * 0.6f, to = new Vector3(pos.x, rootH + 0.6f, pos.z);
            if ((to - from).sqrMagnitude > 0.01f && Physics.Linecast(from, to, ObstacleMask, QueryTriggerInteraction.Ignore))
            {
                reason = Lang.T("msg.blocked");
                return false;
            }
            return true;
        }

        // ---------------------------------------------------------------- start (initiator side)

        internal static void TryStart(CoupleEmoteDef def)
        {
            var self = Player.m_localPlayer;
            if (self == null) return;
            if (Current != null) { Msg(Lang.T("msg.in_emote")); return; }
            if (!CanPose(self, out string why)) { Msg(Lang.T(why)); return; }

            var partner = FindPartner(self, out why);
            if (partner == null) { Msg(why); return; }
            if (partner.IsDead()) { Msg(Lang.T("msg.partner_cannot")); return; }
            if (!string.IsNullOrEmpty(GetPose(partner))) { Msg(Lang.T("msg.partner_busy", partner.GetPlayerName())); return; }

            Vector3 a = self.transform.position, b = partner.transform.position;
            Vector3 axis = b - a; axis.y = 0f;
            if (axis.sqrMagnitude < 0.0001f) axis = self.transform.forward;
            Quaternion frame = Quaternion.LookRotation(axis.normalized, Vector3.up);
            Vector3 origin = (a + b) * 0.5f;

            if (!PlanRoles(def, origin, frame, out var posA, out var rotA, out var posB, out var rotB, out why, self, partner)) { Msg(why); return; }

            int id = Random.Range(1, int.MaxValue);
            float duration = def.Duration();
            long peer = partner.m_nview.GetZDO().GetOwner();

            var pkg = new ZPackage();
            pkg.Write(1); // protocol version
            pkg.Write(id);
            pkg.Write(def.Id);
            pkg.Write(self.GetZDOID());
            pkg.Write(partner.GetZDOID());
            pkg.Write(posB);
            pkg.Write(rotB);
            pkg.Write(duration);
            pkg.Write(self.GetPlayerName());
            pkg.Write(self.GetPlayerID());
            ZRoutedRpc.instance.InvokeRoutedRPC(peer, RpcStart, pkg);
            Plugin.Debug($"Start {def.Id} session {id} -> peer {peer} ({partner.GetPlayerName()})");

            Begin(self, new Session
            {
                Id = id, Def = def, Pose = EmoteRegistry.ResolvePose(def, true), IsA = true,
                PartnerZdo = partner.GetZDOID(), PartnerPeer = peer, PartnerName = partner.GetPlayerName(),
                PartnerPlayerId = partner.GetPlayerID(),
                TargetPos = posA, TargetRot = rotA, Duration = duration,
            });
            Msg(Lang.T("msg.started", def.DisplayName, partner.GetPlayerName()), MessageHud.MessageType.TopLeft);
        }

        private static RolePose CloserIfFemale(CoupleEmoteDef def, RolePose pose, Player player)
        {
            if (def.FemaleCloser == 0f || player == null || player.m_visEquipment == null || player.m_visEquipment.GetModelIndex() != 1) return pose;
            pose = pose.Clone();
            pose.Offset += Quaternion.Euler(0f, pose.Yaw, 0f) * new Vector3(0f, 0f, def.FemaleCloser);
            return pose;
        }

        internal static bool PlanRoles(CoupleEmoteDef def, Vector3 origin, Quaternion frame,
            out Vector3 posA, out Quaternion rotA, out Vector3 posB, out Quaternion rotB, out string why,
            Player playerA = null, Player playerB = null)
        {
            var pa = CloserIfFemale(def, EmoteRegistry.ResolvePose(def, true), playerA);
            var pb = CloserIfFemale(def, EmoteRegistry.ResolvePose(def, false), playerB);
            RoleWorld(origin, frame, pa, out posA, out rotA);
            RoleWorld(origin, frame, pb, out posB, out rotB);
            if (!ValidateSpace(pa, origin, ref posA, out why)) return false;
            if (!ValidateSpace(pb, origin, ref posB, out why)) return false;
            return true;
        }

        /// <summary>Test mode for one player: pose the local player as role A or B against an imaginary partner
        /// standing 0.8 m in front. Runs the same validation, alignment and end-on-move code as the real thing.</summary>
        internal static string StartSolo(CoupleEmoteDef def, bool asA)
        {
            var self = Player.m_localPlayer;
            if (self == null) return "no local player";
            if (Current != null) End("solo restart", notifyPartner: false);
            if (!CanPose(self, out string why)) return Lang.T(why);
            Vector3 fwd = self.transform.forward; fwd.y = 0f; fwd.Normalize();
            Vector3 me = self.transform.position, other = me + fwd * 0.8f;
            // As B we pretend the imaginary partner stands in front of us and is the initiator.
            Vector3 a = asA ? me : other, b = asA ? other : me;
            Quaternion frame = Quaternion.LookRotation((b - a).normalized, Vector3.up);
            if (!PlanRoles(def, (a + b) * 0.5f, frame, out var posA, out var rotA, out var posB, out var rotB, out why,
                    asA ? self : null, asA ? null : self)) return why;
            Begin(self, new Session
            {
                Id = Random.Range(1, int.MaxValue), Def = def, Pose = EmoteRegistry.ResolvePose(def, asA), IsA = asA, Solo = true,
                TargetPos = asA ? posA : posB, TargetRot = asA ? rotA : rotB, Duration = def.Duration(), PartnerName = "(solo)",
            });
            return $"solo {def.Id} as {(asA ? "A" : "B")}: target {(asA ? posA : posB)} yaw {(asA ? rotA : rotB).eulerAngles.y:0}";
        }

        // ---------------------------------------------------------------- start (partner side)

        private static void OnRpcStart(long sender, ZPackage pkg)
        {
            int ver = pkg.ReadInt();
            int id = pkg.ReadInt();
            string emoteId = pkg.ReadString();
            ZDOID initiator = pkg.ReadZDOID();
            ZDOID target = pkg.ReadZDOID();
            Vector3 pos = pkg.ReadVector3();
            Quaternion rot = pkg.ReadQuaternion();
            float duration = pkg.ReadSingle();
            string initiatorName = pkg.ReadString();
            long initiatorPlayerId = pkg.ReadLong();

            var self = Player.m_localPlayer;
            Plugin.Debug($"RPC start v{ver} {emoteId} session {id} from {initiatorName} (peer {sender})");
            if (self == null || self.GetZDOID() != target) return;

            var def = EmoteRegistry.Get(emoteId);
            string why = null;
            if (def == null) why = "why.unknown_emote";
            else if (Current != null) why = "why.busy";
            else if (!CanPose(self, out why)) { }
            if (why != null)
            {
                SendRefusal(sender, id, self.GetPlayerName(), why);
                return;
            }

            Begin(self, new Session
            {
                Id = id, Def = def, Pose = EmoteRegistry.ResolvePose(def, false), IsA = false,
                PartnerZdo = initiator, PartnerPeer = sender, PartnerName = initiatorName, PartnerPlayerId = initiatorPlayerId,
                TargetPos = pos, TargetRot = rot, Duration = duration,
            });
            Msg(Lang.T("msg.invited", initiatorName, def.DisplayName));
        }

        private static void OnRpcEnd(long sender, ZPackage pkg)
        {
            int id = pkg.ReadInt();
            string reason = pkg.ReadString();
            // Since 1.1.0 a refusal also carries who refused and why as a key: show it in our own language.
            if (pkg.GetPos() < pkg.Size())
            {
                string name = pkg.ReadString(), key = pkg.ReadString();
                if (LangTable.Has(key)) reason = $"{name}: {Lang.T(key)}";
            }
            Plugin.Debug($"RPC end session {id} from peer {sender}: {reason}");
            if (Current == null || Current.Id != id) return;
            End(reason, notifyPartner: false);
        }

        private static void SendEnd(long peer, int id, string reason)
        {
            if (ZRoutedRpc.instance == null || peer == 0) return;
            var pkg = new ZPackage();
            pkg.Write(id);
            pkg.Write(reason ?? "");
            ZRoutedRpc.instance.InvokeRoutedRPC(peer, RpcEnd, pkg);
        }

        /// <summary>The partner's "can't do it". The ready-made text comes first for 1.0.x, which ignores what follows it.</summary>
        private static void SendRefusal(long peer, int id, string name, string reasonKey)
        {
            if (ZRoutedRpc.instance == null || peer == 0) return;
            var pkg = new ZPackage();
            pkg.Write(id);
            pkg.Write($"{name}: {Lang.T(reasonKey)}");
            pkg.Write(name);
            pkg.Write(reasonKey);
            ZRoutedRpc.instance.InvokeRoutedRPC(peer, RpcEnd, pkg);
        }

        // ---------------------------------------------------------------- run

        private static void Begin(Player self, Session s)
        {
            self.StopEmote();
            s.StartPos = self.transform.position;
            s.StartRot = self.transform.rotation;
            s.StartTime = Time.time;
            s.Phase = Phase.Aligning;
            Current = s;

            self.m_nview.GetZDO().Set(PoseKey, $"{s.Def.Id}|{(s.IsA ? "A" : "B")}|{s.PartnerPlayerId}|{s.Id}");

            if (s.Pose.Mode == BodyMode.Attach)
            {
                s.Anchor = new GameObject("CouplesEmotes_Anchor");
                s.Anchor.transform.SetPositionAndRotation(s.StartPos, s.StartRot);
                self.AttachStart(s.Anchor.transform, null, true, false, false, s.Pose.AttachAnimation, Vector3.up * 0.1f, null);
            }
            Plugin.Debug($"Begin {s.Def.Id} as {(s.IsA ? "A" : "B")} at {s.TargetPos} yaw {s.TargetRot.eulerAngles.y:0}");
        }

        private static void SetBody(Player self, Vector3 pos, Quaternion rot)
        {
            self.transform.SetPositionAndRotation(pos, rot);
            if (self.m_body != null)
            {
                self.m_body.position = pos;
                self.m_body.rotation = rot;
                self.m_body.linearVelocity = Vector3.zero;
            }
        }

        internal static void Update()
        {
            var s = Current;
            if (s == null) return;
            var self = Player.m_localPlayer;
            if (self == null || self.IsDead() || self.IsTeleporting()) { EndDbg("dead/teleport"); return; }

            float t = Time.time - s.StartTime;
            float align = Mathf.Max(0.01f, Plugin.AlignTime.Value);
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / align));
            Vector3 pos = Vector3.Lerp(s.StartPos, s.TargetPos, k);
            Quaternion rot = Quaternion.Slerp(s.StartRot, s.TargetRot, k);

            if (s.Pose.Mode == BodyMode.Attach)
            {
                // Vanilla ends the attach on any movement input (Player.SetControls -> AttachStop).
                if (!self.IsAttached()) { EndDbg("attach stopped"); return; }
                if (s.Anchor != null) s.Anchor.transform.SetPositionAndRotation(pos, rot);
            }
            else if (s.Phase == Phase.Aligning)
            {
                SetBody(self, pos, rot);
            }
            // Active, non-attach: the body is pinned in the physics step (Player_FixedUpdate_Patch) and vanilla root
            // motion is blocked (Character_AddRootMotion_Patch); nothing to do here.
            if (s.Phase == Phase.Aligning && t >= align)
            {
                s.Phase = Phase.Active;
                s.ActiveSince = Time.time;
                if (s.Pose.Mode == BodyMode.Emote && !string.IsNullOrEmpty(s.Pose.VanillaEmote))
                {
                    bool ok = self.StartEmote(s.Pose.VanillaEmote, false);
                    Plugin.Debug($"StartEmote({s.Pose.VanillaEmote}) -> {ok}");
                    if (!ok) { End(Lang.T("why.not_now"), true); return; }
                }
            }
            // Vanilla stops an emote on movement (Player.UpdateEmote / SetControls); follow it.
            if (s.Pose.Mode == BodyMode.Emote && s.Phase == Phase.Active && Time.time - s.ActiveSince > 0.75f && !self.InEmote())
            {
                EndDbg("emote stopped");
                return;
            }

            if (s.EndRequested && !IsYoungAttach(s)) { End(s.EndReason, s.EndNotify || !s.Solo); return; }
            if (s.Duration > 0f && t >= s.Duration + align) { EndDbg("timeout"); return; }

            // Partner gone, or partner's client did not pick it up / already ended it.
            if (!s.Solo)
            {
                var partnerGo = ZNetScene.instance != null ? ZNetScene.instance.FindInstance(s.PartnerZdo) : null;
                var partner = partnerGo != null ? partnerGo.GetComponent<Player>() : null;
                bool ok = partner != null && !partner.IsDead() && GetPose(partner).EndsWith("|" + s.Id);
                if (ok) s.PartnerMissingSince = -1f;
                else if (t > 2.5f)
                {
                    if (s.PartnerMissingSince < 0f) s.PartnerMissingSince = Time.time;
                    else if (Time.time - s.PartnerMissingSince > 0.75f) { EndDbg("partner gone"); return; }
                }
            }
        }

        /// <summary>The bed pose needs this long (slide + lie-down transition) before it may end. Ending earlier leaves
        /// the animator in "Standing Up" with lying_down=true and the character frozen (seen live 2026-11-21).</summary>
        private const float MinBedTime = 3.6f;

        private static bool IsYoungAttach(Session s) =>
            s != null && s.Pose.Mode == BodyMode.Attach && Time.time - s.StartTime < MinBedTime;

        /// <summary>Movement / action input ends the pose for both. For a young attach pose the input is swallowed and
        /// the end is queued until the lie-down transition has finished; otherwise vanilla AttachStop does the rest.</summary>
        [HarmonyPatch(typeof(Player), nameof(Player.SetControls))]
        private static class Player_SetControls_Patch
        {
            private static void Prefix(Player __instance, ref Vector3 movedir, ref bool attack, ref bool attackHold, ref bool secondaryAttack,
                ref bool secondaryAttackHold, ref bool block, ref bool blockHold, ref bool jump, ref bool crouch, ref bool dodge)
            {
                var s = Current;
                if (s == null || __instance != Player.m_localPlayer) return;
                bool input = movedir != Vector3.zero || attack || secondaryAttack || block || blockHold || jump || crouch || dodge;
                if (!input) return;
                if (s.Pose.Mode == BodyMode.Attach)
                {
                    if (IsYoungAttach(s))
                    {
                        s.EndRequested = true;
                        movedir = Vector3.zero;
                        attack = attackHold = secondaryAttack = secondaryAttackHold = block = blockHold = jump = crouch = dodge = false;
                    }
                    return;
                }
                EndDbg("input");
            }
        }

        private static bool PinnedActive(Character c, out Session s)
        {
            s = Current;
            return s != null && c == Player.m_localPlayer && s.Pose.Mode != BodyMode.Attach && s.Phase == Phase.Active;
        }

        /// <summary>
        /// DRIFT FIX (round 3b). Vanilla adds the animator's root motion to the owner's body every step
        /// (CharacterAnimEvent.OnAnimatorMove -> Character.AddRootMotion). The lying emotes ("rest", "relax") carry a
        /// little root motion, so a posed body crept in one direction until the old 3 cm hold snapped it back:
        /// a slow slide plus a small jump, "from time to time". Attach poses never had it (vanilla pins them to the
        /// attach point), and "rest" only became a pose in round 3, which is why it showed up now.
        /// While posed, root motion is ignored ...
        /// </summary>
        [HarmonyPatch(typeof(Character), nameof(Character.AddRootMotion))]
        private static class Character_AddRootMotion_Patch
        {
            private static bool Prefix(Character __instance) => !PinnedActive(__instance, out _);
        }

        /// <summary>... and the body is pinned to its planned spot in every physics step (x/z exact, horizontal velocity
        /// zero, planned rotation), the same way vanilla pins attached players. Height stays free (gravity/ground).</summary>
        [HarmonyPatch(typeof(Player), nameof(Player.FixedUpdate))]
        private static class Player_FixedUpdate_Patch
        {
            private static void Postfix(Player __instance)
            {
                if (!PinnedActive(__instance, out var s)) return;
                var body = __instance.m_body;
                Vector3 pos = __instance.transform.position;
                pos.x = s.TargetPos.x;
                pos.z = s.TargetPos.z;
                __instance.transform.SetPositionAndRotation(pos, s.TargetRot);
                if (body != null)
                {
                    body.position = pos;
                    body.rotation = s.TargetRot;
                    var v = body.linearVelocity;
                    body.linearVelocity = new Vector3(0f, v.y, 0f);
                    body.angularVelocity = Vector3.zero;
                }
                ObstacleCollision.Step(__instance); // after the pin: it looks at the spot the body is held at
            }
        }

        private static void EndDbg(string cause)
        {
            Plugin.Debug("end cause: " + cause);
            End(null, true);
        }

        /// <summary>Vanilla turns the body toward the camera's look yaw (Character.UpdateRotation) even while an emote
        /// plays, so in "rest"/"relax"/standing poses the body drifted to wherever the player looked (seen live: partner at
        /// 146 instead of 343 in the T pose). Re-apply the planned rotation right after it; the camera stays free.</summary>
        [HarmonyPatch(typeof(Character), nameof(Character.UpdateRotation))]
        private static class Character_UpdateRotation_Patch
        {
            private static void Postfix(Character __instance)
            {
                var s = Current;
                if (s == null || s.Pose.Mode == BodyMode.Attach || s.Phase != Phase.Active) return;
                if (__instance != Player.m_localPlayer) return;
                __instance.transform.rotation = s.TargetRot;
                if (__instance.m_body != null) __instance.m_body.rotation = s.TargetRot;
            }
        }

        internal static void End(string reason, bool notifyPartner)
        {
            var s = Current;
            if (s == null) return;
            var me = Player.m_localPlayer;
            if (IsYoungAttach(s) && me != null && !me.IsDead() && me.IsAttached())
            {
                // Too early to stand up cleanly: finish the lie-down first, then end (Update picks this up).
                s.EndRequested = true;
                if (notifyPartner) s.EndNotify = true;
                if (!string.IsNullOrEmpty(reason)) s.EndReason = reason;
                return;
            }
            Current = null;
            ObstacleCollision.Restore();
            var self = Player.m_localPlayer;
            if (self != null)
            {
                var zdo = self.m_nview?.GetZDO();
                if (zdo != null && self.m_nview.IsOwner()) { zdo.Set(PoseKey, ""); }
                if (s.Pose.Mode == BodyMode.Attach)
                {
                    if (self.IsAttached() && self.m_attachPoint == s.Anchor?.transform) self.AttachStop();
                }
                if (s.Pose.Mode == BodyMode.Emote && self.m_nview != null && self.m_nview.IsOwner()) self.StopEmote();
            }
            if (s.Anchor != null) Object.Destroy(s.Anchor);
            if (notifyPartner && !s.Solo) SendEnd(s.PartnerPeer, s.Id, "");
            if (!string.IsNullOrEmpty(reason)) Msg(reason);
            Plugin.Debug($"End session {s.Id} ({s.Def.Id}) reason='{reason}' notify={notifyPartner}");
        }

        [HarmonyPatch(typeof(Player), nameof(Player.OnDestroy))]
        private static class Player_OnDestroy_Patch
        {
            private static void Prefix(Player __instance)
            {
                if (__instance == Player.m_localPlayer && Current != null) End(null, true);
            }
        }

        internal static string LastMessage = "";

        internal static void Msg(string text, MessageHud.MessageType type = MessageHud.MessageType.Center)
        {
            if (string.IsNullOrEmpty(text)) return;
            LastMessage = text;
            Plugin.Debug("message: " + text);
            Player.m_localPlayer?.Message(type, text);
        }
    }
}
