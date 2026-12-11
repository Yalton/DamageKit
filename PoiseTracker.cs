using System;
using System.Collections.Generic;

namespace DamageKit;

/// <summary>
/// Sliding-window impulse accumulator: one big hit, or several quick ones, knocks a body
/// down when the windowed sum reaches its poise. Triggering clears the window, so a
/// knockdown costs the attacker the impulse that caused it.
/// </summary>
/// <remarks>
/// Time is injected rather than read from the engine so this is testable off-frame and
/// deterministic in a replay. Pass <c>() =&gt; (long)Time.GetTicksMsec()</c> in a live game.
/// </remarks>
public sealed class PoiseTracker
{
    private readonly float _poise;
    private readonly long _windowMs;
    private readonly Func<long> _nowMs;
    private readonly Queue<(long AtMs, float Magnitude)> _impulses = new();

    public PoiseTracker(float poise, long windowMs, Func<long> nowMs)
    {
        KitLive.Announce();
        _poise = poise;
        _windowMs = windowMs;
        _nowMs = nowMs;
    }

    /// <summary>Records an impulse and returns true if it knocked the body down.</summary>
    public bool AddImpulse(float magnitude)
    {
        var now = _nowMs();
        while (_impulses.Count > 0 && now - _impulses.Peek().AtMs >= _windowMs)
            _impulses.Dequeue();
        _impulses.Enqueue((now, magnitude));

        var sum = 0f;
        foreach (var impulse in _impulses) sum += impulse.Magnitude;
        if (sum < _poise) return false;

        _impulses.Clear();
        return true;
    }

    public void Reset() => _impulses.Clear();
}
