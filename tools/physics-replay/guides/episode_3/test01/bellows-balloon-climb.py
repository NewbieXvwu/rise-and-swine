"""Move beyond the island before dropping ballast, then drift toward the goal."""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3500


def play(sim):
    width = None
    pending_bellows = False
    released_bag = False
    pending_balloon_count = None
    last = None
    climbed = False
    pop_response = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        if width is None:
            width = max(p.x + p.interactiveRadius for p in state.parts) - min(p.x - p.interactiveRadius for p in state.parts)
        bellows = [p for p in state.parts_of("Bellows") if p.connectedToPig]
        balloons = [p for p in state.parts_of("Balloon") if p.connectedToPig and not p.popped]
        bags = [p for p in state.parts_of("Sandbag") if p.attached]
        if bellows and bellows[0].enabled:
            pending_bellows = False
        distance = goal.x - pig.x
        if pig.y > goal.y - pig.interactiveRadius:
            climbed = True
        if state.collectables:
            clearance = max(p.x for p in state.collectables) + width
        else:
            clearance = goal.x - width
        desired_speed = min(2.5, max(0, distance * 0.6))
        if not released_bag:
            desired_speed = min(desired_speed, max(0, (clearance - pig.x) * 0.5))
        elif not climbed:
            desired_speed = 0
        near_goal = abs(distance) < width / 2 and abs(pig.y - goal.y) < width / 3
        if not near_goal and bellows and bellows[0].canBeEnabled and not bellows[0].enabled and not pending_bellows and distance > 0 and pig.vx < desired_speed - 0.2:
            sim.gadget("Bellows")
            pending_bellows = True
        if not released_bag and bags and pig.x > clearance - pig.interactiveRadius and pig.y < goal.y:
            sim.gadget("Sandbag")
            released_bag = True
            print("ballast", sim.frame, pig.position, pig.linearVelocity)
        if pending_balloon_count is not None and len(balloons) < pending_balloon_count:
            pending_balloon_count = None
        if pop_response is not None and pig.vy < pop_response * 0.75:
            pop_response = None
        if not near_goal and len(balloons) > 3 and pending_balloon_count is None and pop_response is None and pig.y > goal.y + (width / 3 if len(balloons) < 5 else 0) and pig.vy > 0.5:
            sim.gadget("Balloon")
            pending_balloon_count = len(balloons)
            pop_response = pig.vy
            print("reduce_lift", sim.frame, pig.position, pig.linearVelocity, len(balloons))
        if last is None or math.hypot(pig.x - last[0], pig.y - last[1]) > width / 2:
            print("flight", sim.frame, pig.position, pig.linearVelocity, pig.angle, len(balloons), sum(p.connectedToPig for p in state.parts))
            last = (pig.x, pig.y)
        sim.step()
