"""Drive the episode_2 scenario_69 three-star vehicle up its sticky-wheel route to the required target."""
BLUEPRINT = "three-star"
TARGET = [1, 2]
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    started = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        engines = [part for part in state.parts if part.get("class") == "Engine"]
        if not started and any(part.canBeEnabled for part in engines):
            sim.gadget("Engine")
            started = True
        sim.step()
