#!/usr/bin/env python3
"""The plan LevelDefinitionMigration.DryRun should write, read without Unity.

A one-off cross-check for the level and episode definitions note (D2): it
reads GameData's episode prefabs, the Bundle prefab, the level loaders and
the frozen tables' snapshots with ``unity_yaml`` and prints one line per
episode and level in the migration's format and order. Diff it with the
migration's dry run before migrating:

    python3 -I tools/analysis/level_definition_plan.py > /private/tmp/rs-d2/expected.txt

It goes with the migration and the episode prefabs.
"""

import argparse
import os
import struct
import sys
from typing import Dict, List, Tuple

# `python3 -I` leaves the script's folder off the path.
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import unity_yaml  # noqa: E402

GAME_DATA = "Assets/ScriptableObject/GameData.asset"
BUNDLE_PREFAB = "Assets/Prefab/Bundle.prefab"
RACE_PREFAB = "Assets/Prefab/EpisodeRaceLevels.prefab"
SANDBOX_PREFAB = "Assets/Prefab/EpisodeSandboxLevels.prefab"
LEVEL_IDS = "tools/namecheck/expected/legacy-level-ids.txt"
PART_IDS = "tools/namecheck/expected/legacy-part-ids.txt"
# Bundle.GetAssetBundleID: a main episode's index to its place in the Bundle
# prefab's list.
MAIN_BUNDLE_SLOTS = (0, 2, 3, 1, 4, 5)
# The names EpisodeButton falls back to for the race levels and the sandboxes.
RACE_BUNDLE = "Episode_Race_Levels"
SANDBOX_BUNDLE = "Episode_Sandbox_Levels"
LEVELS_PER_ROW = 5


def behaviour(root: str, path: str) -> unity_yaml.Document:
    documents = [document for document in unity_yaml.parse_file(os.path.join(root, path)) if document.class_id == 114]
    if len(documents) != 1:
        sys.exit(f"{path}: {len(documents)} MonoBehaviours, expected one")
    return documents[0]


def table(root: str, path: str, key: int, value: int, separator: str) -> Dict[str, str]:
    rows: Dict[str, str] = {}
    with open(os.path.join(root, path), encoding="utf-8") as text:
        for line in text:
            if line.startswith("#") or not line.strip():
                continue
            fields = line.rstrip("\n").split(separator)
            rows[fields[key]] = fields[value]
    return rows


def ints(blob: str) -> List[int]:
    # Unity's hex blob of a List<int>, four bytes per value. The episode
    # prefabs end theirs with a stray character after the last full value.
    blob = blob.strip()
    data = bytes.fromhex(blob[:len(blob) - len(blob) % 8])
    return [value for (value,) in struct.iter_unpack("<i", data)]


def asset(identifier: str) -> str:
    return "Assets/LevelDefinitions/" + identifier.split(":", 1)[1] + ".asset"


def either(text: str) -> str:
    return text if text else "-"


