using Godot;

namespace DamageKit;

/// <summary>
/// What <see cref="DamageQueries"/> needs a hit thing to be. Implement it on whatever node
/// owns a body — the module never names your entity type.
/// </summary>
/// <remarks>
/// This interface is the coupling cut that made the module portable. In the source project
/// the spatial queries referenced the game's own <c>NetworkEnemy</c> directly, which is why
/// they could not be lifted out as-is.
/// </remarks>
public interface IDamageTarget
{
    /// <summary>Apply one resolved damage event. Implementations are expected to run
    /// <see cref="DamageResolver.Resolve"/> against their own <see cref="BodyState"/> and
    /// replicate the outcomes; the queries themselves decide nothing.</summary>
    void ApplyDamage(DamageEventData ev);
}

/// <summary>
/// Collision layers and metadata keys <see cref="DamageQueries"/> uses to find hurtboxes.
/// Supplied by the consumer because layer numbering lives in the host's <c>project.godot</c>
/// and this module must not assume it.
/// </summary>
/// <param name="HurtboxMask">Mask of the layer per-part hurtbox <see cref="Area3D"/>s sit on.</param>
/// <param name="WorldMask">Mask of solid geometry that should block a hitscan.</param>
/// <param name="PartMetaKey">Metadata key on each hurtbox area holding its
/// <see cref="PartId"/> as an int. Set it with <c>area.SetMeta(key, (int)partId)</c>.</param>
/// <param name="ImpulsePerDamage">Newton-seconds of radial impulse per point of explosion
/// damage, used to fill <see cref="DamageEventData.Impulse"/>.</param>
/// <remarks>
/// A record class rather than a record struct on purpose: <c>default(T)</c> on a struct would
/// hand <see cref="DamageQueries"/> a null <see cref="PartMetaKey"/> and a zero mask that
/// silently matches nothing.
/// </remarks>
public sealed record DamageQuerySettings(
    uint HurtboxMask = 1u << 4,
    uint WorldMask = 1u,
    string PartMetaKey = "damage_part",
    float ImpulsePerDamage = 4f);
