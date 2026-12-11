"""Use bottle thrust toward the goal and release lift before the landing."""
import math
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3500


def play(sim):
    launched = False
    descending = False
    last = None
    pending_count = None
    initial = sim.state
    solid = [p for p in initial.parts if p.connectedToPig and p.type != "Balloon"]
    span = max(p.x for p in solid) - min(p.x for p in solid) + 2 * initial.pig.interactiveRadius
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        bottles = [p for p in state.parts_of("CokeBottle") if p.connectedToPig]
        balloons = [p for p in state.parts_of("Balloon") if p.connectedToPig and not p.popped]
        if not launched and state.movementStopped and goal.x > pig.x and bottles and abs((bottles[0].angle + 180) % 360 - 180) < 20:
            sim.gadget("CokeBottle", bottles[0].direction)
            launched = True
            print("launch", sim.frame, pig.position, pig.linearVelocity)
        distance = goal.x - pig.x
        fall_time = (max(0, pig.vy) + math.sqrt(pig.vy * pig.vy + 2 * 9.81 * max(0, pig.y - goal.y))) / 9.81
        descending = descending or (launched and (distance < max(span / 2, max(0, pig.vx) * (fall_time + 0.5)) or (pig.y < goal.y + pig.interactiveRadius and distance < 2 * span)))
        if launched and (descending or (len(balloons) > 1 and pig.y < initial.pig.y - 2 * span and abs((pig.angle + 180) % 360 - 180) < 20)) and balloons and pending_count != len(balloons):
            sim.gadget("Balloon")
            pending_count = len(balloons)
            print("release", sim.frame, pig.position, pig.linearVelocity, len(balloons))
        if last is None or math.hypot(pig.x - last[0], pig.y - last[1]) > span / 2:
            print("flight", sim.frame, pig.position, pig.linearVelocity, pig.angle, len(balloons))
            last = (pig.x, pig.y)
        sim.step()
