using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	[Serializable]
	public class DailyChallengeData : ScriptableObject
	{
		public int Count
		{
			get
			{
				return m_dailyLevels.Count;
			}
		}

		private void OnEnable()
		{
			if (m_dailyLevels == null)
			{
				m_dailyLevels = new List<DailyLevel>();
			}
		}

		public void AddDaily(DailyLevel daily)
		{
			if (GetDaily(daily.GetKey()) == null)
			{
				m_dailyLevels.Add(daily);
			}
		}

		public DailyLevel GetDaily(string key)
		{
			for (int i = 0; i < m_dailyLevels.Count; i++)
			{
				if (m_dailyLevels[i].GetKey().Equals(key))
				{
					return m_dailyLevels[i];
				}
			}
			return null;
		}

		[FormerlySerializedAs("dailyLevels")]
		[SerializeField]
		private List<DailyLevel> m_dailyLevels;
	}
}
