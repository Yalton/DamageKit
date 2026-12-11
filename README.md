# DamageKit (Godot C# addon)

Part-based damage resolution for Godot 4 / C#: a body is a graph of parts, each
with its own HP, damage multiplier and data-driven consequences for being
destroyed. One funnel resolves every damage source — ballistic, melee,
explosive, physics impact, bleedout tick — into a list of outcomes the caller
presents however it likes.

Dependency-free: only `using Godot` and `System`. Most of the module does not
touch Godot at all.

## Files

| File | Role |
|------|------|
| `CombatTypes.cs` | `PartId`, `DamageType`, `DeathManner`, `PartEffectKind`, `PartEffect`, `BodyPartSpec`. |
| `BodySpec.cs` | `BodySpec` — the part graph plus whole-body stats, and `Validate()`. |
| `BodyState.cs` | `BodyState` — mutable runtime HP/destroyed/severed state, with wire serialization. |
| `DamageResolver.cs` | `DamageEventData`, `DamageOutcome`, `OutcomeKind`, and the pure `Resolve()`. |
| `PoiseTracker.cs` | Sliding-window impulse accumulator for knockdowns. |
| `ImpactDamageCalculator.cs` | Rigid-body impact → damage, with a per-pair cooldown. |
| `DamageQueries.cs` | `Explode` / `Hitscan` / `MeleeSweep` against a hurtbox layer. |
| `IDamageTarget.cs` | `IDamageTarget` seam and `DamageQuerySettings`. |
| `HumanoidBodies.cs` | One worked six-part humanoid spec, for the demo and as a template. |
| `KitLive.cs` | Prints the `[DamageKit] live` marker once per process. |

No `Log.cs` ships with this module: its only output is the one-time liveness marker. The contract asks every
module to carry its own shim so that *if* it logs it does not reach for a
shared dependency — not that every module must log. `RngKit`, `BuildIdKit`,
`CrashKit` and `DebugLogKit` make the same call.

## Install

```bash
git submodule add git@repo.billbert.co:artifactory/DamageKit.git addons/DamageKit
```

Submodule only: do not copy or edit the kit's files. If you already committed the
folder inline, `git rm -r --cached addons/DamageKit` first; `git submodule add`
refuses a path that is already in the index.

## Wiring

No autoload. Give each damageable body a spec and a state, and send every hit
through `DamageResolver.Resolve`:

```csharp
using System.Collections.Generic;
using Godot;
using DamageKit;

public partial class Enemy : Node3D
{
    private BodySpec _spec = null!;
    private BodyState _state = null!;
    private readonly List<DamageOutcome> _outcomes = new();

    public override void _Ready()
    {
        _spec = HumanoidBodies.Grunt();   // first use prints "[DamageKit] live"
        _spec.Validate();
        _state = new BodyState(_spec);
    }

    public void TakeHit(long attackerPeer, float amount, PartId part, Vector3 at, Vector3 impulse)
    {
        DamageResolver.Resolve(_spec, _state,
            new DamageEventData(attackerPeer, DamageType.Ballistic, amount, part, at, impulse), _outcomes);
        foreach (var o in _outcomes)
            if (o.Kind == OutcomeKind.Died) QueueFree();
    }
}
```

Running the game prints `[DamageKit] live` once, on the first use of any kit
type.

## Setup

There is no autoload. Install the submodule (see Install) and call into it.

For `DamageQueries` only, two things must line up with your project:

1. Per-part hurtboxes are `Area3D`s on a collision layer of your choosing, each
   carrying its `PartId` as integer metadata:
   ```csharp
   area.SetMeta("damage_part", (int)PartId.Head);
   ```
2. The `Area3D`'s **parent** implements `IDamageTarget`.

Then describe that layout once:

```csharp
var settings = new DamageQuerySettings(
    HurtboxMask: 1u << 4,        // whatever layer your hurtboxes are on
    WorldMask:   1u,             // solid geometry that should block a hitscan
    PartMetaKey: "damage_part");
```

## API

```csharp
using DamageKit;

// 1. Describe a body once, validate it once.
var spec = HumanoidBodies.Grunt();
spec.Validate();

// 2. Each live body owns a state.
var state = new BodyState(spec);

// 3. Every damage source funnels through one call.
var outcomes = new List<DamageOutcome>();
DamageResolver.Resolve(spec, state,
    new DamageEventData(sourcePeer: 1, DamageType.Ballistic, 25f, PartId.Head,
                        hitPosition, impulse),
    outcomes);

// 4. Present what happened.
foreach (var outcome in outcomes)
{
    switch (outcome.Kind)
    {
        case OutcomeKind.PartSevered:   SpawnGib(outcome.Part); break;
        case OutcomeKind.Died:          Ragdoll(outcome.Manner); break;
        case OutcomeKind.MovementSlowed: Speed *= outcome.Value; break;
    }
}
```

