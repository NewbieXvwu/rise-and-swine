"""Pump the side umbrella off the ledge and fold both canopies for the drop.

Observe every stroke until its animation starts. Stop pumping once a wheel
falls below the wheels' starting height, leaving the umbrellas folded so
the cart descends quickly toward the goal.
"""
BLUEPRINT = "three-star"
TARGET = [1, 2]
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    initial_height = None
    departed = False
    pending = {}
    closed = {}
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        if initial_height is None:
            initial_height = min(wheel.y for wheel in state.parts_of("CartWheel"))
        wheels = state.parts_of("CartWheel")
        if any(wheel.y < initial_height - wheel.interactiveRadius / 2 and wheel.vy < 0 for wheel in wheels):
            departed = True
        for umbrella in state.parts_of("Umbrella"):
            if not umbrella.connectedToPig:
                continue
            key = umbrella.id
            if pending.get(key) and umbrella.enabled:
                closed[key] = not closed.get(key, False)
                pending[key] = False
            need_stroke = not closed.get(key, False)
            if umbrella.direction != "Up" and not departed:
                need_stroke = True
            if need_stroke and not pending.get(key) and umbrella.canBeEnabled and not umbrella.enabled:
                sim.gadget("Umbrella", umbrella.direction)
                pending[key] = True
        sim.step()
