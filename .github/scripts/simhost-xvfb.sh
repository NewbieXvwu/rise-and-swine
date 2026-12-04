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
#   licenses/               each package's Debian copyright file, and in
#                           licenses/common-licenses/ every full licence
#                           text those files refer to (GPL, LGPL, ...)
#   MANIFEST.txt            each binary package and version
#   SOURCES.txt             each package's Debian source package and version,
#                           and where to get that exact source
#
# Debian's Xvfb runs /usr/bin/xkbcomp, a path built into it that no option
# changes. The copy here runs ./bin/xkbcomp instead (the same nine bytes,
# NUL-padded), so player.py starts it in this directory. It also writes its
# compiled keymaps to ./xkb-output instead of /var/lib/xkb or /tmp.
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
  mkdir -p /out/licenses/common-licenses
  {
    echo "# Debian 13 source of every package in this directory. The exact source is"
    echo "# on snapshot.debian.org at the URL given, or: apt-get source <source>=<version>"
    echo "# bin/Xvfb is the xvfb package'"'"'s binary with two strings changed, XKB_BIN_DIRECTORY"
    echo "# /usr/bin -> ./bin and XKM_OUTPUT_DIR /var/lib/xkb -> ./xkb-output, by .github/scripts/simhost-xvfb.sh in"
    echo "# https://github.com/NewbieXvwu/rise-and-swine (the script rebuilds this directory)."
    echo "# binary-package binary-version source-package source-version url"
  } > /out/SOURCES.txt
  for package in $packages; do
    copyright="/usr/share/doc/$package/copyright"
    cp "$copyright" "/out/licenses/$package.copyright"
    dpkg-query -W -f "\${Package} \${Version}\n" "$package" >> /out/MANIFEST.txt
    # The full texts the copyright file points to (Nettle: LGPL-3, GPL-2, ...).
    for text in $(grep -oE "/usr/share/common-licenses/[A-Za-z0-9.+_-]+" "$copyright" | sed "s/\\.*\$//" | sort -u); do
      [[ -f "$text" ]] || { echo "$copyright cites $text, which does not exist" >&2; exit 1; }
      cp -L "$text" /out/licenses/common-licenses/
    done
    read -r source version < <(dpkg-query -W -f "\${source:Package} \${source:Version}\n" "$package")
    echo "$package $(dpkg-query -W -f "\${Version}" "$package") $source $version https://snapshot.debian.org/package/$source/$version/" >> /out/SOURCES.txt
  done
  ls /out/licenses/common-licenses | grep -q . || { echo "no licence texts were cited" >&2; exit 1; }

  # Run ./bin/xkbcomp: the only standalone "/usr/bin" string in the binary is
  # XKB_BIN_DIRECTORY (checked: exactly one).
  perl -0777 -i -pe '"'"'$n = s{(?<=\0)/usr/bin\0}{./bin\0\0\0\0}g; END { die "Xvfb has $n standalone /usr/bin strings, not 1\n" if $n != 1 }'"'"' /out/bin/Xvfb
  # Write compiled keymaps to ./xkb-output: XKM_OUTPUT_DIR /var/lib/xkb is
  # root-only, and the fallback /tmp is not writable in every sandbox (the
  # first GPT Pro run failed there). Same length, so nothing else moves.
  perl -0777 -i -pe '"'"'$n = s{(?<=\0)/var/lib/xkb(?=/?\0)}{./xkb-output}g; END { die "Xvfb has $n standalone /var/lib/xkb strings, not 1\n" if $n != 1 }'"'"' /out/bin/Xvfb
  # xkbcomp runs with -R<xkbdir> and resolves the output path from there,
  # while Xvfb checks and reads it from its own directory: one directory,
  # reached from both through a symlink.
  mkdir -p /out/share/X11/xkb/xkb-output
  ln -sfn share/X11/xkb/xkb-output /out/xkb-output

  # The copy must start with only its own files on a system without xvfb.
  apt-get purge -y -qq xvfb x11-xkb-utils >/dev/null
  cd /out
  # Block the /tmp fallback: a directory where a keymap would go makes that
  # write fail, so the server starts only if it writes to ./xkb-output.
  for n in $(seq 0 20); do mkdir -p "/tmp/server-$n.xkm"; done
  LD_LIBRARY_PATH=/out/lib ./bin/Xvfb -displayfd 3 -screen 0 64x64x24 -nolisten tcp -xkbdir /out/share/X11/xkb 3>/tmp/display 2>/tmp/xvfb.log &
  for _ in $(seq 100); do [[ -s /tmp/display ]] && break; sleep 0.1; done
  [[ -s /tmp/display ]] || { cat /tmp/xvfb.log >&2; echo "the bundled Xvfb did not start" >&2; exit 1; }
  kill %1
  wait || true
  chown -R "$HOST_UID:$HOST_GID" /out
'
echo "Bundled Xvfb: $(du -sh "$dest" | cut -f1) in $dest"
cat "$dest/MANIFEST.txt"
