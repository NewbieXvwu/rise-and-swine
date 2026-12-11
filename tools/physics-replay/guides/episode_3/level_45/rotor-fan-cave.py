"""Climb beside the central island, cross above its box, and land at the goal."""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    pending = {}
    start_x = None
    cruise = None
    climb_x = None
    descent_x = None
    height = None
    phase = 0
    engine_requested = False
    engine_started = False
    last = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(item for item in state.records if item.kind == "goal")
        if start_x is None:
            start_x = pig.x
            height = max(p.y + p.interactiveRadius for p in state.parts) - min(p.y - p.interactiveRadius for p in state.parts)
            high_point = max(state.collectables, key=lambda item: item.y) if state.collectables else goal
            cruise = max(pig.y, goal.y, high_point.y) + height * 1.5
            climb_x = start_x + (high_point.x - start_x) / 4
            descent_x = (high_point.x + goal.x) / 2 + height / 4
        engines = [p for p in state.parts if p.get("class") == "Engine" and p.connectedToPig]
        if not engine_requested and any(p.canBeEnabled for p in engines):
            sim.gadget("Engine")
            engine_requested = True
        if not engine_started:
            if not any(p.enabled for p in engines):
                sim.step()
                continue
            engine_started = True
        if phase == 0 and pig.y >= cruise - height / 4:
            phase = 1
            print("cross", sim.frame, pig.position, pig.linearVelocity)
        if phase == 1 and abs(pig.x - descent_x) < height / 2 and abs(pig.vx) < 1:
            phase = 2
            print("land", sim.frame, pig.position, pig.linearVelocity)
        if phase == 2 and abs(pig.x - goal.x) < height * 0.8 and abs(pig.y - goal.y) < height / 2:
            phase = 3
            print("final_coast", sim.frame, pig.position, pig.linearVelocity)
        if phase == 3:
            sim.step()
            continue
        target_x = climb_x if phase == 0 else descent_x
        if phase == 2 and pig.y < goal.y + height * 1.5:
            target_x = goal.x
        target_y = goal.y + height / 4 if phase == 2 else cruise
        wanted_vx = max(-4, min(4, (target_x - pig.x) * 0.8))
        wanted_vy = max(-3, min(4, (target_y - pig.y) * 0.8))
        horizontal = wanted_vx - pig.vx
        vertical = wanted_vy - pig.vy
        for p in state.parts:
            if p.type not in ("Fan", "Rotor") or not p.canBeEnabled or not p.connectedToPig:
                continue
            key = p.id
            if key in pending:
                if p.enabled == pending[key]:
                    del pending[key]
                else:
                    continue
            if p.type == "Rotor":
                needed = vertical > 0
            else:
                needed = p.direction == "Right" and horizontal > 0.2 or p.direction == "Left" and horizontal < -0.2
            if p.enabled != needed:
                sim.gadget(p.type, p.direction)
                pending[key] = needed
        if last is None or math.hypot(pig.x - last[0], pig.y - last[1]) > height or sim.frame % 300 == 0:
            print("flight", sim.frame, phase, pig.position, pig.linearVelocity, pig.angle,
                  [(p.type, p.direction, p.enabled) for p in state.parts if p.canBeEnabled])
            last = (pig.x, pig.y)
        sim.step()
