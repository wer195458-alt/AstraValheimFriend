using System;
using System.Collections.Generic;
using Astra.Bridge;
using Astra.Sdk;
using UnityEngine;

namespace AstraValheimFriend
{
    /// <summary>
    /// Astra Link: what her AI is told about Valheim, and what it may ask her to do here.
    ///
    /// Reading is always on; acting is a <c>game</c> tool, offered by Astra only in a turn the person
    /// started, only with "She may act in the game" on, and only while this game says the player is
    /// alone in their world — which is checked here too, at the moment of the call.
    /// </summary>
    static class FriendLink
    {
        static readonly HashSet<string> goalsReached = new HashSet<string>();

        static bool wasInWorld;
        static float lastHealth = -1f;
        static bool wasDead;
        static float nextContext;
        static float nextGoals;

        public static void Install(GameIntegration astra)
        {
            var link = astra.Link;
            var work = HerWork.Instance;

            // ---- her voice -------------------------------------------------------------------
            link.Tool("say", args =>
            {
                if (!AstraSdk.Drawn) return LinkResult.Refuse(LinkRefusal.NotHolding);
                var text = args.Str("text");
                if (string.IsNullOrWhiteSpace(text)) return LinkResult.Refuse(LinkRefusal.BadArgs);
                return LinkResult.Done(new LinkData().Set("said", Speak.Say(work.Feet, text)));
            });

            // ---- where she is ---------------------------------------------------------------
            link.Tool("move", args =>
            {
                if (!AstraSdk.Drawn) return LinkResult.Refuse(LinkRefusal.NotHolding);
                var mode = args.Str("mode") ?? "follow";
                if (mode != "follow" && mode != "come" && mode != "stay") return LinkResult.Refuse(LinkRefusal.BadArgs);
                work.StopByPlayer(); // a new order in place of the old work: this answer says so
                work.Stance = mode;
                return LinkResult.Done(new LinkData().Set("mode", mode));
            });

            link.Tool("look_at", args =>
            {
                if (!AstraSdk.Drawn) return LinkResult.Refuse(LinkRefusal.NotHolding);
                var at = args.Str("at") ?? "player";
                if (at == "player")
                {
                    work.LookAt(Viking.Feet);
                    return LinkResult.Done(new LinkData().Set("at", "player").Set("found", true));
                }
                if (at != "nearest_enemy") return LinkResult.Refuse(LinkRefusal.BadArgs);

                var enemies = World.Enemies(30f, work.Feet);
                if (enemies.Count == 0) return LinkResult.Refuse(LinkRefusal.UnknownTarget);
                work.LookAt(World.Position(enemies[0]));
                return LinkResult.Done(new LinkData().Set("at", "nearest_enemy").Set("found", true));
            });

            // ---- reading the game -----------------------------------------------------------
            link.Tool("status", _ => LinkResult.Done(new LinkData()
                .Set("health_pct", Mathf.RoundToInt(Viking.HealthPercent * 100f))
                .Set("stamina_pct", Mathf.RoundToInt(Viking.StaminaPercent * 100f))
                .Set("food", Viking.Food)
                .Set("rested", Viking.Rested)
                .Set("wet", Viking.Wet)
                .Set("cold", Viking.Cold || Viking.Freezing)
                .Set("encumbered", Viking.Encumbered)));

            link.Tool("enemies", _ =>
            {
                var enemies = World.Enemies(30f, Viking.Feet);
                var nearest = enemies.Count > 0 ? (int)World.Distance(enemies[0], Viking.Feet) : -1;
                return LinkResult.Done(new LinkData()
                    .Set("count", enemies.Count)
                    .Set("nearest_m", nearest)
                    .Set("nearest_stars", enemies.Count > 0 ? World.Stars(enemies[0]) : 0));
            });

            // ---- what the player asked her to do, in their world ----------------------------
            link.Tool("gather", args =>
            {
                if (!MayWork()) return LinkResult.Refuse(LinkRefusal.NotAlone);
                var resource = args.Str("resource") ?? "wood";
                if (resource != "wood" && resource != "stone" && resource != "berries") return LinkResult.Refuse(LinkRefusal.BadArgs);
                if (!AstraSdk.Drawn) return LinkResult.Refuse(LinkRefusal.NotHolding);

                // Her axe is the player's own: no axe in their bag, no chopping; and what their axe
                // cannot take she leaves standing (Astra Link: her tools come from the game).
                var tier = World.TierFor(resource);
                if (tier < 0) return LinkResult.Refuse(LinkRefusal.NoTool);

                var node = World.NearestNode(resource, Viking.Feet, 80f, tier);
                if (node == null)
                {
                    var any = World.NearestNode(resource, Viking.Feet, 80f, 99);
                    return LinkResult.Refuse(any != null ? LinkRefusal.ToolTooWeak : LinkRefusal.UnknownTarget);
                }

                work.BeginGather(resource);
                Plugin.Log($"she goes for {resource} ({World.Describe(node)}, her tool tier {tier})");
                return LinkResult.Done(new LinkData().Set("resource", resource));
            });

            link.Tool("fight", args =>
            {
                if (!MayWork()) return LinkResult.Refuse(LinkRefusal.NotAlone);
                var mode = args.Str("mode") ?? "target";
                if (mode != "target" && mode != "guard") return LinkResult.Refuse(LinkRefusal.BadArgs);
                if (!AstraSdk.Drawn) return LinkResult.Refuse(LinkRefusal.NotHolding);
                if (mode == "target" && World.Enemies(30f, Viking.Feet).Count == 0) return LinkResult.Refuse(LinkRefusal.UnknownTarget);

                work.BeginFight(mode == "guard");
                return LinkResult.Done(new LinkData().Set("mode", mode));
            });

            link.Tool("stop_work", _ =>
            {
                var had = work.Busy;
                work.StopByPlayer();
                return LinkResult.Done(new LinkData().Set("stopped", had));
            });

            // ---- Astra's own rules ----------------------------------------------------------
            // Work never outlives its permission: the switch went off, the session ended, the
            // connection dropped, the player is no longer alone.
            link.StopWork += reason =>
            {
                Plugin.Log($"Astra stopped her work: {reason}");
                work.StopByPlayer();
            };
            link.Ended += reason =>
            {
                Plugin.Log($"Astra ended Link: {reason}");
                work.StopByPlayer();
            };
        }

