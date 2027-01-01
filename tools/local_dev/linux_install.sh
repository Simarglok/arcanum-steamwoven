#!/bin/sh
# Arcanum Steamwoven for SteamOS and Linux: puts the game into the home folder and into the menu of the desktop. No administrator password.
#
#   ./install.sh            installs, or puts this build over the one installed before
#   ./install.sh --remove   takes the game and its menu entry away; saves, settings and bug reports stay
#
# In the archive it is install.sh (tools/local_dev/linux_install.sh of the project). Only the entries below are ever moved or deleted,
# so a file of your own beside the game stays. Docs: docs/player/steamos.md.

product='Arcanum Steamwoven'
program="$product.x86_64"
previous="$product previous build" # the launcher's update keeps the build before in it
update='.arcanum-steamwoven-update' # the work folder of the launcher's update

# Everything the archive holds, one name a line (package.py checks that this is all of it).
entries() {
    cat <<'LIST'
Arcanum Steamwoven.x86_64
Arcanum Steamwoven.pck
data_Arcanum.TerrainViewer_linuxbsd_x86_64
ffmpeg
licences
icon.png
install.sh
BUILD.txt
README.txt
LIST
}

# A double click shows no terminal, so the last words go into a window there, where the desktop has one.
tell() {
    printf '%s\n' "$2"
    if [ ! -t 1 ] && command -v kdialog >/dev/null 2>&1; then kdialog --title "$product" "$1" "$2" >/dev/null 2>&1 || :; fi
}
die() { tell --error "$1"; exit 1; }

is_there() { [ -e "$1" ] || [ -L "$1" ]; }

running() {
    for link in /proc/[0-9]*/exe; do
        [ "$(readlink "$link" 2>/dev/null)" = "$target/$program" ] && return 0
    done
    return 1
}

# Takes the game's own entries out of folder $1, and the folder when nothing else is in it.
clear_folder() {
    entries | while IFS= read -r name; do rm -rf "${1:?}/$name" || exit 1; done || return 1
    rmdir "$1" 2>/dev/null || :
}

# Moves every entry of the list from folder $1 to folder $2, as far as it is there.
move_entries() {
    entries | while IFS= read -r name; do
        if is_there "$1/$name"; then mv "$1/$name" "$2/$name" || exit 1; fi
    done
}

# The old build back into its place, after a step that failed or a stop.
undo() {
    if [ "$stage" = swap ]; then
        if [ -d "$work/new" ] && [ -d "$work/old" ]; then
            entries | while IFS= read -r name; do
                # An entry that is no longer in new/ is a new one already in its place.
                if ! is_there "$work/new/$name"; then rm -rf "${target:?}/$name"; fi
            done
            move_entries "$work/old" "$target" || die "The old build could not be put back; it lies in $work/old"
        fi
    fi
    rm -rf "$work"
    rmdir "$target" "$games" 2>/dev/null || :
}
give_up() { trap - HUP INT TERM; undo; die "$1"; }

# After a run that was cut off in the exchange (no power, killed) the old build is partly or wholly in $work/old: back with it before $work is used again.
recover() {
    [ -d "$work/old" ] || return 0
    entries | while IFS= read -r name; do
        is_there "$work/old/$name" || continue
        mkdir -p "$target" && rm -rf "${target:?}/$name" && mv "$work/old/$name" "$target/$name" || exit 1
    done || die "A run before was cut off, and the old build could not be put back; it lies in $work/old"
}

