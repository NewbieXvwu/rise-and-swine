"""Cross below the high waypoint, then descend toward the goal.

The waypoint, launch height and contraption height define a cruise
altitude. Engine switches follow projected vertical motion, and the coast begins
when the ballistic descent is projected to reach the goal horizontally.
"""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    cruise = None
    height = None
    direction = None
    pending = None
    descending = False
    last = None
    switches = 0
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(record for record in state.records if record.kind == "goal")
        engines = [part for part in state.parts if part.get("class") == "Engine" and part.connectedToPig]
        if height is None:
            height = max(part.y + part.interactiveRadius for part in state.parts) - min(part.y - part.interactiveRadius for part in state.parts)
            waypoint = max([goal.y, pig.y] + [item.y for item in state.collectables])
            cruise = (max(goal.y, pig.y) + waypoint) / 2 + height * 1.5
            direction = 1 if goal.x > pig.x else -1
        active = any(part.enabled for part in engines)
        if pending is not None and active == pending:
            pending = None
        vertical_gap = max(0, pig.y - goal.y)
        fall_time = (pig.vy + math.sqrt(pig.vy * pig.vy + 2 * 9.81 * vertical_gap)) / 9.81
        landing_x = pig.x + pig.vx * fall_time
        if direction * (landing_x - goal.x) >= -height / 2:
            descending = True
        target_height = min(cruise, goal.y + max(0, direction * (goal.x - pig.x)))
        projected_height = pig.y + pig.vy
        wanted = active
        if descending:
            wanted = False
        elif projected_height < target_height - pig.interactiveRadius / 2:
            wanted = True
        elif projected_height > target_height + pig.interactiveRadius / 2:
            wanted = False
        if pending is None and active != wanted and engines:
            switches += 1
            if switches <= 8 or switches % 20 == 0:
                print("engine", sim.frame, wanted, pig.position, pig.linearVelocity, "landing", landing_x, "cruise", cruise)
            sim.gadget("Engine")
            pending = wanted
        if last is None or math.hypot(pig.x - last[0], pig.y - last[1]) > height:
            print("motion", sim.frame, pig.position, pig.linearVelocity, pig.angle)
            last = (pig.x, pig.y)
        sim.step()
