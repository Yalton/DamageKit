using System;
using System.Collections.Generic;
using System.Linq;

namespace DamageKit;

/// <summary>
/// Static description of a body: the part graph plus whole-body combat stats. Pure data —
/// validate once at authoring or spawn time, then treat as immutable and share one instance
/// across every body of that kind.
/// </summary>
public sealed record BodySpec
{
    public required IReadOnlyList<BodyPartSpec> Parts { get; init; }

    /// <summary>Windowed impulse required to knock this body down. See <see cref="PoiseTracker"/>.</summary>
    public required float Poise { get; init; }

    public required float MassKg { get; init; }

    /// <summary>Overkill ≥ this fraction of the killing part's MaxHp gibs that part on death.</summary>
    public float PartGibOverkillFraction { get; init; } = 1f;

    /// <summary>Overkill ≥ this fraction of the killing part's MaxHp gibs the whole body.</summary>
    public float FullGibOverkillFraction { get; init; } = 3f;

    /// <summary>Index of a part in <see cref="Parts"/>, or -1 if this body has no such part.</summary>
    public int IndexOf(PartId id)
    {
        for (var i = 0; i < Parts.Count; i++)
            if (Parts[i].Id == id) return i;
        return -1;
    }

    /// <summary>
    /// Throws <see cref="ArgumentException"/> on any spec that would misbehave at runtime.
    /// Call once when the spec is built. The 16-part ceiling is a serialization limit:
    /// <see cref="BodyState"/> packs destroyed/severed flags into two 16-bit masks.
    /// </summary>
    public void Validate()
    {
        if (Parts.Count is < 1 or > 16)
            throw new ArgumentException($"part count {Parts.Count} outside 1..16");
        if (Poise <= 0 || MassKg <= 0)
            throw new ArgumentException("poise and mass must be positive");

        var seen = new HashSet<PartId>();
        var killable = false;
        foreach (var part in Parts)
        {
            if (!seen.Add(part.Id)) throw new ArgumentException($"duplicate part {part.Id}");
            if (part.MaxHp <= 0) throw new ArgumentException($"{part.Id} MaxHp must be positive");
            if (part.DamageMultiplier <= 0) throw new ArgumentException($"{part.Id} multiplier must be positive");
            if (part.TransferFraction is < 0f or > 1f)
                throw new ArgumentException($"{part.Id} transfer fraction outside 0..1");
            killable |= part.OnDestroyed.Any(effect => effect.Kind == PartEffectKind.Kill);
        }

        foreach (var part in Parts)
        {
            if (part.Parent is not { } parent) continue;
            if (parent == part.Id) throw new ArgumentException($"{part.Id} is its own parent");
            if (IndexOf(parent) < 0) throw new ArgumentException($"{part.Id} parent {parent} missing");
        }

        // A cycle in the parent chain would make damage transfer recurse forever.
        foreach (var part in Parts)
        {
            var current = part.Parent;
            var steps = 0;
            while (current is { } parentId)
            {
                if (++steps > Parts.Count)
                    throw new ArgumentException($"{part.Id} part parent chain contains a cycle");
                var parentIndex = IndexOf(parentId);
                if (parentIndex < 0) break;
                current = Parts[parentIndex].Parent;
            }
        }

        if (!killable)
            throw new ArgumentException("no part carries a Kill effect; body would be immortal");
    }
}
