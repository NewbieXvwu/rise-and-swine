"""Trim the fan-side balloons during the high fall and steer by observed motion."""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 4000


def play(sim):
    initial = sim.state
    initial_x = initial.pig.x
    initial_y = initial.pig.y
    trim_ids = {p.id for p in initial.parts_of("Balloon") if p.x < initial.pig.x}
    leaving = False
    trimming = False
    bottom = False
    settled = False
    pending = None
    touched = set()
    release_count = None
    last_count = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        box = state.collectables[0]
        balloons = [p for p in state.parts_of("Balloon") if p.connectedToPig and not p.popped]
        if not leaving and pig.x >= initial_x + (goal.x - initial_x) * 0.8:
            leaving = True
        if leaving and pig.x > goal.x and pig.y < initial_y - 2 * pig.interactiveRadius:
            trimming = True
        if leaving and (pig.y < box.y + pig.interactiveRadius or pig.x < (initial_x + box.x) / 2):
            bottom = True
        if trimming:
            left_balloons = [p for p in balloons if p.id in trim_ids]
            candidates = [p for p in left_balloons if p.id not in touched]
            if len(left_balloons) > 1 and candidates and all(state.get(p) is None or state.get(p).popped for p in touched):
                part = min(candidates, key=lambda p: p.id)
                sim.touch(part.id)
                touched.add(part.id)
                print("trim-left", sim.frame, pig.position, part.id, part.position, flush=True)
        target_x = goal.x if bottom else box.x if leaving else goal.x + abs(goal.x - initial_x)
        limit = 0.5 if leaving and not bottom else 2
        desired_speed = max(-limit, min(limit, (target_x - pig.x) * 0.8))
        error = desired_speed - pig.vx
        fans = [p for p in state.parts_of("Fan") if p.connectedToPig and p.canBeEnabled]
        for fan in fans:
            if pending is not None:
                if fan.enabled == pending:
                    pending = None
                else:
                    continue
            push = -math.cos(math.radians(fan.angle))
            upward = -math.sin(math.radians(fan.angle))
            needed = push * error > 0.2 or bottom and upward > 0.5 or trimming and upward > 0 and pig.vy < -pig.interactiveRadius
            if needed != fan.enabled:
                sim.gadget("Fan", fan.direction)
                pending = needed
            if bottom and abs((fan.angle - 180 + 180) % 360 - 180) < 30:
                settled = True
        if settled and balloons and release_count != len(balloons):
            sim.gadget("Balloon")
            release_count = len(balloons)
            print("release", sim.frame, pig.position, len(balloons), flush=True)
        if sim.frame % 100 == 0 and sim.frame < 2000 or len(balloons) != last_count:
            print("route", sim.frame, [round(pig.x, 3), round(pig.y, 3)],
                  [round(pig.vx, 3), round(pig.vy, 3)], "body-angle", round(pig.angle, 2),
                  "omega", round(pig.angularVelocity[2], 3), "balloons", [p.id for p in balloons],
                  "fan", [(round(p.angle, 2), p.enabled, p.connectedToPig) for p in state.parts_of("Fan")],
                  "leaving", leaving, "trimming", trimming, "bottom", bottom, flush=True)
            last_count = len(balloons)
        if not fans and state.movementStopped:
            return
        sim.step()
