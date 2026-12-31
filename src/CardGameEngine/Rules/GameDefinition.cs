using System.Text.Json.Serialization;

namespace CardGameEngine;

/// <summary>What each player brings to a match.</summary>
/// <param name="Deck">Card ids, one entry per copy. Empty for games that share one deck.</param>
[method: JsonConstructor]
public sealed record PlayerSetup(string Name, IReadOnlyList<string> Deck)
{
    public PlayerSetup(string name) : this(name, []) { }
}

/// <summary>An action a game allows.</summary>
public sealed class ActionDefinition
{
    /// <summary>Why the action is not allowed right now, or null if it is. Must not change anything.</summary>
    public required Func<GameState, GameAction, string?> Refuse { get; init; }
    public required Action<RuleContext, GameAction> Perform { get; init; }
    /// <summary>
    /// The actions of this type worth considering for a player. The engine drops the ones
    /// <see cref="Refuse"/> rejects, so listing too many is fine.
    /// </summary>
    public required Func<GameState, int, IEnumerable<GameAction>> Candidates { get; init; }
    /// <summary>The phases it can be used in. Empty means any phase.</summary>
    public IReadOnlyList<string> Phases { get; init; } = [];
    /// <summary>True for actions that can be taken during another player's turn.</summary>
    public bool OnAnyTurn { get; init; }
}

/// <summary>
/// Something players spend that comes back by itself every turn, such as mana or energy. The amount left is the
/// player counter <paramref name="Name"/>, and the size of the pool is the counter <see cref="PoolCounter"/>.
/// </summary>
/// <param name="PerTurn">How much a player's pool grows at the start of each of their turns.</param>
/// <param name="MaxPool">The size the pool stops growing at, or null for no limit.</param>
public sealed record TurnResource(string Name, int PerTurn, int? MaxPool = null)
{
    public string PoolCounter => PoolCounterOf(Name);
    public static string PoolCounterOf(string name) => $"{name}-pool";
}

/// <summary>A complete, immutable set of rules. Build one with <see cref="GameBuilder"/>.</summary>
public sealed class GameDefinition
{
    internal GameDefinition() { }

    public required string Name { get; init; }
    public required CardCatalog Catalog { get; init; }
    public required int MinPlayers { get; init; }
    public required int MaxPlayers { get; init; }
    public required IReadOnlyDictionary<string, ZoneDefinition> Zones { get; init; }

    /// <summary>What players get to spend each turn. Empty for games without costs.</summary>
    public required IReadOnlyList<TurnResource> TurnResources { get; init; }

    internal IReadOnlyList<(string Name, Action<RuleContext>? OnEnter)> Phases { get; init; } = null!;
    internal Action<RuleContext, IReadOnlyList<PlayerSetup>> Setup { get; init; } = null!;
    internal IReadOnlyDictionary<string, ActionDefinition> Actions { get; init; } = null!;
    internal IReadOnlyDictionary<string, Action<RuleContext, EffectCall>> Effects { get; init; } = null!;
    internal IReadOnlyList<Action<RuleContext, GameEvent>> Triggers { get; init; } = null!;
    internal Func<GameState, GameResult?> EndCondition { get; init; } = null!;

    internal bool CanSee(ZoneKey zone, int? viewer) => Zones[zone.Name].CanSee(viewer, zone.Owner);
}

/// <summary>Plugs a game into the engine. Every rule a game has goes through here.</summary>
public sealed class GameBuilder(string name, CardCatalog catalog)
{
    private readonly Dictionary<string, ZoneDefinition> _zones = new(StringComparer.Ordinal);
    private readonly List<TurnResource> _resources = [];
    private readonly List<(string, Action<RuleContext>?)> _phases = [];
    private readonly Dictionary<string, ActionDefinition> _actions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Action<RuleContext, EffectCall>> _effects = new(StringComparer.Ordinal);
    private readonly List<Action<RuleContext, GameEvent>> _triggers = [];
    private Action<RuleContext, IReadOnlyList<PlayerSetup>> _setup = (_, _) => { };
    private Func<GameState, GameResult?> _end = _ => null;
    private (int Min, int Max) _players = (2, 2);

    public GameBuilder Players(int min, int max)
    {
        if (min < 1 || max < min) throw new ArgumentException("Player counts must satisfy 1 <= min <= max.");
        _players = (min, max);
        return this;
    }

