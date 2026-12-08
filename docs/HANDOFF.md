# Kanata Studio development handoff

## Linux per-user installer checkpoint

`packaging/linux/install.sh` is a POSIX shell installer that accepts `curl | sh`
and an optional `--version`. It resolves the latest GitHub release, downloads the
matching x86_64/aarch64 AppImage and release checksums, verifies SHA-256, and
extracts the icon before installation. It installs under the user's data directory
with a launcher in `~/.local/bin` and an XDG menu entry. No sudo, engine setup,
input permission changes, or login registration is performed. The README links
`docs/LINUX-INSTALL.md` for requirements, updates, FUSE fallback, and removal.
The raw GitHub installation URL requires publication of this commit; no push was
performed. The current v0.2.1 release has only an x86_64 AppImage.

Eight offline checks passed, including piped stdin, pinned/latest versions,
launcher argument preservation and special-character paths, checksum failure
preserving the installed app, architecture errors, and XDG fallback. A real
v0.2.1 download, checksum, icon extraction, and installation passed with a
temporary HOME/XDG_DATA_HOME. Graphical launch was not part of this installer check.
The .NET solution built with zero warnings/errors; all 240 synthetic tests and the
console harness passed. Parser valid/relative-include cases exited 0 and invalid
action/missing-include cases exited 1 with their expected diagnostics. The headless
suite passed 86 of 87 tests; the existing NativeProfileSource viewport overflow
(565-pixel content in a 553-pixel presenter) remains. No application UI was changed.
Previous AUR, release-guide, handoff, and editing-plan work remains separate.

## Escape focus and Linux shutdown checkpoint

`WindowEscape` makes each window a keyboard focus target and restores focus to
that window on opening or activation if focus still belongs to another window.
Escape works immediately, with a focused control, or after logical focus is
cleared. Modal cancellation still returns to the parent and leaves its draft
unchanged; the main window uses the normal unsaved-edit and process-stop flow.
AGENTS and the README require both focused and unfocused keyboard checks.

The Linux shutdown exception was reproduced four times on the real X11 backend:
Tmds.DBus.Protocol 0.21.3 sent disconnect notifications synchronously to an
already stopped Avalonia dispatcher, printing an unhandled TaskCanceledException
even with exit status 0. The app now explicitly selects Tmds.DBus.Protocol 0.92.0,
which retains the API used by Avalonia 11.3.22 and posts these notifications
asynchronously. Five repeated native desktop shutdowns then exited 0 without
unhandled exceptions. The optional `--desktop-smoke` console check repeats the
real application open/close cycle and audits both exit status and stderr.

The installed .NET SDK 10.0.114 builds the solution with zero warnings or errors.
Console checks against Kanata 1.12.0 and all 240 synthetic tests passed. The
headless suite passed 77 of 78 tests, retaining the known NativeProfileSource
viewport failure; all 24 Escape checks passed. Regenerated main-window and close-confirmation captures
were inspected directly. Existing unrelated AUR and release-guide edits remain
outside this milestone.

## KanataStudio namespace checkpoint

Namespaces, assemblies, project files, source directories, and the solution now
use `KanataStudio`. Build with `dotnet build KanataStudio.slnx` and run the
console checks with `dotnet run --project tests/KanataStudio.Checks`. Avalonia
resource URIs, embedded layout names, friend assemblies, package launchers,
Windows installer targets, desktop entries, and AUR checksums use the new names.
The README showcase captures were refreshed where the assembly name is visible.

On Linux with .NET SDK 10.0.404, the solution built with zero warnings or errors,
the console harness passed against Kanata 1.12.0, and all 240 synthetic tests
passed. The headless suite passed 45 of 46 tests; `LayerAndProfileDialogs` still
reports the previously documented `NativeProfileSource` viewport overflow
(565 pixels of content in a 553-pixel presenter). No UI layout was changed.
The refreshed showcase PNGs were inspected directly. A self-contained Linux x64
publish produced the renamed executable and assemblies, and notice collection
succeeded. Shell syntax, desktop entries, AUR metadata, and checksums passed
validation. Windows installer execution remains unverified on this Linux host.

