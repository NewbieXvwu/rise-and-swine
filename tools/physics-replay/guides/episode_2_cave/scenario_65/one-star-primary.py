"""Protect the cave65 lower approach and use settled contacts to reach the goal."""
BLUEPRINT="one-star"
TARGET="goal"
MIN_PASS=(8,10)
MAX_FRAMES=3000
import math

def play(sim):
    fired=False
    span=None
    pending=False
    moved=False
    while not sim.ended:
        s=sim.state
        if s.completed:return
        pig=s.pig
        goal=next(p for p in s.records if p.kind=="goal")
        if span is None:span=max(p.x for p in s.parts)-min(p.x for p in s.parts)+2*pig.interactiveRadius
        gloves=[p for p in s.parts_of("SpringBoxingGlove") if p.active and p.connectedToPig]
        active=any(p.enabled for p in gloves)
        if pending and active:pending=False
        if fired and not s.movementStopped:moved=True
        for glove in gloves:
            angle=math.radians(glove.angle)
            aimed=-math.sin(angle)*(goal.x-pig.x)>0
            first=not fired and pig.y<goal.y+span+glove.interactiveRadius
            rested=fired and moved and s.movementStopped
            if not pending and not active and aimed and (first or rested):
                sim.gadget("SpringBoxingGlove",glove.direction)
                pending=True
                fired=True
                moved=False
                break
        sim.step()
