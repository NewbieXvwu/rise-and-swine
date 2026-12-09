using System;
using System.Collections;
using RiseAndSwine.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class DoubleRewardIcon : MonoBehaviour
	{
		public static DoubleRewardIcon Instance
		{
			get
			{
				return DoubleRewardIcon.instance;
			}
		}

		private void Awake()
		{
			if (DoubleRewardIcon.instance == null || DoubleRewardIcon.instance == this)
			{
				renderers = GetComponentsInChildren<MeshRenderer>();
				DoubleRewardIcon.instance = this;
			}
			else
			{
				Destroy(gameObject);
			}
		}

		private void OnEnable()
		{
			StartCoroutine(UpdateTimeField());
		}

		private void OnDisable()
		{
			StopAllCoroutines();
		}

		private IEnumerator UpdateTimeField()
		{
			while (enabled)
			{
				float remaining = Singleton<DoubleRewardManager>.Instance.DoubleRewardTimeRemaining;
				if (remaining <= 0f)
				{
					gameObject.SetActive(false);
					yield break;
				}
				TimeSpan time = TimeSpan.FromSeconds((double)remaining);
				if (NeedsUpdate(time))
				{
					string text;
					if (time.Hours > 0)
					{
						text = string.Format("{0}h {1}m {2}s", time.Hours, time.Minutes, time.Seconds);
					}
					else if (time.Minutes > 0)
					{
						text = string.Format("{0}m {1}s", time.Minutes, time.Seconds);
					}
					else
					{
						text = string.Format("{0}s", time.Seconds);
					}
					for (int i = 0; i < m_timeFields.Length; i++)
					{
						m_timeFields[i].text = text;
					}
				}
				yield return null;
			}
			yield break;
		}

		private bool NeedsUpdate(TimeSpan time)
		{
			bool result = time.Hours != m_previousHours || time.Minutes != m_previousMinutes || time.Seconds != m_previousSeconds;
			m_previousHours = time.Hours;
			m_previousMinutes = time.Minutes;
			m_previousSeconds = time.Seconds;
			return result;
		}

		public void SetSortingLayer(string layer)
		{
			for (int i = 0; i < renderers.Length; i++)
			{
				renderers[i].sortingLayerName = layer;
			}
		}

		[FormerlySerializedAs("timeFields")]
		[SerializeField]
		private TextMeshPro[] m_timeFields;

		[SerializeField]
		private MeshRenderer[] renderers;

		private int m_previousHours;

		private int m_previousMinutes;

		private int m_previousSeconds;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			DoubleRewardIcon.instance = null;
		}

		private static DoubleRewardIcon instance;
	}
}
