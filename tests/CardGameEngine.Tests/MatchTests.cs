using CardGameEngine.Tests.SampleGames;

namespace CardGameEngine.Tests;

public class MatchTests
{
    private static readonly CardCatalog OneCard = new([new CardDefinition("a", "A")]);

    private static ActionDefinition Do(Action<RuleContext, GameAction> perform) => new()
    {
        Candidates = (_, player) => [new GameAction(player, "go")],
        Refuse = (_, _) => null,
        Perform = perform,
    };

    private static Match StartSkirmish(params string[] deck) =>
        Match.Start(Skirmish.Game, [new("A", deck), new("B", deck)], 1);

    [Fact]
    public void Refused_actions_explain_themselves_and_change_nothing()
    {
        var match = StartSkirmish("ogre", "ogre", "ogre", "ogre");
        var mine = match.State.Zone("hand", 0)[0].Id;
        var theirs = match.State.Zone("hand", 1)[0].Id;
        var state = match.State;

        Assert.Equal("Not enough mana.", match.Submit(new(0, "play", mine)).Refusal);
        Assert.Equal("It is not your turn.", match.Submit(new(1, "end")).Refusal);
        Assert.Equal("There is no such action.", match.Submit(new(0, "cheat")).Refusal);
        Assert.Equal("There is no such player.", match.Submit(new(9, "end")).Refusal);
        Assert.Equal("There is no such card.", match.Submit(new(0, "play", theirs)).Refusal);
        Assert.Equal("There is no such card.", match.Submit(new(0, "play", 999)).Refusal);
        Assert.Same(state, match.State);
        Assert.Empty(match.Save().Actions);
    }

    [Fact]
    public void Triggers_chain_through_the_queue()
    {
        var match = StartSkirmish("bomb", "rat", "rat", "rat", "rat", "rat");
        // Get a bomb onto one side and rats onto both, then shoot the bomb: its blast kills everything.
        for (var i = 0; i < 40 && !Ready(); i++)
        {
            var player = match.State.ActivePlayer;
            var play = match.LegalActions(player).FirstOrDefault(a => a.Type == "play"
                && (match.State.Card(a.Card!.Value).Definition.Id == "bomb" || match.State.Zone("board", player).Count < 2));
            match.Submit(play ?? new(player, "end"));
        }
        Assert.True(Ready());
        if (!match.State.Zone("board", 1 - match.State.ActivePlayer).Any(IsBomb)) match.Submit(new(match.State.ActivePlayer, "end"));
        var me = match.State.ActivePlayer;
        var bomb = match.State.Zone("board", 1 - me).First(IsBomb);
        var rat = match.State.Zone("board", me).First(c => !IsBomb(c));

        Assert.True(match.Submit(new(me, "attack", rat.Id, Target.Card(bomb.Id))).Accepted);

        Assert.Empty(match.State.Zone("board", 0));
        Assert.Empty(match.State.Zone("board", 1));

        static bool IsBomb(CardInstance c) => c.Definition.Id == "bomb";
        bool Ready() => Enumerable.Range(0, 2).Any(p => match.State.Zone("board", p).Any(IsBomb))
            && Enumerable.Range(0, 2).All(p => match.State.Zone("board", p).Any(c => !IsBomb(c)));
    }

    [Fact]
    public void Only_the_asked_player_sees_and_answers_a_choice()
    {
        var game = new GameBuilder("choice", OneCard).Phase("main")
            .Action("go", Do((g, a) => g.Choose(1, "Pick", [Target.Option(1), Target.Option(2)], 1, 1, new EffectCall("score", 1))))
            .Effect("score", (g, call) => g.Set(g.State.Players[call.Player], "score", call.Chosen[0].Id))
            .Build();
        var match = Match.Start(game, [new("A"), new("B")], 1);
        match.Submit(new(0, "go"));

        Assert.Null(match.ViewFor(0).Choice);
        Assert.Null(match.ViewFor(null).Choice);
        Assert.Equal(2, match.ViewFor(1).Choice!.Options.Count);
        Assert.Equal(1, match.ViewFor(0).WaitingFor);
        Assert.False(match.Submit(GameAction.Choose(0, Target.Option(1))).Accepted);
        Assert.False(match.Submit(new(0, "go")).Accepted);
        Assert.False(match.Submit(GameAction.Choose(1)).Accepted);
        Assert.False(match.Submit(GameAction.Choose(1, Target.Option(3))).Accepted);
        Assert.True(match.Submit(GameAction.Choose(1, Target.Option(2))).Accepted);
        Assert.Equal(2, match.State.Players[1].Counters["score"]);
    }

    [Fact]
    public void Endless_triggers_are_stopped_and_rolled_back()
    {
        var game = new GameBuilder("loop", OneCard).Phase("main")
            .Action("go", Do((g, a) => g.Add(g.State.Players[0], "n", 1)))
            .Effect("again", (g, _) => g.Add(g.State.Players[0], "n", 1))
            .On<PlayerCounterChanged>((g, _) => g.Queue(new EffectCall("again", 0)))
            .Build();
        var match = Match.Start(game, [new("A"), new("B")], 1);

        Assert.Throws<RulesException>(() => match.Submit(new(0, "go")));
        Assert.Equal(0, match.State.Players[0].Counters["n"]);
        Assert.Empty(match.Save().Actions);
    }

    [Fact]
    public void Turns_skip_eliminated_players_and_phases_run_in_order()
    {
        var game = new GameBuilder("order", OneCard).Players(3, 3)
            .Phase("first", g => g.NextPhase()).Phase("second")
            .Action("go", Do((g, _) => { g.Eliminate(1); g.NextPhase(); }))
            .Build();
        var match = Match.Start(game, [new("A"), new("B"), new("C")], 1);
        Assert.Equal("second", match.State.Phase);

        var result = match.Submit(new(0, "go"));

        Assert.Equal(2, match.State.ActivePlayer);
        Assert.Equal(["first", "second"], result.Events.OfType<PhaseStarted>().Select(p => p.Phase));
    }

    [Fact]
    public void Full_zones_reject_cards_without_losing_them()
    {
        var game = new GameBuilder("full", OneCard).Phase("main")
            .SharedZone("bag", ZoneVisibility.Nobody).SharedZone("slot", ZoneVisibility.Everyone, limit: 1)
            .Setup((g, _) => { g.Create("a", "bag"); g.Create("a", "slot"); })
            .Action("go", Do((g, _) => g.MoveTop(new("bag"), new("slot"))))
            .Build();
        var match = Match.Start(game, [new("A"), new("B")], 1);

        Assert.Throws<RulesException>(() => match.Submit(new(0, "go")));
        Assert.Single(match.State.Zone("bag"));
    }

    [Fact]
    public void Random_numbers_never_change_between_versions()
    {
        var random = new GameRandom(42);
        Assert.Equal(Expected, Enumerable.Range(0, 8).Select(_ => random.Next(100)));
    }

    private static readonly int[] Expected = [13, 91, 58, 64, 50, 62, 25, 8];
}
