"""Pull scenario_74 toward the goal with its leading roof wheel while the other wheel rolls freely."""
BLUEPRINT = 'one-star'
TARGET = 'goal'
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    phase=0
    off_id=None
    span=None
    settled=False
    while not sim.ended:
        s=sim.state
        if s.completed:return
        engines=[p for p in s.parts if p.get("class")=="Engine"]
        goal=next(p for p in s.records if p.kind=="goal")
        if off_id is None:
            dx=goal.x-s.pig.x
            off_id=min(s.parts_of("StickyWheel"),key=lambda p:(p.x-s.pig.x)*dx).id
            span=max(max(p.x for p in s.parts)-min(p.x for p in s.parts),max(p.y for p in s.parts)-min(p.y for p in s.parts))+max(p.interactiveRadius for p in s.parts)
        if s.movementStopped:settled=True
        camera=next((p for p in s.bodies if p.id.endswith("/Listener")),None)
        visible=camera and abs(camera.x-s.pig.x)<span*2 and abs(camera.y-s.pig.y)<span*2
        off=next(p for p in s.parts if p.id==off_id)
        if phase==0 and settled and visible:
            sim.gadget("Engine")
            phase=1
        elif phase==1 and any(p.enabled for p in engines) and off.enabled:
            sim.touch(off.id)
            phase=2
        sim.step()
