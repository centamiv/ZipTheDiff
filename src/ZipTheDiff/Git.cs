using System.Diagnostics;
using System.Text;

namespace ZipTheDiff;

/// <summary>Runs the git command line in a working directory.</summary>
public sealed class Git(string workingDirectory)
{
    public string WorkingDirectory { get; } = workingDirectory;

    public sealed record Result(int ExitCode, string Output, string Error)
    {
        public bool Success => ExitCode == 0;
    }

    /// <summary>Runs git and returns its output; throws <see cref="ToolException"/> if it fails.</summary>
    public string Run(params string[] args)
    {
        var result = TryRun(args);
        if (!result.Success)
        {
            var detail = string.IsNullOrWhiteSpace(result.Error) ? $"exit code {result.ExitCode}" : result.Error.Trim();
            throw new ToolException($"git {string.Join(' ', args)} failed: {detail}");
        }
        return result.Output;
    }

    public Result TryRun(params string[] args)
    {
        using var process = Start(args, redirectInput: false);
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return new Result(process.ExitCode, output, error.Result);
    }

    /// <summary>Starts git with redirected output (and optionally input). The caller owns the process.</summary>
    public Process Start(IEnumerable<string> args, bool redirectInput)
    {
        var psi = new ProcessStartInfo("git")
        {
            WorkingDirectory = WorkingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = redirectInput,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        // Paths with non-ASCII characters printed as they are, not quoted with octal escapes.
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add("core.quotepath=false");
        foreach (var arg in args) psi.ArgumentList.Add(arg);
        psi.Environment["GIT_TERMINAL_PROMPT"] = "0";
        psi.Environment["LC_ALL"] = "C";

        try
        {
            return Process.Start(psi) ?? throw new ToolException("Could not start git.");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            throw new ToolException("git not found: install it and make sure it is on the PATH.");
        }
    }
}

/// <summary>
/// Reads files from a commit with <c>git cat-file --filters</c>, which applies the same conversions
/// as a checkout (line endings from core.autocrlf and .gitattributes, smudge filters such as Git
/// LFS), so the files match those a checkout writes to disk.
/// </summary>
/// <remarks>
/// One process per file, because <c>cat-file --batch --filters</c> is unreliable across git
/// versions. To hide the process start-up cost, <see cref="ReadAll"/> keeps several reads running
/// in parallel and still returns the files in order.
/// </remarks>
public sealed class FileReader(Git git)
{
    public async Task<byte[]> ReadAsync(string commit, string path)
    {
        using var process = git.Start(["cat-file", "--filters", $"{commit}:{path}"], redirectInput: false);
        var error = process.StandardError.ReadToEndAsync();
        using var buffer = new MemoryStream();
        await process.StandardOutput.BaseStream.CopyToAsync(buffer);
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
            throw new ToolException($"cannot read {path} from {commit[..7]}: {(await error).Trim()}");
        return buffer.ToArray();
    }

    /// <summary>Reads <paramref name="paths"/> in order, at most <paramref name="parallelism"/> at a time.</summary>
    public IEnumerable<(string Path, byte[] Content)> ReadAll(string commit, IReadOnlyList<string> paths, int parallelism)
    {
        var pending = new Queue<(string Path, Task<byte[]> Read)>();
        var next = 0;
        while (next < paths.Count || pending.Count > 0)
        {
            while (next < paths.Count && pending.Count < parallelism)
            {
                var path = paths[next++];
                pending.Enqueue((path, Task.Run(() => ReadAsync(commit, path))));
            }
            var (donePath, read) = pending.Dequeue();
            yield return (donePath, read.GetAwaiter().GetResult());
        }
    }
}