## AUR submission checkpoint

The AUR recipe now carries checksummed launcher, desktop, and AppStream files in
`packaging/aur`, so it builds the published upstream commit without depending on
unpublished packaging files. Copy all of these files into the separate AUR
checkout; the Linux guide includes the updated command. Runtime dependencies now
include the hicolor icon hierarchy and explicit native runtime dependencies.
MSBuild PathMap removes source-directory references from Core and Startup, though
Avalonia still embeds a build-directory reference in KanataStudio.dll.

On CachyOS Linux x64 with .NET SDK 10.0.114, the solution build passed without
warnings or errors. Kanata 1.12.0 passed the console harness: valid profiles and
relative includes exited 0; invalid actions and missing includes exited 1 with
`Unknown key/action: not-a-kanata-action` and `Referenced unknown alias copy`.
The solution test run passed 240 synthetic and 45 headless tests, with the same
previously documented NativeProfileSource viewport failure. No UI was changed.
Desktop and AppStream validation passed. Native makepkg built the package from
GitHub commit 923c0bf, without unpublished source files.

A clean official Arch Linux container also built the package successfully.
namcap reported no errors after adding hicolor-icon-theme; remaining warnings
cover upstream Skia/HarfBuzz hardening, unused native links, and runtime-loaded
dependencies. The container build is not a graphical install/login smoke test.

AUR RPC returned no existing `kanata-studio-git` package. SSH host verification
matched the Ed25519 fingerprint published on the AUR HTTPS homepage, but
noninteractive authentication failed with `Permission denied (publickey)`.
Publication remains pending an authenticated AUR key and an explicit exception
to the contributor rule prohibiting pushes. The separate AUR checkout has its
files staged, but committing also requires presence confirmation for the configured
ED25519-SK signing key; the unattended signing attempt was interrupted. No
commit-signing settings were changed. No upstream or AUR push was made.

## Linux packaging checkpoint

Linux release preparation now lives under `packaging/linux`, `packaging/flatpak`,
and `packaging/aur`. The shared desktop entry and AppStream metadata use
`io.github.helldio.KanataStudio`. The shell builder publishes a self-contained,
untrimmed .NET app with license notices, then produces an AppDir, AppImage, or
local Flatpak bundle. The AUR `kanata-studio-git` recipe builds from main and uses
the system .NET 10 runtime. See [Linux packaging](LINUX-RELEASE.md) for commands,
prerequisites, sandbox limits, and acceptance checks. No catalog submission or
remote Git write was performed.

On Linux x64, temporary SDK 10.0.404 built the solution with zero warnings and
errors. Kanata 1.12.0 TTY passed the console harness, including valid profiles
(exit 0), invalid actions and missing destination-relative includes (exit 1), and
paths containing spaces. All 240 synthetic tests passed. Desktop-file validation,
AppStream validation, shell syntax, and manifest JSON validation passed.

appimagetool continuous git 11d54c9 produced a roughly 40 MB AppImage without
warnings after normalizing restored file permissions. The tool's downloaded
AppImage SHA-256 was
`e8c1169c4af66c3184d7ee110713d4be04befe671fa358e2c1591ee840553b03`.
flatpak-builder 1.4.12 with Freedesktop 25.08 produced a roughly 32 MB local bundle.
The AUR prepare/build/package functions restored, published, and staged the native
installation successfully from a temporary source snapshot; makepkg generated
`.SRCINFO`. A clean-chroot makepkg/namcap run is still required before submission.
Generated packages remain ignored under `artifacts/linux/0.2.1/x64/`.

