namespace CardGameEngine;

/// <summary>Named whole numbers, such as health, mana or damage. A missing name reads as 0.</summary>
public sealed class Counters
{
    private readonly SortedDictionary<string, int> _values = new(StringComparer.Ordinal);

    public int this[string name]
    {
        get => _values.GetValueOrDefault(name);
        internal set => _values[name] = value;
    }

    public IReadOnlyDictionary<string, int> All => _values;

    internal Counters Clone()
    {
        var copy = new Counters();
        foreach (var (name, value) in _values) copy._values[name] = value;
        return copy;
    }
}

/// <summary>One physical copy of a card in a match.</summary>
public sealed class CardInstance
{
    internal CardInstance(int id, CardDefinition definition, int? owner, ZoneKey zone) =>
        (Id, Definition, Owner, Zone) = (id, definition, owner, zone);

    public int Id { get; }
    public CardDefinition Definition { get; }
    /// <summary>Whose card it is, whichever zone it is in. Null when it belongs to the table.</summary>
    public int? Owner { get; }
    public ZoneKey Zone { get; internal set; }
    public Counters Counters { get; internal init; } = new();

    internal CardInstance Clone() => new(Id, Definition, Owner, Zone) { Counters = Counters.Clone() };
}

public sealed class PlayerState
{
    internal PlayerState(int index) => Index = index;

    public int Index { get; }
    /// <summary>Public numbers such as health and score. Every player can see them.</summary>
    public Counters Counters { get; internal init; } = new();
    /// <summary>An eliminated player takes no more turns.</summary>
    public bool Eliminated { get; internal set; }

    internal PlayerState Clone() => new(Index) { Counters = Counters.Clone(), Eliminated = Eliminated };
}

/// <summary>How a match ended. No winners means a draw.</summary>
public sealed record GameResult(IReadOnlyList<int> Winners, string Reason)
{
    public static GameResult Win(int player, string reason) => new([player], reason);
    public static GameResult Draw(string reason) => new([], reason);
}

/// <summary>
/// The full truth about a match, hidden cards included. Rules read it freely; change it only through
/// <see cref="RuleContext"/>. Never send it to a player: send <see cref="Match.ViewFor"/>.
/// </summary>
public sealed class GameState
{
    private readonly Dictionary<ZoneKey, List<int>> _zones = [];
    private readonly SortedDictionary<int, CardInstance> _cards = [];
    private readonly List<PlayerState> _players = [];

    internal GameState(int players, IEnumerable<ZoneDefinition> zones, ulong seed)
    {
        Random = new GameRandom(seed);
        for (var i = 0; i < players; i++) _players.Add(new PlayerState(i));
        foreach (var zone in zones)
        {
            if (zone.Shared) _zones[new ZoneKey(zone.Name)] = [];
            else for (var i = 0; i < players; i++) _zones[new ZoneKey(zone.Name, i)] = [];
        }
    }

    private GameState(GameState other)
    {
        Random = other.Random.Clone();
        foreach (var player in other._players) _players.Add(player.Clone());
        foreach (var (key, ids) in other._zones) _zones[key] = [.. ids];
        foreach (var (id, card) in other._cards) _cards[id] = card.Clone();
        foreach (var effect in other.Queue) Queue.AddLast(effect);
        (Turn, ActivePlayer, PhaseIndex, Phase) = (other.Turn, other.ActivePlayer, other.PhaseIndex, other.Phase);
        (PendingChoice, Result, NextCardId, Advance) = (other.PendingChoice, other.Result, other.NextCardId, other.Advance);
    }

    public IReadOnlyList<PlayerState> Players => _players;
    /// <summary>Starts at 1 and goes up each time a player's turn begins.</summary>
    public int Turn { get; internal set; }
    public int ActivePlayer { get; internal set; }
    public string Phase { get; internal set; } = "";
    /// <summary>A question a player must answer before anything else can happen.</summary>
    public PendingChoice? PendingChoice { get; internal set; }
    public GameResult? Result { get; internal set; }

    internal GameRandom Random { get; }
    internal LinkedList<EffectCall> Queue { get; } = [];
    internal int PhaseIndex { get; set; }
    internal int NextCardId { get; set; } = 1;
    internal Advance Advance { get; set; }

    public IEnumerable<CardInstance> Cards => _cards.Values;
    internal IEnumerable<ZoneKey> ZoneKeys => _zones.Keys;

    /// <summary>The cards in a zone. The first card is the top.</summary>
    public IReadOnlyList<CardInstance> Zone(string name, int? owner = null) =>
        [.. Ids(new ZoneKey(name, owner)).Select(id => _cards[id])];

    public CardInstance Card(int id) => FindCard(id) ?? throw new RulesException($"No card in this match has the id {id}.");
    public CardInstance? FindCard(int id) => _cards.GetValueOrDefault(id);

    internal List<int> Ids(ZoneKey key) =>
        _zones.TryGetValue(key, out var ids) ? ids : throw new RulesException($"The game has no zone '{key}'.");

    internal void Add(CardInstance card) => _cards.Add(card.Id, card);
    internal GameState Clone() => new(this);
}

internal enum Advance { None, Phase, Turn }
