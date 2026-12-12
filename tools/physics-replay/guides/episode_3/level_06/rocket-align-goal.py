"""Ignite connected rockets once their thrust points toward the observed goal."""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    fired = set()
    while not sim.ended:
        state = sim.state
        pig = state.pig
        goal = next(r for r in state.records if r["kind"] == "goal")
        desired = math.degrees(math.atan2(goal.position[1] - pig.y, goal.position[0] - pig.x))
        rockets = [p for p in state.parts_of("Rocket") if p.connectedToPig]
        for rocket in rockets:
            if rocket.direction in fired:
                continue
            error = (rocket.angle - desired + 180) % 360 - 180
            if abs(error) < 25:
                sim.gadget("Rocket", rocket.direction)
                fired.add(rocket.direction)
                print("ignite", rocket.id, pig.position, "angle", rocket.angle, "desired", desired, flush=True)
        if sim.frame % 100 == 0:
            print("position", sim.frame, pig.position, pig.linearVelocity, "angle", pig.angle,
                  "rockets", [(p.id, p.connectedToPig, p.enabled) for p in state.parts_of("Rocket")], flush=True)
        sim.step()
