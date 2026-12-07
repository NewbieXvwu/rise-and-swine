"""Pump the bellows toward the goal and observe each stroke."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

import math

def play(sim):
    pending = set()
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        target = next(r for r in state.records if r.kind == "goal")
        dx = target.x - state.pig.x
        for part in state.parts_of("Bellows"):
            if part.enabled:
                pending.discard(part.id)
            if part.connectedToPig and part.canBeEnabled and not part.enabled and part.id not in pending and dx * math.cos(math.radians(part.angle)) > 0:
                sim.gadget("Bellows", part.direction)
                pending.add(part.id)
        sim.step()