The full `dotnet test KanataStudio.slnx` command exits 1 on this host: 45 of 46
headless tests pass, but `LayerAndProfileDialogs` reports that `NativeProfileSource`
(height 565) exceeds its scroll presenter (height 553). The same failure was
reproduced from the original committed source in a temporary directory. No UI or
test code was changed for packaging. The console harness passes separately and
through the solution test command with the temporary SDK's `DOTNET_ROOT` set.

No graphical display was available for installed-package launch checks. ARM64,
older-distribution AppImage compatibility, clean-desktop installation/upgrade,
physical remapping, and next-login behavior remain manual acceptance targets.
Flatpak currently supports editing and validation with a compatible user-supplied
engine in the home directory. Run needs an explicit device override and host Unix
permissions; the existing login dialog cannot configure host startup from the
sandbox. The local bundle is not a source-build Flathub submission and must not be
presented as having native integration parity.

## Windows release checkpoint

The repository builds a per-user Windows x64 Inno Setup installer and versioned manifests for `helldio.KanataStudio`. The build packages the .NET runtime and third-party notices. The WinGet manifest uses the stable uninstall identity and hashes the generated installer. The Git version resolver now uses the `0.1.0` baseline on the current first-parent history. See the [Windows release guide](WINDOWS-RELEASE.md) for candidate generation and submission.

On Windows, the solution built with zero warnings and errors, and `dotnet test` passed 240 synthetic and 46 headless tests plus the console harness. The separate console run used Kanata 1.12.0 TTY. A profile under a path with spaces and a destination-relative include returned exit 0 with `config file is valid`. An invalid binding returned exit 1 with `Unknown key/action: not-a-kanata-action`, and removing the include returned exit 1 with `Referenced unknown alias copy`.

WinGet accepted the `0.2.1` manifests. The Windows smoke test silently installed a local `0.2.0` candidate, launched Studio, upgraded in place to `0.2.1`, and verified the Start menu shortcut, app version, bundled notices, and WinGet uninstall. A test profile outside the installation directory was preserved.

The public `v0.2.1` release is live. In Windows Sandbox, WinGet downloaded the published installer and verified its SHA-256. SmartScreen displayed an unrecognized-app prompt before setup could run, so the unattended WinGet installation remains unverified. The submission manifests use schema 1.28.0 as requested by the WinGet PR template. Catalog submission is pending.

## v0.1.0 baseline checkpoint

The repository has an existing milestone history on main through e56c305. The working tree was clean before this checkpoint; HANDOFF_2.md was absent. The current Windows solution test run passed 240 synthetic tests, 45 headless tests, and the console checks with no compiler warnings or errors. Kanata's expected invalid-document checks emitted diagnostics, and some valid fixtures emitted configuration warnings. Build outputs remain ignored.


## JSON physical layout checkpoint

Studio loads ten built-in layouts from JSON, including the new ANSI 65% preset and the existing ThinkPad ABNT. The same files are copied to the output directory and embedded in Core. The migration matched 782 positions from the original projector, including the ANSI 60% alternate row. ABNT2 caps have printed legends, and ISO Enter, shared Space, and ThinkPad passive hardware retain their geometry.

**Import...** installs validated layouts in the user's configuration directory and selects the installed copy for the current profile. The README documents file discovery, collision handling, and a ready-to-use 36-key Corne-style layout. The headless import test verifies that all 36 caps fit at minimum size and that import preserves the profile text.

The Windows .NET 10 build reported zero warnings and errors. The solution ran 239 synthetic, preservation, and layout tests and 44 Avalonia headless tests, plus the console harness. The regular and minimum-size PNGs were inspected directly for alignment, labels, and overlap. A Windows single-file probe using the production Core assembly loaded all ten presets from resources with no loose layout files. The native file picker remains a manual check.

Kanata 1.12.0 TTY checked ANSI 65% and the Corne example with `--check --no-wait --cfg` under paths with spaces and a destination-relative include. The valid profiles returned exit 0 with `config file is valid`. Their deliberately invalid bindings returned exit 1 with `Unknown key/action: not-a-kanata-action`.

