using System;
using System.Collections;
using Astra.Sdk;
using UnityEngine;

namespace AstraValheimFriend
{
    /// <summary>
    /// Valheim's local player — the Viking she walks beside: where they stand, how tall they are, and
    /// every fact about them this integration reads.
    /// </summary>
    static class Viking
    {
        static readonly System.Type Player = Game.Type(Game.Code, "Player");
        static readonly System.Type Seman = Game.Type(Game.Code, "SEMan");

        /// <summary>The local player object, or null in a menu, while loading, or before a world is joined.</summary>
        public static object Local => Game.StaticField(Player, "m_localPlayer");

        /// <summary>The player as a Unity object: its transform is the game's own ground point for them.</summary>
        public static Component Body => Local as Component;

        public static bool InWorld => Body != null;

        public static Vector3 Feet => Body != null ? Body.transform.position : Vector3.zero;
        public static Vector3 Forward => Body != null ? Body.transform.forward : Vector3.forward;

        public static float Health => Game.Number(Local, "GetHealth");
        public static float MaxHealth => Mathf.Max(1f, Game.Number(Local, "GetMaxHealth", 25f));
        public static float HealthPercent => Mathf.Clamp01(Health / MaxHealth);
        public static float StaminaPercent => Game.Number(Local, "GetStaminaPercentage");

        /// <summary>Their STANDING height: 0 while crouched or attached, which keeps her size as it is.</summary>
        public static float Height =>
            Game.Bool(Local, "IsCrouching") || Game.Bool(Local, "IsAttached") ? 0f : Game.Number(Local, "GetHeight");

        public static int Food => Game.Call(Local, "GetFoods") is ICollection foods ? foods.Count : 0;

        /// <summary>
        /// The best tool of one kind in the PLAYER's own bag: her axe and pickaxe are theirs, never
        /// something she has and they do not (Astra Link, "Actions in the game": her tools come from
        /// the game, never from nothing). Valheim's own skill types: 7 = Axes, 12 = Pickaxes.
        /// </summary>
        public static int ToolTier(int skillType)
        {
            var inventory = Game.Call(Local, "GetInventory");
            if (inventory == null) return -1;
            var items = Game.Call(inventory, "GetAllItems") as IEnumerable;
            if (items == null) return -1;

            var best = -1; // no tool of that kind in the bag at all
            foreach (var item in items)
            {
                var shared = Game.Field(item, "m_shared");
                if (shared == null) continue;
                var kind = Game.Field(shared, "m_skillType");
                var kindValue = kind is Enum e ? Convert.ToInt32(e) : kind is int i ? i : -1;
                if (kindValue != skillType) continue;
                var tier = Game.Field(shared, "m_toolTier");
                if (tier is int t && t > best) best = t;
            }
            return best;
        }

        /// <summary>The tier of the best axe in the player's bag, or -1 when they carry none.</summary>
        public static int AxeTier => ToolTier(7);

        /// <summary>The tier of the best pickaxe in the player's bag, or -1 when they carry none.</summary>
        public static int PickaxeTier => ToolTier(12);

        public static bool Dead => Game.Bool(Local, "IsDead");
        public static bool Sitting => Game.Bool(Local, "IsSitting");
        public static bool Sleeping => Game.Bool(Local, "IsSleeping") || Game.Bool(Local, "InBed");
        public static bool Swimming => Game.Bool(Local, "IsSwimming");
        public static bool OnShip => Game.Bool(Local, "IsAttachedToShip");
        public static bool Crouching => Game.Bool(Local, "IsCrouching");
        public static bool Inside => Game.Bool(Local, "InInterior");
        public static bool Sheltered => Game.Bool(Local, "InShelter");
        public static bool Targeted => Game.Bool(Local, "IsTargeted");
        public static bool Encumbered => Game.Bool(Local, "IsEncumbered");
        public static bool Teleporting => Game.Bool(Local, "IsTeleporting");
        public static bool InCutscene => Game.Bool(Local, "InCutscene");

        /// <summary>A status effect of Valheim's own ("Rested", "Wet", "Cold", "Freezing").</summary>
        public static bool HasEffect(string hashField)
        {
            var seman = Game.Call(Local, "GetSEMan");
            if (seman == null) return false;
            var hash = Game.StaticField(Seman, hashField);
            return hash is int h && Game.Bool(seman, "HaveStatusEffect", h);
        }

        public static bool Rested => HasEffect("s_statusEffectRested");
        public static bool Wet => HasEffect("s_statusEffectWet");
        public static bool Cold => HasEffect("s_statusEffectCold");
        public static bool Freezing => HasEffect("s_statusEffectFreezing");

        /// <summary>The biome they stand in, as a name an Astra schema may carry.</summary>
        public static string Biome
        {
            get
            {
                var biome = Game.Call(Local, "GetCurrentBiome");
                switch (biome?.ToString())
                {
                    case "Meadows": return "meadows";
                    case "BlackForest": return "black_forest";
                    case "Swamp": return "swamp";
                    case "Mountain": return "mountain";
                    case "Plains": return "plains";
                    case "Mistlands": return "mistlands";
                    case "AshLands": return "ashlands";
                    case "Ocean": return "ocean";
                    case "DeepNorth": return "deep_north";
                    default: return "unknown";
                }
            }
        }

        /// <summary>Where she keeps near: the player's feet, their facing, their own colliders, and how tall they stand.</summary>
        public static PlayerInfo? Locate()
        {
            var body = Body;
            if (body == null) return null; // a menu, a loading screen, a character not spawned yet
            return new PlayerInfo
            {
                Feet = body.transform.position,
                Forward = body.transform.forward,
                Root = body.gameObject,
                Grounded = Game.Bool(Local, "IsOnGround"),
                Height = Height,
            };
        }
    }
}
