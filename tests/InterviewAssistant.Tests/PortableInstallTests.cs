using System.IO.Compression;
using InterviewAssistant.Core;
using Xunit;

namespace InterviewAssistant.Tests;

public class PortableInstallTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("cia-install-test-").FullName;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SwapsOnlyProgramFilesAndRollsBackIfRestartFails(bool restartFails)
    {
        var app = Directory.CreateDirectory(Path.Combine(root, "app")).FullName;
        File.WriteAllText(Path.Combine(root, PortableInstall.ExecutableName), "old launcher");
        File.WriteAllText(Path.Combine(app, PortableInstall.ExecutableName), "old app");
        File.WriteAllText(Path.Combine(app, "old.dll"), "");
        File.WriteAllText(Path.Combine(root, "my-notes.txt"), "keep");
        var stage = PortableInstall.CreateStage(root);
        var zipPath = Path.Combine(stage, "download.zip");
        using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            Add(zip, PortableInstall.ExecutableName, "new launcher");
            Add(zip, "app/" + PortableInstall.ExecutableName, "new app");
            Add(zip, "app/CodexInterviewAssistant.dll", "required");
        }
        PortableInstall.Extract(stage, zipPath);
        void Restart()
        {
            Assert.Equal("new app", File.ReadAllText(Path.Combine(app, PortableInstall.ExecutableName)));
            if (restartFails) throw new IOException("Unable to start");
        }
        if (restartFails) Assert.Throws<IOException>(() => PortableInstall.Apply(stage, Restart));
        else PortableInstall.Apply(stage, Restart);
        Assert.Equal(restartFails ? "old launcher" : "new launcher", File.ReadAllText(Path.Combine(root, PortableInstall.ExecutableName)));
        Assert.Equal(restartFails ? "old app" : "new app", File.ReadAllText(Path.Combine(app, PortableInstall.ExecutableName)));
        Assert.Equal(restartFails, File.Exists(Path.Combine(app, "old.dll")));
        Assert.Equal("keep", File.ReadAllText(Path.Combine(root, "my-notes.txt")));
    }

    [Fact]
    public void RejectsZipEntryOutsideStagingDirectory()
    {
        var stage = PortableInstall.CreateStage(root);
        var zipPath = Path.Combine(stage, "download.zip");
        using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create)) Add(zip, "../../escaped.txt", "bad");
        Assert.Throws<IOException>(() => PortableInstall.Extract(stage, zipPath));
        Assert.False(File.Exists(Path.Combine(root, "escaped.txt")));
    }

    private static void Add(ZipArchive zip, string path, string contents)
    {
        using var writer = new StreamWriter(zip.CreateEntry(path).Open());
        writer.Write(contents);
    }

    public void Dispose() => Directory.Delete(root, recursive: true);
}
