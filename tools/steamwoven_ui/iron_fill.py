"""ARC-UI-5969: fill a hole in a picture's worn iron with the iron's own texture, so that the place reads as untouched metal.

A smooth fill (`sheet_backdrop.inpaint`) leaves a flat grey ring in a rough surface. Here the hole is laid from its rim inwards with small square patches of the same picture: each patch is the one, of a fixed
number of places drawn with a fixed seed, whose pixels agree best with what is already there, and it is joined along the path of least difference. The patches come only from the pixels `source` allows.
Same inputs give the same bytes. No pixel is in this file.
"""
from __future__ import annotations

import numpy as np
from scipy import ndimage as ndi


def _seam(cost: np.ndarray, known: np.ndarray, feather: float) -> np.ndarray:
    """The new patch's share: 0 deep in the known pixels, 1 in the unknown ones, crossing where old and new differ least."""
    inside = ndi.distance_transform_edt(known)
    limit = 1.0 + 4.0 * np.exp(-cost / (cost.mean() + 1e-6))      # a cheap place lets the new patch reach further over the old one
    return np.clip((limit - inside) / feather + 0.5, 0, 1) * known + (~known)


def fill(image: np.ndarray, hole: np.ndarray, source: np.ndarray, *, half: int = 9, tries: int = 400, seed: int = 5969) -> np.ndarray:
    """`image` (h x w x 3 floats) with the pixels of `hole` replaced by texture taken from the pixels of `source` (both boolean masks; a source pixel in the hole is never used)."""
    size = 2 * half + 1
    usable = ndi.minimum_filter(source & ~hole, size=size, mode="constant", cval=False)
    ys, xs = np.nonzero(usable)
    if len(ys) == 0:
        raise ValueError("no place of the source holds a whole patch")
    if hole[:half].any() or hole[-half:].any() or hole[:, :half].any() or hole[:, -half:].any():
        raise ValueError("the hole lies too near the picture's edge")
    out, rng = image.astype(float).copy(), np.random.default_rng(seed)
    dy, dx = np.mgrid[-half:half + 1, -half:half + 1]
    known, pixels = ~hole, image.astype(np.float32)
    while not known.all():
        # the unknown pixel with the most known pixels round it: the hole closes ring by ring
        share = ndi.uniform_filter(known.astype(float), size=size)
        share[known] = -1
        y, x = np.unravel_index(int(np.argmax(share)), share.shape)
        window = np.s_[y - half:y + half + 1, x - half:x + half + 1]
        have, now = known[window], out[window]
        near = np.hypot(ys - y, xs - x)
        pick = rng.choice(len(ys), size=min(tries, len(ys)), replace=False, p=_weights(near))
        patches = pixels[ys[pick][:, None, None] + dy, xs[pick][:, None, None] + dx]
        best = patches[int(np.argmin((((patches - now.astype(np.float32)) ** 2).sum(-1) * have).sum((1, 2))))]
        share_new = _seam(((best - now) ** 2).sum(-1), have, 2.0)[..., None]
        out[window] = now * (1 - share_new) + best * share_new
        known[window] = True
    return np.where(ndi.binary_dilation(hole, iterations=half)[..., None], out, image)


def _weights(distance: np.ndarray) -> np.ndarray:
    """Places near the hole are drawn more often: the stains of the metal belong to their neighbourhood."""
    w = 1.0 / (40.0 + distance)
    return w / w.sum()
