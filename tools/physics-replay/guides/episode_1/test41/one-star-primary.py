"""Reserve the rear bottle for a descent from above the goal."""
BLUEPRINT = 'one-star'
TARGET = 'goal'
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    started = False
    fired = False
    high = False
    width = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        if width is None:
            width = max(p.x+p.interactiveRadius for p in state.parts)-min(p.x-p.interactiveRadius for p in state.parts)
        if not started:
            sim.gadget("Engine")
            started = True
        if pig.y-goal.y > width:
            high = True
        if high and not fired and all(p.vy < 0 for p in state.parts if p.connectedToPig):
            sim.gadget("SodaBottle")
            fired = True
        sim.step()
