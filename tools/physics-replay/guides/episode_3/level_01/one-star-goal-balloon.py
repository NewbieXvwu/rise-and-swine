"""Release the balloon above the last visible box before rolling to the goal.

Read the box and the pig's motion each frame. Allow the balloon to lift the
pig above the landing before releasing it along the predicted approach.
"""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    released = False
    last = None
    while not sim.ended:
        state = sim.state
        pig = state.pig
        goal = next(record for record in state.records if record.kind == "goal")
        if last is None or math.hypot(pig.x - last[0], pig.y - last[1]) > pig.interactiveRadius * 8:
            print("motion", sim.frame, pig.position, pig.linearVelocity)
            last = (pig.x, pig.y)
        direction = 1 if goal.x > pig.x else -1
        boxes = [box for box in state.collectables if direction * (goal.x - box.x) > 0]
        target = max(boxes, key=lambda box: direction * box.x) if boxes else goal
        height = pig.y - target.y
        balloons = [balloon for balloon in state.parts_of("Balloon") if not balloon.get("popped", False)]
        if not released and height > pig.interactiveRadius and balloons:
            fall = (pig.vy + math.sqrt(pig.vy * pig.vy + 2 * 9.81 * height)) / 9.81
            landing_x = pig.x + pig.vx * fall
            if direction * (landing_x - target.x) >= 0:
                print("release", sim.frame, pig.position, pig.linearVelocity, target.position, landing_x)
                sim.gadget("Balloon")
                released = True
        sim.step()
    print("end", sim.frame, sim.state.pig.position, sim.state.pig.linearVelocity, released)
