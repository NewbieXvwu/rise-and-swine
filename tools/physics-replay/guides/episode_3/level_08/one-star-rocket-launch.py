"""Let the wheels settle, then launch both rockets along the track.

Observe the wheels' initial vertical motion and wait for the vehicle to
stop before firing the available rocket button.
"""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    moved = False
    fired = False
    last = None
    while not sim.ended:
        state = sim.state
        pig = state.pig
        if last is None or math.hypot(pig.x-last[0], pig.y-last[1]) > 8*pig.interactiveRadius:
            print("motion", sim.frame, pig.position, pig.linearVelocity, pig.angle)
            last = (pig.x, pig.y)
        if any(part.vy < 0 for part in state.parts):
            moved = True
        rockets = state.parts_of("Rocket")
        if not fired and moved and state.movementStopped and rockets:
            print("launch", sim.frame, pig.position, pig.linearVelocity)
            sim.gadget("Rocket")
            fired = True
        sim.step()
    print("end", sim.frame, sim.state.pig.position, sim.state.pig.linearVelocity, fired)
