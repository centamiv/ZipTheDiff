using System.IO.Compression;
using System.Text;

namespace ZipTheDiff;

/// <summary>What goes into the zip and its summary file.</summary>
public sealed record DiffPackage(
    Repository Repository,
    RefInfo Head,
    RefInfo Base,
    string MergeBase,
    IReadOnlyList<FileChange> Changes,
    DateTimeOffset Timestamp,
    string ToolVersion)
{
    public IEnumerable<FileChange> Of(ChangeKind kind) => Changes.Where(c => c.Kind == kind && !c.IsSubmodule);
    public IEnumerable<FileChange> Submodules => Changes.Where(c => c.IsSubmodule);

    /// <summary>Files whose content goes into the zip.</summary>
    public IEnumerable<FileChange> Included => Changes.Where(c => c.Kind != ChangeKind.Deleted && !c.IsSubmodule);

    /// <summary>Name of the summary file in the zip root, chosen so it cannot overwrite a file of the repository.</summary>
    public string ManifestName
    {
        get
        {
            var taken = Included.Select(c => c.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var name = "ZipTheDiff.txt";
            for (var n = 2; taken.Contains(name); n++) name = $"ZipTheDiff-{n}.txt";
            return name;
        }
    }

    /// <summary>Writes the zip to <paramref name="zipPath"/>; the file must not exist.</summary>
    public void WriteZip(string zipPath)
    {
        try
        {
            using var file = new FileStream(zipPath, FileMode.CreateNew, FileAccess.Write);
            using var zip = new ZipArchive(file, ZipArchiveMode.Create);
            var included = Included.ToList();
            var reader = new FileReader(Repository.Git);
            var parallelism = Math.Clamp(Environment.ProcessorCount, 2, 16);

            var i = 0;
            foreach (var (path, content) in reader.ReadAll(Head.Sha, included.Select(c => c.Path).ToList(), parallelism))
            {
                var change = included[i++];
                var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
                entry.LastWriteTime = Head.Date;
                // Unix mode in the high 16 bits keeps the executable bit and symlinks (120000).
                // Extractors read it only from zips made on Unix: .NET marks zips made on
                // Windows as FAT, so there the bits would be misread instead.
                if (!OperatingSystem.IsWindows())
                    entry.ExternalAttributes = Convert.ToInt32(change.Mode, 8) << 16;
                using var stream = entry.Open();
                stream.Write(content);
            }

            var manifest = zip.CreateEntry(ManifestName, CompressionLevel.Optimal);
            manifest.LastWriteTime = Timestamp;
            using (var writer = new StreamWriter(manifest.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)))
                writer.Write(BuildManifest());
        }
        catch
        {
            try { File.Delete(zipPath); } catch (IOException) { }
            throw;
        }
    }

    public string BuildManifest()
    {
        var created = Of(ChangeKind.Created).ToList();
        var modified = Of(ChangeKind.Modified).ToList();
        var deleted = Of(ChangeKind.Deleted).ToList();
        var submodules = Submodules.ToList();

        var sb = new StringBuilder();
        void Line(string text = "") => sb.Append(text).Append("\r\n");

        Line($"ZipTheDiff {ToolVersion}");
        Line(new string('=', 11 + ToolVersion.Length));
        Line();
        Line($"Repository        : {Repository.Name}");
        Line($"Current branch    : {Head.Name}");
        Line($"  commit          : {Head.Sha}  ({Head.Date:yyyy-MM-dd HH:mm:ss zzz})");
        Line($"  message         : {Head.Subject}");
        Line($"Base branch       : {Base.Name}");
        Line($"  commit          : {Base.Sha}  ({Base.Date:yyyy-MM-dd HH:mm:ss zzz})");
        Line($"  message         : {Base.Subject}");
        Line($"Compared from     : {MergeBase}  (merge base of the two branches)");
        Line($"Timestamp         : {Timestamp:yyyy-MM-dd HH:mm:ss zzz}");
        Line();
        Line($"Summary: {created.Count} created, {modified.Count} modified, {deleted.Count} deleted");
        Line("The zip contains the created and modified files, as they are in the current branch.");

        void Section(string title, List<FileChange> items)
        {
            Line();
            var heading = $"{title} ({items.Count})";
            Line(heading);
            Line(new string('-', heading.Length));
            if (items.Count == 0) Line("  (none)");
            foreach (var item in items) Line($"  {item.Path}");
        }

        Section("Created files", created);
        Section("Modified files", modified);
        Section("Deleted files", deleted);
        if (submodules.Count > 0)
        {
            Line();
            var heading = $"Changed submodules, not included in the zip ({submodules.Count})";
            Line(heading);
            Line(new string('-', heading.Length));
            foreach (var s in submodules)
                Line(s.Kind == ChangeKind.Deleted ? $"  {s.Path}  (deleted)" : $"  {s.Path}  -> {s.Sha}");
        }
        return sb.ToString();
    }
}
