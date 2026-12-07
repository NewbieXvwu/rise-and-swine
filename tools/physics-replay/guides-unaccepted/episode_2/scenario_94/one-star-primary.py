"""Swing into the canyon, recast toward Goal during descent, and recover a short landing with an upward goal-facing shot in episode_2/scenario_94 one-star."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

import math

def play(sim):
    fired = False
    released = False
    departed = False
    corrected = False
    correction_origin = None
    correction_moved = False
    final_release = False
    previous_error = None
    floor_fired = False
    floor_departed = False
    floor_origin = None
    floor_released = False
    start = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        hook = state.parts_of("GrapplingHook")[0]
        if not fired and state.movementStopped and hook.canBeEnabled:
            start = (pig.x, pig.y)
            sim.gadget("GrapplingHook", hook.direction)
            fired = True
        if fired and math.hypot(pig.x-start[0], pig.y-start[1]) > pig.interactiveRadius:
            departed = True
        if departed and not released and hook.enabled:
            goal = next(p for p in state.records if p.kind == "goal")
            span = 2*max(math.hypot(p.x-pig.x,p.y-pig.y)+p.interactiveRadius for p in state.parts if p.connectedToPig)
            if abs(goal.x-pig.x) < span and pig.vx*(goal.x-pig.x)>0 and pig.vy<0:
                sim.gadget("GrapplingHook", hook.direction)
                released = True
        if released and not corrected and not hook.enabled and hook.canBeEnabled:
            goal = next(p for p in state.records if p.kind == "goal")
            a = math.radians(hook.angle)
            dx,dy = goal.x-hook.x,goal.y-hook.y
            along = dx*math.cos(a)+dy*math.sin(a)
            cross = abs(dx*math.sin(a)-dy*math.cos(a))
            if pig.y>goal.y+pig.interactiveRadius and along>0 and cross<pig.interactiveRadius:
                sim.gadget("GrapplingHook",hook.direction)
                corrected = True
                correction_origin = (pig.x,pig.y)
        if corrected and math.hypot(pig.x-correction_origin[0],pig.y-correction_origin[1])>pig.interactiveRadius:
            correction_moved = True
        if correction_moved and not final_release and hook.enabled:
            goal = next(p for p in state.records if p.kind == "goal")
            disc = pig.vy*pig.vy+2*9.81*(pig.y-goal.y)
            if disc >= 0 and pig.y < correction_origin[1]-pig.interactiveRadius:
                duration = (pig.vy+math.sqrt(disc))/9.81
                landing = pig.x+pig.vx*duration
                if duration>0 and pig.vx*(goal.x-pig.x)>0:
                    error = abs(landing-goal.x)
                    if error<pig.interactiveRadius or (previous_error is not None and error>previous_error):
                        sim.gadget("GrapplingHook",hook.direction)
                        final_release = True
                    previous_error = error
                else:
                    previous_error = None
        if final_release and not floor_fired and not hook.enabled and hook.canBeEnabled:
            goal = next(p for p in state.records if p.kind == "goal")
            a = math.radians(hook.angle)
            if pig.y < goal.y + pig.interactiveRadius and math.sin(a) > 0 and math.cos(a)*(goal.x-hook.x) + math.sin(a)*(goal.y-hook.y) > 0:
                sim.gadget("GrapplingHook", hook.direction)
                floor_fired = True
                floor_origin = (pig.x,pig.y)
        if floor_fired and math.hypot(pig.x-floor_origin[0],pig.y-floor_origin[1]) > pig.interactiveRadius:
            floor_departed = True
        if floor_departed and not floor_released and hook.enabled:
            goal = next(p for p in state.records if p.kind == "goal")
            disc = pig.vy*pig.vy+2*9.81*(pig.y-goal.y)
            if disc >= 0 and pig.vx*(goal.x-pig.x)>0:
                duration = (pig.vy+math.sqrt(disc))/9.81
                if duration>0 and abs(pig.x+pig.vx*duration-goal.x)<pig.interactiveRadius:
                    sim.gadget("GrapplingHook", hook.direction)
                    floor_released = True
        sim.step()
