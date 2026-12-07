"""Detach the episode-two one-star vehicle above its goal with the downward gloves."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

import math


def play(sim):
    started = False
    punched = False
    width = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        parts = [part for part in state.parts if part.connectedToPig]
        if width is None:
            width = max(part.x + part.interactiveRadius for part in parts) - min(part.x - part.interactiveRadius for part in parts)
        goal = next(part for part in state.records if part.kind == "goal")
        engines = [part for part in parts if part.get("class") == "Engine"]
        if not started and any(part.canBeEnabled for part in engines):
            sim.gadget("Engine")
            started = True
        gloves = [part for part in state.parts_of("SpringBoxingGlove") if part.connectedToPig]
        inverted = math.cos(math.radians(pig.angle)) < 0
        approach = pig.vx * (goal.x - pig.x) > 0
        if not punched and inverted and approach and pig.y > goal.y and abs(goal.x - pig.x) < width and any(part.canBeEnabled for part in gloves):
            for direction in set(part.direction for part in gloves if part.canBeEnabled):
                sim.gadget("SpringBoxingGlove", direction)
            if any(part.enabled and part.canBeEnabled for part in engines):
                sim.gadget("Engine")
            punched = True
        sim.step()
