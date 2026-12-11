"""Use the propeller on the runway and reserve the bottles for the hill.

The initial landing is observed before either control is used. The
propeller remains on for the hill and the flight across the gap. The
bottles ignite when the initial climb slows or the downhill run starts.
"""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    propeller_sent = False
    bottles_sent = False
    burning_seen = False
    start_x = None
    direction = None
    span = None
    last = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        props = state.parts_of("Propeller")
        bottles = state.parts_of("CokeBottle")
        if start_x is None:
            start_x = pig.x
            goal = next(record for record in state.records if record.kind == "goal")
            direction = 1 if goal.x > pig.x else -1
            span = max(part.x + part.interactiveRadius for part in state.parts) - min(part.x - part.interactiveRadius for part in state.parts)
        if not propeller_sent and state.movementStopped and any(part.canBeEnabled for part in props):
            print("propeller", sim.frame, pig.position, pig.linearVelocity)
            sim.gadget("Propeller")
            propeller_sent = True
        left_start = direction * (pig.x - start_x) > span
        boost_needed = pig.vy < -pig.interactiveRadius or direction * pig.vx < pig.interactiveRadius
        if propeller_sent and not bottles_sent and any(part.enabled for part in props) and left_start and boost_needed:
            print("bottles", sim.frame, pig.position, pig.linearVelocity)
            sim.gadget("CokeBottle")
            bottles_sent = True
        if bottles_sent and any(part.enabled for part in bottles):
            burning_seen = True
        if burning_seen and not any(part.enabled for part in bottles) and state.movementStopped:
            print("stopped", pig.position, pig.linearVelocity)
            return
        if last is None or math.hypot(pig.x - last[0], pig.y - last[1]) > 8 * pig.interactiveRadius:
            print("motion", sim.frame, pig.position, pig.linearVelocity, pig.angle)
            last = (pig.x, pig.y)
        sim.step()
