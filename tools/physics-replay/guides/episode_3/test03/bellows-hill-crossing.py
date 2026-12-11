"""Climb above the observed box and release lift on the goal approach."""
import math
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3500


def play(sim):
    initial = sim.state
    solid = [p for p in initial.parts if p.connectedToPig and p.type != "Balloon"]
    span = max(p.x for p in solid) - min(p.x for p in solid) + 2 * initial.pig.interactiveRadius
    target_y = max(p.y for p in initial.collectables) + span / 2
    climbed = False
    descending = False
    pending_bellows = False
    balloon_pending = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        balloons = [p for p in state.parts_of("Balloon") if p.connectedToPig and not p.popped]
        bellows = [p for p in state.parts_of("Bellows") if p.connectedToPig]
        climbed = climbed or pig.y > target_y
        distance = goal.x - pig.x
        fall_time = (max(0, pig.vy) + math.sqrt(pig.vy * pig.vy + 2 * 9.81 * max(0, pig.y - goal.y))) / 9.81
        descending = descending or (climbed and distance < max(span / 2, max(0, pig.vx) * (fall_time + 0.5)))
        if descending and balloons and balloon_pending != len(balloons):
            sim.gadget("Balloon")
            balloon_pending = len(balloons)
            print("release", sim.frame, pig.position, pig.linearVelocity, len(balloons))
        if bellows and bellows[0].enabled:
            pending_bellows = False
        desired_speed = min(3, max(0, distance))
        if climbed and bellows and bellows[0].canBeEnabled and not bellows[0].enabled and not pending_bellows and pig.vx < desired_speed - 0.2:
            sim.gadget("Bellows")
            pending_bellows = True
        if sim.frame % 100 == 0:
            print("flight", sim.frame, pig.position, pig.linearVelocity, pig.angle, len(balloons))
        sim.step()
