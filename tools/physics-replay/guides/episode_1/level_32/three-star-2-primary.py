"""Power the level_32 loop and coast toward the goal on the return.

Wait for the vehicle to settle before starting. Observe its excursion away
from the goal and stop the engine when it travels back toward the goal
while descending.
"""
BLUEPRINT = "three-star-2"
TARGET = [1, 2]
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


import math


def play(sim):
    start_x = None
    span = None
    excursion = False
    returning = False
    started = False
    pending = None
    previous_quiet = False
    while not sim.ended:
        state = sim.state
        pig = state.pig
        goal = next(record for record in state.records if record.kind == "goal")
        if start_x is None:
            start_x = pig.x
            span = (max(part.x + part.interactiveRadius for part in state.parts)
                    - min(part.x - part.interactiveRadius for part in state.parts))
        if (pig.x - start_x) * (start_x - goal.x) > 0 and abs(pig.x - start_x) > span:
            excursion = True
        if (excursion and pig.vy < 0
                and pig.vx * (goal.x - pig.x) > 0):
            returning = True
        joined = [part for part in state.parts if part.connectedToPig]
        quiet = all(math.hypot(part.vx, part.vy) < part.interactiveRadius / 100
                    and abs(part.angularVelocity[2]) < 1 / 100 for part in joined)
        if state.movementStopped and quiet and previous_quiet:
            started = True
        previous_quiet = quiet
        engines = [part for part in state.parts
                   if part.get("class") == "Engine" and part.connectedToPig and part.canBeEnabled]
        if engines:
            enabled = any(part.enabled for part in engines)
            if pending is not None and enabled == pending:
                pending = None
            desired = started and not returning
            if pending is None and enabled != desired:
                sim.gadget("Engine")
                pending = desired
        sim.step()