        /// <summary>A <c>game</c> tool runs only with "she may act" on and the player alone in their world.</summary>
        static bool MayWork()
        {
            var link = Plugin.Astra?.Link;
            if (link == null) return false;
            if (!link.Acts) return false;
            return World.Alone;
        }

        /// <summary>Astra's frame: runs while Link is live, drawn or not, in a menu or not.</summary>
        public static void Frame()
        {
            var link = Plugin.Astra?.Link;
            if (link == null) return;

            link.Quiet(World.Paused);
            link.Alone(World.Alone);

            bool inWorld = Viking.InWorld;
            if (inWorld != wasInWorld)
            {
                wasInWorld = inWorld;
                link.Event(inWorld ? "session_started" : "session_ended", new LinkData());
                if (!inWorld) HerWork.Instance.StopByPlayer();
            }
            if (!inWorld) return;

            var health = Viking.Health;
            if (lastHealth > 0f && health < lastHealth - Viking.MaxHealth * 0.15f)
                link.Event("player_hurt", new LinkData()
                    .Set("damage_pct", Mathf.RoundToInt((lastHealth - health) / Viking.MaxHealth * 100f)));
            lastHealth = health;

            bool dead = Viking.Dead;
            if (dead != wasDead)
            {
                wasDead = dead;
                link.Event(dead ? "player_died" : "player_revived", new LinkData());
                if (dead) HerWork.Instance.StopByPlayer();
            }

            if (Time.time >= nextGoals)
            {
                nextGoals = Time.time + 2f;
                foreach (var goal in World.ReachedGoals())
                    if (goalsReached.Add(goal))
                        link.Event("goal_reached", new LinkData().Set("goal", goal));
            }

            if (Time.time >= nextContext)
            {
                nextContext = Time.time + 1f;
                link.Context(new LinkData()
                    .Set("biome", Viking.Biome)
                    .Set("day", World.Day)
                    .Set("night", World.Night)
                    .Set("health_pct", Mathf.RoundToInt(Viking.HealthPercent * 100f))
                    .Set("food", Viking.Food)
                    .Set("enemies", World.Enemies(30f, Viking.Feet).Count)
                    .Set("weather", World.Weather)
                    .Set("world_alone", World.Alone));
            }
        }
    }
}
