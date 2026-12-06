using System;
using System.Collections.Generic;
using System.Reflection;

namespace AstraValheimFriend
{
    /// <summary>
    /// The game's own code, reached by name alone: this plugin never references Valheim's assemblies,
    /// so it builds on a machine that has no copy of the game (the Astra guide, step 3).
    ///
    /// Valheim's code lives in <c>assembly_valheim</c>, not <c>Assembly-CSharp</c>, and another of its
    /// assemblies has a type named <c>Character</c> too. Every lookup here therefore names the
    /// assembly as well, and the cache is keyed by all three: what is found once is found for good,
    /// and a name Valheim renames reads as a default instead of throwing.
    /// </summary>
    static class Game
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>Valheim's own assemblies: its code, and the two that carry the UI, the chat and its utilities.</summary>
        public const string Code = "assembly_valheim";

        static readonly Dictionary<string, Dictionary<string, Type>> Types = new Dictionary<string, Dictionary<string, Type>>();
        static readonly Dictionary<(Type, string, int, bool), MethodInfo> Methods = new Dictionary<(Type, string, int, bool), MethodInfo>();

        /// <summary>Every name of the game this build did not find, each once: a rename in a game update shows here.</summary>
        public static readonly List<string> Missing = new List<string>();

        static void Miss(string what)
        {
            lock (Missing)
            {
                if (Missing.Contains(what) || Missing.Count > 200) return;
                Missing.Add(what);
            }
        }

        /// <summary>A type of the game by its short name in a named assembly, or null (cached, misses too).</summary>
        public static Type Type(string assembly, string name)
        {
            Dictionary<string, Type> byName;
            lock (Types)
            {
                if (!Types.TryGetValue(assembly, out byName))
                {
                    byName = new Dictionary<string, Type>(StringComparer.Ordinal);
                    try
                    {
                        var asm = Assembly.Load(assembly);
                        foreach (var t in asm.GetTypes())
                            if (!byName.ContainsKey(t.Name)) byName[t.Name] = t;
                    }
                    catch
                    {
                        // The assembly is not loaded (yet): an empty table, and nothing here throws.
                    }
                    Types[assembly] = byName;
                }
            }
            if (byName.TryGetValue(name, out var hit)) return hit;
            Miss($"type {name} (in {assembly})");
            return null;
        }

        /// <summary>
        /// A method of the game by name and arity, on the type or a base of it: a member Valheim
        /// overrides reads the same way, and one it renamed is null (the caller then answers its
        /// default).
        /// </summary>
        public static MethodInfo Method(Type type, string name, int parameters = 0, bool isStatic = false)
            => Method(type, name, new object[parameters], isStatic);

        /// <summary>
        /// The same, picking the overload that ACCEPTS these arguments — the game has overloads with
        /// one parameter of several types (<c>SEMan.HaveStatusEffect(int)</c> beside one taking a
        /// status effect), and reflection's order is no promise.
        /// </summary>
        public static MethodInfo Method(Type type, string name, object[] args, bool isStatic = false)
        {
            if (type == null) return null;
            var arity = args?.Length ?? 0;
            var key = (type, name + "|" + arity + "|" + Shapes(args), arity, isStatic);
            lock (Methods)
            {
                if (Methods.TryGetValue(key, out var found)) return found;
                MethodInfo hit = null, loose = null;
                for (var t = type; t != null && hit == null; t = t.BaseType)
                {
                    foreach (var m in t.GetMethods(isStatic ? Static : Instance))
                    {
                        if (m.Name != name) continue;
                        var ps = m.GetParameters();
                        if (ps.Length != arity) continue;
                        if (loose == null) loose = m;
                        if (!Accepts(ps, args)) continue;
                        hit = m;
                        break;
                    }
                }
                hit = hit ?? loose;
                Methods[key] = hit;
                if (hit == null) Miss($"{(isStatic ? "static " : "")}{type.Name}.{name}");
                return hit;
            }
        }

        static string Shapes(object[] args) => args == null ? "" : string.Join(",", Array.ConvertAll(args, a => a?.GetType().Name ?? "null"));

        static bool Accepts(ParameterInfo[] parameters, object[] args)
        {
            if (args == null) return true;
            for (var i = 0; i < parameters.Length; i++)
            {
                var value = args[i];
                if (value == null) continue; // null fits any reference type (and a boxed value type fails below)
                var pt = parameters[i].ParameterType;
                if (pt.IsInstanceOfType(value)) continue;
                if (pt.IsValueType) return false;
                return false;
            }
            return true;
        }

        /// <summary>Call an instance method of the game; a missing member or a throw reads as null.</summary>
        public static object Call(object target, string name, params object[] args)
        {
            if (target == null) return null;
            var method = Method(target.GetType(), name, args);
            if (method == null) return null;
            try { return method.Invoke(target, args); }
            catch { return null; }
        }

        /// <summary>Call a static method of the game; a missing member or a throw reads as null.</summary>
        public static object CallStatic(Type type, string name, params object[] args)
        {
            var method = Method(type, name, args, isStatic: true);
            if (method == null) return null;
            try { return method.Invoke(null, args); }
            catch { return null; }
        }

        public static bool Bool(object target, string name, params object[] args) =>
            Call(target, name, args) is bool b && b;

        public static bool Bool(object target, string name, bool fallback, params object[] args) =>
            Call(target, name, args) is bool b ? b : fallback;

        public static float Number(object target, string name, float fallback = 0f, params object[] args)
        {
            var value = Call(target, name, args);
            return value is float f ? f : value is int i ? i : fallback;
        }

        public static bool StaticBool(Type type, string name) => CallStatic(type, name) is bool b && b;

        /// <summary>Read a field or a property of an object, boxed; null when the name is not there.</summary>
        public static object Field(object target, string name)
        {
            if (target == null) return null;
            for (var t = target.GetType(); t != null; t = t.BaseType)
            {
                var f = t.GetField(name, Instance);
                if (f != null)
                {
                    try { return f.GetValue(target); } catch { return null; }
                }
                var p = t.GetProperty(name, Instance);
                if (p != null && p.CanRead && p.GetIndexParameters().Length == 0)
                {
                    try { return p.GetValue(target); } catch { return null; }
                }
            }
            return null;
        }

        /// <summary>Read a static field or property of the game.</summary>
        public static object StaticField(Type type, string name)
        {
            if (type == null) return null;
            for (var t = type; t != null; t = t.BaseType)
            {
                var f = t.GetField(name, Static);
                if (f != null)
                {
                    try { return f.GetValue(null); } catch { return null; }
                }
                var p = t.GetProperty(name, Static);
                if (p != null && p.CanRead && p.GetIndexParameters().Length == 0)
                {
                    try { return p.GetValue(null); } catch { return null; }
                }
            }
            return null;
        }
    }
}
