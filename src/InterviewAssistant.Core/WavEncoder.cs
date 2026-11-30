using System.Text;
namespace InterviewAssistant.Core;
public static class WavEncoder
{
    public static byte[] Encode(float[] samples)
    {
        using var stream = new MemoryStream(44 + samples.Length * 2);
        using var writer = new BinaryWriter(stream, Encoding.ASCII, true);
        writer.Write("RIFF"u8); writer.Write(36 + samples.Length * 2); writer.Write("WAVEfmt "u8);
        writer.Write(16); writer.Write((short)1); writer.Write((short)1); writer.Write(16000);
        writer.Write(32000); writer.Write((short)2); writer.Write((short)16);
        writer.Write("data"u8); writer.Write(samples.Length * 2);
        foreach (var s in samples) writer.Write((short)Math.Round(Math.Clamp(float.IsFinite(s) ? s : 0, -1f, 1f) * short.MaxValue));
        return stream.ToArray();
    }
}

