namespace Arcanum.Session.Launcher;

/// <summary>
/// The helper that exchanges the builds after the launcher has ended, once for each shell; both do the same steps with the same arguments: the work
/// folder, the folder of the build, the program's name, the folder of the previous build, the file for the answer, the launcher's process number,
/// how many seconds it may take to end, and the mark of this attempt: a helper whose mark is no longer the one in the work folder does nothing. The answer is <c>updated</c> or <c>failed:</c> with the step. Whatever fails, the moves made so far are undone
/// in reverse order and the old build is started again. (ARC-DEV-6399)
/// </summary>
internal static class LauncherUpdateScripts
{
    public const string Unix = """
        #!/bin/sh
        # Exchanges a build of Arcanum Steamwoven for a downloaded one; written and started by the game's launcher.
        trap '' HUP
        staging=$1 folder=$2 program=$3 previous=$4 answer=$5 parent=$6 seconds=$7 attempt=$8
        fresh=$staging/new older=$staging/older list=$staging/entries.txt before=$staging/previous.txt
        olds=

        start_build() {
            case "$program" in
                *.app) /usr/bin/open -n "$folder/$program" --args -- --launcher ;;
                *) [ -x "$folder/$program" ] && { "$folder/$program" -- --launcher >/dev/null 2>&1 & } ;;
            esac
        }

        # Puts everything back, by the lists of what was to be moved.
        undo() {
            back=ok
            for entry in "$fresh.moved"/*; do
                [ -e "$entry" ] || continue
                name=${entry##*/}
                [ -e "$fresh/$name" ] || mv "$folder/$name" "$fresh/$name" || back=no
            done
            if [ -n "$olds" ]; then
                while IFS= read -r name; do
                    [ -e "$previous/$name" ] || continue
                    if [ -e "$folder/$name" ]; then back=no; else mv "$previous/$name" "$folder/$name" || back=no; fi
                done < "$list"
            fi
            for entry in "$older"/* "$older"/.[!.]*; do
                [ -e "$entry" ] || continue
                name=${entry##*/}
                [ -e "$previous/$name" ] || mv "$entry" "$previous/$name"
            done
            rmdir "$previous" 2>/dev/null
            [ "$back" = ok ]
        }

        # The answer appears whole or not at all: it is read, and removed, as soon as it is there.
        say() { echo "$1" > "$answer.part" && mv -f "$answer.part" "$answer"; }

        fail() {
            if undo; then say "failed:$1"; else say "failed:$1, and the old build could not be put back; it lies in $previous"; fi
            start_build
            exit 1
        }

        # A launcher that gave up waiting for this helper, or tried again with another one, has taken the mark away.
        current() { [ "$(cat "$staging/attempt" 2>/dev/null)" = "$attempt" ]; }

        current || exit 1
        : > "$staging/began-$attempt"
        tries=$((seconds * 5))
        while kill -0 "$parent" 2>/dev/null; do # the shell's own: a small system has no ps
            tries=$((tries - 1))
            if [ "$tries" -le 0 ]; then say "failed:the launcher did not end"; exit 1; fi
            sleep 0.2
        done
        current || exit 1

        rm -rf "$older" "$fresh.moved"
        mkdir "$fresh.moved" "$older" || fail "work folder"
        mkdir -p "$previous" || fail "previous build"
        # Only the files of the build before go; what the player keeps there stays (its reports, when that build was started again).
        while IFS= read -r name; do
            mv "$previous/$name" "$older/$name" || fail "previous build ($name)"
        done < "$before"
        olds=yes
        while IFS= read -r name; do
            mv "$folder/$name" "$previous/$name" || fail "moving the old build ($name)"
        done < "$list"
        for entry in "$fresh"/* "$fresh"/.[!.]*; do
            [ -e "$entry" ] || continue
            name=${entry##*/}
            [ ! -e "$folder/$name" ] || fail "moving the new build ($name)"
            : > "$fresh.moved/$name"
            mv "$entry" "$folder/$name" || fail "moving the new build ($name)"
        done
        start_build || fail "starting the new build"
        say updated
        rm -rf "$staging"
        exit 0
        """;

