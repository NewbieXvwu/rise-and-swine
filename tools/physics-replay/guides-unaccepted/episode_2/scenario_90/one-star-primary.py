"""Swing the one-star cart around the platform edge in episode_2/scenario_90 using its observed rotating diameter."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

import math

def play(sim):
    started=False
    fired=False
    released=False
    span=None
    direction=None
    while not sim.ended:
        s=sim.state
        if s.completed:return
        pig=s.pig
        goal=next(p for p in s.records if p.kind=="goal")
        hook=s.parts_of("GrapplingHook")[0]
        if span is None:
            span=2*max(math.hypot(p.x-pig.x,p.y-pig.y)+p.interactiveRadius for p in s.parts)
            direction=1 if goal.x>pig.x else -1
        if not started:
            sim.gadget("Engine")
            started=True
        a=math.radians(hook.angle)
        dx=goal.x+direction*span-hook.x
        dy=goal.y-hook.y
        along=dx*math.cos(a)+dy*math.sin(a)
        cross=abs(dx*math.sin(a)-dy*math.cos(a))
        if not fired and hook.canBeEnabled and along>0 and cross<pig.interactiveRadius:
            sim.gadget("GrapplingHook",hook.direction)
            fired=True
        if fired and hook.enabled and not released:
            disc=pig.vy*pig.vy+2*9.81*(pig.y-goal.y)
            if disc>=0:
                t=(pig.vy+math.sqrt(disc))/9.81
                x=pig.x+pig.vx*t
                if t>0 and abs(x-goal.x)<pig.interactiveRadius and pig.vx*(goal.x-pig.x)>0:
                    sim.gadget("GrapplingHook",hook.direction)
                    released=True
        sim.step()
