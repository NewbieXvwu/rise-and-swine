"""Cast the right-facing hook in episode_2/scenario_85 and follow the cart into the goal."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    fired = set()
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        for hook in state.parts_of("GrapplingHook"):
            if hook.id not in fired and hook.canBeEnabled:
                sim.gadget("GrapplingHook", hook.direction)
                fired.add(hook.id)
        sim.step()
