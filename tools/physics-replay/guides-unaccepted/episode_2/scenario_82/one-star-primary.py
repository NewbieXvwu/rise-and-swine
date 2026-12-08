"""Control initial wheel speed in episode_2/scenario_82, then coast from the boxes toward the observed goal."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

import math


def play(sim):
    pending = None
    wanted = True
    collected = False
    span = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        wheels = state.parts_of("StickyWheel")
        goals = [r for r in state.records if r.kind == "goal"]
        if len(wheels) < 2 or not goals:
            sim.step()
            continue
        if span is None:
            span = max(math.hypot(a.x - b.x, a.y - b.y) for a in wheels for b in wheels)
        goal = min(goals, key=lambda r: math.hypot(r.x - pig.x, r.y - pig.y))
        boxes = state.collectables
        if boxes and all(box.collected for box in boxes):
            collected = True
        if not collected:
            speed_limit = math.sqrt(2.0 * 9.81 * span)
            if abs(pig.vx) > speed_limit:
                wanted = False
            elif abs(pig.vx) < speed_limit - pig.interactiveRadius:
                wanted = True
        else:
            direction = 1 if goal.x > pig.x else -1
            height = pig.y - goal.y
            toward = direction * pig.vx
            if height > 0:
                if toward < -pig.interactiveRadius:
                    wanted = False
                elif toward > 0:
                    flight_time = (pig.vy + math.sqrt(pig.vy * pig.vy + 2 * 9.81 * height)) / 9.81
                    landing_x = pig.x + pig.vx * flight_time
                    remaining = direction * (goal.x - landing_x)
                    if remaining < -pig.interactiveRadius:
                        wanted = False
                    elif remaining > pig.interactiveRadius:
                        wanted = True
                elif state.movementStopped:
                    wanted = True
            else:
                wanted = True
        if pending is not None and all(w.enabled == pending for w in wheels):
            pending = None
        if pending is None and all(w.connectedToPig for w in wheels):
            if any(w.enabled != wanted for w in wheels):
                sim.gadget("Engine")
                pending = wanted
        sim.step()
