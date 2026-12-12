"""Leave the ledge, coast through the fall, and resume thrust after observed landing."""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 2200


def play(sim):
    initial = sim.state
    initial_height = initial.pig.y
    launch_x = initial.pig.x
    solid = [p for p in initial.parts if p.connectedToPig and p.type != "Balloon"]
    span = max(p.x for p in solid) - min(p.x for p in solid) + 2 * initial.pig.interactiveRadius
    safe_speed = math.sqrt(2 * 9.81 * initial.pig.interactiveRadius)
    launch_ready = False
    motion_seen = False
    coasting = False
    landed = False
    driving = False
    fall_speed = 0
    last_pose = None
    pending = None
    balloon_pending = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        propellers = [p for p in state.parts_of("Propeller") if p.connectedToPig]
        balloons = [p for p in state.parts_of("Balloon") if p.connectedToPig and not p.popped]
        height = max(0, pig.y - goal.y)
        distance = goal.x - pig.x
        speed_squared = pig.vx * pig.vx + pig.vy * pig.vy
        motion_seen = motion_seen or speed_squared > pig.interactiveRadius * pig.interactiveRadius
        if not launch_ready and (state.movementStopped or (motion_seen and speed_squared < pig.interactiveRadius * pig.interactiveRadius / 16)):
            launch_ready = True
            initial_height = pig.y
            launch_x = pig.x
            print("launch-ready", sim.frame, pig.position, pig.linearVelocity, flush=True)
        if launch_ready and not coasting and pig.x - launch_x > span / 4 and pig.vx > pig.interactiveRadius:
            coasting = True
            print("coast", sim.frame, pig.position, pig.linearVelocity, flush=True)
        if coasting and not landed:
            fall_speed = min(fall_speed, pig.vy)
            if fall_speed < -safe_speed and pig.vy > fall_speed + safe_speed:
                landed = True
                print("landing", sim.frame, pig.position, pig.linearVelocity, flush=True)
        if landed and height <= 1.5 * span and not driving:
            driving = True
            print("drive", sim.frame, pig.position, pig.linearVelocity, flush=True)
        fall_time = (pig.vy + math.sqrt(pig.vy * pig.vy + 2 * 9.81 * height)) / 9.81
        blocked = coasting and landed and height > span and speed_squared < pig.interactiveRadius * pig.interactiveRadius / 16
        if balloons and (blocked or (height > span / 2 and distance <= max(span / 2, max(0, pig.vx) * fall_time))) and balloon_pending != len(balloons):
            sim.gadget("Balloon")
            balloon_pending = len(balloons)
            print("release", sim.frame, pig.position, pig.linearVelocity, len(balloons), flush=True)
        if propellers:
            propeller = propellers[0]
            if pending is not None and propeller.enabled == pending:
                pending = None
            angle = math.radians(propeller.angle)
            upward_limit = 0.25 if propeller.enabled else 0
            if driving:
                lookahead = pig.interactiveRadius / max(safe_speed, math.hypot(pig.vx, pig.vy))
                predicted = angle + pig.angularVelocity[2] * lookahead
                heading_ok = math.cos(angle) > 0 and math.cos(predicted) > 0 and min(math.sin(angle), math.sin(predicted)) >= -0.5
            else:
                heading_ok = math.cos(angle) > 0 and math.sin(angle) <= upward_limit
            desired = distance > max(span / 2, max(0, pig.vx) / 2) and heading_ok and ((launch_ready and not coasting) or driving)
            if pending is None and propeller.canBeEnabled and propeller.enabled != desired:
                sim.gadget("Propeller", direction=propeller.direction)
                pending = desired
                print("propeller", desired, sim.frame, pig.position, pig.linearVelocity, flush=True)
        if not propellers and not balloons and state.movementStopped:
            return
        if sim.frame % 100 == 0:
            print("flight", sim.frame, pig.position, pig.linearVelocity, "balloons", len(balloons), "angle", pig.angle, "props", [(p.enabled, p.canBeEnabled, p.angle, p.connectedToPig) for p in state.parts_of("Propeller")], flush=True)
        pose_bin = int((pig.angle + 45) % 360 / 45)
        if driving and pig.vx > pig.interactiveRadius and height > 0 and distance > span and pose_bin != last_pose:
            last_pose = pose_bin
            print("pose", sim.frame, [(p.type, round(p.x, 3), round(p.y, 3), round(p.angle, 2), p.connectedToPig) for p in state.parts], "omega", pig.angularVelocity, flush=True)
        sim.step()
