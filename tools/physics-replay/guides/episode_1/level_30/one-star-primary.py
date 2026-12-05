"""Start the Engine run-bar button when an available engine is observed."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    started = False
    while not sim.ended:
        state = sim.state
        if not started and any(part.get("class") == "Engine" and part.canBeEnabled for part in state.parts):
            sim.gadget("Engine")
            started = True
        sim.step()
