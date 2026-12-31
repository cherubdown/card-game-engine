namespace CardGameEngine;

/// <summary>
/// The only way rules change a match. Each change records an event, and matching triggers run at once,
/// so they should queue effects and leave the changes to those.
/// </summary>
public sealed class RuleContext
{
    private const int MaxSteps = 10_000;

    private readonly GameDefinition _game;
    private readonly List<GameEvent> _events = [];
    private int _steps;

    internal RuleContext(GameDefinition game, GameState state) => (_game, State) = (game, state);

    public GameState State { get; }
    public GameRandom Random => State.Random;
    internal IReadOnlyList<GameEvent> Events => _events;

    // ---- Cards ----

    /// <summary>Brings a new card into the match and puts it on the bottom of a zone.</summary>
    /// <param name="owner">Whose card it is. Defaults to the zone's owner.</param>
    public CardInstance Create(string definitionId, string zone, int? zoneOwner = null, int? owner = null)
    {
        var key = new ZoneKey(zone, zoneOwner);
        RequireRoom(key);
        var card = new CardInstance(State.NextCardId++, _game.Catalog[definitionId], owner ?? zoneOwner, key);
        State.Add(card);
        State.Ids(key).Add(card.Id);
        Emit(new CardCreated(card.Id, definitionId, key));
        return card;
    }

    /// <summary>Moves a card to the bottom of a zone, or to the top.</summary>
    public void Move(CardInstance card, string zone, int? zoneOwner = null, bool toTop = false)
    {
        var from = card.Zone;
        var to = new ZoneKey(zone, zoneOwner);
        var target = State.Ids(to);
        if (from != to) RequireRoom(to);
        State.Ids(from).Remove(card.Id);
        if (toTop) target.Insert(0, card.Id); else target.Add(card.Id);
        card.Zone = to;
        Emit(new CardMoved(card.Id, card.Definition.Id, from, to));
    }

    /// <summary>Moves the top card of a zone, or returns null if the zone is empty.</summary>
    public CardInstance? MoveTop(ZoneKey from, ZoneKey to)
    {
        if (State.Ids(from) is not [var top, ..]) return null;
        var card = State.Card(top);
        Move(card, to.Name, to.Owner);
        return card;
    }

    public void Shuffle(string zone, int? owner = null)
    {
        var key = new ZoneKey(zone, owner);
        Random.Shuffle(State.Ids(key));
        Emit(new ZoneShuffled(key));
    }

    /// <summary>Whether a zone can take one more card.</summary>
    public bool HasRoom(string zone, int? owner = null) =>
        _game.Zones.TryGetValue(zone, out var definition)
        && (definition.Limit is not { } limit || State.Ids(new ZoneKey(zone, owner)).Count < limit);

    private void RequireRoom(ZoneKey key)
    {
        State.Ids(key); // gives a clear error for a zone that does not exist
        if (!HasRoom(key.Name, key.Owner)) throw new RulesException($"Zone '{key}' is full. Check HasRoom first.");
    }

    // ---- Numbers ----

    public void Set(CardInstance card, string counter, int value)
    {
        var before = card.Counters[counter];
        if (before == value) return;
        card.Counters[counter] = value;
        Emit(new CardCounterChanged(card.Id, card.Zone, counter, before, value));
    }

    public void Set(PlayerState player, string counter, int value)
    {
        var before = player.Counters[counter];
        if (before == value) return;
        player.Counters[counter] = value;
        Emit(new PlayerCounterChanged(player.Index, counter, before, value));
    }

    public void Add(CardInstance card, string counter, int amount) => Set(card, counter, card.Counters[counter] + amount);
    public void Add(PlayerState player, string counter, int amount) => Set(player, counter, player.Counters[counter] + amount);

    /// <summary>Spends a player's resource, such as mana. Refuse actions the player cannot afford before this.</summary>
    public void Pay(PlayerState player, string resource, int cost)
    {
        if (cost < 0 || cost > player.Counters[resource])
            throw new RulesException($"Player {player.Index} cannot pay {cost} {resource} with {player.Counters[resource]} left.");
        Add(player, resource, -cost);
    }

    // ---- Flow ----

