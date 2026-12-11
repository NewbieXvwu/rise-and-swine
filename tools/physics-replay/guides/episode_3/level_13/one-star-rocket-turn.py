"""Use the lower rockets to enter the bend, then add thrust after the turn."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3500


def play(sim):
    first = False
    second = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        if not first and state.movementStopped and pig.x > goal.x:
            red = [p for p in state.parts_of("RedRocket") if p.connectedToPig]
            if red and all(abs((p.angle - 180 + 180) % 360 - 180) < 20 for p in red):
                sim.gadget("RedRocket", red[0].direction)
                first = True
                print("first", sim.frame, pig.position, pig.linearVelocity)
        if first and not second and pig.vx > pig.interactiveRadius and pig.vy > pig.interactiveRadius:
            rockets = [p for p in state.parts_of("Rocket") if p.connectedToPig]
            if rockets:
                sim.gadget("Rocket", rockets[0].direction)
                second = True
                print("second", sim.frame, pig.position, pig.linearVelocity)
        if sim.frame % 100 == 0 and sim.frame < 2000:
            print("route", sim.frame, pig.position, pig.linearVelocity, pig.angle, state.broken)
        sim.step()
