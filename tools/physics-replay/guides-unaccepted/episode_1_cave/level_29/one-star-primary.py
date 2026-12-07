"""Raise the nose with lower bottles on the rising wall, then thrust toward the goal."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

import math
def play(sim):
    lower_ids = None
    upper_ids = None
    fired = set()
    lower_started = False
    exploded = False
    span = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(p for p in state.records if p.kind == "goal")
        bottles = state.parts_of("CokeBottle")
        if lower_ids is None:
            middle = sum(p.y for p in bottles) / len(bottles)
            lower_ids = [p.id for p in bottles if p.y < middle]
            upper_ids = [p.id for p in bottles if p.y >= middle]
            span = max(p.x for p in state.parts) - min(p.x for p in state.parts)
        if not lower_started and pig.y < goal.y - span and pig.vy > 0:
            if any(math.sin(math.radians(p.angle)) > 0 for p in bottles):
                for p in bottles:
                    if p.id in lower_ids and p.active and p.connectedToPig:
                        sim.touch(p.id)
                        fired.add(p.id)
                lower_started = True
        if lower_started:
            dx, dy = goal.x - pig.x, goal.y - pig.y
            for p in bottles:
                if p.id in upper_ids and p.id not in fired and p.active and p.connectedToPig:
                    angle = math.radians(p.angle)
                    ux, uy = math.cos(angle), math.sin(angle)
                    if ux * dx > 0 and uy * dy > 0:
                        sim.touch(p.id)
                        fired.add(p.id)
            explosive = next((p for p in state.parts_of("TNT") if p.active), None)
            if explosive and not exploded and pig.y < goal.y:
                ux, uy = pig.x - explosive.x, pig.y - explosive.y
                if ux * dx > 0 and uy * dy > 0 and abs(ux * dy - uy * dx) < span:
                    sim.gadget("TNT")
                    exploded = True
        sim.step()
