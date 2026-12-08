"""Save Coke for the final uphill stretch past the box in cave test33."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

import math

def play(sim):
    fired = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        box = next(iter(state.collectables), goal)
        direction = 1 if goal.x > pig.x else -1
        if not fired and direction * (pig.x - box.x) > 0 and pig.vy > 0 and direction * pig.vx > 0:
            bottles = state.parts_of("CokeBottle")
            if bottles and all(direction * math.cos(math.radians(p.angle)) > 0 for p in bottles):
                sim.gadget("CokeBottle")
                fired = True
        sim.step()
