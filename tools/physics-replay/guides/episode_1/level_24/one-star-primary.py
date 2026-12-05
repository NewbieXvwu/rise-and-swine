"""Blast the level_24 pig toward the goal with the adjacent TNT.

Observe the initial explosive and press its run-bar control once. Continue
watching the pig while its motion and collisions carry it to the goal.
"""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    fired = False
    while not sim.ended:
        state = sim.state
        if not fired and any(part.active for part in state.parts_of("TNT")):
            sim.gadget("TNT")
            fired = True
        sim.step()
