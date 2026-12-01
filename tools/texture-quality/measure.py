#!/usr/bin/env python3
"""Measure the textures of a built player against their sources.

Usage:
  python -I tools/texture-quality/measure.py BUILD --label NAME --out DIR
      [--repo .] [--originals ~/rs-logs/history-rewrite/original-textures]
      [--upscale-subject "Upscale game textures to 2x and preserve sprite layout"]
  python -I tools/texture-quality/measure.py --compare BEFORE.json AFTER.json
  python -I tools/texture-quality/measure.py --rescore REPORT.json ...
  python -I tools/texture-quality/measure.py --self-test

BUILD is a player as CI publishes it (a .zip, .ipa, .apk, .tar.gz or an
unpacked folder). Every Texture2D in its player data and asset bundles is
decoded at mip 0 exactly as Unity encoded it for that platform (BC1/BC3/BC7,
ASTC, ETC2, Crunch ..., through UnityPy and texture2ddecoder) and compared
with:

- the current source PNG in the repository, at the source's size;
- the pre-upscale original, where there is one, at the original's size: the
  parent of the upscale commit, or for the 11 textures the history rewrite
  removed, ORIGINALS (see docs/research/build-size.md, "Per-texture quality
  gate"). The comparison is reported as a loss from the uncompressed source
  scaled to the same size, so the upscale's own differences do not count.

Scores are SSIM (Gaussian window 11, sigma 1.5) and PSNR on RGB composited over
white and over black and on alpha; the lowest of the three counts. Images are
resized in linear light with premultiplied alpha (Lanczos). Each 256x256 tile
is scored too, and the lowest tile SSIM is reported, so a damaged glyph in a
large atlas is not averaged away. classes.json names each texture's class and
the thresholds; the report marks every texture that falls short.

Writes DIR/NAME.json (one record per texture) and DIR/NAME.md (a table).
Needs the packages in requirements.txt (see README.md).
"""
import argparse
import io
import json
import math
import os
import re
import subprocess
import sys
import tarfile
import tempfile
import zipfile

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
TILE = 256
UPSCALE_SUBJECT = "Upscale game textures to 2x and preserve sprite layout"


# ---- metrics -------------------------------------------------------------

def _gauss_kernel(size=11, sigma=1.5):
    x = np.arange(size) - size // 2
    k = np.exp(-(x ** 2) / (2 * sigma ** 2))
    return (k / k.sum()).astype(np.float64)


_KERNEL = _gauss_kernel()


def _blur(img):
    r = len(_KERNEL) // 2
    p = np.pad(img, ((r, r), (0, 0)), mode="symmetric")
    out = sum(_KERNEL[i] * p[i:i + img.shape[0]] for i in range(len(_KERNEL)))
    p = np.pad(out, ((0, 0), (r, r)), mode="symmetric")
    return sum(_KERNEL[i] * p[:, i:i + img.shape[1]] for i in range(len(_KERNEL)))


def ssim_map(x, y):
    """SSIM map of two 2-D float images in [0, 1] (Wang et al. 2004 constants)."""
    c1, c2 = 0.01 ** 2, 0.03 ** 2
    x = x.astype(np.float64)
    y = y.astype(np.float64)
    mx, my = _blur(x), _blur(y)
    sxx = _blur(x * x) - mx * mx
    syy = _blur(y * y) - my * my
    sxy = _blur(x * y) - mx * my
    return ((2 * mx * my + c1) * (2 * sxy + c2)) / ((mx * mx + my * my + c1) * (sxx + syy + c2))


def psnr(x, y):
    mse = float(np.mean((x.astype(np.float64) - y.astype(np.float64)) ** 2))
    return 99.0 if mse == 0 else min(99.0, 10 * math.log10(1.0 / mse))


def _views(rgba):
    """RGB over white, RGB over black, and alpha, as lists of 2-D planes."""
    rgb, a = rgba[..., :3], rgba[..., 3:4]
    white = rgb * a + (1 - a)
    black = rgb * a
    return {
        "white": [white[..., c] for c in range(3)],
        "black": [black[..., c] for c in range(3)],
        "alpha": [rgba[..., 3]],
    }


