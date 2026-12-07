"""After collecting the box, coast when every connected part is predicted past the goal in episode_2/track_31 three-star."""
BLUEPRINT = 'three-star'
TARGET = [1, 2]
MIN_PASS = (8, 10)
MAX_FRAMES = 3000
import math

def play(sim):
    requested = False
    started = False
    pending = {}
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        wheels = [p for p in state.parts_of("StickyWheel") if p.active and p.connectedToPig]
        if not requested and wheels:
            sim.gadget("Engine")
            requested = True
        if requested and wheels and all(p.enabled for p in wheels):
            started = True
        for p in wheels:
            if p.id in pending and p.enabled == pending[p.id]:
                del pending[p.id]
        if started and wheels and state.collectables and all(p.collected for p in state.collectables):
            lowest = min(wheels, key=lambda p:p.y)
            goal = next(p for p in state.records if p.kind == "goal")
            pig = state.pig
            braking = False
            if pig.vy < 0 and pig.vx*(goal.x-pig.x)>0:
                projections = []
                for part in state.parts:
                    if part.active and part.connectedToPig:
                        disc = part.vy*part.vy+2*9.81*(part.y-goal.y)
                        if disc >= 0:
                            duration = (part.vy+math.sqrt(disc))/9.81
                            if duration > 0:
                                projections.append((part.x+part.vx*duration-goal.x)*pig.vx > part.interactiveRadius*abs(pig.vx))
                braking = bool(projections) and all(projections)
            for p in wheels:
                wanted = not braking and p.y <= lowest.y + lowest.interactiveRadius
                if p.id not in pending and p.enabled != wanted:
                    sim.touch(p.id)
                    pending[p.id] = wanted
                    break
        sim.step()
