"""Keep forward speed through the low passage and approach the observed goal."""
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
    recovery = None
    recovering_from = None
    cleared_low_entry = False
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
            cleared_low_entry = cleared_low_entry or pig.y > goal.y + 2 * height
            minimum_speed = math.sqrt((2 if cleared_low_entry else 3) * 9.81 * height)
            need_speed = pig.vx < minimum_speed and (distance > 3 * span or pig.y < goal.y - pig.interactiveRadius)
            if recovering_from is not None and (math.hypot(pig.x - recovering_from[0], pig.y - recovering_from[1]) > pig.interactiveRadius / 4 or abs(pig.angularVelocity[2]) > pig.interactiveRadius / 20):
                recovering_from = None
            if recovery is None and recovering_from is None and started and pig.x - initial.pig.x > span and prop.enabled and math.hypot(pig.vx, pig.vy) < pig.interactiveRadius / 4:
                recovery = (pig.x, pig.y, pig.angle)
                print("coast-until-free", sim.frame, pig.position, pig.linearVelocity, pig.angle, flush=True)
            if recovery is not None:
                turned = abs((pig.angle - recovery[2] + 180) % 360 - 180) > 20
                shifted = pig.y < recovery[1] - pig.interactiveRadius / 2 or pig.x < recovery[0] - pig.interactiveRadius / 2
                settled = not prop.enabled and abs(pig.vy) < pig.interactiveRadius / 64 and abs(pig.angularVelocity[2]) < pig.interactiveRadius / 64
                if turned or shifted or settled:
                    recovering_from = (pig.x, pig.y)
                    recovery = None
                    print("free", sim.frame, pig.position, pig.linearVelocity, pig.angle, flush=True)
            wanted = recovery is None and started and (not airborne or predicted_y < target_y or need_speed)
            if recovering_from is not None and math.hypot(pig.vx, pig.vy) < pig.interactiveRadius / 20:
                wanted = not prop.enabled
            if pending is None and started and prop.canBeEnabled and prop.enabled != wanted:
                sim.gadget("Propeller", direction=prop.direction)
                pending = wanted
        if last is None or math.hypot(pig.x - last[0], pig.y - last[1]) > 8 * pig.interactiveRadius:
            print("flight", sim.frame, pig.position, pig.linearVelocity, pig.angle, pig.angularVelocity)
            last = (pig.x, pig.y)
        if sim.frame % 500 == 0:
            print("sample", sim.frame, pig.position, pig.linearVelocity, pig.angle,
                  [(p.type, p.enabled, p.connectedToPig) for p in state.parts if p.type in ("Propeller", "Engine")], flush=True)
        sim.step()
