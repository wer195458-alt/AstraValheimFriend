using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace AstraValheimFriend
{
    /// <summary>
    /// Valheim around the player: the sun and the hour, the creatures that fight them, whether they
    /// are alone in the world, the nodes she can work and the things that fall from them.
    /// </summary>
    static class World
    {
        static readonly Type EnvMan = Game.Type(Game.Code, "EnvMan");
        static readonly Type ZNet = Game.Type(Game.Code, "ZNet");
        static readonly Type Character = Game.Type(Game.Code, "Character");
        static readonly Type BaseAI = Game.Type(Game.Code, "BaseAI");
        static readonly Type ZoneSystem = Game.Type(Game.Code, "ZoneSystem");
        static readonly Type HitData = Game.Type(Game.Code, "HitData");
        static readonly Type GameState = Game.Type(Game.Code, "Game");
        static readonly Type ItemDrop = Game.Type(Game.Code, "ItemDrop");
        static readonly Type Pickable = Game.Type(Game.Code, "Pickable");
        static readonly Type TreeBase = Game.Type(Game.Code, "TreeBase");
        static readonly Type TreeLog = Game.Type(Game.Code, "TreeLog");
        static readonly Type MineRock = Game.Type(Game.Code, "MineRock");
        static readonly Type MineRock5 = Game.Type(Game.Code, "MineRock5");
        static readonly Type Destructible = Game.Type(Game.Code, "Destructible");

        static object Env => Game.StaticField(EnvMan, "instance");

        /// <summary>Valheim's own sun (or moon): the directional light she is lit by.</summary>
        public static Light Sun => Game.Field(Env, "m_dirLight") as Light;

        public static int Day => (int)Game.Number(Env, "GetDay", 1f);
        public static bool Night => Game.CallStatic(EnvMan, "IsNight") is bool n && n;

        /// <summary>The weather as one of the four words a schema may carry.</summary>
        public static string Weather =>
            Viking.Freezing ? "freezing" : Viking.Cold ? "cold" : Viking.Wet ? "wet" : "dry";

        /// <summary>A menu, a pause: Astra stays quiet about the game meanwhile.</summary>
        public static bool Paused => Game.CallStatic(GameState, "IsPaused") is bool paused && paused;

        /// <summary>
        /// The player hosts a world and nobody else is in it: the only place her work in the game is
        /// allowed (Astra Link, "Actions in the game").
        /// </summary>
        public static bool Alone
        {
            get
            {
                var net = Game.StaticField(ZNet, "instance");
                if (net == null) return false;
                return Game.Bool(net, "IsServer") && (int)Game.Number(net, "GetNrOfPlayers", 2f) <= 1;
            }
        }

        /// <summary>Every creature in the loaded world that fights this player, nearest first.</summary>
        public static List<object> Enemies(float radius, Vector3 from)
        {
            var found = new List<object>();
            var all = Game.CallStatic(Character, "GetAllCharacters") as IList;
            if (all == null) return found;
            var player = Viking.Local;
            foreach (var c in all)
            {
                if (c == null) continue;
                if (Game.Bool(c, "IsDead")) continue;
                if (Game.Bool(c, "IsPlayer")) continue;
                if (!IsEnemy(player, c)) continue;
                var body = c as Component;
                if (body == null) continue;
                if ((body.transform.position - from).magnitude > radius) continue;
                found.Add(c);
            }
            found.Sort((a, b) => Distance(a, from).CompareTo(Distance(b, from)));
            return found;
        }

        /// <summary>Valheim's own rule for "this creature is an enemy of that one" (factions, group).</summary>
        public static bool IsEnemy(object a, object b)
        {
            if (a == null || b == null) return false;
            return Game.CallStatic(BaseAI, "IsEnemy", a, b) is bool yes && yes;
        }

        /// <summary>Still there? A destroyed Unity object is not (its == is Valheim's, not the CLR's).</summary>
        public static bool Valid(object something) =>
            something is UnityEngine.Object unity ? unity != null : something != null;

        public static Vector3 Position(object component) =>
            component is Component c && Valid(c) ? c.transform.position : Vector3.zero;

        public static float Distance(object component, Vector3 from) =>
            component is Component c && Valid(c) ? (c.transform.position - from).magnitude : float.MaxValue;

        /// <summary>Is this creature still there and alive?</summary>
        public static bool Alive(object creature) => Valid(creature) && !Game.Bool(creature, "IsDead");

        /// <summary>The creature's name as Valheim shows it (a creature's own prefab name, never text a player wrote).</summary>
        public static string Name(object creature) => Game.Field(creature, "m_name") as string ?? "unknown";
        public static int Stars(object creature) => (int)Math.Max(0, Game.Number(creature, "GetLevel", 1f) - 1f);

        // ---- Valheim's bosses: a global key each, set the moment the boss falls -------------------

        static readonly (string key, string goal)[] Bosses =
        {
            ("defeated_eikthyr", "eikthyr"),
            ("defeated_gdking", "elder"),
            ("defeated_bonemass", "bonemass"),
            ("defeated_dragon", "moder"),
            ("defeated_goblinking", "yagluth"),
            ("defeated_seekerqueen", "queen"),
            ("defeated_fader", "fader"),
        };

        /// <summary>The goals already reached: read from the world's own keys, so a boss a mod completed counts too.</summary>
        public static IEnumerable<string> ReachedGoals()
        {
            var zone = Game.StaticField(ZoneSystem, "instance");
            if (zone == null) yield break;
            foreach (var (key, goal) in Bosses)
                if (Game.Call(zone, "GetGlobalKey", key) is bool beaten && beaten)
                    yield return goal;
        }

        // ---- Working the world ---------------------------------------------------------------
        // Her tools are the PLAYER's own. She works at the pace of a person, with the damage type
        // that tool does, and only what that tool can take: with a flint axe in the bag she leaves
        // the birches standing, and when you get a bronze one she takes them too.

        /// <summary>Her tool's level in a world with world levels: a hit below it is refused as "Too hard".</summary>
        static byte WorldLevel
        {
            get
            {
                var level = Game.StaticField(GameState, "m_worldLevel");
                var value = level is int number ? number : 0;
                return (byte)Math.Max(0, Math.Min(255, value));
            }
        }

        /// <summary>The lowest tool tier that works this node, by Valheim's own data on it (0 = any).</summary>
        public static int MinToolTier(object node)
        {
            var value = Game.Field(node, "m_minToolTier");
            return value is int tier ? tier : 0;
        }

        /// <summary>What the thing is, for the log: its prefab name, the tool tier it needs, its health.</summary>
        public static string Describe(object node)
        {
            var name = node is UnityEngine.Object unity ? unity.name : "?";
            var health = Game.Field(node, "m_health");
            return $"{name} (needs tool tier {MinToolTier(node)}, health {health?.ToString() ?? "?"})";
        }

        /// <summary>Can the tool in her hands work this node at all? (else the game says "Too hard")</summary>
        public static bool Workable(object node, int tier) => MinToolTier(node) <= tier;

        /// <summary>The tool tier she would hold for a resource: the player's own best axe or pickaxe.</summary>
        /// <returns>The tool tier, or -1 when the player carries no such tool.</returns>
        public static int TierFor(string resource) => resource == "stone" ? Viking.PickaxeTier : Viking.AxeTier;

        static object Hit(float amount, string damageKind, short toolTier, Vector3 point)
        {
            if (HitData == null) return null;
            object hit;
            try { hit = Activator.CreateInstance(HitData); }
            catch { return null; }
            var damageField = HitData.GetField("m_damage");
            if (damageField != null)
            {
                object damage;
                try { damage = Activator.CreateInstance(damageField.FieldType); }
                catch { damage = null; }
                if (damage != null)
                {
                    var kind = damageField.FieldType.GetField(damageKind);
                    if (kind != null) kind.SetValue(damage, amount);
                    damageField.SetValue(hit, damage);
                }
            }
            var tier = HitData.GetField("m_toolTier");
            if (tier != null) tier.SetValue(hit, toolTier);
            var at = HitData.GetField("m_point");
            if (at != null) at.SetValue(hit, point);
            // A world with world levels refuses a hit whose tool level is below the world's
            // (HitData.CheckToolTier): hers is the world's own level, so what she works is hers.
            var worldLevel = HitData.GetField("m_itemWorldLevel");
            if (worldLevel != null) worldLevel.SetValue(hit, WorldLevel);
            return hit;
        }

        /// <summary>Her axe on a tree, her pickaxe on a rock, her hand on a creature.</summary>
        public static void Strike(object target, string resource, int tier)
        {
            var point = Position(target);
            object hit;
            switch (resource)
            {
                case "wood": hit = Hit(14f, "m_chop", (short)tier, point); break;
                case "stone": hit = Hit(14f, "m_pickaxe", (short)tier, point); break;
                case "berries": return; // a bush is picked, not struck: Pickable.Interact
                default: hit = Hit(10f, "m_slash", 0, point); break; // a creature: her own hand
            }
            if (hit == null) return;
            Game.Call(target, "Damage", hit);
        }

        /// <summary>Picking berries and mushrooms: the game's own interaction, which puts them in the player's bag.</summary>
        public static void Pick(object pickable)
        {
            var player = Viking.Local;
            if (player == null) return;
            Game.Call(pickable, "Interact", player, false, false);
        }

        public static bool CanBePicked(object pickable) => Game.Bool(pickable, "CanBePicked");

        /// <summary>The nearest node of a resource her tool can work, or null.</summary>
        public static object NearestNode(string resource, Vector3 from, float radius, int tier)
        {
            object best = null;
            var bestDistance = radius;
            foreach (var type in NodeTypes(resource))
            {
                foreach (var found in All(type))
                {
                    if (found == null) continue;
                    if (resource == "berries")
                    {
                        if (!CanBePicked(found)) continue;
                        var name = ((UnityEngine.Object)found).name ?? "";
                        if (name.IndexOf("berry", StringComparison.OrdinalIgnoreCase) < 0 &&
                            name.IndexOf("mushroom", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    }
                    else if (!Workable(found, tier)) continue; // her tool does not take it: she leaves it standing
                    var distance = Distance(found, from);
                    if (distance >= bestDistance) continue;
                    bestDistance = distance;
                    best = found;
                }
            }
            return best;
        }

        static IEnumerable<Type> NodeTypes(string resource)
        {
            switch (resource)
            {
                case "wood":
                    if (TreeBase != null) yield return TreeBase;
                    if (TreeLog != null) yield return TreeLog;
                    break;
                case "stone":
                    if (MineRock != null) yield return MineRock;
                    if (MineRock5 != null) yield return MineRock5;
                    break;
                case "berries":
                    if (Pickable != null) yield return Pickable;
                    break;
            }
        }

        /// <summary>The things lying on the ground near a point: what a felled tree or a broken rock left.</summary>
        public static List<object> Drops(Vector3 around, float radius)
        {
            var drops = new List<object>();
            if (ItemDrop == null) return drops;
            foreach (var found in All(ItemDrop))
            {
                if (!Valid(found)) continue;
                if (Distance(found, around) > radius) continue;
                drops.Add(found);
            }
            return drops;
        }

        /// <summary>Hand it to the player: she carries nothing of her own, what she gathers is theirs.</summary>
        public static bool Take(object drop)
        {
            var player = Viking.Local;
            if (player == null || !(drop is Component body)) return false;
            return Game.Call(player, "Pickup", body.gameObject, true, false) is bool taken && taken;
        }

        static object[] All(Type type)
        {
            if (type == null) return Array.Empty<object>();
            try
            {
                var found = UnityEngine.Object.FindObjectsOfType(type);
                return found ?? Array.Empty<object>();
            }
            catch { return Array.Empty<object>(); }
        }
    }
}
