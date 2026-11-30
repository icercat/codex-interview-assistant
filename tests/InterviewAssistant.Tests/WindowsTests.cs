using InterviewAssistant.Core;
using InterviewAssistant.Desktop.Platform;
using Xunit;
namespace InterviewAssistant.Tests;
public class WindowsTests
{
    [Fact] public void EncryptedKeysAreBoundToEndpointAndNotPlaintextOnDisk()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        try
        {
            var store = new SecretStore(root); const string key = "test-only-private-api-key";
            store.Save("https://api.groq.com/openai/v1", key);
            Assert.Equal(key, store.Load("https://API.GROQ.COM/openai/v1/"));
            Assert.Empty(store.Load("https://different.example/v1"));
            Assert.All(Directory.GetFiles(root), file => Assert.DoesNotContain(key, System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(file))));
            store.Remove("https://api.groq.com/openai/v1"); Assert.Empty(store.Load("https://api.groq.com/openai/v1"));
        } finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    [Fact] public async Task ConcurrentSavesRemainValidJson()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        try
        {
            var store = new LocalStore(root);
            await Task.WhenAll(Enumerable.Range(0, 20).Select(i => store.SaveSettingsAsync(new() { Company = "Company " + i })));
            Assert.StartsWith("Company ", (await store.LoadSettingsAsync()).Company);
            Assert.Empty(Directory.GetFiles(root, "*.tmp"));
        } finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    [Fact] public void SessionPathsCannotEscapeDataFolder()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        try { var store = new LocalStore(root); Assert.Throws<ArgumentException>(() => store.DeleteSession("../../settings")); }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    [Fact] public void FileTranscriptionEndpointIsNotAppendedTwice() => Assert.Equal("https://api.groq.com/openai/v1/audio/transcriptions", EndpointPolicy.TranscriptionUrl("https://api.groq.com/openai/v1/audio/transcriptions/"));
}
