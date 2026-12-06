using System;
using UnityEngine;

namespace AstraValheimFriend
{
    /// <summary>
    /// Her voice in the world: the speech line Valheim itself draws above a talking creature, over her
    /// head, gone in a few seconds. The words are the AI's own, never a name or a line the game holds.
    /// </summary>
    static class Speak
    {
        static readonly Type Chat = Game.Type(Game.Code, "Chat");
        static GameObject talker;
        static float hideAt;

        /// <summary>Say it over her head now; the line follows her until it fades.</summary>
        public static bool Say(Vector3 herFeet, string text, float seconds = 7f)
        {
            if (string.IsNullOrEmpty(text)) return false;
            var chat = Game.StaticField(Chat, "instance");
            if (chat == null) return false;

            if (talker == null) talker = new GameObject("AstraFriend.Talker");
            talker.transform.position = herFeet;

            // SetNpcText(talker, offset, cullDistance, ttl, topic, text, large)
            Game.Call(chat, "SetNpcText", talker, Vector3.up * (1.55f), 30f, seconds, "Astra",
                      Trim(text), false);
            hideAt = Time.time + seconds;
            return true;
        }

        /// <summary>Keep the line on her as she walks (Valheim anchors it to the object, not to her).</summary>
        public static void Follow(Vector3 herFeet)
        {
            if (talker == null) return;
            talker.transform.position = herFeet;
        }

        static string Trim(string text) => text.Length <= 64 ? text : text.Substring(0, 64);
    }
}
