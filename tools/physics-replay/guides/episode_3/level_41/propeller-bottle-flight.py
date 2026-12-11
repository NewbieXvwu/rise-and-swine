"""Roll with the propeller and use the bottle as the runway begins to descend."""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 2200


def play(sim):
    initial = sim.state
    start_x = initial.pig.x
    span = max(p.x + p.interactiveRadius for p in initial.parts) - min(p.x - p.interactiveRadius for p in initial.parts)
    started = False
    motion_seen = False
    fired = False
    pending = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        props = [p for p in state.parts_of("Propeller") if p.connectedToPig]
        bottles = [p for p in state.parts_of("SodaBottle") if p.connectedToPig]
        speed = math.hypot(pig.vx, pig.vy)
        motion_seen = motion_seen or speed > pig.interactiveRadius
        if not started and (state.movementStopped or (motion_seen and speed < pig.interactiveRadius / 4)):
            started = True
            print("start", sim.frame, pig.position, pig.linearVelocity, flush=True)
        if props:
            prop = props[0]
            if pending is not None and prop.enabled == pending:
                pending = None
            desired = started and pig.x < goal.x
            if pending is None and prop.canBeEnabled and prop.enabled != desired:
                sim.gadget("Propeller", direction=prop.direction)
                pending = desired
                print("propeller", desired, sim.frame, pig.position, pig.linearVelocity, flush=True)
        if started and not fired and bottles and pig.x - start_x > span and pig.vy < -pig.interactiveRadius / 4 and math.cos(math.radians(bottles[0].angle)) > 0:
            sim.gadget("SodaBottle", direction=bottles[0].direction)
            fired = True
            print("boost", sim.frame, pig.position, pig.linearVelocity, flush=True)
        if sim.frame % 100 == 0:
            print("flight", sim.frame, pig.position, pig.linearVelocity, "angle", pig.angle, "bottle", [(p.enabled, p.connectedToPig) for p in state.parts_of("SodaBottle")], flush=True)
        sim.step()
