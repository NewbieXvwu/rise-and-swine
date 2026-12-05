"""Use the box position and the observed velocity to reduce an overshooting jump."""
BLUEPRINT = "three-star"
TARGET = [1, 2]
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

import math


def play(sim):
    pending = None
    span = None
    collector_aligned = False
    front_id = None
    while not sim.ended:
        state = sim.state
        pig = state.pig
        engines = [part for part in state.parts if part.get("class") == "Engine"]
        if not engines:
            sim.step()
            continue
        engine = engines[0]
        if span is None:
            span = max(part.x for part in state.parts) - min(part.x for part in state.parts)
            front_id = max(state.parts_of("CartWheel"), key=lambda p: p.x).id
        boxes = [box for box in state.collectables if not box.get("collected", False)]
        desired = True
        if boxes and not collector_aligned:
            box = min(boxes, key=lambda item: abs(item.x - pig.x))
            discriminant = pig.vy * pig.vy + 2 * 9.81 * (pig.y - box.y)
            if discriminant >= 0:
                flight = (pig.vy + math.sqrt(discriminant)) / 9.81
                predicted = pig.x + pig.vx * max(0, flight)
                clearance = pig.interactiveRadius if engine.enabled else span
                desired = predicted + clearance < box.x
            collector = next((p for p in state.parts_of("CartWheel") if p.id == front_id and p.connectedToPig), None)
            if collector and collector.x >= box.x and collector.vy < 0:
                collector_aligned = True
                desired = True
        if pending is not None:
            if engine.enabled == pending:
                pending = None
        if pending is None and engine.canBeEnabled and engine.enabled != desired:
            sim.gadget("Engine")
            pending = desired
        sim.step()
