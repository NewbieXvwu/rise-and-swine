"""Start the settled cart, keep its balloons for the cliffs and drive the final flat."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    goal = next(r for r in sim.state.records if r.kind == "goal")
    pending = False
    falling = False
    used = False
    last = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        if pig.vy < -0.1:
            falling = True
        bellows = [p for p in state.parts_of("Bellows") if p.connectedToPig]
        if bellows and bellows[0].enabled:
            pending = False
        settled_launch = falling and not used and abs(pig.vy) < 0.05 and abs(pig.vx) < 0.05
        final_drive = used and pig.y < goal.y + 2 * pig.interactiveRadius and abs(pig.vy) < 0.25 and pig.x < goal.x
        if bellows and bellows[0].canBeEnabled and not bellows[0].enabled and not pending and (settled_launch or final_drive):
            sim.gadget("Bellows")
            used = True
            pending = True
            print("pump", sim.frame, pig.position, pig.linearVelocity)
        if last is None or abs(pig.x - last[0]) + abs(pig.y - last[1]) > 3:
            last = (pig.x, pig.y)
            print("travel", sim.frame, pig.position, pig.linearVelocity, [(p.type, p.connectedToPig) for p in state.parts if p.type in ("Balloon", "Bellows")])
        sim.step()
    print("end", sim.frame, pig.position, pig.linearVelocity, [(p.type, p.connectedToPig, p.position) for p in state.parts])
