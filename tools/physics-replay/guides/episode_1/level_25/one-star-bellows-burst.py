"""Drive toward the box's vertical line, then blast the cart over the obstacle.

Pump the attached bellows whenever it recovers. The box marks the beginning
of the tall obstacle. Detonate the TNT below the pig before the leading wheel
reaches that line, using the live wheel size as the clearance margin.
"""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    burst = False
    awaiting_pump = False
    top = None
    while not sim.ended:
        state = sim.state
        pig = state.pig
        box = next(part for part in state.collectables if part.challenge == 1)
        top = pig.position if top is None or pig.y > top[1] else top
        bellows = [part for part in state.parts_of("Bellows") if part.connectedToPig]
        if awaiting_pump and (any(part.enabled for part in bellows) or not bellows):
            awaiting_pump = False
        connected = [part for part in state.parts if part.connectedToPig]
        front = max(connected, key=lambda part: part.x)
        launch_here = front.x + 2 * front.interactiveRadius >= box.x
        if not burst and not awaiting_pump and state.parts_of("TNT") and launch_here:
            print("burst", pig.position, pig.linearVelocity, "box", box.position)
            sim.gadget("TNT")
            burst = True
        elif not burst and not launch_here and not awaiting_pump and any(part.canBeEnabled and not part.enabled for part in bellows):
            sim.gadget("Bellows")
            awaiting_pump = True
        sim.step()
    print("flight", "top", top, "last", sim.state.pig.position, "burst", burst)
