"""Fold the umbrellas on the first slope and boost from its level end.

Gravity supplies the first descent. The bottles fire after vertical
motion levels out, and the umbrellas reopen after the lift has ended.
"""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    start_y = None
    span = None
    umbrella_pending = False
    umbrella_closed = False
    umbrella_touched = False
    levelled = False
    fired = False
    lift_seen = False
    lift_rose = False
    opened = False
    broke = False
    last_x = None
    dropped = False
    landed = False
    soda_fired = False
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(item for item in state.records if item.kind == "goal")
        if start_y is None:
            start_y = pig.y
            span = max(part.x + part.interactiveRadius for part in state.parts) - min(part.x - part.interactiveRadius for part in state.parts)
        direction = 1 if goal.x > pig.x else -1
        umbrellas = [part for part in state.parts_of("Umbrella") if part.connectedToPig]
        if umbrella_pending and any(part.enabled for part in umbrellas):
            umbrella_closed = not umbrella_closed
            umbrella_pending = False
        if umbrellas and not umbrella_touched:
            sim.gadget("Umbrella", umbrellas[0].direction)
            umbrella_pending = True
            umbrella_touched = True
            print("fold", sim.frame, pig.position, pig.linearVelocity)
        descended = pig.y < start_y - span
        if descended and not levelled and abs(pig.vy) < pig.interactiveRadius and pig.vx * direction > 0 and abs(math.sin(math.radians(pig.angle))) < 0.1:
            levelled = True
            print("levelled", sim.frame, pig.position, pig.linearVelocity)
        bottles = [part for part in state.parts_of("CokeBottle") if part.connectedToPig]
        soda = [part for part in state.parts_of("SodaBottle") if part.connectedToPig]
        if levelled and not fired and bottles:
            sim.gadget("CokeBottle", bottles[0].direction)
            fired = True
            print("boost", sim.frame, pig.position, pig.linearVelocity, pig.angle)
        if fired and any(part.enabled for part in bottles):
            lift_seen = True
        if fired and pig.vy > pig.interactiveRadius:
            lift_rose = True
        lift_ended = lift_seen and not any(part.enabled for part in bottles)
        descending_after_lift = lift_rose and pig.vy < -pig.interactiveRadius
        if lift_ended and pig.vy < -2 * pig.interactiveRadius:
            dropped = True
        if dropped and not landed and abs(pig.vy) < pig.interactiveRadius and pig.vx * direction > 0:
            landed = True
            print("landed", sim.frame, pig.position, pig.linearVelocity, pig.angle)
        if fired and not opened and umbrella_closed and not umbrella_pending and umbrellas and all(not part.enabled for part in umbrellas) and landed and pig.vy < -abs(pig.vx):
            sim.gadget("Umbrella", umbrellas[0].direction)
            umbrella_pending = True
            opened = True
            print("open", sim.frame, pig.position, pig.linearVelocity, pig.angle)
        near_goal_height = pig.y < goal.y + span / 2
        level_motion = abs(pig.vy) < pig.interactiveRadius and pig.vx * direction > 0
        if opened and near_goal_height and level_motion and not soda_fired and soda and math.cos(math.radians(soda[0].angle)) * direction > 0.9:
            sim.gadget("SodaBottle", soda[0].direction)
            soda_fired = True
            print("soda", sim.frame, pig.position, pig.linearVelocity, pig.angle)
        if last_x is None or abs(pig.x - last_x) > span:
            print("motion", sim.frame, pig.position, pig.linearVelocity, pig.angle)
            last_x = pig.x
        if opened and state.movementStopped:
            print("stopped", sim.frame, pig.position, pig.linearVelocity, pig.angle)
            return
        if state.broken and not broke:
            print("broken", sim.frame, pig.position, pig.linearVelocity)
            broke = True
        if sim.frame == MAX_FRAMES - 16:
            print("end-position", pig.position, pig.linearVelocity, pig.angle)
        sim.step()
