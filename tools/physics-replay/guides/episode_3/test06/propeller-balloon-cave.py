"""Rise toward the goal and use opposing propellers to limit sideways drift."""
import math
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 6000


def exposed_balloon(balloons, parts, grid):
    left = grid
    best = None
    for balloon in balloons:
        if balloon.grid[0] != left:
            continue
        for radius in (0.4, 0.7, 0.9):
            for direction in range(8):
                angle = math.pi * direction / 4
                x = balloon.x + balloon.vx * 0.04 + radius * balloon.interactiveRadius * math.cos(angle)
                y = balloon.y + balloon.vy * 0.04 + radius * balloon.interactiveRadius * math.sin(angle)
                clearance = min(balloon.interactiveRadius - math.hypot(x - balloon.x - balloon.vx * delay, y - balloon.y - balloon.vy * delay) for delay in (0, 0.08))
                clearance = min(clearance, min(math.hypot(x - other.x - other.vx * delay, y - other.y - other.vy * delay) - other.interactiveRadius for other in parts if other.id != balloon.id for delay in (0, 0.08)))
                if best is None or clearance > best[0]:
                    best = (clearance, balloon.id, (x, y))
    return best if best is not None and best[0] > 0.01 else None


def play(sim):
    initial = sim.state
    solid = [p for p in initial.parts if p.connectedToPig and p.type != "Balloon"]
    span = max(p.x for p in solid) - min(p.x for p in solid) + 2 * initial.pig.interactiveRadius
    climbed = False
    bag_released = False
    balloon_pending = None
    pending = {}
    descending = False
    last = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        balloons = [p for p in state.parts_of("Balloon") if p.connectedToPig and not p.popped]
        if not bag_released and climbed and pig.x > initial.pig.x + 2 * span:
            if any(p.attached for p in state.parts_of("Sandbag")):
                sim.gadget("Sandbag")
                bag_released = True
        climbed = climbed or pig.y > goal.y - span
        distance = goal.x - pig.x
        cruise = math.sqrt(2 * 9.81 * span)
        desired_speed = min(cruise, max(-cruise, distance * 0.7)) if climbed else 0
        for propeller in [p for p in state.parts_of("Propeller") if p.connectedToPig]:
            if pending.get(propeller.id) == propeller.enabled:
                pending.pop(propeller.id, None)
            push = math.cos(math.radians(propeller.angle))
            desired = push * (desired_speed - pig.vx) > 0.3
            if climbed and push > 0 and distance > span and math.hypot(pig.vx, pig.vy) < pig.interactiveRadius / 20:
                desired = not propeller.enabled
            if propeller.id not in pending and propeller.canBeEnabled and propeller.enabled != desired:
                sim.gadget("Propeller", propeller.direction)
                pending[propeller.id] = desired
        fall_time = (max(0, pig.vy) + math.sqrt(pig.vy * pig.vy + 2 * 9.81 * max(0, pig.y - goal.y))) / 9.81
        descending = descending or (climbed and distance < max(span / 2, max(0, pig.vx) * fall_time))
        if (descending or (bag_released and len(balloons) > 5 and pig.y + max(0, pig.vy) * 0.6 > goal.y + span / 2) or (len(balloons) > 4 and bag_released and pig.y > goal.y + span and pig.x > initial.pig.x + 2 * (goal.x - initial.pig.x) / 5)) and balloons and balloon_pending != len(balloons):
            sent = False
            if len(balloons) >= 5:
                groups = {}
                for balloon in balloons:
                    groups.setdefault(balloon.grid[0], []).append(balloon)
                grid = max(groups) if len(balloons) == 6 else max(groups, key=lambda key: len(groups[key]))
                exposed = exposed_balloon(balloons, [p for p in state.parts if p.active and not p.get("popped", False)], grid)
                if exposed is not None:
                    sim.touch(exposed[1], point=exposed[2])
                    sent = True
            else:
                sim.gadget("Balloon")
                sent = True
            if sent:
                balloon_pending = len(balloons)
                print("release", sim.frame, pig.position, pig.linearVelocity, len(balloons), [(part.grid, part.id) for part in balloons])
        if last is None or math.hypot(pig.x - last[0], pig.y - last[1]) > span / 2:
            print("flight", sim.frame, pig.position, pig.linearVelocity, pig.angle, len(balloons), [(p.type, p.connectedToPig, p.enabled) for p in state.parts if p.type == "Propeller"], max([p.y - pig.y for p in balloons] or [0]))
            last = (pig.x, pig.y)
        sim.step()
    print("end", sim.state.pig.position, sim.state.pig.linearVelocity, sim.state.pig.angle)
