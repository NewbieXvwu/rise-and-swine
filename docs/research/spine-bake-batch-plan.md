
## Rules added by batch 1 review

These apply to every later batch and to any cutover helper:

- Never remove a component that a serialized consumer field points at. Change
  the consumer field to the typed replacement (`SpineCompactPlayback` or
  `SpineBakedRenderer`), keep the YAML name where it is renamed, and have the
  cutover assign the field. The compiler must find every use; a null field is a
  batch failure, not a runtime fallback.
- A `RealtimeSkeletonAnimation` source keeps its real-time clock. Carry the
  source kind into a serialized `SpineCompactPlayback.TimeSource` and use the
  same `GameTime.RealTimeDelta` formula and clamp, including while
  `Time.timeScale == 0`.
- Reuse the original bone GameObjects and file IDs when cutting over. Reparent
  them to the baked hierarchy instead of creating a duplicate `root`, so
  existing socket children, reward frames and collider followers stay under
  the animated bone.
- A player owns only its own renderers. Stop every renderer/pose walk at a
  nested `SpineCompactPlayback`; parent resets must not re-enable a stopped
  nested star or its attachments.
- Keep a per-entry loop flag. `PlayClip` and `AddAnimation` must not mutate the
  shared unpacked clip object.
- Keep the source mix data: autoplay the authored start clip and carry the
  skeleton default mix and per-pair mixes. A zero mix must not create a
  `0/0` weight or a retained previous entry.
- Model Spine `Complete` and `End` separately: `Complete` fires at the end
  crossing before the final apply; `End` fires for a replaced/cleared entry
  and on the update after the final pose. Use the event the original consumer
  used.
- Toggle visibility for the whole player without overwriting the sampled
  attachment state, and retain the baker's per-slot relative sorting order.
- Every removed consumer field gets a cutover/EditMode check; every batch reruns
  non-loop endpoint, callback-order, nested-player and `timeScale = 0` tests.
