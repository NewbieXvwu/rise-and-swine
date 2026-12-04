"""Blow the cart left into the TNT box behind the start, and keep pumping.

The three-star cart's bellows face the other way. Pumping it left along the
ledge picks up the star box on the way, then the cart hits the TNT box; the
blast throws it right, down the hill and into the goal. The blast is chaotic
(the seed changes where the debris goes): with only the three or four pumps
before it, the cart made the 4 s limit on 1 of 10 held-out seeds. Pumping
eight times in all, whenever the bellows is idle, made it on every
development seed (1-6).
"""
BLUEPRINT = "three-star"
TARGET = [1, 2]


def play(sim):
    pumps = 0
    while not sim.ended and pumps < 8:
        if not sim.state.part("Bellows").enabled:
            sim.gadget("Bellows")
            pumps += 1
        sim.step()
