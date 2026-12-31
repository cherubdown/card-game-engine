namespace CardGameEngine.Collecting;

/// <summary>One card in a pack: the chance of each rarity, as relative weights.</summary>
public sealed record PackSlot(IReadOnlyDictionary<string, int> RarityWeights)
{
    public static PackSlot Always(string rarity) => new(new Dictionary<string, int> { [rarity] = 1 });
}

/// <summary>A pack of random cards. Open packs on the server, with <see cref="GameRandom.NewSeed"/>.</summary>
public sealed class BoosterPack
{
    private readonly IReadOnlyList<PackSlot> _slots;
    private readonly Dictionary<string, List<string>> _byRarity;

    /// <param name="cards">The cards that can appear, such as one set of the catalog.</param>
    public BoosterPack(string name, IReadOnlyList<PackSlot> slots, IEnumerable<CardDefinition> cards)
    {
        (Name, _slots) = (name, slots);
        _byRarity = cards.GroupBy(c => c.Rarity).ToDictionary(g => g.Key, g => g.Select(c => c.Id).ToList());
        foreach (var slot in slots)
        {
            if (slot.RarityWeights.Values.Any(w => w < 0) || slot.RarityWeights.Values.Sum() <= 0)
                throw new ArgumentException("Every slot needs weights of 0 or more, with at least one above 0.", nameof(slots));
            foreach (var (rarity, weight) in slot.RarityWeights)
                if (weight > 0 && !_byRarity.ContainsKey(rarity))
                    throw new ArgumentException($"A slot can roll '{rarity}', but no card has that rarity.", nameof(slots));
        }
    }

    public string Name { get; }

    /// <summary>The ids of the cards pulled, in slot order.</summary>
    public IReadOnlyList<string> Open(GameRandom random) => [.. _slots.Select(slot => random.Pick(_byRarity[Roll(slot, random)]))];

    private static string Roll(PackSlot slot, GameRandom random)
    {
        // Sorted, so that the same seed gives the same pack whatever order the weights were written in.
        var weights = slot.RarityWeights.OrderBy(w => w.Key, StringComparer.Ordinal).ToList();
        var roll = random.Next(weights.Sum(w => w.Value));
        foreach (var (rarity, weight) in weights)
            if ((roll -= weight) < 0) return rarity;
        throw new InvalidOperationException("Unreachable: the roll is always below the total weight.");
    }
}
