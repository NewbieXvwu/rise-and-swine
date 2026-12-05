#!/usr/bin/env python3
"""Keep the integration worktree's staged asset bundles on the tree under test.

Usage:
    staged_bundles.py prepare <project> <key>
    staged_bundles.py record <project> <key>

Play mode in the Editor (the physics replays, the smoke tests) loads the
bundles staged in Assets/StreamingAssets/AssetBundles. Git ignores them, so
they outlive the checkout they were built from, and a bundle binds each
script by assembly, namespace and class name: bundles from another tree load
with missing scripts. local-unity-check.sh asks the Editor for the key of the
tree it is about to test (LocalCheckBundles.Key) once that tree has compiled,
then runs `prepare`, which prints one word:

    current    the staged bundles were built for this key and are unchanged
    restored   they were copied back from the cache of earlier keys
    build      the staged folder is empty: run LocalCheckBundles.Rebuild,
               then `record`

`record` stores the new set under its key. The key file is removed before
the staged folder changes and written after it is complete, so a run killed
at any point leaves either a true record or none, and the next run rebuilds.
The record also holds a hash of the staged files, so bundles staged by hand
(the Assets > Build AssetBundles menu, tools/physics-replay/README.md) are
never taken for the recorded ones. The cache keeps the sets of the last
CACHE_KEEP keys, so runs that alternate between main and a pull request that
changes script identities copy instead of rebuilding.
"""

import hashlib
import os
import re
import shutil
import sys

STAGED = os.path.join("Assets", "StreamingAssets", "AssetBundles")
KEY_FILE = os.path.join("Library", "rs-staged-bundles.key")
CACHE = os.path.join("Library", "rs-bundle-cache")
CACHE_KEEP = 2
# Written last into a cache entry, with the hash of its files.
COMPLETE = ".complete"


class StagedBundlesError(Exception):
    pass


def check_key(key):
    if not re.fullmatch(r"[0-9a-f]{64}", key):
        raise StagedBundlesError(f"not a bundle key: {key!r}")


def bundle_files(folder):
    """The bundle files in a folder: the .meta files Unity writes beside
    them, and hidden files, are not part of a set."""
    if not os.path.isdir(folder):
        return []
    return sorted(
        name for name in os.listdir(folder)
        if not name.startswith(".") and not name.endswith(".meta") and os.path.isfile(os.path.join(folder, name))
    )


def fingerprint(folder):
    """A hash of the bundle files' names and contents, or None when there
    are none."""
    names = bundle_files(folder)
    if not names:
        return None
    digest = hashlib.sha256()
    for name in names:
        content = hashlib.sha256()
        with open(os.path.join(folder, name), "rb") as f:
            for chunk in iter(lambda: f.read(1 << 20), b""):
                content.update(chunk)
        digest.update(name.encode("utf-8") + b"\0" + content.hexdigest().encode("ascii") + b"\n")
    return digest.hexdigest()


def read_record(project):
    """(key, fingerprint) from the key file, or None."""
    try:
        with open(os.path.join(project, KEY_FILE), encoding="utf-8") as f:
            fields = dict(line.split(" ", 1) for line in f.read().splitlines() if " " in line)
    except OSError:
        return None
    if "key" not in fields or "bundles" not in fields:
        return None
    return fields["key"], fields["bundles"]


def write_record(project, key, bundles):
    path = os.path.join(project, KEY_FILE)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path + ".tmp", "w", encoding="utf-8") as f:
        f.write(f"key {key}\nbundles {bundles}\n")
    os.replace(path + ".tmp", path)


def remove_record(project):
    try:
        os.remove(os.path.join(project, KEY_FILE))
    except FileNotFoundError:
        pass


def clear_staged(project):
    """Empties the staged folder; the folder stays, as git has its .meta."""
    folder = os.path.join(project, STAGED)
    # A folder linked to bundles staged by hand elsewhere: emptying it would
    # delete those, so refuse instead.
    if os.path.islink(folder):
        raise StagedBundlesError(f"{folder} is a symbolic link; replace it with a folder")
    os.makedirs(folder, exist_ok=True)
    for name in os.listdir(folder):
        path = os.path.join(folder, name)
        if os.path.isdir(path) and not os.path.islink(path):
            shutil.rmtree(path)
        else:
            os.remove(path)


def cache_entry(project, key):
    """The cached set for key, or None when there is no complete one."""
    entry = os.path.join(project, CACHE, key)
    try:
        with open(os.path.join(entry, COMPLETE), encoding="utf-8") as f:
            expected = f.read().strip()
    except OSError:
        return None
    return entry if fingerprint(entry) == expected else None


def touch(path):
    os.utime(path)


def evict(project, keep):
    """Removes all but the `keep` most recently used cache entries, and
    anything else left in the cache folder (an unfinished entry)."""
    cache = os.path.join(project, CACHE)
    if not os.path.isdir(cache):
        return
    complete = []
    for name in os.listdir(cache):
        path = os.path.join(cache, name)
        if re.fullmatch(r"[0-9a-f]{64}", name) and cache_entry(project, name):
            complete.append((os.stat(path).st_mtime, name))
        elif os.path.isdir(path):
            shutil.rmtree(path)
        else:
            os.remove(path)
    for _, name in sorted(complete, reverse=True)[keep:]:
        shutil.rmtree(os.path.join(cache, name))


def prepare(project, key):
    check_key(key)
    staged = os.path.join(project, STAGED)
    if read_record(project) == (key, fingerprint(staged)):
        entry = cache_entry(project, key)
        if entry:
            touch(entry)
        return "current"
    remove_record(project)
    clear_staged(project)
    entry = cache_entry(project, key)
    if entry is None:
        return "build"
    for name in bundle_files(entry):
        shutil.copyfile(os.path.join(entry, name), os.path.join(staged, name))
    bundles = fingerprint(staged)
    with open(os.path.join(entry, COMPLETE), encoding="utf-8") as f:
        if bundles != f.read().strip():
            raise StagedBundlesError(f"the bundles copied from {entry} differ from the cached ones")
    write_record(project, key, bundles)
    touch(entry)
    return "restored"


def record(project, key):
    check_key(key)
    staged = os.path.join(project, STAGED)
    bundles = fingerprint(staged)
    if bundles is None:
        raise StagedBundlesError(f"no bundles staged in {staged}")
    cache = os.path.join(project, CACHE)
    entry = os.path.join(cache, key)
    partial = entry + ".partial"
    if os.path.exists(partial):
        shutil.rmtree(partial)
    os.makedirs(partial)
    for name in bundle_files(staged):
        shutil.copyfile(os.path.join(staged, name), os.path.join(partial, name))
    with open(os.path.join(partial, COMPLETE), "w", encoding="utf-8") as f:
        f.write(bundles + "\n")
    if os.path.exists(entry):
        shutil.rmtree(entry)
    os.replace(partial, entry)
    write_record(project, key, bundles)
    evict(project, CACHE_KEEP)


def main(argv):
    if len(argv) != 4 or argv[1] not in ("prepare", "record"):
        print(__doc__.strip(), file=sys.stderr)
        return 2
    command, project, key = argv[1:]
    try:
        if command == "prepare":
            print(prepare(project, key))
        else:
            record(project, key)
    except (StagedBundlesError, OSError) as error:
        print(f"staged_bundles.py: {error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
