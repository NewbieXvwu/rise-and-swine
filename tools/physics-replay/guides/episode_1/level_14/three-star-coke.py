"""Start the upward bottles once and let the launched cart finish its flight."""
BLUEPRINT = "three-star"
TARGET = [1, 2]
MIN_PASS = (8, 10)
MAX_FRAMES = 3000
OPEN_LOOP = True


def play(sim):
    sim.gadget("CokeBottle")
