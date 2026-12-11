"""Ascend through the launch shaft before steering onto the upper goal."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000


def play(sim):
    initial = sim.state.pig
    initial_x = initial.x
    initial_y = initial.y
    pending = set()
    crossing = False
    popped_count = None
    previous_balloon_count = None
    while not sim.ended:
        state = sim.state
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        balloons = [p for p in state.parts_of("Balloon") if p.connectedToPig and not p.popped]
        if pig.y >= goal.y:
            crossing = True
        altitude = (pig.y - initial_y) / (goal.y - initial_y)
        blend = max(0, min(1, (altitude - 0.25) / 0.25))
        target_x = goal.x if crossing else goal.x + (initial_x - goal.x) * blend
        gain = 2 if not crossing and blend > 0 else 0.7
        speed = 3 if gain > 1 else 2
        desired = max(-speed, min(speed, (target_x - pig.x) * gain))
        for p in state.parts_of("Bellows"):
            if p.enabled:
                pending.discard(p.direction)
            if p.direction in pending or p.enabled or not p.canBeEnabled or not p.connectedToPig:
                continue
            error = desired - pig.vx
            helps = p.direction == "Right" and error > 0.3 or p.direction == "Left" and error < -0.3
            if helps:
                sim.gadget("Bellows", p.direction)
                pending.add(p.direction)
        drop = crossing and pig.y > goal.y and (len(balloons) > 2 or abs(pig.x - goal.x) < pig.interactiveRadius)
        if drop and balloons and popped_count != len(balloons):
            sim.gadget("Balloon")
            popped_count = len(balloons)
            print("release", sim.frame, pig.position, len(balloons))
        if sim.frame % 50 == 0 and sim.frame < 650 or previous_balloon_count != len(balloons):
            print("ascent", sim.frame, pig.position, pig.linearVelocity, len(balloons), crossing)
        previous_balloon_count = len(balloons)
        if not balloons and pig.y < goal.y:
            return
        sim.step()
