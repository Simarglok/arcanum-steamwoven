"""ARC-DEV-3775: the .NET SDK folder follows the checkout's own global.json."""
from __future__ import annotations

import os
from pathlib import Path
import plistlib
import subprocess
import sys
import tempfile
import unittest
from unittest import mock

from tools.local_dev import daily, package, run_queue, sdk, smoke

REPO = Path(__file__).resolve().parents[2]


class SdkFolderTests(unittest.TestCase):
    def setUp(self) -> None:
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.home = Path(temporary.name)
        self.old, self.new = self.checkout("old", "8.0.425"), self.checkout("new", "10.0.405")
        self.share = self.home / ".local" / "share"
        self.environment = {"HOME": str(self.home), "PATH": "/usr/bin:/bin"}

    def checkout(self, name: str, version: str) -> Path:
        root = self.home / name
        root.mkdir()
        (root / "global.json").write_text(f'{{"sdk": {{"version": "{version}"}}}}')
        return root

    def install(self, name: str, version: str) -> Path:
        folder = self.share / name
        (folder / "sdk" / version).mkdir(parents=True)
        (folder / "dotnet").write_text("#!/bin/sh\n")
        (folder / "dotnet").chmod(0o755)
        return folder

    def test_an_old_and_a_new_checkout_use_their_own_folders_side_by_side(self) -> None:
        eight, ten = self.install("dotnet", "8.0.425"), self.install("dotnet10", "10.0.405")
        self.assertEqual(sdk.require(self.environment, self.old), eight)
        self.assertEqual(sdk.require(self.environment, self.new), ten)

    def test_a_standard_folder_in_the_environment_does_not_override_the_pin(self) -> None:
        for name in ("dotnet", "dotnet10"):
            environment = {**self.environment, "DOTNET_ROOT": str(self.share / name)}
            self.assertEqual(sdk.folder(environment, self.old), self.share / "dotnet")
            self.assertEqual(sdk.folder(environment, self.new), self.share / "dotnet10")

    def test_a_folder_of_the_callers_own_is_used_as_given(self) -> None:
        own = {**self.environment, "DOTNET_ROOT": "/opt/sdk"}
        self.assertEqual(sdk.folder(own, self.new), Path("/opt/sdk"))

    def test_a_missing_sdk_is_one_line_with_the_install_command(self) -> None:
        eight = self.install("dotnet", "8.0.425")
        for environment in (self.environment, {**self.environment, "DOTNET_ROOT": str(eight)}):
            with self.assertRaises(sdk.SdkError) as raised:
                sdk.require(environment, self.new)
            text = str(raised.exception)
            self.assertNotIn("\n", text)
            self.assertIn(f'--version 10.0.405 --install-dir "{self.share / "dotnet10"}"', text)

    def test_a_folder_without_the_pinned_version_is_missing(self) -> None:
        self.install("dotnet10", "10.0.100")
        self.assertIsNotNone(sdk.problem(self.environment, self.new))

    def test_a_broken_pin_is_an_sdk_error(self) -> None:
        for text in ("", "{}", '{"sdk": {"version": "10.0"}}', '{"sdk": {"version": 10}}'):
            with self.assertRaises(sdk.SdkError):
                sdk.parse_version(text, "global.json")

    def test_the_queue_the_smoke_and_the_package_follow_the_pin(self) -> None:
        folder = sdk.standard_folder(sdk.pinned_version(REPO), self.environment)
        self.assertEqual(run_queue.pinned_sdk(self.environment), folder)
        command = smoke.godot_command("/Godot", self.home, (), self.environment)
        self.assertIn(f"DOTNET_ROOT={folder}", command)
        for version, name in (("8.0.425", "dotnet"), ("10.0.405", "dotnet10")):  # the packaged commit's pin, not this checkout's
            self.assertEqual(package.build_environment(self.environment, "c", "d", version)["DOTNET_ROOT"], str(self.share / name))

    def test_the_nightly_agent_finds_the_pinned_sdk(self) -> None:  # ARC-DEV-3856: launchd gives it HOME and PATH, no DOTNET_ROOT
        version = sdk.pinned_version(REPO)
        self.install("dotnet", "8.0.425")
        mine = self.install(sdk.standard_folder(version, self.environment).name, version)
        given = plistlib.loads(daily.launchd_plist(REPO, {"PATH": "/opt/homebrew/bin:/usr/bin:/bin"}))["EnvironmentVariables"]
        self.assertEqual(sorted(given), ["HOME", "PATH"])
        environment = daily.checks_environment({**given, "HOME": str(self.home)})
        self.assertEqual(sdk.require(environment), mine)
        self.assertEqual(package.build_environment(environment, "c", "d", version)["DOTNET_ROOT"], str(mine))
        self.assertIsNone(run_queue.missing_sdk(["dotnet", "build"], environment))
        self.assertTrue(run_queue.put_sdk_first(environment))
        self.assertEqual((environment["DOTNET_ROOT"], environment["PATH"].split(":")[0]), (str(mine), str(mine)))

    def test_the_queue_refuses_a_dotnet_or_godot_command_without_the_sdk(self) -> None:
        for command in (["dotnet", "build"], ["sh", "-c", "dotnet test"], [str(package.GODOT), "--path", "x"]):
            self.assertIn("install it with", run_queue.missing_sdk(command, self.environment) or "", command)
        self.assertIsNone(run_queue.missing_sdk(["python3", "x.py"], self.environment))
        with mock.patch.dict(os.environ, self.environment, clear=True), mock.patch.object(run_queue, "say") as say:
            self.assertEqual(run_queue.run("dotnet", ["dotnet", "--version"]), run_queue.MISSING_SDK_EXIT)
        self.assertEqual(say.call_count, 1)

    def test_a_nested_run_gets_this_checkouts_sdk_not_its_parents(self) -> None:
        version = sdk.pinned_version(REPO)
        mine = self.install(sdk.standard_folder(version, self.environment).name, version)
        other = self.install("dotnet11", "11.0.100")  # the folder of a parent run whose checkout pins another major version
        inherited = {**self.environment, "DOTNET_ROOT": str(other), "PATH": f"{other}:/usr/bin:/bin"}
        with mock.patch.dict(os.environ, inherited, clear=True), mock.patch.object(run_queue, "nested", return_value=True), \
             mock.patch.object(run_queue, "say"), mock.patch.object(run_queue.subprocess, "call", return_value=0) as call:
            os.environ[run_queue.TICKET_ENV] = "7"
            self.assertEqual(run_queue.run("dotnet", ["dotnet", "--version"]), 0)
        environment = call.call_args.kwargs["env"]
        self.assertEqual(environment["DOTNET_ROOT"], str(mine))
        self.assertEqual(environment["PATH"].split(":")[0], str(mine))
        self.assertEqual(environment[run_queue.TICKET_ENV], "7")

    def test_the_script_prints_the_folder_or_fails_with_the_line(self) -> None:
        script = [sys.executable, "-B", str(REPO / "tools/local_dev/sdk.py")]
        missing = subprocess.run(script, env=self.environment, capture_output=True, text=True)
        self.assertEqual((missing.returncode, missing.stdout, missing.stderr.count("\n")), (1, "", 1))
        version = sdk.pinned_version(REPO)
        folder = self.install(sdk.standard_folder(version, self.environment).name, version)
        found = subprocess.run(script, env=self.environment, capture_output=True, text=True)
        self.assertEqual((found.returncode, found.stdout.strip()), (0, str(folder)))


if __name__ == "__main__":
    unittest.main()
