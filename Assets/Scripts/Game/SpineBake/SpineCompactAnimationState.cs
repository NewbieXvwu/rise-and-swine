using System;
using System.Collections.Generic;
using System.Text;

namespace RiseAndSwine.SpineBake
{
	/// <summary>Plays baked Spine clips on tracks, with the Spine runtime's timing and callbacks.</summary>
	// A line-by-line port of Spine 3.4's AnimationState
	// (Assets/Scripts/Assembly-CSharp/Spine/AnimationState.cs) for baked clips.
	// Keep it that way: the order of time updates, callbacks and track changes
	// below is the original game's behaviour, including the quirks:
	// - Update fires Complete before it promotes a queued entry or clears an
	//   ended one, and it keeps using the entry it started with even if a
	//   callback replaced the track.
	// - A looping entry completes when lastTime % endTime > time % endTime, once
	//   per Update however many loops the step covers.
	// - A non-looping entry with nothing queued is cleared (End) by the Update
	//   after the one in which its last applied time reached endTime.
	// - Apply collects the events of one track into a list and dispatches them
	//   afterwards to the entry it applied, so a callback that changes the track
	//   does not redirect them.
	// Only Animation.Apply/Mix is replaced, by SpineCompactSkeleton.Apply.
	public sealed class SpineCompactAnimationState
	{
		/// <summary>Called when an animation starts or ends on a track.</summary>
		public delegate void StartEndDelegate(SpineCompactAnimationState state, int trackIndex);

		/// <summary>Called for each event key an animation passes.</summary>
		public delegate void EventDelegate(SpineCompactAnimationState state, int trackIndex, SpineCompactEvent e);

		/// <summary>Called when an animation completes a loop, with how many loops it has completed.</summary>
		public delegate void CompleteDelegate(SpineCompactAnimationState state, int trackIndex, int loopCount);

		private readonly SpineCompactAnimationStateData data;

		private readonly SpineCompactExposedList<SpineCompactTrackEntry> tracks = new SpineCompactExposedList<SpineCompactTrackEntry>();

		private readonly SpineCompactExposedList<SpineCompactEvent> events = new SpineCompactExposedList<SpineCompactEvent>();

		private float timeScale = 1f;

		public SpineCompactAnimationState(SpineCompactAnimationStateData data)
		{
			this.data = data ?? throw new ArgumentNullException(nameof(data), "data cannot be null.");
		}

		public event StartEndDelegate Start;

		public event StartEndDelegate End;

		public event EventDelegate Event;

		public event CompleteDelegate Complete;

		public SpineCompactAnimationStateData Data => data;

		/// <summary>The current entry of each track; null for an empty track.</summary>
		public IReadOnlyList<SpineCompactTrackEntry> Tracks => new ArraySegment<SpineCompactTrackEntry>(tracks.Items, 0, tracks.Count);

		public float TimeScale
		{
			get => timeScale;
			set => timeScale = value;
		}

		public void Update(float delta)
		{
			delta *= timeScale;
			for (int i = 0; i < tracks.Count; i++)
			{
				SpineCompactTrackEntry entry = tracks.Items[i];
				if (entry == null)
				{
					continue;
				}
				float entryDelta = delta * entry.timeScale;
				float time = entry.time + entryDelta;
				float endTime = entry.endTime;
				entry.time = time;
				if (entry.previous != null)
				{
					entry.previous.time += entryDelta;
					entry.mixTime += entryDelta;
				}
				if (entry.loop ? entry.lastTime % endTime > time % endTime : entry.lastTime < endTime && time >= endTime)
				{
					int loopCount;
					float loopCountF = time / endTime;
#if !UNITY_WEBGL
					loopCount = (int)loopCountF;
#else
					try
					{
						loopCount = Convert.ToInt32(loopCountF);
					}
					catch (OverflowException)
					{
						loopCount = int.MinValue;
					}
#endif
					entry.OnComplete(this, i, loopCount);
					Complete?.Invoke(this, i, loopCount);
				}
				SpineCompactTrackEntry next = entry.next;
				if (next != null)
				{
					next.time = entry.lastTime - next.delay;
					if (next.time >= 0f)
					{
						SetCurrent(i, next);
					}
				}
				else if (!entry.loop && entry.lastTime >= entry.endTime)
				{
					ClearTrack(i);
				}
			}
		}

		public void Apply(SpineCompactSkeleton skeleton)
		{
			SpineCompactExposedList<SpineCompactEvent> fired = events;
			for (int i = 0; i < tracks.Count; i++)
			{
				SpineCompactTrackEntry entry = tracks.Items[i];
				if (entry == null)
				{
					continue;
				}
				fired.Clear(true);
				float time = entry.time;
				bool loop = entry.loop;
				if (!loop && time > entry.endTime)
				{
					time = entry.endTime;
				}
				SpineCompactTrackEntry previous = entry.previous;
				if (previous == null)
				{
					skeleton.Apply(entry.animation, entry.lastTime, time, loop, fired, entry.mix);
				}
				else
				{
					float previousTime = previous.time;
					if (!previous.loop && previousTime > previous.endTime)
					{
						previousTime = previous.endTime;
					}
					skeleton.Apply(previous.animation, previous.lastTime, previousTime, previous.loop, null, 1f);
					previous.lastTime = previousTime;
					float alpha = entry.mixTime / entry.mixDuration * entry.mix;
					if (alpha >= 1f)
					{
						alpha = 1f;
						entry.previous = null;
					}
					skeleton.Apply(entry.animation, entry.lastTime, time, loop, fired, alpha);
				}
				int count = fired.Count;
				for (int j = 0; j < count; j++)
				{
					SpineCompactEvent e = fired.Items[j];
					entry.OnEvent(this, i, e);
					Event?.Invoke(this, i, e);
				}
				entry.lastTime = entry.time;
			}
		}

