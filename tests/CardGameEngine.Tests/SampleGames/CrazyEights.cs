namespace CardGameEngine.Tests.SampleGames;

public sealed record PlayingCard(string Suit, int Rank) : CardDefinition($"{Suit}-{Rank}", $"{Rank} of {Suit}");

/// <summary>
/// A classic 52-card game for 2 to 4 players: one shared deck, no effects on cards, no collecting.
/// Match the suit or rank of the top card, or play an eight and name a suit. First empty hand wins.
/// </summary>
public static class CrazyEights
{
    private static readonly string[] Suits = ["clubs", "diamonds", "hearts", "spades"];

    public static CardCatalog Catalog { get; } =
        new(from suit in Suits from rank in Enumerable.Range(1, 13) select new PlayingCard(suit, rank));

    public static GameDefinition Game { get; } = new GameBuilder("crazy-eights", Catalog)
        .Players(2, 4)
        .SharedZone("stock", ZoneVisibility.Nobody)
        .SharedZone("pile", ZoneVisibility.Everyone)
        .PlayerZone("hand", ZoneVisibility.Owner)
        .Phase("play")
        .Setup((game, players) =>
        {
            foreach (var card in Catalog) game.Create(card.Id, "stock");
            game.Shuffle("stock");
            for (var i = 0; i < 5 * players.Count; i++)
                game.MoveTop(new("stock"), new("hand", i % players.Count));
            game.MoveTop(new("stock"), new("pile"));
        })
        .Action("play", new ActionDefinition
        {
            Candidates = (state, player) => state.Zone("hand", player).Select(c => new GameAction(player, "play", c.Id)),
            Refuse = (state, action) =>
            {
                if (action.Card is not { } id || state.Card(id).Zone != new ZoneKey("hand", action.Player)) return "Play a card from your hand.";
                var card = (PlayingCard)state.Card(id).Definition;
                return card.Rank == 8 || card.Rank == Top(state).Rank || card.Suit == CurrentSuit(state) ? null : "It does not match.";
            },
            Perform = (game, action) =>
            {
                var card = game.State.Card(action.Card!.Value);
                game.Move(card, "pile", toTop: true);
                if (((PlayingCard)card.Definition).Rank == 8)
                    game.Choose(action.Player, "Name a suit", [.. Suits.Select((_, i) => Target.Option(i))], 1, 1,
                        new EffectCall("name-suit", action.Player, card.Id));
                else game.EndTurn();
            },
        })
        .Action("draw", new ActionDefinition
        {
            Candidates = (_, player) => [new GameAction(player, "draw")],
            Refuse = (_, _) => null,
            Perform = (game, action) =>
            {
                if (game.MoveTop(new("stock"), new("hand", action.Player)) is null)
                    game.EndGame(GameResult.Draw("The stock ran out."));
                game.EndTurn();
            },
        })
        .Effect("name-suit", (game, call) =>
        {
            game.Set(game.State.Card(call.Source!.Value), "named-suit", call.Chosen[0].Id + 1);
            game.EndTurn();
        })
        .EndsWhen(state => state.Players.FirstOrDefault(p => state.Zone("hand", p.Index).Count == 0) is { } winner
            ? GameResult.Win(winner.Index, "Empty hand")
            : null)
        .Build();

    private static PlayingCard Top(GameState state) => (PlayingCard)state.Zone("pile")[0].Definition;

    private static string CurrentSuit(GameState state)
    {
        var named = state.Zone("pile")[0].Counters["named-suit"];
        return named > 0 ? Suits[named - 1] : Top(state).Suit;
    }
}
