"""Wait for the metal frame to settle, then drive along the curved track."""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 4000


def play(sim):
    started = False
    last = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        engines = [part for part in state.parts if part.type.startswith("Engine") and part.connectedToPig]
        if not started and state.movementStopped and any(part.canBeEnabled for part in engines):
            sim.gadget("Engine")
            started = True
            print("start", sim.frame, pig.position, pig.linearVelocity)
        if last is None or math.hypot(pig.x - last[0], pig.y - last[1]) > 8 * pig.interactiveRadius:
            print("motion", sim.frame, pig.position, pig.linearVelocity, pig.angle, pig.angularVelocity)
            last = (pig.x, pig.y)
        sim.step()
