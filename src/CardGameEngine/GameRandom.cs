namespace CardGameEngine;

/// <summary>
/// Seeded random numbers (SplitMix64) whose output is the same on every machine and .NET version,
/// which <see cref="Random"/> does not promise. Replays depend on this, so never change the algorithm.
/// </summary>
public sealed class GameRandom(ulong seed)
{
    private ulong _state = seed;

    /// <summary>A seed players cannot guess. Use it for real matches and packs.</summary>
    public static ulong NewSeed() =>
        BitConverter.ToUInt64(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8));

    internal GameRandom Clone() => new(_state);

    private ulong NextUInt64()
    {
        unchecked
        {
            var z = _state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }

    /// <summary>A number from 0 up to, but not including, <paramref name="exclusiveMax"/>.</summary>
    public int Next(int exclusiveMax)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(exclusiveMax);
        var max = (ulong)exclusiveMax;
        var limit = ulong.MaxValue - ulong.MaxValue % max; // reject the uneven tail so every result is equally likely
        ulong value;
        do value = NextUInt64(); while (value >= limit);
        return (int)(value % max);
    }

    public T Pick<T>(IReadOnlyList<T> items) => items[Next(items.Count)];

    public void Shuffle<T>(IList<T> items)
    {
        for (var i = items.Count - 1; i > 0; i--)
        {
            var j = Next(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }
}
