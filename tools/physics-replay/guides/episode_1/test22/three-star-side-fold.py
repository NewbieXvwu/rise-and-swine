"""Pump toward the goal while carrying the king pig.

Fold the side umbrella when the cart points downward enough that the
closing stroke acts mainly upward. Keep the upper umbrella open.
"""
import math

BLUEPRINT = "three-star"
TARGET = [1, 2]
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    pending = False
    span = None
    pumps = 0
    broke = False
    coasting = False
    side_folded = False
    last_x = None
    start_y = None
    top_folded = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(item for item in state.records if item.kind == "goal")
        if start_y is None:
            start_y = pig.y
        if span is None:
            span = max(part.x + part.interactiveRadius for part in state.parts) - min(part.x - part.interactiveRadius for part in state.parts)
        near_goal = abs(goal.x - pig.x) < span / 2 + pig.interactiveRadius and abs(goal.y - pig.y) < span
        if near_goal and not coasting:
            print("coast", sim.frame, pig.position, pig.linearVelocity)
            coasting = True
        sides = [part for part in state.parts_of("Umbrella") if part.connectedToPig and part.direction == "Left"]
        if not side_folded and sides:
            side = sides[0]
            upward = math.cos(math.radians(side.angle))
            forward = -math.sin(math.radians(side.angle))
            if upward > 0.9 and forward > -0.35 and not side.enabled:
                sim.gadget("Umbrella", side.direction)
                side_folded = True
                print("side-fold", sim.frame, pig.position, pig.linearVelocity, pig.angle)
        tops = [part for part in state.parts_of("Umbrella") if part.connectedToPig and part.direction == "Up"]
        on_slope = pig.y < start_y - 2 * span and pig.vy < -pig.interactiveRadius and pig.vx > abs(pig.vy)
        if on_slope and not top_folded and tops and not tops[0].enabled and -math.sin(math.radians(tops[0].angle)) > 0.15:
            sim.gadget("Umbrella", tops[0].direction)
            top_folded = True
            print("top-fold", sim.frame, pig.position, pig.linearVelocity, pig.angle)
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
        if last_x is None or abs(pig.x - last_x) > span:
            print("motion", sim.frame, pig.position, pig.linearVelocity, pig.angle)
            last_x = pig.x
        if state.broken and not broke:
            print("broken", sim.frame, pig.position, pig.linearVelocity)
            broke = True
        if sim.frame == MAX_FRAMES - 16:
            print("end-position", pig.position, pig.linearVelocity, pig.angle)
        sim.step()
