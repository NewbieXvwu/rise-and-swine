# Spine bake batch 8: workshop IK and weighted curtain

The first batch 8 PR cuts over the two rigs in the workshop scene:
`Craft_Machine` and `Crafting_Curtain`.

## IK

`Craft_Machine` has two one-bone IK constraints, `Screen_IK` and `Tube_IK`,
both targeting `Screen_IK`. The compact skeleton now carries IK constraints
and `IkConstraintTimeline` keys, and applies the one-bone `IkConstraint.Apply`
operation after the bone pass:

- the target world position is transformed into the parent's local space;
- `MathUtils.Atan2` gives the angle, with the shear and negative-scale handling;
- the parent is rebuilt with the mixed rotation, then its children are rebuilt.

The two constraints apply in data order, then the transform/path constraints.
`Craft_Machine` uses the `Normal` skin, so the cutover `Rig` now carries a
`SkinName` instead of always baking `default`.

## Weighted curtain

`Crafting_Curtain` has six weighted mesh strips. They are six different
attachments that all have the same attachment name and UVs but different
vertices. The mesh key is now per attachment, not per name, or five strips
would reuse the first strip's geometry. Their per-vertex bone paths are written
once per clip as a shared string table, which brings the payload from 3.38× to
**1.49×**.

## Payload

| Rig | Source JSON | Compact payload | Ratio |
|---|---:|---:|---:|
| `Craft_Machine` | 215,804 | 358,245 | 1.66× |
| `Crafting_Curtain` | 53,728 | 79,993 | 1.49× |

## Parity

`SpineBakeParity.RunBatch8Ik` samples every clip at 201 times, compares the
IK-constrained bones and then the mesh vertices:

- `Craft_Machine`: IK bones and mesh vertices pass at every sample; the
  reference uses the baked `Normal` skin.
- `Crafting_Curtain`: all six weighted strips pass.

The batched workshop scene is checked through its real `Machine/Root` and
`Machine/Curtains` players. `Craft_Machine` has an Override-only
`TankFill_Bottom` follower; the cutover now includes that bone from the donor
instead of failing because it had no Follow follower.

## Natural E6

The real `WorkshopMachine` capture, three fresh Editor processes per side at
2560×1600 with `-rs-capture-offline`. The target loads the workshop, dismisses
only the introductory dialog, and lets the machine's own intro run; it never
calls `Play()`.

Noise floors are 0.000/0.000 for both sides. Candidate vs main over three runs:
**0.002 mean / 9 max pixels**, all below the acceptance limit.


## Scale interpolation last bit

The RoadHogs one-ULP difference was a real port difference. Spine's
`ScaleTimeline.Apply` evaluates

```csharp
bone.data.scaleX * (previous + (next - previous) * curve)
```

as one expression. The compact port called `Evaluate` first and multiplied
`DataScaleX` afterwards. The compiler can fuse the interpolation into the
multiply in the first form, but not across the call boundary in the second,
which changed the last bit. `EvaluateScaled` now keeps the data-scale multiply
in the same expression. With `CompareBone` switched back to exact equality,
`RunAll` passes for every converted rig.
