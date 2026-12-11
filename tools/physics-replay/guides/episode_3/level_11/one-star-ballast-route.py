"""Trade one balloon for the sandbag to cross below the roof and climb outside."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 4000


def play(sim):
    initial = sim.state.pig
    initial_x = initial.x
    initial_y = initial.y
    pending = {}
    lightened_lift = False
    travelling = False
    bag_released = False
    returning = False
    release_count = None
    while not sim.ended:
        state = sim.state
        pig = state.pig
        goal = next(r for r in state.records if r.kind == "goal")
        outside_x = goal.x - (initial_x - goal.x)
        balloons = [p for p in state.parts_of("Balloon") if p.connectedToPig and not p.popped]
        if pig.y > initial_y + (goal.y - initial_y) / 3:
            travelling = True
        if not lightened_lift and pig.y > initial_y + (goal.y - initial_y) * 0.45:
            if balloons:
                sim.gadget("Balloon")
                lightened_lift = True
                print("cruise", sim.frame, pig.position, pig.linearVelocity)
        if pig.y > goal.y + pig.interactiveRadius:
            returning = True
        target_x = initial_x if not travelling else goal.x if returning else outside_x
        desired = max(-3, min(3, (target_x - pig.x) * 0.8))
        error = desired - pig.vx
        for p in state.parts_of("Fan"):
            if not p.canBeEnabled or not p.connectedToPig:
                continue
            if p.direction in pending:
                if p.enabled == pending[p.direction]:
                    del pending[p.direction]
                else:
                    continue
            needed = p.direction == "Right" and error > 0.2 or p.direction == "Left" and error < -0.2
            if p.enabled != needed:
                sim.gadget("Fan", p.direction)
                pending[p.direction] = needed
        if lightened_lift and not bag_released and pig.x <= goal.x - (initial_x - goal.x) / 3:
            if any(p.attached for p in state.parts_of("Sandbag")):
                sim.gadget("Sandbag")
                bag_released = True
                print("bag", sim.frame, pig.position)
        if returning and pig.y > goal.y and abs(pig.x - goal.x) < pig.interactiveRadius:
            if balloons and release_count != len(balloons):
                sim.gadget("Balloon")
                release_count = len(balloons)
                print("balloon", sim.frame, pig.position, len(balloons))
        if sim.frame % 100 == 0 and sim.frame < 2000:
            print("route", sim.frame, pig.position, pig.linearVelocity, len(balloons), returning, bag_released)
        if not balloons and pig.y < goal.y:
            return
        sim.step()
