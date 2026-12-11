"""Use horizontal displacement to run the fan while the balloons carry the pig."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 1600


def play(sim):
    pending = None
    while not sim.ended:
        state = sim.state
        pig = state.pig
        goal = next(r for r in state.records if r["kind"] == "goal")
        fans = [p for p in state.parts_of("Fan") if p.connectedToPig]
        if fans:
            fan = fans[0]
            if pending is not None and fan.enabled == pending:
                pending = None
            dx = goal.position[0] - pig.x
            wanted = dx > pig.interactiveRadius
            if pending is None and wanted != fan.enabled:
                sim.gadget("Fan")
                pending = wanted
                print("fan", wanted, "pig", pig.position, pig.linearVelocity, flush=True)
        if sim.frame % 50 == 0:
            print("position", sim.frame, pig.position, pig.linearVelocity,
                  "balloons", len([p for p in state.parts_of("Balloon") if p.connectedToPig]), flush=True)
        sim.step()
