"""Fold the upward umbrella after descending to the visible box height."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    folded = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        boxes = list(state.collectables)
        umbrellas = [p for p in state.parts_of("Umbrella") if p.connectedToPig]
        if not folded and boxes and umbrellas and state.pig.y <= boxes[0].y:
            sim.gadget("Umbrella")
            folded = True
        sim.step()
