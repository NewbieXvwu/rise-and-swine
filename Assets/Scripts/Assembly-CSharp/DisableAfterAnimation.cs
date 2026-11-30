using UnityEngine;

public class DisableAfterAnimation : MonoBehaviour
{
	private void OnEnable()
	{
		AnimationClip animationClip = (!GetComponent<Animation>() || string.IsNullOrEmpty(animName)) ? ((!GetComponent<Animation>()) ? null : GetComponent<Animation>().clip) : GetComponent<Animation>()[animName].clip;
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
