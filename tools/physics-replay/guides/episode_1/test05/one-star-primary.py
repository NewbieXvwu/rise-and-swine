"""Watch the rolling contraption and its live state on every frame."""
BLUEPRINT = 'one-star'
TARGET = 'goal'
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    while not sim.ended:
        state = sim.state
        sim.step()
