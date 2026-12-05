# Guides that are not accepted

These guides missed their `MIN_PASS` (8 of 10) under the acceptance perturbation, so they are not accepted guides and their targets stay open for the next authoring run. Nothing loads them: not the package, `tools/check.py`, the smoke's acceptance, nor the tests. Measured in Linux Unity run 47336746139 (head `575d7f74`): `episode_1/level_05/tnt-boost.py` (three-star, challenges 1 and 2) reached 6/10, and `episode_1/level_18/umbrella-brake.py` (one-star, challenge 2) reached 7/10.
