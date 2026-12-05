"""Watch the loose pig roll from the starting platform into the goal.

The surrounding wheels and frames move on their own after launch. Observe
the pig throughout its fall and finish as soon as the goal is reached.
"""
BLUEPRINT = "three-star-3"
TARGET = [1, 2]
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    while not sim.ended:
        if sim.state.completed:
            return
        sim.step()
