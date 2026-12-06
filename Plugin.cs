using System;
using Astra.Bridge;
using Astra.Sdk;
using BepInEx;
using BepInEx.Logging;
using UnityEngine;

namespace AstraValheimFriend
{
    /// <summary>
    /// Astra in Valheim: she walks beside YOUR Viking, and through Astra Link she can hear what
    /// happens here and do what the player asks her to — speak, come, gather, fight, guard.
    ///
    /// The foundation already draws her, lit by Valheim's sun and hidden by its walls; this plugin
    /// says who the player is, where she stands, what is true for her animation set, and what the
    /// game tells Astra's AI.
    /// </summary>
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    [BepInDependency(AstraSdk.Guid, AstraSdk.Dependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        internal static Plugin Instance;
        internal static GameIntegration Astra;
        static ManualLogSource log;

        internal static void Log(string message) => log?.LogInfo(message);
        internal static void Warn(string message) => log?.LogWarning(message);

        void Awake()
        {
            Instance = this;
            log = Logger;

            var astra = Astra = AstraSdk.Register(MyPluginInfo.PLUGIN_GUID, "Valheim");

            // A little shorter than the player, and never out of their sight for long.
            astra.Defaults.MatchPlayerHeight = 0.92f;
            astra.Defaults.TeleportDistance = 30f;
            astra.Defaults.FollowStart = 3.5f;
            astra.Defaults.KeepDistance = 1.6f;
            astra.Defaults.MaxSpeed = 7f;

            astra.UsePlayer(_ => Viking.Locate());
            astra.UseSun(() => World.Sun);
            astra.UseBrain(HerWork.Instance);

            DeclareFacts(astra);
            astra.OnFrame(Facts);
            FriendLink.Install(astra);
            astra.Link.OnFrame(FriendLink.Frame);

            Log($"{MyPluginInfo.PLUGIN_NAME} {MyPluginInfo.PLUGIN_VERSION} is ready");
        }

        /// <summary>Raw facts for her animation set: NAME and TYPE, what is true now, never what to play.</summary>
        static void DeclareFacts(GameIntegration astra)
        {
            var facts = new (string name, ParamType type)[]
            {
                ("sitting", ParamType.Bool),
                ("sleeping", ParamType.Bool),
                ("swimming", ParamType.Bool),
                ("crouching", ParamType.Bool),
                ("on_ship", ParamType.Bool),
                ("in_dungeon", ParamType.Bool),
                ("sheltered", ParamType.Bool),
                ("player_dead", ParamType.Bool),
                ("night", ParamType.Bool),
                ("resting", ParamType.Bool),
                ("threat", ParamType.Bool),
                ("encumbered", ParamType.Bool),
                ("on_job", ParamType.Bool),
                ("fighting", ParamType.Bool),
                ("carrying", ParamType.Bool),
                ("unarmed", ParamType.Bool),
                ("weather", ParamType.Float),
            };
            foreach (var fact in facts)
            {
                try { astra.DeclareParam(fact.name, fact.type); }
                catch (ArgumentException e) { Warn($"cannot declare the fact '{fact.name}': {e.Message}"); }
            }
            Log($"{facts.Length} facts declared for her animation set");
        }

        bool wasDead;

        /// <summary>Every frame she is drawn: the facts of the moment, and the cues of an edge.</summary>
        void Facts(FrameContext f)
        {
            f.Params.Set("sitting", Viking.Sitting)
                    .Set("sleeping", Viking.Sleeping)
                    .Set("swimming", Viking.Swimming)
                    .Set("crouching", Viking.Crouching)
                    .Set("on_ship", Viking.OnShip)
                    .Set("in_dungeon", Viking.Inside)
                    .Set("sheltered", Viking.Sheltered)
                    .Set("player_dead", Viking.Dead)
                    .Set("night", World.Night)
                    .Set("resting", Viking.Rested)
                    .Set("threat", Viking.Targeted)
                    .Set("encumbered", Viking.Encumbered)
                    .Set("weather", Viking.Freezing ? 3f : Viking.Cold ? 2f : Viking.Wet ? 1f : 0f);

            Speak.Follow(HerWork.Instance.Feet);

            bool dead = Viking.Dead;
            if (dead && !wasDead) f.Cues.Trigger("player_died");
            wasDead = dead;
        }

        void OnDestroy() => HerWork.Instance.StopByPlayer();

        bool reported;

        /// <summary>Once the game has run a while, say which Valheim names this build could not find.</summary>
        void Update()
        {
            if (reported || Time.time < 20f) return;
            reported = true;
            lock (Game.Missing)
            {
                if (Game.Missing.Count == 0)
                    Log("every Valheim name this build reads was found");
                else
                    Warn($"this build lacks {Game.Missing.Count} Valheim names (they read as defaults): "
                         + string.Join(", ", Game.Missing));
            }
        }
    }
}
