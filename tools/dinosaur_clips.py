"""The clips of the dinosaurs that generate-dinosaur-models.py builds. Writes nothing by itself.

Raptor: idle, walk, stalk (low and slow), run, call (call), crouch (release), pounce, bite (impact), hurt, sleep, death,
spawn. Pterodactyl: idle, hop, sleep, call (call), soar, glide_turn, flap (beat), fly, dive, strike (impact), takeoff, land,
hurt, death, spawn. Triceratops: idle, walk, run (the charge), graze, windup (release), gore (impact), daze, ram (impact,
the blow its rider asks for), hurt, sleep, death, spawn.

A leg is solved from where its foot is to stand, so a foot on the ground never slides; the speeds a gait was made for are
printed when the models are written and belong in the configs.
"""
import importlib.util
import math
from pathlib import Path

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("dinosaur_kit", HERE / "dinosaur_kit.py")
dino = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(dino)
Clip, blink, lids, look, gait = dino.Clip, dino.blink, dino.lids, dino.look, dino.gait
FLAT = (0.0, 0.0, 0.0)


# ==== the raptor =====================================================================================

def raptor(leg):
    out = {}

    def body(clip, t, lean=0, turn=0, roll=0, lift=0, shift=0, neck=(0, 0, 0), head=(0, 0, 0), jaw=0, crest=0, arm=0, hand=0,
             tail=(0, 0, 0), curl=0):
        clip.rot("Torso", (t, lean, turn, roll)).pos("Torso", (t, 0, lift, shift))
        clip.rot("Neck", (t, *neck)).rot("Head", (t, *head)).rot("Jaw", (t, jaw, 0, 0)).rot("Crest", (t, crest, 0, 0))
        clip.rot("Tail", (t, *tail)).rot("TailMid", (t, tail[0] * 0.5, tail[1] * 0.8 + curl, 0)).rot("TailTip", (t, tail[0] * 0.4, tail[1] + curl, 0))
        for side, s in (("R", 1), ("L", -1)):
            clip.rot("Arm" + side, (t, arm, 0, 6 * s if arm > 20 else 0)).rot("ArmLower" + side, (t, hand, 0, 0))

    def stand(clip, t, right=FLAT, left=FLAT, **how):
        """The whole body in one key: each foot as (step, raised, pitch)."""
        body(clip, t, **how)
        for side, (step, raised, pitch) in (("R", right), ("L", left)):
            leg.key(clip, side, t, lift=how.get("lift", 0), shift=how.get("shift", 0), step=step, raised=raised, pitch=pitch, lean=how.get("lean", 0))

    # Never quite still: the head snaps from one thing to the next as a bird's does
    idle = out["idle"] = Clip(4.8, loop=True)
    for t, yaw, tilt, breath in ((0, 0, 0, 0), (0.9, 0, 0, 0.3), (1.05, 32, 10, 0.3), (2.1, 32, 10, 0), (2.25, -24, -6, 0), (3.3, -24, -6, 0.3),
                                 (3.45, 4, 16, 0.3), (4.2, 4, 16, 0), (4.4, 0, 0, 0), (4.8, 0, 0, 0)):
        stand(idle, t, lift=breath - 0.3, neck=(0, yaw * 0.4, 0), head=(0, yaw * 0.7, tilt), hand=8 * breath, tail=(2, yaw * -0.25, 0))
    blink(idle, 1.0, 2.2, 3.9)
    look(idle, (0, 0), (0.9, 0), (1.0, -1), (2.1, 0), (2.2, 1), (3.3, 0), (4.8, 0))

    def step(name, length, stride, height, stance, bob, lean, neck, head, crest=0, arm=0, hand=0, sway=6.0, roll=2.0, jaw=0):
        clip = out[name] = Clip(length, loop=True)
        rise = lambda u: bob[0] + bob[1] * math.cos(4 * math.pi * (u - 0.05))
        for side, shift in (("R", 0.0), ("L", 0.5)):
            speed = gait(clip, leg, side, shift, stride, height, stance, bob=rise, lean=lambda u: lean)
        for i in range(13):
            u = i / 12
            beat, nod = math.sin(2 * math.pi * u), math.cos(4 * math.pi * u)
            body(clip, u * length, lean=lean, roll=beat * roll, lift=rise(u), neck=(neck + nod * 3, 0, -beat * roll), head=(head - nod * 4, 0, 0),
                 crest=crest, arm=arm + nod * 3, hand=hand, tail=(-lean * 0.6 + nod * 2, beat * sway, 0), jaw=jaw)
        print("  raptor %s: %.2f blocks a second" % (name, speed))
        return clip

    step("walk", 0.72, 13.0, 3.0, 0.58, (-0.5, 0.35), 0, 0, 0)
    step("stalk", 1.0, 12.0, 3.6, 0.62, (-4.2, 0.25), -4, -34, 30, crest=-14, arm=14, hand=-10, sway=9, roll=3)
    run = step("run", 0.40, 21.0, 5.5, 0.38, (-1.6, 1.0), -8, -30, 32, crest=-20, arm=24, hand=-24, sway=5, roll=3, jaw=-8)
    blink(run)

    # Two barks to the rest of the pack, the head thrown up and the crest open
    call = out["call"] = Clip(1.3)
    stand(call, 0)
    stand(call, 0.2, lift=-1.6, lean=-6, neck=(-14, 0, 0), head=(-8, 0, 0), crest=10)
    stand(call, 0.38, lift=0.2, lean=12, neck=(16, 0, 0), head=(22, 0, 0), jaw=-38, crest=52, arm=16, hand=14, tail=(-10, 0, 0))
    stand(call, 0.56, lean=9, neck=(10, 0, 0), head=(14, 0, 0), jaw=-10, crest=44, arm=10, hand=8, tail=(-6, 0, 0))
    stand(call, 0.74, lift=0.2, lean=13, neck=(16, 6, 0), head=(24, 8, 0), jaw=-40, crest=56, arm=16, hand=14, tail=(-10, 0, 0))
    stand(call, 0.98, lean=8, neck=(8, 0, 0), head=(12, 0, 0), jaw=-14, crest=36, tail=(-4, 0, 0))
    stand(call, 1.3)
    call.event(0.38, "call", hard=False)

    # The gather before the leap: down on its hams, tail stiff, eyes on the one it picked
    crouch = out["crouch"] = Clip(0.62)
    stand(crouch, 0)
    for t, sink, tread in ((0.2, -6.4, 0), (0.32, -7.2, 1), (0.44, -7.0, -1), (0.54, -7.8, 0)):
        stand(crouch, t, lift=sink, shift=2.6, lean=-7, roll=tread * 2, neck=(-26, 0, 0), head=(30, 0, 0), crest=-18, arm=-18, hand=20, tail=(12, tread * 8, 0))
    stand(crouch, 0.62, lift=-3.0, shift=-1.0, lean=8, neck=(-20, 0, 0), head=(14, 0, 0), jaw=-20, crest=10, arm=30, hand=10, tail=(4, 0, 0))
    crouch.event(0.6, "release", hard=False)

    # In the air with both sickles thrown forward; it holds the pose until it lands
    pounce = out["pounce"] = Clip(0.8)
    legs = {"R": (-7.0, 9.0, 52), "L": (-5.0, 7.4, 46)}
    for t, lean, open_, reach in ((0, 8, -14, 0.3), (0.12, 26, -36, 1.0), (0.5, 24, -34, 1.0), (0.66, 6, -10, 0.2), (0.8, 0, 0, 0)):
        feet = {side: tuple(v * reach for v in legs[side]) for side in "RL"}
        stand(pounce, t, right=feet["R"], left=feet["L"], lean=lean, lift=-3.2 if t == 0.66 else 0, neck=(-lean * 0.9, 0, 0), head=(-lean * 0.3, 0, 0), jaw=open_,
              crest=lean * 1.4, arm=lean * 2.2, hand=lean * 0.8, tail=(-lean * 0.8, 0, 0))

    # A dart of the head from the coiled neck, a shake, and back
    bite = out["bite"] = Clip(0.52)
    stand(bite, 0)
    stand(bite, 0.13, shift=2.0, lift=-1.2, lean=6, neck=(24, 0, 0), head=(-16, 0, 0), jaw=-34, crest=26, arm=-8)
    stand(bite, 0.22, shift=-3.4, lift=-1.8, lean=-10, neck=(-42, 0, 0), head=(38, 0, 0), jaw=-4, crest=10, arm=26, hand=16, tail=(10, 0, 0))
    stand(bite, 0.31, shift=-2.6, lift=-1.6, lean=-8, neck=(-34, 16, 0), head=(30, 18, 14), jaw=0, crest=10, arm=18, tail=(8, -12, 0))
    stand(bite, 0.52)
    bite.event(0.22, "impact")

    hurt = out["hurt"] = Clip(0.34)
    hurt.rot("Head", (0, 0, 0, 0), (0.08, 16, 18, 10), (0.34, 0, 0, 0)).rot("Neck", (0, 0, 0, 0), (0.08, 10, 8, 0), (0.34, 0, 0, 0))
    hurt.rot("Jaw", (0, 0, 0, 0), (0.08, -30, 0, 0), (0.34, 0, 0, 0)).rot("Crest", (0, 0, 0, 0), (0.1, 34, 0, 0), (0.34, 0, 0, 0))
    hurt.rot("Tail", (0, 0, 0, 0), (0.1, 0, 18, 0), (0.34, 0, 0, 0))

    # Curled on the ground like a goose, the head laid back along its side
    sleep = out["sleep"] = Clip(4.4, loop=True)
    for t, breath in ((0, 0), (2.2, 0.3), (4.4, 0)):
        stand(sleep, t, right=(-1.0, 0.2, 0), left=(-1.0, 0.2, 0), lift=-13.6 + breath, neck=(-44, 52, 0), head=(26, 58, 0), arm=-62, hand=66, crest=-34, tail=(3, 14, 0), curl=16)
    blink(sleep, held=True)

    death = out["death"] = Clip(1.1)
    stand(death, 0)
    stand(death, 0.22, lift=-4, lean=14, roll=10, neck=(20, 14, 0), head=(18, 0, 0), jaw=-36, crest=40, arm=20, tail=(-10, 0, 0))
    for t, lift, flop in ((0.62, -13.9, 0), (0.72, -13.0, 5), (0.82, -13.9, 0), (1.1, -13.9, 0)):
        body(death, t, roll=86, lift=lift, neck=(-20 + flop, 0, 8), head=(-10 + flop, 0, 6), jaw=-16, crest=-10, arm=24, hand=10, tail=(4, -11, 0))
        for side, thigh in (("R", 26), ("L", -4)):
            death.rot("Leg" + side, (t, thigh + flop, 0, 0)).rot("Shin" + side, (t, -34, 0, 0)).rot("Foot" + side, (t, -28, 0, 0))
    lids(death, (0, 0), (0.8, 0), (1.0, 1), (1.1, 1))

    spawn = out["spawn"] = Clip(0.5)
    stand(spawn, 0, lift=-6, neck=(-20, 0, 0), head=(20, 0, 0))
    stand(spawn, 0.3, lift=0.4, crest=20)
    stand(spawn, 0.5)
    return out


