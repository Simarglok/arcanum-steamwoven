#!/usr/bin/env python3
"""ARC-DEV-3775: the .NET SDK folder of a checkout, chosen by the major version its own global.json pins.

Each major version has a folder of its own, because Godot starts the newest runtime it finds in DOTNET_ROOT: SDK 10 beside SDK 8
would move every .NET 8 checkout to runtime 10. So a checkout that pins 8 and one that pins 10 run at the same time.
Standard library only; `python3 -B tools/local_dev/sdk.py` prints the folder for a shell script (docs/workflow/toolchain.md)."""

from __future__ import annotations

import json
import os
from pathlib import Path
import re
import sys
from typing import Mapping

ROOT = Path(__file__).resolve().parents[2]
SHARE = Path(".local") / "share"
FIRST_FOLDER_MAJOR = 8  # .NET 8 keeps the folder without a number: every older checkout uses it
STANDARD = re.compile(r"dotnet\d*")


class SdkError(ValueError):
    """The pinned SDK cannot be used; the message is one line that says what to do."""


def pinned_version(root: Path = ROOT) -> str:
    """The exact SDK version of the checkout's global.json."""
    path = root / "global.json"
    try:
        text = path.read_text(encoding="utf-8")
    except OSError as error:
        raise SdkError(f"no SDK version in {path}: {error}") from error
    return parse_version(text, str(path))


def parse_version(text: str, path: str) -> str:
    """The SDK version in the text of a global.json; `path` names it in an error."""
    try:
        version = json.loads(text)["sdk"]["version"]
    except (ValueError, KeyError, TypeError) as error:
        raise SdkError(f"no SDK version in {path}: {error}") from error
    if not isinstance(version, str) or not re.fullmatch(r"\d+\.\d+\.\d+", version):
        raise SdkError(f"the SDK version in {path} is not N.N.N: {version!r}")
    return version


def standard_folder(version: str, environment: Mapping[str, str] | None = None) -> Path:
    """~/.local/share/dotnet for .NET 8, ~/.local/share/dotnetN for a later major version N."""
    major = int(version.split(".")[0])
    home = (os.environ if environment is None else environment).get("HOME") or str(Path.home())
    return Path(home) / SHARE / ("dotnet" if major == FIRST_FOLDER_MAJOR else f"dotnet{major}")


def folder(environment: Mapping[str, str] | None = None, root: Path = ROOT, version: str | None = None) -> Path:
    """The SDK folder of the checkout `root` (or of `version`, for a commit that is not checked out). A DOTNET_ROOT of the caller's own is used as given; one that names a standard
    folder is not a choice (a shell or a parent run of another checkout set it), so the pin decides."""
    environment = os.environ if environment is None else environment
    standard = standard_folder(version or pinned_version(root), environment)
    given = environment.get("DOTNET_ROOT")
    if given and not (Path(given).parent == standard.parent and STANDARD.fullmatch(Path(given).name)):
        return Path(given)
    return standard


def problem(environment: Mapping[str, str] | None = None, root: Path = ROOT, version: str | None = None) -> str | None:
    """One line that says how to install the pinned SDK when its folder does not hold it, else None. Of a caller's own
    DOTNET_ROOT only the executable is checked."""
    version = version or pinned_version(root)
    found = folder(environment, root, version)
    if os.access(found / "dotnet", os.X_OK) and (found != standard_folder(version, environment) or (found / "sdk" / version).is_dir()):
        return None
    return (f"the .NET SDK {version} is not in {found}; install it with: curl -fsSL https://dot.net/v1/dotnet-install.sh | "
            f"bash -s -- --version {version} --install-dir \"{found}\" --no-path")


def require(environment: Mapping[str, str] | None = None, root: Path = ROOT, version: str | None = None) -> Path:
    """The SDK folder, or SdkError with the install line."""
    message = problem(environment, root, version)
    if message is not None:
        raise SdkError(message)
    return folder(environment, root, version)


def main() -> int:
    """`sdk.py` prints the folder of the pinned SDK, `sdk.py --version` the pinned version."""
    try:
        print(pinned_version() if sys.argv[1:] == ["--version"] else require())
    except SdkError as error:
        print(f"sdk: {error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
