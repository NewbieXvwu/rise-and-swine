"""Use Coke first and reserve Soda until the first bottles stop firing."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    coke_sent = False
    coke_seen = False
    soda_sent = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        coke = state.parts_of("CokeBottle")
        if not coke_sent and coke:
            sim.gadget("CokeBottle")
            coke_sent = True
        if any(p.enabled for p in coke):
            coke_seen = True
        if coke_seen and not any(p.enabled for p in coke) and not soda_sent and state.parts_of("SodaBottle"):
            sim.gadget("SodaBottle")
            soda_sent = True
        sim.step()
