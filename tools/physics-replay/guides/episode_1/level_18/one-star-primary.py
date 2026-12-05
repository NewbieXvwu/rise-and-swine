"""Push off the ledge with the umbrella, then fold it for the descent.

Observe each umbrella stroke before requesting another. The pig falling below
the wheels' initial height marks departure from the ledge. Finish a folding
stroke after departure and let the cart follow the curved slope to the goal.
"""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    pending = False
    closed = False
    departed = False
    wheel_height = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        if wheel_height is None:
            wheel_height = min(part.y for part in state.parts_of("CartWheel"))
        if state.pig.y < wheel_height:
            departed = True
        umbrellas = [part for part in state.parts_of("Umbrella") if part.connectedToPig]
        if pending and any(part.enabled for part in umbrellas):
            closed = not closed
            pending = False
        if (not departed or not closed) and not pending:
            for part in umbrellas:
                if part.canBeEnabled and not part.enabled:
                    sim.gadget("Umbrella", part.direction)
                    pending = True
                    break
        sim.step()
