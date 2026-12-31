namespace CardGameEngine.Tests.SampleGames;

public sealed record Fighter(string Id, string Name, int Cost, int Power, int Health, string? OnDeath = null) : CardDefinition(Id, Name);

/// <summary>
/// A tiny battler: own decks, mana, combat, and a card with a death trigger. It shares no rules with
/// <see cref="CrazyEights"/>, which is the point: both run on the same engine unchanged.
/// </summary>
public static class Skirmish
{
    public static CardCatalog Catalog { get; } = new(
    [
        new Fighter("rat", "Rat", 1, 1, 1),
        new Fighter("bomb", "Bomb", 1, 0, 1, OnDeath: "blast"),
        new Fighter("ogre", "Ogre", 2, 3, 3),
    ]);

    public static GameDefinition Game { get; } = new GameBuilder("skirmish", Catalog)
        .PlayerZone("deck", ZoneVisibility.Nobody)
        .PlayerZone("hand", ZoneVisibility.Owner)
        .PlayerZone("board", ZoneVisibility.Everyone, limit: 3)
        .PlayerZone("grave", ZoneVisibility.Everyone)
        .Phase("draw", game =>
        {
            var player = game.State.Players[game.State.ActivePlayer];
            game.Set(player, "mana", Math.Min(10, (game.State.Turn + 1) / 2));
            game.Queue(new EffectCall("draw", player.Index));
            game.NextPhase();
        })
        .Phase("main")
        .Setup((game, players) =>
        {
            for (var p = 0; p < players.Count; p++)
            {
                game.Set(game.State.Players[p], "health", 10);
                foreach (var id in players[p].Deck) game.Create(id, "deck", p);
                game.Shuffle("deck", p);
                for (var i = 0; i < 3; i++) game.MoveTop(new("deck", p), new("hand", p));
            }
        })
        .Action("play", new ActionDefinition
        {
            Phases = ["main"],
            Candidates = (state, player) => state.Zone("hand", player).Select(c => new GameAction(player, "play", c.Id)),
            Refuse = (state, action) =>
            {
                if (action.Card is not { } id || state.Card(id).Zone != new ZoneKey("hand", action.Player)) return "Play a card from your hand.";
                if (state.Zone("board", action.Player).Count >= 3) return "Your board is full.";
                return ((Fighter)state.Card(id).Definition).Cost > state.Players[action.Player].Counters["mana"] ? "Not enough mana." : null;
            },
            Perform = (game, action) =>
            {
                var card = game.State.Card(action.Card!.Value);
                game.Add(game.State.Players[action.Player], "mana", -((Fighter)card.Definition).Cost);
                game.Move(card, "board", action.Player);
            },
        })
        .Action("attack", new ActionDefinition
        {
            Phases = ["main"],
            Candidates = (state, player) =>
                from card in state.Zone("board", player)
                from target in state.Zone("board", 1 - player).Select(c => Target.Card(c.Id)).Append(Target.Player(1 - player))
                select new GameAction(player, "attack", card.Id, target),
            Refuse = (state, action) =>
            {
                if (action.Card is not { } id || state.Card(id).Zone != new ZoneKey("board", action.Player)) return "Attack with a card on your board.";
                if (state.Card(id).Counters["attacked-turn"] == state.Turn) return "It already attacked.";
                return action.Target is { } t && (t == Target.Player(1 - action.Player)
                    || t.Kind == TargetKind.Card && state.Card(t.Id).Zone == new ZoneKey("board", 1 - action.Player)) ? null : "Pick an enemy.";
            },
            Perform = (game, action) =>
            {
                var card = game.State.Card(action.Card!.Value);
                game.Set(card, "attacked-turn", game.State.Turn);
                game.Queue(new EffectCall("damage", action.Player, card.Id, action.Target, ((Fighter)card.Definition).Power));
            },
        })
        .Action("end", new ActionDefinition
        {
            Phases = ["main"],
            Candidates = (_, player) => [new GameAction(player, "end")],
            Refuse = (_, _) => null,
            Perform = (game, _) => game.EndTurn(),
        })
        .Effect("draw", (game, call) => game.MoveTop(new("deck", call.Player), new("hand", call.Player)))
        .Effect("damage", (game, call) =>
        {
            if (call.Target is { Kind: TargetKind.Player } player) game.Add(game.State.Players[player.Id], "health", -call.Amount);
            else if (call.Target is { } target && game.State.Card(target.Id) is { Zone.Name: "board" } card) game.Add(card, "damage", call.Amount);
        })
        .Effect("die", (game, call) =>
        {
            var card = game.State.Card(call.Source!.Value);
            if (card.Zone.Name == "board") game.Move(card, "grave", card.Owner);
        })
        .Effect("blast", (game, call) =>
        {
            foreach (var card in game.State.Cards.Where(c => c.Zone.Name == "board").ToList())
                game.Queue(new EffectCall("damage", call.Player, call.Source, Target.Card(card.Id), 1));
        })
        .On<CardCounterChanged>((game, e) =>
        {
            if (e.Counter == "damage" && e.After >= ((Fighter)game.State.Card(e.Card).Definition).Health)
                game.Queue(new EffectCall("die", game.State.ActivePlayer, e.Card));
        })
        .On<CardMoved>((game, e) =>
        {
            if (e.To.Name == "grave" && game.State.Card(e.Card!.Value) is { Definition: Fighter { OnDeath: { } effect } } card)
                game.Queue(new EffectCall(effect, card.Owner!.Value, card.Id));
        })
        .EndsWhen(state => state.Players.FirstOrDefault(p => p.Counters["health"] <= 0) is { } loser
            ? GameResult.Win(1 - loser.Index, "No health left")
            : null)
        .Build();
}
