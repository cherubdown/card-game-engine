namespace CardGameEngine.Collecting;

public enum TradeStatus { Open, Accepted, Declined, Cancelled }

/// <summary>
/// An offer from one player to another. Immutable: each step returns the new offer. The engine decides
/// what is allowed; the game's server stores offers and collections.
/// </summary>
public sealed record TradeOffer
{
    private TradeOffer() { }

    public required Guid Id { get; init; }
    public required string From { get; init; }
    public required string To { get; init; }
    /// <summary>What <see cref="From"/> gives.</summary>
    public required CardCounts Offered { get; init; }
    /// <summary>What <see cref="From"/> wants back. Can be empty, for a gift.</summary>
    public required CardCounts Requested { get; init; }
    public TradeStatus Status { get; private init; }

    /// <summary>Makes an offer, or throws <see cref="TradeException"/> if it cannot be made.</summary>
    public static TradeOffer Propose(string from, string to, CardCounts offered, CardCounts requested, CardCounts fromCollection)
    {
        if (from == to) throw new TradeException("You cannot trade with yourself.");
        if (offered.Total == 0 && requested.Total == 0) throw new TradeException("The trade is empty.");
        if (!fromCollection.Contains(offered)) throw new TradeException("You do not own all the cards you offered.");
        return new TradeOffer { Id = Guid.NewGuid(), From = from, To = to, Offered = offered, Requested = requested };
    }

    /// <summary>
    /// Accepts the offer and swaps the cards. Ownership is checked again, because either side may have
    /// traded cards away since. The caller must read both collections and save all three results in one
    /// transaction, or two trades at once could copy cards.
    /// </summary>
    public CompletedTrade Accept(string by, CardCounts fromCollection, CardCounts toCollection)
    {
        RequireOpen();
        if (by != To) throw new TradeException("Only the player who got the offer can accept it.");
        if (!fromCollection.Contains(Offered)) throw new TradeException($"{From} no longer has all the offered cards.");
        if (!toCollection.Contains(Requested)) throw new TradeException("You do not have all the requested cards.");
        return new CompletedTrade(
            this with { Status = TradeStatus.Accepted },
            fromCollection.Remove(Offered).Add(Requested),
            toCollection.Remove(Requested).Add(Offered));
    }

    public TradeOffer Decline(string by)
    {
        RequireOpen();
        if (by != To) throw new TradeException("Only the player who got the offer can decline it.");
        return this with { Status = TradeStatus.Declined };
    }

    public TradeOffer Cancel(string by)
    {
        RequireOpen();
        if (by != From) throw new TradeException("Only the player who made the offer can cancel it.");
        return this with { Status = TradeStatus.Cancelled };
    }

    private void RequireOpen()
    {
        if (Status != TradeStatus.Open) throw new TradeException($"This trade is already {Status.ToString().ToLowerInvariant()}.");
    }
}

public sealed record CompletedTrade(TradeOffer Offer, CardCounts FromCollection, CardCounts ToCollection);

/// <summary>A trade step that is not allowed. The message can be shown to the player.</summary>
public sealed class TradeException(string message) : Exception(message);
