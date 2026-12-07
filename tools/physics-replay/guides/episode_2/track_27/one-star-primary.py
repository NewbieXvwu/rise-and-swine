"""Punch while the descending cart is one vehicle width above the visible box."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

import math
def play(sim):
    pressed = False
    width = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        if width is None:
            width = max(p.x for p in state.parts) - min(p.x for p in state.parts) + 2 * pig.interactiveRadius
        box = next((r for r in state.collectables if r.active and not r.collected), None)
        gloves = [p for p in state.parts if p.type == "SpringBoxingGlove" and p.active and p.connectedToPig and p.canBeEnabled]
        if not pressed and box and pig.y < box.y + width and pig.vy < 0:
            for glove in gloves:
                angle = math.radians(glove.angle + 90)
                if math.sin(angle) > 0 and math.cos(angle) * (goal.x - pig.x) > 0:
                    sim.gadget("SpringBoxingGlove")
                    pressed = True
                    break
        sim.step()
