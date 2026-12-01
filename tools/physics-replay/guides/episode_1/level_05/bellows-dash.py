"""Pump the bellows whenever it is idle.

The one-star cart has its bellows on the left, so every pump pushes it right,
along the start ledge and down the hill. Pumping all the way to the goal gets
there in about 3.3 s, inside the 4 s time challenge. The star box lies behind
the start, out of this cart's reach.
"""
BLUEPRINT = "one-star"
TARGET = [2]


def play(sim):
    while not sim.ended:
        if not sim.state.part("Bellows").enabled:
            sim.gadget("Bellows")
        sim.step()
