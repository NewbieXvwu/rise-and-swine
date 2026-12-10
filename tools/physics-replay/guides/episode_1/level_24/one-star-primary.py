"""Blast the level_24 pig toward the goal with the adjacent TNT.

Press the explosive's run-bar control once, then let the pig coast to the goal.
"""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000
OPEN_LOOP = True


def play(sim):
    sim.gadget("TNT")
