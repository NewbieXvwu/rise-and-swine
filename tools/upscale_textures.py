#!/usr/bin/env python3
"""Upscale Rise and Swine textures (RGBA PNG atlases) with a 4x SR model.

The output keeps the exact layout of the input (sprite UVs are normalised, so
the game picks up a larger atlas without any data changes). Per texture:

  1. Undo two artefacts of how the textures were extracted:
     - ARGB4444 textures were widened with v << 4, so every channel is a
       multiple of 16 and "opaque" is 240. Map v -> v / 16 * 17 (240 -> 255).
     - Some atlases store premultiplied colour (anti-aliased edges are dark).
       Detected from the edges and converted to straight alpha.
  2. Fill fully transparent pixels with the nearest visible (straight)
     colour and upscale colour and alpha separately. Colour then has no edge
     at the silhouette, so wherever the model puts the alpha edge, the colour
     under it is right: no dark fringe.
  3. Anti-ringing: clamp every output pixel (colour and alpha) to the min/max
     of the 3x3 source neighbourhood it came from. The model may sharpen
     edges but cannot overshoot into dark or bright rings.
  4. Optionally downscale with Lanczos (--scale below the model's factor),
     then fill transparent pixels again for bilinear and mipmap sampling.

Usage: python3 tools/upscale_textures.py MODEL INPUT.png OUTPUT.png [--scale 2]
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


def repair_4bit_premultiplied(rgb, alpha):
    """Colour of faint pixels after un-premultiplying 4-bit data.

    At alpha 1/15 or 2/15 the stored colour is mostly 0, so the straight
    colour comes out black; up to 50 % alpha it is so coarsely quantised that
    the hue is off (green or red specks along brown outlines). In the source
    neither shows, but the upscaled edges are steeper and would turn them
    into dark or coloured lines. Pixels next to a more reliable one take its
    colour (alpha < 3/15) or its chroma (alpha < 1/2, own brightness kept).
    Translucent areas away from such pixels, like text shadows, keep theirs.
    """
    rgb = rgb.copy()
    luma = lambda c: c @ np.array([0.299, 0.587, 0.114], np.float32)
    for threshold, whole in ((3 / 15 - 1e-3, True), (0.5, False)):
        reliable = alpha >= threshold
        if not reliable.any():
            continue
        dist, (iy, ix) = ndimage.distance_transform_edt(~reliable, return_indices=True)
        weak = (alpha > 0) & ~reliable & (dist <= 2)
        ref = rgb[iy, ix]
        if whole:
            rgb[weak] = ref[weak]
        else:
            moved = ref + (luma(rgb) - luma(ref))[..., None]
            rgb[weak] = moved[weak]
    return rgb.clip(0, 1)


def edge_weight(rgba, size):
    """How much of the model output to use per pixel, upsampled to size.

    The 4-bit atlases draw soft shadows and glows with partial alpha, stored
    as staircases of 1/15 steps. The SR model takes every step for an edge,
    so a soft shadow comes out as several separate thin lines. Use the model
    where the art is opaque and on hard silhouettes (alpha jumps from about
    0 to about 1 within one pixel); use a plain bicubic upscale, which keeps
    them soft, in translucent shadows, glows and soft edges.
    """
    alpha = rgba[..., 3]
    lo = ndimage.minimum_filter(alpha, size=3)
    hi = ndimage.maximum_filter(alpha, size=3)
    hard_edge = hi - lo >= 0.75
    w = ((alpha >= 14.5 / 15) | hard_edge).astype(np.float32)
    w = ndimage.gaussian_filter(w, sigma=0.75)     # no visible seams
    return np.asarray(Image.fromarray(w, "F").resize(size, Image.BILINEAR)).clip(0, 1)


def bicubic(img, size):
    if img.ndim == 2:
        return np.asarray(Image.fromarray(img.astype(np.float32), "F").resize(size, Image.BICUBIC))
    return np.stack([bicubic(img[..., c], size) for c in range(img.shape[2])], axis=2)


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


def local_range(img, size):
    """Per-pixel min and max over a 3x3 source neighbourhood, upsampled to size."""
    lo = ndimage.minimum_filter(img, size=(3, 3) + (1,) * (img.ndim - 2))
    hi = ndimage.maximum_filter(img, size=(3, 3) + (1,) * (img.ndim - 2))
    up = lambda x: np.asarray(Image.fromarray(x.astype(np.float32), "F").resize(size, Image.NEAREST)) if x.ndim == 2 else \
        np.stack([np.asarray(Image.fromarray(x[..., c].astype(np.float32), "F").resize(size, Image.NEAREST)) for c in range(x.shape[2])], axis=2)
    return up(lo), up(hi)


def upscale(model, image, scale, tile, overlap, device, half, log=print, premultiplied=None):
    rgba = np.asarray(image.convert("RGBA"))
    rgba, was_4444 = fix_4444(rgba)
    rgba = rgba.astype(np.float32) / 255.0
    rgb, alpha = rgba[..., :3], rgba[..., 3]
    source = rgba.copy()
    if premultiplied is None:
        premultiplied = looks_premultiplied(rgb, alpha)
    if premultiplied:
        rgb = np.where(alpha[..., None] > 0, rgb / np.maximum(alpha[..., None], 1e-6), 0).clip(0, 1)
        if was_4444:
            rgb = repair_4bit_premultiplied(rgb, alpha)
    log(f"  ARGB4444 fixed: {was_4444}, premultiplied: {premultiplied}")
    has_alpha = (alpha < 1).any()
    if has_alpha:
        rgb = bleed(rgb, alpha)

    w, h = image.size
    model_size = (w * model.scale, h * model.scale)
    size = (round(w * scale), round(h * scale))
    # Colour: straight colour with the transparent area filled, so there is no
    # edge at the silhouette for the model to sharpen or to misplace.
    big_rgb = run_tiled(model, rgb, tile, overlap, device, half)
    lo, hi = local_range(rgb, model_size)
    big_rgb = big_rgb.clip(lo, hi)   # anti-ringing: stay within the source neighbourhood
    weight = edge_weight(source, model_size)[..., None] if was_4444 else None
    if weight is not None:
        big_rgb = weight * big_rgb + (1 - weight) * bicubic(rgb, model_size).clip(0, 1)
    if size != model_size:
        big_rgb = resize_float(big_rgb, size).clip(0, 1)
    if not has_alpha:
        return Image.fromarray((big_rgb * 255 + 0.5).astype(np.uint8), "RGB"), was_4444, premultiplied

    big_a = run_tiled(model, np.repeat(alpha[..., None], 3, axis=2), tile, overlap, device, half).mean(axis=2)
    lo, hi = local_range(alpha, model_size)
    big_a = big_a.clip(lo, hi)
    if weight is not None:
        big_a = weight[..., 0] * big_a + (1 - weight[..., 0]) * bicubic(alpha, model_size).clip(0, 1)
    if size != model_size:
        big_a = resize_float(big_a[..., None], size)[..., 0].clip(0, 1)
    big_a[big_a < 1.5 / 255] = 0
    big_rgb = bleed(big_rgb, big_a)
    out = np.dstack([big_rgb, big_a])
    return Image.fromarray((out * 255 + 0.5).astype(np.uint8), "RGBA"), was_4444, premultiplied


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("model")
    p.add_argument("input")
    p.add_argument("output")
    p.add_argument("--scale", type=float, default=2.0, help="final factor (default 2: the 4x model output, Lanczos-downscaled)")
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
