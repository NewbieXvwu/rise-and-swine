"""Let the scenario fifty-nine cart settle before pushing it along the curved road."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    used = set()
    moved = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        if any(p.vy < 0 for p in state.parts):
            moved = True
        if not moved or not state.movementStopped:
            sim.step()
            continue
        gloves = [p for p in state.parts_of("SpringBoxingGlove") if p.connectedToPig and p.canBeEnabled]
        for direction in set(p.direction for p in gloves):
            if direction not in used:
                sim.gadget("SpringBoxingGlove", direction)
                used.add(direction)
        sim.step()
