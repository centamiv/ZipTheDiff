using System.Reflection;
using System.Text;
using ZipTheDiff;

Console.OutputEncoding = Encoding.UTF8;

var version = typeof(Repository).Assembly
    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?";
// Drop the "+<commit>" build metadata the SDK appends.
version = version.Split('+')[0];

try
{
    var options = Options.Parse(args);
    if (options.ShowVersion)
    {
        Console.WriteLine($"zipthediff {version}");
        return 0;
    }
    if (options.ShowHelp)
    {
        PrintHelp();
        return 0;
    }
    return Run(options);
}
catch (UsageException ex)
{
    Error(ex.Message);
    Console.Error.WriteLine("Run zipthediff --help for the list of options.");
    return 2;
}
catch (ToolException ex)
{
    Error(ex.Message);
    return 1;
}
catch (IOException ex)
{
    Error(ex.Message);
    return 1;
}
catch (UnauthorizedAccessException ex)
{
    Error(ex.Message);
    return 1;
}

int Run(Options options)
{
    var repo = Repository.Open(Path.GetFullPath(options.Repo ?? Environment.CurrentDirectory));

    // Head: the requested branch, or the one checked out.
    var current = repo.CurrentBranch();
    RefInfo head;
    if (options.Head is not null) head = repo.Resolve(options.Head);
    else if (current is not null) head = repo.Resolve(current);
    else
    {
        var detached = repo.Resolve("HEAD");
        head = detached with { Name = $"detached-{detached.Sha[..7]}" };
        Warn($"detached HEAD: comparing commit {detached.ShortSha}.");
    }

    var @base = options.Base is not null ? repo.Resolve(options.Base) : repo.ResolveDefaultBase();

    Console.WriteLine($"Repository     {repo.Name}  ({repo.Root})");
    Console.WriteLine($"Branch         {head.Name}  {head.ShortSha}");
    Console.WriteLine($"Base branch    {@base.Name}  {@base.ShortSha}");

    if (head.Sha == @base.Sha)
    {
        Info($"'{head.Name}' and '{@base.Name}' point to the same commit: no differences, no zip created.");
        return 0;
    }

    // Changes made on the branch since it left the base (git diff base...head), so commits
    // landed on the base in the meantime do not show up as changes.
    var mergeBase = repo.MergeBase(@base.Sha, head.Sha)
        ?? throw new ToolException($"'{head.Name}' and '{@base.Name}' have no common history.");

    var changes = repo.Diff(mergeBase, head.Sha);
    if (changes.Count == 0)
    {
        Info($"'{head.Name}' has no changes compared to '{@base.Name}': no zip created.");
        return 0;
    }

    var timestamp = DateTimeOffset.Now;
    var package = new DiffPackage(repo, head, @base, mergeBase, changes, timestamp, version);

    var outputDir = Path.GetFullPath(options.Output ?? Environment.CurrentDirectory);
    Directory.CreateDirectory(outputDir);
    var zipPath = UniquePath(outputDir, $"{SafeFileName(repo.Name)}-{SafeFileName(head.Name)}-{timestamp:yyyyMMdd-HHmmss}");

    if (current is not null && head.Name == current && repo.IsDirty())
        Warn("there are uncommitted changes or untracked files: they are not included, the zip uses the last commit of the branch.");

    package.WriteZip(zipPath);

    var created = package.Of(ChangeKind.Created).Count();
    var modified = package.Of(ChangeKind.Modified).Count();
    var deleted = package.Of(ChangeKind.Deleted).Count();
    var submodules = package.Submodules.Count();

    Console.WriteLine();
    Console.WriteLine($"  {created,5} created");
    Console.WriteLine($"  {modified,5} modified");
    Console.WriteLine($"  {deleted,5} deleted (listed only)");
    if (submodules > 0) Console.WriteLine($"  {submodules,5} submodules (listed only)");
    Console.WriteLine();
    Success($"Created {zipPath}");
    return 0;
}

static string SafeFileName(string name)
{
    var invalid = Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
    var sb = new StringBuilder(name.Length);
    foreach (var c in name) sb.Append(invalid.Contains(c) || char.IsControl(c) ? '-' : c);
    return sb.ToString().Trim('.', ' ');
}

static string UniquePath(string dir, string stem)
{
    var path = Path.Combine(dir, stem + ".zip");
    for (var n = 2; File.Exists(path); n++) path = Path.Combine(dir, $"{stem}-{n}.zip");
    return path;
}

void PrintHelp() => Console.WriteLine($"""
    zipthediff {version}
    Creates a zip with the files created or modified in the current branch compared to the base
    branch, keeping their original folder structure, plus a ZipTheDiff.txt file listing the
    created, modified and deleted files.

    Usage: zipthediff [options]

    Options:
      -b, --base <branch>     base branch of the comparison
                              (default: main, then master, then develop; origin/<name> too)
          --head <branch>     branch to compare (default: the checked out one)
                              alias: --origin
      -o, --output <folder>   where to create the zip (default: the current folder)
      -C, --repo <folder>     repository to use (default: the current folder)
      -v, --version           show the version
      -h, --help              show this help

    The zip is named <repository>-<branch>-<yyyyMMdd-HHmmss>.zip and contains the files as they
    are in the last commit of the branch. The comparison starts from the point where the branch
    left the base (like git diff base...branch).

    Examples:
      zipthediff
      zipthediff --base develop --output C:\deliveries
      zipthediff --head feature/login -b release/2.0
    """);

static void Info(string message) => Console.WriteLine(message);

static void Success(string message) => Colored(Console.Out, ConsoleColor.Green, message);

static void Warn(string message) => Colored(Console.Error, ConsoleColor.Yellow, "Warning: " + message);

static void Error(string message) => Colored(Console.Error, ConsoleColor.Red, "Error: " + message);

static void Colored(TextWriter writer, ConsoleColor color, string message)
{
    var previous = Console.ForegroundColor;
    Console.ForegroundColor = color;
    writer.WriteLine(message);
    Console.ForegroundColor = previous;
}
