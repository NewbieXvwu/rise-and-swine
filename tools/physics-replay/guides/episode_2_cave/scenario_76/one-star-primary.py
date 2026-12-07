"""Use the cave76 bottle while the cart approaches its box and continue toward the goal."""
BLUEPRINT="one-star"
TARGET="goal"
MIN_PASS=(8,10)
MAX_FRAMES=3000
import math

def play(sim):
    fired=False
    span=None
    while not sim.ended:
        s=sim.state
        if s.completed:return
        pig=s.pig
        if span is None:span=max(p.x for p in s.parts)-min(p.x for p in s.parts)+2*pig.interactiveRadius
        boxes=[p for p in s.collectables if not p.collected]
        if not fired and boxes:
            box=min(boxes,key=lambda p:math.hypot(p.x-pig.x,p.y-pig.y))
            if abs(box.x-pig.x)<span and pig.vx*(box.x-pig.x)>0:
                for bottle in s.parts_of("CokeBottle"):
                    a=math.radians(bottle.angle)
                    if bottle.active and bottle.connectedToPig and math.cos(a)*(box.x-pig.x)>0:
                        sim.gadget("CokeBottle",bottle.direction)
                        fired=True
                        break
        sim.step()
