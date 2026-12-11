# Instructions for AI agents (and humans)

Home Screen Sections Plus is a fork of [Home Screen Sections](https://github.com/IAmParadox27/jellyfin-plugin-home-sections), a Jellyfin plugin (C#, .NET 10, Jellyfin 12.2). The remote `upstream` is the original project and `origin` is this fork.

## Commit messages decide the release: follow Conventional Commits

Every push to `main` runs `.github/workflows/release.yml`. It reads the commit messages since the last release and, from them alone, decides whether to publish a release and which version number it gets. A badly typed commit means a wrong version, or no release at all.

Format: `type(optional scope): short description`, in English or French. Examples:

| Message | Effect | Example |
|---|---|---|
| `release: rework the home screen` | major release | 3.1.0.0 → 4.0.0.0 |
| `feat!: ...` or a `BREAKING CHANGE: ...` line in the body | major release | 3.1.0.0 → 4.0.0.0 |
| `feat: add the Trending section` | minor release | 3.1.0.0 → 3.2.0.0 |
| `fix(top10): align the rank numbers` | patch release | 3.1.0.0 → 3.1.1.0 |
| `perf: cache the server statistics` | patch release | 3.1.0.0 → 3.1.1.0 |
| `docs:`, `chore:`, `refactor:`, `test:`, `ci:`, `style:`, `build:`, `revert:` | no release | — |

Pick the type from what the user of the plugin gets, not from the size of the diff:

- `feat`: something new they can see or use (a section, a setting, a translation of a new screen).
- `fix`: something that was broken for them now works (a bug, a missing or wrong translation, a display glitch).
- `release`: a deliberate major version, or a change that breaks an existing install (settings lost, API routes renamed, a Jellyfin version dropped). Only when the user asks for it or the change really breaks something.
- Anything invisible to them (refactor, tests, CI, docs, README) uses a type that does not release.

When pushed together, the highest bump wins: one `feat` and three `fix` make one minor release. The subjects of the `feat`, `fix` and major commits become the release notes shown in Jellyfin, so write them for the person reading those notes.

The local hook `.githooks/commit-msg` rejects messages that don't follow this format. Enable it once per clone with `git config core.hooksPath .githooks`. Do not bypass it (`--no-verify`).

## Never set the version by hand

- Do not edit `<Version>` in `src/Jellyfin.Plugin.HomeScreenSections/Jellyfin.Plugin.HomeScreenSections.csproj`, `manifest.json`, or create `v*` tags: the release workflow does all three after each release, in a `chore(release): vX.Y.Z.0` commit.
- The only exception is forcing a version: raising `<Version>` above the last release makes the next push to `main` release exactly that version. Do it only when the user asks.
- The plugin version Jellyfin sees is the DLL's assembly version, generated from `<Version>` at build time (`GenerateAssemblyVersion` in the project file). Never hardcode an `AssemblyVersion` again: the original did, and installs then never saw updates.
- Before working, `git pull`: the workflow adds a commit to `main` after each release.

## Other rules

- Do not add AI attribution (`Co-Authored-By: Claude ...` or similar) to commits or pull requests.
- Keep `_Localization/fr.json` complete: every key added to `en.json` gets its French translation in the same commit.
- Run the tests before committing: `dotnet test src/Jellyfin.Plugin.HomeScreenSections.Tests` and `node --test .github/scripts/next-version.test.mjs`.
- `.\build.ps1` builds a local package in `dist\` for a manual install; it never publishes anything.
- Keep the original code style (braces on new lines, explicit types rather than `var`, `m_` prefix for private fields) so merges from `upstream` stay easy.
