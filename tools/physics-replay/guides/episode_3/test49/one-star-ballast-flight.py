"""Keep the ballast during the climb and cross beneath the overhead island."""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 9000


def play(sim):
    initial = sim.state
    body = [p for p in initial.parts if p.type not in ("Balloon", "Sandbag")]
    height = max(p.y + p.interactiveRadius for p in body) - min(p.y - p.interactiveRadius for p in body)
    initial_balloons = len(initial.parts_of("Balloon"))
    crossing = False
    landing = False
    ballast = False
    pending = None
    release_count = None
    last = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        cruise_y = max([goal.y] + [p.y for p in state.collectables]) + height
        balloons = [p for p in state.parts_of("Balloon") if p.connectedToPig and not p.popped]
        if pig.y > cruise_y:
            crossing = True
        if crossing and len(balloons) < initial_balloons and not ballast and state.parts_of("Sandbag"):
            sim.gadget("Sandbag")
            ballast = True
        delta_y = max(0, pig.y - goal.y)
        fall_time = (pig.vy + math.sqrt(pig.vy * pig.vy + 2 * 9.81 * delta_y)) / 9.81
        dx = goal.x - pig.x
        if crossing and pig.y > goal.y and dx < max(0, pig.vx) * fall_time + pig.interactiveRadius:
            landing = True
        desired = min(4, max(0, dx / max(0.4, fall_time) if landing else dx * 0.8)) if crossing else 0
        for fan in state.parts_of("Fan"):
            if not fan.connectedToPig or not fan.canBeEnabled:
                continue
            if pending is not None:
                if fan.enabled == pending:
                    pending = None
                else:
                    continue
            needed = -math.cos(math.radians(fan.angle)) * (desired - pig.vx) > 0.2
            if needed != fan.enabled:
                sim.gadget("Fan", fan.direction)
                pending = needed
        if landing and balloons and release_count != len(balloons):
            sim.gadget("Balloon")
            release_count = len(balloons)
        key = (crossing, landing, ballast, len(balloons))
        if key != last or sim.frame % 200 == 0 and sim.frame < 7500:
            print("route", sim.frame, pig.position, pig.linearVelocity, key,
                  [(p.angle, p.enabled, p.connectedToPig) for p in state.parts_of("Fan")], flush=True)
            last = key
        sim.step()
