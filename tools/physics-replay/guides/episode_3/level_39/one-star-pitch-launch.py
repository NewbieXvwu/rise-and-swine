"""Preload the trailing bottle, then add the leading bottle as landing motion damps.

The first bottle supplies a nose-down torque. The second ignition follows
the pig's observed reduction in horizontal motion, giving the trailing
motor a short lead while retaining overlap between the two boosts.
"""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    first_id = None
    second_id = None
    first_sent = False
    second_sent = False
    burning = False
    start_angle = None
    last = None
    while not sim.ended:
        state = sim.state
        pig = state.pig
        goal = next(record for record in state.records if record.kind == "goal")
        direction = 1 if goal.x > pig.x else -1
        bottles = state.parts_of("CokeBottle")
        if first_id is None:
            first_id = min(bottles, key=lambda part: direction * part.x).id
            second_id = max(bottles, key=lambda part: direction * part.x).id
        first = next(part for part in bottles if part.id == first_id)
        second = next(part for part in bottles if part.id == second_id)
        if not first_sent and state.movementStopped:
            print("trailing", sim.frame, pig.position, pig.linearVelocity, first.angle)
            sim.touch(first.id)
            first_sent = True
            start_angle = first.angle
        if first_sent and first.enabled and not burning:
            burning = True
            print("active", sim.frame, pig.position, pig.linearVelocity, first.angle)
        if first_sent and burning and not second_sent and abs(pig.vx) < pig.interactiveRadius / 20:
            print("leading", sim.frame, pig.position, pig.linearVelocity, first.angle, second.angle)
            sim.touch(second.id)
            second_sent = True
        if last is None or math.hypot(pig.x-last[0], pig.y-last[1]) > 8 * pig.interactiveRadius:
            print("motion", sim.frame, pig.position, pig.linearVelocity, pig.angle)
            last = (pig.x, pig.y)
        if second_sent and burning and state.movementStopped and not any(part.enabled for part in bottles):
            print("landed", pig.position, pig.linearVelocity)
            return
        sim.step()
