"""Coast above a wheel-based speed limit and turn after the descending front wheel rises."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

import math


def play(sim):
    COLLECT_BOX = False
    started = False
    ready = False
    pending = {}
    phase = 0
    seen_return = False
    width = None
    height = None
    forward = None
    start_x = None
    start_vx = None
    drive_accel = None
    approaching = False
    descending = False
    coasting = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        parts = [part for part in state.parts if part.connectedToPig]
        box = state.collectables[0]
        goal = next(part for part in state.records if part.kind == "goal")
        if width is None:
            width = max(part.x + part.interactiveRadius for part in parts) - min(part.x - part.interactiveRadius for part in parts)
            height = max(part.y + part.interactiveRadius for part in parts) - min(part.y - part.interactiveRadius for part in parts)
            forward = 1 if box.x > pig.x else -1
            start_x = pig.x
            start_vx = pig.vx
        wheels = [part for part in state.parts_of("CartWheel") if part.connectedToPig]
        vx = sum(part.vx for part in wheels) / len(wheels) if wheels else pig.vx
        if drive_accel is None and forward * (pig.x - start_x) >= width:
            change = pig.vx * pig.vx - start_vx * start_vx
            if change > 0:
                drive_accel = change / (2 * abs(pig.x - start_x))
        if phase == 0:
            if COLLECT_BOX and box.collected:
                phase = 1
            elif not COLLECT_BOX and wheels and max(part.y for part in wheels) < box.y + min(part.interactiveRadius for part in wheels):
                phase = 1
        if phase == 1:
            if vx * forward < 0:
                seen_return = True
            if seen_return and wheels and pig.y < box.y - width and (goal.x - pig.x) * forward > 0:
                front = min(wheels, key=lambda part: forward * part.x)
                rear = max(wheels, key=lambda part: forward * part.x)
                radius = min(part.interactiveRadius for part in wheels)
                base = math.hypot(front.x - rear.x, front.y - rear.y)
                rising = base > radius and front.vy - rear.vy > max(math.hypot(pig.vx, pig.vy), math.sqrt(9.81 * radius)) * radius / base
                if front.vy < -math.sqrt(9.81 * radius):
                    descending = True
                if vx * forward > 0 or (descending and front.vy >= 0):
                    phase = 2
        desired = forward
        if phase == 1:
            desired = -forward
        elif phase == 2:
            desired = 1 if goal.x > pig.x else -1
            if abs(goal.x - pig.x) < width and abs(goal.y - pig.y) < height:
                sim.step()
                continue
        radius = min((part.interactiveRadius for part in wheels), default=pig.interactiveRadius)
        limit = math.sqrt(9.81 * width)
        if phase == 0 and COLLECT_BOX:
            leading = max(forward * (part.x - pig.x) + part.interactiveRadius for part in parts)
            if forward * (box.x - pig.x) - leading < width:
                limit = math.sqrt(9.81 * radius)
        if phase == 1 and pig.y < box.y - height:
            limit = math.sqrt(9.81 * radius)
        if vx * desired > limit:
            coasting = True
        elif vx * desired < limit / 2:
            coasting = False
        engines = [part for part in parts if part.get("class") == "Engine"]
        if not started and any(part.canBeEnabled for part in engines):
            sim.gadget("Engine")
            started = True
        if started and any(part.enabled for part in engines):
            ready = True
        if ready:
            groups = {}
            for fan in state.parts_of("Fan"):
                if fan.connectedToPig:
                    groups.setdefault(fan.direction, []).append(fan)
            for direction, group in groups.items():
                wanted = not coasting and sum(-math.cos(math.radians(fan.angle)) for fan in group) * desired > 0
                if direction in pending and all(fan.enabled == pending[direction] for fan in group):
                    del pending[direction]
                if direction not in pending and any(fan.enabled != wanted for fan in group) and any(fan.canBeEnabled for fan in group):
                    sim.gadget("Fan", direction)
                    pending[direction] = wanted
        sim.step()