    public const string Windows = """
        # Exchanges a build of Arcanum Steamwoven for a downloaded one; written and started by the game's launcher.
        param([string]$Staging, [string]$Folder, [string]$Program, [string]$Previous, [string]$Answer, [int]$Parent, [int]$Seconds, [string]$Attempt)
        $ErrorActionPreference = 'Stop'
        $fresh = [IO.Path]::Combine($Staging, 'new')
        $older = [IO.Path]::Combine($Staging, 'older')
        $list = [IO.Path]::Combine($Staging, 'entries.txt')
        $before = [IO.Path]::Combine($Staging, 'previous.txt')
        $moves = New-Object System.Collections.ArrayList

        # A rename on one disk, tried for a while: a virus scanner may hold a file for a moment.
        function Move-Entry([string]$From, [string]$To, [int]$Tries) {
            for ($try = 1; ; $try++) {
                try { [IO.Directory]::Move($From, $To); return }
                catch { if ($try -ge $Tries) { throw }; Start-Sleep -Milliseconds 250 }
            }
        }
        function Step-Entry([string]$From, [string]$To) {
            Move-Entry $From $To 40
            [void]$moves.Add(@($From, $To))
        }
        # The answer appears whole or not at all: it is read, and removed, as soon as it is there.
        function Write-Answer([string]$Text) {
            [IO.File]::WriteAllText("$Answer.part", $Text)
            [IO.File]::Delete($Answer)
            Move-Entry "$Answer.part" $Answer 40
        }
        # Not Start-Process: it reads brackets in a folder's name as a pattern.
        function Start-Build {
            $start = New-Object System.Diagnostics.ProcessStartInfo
            $start.FileName = [IO.Path]::Combine($Folder, $Program)
            $start.Arguments = '-- --launcher'
            $start.WorkingDirectory = $Folder
            $start.UseShellExecute = $true
            [void][System.Diagnostics.Process]::Start($start)
        }

        # A launcher that gave up waiting for this helper, or tried again with another one, has taken the mark away.
        function Test-Current {
            try { return [IO.File]::ReadAllText([IO.Path]::Combine($Staging, 'attempt')) -eq $Attempt } catch { return $false }
        }

        if (-not (Test-Current)) { exit 1 }
        [IO.File]::WriteAllText([IO.Path]::Combine($Staging, "began-$Attempt"), '')
        $end = [DateTime]::UtcNow.AddSeconds($Seconds)
        while (Get-Process -Id $Parent -ErrorAction SilentlyContinue) {
            if ([DateTime]::UtcNow -ge $end) { Write-Answer 'failed:the launcher did not end'; exit 1 }
            Start-Sleep -Milliseconds 200
        }
        if (-not (Test-Current)) { exit 1 }

        $step = 'work folder'
        try {
            if ([IO.Directory]::Exists($older)) { [IO.Directory]::Delete($older, $true) }
            $step = 'previous build'
            [void][IO.Directory]::CreateDirectory($older)
            [void][IO.Directory]::CreateDirectory($Previous)
            # Only the files of the build before go; what the player keeps there stays (its reports, when that build was started again).
            foreach ($name in [IO.File]::ReadAllLines($before)) {
                $step = "previous build ($name)"
                Step-Entry ([IO.Path]::Combine($Previous, $name)) ([IO.Path]::Combine($older, $name))
            }
            foreach ($name in [IO.File]::ReadAllLines($list)) {
                $step = "moving the old build ($name)"
                Step-Entry ([IO.Path]::Combine($Folder, $name)) ([IO.Path]::Combine($Previous, $name))
            }
            foreach ($entry in [IO.Directory]::GetFileSystemEntries($fresh)) {
                $name = [IO.Path]::GetFileName($entry)
                $step = "moving the new build ($name)"
                Step-Entry $entry ([IO.Path]::Combine($Folder, $name))
            }
            $step = 'starting the new build'
            Start-Build
        }
        catch {
            $reason = "failed:$step, $($_.Exception.Message)"
            for ($at = $moves.Count - 1; $at -ge 0; $at--) {
                try { Move-Entry $moves[$at][1] $moves[$at][0] 40 }
                catch { $reason = "$reason; and the old build could not be put back, it lies in $Previous" }
            }
            try { if ([IO.Directory]::GetFileSystemEntries($Previous).Length -eq 0) { [IO.Directory]::Delete($Previous) } } catch { }
            try { Write-Answer $reason } catch { }
            try { Start-Build } catch { }
            exit 1
        }
        try { Write-Answer 'updated' } catch { }
        try { [IO.Directory]::Delete($Staging, $true) } catch { }
        exit 0
        """;
}
