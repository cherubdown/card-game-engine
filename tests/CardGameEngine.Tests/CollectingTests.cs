using System.Text.Json;
using CardGameEngine.Collecting;

namespace CardGameEngine.Tests;

public class CollectingTests
{
    private static readonly CardCatalog Catalog = new(
    [
        new("wolf", "Wolf"), new("bear", "Bear"),
        new("dragon", "Dragon") { Rarity = "legendary" },
    ]);

    private static readonly DeckRules Rules = new(MinCards: 3, MaxCards: 5, MaxCopies: 2)
    {
        MaxCopiesByRarity = new Dictionary<string, int> { ["legendary"] = 1 },
    };

    [Fact]
    public void Deck_rules_accept_a_legal_deck() =>
        Assert.Empty(Rules.Check(CardCounts.Of("wolf", "wolf", "dragon"), Catalog, CardCounts.Of("wolf", "wolf", "dragon")));

    [Fact]
    public void Deck_rules_report_every_problem()
    {
        var problems = Rules.Check(CardCounts.Of("dragon", "dragon"), Catalog, CardCounts.Of("dragon"));

        Assert.Equal(
        [
            "The deck has 2 cards and needs at least 3.",
            "Dragon: 2 copies, but the limit is 1.",
            "Dragon: 2 copies, but you own 1.",
        ], problems);
        Assert.Equal(["There is no card 'ghost'."], Rules.Check(CardCounts.Of("ghost"), Catalog));
    }

    [Fact]
    public void Packs_follow_their_slots_and_odds()
    {
        var pack = new BoosterPack("starter",
            [PackSlot.Always("common"), new(new Dictionary<string, int> { ["common"] = 9, ["legendary"] = 1 })], Catalog);
        var random = new GameRandom(1);
        var packs = Enumerable.Range(0, 5000).Select(_ => pack.Open(random)).ToList();

        Assert.All(packs, p => Assert.NotEqual("dragon", p[0]));
        Assert.InRange(packs.Count(p => p[1] == "dragon") / 5000.0, 0.08, 0.12);
    }

    [Fact]
    public void A_pack_that_cannot_be_filled_is_refused() =>
        Assert.Throws<ArgumentException>(() => new BoosterPack("bad", [PackSlot.Always("mythic")], Catalog));

    [Fact]
    public void Trades_swap_cards_once()
    {
        var ann = CardCounts.Of("wolf", "wolf");
        var bob = CardCounts.Of("dragon");
        var offer = TradeOffer.Propose("ann", "bob", CardCounts.Of("wolf"), CardCounts.Of("dragon"), ann);

        var done = offer.Accept("bob", ann, bob);

        Assert.Equal(CardCounts.Of("wolf", "dragon"), done.FromCollection);
        Assert.Equal(CardCounts.Of("wolf"), done.ToCollection);
        Assert.Throws<TradeException>(() => done.Offer.Accept("bob", done.FromCollection, done.ToCollection));
        Assert.Throws<TradeException>(() => done.Offer.Cancel("ann"));
    }

    [Fact]
    public void Trades_check_people_and_ownership()
    {
        var ann = CardCounts.Of("wolf");
        var bob = CardCounts.Of("dragon");
        var wolf = CardCounts.Of("wolf");
        var offer = TradeOffer.Propose("ann", "bob", wolf, bob, ann);

        Assert.Throws<TradeException>(() => TradeOffer.Propose("ann", "ann", wolf, bob, ann));
        Assert.Throws<TradeException>(() => TradeOffer.Propose("ann", "bob", CardCounts.Empty, CardCounts.Empty, ann));
        Assert.Throws<TradeException>(() => TradeOffer.Propose("ann", "bob", bob, wolf, ann));
        Assert.Throws<TradeException>(() => offer.Accept("ann", ann, bob));
        Assert.Throws<TradeException>(() => offer.Accept("bob", CardCounts.Empty, bob)); // traded away meanwhile
        Assert.Throws<TradeException>(() => offer.Accept("bob", ann, CardCounts.Empty));
        Assert.Throws<TradeException>(() => offer.Decline("ann"));
        Assert.Throws<TradeException>(() => offer.Cancel("bob"));
        Assert.Equal(TradeStatus.Declined, offer.Decline("bob").Status);
    }
}
