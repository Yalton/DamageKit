#nullable enable
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace DamageKit;

/// <summary>
/// Spatial damage queries against a per-part hurtbox layer: explosions, hitscan and melee
/// sweeps. These find <see cref="IDamageTarget"/>s and hand them events; they never resolve
/// damage themselves.
/// </summary>
/// <remarks>
/// <see cref="Explode"/> and <see cref="MeleeSweep"/> are server-authoritative by convention —
/// they read world state to decide who was hit. <see cref="Hitscan"/> is safe to run anywhere
/// (an aim preview wants it on the client) but applying damage from its result is not.
/// This module deliberately does not enforce that: it has no opinion about your authority
/// model and would have to reach for a multiplayer singleton to check.
/// </remarks>
public static class DamageQueries
{
    // The first use of any kit type prints the liveness marker.
    static DamageQueries() => KitLive.Announce();

    /// <summary>
    /// Explosion: per-part falloff damage plus a radial impulse. One event per (target, part),
    /// so a body with three parts in the blast takes three events.
    /// Returns the number of distinct targets affected.
    /// </summary>
    public static int Explode(
        Node3D context, Vector3 center, float radius, float maxDamage, long sourcePeer,
        DamageQuerySettings settings, int maxResults = 64)
    {
        var query = new PhysicsShapeQueryParameters3D
        {
            Shape = new SphereShape3D { Radius = radius },
            Transform = new Transform3D(Basis.Identity, center),
            CollisionMask = settings.HurtboxMask,
            CollideWithAreas = true,
            CollideWithBodies = false,
        };
        var hits = context.GetWorld3D().DirectSpaceState.IntersectShape(query, maxResults);

        // Collect first, then apply. Applying mid-iteration could despawn a target whose
        // other parts are still in the hit list, invalidating them.
        var perTarget = new Dictionary<IDamageTarget, List<(PartId Part, Vector3 At)>>();
        foreach (var hit in hits)
        {
            if (!TryReadHurtbox(hit["collider"], settings, out var target, out var part, out var area))
                continue;
            if (!perTarget.TryGetValue(target!, out var parts))
                perTarget[target!] = parts = new List<(PartId, Vector3)>();
            if (!parts.Any(entry => entry.Part == part))
                parts.Add((part, area!.GlobalPosition));
        }

        foreach (var (target, parts) in perTarget)
            foreach (var (part, at) in parts)
            {
                var distance = center.DistanceTo(at);
                var falloff = Mathf.Clamp(1f - distance / radius, 0f, 1f);
                if (falloff <= 0f) continue;

                var direction = (at - center).Normalized();
                if (direction == Vector3.Zero) direction = Vector3.Up;

                target.ApplyDamage(new DamageEventData(
                    sourcePeer, DamageType.Explosive, maxDamage * falloff, part, at,
                    direction * maxDamage * settings.ImpulsePerDamage * falloff));
            }

        return perTarget.Count;
    }

    /// <summary>
    /// Ray against world geometry and hurtboxes together, so cover blocks shots. Returns false
    /// if the ray hit nothing, or hit geometry before any hurtbox.
    /// </summary>
    public static bool Hitscan(
        Node3D context, Vector3 from, Vector3 direction, float range,
        Godot.Collections.Array<Rid> exclude, DamageQuerySettings settings,
        out IDamageTarget? target, out PartId part, out Vector3 point)
    {
        target = null;
        part = PartId.Torso;
        point = Vector3.Zero;

        var query = PhysicsRayQueryParameters3D.Create(from, from + direction.Normalized() * range);
        query.CollisionMask = settings.WorldMask | settings.HurtboxMask;
        query.CollideWithAreas = true;
        query.Exclude = exclude;

        var hit = context.GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (!hit.TryGetValue("collider", out var collider)) return false;
        if (!TryReadHurtbox(collider, settings, out target, out part, out _)) return false;

        point = hit["position"].AsVector3();
        return true;
    }

    /// <summary>
    /// Melee arc approximated as a sphere overlap ahead of the attacker; the nearest part
    /// wins. Cheaper and more forgiving than a real cone, which is what melee wants.
    /// </summary>
    public static bool MeleeSweep(
        Node3D context, Vector3 from, Vector3 direction, float range, float radius,
        DamageQuerySettings settings, out IDamageTarget? target, out PartId part, out Vector3 point,
        int maxResults = 16)
    {
        target = null;
        part = PartId.Torso;
        point = Vector3.Zero;

        var center = from + direction.Normalized() * (range * 0.5f);
        var query = new PhysicsShapeQueryParameters3D
        {
            Shape = new SphereShape3D { Radius = radius + range * 0.5f },
            Transform = new Transform3D(Basis.Identity, center),
            CollisionMask = settings.HurtboxMask,
            CollideWithAreas = true,
            CollideWithBodies = false,
        };
        var hits = context.GetWorld3D().DirectSpaceState.IntersectShape(query, maxResults);

        var bestDistance = float.MaxValue;
        foreach (var hit in hits)
        {
            if (!TryReadHurtbox(hit["collider"], settings, out var candidate, out var candidatePart, out var area))
                continue;
            var distance = from.DistanceSquaredTo(area!.GlobalPosition);
            if (distance >= bestDistance) continue;

            bestDistance = distance;
            target = candidate;
            part = candidatePart;
            point = area.GlobalPosition;
        }

        return target != null;
    }

    /// <summary>
    /// A hurtbox is an <see cref="Area3D"/> carrying the part-id metadata whose parent
    /// implements <see cref="IDamageTarget"/>. Anything else on the mask is ignored.
    /// </summary>
    private static bool TryReadHurtbox(
        Variant collider, DamageQuerySettings settings,
        out IDamageTarget? target, out PartId part, out Area3D? area)
    {
        target = null;
        part = PartId.Torso;
        area = null;

        if (collider.AsGodotObject() is not Area3D hurtbox ||
            !hurtbox.HasMeta(settings.PartMetaKey) ||
            hurtbox.GetParent() is not IDamageTarget owner) return false;

        area = hurtbox;
        target = owner;
        part = (PartId)(int)hurtbox.GetMeta(settings.PartMetaKey);
        return true;
    }
}
