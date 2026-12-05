"""Drive the level_31 one-star vehicle with its observed engine control.

Start the available engine once and continue observing the vehicle while it
travels down the slope, over the gap and toward the goal.
"""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    requested = False
    while not sim.ended:
        state = sim.state
        engines = [part for part in state.parts if part.get("class") == "Engine"]
        if not requested and any(part.canBeEnabled and not part.enabled for part in engines):
            sim.gadget("Engine")
            requested = True
        sim.step()
