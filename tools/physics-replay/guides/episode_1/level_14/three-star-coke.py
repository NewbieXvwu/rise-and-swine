"""Start the upward bottles when they are present and watch the lifted cart."""
BLUEPRINT = "three-star"
TARGET = [1, 2]
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    fired = False
    while not sim.ended:
        state = sim.state
        if not fired and state.parts_of("CokeBottle"):
            sim.gadget("CokeBottle")
            fired = True
        sim.step()
