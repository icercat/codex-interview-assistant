using System.Security.Cryptography;
using InterviewAssistant.Core.Benchmark;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
namespace InterviewAssistant.Desktop.Benchmark;
public static class BenchmarkAudioPreparation
{
    public static BenchmarkAudio FromWave(string path, string name, string language)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length < 46 || bytes.Length > 9_600_044 || (bytes.Length - 44) % 2 != 0 || System.Text.Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF" || System.Text.Encoding.ASCII.GetString(bytes, 8, 8) != "WAVEfmt " || System.Text.Encoding.ASCII.GetString(bytes, 36, 4) != "data" || BitConverter.ToInt32(bytes, 16) != 16 || BitConverter.ToInt16(bytes, 20) != 1 || BitConverter.ToInt32(bytes, 24) != 16000 || BitConverter.ToInt16(bytes, 22) != 1 || BitConverter.ToInt16(bytes, 34) != 16 || BitConverter.ToInt32(bytes, 40) != bytes.Length - 44) throw new ArgumentException("音訊必須為有效的 16 kHz 單聲道 PCM WAV，長度介於零至五分鐘之間。");
        return new(Path.GetFileName(name), Convert.ToHexString(SHA256.HashData(bytes)), (bytes.Length - 44) / 32000d, path, language);
    }
    public static async Task<BenchmarkAudio> PrepareAsync(string? source, string folder, string language, CancellationToken token)
    {
        Directory.CreateDirectory(folder); var path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".wav");
        try
        {
            await Task.Run(() =>
            {
                if (source == null) { using var memory = new MemoryStream(Controller.ConnectionSample()); using var wave = new WaveFileReader(memory); WriteNormalized(wave.ToSampleProvider(), wave.TotalTime.TotalSeconds, path, token); }
                else { if (new FileInfo(source).Length > 500_000_000) throw new InvalidDataException("音檔超過 500 MB，請先縮短音訊。"); using var file = new AudioFileReader(source); WriteNormalized(file, file.TotalTime.TotalSeconds, path, token); }
            }, token);
            return FromWave(path, source == null ? "內建英文測試語音.wav" : Path.GetFileName(source), language);
        } catch { if (File.Exists(path)) File.Delete(path); throw; }
    }
    private static void WriteNormalized(ISampleProvider sample, double seconds, string path, CancellationToken token)
    {
                if (seconds > 300 || seconds <= 0) throw new InvalidDataException("請選擇五分鐘內、包含語音的音檔。");
                if (sample.WaveFormat.Channels > 1) sample = new MonoProvider(sample);
                if (sample.WaveFormat.SampleRate != 16000) sample = new WdlResamplingSampleProvider(sample, 16000);
                var all = new List<float>(); var buffer = new float[16000]; int read;
                while ((read = sample.Read(buffer, 0, buffer.Length)) > 0) { token.ThrowIfCancellationRequested(); all.AddRange(buffer.Take(read)); if (all.Count > 4_800_000) throw new InvalidDataException("解碼後音訊超過五分鐘。"); }
                File.WriteAllBytes(path, WavEncoder.Encode(all.ToArray()));
    }
    private sealed class MonoProvider(ISampleProvider source) : ISampleProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 1);
        public int Read(float[] buffer, int offset, int count)
        {
            var channels = source.WaveFormat.Channels; var data = new float[count * channels]; var read = source.Read(data, 0, data.Length); var frames = read / channels;
            for (var frame = 0; frame < frames; frame++) { float sum = 0; for (var c = 0; c < channels; c++) sum += data[frame * channels + c]; buffer[offset + frame] = sum / channels; }
            return frames;
        }
    }
}
