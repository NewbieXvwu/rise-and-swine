"""Start the observed engine and let the leftward fan carry the vehicle to the goal."""
BLUEPRINT = "three-star"
TARGET = [1, 2]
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
