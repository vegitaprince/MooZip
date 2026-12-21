using System.Diagnostics;
using System.IO;

namespace MooZip;

internal sealed class TemporaryOpen(string root, Action<ProcessStartInfo> launch)
{
    const string Marker = ".moozip-open";
    static readonly HashSet<string> Formats = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".log", ".md", ".csv", ".tsv", ".json", ".pdf", ".rtf",
        ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".hwp", ".hwpx", ".odt", ".ods", ".odp",
        ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".tif", ".tiff", ".avif", ".heic", ".heif",
        ".mp4", ".mkv", ".mov", ".avi", ".webm", ".wmv", ".m4v", ".mpg", ".mpeg",
        ".mp3", ".wav", ".flac", ".aac", ".m4a", ".ogg", ".opus", ".wma"
    };

    internal static TemporaryOpen Default() => new(Path.Combine(Path.GetTempPath(), "MooZip-Open"),
        start => Process.Start(start)?.Dispose());

    static bool Allowed(string name) =>
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
        !name.Any(c => c is >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069') &&
        Formats.Contains(Path.GetExtension(name));

    internal static bool Supports(Member member) => !member.Folder && Allowed(member.Name);

    internal void Open(Catalog catalog, Member member, string? password, IProgress<JobInfo>? progress, CancellationToken token)
    {
        if (!Supports(member)) throw new InvalidDataException("임시 열기를 지원하지 않는 형식입니다.");
        token.ThrowIfCancellationRequested();
        Directory.CreateDirectory(root);
        PortablePackage.RejectLinks(root);
        string folder = Path.Combine(root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        PortablePackage.RejectLinks(folder);
        string file = Path.Combine(folder, member.Name);
        try
        {
            File.WriteAllText(Path.Combine(folder, Marker), member.Name);
            ArchiveService.ExtractMember(catalog, member, file, password, progress, token);
            CopyZone(catalog.FileName, file);
            File.SetAttributes(file, File.GetAttributes(file) | FileAttributes.ReadOnly);
            token.ThrowIfCancellationRequested();
            launch(new ProcessStartInfo(file) { UseShellExecute = true, Verb = "open", WorkingDirectory = folder });
        }
        catch
        {
            TryRemove(folder, member.Name);
            throw;
        }
    }

    // Carry the archive's Windows download marker over to the copy before handing it to another app.
    static void CopyZone(string archive, string file)
    {
        const string stream = ":Zone.Identifier";
        FileStream zone;
        try { zone = File.OpenRead(archive + stream); }
        catch (FileNotFoundException) { return; }
        using (zone)
        {
            if (zone.Length > 65536) throw new InvalidDataException("압축 파일의 다운로드 출처 정보가 너무 큽니다.");
            using var copy = File.Create(file + stream);
            zone.CopyTo(copy);
        }
    }

    // Shell activation can reuse a running viewer. Its process handle is not a reliable lifetime.
    internal void Cleanup()
    {
        try
        {
            if (!Directory.Exists(root)) return;
            PortablePackage.RejectLinks(root);
            var cutoff = DateTime.UtcNow.AddDays(-1);
            foreach (string folder in Directory.EnumerateDirectories(root))
            {
                if (!Guid.TryParseExact(Path.GetFileName(folder), "N", out _)) continue;
                try
                {
                    var marker = new FileInfo(Path.Combine(folder, Marker));
                    PortablePackage.RejectLinks(marker.FullName);
                    if (!marker.Exists || marker.Length > 1024 || marker.LastWriteTimeUtc > cutoff) continue;
                    string name = File.ReadAllText(marker.FullName);
                    if (Allowed(name)) TryRemove(folder, name);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // Never recursively remove the folder. A viewer may have saved another document next to the copy.
    static void TryRemove(string folder, string name)
    {
        try
        {
            string file = Path.Combine(folder, name);
            PortablePackage.RejectLinks(file);
            if (File.Exists(file))
            {
                using var lease = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Delete);
                File.SetAttributes(file, File.GetAttributes(file) & ~FileAttributes.ReadOnly);
                File.Delete(file);
            }
            File.Delete(Path.Combine(folder, Marker));
            Directory.Delete(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
