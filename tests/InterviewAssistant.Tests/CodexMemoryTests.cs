using InterviewAssistant.Core;
using Xunit;

namespace InterviewAssistant.Tests;

public class CodexMemoryTests
{
    [Theory]
    [InlineData(false, "--disable", "memories.use_memories=false")]
    [InlineData(true, "--enable", "memories.use_memories=true")]
    public void MemorySettingControlsReadingWithoutSavingInterviewToCodexMemory(
        bool enabled, string expectedSwitch, string expectedReadOverride)
    {
        var settings = new AppSettings { UseCodexMemories = enabled };
        var args = CodexService.CreateStartInfo("codex.exe", Path.GetTempPath(), null,
            useMemories: settings.UseCodexMemories).ArgumentList;
        Assert.Contains(args.Zip(args.Skip(1)), pair => pair.First == expectedSwitch && pair.Second == "memories");
        Assert.Contains(expectedReadOverride, args);
        Assert.Contains("memories.generate_memories=false", args);
        Assert.Contains("memories.dedicated_tools=false", args);
        Assert.Contains("--ephemeral", args);
        Assert.Contains("--ignore-user-config", args);
    }

    [Fact]
    public void SettingsWithoutMemoryPreferenceDoNotOptIn()
    {
        var existing = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{}");
        Assert.False(existing!.UseCodexMemories);
    }
}