## Final keyboard layout checkpoint

The split projection now fills X=0..6 and X=7..15, with 5/T/G/B on the left, 6/Y/H/N on the right, two shared 3u Space keys, and no center nubs filler. ABNT2 Full-size has 107 physical keys: separate one-row kp+ and kp. keys, a two-row kprt, and bottom kp,. The existing ISO Enter lower stem is 1.25u and Right Shift is 1.75u; regression checks confirm their right edges at X=15 for all three ABNT2 presets. Unmapped physical caps render at 0.45 opacity and remain clickable.

The solution build passed with zero warnings or errors. `dotnet test KanataStudio.slnx` passed 171 synthetic/preservation tests and 39 headless tests, plus the console harness. A separate `dotnet run --project tests/KanataStudio.Checks` passed the updated geometry assertions and installed Kanata parser checks (valid relative-include profiles exit 0; invalid documents exit 1). Regenerated screenshots 07, 08, 29, and 30 and minimum split/full-size views were inspected directly for alignment, labels, and overlap.

## Automated verification checkpoint

The native preservation checks validate workstation and editing profiles with Kanata 1.12.0 on Windows. The fixtures cover advanced directives, template-generated settings and aliases, CRLF with a UTF-8 BOM, and an unterminated final comment line. The tests compare saved bytes against the expected single-binding edit. The first in-session overwrite creates a sibling `.kbd.bak`. Rejected validation and stale saves preserve an existing backup. Concurrent saves with an outdated baseline report a conflict.

Run `dotnet test KanataStudio.slnx` for the console harness, 160 seeded profile round trips, a negative parser case, and 39 Avalonia headless cases. The profile matrix uses each of the eight presets with multiple layers, advanced actions, native overrides, global chords, settings, comments, and a relative include. Kanata 1.12.0 on Windows accepted all 160 profiles with exit 0. It returned exit 1 for an unknown action and a missing include. The failed direct save preserved the saved bytes. Set `KANATA_TEST_EXECUTABLE` when the TTY binary is outside `PATH`.

The headless runs cover dialog commits, cancellation, invalid drafts, native previews, and minimum-size keyboard layouts. They produce 51 PNGs in `artifacts/screenshots/`, including the Chords library and editor and both new ABNT2 presets. The geometry checks cover the ISO Enter polygon and the Backslash key beside it, square function keys, and aligned split columns with shared thumb bindings. Hardware remapping, OS file picker surfaces, and an actual graphical sign-in remain outside headless verification.

## Profile settings checkpoint

The Profile Settings modal lists the canonical Kanata 1.12.0 defcfg options by category. Search matches both readable labels and native names. Controls keep explicit values distinct from engine defaults. The native source editor uses the same draft as the settings controls, and nested edits take effect in the main editor only after Apply. Existing settings, including unknown directives, can be inspected and edited. Save and Run still use the installed parser.

Windows and Debian under WSL passed the settings and workspace checks. The installed parser accepted a profile with typed and native settings (exit 0) and rejected an unsupported sequence input mode (exit 1) while preserving the previous file. The settings modal was rendered at its default and minimum sizes on WSLg. Backend-specific hardware and tray behavior were outside the parser checks.

## Avalonia checkpoint

Kanata Studio now builds as an Avalonia 11 desktop app targeting `net10.0`. It runs on Windows and on Linux through X11, including XWayland on Wayland desktops. The editor retains the native profile model in `KanataStudio.Core` and uses Windows and Linux implementations of `IKanataRuntimeService` for engine selection and launch. The key inspector, action palette, settings and process log work with the portable editor. The Linux startup dialog uses the existing XDG registration adapter.

