"""Ignite both rockets during the first descent and follow the loop to the goal."""
import math

BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    initial = sim.state
    start_y = initial.pig.y
    span = max(p.x for p in initial.parts) - min(p.x for p in initial.parts) + 2 * initial.pig.interactiveRadius
    fired = set()
    burn_seen = False
    last = None
    while not sim.ended:
        state = sim.state
        if state.completed:
            return
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        rockets = [p for p in state.parts_of("Rocket") if p.connectedToPig and p.id not in fired]
        burning = any(p.enabled for p in state.parts_of("Rocket") if p.id in fired)
        burn_seen = burn_seen or burning
        if rockets:
            rocket = min(rockets, key=lambda p: p.x)
            angle = math.radians(rocket.angle)
            predicted = angle + pig.angularVelocity[2] * span / max(pig.interactiveRadius, math.hypot(pig.vx, pig.vy))
            descent = not fired and start_y - pig.y > 2 * span and pig.vx < -math.sqrt(2 * 9.81 * pig.interactiveRadius) and math.cos(angle) < -0.8
            exit_boost = fired and burn_seen and not burning and pig.vx > pig.interactiveRadius and goal.x - pig.x > span and math.cos(angle) > 0.8 and math.cos(predicted) > 0.8
            lifting = fired and burn_seen and pig.vx > 0 and 0 < pig.vy < math.sqrt(2 * 9.81 * pig.interactiveRadius) and math.cos(angle) > 0 and math.sin(angle) > 0.5
            if descent or exit_boost or lifting:
                if fired:
                    sim.gadget("Rocket", rocket.direction)
                else:
                    sim.gadget("Rocket", rocket.direction)
                    fired.update(p.id for p in rockets)
                fired.add(rocket.id)
                print("launch", sim.frame, rocket.id, pig.position, pig.linearVelocity, rocket.angle, flush=True)
        if last is None or math.hypot(pig.x - last[0], pig.y - last[1]) > 8 * pig.interactiveRadius:
            print("travel", sim.frame, [round(pig.x, 3), round(pig.y, 3)],
                  [round(pig.vx, 3), round(pig.vy, 3)], round(pig.angle, 2),
                  "rockets", [(p.enabled, p.connectedToPig) for p in state.parts_of("Rocket")], flush=True)
            last = (pig.x, pig.y)
        if sim.frame % 500 == 0:
            print("sample", sim.frame, pig.position, pig.linearVelocity, pig.angle, flush=True)
        sim.step()
