"""Fire the cart's CokeBottle and watch it roll down to the goal.

The bottle starts the cart moving off its ledge. Keep the umbrella folded
while the cart follows the slopes, and observe every frame until it arrives.
"""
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
        if not fired and state.parts_of("CokeBottle"):
            sim.gadget("CokeBottle")
            fired = True
        sim.step()