def compare(candidate, reference):
    """SSIM, PSNR and lowest tile SSIM of two float RGBA images of the same size."""
    vc, vr = _views(candidate), _views(reference)
    ssims, psnrs, maps = [], [], []
    for key in ("white", "black", "alpha"):
        planes = [ssim_map(c, r) for c, r in zip(vc[key], vr[key])]
        m = sum(planes) / len(planes)
        maps.append(m)
        ssims.append(float(m.mean()))
        psnrs.append(min(psnr(c, r) for c, r in zip(vc[key], vr[key])))
    worst = np.minimum.reduce(maps)
    h, w = worst.shape
    tiles = []
    for y in range(0, h, TILE):
        for x in range(0, w, TILE):
            if reference[y:y + TILE, x:x + TILE, 3].max() == 0 and candidate[y:y + TILE, x:x + TILE, 3].max() == 0:
                continue
            tiles.append(float(worst[y:y + TILE, x:x + TILE].mean()))
    return {"ssim": round(min(ssims), 5), "psnr": round(min(psnrs), 2), "tile": round(min(tiles) if tiles else 1.0, 5)}


# ---- images --------------------------------------------------------------

def to_float(image):
    return np.asarray(image.convert("RGBA"), dtype=np.float32) / 255.0


def _to_linear(c):
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def _to_srgb(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1 / 2.4) - 0.055)


def resize(rgba, size):
    """Resize float RGBA to (width, height) in linear light with premultiplied alpha."""
    if (rgba.shape[1], rgba.shape[0]) == tuple(size):
        return rgba
    a = rgba[..., 3]
    planes = [_to_linear(rgba[..., c]) * a for c in range(3)] + [a]
    out = [np.asarray(Image.fromarray(p.astype(np.float32), "F").resize(size, Image.LANCZOS)) for p in planes]
    alpha = np.clip(out[3], 0, 1)
    safe = np.where(alpha > 1e-6, alpha, 1)
    rgb = [np.where(alpha > 1e-6, _to_srgb(np.clip(p / safe, 0, 1)), 0) for p in out[:3]]
    return np.stack(rgb + [alpha], axis=-1).astype(np.float32)


# ---- builds --------------------------------------------------------------

def unpack(build, work):
    """The folder that holds the player's files."""
    if os.path.isdir(build):
        return build
    lower = build.lower()
    if lower.endswith((".zip", ".ipa", ".apk")):
        with zipfile.ZipFile(build) as archive:
            archive.extractall(work)
    elif lower.endswith((".tar.gz", ".tgz")):
        with tarfile.open(build) as archive:
            archive.extractall(work, filter="data")
    else:
        sys.exit(f"measure.py: {build} is not a folder, .zip, .ipa, .apk or .tar.gz")
    # A Web build's data file (.data.br, .data.gz or .data.unityweb) is Brotli
    # or gzip compressed; UnityPy reads it unpacked.
    for root, _, files in os.walk(work):
        for name in files:
            if not name.endswith((".data.br", ".data.gz", ".data.unityweb")):
                continue
            path = os.path.join(root, name)
            with open(path, "rb") as f:
                packed = f.read()
            if packed[:2] == b"\x1f\x8b":
                import gzip
                data = gzip.decompress(packed)
            else:
                import brotli
                data = brotli.decompress(packed)
            with open(path.rsplit(".", 1)[0], "wb") as f:
                f.write(data)
            os.remove(path)
    return work


def _bundle_of(asset_file):
    """The asset bundle (or player file) an object comes from, by file name."""
    node = asset_file
    while getattr(node, "parent", None) is not None and getattr(node.parent, "name", None):
        node = node.parent
        name = os.path.basename(str(node.name))
        if name.endswith(".unity3d"):
            return name
    return os.path.basename(str(asset_file.name))


