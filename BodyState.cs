using System;

namespace DamageKit;

/// <summary>
/// Mutable runtime damage state for one body. The server mutates it through
/// <see cref="DamageResolver"/>; clients rebuild it from <see cref="Serialize"/> snapshots.
/// A six-part humanoid costs 11 bytes on the wire.
/// </summary>
public sealed class BodyState
{
    private readonly float[] _hp;
    private ushort _destroyedMask;
    private ushort _severedMask;

    public bool IsDead { get; private set; }
    public DeathManner Manner { get; private set; }

    public BodyState(BodySpec spec)
    {
        KitLive.Announce();
        _hp = new float[spec.Parts.Count];
        for (var i = 0; i < _hp.Length; i++) _hp[i] = spec.Parts[i].MaxHp;
    }

    public float Hp(int partIndex) => _hp[partIndex];
    public bool IsDestroyed(int partIndex) => (_destroyedMask & (1 << partIndex)) != 0;
    public bool IsSevered(int partIndex) => (_severedMask & (1 << partIndex)) != 0;

    public void SetHp(int partIndex, float value) => _hp[partIndex] = value;
    public void MarkDestroyed(int partIndex) => _destroyedMask |= (ushort)(1 << partIndex);
    public void MarkSevered(int partIndex) => _severedMask |= (ushort)(1 << partIndex);

    public void MarkDead(DeathManner manner)
    {
        IsDead = true;
        Manner = manner;
    }

    /// <summary>
    /// Pack to bytes: two 16-bit flag masks, one status byte, then one byte per part holding
    /// HP quantized to 1/255th of that part's maximum. Quantization is lossy by design — the
    /// exact value only has to be right on the server, and a client needs it for presentation.
    /// </summary>
    public byte[] Serialize(BodySpec spec)
    {
        var data = new byte[5 + _hp.Length];
        data[0] = (byte)_destroyedMask;
        data[1] = (byte)(_destroyedMask >> 8);
        data[2] = (byte)_severedMask;
        data[3] = (byte)(_severedMask >> 8);
        data[4] = (byte)((IsDead ? 0x80 : 0) | (byte)Manner);
        for (var i = 0; i < _hp.Length; i++)
            data[5 + i] = (byte)Math.Round(Math.Clamp(_hp[i] / spec.Parts[i].MaxHp, 0f, 1f) * 255f);
        return data;
    }

    /// <summary>Rebuild from <see cref="Serialize"/>. Throws on a length mismatch rather than
    /// reading garbage, since a wrong length means the peers disagree about the spec.</summary>
    public static BodyState Deserialize(BodySpec spec, byte[] data)
    {
        if (data.Length != 5 + spec.Parts.Count)
            throw new ArgumentException($"expected {5 + spec.Parts.Count} bytes, got {data.Length}");

        var state = new BodyState(spec)
        {
            _destroyedMask = (ushort)(data[0] | data[1] << 8),
            _severedMask = (ushort)(data[2] | data[3] << 8),
        };
        if ((data[4] & 0x80) != 0) state.MarkDead((DeathManner)(data[4] & 0x7F));
        for (var i = 0; i < spec.Parts.Count; i++)
            state._hp[i] = data[5 + i] / 255f * spec.Parts[i].MaxHp;
        return state;
    }
}
