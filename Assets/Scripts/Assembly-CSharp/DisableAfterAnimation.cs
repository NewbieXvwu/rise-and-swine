using UnityEngine;

public class DisableAfterAnimation : MonoBehaviour
{
	private void OnEnable()
	{
		AnimationClip animationClip = (!base.GetComponent<Animation>() || string.IsNullOrEmpty(animName)) ? ((!base.GetComponent<Animation>()) ? null : base.GetComponent<Animation>().clip) : base.GetComponent<Animation>()[animName].clip;
		if (target && animationClip)
		{
			animationClip.AddEvent(new AnimationEvent
			{
				time = animationClip.length,
				functionName = "OnAnimFinished"
			});
		}
	}

	private void OnAnimFinished()
	{
		if (target)
		{
			target.SetActive(false);
		}
	}

	public GameObject target;

	public string animName;
}
