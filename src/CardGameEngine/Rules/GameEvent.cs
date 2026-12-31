using System.Text.Json.Serialization;

namespace CardGameEngine;

/// <summary>Something that happened. User interfaces animate from these and triggers listen for them.</summary>
[JsonDerivedType(typeof(CardCreated), "cardCreated")]
[JsonDerivedType(typeof(CardMoved), "cardMoved")]
[JsonDerivedType(typeof(ZoneShuffled), "zoneShuffled")]
[JsonDerivedType(typeof(CardCounterChanged), "cardCounterChanged")]
[JsonDerivedType(typeof(PlayerCounterChanged), "playerCounterChanged")]
[JsonDerivedType(typeof(TurnStarted), "turnStarted")]
[JsonDerivedType(typeof(PhaseStarted), "phaseStarted")]
[JsonDerivedType(typeof(PlayerEliminated), "playerEliminated")]
[JsonDerivedType(typeof(GameNote), "note")]
[JsonDerivedType(typeof(GameEnded), "gameEnded")]
public abstract record GameEvent
{
    /// <summary>This event as one viewer may know it, or null if they may not know about it at all.</summary>
    internal virtual GameEvent? RedactFor(int? viewer, Func<ZoneKey, bool> canSee) => this;
}

/// <param name="Card">The card, or null when the viewer may not know which card it is.</param>
/// <param name="DefinitionId">The printed card, or null when hidden.</param>
public sealed record CardCreated(int? Card, string? DefinitionId, ZoneKey Zone) : GameEvent
{
    internal override GameEvent RedactFor(int? viewer, Func<ZoneKey, bool> canSee) =>
        canSee(Zone) ? this : this with { Card = null, DefinitionId = null };
}

/// <inheritdoc cref="CardCreated"/>
public sealed record CardMoved(int? Card, string? DefinitionId, ZoneKey From, ZoneKey To) : GameEvent
{
    internal override GameEvent RedactFor(int? viewer, Func<ZoneKey, bool> canSee) =>
        canSee(From) || canSee(To) ? this : this with { Card = null, DefinitionId = null };
}

public sealed record ZoneShuffled(ZoneKey Zone) : GameEvent;

public sealed record CardCounterChanged(int Card, ZoneKey Zone, string Counter, int Before, int After) : GameEvent
{
    internal override GameEvent? RedactFor(int? viewer, Func<ZoneKey, bool> canSee) => canSee(Zone) ? this : null;
}

public sealed record PlayerCounterChanged(int Player, string Counter, int Before, int After) : GameEvent;
public sealed record TurnStarted(int Turn, int Player) : GameEvent;
public sealed record PhaseStarted(string Phase, int Player) : GameEvent;
public sealed record PlayerEliminated(int Player) : GameEvent;
public sealed record GameEnded(GameResult Result) : GameEvent;

/// <summary>A game-specific happening the engine has no event for, such as "attacked".</summary>
/// <param name="OnlyFor">The one player who may see it, or null for everyone.</param>
public sealed record GameNote(string Name, int Player, int? Card = null, Target? Target = null, int Amount = 0, int? OnlyFor = null) : GameEvent
{
    internal override GameEvent? RedactFor(int? viewer, Func<ZoneKey, bool> canSee) =>
        OnlyFor is null || OnlyFor == viewer ? this : null;
}