The .NET 10.0.204 solution build finished with zero warnings and errors on Windows and Debian under WSL. The console harness passed through `dotnet test` on both platforms. Kanata 1.12.0 returned exit 0 and `config file is valid` for the profile with a destination-relative include. The invalid action and missing include returned exit 1 with `Unknown key/action: not-a-kanata-action` and `Referenced unknown alias copy`. These checks used temporary paths containing spaces and Unicode. The Linux desktop window opened through WSLg's XWayland server. Its account lacked access to `/dev/uinput`, so the launch check reported the permission issue without spawning the probe remapper. Physical remapping and a graphical sign-in remain manual checks.

## Previous WPF checkpoint

The dark WPF workspace groups file, definition and runtime commands. Direct Save validates a sibling candidate and checks the saved baseline before replacing an existing file. Layer duplication, reference-aware rename and confirmed deletion operate on native spans. Four keyboard projections retain the original source indices, including overflow keys. The status bar distinguishes the editor's document from the running snapshot and displays recent output from the owned process.

The workspace checks cover preset coverage and source ordering, nested and variable-backed layer references, chord exclusions, direct-save conflicts, the definition libraries, and WPF runtime state transitions. The installed Windows TTY parser accepted the edited four-key profile containing `ro`, `nubs`, and `f1`, with exit 0. The default and narrow window arrangements and the dark action picker were rendered for visual review.

## Advanced configuration checkpoint

**Advanced configuration and per-user login.** The existing WPF editor now has shared keyboard, modifier, layer and action selectors, with visual editors for aliases, combos, dual-role keys, tap-dance, macros, conditional rules, one-shot and Caps Word. Restart with edits validates the new snapshot before stopping the owned session. The portable startup project under `src/KanataStudio/Startup` shares profile validation with the Windows editor and supplies the Linux and macOS command-line workflow. See the [user guide](../README.md) for entry points and build commands.

The .NET 10 single-worker Release build succeeded with zero warnings or errors. The console harness checked localized edits, visual picker hydration and interaction, macro grouping and reordering, positive timeouts, preservation of comments and CRLF, and startup installation, update, inspection and removal in temporary directories. Kanata 1.12.0 accepted the advanced document with a destination-relative include (exit 0, `config file is valid`). The invalid action and missing include checks returned exit 1 with `Unknown key/action: not-a-kanata-action` and `Referenced unknown alias copy`. A rejected restart preserved the running session.

The Windows shortcut was written and read through Windows Script Host. XDG and LaunchAgent generation and readback ran on the Windows host. An actual graphical login on each OS and physical remapping remain manual acceptance checks. The historical limitations on layouts defined entirely in includes, templates or `deflayermap` still apply. Source and tests are in the working tree on unborn `main`. The host exposes `.git` as read-only.

## Previous checkpoint

**The editor supports layer creation and managed runs.** The WPF editor opens an identity keymap or a native UTF-8 profile, adds named layers with the + button, and applies bindings with Enter. New profiles default to `kanata.kbd`. Run validates a snapshot of the current edits and launches the selected TTY executable with that snapshot. Stop and window close end the owned session. The workflow and runnable commands are in the [user guide](../README.md).

The resume session inspected the original ten untracked files, the empty index and history, and reproduced the scaffold build failure before adding source. The host grants read-only access to `.git` and has no write approval available. The scaffold and milestone are both in the working tree on unborn `main`. At the next writable checkout, review and stage the named project files and guides as a working baseline. The scaffold-only Git recipe below is historical.

