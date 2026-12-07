"""Jump up the episode_2 scenario_67 platforms with both downward gloves after the pig has settled."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    pending = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        gloves = state.parts_of("SpringBoxingGlove")
        active = any(part.enabled for part in gloves)
        if pending and active:
            pending = False
        if state.movementStopped and not active and not pending and any(part.canBeEnabled for part in gloves):
            sim.gadget("SpringBoxingGlove", "Down")
            pending = True
        sim.step()
