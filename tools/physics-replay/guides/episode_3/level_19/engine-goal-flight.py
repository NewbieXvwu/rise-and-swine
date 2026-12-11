"""Fly across the hills, then cut power for the observed goal's landing approach."""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 2200


def play(sim):
    pending = None
    descending = False
    approach_speed = None
    landed = False
    while not sim.ended:
        state = sim.state
        pig = state.pig
        goal = next(r for r in state.records if r["kind"] == "goal")
        parts = [p for p in state.parts if p.connectedToPig]
        span = max(p.x for p in parts) - min(p.x for p in parts) + 2 * pig.interactiveRadius
        height = max(0, pig.y - goal.y)
        fall_time = (pig.vy + math.sqrt(pig.vy * pig.vy + 2 * 9.81 * height)) / 9.81
        distance = goal.x - pig.x
        if not descending and distance <= max(0, pig.vx) * max(0, fall_time) * 1.5 + span:
            descending = True
            approach_speed = max(math.sqrt(2 * 9.81 * pig.interactiveRadius), pig.vx / 2)
            print("approach", sim.frame, pig.position, pig.linearVelocity, fall_time, flush=True)
        if descending and (state.movementStopped or pig.y <= goal.y + pig.interactiveRadius):
            landed = True
        engines = [p for p in parts if p.type.startswith("Engine")]
        if engines:
            engine = engines[0]
            if pending is not None and engine.enabled == pending:
                pending = None
            desired = engine.enabled
            if distance <= 0:
                desired = False
            elif not descending or landed:
                desired = True
            elif pig.vx < approach_speed - pig.interactiveRadius / 2:
                desired = True
            elif pig.vx > approach_speed + pig.interactiveRadius / 2:
                desired = False
            if pending is None and engine.canBeEnabled and engine.enabled != desired:
                sim.gadget("Engine")
                pending = desired
                print("engine", desired, sim.frame, pig.position, pig.linearVelocity, flush=True)
        if sim.frame % 100 == 0:
            print("flight", sim.frame, pig.position, pig.linearVelocity, "angle", pig.angle, flush=True)
        sim.step()
