using System;
using Astra.Bridge;
using Astra.Sdk;
using UnityEngine;

namespace AstraValheimFriend
{
    enum Job { None, Gather, Fight, Guard }

    /// <summary>
    /// Where she stands, and what she is doing for the player there: the ordinary follower, or a job
    /// they asked her for — gathering, fighting, guarding. She never has more than one job.
    ///
    /// The work runs in the game the player's own pace would allow: she walks to the thing, swings her
    /// own tool at it once a second while it stands, and what falls into her hands goes into the
    /// player's bag (she carries nothing of her own). Nothing can hit her.
    /// </summary>
    sealed class HerWork : IBrain
    {
        public static readonly HerWork Instance = new HerWork();

        /// <summary>What the AI asked of her where she stands: follow, come, stay (a low tool).</summary>
        public string Stance = "follow";

        public Job Current { get; private set; } = Job.None;
        public string Resource { get; private set; } = "wood";
        public int Progress { get; private set; }

        object target;
        float nextSwing;
        float nextSearch;
        Vector3 herFeet;
        Vector3 lookPoint;
        float lookUntil;
        float nextCollect;

        /// <summary>The tool in her hands this job: the tier of the player's own axe/pickaxe (0 = none).</summary>
        public int Tier { get; private set; }

        public bool Busy => Current != Job.None;

        /// <summary>Turn to a point for a few seconds, whatever she was doing with her feet.</summary>
        public void LookAt(Vector3 point)
        {
            lookPoint = point;
            lookUntil = Time.time + 4f;
        }

        /// <summary>Her feet as of this frame, for anything placed at her (a line over her head).</summary>
        public Vector3 Feet => herFeet;

        // ---- tools call these ---------------------------------------------------------------

        public void BeginGather(string resource)
        {
            Stop(null); // a new job in place of the old one: that call's result says so, no event
            Current = Job.Gather;
            Resource = resource;
            Progress = 0;
            target = null;
            nextSearch = 0f;
        }

        public void BeginFight(bool guard)
        {
            Stop(null);
            Current = guard ? Job.Guard : Job.Fight;
            Progress = 0;
            target = null;
            nextSearch = 0f;
        }

        /// <summary>End her work. <paramref name="reason"/> null = the person's own call ended it (no event).</summary>
        public void Stop(string reason)
        {
            if (Current == Job.None) return;
            var ended = Current;
            Current = Job.None;
            target = null;
            if (reason != null) WorkEnded(reason, ended);
        }

        /// <summary>Stopping is the person's own call: their turn says so, and no second turn follows.</summary>
        public void StopByPlayer() => Stop(null);

        // ---- the brain ----------------------------------------------------------------------

        public void Step(FrameContext f)
        {
            herFeet = f.Her.Position;

            if (!f.Her.Placed || f.Player == null)
            {
                f.Default.Step(f); // the foundation places her; nothing of hers to do in a menu
                return;
            }

            if (Current != Job.None) StepJob(f, f.Player.Value);
            else StepStance(f, f.Player.Value);

            f.Params.Set("on_job", Current != Job.None)
                    .Set("carrying", false)
                    .Set("fighting", Current == Job.Fight || (Current == Job.Guard && target != null))
                    .Set("unarmed", false);

            if (Time.time < lookUntil) Face(f, lookPoint);
        }

        void StepStance(FrameContext f, PlayerInfo player)
        {
            switch (Stance)
            {
                case "stay":
                    f.Hold(player.Feet);
                    break;
                case "come":
                    if ((f.Her.Position - player.Feet).magnitude > f.Follow.KeepDistance) Walk(f, player.Feet, f.Follow.MaxSpeed);
                    else f.Hold(player.Feet);
                    break;
                default:
                    f.Default.Step(f);
                    break;
            }
        }

        void StepJob(FrameContext f, PlayerInfo player)
        {
            if (Viking.Dead)
            {
                Stop("stopped");
                f.Default.Step(f);
                return;
            }

            if (Viking.Swimming || player.Feet.y > f.Her.Position.y + 6f)
            {
                f.Hold(player.Feet); // on the shore, or under a climb she cannot take: she waits
                return;
            }

            if ((f.Her.Position - player.Feet).magnitude > 40f)
            {
                Stop("too_far");
                f.Default.Step(f);
                return;
            }

            try
            {
                switch (Current)
                {
                    case Job.Gather: StepGather(f, player); break;
                    case Job.Fight: StepFight(f); break;
                    case Job.Guard: StepGuard(f, player); break;
                }
            }
            catch (Exception error)
            {
                // A brain that throws is switched off by the foundation, and with it everything else
                // this integration does: a bad frame ends the job instead.
                Plugin.Warn($"her work hit an error and stops: {error.GetType().Name}: {error.Message}");
                Stop("failed");
                f.Default.Step(f);
                return;
            }

            Collect(f);
        }

