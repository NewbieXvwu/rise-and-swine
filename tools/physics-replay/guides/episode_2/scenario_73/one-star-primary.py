"""Start scenario_73's small engine after the initial wheels and frame have settled."""
BLUEPRINT = 'one-star'
TARGET = 'goal'
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    moved=False
    started=False
    while not sim.ended:
        s=sim.state
        if s.completed:return
        if any(p.vy<0 for p in s.parts):moved=True
        if moved and s.movementStopped and not started:
            sim.gadget("Engine")
            started=True
        sim.step()
