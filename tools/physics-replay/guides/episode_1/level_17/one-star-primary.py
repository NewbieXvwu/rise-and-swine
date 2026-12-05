"""Launch the bottles and watch the cart return down the slope to the goal.

Once the bottles are present, activate them together. Keep observing the
cart as its momentum and the terrain carry it through the return journey.
"""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    launched = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        if not launched and state.parts_of("CokeBottle"):
            sim.gadget("CokeBottle")
            launched = True
        sim.step()
