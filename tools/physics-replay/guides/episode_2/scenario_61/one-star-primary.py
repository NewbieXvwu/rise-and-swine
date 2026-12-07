"""Wait for each landing before the next downward punch in scenario sixty-one."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    pending = set()
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        groups = {}
        for p in state.parts_of("SpringBoxingGlove"):
            if p.connectedToPig and p.canBeEnabled:
                groups.setdefault(p.direction, []).append(p)
        for direction, group in groups.items():
            if direction in pending and any(p.enabled for p in group):
                pending.remove(direction)
            if direction not in pending and state.movementStopped and all(not p.enabled for p in group):
                sim.gadget("SpringBoxingGlove", direction)
                pending.add(direction)
        sim.step()
