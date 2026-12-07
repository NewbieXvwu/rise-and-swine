#!/usr/bin/env bash
# Build the Debian 13 sandbox image and run the packaged SimHost smoke test
# with no network. Called by linux-unity.yml and linux-simhost-smoke.yml so
# both use the same container steps. Mode `bench` runs sandbox/bench.py (the
# player timing and the strict comparison of graphics profiles) instead.
set -euo pipefail

artifacts=${1:?artifact directory with rise-and-swine-linux-simhost.tar.zst}
output=${2:?output directory}
overlay=${3:-false}
mode=${4:-smoke}
[[ "$mode" == smoke || "$mode" == bench ]] || { echo "mode is smoke or bench, not $mode" >&2; exit 2; }

mkdir -p "$output"
# An archive from before the package had its own Xvfb gets one from this
# checkout when the checkout's scripts are overlaid; the image has none.
xvfb_overlay=${RUNNER_TEMP:-/tmp}/simhost-xvfb-overlay
rm -rf "$xvfb_overlay"
mkdir -p "$xvfb_overlay"
if [[ "$overlay" == "true" ]] && ! tar --zstd -tf "$artifacts/rise-and-swine-linux-simhost.tar.zst" | grep -q '^rise-and-swine-linux-simhost/xvfb/bin/Xvfb$'; then
  bash .github/scripts/simhost-xvfb.sh "$xvfb_overlay"
fi
docker build -t rs-simhost-smoke -f .github/simhost-smoke/Dockerfile .github/simhost-smoke
docker run --rm --network none --cap-add=NET_ADMIN --shm-size=1g --cpus=4 --memory=4g \
  -e USE_CHECKOUT_SCRIPTS="$overlay" \
  -e MODE="$mode" \
  -v "$artifacts:/artifacts:ro" \
  -v "${GITHUB_WORKSPACE:-$PWD}:/checkout:ro" \
  -v "$output:/out" \
  -v "$xvfb_overlay:/xvfb-overlay:ro" \
  rs-simhost-smoke bash -lc '
    set -euo pipefail
    ip link set lo up
    mkdir -p /mnt/data/unpack
    tar --zstd -xf /artifacts/rise-and-swine-linux-simhost.tar.zst -C /mnt/data/unpack
    package=/mnt/data/unpack/rise-and-swine-linux-simhost
    [[ -d "$package" ]] || { echo "archive has no single top-level rise-and-swine-linux-simhost/" >&2; exit 1; }
    [[ $(find /mnt/data/unpack -mindepth 1 -maxdepth 1 | wc -l) -eq 1 ]] || { echo "archive has extra top-level entries" >&2; exit 1; }
    cd "$package"
    if [[ "${USE_CHECKOUT_SCRIPTS:-false}" == "true" ]]; then
      # Replace the folders, as the package step copies them: copying over
      # them would keep a guide the checkout has moved to guides-unaccepted,
      # and the acceptance below would still run it.
      for folder in sandbox sim guides; do
        rm -rf "tools/physics-replay/$folder"
        cp -a "/checkout/tools/physics-replay/$folder" "tools/physics-replay/$folder"
      done
      rm -rf Assets
      python3 -I -B /checkout/tools/physics-replay/sim/level_index.py --root /checkout --output tools/physics-replay/level_index.json
      if [[ ! -e xvfb && -e /xvfb-overlay/bin/Xvfb ]]; then
        cp -a /xvfb-overlay xvfb
      fi
      # Older archives shipped IL2CPP'"'"'s backup folder; the package step now leaves it out.
      find . -depth \( -name "*DontShip*" -o -name "*DoNotShip*" \) -exec rm -rf {} +
    fi
    status=0
    python3 -I -B "tools/physics-replay/sandbox/$MODE.py" \
      --binary player/RiseAndSwine.x86_64 --out /out || status=$?
    # The session telemetry every command wrote, and its summary.
    if [[ -f /mnt/data/rs-sim-telemetry.jsonl ]]; then
      cp /mnt/data/rs-sim-telemetry.jsonl /out/
      python3 -I -B tools/physics-replay/sim/rs_sim.py stats --telemetry /mnt/data/rs-sim-telemetry.jsonl \
        > /out/telemetry-stats.txt 2>&1 || true
    fi
    exit $status
  '
