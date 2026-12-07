"""Observe the unpowered cart rolling to the goal in episode_2/track_29 one-star."""
BLUEPRINT = 'one-star'
TARGET = 'goal'
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    while not sim.ended:
        if sim.state.completed:
            return
        sim.step()
