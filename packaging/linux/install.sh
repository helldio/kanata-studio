#!/bin/sh
# Install a published AppImage for the current user. Compatible with curl | sh.
set -eu

fail() { printf 'Error: %s\n' "$*" >&2; exit 1; }
usage() {
    printf '%s\n' 'Usage: sh install.sh [--version VERSION]' \
        'Install the latest release, or a numeric version such as 0.2.1.'
}

main() {
    version=latest
    while [ "$#" -gt 0 ]; do
        case $1 in
            --version)
                [ "$#" -ge 2 ] || fail '--version requires a value.'
                version=${2#v}
                shift 2 ;;
            -h|--help) usage; return ;;
            *) usage >&2; fail "Unknown argument: $1" ;;
        esac
    done
    if [ "$version" != latest ]; then
        printf '%s\n' "$version" | LC_ALL=C grep -Eq '^[0-9]+\.[0-9]+\.[0-9]+$' ||
            fail 'Use a numeric release version such as 0.2.1.'
    fi
    [ "$(uname -s)" = Linux ] || fail 'This installer supports Linux only.'
    case $(uname -m) in
        x86_64|amd64) arch=x86_64 ;;
        aarch64|arm64) arch=aarch64 ;;
        *) fail "Unsupported architecture: $(uname -m)" ;;
    esac
    for tool in curl sha256sum mktemp install sed awk grep chmod mv mkdir rm; do
        command -v "$tool" >/dev/null 2>&1 || fail "Required command not found: $tool"
    done
    [ -n "${HOME:-}" ] || fail 'HOME must be set.'
    case $HOME in /*) ;; *) fail 'HOME must be an absolute path.' ;; esac
    data_home=${XDG_DATA_HOME:-$HOME/.local/share}
    case $data_home in /*) ;; *) data_home=$HOME/.local/share ;; esac
    bin_dir=$HOME/.local/bin
    app_dir=$data_home/kanata-studio
    # Shell launchers and Desktop Entry strings need separate quoting below.
    case "$data_home$HOME" in
        *'
'*) fail 'Installation paths must not contain newlines.' ;;
    esac
    work=$(mktemp -d)
    trap 'rm -rf -- "$work"' 0
    trap 'exit 1' HUP INT TERM
    base=https://github.com/helldio/kanata-studio/releases
    if [ "$version" = latest ]; then
        resolved=$(curl --fail --silent --show-error --location --proto '=https' \
            --proto-redir '=https' --output /dev/null --write-out '%{url_effective}' "$base/latest")
        version=${resolved##*/}
        version=${version#v}
        printf '%s\n' "$version" | LC_ALL=C grep -Eq '^[0-9]+\.[0-9]+\.[0-9]+$' ||
            fail 'Could not resolve the latest numeric release.'
    fi
    asset=KanataStudio-$version-$arch.AppImage
    download=$base/download/v$version
    printf 'Downloading Kanata Studio %s (%s)...\n' "$version" "$arch"
    curl --fail --silent --show-error --location --proto '=https' --proto-redir '=https' \
        --output "$work/$asset" "$download/$asset" ||
        fail "Could not download $asset. Check that the release provides this architecture."
    curl --fail --silent --show-error --location --proto '=https' --proto-redir '=https' \
        --output "$work/checksums" "$download/Linux-SHA256SUMS.txt"
    expected=$(awk -v name="$asset" '$2 == name || $2 == "*" name { print $1 }' "$work/checksums")
    [ "${#expected}" -eq 64 ] || fail 'Missing or ambiguous AppImage checksum.'
    case $expected in *[!0-9a-fA-F]*) fail 'Invalid AppImage checksum.' ;; esac
    printf '%s  %s\n' "$expected" "$asset" > "$work/selected.sha256"
    (cd "$work" && sha256sum --check selected.sha256) || fail 'AppImage checksum verification failed.'

    # Extract only the icon after verification; this does not require FUSE.
    chmod 755 "$work/$asset"
    id=io.github.helldio.KanataStudio
    (cd "$work" && "./$asset" --appimage-extract "$id.png" >/dev/null) ||
        fail 'Could not extract the application icon.'
    [ -f "$work/squashfs-root/$id.png" ] || fail 'The AppImage does not contain its desktop icon.'

    # Quote shell paths, then escape the launcher path for the Desktop Entry format.
    shell_app=$(printf '%s' "$app_dir/KanataStudio.AppImage" | sed "s/'/'\\\\''/g")
    printf '#!/bin/sh\nexec '\''%s'\'' "$@"\n' "$shell_app" > "$work/kanata-studio"
    desktop_exec=$(printf '%s' "$bin_dir/kanata-studio" | sed 's/\\/\\\\\\\\/g; s/"/\\\\"/g; s/`/\\\\`/g; s/\$/\\\\$/g; s/%/%%/g')
    cat > "$work/$id.desktop" <<DESKTOP
[Desktop Entry]
Type=Application
Name=Kanata Studio
Comment=Edit native Kanata keyboard profiles
Exec="$desktop_exec"
Icon=$id
Terminal=false
Categories=Utility;
Keywords=keyboard;keymap;kanata;
StartupWMClass=KanataStudio
DESKTOP
    mkdir -p "$app_dir" "$bin_dir" "$data_home/applications" "$data_home/icons/hicolor/256x256/apps"
    # Download/verification failures never replace a working installation.
    install -m755 "$work/$asset" "$app_dir/.KanataStudio.AppImage.new"
    mv -f "$app_dir/.KanataStudio.AppImage.new" "$app_dir/KanataStudio.AppImage"
    install -m755 "$work/kanata-studio" "$bin_dir/kanata-studio"
    install -m644 "$work/squashfs-root/$id.png" "$data_home/icons/hicolor/256x256/apps/$id.png"
    install -m644 "$work/$id.desktop" "$data_home/applications/$id.desktop"
    if command -v update-desktop-database >/dev/null 2>&1; then
        update-desktop-database "$data_home/applications" || true
    fi
    printf 'Installed Kanata Studio %s. Launch it from your application menu or:\n  %s/kanata-studio\n' "$version" "$bin_dir"
    case :${PATH:-}: in
        *:"$bin_dir":*) ;;
        *) printf 'Add %s to PATH to use the kanata-studio command.\n' "$bin_dir" ;;
    esac
    printf '%s\n' 'Install the Kanata engine and configure input-device permissions separately.' \
        'If FUSE is unavailable, launch with APPIMAGE_EXTRACT_AND_RUN=1 kanata-studio.'
}

# Read the complete script before starting when invoked through a pipe.
main "$@"
