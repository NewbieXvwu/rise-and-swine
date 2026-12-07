"""Collect scenario_58's left box and wait for level wheels before returning under bottle power."""
import math
BLUEPRINT = 'three-star-3'
TARGET = [1, 2]
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    outbound=False
    returning=False
    while not sim.ended:
        s=sim.state
        if s.completed:return
        box=s.collectables[0]
        goal=next(p for p in s.records if p.kind=="goal")
        if not outbound:
            sim.gadget("SodaBottle")
            outbound=True
        wheels=[p for p in s.parts_of("CartWheel") if p.active and p.connectedToPig]
        if box.collected and not returning and len(wheels)>1:
            level=max(p.y for p in wheels)-min(p.y for p in wheels)<min(p.interactiveRadius for p in wheels)
            upright=max(p.y for p in wheels)<s.pig.y
            if level and upright and s.pig.vx*(goal.x-s.pig.x)>0:
                sim.gadget("CokeBottle")
                returning=True
        sim.step()
