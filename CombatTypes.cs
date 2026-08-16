using System.Collections.Generic;

namespace DamageKit;

/// <summary>
/// Which part of a body was hit. Values are explicit because <see cref="BodyState"/>
/// serializes part indices onto the wire — renumbering breaks replication compatibility
/// between an old client and a new server.
/// </summary>
public enum PartId : byte { Torso = 0, Head = 1, ArmL = 2, ArmR = 3, LegL = 4, LegR = 5 }

/// <summary>
/// How the damage arrived. Only <see cref="Explosive"/> and <see cref="Direct"/> carry
/// resolver behaviour: explosive always gibs, and transferred damage is re-typed Direct so
/// a chest explosion does not gib the torso a second time on transfer.
/// </summary>
public enum DamageType : byte { Blunt = 0, Sharp = 1, Ballistic = 2, Explosive = 3, Direct = 4 }

/// <summary>How a body died, so presentation can pick a ragdoll or a gib burst.</summary>
public enum DeathManner : byte { CleanRagdoll = 0, PartGib = 1, FullGib = 2 }

public enum PartEffectKind : byte
{
    Kill = 0, Sever = 1, Bleedout = 2, SlowMovement = 3, DisableAttack = 4, Stagger = 5,
}

/// <summary>
/// One data-driven consequence of a part reaching 0 HP. <see cref="Value"/>'s meaning
/// depends on <see cref="Kind"/>: Bleedout = damage per second, SlowMovement = speed
/// multiplier, DisableAttack = an attack id the consumer defines. Kill, Sever and Stagger
/// ignore it.
/// </summary>
public readonly record struct PartEffect(PartEffectKind Kind, float Value = 0f)
{
    public static PartEffect Kill() => new(PartEffectKind.Kill);
    public static PartEffect Sever() => new(PartEffectKind.Sever);
    public static PartEffect Bleedout(float damagePerSecond) => new(PartEffectKind.Bleedout, damagePerSecond);
    public static PartEffect SlowMovement(float speedMultiplier) => new(PartEffectKind.SlowMovement, speedMultiplier);
    public static PartEffect DisableAttack(int attackId) => new(PartEffectKind.DisableAttack, attackId);
    public static PartEffect Stagger() => new(PartEffectKind.Stagger);
}

/// <summary>
/// Static description of one body part. <see cref="TransferFraction"/> of incoming damage
/// bleeds into <see cref="Parent"/> — the torso acts as the whole-body HP pool, so there is
/// no separate global health value to keep in sync with the parts.
/// </summary>
public sealed record BodyPartSpec(
    PartId Id,
    PartId? Parent,
    float MaxHp,
    float DamageMultiplier,
    float TransferFraction,
    bool Severable,
    IReadOnlyList<PartEffect> OnDestroyed);
