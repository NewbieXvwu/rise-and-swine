using System.Collections;
using RiseAndSwine.Modding;
using UnityEngine;
using UnityEngine.Serialization;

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
				yield return new WaitForSeconds(m_minTimeout + UnityEngine.Random.value * (m_maxTimeout - m_minTimeout));
				if (animationName != null && !GetComponent<AnimationPlayback>().IsPlayingClip(animationName))
				{
					GetComponent<AnimationPlayback>().Play(animationName);
				}
			}
			yield break;
		}

		public string animationName;

		[FormerlySerializedAs("minTimeout")]
		public float m_minTimeout = 2f;

		[FormerlySerializedAs("maxTimeout")]
		public float m_maxTimeout = 5f;
	}
}
