"""Choose the lower sticky wheels after the lower loop returns upward in episode_2/track_31 one-star."""
BLUEPRINT = 'one-star'
TARGET = 'goal'
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    requested = False
    started = False
    pending = {}
    initial_y = None
    lower = False
    returned = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        wheels = [p for p in state.parts_of("StickyWheel") if p.active and p.connectedToPig]
        if not requested and wheels:
            sim.gadget("Engine")
            requested = True
        if requested and wheels and all(p.enabled for p in wheels):
            started = True
        for p in wheels:
            if p.id in pending and p.enabled == pending[p.id]:
                del pending[p.id]
        if initial_y is None:
            initial_y = state.pig.y
        if state.pig.y < initial_y - state.pig.interactiveRadius:
            lower = True
        if lower and state.pig.y > initial_y:
            returned = True
        if started and wheels and returned:
            lowest = min(wheels, key=lambda p:p.y)
            for p in wheels:
                wanted = p.y <= lowest.y + lowest.interactiveRadius
                if p.id not in pending and p.enabled != wanted:
                    sim.touch(p.id)
                    pending[p.id] = wanted
                    break
        sim.step()
