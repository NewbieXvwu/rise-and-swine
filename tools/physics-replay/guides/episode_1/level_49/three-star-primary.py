"""Keep the Fan on until a box is collected, then coast to the remaining box and the goal."""
BLUEPRINT = "three-star"
TARGET = [1, 2]
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    collected = False
    pending = None
    while not sim.ended:
        state = sim.state
        if any(box.get("collected", False) for box in state.collectables):
            collected = True
        fans = state.parts_of("Fan")
        if fans:
            fan = fans[0]
            desired = not collected
            if pending is not None and fan.enabled == pending:
                pending = None
            if pending is None and fan.enabled != desired:
                sim.gadget("Fan", fan.direction)
                pending = desired
        sim.step()