		public void ClearTracks()
		{
			int count = tracks.Count;
			for (int i = 0; i < count; i++)
			{
				ClearTrack(i);
			}
			tracks.Clear(true);
		}

		public void ClearTrack(int trackIndex)
		{
			if (trackIndex >= tracks.Count)
			{
				return;
			}
			SpineCompactTrackEntry entry = tracks.Items[trackIndex];
			if (entry == null)
			{
				return;
			}
			entry.OnEnd(this, trackIndex);
			End?.Invoke(this, trackIndex);
			tracks.Items[trackIndex] = null;
		}

		private SpineCompactTrackEntry ExpandToIndex(int index)
		{
			if (index < tracks.Count)
			{
				return tracks.Items[index];
			}
			while (index >= tracks.Count)
			{
				tracks.Add(null);
			}
			return null;
		}

		private void SetCurrent(int index, SpineCompactTrackEntry entry)
		{
			SpineCompactTrackEntry current = ExpandToIndex(index);
			if (current != null)
			{
				SpineCompactTrackEntry previous = current.previous;
				current.previous = null;
				current.OnEnd(this, index);
				End?.Invoke(this, index);
				entry.mixDuration = data.GetMix(current.animation, entry.animation);
				if (entry.mixDuration > 0f)
				{
					entry.mixTime = 0f;
					if (previous != null && current.mixTime / current.mixDuration < 0.5f)
					{
						entry.previous = previous;
					}
					else
					{
						entry.previous = current;
					}
				}
			}
			tracks.Items[index] = entry;
			entry.OnStart(this, index);
			Start?.Invoke(this, index);
		}

		public SpineCompactTrackEntry SetAnimation(int trackIndex, string animationName, bool loop)
		{
			SpineCompactClipData animation = data.FindAnimation(animationName);
			if (animation == null)
			{
				throw new ArgumentException("Animation not found: " + animationName, nameof(animationName));
			}
			return SetAnimation(trackIndex, animation, loop);
		}

		public SpineCompactTrackEntry SetAnimation(int trackIndex, SpineCompactClipData animation, bool loop)
		{
			if (animation == null)
			{
				throw new ArgumentNullException(nameof(animation), "animation cannot be null.");
			}
			var entry = new SpineCompactTrackEntry
			{
				animation = animation,
				loop = loop,
				time = 0f,
				endTime = animation.Duration,
			};
			SetCurrent(trackIndex, entry);
			return entry;
		}

		public SpineCompactTrackEntry AddAnimation(int trackIndex, string animationName, bool loop, float delay)
		{
			SpineCompactClipData animation = data.FindAnimation(animationName);
			if (animation == null)
			{
				throw new ArgumentException("Animation not found: " + animationName, nameof(animationName));
			}
			return AddAnimation(trackIndex, animation, loop, delay);
		}

		public SpineCompactTrackEntry AddAnimation(int trackIndex, SpineCompactClipData animation, bool loop, float delay)
		{
			if (animation == null)
			{
				throw new ArgumentNullException(nameof(animation), "animation cannot be null.");
			}
			var entry = new SpineCompactTrackEntry
			{
				animation = animation,
				loop = loop,
				time = 0f,
				endTime = animation.Duration,
			};
			SpineCompactTrackEntry last = ExpandToIndex(trackIndex);
			if (last != null)
			{
				while (last.next != null)
				{
					last = last.next;
				}
				last.next = entry;
			}
			else
			{
				// An empty track takes the entry at once, without SetCurrent: no
				// Start callback, and it is first applied by the next Apply.
				tracks.Items[trackIndex] = entry;
			}
			if (delay <= 0f)
			{
				if (last != null)
				{
					delay += last.endTime - data.GetMix(last.animation, animation);
				}
				else
				{
					delay = 0f;
				}
			}
			entry.delay = delay;
			return entry;
		}

		public SpineCompactTrackEntry GetCurrent(int trackIndex)
		{
			if (trackIndex >= tracks.Count)
			{
				return null;
			}
			return tracks.Items[trackIndex];
		}

		public override string ToString()
		{
			var builder = new StringBuilder();
			for (int i = 0; i < tracks.Count; i++)
			{
				SpineCompactTrackEntry entry = tracks.Items[i];
				if (entry == null)
				{
					continue;
				}
				if (builder.Length > 0)
				{
					builder.Append(", ");
				}
				builder.Append(entry.ToString());
			}
			return builder.Length == 0 ? "<none>" : builder.ToString();
		}
	}
}
