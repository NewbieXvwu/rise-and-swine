"""Use the cola bottles first and reserve the soda bottle for the runout.

Wait for stable rolling before the cola launch. Observe burnout and start
the reserve when the initial thrust has ended.
"""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    initial = sim.state
    cola_started = False
    cola_burning = False
    soda_started = False
    previous_broken = None
    while not sim.ended:
        state = sim.state
        pig = state.pig
        cola = state.parts_of("CokeBottle")
        soda = state.parts_of("SodaBottle")
        frame = state.parts_of("WoodenFrame")[0]
        settled = pig.vx > 0.1 and abs(pig.vy) < 0.05 and abs(frame.angularVelocity[2]) < 0.05
        if not cola_started and cola and settled:
            print("cola", sim.frame, pig.position, pig.linearVelocity)
            sim.gadget("CokeBottle")
            cola_started = True
        if any(p.enabled for p in cola):
            cola_burning = True
        if cola_burning and not any(p.enabled for p in cola) and soda and not soda_started:
            print("soda", sim.frame, pig.position, pig.linearVelocity)
            sim.gadget("SodaBottle")
            soda_started = True
        if previous_broken != state.broken:
            print("broken", sim.frame, state.broken, pig.position, pig.linearVelocity)
            previous_broken = state.broken
        sim.step()
    print("last", pig.position, pig.linearVelocity, [(p.type, p.position, p.angle, p.component) for p in state.parts])
