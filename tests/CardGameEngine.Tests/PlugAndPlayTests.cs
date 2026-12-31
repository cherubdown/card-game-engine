using System.Text.Json;
using CardGameEngine.Tests.SampleGames;

namespace CardGameEngine.Tests;

/// <summary>Every guarantee is checked against both sample games, which have nothing in common.</summary>
public class PlugAndPlayTests
{
    private static readonly string[] Deck = [.. Enumerable.Repeat("rat", 6), .. Enumerable.Repeat("bomb", 4), .. Enumerable.Repeat("ogre", 6)];

    private static Match Start(string game, ulong seed) => game == "eights"
        ? Match.Start(CrazyEights.Game, [new("A"), new("B"), new("C")], seed)
        : Match.Start(Skirmish.Game, [new("A", Deck), new("B", Deck)], seed);

    private static GameDefinition Rules(string game) => game == "eights" ? CrazyEights.Game : Skirmish.Game;

    private static string Everything(Match match) =>
        JsonSerializer.Serialize(new { match.State.Turn, match.State.Phase, match.State.Result, match.State.Players,
            Cards = match.State.Cards.Select(c => new { c.Id, Definition = c.Definition.Id, c.Zone, c.Counters.All }) })
        + string.Join('|', match.State.ZoneKeys.Select(k => $"{k}:{string.Join(',', match.State.Ids(k))}"));

    [Theory, InlineData("eights"), InlineData("skirmish")]
    public void Random_matches_finish_and_never_lose_a_card(string game)
    {
        var finished = 0;
        for (ulong seed = 0; seed < 50; seed++)
        {
            var match = Start(game, seed);
            var cards = match.State.Cards.Count();
            Play.Randomly(match, seed, afterEach: _ =>
            {
                var placed = match.State.ZoneKeys.SelectMany(k => match.State.Ids(k)).ToList();
                Assert.Equal(cards, placed.Count);
                Assert.Equal(cards, placed.Distinct().Count());
            });
            if (match.State.Result is not null) finished++;
        }
        Assert.Equal(50, finished);
    }

    [Theory, InlineData("eights"), InlineData("skirmish")]
    public void A_saved_match_survives_json_and_replays_exactly(string game)
    {
        var match = Start(game, 7);
        Play.Randomly(match, 7);

        var record = JsonSerializer.Deserialize<MatchRecord>(JsonSerializer.Serialize(match.Save()))!;

        Assert.Equal(Everything(match), Everything(Match.Replay(Rules(game), record)));
    }

    [Theory, InlineData("eights"), InlineData("skirmish")]
    public void Players_never_receive_a_card_they_cannot_see(string game)
    {
        var match = Start(game, 3);
        Check(new SubmitResult(null, match.OpeningEvents));
        Play.Randomly(match, 3, afterEach: Check);

        void Check(SubmitResult result)
        {
            int?[] viewers = [null, .. match.State.Players.Select(p => (int?)p.Index)];
            foreach (var viewer in viewers)
            {
                foreach (var zone in match.ViewFor(viewer).Zones)
                {
                    var hidden = zone.Name is "deck" or "stock" || zone.Name == "hand" && zone.Owner != viewer;
                    Assert.Equal(hidden, zone.Cards is null);
                }
                foreach (var e in match.EventsFor(viewer, result.Events).OfType<CardMoved>())
                {
                    var hidden = e.From.Name is "deck" or "stock" && e.To.Name == "hand" && e.To.Owner != viewer;
                    Assert.Equal(hidden, e.Card is null);
                    Assert.Equal(hidden, e.DefinitionId is null);
                }
                foreach (var e in match.EventsFor(viewer, result.Events).OfType<CardCreated>()) Assert.Null(e.DefinitionId);
            }
        }
    }

    [Theory, InlineData("eights"), InlineData("skirmish")]
    public void A_fork_does_not_touch_the_original(string game)
    {
        var match = Start(game, 5);
        var before = Everything(match);

        var fork = match.Fork();
        Play.Randomly(fork, 5);

        Assert.NotEqual(before, Everything(fork));
        Assert.Equal(before, Everything(match));
    }

    [Theory, InlineData("eights"), InlineData("skirmish")]
    public void Views_and_events_can_be_sent_as_json(string game)
    {
        var match = Start(game, 9);
        Play.Randomly(match, 9, maxActions: 10);
        var view = JsonSerializer.Serialize(match.ViewFor(0));
        var events = JsonSerializer.Serialize(match.EventsFor(0, match.OpeningEvents));

        Assert.Equal(view, JsonSerializer.Serialize(JsonSerializer.Deserialize<MatchView>(view)));
        Assert.Equal(events, JsonSerializer.Serialize(JsonSerializer.Deserialize<IReadOnlyList<GameEvent>>(events)));
    }

    [Fact]
    public void The_bot_beats_random_play()
    {
        var bot = new GreedyBot((state, me) => state.Players[me].Counters["health"] - 2 * state.Players[1 - me].Counters["health"]
            + 0.5 * state.Zone("board", me).Count - state.Zone("board", 1 - me).Count);
        var wins = 0;
        for (ulong seed = 0; seed < 20; seed++)
        {
            var match = Start("skirmish", seed);
            var random = new GameRandom(seed);
            while (match.State.Result is null)
                match.Submit(match.State.ActivePlayer == 0 ? bot.Decide(match, 0) : random.Pick(match.LegalActions(1)));
            if (match.State.Result.Winners.Contains(0)) wins++;
        }
        Assert.InRange(wins, 15, 20);
    }
}