def _support_unity_6000_7():
    """Teach UnityPy 1.25 what Unity 6000.7 writes.

    UnityFS 9 block records gained a u64 offset, and blocks are padded to 16
    bytes, so each block is read at its offset instead of back to back.
    Older headers are read as before.
    """
    import importlib
    module = importlib.import_module("UnityPy.files.BundleFile")
    from UnityPy.streams import EndianBinaryReader
    original = module.BundleFile.read_fs

    def read_fs(self, reader):
        if self.version < 9:
            return original(self, reader)
        reader.read_long()
        compressed, uncompressed, flags = reader.read_u_int(), reader.read_u_int(), reader.read_u_int()
        self.dataflags = module.ArchiveFlags(flags)
        if self.dataflags & self.dataflags.UsesAssetBundleEncryption:
            raise NotImplementedError("encrypted UnityFS 9 bundle")
        reader.align_stream(16)
        self._uses_block_alignment = True
        start = reader.Position
        if self.dataflags & module.ArchiveFlags.BlocksInfoAtTheEnd:
            reader.Position = reader.Length - compressed
            info = reader.read_bytes(compressed)
            reader.Position = start
        else:
            info = reader.read_bytes(compressed)
        info = self.decompress_data(info, uncompressed, self.dataflags)
        table = EndianBinaryReader(info, offset=start)
        table.read_bytes(16)
        blocks = []
        for _ in range(table.read_int()):
            blocks.append((table.read_u_int(), table.read_u_int(), table.read_u_short(), table.read_long()))
        nodes = [module.DirectoryInfoFS(table.read_long(), table.read_long(), table.read_u_int(), table.read_string_to_null())
                 for _ in range(table.read_int())]
        if blocks:
            self._block_info_flags = blocks[0][2]
        if self.dataflags & module.ArchiveFlags.BlockInfoNeedPaddingAtStart:
            reader.align_stream(16)
        data_start = reader.Position
        parts = []
        for i, (size, packed, block_flags, offset) in enumerate(blocks):
            reader.Position = data_start + offset
            parts.append(self.decompress_data(reader.read_bytes(packed), size, block_flags, i))
        return nodes, EndianBinaryReader(b"".join(parts), offset=table.real_offset())

    module.BundleFile.read_fs = read_fs

    # Type trees in these bundles are format 33 ("mhtt" blobs), which share
    # subtrees UnityPy cannot resolve. Skip each one (the serialized size
    # just before it says where it ends) so the objects are read with the
    # type trees UnityPy ships for this Unity version, as in a player's own
    # files, which carry none.
    trees = importlib.import_module("UnityPy.helpers.TypeTreeNode")
    parse_blob = trees.TypeTreeNode.parse_blob.__func__

    def parse_blob_33(cls, reader, version):
        if version < 23:
            return parse_blob(cls, reader, version)
        start = reader.Position
        reader.Position = start - 4
        size = reader.read_int()
        if reader.read_bytes(4) != b"mhtt":
            raise ValueError("Invalid type tree blob magic")
        if reader.read_int() == version:
            reader.Position = start
            return parse_blob(cls, reader, version)
        reader.Position = start + size
        return None

    trees.TypeTreeNode.parse_blob = classmethod(parse_blob_33)


def textures(folder):
    """Every Texture2D: name, file, format, size, mips, readable, encoded bytes and the decoded mip 0."""
    # UnityPy's export package imports fmod_toolkit for audio, which is not
    # installed (requirements.txt); textures never reach it.
    import types
    sys.modules.setdefault("fmod_toolkit", types.ModuleType("fmod_toolkit"))
    import UnityPy
    _support_unity_6000_7()
    env = UnityPy.load(folder)
    for obj in env.objects:
        if obj.type.name != "Texture2D":
            continue
        data = obj.read()
        name = getattr(data, "m_Name", "")
        width, height = data.m_Width, data.m_Height
        if width == 0 or height == 0:
            continue
        try:
            image = data.image
        except Exception as e:  # an unknown format is reported, not skipped silently
            image = None
            error = f"{type(e).__name__}: {e}"
        else:
            error = None
        fmt = data.m_TextureFormat
        try:
            from UnityPy.enums import TextureFormat
            fmt = TextureFormat(int(fmt))
        except ValueError:
            pass
        yield {
            "name": name,
            "file": _bundle_of(obj.assets_file),
            "format": getattr(fmt, "name", str(fmt)),
            "width": width,
            "height": height,
            "mips": getattr(data, "m_MipCount", 1),
            "readable": bool(getattr(data, "m_IsReadable", False)),
            "bytes": int(getattr(data, "m_CompleteImageSize", 0) or 0),
            "image": image,
            "error": error,
        }


