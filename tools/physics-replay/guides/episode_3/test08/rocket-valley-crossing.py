"""Use the paired rockets first and reserve the red rocket for forward flight."""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 2400


def play(sim):
    initial = sim.state
    span = max(p.x for p in initial.parts) - min(p.x for p in initial.parts) + 2 * initial.pig.interactiveRadius
    red_fired = False
    yellow_seen = False
    yellow_fired = False
    peak_speed = 0
    last = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        red = [p for p in state.parts_of("RedRocket") if p.connectedToPig]
        yellow = [p for p in state.parts_of("Rocket") if p.connectedToPig]
        if not yellow_fired and state.movementStopped and yellow and goal.x > pig.x and math.cos(math.radians(yellow[0].angle)) > 0.5:
            sim.gadget("Rocket", yellow[0].direction)
            yellow_fired = True
            print("yellow", sim.frame, pig.position, pig.linearVelocity, flush=True)
        yellow_seen = yellow_seen or any(p.enabled for p in yellow)
        peak_speed = max(peak_speed, pig.vx)
        if yellow_seen and not any(p.enabled for p in yellow) and not red_fired and red:
            angle = math.radians(red[0].angle)
            predicted = angle + pig.angularVelocity[2] * span / max(pig.interactiveRadius, math.hypot(pig.vx, pig.vy))
            needed = pig.vx < peak_speed * 0.85 or pig.vy > pig.interactiveRadius
            if goal.x - pig.x > span and pig.vx > pig.interactiveRadius and math.cos(angle) > 0.85 and math.cos(predicted) > 0.85 and needed:
                sim.gadget("RedRocket", red[0].direction)
                red_fired = True
                print("red", sim.frame, pig.position, pig.linearVelocity, red[0].angle, flush=True)
        if last is None or math.hypot(pig.x - last[0], pig.y - last[1]) > 8 * pig.interactiveRadius:
            print("travel", sim.frame, [round(pig.x, 3), round(pig.y, 3)],
                  [round(pig.vx, 3), round(pig.vy, 3)], round(pig.angle, 2),
                  "rockets", [(p.type, p.enabled, p.connectedToPig) for p in state.parts if p.type in ("Rocket", "RedRocket")], flush=True)
            last = (pig.x, pig.y)
        sim.step()
