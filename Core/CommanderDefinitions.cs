using UnityEngine;

namespace GroundControlRts;

/// <summary>
/// Every loaded unit or weapon definition of a kind, searched for once a match.
/// </summary>
/// <remarks>
/// <c>Resources.FindObjectsOfTypeAll</c> looks through every loaded object, which takes tens of milliseconds in
/// a large mod set. Mods add their definitions while the game starts, so within a match the answer stays the same.
/// </remarks>
internal static class CommanderDefinitions
{
    private static int match;

    /// <summary>Not to be changed: every caller gets the same array.</summary>
    internal static T[] All<T>()
        where T : Object
    {
        if (Found<T>.Match != match || Found<T>.Items.Length == 0)
        {
            Found<T>.Items = Resources.FindObjectsOfTypeAll<T>();
            Found<T>.Match = match;
        }

        return Found<T>.Items;
    }

    /// <summary>Searches again from the next call on.</summary>
    internal static void Reset()
    {
        match++;
    }

    private static class Found<T>
        where T : Object
    {
        internal static T[] Items { get; set; } = System.Array.Empty<T>();

        internal static int Match { get; set; }
    }
}
