namespace CardGameEngine;

/// <summary>
/// A printed card: static data shared by every copy of it. Games derive from this record to add
/// their own fields (cost, attack, suit...). The engine only relies on <see cref="Id"/>.
/// </summary>
/// <param name="Id">Stable identifier. Decks, collections and saves refer to cards by it.</param>
public record CardDefinition(string Id, string Name)
{
    /// <summary>Rules text shown to players. The engine never parses it.</summary>
    public string Text { get; init; } = "";

    /// <summary>Game-defined rarity, used by packs and deck rules.</summary>
    public string Rarity { get; init; } = "common";

    /// <summary>Key the game uses to find this card's art. The engine never loads it.</summary>
    public string? Art { get; init; }
}
