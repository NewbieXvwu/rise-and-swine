using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class UnscaledAnimation : MonoBehaviour
	{
		private void Start()
		{
			if (!animation)
			{
				Debug.LogError("UnscaledAnimation requires an AnimationPlayback.", this);
			}
		}

		private void Update()
		{
			if (!animation)
			{
				return;
			}
			PlaybackState state = animation.GetState(animation.Clip);
			if (state == null)
			{
				return;
			}
			if (animation.IsPlaying && Time.timeScale != 1f)
			{
				state.Time = (time += Time.unscaledDeltaTime);
				animation.Sample();
			}
			if (state.Time > animation.Clip.length)
			{
				animation.Stop();
				time = 0f;
			}
		}

		[SerializeField]
		private AnimationPlayback animation;

		private bool m_playing;

		private float time;
	}
}