| Verification on this checkout | Result |
| --- | --- |
| Original scaffold | Core built with SDK 10.0.204. The WPF build failed with CS5001. The installed parser accepted a destination-relative include (exit 0) and rejected an empty layer (exit 1). |
| Release build and WPF startup | The single-worker release build completed with zero warnings and errors. The built executable opened an untitled profile and exited with code 0 on window close. |
| Native editing and WPF controls | The harness changed independent layer bindings, preserved CRLF, a BOM, comments and quoted expressions, and exercised the key button, binding dialog, Apply, and dirty-state reset in a real window. |
| Successful export and reopen | Kanata 1.12.0 reported `config file is valid` and exit 0 for the identity template, the edited profile with a sibling include, and the reopened destination under a Unicode directory with spaces. |
| Rejected exports | The TTY parser returned 1 with `Unknown key/action: not-a-kanata-action`. Removing the include produced exit 1 and `Referenced unknown alias copy`. The harness checked that the old destination was byte-identical and the temporary candidates were removed. |
| Layer creation and Run | The installed parser accepted an added transparent layer with an edited key and a base-layer activation binding. Run rejected a semantically invalid action. The process checks verified the snapshot content, arguments, working directory, stop, natural exit diagnostics, cleanup, and preservation of the saved file. The installed winIOv2 TTY executable also started and stopped through the launcher with an F24 identity profile. |

**Remaining milestones.** Direct save, source editing for layouts outside the visual model, and per-user logon integration remain open. The release matrix below also calls for observing physical remapping in a controlled session.

## Original brief and latest request

| User requirement | Completion criterion |
| --- | --- |
| Develop a graphical interface for Kanata inspired by Vial GUI. | A user can visually select a layer and a key and assign a real Kanata action. |
| Deliver a fully functional application without placeholders. | Every exposed control performs its operation, handles failure, and reflects the actual state. |
| Develop in English with complete, detailed documentation, including README and AGENTS. | Implementation, UI strings, instructions, and Git messages are in English. The release README covers setup, editing, export, launch, logon, verification, and recovery. |
| Initialize Git before development and make commits during development. | Initialization happened first. The next session needs to commit the existing scaffold and subsequent working milestones. |
| Offer profile export. | A user-chosen destination receives a usable native Kanata profile that can be reopened and checked by the engine. |
| Launch Kanata pointing to the created profile. | The selected executable receives the correct `--cfg` path, including when paths contain spaces. |
| Offer to run the Kanata command at logon. | The user can explicitly enable it for their account, inspect which profile will run, and disable it. |
| Prepare this handoff, refresh README and AGENTS, and preserve the existing work. | This checkpoint documents implementation status and the work needed to finish the original product. |

## Decisions already made

- **Platform and stack.** The initial implementation targets Windows with WPF and .NET 10. This was an implementation choice based on the development machine and the Windows logon requirement. The user did not specify a toolkit or require other platforms. Keep the core library portable.
- **Product identity.** The repository is `kanata-gui`, the product name in the project file is **Kanata Studio**, and the executable assembly name is `KanataStudio`.
- **Document format.** Use native `.kbd` as the editable and exported format. Preserve comments, unknown forms, and formatting outside the edited region. The design calls for selecting keys and layers visually. The Kanata executable owns final semantic validation.
- **Engine integration.** Keep Kanata external. Pass the executable and arguments separately and set the working directory to the profile’s directory. Validate before launch and before configuring logon. Stop only processes owned by the editor session.
- **Engineering conventions.** Prefer framework APIs. Shared project settings enable nullable reference types, implicit usings, and warnings as errors. Use focused English commits. Exercise runtime integration using temporary files and a substitute Startup directory.

## Repository and architecture at the original handoff

| File or directory | Present at handoff | Intended responsibility |
| --- | --- | --- |
| `KanataStudio.slnx`, `Directory.Build.props` | Solution includes all three projects and their shared build settings. | Solution entry point and compiler policy |
| `src/KanataStudio.Core/` | A single `.csproj` targeting `net10.0`; builds an empty library. | Parse source and layer forms, describe keyboard geometry, and apply localized edits |
| `src/KanataStudio/` | A WPF `WinExe` project targeting `net10.0-windows`; references Core. | Application entry point, views, file dialogs, settings, Kanata lifecycle, and logon integration |
| `tests/KanataStudio.Checks/` | A Windows console project with WPF support; references the app. No test code. | Automated acceptance and regression checks with a nonzero exit on failure |
| `.gitignore`, `.gitattributes` | Build outputs and common IDE files ignored; text normalization configured. | Keep build artifacts out of the repository |
| `README.md`, `AGENTS.md`, `HANDOFF.md` | English project overview, contributor instructions, and this checkpoint. | Keep release instructions aligned with implemented behavior |

