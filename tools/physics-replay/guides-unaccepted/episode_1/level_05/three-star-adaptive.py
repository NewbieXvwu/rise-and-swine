"""Collect the box, then brake loose support pieces beneath the flying pig.

Pump the attached cart toward the box until the TNT sends the pig toward the
goal. A loose wheel can still lift and accelerate the pig after that rebound.
When a piece connected to the bellows remains directly beneath the pig, pump
only while the bellows points against travel to the goal. This pulls the loose
support back. Every press is acknowledged by the observed enabled state.
"""
import math

BLUEPRINT = "three-star"
TARGET = [1, 2]
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    pending = False
    returning = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(record for record in state.records if record.kind == "goal")
        if any(box.collected for box in state.collectables) and pig.vx * (goal.x - pig.x) > 0:
            returning = True
        bellows = state.parts_of("Bellows")
        if any(part.enabled for part in bellows):
            pending = False
        if not pending:
            for part in bellows:
                if not part.active or not part.canBeEnabled or part.enabled:
                    continue
                act = part.connectedToPig and not returning
                if not part.connectedToPig:
                    supported = any(
                        member.component == part.component and member.y < pig.y
                        and (member.x - pig.x) ** 2 + (member.y - pig.y) ** 2
                        <= (member.interactiveRadius + pig.interactiveRadius) ** 2
                        for member in state.parts
                    )
                    force_x = math.cos(math.radians(part.angle))
                    act = supported and force_x * (goal.x - pig.x) < 0
                if act:
                    sim.gadget("Bellows")
                    pending = True
                    break
        sim.step()
