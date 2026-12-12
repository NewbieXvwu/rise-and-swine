"""Drive across the ridge, then coast down toward the goal after leaving it."""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 4000


def play(sim):
    initial = sim.state
    span = max(p.x + p.interactiveRadius for p in initial.parts) - min(p.x - p.interactiveRadius for p in initial.parts)
    safe_speed = math.sqrt(2 * 9.81 * initial.pig.interactiveRadius)
    started = False
    falling = False
    lower_drive_x = None
    returning_down = False
    furthest_x = None
    pending = None
    fired = set()
    last = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        engines = [p for p in state.parts_of("Engine") if p.connectedToPig]
        if not started and state.movementStopped:
            started = True
        distance = goal.x - pig.x
        height = pig.y - goal.y
        if started and pig.vy < -pig.interactiveRadius and distance < 0:
            falling = True
        if falling and lower_drive_x is None and height < 2 * span:
            lower_drive_x = pig.x
        if lower_drive_x is not None:
            furthest_x = pig.x if furthest_x is None else max(furthest_x, pig.x)
            climbed = pig.x - lower_drive_x > 2 * span and height > 2 * span and pig.vy > safe_speed
            rolled_back = furthest_x - lower_drive_x > 2 * span and furthest_x - pig.x > pig.interactiveRadius and pig.vx < -pig.interactiveRadius
            if climbed or rolled_back:
                returning_down = True
        if engines:
            engine = engines[0]
            if pending is not None and engine.enabled == pending:
                pending = None
            wanted = started and (not falling or lower_drive_x is not None and not returning_down)
            if pending is None and engine.canBeEnabled and engine.enabled != wanted:
                sim.gadget("Engine", engine.direction)
                pending = wanted
                print("engine", wanted, sim.frame, pig.position, pig.linearVelocity, flush=True)
        rockets = [p for p in state.parts_of("Rocket") if p.connectedToPig and p.id not in fired]
        if falling and rockets and distance < -pig.interactiveRadius:
            rocket = min(rockets, key=lambda p: p.x)
            heading = math.cos(math.radians(rocket.angle))
            first = not fired and height > span / 2 and distance * heading > pig.interactiveRadius
            burning = any(p.enabled and p.connectedToPig for p in state.parts_of("Rocket") if p.id in fired)
            returning = fired and not burning and returning_down and pig.vx < -pig.interactiveRadius and height < 2 * span and heading < -0.8
            if first or returning:
                if fired:
                    sim.gadget("Rocket", rocket.direction)
                else:
                    sim.touch(rocket.id)
                fired.add(rocket.id)
                print("recover", sim.frame, rocket.id, pig.position, pig.linearVelocity, rocket.angle, flush=True)
        if last is None or math.hypot(pig.x - last[0], pig.y - last[1]) > span:
            print("travel", sim.frame, [round(pig.x, 3), round(pig.y, 3)],
                  [round(pig.vx, 3), round(pig.vy, 3)], round(pig.angle, 2), "falling", falling,
                  "engine", [(p.enabled, p.connectedToPig) for p in state.parts_of("Engine")], flush=True)
            last = (pig.x, pig.y)
        if sim.frame % 500 == 0:
            print("sample", sim.frame, pig.position, pig.linearVelocity, pig.angle,
                  [(p.id, p.enabled, p.connectedToPig) for p in state.parts_of("Rocket")], flush=True)
        sim.step()
