namespace CardGameEngine.Tests;

internal static class Play
{
    /// <summary>Plays random legal moves until the match ends or the limit is hit.</summary>
    public static void Randomly(Match match, ulong seed, int maxActions = 2000, Action<SubmitResult>? afterEach = null)
    {
        var random = new GameRandom(seed);
        for (var i = 0; i < maxActions && match.State.Result is null; i++)
        {
            var result = match.Submit(match.State.PendingChoice is { } choice
                ? GameAction.Choose(choice.Player, random.Pick(choice.Options))
                : random.Pick(match.LegalActions(match.State.ActivePlayer)));
            Assert.True(result.Accepted, result.Refusal);
            afterEach?.Invoke(result);
        }
    }
}
