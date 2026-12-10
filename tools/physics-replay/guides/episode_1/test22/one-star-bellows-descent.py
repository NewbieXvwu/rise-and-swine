"""Glide with open umbrellas and pump toward the live goal.

Observe the bellows stroke before requesting another. Stop issuing new
inputs just before the goal, allowing an outstanding stroke to finish.
"""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    pending = False
    span = None
    pumps = 0
    broke = False
    coasting = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(item for item in state.records if item.kind == "goal")
        if span is None:
            span = max(part.x + part.interactiveRadius for part in state.parts) - min(part.x - part.interactiveRadius for part in state.parts)
        near_goal = abs(goal.x - pig.x) < span / 2 + pig.interactiveRadius and abs(goal.y - pig.y) < span
        if near_goal and not coasting:
            print("coast", sim.frame, pig.position, pig.linearVelocity)
            coasting = True
        bellows = [part for part in state.parts_of("Bellows") if part.connectedToPig]
        if pending and any(part.enabled for part in bellows):
            pending = False
        if not near_goal and not pending:
            for part in bellows:
                towards_goal = math.cos(math.radians(part.angle)) * (goal.x - pig.x) > 0
                if part.canBeEnabled and not part.enabled and towards_goal:
                    sim.gadget("Bellows", part.direction)
                    pending = True
                    pumps += 1
                    if pumps < 8:
                        print("pump", sim.frame, pig.position, pig.linearVelocity)
                    break
        if state.broken and not broke:
            print("broken", sim.frame, pig.position, pig.linearVelocity)
            broke = True
        if sim.frame == MAX_FRAMES - 16:
            print("end-position", pig.position, pig.linearVelocity, pig.angle)
        sim.step()
