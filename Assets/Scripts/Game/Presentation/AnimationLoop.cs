using RiseAndSwine.SpineBake;
using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class AnimationLoop : MonoBehaviour
	{
		private void Start()
		{
			Play();
		}

		private void Update()
		{
			if (animationPlaying)
			{
				return;
			}
			counter -= Time.deltaTime;
			if (counter <= 0f)
			{
				Play();
			}
		}

		private void Play()
		{
			if (compactAnimation != null && compactAnimation.State != null)
			{
				compactAnimation.State.SetAnimation(0, animationName, false);
				compactAnimation.State.End -= OnCompactAnimationEnd;
				compactAnimation.State.End += OnCompactAnimationEnd;
				animationPlaying = true;
				return;
			}
			if (!reportedMissingPlayer)
			{
				reportedMissingPlayer = true;
				Debug.LogError("AnimationLoop on " + name + " has no animation player.", this);
			}
		}

		private void OnDestroy()
		{
			if (compactAnimation != null && compactAnimation.State != null)
			{
				compactAnimation.State.End -= OnCompactAnimationEnd;
			}
		}

		private void OnCompactAnimationEnd(SpineCompactAnimationState state, int trackIndex)
		{
			counter = interval;
			animationPlaying = false;
		}

		[SerializeField]
		private SpineCompactPlayback compactAnimation;

		[SerializeField]
		private float interval;

		[SerializeField]
		private string animationName;

		private bool animationPlaying;

		private bool reportedMissingPlayer;

		private float counter;
	}
}
