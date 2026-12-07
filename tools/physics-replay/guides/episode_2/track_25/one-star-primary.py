"""Observe the gravity cart through every frame until the visible goal is reached."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        sim.step()
