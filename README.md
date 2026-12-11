# SolvabilityKit (Godot C# addon)

Generate, validate, retry — for Godot 4 / C#. A procedural generator that
**proves** its output is usable before handing it to a player, bounded so
contradictory rules fail loudly instead of hanging, and reporting *which* rule
was responsible.

Dependency-free, and Godot-free in fact — nothing here has `using Godot`.

## Files

| File | Role |
|------|------|
| `SolvabilityGate.cs` | `ISolvabilityPredicate<T>`, `LambdaPredicate<T>`, `SolvabilityGate<T>`. |
| `RetryGenerator.cs` | The bounded retry loop, `GenerationFailure`, `PickWithoutReplacement`. |
| `KitLive.cs` | Prints the `[SolvabilityKit] live` marker once per process. |

No `Log.cs`: the only output is the one-time liveness marker. Failures are returned or thrown, not printed.

## Install

```bash
git submodule add git@repo.billbert.co:artifactory/SolvabilityKit.git addons/SolvabilityKit
```

Submodule only: do not copy or edit the kit's files. If you already committed the
folder inline, `git rm -r --cached addons/SolvabilityKit` first; `git submodule add`
refuses a path that is already in the index.

## Wiring

No autoload and no setup step. Describe what makes a candidate unsolvable, then
let `RetryGenerator` keep generating until one passes:

```csharp
using System.Collections.Generic;
using Godot;
using SolvabilityKit;

public partial class LevelMaker : Node
{
    private readonly SolvabilityGate<List<string>> _gate = new(   // prints "[SolvabilityKit] live" once
        new LambdaPredicate<List<string>>("needs-exit", room => !room.Contains("exit")));

    private readonly RandomNumberGenerator _rng = new();

    public void Make()
    {
        if (RetryGenerator.TryGenerate<List<string>>(
                attempt => _rng.Randf() < 0.5f ? new List<string> { "exit" } : new List<string>(),
                _gate, out var room, out var failure))
            GD.Print($"room with {room!.Count} features");
        else
            GD.PushError(failure.ToString());
    }
}
```

Running the game prints `[SolvabilityKit] live` once, when the first kit object
is created or `RetryGenerator` is first used. The kit has no Godot dependency,
so it writes the marker with `System.Console.WriteLine`, which lands on the same
stdout as `GD.Print`.

## The idea

Anything can produce a level. The hard part is **never shipping one that cannot be
finished** — a locked door with the key behind it, a puzzle with no deducible
solution, a room with no exit.

The pattern: express each way generation can go wrong as a rule that *vetoes*, put
the rules behind one gate, and loop until a candidate survives all of them.

Rules only ever say **no**. That asymmetry is the design: each rule recognises
only its own failure, and adding a rule can never accidentally approve something
another rule rejected.

## API

```csharp
using SolvabilityKit;

var gate = new SolvabilityGate<Level>(
    new LambdaPredicate<Level>("needs-exit",  lvl => !lvl.Has("exit")),
    new LambdaPredicate<Level>("needs-key",   lvl => !lvl.Has("key")),
    new ReachabilityPredicate());          // your own, for anything non-trivial

var rng = new Random(seed);                // seeded: same seed, same level

if (RetryGenerator.TryGenerate<Level>(
        attempt => BuildCandidate(rng, widen: attempt / 50),
        gate, out var level, out var failure))
{
    Use(level!);
}
else
{
    GD.PushError(failure.ToString());
    // "no candidate accepted in 200 attempts; rejections: needs-key=200"
    UseHandcraftedFallback();
}
```

At content-build time, where an unsolvable generator should stop the build, use
the throwing form instead:

```csharp
var level = RetryGenerator.Generate<Level>(produce, gate);
```

## Design notes

**The attempt cap matters as much as the gate.** Without one, contradictory rules
hang the game on a loop that will never terminate. With one, you get a bounded
failure — and the failure carries the name of the rule that caused it.

**The rejection tally is the point.** A generator that produces nothing is almost
always *one* over-strict rule, and `GenerationFailure.WorstOffender` names it
instead of leaving you to bisect. This is the module's main addition over the
source, which threw `"Could not generate in 200 attempts"` with no clue why.

**The producer receives the attempt number.** So a generator can widen its own
search as attempts mount rather than rolling identically two hundred times.

**Order affects the report, never the verdict.** Put cheap checks first;
`FirstRejection` short-circuits.

**`TryGenerate` at runtime, `Generate` at build time.** Falling back to a
handcrafted level beats crashing a player; failing a build beats shipping a
generator that cannot generate.

**Rolls are injected, not owned.** `PickWithoutReplacement` takes a
`Func<int, int>` matching `Random.Next(exclusiveMax)`, so a seeded generator gives
reproducible output — which is what lets a player report "seed 41207 is broken"
and you actually see it.

**`LambdaPredicate`, not `Predicate`.** The obvious name collides with
`System.Predicate<T>` in every consumer that has `using System;`, which is every
consumer. Caught by the demo build.

## Porting caveats

Generalised from `containment/Core/Generation/` (251 lines, 6 files).

- **The interface became generic.** The source's `ISolvabilityPredicate` took
  `IReadOnlyList<Property>` — that game's deduction vocabulary. `ISolvabilityPredicate<T>`
  works on anything.
- **Predicates gained a `Name`.** The source had none, which is why its failures
  could not say what went wrong.
- **All three concrete predicates were left behind.** `SeparabilityPredicate`
  (111 lines), `AxisConflictPredicate` and `CounterConflictPredicate` key off
  `Property`, `SensorType` and `ReadingPattern` — a specific deduction model where
  a puzzle is solvable when every property has a sensor channel that uniquely
  confirms it. Clever, and not portable. Write your own; the gate is the reusable
  half.
- **`Generator` → `RetryGenerator`.** The source's version hardcoded its own
  entity shape, tier-to-count rules and danger scoring. What generalised is the
  loop: produce, check, retry, cap, fail with a reason.
- **`GenerationException` now carries a structured `GenerationFailure`** rather
  than only a message string.
- **`TryGenerate` is new.** The source only threw, which is right at build time
  and wrong at runtime.
- **The rejection tally is new.**
- **`PickN` → `PickWithoutReplacement`**, generic, with the roll injected instead
  of a `System.Random` field, and clamped against a misbehaving roll source.

**Not included:** the rest of `containment/Core/` — the economy simulation, the
environment model, the clock presentation. That is a specific game, cleanly
written, and roughly 3,700 lines of it does not generalise. The solvability gate
was the idea worth lifting out.

## Provenance

Generalised from `containment/Core/Generation/`, catalogued as C5 and described
there as *"mechanically the cleanest thing in this document — but a specific
simulation, not a framework. The genuinely portable idea inside it is the
solvability gate: generate a puzzle, then prove it is solvable against pluggable
predicates before shipping it to the player."* That assessment held exactly: 251
lines of generation code yielded a module, and the surrounding 3,665 lines stayed
where they were.