# ---- sources and originals -----------------------------------------------

def source_index(repo):
    listed = subprocess.run(["git", "ls-files", "-z", "--", "Assets/*.png", "Assets/*.jpg", "Assets/*.tga", "Assets/*.psd"],
                            cwd=repo, capture_output=True, check=True).stdout.decode("utf-8")
    index = {}
    for path in (p for p in listed.split("\0") if p):
        index.setdefault(os.path.splitext(os.path.basename(path))[0], []).append(path)
    return index


def pick_source(index, name, built_file):
    candidates = index.get(name, [])
    if len(candidates) <= 1:
        return (candidates[0] if candidates else None), False
    bundle = built_file.lower()
    matching = [c for c in candidates if f"/{bundle}/" in c.lower()]
    return (matching or candidates)[0], len(matching) != 1


def upscale_parent(repo, subject):
    log = subprocess.run(["git", "log", "--format=%H %s", "HEAD"], cwd=repo, capture_output=True, text=True, check=True).stdout
    for line in log.splitlines():
        commit, _, title = line.partition(" ")
        if title == subject:
            return commit + "^"
    return None


def original_image(repo, parent, originals, path):
    if parent:
        blob = subprocess.run(["git", "show", f"{parent}:{path}"], cwd=repo, capture_output=True)
        if blob.returncode == 0:
            return Image.open(io.BytesIO(blob.stdout))
    if originals and os.path.isdir(originals):
        prefix = path.replace("/", "__") + "."
        for name in sorted(os.listdir(originals)):
            if name.startswith(prefix) and name.endswith(".png"):
                return Image.open(os.path.join(originals, name))
    return None


# ---- classes ---------------------------------------------------------------

def load_classes(path):
    with open(path, encoding="utf-8") as f:
        config = json.load(f)
    return config


def class_of(config, path, size):
    for rule in config["rules"]:
        if re.search(rule["match"], path) and size >= rule.get("size_at_least", 0):
            return rule["class"]
    return None


# ---- main ------------------------------------------------------------------

def crop_content(built, source, region):
    """Crops a padded texture and its source to the art rows.

    The textures in `content` are padded at the top to a power of two in this
    repository; a build from before the padding has the art height instead.
    Crop each side by the layout it has, so re-measuring an old build scores
    its art rather than a stretched copy of it.
    """
    width, height = region
    if source.shape[0] > height:
        source = source[-height:, :width]
        if built.shape[0] > height:
            built = built[-height:, :width]
    return built, source


