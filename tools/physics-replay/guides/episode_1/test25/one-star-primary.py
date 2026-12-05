"""Descend with open umbrellas and fire the bottle from rest near the goal height.

Observe the goal, the live bottle orientation and the cart's initial height.
Use the bottle after a complete descent and fold the umbrellas once it fires.
"""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

import math


def play(sim):
    height = None
    fired = False
    folded = False
    while not sim.ended:
        state = sim.state
        pig = state.pig
        goal = next(record for record in state.records if record.kind == "goal")
        if height is None:
            height = max(part.y + part.interactiveRadius for part in state.parts) - min(part.y - part.interactiveRadius for part in state.parts)
        bottles = [bottle for bottle in state.parts_of("CokeBottle") if bottle.connectedToPig]
        if not fired and bottles and state.movementStopped and abs(pig.y - goal.y) < height:
            bottle = bottles[0]
            horizontal = math.cos(bottle.angle * math.pi / 180)
            if horizontal * (goal.x - pig.x) > 0:
                sim.gadget("CokeBottle", bottle.direction)
                fired = True
        umbrellas = [umbrella for umbrella in state.parts_of("Umbrella") if umbrella.connectedToPig]
        if (fired and not folded and any(bottle.enabled for bottle in bottles)
                and umbrellas and all(not umbrella.enabled for umbrella in umbrellas)):
            sim.gadget("Umbrella", "Up")
            folded = True
        sim.step()