# ==== the pterodactyl ================================================================================

def pterodactyl(leg):
    out = {}
    stand_lean, hunch, peer = 46, (-34, 0, 0), (-14, 0, 0)

    def wings(clip, t, fold=0.0, up=(0, 0, 0), left=None, sweep=0.0):
        """Fold 0 is spread, 1 folded back along the body with the outer panels doubled over; up raises the three panels;
        sweep draws the whole wing back into a dart."""
        for side, s, lift in (("R", 1, up), ("L", -1, up if left is None else left)):
            clip.rot("Arm" + side, (t, 0, (-74 * fold - 34 * sweep) * s, (lift[0] - 52 * fold) * s))
            clip.rot("WingMid" + side, (t, 0, (158 * fold + 22 * sweep) * s, lift[1] * s)).rot("WingTip" + side, (t, 0, (-160 * fold - 40 * sweep) * s, lift[2] * s))
            clip.pos("WingMid" + side, (t, 0, 0.5 * fold, 0)).pos("WingTip" + side, (t, 0, 0.5 * fold, 0))

    def body(clip, t, lean, roll, lift, neck, head, jaw, tail):
        clip.rot("Torso", (t, lean, 0, roll)).pos("Torso", (t, 0, lift, 0)).rot("Neck", (t, *neck)).rot("Head", (t, *head))
        clip.rot("Jaw", (t, jaw, 0, 0)).rot("Tail", (t, tail, 0, 0))

    def stand(clip, t, lean=stand_lean, lift=0.0, neck=hunch, head=peer, jaw=0, fold=1.0, up=(0, 0, 0), step=(0, 0), raised=0.0, roll=0.0):
        body(clip, t, lean, roll, lift, neck, head, jaw, -20)
        wings(clip, t, fold, up)
        for side, at in zip("RL", step):
            leg.key(clip, side, t, lift=lift, step=at, raised=raised, lean=lean)

    def fly(clip, t, lean=0, roll=0, lift=0.0, neck=(2, 0, 0), head=(-6, 0, 0), jaw=0, fold=0.0, up=(6, 4, 8), left=None, legs=(-70, -14, -30), tail=0, sweep=0.0):
        body(clip, t, lean, roll, lift, neck, head, jaw, tail)
        wings(clip, t, fold, up, left, sweep)
        for side in "RL":
            for bone, angle in zip(("Leg", "Shin", "Foot"), legs):
                clip.rot(bone + side, (t, angle, 0, 0))

    idle = out["idle"] = Clip(5.0, loop=True)
    for t, yaw, breath, jaw in ((0, 0, 0, 0), (1.2, 0, 1, 0), (1.5, 34, 1, 0), (2.4, 34, 0, 0), (2.6, 20, 0, -12), (2.75, 20, 0, 0), (3.2, -30, 1, 0), (4.3, -30, 0, 0), (4.6, 0, 0, 0), (5.0, 0, 0, 0)):
        stand(idle, t, lean=stand_lean + breath, neck=(-34, yaw * 0.4, 0), head=(-14, yaw, 0), jaw=jaw, up=(breath, 0, 0))
    blink(idle, 1.4, 3.1, 4.5)
    look(idle, (0, 0), (1.2, 0), (1.4, -1), (2.6, 0), (3.1, 1), (4.3, 0), (5.0, 0))

    sleep = out["sleep"] = Clip(4.8, loop=True)
    for t, breath in ((0, 0), (2.4, 1.6), (4.8, 0)):
        stand(sleep, t, lean=54 + breath, lift=-2.0, neck=(-70, 20, 0), head=(-52, 24, 0), up=(2 + breath, 0, 0))
    blink(sleep, held=True)

    # On the ground it hops, its half-open wings keeping the balance
    hop = out["hop"] = Clip(0.6, loop=True)
    for t, lift, step, raised, flare in ((0, -0.8, 0, 0, 0.85), (0.12, 0.6, 2.4, 0.4, 0.72), (0.28, 2.6, 0, 2.8, 0.62), (0.44, 0.6, -2.4, 0.5, 0.72), (0.52, -1.2, -1.0, 0, 0.85), (0.6, -0.8, 0, 0, 0.85)):
        stand(hop, t, lean=stand_lean - 6, lift=lift, step=(step, step), raised=raised, fold=flare, up=(12 + lift * 4, 0, 0))

    call = out["call"] = Clip(1.2)
    stand(call, 0)
    stand(call, 0.25, lean=52, neck=(-10, 0, 0), head=(6, 0, 0), fold=0.8, up=(18, 0, 0), jaw=-10)
    stand(call, 0.45, lean=40, neck=(-46, 0, 0), head=(-4, 0, 0), fold=0.55, up=(34, 8, 0), jaw=-36)
    stand(call, 0.8, lean=42, neck=(-44, 8, 0), head=(-6, 10, 0), fold=0.6, up=(30, 6, 0), jaw=-30)
    stand(call, 1.2)
    call.event(0.45, "call", hard=False)

    # Hung on still air: the tips breathe, the long head reads the ground from side to side
    soar = out["soar"] = Clip(4.4, loop=True)
    for t, roll, yaw, give in ((0, 0, 0, 0), (1.1, 2.5, 20, 1), (2.2, 0, 0, 0), (3.3, -2.5, -20, 1), (4.4, 0, 0, 0)):
        fly(soar, t, roll=roll, neck=(0, yaw * 0.4, 0), head=(-14, yaw, 0), up=(7 + give, 4 + give, 7 + give * 3))
    blink(soar, 0.9, 3.0)
    look(soar, (0, 0), (1.1, -1), (3.3, 1), (4.4, 0))

    turn = out["glide_turn"] = Clip(3.0, loop=True)
    for t, give in ((0, 0), (1.5, 1.5), (3, 0)):
        fly(turn, t, lean=2, neck=(0, 12, 0), head=(-16, 22, 6), up=(10 + give, 5, 14 + give), left=(6 + give, 4, 8 + give), tail=-6)

    def beat(clip, t, k):
        """k from 1, wings high, to -1, wings low; the hand trails the arm."""
        fly(clip, t, lean=8, lift=-0.9 * k, neck=(-4 + 3 * k, 0, 0), head=(-6 - 3 * k, 0, 0), up=(4 + 30 * k, -2 + 10 * k, -4 + 4 * k))
    flight = out["fly"] = Clip(0.9, loop=True)
    for t, k, trail in ((0, 1, 6), (0.22, 0.1, 22), (0.42, -0.9, 6), (0.66, 0.1, -22), (0.9, 1, 6)):
        fly(flight, t, lean=8, lift=-0.9 * k, neck=(-4 + 3 * k, 0, 0), head=(-6 - 3 * k, 0, 0), up=(4 + 30 * k, -2 + 10 * k, trail))

    flap = out["flap"] = Clip(1.0)
    for t, up, lift in ((0, (6, 4, 8), 0), (0.26, (36, 10, -10), -0.8), (0.48, (-24, -12, 16), 0.9), (0.72, (-6, -4, -10), 0.3), (1.0, (6, 4, 8), 0)):
        wings(flap, t, 0.0, up)
        flap.pos("Torso", (t, 0, lift, 0))
    flap.event(0.48, "beat", hard=False)

    # The dive: arms swept back into a dart, the bill straight down the line
    dive = out["dive"] = Clip(0.7, loop=True)
    for t, shake in ((0, 0), (0.35, 2), (0.7, 0)):
        fly(dive, t, lean=-20, roll=shake, neck=(6, 0, 0), head=(12, 0, 0), jaw=-8 - shake, sweep=1.0, up=(12 + shake, 3, 0), legs=(-84, -4, -40))

    strike = out["strike"] = Clip(0.6)
    fly(strike, 0, lean=-20, neck=(6, 0, 0), head=(12, 0, 0), jaw=-10, sweep=1.0, up=(12, 3, 0), legs=(-84, -4, -40))
    fly(strike, 0.1, lean=4, neck=(26, 0, 0), head=(-12, 0, 0), jaw=-34, sweep=0.3, up=(34, 8, -8))
    fly(strike, 0.2, lean=14, neck=(-34, 0, 0), head=(4, 0, 0), jaw=0, up=(16, -4, 14), tail=14)
    fly(strike, 0.34, lean=22, neck=(-14, 0, 0), head=(-8, 0, 0), up=(-20, -12, 10), tail=20)
    fly(strike, 0.6, lean=8, neck=(-1, 0, 0), head=(-9, 0, 0), up=(34, 8, 6))
    strike.event(0.2, "impact")

    takeoff = out["takeoff"] = Clip(0.8)
    stand(takeoff, 0)
    stand(takeoff, 0.2, lean=34, lift=-2.6, neck=(-26, 0, 0), fold=0.5, up=(32, 6, 0))
    fly(takeoff, 0.46, lean=20, lift=0.8, neck=(-14, 0, 0), up=(-26, -12, 14), legs=(-34, -10, -30))
    fly(takeoff, 0.8, lean=8, lift=-0.9, neck=(-1, 0, 0), head=(-9, 0, 0), up=(34, 8, 6))

    land = out["land"] = Clip(1.0)
    fly(land, 0)
    fly(land, 0.3, lean=48, neck=(-36, 0, 0), head=(-10, 0, 0), up=(34, 10, 6), legs=(-20, 6, 10), tail=20)
    stand(land, 0.6, lean=38, lift=-1.8, neck=(-30, 0, 0), fold=0.35, up=(14, 4, 0))
    stand(land, 1.0)

    hurt = out["hurt"] = Clip(0.36)
    hurt.rot("Head", (0, 0, 0, 0), (0.09, 20, 12, 0), (0.36, 0, 0, 0)).rot("Neck", (0, 0, 0, 0), (0.09, 14, 0, 0), (0.36, 0, 0, 0))
    hurt.rot("Jaw", (0, 0, 0, 0), (0.09, -30, 0, 0), (0.36, 0, 0, 0)).rot("Tail", (0, 0, 0, 0), (0.12, 24, 0, 0), (0.36, 0, 0, 0))

    # It crumples: one wing over it, the other thrown out flat
    death = out["death"] = Clip(1.2)
    fly(death, 0, lift=0)
    fly(death, 0.3, lean=20, roll=24, neck=(24, 20, 0), head=(14, 0, 0), jaw=-34, up=(40, 16, 20), left=(20, 0, -20), legs=(-30, -20, -20))
    for t, sink in ((0.7, -6.6), (0.8, -6.0), (0.9, -6.6), (1.2, -6.6)):
        fly(death, t, lean=-3, roll=8, lift=sink, neck=(3, 40, 0), head=(4, 30, 12), jaw=-5, up=(-10, -4, 4), left=(6, -6, -4), legs=(-80, -12, -20))
    lids(death, (0, 0), (0.8, 0), (1.0, 1), (1.2, 1))

    spawn = out["spawn"] = Clip(0.6)
    fly(spawn, 0, fold=0.4, up=(30, 8, 0))
    fly(spawn, 0.35, up=(-16, -8, 10))
    fly(spawn, 0.6)
    return out


