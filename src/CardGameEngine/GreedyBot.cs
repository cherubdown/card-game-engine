namespace CardGameEngine;

/// <summary>
/// A simple opponent for any game. It tries each legal move on a copy of the match and takes the one
/// that leaves the best score. It looks one move ahead and its copies include hidden cards, so it can
/// know what it is about to draw.
/// </summary>
/// <param name="score">How good a state is for the given player. Higher is better.</param>
public sealed class GreedyBot(Func<GameState, int, double> score)
{
    /// <summary>The move to submit. Only call this when the match is waiting for the player.</summary>
    public GameAction Decide(Match match, int player)
    {
        var options = match.State.PendingChoice is { } choice ? Answers(choice) : match.LegalActions(player);
        return options.MaxBy(action =>
        {
            var copy = match.Fork();
            return copy.Submit(action).Accepted ? Value(copy.State, player) : double.NegativeInfinity;
        }) ?? throw new InvalidOperationException($"Player {player} has no legal action. Games should always offer one, such as ending the turn.");
    }

    private double Value(GameState state, int player) => state.Result switch
    {
        null => score(state, player),
        { Winners: [] } => 0,
        var result => result.Winners.Contains(player) ? double.MaxValue : double.MinValue,
    };

    /// <summary>Every single pick, or just the first few options when several are required.</summary>
    private static IReadOnlyList<GameAction> Answers(PendingChoice choice)
    {
        if (choice.Min > 1) return [GameAction.Choose(choice.Player, [.. choice.Options.Take(choice.Min)])];
        List<GameAction> answers = [];
        if (choice.Min == 0) answers.Add(GameAction.Choose(choice.Player));
        if (choice.Max > 0) answers.AddRange(choice.Options.Select(option => GameAction.Choose(choice.Player, option)));
        return answers;
    }
}
