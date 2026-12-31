using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace CardGameEngine;

/// <summary>Every card a game knows about, looked up by id.</summary>
public sealed class CardCatalog : IReadOnlyCollection<CardDefinition>
{
    private readonly List<CardDefinition> _ordered = [];
    private readonly Dictionary<string, CardDefinition> _byId = new(StringComparer.Ordinal);

    public CardCatalog(IEnumerable<CardDefinition> cards)
    {
        foreach (var card in cards)
        {
            if (!_byId.TryAdd(card.Id, card))
                throw new ArgumentException($"Two cards share the id '{card.Id}'.", nameof(cards));
            _ordered.Add(card);
        }
    }

    public CardDefinition this[string id] =>
        _byId.TryGetValue(id, out var card) ? card : throw new KeyNotFoundException($"No card has the id '{id}'.");

    public int Count => _ordered.Count;
    public bool Contains(string id) => _byId.ContainsKey(id);
    public bool TryGet(string id, [NotNullWhen(true)] out CardDefinition? card) => _byId.TryGetValue(id, out card);

    /// <summary>Cards in the order they were registered.</summary>
    public IEnumerator<CardDefinition> GetEnumerator() => _ordered.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
