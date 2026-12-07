"""Use the box pickup and stopped motion to drive the glove cart around episode_2/scenario_79 into the goal."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 6000

def play(sim):
    started = False
    jumped = False
    pending = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        engines = [p for p in state.parts if p.get("class") == "Engine"]
        if not started and any(p.canBeEnabled for p in engines):
            sim.gadget("Engine")
            started = True
        gloves = state.parts_of("SpringBoxingGlove")
        if pending and any(p.enabled for p in gloves):
            pending = False
        pickup = not jumped and any(box.collected for box in state.collectables)
        if (pickup or state.movementStopped) and not pending and not any(p.enabled for p in gloves):
            for direction in {p.direction for p in gloves if p.canBeEnabled}:
                sim.gadget("SpringBoxingGlove", direction)
                pending = True
            if pickup:
                jumped = True
        sim.step()
