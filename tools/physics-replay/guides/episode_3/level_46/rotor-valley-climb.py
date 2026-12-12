"""Lift onto the slope, coast into the valley, then climb toward the goal."""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 6000


def play(sim):
    start = None
    height = None
    waypoint = None
    phase = 0
    pending = None
    last = None
    duck = 0
    landing_duck = 0
    reset_y = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(p for p in state.records if p.kind == "goal")
        if start is None:
            start = (pig.x, pig.y)
            height = max(p.y + p.interactiveRadius for p in state.parts) - min(p.y - p.interactiveRadius for p in state.parts)
            waypoint = max(state.collectables, key=lambda p: p.y) if state.collectables else goal
        engines = [p for p in state.parts if p.get("class") == "Engine" and p.connectedToPig]
        active = any(p.enabled for p in engines)
        if pending is not None and active == pending:
            pending = None
        if phase == 0 and pig.x > start[0] + (waypoint.x - start[0]) / 5:
            phase = 1
            print("coast", sim.frame, pig.position, pig.linearVelocity)
        if phase == 1 and pig.x > start[0] + (waypoint.x - start[0]) * 2 / 3 - height / 3:
            phase = 2
            print("climb", sim.frame, pig.position, pig.linearVelocity)
        if phase == 0:
            wanted_height = waypoint.y - height
        elif phase == 1:
            entry = start[0] + (waypoint.x - start[0]) / 5
            bottom = start[0] + (waypoint.x - start[0]) * 2 / 3
            fraction = max(0, min(1, (pig.x - entry) / (bottom - entry)))
            wanted_height = (waypoint.y - height) * (1 - fraction) + (start[1] + height / 2) * fraction
        else:
            remaining = max(0, goal.x - pig.x - pig.vx / 2) / max(height, goal.x - waypoint.x)
            wanted_height = goal.y + height * min(1.25, 1.45 * remaining - 0.2)
        if phase == 1:
            if active and abs(pig.vx) < 0.2 and abs(pig.vy) < 0.2:
                duck = min(height * 2, duck + pig.interactiveRadius / 8)
            wanted_height -= duck
        if phase == 2 and pig.x > waypoint.x:
            if pig.y > goal.y and active and abs(pig.vx) < 0.3 and abs(pig.vy) < 0.3:
                landing_duck = min(height, landing_duck + pig.interactiveRadius / 8)
            wanted_height -= landing_duck
        predicted_height = pig.y + pig.vy / 2
        wanted = active
        if predicted_height < wanted_height - pig.interactiveRadius / 2:
            wanted = True
        elif predicted_height > wanted_height + pig.interactiveRadius / 2:
            wanted = False
        if math.cos(math.radians(pig.angle)) < 0.2:
            wanted = False
        if phase == 2 and pig.x < waypoint.x and pig.y < goal.y:
            if reset_y is None and active and abs(pig.vx) < 0.05 and abs(pig.vy) < 0.05:
                reset_y = pig.y - height / 2
                print("release_wall", sim.frame, pig.position, pig.angle)
            if reset_y is not None:
                wanted = False
                if pig.y < reset_y or abs((pig.angle + 180) % 360 - 180) < 15 and pig.vy < -1:
                    reset_y = None
        if phase == 2 and pig.x >= goal.x - height:
            wanted = False
        if engines and pending is None and active != wanted:
            sim.gadget("Engine")
            pending = wanted
        if last is None or math.hypot(pig.x - last[0], pig.y - last[1]) > height:
            print("flight", sim.frame, phase, pig.position, pig.linearVelocity, pig.angle, sum(1 for p in state.parts if p.connectedToPig), active)
            last = (pig.x, pig.y)
        sim.step()
