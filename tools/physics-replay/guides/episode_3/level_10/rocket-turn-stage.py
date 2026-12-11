"""Measure ignition after the rocket visibly arms, then add thrust for the climb."""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 2000


def play(sim):
    fired = set()
    first_rocket = None
    armed_frame = None
    response_frames = None
    initial_speed = None
    previous_speed = None
    speed_gain = 0
    while not sim.ended:
        state = sim.state
        pig = state.pig
        goal = next(r for r in state.records if r["kind"] == "goal")
        all_rockets = [p for p in state.parts_of("Rocket") if p.connectedToPig]
        if first_rocket is not None and armed_frame is None:
            if any(p.id == first_rocket and p.enabled for p in all_rockets):
                armed_frame = sim.frame
                print("armed", sim.frame, pig.position, pig.linearVelocity, flush=True)
        if armed_frame is not None and response_frames is None and abs(pig.vx) > initial_speed + pig.interactiveRadius:
            response_frames = sim.frame - armed_frame + 1
            print("response", response_frames, pig.position, pig.linearVelocity, flush=True)
        speed = math.sqrt(pig.vx * pig.vx + pig.vy * pig.vy)
        if previous_speed is not None:
            speed_gain = 0.8 * speed_gain + 0.2 * (speed - previous_speed)
        previous_speed = speed
        rockets = [p for p in all_rockets if p.id not in fired]
        if rockets:
            if not fired:
                rocket = max(rockets, key=lambda p: p.x)
                upright = (rocket.angle + 180) % 360 - 180
                ready = abs(upright) < 15 and state.movementStopped
            else:
                rocket = rockets[0]
                climb_speed = math.sqrt(2 * 9.81 * max(pig.interactiveRadius, goal.y - pig.y))
                predicted_speed = speed + max(0, speed_gain) * (response_frames or 0)
                ready = response_frames is not None and predicted_speed >= climb_speed
            if ready:
                sim.touch(rocket.id)
                if not fired:
                    first_rocket = rocket.id
                    initial_speed = abs(pig.vx)
                fired.add(rocket.id)
                print("ignite", sim.frame, rocket.id, pig.position, pig.linearVelocity, "angle", rocket.angle, flush=True)
        if sim.frame % 100 == 0:
            print("travel", sim.frame, pig.position, pig.linearVelocity, "angle", pig.angle,
                  "rockets", [(p.id, p.enabled, p.connectedToPig) for p in state.parts_of("Rocket")], flush=True)
        sim.step()
