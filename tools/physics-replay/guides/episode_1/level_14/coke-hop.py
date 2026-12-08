"""Fire the coke bottles at the start.

This tall cart rises and tips right onto the goal ledge. It misses the star
box but uses no TNT.
"""
BLUEPRINT = "three-star-2"
TARGET = [2]
OPEN_LOOP = True


def play(sim):
    sim.gadget("CokeBottle")
