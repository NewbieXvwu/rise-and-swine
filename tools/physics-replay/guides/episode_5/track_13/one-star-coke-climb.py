"""Save the bottles for the rising ground after the long downhill run."""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 4500


def play(sim):
    initial_x = sim.state.pig.x
    fired = False
    last = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        direction = 1 if goal.x > initial_x else -1
        advanced = direction * (pig.x - initial_x) > 2 * abs(goal.x - initial_x) / 3
        bottles = [p for p in state.parts_of("CokeBottle") if p.connectedToPig]
        needs_boost = pig.vy > pig.interactiveRadius or abs(pig.vx) < pig.interactiveRadius
        aligned = bottles and all(direction * math.cos(math.radians(p.angle)) > 0.5 for p in bottles)
        if not fired and advanced and needs_boost and aligned:
            sim.gadget("CokeBottle")
            fired = True
            print("boost", sim.frame, pig.position, pig.linearVelocity, flush=True)
        key = (fired, state.broken, tuple(p.enabled for p in bottles))
        if key != last or sim.frame % 100 == 0 and sim.frame < 1800:
            print("route", sim.frame, pig.position, pig.linearVelocity, key,
                  [(p.angle, p.enabled, p.connectedToPig) for p in state.parts_of("CokeBottle")], flush=True)
            last = key
        sim.step()
