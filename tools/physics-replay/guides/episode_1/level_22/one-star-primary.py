"""Use the fans to descend, then return toward the goal after the slope rises.

Watch the pig fall below the wheels' initial height. Its first upward motion
after that descent changes the desired fan direction. Wait for each switch
to appear in the observed enabled state before issuing another switch.
"""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    pending = {}
    descending = False
    returning = False
    wheel_height = None
    previous_vy = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        if wheel_height is None:
            wheel_height = min(part.y for part in state.parts_of("CartWheel"))
        pig = state.pig
        if pig.y < wheel_height and pig.vy < 0:
            descending = True
        if descending and previous_vy is not None and previous_vy < 0 <= pig.vy:
            returning = True
        for part in state.parts_of("Fan"):
            if not part.connectedToPig or not part.canBeEnabled:
                continue
            desired = part.direction == ("Left" if returning else "Right")
            if part.id in pending:
                if part.enabled == pending[part.id]:
                    del pending[part.id]
                else:
                    continue
            if part.enabled != desired:
                sim.gadget("Fan", part.direction)
                pending[part.id] = desired
        previous_vy = pig.vy
        sim.step()
