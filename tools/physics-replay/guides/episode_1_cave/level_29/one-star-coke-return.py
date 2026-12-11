"""Reserve the bottles for the rising return after the deep spiral descent."""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 4500


def play(sim):
    fired = False
    last = None
    burned = False
    blasted = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        bottles = [p for p in state.parts_of("CokeBottle") if p.connectedToPig]
        aligned = bottles and all(math.sin(math.radians(p.angle)) > 0 for p in bottles)
        if not fired and pig.y < goal.y and pig.vy > pig.interactiveRadius and aligned:
            sim.gadget("CokeBottle")
            fired = True
            print("boost", sim.frame, pig.position, pig.linearVelocity, flush=True)
        if fired and any(p.enabled for p in bottles):
            burned = True
        if burned and not any(p.enabled for p in bottles) and pig.y > goal.y - 4 * pig.interactiveRadius and pig.vy > 0 and not blasted:
            bombs = [p for p in state.parts_of("TNT") if p.connectedToPig]
            if bombs and pig.y > bombs[0].y:
                print("blast", sim.frame, pig.position, pig.linearVelocity, bombs[0].position, flush=True)
                sim.gadget("TNT")
                blasted = True
        key = (fired, blasted, state.broken, tuple(p.enabled for p in bottles))
        if key != last or sim.frame % 200 == 0 and sim.frame < 1800:
            print("route", sim.frame, pig.position, pig.linearVelocity, key,
                  [(p.angle, p.enabled, p.connectedToPig) for p in state.parts_of("CokeBottle")], flush=True)
            last = key
        sim.step()