The intended dependency direction is checks → WPF app → Core. Keep Windows-specific code in the app project. No NuGet package references, application settings, profiles, generated UI, or installed Startup entries are part of the scaffold.

## Historical scaffold Git state

The original session ran `git init -b main` in an empty directory before writing files. At this handoff `main` has no commits, no staged entries, and no configured remotes. An earlier staging request was interrupted before it changed the index. There are no commit hashes to recover. Source and documentation are present as untracked files on disk.

The original eight paths were `.gitattributes`, `.gitignore`, `AGENTS.md`, `Directory.Build.props`, `KanataStudio.slnx`, and the three project files in the table above. This handoff adds `README.md` and `HANDOFF.md` and updates `AGENTS.md`. Local verification may leave ignored `bin/` and `obj/` directories.

At resume, inspect and commit the files already on disk. If HEAD already exists, inspect its history before applying this baseline recipe.

```powershell
git status --short --branch --untracked-files=all
git log --all --oneline --decorate
git diff --cached --stat
git add -- .gitattributes .gitignore Directory.Build.props KanataStudio.slnx AGENTS.md README.md docs/HANDOFF.md src tests
git diff --cached --check
git diff --cached --stat
git commit -m "Initialize Kanata Studio solution and development guides"
```

## Original scaffold validation

| Check performed | Observed result |
| --- | --- |
| Environment inspection | .NET SDK 10.0.204, Windows Desktop runtime 10.0.8, and Kanata 1.12.0 available. The installed Windows package exposes versioned backend variants through executable names. |
| Full solution build, single MSBuild worker | All three projects restored. Core compiled. The app failed with `CS5001: Program does not contain a static 'Main' method suitable for an entry point`. Final result was one error, zero warnings, exit 1. |
| Real Kanata check of a temporary `.kbd` with spaces in its path | `(defsrc f24)` followed by `(deflayer base f24)` passed with exit 0. The engine warned about the omitted optional `defcfg`. |
| Real Kanata check of the same source with an empty base layer | Failed with exit 1. Kanata reported that the layer had zero items and required one. |
| GUI, export, process management, and logon | No implementation to exercise. No remapper was started, no sign-in setting was changed, and no product-level tests passed at this checkpoint. |

The missing WPF entry point is the first reproducible build blocker. The checks project also lacks a program entry point. Its compilation was blocked by the app dependency. Runtime bugs cannot be assessed until the respective features exist. Validation with other Kanata versions, alternate backends, keyboard layouts, or an actual sign-in is outstanding.

### Reproduce the baseline

Run these commands from the repository root on Windows with the .NET 10 SDK.

```powershell
dotnet --version
dotnet sln KanataStudio.slnx list
dotnet build KanataStudio.slnx -m:1
Get-Command kanata*.exe | Select-Object Name, Source
```

This machine had both TTY and GUI variants, including winIOv2 and wintercept. The following probe uses the TTY winIOv2 executable without command-execution support. It checks both outcomes without starting a remapping session. If the executable name differs, set `$engine` to the installed TTY build’s full path.

```powershell
$engine = (Get-Command kanata_windows_tty_winIOv2_x64.exe -ErrorAction Stop).Source
$folder = Join-Path ([IO.Path]::GetTempPath()) ("Kanata handoff " + [guid]::NewGuid())
$null = New-Item -ItemType Directory -Path $folder
$profile = Join-Path $folder 'parser check.kbd'
try {
    [IO.File]::WriteAllLines($profile, @('(defsrc f24)', '(deflayer base f24)'))
    & $engine --check --no-wait --cfg $profile
    if ($LASTEXITCODE -ne 0) { throw 'The valid profile failed validation.' }

    [IO.File]::WriteAllLines($profile, @('(defsrc f24)', '(deflayer base)'))
    & $engine --check --no-wait --cfg $profile
    if ($LASTEXITCODE -ne 1) { throw 'Expected exit code 1 for the invalid profile.' }
} finally {
    if (Test-Path -LiteralPath $profile) { Remove-Item -LiteralPath $profile }
    [IO.Directory]::Delete($folder)
}
```

