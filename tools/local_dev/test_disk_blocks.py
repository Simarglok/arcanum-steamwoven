"""ARC-DEV-6953: what deleting a folder frees, on real APFS clones of synthetic files."""
from __future__ import annotations

import os
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest import mock

from tools.local_dev import disk_blocks

SIZE = 1 << 20


class DiskBlocksTests(unittest.TestCase):
    def setUp(self) -> None:
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.base = Path(temp.name).resolve()
        self.assertEqual("apfs", disk_blocks.filesystem(str(self.base)))

    def put(self, rel: str) -> Path:
        path = self.base / rel
        path.parent.mkdir(parents=True, exist_ok=True)
        with path.open("wb") as handle:
            handle.write(os.urandom(SIZE))
            handle.flush()
            os.fsync(handle.fileno())
        return path

    def clone(self, source: Path, rel: str) -> Path:
        path = self.base / rel
        path.parent.mkdir(parents=True, exist_ok=True)
        subprocess.run(["cp", "-c", source, path], check=True)
        return path

    def freed(self, *names: str, roots: tuple[str, ...] = (".",)) -> list[int | None]:
        found = disk_blocks.scan([self.base / root for root in roots])
        answers = disk_blocks.freed(found, {name: [self.base / name] for name in names})
        return [answers[name] for name in names]

    def test_a_clone_in_another_folder_holds_the_space_and_one_in_the_same_folder_does_not(self) -> None:
        first = self.put("kit/one")
        self.clone(first, "copy/one")
        twice = self.put("own/two")
        self.clone(twice, "own/three")
        self.assertEqual([0, 0, SIZE, 2 * SIZE], self.freed("kit", "copy", "own", "."))
        self.assertEqual(2 * SIZE, disk_blocks.taken(disk_blocks.scan([self.base])))

    def test_two_folders_deleted_together_free_their_shared_blocks(self) -> None:
        self.clone(self.put("kit/one"), "copy/one")
        found = disk_blocks.scan([self.base])
        self.assertEqual({"both": SIZE, "one": 0}, disk_blocks.freed(found, {"both": [self.base / "kit", self.base / "copy"], "one": [self.base / "kit"]}))

    def test_a_clone_and_a_hard_link_outside_the_scan_are_noticed(self) -> None:
        self.clone(self.put("kit/one"), "elsewhere/one")
        linked = self.put("linked/one")
        os.link(linked, self.base / "elsewhere/two")
        os.link(linked, self.base / "linked/again")
        self.assertEqual([0, 0], self.freed("kit", "linked", roots=("kit", "linked")))
        os.unlink(self.base / "elsewhere/two")
        os.unlink(self.base / "elsewhere/one")
        self.assertEqual([SIZE, SIZE], self.freed("kit", "linked", roots=("kit", "linked")))

    def test_a_clone_that_was_changed_in_part_counts_as_shared(self) -> None:
        changed = self.clone(self.put("kit/one"), "copy/one")
        with changed.open("r+b") as handle:
            handle.seek(SIZE // 2)
            handle.write(b"z" * 65536)
            handle.flush()
            os.fsync(handle.fileno())
        self.assertEqual([0, 0], self.freed("kit", "copy"))

    def test_a_clone_whose_first_block_was_changed_counts_as_not_shared(self) -> None:
        changed = self.clone(self.put("kit/one"), "copy/one")
        with changed.open("r+b") as handle:
            handle.write(b"z" * 4096)
            handle.flush()
            os.fsync(handle.fileno())
        self.assertEqual([SIZE, SIZE], self.freed("kit", "copy"))  # too much: the limit the report and the page name

    def test_a_file_that_does_not_show_its_block_counts_as_not_shared_and_is_told(self) -> None:
        self.put("kit/one")
        with mock.patch.object(disk_blocks, "first_block", return_value=None):
            found = disk_blocks.scan([self.base])
        self.assertEqual((1, SIZE), (found.unclear, disk_blocks.taken(found)))

    def test_off_apfs_nobody_knows(self) -> None:
        self.put("kit/one")
        with mock.patch.object(disk_blocks, "filesystem", return_value="hfs"):
            self.assertEqual([None], self.freed("kit"))
            self.assertIsNone(disk_blocks.taken(disk_blocks.scan([self.base])))
        with mock.patch.object(disk_blocks.sys, "platform", "linux"):
            self.assertEqual("", disk_blocks.filesystem(str(self.base)))

    def test_roots_inside_each_other_and_links_count_once(self) -> None:
        self.put("kit/inner/one")
        (self.base / "link").symlink_to(self.base / "kit")
        (self.base / "kit/below").symlink_to(self.base)  # a link below a root is not followed
        found = disk_blocks.scan([self.base / "kit", self.base / "kit/inner", self.base / "link", self.base / "missing"])
        self.assertEqual((1, 0), (len(found.files), found.unreadable))
        self.assertEqual({"link": SIZE}, disk_blocks.freed(found, {"link": [self.base / "link"]}))

    def test_an_unreadable_folder_is_counted(self) -> None:
        closed = self.put("kit/closed/one").parent
        closed.chmod(0)
        self.addCleanup(closed.chmod, 0o700)
        self.assertEqual(1, disk_blocks.scan([self.base]).unreadable)


if __name__ == "__main__":
    unittest.main()