class Loaders:
    """The level loaders under Resources, by their path in lower case."""

    def __init__(self, root: str):
        self.root = root
        self.paths: Dict[str, List[str]] = {}
        for directory, _, files in os.walk(os.path.join(root, "Assets/Resources")):
            for name in files:
                if name.endswith(".prefab"):
                    path = os.path.relpath(os.path.join(directory, name), root).replace(os.sep, "/")
                    self.paths.setdefault(path.lower(), []).append(path)

    def read(self, stored: str) -> Tuple[str, str, str]:
        paths = self.paths.get(stored.lower(), [])
        if len(paths) != 1:
            sys.exit(f"{stored}: {len(paths)} assets on disk")
        loader = behaviour(self.root, paths[0])
        return paths[0], loader.child("m_data").child_value("assetBundle"), loader.child_value("m_sceneName")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--root", default=os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")))
    root = parser.parse_args().root
    level_ids = table(root, LEVEL_IDS, 1, 0, "\t")
    part_ids = table(root, PART_IDS, 0, 2, " ")
    guid_to_path, _ = unity_yaml.build_guid_index(root)
    loaders = Loaders(root)
    bundles = [item.child_value("assetBundleId") for item in behaviour(root, BUNDLE_PREFAB).child("assetBundles").items]
    game_data = [document for document in unity_yaml.parse_file(os.path.join(root, GAME_DATA)) if document.class_id == 114][0]
    lines: List[str] = []

    def level(identifier: str, stored: str, scene: str, default: str, stars: int, star_boxes: str, leaderboard: str, parts: str) -> None:
        path, bundle, loader_scene = loaders.read(stored)
        if loader_scene != scene:
            sys.exit(f"{path} is the loader of {loader_scene}, not {scene}")
        lines.append(f"level {identifier} content={path} bundle={either('' if bundle == default else bundle)} starsToUnlock={stars} "
                     f"starBoxCount={star_boxes} leaderboardId={either(leaderboard)} unlockableParts={either(parts)} asset={asset(identifier)}")

    for index, item in enumerate(game_data.child("m_episodeLevels").items):
        episode = behaviour(root, guid_to_path[item.flow["guid"]])
        identifier = "rs:episode_" + episode.child_value("m_label")
        default = bundles[MAIN_BUNDLE_SLOTS[index]]
        limits = ints(episode.child_value("m_starLimits"))
        infos = episode.child("m_levelInfos").items
        music = []
        for flag, key in (("m_overrideInFlightMusic", "inFlightMusic"), ("m_overrideBuildingMusic", "buildingMusic")):
            node = episode.child(key)
            music.append(node.child_value("assetBundle") + "/" + node.child_value("assetName") if episode.child_value(flag) == "1" else "-")
        show = "True" if episode.child_value("m_showStarLevelTransition") == "1" else "False"
        lines.append(f"episode {identifier} kind=Normal label={episode.child_value('m_label')} defaultBundle={default} "
                     f"totalLevelCount={episode.child_value('totalLevelCount')} showStarLevelTransition={show} inFlightMusic={music[0]} "
                     f"buildingMusic={music[1]} levels={','.join(level_ids[info.child_value('sceneName')] for info in infos)} asset={asset(identifier)}")
        for position, info in enumerate(infos):
            row = position // LEVELS_PER_ROW
            stars = limits[row] if position % LEVELS_PER_ROW == LEVELS_PER_ROW - 1 and row < len(limits) else 0
            scene = info.child_value("sceneName")
            level(level_ids[scene], info.child_value("levelLoaderPath"), scene, default, stars, "0", "", "")
    for path, identifier, kind, default in ((RACE_PREFAB, "rs:race", "Race", RACE_BUNDLE), (SANDBOX_PREFAB, "rs:sandbox", "Sandbox", SANDBOX_BUNDLE)):
        episode = behaviour(root, path)
        items = episode.child("m_levels").items
        scenes = [os.path.basename(item.child_value("m_levelLoaderPath"))[:-len("_loader.prefab")] for item in items]
        unlockables = {}
        if episode.child("m_unlockables") is not None:
            for item in episode.child("m_unlockables").items:
                unlockables[item.child_value("m_identifier")] = ",".join(
                    f"{part_ids[tier.child_value('m_part')]}:{tier.child_value('m_starLimit')}" for tier in item.child("m_tiers").items)
        lines.append(f"episode {identifier} kind={kind} label={episode.child_value('m_label')} defaultBundle={default} totalLevelCount=0 "
                     f"showStarLevelTransition=False inFlightMusic=- buildingMusic=- levels={','.join(level_ids[scene] for scene in scenes)} asset={asset(identifier)}")
        for item, scene in zip(items, scenes):
            level(level_ids[scene], item.child_value("m_levelLoaderPath"), scene, default, 0, item.child_value("m_starBoxCount") or "0",
                  item.child_value("m_leaderboardId"), unlockables.get(item.child_value("m_identifier"), ""))
    print("\n".join(lines))
    return 0


if __name__ == "__main__":
    sys.exit(main())
