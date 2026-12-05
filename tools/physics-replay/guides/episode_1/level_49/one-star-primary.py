"""Start the Fan to travel through level_49, observing the vehicle every frame."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    fired = set()
    while not sim.ended:
        state = sim.state
        for kind in ('Fan',):
            if kind not in fired and any(part.active for part in state.parts_of(kind)):
                sim.gadget(kind)
                fired.add(kind)
        sim.step()
