namespace CardGameEngine;

/// <summary>
/// The game's rules asked for something impossible, which is a bug in the game and not a player's
/// mistake. An illegal move never throws: it comes back as a refused <see cref="SubmitResult"/>.
/// </summary>
public sealed class RulesException(string message) : Exception(message);
