namespace CardGameEngine;

public enum TargetKind { Card, Player, Option }

/// <summary>Something that can be pointed at: a card, a player, or a numbered option such as yes/no.</summary>
public readonly record struct Target(TargetKind Kind, int Id)
{
    public static Target Card(int id) => new(TargetKind.Card, id);
    public static Target Player(int index) => new(TargetKind.Player, index);
    public static Target Option(int number) => new(TargetKind.Option, number);
}

/// <summary>Something a player asks to do. Plain data, so it can be sent over a network and saved.</summary>
public sealed record GameAction(int Player, string Type, int? Card = null, Target? Target = null)
{
    /// <summary>The type of the action that answers a <see cref="CardGameEngine.PendingChoice"/>.</summary>
    public const string ChooseType = "$choose";

    /// <summary>What was picked, for an answer to a choice.</summary>
    public IReadOnlyList<Target> Chosen { get; init; } = [];

    public static GameAction Choose(int player, params IReadOnlyList<Target> chosen) =>
        new(player, ChooseType) { Chosen = chosen };
}

/// <summary>A request to run one of the game's named effects.</summary>
/// <param name="Player">The player who caused it.</param>
/// <param name="Source">The card that caused it, if any.</param>
public sealed record EffectCall(string Effect, int Player, int? Source = null, Target? Target = null, int Amount = 0)
{
    /// <summary>The player's picks, when this effect follows a choice.</summary>
    public IReadOnlyList<Target> Chosen { get; init; } = [];
}

/// <summary>A question for one player. The match waits until it is answered.</summary>
/// <param name="Then">The effect to run with the answer in <see cref="EffectCall.Chosen"/>.</param>
public sealed record PendingChoice(int Player, string Prompt, IReadOnlyList<Target> Options, int Min, int Max, EffectCall Then);

/// <summary>What came of submitting an action.</summary>
/// <param name="Refusal">Why the action was refused, or null if it was accepted.</param>
/// <param name="Events">
/// Everything that happened, hidden cards included. Send players <see cref="Match.EventsFor"/> instead.
/// </param>
public sealed record SubmitResult(string? Refusal, IReadOnlyList<GameEvent> Events)
{
    public bool Accepted => Refusal is null;
}
