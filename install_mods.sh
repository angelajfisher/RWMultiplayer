#!/bin/bash
# Build and install this checkout's RimWorld 1.7 mods. Does not edit the mod list.
set -eu

root=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
mods_dir="$HOME/Library/Application Support/Steam/steamapps/common/RimWorld/Mods"
build=1
while [ "$#" -gt 0 ]; do
    case "$1" in
        --mods-dir)
            [ "$#" -ge 2 ] || { echo '--mods-dir needs a path' >&2; exit 2; }
            mods_dir=$2
            shift 2 ;;
        --no-build) build=0; shift ;;
        *) echo "Unknown option: $1" >&2; exit 2 ;;
    esac
done

die() { echo "install_mods.sh: $*" >&2; exit 1; }
command -v rsync >/dev/null 2>&1 || die 'rsync is required'

if [ "$build" -eq 1 ]; then
    if [ -n "${RWM_DOTNET:-}" ]; then
        dotnet=$RWM_DOTNET
    elif [ -x "$root/artifacts/tooling/dotnet/dotnet" ]; then
        dotnet="$root/artifacts/tooling/dotnet/dotnet"
    else
        dotnet=$(command -v dotnet || true)
    fi
    [ -n "$dotnet" ] && [ -x "$dotnet" ] || die 'Install the .NET 10 SDK or set RWM_DOTNET'
    export DOTNET_CLI_HOME="${DOTNET_CLI_HOME:-$root/artifacts/tooling/home}"
    export NUGET_PACKAGES="${NUGET_PACKAGES:-$root/artifacts/tooling/nuget}"
    export DOTNET_CLI_TELEMETRY_OPTOUT=1 MSBUILDDISABLENODEREUSE=1

    build_project() {
        echo "Building ${1#"$root"/}"
        "$dotnet" build "$1" -c Release -p:RimWorldVersion=1.7 \
            -p:UseSharedCompilation=false -p:NuGetAudit=false -m:1
    }
    build_imported() {
        local addon name sdk_line sdk_version sdk_dir compiler managed harmony api found reference source
        addon=$1
        name=${addon##*/}
        echo "Building $name"
        sdk_line=$("$dotnet" --list-sdks | tail -n 1)
        sdk_version=${sdk_line%% *}
        sdk_dir=${sdk_line#*[}
        sdk_dir=${sdk_dir%]}
        compiler="$sdk_dir/$sdk_version/Roslyn/bincore/csc.dll"
        [ -f "$compiler" ] || die "Missing compiler: $compiler"
        managed="$HOME/Library/Application Support/Steam/steamapps/common/RimWorld/RimWorld.app/Contents/MacOS"
        harmony="$HOME/Library/Application Support/Steam/steamapps/workshop/content/294100/2009463077/1.7/Assemblies/0Harmony.dll"
        api="$root/1.7/Assemblies/0MultiplayerAPI.dll"
        [ -f "$harmony" ] && [ -f "$api" ] || die 'Missing Harmony or built Multiplayer API'
        mkdir -p "$addon/1.7/Assemblies"
        set -- "$dotnet" "$compiler" /nologo /target:library /langversion:latest \
            /optimize+ /deterministic+ /nostdlib+ "/out:$addon/1.7/Assemblies/$name.dll"
        found=0
        for reference in "$managed"/*.dll "$harmony" "$api"; do
            [ -f "$reference" ] || die "Missing game reference: $reference"
            set -- "$@" "/reference:$reference"
            found=1
        done
        [ "$found" -eq 1 ] || die "No game assemblies in $managed"
        found=0
        for source in "$addon"/Source/*.cs; do
            [ -f "$source" ] || continue
            set -- "$@" "$source"
            found=1
        done
        [ "$found" -eq 1 ] || die "No C# sources in $addon/Source"
        "$@"
    }

    build_project "$root/Source/Client/Multiplayer.csproj"
    for addon in "$root"/CustomAddons/*; do
        [ -f "$addon/About/About.xml" ] || continue
        project=
        for candidate in "$addon"/Source/*.csproj; do
            [ -f "$candidate" ] || continue
            [ -z "$project" ] || die "Multiple projects in $addon/Source"
            project=$candidate
        done
        if [ -n "$project" ]; then
            build_project "$project"
        else
            case "${addon##*/}" in
                DesyncDiagnostics|Desynctegrator) build_imported "$addon" ;;
                *) die "No build project for $addon" ;;
            esac
        fi
    done
