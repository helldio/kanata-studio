# Contributing to Kanata Studio

Build the solution with the .NET 10 SDK on Windows or Linux. Keep code, interface copy, documentation, and Git history in English. Use the native Kanata configuration as the document format. Preserve user-authored sections, comments, and spacing outside an explicit edit.

For a resumed session, read `docs/HANDOFF.md` for the verified baseline, original requirements, and acceptance checks. Compare its snapshot with the current working tree before choosing the next incomplete milestone. Use `README.md` for the public build and validation commands.

## Project boundaries

- Keep document parsing, keyboard geometry, and configuration edits in `src/KanataStudio.Core`. This project must build without Windows APIs.
- Put Avalonia views, runtime services, and per-user logon integration in `src/KanataStudio`. Keep platform-specific launch behavior behind `IKanataRuntimeService`.
- Keep repeatable checks in `tests/KanataStudio.Checks`. Exercise the same document and runtime code used by the editor. Use a temporary directory for profiles and shortcuts.
- Use framework APIs where practical. Introduce a dependency only when its benefit justifies distributing and maintaining it.
- Every application screen and dialog must support Escape to leave the current screen immediately after opening, without requiring a click, Tab, or focus on a child control. In modal editors, Escape cancels only the current draft and returns to the parent without applying changes. In the main window, Escape uses the normal close workflow, including confirmation for unsaved changes and cleanup of the owned Kanata process. Keep this behavior available with or without a focused control, and cover both cases in keyboard navigation checks for new dialogs.

## Development workflow

1. Inspect `git status` before editing. Preserve work already present.
2. Make a focused, independently reviewable change. Wire controls to their real operations and report failures in English.
3. Build with `dotnet build KanataStudio.slnx`. Run the checks described in the README. Exercise the installed Kanata parser for changes to generated configurations or command arguments.
4. Update the user guide when workflows, shortcuts, configuration handling, or logon behavior changes.
5. Inspect the staged diff and commit working milestones using imperative English subjects. Keep generated binaries, machine paths, personal profiles, and build intermediates out of Git.

The project's Git repository already exists on `main`. On an unborn branch, use `git status --short --branch --untracked-files=all` and `git diff --cached` to inspect the initial files. Stage named project files, then create the baseline commit. If the host protects `.git`, use its normal approval mechanism for writes and retain all working files if approval is unavailable.

## Git Workflow

- Commit local changes with clear Conventional Commits messages once builds and tests pass.
- NEVER run `git push` or modify remote branches.

## Versioning

The build derives the project version from committed changes after the `0.1.0` baseline. Use `feat:` for a new feature to increment the minor version, and `fix:` for a bug fix to increment the patch version. Use `!` after the type or scope, or a `BREAKING CHANGE:` footer, to increment the major version. Higher increments reset the lower components. Scopes are optional. Documentation, tests, and other commit types leave the version unchanged unless marked as breaking.

Versioning reads the first-parent Git history, so use fast-forward integration or a Conventional Commit subject on the squash or merge commit. Rebuild after committing to see the new version in **Settings → About Kanata Studio…**. Use a full Git checkout for automatic versioning. A source archive builds as `0.1.0-source`. Pass `-p:Version=<version>` to `dotnet build` or `dotnet publish` to set the version explicitly.

## Integration constraints

Pass the executable and its arguments separately. Launch directly with the profile directory as the working directory. Validate with Kanata before starting it or installing a logon entry. Only stop processes started by the current editor session. Keep the user's real Startup folder untouched during automated checks.

Use the TTY build with `--check --no-wait --cfg <path>` for parser integration checks. Include a valid and an invalid document, a path with spaces, and a destination-relative include. Record the actual exit status and diagnostics. Run the console checks with `dotnet run --project tests/KanataStudio.Checks` once the harness is implemented.

## Visual Verification Rule

After modifying any UI layout, styles, icons, or canvas rendering in `KanataStudio`:

1. Run `dotnet test` to regenerate the headless PNG screenshots.
2. Inspect the generated PNG screenshots directly (using image viewing/inspection) to verify visual alignment, readable labels, crisp icons, and zero overlapping or clipped elements before finishing the task.
