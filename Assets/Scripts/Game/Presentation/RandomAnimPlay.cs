using System.Collections;
using RiseAndSwine.Modding;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class RandomAnimPlay : MonoBehaviour
	{
		// Serialized default upper bound for the random wait.
		private const float DefaultMaxTimeout = 5f;

		private void Start()
		{
			StartCoroutine(PlayAnimation());
		}

		private IEnumerator PlayAnimation()
		{
			for (; ; )
			{
				yield return new WaitForSeconds(m_minTimeout + UnityEngine.Random.value * (m_maxTimeout - m_minTimeout));
				if (m_animationName != null && !GetComponent<AnimationPlayback>().IsPlayingClip(m_animationName))
				{
					GetComponent<AnimationPlayback>().Play(m_animationName);
				}
			}
			yield break;
		}

		[FormerlySerializedAs("animationName")]
		[SerializeField]
		private string m_animationName;

		[FormerlySerializedAs("minTimeout")]
		[SerializeField]
		private float m_minTimeout = 2f;

		[FormerlySerializedAs("maxTimeout")]
		[SerializeField]
		private float m_maxTimeout = DefaultMaxTimeout;
	}
}
