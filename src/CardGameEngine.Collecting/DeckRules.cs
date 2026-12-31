namespace CardGameEngine.Collecting;

/// <summary>What makes a deck legal.</summary>
public sealed record DeckRules(int MinCards, int MaxCards, int MaxCopies)
{
    /// <summary>Different copy limits for some rarities, such as one of each legendary.</summary>
    public IReadOnlyDictionary<string, int> MaxCopiesByRarity { get; init; } = new Dictionary<string, int>();

    /// <summary>Extra game rules. Each returns the problems it finds.</summary>
    public IReadOnlyList<Func<CardCounts, CardCatalog, IEnumerable<string>>> Extra { get; init; } = [];

    public int CopyLimit(CardDefinition card) => MaxCopiesByRarity.GetValueOrDefault(card.Rarity, MaxCopies);

    /// <summary>Everything wrong with a deck, in words a player can read. Empty means it is legal.</summary>
    /// <param name="owned">The player's collection, or null to skip the ownership check.</param>
    public IReadOnlyList<string> Check(CardCounts deck, CardCatalog catalog, CardCounts? owned = null)
    {
        var unknown = deck.Where(c => !catalog.Contains(c.Key)).Select(c => $"There is no card '{c.Key}'.").ToList();
        if (unknown.Count > 0) return unknown;

        var problems = new List<string>();
        if (deck.Total < MinCards) problems.Add($"The deck has {deck.Total} cards and needs at least {MinCards}.");
        if (deck.Total > MaxCards) problems.Add($"The deck has {deck.Total} cards and can have at most {MaxCards}.");
        foreach (var (id, count) in deck)
        {
            var card = catalog[id];
            if (count > CopyLimit(card)) problems.Add($"{card.Name}: {count} copies, but the limit is {CopyLimit(card)}.");
            if (owned is not null && count > owned[id]) problems.Add($"{card.Name}: {count} copies, but you own {owned[id]}.");
        }
        problems.AddRange(Extra.SelectMany(rule => rule(deck, catalog)));
        return problems;
    }
}