## Original implementation sequence

These are engineering recommendations for the next session. Template coverage, layout styling, and the specific Windows logon mechanism were not prescribed by the user.

1. **Commit the baseline and build a usable slice.** Add the WPF application entry point and start the checks harness with real assertions. Implement a minimal identity-mapped profile, a graphical key selector, one action assignment, and export to a user-selected `.kbd`. Reopen the exported file and confirm the mapping with the installed Kanata parser. Commit this working path.
2. **Complete document editing.** Model `defsrc` and ordered `deflayer` actions with source spans. Support nested actions, quoted text, and comments. Provide open, new, save, layer selection and creation, a key/action palette, and access to native expressions. A source editor can preserve advanced configurations that the visual model cannot represent. Keep user input intact on parse failures and prompt before discarding edits. Validate exports beside their destination when relative includes are involved.
3. **Integrate the real engine.** Discover `kanata.exe` and the installed Windows TTY naming variants, and allow the user to browse to a specific executable. For a first working backend, use the verified winIOv2 variant. Surface stdout, stderr, exit status, and launch failures. After a successful check of the saved file, start a managed process with `--cfg` and its absolute path. Implement stop, natural exit, and repeat launch without spawning duplicates from the same editor session.
4. **Implement opt-in sign-in startup.** A per-user Startup shortcut is a suitable first implementation. Point it to the engine with the saved profile as an argument and the profile directory as its working directory. Save the exact target the user chose, expose its status, and handle enable, update, and remove. Test the actual shortcut representation in a temporary folder before any interactive sign-in test.
5. **Finish and document the user workflow.** Verify the integrated editor in a real window. Run the acceptance matrix below, fix failures, add accurate build/run or publish instructions, and document logon removal and troubleshooting. Commit each verified milestone and update this snapshot or supersede it with the current handoff.

## Release acceptance matrix

| Scenario | Evidence to collect |
| --- | --- |
| Visual editing | Select a physical key and change it on two different layers. Switch back and verify each binding. Exercise an ordinary key and a nested action such as tap-hold. |
| Native round trip | Open a profile with comments, aliases, and an unrelated advanced form. Edit one mapping. Verify unrelated content survives save, export, and reopen. |
| File handling | Exercise Unicode and spaces in paths, declined overwrites, cancelled dialogs, unsaved changes, and a failed write. A failed export must preserve the previous destination file. |
| Engine validation | Test valid and invalid mappings and a relative include. Capture real diagnostics. A failed check must prevent launch and logon registration. |
| Manual launch and stop | Verify the selected executable, arguments, working directory, and observed remapping in a controlled session. Exercise missing executable, early exit, repeat start, and stop with another unrelated process present. |
| Sign-in | In a temporary Startup location, create, read back, update, and remove the entry while preserving unrelated entries. In a disposable Windows account, enable it and sign in again to verify the intended profile actually runs. |
| Release build | Run `dotnet build KanataStudio.slnx -c Release`, run the console checks explicitly, and launch the resulting application. Follow the final README on a clean checkout. |

## Primary references

- Use the official reference for valid action syntax, source-to-layer ordering, and transparent keys. [Kanata configuration guide](https://jtroo.github.io/config.html)
- Compare behavior against the installed engine’s `--help`, `--version`, and `--check` output. The upstream repository also provides examples and release binaries. [Kanata repository](https://github.com/jtroo/kanata)
- Use the top-keyboard selection and lower action palette as the visual interaction reference. [Vial first-use guide](https://get.vial.today/manual/first-use.html)
