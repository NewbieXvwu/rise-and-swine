using System;

namespace RiseAndSwine.Modding
{
	/// <summary>Which layers a play or stop request affects.</summary>
	public enum PlaybackStopMode
	{
		SameLayer = 0,
		All = 4,
	}

	/// <summary>When a queued clip starts.</summary>
	public enum PlaybackQueueMode
	{
		CompleteOthers = 0,
		PlayNow = 2,
	}

	/// <summary>
	/// How a state treats time outside the clip. The values match
	/// <see cref="UnityEngine.WrapMode" /> so conversion is a cast; Default
	/// falls back to the component, then to the clip's recorded legacy value,
	/// then to Once.
	/// </summary>
	public enum PlaybackWrapMode
	{
		Default = 0,
		Once = 1,
		Loop = 2,
		PingPong = 4,
		ClampForever = 8,
	}

	/// <summary>Which player-loop phase advances automatically playing states.</summary>
	public enum PlaybackClock
	{
		Normal = 0,
		Fixed = 1,
	}

	/// <summary>Whether states always animate or are culled with their renderers.</summary>
	public enum PlaybackCulling
	{
		AlwaysAnimate = 0,
		BasedOnRenderers = 1,
	}
}
