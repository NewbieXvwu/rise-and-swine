"""Jump the one-star cart in episode_2/track_12 toward the observed goal before the approach ledge slows it."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

import math

def play(sim):
    fired=False
    width=None
    while not sim.ended:
        s=sim.state
        if s.completed:return
        pig=s.pig
        goal=next(r for r in s.records if r.kind=="goal")
        if width is None:width=max(p.x for p in s.parts)-min(p.x for p in s.parts)+2*pig.interactiveRadius
        close=abs(goal.x-pig.x)<3*width
        if not fired and close and pig.y<goal.y and pig.vx*(goal.x-pig.x)>0:
            for g in s.parts_of("SpringBoxingGlove"):
                a=math.radians(g.angle+90)
                if g.connectedToPig and g.canBeEnabled and math.sin(a)>abs(math.cos(a)):
                    sim.gadget("SpringBoxingGlove",g.direction)
                    fired=True
                    break
        sim.step()
