"""Drive towards the goal, release lift on the approach and stop pushing at the landing."""
import math
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    goal = next(r for r in sim.state.records if r.kind == "goal")
    fan_command = None
    descending = False
    awaiting_balloon_count = None
    previous_report = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        fans = [p for p in state.parts_of("Fan") if p.connectedToPig]
        balloons = [p for p in state.parts_of("Balloon") if p.connectedToPig and not p.popped]
        distance = goal.x - pig.x
        height = max(0, pig.y - goal.y)
        fall_time = (max(0, pig.vy) + math.sqrt(pig.vy * pig.vy + 2 * 9.81 * height)) / 9.81
        if distance <= max(2, max(0, pig.vx) * (fall_time + 0.5)):
            descending = True
        if descending and balloons and awaiting_balloon_count != len(balloons):
            print("release", sim.frame, pig.position, pig.linearVelocity, len(balloons))
            sim.gadget("Balloon")
            awaiting_balloon_count = len(balloons)
        desired_fan = distance > max(0.5, max(0, pig.vx) * 0.4)
        if fans and fans[0].canBeEnabled and fan_command != desired_fan and fans[0].enabled != desired_fan:
            sim.gadget("Fan")
            fan_command = desired_fan
            print("fan", sim.frame, desired_fan, pig.position, pig.linearVelocity)
        if sim.frame // 100 != previous_report:
            previous_report = sim.frame // 100
            print("flight", sim.frame, pig.position, pig.linearVelocity, len(balloons))
        sim.step()