# ==== the triceratops ================================================================================

def triceratops(fore, hind):
    out = {}
    pivot, legs = hind.hip, (("Arm", fore), ("Leg", hind))

    def carried(leg, lean, lift, shift):
        """How far a leg's hip went with a torso that leans about the hind hips."""
        a, y, z = math.radians(lean), leg.hip[0] - pivot[0], leg.hip[1] - pivot[1]
        return lift + y * math.cos(a) - z * math.sin(a) - y, shift + y * math.sin(a) + z * math.cos(a) - z

    def body(clip, t, lean=0, roll=0, lift=0, shift=0, head=(0, 0, 0), jaw=0, tail=(0, 0, 0)):
        clip.rot("Torso", (t, lean, 0, roll)).pos("Torso", (t, 0, lift, shift)).rot("Head", (t, *head)).rot("Jaw", (t, jaw, 0, 0))
        clip.rot("Tail", (t, *tail)).rot("TailTip", (t, tail[0] * 0.5, tail[1] * 1.3, 0))

    def stand(clip, t, feet=None, **how):
        """The whole body in one key; feet: {"ArmR": (step, raised, pitch)} for those off their place."""
        body(clip, t, **how)
        lean = how.get("lean", 0)
        for name, leg in legs:
            lift, shift = carried(leg, lean, how.get("lift", 0), how.get("shift", 0))
            for side in "RL":
                step, raised, pitch = (feet or {}).get(name + side, FLAT)
                leg.key(clip, side, t, lift=lift, shift=shift, step=step, raised=raised, pitch=pitch, lean=lean)

    idle = out["idle"] = Clip(5.6, loop=True)
    for t, yaw, nod, jaw, tail, breath in ((0, 0, 0, 0, 0, 0), (0.7, 0, 0, -9, 4, .2), (1.2, 4, 0, 0, 10, .3), (1.7, 8, 0, -9, 4, .2), (2.2, 10, 2, 0, -8, 0), (2.8, 8, 2, 0, -12, .2),
                                           (3.6, -10, -3, 0, -4, .3), (4.4, -10, -3, 0, 8, .1), (5.0, -3, 0, 0, 6, 0), (5.6, 0, 0, 0, 0, 0)):
        stand(idle, t, lift=breath - 0.3, head=(nod, yaw, 0), jaw=jaw, tail=(0, tail, 0))
    blink(idle, 0.9, 2.5, 4.6)
    look(idle, (0, 0), (1.4, -1), (2.6, 0), (3.4, 1), (4.6, 0), (5.6, 0))

    def step(name, length, stride, height, stance, shifts, bob, lean, head, sway, roll, jaw=0):
        clip = out[name] = Clip(length, loop=True)
        rise = lambda u: bob[0] + bob[1] * math.cos(4 * math.pi * u)
        pitch = lambda u: lean[0] + lean[1] * math.sin(2 * math.pi * u)
        for (limb, leg), pair in zip(legs, shifts):
            lift = lambda u, leg=leg: carried(leg, pitch(u), rise(u), 0)[0]
            for side, shift in zip("RL", pair):
                speed = gait(clip, leg, side, shift, stride, height, stance, bob=lift, lean=pitch, flick=-22)
        for i in range(13):
            u = i / 12
            beat = math.sin(2 * math.pi * u)
            body(clip, u * length, lean=pitch(u), roll=beat * roll, lift=rise(u), head=(head[0] + head[1] * math.cos(4 * math.pi * u), beat * 2, -beat * roll), jaw=jaw,
                 tail=(-lean[0], beat * sway, 0))
        print("  triceratops %s: %.2f blocks a second" % (name, speed))
    step("walk", 1.5, 17.0, 3.0, 0.66, ((0.0, 0.5), (0.75, 0.25)), (-0.7, 0.35), (0, 0), (0, 2), 7, 1.8)
    # The charge: horns level, the whole weight pitching from the hind legs to the fore
    step("run", 0.62, 30.0, 5.0, 0.42, ((0.0, 0.14), (0.5, 0.64)), (-1.6, 0.9), (-3, 2.5), (-17, 3), 4, 1.6, jaw=-6)

    # A mouthful torn off at the ground, chewed with the head low
    graze = out["graze"] = Clip(4.6)
    stand(graze, 0)
    low = dict(lean=-6, lift=-1.0)
    for t, nod, yaw, jaw in ((0.8, -30, 0, -4), (1.05, -34, 0, -16), (1.25, -32, 0, 0), (1.45, -24, 6, 0), (1.8, -26, 8, -10), (2.1, -26, 8, 0), (2.5, -33, -8, -16),
                             (2.7, -32, -8, 0), (2.9, -24, -10, 0), (3.2, -26, -8, -10), (3.5, -26, -4, 0), (3.8, -24, 0, -8)):
        stand(graze, t, head=(nod, yaw, 0), jaw=jaw, tail=(4, 8 * math.sin(t * 2.4), 0), **low)
    stand(graze, 4.6)
    blink(graze, 1.3, 2.75)

    # The warning: the frill comes up at whoever is too near, the forefoot rakes the ground twice, and it goes
    windup = out["windup"] = Clip(1.7)
    stand(windup, 0)
    stand(windup, 0.28, lean=3, head=(16, 0, 0), jaw=-20, tail=(-12, 0, 0))
    for t, foot, nod in ((0.5, (-6, 5.0, 10), -14), (0.7, (7, 0.4, -20), -20), (0.86, (-6, 5.0, 10), -18), (1.06, (7, 0.4, -20), -22), (1.2, (-4, 4.0, 6), -20)):
        stand(windup, t, feet={"ArmR": foot}, lean=-3, lift=-1.4, shift=1.5, head=(nod, 0, 4 if foot[0] > 0 else -4), jaw=-4, tail=(-14, 6 if foot[0] > 0 else -6, 0))
    stand(windup, 1.45, lean=-3, lift=-3.0, shift=4.0, head=(-20, 0, 0), jaw=-6, tail=(-16, 0, 0))
    stand(windup, 1.7, lean=-2, lift=-1.4, shift=-2.0, head=(-17, 0, 0), jaw=-6, tail=(-8, 0, 0))
    windup.event(1.6, "release", hard=False)

    def toss(name, length, hit):
        """The horns go under and come up with the neck behind them."""
        clip = out[name] = Clip(length)
        stand(clip, 0)
        stand(clip, hit * 0.6, lean=-4, lift=-1.6, shift=2.4, head=(-30, 0, 0), jaw=-6, tail=(-8, 0, 0))
        stand(clip, hit, lean=2, lift=-0.4, shift=-3.0, head=(20, 0, 8), jaw=-18, tail=(8, 0, 0))
        stand(clip, hit + 0.14, lean=3, shift=-2.4, head=(26, 0, 10), jaw=-14, tail=(8, 0, 0))
        stand(clip, length)
        clip.event(hit, "impact")
    toss("gore", 0.85, 0.32)
    toss("ram", 0.7, 0.24)

    # It ran its skull into something harder: down on its knees, the head swinging, the eyes swimming
    daze = out["daze"] = Clip(5.0)
    stand(daze, 0, lean=-3, head=(-17, 0, 0))
    stand(daze, 0.12, lean=5, shift=4.0, head=(24, 0, 0), jaw=-26, tail=(-14, 0, 0))
    stand(daze, 0.5, lean=-13, lift=-3.0, shift=2.0, head=(-8, 0, 0), jaw=-10)
    for n in range(6):
        t, s = 0.9 + n * 0.6, 1 if n % 2 else -1
        fade = 1 - n * 0.09
        stand(daze, t, lean=-14, lift=-3.4 - (n % 2) * 0.4, shift=1.5, roll=3 * s * fade, head=(-6, 16 * s * fade, 12 * s * fade), jaw=-12, tail=(6, -12 * s * fade, 0))
    stand(daze, 4.4, lean=-6, lift=-1.6, head=(-10, 0, 0), jaw=0)
    stand(daze, 4.6, lean=-2, head=(4, 14, 8))
    stand(daze, 4.75, head=(4, -12, -8))
    stand(daze, 5.0)
    for side, s in (("R", 1), ("L", -1)):
        daze.pos("Pupil" + side, *[(0.3 * n, 0, 0, 0.5 * s * (1 if n % 2 else -1) if 0 < n < 15 else 0) for n in range(16)], (5.0, 0, 0, 0))

    blink(daze, 0.05, 1.0, 1.6, 2.4, 3.0, 3.9, 4.5)

    hurt = out["hurt"] = Clip(0.4)
    hurt.rot("Head", (0, 0, 0, 0), (0.09, 9, 0, 8), (0.4, 0, 0, 0)).rot("Jaw", (0, 0, 0, 0), (0.09, -22, 0, 0), (0.4, 0, 0, 0))
    hurt.rot("Tail", (0, 0, 0, 0), (0.12, -8, 20, 0), (0.4, 0, 0, 0))

    # Down on its belly, the forelegs ahead, the beak on the ground
    sleep = out["sleep"] = Clip(5.0, loop=True)
    down = {"ArmR": (-9, 0, 0), "ArmL": (-9, 0, 0), "LegR": (-9, 0, 0), "LegL": (-9, 0, 0)}
    for t, breath in ((0, 0), (2.5, 0.35), (5.0, 0)):
        stand(sleep, t, feet=down, lift=-13.4 + breath, head=(-8 + breath * 2, 8, 0), tail=(-7, 14, 0))
    blink(sleep, held=True)

    death = out["death"] = Clip(1.7)
    stand(death, 0)
    stand(death, 0.3, lean=6, head=(20, 0, 0), jaw=-30, tail=(-10, 0, 0))
    stand(death, 0.7, lean=-16, lift=-4.0, roll=8, head=(-4, 0, 10), jaw=-18)
    for t, lift, flop in ((1.15, -11.2, 0), (1.25, -10.4, 4), (1.35, -11.2, 0), (1.7, -11.2, 0)):
        body(death, t, roll=84, lift=lift, head=(-4 + flop, 0, -16), jaw=-14, tail=(2, -2, 0))
        for name, angle in (("ArmR", 16), ("ArmL", 4), ("LegR", -12), ("LegL", 6)):
            death.rot(name, (t, angle + flop, 0, 0)).rot(name[:3] + "Lower" + name[3], (t, -16, 0, 0))
    lids(death, (0, 0), (1.3, 0), (1.55, 1), (1.7, 1))

    spawn = out["spawn"] = Clip(0.6)
    stand(spawn, 0, lift=-3, head=(-12, 0, 0))
    stand(spawn, 0.35, lift=0, head=(6, 0, 0))
    stand(spawn, 0.6)
    return out
