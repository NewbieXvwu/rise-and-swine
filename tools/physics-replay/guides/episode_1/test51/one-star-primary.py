"""Launch the right-facing CokeBottle once, declaring the open-loop control."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000
OPEN_LOOP = True


def play(sim):
    sim.gadget("CokeBottle", "Right")
