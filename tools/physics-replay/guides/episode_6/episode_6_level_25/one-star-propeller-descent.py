"""Drive the descent and cut thrust when the observed landing reaches the goal."""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 4000


def play(sim):
    started = False
    coasting = False
    landed = False
    pending = None
    initial = sim.state
    span = max(part.grid[0] for part in initial.parts) - min(part.grid[0] for part in initial.parts) + 2 * initial.pig.interactiveRadius
    last = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(record for record in state.records if record.kind == "goal")
        engines = [part for part in state.parts if part.type.startswith("Engine") and part.connectedToPig]
        if not started and state.movementStopped and any(part.canBeEnabled for part in engines):
            started = True
            print("start", sim.frame, pig.position, pig.linearVelocity)
        distance = goal.x - pig.x
        if distance < span and abs(pig.y - goal.y) < pig.interactiveRadius and pig.vx > 0:
            return
        fall_height = max(0, pig.y - goal.y)
        fall_time = max(0, (pig.vy + math.sqrt(pig.vy * pig.vy + 2 * 9.81 * fall_height)) / 9.81)
        landing_x = pig.x + max(0, pig.vx) * (1 - math.exp(-0.4 * fall_time)) / 0.4
        if started and not coasting and pig.vx > pig.interactiveRadius and landing_x >= goal.x - span / 2:
            coasting = True
            print("coast", sim.frame, pig.position, pig.linearVelocity, landing_x)
        if coasting and state.movementStopped:
            landed = True
        if engines:
            engine = engines[0]
            if pending is not None and engine.enabled == pending:
                pending = None
            desired = started and (not coasting or landed)
            if pending is None and engine.canBeEnabled and engine.enabled != desired:
                sim.gadget("Engine")
                pending = desired
                print("engine", desired, sim.frame, pig.position, pig.linearVelocity)
        if last is None or math.hypot(pig.x - last[0], pig.y - last[1]) > 8 * pig.interactiveRadius:
            print("motion", sim.frame, pig.position, pig.linearVelocity, pig.angle, pig.angularVelocity)
            last = (pig.x, pig.y)
        sim.step()
