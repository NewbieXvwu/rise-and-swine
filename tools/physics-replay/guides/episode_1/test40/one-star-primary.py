"""Climb toward the visible box, coast back, and blast after the return is blocked."""
BLUEPRINT = 'one-star'
TARGET = 'goal'
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    started = False
    coasting = False
    returning = False
    blasted = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        box = state.collectables[0]
        goal = next(r for r in state.records if r.kind == "goal")
        if not started:
            sim.gadget("Engine")
            started = True
        if not coasting and pig.y > box.y + pig.interactiveRadius:
            sim.gadget("Engine")
            coasting = True
        if coasting and pig.vx * (goal.x-pig.x) > 0 and abs(pig.vx) > pig.interactiveRadius:
            returning = True
        if returning and not blasted and pig.y <= box.y and state.parts_of("TNT"):
            sim.gadget("TNT")
            blasted = True
        sim.step()