def measure(build, label, out, repo, originals, subject, classes_path):
    config = load_classes(classes_path)
    index = source_index(repo)
    parent = upscale_parent(repo, subject)
    records = []
    with tempfile.TemporaryDirectory() as work:
        folder = unpack(build, work)
        for tex in textures(folder):
            record = {k: v for k, v in tex.items() if k != "image"}
            path, ambiguous = pick_source(index, tex["name"], tex["file"])
            record["source"] = path
            record["ambiguous"] = ambiguous
            if path is None or tex["image"] is None:
                records.append(record)
                continue
            with Image.open(os.path.join(repo, path)) as src:
                source = to_float(src)
            record["source_size"] = [source.shape[1], source.shape[0]]
            record["class"] = class_of(config, path, max(source.shape[:2]))
            built = to_float(tex["image"])
            if tex["format"] == "Alpha8":
                # Unity keeps a one-channel texture's value in alpha; its
                # source PNG is grayscale, the value in RGB.
                built = np.concatenate([np.repeat(built[..., 3:4], 3, axis=-1), np.ones_like(built[..., 3:4])], axis=-1)
            region = config.get("content", {}).get(tex["name"])
            if region:
                built, source = crop_content(built, source, region)
                record["content"] = region
            built = resize(built, (source.shape[1], source.shape[0]))
            record["vs_source"] = compare(built, source)
            orig = original_image(repo, parent, originals, path)
            if orig is not None:
                original = to_float(orig)
                size = (original.shape[1], original.shape[0])
                ceiling = compare(resize(source, size), original)
                candidate = compare(resize(built, size), original)
                # PSNR past 60 dB is lossless for these purposes; a source
                # identical to its original must not count as a 50 dB loss.
                record["vs_original"] = {
                    "source": ceiling,
                    "built": candidate,
                    "ssim_loss": round(ceiling["ssim"] - candidate["ssim"], 5),
                    "psnr_loss": round(min(ceiling["psnr"], 60.0) - min(candidate["psnr"], 60.0), 2),
                }
            record["failures"] = failures(config, record)
            records.append(record)
            print(f"{label}: {tex['name']} {tex['format']} {tex['width']}x{tex['height']} "
                  f"ssim {record['vs_source']['ssim']} psnr {record['vs_source']['psnr']}", file=sys.stderr, flush=True)
    os.makedirs(out, exist_ok=True)
    with open(os.path.join(out, label + ".json"), "w", encoding="utf-8") as f:
        json.dump({"label": label, "build": os.path.basename(build), "textures": records}, f, indent=1)
    with open(os.path.join(out, label + ".md"), "w", encoding="utf-8") as f:
        f.write(table(label, records))
    return records


def failures(config, record):
    cls = record.get("class")
    if cls is None or "vs_source" not in record:
        return []
    limits = config["classes"][cls]
    got = record["vs_source"]
    found = [f"{key} {got[key]} < {limits[key]}" for key in ("ssim", "psnr", "tile") if got[key] < limits[key]]
    if "vs_original" in record:
        loss = record["vs_original"]
        if loss["ssim_loss"] > config["original"]["ssim_loss"]:
            found.append(f"original ssim loss {loss['ssim_loss']} > {config['original']['ssim_loss']}")
        # Above psnr_visible_below the build is within noise of the original,
        # so a larger loss from an even closer source is not visible.
        visible = loss["built"]["psnr"] < config["original"]["psnr_visible_below"]
        if visible and loss["psnr_loss"] > config["original"]["psnr_loss"]:
            found.append(f"original psnr loss {loss['psnr_loss']} > {config['original']['psnr_loss']}")
    return found


def table(label, records):
    lines = [f"# Texture quality: {label}", "",
             "| Texture | File | Class | Format | Size | Mips | Readable | MiB | SSIM | PSNR | Tile | Orig. SSIM loss | Orig. PSNR loss | Orig. PSNR | Result |",
             "|---|---|---|---|---|---:|---|---:|---:|---:|---:|---:|---:|---:|---|"]
    for r in sorted(records, key=lambda r: (r.get("class") or "~", r["name"], r["file"])):
        src = r.get("vs_source", {})
        orig = r.get("vs_original", {})
        result = "no source" if r.get("source") is None else ("decode error: " + r["error"] if r.get("error") else
                                                               ("; ".join(r["failures"]) if r.get("failures") else "pass"))
        lines.append(f"| {r['name']} | {r['file']} | {r.get('class') or '-'} | {r['format']} | {r['width']}x{r['height']} | {r['mips']} | "
                     f"{'yes' if r['readable'] else 'no'} | {r['bytes'] / 1048576:.2f} | {src.get('ssim', '-')} | {src.get('psnr', '-')} | "
                     f"{src.get('tile', '-')} | {orig.get('ssim_loss', '-')} | {orig.get('psnr_loss', '-')} | "
                     f"{orig.get('built', {}).get('psnr', '-')} | {result} |")
    total = sum(r["bytes"] for r in records) / 1048576
    lines += ["", f"{len(records)} textures, {total:.2f} MiB encoded; "
                  f"{sum(1 for r in records if r.get('failures'))} below their thresholds; "
                  f"{sum(1 for r in records if r.get('source') is None)} without a source."]
    return "\n".join(lines) + "\n"


