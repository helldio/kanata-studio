# Linux installation

The per-user installer uses the AppImage and `Linux-SHA256SUMS.txt` from
[GitHub releases](https://github.com/helldio/kanata-studio/releases).
It selects `x86_64` or `aarch64` from the machine architecture and verifies the
AppImage checksum before executing its icon extraction or replacing the app.
An unavailable architecture or failed download/checksum stops installation.
The current v0.2.1 release provides x86_64 only.

## Install or update

Run as your normal desktop user:

```sh
curl -fsSL https://raw.githubusercontent.com/helldio/kanata-studio/main/packaging/linux/install.sh | sh
```

Run the same command again to install the latest release over the current app.
To select a particular release:

```sh
curl -fsSL https://raw.githubusercontent.com/helldio/kanata-studio/main/packaging/linux/install.sh | sh -s -- --version 0.2.1
```

You can also download and inspect the script before running it:

```sh
curl -fsSL https://raw.githubusercontent.com/helldio/kanata-studio/main/packaging/linux/install.sh -o install-kanata-studio.sh
sh install-kanata-studio.sh --help
sh install-kanata-studio.sh
```

The installer requires Linux, `curl`, `sha256sum`, and standard Unix tools.
AppImage includes .NET. Use X11 or Wayland with XWayland and install the native
libraries described in the README. Normal AppImage launch also needs FUSE support
for AppImages (often the `libfuse2` or `libfuse2t64` package, depending on the
distribution). If FUSE is unavailable, use the runtime's extraction mode:

```sh
APPIMAGE_EXTRACT_AND_RUN=1 ~/.local/bin/kanata-studio
```

The installer writes:

- `$XDG_DATA_HOME/kanata-studio/KanataStudio.AppImage` — application.
- `~/.local/bin/kanata-studio` — launcher that forwards all arguments.
- `$XDG_DATA_HOME/applications/io.github.helldio.KanataStudio.desktop` — menu entry.
- `$XDG_DATA_HOME/icons/hicolor/256x256/apps/io.github.helldio.KanataStudio.png` — icon.

An unset, empty, or relative `XDG_DATA_HOME` falls back to `~/.local/share`.
Add `~/.local/bin` to your shell's `PATH` if necessary; the installer does not edit
shell startup files. Launch **Kanata Studio** from the menu or use the absolute
launcher path above. Close Studio before updating. Keep the same `XDG_DATA_HOME`
for updates and removal. These paths are owned by this installer; avoid using them
for a separate manual installation.

Install the Kanata engine separately and select it in Studio's Settings. Configure
input-device access separately as described in the README. The installer does not
change input permissions or login entries. Profiles and preferences remain outside
the installation directory.

## Remove

Close Studio, then remove the files installed for your account:

```sh
data_home=${XDG_DATA_HOME:-$HOME/.local/share}
case $data_home in /*) ;; *) data_home=$HOME/.local/share ;; esac
rm -f "$data_home/kanata-studio/KanataStudio.AppImage" \
  "$HOME/.local/bin/kanata-studio" \
  "$data_home/applications/io.github.helldio.KanataStudio.desktop" \
  "$data_home/icons/hicolor/256x256/apps/io.github.helldio.KanataStudio.png"
rmdir "$data_home/kanata-studio"
```

This preserves profiles and preferences. If you enabled Kanata login startup in
Studio, disable it in **Settings → Startup / Run on Login…** before removing the
editor if you also want to stop starting the engine at login.

## Maintainer checks

Run the offline installer checks from the repository root:

```sh
sh -n packaging/linux/install.sh
python3 tests/packaging/test_linux_installer.py
```

The checks simulate release downloads and run `sh` with the installer on stdin.
They cover latest and pinned versions, repeated installation, launcher arguments,
paths containing shell metacharacters, checksum rejection without replacing an
existing app, unavailable architectures, invalid arguments, and XDG fallback.
All installation paths are temporary. When available, `desktop-file-validate`
also checks the generated menu entry. A real release download and icon extraction
can be tested with a temporary `HOME` and `XDG_DATA_HOME`; graphical launch remains
a separate desktop acceptance check.
