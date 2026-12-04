#!/usr/bin/env bash
# simhost-xvfb.sh <directory>: puts a Debian 13 Xvfb that runs without being
# installed into <directory> (the SimHost package's xvfb/). The offline
# sandbox has Mesa and the X client libraries but no Xvfb, and no root to
# install one.
#
#   bin/Xvfb, bin/xkbcomp   from Debian 13's xvfb and x11-xkb-utils
#   lib/                    every library they load, except glibc and libGL
#                           (the sandbox's own Mesa serves both the player
#                           and Xvfb's GLX)
#   share/X11/xkb/          xkb-data, passed with -xkbdir
#   licenses/, MANIFEST.txt each package's copyright file and version
#
# Debian's Xvfb runs /usr/bin/xkbcomp, a path built into it that no option
# changes. The copy here runs ./bin/xkbcomp instead (the same nine bytes,
# NUL-padded), so player.py starts it in this directory.
set -euo pipefail

dest=${1:?usage: simhost-xvfb.sh <directory>}
mkdir -p "$dest"
dest=$(cd "$dest" && pwd)

docker run --rm -v "$dest:/out" -e HOST_UID="$(id -u)" -e HOST_GID="$(id -g)" debian:13 bash -c '
  set -euo pipefail
  export DEBIAN_FRONTEND=noninteractive
  apt-get update -qq
  apt-get install -y -qq --no-install-recommends xvfb x11-xkb-utils xkb-data >/dev/null
  rm -rf /out/*
  mkdir -p /out/bin /out/lib /out/share/X11 /out/licenses
  cp /usr/bin/Xvfb /usr/bin/xkbcomp /out/bin/
  cp -r /usr/share/X11/xkb /out/share/X11/xkb
  # A link to /var/lib/xkb; Xvfb writes its compiled keymaps to /tmp instead.
  rm -f /out/share/X11/xkb/compiled

  files=(/usr/bin/Xvfb /usr/bin/xkbcomp)
  for binary in /usr/bin/Xvfb /usr/bin/xkbcomp; do
    while read -r name path; do
      case "$name" in
        linux-vdso*|ld-linux*|libc.so*|libm.so*|libdl.so*|libpthread.so*|librt.so*|libresolv.so*|libutil.so*) continue ;;
        libGL.so*|libGLX.so*|libGLdispatch.so*|libOpenGL.so*) continue ;;
      esac
      [[ -n "$path" && -f "$path" ]] || { echo "unresolved library $name of $binary" >&2; exit 1; }
      cp -L "$path" "/out/lib/$name"
      files+=("$(readlink -f "$path")")
    done < <(ldd "$binary" | awk "/=>/ { print \$1, \$3 }")
  done

  # Every package a file came from, plus the data packages.
  packages=$( { for file in "${files[@]}"; do dpkg -S "$file" | cut -d: -f1; done; echo xkb-data; } | sort -u)
  for package in $packages; do
    cp "/usr/share/doc/$package/copyright" "/out/licenses/$package.copyright"
    dpkg-query -W -f "\${Package} \${Version}\n" "$package" >> /out/MANIFEST.txt
  done

  # Run ./bin/xkbcomp: the only standalone "/usr/bin" string in the binary is
  # XKB_BIN_DIRECTORY (checked: exactly one).
  perl -0777 -i -pe '"'"'$n = s{(?<=\0)/usr/bin\0}{./bin\0\0\0\0}g; END { die "Xvfb has $n standalone /usr/bin strings, not 1\n" if $n != 1 }'"'"' /out/bin/Xvfb

  # The copy must start with only its own files on a system without xvfb.
  apt-get purge -y -qq xvfb x11-xkb-utils >/dev/null
  cd /out
  LD_LIBRARY_PATH=/out/lib ./bin/Xvfb -displayfd 3 -screen 0 64x64x24 -nolisten tcp -xkbdir /out/share/X11/xkb 3>/tmp/display 2>/tmp/xvfb.log &
  for _ in $(seq 100); do [[ -s /tmp/display ]] && break; sleep 0.1; done
  [[ -s /tmp/display ]] || { cat /tmp/xvfb.log >&2; echo "the bundled Xvfb did not start" >&2; exit 1; }
  kill %1
  wait || true
  chown -R "$HOST_UID:$HOST_GID" /out
'
echo "Bundled Xvfb: $(du -sh "$dest" | cut -f1) in $dest"
cat "$dest/MANIFEST.txt"