def rescore(path, classes_path):
    """Applies classes.json again to a saved report, rewriting its JSON and table."""
    config = load_classes(classes_path)
    with open(path, encoding="utf-8") as f:
        report = json.load(f)
    for record in report["textures"]:
        if "failures" in record:
            record["failures"] = failures(config, record)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1)
    with open(os.path.splitext(path)[0] + ".md", "w", encoding="utf-8") as f:
        f.write(table(report["label"], report["textures"]))
    return report["textures"]


# ---- before and after ------------------------------------------------------

def compare_reports(before_path, after_path):
    """A Markdown table of what changed between two reports of the same platform."""
    with open(before_path, encoding="utf-8") as f:
        before = {(r["name"], r["file"]): r for r in json.load(f)["textures"]}
    with open(after_path, encoding="utf-8") as f:
        after_report = json.load(f)
    after = {(r["name"], r["file"]): r for r in after_report["textures"]}
    lines = [f"# Texture changes: {after_report['label']}", "",
             "| Texture | Class | Format | Size | Mips | MiB | SSIM | PSNR | Tile | Result |",
             "|---|---|---|---|---|---:|---:|---:|---:|---|"]
    classes = {}
    for key in sorted(set(before) | set(after), key=lambda k: (k[0], k[1])):
        b, a = before.get(key), after.get(key)
        cls = (a or b).get("class") or "-"
        total = classes.setdefault(cls, [0, 0])
        total[0] += b["bytes"] if b else 0
        total[1] += a["bytes"] if a else 0
        if b and a and all(b.get(k) == a.get(k) for k in ("format", "width", "height", "mips", "bytes", "readable")):
            continue

        def show(r, field):
            return "-" if r is None else str(r.get(field))
        src_b, src_a = (b or {}).get("vs_source", {}), (a or {}).get("vs_source", {})
        result = "removed" if a is None else ("; ".join(a.get("failures") or []) or "pass")
        lines.append(f"| {key[0]} ({key[1]}) | {cls} | {show(b, 'format')} → {show(a, 'format')} | "
                     f"{show(b, 'width')}x{show(b, 'height')} → {show(a, 'width')}x{show(a, 'height')} | {show(b, 'mips')} → {show(a, 'mips')} | "
                     f"{(b or {}).get('bytes', 0) / 1048576:.2f} → {(a or {}).get('bytes', 0) / 1048576:.2f} | "
                     f"{src_b.get('ssim', '-')} → {src_a.get('ssim', '-')} | {src_b.get('psnr', '-')} → {src_a.get('psnr', '-')} | "
                     f"{src_b.get('tile', '-')} → {src_a.get('tile', '-')} | {result} |")
    lines += ["", "| Class | Before MiB | After MiB |", "|---|---:|---:|"]
    for cls, (b, a) in sorted(classes.items()):
        lines.append(f"| {cls} | {b / 1048576:.2f} | {a / 1048576:.2f} |")
    b_total = sum(v[0] for v in classes.values()) / 1048576
    a_total = sum(v[1] for v in classes.values()) / 1048576
    lines.append(f"| **all** | **{b_total:.2f}** | **{a_total:.2f}** |")
    return "\n".join(lines) + "\n"


# ---- self-test -------------------------------------------------------------

