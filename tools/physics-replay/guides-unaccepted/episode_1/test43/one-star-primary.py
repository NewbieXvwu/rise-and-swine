"""Reach test43's goal by moderating wheel speed and coasting as the front axle lifts."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

import math


def play(sim):
    pending = None
    released = False
    height = None
    span = None
    initial_pig_y = None
    front_id = None
    rear_id = None
    ground_drive = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        box = state.collectables[0]
        goal = next(part for part in state.records if part.kind == "goal")
        wheels = [part for part in state.parts_of("MotorWheel") if part.connectedToPig]
        if height is None:
            initial_pig_y = pig.y
            front_id = max(wheels, key=lambda part: part.x).id
            rear_id = min(wheels, key=lambda part: part.x).id
            parts = [part for part in state.parts if part.connectedToPig]
            height = max(part.y + part.interactiveRadius for part in parts) - min(
                part.y - part.interactiveRadius for part in parts)
            span = max(part.x + part.interactiveRadius for part in parts) - min(part.x - part.interactiveRadius for part in parts)
        if abs(goal.x - pig.x) < span and abs(goal.y - pig.y) < height:
            sim.step()
            continue
        direction = 1 if goal.x > box.x else -1
        front = next((part for part in wheels if part.id == front_id), None)
        rear = next((part for part in wheels if part.id == rear_id), None)
        if front and rear and pig.y > initial_pig_y + pig.interactiveRadius and pig.vy < 0 and front.y < rear.y:
            released = True
        engines = [part for part in state.parts if part.get("class") == "Engine" and part.connectedToPig]
        actual = any(part.enabled for part in engines)
        wanted = actual
        if released and front and rear:
            vx = (front.vx + rear.vx) / 2
            vy = (front.vy + rear.vy) / 2
            speed = math.hypot(vx, vy)
            radius = min(front.interactiveRadius, rear.interactiveRadius)
            lift = (front.y - rear.y) * vx - (front.x - rear.x) * vy
            if speed < math.sqrt(9.81 * radius):
                wanted = True
            elif lift > radius * speed:
                wanted = False
            elif lift < radius * speed / 2:
                wanted = True
        elif wheels:
            radius = min(part.interactiveRadius for part in wheels)
            speed = math.hypot(pig.vx, pig.vy)
            if speed > math.sqrt(2 * 9.81 * radius):
                wanted = False
            elif speed < math.sqrt(9.81 * radius):
                wanted = True
        if released and front and rear:
            if max(front.y, rear.y) < goal.y + height and abs(goal.x - pig.x) < abs(box.x - pig.x):
                ground_drive = True
        if ground_drive and front and rear:
            radius = min(front.interactiveRadius, rear.interactiveRadius)
            wanted = actual
            wheelbase = math.hypot(front.x - rear.x, front.y - rear.y)
            rate_limit = max(math.hypot(pig.vx, pig.vy), math.sqrt(9.81 * radius)) * radius / wheelbase
            if front.vy - rear.vy > rate_limit or front.y - rear.y > radius:
                wanted = False
            elif front.y - rear.y < radius / 2 and front.vy - rear.vy <= rate_limit:
                wanted = True
        if pending is not None and actual == pending:
            pending = None
        if pending is None and actual != wanted and any(part.canBeEnabled for part in engines):
            sim.gadget("Engine")
            pending = wanted
        sim.step()
