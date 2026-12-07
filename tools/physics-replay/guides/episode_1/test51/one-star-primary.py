"""Fire the observed bottle group once and let the cart reach the goal."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000



def play(sim):
    requested = False
    while not sim.ended:
        state = sim.state
        bottles = state.parts_of("CokeBottle")
        if not requested and bottles:
            sim.gadget("CokeBottle", bottles[0].direction)
            requested = True
        sim.step()
