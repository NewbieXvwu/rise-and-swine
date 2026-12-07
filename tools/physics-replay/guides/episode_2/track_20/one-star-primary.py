"""Let the track_20 one-star vehicle finish its initial settling before enabling the adhesive wheels."""
BLUEPRINT="one-star"
TARGET="goal"
MIN_PASS=(8,10)
MAX_FRAMES=3000

def play(sim):
    started=False
    while not sim.ended:
        s=sim.state
        if s.completed:return
        if not started and s.movementStopped:
            sim.gadget("Engine")
            started=True
        sim.step()
