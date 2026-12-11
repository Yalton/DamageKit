using System;
using System.Collections.Generic;
using Godot;

namespace DamageKit;

public enum OutcomeKind : byte
{
    PartDamaged = 0, PartDestroyed = 1, PartSevered = 2, PartGibbed = 3, Died = 4,
    BleedoutStarted = 5, MovementSlowed = 6, AttackDisabled = 7, Staggered = 8,
}

/// <summary>
/// The single damage funnel: every source — impact, melee, ballistic, explosive, a bleedout
/// tick — reduces to one of these before touching body state. That is the point of the
/// module: one shape in, one list of outcomes out, no damage logic anywhere else.
/// </summary>
public readonly record struct DamageEventData(
    long SourcePeer, DamageType Type, float Amount, PartId Part, Vector3 Position, Vector3 Impulse);

public readonly record struct DamageOutcome(
    OutcomeKind Kind, PartId Part, float Value = 0f, DeathManner Manner = DeathManner.CleanRagdoll);

/// <summary>
/// Pure damage resolution. No Godot nodes, no singletons, no time — give it a spec, a state
/// and an event, and it tells you everything that happened. Run it on the server and
/// replicate the outcomes; running it on a client is safe but decides nothing.
/// </summary>
public static class DamageResolver
{
    // The first use of any kit type prints the liveness marker.
    static DamageResolver() => KitLive.Announce();

    /// <summary>
    /// Apply one damage event. Mutates <paramref name="state"/> and appends to
    /// <paramref name="outcomes"/>, which is cleared first so the caller can reuse one list
    /// across every hit without allocating.
    /// </summary>
    public static void Resolve(
        BodySpec spec, BodyState state, DamageEventData ev, List<DamageOutcome> outcomes)
    {
        outcomes.Clear();
        if (!state.IsDead) ApplyToPart(spec, state, ev.Part, ev.Amount, ev.Type, outcomes);
    }

    private static void ApplyToPart(
        BodySpec spec, BodyState state, PartId partId, float amount, DamageType type,
        List<DamageOutcome> outcomes)
    {
        var index = spec.IndexOf(partId);
        if (index < 0 || amount <= 0f || state.IsDead) return;
        var part = spec.Parts[index];

        // An already-destroyed part absorbs nothing but still conducts to its parent, so
        // shooting a severed arm keeps chipping the torso instead of doing nothing.
        if (!state.IsDestroyed(index))
        {
            var effective = amount * part.DamageMultiplier;
            var newHp = state.Hp(index) - effective;
            state.SetHp(index, Math.Max(newHp, 0f));
            outcomes.Add(new DamageOutcome(OutcomeKind.PartDamaged, partId, effective));
            if (newHp <= 0f)
            {
                state.MarkDestroyed(index);
                outcomes.Add(new DamageOutcome(OutcomeKind.PartDestroyed, partId));
                RunDestroyedEffects(spec, state, part, -newHp, type, outcomes);
            }
        }

        // Transferred damage is re-typed Direct: the explosion already had its chance to gib
        // this part, and letting the type ride along would gib every part up the chain.
        if (!state.IsDead && part.Parent is { } parent && part.TransferFraction > 0f)
            ApplyToPart(spec, state, parent, amount * part.TransferFraction, DamageType.Direct, outcomes);
    }

    private static void RunDestroyedEffects(
        BodySpec spec, BodyState state, BodyPartSpec part, float overkill, DamageType type,
        List<DamageOutcome> outcomes)
    {
        foreach (var effect in part.OnDestroyed)
        {
            switch (effect.Kind)
            {
                case PartEffectKind.Kill:
                    var manner =
                        type == DamageType.Explosive ||
                        overkill >= spec.FullGibOverkillFraction * part.MaxHp ? DeathManner.FullGib
                        : overkill >= spec.PartGibOverkillFraction * part.MaxHp ? DeathManner.PartGib
                        : DeathManner.CleanRagdoll;
                    state.MarkDead(manner);
                    outcomes.Add(new DamageOutcome(OutcomeKind.Died, part.Id, overkill, manner));
                    break;

                case PartEffectKind.Sever when part.Severable:
                    state.MarkSevered(spec.IndexOf(part.Id));
                    var gibbed = type == DamageType.Explosive ||
                                 overkill >= spec.PartGibOverkillFraction * part.MaxHp;
                    outcomes.Add(new DamageOutcome(
                        gibbed ? OutcomeKind.PartGibbed : OutcomeKind.PartSevered, part.Id));
                    break;

                case PartEffectKind.Bleedout:
                    outcomes.Add(new DamageOutcome(OutcomeKind.BleedoutStarted, part.Id, effect.Value));
                    break;

                case PartEffectKind.SlowMovement:
                    outcomes.Add(new DamageOutcome(OutcomeKind.MovementSlowed, part.Id, effect.Value));
                    break;

                case PartEffectKind.DisableAttack:
                    outcomes.Add(new DamageOutcome(OutcomeKind.AttackDisabled, part.Id, effect.Value));
                    break;

                case PartEffectKind.Stagger:
                    outcomes.Add(new DamageOutcome(OutcomeKind.Staggered, part.Id));
                    break;
            }

            // Effects after a Kill would report on a body that is already dead.
            if (state.IsDead && effect.Kind == PartEffectKind.Kill) break;
        }
    }
}
