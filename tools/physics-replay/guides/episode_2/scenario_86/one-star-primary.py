"""Cast from rest and release after the cart settles in episode_2/scenario_86, then coast into the goal."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

import math

def play(sim):
    fired = False
    released = False
    departed = False
    start = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        hook = state.parts_of("GrapplingHook")[0]
        if not fired and state.movementStopped and hook.canBeEnabled:
            start = (pig.x, pig.y)
            sim.gadget("GrapplingHook", hook.direction)
            fired = True
        if fired and math.hypot(pig.x-start[0], pig.y-start[1]) > pig.interactiveRadius:
            departed = True
        if departed and not released and state.movementStopped and hook.enabled:
            sim.gadget("GrapplingHook", hook.direction)
            released = True
        sim.step()
