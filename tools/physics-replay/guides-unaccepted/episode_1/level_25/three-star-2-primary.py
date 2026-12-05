"""Drive across the initial wheel span before igniting the supporting TNT."""
BLUEPRINT = "three-star-2"
TARGET = [1, 2]
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    coke_sent = False
    tnt_sent = False
    direction = None
    initial_front = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        if direction is None:
            box = next(item for item in state.collectables if not item.collected)
            direction = 1 if box.x > pig.x else -1
            initial_front = max(direction * part.x for part in state.parts_of("CartWheel"))
        if not coke_sent and state.parts_of("CokeBottle"):
            sim.gadget("CokeBottle")
            coke_sent = True
        if not tnt_sent and state.parts_of("TNT") and direction * pig.x >= initial_front:
            sim.gadget("TNT")
            tnt_sent = True
        sim.step()
