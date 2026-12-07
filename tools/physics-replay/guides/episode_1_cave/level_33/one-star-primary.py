"""Keep the car below an axle-derived speed through every rise and landing."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

import math
def play(sim):
    target_speed = None
    pending = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        wheels = [p for p in state.parts if p.type in ("MotorWheel", "NormalWheel") and p.connectedToPig]
        engines = [p for p in state.parts if p.get("class") == "Engine" and p.connectedToPig]
        if target_speed is None and len(wheels) > 1:
            front = max(wheels, key=lambda p:p.x)
            rear = min(wheels, key=lambda p:p.x)
            target_speed = 3 * math.hypot(front.x - rear.x, front.y - rear.y)
        if engines:
            actual = any(p.enabled for p in engines)
            wanted = actual
            speed = math.hypot(pig.vx, pig.vy)
            if speed < target_speed - pig.interactiveRadius:
                wanted = True
            elif speed > target_speed:
                wanted = False
            if pending is not None and actual == pending:
                pending = None
            if pending is None and actual != wanted and any(p.canBeEnabled for p in engines):
                sim.gadget("Engine")
                pending = wanted
        sim.step()
