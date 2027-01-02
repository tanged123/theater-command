namespace GroundControlRts;

/// <summary>A unit's place among the versions of one vehicle.</summary>
internal sealed class CommanderUnitFamily
{
    internal CommanderUnitFamily(string name, string version, int place)
    {
        Name = name;
        Version = version;
        Place = place;
    }

    /// <summary>What the lists call the vehicle: "AFV8".</summary>
    internal string Name { get; }

    /// <summary>What this version is called under it: "EW".</summary>
    internal string Version { get; }

    /// <summary>The lowest one leads: the family has its symbol and stands under its heading.</summary>
    internal int Place { get; }
}
