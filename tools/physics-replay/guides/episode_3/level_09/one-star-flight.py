"""Power the propeller while approaching the goal, then glide into it."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    started = False
    stopped = False
    while not sim.ended:
        state = sim.state
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        engines = [p for p in state.parts if p.type.startswith("Engine")]
        if not started and any(p.canBeEnabled for p in engines):
            sim.gadget("Engine")
            started = True
            print("start", sim.frame, pig.position)
        if started and not stopped and pig.x >= goal.x:
            if any(p.enabled for p in engines):
                sim.gadget("Engine")
                stopped = True
                print("glide", sim.frame, pig.position, pig.linearVelocity)
        if sim.frame % 100 == 0:
            print("flight", sim.frame, pig.position, pig.linearVelocity,
                  [(p.type, p.enabled) for p in state.parts if p.canBeEnabled])
        sim.step()