    /// <summary>Runs an effect after everything already queued.</summary>
    public void Queue(EffectCall effect) => State.Queue.AddLast(effect);

    /// <summary>Asks a player to pick. The match waits, then runs <paramref name="then"/> with the picks.</summary>
    public void Choose(int player, string prompt, IReadOnlyList<Target> options, int min, int max, EffectCall then)
    {
        if (State.PendingChoice is not null) throw new RulesException("A choice is already waiting. Ask one at a time.");
        if (min < 0 || max < min || min > options.Count)
            throw new RulesException($"Cannot ask for {min} to {max} picks out of {options.Count} options.");
        State.PendingChoice = new PendingChoice(player, prompt, [.. options], min, Math.Min(max, options.Count), then);
    }

    /// <summary>Moves to the next phase once all effects have resolved.</summary>
    public void NextPhase() { if (State.Advance == Advance.None) State.Advance = Advance.Phase; }

    /// <summary>Skips any phases left and passes the turn once all effects have resolved.</summary>
    public void EndTurn() => State.Advance = Advance.Turn;

    public void Eliminate(int player)
    {
        if (State.Players[player].Eliminated) return;
        State.Players[player].Eliminated = true;
        Emit(new PlayerEliminated(player));
    }

    public void EndGame(GameResult result)
    {
        if (State.Result is not null) return;
        State.Result = result;
        State.PendingChoice = null;
        State.Queue.Clear();
        Emit(new GameEnded(result));
    }

    /// <summary>Records a game-specific event.</summary>
    public void Note(GameNote note) => Emit(note);

    private void Emit(GameEvent e)
    {
        Step();
        _events.Add(e);
        foreach (var trigger in _game.Triggers) trigger(this, e);
    }

    private void Step()
    {
        if (++_steps > MaxSteps)
            throw new RulesException($"One action caused more than {MaxSteps} steps. Two triggers are probably setting each other off.");
    }

    internal void StartGame(IReadOnlyList<PlayerSetup> players)
    {
        _game.Setup(this, players);
        State.ActivePlayer = -1;
        State.Advance = Advance.Turn;
        Resolve();
    }

    /// <summary>Runs until the match needs a player or has ended.</summary>
    internal void Resolve()
    {
        while (State.Result is null && State.PendingChoice is null)
        {
            Step();
            if (State.Queue.First is { } next)
            {
                State.Queue.RemoveFirst();
                if (!_game.Effects.TryGetValue(next.Value.Effect, out var run))
                    throw new RulesException($"The game has no effect named '{next.Value.Effect}'.");
                run(this, next.Value);
                continue;
            }

            if (_game.EndCondition(State) is { } result) { EndGame(result); return; }

            var advance = State.Advance;
            State.Advance = Advance.None;
            if (advance == Advance.None) return;
            if (advance == Advance.Phase && State.PhaseIndex + 1 < _game.Phases.Count) EnterPhase(State.PhaseIndex + 1);
            else StartNextTurn();
        }
    }

    private void StartNextTurn()
    {
        var count = State.Players.Count;
        for (var step = 1; step <= count; step++)
        {
            var player = (State.ActivePlayer + step) % count;
            if (State.Players[player].Eliminated) continue;
            State.ActivePlayer = player;
            State.Turn++;
            Emit(new TurnStarted(State.Turn, player));
            RefillResources(State.Players[player]);
            EnterPhase(0);
            return;
        }
        EndGame(GameResult.Draw("Nobody is left to take a turn."));
    }

    private void RefillResources(PlayerState player)
    {
        foreach (var resource in _game.TurnResources)
        {
            var pool = (long)player.Counters[resource.PoolCounter] + resource.PerTurn;
            Set(player, resource.PoolCounter, (int)Math.Min(pool, resource.MaxPool ?? int.MaxValue));
            Set(player, resource.Name, player.Counters[resource.PoolCounter]);
        }
    }

    private void EnterPhase(int index)
    {
        var (name, onEnter) = _game.Phases[index];
        (State.PhaseIndex, State.Phase) = (index, name);
        Emit(new PhaseStarted(name, State.ActivePlayer));
        onEnter?.Invoke(this);
    }
}
