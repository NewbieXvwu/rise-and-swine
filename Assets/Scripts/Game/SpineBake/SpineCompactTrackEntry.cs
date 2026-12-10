namespace RiseAndSwine.SpineBake
{
	/// <summary>One animation playing on a track.</summary>
	// A port of Spine 3.4's TrackEntry (Assets/Scripts/Assembly-CSharp/Spine/TrackEntry.cs)
	// for baked clips. The fields, their defaults (lastTime starts at -1, mix and
	// timeScale at 1) and the callback order are the runtime's; only the animation
	// is a SpineCompactClipData instead of a Spine.Animation.
	public sealed class SpineCompactTrackEntry
	{
		internal SpineCompactTrackEntry next;

		internal SpineCompactTrackEntry previous;

		internal SpineCompactClipData animation;

		internal bool loop;

		internal float delay;

		internal float time;

		internal float lastTime = -1f;

		internal float endTime;

		internal float timeScale = 1f;

		internal float mixTime;

		internal float mixDuration;

		internal float mix = 1f;

		public event SpineCompactAnimationState.StartEndDelegate Start;

		public event SpineCompactAnimationState.StartEndDelegate End;

		public event SpineCompactAnimationState.EventDelegate Event;

		public event SpineCompactAnimationState.CompleteDelegate Complete;

		public SpineCompactClipData Animation => animation;

		public float Delay
		{
			get => delay;
			set => delay = value;
		}

		public float Time
		{
			get => time;
			set => time = value;
		}

		public float LastTime
		{
			get => lastTime;
			set => lastTime = value;
		}

		public float EndTime
		{
			get => endTime;
			set => endTime = value;
		}

		public float TimeScale
		{
			get => timeScale;
			set => timeScale = value;
		}

		public float Mix
		{
			get => mix;
			set => mix = value;
		}

		public bool Loop
		{
			get => loop;
			set => loop = value;
		}

		internal void OnStart(SpineCompactAnimationState state, int index)
		{
			Start?.Invoke(state, index);
		}

		internal void OnEnd(SpineCompactAnimationState state, int index)
		{
			End?.Invoke(state, index);
		}

		internal void OnEvent(SpineCompactAnimationState state, int index, SpineCompactEvent e)
		{
			Event?.Invoke(state, index, e);
		}

		internal void OnComplete(SpineCompactAnimationState state, int index, int loopCount)
		{
			Complete?.Invoke(state, index, loopCount);
		}

		public override string ToString()
		{
			return animation != null ? animation.Name : "<none>";
		}
	}
}
