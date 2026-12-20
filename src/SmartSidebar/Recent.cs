using System.IO;

namespace SmartSidebar;

/// <summary>Finds the newest finished files in some folders.</summary>
static class Recent
{
    static readonly HashSet<string> Unfinished = new(StringComparer.OrdinalIgnoreCase) { ".crdownload", ".part", ".partial", ".download", ".opdownload", ".tmp" };
    static readonly EnumerationOptions TopLevel = new() { AttributesToSkip = FileAttributes.Hidden | FileAttributes.System, IgnoreInaccessible = true };

    public static List<string> Newest(IEnumerable<string> folders, int count) =>
        [.. folders.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists)
            .SelectMany(In)
            .Where(f => !Unfinished.Contains(f.Extension) && !f.Name.StartsWith("~$") && f.Length > 0)
            .OrderByDescending(Arrived)
            .Where(Finished).Take(count).Select(f => f.FullName)];

    static FileInfo[] In(string folder)
    {
        try { return new DirectoryInfo(folder).GetFiles("*", TopLevel); }
        catch (IOException) { return []; } // a drive that was pulled out just now
    }

    // A file that was moved here keeps its old change date, one that was downloaded slowly its old creation date.
    public static DateTime Arrived(FileInfo f) => f.CreationTimeUtc > f.LastWriteTimeUtc ? f.CreationTimeUtc : f.LastWriteTimeUtc;

    // Whoever is still writing it doesn't let others forbid that.
    static bool Finished(FileInfo f)
    {
        if (DateTime.UtcNow - f.LastWriteTimeUtc > TimeSpan.FromMinutes(10)) return true;
        try { using var _ = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
