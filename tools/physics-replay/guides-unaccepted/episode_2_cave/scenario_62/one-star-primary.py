"""Push the separate cave62 glove, then jump when the cart wheels reach the goal height."""
BLUEPRINT="one-star"
TARGET="goal"
MIN_PASS=(8,10)
MAX_FRAMES=3000
import math

def play(sim):
    fired=False
    jumped=False
    while not sim.ended:
        s=sim.state
        if s.completed:return
        goal=next(p for p in s.records if p.kind=="goal")
        pig=s.pig
        if not fired and s.movementStopped:
            choices=[p for p in s.parts_of("SpringBoxingGlove") if p.active and p.canBeEnabled and not p.connectedToPig]
            if choices:
                glove=min(choices,key=lambda p:math.hypot(p.x-pig.x,p.y-pig.y))
                frames=[p for p in s.parts if p.type.endswith("Frame") and p.component==glove.component]
                point=None
                if frames:
                    frame=min(frames,key=lambda p:math.hypot(p.x-glove.x,p.y-glove.y))
                    dx,dy=glove.x-frame.x,glove.y-frame.y
                    length=math.hypot(dx,dy)
                    if length:point=[glove.x+glove.interactiveRadius*dx/length,glove.y+glove.interactiveRadius*dy/length]
                sim.touch(glove.id,point)
                fired=True
        elif fired and not jumped and pig.vx*(goal.x-pig.x)>0:
            wheels=[p for p in s.parts_of("CartWheel") if p.connectedToPig]
            if wheels and min(p.y for p in wheels)<goal.y:
                for glove in s.parts_of("SpringBoxingGlove"):
                    a=math.radians(glove.angle)
                    if glove.connectedToPig and math.cos(a)>0 and -math.sin(a)*(goal.x-pig.x)>=0:
                        sim.gadget("SpringBoxingGlove",glove.direction)
                        jumped=True
                        break
        sim.step()
