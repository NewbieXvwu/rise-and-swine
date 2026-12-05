"""Let the wheel cart roll downhill to the goal and observe its progress."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    while not sim.ended:
        if sim.state.completed:
            return
        sim.step()
