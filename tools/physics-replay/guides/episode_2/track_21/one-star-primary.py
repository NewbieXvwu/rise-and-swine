"""Drive the track_21 roof wheels and use the downward gloves when the vehicle finishes moving and rests."""
BLUEPRINT="one-star"
TARGET="goal"
MIN_PASS=(8,10)
MAX_FRAMES=3000

def play(sim):
    started=False
    punched=False
    moved=False
    pending=False
    while not sim.ended:
        s=sim.state
        if s.completed:return
        gloves=[p for p in s.parts_of("SpringBoxingGlove") if p.connectedToPig]
        if not started:
            sim.gadget("Engine")
            started=True
        active=any(p.enabled for p in gloves)
        if pending and active:pending=False
        if punched and not s.movementStopped:moved=True
        if gloves and not pending and not active and s.movementStopped and (not punched or moved):
            sim.gadget("SpringBoxingGlove",gloves[0].direction)
            punched=True
            pending=True
            moved=False
        sim.step()
