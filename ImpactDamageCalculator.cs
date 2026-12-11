using System;
using System.Collections.Generic;
using System.Linq;

namespace DamageKit;

/// <summary>
/// Converts rigid-body impacts into damage: kinetic-energy scaling with a harmless-contact
/// speed floor, a per-hit cap, and a per (object, target) cooldown so a body rolling along a
/// victim cannot machine-gun damage ticks.
/// </summary>
/// <remarks>
/// Time is injected for testability. The cooldown table grows one entry per distinct
/// (object, target) pair — call <see cref="Forget"/> when either side despawns. The library
/// has shipped this leak before by dropping the eviction method during extraction, so it is
/// part of the API here rather than an afterthought.
/// </remarks>
public sealed class ImpactDamageCalculator
{
    private readonly Func<long> _nowMs;
    private readonly float _k;
    private readonly float _minSpeed;
    private readonly float _maxDamage;
    private readonly long _cooldownMs;
    private readonly Dictionary<(long ObjectId, long TargetId), long> _nextAllowed = new();

    public ImpactDamageCalculator(
        Func<long> nowMs, float k = 0.04f, float minSpeed = 3f, float maxDamage = 80f,
        long cooldownMs = 500)
    {
        KitLive.Announce();
        _nowMs = nowMs;
        _k = k;
        _minSpeed = minSpeed;
        _maxDamage = maxDamage;
        _cooldownMs = cooldownMs;
    }

    /// <summary>
    /// Damage for one contact, or 0 if it was too slow, massless, or still on cooldown.
    /// A sub-threshold contact deliberately does NOT start the cooldown — otherwise a body
    /// resting against a victim would suppress the real hit that follows.
    /// </summary>
    public float Compute(long objectId, long targetId, float mass, float relativeSpeed)
    {
        if (relativeSpeed < _minSpeed || mass <= 0f) return 0f;

        var now = _nowMs();
        var key = (objectId, targetId);
        if (_nextAllowed.GetValueOrDefault(key) > now) return 0f;

        _nextAllowed[key] = now + _cooldownMs;
        return Math.Min(_k * mass * relativeSpeed * relativeSpeed, _maxDamage);
    }

    /// <summary>Drops every cooldown entry naming <paramref name="id"/> on either side.
    /// Call when an object or a target despawns.</summary>
    public void Forget(long id)
    {
        var stale = _nextAllowed.Keys
            .Where(key => key.ObjectId == id || key.TargetId == id)
            .ToList();
        foreach (var key in stale) _nextAllowed.Remove(key);
    }

    /// <summary>Number of live cooldown entries. Exposed so a consumer can assert the table
    /// is not growing without bound.</summary>
    public int TrackedPairs => _nextAllowed.Count;

    public void Reset() => _nextAllowed.Clear();
}
