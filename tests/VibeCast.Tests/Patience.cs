using System.Runtime.CompilerServices;
using VibeCast.Core;

namespace VibeCast.Tests;

internal static class Patience
{
    [ModuleInitializer]
    internal static void Set() => ServerClient.ConnectsWithin = TimeSpan.FromSeconds(30);
}
