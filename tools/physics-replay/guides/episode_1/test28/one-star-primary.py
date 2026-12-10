"""Use one rightward bellows stroke and coast to the goal."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000
OPEN_LOOP = True

def play(sim):
    sim.gadget("Bellows", "Right")
