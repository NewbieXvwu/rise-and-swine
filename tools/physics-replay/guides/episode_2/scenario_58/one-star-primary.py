"""Launch scenario_58's rightward bottles toward the visible goal."""
import math
BLUEPRINT = 'one-star'
TARGET = 'goal'
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    launched=False
    while not sim.ended:
        s=sim.state
        if s.completed:return
        goal=next(p for p in s.records if p.kind=="goal")
        coke=s.parts_of("CokeBottle")[0]
        if not launched and math.cos(math.radians(coke.angle))*(goal.x-s.pig.x)>0:
            sim.gadget("CokeBottle")
            sim.gadget("SodaBottle")
            launched=True
        sim.step()
