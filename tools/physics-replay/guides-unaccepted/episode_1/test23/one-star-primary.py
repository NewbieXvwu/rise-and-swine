"""Cross the gap with upward bottles and reopen the umbrellas for the descent.

Detect the slope from live wheel positions, then launch when it levels out.
Observe bottle completion before reopening the umbrellas. Keep the side bottle
for a stop near the goal height.
"""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

import math


def play(sim):
    folded = False
    steep = False
    fired = False
    coke_observed = False
    reopened = False
    soda_fired = False
    final_fold = False
    height = None
    while not sim.ended:
        state = sim.state
        pig = state.pig
        goal = next(record for record in state.records if record.kind == "goal")
        umbrellas = state.parts_of("Umbrella")
        if height is None:
            height = max(part.y + part.interactiveRadius for part in state.parts) - min(part.y - part.interactiveRadius for part in state.parts)
        if not folded and umbrellas:
            sim.gadget("Umbrella")
            folded = True
        wheels = [part for part in state.parts_of("CartWheel") if part.connectedToPig]
        if wheels:
            separation = max(part.y for part in wheels) - min(part.y for part in wheels)
            if separation > max(part.interactiveRadius for part in wheels):
                steep = True
            if steep and not fired and separation <= min(part.interactiveRadius for part in wheels) / 2:
                sim.gadget("CokeBottle")
                fired = True
        coke = state.parts_of("CokeBottle")
        if fired and any(part.enabled for part in coke):
            coke_observed = True
        if coke_observed and not reopened and all(not part.enabled for part in coke):
            sim.gadget("Umbrella")
            reopened = True
        soda = [part for part in state.parts_of("SodaBottle") if part.connectedToPig]
        if reopened and not soda_fired and soda and state.movementStopped and abs(pig.y - goal.y) < height:
            if math.cos(soda[0].angle * math.pi / 180) * (goal.x - pig.x) > 0:
                sim.gadget("SodaBottle")
                soda_fired = True
        if soda_fired and not final_fold and any(part.enabled for part in soda):
            sim.gadget("Umbrella")
            final_fold = True
        sim.step()
