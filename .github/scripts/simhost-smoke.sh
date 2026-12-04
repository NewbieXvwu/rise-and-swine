#!/usr/bin/env bash
# Build the Debian 13 sandbox image and run the packaged SimHost smoke test
# with no network. Called by linux-unity.yml and linux-simhost-smoke.yml so
# both use the same container steps.
set -euo pipefail

artifacts=${1:?artifact directory with rise-and-swine-linux-simhost.tar.zst}
output=${2:?output directory}
overlay=${3:-false}

mkdir -p "$output"
docker build -t rs-simhost-smoke -f .github/simhost-smoke/Dockerfile .github/simhost-smoke
docker run --rm --network none --cap-add=NET_ADMIN --shm-size=1g --cpus=4 --memory=4g \
  -e USE_CHECKOUT_SCRIPTS="$overlay" \
  -v "$artifacts:/artifacts:ro" \
  -v "${GITHUB_WORKSPACE:-$PWD}:/checkout:ro" \
  -v "$output:/out" \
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
      cp -a /checkout/tools/physics-replay/sandbox/. tools/physics-replay/sandbox/
      cp -a /checkout/tools/physics-replay/sim/. tools/physics-replay/sim/
      cp -a /checkout/tools/physics-replay/guides/. tools/physics-replay/guides/
      mkdir -p Assets/Resources
      cp -a /checkout/Assets/Resources/levels Assets/Resources/
    fi
    python3 -I -B tools/physics-replay/sandbox/smoke.py \
      --binary player/RiseAndSwine.x86_64 --out /out
  '
