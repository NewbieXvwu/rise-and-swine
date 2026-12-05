"""Do nothing: the rolling contraption reaches the goal by itself.

It needs no input. The loop only waits for the level to end and reads
`sim.state` each frame without acting on it.
"""
BLUEPRINT = 'one-star'
TARGET = 'goal'
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    while not sim.ended:
        state = sim.state
        sim.step()
