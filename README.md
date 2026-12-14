# ZipTheDiff

**ZipTheDiff** is a command line tool that creates a **zip of the files changed** between the current
branch of a git repository and its base branch (`main`, `master` or `develop`).

Run it in the repository folder and you get, in the current folder:

```
<repository>-<branch>-<yyyyMMdd-HHmmss>.zip
├── ZipTheDiff.txt            list of created, modified and deleted files + comparison details
├── src/
│   └── Services/Orders.cs    the created or modified files,
└── wwwroot/css/site.css      with their original folder structure
```

Handy for delivering only the changes of a branch, updating a server by hand, attaching the changes to a
review request, and so on.

---

## Contents

- [Requirements](#requirements)
- [Installation](#installation)
- [Usage](#usage)
- [What goes into the zip](#what-goes-into-the-zip)
- [The ZipTheDiff.txt file](#the-zipthedifftxt-file)
- [Examples](#examples)
- [Development](#development)
- [Publishing a new version](#publishing-a-new-version)

---

## Requirements

- Windows 10/11 x64, macOS on Apple Silicon (M1 and later) or Linux x64.
- **git** installed and on the `PATH`.
- Nothing else: the release executable is self-contained and does not need .NET installed.

---

## Installation

### From a release (recommended)

Download the zip for your system from the repository's *Releases* page:

| System | File |
| --- | --- |
| Windows x64 | `zipthediff-<version>-win-x64.zip` |
| macOS Apple Silicon | `zipthediff-<version>-osx-arm64.zip` |
| Linux x64 | `zipthediff-<version>-linux-x64.zip` |

Every release includes `SHA256SUMS.txt` to verify the files.

**Windows**: extract the zip and put `zipthediff.exe` in a folder on the `PATH` (for example
`%USERPROFILE%\bin`, added to the `PATH` from *Settings → System → About → Advanced system settings →
Environment Variables*). On first run SmartScreen may warn that the app is not recognized:
*More info* → *Run anyway*.

**macOS**:
```bash
cd ~/Downloads/zipthediff-*-osx-arm64
xattr -dr com.apple.quarantine zipthediff   # the executable is not notarized by Apple
sudo mv zipthediff /usr/local/bin/
```

**Linux**:
```bash
cd zipthediff-*-linux-x64
sudo mv zipthediff /usr/local/bin/
```

### From source

Requires the .NET 10 SDK.
```bash
git clone <this-repository>
cd ZipTheDiff
dotnet run --project src/ZipTheDiff -- --help
```

---

## Usage

```text
zipthediff [options]

  -b, --base <branch>     base branch of the comparison
                          (default: main, then master, then develop; origin/<name> too)
      --head <branch>     branch to compare (default: the checked out one)
                          alias: --origin
  -o, --output <folder>   where to create the zip (default: the current folder)
  -C, --repo <folder>     repository to use (default: the current folder)
  -v, --version           show the version
  -h, --help              show the help
```

Options also accept the `--base=develop` form.

**Base branch.** Without `--base` the tool looks for `main`, `master` and `develop`, in this order. For
each one it tries the local branch first and then the remote `origin/<name>`, so it also works in a clone
where the base branch was never checked out. With `--base` you can give any branch, tag or commit.

**Branch to compare.** Without `--head` it is the checked out branch. With `--head` you can compare another
branch without checking it out. With a *detached HEAD* the tool compares the current commit and names the
zip `<repository>-detached-<commit>-<timestamp>.zip`.

**Output folder.** Without `--output` the zip goes into the folder you run the command from (which can
also be a subfolder of the repository). If the given folder does not exist it is created. Characters that
are not valid in a file name become `-` in branch names: `feature/login` → `repo-feature-login-….zip`.

**Exit codes**: `0` zip created or no differences, `1` error (not a repository, unknown branch…),
`2` invalid options.

---

## What goes into the zip

- **The comparison starts from the point where the branch left the base**, like `git diff base...branch`
  and like GitHub pull requests: commits added to `main` in the meantime do not show up as changes.
- **Created and modified files** are in the zip, at their original path, as they are in the **last
  commit** of the branch. **Uncommitted changes and untracked files are not included**; if there are any,
  the tool warns about it.
- **Deleted files** cannot be in the zip; they are listed in `ZipTheDiff.txt`.
- **Renamed or moved files** show up as *deleted* (old path) + *created* (new path).
- **Line endings and filters**: files are written as a checkout on your machine would write them
  (`core.autocrlf`, `.gitattributes`, filters such as Git LFS), so they are identical to those on disk.
- **Submodules** are not included, but are listed separately in `ZipTheDiff.txt` with their new commit.
- **Permissions**: when the tool runs on macOS or Linux, the zip keeps the executable bit and symbolic
  links. A zip created on Windows does not (a limit of the zip format produced on Windows).
- If there are no differences, no zip is created.

---

## The ZipTheDiff.txt file

The root of the zip holds `ZipTheDiff.txt` (if the repository already has an included file with this name,
it becomes `ZipTheDiff-2.txt`):

```text
ZipTheDiff 1.0.0
================

Repository        : shop
Current branch    : feature/pippo
  commit          : 283fffbc0a5700cecf542eaa0de93d9b2725e6f2  (2026-12-14 14:51:41 +01:00)
  message         : work on pippo
Base branch       : main
  commit          : 4e326bb05a614ef925a210c1153ade5431449f1e  (2026-12-14 14:51:41 +01:00)
  message         : commit on main
Compared from     : d52233975b15404c30013821b9e577de6cc111e7  (merge base of the two branches)
Timestamp         : 2026-12-14 14:53:01 +01:00

Summary: 3 created, 2 modified, 2 deleted
The zip contains the created and modified files, as they are in the current branch.

Created files (3)
-----------------
  new folder/café.txt
  renamed.txt
  run.sh

Modified files (2)
------------------
  data.bin
  src/a.txt

Deleted files (2)
-----------------
  docs/old.md
  rename-me.txt
```

---

## Examples

```bash
# Checked out branch against main (or master, or develop), zip in the current folder
zipthediff

# Against develop, zip in another folder
zipthediff --base develop --output C:\deliveries

# Another branch, without checking it out
zipthediff --head feature/login --base release/2.0

# A repository other than the one in the current folder
zipthediff --repo ~/projects/shop --output ~/Desktop
```

---

## Development

Code layout (`src/ZipTheDiff`):

| File | Contents |
| --- | --- |
| `Program.cs` | entry point: options, branch selection, messages |
| `Options.cs` | command line parsing |
| `Repository.cs` | git queries: branches, merge base, list of changed files |
| `Git.cs` | running git and reading files from a commit (in parallel) |
| `DiffPackage.cs` | writing the zip and `ZipTheDiff.txt` |

No external libraries: the tool uses the `git` command and `System.IO.Compression`.

```bash
dotnet build                                          # build (warnings are errors)
dotnet run --project src/ZipTheDiff -- --base main    # run
dotnet publish src/ZipTheDiff -c Release -r win-x64 -p:Version=1.0.0   # single executable
```

---

## Publishing a new version

Releases are automatic: the [`.github/workflows/release.yml`](.github/workflows/release.yml) workflow
runs when a version tag is pushed.

Before tagging, update [`CHANGELOG.md`](CHANGELOG.md) and `<Version>` in
[`ZipTheDiff.csproj`](src/ZipTheDiff/ZipTheDiff.csproj) (the version of local builds), commit and push, then:

```bash
git tag v1.0.0
git push origin v1.0.0
```

The workflow:
1. builds a self-contained single executable for **Windows x64** and **Linux x64** (on Linux runners) and
   for **macOS Apple Silicon** (on a macOS runner, because only there the executable gets ad-hoc signed,
   as Apple Silicon requires);
2. sets the version from the tag (`v1.0.0` → `1.0.0`), shown by `zipthediff --version`;
3. on macOS and Linux runs a test: creates a throwaway repository and checks the content of the zip;
4. creates the `zipthediff-1.0.0-<system>.zip` files, each with the executable and this README, plus
   `SHA256SUMS.txt`;
5. publishes a GitHub Release with notes generated from the commits.

Tags with a suffix (e.g. `v1.1.0-beta.1`) become *pre-releases*. From the *Actions* tab → *Release* →
*Run workflow* you can build the zips as artifacts without creating a release (version `0.0.0-ci.<number>`).
