"""Launch the leftward bottles and switch the fan toward the visible target."""
import math
BLUEPRINT = 'one-star'
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    fired = False
    initial_angle = None
    initial_sign = None
    pending = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        boxes = [b for b in state.collectables if not b.collected]
        target = goal
        if not fired and state.parts_of("CokeBottle"):
            sim.gadget("CokeBottle")
            fired = True
        fans = [p for p in state.parts_of("Fan") if p.connectedToPig]
        if fans:
            fan = fans[0]
            if initial_angle is None:
                initial_angle = fan.angle
                initial_sign = 1 if fan.direction == "Right" else -1
            force_x = initial_sign * math.cos(math.radians(fan.angle - initial_angle))
            desired = force_x * (target.x - pig.x) > 0
            if pending is not None and bool(fan.enabled) == pending:
                pending = None
            if pending is None and bool(fan.enabled) != desired:
                sim.gadget("Fan")
                pending = desired
        sim.step()
