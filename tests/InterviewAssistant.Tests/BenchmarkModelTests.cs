using InterviewAssistant.Desktop.Benchmark;
using InterviewAssistant.Core;
using Xunit;
namespace InterviewAssistant.Tests;
public class BenchmarkModelTests
{
    [Fact] public void InvalidWaveEncodingIsRejectedEvenWithCorrectRateAndSize()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav");
        try { var bytes = InterviewAssistant.Core.WavEncoder.Encode(new float[1600]); bytes[20] = 3; File.WriteAllBytes(path, bytes); Assert.Throws<ArgumentException>(() => BenchmarkAudioPreparation.FromWave(path, "x.wav", "en")); }
        finally { File.Delete(path); }
    }
    [Fact] public void DefaultsReserveGpuAndCpuCapacityForBroadcast()
    {
        var p = new BenchmarkPreferences(); Assert.True(p.Cpu); Assert.False(p.Gpu); Assert.True(p.CloudTurbo); Assert.True(p.CloudLarge); Assert.InRange(p.Threads, 2, 8); Assert.Equal(3, p.Repeats);
    }
    [Fact] public async Task BuiltInSpeechFixtureIsNormalizedBeforeBenchmark()
    {
        var folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        try { var audio = await BenchmarkAudioPreparation.PrepareAsync(null, folder, "en", default); Assert.InRange(audio.Seconds, 1, 10); Assert.Equal(64, audio.Sha256.Length); }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
    [Fact] public void CatalogueRejectsPathTraversal() => Assert.Throws<ArgumentException>(() => WhisperModels.Get("../../settings"));
    [Fact] public void PartialOrHtmlDownloadIsNeverReady()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".bin");
        try { File.WriteAllText(path, "<html>Error</html>"); Assert.False(WhisperModels.IsValid(path)); }
        finally { File.Delete(path); }
    }
    [Fact] public void PreparedAudioUsesIdenticalPcmFormatAndDuration()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav");
        try { File.WriteAllBytes(path, WavEncoder.Encode(new float[32000])); var audio = BenchmarkAudioPreparation.FromWave(path, "sample.wav", "en"); Assert.Equal(2, audio.Seconds); Assert.Equal(64, audio.Sha256.Length); }
        finally { File.Delete(path); }
    }
    [Fact] public void EmptyPreparedWaveIsRejected()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav");
        try { File.WriteAllBytes(path, WavEncoder.Encode([])); Assert.Throws<ArgumentException>(() => BenchmarkAudioPreparation.FromWave(path, "sample.wav", "")); }
        finally { File.Delete(path); }
    }
}
