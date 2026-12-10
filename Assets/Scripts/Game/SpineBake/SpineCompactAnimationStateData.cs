using System;
using System.Collections.Generic;

namespace RiseAndSwine.SpineBake
{
	// A port of Spine 3.4's AnimationStateData: the baked clips by name, the
	// default mix and per-pair mixes. A pair is looked up by direction (from, to)
	// and falls back to the default only when the pair was never set, so an
	// explicit 0 disables the mix for that pair.
	public sealed class SpineCompactAnimationStateData
	{
		private readonly SpineCompactClipData[] m_Clips;

		private readonly Dictionary<(SpineCompactClipData From, SpineCompactClipData To), float> m_Mixes =
			new Dictionary<(SpineCompactClipData From, SpineCompactClipData To), float>();

		public SpineCompactAnimationStateData(SpineCompactClipData[] clips)
		{
			m_Clips = clips ?? throw new ArgumentNullException(nameof(clips));
		}

		public float DefaultMix { get; set; }

		public IReadOnlyList<SpineCompactClipData> Animations => m_Clips;

		/// <summary>SkeletonData.FindAnimation: the clip with this name, or null.</summary>
		public SpineCompactClipData FindAnimation(string name)
		{
			if (name == null)
			{
				throw new ArgumentNullException(nameof(name));
			}
			for (int i = 0; i < m_Clips.Length; i++)
			{
				if (m_Clips[i].Name == name)
				{
					return m_Clips[i];
				}
			}
			return null;
		}

		public void SetMix(string fromName, string toName, float duration)
		{
			SpineCompactClipData from = FindAnimation(fromName);
			if (from == null)
			{
				throw new ArgumentException("Animation not found: " + fromName);
			}
			SpineCompactClipData to = FindAnimation(toName);
			if (to == null)
			{
				throw new ArgumentException("Animation not found: " + toName);
			}
			SetMix(from, to, duration);
		}

		public void SetMix(SpineCompactClipData from, SpineCompactClipData to, float duration)
		{
			if (from == null)
			{
				throw new ArgumentNullException(nameof(from));
			}
			if (to == null)
			{
				throw new ArgumentNullException(nameof(to));
			}
			m_Mixes[(from, to)] = duration;
		}

		public float GetMix(SpineCompactClipData from, SpineCompactClipData to)
		{
			// No mix set for the pair: the default, as Spine's AnimationStateData.GetMix.
			return m_Mixes.TryGetValue((from, to), out float duration) ? duration : DefaultMix;
		}
	}
}
