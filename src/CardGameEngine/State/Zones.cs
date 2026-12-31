namespace CardGameEngine;

public enum ZoneVisibility
{
    /// <summary>Everyone sees the cards, such as a board or discard pile.</summary>
    Everyone,
    /// <summary>Only the zone's owner sees them, such as a hand.</summary>
    Owner,
    /// <summary>Nobody sees them, such as a face-down deck. Players only see how many there are.</summary>
    Nobody,
}

/// <summary>One concrete zone. <see cref="Owner"/> is null when the table shares it.</summary>
public readonly record struct ZoneKey(string Name, int? Owner = null)
{
    public override string ToString() => Owner is { } owner ? $"{Name}[{owner}]" : Name;
}

/// <summary>A kind of zone, as declared by the game.</summary>
public sealed record ZoneDefinition(string Name, ZoneVisibility Visibility, bool Shared = false, int? Limit = null)
{
    /// <param name="viewer">A player's index, or null for a spectator.</param>
    public bool CanSee(int? viewer, int? owner) => Visibility switch
    {
        ZoneVisibility.Everyone => true,
        ZoneVisibility.Owner => viewer is not null && viewer == owner,
        _ => false,
    };
}
