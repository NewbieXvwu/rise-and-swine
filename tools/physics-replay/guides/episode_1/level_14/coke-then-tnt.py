"""Fire the coke bottles, then the TNT on the way up.

The one-star cart stands between the two rock towers. The coke bottles lift
it straight up; the TNT on the pig's left, fired once the pig has risen past
y = 4 (just below the goal ledge in the right tower), throws it right onto
the ledge. Fired lower, the cart hits the tower wall; fired near the top of
the climb, it overshoots. Using the TNT rules out the no-TNT star.
"""
BLUEPRINT = "one-star"
TARGET = "goal"


def play(sim):
    sim.gadget("CokeBottle")
    while not sim.ended:
        pig = sim.state.pig
        if pig.y > 4 and pig.vy > 0:
            sim.gadget("TNT")
            return
        sim.step()