def self_test():
    rng = np.random.default_rng(1)
    ok = True

    def check(name, condition):
        nonlocal ok
        print(f"{'ok  ' if condition else 'FAIL'} {name}")
        ok &= bool(condition)

    image = rng.random((64, 64, 4)).astype(np.float32)
    image[..., 3] = 1
    same = compare(image, image)
    check("an image against itself scores 1 and 99 dB", same == {"ssim": 1.0, "psnr": 99.0, "tile": 1.0})
    noisy = np.clip(image + rng.normal(0, 0.05, image.shape).astype(np.float32), 0, 1)
    noisy[..., 3] = 1
    scored = compare(noisy, image)
    check("noise of sigma 0.05 costs about 26 dB", 25 < scored["psnr"] < 27 and scored["ssim"] < 0.99)
    transparent = image.copy()
    transparent[..., 3] = 0
    changed = transparent.copy()
    changed[..., :3] = 0
    check("colour under alpha 0 does not count", compare(changed, transparent)["ssim"] == 1.0)
    big = np.zeros((512, 512, 4), np.float32)
    big[..., 3] = 1
    damaged = big.copy()
    damaged[300:310, 300:310, :3] = 1
    result = compare(damaged, big)
    check("a small damaged spot lowers the worst tile more than the whole", result["tile"] < result["ssim"])
    gradient = np.zeros((64, 64, 4), np.float32)
    gradient[..., 0] = np.linspace(0, 1, 64)[None, :]
    gradient[..., 3] = 1
    round_trip = resize(resize(gradient, (128, 128)), (64, 64))
    check("resizing up and back keeps a gradient", compare(round_trip, gradient)["ssim"] > 0.99)
    art = rng.random((24, 32, 4)).astype(np.float32)
    art[..., 3] = 1
    padded = np.concatenate([np.repeat(art[:1], 8, axis=0), art], axis=0)
    region = [32, 24]
    got_built, got_source = crop_content(padded, padded, region)
    check("a padded build and its padded source crop to the art",
          got_built.shape[:2] == (24, 32) and got_source.shape[:2] == (24, 32)
          and compare(got_built, got_source)["ssim"] == 1.0)
    got_built, got_source = crop_content(art, padded, region)
    check("an old unpadded build is scored against the padded source's art, not stretched",
          got_built.shape[:2] == (24, 32) and got_source.shape[:2] == (24, 32)
          and compare(got_built, got_source)["ssim"] == 1.0)
    got_built, got_source = crop_content(art, art, region)
    check("an old unpadded source is scored without the crop",
          got_built.shape[:2] == (24, 32) and got_source.shape[:2] == (24, 32)
          and compare(got_built, got_source)["ssim"] == 1.0)
    config = load_classes(os.path.join(HERE, "classes.json"))
    record = {"class": "terrain-border", "vs_source": {"ssim": 1.0, "psnr": 99.0, "tile": 1.0},
              "vs_original": {"built": {"ssim": 1.0, "psnr": 48.13, "tile": 1.0}, "ssim_loss": 0.0, "psnr_loss": 11.87}}
    check("a PSNR loss above the visible limit does not count", failures(config, record) == [])
    record["vs_original"]["built"]["psnr"] = 30.0
    check("a PSNR loss below the visible limit counts", len(failures(config, record)) == 1)
    print("Self-test passed." if ok else "Self-test failed.")
    return 0 if ok else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("build", nargs="?")
    parser.add_argument("--label")
    parser.add_argument("--out")
    parser.add_argument("--repo", default=".")
    parser.add_argument("--originals", default=os.path.expanduser("~/rs-logs/history-rewrite/original-textures"))
    parser.add_argument("--upscale-subject", default=UPSCALE_SUBJECT)
    parser.add_argument("--classes", default=os.path.join(HERE, "classes.json"))
    parser.add_argument("--self-test", action="store_true")
    parser.add_argument("--compare", nargs=2, metavar=("BEFORE", "AFTER"), help="print what changed between two reports")
    parser.add_argument("--rescore", nargs="+", metavar="REPORT", help="apply classes.json again to saved JSON reports")
    args = parser.parse_args()
    if args.self_test:
        return self_test()
    if args.compare:
        print(compare_reports(*args.compare), end="")
        return 0
    if args.rescore:
        for path in args.rescore:
            records = rescore(path, args.classes)
            print(f"{path}: {sum(1 for r in records if r.get('failures'))} below their thresholds")
        return 0
    if not (args.build and args.label and args.out):
        parser.error("BUILD, --label and --out are required")
    records = measure(args.build, args.label, args.out, os.path.abspath(args.repo), args.originals, args.upscale_subject, args.classes)
    print(f"{args.label}: {len(records)} textures, {sum(1 for r in records if r.get('failures'))} below their thresholds")
    return 0


if __name__ == "__main__":
    sys.exit(main())
