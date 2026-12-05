"""Use the falling frame's glove direction to assist scenario_72 before ground contact."""
BLUEPRINT = 'one-star'
TARGET = 'goal'
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

import math

def play(sim):
    started=False
    jumped=False
    stroke_seen=False
    assisted=False
    while not sim.ended:
        s=sim.state
        if s.completed:return
        goal=next(r for r in s.records if r["kind"]=="goal")
        engines=[p for p in s.parts if p.get("class")=="Engine"]
        gloves=s.parts_of("SpringBoxingGlove")
        if not started and s.movementStopped:
            sim.gadget("Engine")
            started=True
        elif started and any(p.enabled for p in engines) and not jumped:
            sim.gadget("SpringBoxingGlove","Down")
            jumped=True
        elif jumped:
            if any(p.enabled for p in gloves):stroke_seen=True
            if stroke_seen and not assisted and not any(p.enabled for p in gloves):
                g=next((p for p in gloves if p.connectedToPig),None)
                if g and all(p.vy<0 for p in s.parts if p.connectedToPig):
                    a=math.radians(g.angle+90)
                    horizontal=math.cos(a)*(1 if goal.x>s.pig.x else -1)
                    vertical=math.sin(a)
                    if horizontal>vertical and vertical>0:
                        sim.gadget("SpringBoxingGlove","Down")
                        assisted=True
        sim.step()
