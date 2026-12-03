using UnityEngine;

namespace RiseAndSwine.Modding
{
	/// <summary>A component whose serialized color is driven by a playback clip.</summary>
	public interface IPlaybackColorTarget
	{
		Color PlaybackColor { get; set; }
	}
}
