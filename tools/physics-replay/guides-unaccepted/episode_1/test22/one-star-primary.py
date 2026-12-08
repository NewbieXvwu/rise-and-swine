"""Pump the rightward bellows when its preceding stroke has visibly finished."""
BLUEPRINT = 'one-star'
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    pending = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        bellows = [p for p in state.parts_of("Bellows") if p.connectedToPig]
        if bellows:
            part = bellows[0]
            if pending and part.enabled:
                pending = False
            if not pending and not part.enabled:
                sim.gadget("Bellows")
                pending = True
        sim.step()
