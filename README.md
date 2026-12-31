# CardGameEngine

A plug-and-play card game engine for .NET 11. A game plugs in its cards and rules. The engine runs the
match: zones, turns, effects, choices, hidden information, shuffling, saves and replays.

It knows nothing about any particular game, so you can use it for as many as you like. The tests prove
that with two games that have nothing in common, [Crazy Eights](tests/CardGameEngine.Tests/SampleGames/CrazyEights.cs)
and a small [battler](tests/CardGameEngine.Tests/SampleGames/Skirmish.cs). Either is a good starting point to copy.

| Library | Use it for |
|---|---|
| `CardGameEngine` | Any card game |
| `CardGameEngine.Collecting` | Collectible games: collections, deck building, booster packs, trades |

Neither draws anything, opens a network connection or touches a database. They have no dependencies.

## Start a new game

1. Create a project and reference the engine: `dotnet add reference ../card-game-engine/src/CardGameEngine`.
2. Describe the game with a `GameBuilder`.
3. Start a match and submit actions.

```csharp
using CardGameEngine;

// The highest card wins. Each player has one card.
var catalog = new CardCatalog(Enumerable.Range(1, 10).Select(n => new CardDefinition($"n{n}", $"{n}")));

var game = new GameBuilder("high-card", catalog)
    .SharedZone("deck", ZoneVisibility.Nobody)
    .SharedZone("table", ZoneVisibility.Everyone)
    .PlayerZone("hand", ZoneVisibility.Owner)
    .Phase("play")
    .Setup((g, players) =>
    {
        foreach (var card in catalog) g.Create(card.Id, "deck");
        g.Shuffle("deck");
        for (var p = 0; p < players.Count; p++) g.MoveTop(new("deck"), new("hand", p));
    })
    .Action("show", new ActionDefinition
    {
        Candidates = (state, player) => state.Zone("hand", player).Select(c => new GameAction(player, "show", c.Id)),
        Refuse = (state, action) => action.Card is null ? "Pick a card." : null,
        Perform = (g, action) =>
        {
            var card = g.State.Card(action.Card!.Value);
            g.Set(g.State.Players[action.Player], "score", int.Parse(card.Definition.Name));
            g.Move(card, "table");
            g.EndTurn();
        },
    })
    .EndsWhen(state => state.Zone("table").Count == 2
        ? GameResult.Win(state.Players.MaxBy(p => p.Counters["score"])!.Index, "Highest card")
        : null)
    .Build();

var match = Match.Start(game, [new("Ann"), new("Bob")], GameRandom.NewSeed());
match.Submit(match.LegalActions(0)[0]);
match.Submit(match.LegalActions(1)[0]);
Console.WriteLine(match.State.Result);
```

## Mana, energy and other costs

One line gives every player something to spend, with no mana cards. The amount per turn is up to the game:

```csharp
.TurnResource("mana", perTurn: 1)               // 1, 2, 3, 4...
.TurnResource("mana", perTurn: 5, maxPool: 20)  // 5, 10, 15, 20, 20...
```

The pool grows and refills at the start of the player's turn. Read what is left from the player counter `"mana"`
and the pool's size from `"mana-pool"`. Spend it with `RuleContext.Pay`.

## Rules to follow

- Change a match only through `RuleContext`. `Refuse`, `Candidates` and `EndsWhen` must not change anything.
- Use `RuleContext.Random` for all randomness, or replays will differ.
- Send players `Match.ViewFor(player)` and `Match.EventsFor(player, events)`. `Match.State`, `SubmitResult.Events` and
  `Match.Save()` contain every hidden card.
- When accepting a trade, read both collections and save the result in one database transaction.

[DESIGN.md](DESIGN.md) explains how a move is processed and what belongs in the engine.

## Develop

Needs the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0). Run `dotnet test`.
