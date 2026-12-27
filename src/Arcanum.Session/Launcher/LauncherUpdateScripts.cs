namespace Arcanum.Session.Launcher;

/// <summary>
/// The helper that exchanges the builds after the launcher has ended, once for each shell; both do the same steps with the same arguments: the work
/// folder, the folder of the build, the program's name, the folder of the previous build, the file for the answer, the launcher's process number and
/// how many seconds it may take to end. The answer is <c>updated</c> or <c>failed:</c> with the step. Whatever fails, the moves made so far are undone
/// in reverse order and the old build is started again. (ARC-DEV-6399)
/// </summary>
internal static class LauncherUpdateScripts
{
    public const string Unix = """
        #!/bin/sh
        # Exchanges a build of Arcanum Steamwoven for a downloaded one; written and started by the game's launcher.
        trap '' HUP
        staging=$1 folder=$2 program=$3 previous=$4 answer=$5 parent=$6 seconds=$7
        fresh=$staging/new older=$staging/older list=$staging/entries.txt
        olds= news= rotated= made=

        start_build() {
            case "$program" in
                *.app) /usr/bin/open -n "$folder/$program" --args -- --launcher ;;
                *) [ -x "$folder/$program" ] && { "$folder/$program" -- --launcher >/dev/null 2>&1 & } ;;
            esac
        }

        # Puts everything back; the counters say how far each step came.
        undo() {
            back=ok
            for entry in "$fresh.moved"/*; do
                [ -e "$entry" ] || continue
                name=${entry##*/}
                [ -e "$fresh/$name" ] || mv "$folder/$name" "$fresh/$name" || back=no
            done
            for entry in "$previous"/* "$previous"/.[!.]*; do
                [ -n "$olds" ] || break
                [ -e "$entry" ] || [ -L "$entry" ] || continue
                name=${entry##*/}
                if [ -e "$folder/$name" ]; then back=no; else mv "$entry" "$folder/$name" || back=no; fi
            done
            [ -n "$made" ] && rmdir "$previous" 2>/dev/null
            [ -n "$rotated" ] && [ ! -e "$previous" ] && mv "$older" "$previous"
            [ "$back" = ok ]
        }

        fail() {
            if undo; then echo "failed:$1" > "$answer"; else echo "failed:$1, and the old build could not be put back; it lies in $previous" > "$answer"; fi
            start_build
            exit 1
        }

        [ -f "$list" ] || exit 1
        : > "$staging/began"
        tries=$((seconds * 5))
        while kill -0 "$parent" 2>/dev/null; do
            tries=$((tries - 1))
            if [ "$tries" -le 0 ]; then echo "failed:the launcher did not end" > "$answer"; exit 1; fi
            sleep 0.2
        done
        [ -f "$list" ] || exit 1

        rm -rf "$older" "$fresh.moved"
        mkdir "$fresh.moved" || fail "work folder"
        if [ -e "$previous" ]; then mv "$previous" "$older" || fail "previous build"; rotated=yes; fi
        mkdir "$previous" || fail "previous build"
        made=yes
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
        echo updated > "$answer"
        rm -rf "$staging"
        exit 0
        """;

    public const string Windows = """
        # Exchanges a build of Arcanum Steamwoven for a downloaded one; written and started by the game's launcher.
        param([string]$Staging, [string]$Folder, [string]$Program, [string]$Previous, [string]$Answer, [int]$Parent, [int]$Seconds)
        $ErrorActionPreference = 'Stop'
        $fresh = [IO.Path]::Combine($Staging, 'new')
        $older = [IO.Path]::Combine($Staging, 'older')
        $list = [IO.Path]::Combine($Staging, 'entries.txt')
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
        function Write-Answer([string]$Text) { [IO.File]::WriteAllText($Answer, $Text) }
        function Start-Build { Start-Process -FilePath ([IO.Path]::Combine($Folder, $Program)) -ArgumentList '--', '--launcher' -WorkingDirectory $Folder }

        if (-not [IO.File]::Exists($list)) { exit 1 }
        [IO.File]::WriteAllText([IO.Path]::Combine($Staging, 'began'), '')
        $end = [DateTime]::UtcNow.AddSeconds($Seconds)
        while (Get-Process -Id $Parent -ErrorAction SilentlyContinue) {
            if ([DateTime]::UtcNow -ge $end) { Write-Answer 'failed:the launcher did not end'; exit 1 }
            Start-Sleep -Milliseconds 200
        }
        if (-not [IO.File]::Exists($list)) { exit 1 }

        $step = 'work folder'
        try {
            if ([IO.Directory]::Exists($older)) { [IO.Directory]::Delete($older, $true) }
            $step = 'previous build'
            if ([IO.Directory]::Exists($Previous)) { Step-Entry $Previous $older }
            [void][IO.Directory]::CreateDirectory($Previous)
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
                # The previous folder made above is empty by now and in the way of the older one.
                if ($moves[$at][0] -eq $Previous) { try { [IO.Directory]::Delete($Previous) } catch { } }
                try { Move-Entry $moves[$at][1] $moves[$at][0] 40 }
                catch { $reason = "$reason; and the old build could not be put back, it lies in $Previous" }
            }
            try { if ([IO.Directory]::GetFileSystemEntries($Previous).Length -eq 0) { [IO.Directory]::Delete($Previous) } } catch { }
            Write-Answer $reason
            try { Start-Build } catch { }
            exit 1
        }
        try { Write-Answer 'updated' } catch { }
        try { [IO.Directory]::Delete($Staging, $true) } catch { }
        exit 0
        """;
}
