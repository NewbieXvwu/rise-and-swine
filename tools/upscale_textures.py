#!/usr/bin/env python3
"""Upscale Rise and Swine textures (RGBA PNG atlases) with a 4x SR model.

The output keeps the exact layout of the input (sprite UVs are normalised, so
the game picks up a larger atlas without any data changes). Per texture:

  1. Undo two artefacts of how the textures were extracted:
     - ARGB4444 textures were widened with v << 4, so every channel is a
       multiple of 16 and "opaque" is 240. Map v -> v / 16 * 17 (240 -> 255).
     - Some atlases store premultiplied colour (anti-aliased edges are dark).
       Detected from the edges and converted to straight alpha.
  2. Matte against black and against white and run the model on both. Alpha
     is solved from the difference (white - black = 1 - alpha), so colour and
     alpha come from the same pixels and cannot disagree at the edges. An
     alpha channel upscaled on its own gets the model's edge sharpening at a
     slightly different place than the colour, which shows up as a dark line.
  3. Optionally downscale with Lanczos (--scale below the model's factor).
  4. Fill fully transparent pixels with the nearest visible colour, so that
     bilinear and mipmap sampling never pull in black.

Usage: python3 tools/upscale_textures.py MODEL INPUT.png OUTPUT.png [--scale 4]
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


def fix_4444(rgba_u8):
    """Channels that are all multiples of 16 came from ARGB4444 via v << 4."""
    if (rgba_u8 % 16 == 0).all() and rgba_u8.max() <= 240:
        return (rgba_u8 // 16) * 17, True
    return rgba_u8, False


def looks_premultiplied(rgb, alpha):
    """Compare thin anti-aliased edges with the nearest opaque colour."""
    opaque = alpha >= 0.99
    if not opaque.any() or not (alpha == 0).any():
        return False
    dist, (iy, ix) = ndimage.distance_transform_edt(~opaque, return_indices=True)
    near_empty = ndimage.binary_dilation(alpha == 0, iterations=2)
    edge = (alpha > 0.1) & (alpha < 0.7) & (dist <= 1.5) & near_empty
    if edge.sum() < 200:
        return False
    neighbour = rgb[iy, ix][edge]
    straight_err = np.abs(rgb[edge] - neighbour).mean()
    premult_err = np.abs(rgb[edge] / alpha[edge, None] - neighbour).mean()
    return premult_err < 0.5 * straight_err


def bleed(rgb, alpha):
    """Copy the colour of the nearest visible pixel into transparent pixels."""
    hidden = alpha <= 0
    if not hidden.any() or hidden.all():
        return rgb
    _, (iy, ix) = ndimage.distance_transform_edt(hidden, return_indices=True)
    return rgb[iy, ix]


@torch.inference_mode()
def run_tiled(model, img, tile, overlap, device, half):
    """img: HxWx3 float32 in [0,1]. Returns (sH)x(sW)x3 for model scale s."""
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
            t = torch.from_numpy(np.ascontiguousarray(patch)).permute(2, 0, 1)[None].to(device)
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


def resize_float(img, size):
    """Lanczos resize of an HxWxC float image, channel by channel."""
    chans = [np.asarray(Image.fromarray(img[..., c], "F").resize(size, Image.LANCZOS)) for c in range(img.shape[2])]
    return np.stack(chans, axis=2)


def upscale(model, image, scale, tile, overlap, device, half, log=print):
    rgba = np.asarray(image.convert("RGBA"))
    rgba, was_4444 = fix_4444(rgba)
    rgba = rgba.astype(np.float32) / 255.0
    rgb, alpha = rgba[..., :3], rgba[..., 3]
    premultiplied = looks_premultiplied(rgb, alpha)
    if premultiplied:
        rgb = np.where(alpha[..., None] > 0, rgb / np.maximum(alpha[..., None], 1e-6), 0).clip(0, 1)
    log(f"  ARGB4444 fixed: {was_4444}, premultiplied: {premultiplied}")

    w, h = image.size
    size = (round(w * scale), round(h * scale))
    if (alpha >= 1).all():
        big = run_tiled(model, rgb, tile, overlap, device, half)
        if big.shape[1] != size[0] or big.shape[0] != size[1]:
            big = resize_float(big, size)
        return Image.fromarray((big.clip(0, 1) * 255 + 0.5).astype(np.uint8), "RGB"), was_4444, premultiplied

    a = alpha[..., None]
    on_black = run_tiled(model, rgb * a, tile, overlap, device, half)
    on_white = run_tiled(model, rgb * a + (1 - a), tile, overlap, device, half)
    if on_black.shape[1] != size[0] or on_black.shape[0] != size[1]:
        on_black = resize_float(on_black, size)
        on_white = resize_float(on_white, size)
    big_a = (1 - (on_white - on_black).mean(axis=2)).clip(0, 1)
    big_a[big_a < 1.5 / 255] = 0
    big_rgb = np.where(big_a[..., None] > 0, on_black / np.maximum(big_a[..., None], 1e-6), 0).clip(0, 1)
    big_rgb = bleed(big_rgb, big_a)
    out = np.dstack([big_rgb, big_a])
    return Image.fromarray((out * 255 + 0.5).astype(np.uint8), "RGBA"), was_4444, premultiplied


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("model")
    p.add_argument("input")
    p.add_argument("output")
    p.add_argument("--scale", type=float, default=4.0, help="final factor (default 4, the model's own)")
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
    result, _, _ = upscale(model, Image.open(args.input), args.scale, args.tile, args.overlap, device, half,
                           log=lambda m: print(m, file=sys.stderr))
    result.save(args.output, optimize=True)


if __name__ == "__main__":
    main()
