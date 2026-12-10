"""Push off the ledge with the umbrella, then fold it for the descent.

Observe each umbrella stroke before requesting another. The wheel opposite
the push must drop from its starting height before the cart has fully left
the ledge. Finish a folding stroke, then recover a stalled cart with a push
towards the goal.
"""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    pending = False
    closed = False
    departed = False
    wheel_height = None
    trailing_id = None
    logged_stall = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        if wheel_height is None:
            goal = next(item for item in state.records if item.kind == "goal")
            umbrella = state.parts_of("Umbrella")[0]
            push_x = -math.sin(math.radians(umbrella.angle))
            trailing = min(state.parts_of("CartWheel"), key=lambda part: part.x * push_x)
            wheel_height = trailing.y
            trailing_id = trailing.id
        trailing = state.get(trailing_id)
        if trailing.y < wheel_height - trailing.interactiveRadius / 2:
            if not departed:
                print("departed", sim.frame, state.pig.position, state.pig.linearVelocity)
            departed = True
        umbrellas = [part for part in state.parts_of("Umbrella") if part.connectedToPig]
        if pending and any(part.enabled for part in umbrellas):
            closed = not closed
            pending = False
        recovery = departed and state.movementStopped
        if recovery and not logged_stall:
            print("stalled", sim.frame, [(part.type, part.position, part.angle, part.connectedToPig) for part in state.parts])
            logged_stall = True
        if (not departed or not closed or recovery) and not pending:
            for part in umbrellas:
                force_x = -math.sin(math.radians(part.angle))
                towards_goal = force_x * (goal.x - state.pig.x) > 0
                if part.canBeEnabled and not part.enabled and (not recovery or towards_goal):
                    sim.gadget("Umbrella", part.direction)
                    pending = True
                    break
        sim.step()
