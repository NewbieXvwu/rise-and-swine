"""Pump the attached bellows whenever it is ready, and watch the cart each frame."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    while not sim.ended:
        state = sim.state
        bellows = state.parts_of("Bellows")
        if any(p.connectedToPig and p.canBeEnabled and not p.enabled for p in bellows):
            sim.gadget("Bellows")
        sim.step()