        void StepGather(FrameContext f, PlayerInfo player)
        {
            Tier = World.TierFor(Resource);
            if (Tier < 0)
            {
                Plugin.Log($"she has no {(Resource == "stone" ? "pickaxe" : "axe")}: the player carries none");
                Stop("no_tool");
                f.Default.Step(f);
                return;
            }

            if (target == null || Time.time >= nextSearch)
            {
                nextSearch = Time.time + 1f;
                if (target == null || !StillThere(target))
                {
                    Vector3? previous = target == null ? (Vector3?)null : World.Position(target);
                    target = World.NearestNode(Resource, previous ?? f.Her.Position, 25f, Tier);
                    if (target == null) target = World.NearestNode(Resource, player.Feet, 45f, Tier);
                    if (target == null)
                    {
                        Plugin.Log($"nothing left to gather for '{Resource}' in reach (her tool tier {Tier})");
                        Stop("nothing_left");
                        f.Default.Step(f);
                        return;
                    }
                    Plugin.Log($"working {World.Describe(target)} with her tool tier {Tier}");
                }
            }

            var spot = World.Position(target);
            if ((new Vector3(spot.x - f.Her.Position.x, 0f, spot.z - f.Her.Position.z)).magnitude > 2.2f)
            {
                Walk(f, spot, 4.5f);
                return;
            }

            Face(f, spot);
            if (Time.time < nextSwing) return;
            nextSwing = Time.time + 1.1f;

            if (Resource == "berries")
            {
                if (World.CanBePicked(target))
                {
                    World.Pick(target);
                    f.Cues.Trigger("pick_up");
                    Progress++;
                }
                target = null; // the bush is bare now: the next search moves her on
                return;
            }

            World.Strike(target, Resource, Tier);
            f.Cues.Trigger(Resource == "stone" ? "mine" : "chop");
            Progress++;
        }

        void StepFight(FrameContext f)
        {
            if (!World.Alive(target) || !World.IsEnemy(Viking.Local, target))
            {
                Vector3? previous = target == null ? (Vector3?)null : World.Position(target);
                target = NearestEnemy(previous ?? f.Her.Position, null);
                if (target == null)
                {
                    Stop("done");
                    f.Default.Step(f);
                    return;
                }
            }

            var spot = World.Position(target);
            if ((spot - f.Her.Position).magnitude > 1.9f)
            {
                Walk(f, spot, 5f);
                return;
            }

            Face(f, spot);
            if (Time.time < nextSwing) return;
            nextSwing = Time.time + 1.0f;
            World.Strike(target, "creature", 0);
            f.Cues.Trigger("strike");
            Progress++;
            Plugin.Log($"she hits {World.Name(target)}: it has {Game.Number(target, "GetHealth", -1f):0} health left");
        }

        void StepGuard(FrameContext f, PlayerInfo player)
        {
            if (Time.time >= nextSearch)
            {
                nextSearch = Time.time + 1f;
                if (!World.Alive(target)) target = NearestEnemy(player.Feet, 14f);
            }

            if (target != null)
            {
                var spot = World.Position(target);
                if ((spot - f.Her.Position).magnitude > 1.9f) Walk(f, spot, 5f);
                else
                {
                    Face(f, spot);
                    if (Time.time >= nextSwing)
                    {
                        nextSwing = Time.time + 1.0f;
                        World.Strike(target, "creature", 0);
                        f.Cues.Trigger("strike");
                        Progress++;
                    }
                }
                return;
            }

            if ((f.Her.Position - player.Feet).magnitude > 4f) Walk(f, player.Feet, 5f);
            else f.Hold(player.Feet);
        }

        /// <summary>What fell from what she worked goes into the player's bag, as if they had picked it up.
        /// A scan of the ground, so not every frame (what falls stays where it is).</summary>
        void Collect(FrameContext f)
        {
            if (Current == Job.Fight || Current == Job.Guard) return;
            if (Time.time < nextCollect) return;
            nextCollect = Time.time + 0.4f;
            foreach (var drop in World.Drops(f.Her.Position, 4f))
                if (World.Take(drop)) Progress++;
        }

        static object NearestEnemy(Vector3 around, float? radius)
        {
            var list = World.Enemies(radius ?? 30f, around);
            return list.Count > 0 ? list[0] : null;
        }

        static bool StillThere(object node) => World.Valid(node);

        static void Face(FrameContext f, Vector3 to)
        {
            var flat = new Vector3(to.x - f.Her.Position.x, 0f, to.z - f.Her.Position.z);
            if (flat.sqrMagnitude > 0.01f) f.Her.Facing = flat.normalized;
        }

        /// <summary>Her own two feet: straight for the spot, on the ground Valheim has under her.</summary>
        void Walk(FrameContext f, Vector3 to, float speed)
        {
            var flat = new Vector3(to.x - f.Her.Position.x, 0f, to.z - f.Her.Position.z);
            if (flat.sqrMagnitude < 0.001f) return;
            var step = Mathf.Min(flat.magnitude, speed * f.DeltaTime);
            var next = f.Her.Position + flat.normalized * step;

            if (f.GroundBelow(next + Vector3.up * 1.5f, 4f, out var ground))
            {
                f.Her.Position = ground.point;
                f.Her.Airborne = false;
            }
            else
            {
                f.Her.Position = next; // no ground under the next step: she keeps walking over it
                f.Her.Airborne = true;
            }
            f.Her.Facing = flat.normalized;
            herFeet = f.Her.Position;
        }

        void WorkEnded(string reason, Job job)
        {
            Plugin.Astra?.Link.Event("work_ended", new LinkData()
                .Set("reason", reason)
                .Set("progress", Progress));
            Plugin.Log($"her work ({job}) ended: {reason}, {Progress}");
        }
    }
}
