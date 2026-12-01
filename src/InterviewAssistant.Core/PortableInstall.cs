using System.IO.Compression;

namespace InterviewAssistant.Core;

public static class PortableInstall
{
    public const string ExecutableName = "CodexInterviewAssistant.exe";
    private const string StagePrefix = ".cia-update-";
    private const string CompleteMarker = "installed.ok";

    public static string? FindRoot(string appDirectory)
    {
        var app = new DirectoryInfo(Path.GetFullPath(appDirectory));
        var root = app.Parent?.FullName;
        return root != null && app.Name.Equals("app", StringComparison.OrdinalIgnoreCase) &&
            File.Exists(Path.Combine(root, ExecutableName)) && File.Exists(Path.Combine(app.FullName, ExecutableName))
            ? root : null;
    }

    public static string CreateStage(string root) =>
        Directory.CreateDirectory(Path.Combine(Path.GetFullPath(root), StagePrefix + Guid.NewGuid().ToString("N"))).FullName;

    public static void Extract(string stage, string archive)
    {
        stage = ValidateStage(stage);
        var payload = Path.Combine(stage, "payload");
        using var zip = ZipFile.OpenRead(archive);
        if (zip.Entries.Count > 10000 || zip.Entries.Sum(entry => entry.Length) > 1024L * 1024 * 1024)
            throw new InvalidDataException("更新包超過大小限制。");
        foreach (var entry in zip.Entries)
        {
            if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000 ||
                (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("更新包包含連結。");
        }
        zip.ExtractToDirectory(payload);
        RequirePayload(payload);
    }

    public static void Apply(string stage, Action restart)
    {
        stage = ValidateStage(stage);
        var root = Path.GetDirectoryName(stage)!;
        var payload = Path.Combine(stage, "payload");
        var app = Path.Combine(root, "app");
        var launcher = Path.Combine(root, ExecutableName);
        var installedMarker = Path.Combine(stage, CompleteMarker);
        RequirePayload(payload);
        RequireOrdinary(app);
        RequireOrdinary(launcher);
        using var installLock = new FileStream(Path.Combine(root, ".cia-update.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        var backup = Directory.CreateDirectory(Path.Combine(stage, "backup")).FullName;
        var moves = new List<(string Source, string Destination, bool Directory)>();
        void Move(string source, string destination, bool directory)
        {
            if (directory) Directory.Move(source, destination); else File.Move(source, destination);
            moves.Add((source, destination, directory));
        }

        try
        {
            Move(app, Path.Combine(backup, "app"), directory: true);
            Move(launcher, Path.Combine(backup, ExecutableName), directory: false);
            Move(Path.Combine(payload, "app"), app, directory: true);
            Move(Path.Combine(payload, ExecutableName), launcher, directory: false);
            restart();
        }
        catch
        {
            for (var i = moves.Count - 1; i >= 0; i--)
            {
                var move = moves[i];
                if (move.Directory) Directory.Move(move.Destination, move.Source);
                else File.Move(move.Destination, move.Source);
            }
            throw;
        }
        try { File.WriteAllText(installedMarker, "ok"); }
        catch (IOException) { /* Keep the backup if the cleanup marker cannot be written. */ }
        catch (UnauthorizedAccessException) { }
    }

    public static void DiscardUnusedStage(string stage)
    {
        if (!Directory.Exists(stage)) return;
        stage = ValidateStage(stage);
        if (!Directory.Exists(Path.Combine(stage, "backup"))) Directory.Delete(stage, recursive: true);
    }

    public static void CleanupCompletedStages(string root)
    {
        foreach (var folder in Directory.EnumerateDirectories(root, StagePrefix + "*"))
        {
            try
            {
                var stage = ValidateStage(folder);
                if (File.Exists(Path.Combine(stage, CompleteMarker))) Directory.Delete(stage, recursive: true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void RequirePayload(string path)
    {
        if (!File.Exists(Path.Combine(path, ExecutableName)) ||
            !File.Exists(Path.Combine(path, "app", ExecutableName)) ||
            !File.Exists(Path.Combine(path, "app", "CodexInterviewAssistant.dll")))
            throw new InvalidDataException("更新包缺少可攜版執行檔。");
    }

    private static string ValidateStage(string stage)
    {
        stage = Path.TrimEndingDirectorySeparator(Path.GetFullPath(stage));
        var name = Path.GetFileName(stage);
        if (!name.StartsWith(StagePrefix, StringComparison.Ordinal) ||
            !Guid.TryParseExact(name[StagePrefix.Length..], "N", out _))
            throw new IOException("更新暫存位置不正確。");
        RequireOrdinary(stage);
        return stage;
    }

    private static void RequireOrdinary(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("更新位置不能是檔案系統連結。");
    }
}
