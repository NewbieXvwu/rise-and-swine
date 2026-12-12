"""Ignite after the wheels settle with the observed goal ahead."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3500


def play(sim):
    launched = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        rockets = [p for p in state.parts_of("Rocket") if p.connectedToPig]
        if not launched and state.movementStopped and goal.x > pig.x and rockets and all(abs((p.angle + 180) % 360 - 180) < 20 for p in rockets):
            sim.gadget("Rocket", rockets[0].direction)
            launched = True
            print("launch", sim.frame, pig.position, pig.linearVelocity)
        if sim.frame % 100 == 0:
            print("route", sim.frame, pig.position, pig.linearVelocity, pig.angle, state.broken)
        sim.step()
