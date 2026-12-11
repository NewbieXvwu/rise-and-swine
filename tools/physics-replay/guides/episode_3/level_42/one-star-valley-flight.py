"""Regulate the climb after taking off, then rise toward the observed goal."""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    started = False
    airborne = False
    pending = None
    initial = sim.state
    height = max(part.grid[1] + part.interactiveRadius for part in initial.parts) - min(part.grid[1] - part.interactiveRadius for part in initial.parts)
    span = max(part.grid[0] + part.interactiveRadius for part in initial.parts) - min(part.grid[0] - part.interactiveRadius for part in initial.parts)
    last = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(record for record in state.records if record.kind == "goal")
        engines = state.parts_of("Engine")
        if not started and state.movementStopped and any(part.canBeEnabled for part in engines):
            sim.gadget("Engine")
            started = True
            pending = True
            print("start", sim.frame, pig.position, pig.linearVelocity)
        props = [part for part in state.parts_of("Propeller") if part.connectedToPig]
        if props:
            prop = props[0]
            if pending is not None and prop.enabled == pending:
                pending = None
            airborne = airborne or (started and prop.enabled and pig.vy > pig.interactiveRadius)
            distance = goal.x - pig.x
            if distance < span and abs(pig.y - goal.y) < pig.interactiveRadius and pig.vy <= 0:
                return
            approach = max(0, min(1, 1 - distance / (5 * span)))
            target_y = goal.y - height + (height + pig.interactiveRadius) * approach
            predicted_y = pig.y + pig.vy * 1.2
            minimum_speed = math.sqrt(2 * 9.81 * height)
            need_speed = pig.vx < minimum_speed and (distance > 3 * span or pig.y < goal.y - pig.interactiveRadius)
            wanted = started and (not airborne or predicted_y < target_y or need_speed)
            if pending is None and started and prop.canBeEnabled and prop.enabled != wanted:
                sim.gadget("Propeller", direction=prop.direction)
                pending = wanted
                print("propeller", wanted, sim.frame, pig.position, pig.linearVelocity, "target", target_y)
        if last is None or math.hypot(pig.x - last[0], pig.y - last[1]) > 8 * pig.interactiveRadius:
            print("flight", sim.frame, pig.position, pig.linearVelocity, pig.angle, pig.angularVelocity)
            last = (pig.x, pig.y)
        sim.step()
