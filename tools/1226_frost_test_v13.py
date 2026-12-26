"""Check the glass seam in a 1280 x 720 Home capture. Requires NumPy and Pillow."""
from pathlib import Path
import sys
import numpy as np
from PIL import Image


def edge_profile(rgb, k=3, lo=8, hi=20):
    """Measure the brightness step near the old 14 px boundary, excluding the outer rim."""
    y = np.asarray(rgb, np.float64)[..., :3] @ [0.2126, 0.7152, 0.0722]
    c = np.median(y, axis=0)
    c = np.convolve(np.pad(c, k, "edge"), np.ones(2*k+1)/(2*k+1), "valid")
    d = np.abs(np.diff(c))
    x = (c.size - 1) - (np.arange(d.size) + 0.5)
    m = (x >= lo) & (x <= hi)
    span = np.percentile(c[-4:], 90) - np.percentile(c[:4], 10)
    if not m.any() or span < 2:
        raise ValueError("Need a wider sample with visible contrast")
    r = (c - c[:4].min()) / span
    return float(d[m].max()), float(d[m].max()/span), int(np.count_nonzero((r > .1) & (r < .9)))


def check(file):
    with Image.open(file) as im:
        if im.size != (1280, 720):
            raise ValueError("Expected a 1280 x 720 Home capture")
        # Avoid the favorite button and navigation controls.
        step, ratio, width = edge_profile(np.asarray(im.convert("RGB"))[200:400, 1164:1235])
    print(f"{file.name}: max step {step:.2f}, normalized {ratio:.3f}, 10-90% width {width}px")
    return ratio <= .08 and width >= 8


if __name__ == "__main__":
    paths = [Path(f) for f in sys.argv[1:]] or [Path(__file__).resolve().parents[1]/"assets"/"1226_Home_v13.png"]
    results = [check(f) for f in paths]
    sys.exit(0 if results[-1] else 1)