fi

validate() {
    local source found binary
    source=$1
    [ -f "$source/About/About.xml" ] || die "Missing About/About.xml: $source"
    if [ "$source" = "$root" ]; then
        [ -f "$source/1.7/AssembliesCustom/Multiplayer.dll" ] || die 'Build Multiplayer first'
        [ -f "$source/1.7/AssembliesCustom/MultiplayerCommon.dll" ] || die 'Build MultiplayerCommon first'
    elif [ "${source##*/}" = UpstreamCompatBridge ]; then
        [ -f "$source/Assemblies/UpstreamCompatBridge.dll" ] || die 'Build UpstreamCompatBridge first'
    else
        binary=${source##*/}
        case "$binary" in
            QuestFactionFix) binary=MultiplayerQuestFactionFix ;;
        esac
        [ -f "$source/1.7/Assemblies/$binary.dll" ] || die "Missing 1.7 assembly: $source/1.7/Assemblies/$binary.dll"
    fi
}
validate "$root"
for addon in "$root"/CustomAddons/*; do
    [ -f "$addon/About/About.xml" ] || continue
    validate "$addon"
done

sync_assemblies() {
    local source target installed
    source=$1
    target=$2
    [ -d "$source" ] || return 0
    [ ! -L "$target" ] || die "Refusing symlink destination: $target"
    mkdir -p "$target"
    # Restrict deletion to obsolete DLL/PDB files in an assembly directory.
    find "$target" -maxdepth 1 -type f \( -name '*.dll' -o -name '*.pdb' \) -print |
    while IFS= read -r installed; do
        [ -f "$source/${installed##*/}" ] || rm -- "$installed"
    done
    rsync -a "$source/" "$target/"
}

install_package() {
    local source name target old assembly_dir directory filename
    source=$1
    name=$2
    target="$mods_dir/$name"
    [ ! -L "$target" ] || die "Refusing symlink destination: $target"
    mkdir -p "$target"
    if [ "$name" = Multiplayer ]; then
        # Old root-level assemblies are loaded by v1.7's '/' load folder.
        for old in Assemblies AssembliesCustom; do
            if [ -d "$target/$old" ]; then
                find "$target/$old" -maxdepth 1 -type f \( -name '*.dll' -o -name '*.pdb' \) -delete
            fi
        done
    fi
    [ ! -L "$target/1.7" ] || die "Refusing symlink destination: $target/1.7"
    for assembly_dir in Assemblies AssembliesCustom; do
        sync_assemblies "$source/1.7/$assembly_dir" "$target/1.7/$assembly_dir"
    done
    for directory in About Defs Languages Libraries Patches SavePatches Textures ThirdPartyNotices 1.7; do
        [ -d "$source/$directory" ] || continue
        [ ! -L "$target/$directory" ] || die "Refusing symlink destination: $target/$directory"
        mkdir -p "$target/$directory"
        rsync -a "$source/$directory/" "$target/$directory/"
    done
    if [ "$name" = UpstreamCompatBridge ]; then
        sync_assemblies "$source/Assemblies" "$target/Assemblies"
    fi
    for filename in LoadFolders.xml README.md; do
        [ -f "$source/$filename" ] && cp "$source/$filename" "$target/$filename"
    done
    if [ "$name" = Multiplayer ] && [ -d "$root/LanguageOverrides" ]; then
        mkdir -p "$target/Languages"
        rsync -a "$root/LanguageOverrides/" "$target/Languages/"
    fi
    echo "Installed $name -> $target"
}

mkdir -p "$mods_dir"
install_package "$root" Multiplayer
for addon in "$root"/CustomAddons/*; do
    [ -f "$addon/About/About.xml" ] || continue
    install_package "$addon" "${addon##*/}"
done
