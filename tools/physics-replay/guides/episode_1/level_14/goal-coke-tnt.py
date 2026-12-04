"""Lift with the bottles and use the goal's live height to trigger the TNT.

Use the lower extent of the assembled cart as a margin below the live goal
height. Detonate when the rising pig reaches that margin, then follow the flight.
"""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    state = sim.state
    pig = state.pig
    clearance = pig.y - min(part.y - part.interactiveRadius for part in state.parts)
    fired = False
    burst = False
    while not sim.ended:
        state = sim.state
        pig = state.pig
        goal = next(record for record in state.records if record.kind == "goal")
        if not fired and state.parts_of("CokeBottle"):
            sim.gadget("CokeBottle")
            fired = True
        if not burst and pig.vy > 0 and pig.y + clearance >= goal.y and state.parts_of("TNT"):
            sim.gadget("TNT")
            burst = True
        sim.step()