- **`Resolve` clears the outcome list first**, so reuse one list across every
  hit rather than allocating per shot.
- `BodyState.Serialize(spec)` / `BodyState.Deserialize(spec, bytes)` for
  replication — a six-part humanoid is 11 bytes.
- `PoiseTracker.AddImpulse(magnitude)` returns true on the hit that knocks down.
- `ImpactDamageCalculator.Compute(objectId, targetId, mass, relativeSpeed)`
  returns 0 for a harmless or cooling-down contact.

## Design notes

**The torso is the HP pool.** There is no separate whole-body health value.
Each part conducts `TransferFraction` of what it takes into its parent, so
sustained limb fire kills through attrition without anything having to track a
global total that could drift out of sync with the parts.

**A destroyed part still conducts.** Shooting a severed arm deals the arm
nothing but keeps chipping the torso. Absorbing damage into a destroyed limb
would make dismemberment a defensive buff.

**Transferred damage is re-typed `Direct`.** Otherwise an explosion that
reaches the torso through a limb would gib every part up the chain, because
`Explosive` unconditionally gibs.

**Time is injected, not read.** `PoiseTracker` and `ImpactDamageCalculator`
both take a `Func<long>` clock. That is what makes them testable off-frame and
deterministic in a replay; pass `() => (long)Time.GetTicksMsec()` in a live
game.

## Porting caveats

This is a coupling-cut of BrutalArena's `Scripts/Combat/`, not a straight copy.

- **`NetworkEnemy` → `IDamageTarget`.** In the source, `DamageQueries` named the
  game's own 686-line enemy node directly, which is why the queries could not be
  lifted out as-is. They now find any parent implementing the interface. This
  was the module's only real coupling, and it did **not** show up in a name grep
  for the usual host singletons — the standalone build found it.
- **`CombatLayers` → `DamageQuerySettings`.** The source hardcoded layer bits
  matching its own `project.godot` (`Hurtboxes = 1 << 4`) and the metadata key
  `"enemy_part"`. Both are now supplied by the caller, since layer numbering is
  a host concern. The defaults match the original so a port can start by passing
  `new DamageQuerySettings()`.
- **`EnemyPartSpec`/`EnemyBodySpec` → `BodyPartSpec`/`BodySpec`.** Nothing about
  the system is enemy-specific; player characters are the obvious second user.
- **`PeelSeverity` and `EnemyStatus` were left behind.** Both belong to
  BrutalArena's gore-presentation and ragdoll systems, which are not part of
  this module. `PeelSeverity.ReferenceDamage` in particular is baked into a
  replicated severity value, so it belongs with the code that replicates it.
- **`NetworkEnemy`, `EnemyManager`, `EnemyAnimator`, `ChunkPromotion*` were left
  behind.** Those are the game's entities and presentation, not the system.
- **Server authority is a convention here, not an enforcement.** `Explode` and
  `MeleeSweep` read world state to decide who was hit and should run on the
  server. The source checked `context.Multiplayer.IsServer()` inside `Explode`;
  that check is removed, because the module has no opinion about your authority
  model and enforcing one would mean reaching for a multiplayer singleton.
  Gate the calls yourself.
- **`ImpactDamageCalculator` gained `Forget(id)`, `TrackedPairs` and `Reset()`.**
  The original's cooldown table grew one entry per (object, target) pair with no
  eviction path. This library has already shipped that exact leak twice by
  dropping an eviction method during extraction, so it is part of the API here.
  **You must call `Forget` when an object or target despawns** — nothing else
  will.

## Provenance

Extracted from `BrutalArena/Scripts/Combat/`, which was the only candidate in
the gameplay survey to scan with no host coupling at all. It arrived with an
xunit suite (`DamageResolverTests`, `BodyStateTests`,
`ImpactDamageCalculatorTests`); all 20 of those assertions are ported into
`DamageKit.demo`'s smoke harness, alongside new coverage for `BodySpec.Validate`,
`PoiseTracker` and the new eviction API — 43 assertions total.
