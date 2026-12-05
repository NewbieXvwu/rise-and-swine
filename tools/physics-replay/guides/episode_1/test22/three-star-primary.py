"""Keep the canopies for the fall and fold them as the wheels return to the goal's height."""
import math
BLUEPRINT = "three-star"
TARGET = [1, 2]
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    pending = False
    folded = False
    upper_folded = False
    departed = False
    wheel_y = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        wheels = [p for p in state.parts_of("CartWheel") if p.connectedToPig]
        if wheel_y is None:
            wheel_y = min(p.y for p in wheels)
        if pig.y < wheel_y:
            departed = True
        if not upper_folded and True:
            sim.gadget("Umbrella", "Up")
            upper_folded = True
        if departed and not folded and wheels:
            parts = [p for p in state.parts if p.connectedToPig]
            width = max(p.x+p.interactiveRadius for p in parts)-min(p.x-p.interactiveRadius for p in parts)
            a = math.radians(pig.angle)
            dx = goal.x-pig.x
            dy = goal.y-pig.y
            dot = math.cos(a)*dx+math.sin(a)*dy
            cross = math.cos(a)*dy-math.sin(a)*dx
            aligned = pig.angularVelocity[2]>0 and dot>0 and abs(cross)*width <= pig.interactiveRadius*dot
            landed = min(p.y for p in wheels)<=goal.y and abs(pig.vy)<=abs(pig.vx)
            if aligned or landed:
                sim.gadget("Umbrella", "Left")
                folded = True
        bellows = [p for p in state.parts_of("Bellows") if p.connectedToPig]
        if pending and any(p.enabled for p in bellows):
            pending = False
        if not pending and any(not p.enabled for p in bellows):
            sim.gadget("Bellows")
            pending = True
        sim.step()
