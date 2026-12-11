#nullable enable
using System;
using System.Collections.Generic;

namespace SolvabilityKit;

/// <summary>
/// Why generation failed, and which rules were responsible.
/// </summary>
/// <param name="Attempts">How many candidates were tried.</param>
/// <param name="RejectionsByPredicate">
/// How often each predicate vetoed. This is the field that makes a failure actionable: a
/// generator that cannot produce anything is almost always one over-strict rule, and this
/// names it instead of leaving you to bisect.
/// </param>
public readonly record struct GenerationFailure(
    int Attempts,
    IReadOnlyDictionary<string, int> RejectionsByPredicate)
{
    /// <summary>The predicate that vetoed most often — the first thing to look at.</summary>
    public string? WorstOffender
    {
        get
        {
            string? worst = null;
            var best = 0;
            foreach (var pair in RejectionsByPredicate)
                if (pair.Value > best) { best = pair.Value; worst = pair.Key; }
            return worst;
        }
    }

    public override string ToString()
    {
        if (RejectionsByPredicate.Count == 0)
            return $"no candidate accepted in {Attempts} attempts (no predicate reported a rejection)";

        var parts = new List<string>();
        foreach (var pair in RejectionsByPredicate) parts.Add($"{pair.Key}={pair.Value}");
        parts.Sort(StringComparer.Ordinal);
        return $"no candidate accepted in {Attempts} attempts; rejections: {string.Join(", ", parts)}";
    }
}

/// <summary>Thrown by <see cref="RetryGenerator.Generate{T}"/> when nothing is accepted.</summary>
public sealed class GenerationException : Exception
{
    public GenerationException(GenerationFailure failure)
        : base(failure.ToString()) => Failure = failure;

    public GenerationFailure Failure { get; }
}

/// <summary>
/// Generate, validate, retry — bounded, and loud when it gives up.
/// </summary>
/// <remarks>
/// The pattern this module exists for: a procedural generator that <em>proves</em> its output
/// is usable before handing it to a player. Anything can produce a level; the hard part is
/// never shipping one that cannot be finished.
/// <para>
/// The attempt cap matters as much as the gate. Without one, contradictory rules hang the
/// game on a loop that will never terminate; with one, you get a bounded failure carrying the
/// name of the rule that caused it.
/// </para>
/// </remarks>
public static class RetryGenerator
{
    // The first use of any kit type prints the liveness marker.
    static RetryGenerator() => KitLive.Announce();

    /// <summary>Attempts allowed when none is specified.</summary>
    public const int DefaultMaxAttempts = 200;

    /// <summary>
    /// Produces candidates until one passes the gate.
    /// </summary>
    /// <param name="produce">
    /// Makes one candidate. Receives the zero-based attempt number, so a generator can widen
    /// its own search as attempts mount rather than rolling identically forever.
    /// </param>
    /// <param name="gate">The rules a candidate must survive.</param>
    /// <param name="result">The accepted candidate, or <c>default</c> on failure.</param>
    /// <param name="failure">Attempt count and per-predicate rejection tally on failure.</param>
    /// <param name="maxAttempts">Cap. Values below 1 are treated as 1.</param>
    /// <returns>True when a candidate was accepted.</returns>
    public static bool TryGenerate<T>(
        Func<int, T> produce,
        SolvabilityGate<T> gate,
        out T? result,
        out GenerationFailure failure,
        int maxAttempts = DefaultMaxAttempts)
    {
        if (produce is null) throw new ArgumentNullException(nameof(produce));
        if (gate is null) throw new ArgumentNullException(nameof(gate));

        var attempts = Math.Max(1, maxAttempts);
        var tally = new Dictionary<string, int>(StringComparer.Ordinal);

        for (var attempt = 0; attempt < attempts; attempt++)
        {
            var candidate = produce(attempt);
            var rejectedBy = gate.FirstRejection(candidate);
            if (rejectedBy is null)
            {
                result = candidate;
                failure = default;
                return true;
            }
            tally[rejectedBy] = tally.GetValueOrDefault(rejectedBy) + 1;
        }

        result = default;
        failure = new GenerationFailure(attempts, tally);
        return false;
    }

    /// <summary>
    /// As <see cref="TryGenerate{T}"/>, but throws <see cref="GenerationException"/> rather
    /// than returning false.
    /// </summary>
    /// <remarks>
    /// Use this at content-build time, where an unsolvable generator should stop the build.
    /// Prefer <see cref="TryGenerate{T}"/> at runtime, where falling back to a handcrafted
    /// level beats crashing the player.
    /// </remarks>
    public static T Generate<T>(
        Func<int, T> produce,
        SolvabilityGate<T> gate,
        int maxAttempts = DefaultMaxAttempts)
    {
        if (TryGenerate(produce, gate, out var result, out var failure, maxAttempts))
            return result!;
        throw new GenerationException(failure);
    }

    /// <summary>
    /// Picks <paramref name="count"/> distinct items, without replacement.
    /// </summary>
    /// <param name="pool">Source items. Not modified.</param>
    /// <param name="count">How many to take. Clamped to the pool size.</param>
    /// <param name="nextBelow">
    /// Returns a value in <c>[0, exclusiveMax)</c> — <c>Random.Next</c> matches this exactly.
    /// Seed it for reproducible generation.
    /// </param>
    public static List<T> PickWithoutReplacement<T>(
        IReadOnlyList<T> pool, int count, Func<int, int> nextBelow)
    {
        if (pool is null) throw new ArgumentNullException(nameof(pool));
        if (nextBelow is null) throw new ArgumentNullException(nameof(nextBelow));

        var remaining = new List<T>(pool);
        var take = Math.Clamp(count, 0, remaining.Count);
        var picked = new List<T>(take);

        for (var i = 0; i < take; i++)
        {
            var index = nextBelow(remaining.Count);
            index = Math.Clamp(index, 0, remaining.Count - 1);
            picked.Add(remaining[index]);
            remaining.RemoveAt(index);
        }

        return picked;
    }
}
