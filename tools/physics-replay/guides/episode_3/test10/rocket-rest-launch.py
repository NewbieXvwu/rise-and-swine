"""Ignite the paired rockets after residual motion of the whole cart has faded."""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 1800


def play(sim):
    fired = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(p for p in state.records if p.kind == "goal")
        parts = [p for p in state.parts if p.connectedToPig]
        rockets = [p for p in state.parts_of("Rocket") if p.connectedToPig]
        quiet = all(math.hypot(p.vx, p.vy) < pig.interactiveRadius / 256 for p in parts)
        forward = rockets and all((goal.x - pig.x) * math.cos(math.radians(p.angle)) > 0 for p in rockets)
        if not fired and state.movementStopped and quiet and forward:
            sim.gadget("Rocket", rockets[0].direction)
            fired = True
            print("launch", sim.frame, pig.position, pig.linearVelocity, pig.angle, flush=True)
        if sim.frame % 100 == 0:
            print("motion", sim.frame, pig.position, pig.linearVelocity, pig.angle, pig.angularVelocity, flush=True)
        sim.step()
