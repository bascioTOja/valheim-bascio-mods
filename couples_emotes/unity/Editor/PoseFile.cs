using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace CouplesEmotes.Animation
{
    /// <summary>One emote: Poses/&lt;id&gt;.json. The format is described in couples_emotes/DEVELOPMENT.md.</summary>
    class PoseFile
    {
        public static readonly string[] Roles = { "A", "B" };
        public static readonly string[] Phases = { "in", "loop", "out" };

        public string id;
        public bool placeholder;
        public Dictionary<string, RoleFile> roles;

        /// <summary>Files that start with "_" are not emotes (_bases.json).</summary>
        public static string[] AllIds() => Directory.GetFiles(CePaths.Poses, "*.json").Select(Path.GetFileNameWithoutExtension)
            .Where(n => !n.StartsWith("_")).OrderBy(n => n, StringComparer.Ordinal).ToArray();

        public static PoseFile Load(string id)
        {
            var file = Read<PoseFile>(id);
            if (file.id != id) throw new InvalidDataException($"{id}.json: \"id\" is \"{file.id}\"");
            var bases = Read<Dictionary<string, KeyFile>>("_bases");
            foreach (string r in Roles)
            {
                if (file.roles == null || !file.roles.TryGetValue(r, out var role)) throw new InvalidDataException($"{id}.json: role {r} is missing");
                if (role.pose == null || !bases.TryGetValue(role.pose, out role.Base))
                    throw new InvalidDataException($"{id}.json, role {r}: unknown base pose \"{role.pose}\"");
                if (role.offset == null || role.offset.Length != 3) throw new InvalidDataException($"{id}.json, role {r}: \"offset\" needs 3 numbers");
                foreach (string p in Phases)
                    if (role.phases == null || !role.phases.TryGetValue(p, out var phase) || phase.length <= 0f || phase.keys == null || phase.keys.Count == 0)
                        throw new InvalidDataException($"{id}.json, role {r}: phase \"{p}\" needs a length and at least one key");
            }
            return file;
        }

        static T Read<T>(string name)
        {
            string path = Path.Combine(CePaths.Poses, name + ".json");
            // A misspelt field is an error instead of being ignored.
            var settings = new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error };
            return JsonConvert.DeserializeObject<T>(File.ReadAllText(path), settings);
        }

        public static string ClipName(string id, string role, string phase) => $"CE_{id}_{role}" + (phase == "loop" ? "" : "_" + phase);
    }

    class RoleFile
    {
        /// <summary>Place of the player in pair space. Has to match EmoteRegistry.cs, which is what the game uses.</summary>
        public float[] offset;
        public float yaw;
        /// <summary>Name of the starting pose in _bases.json.</summary>
        public string pose;
        public Dictionary<string, PhaseFile> phases;

        [JsonIgnore] public KeyFile Base;
        [JsonIgnore] public Vector3 Offset => new Vector3(offset[0], offset[1], offset[2]);
    }

    class PhaseFile
    {
        public float length;
        public List<KeyFile> keys;
    }

    /// <summary>A key lists only what differs from the base pose.</summary>
    class KeyFile
    {
        public float t;
        /// <summary>Body centre in metres and its rotation in degrees, both relative to the player's root.</summary>
        public float[] bodyPos, bodyRot;
        /// <summary>Unity muscle name (HumanTrait.MuscleName) to value, normally -1..1.</summary>
        public Dictionary<string, float> muscles;
    }
}
