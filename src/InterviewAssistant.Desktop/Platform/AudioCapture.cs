using NAudio.CoreAudioApi;
using NAudio.Wave;
namespace InterviewAssistant.Desktop.Platform;
public sealed record AudioDevice(string Id, string Name) { public override string ToString() => Name; }
internal interface IAudioCapture
{
    void Start(bool microphone, string deviceId, Action<float[]> samples, Action<string> stopped);
    void Stop();
}

public sealed class AudioCapture : IDisposable, IAudioCapture
{
    private WasapiCapture? capture;
    private MMDevice? device;
    private long sourceFrames, nextOutputNumerator;
    public static List<AudioDevice> Devices(bool microphone)
    {
        using var enumerator = new MMDeviceEnumerator();
        return enumerator.EnumerateAudioEndPoints(microphone ? DataFlow.Capture : DataFlow.Render, DeviceState.Active).Select(d => { using (d) return new AudioDevice(d.ID, d.FriendlyName); }).ToList();
    }
    public void Start(bool microphone, string deviceId, Action<float[]> samples, Action<string> stopped)
    {
        Stop(); sourceFrames = nextOutputNumerator = 0;
        using var enumerator = new MMDeviceEnumerator();
        device = string.IsNullOrEmpty(deviceId) ? enumerator.GetDefaultAudioEndpoint(microphone ? DataFlow.Capture : DataFlow.Render, Role.Multimedia) : enumerator.GetDevice(deviceId);
        capture = microphone ? new WasapiCapture(device) : new WasapiLoopbackCapture(device);
        var source = capture;
        capture.DataAvailable += (_, e) =>
        {
            var format = source.WaveFormat;
            var bytesPerSample = format.BitsPerSample / 8; var frameSize = format.BlockAlign;
            var output = new List<float>(e.BytesRecorded / frameSize);
            var isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat || format is WaveFormatExtensible extensible && extensible.SubFormat == new Guid("00000003-0000-0010-8000-00aa00389b71");
            for (var offset = 0; offset + frameSize <= e.BytesRecorded; offset += frameSize, sourceFrames++)
            {
                float mono = 0;
                for (var channel = 0; channel < format.Channels; channel++)
                {
                    var p = offset + channel * bytesPerSample;
                    mono += isFloat ? BitConverter.ToSingle(e.Buffer, p) : format.BitsPerSample switch { 16 => BitConverter.ToInt16(e.Buffer, p) / 32768f, 24 => ((e.Buffer[p] | e.Buffer[p + 1] << 8 | e.Buffer[p + 2] << 16) << 8 >> 8) / 8388608f, 32 => BitConverter.ToInt32(e.Buffer, p) / 2147483648f, _ => 0 };
                }
                mono /= format.Channels;
                while (nextOutputNumerator <= sourceFrames * 16000L) { output.Add(mono); nextOutputNumerator += format.SampleRate; }
            }
            if (output.Count > 0) samples(output.ToArray());
        };
        capture.RecordingStopped += (_, e) => { if (e.Exception != null) stopped("音訊裝置中斷：" + e.Exception.Message); };
        capture.StartRecording();
    }
    public void Stop() { var old = capture; capture = null; if (old != null) { old.StopRecording(); old.Dispose(); } device?.Dispose(); device = null; }
    public void Dispose() => Stop();
}
