"""Choose bellows pulses and balloon release from the pig's predicted landing."""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3500


def play(sim):
    landing = False
    release_count = None
    pending = False
    while not sim.ended:
        state = sim.state
        pig = state.pig
        if state.completed:
            return
        goal = next(r for r in state.records if r.kind == "goal")
        dx = goal.x - pig.x
        height = max(0, pig.y - goal.y)
        fall_time = (pig.vy + math.sqrt(pig.vy * pig.vy + 2 * 9.81 * height)) / 9.81
        if pig.y > goal.y and dx <= max(0, pig.vx) * fall_time + pig.interactiveRadius:
            landing = True
        if pig.y < goal.y and not landing:
            rise_time = max(1, (goal.y - pig.y) / max(0.1, pig.vy))
            desired = min(3, max(0, dx / rise_time))
        elif landing:
            desired = min(3, max(0, dx / max(0.3, fall_time)))
        else:
            desired = min(3, max(0, dx * 0.6))
        bellows = [p for p in state.parts_of("Bellows") if p.connectedToPig]
        for bellows_part in bellows:
            if pending and bellows_part.enabled:
                pending = False
            if dx > pig.interactiveRadius and not pending and bellows_part.canBeEnabled and not bellows_part.enabled and desired - pig.vx > 0.3:
                sim.gadget("Bellows", bellows_part.direction)
                pending = True
        balloons = [p for p in state.parts_of("Balloon") if p.connectedToPig and not p.popped]
        if landing and balloons and release_count != len(balloons):
            sim.gadget("Balloon")
            release_count = len(balloons)
            print("release", sim.frame, pig.position, pig.linearVelocity, len(balloons))
        if sim.frame % 100 == 0 and sim.frame < 1800:
            print("route", sim.frame, pig.position, pig.linearVelocity, len(balloons), landing)
        sim.step()
