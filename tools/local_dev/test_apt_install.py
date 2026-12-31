"""ARC-DEV-6662: the limits, the change of the mirror and the refusals of apt_install.py, without apt."""
from __future__ import annotations

import contextlib
import io
from pathlib import Path
import re
import tempfile
import unittest

from tools.local_dev import apt_install

LIST = "http://azure.archive.ubuntu.com/ubuntu/\tpriority:1\nhttps://archive.ubuntu.com/ubuntu/\tpriority:2\n"
WORKFLOW = Path(__file__).resolve().parents[2] / ".github" / "workflows" / "tests.yml"


class AptInstallTests(unittest.TestCase):
    def install(self, slow_downloads: int = 0, update: float = 5, unpack: int = 0, programs: tuple[str, ...] = ("ffmpeg", "ffprobe")) -> int:
        """Runs it with a clock of its own; the first `slow_downloads` package downloads last until their limit."""
        self.now, self.lists, self.commands = 0.0, [], []
        left = slow_downloads

        def call(command, seconds, text):
            nonlocal left
            self.commands.append(command)
            if command[0] == "tee":
                mirrors.write_text(text)
                return 0
            if "--no-download" in command:
                return unpack
            if "--download-only" in command:
                self.lists.append(mirrors.read_text())
                left -= 1
                spent = seconds if left >= 0 else 10
            else:
                spent = min(update, seconds)
            self.now += spent
            return 124 if spent == seconds else 0

        with tempfile.TemporaryDirectory() as folder, contextlib.redirect_stdout(io.StringIO()) as self.out:
            mirrors = Path(folder) / "mirrors.txt"
            mirrors.write_text(LIST)
            return apt_install.install("ffmpeg", call, mirrors, lambda: self.now, lambda name: name if name in programs else None)

    def test_an_ordinary_download_is_not_repeated_and_leaves_the_mirrors(self) -> None:
        self.assertEqual(self.install(), 0)
        self.assertEqual(self.lists, [LIST])
        self.assertEqual(self.now, 15)

    def test_a_slow_download_is_tried_again_without_the_first_mirror_and_then_with_it(self) -> None:
        self.assertEqual(self.install(slow_downloads=1), 0)
        self.assertEqual(self.lists, [LIST, LIST.splitlines(True)[1]])
        self.assertEqual(self.install(slow_downloads=2), 0)
        self.assertEqual(self.lists, [LIST, LIST.splitlines(True)[1], LIST])

    def test_it_fails_within_its_limits_and_unpacks_nothing(self) -> None:
        for slow, update in ((9, 5), (0, 1000)):  # the packages, and already the index
            self.assertEqual(self.install(slow_downloads=slow, update=update), 1)
            self.assertEqual(self.now, sum(seconds for seconds, _ in apt_install.TRIES))
            self.assertFalse([command for command in self.commands if "--no-download" in command])

    def test_a_failed_unpacking_and_a_missing_program_fail(self) -> None:
        self.assertEqual(self.install(unpack=100), 1)
        self.assertEqual(self.install(programs=("ffmpeg",)), 1)
        self.assertIn("without ffprobe", self.out.getvalue())

    def test_the_first_mirror_is_left_out_whatever_its_name_and_place(self) -> None:
        second = LIST.splitlines(True)[1]
        ec2 = "http://us-west-2.ec2.archive.ubuntu.com/ubuntu/\tpriority:1\n"
        self.assertEqual(apt_install.without_first(ec2 + second), second)
        self.assertEqual(apt_install.without_first(second + ec2), second)

    def test_a_list_with_only_one_mirror_stays(self) -> None:
        only = "# mirrors\n" + LIST.splitlines(True)[0]
        self.assertEqual(apt_install.without_first(only), only)

    def test_every_installation_of_the_workflow_uses_it_with_a_limit_above_its_own(self) -> None:
        text = WORKFLOW.read_text(encoding="utf-8")
        steps = re.findall(r"- name: Install (?:FFmpeg|ImageMagick)\n        timeout-minutes: (\d+)\n        run: python3 -B tools/local_dev/apt_install\.py --package (\w+)\n", text)
        self.assertEqual([package for _, package in steps], ["ffmpeg", "imagemagick", "imagemagick"])
        own = sum(seconds for seconds, _ in apt_install.TRIES) + apt_install.UNPACK_SECONDS
        for minutes, _ in steps:
            self.assertTrue(own < int(minutes) * 60 <= 7 * 60, (own, minutes))


if __name__ == "__main__":
    unittest.main()
