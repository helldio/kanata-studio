#!/usr/bin/env bash
# Build from the repository root or any other working directory.
set -euo pipefail
repo=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd)
format=${1:-}
if [[ ! $format =~ ^(appdir|appimage|flatpak)$ ]]; then
    echo "Usage: $0 {appdir|appimage|flatpak} [x64|arm64] [version]" >&2
    exit 2
fi
arch=${2:-x64}
case $arch in
    x64) image_arch=x86_64 ;;
    arm64) image_arch=aarch64 ;;
    *) echo 'Architecture must be x64 or arm64.' >&2; exit 2 ;;
esac
command -v dotnet >/dev/null
version=${3:-$(dotnet msbuild "$repo/src/KanataStudio/KanataStudio.csproj" -nologo -verbosity:quiet -target:ResolveKanataVersion -getProperty:Version)}
[[ $version =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || { echo 'Supply a numeric release version.' >&2; exit 2; }
out="$repo/artifacts/linux/$version/$arch/$format"
[[ ! -e $out ]] || { echo "Output already exists: $out" >&2; exit 1; }
if [[ $format == appimage ]]; then
    command -v "${APPIMAGETOOL:-appimagetool}" >/dev/null
elif [[ $format == flatpak ]]; then
    command -v flatpak-builder >/dev/null
    command -v flatpak >/dev/null
fi
mkdir -p "$(dirname -- "$out")"
work=$(mktemp -d "$(dirname -- "$out")/.build-XXXXXX")
trap 'rm -rf -- "$work"' EXIT
payload="$work/payload"
app="$payload/lib/kanata-studio"
dotnet publish "$repo/src/KanataStudio/KanataStudio.csproj" -c Release -r "linux-$arch" \
    --self-contained true -p:PublishTrimmed=false -p:Version="$version" -o "$app"
install -Dm644 "$repo/LICENSE" "$app/LICENSE"
# Include upstream notices shipped in restored packages, including the runtime.
python3 "$repo/packaging/linux/collect-notices.py" "$repo" "$app"
# NuGet package modes can lack group/other execute bits on Linux.
chmod -R a+rX "$payload"
id=io.github.helldio.KanataStudio
install -Dm644 "$repo/packaging/linux/$id.desktop" "$payload/share/applications/$id.desktop"
install -Dm644 "$repo/packaging/linux/$id.metainfo.xml" "$payload/share/metainfo/$id.metainfo.xml"
install -Dm644 "$repo/src/KanataStudio/Assets/KanataStudio.png" "$payload/share/icons/hicolor/256x256/apps/$id.png"
if [[ $format == flatpak ]]; then
    install -Dm755 "$repo/packaging/flatpak/kanata-studio" "$payload/bin/kanata-studio"
    cp "$repo/packaging/flatpak/$id.json" "$work/$id.json"
    # The payload is published before builder starts; no network access in build commands.
    flatpak-builder --arch="$image_arch" --force-clean --repo="$work/repository" "$work/build" "$work/$id.json"
    flatpak build-bundle --arch="$image_arch" "$work/repository" "$work/KanataStudio-$version-$image_arch.flatpak" "$id"
    mkdir "$out"
    cp "$work/KanataStudio-$version-$image_arch.flatpak" "$out/"
else
    appdir="$work/KanataStudio.AppDir"
    mkdir "$appdir"
    mv "$payload" "$appdir/usr"
    install -Dm755 "$repo/packaging/linux/AppRun" "$appdir/AppRun"
    install -Dm755 "$repo/packaging/linux/kanata-studio" "$appdir/usr/bin/kanata-studio"
    cp "$repo/packaging/linux/$id.desktop" "$appdir/$id.desktop"
    cp "$repo/src/KanataStudio/Assets/KanataStudio.png" "$appdir/$id.png"
    ln -s "$id.png" "$appdir/.DirIcon"
    if [[ $format == appimage ]]; then
        ln -s "$id.metainfo.xml" "$appdir/usr/share/metainfo/$id.appdata.xml"
        runtime_args=()
        if [[ -n ${APPIMAGE_RUNTIME_FILE:-} ]]; then
            runtime_args=(--runtime-file "$APPIMAGE_RUNTIME_FILE")
        fi
        ARCH="$image_arch" "${APPIMAGETOOL:-appimagetool}" "${runtime_args[@]}" "$appdir" "$work/KanataStudio-$version-$image_arch.AppImage"
        mkdir "$out"
        cp "$work/KanataStudio-$version-$image_arch.AppImage" "$out/"
    else
        mv "$appdir" "$out"
    fi
fi
printf 'Created %s\n' "$out"
