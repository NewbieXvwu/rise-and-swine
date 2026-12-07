#!/usr/bin/env python3
"""Turn on Disable Unity Audio in a project's checkout.

Usage:
    unity_audio.py disable <project>

The integration worktree's Editor must not open the Mac's audio device while
local checks run, and only Project Settings > Audio > Disable Unity Audio
(``m_DisableAudio: 1`` in ``ProjectSettings/AudioManager.asset``) stops it.
The shipped project keeps it off, so local-unity-check.sh sets it after its
merges, right before the Editor reads the checkout, and the next reset
discards it again. Only the value of that one key changes: the file is
parsed with the structural reader in tools/analysis/unity_yaml.py to find
the key's line, and every other line is written back byte for byte. A file
without the key fails, so a Unity upgrade that renames it cannot leave the
Editor playing sound unnoticed.
"""

import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "analysis"))

import unity_yaml  # noqa: E402

SETTINGS = os.path.join("ProjectSettings", "AudioManager.asset")
KEY = "m_DisableAudio"


class AudioSettingsError(Exception):
    pass


def disable_audio(project):
    """Sets the key to 1. Returns True when the file changed."""
    path = os.path.join(project, SETTINGS)
    with open(path, "rb") as f:
        data = f.read()
    text = data.decode("utf-8")
    changed = disabled_text(text, path)
    if changed == text:
        return False

    temporary = path + ".rs-local-check"
    with open(temporary, "wb") as f:
        f.write(changed.encode("utf-8"))
    os.replace(temporary, path)
    return True


def disabled_text(text, path=SETTINGS):
    """The settings text with the key set to 1, the rest unchanged."""
    try:
        documents = unity_yaml.parse_text(text, path)
    except unity_yaml.YamlError as error:
        raise AudioSettingsError(str(error)) from error
    managers = [document for document in documents if document.type_name == "AudioManager"]
    if len(managers) != 1:
        raise AudioSettingsError(f"{path}: expected one AudioManager document, found {len(managers)}")
    nodes = [node for node in managers[0].children if node.key == KEY]
    if len(nodes) != 1:
        raise AudioSettingsError(f"{path}: expected one {KEY} key in AudioManager, found {len(nodes)}")
    node = nodes[0]
    if node.children or node.items:
        raise AudioSettingsError(f"{path}:{node.line}: {KEY} is not a scalar")
    if node.value == "1":
        return text

    # keepends keeps each line's own ending, so the rest of the file is
    # written back unchanged.
    lines = text.splitlines(keepends=True)
    index = node.line - 1
    line = lines[index]
    body = line.rstrip("\r\n")
    ending = line[len(body):]
    indent = body[: len(body) - len(body.lstrip(" "))]
    if not body.lstrip(" ").startswith(KEY + ":"):
        raise AudioSettingsError(f"{path}:{node.line}: expected {KEY}, found {body!r}")
    lines[index] = f"{indent}{KEY}: 1{ending}"
    return "".join(lines)


def main(argv):
    if len(argv) != 3 or argv[1] != "disable":
        print(__doc__.strip().splitlines()[2].strip(), file=sys.stderr)
        return 2
    try:
        disable_audio(argv[2])
    except (OSError, UnicodeDecodeError, AudioSettingsError) as error:
        print(f"unity_audio.py: could not disable Unity audio: {error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
