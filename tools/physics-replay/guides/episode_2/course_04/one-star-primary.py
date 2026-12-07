"""Let course_04's wheeled vehicle descend to the goal while observing completion."""
BLUEPRINT = 'one-star'
TARGET = 'goal'
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    while not sim.ended:
        if sim.state.completed:
            return
        sim.step()
