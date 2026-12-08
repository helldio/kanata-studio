# Linux packaging

The repository contains build recipes for AppImage, local Flatpak bundles, and an
AUR development package. These are release preparation tools; no package has been
submitted to Flathub or AUR. Kanata remains a separately installed engine. None of
these recipes changes input-device permissions, installs udev rules, or enables
login entries.

## Requirements and validation

Build on Linux with the .NET 10 SDK, Git, Python 3, and the native desktop libraries
listed in the README. Use a full Git checkout for automatic version calculation.
The packaging script accepts `x64` (default) and `arm64`; build and smoke-test on the
matching architecture. AppImage and Flatpak include the .NET runtime. AUR uses the
system .NET runtime.

Before preparing a candidate, run from the repository root:

```sh
dotnet build KanataStudio.slnx
dotnet test KanataStudio.slnx
dotnet run --project tests/KanataStudio.Checks
desktop-file-validate packaging/linux/io.github.helldio.KanataStudio.desktop
appstreamcli validate --no-net packaging/linux/io.github.helldio.KanataStudio.metainfo.xml
```

Set `KANATA_TEST_EXECUTABLE` to an installed Kanata TTY binary if it is outside
`PATH`. The checks cover parser success and failure, paths containing spaces, and
destination-relative includes. Test builds use temporary login directories.

## AppImage

