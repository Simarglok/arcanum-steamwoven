"""The encoder of the HD's small form: PNG to WebP with `cwebp`, each result compared with its source (docs/workflow/hd-pack.md, "The small form").

Started by `small_form.py` in the locked numpy/Pillow venv, never by hand: `small_encode.py JOBS.json`. The file names the folder for the results, the
arguments of `cwebp`, the limit, and the pictures: `[PNG path, its SHA-256, lossy allowed, scale of the comparison]`. One line of JSON goes to stdout for
each picture, in their order; the first picture that fails ends the run. (ARC-DEV-7069)
"""
from __future__ import annotations

from concurrent.futures import ProcessPoolExecutor
import hashlib
import io
import json
import os
from pathlib import Path
import subprocess
import sys

import numpy as np
from PIL import Image

BLOCK = 8


def encode(tool: str, arguments: list[str], png: bytes) -> bytes:
    done = subprocess.run([tool, "-quiet", *arguments, "-o", "-", "--", "-"], input=png, capture_output=True)
    if done.returncode or done.stdout[:4] != b"RIFF":
        raise ValueError(f"cwebp failed ({done.stderr.decode(errors='replace').strip()[:200]})")
    return done.stdout


def pixels(data: bytes) -> np.ndarray:
    with Image.open(io.BytesIO(data)) as image:
        if image.mode not in ("RGBA", "RGB"):
            raise ValueError(f"a picture of mode {image.mode}")
        return np.asarray(image.convert("RGBA"))


def worst_block(source: np.ndarray, other: np.ndarray, scale: float) -> float:
    """The largest mean difference (0..255, over the three colours) of any 8 x 8 window after both pictures, whose alpha is the same, are reduced to `scale`.
    The difference of two reduced pictures is the reduced difference. The game draws some pictures premultiplied and some in straight alpha, so the larger of both counts."""
    size = tuple(max(1, round(side * scale)) for side in source.shape[1::-1])

    def reduced(values: np.ndarray) -> np.ndarray:
        return np.stack([np.asarray(Image.fromarray(values[..., i]).resize(size, Image.Resampling.BOX)) for i in range(values.shape[2])], 2)
    alpha = source[..., 3:].astype(np.float32) / 255
    change = source[..., :3].astype(np.float32) - other[..., :3]
    worst = 0.0
    for seen in (reduced(change * alpha), reduced(change) * reduced(alpha)):
        flat = np.abs(seen).mean(2, dtype=np.float64)
        rows, columns = (min(BLOCK, side) for side in flat.shape)
        sums = np.pad(flat.cumsum(0).cumsum(1), ((1, 0), (1, 0)))
        windows = sums[rows:, columns:] - sums[:-rows, columns:] - sums[rows:, :-columns] + sums[:-rows, :-columns]
        worst = max(worst, float(windows.max()) / (rows * columns))
    return worst


def one(job: tuple) -> dict:
    (path, digest, lossy_allowed, scale), plan = job
    try:
        png = Path(path).read_bytes()
        if hashlib.sha256(png).hexdigest() != digest:
            raise ValueError("not the file its manifest names")
        source = pixels(png)
        best = encode(plan["tool"], plan["lossless"], png)
        if not np.array_equal(pixels(best), source):
            raise ValueError("the lossless WebP has other pixels than the PNG")
        row = {"kind": "lossless", "sourceBytes": len(png), "losslessBytes": len(best), "size": [source.shape[1], source.shape[0]]}
        if lossy_allowed:
            lossy = encode(plan["tool"], plan["lossy"], png)
            other = pixels(lossy)
            error = worst_block(source, other, scale) if other.shape == source.shape and np.array_equal(other[..., 3], source[..., 3]) else 255.0
            row.update(error=round(error, 3), lossyBytes=len(lossy))
            if error <= plan["limit"] and len(lossy) < len(best):
                best, row["kind"] = lossy, "lossy"
        row.update(file=hashlib.sha256(best).hexdigest(), bytes=len(best))
        target = Path(plan["out"]) / row["file"][:2] / f"{row['file']}.webp"
        target.parent.mkdir(exist_ok=True)
        fresh = target.with_name(f".{target.name}.{os.getpid()}.tmp")
        fresh.write_bytes(best)
        os.replace(fresh, target)
    except (OSError, ValueError) as error:  # without the folder: its path names the user
        raise ValueError(f"{Path(path).name}: {error.strerror if isinstance(error, OSError) and error.strerror else error}") from None
    return row


def main() -> int:
    plan = json.loads(Path(sys.argv[1]).read_bytes())
    jobs = plan.pop("jobs")
    os.nice(5)
    with ProcessPoolExecutor(max(1, (os.cpu_count() or 4) - 4)) as pool:
        try:
            for row in pool.map(one, [(job, plan) for job in jobs], chunksize=4):
                print(json.dumps(row, separators=(",", ":")), flush=True)
        except ValueError as error:
            pool.shutdown(cancel_futures=True)
            print(error, file=sys.stderr)
            return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
