"""Open the umbrella to leave the ledge, then whenever the cart falls fast.

Opening the umbrella at the start tips the cart off the right edge of its
ledge. Opening it again whenever the cart falls faster than 4 units per
second brakes each drop, so the cart reaches the goal under the arch without
breaking: the perfect-flight star. The other star forbids the umbrella.
"""
BLUEPRINT = "one-star"
TARGET = [2]


def play(sim):
    sim.gadget("Umbrella")
    sim.step()
    while not sim.ended:
        state = sim.state
        if state.pig.vy < -4 and not state.part("Umbrella").enabled:
            sim.gadget("Umbrella")
        sim.step()
