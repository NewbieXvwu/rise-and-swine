"""Scenario 81: drive the lowest powered wheels along the road to the goal."""
BLUEPRINT = "one-star"
TARGET = "goal"
MIN_PASS = (8, 10)
MAX_FRAMES = 3000

def play(sim):
    span=height=None
    engine_pending=False
    started=False
    pending={}
    while not sim.ended:
        state=sim.state
        if state.completed:
            return
        pig=state.pig
        goal=next(p for p in state.records if p.kind=="goal")
        if span is None:
            span=max(p.x+p.interactiveRadius for p in state.parts)-min(p.x-p.interactiveRadius for p in state.parts)
            height=max(p.y+p.interactiveRadius for p in state.parts)-min(p.y-p.interactiveRadius for p in state.parts)
        if abs(goal.x-pig.x)<span and abs(goal.y-pig.y)<height:
            sim.step()
            continue
        cameras=[p for p in state.records if p.kind=="body" and p.id.endswith("/Listener")]
        visible=cameras and abs(cameras[0].x-pig.x)<span*2 and abs(cameras[0].y-pig.y)<span*2
        engines=[p for p in state.parts if p.type.startswith("Engine") and p.connectedToPig]
        wheels=[p for p in state.parts if p.type in ("MotorWheel","StickyWheel") and p.connectedToPig and p.canBeEnabled]
        if not wheels:
            sim.step()
            continue
        active_engine=any(p.enabled for p in engines)
        if engine_pending and active_engine:
            engine_pending=False
        if visible and not active_engine and not engine_pending:
            sim.gadget("Engine")
            engine_pending=True
            started=True
        low=min(p.y for p in wheels)
        radius=min(p.interactiveRadius for p in wheels)
        for wheel in wheels:
            wanted=wheel.y<=low+radius
            if wheel.id in pending and wheel.enabled==pending[wheel.id]:
                del pending[wheel.id]
            if visible and started and not engine_pending and wheel.id not in pending and wheel.enabled!=wanted:
                sim.touch(wheel.id)
                pending[wheel.id]=wanted
        sim.step()