Install [appimagetool](https://github.com/AppImage/appimagetool) separately. Use a
specific reviewed release and verify its upstream checksum when provisioning your
build environment. appimagetool normally downloads its type-2 runtime; set
`APPIMAGE_RUNTIME_FILE` to a separately verified runtime file to avoid that download.
Set `APPIMAGETOOL` to its executable path if it is outside `PATH`.
The script never downloads or executes an unverified packaging tool automatically.

```sh
./packaging/linux/build.sh appimage x64
# Or stage an unpacked AppDir for inspection without appimagetool:
./packaging/linux/build.sh appdir x64
```

An optional third argument overrides the numeric version, for example
`./packaging/linux/build.sh appimage x64 0.2.1`. The default is calculated from Git.
Outputs go under `artifacts/linux/<version>/<architecture>/<format>/`. Existing
outputs are refused; move a previous candidate aside before building another.
AppDir output is itself the application directory and can be launched with
`<output>/AppRun`.

The [AppDir structure](https://docs.appimage.org/reference/appdir.html) contains an
AppRun entry point, desktop file, icon, and self-contained application under
`usr/lib/kanata-studio`. It includes the project license and available upstream
package notices. No single-file extraction or trimming is used.

Build AppImages on the oldest distribution you intend to support: self-contained
.NET does not bundle glibc or every native X11/graphics dependency. This recipe
expects the host's X11, fontconfig, and graphics libraries. Verify on a clean target
machine; building on a recent distribution does not establish older-distribution
compatibility. ARM64 remains a separate acceptance target.

Make the resulting AppImage executable and launch it. A system without FUSE can
use `./KanataStudio-<version>-x86_64.AppImage --appimage-extract`, then
`./squashfs-root/AppRun`. Select the separately installed host Kanata binary in
Settings. Test opening, editing, saving, relative includes, Run/Stop, and login
registration with the intended account's device permissions.

## Flatpak local bundle

Install Flatpak and flatpak-builder, and install the Freedesktop 25.08 runtime and
SDK for the target architecture from your configured Flathub remote:

```sh
flatpak install --user flathub org.freedesktop.Platform//25.08 org.freedesktop.Sdk//25.08
./packaging/linux/build.sh flatpak x64
flatpak install --user artifacts/linux/<version>/x64/flatpak/KanataStudio-<version>-x86_64.flatpak
flatpak run io.github.helldio.KanataStudio
```

The script first publishes with .NET on the build host, then copies the payload
into the sandbox through the checked-in JSON manifest. Builder build commands need
no network access. This is a local binary-payload recipe, not a source-build
Flathub submission. A Flathub submission needs a pinned source, offline NuGet/SDK
sources, release metadata, screenshots, and review of engine integration.

The [manifest](../packaging/flatpak/io.github.helldio.KanataStudio.json) grants X11,
IPC, graphics acceleration, and home-directory access. Home access lets Studio
write validation snapshots beside profiles and resolve sibling includes; selecting
just one file through a portal would not grant access to every include. It grants
no network, host command execution, or keyboard input devices. See the
[Flatpak sandbox rules](https://docs.flatpak.org/en/latest/sandbox-permissions.html).

**Engine integration differs from native packages.** The host's `/usr/bin/kanata`
is not visible as the host executable inside the sandbox. For Save/Export
validation, place a compatible Kanata TTY binary in your home directory and select
it in Settings. Prefer a static Linux build, or verify its dynamic dependencies
against Freedesktop 25.08. New profiles can be edited without an engine; validated
Save/Export requires one. Custom layouts live in the Flatpak application's private
configuration directory under `~/.var/app/io.github.helldio.KanataStudio/config/`.

Run/Restart is unavailable with the default device permissions. For a deliberate
local remapping test, grant device access explicitly:

```sh
flatpak override --user --device=all io.github.helldio.KanataStudio
# Remove that permission after the test:
flatpak override --user --nodevice=all io.github.helldio.KanataStudio
```

This grants broad device visibility, not Unix device permissions. Configure host
Kanata input/uinput permissions separately. Do not use Studio's login setup from
the Flatpak: it writes into sandbox configuration and cannot register a working
host engine path. Use the host's Kanata service or the native Studio package for
login registration. A host bridge and sandbox-aware login integration are future
work; this bundle must not be advertised as having native feature parity.

## AUR

`packaging/aur/PKGBUILD` builds **kanata-studio-git** from `main` and supports
`x86_64` and `aarch64`. Its version combines Studio's Conventional Commit version,
the Git revision count, and the short commit ID. The VCS source intentionally uses
`SKIP`; it is not a fixed release archive. See the
[Arch package guidelines](https://wiki.archlinux.org/title/Arch_package_guidelines).

On Arch Linux, with `base-devel` installed:

```sh
mkdir -p /tmp/kanata-studio-aur
cp packaging/aur/PKGBUILD packaging/aur/kanata-studio-launcher \
  packaging/aur/io.github.helldio.KanataStudio.desktop \
  packaging/aur/io.github.helldio.KanataStudio.metainfo.xml /tmp/kanata-studio-aur/
cd /tmp/kanata-studio-aur
makepkg -s
makepkg --printsrcinfo > .SRCINFO
# Inspect the package before installing:
bsdtar -tf kanata-studio-git-*.pkg.tar.zst
```

The AUR directory carries its own launcher, desktop entry, and AppStream metadata,
with SHA-256 checksums. Include these three files alongside `PKGBUILD` and
`.SRCINFO` in the separate AUR checkout. Keep them synchronized with the shared
files under `packaging/linux` when changing desktop integration, and regenerate
the checksums. This lets the recipe build published source before upstream
packaging changes have been released.

Run makepkg as a regular user. Restore downloads NuGet dependencies in `prepare()`;
`build()` publishes with `--no-restore`. The package installs under
`/usr/lib/kanata-studio` with `/usr/bin/kanata-studio`, a desktop entry, icon,
AppStream metadata, and license. Kanata is an optional dependency so users can
choose their own engine build. Test with a matching .NET 10 runtime and Kanata.

Before submitting to AUR, review the maintainer contact, regenerate `.SRCINFO` with
makepkg, run namcap on the recipe and built package, and build in a clean Arch
chroot. Submit the recipe and `.SRCINFO` through a separately managed AUR checkout.
Never push this project's branch as part of packaging. No script here publishes
artifacts or modifies remote branches.

## Release acceptance

For each architecture and format, launch on a clean graphical desktop and verify
the icon/menu entry, About version, file dialogs, custom layout discovery,
validated save with a relative include, and diagnostics for invalid bindings.
For native packages, verify owned-process Run/Stop and next-login registration.
For Flatpak, verify the documented sandbox limits and the optional device override
separately. Keep user profiles outside the installation directory and verify they
survive upgrades and uninstallation. Record actual tool versions and results in
the development handoff before publishing a release.
