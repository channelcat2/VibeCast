using System.Reflection;
using System.Runtime.CompilerServices;

namespace VibeCast;

/// <summary>
/// .NET translates each method the first time it runs, so what is used for the first time is slow just then. This does it ahead, on a thread of its own,
/// without running anything of it: no window, no brush and no static field is made here.
/// </summary>
internal static class Compiled
{
    private const BindingFlags All = BindingFlags.DeclaredOnly | BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    /// <param name="types">With everything in them.</param>
    /// <param name="some">Of a type with much more in it, only the methods with these names, and the small functions inside them.</param>
    public static void Ahead(Type[] types, params (Type Of, string[] Names)[] some) => new Thread(() =>
    {
        foreach (var t in types) Of(t, _ => true);
        foreach (var (t, names) in some) Of(t, m => names.Any(n => m == n || m == "get_" + n || m.Contains($"<{n}>") || m.Contains($"<get_{n}>")));
    }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Compiled ahead" }.Start();

    /// <param name="wanted">Asked with the name of a method. For what is inside a nested type, the name of that stands before it.</param>
    private static void Of(Type type, Func<string, bool> wanted, string inside = "")
    {
        if (type.ContainsGenericParameters) return;
        foreach (var m in type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All)))
        {
            if (m.IsAbstract || m.ContainsGenericParameters || !wanted(inside + m.Name)) continue;
            try { RuntimeHelpers.PrepareMethod(m.MethodHandle); }
            catch (Exception) { } // Then it is translated when it runs, as ever.
        }
        foreach (var n in type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic)) Of(n, wanted, inside + n.Name + ".");
    }
}
