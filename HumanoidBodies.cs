using System.Collections.Generic;

namespace DamageKit;

/// <summary>
/// One worked example of a <see cref="BodySpec"/>, kept in code so it is unit-testable and
/// so the demo has something to shoot at. Real projects will want their specs as `.tres`
/// resources or generated from data — this is a starting point, not a library of bodies.
/// </summary>
public static class HumanoidBodies
{
    // The first use of any kit type prints the liveness marker.
    static HumanoidBodies() => KitLive.Announce();

    /// <summary>
    /// A six-part humanoid. The torso is the HP pool and the only unconditionally lethal
    /// part; the head is lethal too but takes double damage and has less HP. Limbs sever,
    /// stagger, and conduct 35% of what they take into the torso, so sustained limb fire
    /// eventually kills.
    /// </summary>
    public static BodySpec Grunt() => new()
    {
        Poise = 120f,
        MassKg = 80f,
        Parts = new List<BodyPartSpec>
        {
            new(PartId.Torso, null, 100f, 1f, 0f, false,
                new[] { PartEffect.Kill() }),
            new(PartId.Head, PartId.Torso, 40f, 2f, 0.25f, true,
                new[] { PartEffect.Sever(), PartEffect.Kill() }),
            new(PartId.ArmL, PartId.Torso, 50f, 1f, 0.35f, true,
                new[] { PartEffect.Sever(), PartEffect.DisableAttack(0), PartEffect.Stagger() }),
            new(PartId.ArmR, PartId.Torso, 50f, 1f, 0.35f, true,
                new[] { PartEffect.Sever(), PartEffect.DisableAttack(1), PartEffect.Stagger() }),
            new(PartId.LegL, PartId.Torso, 60f, 1f, 0.35f, true,
                new[] { PartEffect.Sever(), PartEffect.SlowMovement(0.5f), PartEffect.Stagger() }),
            new(PartId.LegR, PartId.Torso, 60f, 1f, 0.35f, true,
                new[] { PartEffect.Sever(), PartEffect.SlowMovement(0.5f), PartEffect.Stagger() }),
        },
    };
}
