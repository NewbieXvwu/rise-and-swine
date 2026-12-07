"""Wait for scenario_60's whole vehicle to stop before each rear-glove stroke."""
BLUEPRINT = 'one-star'
TARGET = 'goal'
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    moved=False
    pending=False
    while not sim.ended:
        s=sim.state
        if s.completed:return
        gloves=[p for p in s.parts_of("SpringBoxingGlove") if p.active]
        if not s.movementStopped:moved=True
        if any(p.enabled for p in gloves):pending=False
        if moved and s.movementStopped and gloves and not pending and not any(p.enabled for p in gloves):
            sim.gadget("SpringBoxingGlove")
            pending=True
            moved=False
        sim.step()
