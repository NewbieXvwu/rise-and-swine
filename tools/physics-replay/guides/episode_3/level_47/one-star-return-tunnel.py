"""Pass the platform on the right, then return underneath it to the goal.

First obtain clearance above the wheels, then use independent horizontal
propellers and the rotor pair. A turning column is constructed from the
observed launch, goal and vehicle width. Descend there, then reverse after
the observed landing to enter the lower tunnel.
"""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 6000


def play(sim):
    started = False
    start_sent = False
    span = None
    height = None
    cruise = None
    turn_column = None
    return_lift = False
    phase = "outbound"
    pending = {}
    last = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(record for record in state.records if record.kind == "goal")
        engines = [part for part in state.parts if part.get("class") == "Engine" and part.connectedToPig]
        if span is None:
            span = max(part.x + part.interactiveRadius for part in state.parts) - min(part.x - part.interactiveRadius for part in state.parts)
            height = max(part.y + part.interactiveRadius for part in state.parts) - min(part.y - part.interactiveRadius for part in state.parts)
            cruise = pig.y + height / 3
            turn_column = goal.x + 1.5 * (goal.x - pig.x) + span / 2
        if not start_sent and any(part.canBeEnabled for part in engines):
            sim.gadget("Engine")
            start_sent = True
        if start_sent and any(part.enabled for part in engines):
            started = True
        if not started:
            sim.step()
            continue
        if phase == "outbound" and turn_column - pig.x < pig.interactiveRadius:
            phase = "drop"
            print("drop", sim.frame, pig.position, pig.linearVelocity, "column", turn_column)
        if phase == "drop" and pig.y < goal.y + height and (state.movementStopped or abs(pig.vy) < pig.interactiveRadius / 2):
            phase = "return"
            print("return", sim.frame, pig.position, pig.linearVelocity)
        if phase == "return" and abs(pig.x - goal.x) < span / 2 and abs(pig.y - goal.y) < height:
            print("coast", sim.frame, pig.position, pig.linearVelocity)
            return
        flight_height = cruise + (height / 3 if pig.x > goal.x - span else 0)
        target_vx = min(span / 3, max(0, turn_column - pig.x)) if phase == "outbound" else (0 if phase == "drop" else -span / 3)
        if phase == "outbound" and pig.y < flight_height - pig.interactiveRadius:
            target_vx = 0
        target_y = flight_height if phase == "outbound" else goal.y + pig.interactiveRadius / 2
        velocity_error = target_vx - pig.vx
        right_wanted = velocity_error > pig.interactiveRadius / 4
        left_wanted = velocity_error < -pig.interactiveRadius / 4
        rotors = [part for part in state.parts_of("Rotor") if part.connectedToPig]
        rotor_active = any(part.enabled for part in rotors)
        projected_y = pig.y + 2 * pig.vy
        rotor_wanted = rotor_active
        if projected_y < target_y - pig.interactiveRadius / 4:
            rotor_wanted = True
        elif projected_y > target_y + pig.interactiveRadius / 4:
            rotor_wanted = False
        if phase == "outbound":
            rotor_wanted = True
        elif phase == "drop":
            rotor_wanted = pig.vy < -height / 3
        else:
            if pig.y < goal.y + pig.interactiveRadius / 2:
                return_lift = True
            rotor_wanted = return_lift
        controls = [("Propeller", "Right", right_wanted), ("Propeller", "Left", left_wanted), ("Rotor", "Up", rotor_wanted)]
        controls.sort(key=lambda control: not control[2])
        for kind, direction, wanted in controls:
            parts = [part for part in state.parts_of(kind) if part.connectedToPig and part.direction == direction]
            if not parts:
                continue
            key = (kind, direction)
            active = any(part.enabled for part in parts)
            if key in pending and active == pending[key]:
                del pending[key]
            if not pending and active != wanted:
                sim.gadget(kind, direction)
                pending[key] = wanted
                break
        if last is None or math.hypot(pig.x - last[0], pig.y - last[1]) > height:
            print("motion", sim.frame, phase, pig.position, pig.linearVelocity, pig.angle)
            last = (pig.x, pig.y)
        sim.step()
    print("end", sim.frame, phase, sim.state.pig.position, sim.state.pig.linearVelocity, "pending", pending, "parts", [(part.type, part.direction, part.enabled, part.connectedToPig) for part in sim.state.parts])
