using System.Security.Cryptography;

namespace Opdsy.Server.Admin.Voices.Speech;

internal sealed class Xoshiro
{
    private readonly ulong[] _state = new ulong[4];

    public Xoshiro()
    {
        var seed = BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8));
        for (var i = 0; i < _state.Length; i++)
        {
            seed += 0x9E3779B97F4A7C15UL;
            var z = (seed ^ (seed >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            _state[i] = z ^ (z >> 31);
        }
    }

    public double NextDouble() => (Next() >> 11) * (1.0 / 9007199254740992.0);

    private ulong Next()
    {
        var s = _state;
        var result = ulong.RotateLeft(s[1] * 5, 7) * 9;
        var t = s[1] << 17;
        s[2] ^= s[0];
        s[3] ^= s[1];
        s[1] ^= s[2];
        s[0] ^= s[3];
        s[2] ^= t;
        s[3] = ulong.RotateLeft(s[3], 45);
        return result;
    }
}
