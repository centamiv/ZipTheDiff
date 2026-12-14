# Changelog

All notable changes to ZipTheDiff are listed here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses
[Semantic Versioning](https://semver.org/).

## [1.0.0] - 2026-12-14

### Added

- First version: creates `<repository>-<branch>-<timestamp>.zip` with the files created and modified in the
  branch compared to the base branch, keeping their original folder structure.
- `ZipTheDiff.txt` in the zip: current and base branch with their commits, merge base, timestamp and the
  list of created, modified and deleted files (plus changed submodules).
- Automatic base branch: `main`, then `master`, then `develop`, local or `origin/<name>`.
- Options `--base`, `--head` (alias `--origin`), `--output`, `--repo`, `--version`, `--help`.
- Automatic releases for Windows x64, macOS Apple Silicon and Linux x64.
