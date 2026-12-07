"""Observe the unpowered cart in episode_2/scenario_87 until it rolls into the goal."""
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
