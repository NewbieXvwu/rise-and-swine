using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	public class PositionAnimator : MonoBehaviour
	{
		private void Start()
		{
			StartAnimation();
		}

		private void OnEnable()
		{
			StartAnimation();
		}

		private void OnDisable()
		{
			StopAnimation();
		}

		private void StartAnimation()
		{
			if (!m_animating)
			{
				StartCoroutine(Animate());
			}
		}

		private void StopAnimation()
		{
			m_animating = false;
		}

		private IEnumerator Animate()
		{
			m_animating = true;
			while (m_animating)
			{
				for (int i = 0; i < m_animStates.Count; i++)
				{
					for (int j = 0; j < m_animStates[i].ObjectStates.Count; j++)
					{
						Transform obj = m_animStates[i].ObjectStates[j].TargetTransform;
						if (!(obj == null))
						{
							if (m_animStates[i].ObjectStates[j].Enabled)
							{
								obj.gameObject.SetActive(true);
								obj.localPosition = new Vector3(m_animStates[i].ObjectStates[j].TargetPosition.x, m_animStates[i].ObjectStates[j].TargetPosition.y, obj.localPosition.z);
							}
							else
							{
								obj.gameObject.SetActive(false);
							}
						}
					}
					yield return new WaitForSeconds(m_animStates[i].AnimationLength);
				}
			}
			yield break;
		}

		[FormerlySerializedAs("animStates")]
		[SerializeField]
		private List<AnimState> m_animStates;

		private bool m_animating;

		[Serializable]
		public class ObjectState
		{
			[FormerlySerializedAs("obj")]
			[SerializeField]
			public Transform TargetTransform;

			[FormerlySerializedAs("pos")]
			[SerializeField]
			public Vector2 TargetPosition;

			[FormerlySerializedAs("enabled")]
			[SerializeField]
			public bool Enabled;
		}

		[Serializable]
		public class AnimState
		{
			[FormerlySerializedAs("objectStates")]
			[SerializeField]
			public List<ObjectState> ObjectStates;

			[FormerlySerializedAs("length")]
			[SerializeField]
			public float AnimationLength;
		}
	}
}
