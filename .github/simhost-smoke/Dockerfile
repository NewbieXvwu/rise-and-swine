# The offline sandbox's OS: Debian 13, Python 3.13, Xvfb and the system Mesa.
# The job builds this with network, then runs it with --network none.
FROM debian:13

RUN apt-get update && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
        python3 \
        xvfb \
        xauth \
        zstd \
        iproute2 \
        mesa-utils \
        libgl1 \
        libglx-mesa0 \
        libglu1-mesa \
        libasound2t64 \
        libx11-6 \
        libxext6 \
        libxrandr2 \
        libxi6 \
        libxcursor1 \
        libxinerama1 \
        libxkbcommon0 \
        libdbus-1-3 \
        libudev1 \
        libfontconfig1 \
        libfreetype6 \
    && rm -rf /var/lib/apt/lists/*

ENV LIBGL_ALWAYS_SOFTWARE=1
WORKDIR /mnt/data