install_files() {
    recover
    entries | while IFS= read -r name; do is_there "$here/$name" || exit 1; done ||
        die "This folder does not hold the whole game. Unpack the archive again and start install.sh in the new folder."
    [ "$here" != "$target" ] || { chmod +x "$target/$program"; return; }
    stage=copy
    trap 'give_up "Stopped; nothing was changed."' HUP INT TERM
    rm -rf "$work"
    mkdir -p "$target" "$work/new" "$work/old" || give_up "The folder $target cannot be made."
    entries | while IFS= read -r name; do cp -R "$here/$name" "$work/new/$name" || exit 1; done ||
        give_up "The game could not be copied into $games (is the disk full?). Nothing was changed."
    chmod +x "$work/new/$program" "$work/new/install.sh" || give_up "The program could not be made executable. Nothing was changed."
    stage=swap # open as long as $work/old is there: the rename at the end closes it, so recover never takes the rest of a finished one
    move_entries "$target" "$work/old" && move_entries "$work/new" "$target" && mv "$work/old" "$work/done" ||
        give_up "The new build could not be put into $target; the one before is back."
    trap - HUP INT TERM
    rm -rf "$work"
}

write_menu_entry() {
    mkdir -p "$menu" && cat > "$menu/$entry.part" <<ENTRY && mv -f "$menu/$entry.part" "$menu/$entry"
[Desktop Entry]
Type=Application
Version=1.0
Name=$product
Comment=Plays your own copy of Arcanum: Of Steamworks and Magick Obscura
Exec="$target/$program"
Path=$target
Icon=$target/icon.png
Terminal=false
Categories=Game;RolePlaying;
ENTRY
}

main() {
    [ "$(id -u)" != 0 ] || die "Start this without sudo: the game goes into your own home folder."
    case ${HOME:-} in
        /*) ;;
        *) die "The home folder is not known." ;;
    esac
    [ -d "$HOME" ] || die "The home folder $HOME does not exist."
    games="$HOME/Games"
    target="$games/$product"
    work="$games/.arcanum-steamwoven-install"
    data=${XDG_DATA_HOME:-}
    case $data in
        /*) ;;
        *) data="$HOME/.local/share" ;;
    esac
    menu="$data/applications"
    entry='arcanum-steamwoven.desktop'
    [ ! -L "$target" ] || die "$target is a link to another place; move it away first."
    ! is_there "$target" || [ -d "$target" ] || die "$target is no folder; move it away first."
    [ ! -d "$target" ] || target=$(cd "$target" && pwd -P) || die "$target cannot be opened."
    case ${1:-} in
        '') ;;
        --remove)
            [ $# = 1 ] || die "Use: ./install.sh or ./install.sh --remove"
            ! running || die "The game is running. Close it first."
            if [ -d "$target/$previous" ] && [ ! -L "$target/$previous" ]; then clear_folder "$target/$previous" || die "Not everything in $target/$previous could be deleted."; fi
            rm -rf "${target:?}/$update" "$work"
            if [ -d "$target" ]; then clear_folder "$target" || die "Not everything in $target could be deleted."; fi
            rm -f "$menu/$entry" || die "The menu entry $menu/$entry could not be deleted."
            rmdir "$games" 2>/dev/null || :
            left=''
            [ ! -d "$target" ] || left=" Files that are not the game's own were left in $target."
            tell --msgbox "The game is gone from $target.$left Your saves, settings and bug reports are still in $data/$product Game. If you added the game to Steam, remove it there too."
            return ;;
        *) die "Use: ./install.sh or ./install.sh --remove" ;;
    esac
    [ "$(uname -s)" = Linux ] && [ "$(uname -m)" = x86_64 ] || die "This build is for 64-bit Linux with an x86-64 processor."
    case $target in
        *[\"\\\`\$%[:cntrl:]]*) die "The path of your home folder holds a character that a menu entry cannot have. Start $program where you unpacked it." ;;
    esac
    here=$(cd "$(dirname "$0")" && pwd -P) || die "The folder of install.sh cannot be read."
    ! running || die "The game is running. Close it first."
    install_files
    write_menu_entry || die "The game is in $target, but its menu entry could not be written into $menu."
    more=''
    [ "$here" = "$target" ] || more=" You may delete the folder you unpacked and the archive."
    tell --msgbox "The game is in $target and in the menu under Games.$more For Gaming Mode add $program from that folder to Steam."
}

# In one piece, so the shell has read all of it before this file itself is exchanged or deleted.
main "$@"; exit
