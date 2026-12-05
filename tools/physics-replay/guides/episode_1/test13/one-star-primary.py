"""Use the bottle lift, then explode the lower TNT at the first flight apex."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    launched = False
    lifted = False
    exploded = False
    initial_top = None
    while not sim.ended:
        state = sim.state
        pig = state.pig
        if initial_top is None:
            initial_top = max(part.y for part in state.parts)
        if not launched and state.parts_of("CokeBottle"):
            sim.gadget("CokeBottle")
            launched = True
        if pig.y > initial_top + pig.interactiveRadius:
            lifted = True
        if lifted and pig.vy <= 0 and not exploded and state.parts_of("TNT"):
            sim.gadget("TNT")
            exploded = True
        sim.step()
