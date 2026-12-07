"""Fire the upward bottles, then the sideways ones 15 frames later.

With the pig at the top right, the upward bottles alone tip the cart over to
the left. Firing the right-facing pair just after them (they ignite as the
cart starts to rise) keeps it level and carries it onto the goal ledge.
Firing both together, or the sideways pair first, crashes it.
"""
BLUEPRINT = "three-star-3"
TARGET = [2]
OPEN_LOOP = True


def play(sim):
    sim.gadget("CokeBottle", "Up")
    sim.step(15)
    sim.gadget("CokeBottle", "Right")