    /// <summary>A zone each player has their own copy of.</summary>
    public GameBuilder PlayerZone(string zone, ZoneVisibility visibility, int? limit = null)
    {
        _zones.Add(zone, new ZoneDefinition(zone, visibility, Shared: false, limit));
        return this;
    }

    /// <summary>A zone the whole table shares.</summary>
    public GameBuilder SharedZone(string zone, ZoneVisibility visibility, int? limit = null)
    {
        if (visibility == ZoneVisibility.Owner)
            throw new ArgumentException("A shared zone has no owner, so nobody could see it. Use Everyone or Nobody.");
        _zones.Add(zone, new ZoneDefinition(zone, visibility, Shared: true, limit));
        return this;
    }

    /// <summary>
    /// Gives players something to spend, such as mana, without any cards for it. At the start of each of their turns
    /// a player's pool grows by <paramref name="perTurn"/> and refills, so 2 per turn gives 2, then 4, then 6.
    /// Anything unspent is lost. Check the player counter named <paramref name="resource"/> before allowing an
    /// action, and pay with <see cref="RuleContext.Pay"/>.
    /// </summary>
    /// <param name="maxPool">The size the pool stops growing at, or null for no limit.</param>
    public GameBuilder TurnResource(string resource, int perTurn, int? maxPool = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(perTurn);
        if (maxPool is < 1) throw new ArgumentOutOfRangeException(nameof(maxPool), "The pool needs room for at least 1.");
        if (_resources.Any(r => r.Name == resource)) throw new ArgumentException($"Resource '{resource}' was added twice.");
        _resources.Add(new TurnResource(resource, perTurn, maxPool));
        return this;
    }

    /// <summary>Adds a phase. Phases run in the order they are added, once each per turn.</summary>
    public GameBuilder Phase(string phase, Action<RuleContext>? onEnter = null)
    {
        if (_phases.Any(p => p.Item1 == phase)) throw new ArgumentException($"Phase '{phase}' was added twice.");
        _phases.Add((phase, onEnter));
        return this;
    }

    /// <summary>
    /// Runs once, before the first turn. Creates and deals the cards. Triggers already listen at this point;
    /// one that should ignore the opening deal can check that <see cref="GameState.Turn"/> is above 0.
    /// </summary>
    public GameBuilder Setup(Action<RuleContext, IReadOnlyList<PlayerSetup>> setup) { _setup = setup; return this; }

    public GameBuilder Action(string type, ActionDefinition action)
    {
        if (type == GameAction.ChooseType) throw new ArgumentException($"'{type}' is reserved by the engine.");
        _actions.Add(type, action);
        return this;
    }

    public GameBuilder Effect(string effect, Action<RuleContext, EffectCall> run) { _effects.Add(effect, run); return this; }

    /// <summary>Runs whenever an event of this type happens. Queue effects from here.</summary>
    public GameBuilder On<TEvent>(Action<RuleContext, TEvent> trigger) where TEvent : GameEvent
    {
        _triggers.Add((context, e) => { if (e is TEvent match) trigger(context, match); });
        return this;
    }

    /// <summary>Checked each time all effects have resolved.</summary>
    public GameBuilder EndsWhen(Func<GameState, GameResult?> condition) { _end = condition; return this; }

    public GameDefinition Build()
    {
        if (_phases.Count == 0) throw new InvalidOperationException("A game needs at least one phase.");
        foreach (var (type, action) in _actions)
            foreach (var phase in action.Phases)
                if (_phases.All(p => p.Item1 != phase))
                    throw new InvalidOperationException($"Action '{type}' names the phase '{phase}', which the game does not have.");

        return new GameDefinition
        {
            Name = name, Catalog = catalog, MinPlayers = _players.Min, MaxPlayers = _players.Max,
            Zones = new Dictionary<string, ZoneDefinition>(_zones), TurnResources = [.. _resources], Phases = [.. _phases], Setup = _setup,
            Actions = new Dictionary<string, ActionDefinition>(_actions),
            Effects = new Dictionary<string, Action<RuleContext, EffectCall>>(_effects),
            Triggers = [.. _triggers], EndCondition = _end,
        };
    }
}
