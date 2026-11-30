namespace InterviewAssistant.Core;

/// <summary>Consumes 16 kHz mono samples. Fixed frames make results independent of capture packet size.</summary>
public sealed class AudioSegmenter
{
    private const int FrameSize = 320;
    private readonly int maxSamples;
    private readonly List<float> current = [];
    private readonly Queue<float[]> preRoll = new();
    private readonly float[] frame = new float[FrameSize];
    private int frameCount, silentFrames, voicedFrames;
    private bool active;
    public AudioSegmenter(int maxSeconds = 8) => maxSamples = Math.Clamp(maxSeconds, 2, 20) * 16000;
    public List<float[]> Push(float[] samples)
    {
        var result = new List<float[]>();
        foreach (var sample in samples)
        {
            frame[frameCount++] = float.IsFinite(sample) ? Math.Clamp(sample, -1, 1) : 0;
            if (frameCount < FrameSize) continue;
            frameCount = 0;
            var voiced = frame.Sum(x => (double)x * x) / FrameSize > 0.000064;
            if (!active)
            {
                if (!voiced) { preRoll.Enqueue((float[])frame.Clone()); if (preRoll.Count > 10) preRoll.Dequeue(); continue; }
                active = true;
                while (preRoll.TryDequeue(out var lead)) current.AddRange(lead);
            }
            current.AddRange(frame);
            silentFrames = voiced ? 0 : silentFrames + 1;
            if (voiced) voicedFrames++;
            if (current.Count >= maxSamples || silentFrames >= 35)
            {
                if (voicedFrames >= 8) result.Add(current.ToArray());
                current.Clear(); active = false; silentFrames = voicedFrames = 0;
            }
        }
        return result;
    }
    public float[]? Flush()
    {
        if (active && frameCount > 0) current.AddRange(frame.Take(frameCount));
        var result = voicedFrames >= 8 ? current.ToArray() : null;
        current.Clear(); preRoll.Clear(); frameCount = silentFrames = voicedFrames = 0; active = false;
        return result;
    }
}

