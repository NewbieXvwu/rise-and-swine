"""Drive the motor wheel downhill with the available engine.

Observe the cart rolling under gravity before requesting the engine's
run-bar button, so initial wheel contact has already settled.
"""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    started = False
    closest = float("inf")
    near = None
    last = None
    while not sim.ended:
        state = sim.state
        if not state.parts_of("Pig"):
            break
        pig = state.pig
        goal = next(part for part in state.records if part.kind == "goal")
        last = (pig.position, pig.linearVelocity)
        distance = math.hypot(goal.x - pig.x, goal.y - pig.y)
        if distance < closest:
            closest = distance
            near = last
        engines = [part for part in state.parts if part.get("class") == "Engine" and part.connectedToPig]
        if not started and pig.vx > pig.interactiveRadius and any(part.canBeEnabled and not part.enabled for part in engines):
            print("start", pig.position, pig.linearVelocity)
            sim.gadget("Engine")
            started = True
        sim.step()
    print("drive", "started", started, "closest", closest, "near", near, "last", last)
