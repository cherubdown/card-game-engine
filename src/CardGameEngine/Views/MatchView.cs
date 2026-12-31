namespace CardGameEngine;

public sealed record CardView(int Id, string DefinitionId, int? Owner, IReadOnlyDictionary<string, int> Counters);

/// <param name="Cards">The cards, top first, or null when the viewer may only know how many there are.</param>
public sealed record ZoneView(string Name, int? Owner, int Count, IReadOnlyList<CardView>? Cards);

public sealed record PlayerView(int Index, string Name, bool Eliminated, IReadOnlyDictionary<string, int> Counters);

/// <summary>A match as one player, or a spectator, may see it. Safe to send to them.</summary>
/// <param name="Choice">The question this viewer must answer, if any.</param>
/// <param name="WaitingFor">The player the match is waiting for, or null once it has ended.</param>
/// <param name="LegalActions">What this viewer can do now. An open choice is in <paramref name="Choice"/> instead.</param>
public sealed record MatchView(
    int? Viewer, int Turn, int ActivePlayer, string Phase, int? WaitingFor, GameResult? Result,
    IReadOnlyList<PlayerView> Players, IReadOnlyList<ZoneView> Zones,
    PendingChoice? Choice, IReadOnlyList<GameAction> LegalActions)
{
    public ZoneView Zone(string name, int? owner = null) => Zones.First(z => z.Name == name && z.Owner == owner);
}
