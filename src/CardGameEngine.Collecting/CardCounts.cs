using System.Collections;

namespace CardGameEngine.Collecting;

/// <summary>
/// An immutable bag of cards: how many copies of each card id. Collections, deck lists and both
/// sides of a trade are all one of these.
/// </summary>
public sealed class CardCounts : IReadOnlyCollection<KeyValuePair<string, int>>
{
    public static CardCounts Empty { get; } = new([]);

    private readonly SortedDictionary<string, int> _counts = new(StringComparer.Ordinal);

    public CardCounts(IEnumerable<KeyValuePair<string, int>> counts)
    {
        foreach (var (id, count) in counts)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count, nameof(counts));
            if (count > 0) _counts[id] = checked(_counts.GetValueOrDefault(id) + count);
        }
    }

    public static CardCounts Of(params IEnumerable<string> cardIds) =>
        new(cardIds.Select(id => KeyValuePair.Create(id, 1)));

    public int this[string cardId] => _counts.GetValueOrDefault(cardId);

    /// <summary>How many cards there are, counting every copy.</summary>
    public int Total => _counts.Values.Sum();

    /// <summary>How many different cards there are.</summary>
    public int Count => _counts.Count;

    public CardCounts Add(CardCounts other) => new(this.Concat(other));

    public bool Contains(CardCounts other) => other.All(c => this[c.Key] >= c.Value);

    public CardCounts Remove(CardCounts other)
    {
        if (!Contains(other)) throw new InvalidOperationException("Cannot remove cards that are not there.");
        return new(this.Select(c => KeyValuePair.Create(c.Key, c.Value - other[c.Key])));
    }

    /// <summary>One id per copy, the form <see cref="PlayerSetup"/> takes.</summary>
    public IReadOnlyList<string> ToCardIds() => [.. this.SelectMany(c => Enumerable.Repeat(c.Key, c.Value))];

    public IEnumerator<KeyValuePair<string, int>> GetEnumerator() => _counts.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
