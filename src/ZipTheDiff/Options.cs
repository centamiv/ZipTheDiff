namespace ZipTheDiff;

/// <summary>Command line options.</summary>
public sealed record Options
{
    /// <summary>Base branch (or any commit-ish). Null: main, then master, then develop.</summary>
    public string? Base { get; init; }

    /// <summary>Branch whose changes are zipped. Null: the branch checked out in the repository.</summary>
    public string? Head { get; init; }

    /// <summary>Folder where the zip is written. Null: the current directory.</summary>
    public string? Output { get; init; }

    /// <summary>Folder inside the repository. Null: the current directory.</summary>
    public string? Repo { get; init; }

    public bool ShowHelp { get; init; }
    public bool ShowVersion { get; init; }

    public static Options Parse(string[] args)
    {
        var options = new Options();
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            string? inlineValue = null;
            if (arg.StartsWith("--", StringComparison.Ordinal) && arg.IndexOf('=') is var eq and > 0)
            {
                inlineValue = arg[(eq + 1)..];
                arg = arg[..eq];
            }

            string Value()
            {
                if (inlineValue is not null)
                    return inlineValue.Length > 0 ? inlineValue : throw new UsageException($"{arg} requires a value.");
                if (i + 1 >= args.Length || args[i + 1].StartsWith('-'))
                    throw new UsageException($"{arg} requires a value.");
                return args[++i];
            }

            options = arg switch
            {
                "-b" or "--base" => options with { Base = Value() },
                "--head" or "--origin" => options with { Head = Value() },
                "-o" or "--output" => options with { Output = Value() },
                "-C" or "--repo" => options with { Repo = Value() },
                "-h" or "--help" or "-?" => options with { ShowHelp = true },
                "-v" or "--version" => options with { ShowVersion = true },
                _ => throw new UsageException($"Unknown argument: {args[i]}"),
            };
        }
        return options;
    }
}

/// <summary>Wrong command line: reported with a hint to --help, exit code 2.</summary>
public sealed class UsageException(string message) : Exception(message);

/// <summary>An expected failure (not a repository, unknown branch...): reported without a stack trace.</summary>
public sealed class ToolException(string message) : Exception(message);
