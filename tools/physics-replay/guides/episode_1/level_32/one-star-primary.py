"""Run the level_32 vehicle with its available engine control.

Start the engine once and let the vehicle travel around the track to the goal.
"""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000
OPEN_LOOP = True


def play(sim):
    sim.gadget("Engine")
