namespace ZipTheDiff;

public enum ChangeKind { Created, Modified, Deleted }

/// <summary>A file changed between the base and the head. <see cref="Sha"/> and <see cref="Mode"/> refer to the head side.</summary>
public sealed record FileChange(ChangeKind Kind, string Path, string Sha, string Mode)
{
    public bool IsSubmodule => Mode == "160000";
}

/// <summary>A commit resolved from a branch name.</summary>
public sealed record RefInfo(string Name, string Sha, DateTimeOffset Date, string Subject)
{
    public string ShortSha => Sha[..Math.Min(10, Sha.Length)];
}

/// <summary>The git repository the tool runs in.</summary>
public sealed class Repository
{
    public static readonly string[] DefaultBaseBranches = ["main", "master", "develop"];

    public Git Git { get; }
    public string Root { get; }
    public string Name => System.IO.Path.GetFileName(Root.TrimEnd('/', '\\'));

    private Repository(Git git, string root)
    {
        Git = git;
        Root = root;
    }

    public static Repository Open(string directory)
    {
        if (!Directory.Exists(directory)) throw new ToolException($"The folder {directory} does not exist.");
        var git = new Git(directory);
        var result = git.TryRun("rev-parse", "--show-toplevel");
        if (!result.Success)
            throw new ToolException($"{directory} is not inside a git repository.");
        var root = System.IO.Path.GetFullPath(result.Output.Trim());
        return new Repository(new Git(root), root);
    }

    /// <summary>The checked out branch, or null with a detached HEAD.</summary>
    public string? CurrentBranch()
    {
        var result = Git.TryRun("symbolic-ref", "--quiet", "--short", "HEAD");
        return result.Success ? result.Output.Trim() : null;
    }

    /// <summary>Resolves a branch, tag or commit to its commit, or null if it does not exist.</summary>
    public RefInfo? TryResolve(string name, string? revision = null)
    {
        var result = Git.TryRun("rev-parse", "--verify", "--quiet", "--end-of-options", (revision ?? name) + "^{commit}");
        if (!result.Success) return null;
        var sha = result.Output.Trim();
        var log = Git.Run("log", "-1", "--format=%cI%x00%s", sha).TrimEnd('\n').Split('\0');
        return new RefInfo(name, sha, DateTimeOffset.Parse(log[0], System.Globalization.CultureInfo.InvariantCulture), log.ElementAtOrDefault(1) ?? "");
    }

    public RefInfo Resolve(string name) =>
        TryResolve(name) ?? throw new ToolException($"Branch or commit '{name}' does not exist in this repository.");

    /// <summary>
    /// The default base: main, then master, then develop. A local branch wins over the
    /// remote-tracking branch of origin with the same name.
    /// </summary>
    public RefInfo ResolveDefaultBase()
    {
        foreach (var name in DefaultBaseBranches)
        {
            if (TryResolve(name, $"refs/heads/{name}") is { } local) return local;
            if (TryResolve($"origin/{name}", $"refs/remotes/origin/{name}") is { } remote) return remote;
        }
        throw new ToolException(
            $"No base branch found ({string.Join(", ", DefaultBaseBranches)}): specify one with --base <branch>.");
    }

    public string? MergeBase(string a, string b)
    {
        var result = Git.TryRun("merge-base", a, b);
        return result.Success ? result.Output.Trim() : null;
    }

    /// <summary>
    /// Files changed in <paramref name="head"/> since <paramref name="from"/>. Renames are reported
    /// as a deletion plus a creation; a type change (file ⇄ symlink) as a modification.
    /// </summary>
    public List<FileChange> Diff(string from, string head)
    {
        var raw = Git.Run("diff", "--raw", "-z", "--no-renames", "--no-abbrev", "--no-ext-diff", "--no-textconv",
            from, head, "--");

        // -z format: ":<old mode> <new mode> <old sha> <new sha> <status>\0<path>\0" repeated.
        var tokens = raw.Split('\0');
        var changes = new List<FileChange>();
        for (var i = 0; i + 1 < tokens.Length; i += 2)
        {
            var header = tokens[i].TrimStart(':').Split(' ');
            var path = tokens[i + 1];
            if (header.Length < 5) throw new ToolException($"git diff: unexpected line: {tokens[i]}");
            var (newMode, newSha, status) = (header[1], header[3], header[4]);

            var kind = status[0] switch
            {
                'A' => ChangeKind.Created,
                'D' => ChangeKind.Deleted,
                'M' or 'T' => ChangeKind.Modified,
                _ => throw new ToolException($"git diff: unhandled status '{status}' for {path}"),
            };
            changes.Add(new FileChange(kind, path, newSha, newMode));
        }
        changes.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
        return changes;
    }

    /// <summary>True if the working tree has uncommitted changes or untracked files.</summary>
    public bool IsDirty() => Git.Run("status", "--porcelain").Length > 0;
}
