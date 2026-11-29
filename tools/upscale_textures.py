#!/usr/bin/env python3
"""Upscale Rise and Swine textures (RGBA PNG atlases) with a 4x SR model.

The output keeps the exact layout of the input (sprite UVs are normalised, so
the game picks up a larger atlas without any data changes):

  1. Fill fully transparent pixels with the colour of the nearest visible pixel
     ("alpha bleed"), so the model never sees the black/grey behind sprites
     and does not paint dark halos around outlines.
  2. Run the model on RGB, and on alpha (as a grey image), in overlapping tiles.
  3. Downscale the 4x result to the requested factor with Lanczos, which also
     averages away residual model noise.

Usage: python3 tools/upscale_textures.py MODEL INPUT.png OUTPUT.png [--scale 2] [--tile 256]
Needs: pip install torch spandrel spandrel_extra_arches pillow numpy scipy
Runs on CUDA, Apple Silicon (MPS) or CPU, whichever is available.
"""
import argparse
import sys

import numpy as np
import torch
from PIL import Image
from scipy import ndimage
import spandrel


def pick_device():
    if torch.cuda.is_available():
        return torch.device("cuda")
    if getattr(torch.backends, "mps", None) and torch.backends.mps.is_available():
        return torch.device("mps")
    return torch.device("cpu")


def alpha_bleed(rgb, alpha):
    """Copy the colour of the nearest visible pixel into transparent pixels."""
    hidden = alpha == 0
    if not hidden.any() or hidden.all():
        return rgb
    _, (iy, ix) = ndimage.distance_transform_edt(hidden, return_indices=True)
    return rgb[iy, ix]


@torch.inference_mode()
def run_tiled(model, img, tile, overlap, device, half):
    """img: HxWx3 float32 in [0,1]. Returns (4H)x(4W)x3."""
    scale = model.scale
    h, w, _ = img.shape
    out = np.zeros((h * scale, w * scale, 3), np.float32)
    weight = np.zeros((h * scale, w * scale, 1), np.float32)
    step = tile - 2 * overlap
    ys = list(range(0, max(h - tile, 0) + 1, step)) or [0]
    xs = list(range(0, max(w - tile, 0) + 1, step)) or [0]
    if ys[-1] + tile < h:
        ys.append(h - tile)
    if xs[-1] + tile < w:
        xs.append(w - tile)
    # Feathered blending window so tile seams never show.
    th, tw = min(tile, h), min(tile, w)
    ramp = lambda n: np.minimum(np.minimum(np.arange(n) + 1, n - np.arange(n)), overlap * scale).astype(np.float32)
    window = (ramp(th * scale)[:, None] * ramp(tw * scale)[None, :])[..., None]
    total = len(ys) * len(xs)
    done = 0
    for y in ys:
        for x in xs:
            patch = img[y:y + th, x:x + tw]
            t = torch.from_numpy(patch).permute(2, 0, 1)[None].to(device)
            if half:
                t = t.half()
            r = model(t).float().clamp(0, 1)[0].permute(1, 2, 0).cpu().numpy()
            sy, sx = y * scale, x * scale
            out[sy:sy + th * scale, sx:sx + tw * scale] += r * window
            weight[sy:sy + th * scale, sx:sx + tw * scale] += window
            done += 1
            print(f"\r  tile {done}/{total}", end="", file=sys.stderr, flush=True)
    print(file=sys.stderr)
    return out / np.maximum(weight, 1e-8)


def upscale(model, image, scale, tile, overlap, device, half):
    rgba = np.asarray(image.convert("RGBA")).astype(np.float32) / 255.0
    rgb, alpha = rgba[..., :3], rgba[..., 3]
    has_alpha = (alpha < 1).any()
    if has_alpha:
        rgb = alpha_bleed(rgb, alpha)
    big_rgb = run_tiled(model, np.ascontiguousarray(rgb), tile, overlap, device, half)
    w, h = image.size
    size = (round(w * scale), round(h * scale))
    out_rgb = Image.fromarray((big_rgb * 255 + 0.5).astype(np.uint8), "RGB")
    if out_rgb.size != size:
        out_rgb = out_rgb.resize(size, Image.LANCZOS)
    if not has_alpha:
        return out_rgb
    a3 = np.repeat(alpha[..., None], 3, axis=2)
    big_a = run_tiled(model, np.ascontiguousarray(a3), tile, overlap, device, half).mean(axis=2)
    out_a = Image.fromarray((big_a * 255 + 0.5).astype(np.uint8), "L")
    if out_a.size != size:
        out_a = out_a.resize(size, Image.LANCZOS)
    out_rgb.putalpha(out_a)
    return out_rgb


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("model")
    p.add_argument("input")
    p.add_argument("output")
    p.add_argument("--scale", type=float, default=2.0, help="final factor (default 2)")
    p.add_argument("--tile", type=int, default=256, help="input tile size; lower it if you run out of memory")
    p.add_argument("--overlap", type=int, default=16)
    p.add_argument("--fp16", action="store_true", help="half precision on CUDA (faster, less memory)")
    args = p.parse_args()

    device = pick_device()
    model = spandrel.ModelLoader().load_from_file(args.model).eval().to(device)
    half = args.fp16 and device.type == "cuda"
    if half:
        model = model.half()
    print(f"{args.input}: {model.architecture.name} x{model.scale} on {device}", file=sys.stderr)
    image = Image.open(args.input)
    result = upscale(model, image, args.scale, args.tile, args.overlap, device, half)
    result.save(args.output, optimize=True)


if __name__ == "__main__":
    main()
