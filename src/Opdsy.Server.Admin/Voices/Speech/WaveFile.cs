using System.Buffers.Binary;
using System.Text;

namespace Opdsy.Server.Admin.Voices.Speech;

internal static class WaveFile
{
    private const int LanczosTaps = 16;

    public static float[] ReadMono(byte[] bytes, int targetRate)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length < 12 || Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF" || Encoding.ASCII.GetString(bytes, 8, 4) != "WAVE")
        {
            throw new InvalidDataException("The voice is not a WAV file.");
        }

        int format = 0, channels = 0, rate = 0, bits = 0;
        var position = 12;
        while (position + 8 <= bytes.Length)
        {
            var id = Encoding.ASCII.GetString(bytes, position, 4);
            var size = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(position + 4)), (uint)(bytes.Length - position - 8));
            var body = bytes.AsSpan(position + 8, size);
            if (id == "fmt " && size >= 16)
            {
                format = BinaryPrimitives.ReadUInt16LittleEndian(body);
                channels = BinaryPrimitives.ReadUInt16LittleEndian(body[2..]);
                rate = BinaryPrimitives.ReadInt32LittleEndian(body[4..]);
                bits = BinaryPrimitives.ReadUInt16LittleEndian(body[14..]);
                if (format == 0xFFFE && size >= 26)
                {
                    format = BinaryPrimitives.ReadUInt16LittleEndian(body[24..]);
                }
            }
            else if (id == "data")
            {
                var mono = Decode(body, format, channels, bits);
                return Normalise(Resample(mono, rate, targetRate));
            }

            position += 8 + size + (size & 1);
        }

        throw new InvalidDataException("The voice has no audio data.");
    }

    public static byte[] WritePcm16(ReadOnlySpan<float> samples, int rate)
    {
        var data = samples.Length * 2;
        var bytes = new byte[44 + data];
        var span = bytes.AsSpan();
        Encoding.ASCII.GetBytes("RIFF", span);
        BinaryPrimitives.WriteInt32LittleEndian(span[4..], 36 + data);
        Encoding.ASCII.GetBytes("WAVEfmt ", span[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(span[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(span[20..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(span[22..], 1);
        BinaryPrimitives.WriteInt32LittleEndian(span[24..], rate);
        BinaryPrimitives.WriteInt32LittleEndian(span[28..], rate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(span[32..], 2);
        BinaryPrimitives.WriteInt16LittleEndian(span[34..], 16);
        Encoding.ASCII.GetBytes("data", span[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(span[40..], data);
        for (var i = 0; i < samples.Length; i++)
        {
            var value = (short)Math.Round(Math.Clamp(samples[i], -1f, 1f) * short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(span[(44 + (i * 2))..], value);
        }

        return bytes;
    }

    private static bool IsSupported(int format, int bits) => format switch
    {
        1 => bits is 16 or 24 or 32,
        3 => bits == 32,
        _ => false,
    };

    private static float[] Decode(ReadOnlySpan<byte> body, int format, int channels, int bits)
    {
        if (channels < 1 || !IsSupported(format, bits))
        {
            throw new InvalidDataException("The voice uses an unsupported WAV format.");
        }

        var width = bits / 8;
        var frames = body.Length / (width * channels);
        var mono = new float[frames];
        for (var frame = 0; frame < frames; frame++)
        {
            var sum = 0f;
            for (var channel = 0; channel < channels; channel++)
            {
                sum += Sample(body[(((frame * channels) + channel) * width)..], format, bits);
            }

            mono[frame] = sum / channels;
        }

        return mono;
    }

    private static float Sample(ReadOnlySpan<byte> data, int format, int bits) => (format, bits) switch
    {
        (3, _) => BinaryPrimitives.ReadSingleLittleEndian(data),
        (_, 16) => BinaryPrimitives.ReadInt16LittleEndian(data) / 32768f,
        (_, 24) => ((data[0] << 8) | (data[1] << 16) | (data[2] << 24)) / 2147483648f,
        _ => BinaryPrimitives.ReadInt32LittleEndian(data) / 2147483648f,
    };

    private static float[] Resample(float[] input, int source, int target)
    {
        if (source == target || source <= 0)
        {
            return input;
        }

        var ratio = (double)target / source;
        var output = new float[(int)(input.Length * ratio)];
        for (var i = 0; i < output.Length; i++)
        {
            var position = i / ratio;
            var centre = (long)position;
            var fraction = (float)(position - centre);
            float sample = 0, weights = 0;
            for (var k = -LanczosTaps + 1; k <= LanczosTaps; k++)
            {
                var index = centre + k;
                if (index >= 0 && index < input.Length)
                {
                    var weight = Lanczos(k - fraction);
                    sample += input[index] * weight;
                    weights += weight;
                }
            }

            output[i] = weights > 0 ? sample / weights : 0;
        }

        return output;
    }

    private static float Lanczos(float x) => Math.Abs(x) >= LanczosTaps ? 0f : Sinc(x) * Sinc(x / LanczosTaps);

    private static float Sinc(float x) => Math.Abs(x) < 1e-6f ? 1f : MathF.Sin(MathF.PI * x) / (MathF.PI * x);

    private static float[] Normalise(float[] samples)
    {
        var peak = 0f;
        foreach (var sample in samples)
        {
            peak = Math.Max(peak, Math.Abs(sample));
        }

        if (peak > 1f)
        {
            for (var i = 0; i < samples.Length; i++)
            {
                samples[i] /= peak;
            }
        }

        return samples;
    }
}
