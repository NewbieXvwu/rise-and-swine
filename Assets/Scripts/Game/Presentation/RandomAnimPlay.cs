using System.Collections;
using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.Presentation
{
	public class RandomAnimPlay : MonoBehaviour
	{
		private void Start()
		{
			StartCoroutine(PlayAnimation());
		}

		private IEnumerator PlayAnimation()
		{
			for (; ; )
			{
				yield return new WaitForSeconds(minTimeout + UnityEngine.Random.value * (maxTimeout - minTimeout));
				if (animationName != null && !GetComponent<AnimationPlayback>().IsPlayingClip(animationName))
				{
					GetComponent<AnimationPlayback>().Play(animationName);
				}
			}
			yield break;
		}

		public string animationName;

		public float minTimeout = 2f;

		public float maxTimeout = 5f;
	}
}
