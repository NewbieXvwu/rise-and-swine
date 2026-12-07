"""Drive the one-star cart in episode_2/scenario_92 by enabling the observed engines once."""
BLUEPRINT = 'one-star'
TARGET = 'goal'
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    started=False
    while not sim.ended:
        s=sim.state
        if s.completed:return
        if not started and any(p.canBeEnabled for p in s.parts if p.get("class")=="Engine"):
            sim.gadget("Engine")
            started=True
        sim.step()
