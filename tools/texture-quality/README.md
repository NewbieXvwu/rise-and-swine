# Texture quality

`measure.py` decodes every texture of a built player exactly as Unity encoded
it for that platform and scores it against its source. It is the acceptance
tool for the per-platform texture compression in
`docs/research/build-size.md` (steps 2–4): a texture setting changes only
when the build it produces still meets the thresholds below.

## Setup

The tool needs a few Python packages. Keep them in a virtual environment
outside the repository:

```sh
uv venv ~/rs-logs/venvs/texture-quality
VIRTUAL_ENV=~/rs-logs/venvs/texture-quality uv pip install --no-deps -r tools/texture-quality/requirements.txt
PY=~/rs-logs/venvs/texture-quality/bin/python
$PY -I tools/texture-quality/measure.py --self-test
```

`--no-deps` leaves out `fmod-toolkit`, which UnityPy declares for audio
export and which bundles the proprietary FMOD library.

## Measuring a build

Give it a player as CI publishes it: the macOS ZIP from macOS Release, the
`.ipa` from iOS Release, and the Linux, Windows, Android and Web packages from
Linux Unity (`gh run download <run> -n <artifact>`).

```sh
$PY -I tools/texture-quality/measure.py rise-and-swine-macos-arm64.zip --label macos --out /tmp/texq
$PY -I tools/texture-quality/measure.py --compare before/macos.json after/macos.json
```

It writes `macos.json` (one record per texture) and `macos.md` (the table).
`--compare` prints what changed between two reports of one platform: format,
size, mips and bytes before and after, the scores, and the encoded MiB per
class.

How it reads a build:

- Every `Texture2D` in the player's own files and in its asset bundles is read
  with UnityPy and decoded at mip 0 with texture2ddecoder, which handles every
  format the project uses (RGB24, RGBA32, RGBA16, BC1/BC3/BC7, Crunch,
  ASTC, ETC2). This is the encoded data the game loads.
- Unity 6000.7 writes two things UnityPy 1.25 does not read yet. UnityFS 9
  block records carry a 64-bit offset and blocks are padded, so each block is
  read at its offset; bundle type trees are format 33, so they are skipped and
  objects are read with the type trees UnityPy ships, as a player's own files
  are. Both patches live in `measure.py` (`_support_unity_6000_7`).
- The texture is matched to its source by name, and by bundle folder when the
  same name exists in several episodes. Textures with no source in the
  repository (Unity's built-in ones) are listed but not scored.

## Scores

For each texture, against the **current source** (the 2× upscaled PNG in the
repository) at the source's size:

- **SSIM** (Gaussian window 11, σ 1.5) and **PSNR** of RGB composited over
  white, RGB composited over black, and alpha. The lowest of the three
  counts, so a change hidden by one background still shows on the other.
- **Tile**: the lowest SSIM of any 256×256 tile that is not transparent in
  both images. A damaged glyph or seam in a large atlas does not average away.

Against the **pre-upscale original**, where there is one, at the original's
size: the parent of the commit `Upscale game textures to 2x and preserve
sprite layout`, or for the 11 textures the history rewrite removed,
`~/rs-logs/history-rewrite/original-textures/`. The score is a **loss**:
the uncompressed source scaled to the original's size against the original,
minus the build scaled the same way. The AI upscale's own differences from
the original therefore do not count; only what compression and size caps add
on top. PSNR above 60 dB counts as lossless.

Images are resized in linear light with premultiplied alpha (Lanczos), so
colour under transparent pixels does not bleed into the score.

## Thresholds

Set in `classes.json` before any texture was measured (commit `68fc20a7`,
the first on this tool's branch) and not changed after seeing numbers. A
texture passes when, against the current source, SSIM, PSNR and tile SSIM all
reach its class's values, and against the original the SSIM loss is at most
0.01 and the PSNR loss at most 2 dB.

| Class | What | SSIM | PSNR | Tile |
|---|---|---:|---:|---:|
| ui | menu atlases, panels, buttons, icons, achievements | 0.98 | 38 dB | 0.95 |
| comic | comic pages and cutscenes | 0.98 | 36 dB | 0.95 |
| spine | Spine atlas pages (episodes, wheel, crates, cake race) | 0.98 | 38 dB | 0.95 |
| world | gameplay atlases, props, characters, particles | 0.97 | 36 dB | 0.93 |
| background | backgrounds and skies | 0.96 | 35 dB | 0.90 |
| terrain-fill | large terrain fill tiles | 0.96 | 35 dB | 0.90 |
| terrain-border | small terrain edge and curve tiles | 0.98 | 38 dB | 0.95 |
| engine | cursor, label background, light gradient (kept as they are) | 0.99 | 40 dB | 0.97 |

UI, comic and Spine pages are read up close with thin lines and flat colour,
so they get the strictest bar. Gameplay art is seen while moving and at up to
about 35% scale when zoomed out. Backgrounds and fills are large painted
areas behind the gameplay. Comic pages are painted with gradients, which
cost PSNR without visible damage, hence 36 dB.

Pixel scores do not catch everything, so every texture-setting PR also
compares E6 screenshots (`tools/screenshots/`) of the screens that show the
changed textures, at 1× and Retina sizes, and both gameplay zoom ends for
world art.

## Baselines

`baselines/` holds the reports of the build before any texture setting
changed, one per platform: macOS from macOS Release run 46533904672, Linux,
Windows, Android and Web from Linux Unity run 46533909650 (both at
`2ee4f06a`, the LZ4 bundle branch), and iOS from release
`macos-46518461774`. Texture import settings are the same in all three.
The JSON reports that `--compare` reads are kept outside the repository.

## Plan

Each step is its own PR with before and after reports for every platform
(macOS, iOS, Windows, Linux, Android, Web), built by CI:

1. This tool, its thresholds, and the baseline reports of the current build.
2. The four RGB24 comics and the RGBA32 UI pages (wheel, coin and purple coin
   panels): BC7 on desktop, ASTC on iOS and Android, a Web format per the
   research; and `isReadable` off for the two gameplay atlases and the reward
   buttons once nothing is shown to read their pixels.
3. The remaining class settings and mip choices.
4. The 4096 menu pages, kept only where the HUD close-up shows a benefit.

A texture that fails its threshold with every smaller setting keeps the
setting that passes, and the PR says so.
