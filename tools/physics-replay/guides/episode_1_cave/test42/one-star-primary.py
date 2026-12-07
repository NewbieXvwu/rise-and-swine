"""Carry the cave test42 one-star cart down the gap with the front canopy and drive along the floor."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

import math

def play(sim):
    started = False
    folded = False
    reopened = False
    resumed = False
    front_id = None
    rear_id = None
    umbrella_id = None
    initial_y = None
    peak_y = None
    span = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(p for p in state.records if p.kind == "goal")
        wheels = [p for p in state.parts if "Wheel" in p.type]
        if front_id is None:
            front_id = max(wheels, key=lambda p:p.x).id
            rear_id = min(wheels, key=lambda p:p.x).id
            umbrella_id = max(state.parts_of("Umbrella"), key=lambda p:p.x).id
            initial_y = pig.y
            peak_y = pig.y
            span = max(p.x for p in wheels) - min(p.x for p in wheels)
        peak_y = max(peak_y, pig.y)
        front = next(p for p in wheels if p.id == front_id)
        rear = next(p for p in wheels if p.id == rear_id)
        if not started:
            sim.gadget("Engine")
            started = True
        if not folded and pig.y > initial_y + span and front.y < rear.y and front.vy < 0 and rear.vy < 0:
            sim.touch(umbrella_id)
            folded = True
        if folded and not reopened and pig.y < (peak_y + goal.y) / 2 and pig.vy < 0:
            sim.touch(umbrella_id)
            sim.gadget("Engine")
            reopened = True
        if reopened and not resumed and max(front.y, rear.y) < goal.y + span and max(abs(front.vy), abs(rear.vy)) < pig.interactiveRadius:
            sim.gadget("Engine")
            resumed = True
        sim.step()
