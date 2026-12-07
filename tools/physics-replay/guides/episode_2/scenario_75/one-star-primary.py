"""Scenario 75 one-star: enable the top driven wheels and follow the cave route."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    sent=False
    while not sim.ended:
        state=sim.state
        if state.completed:
            return
        if not sent and any(p.type.startswith("Engine") and p.canBeEnabled for p in state.parts):
            sim.gadget("Engine")
            sent=True
        sim.step()
