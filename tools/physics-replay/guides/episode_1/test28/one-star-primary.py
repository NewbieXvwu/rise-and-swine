"""Use one available bellows stroke and observe the resulting coast."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    fired = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        if not fired and state.parts_of("Bellows"):
            sim.gadget("Bellows", "Right")
            fired = True
        sim.step()
