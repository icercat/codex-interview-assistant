using InterviewAssistant.Desktop.Benchmark;
using InterviewAssistant.Core;
using Xunit;
namespace InterviewAssistant.Tests;
public class BenchmarkModelTests
{
    [Fact] public void ModelFamilyAndPrecisionComeFromVerifiedContent()
    {
        var tiny = WhisperArtifacts.All.Single(a => a.ModelId == "tiny" && a.Precision == "f16");
        Assert.Null(WhisperArtifacts.Match(tiny.Bytes, tiny.Sha256, "large-v3"));
        var quantized = WhisperArtifacts.All.Single(a => a.ModelId == "tiny" && a.Precision == "q5_1");
        Assert.Equal("q5_1", WhisperArtifacts.Match(quantized.Bytes, quantized.Sha256, "tiny")!.Precision);
        Assert.Null(WhisperArtifacts.Match(tiny.Bytes - 1, tiny.Sha256)); Assert.Null(WhisperArtifacts.Match(tiny.Bytes, new string('0', 64)));
    }
    [Fact] public async Task UnavailableBenchmarkFolderDoesNotPreventCoreStartup()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()); Directory.CreateDirectory(root); File.WriteAllText(Path.Combine(root, "benchmark"), "blocking file");
        try { using var controller = new InterviewAssistant.Desktop.Controller(root); await controller.InitializeAsync(); Assert.Contains("無法", controller.Benchmarks.Status); }
        finally { Directory.Delete(root, true); }
    }
    [Fact] public void TruncatedGgmlWithRealHeaderIsNotReady()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".bin");
        try { using (var stream = File.Create(path)) { stream.SetLength(2_000_000); using var writer = new BinaryWriter(stream); foreach (var v in new[] { 0x67676d6c, 51865, 1500, 384, 6, 4, 448, 384, 6, 4, 80, 1 }) writer.Write(v); } Assert.False(WhisperModels.IsValid(path)); }
        finally { File.Delete(path); }
    }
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
