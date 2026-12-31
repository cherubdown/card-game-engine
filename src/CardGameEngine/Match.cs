namespace CardGameEngine;

/// <summary>
/// Everything needed to rebuild a match. It reveals every hidden card, so keep it on the server.
/// A replay is only valid with the same rules, so games should store their own version beside it.
/// </summary>
public sealed record MatchRecord(string Game, ulong Seed, IReadOnlyList<PlayerSetup> Players, IReadOnlyList<GameAction> Actions);

/// <summary>One running match. Not thread-safe: a server should handle one action at a time per match.</summary>
public sealed class Match
{
    private readonly GameDefinition _game;
    private readonly IReadOnlyList<PlayerSetup> _players;
    private readonly ulong _seed;
    private readonly List<GameAction> _actions = [];

    private Match(GameDefinition game, IReadOnlyList<PlayerSetup> players, ulong seed, GameState state, IReadOnlyList<GameEvent> opening) =>
        (_game, _players, _seed, State, OpeningEvents) = (game, players, seed, state, opening);

    /// <summary>The full truth, for rules and trusted code. Players get <see cref="ViewFor"/>.</summary>
    public GameState State { get; private set; }

    /// <summary>What happened during setup and the start of the first turn.</summary>
    public IReadOnlyList<GameEvent> OpeningEvents { get; }

    /// <param name="seed">Use <see cref="GameRandom.NewSeed"/> for real matches and a fixed number in tests.</param>
    public static Match Start(GameDefinition game, IReadOnlyList<PlayerSetup> players, ulong seed)
    {
        if (players.Count < game.MinPlayers || players.Count > game.MaxPlayers)
            throw new ArgumentException($"{game.Name} takes {game.MinPlayers} to {game.MaxPlayers} players, not {players.Count}.", nameof(players));

        players = [.. players.Select(p => p with { Deck = [.. p.Deck] })];
        var context = new RuleContext(game, new GameState(players.Count, game.Zones.Values, seed));
        context.StartGame(players);
        return new Match(game, players, seed, context.State, context.Events);
    }

    /// <summary>
    /// Tries an action. A refused action changes nothing. If the game's rules throw, the match is also
    /// left exactly as it was.
    /// </summary>
    public SubmitResult Submit(GameAction action)
    {
        action = action with { Chosen = [.. action.Chosen] };
        if (Refuse(action) is { } reason) return new SubmitResult(reason, []);

        var context = new RuleContext(_game, State.Clone());
        if (State.PendingChoice is { } choice)
        {
            context.State.PendingChoice = null;
            context.State.Queue.AddFirst(choice.Then with { Chosen = action.Chosen });
        }
        else
        {
            _game.Actions[action.Type].Perform(context, action);
        }
        context.Resolve();

        State = context.State;
        _actions.Add(action);
        return new SubmitResult(null, context.Events);
    }

    private string? Refuse(GameAction action)
    {
        if (State.Result is not null) return "The match is over.";
        if (action.Player < 0 || action.Player >= State.Players.Count) return "There is no such player.";

        if (State.PendingChoice is { } choice)
        {
            if (action.Player != choice.Player) return "Waiting for another player to choose.";
            if (action.Type != GameAction.ChooseType) return "Answer the open choice first.";
            if (action.Chosen.Count < choice.Min || action.Chosen.Count > choice.Max)
                return choice.Min == choice.Max ? $"Choose exactly {choice.Min}." : $"Choose {choice.Min} to {choice.Max}.";
            if (action.Chosen.Distinct().Count() != action.Chosen.Count) return "Each option can be chosen once.";
            return action.Chosen.All(choice.Options.Contains) ? null : "That is not one of the options.";
        }

        if (!_game.Actions.TryGetValue(action.Type, out var definition)) return "There is no such action.";
        if (State.Players[action.Player].Eliminated) return "You are out of the match.";
        if (!definition.OnAnyTurn && action.Player != State.ActivePlayer) return "It is not your turn.";
        if (definition.Phases.Count > 0 && !definition.Phases.Contains(State.Phase)) return "You cannot do that in this phase.";

        // One answer for "does not exist" and "hidden from you", so that guessing ids reveals nothing.
        if (action.Card is { } card && !CanSee(card, action.Player)) return "There is no such card.";
        if (action.Target is { Kind: TargetKind.Card } t && !CanSee(t.Id, action.Player)) return "There is no such card.";
        if (action.Target is { Kind: TargetKind.Player } p && (p.Id < 0 || p.Id >= State.Players.Count)) return "There is no such player.";

        return definition.Refuse(State, action);
    }

    private bool CanSee(int card, int viewer) => State.FindCard(card) is { } found && _game.CanSee(found.Zone, viewer);

    /// <summary>Every action the player could take now. Empty while a choice is open.</summary>
    public IReadOnlyList<GameAction> LegalActions(int player)
    {
        if (State.Result is not null || State.PendingChoice is not null) return [];
        return [.. _game.Actions.Values.SelectMany(a => a.Candidates(State, player)).Where(a => a.Player == player && Refuse(a) is null)];
    }

    /// <param name="viewer">A player's index, or null for a spectator.</param>
    public MatchView ViewFor(int? viewer)
    {
        if (viewer is { } index && (index < 0 || index >= State.Players.Count)) throw new ArgumentOutOfRangeException(nameof(viewer));
        return new MatchView(
            viewer, State.Turn, State.ActivePlayer, State.Phase,
            State.Result is null ? State.PendingChoice?.Player ?? State.ActivePlayer : null, State.Result,
            [.. State.Players.Select(p => new PlayerView(p.Index, _players[p.Index].Name, p.Eliminated, Copy(p.Counters)))],
            [.. State.ZoneKeys.Select(key => ViewZone(key, viewer))],
            State.PendingChoice is { } choice && choice.Player == viewer ? choice : null,
            viewer is { } player ? LegalActions(player) : []);
    }

    private ZoneView ViewZone(ZoneKey key, int? viewer)
    {
        var cards = State.Zone(key.Name, key.Owner);
        return new ZoneView(key.Name, key.Owner, cards.Count, _game.CanSee(key, viewer)
            ? [.. cards.Select(c => new CardView(c.Id, c.Definition.Id, c.Owner, Copy(c.Counters)))]
            : null);
    }

    private static Dictionary<string, int> Copy(Counters counters) => new(counters.All);

    /// <summary>Events with everything the viewer may not know removed.</summary>
    public IReadOnlyList<GameEvent> EventsFor(int? viewer, IEnumerable<GameEvent> events) =>
        [.. events.Select(e => e.RedactFor(viewer, zone => _game.CanSee(zone, viewer))).OfType<GameEvent>()];

    /// <summary>An independent copy to try moves on, for example for an AI. It knows all hidden cards.</summary>
    public Match Fork()
    {
        var copy = new Match(_game, _players, _seed, State.Clone(), OpeningEvents);
        copy._actions.AddRange(_actions);
        return copy;
    }

    public MatchRecord Save() => new(_game.Name, _seed, _players, [.. _actions]);

    /// <summary>Rebuilds a match by playing its record again.</summary>
    public static Match Replay(GameDefinition game, MatchRecord record)
    {
        if (record.Game != game.Name) throw new ArgumentException($"This record is of '{record.Game}', not '{game.Name}'.", nameof(record));
        var match = Start(game, record.Players, record.Seed);
        for (var i = 0; i < record.Actions.Count; i++)
            if (match.Submit(record.Actions[i]) is { Accepted: false } refused)
                throw new RulesException($"Action {i + 1} of the record is not legal ({refused.Refusal}). The rules may have changed since.");
        return match;
    }
}
