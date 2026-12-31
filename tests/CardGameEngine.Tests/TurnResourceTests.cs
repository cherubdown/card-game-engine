namespace CardGameEngine.Tests;

public class TurnResourceTests
{
    private static GameBuilder Builder() => new GameBuilder("spend", new CardCatalog([new CardDefinition("a", "A")]))
        .Phase("main")
        .Action("spend", Always((game, action) => game.Pay(game.State.Players[action.Player], "mana", 1)))
        .Action("end", Always((game, _) => game.EndTurn()));

    private static ActionDefinition Always(Action<RuleContext, GameAction> perform) =>
        new() { Candidates = (_, _) => [], Refuse = (_, _) => null, Perform = perform };

    private static Match Start(GameBuilder game) => Match.Start(game.Build(), [new("A"), new("B")], 1);

    /// <summary>What player 0 has to spend at the start of each of their first turns.</summary>
    private static int[] ManaByTurn(Match match, int turns) => [.. Enumerable.Range(0, turns).Select(_ =>
    {
        var mana = match.State.Players[0].Counters["mana"];
        match.Submit(new(0, "end"));
        match.Submit(new(1, "end"));
        return mana;
    })];

    [Theory]
    [InlineData(1, new[] { 1, 2, 3, 4 })]
    [InlineData(2, new[] { 2, 4, 6, 8 })]
    [InlineData(5, new[] { 5, 10, 15, 20 })]
    [InlineData(10, new[] { 10, 20, 30, 40 })]
    public void The_game_sets_how_much_the_pool_grows(int perTurn, int[] expected) =>
        Assert.Equal(expected, ManaByTurn(Start(Builder().TurnResource("mana", perTurn)), 4));

    [Fact]
    public void The_pool_stops_at_its_maximum() =>
        Assert.Equal([5, 10, 12, 12], ManaByTurn(Start(Builder().TurnResource("mana", 5, maxPool: 12)), 4));

    [Fact]
    public void Spending_leaves_the_pool_alone_and_it_refills_next_turn()
    {
        var match = Start(Builder().TurnResource("mana", 2));
        match.Submit(new(0, "spend"));
        Assert.Equal((1, 2), Mana(match, 0));
        Assert.Equal((0, 0), Mana(match, 1)); // grows on their own turn, not on ours
        match.Submit(new(0, "end"));
        match.Submit(new(1, "end"));
        Assert.Equal((4, 4), Mana(match, 0));
    }

    [Fact]
    public void Paying_more_than_is_left_is_a_bug_in_the_game()
    {
        var match = Start(Builder().TurnResource("mana", 1));
        match.Submit(new(0, "spend"));
        Assert.Throws<RulesException>(() => match.Submit(new(0, "spend")));
        Assert.Equal((0, 1), Mana(match, 0));
    }

    [Fact]
    public void Bad_amounts_are_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Builder().TurnResource("mana", 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Builder().TurnResource("mana", 1, maxPool: 0));
        Assert.Throws<ArgumentException>(() => Builder().TurnResource("mana", 1).TurnResource("mana", 2));
    }

    private static (int Left, int Pool) Mana(Match match, int player)
    {
        var counters = match.State.Players[player].Counters;
        return (counters["mana"], counters[TurnResource.PoolCounterOf("mana")]);
    }
}
