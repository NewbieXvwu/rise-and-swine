"""Climb over the box island and land on the slope beside the goal."""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 4500


def play(sim):
    initial = sim.state
    body = [p for p in initial.parts if p.type not in ("Balloon", "Sandbag")]
    width = max(p.x + p.interactiveRadius for p in body) - min(p.x - p.interactiveRadius for p in body)
    height = max(p.y + p.interactiveRadius for p in body) - min(p.y - p.interactiveRadius for p in body)
    ballast = False
    crossing = False
    landing = False
    landed = False
    fall_speed = 0
    pending = False
    release_count = None
    last = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        box = max(state.collectables, key=lambda p: p.y)
        if not ballast and state.parts_of("Sandbag") and pig.y < box.y + 5 * height:
            sim.gadget("Sandbag")
            ballast = True
        if pig.y > box.y + 5 * height:
            crossing = True
        target_x = goal.x + width
        if crossing and pig.x > goal.x + width * 0.8 and pig.vx < 1:
            landing = True
        if landing:
            fall_speed = min(fall_speed, pig.vy)
            if fall_speed < -pig.interactiveRadius and abs(pig.vy) < pig.interactiveRadius / 5:
                landed = True
        desired = min(3, max(0, (target_x - pig.x) * 0.6)) if crossing and not landing else 0
        for bellows in state.parts_of("Bellows"):
            if not bellows.connectedToPig:
                continue
            if pending and bellows.enabled:
                pending = False
            if crossing and not landing and not pending and bellows.canBeEnabled and not bellows.enabled and desired - pig.vx > 0.3:
                sim.gadget("Bellows", bellows.direction)
                pending = True
        balloons = [p for p in state.parts_of("Balloon") if p.connectedToPig and not p.popped]
        near_goal = pig.x < goal.x + width / 2 and pig.y < box.y
        reserve = 0 if landing and near_goal else 2 if landing and (pig.y < goal.y + 2 * height or landed) else 4 if crossing else 5
        if landing and landed and not near_goal and abs(pig.vx) < pig.interactiveRadius / 4 and abs(pig.vy) < pig.interactiveRadius / 4:
            reserve = 0
        if len(balloons) > reserve and release_count != len(balloons):
            sim.gadget("Balloon")
            release_count = len(balloons)
            print("release", sim.frame, pig.position, pig.linearVelocity, len(balloons), flush=True)
        key = (crossing, landing, len(balloons))
        if key != last or sim.frame % 150 == 0 and sim.frame < 2100:
            print("route", sim.frame, pig.position, pig.linearVelocity, key,
                  [(p.type, p.angle, p.enabled, p.connectedToPig) for p in state.parts if p.type in ("Bellows", "Sandbag")], flush=True)
            last = key
        sim.step()
