"""Fire the coke bottles at the start.

The bottles lift the three-star cart up past the right tower, over the star
box on its top and down onto the goal ledge, without any TNT.
"""
BLUEPRINT = "three-star"
TARGET = [1, 2]
OPEN_LOOP = True


def play(sim):
    sim.gadget("CokeBottle")
