"""Watch the pig fall and roll into the goal.

The blueprint contains a loose pig. Observe every frame while gravity and
the terrain carry it to the goal, and finish when completion is visible.
"""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    while not sim.ended:
        if sim.state.completed:
            return
        sim.step()
