#nullable enable
using System;
using System.Collections.Generic;

namespace SolvabilityKit;

/// <summary>
/// A rule that can veto a generated candidate.
/// </summary>
/// <typeparam name="T">Whatever your generator produces — a level, a puzzle, a property set.</typeparam>
/// <remarks>
/// Predicates say <em>no</em>, never yes. That asymmetry is the whole design: each rule only
/// has to recognise its own failure, and adding a new rule can never accidentally approve
/// something an existing rule rejected.
/// </remarks>
public interface ISolvabilityPredicate<in T>
{
    /// <summary>A short stable name, used in rejection reports. Make it diagnosable.</summary>
    string Name { get; }

    /// <summary>True to veto this candidate.</summary>
    bool Rejects(T candidate);
}

/// <summary>
/// A predicate built from a lambda, for rules not worth their own class.
/// </summary>
/// <remarks>
/// Named <c>LambdaPredicate</c> rather than the more obvious <c>Predicate</c> because that
/// would collide with <see cref="System.Predicate{T}"/> in every consumer that has
/// <c>using System;</c> — which is every consumer.
/// </remarks>
public sealed class LambdaPredicate<T> : ISolvabilityPredicate<T>
{
    private readonly Func<T, bool> _rejects;

    public LambdaPredicate(string name, Func<T, bool> rejects)
    {
        KitLive.Announce();
        Name = string.IsNullOrEmpty(name) ? "unnamed" : name;
        _rejects = rejects ?? throw new ArgumentNullException(nameof(rejects));
    }

    public string Name { get; }
    public bool Rejects(T candidate) => _rejects(candidate);
}

/// <summary>
/// Composes predicates into one accept/reject decision.
/// </summary>
/// <remarks>
/// A candidate is solvable when <em>no</em> predicate vetoes it. Order does not affect the
/// verdict, only which rejection is reported first — so put the cheap checks early.
/// </remarks>
public sealed class SolvabilityGate<T>
{
    private readonly List<ISolvabilityPredicate<T>> _predicates;

    public SolvabilityGate(params ISolvabilityPredicate<T>[] predicates)
        : this((IEnumerable<ISolvabilityPredicate<T>>)predicates) { }

    public SolvabilityGate(IEnumerable<ISolvabilityPredicate<T>> predicates)
    {
        KitLive.Announce();
        if (predicates is null) throw new ArgumentNullException(nameof(predicates));
        _predicates = new List<ISolvabilityPredicate<T>>(predicates);
    }

    public int PredicateCount => _predicates.Count;

    public IReadOnlyList<ISolvabilityPredicate<T>> Predicates => _predicates;

    /// <summary>True when no predicate vetoes. An empty gate accepts everything.</summary>
    public bool Accepts(T candidate) => FirstRejection(candidate) is null;

    /// <summary>
    /// The name of the first predicate to veto, or null if the candidate is accepted.
    /// </summary>
    /// <remarks>
    /// Reporting <em>which</em> rule refused is the difference between a generator you can
    /// debug and one that just says no. Returns the first, not all of them, because that is
    /// enough to act on and cheap enough to call in a hot retry loop.
    /// </remarks>
    public string? FirstRejection(T candidate)
    {
        for (var i = 0; i < _predicates.Count; i++)
            if (_predicates[i].Rejects(candidate)) return _predicates[i].Name;
        return null;
    }

    /// <summary>Every predicate that vetoes. Slower; for diagnosing one bad candidate rather
    /// than for the generation loop.</summary>
    public IReadOnlyList<string> AllRejections(T candidate)
    {
        List<string>? names = null;
        for (var i = 0; i < _predicates.Count; i++)
        {
            if (!_predicates[i].Rejects(candidate)) continue;
            names ??= new List<string>();
            names.Add(_predicates[i].Name);
        }
        return (IReadOnlyList<string>?)names ?? Array.Empty<string>();
    }
}
