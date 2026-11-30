using Spine.Unity;
using UnityEngine;

public class AnimationLoop : MonoBehaviour
{
	private void Start()
	{
		skeletonAnimation.state.SetAnimation(0, animationName, false);
		skeletonAnimation.state.End += OnAnimationEnd;
		animationPlaying = true;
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
			skeletonAnimation.state.SetAnimation(0, animationName, false);
		}
	}

	private void OnAnimationEnd(Spine.AnimationState state, int trackIndex)
	{
		counter = interval;
		animationPlaying = false;
	}

	[SerializeField]
	private SkeletonAnimation skeletonAnimation;

	[SerializeField]
	private float interval;

	[SerializeField]
	private string animationName;

	private bool animationPlaying;

	private float counter;
}
