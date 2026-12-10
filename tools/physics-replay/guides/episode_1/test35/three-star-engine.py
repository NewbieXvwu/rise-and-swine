"""Start the engine when the wheels settle vertically after the initial landing."""
BLUEPRINT = "three-star"
TARGET = [1, 2]
MIN_PASS = (8, 10)
MAX_FRAMES = 3000
OPEN_LOOP = False


def play(sim):
    moving_seen = False
    while not sim.ended:
        state = sim.state
        wheels = state.parts_of("CartWheel")
        frames = state.parts_of("WoodenFrame")
        if any(abs(part.vx) + abs(part.vy) > 0 for part in wheels):
            moving_seen = True
        span = max(part.x for part in wheels) - min(part.x for part in wheels)
        radius = min(part.interactiveRadius for part in wheels)
        quiet_wheels = all(abs(part.vy) < radius / 10 for part in wheels)
        quiet_body = all(abs(part.angularVelocity[2]) < radius / max(span, radius) for part in frames)
        rolling_contact = all(part.vx * part.angularVelocity[2] < 0 for part in wheels)
        if moving_seen and quiet_wheels and quiet_body and rolling_contact:
            print("contact", sim.frame, state.pig.x, state.pig.y, state.pig.vx, state.pig.vy, [(part.vy, part.angularVelocity[2]) for part in wheels])
            sim.gadget("Engine")
            return
        sim.step()
