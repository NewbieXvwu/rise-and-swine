"""Fold the upper umbrella, settle, then use the sideways umbrella to launch.

Wait for the upper stroke and the cart's movement to finish before pushing
sideways. Once the pig falls below the wheels' initial height, finish folding
the sideways umbrella and let the cart fall with both canopies folded.
"""
BLUEPRINT = "three-star"
TARGET = [1, 2]
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    pending = False
    left_closed = False
    upper_folded = False
    upper_seen = False
    launch_ready = False
    departed = False
    wheel_height = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        if wheel_height is None:
            wheel_height = min(part.y for part in state.parts_of("CartWheel"))
        if pig.y < wheel_height:
            departed = True
        upper = [part for part in state.parts_of("Umbrella")
                 if part.direction == "Up" and part.connectedToPig]
        if not upper_folded and any(part.canBeEnabled for part in upper):
            sim.gadget("Umbrella", "Up")
            upper_folded = True
        if any(part.enabled for part in upper):
            upper_seen = True
        if upper_seen and not any(part.enabled for part in upper) and state.movementStopped:
            launch_ready = True
        if not launch_ready:
            sim.step()
            continue
        umbrellas = [part for part in state.parts_of("Umbrella")
                     if part.direction == "Left" and part.connectedToPig]
        if pending and any(part.enabled for part in umbrellas):
            pending = False
            left_closed = not left_closed
        if (not departed or not left_closed) and not pending:
            if any(part.canBeEnabled and not part.enabled for part in umbrellas):
                sim.gadget("Umbrella", "Left")
                pending = True
        sim.step()
