using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	[Serializable]
	public class DailyLevel
	{
		public DailyLevel(int episodeIndex, int levelIndex)
		{
			this.m_episodeIndex = episodeIndex;
			this.m_levelIndex = levelIndex;
		}

		public int Count
		{
			get
			{
				return (m_collectablePositions != null) ? m_collectablePositions.Count : 0;
			}
		}

		public string GetKey()
		{
			return m_episodeIndex.ToString() + "-" + m_levelIndex.ToString();
		}

		public void AddPosition(Vector3 position)
		{
			SetPosition(int.MaxValue, position);
		}

		public void DeletePosition(int index)
		{
			if (index >= 0 && index < m_collectablePositions.Count)
			{
				m_collectablePositions.RemoveAt(index);
			}
		}

		public void SetPosition(int index, Vector3 position)
		{
			if (index < 0)
			{
				return;
			}
			if (m_collectablePositions == null)
			{
				m_collectablePositions = new List<Vector3>();
			}
			if (index < m_collectablePositions.Count)
			{
				m_collectablePositions[index] = position;
			}
			else
			{
				m_collectablePositions.Add(position);
			}
		}

		public bool GetPosition(int index, out Vector3 position)
		{
			position = Vector3.zero;
			if (m_collectablePositions == null || index < 0 || index >= m_collectablePositions.Count)
			{
				return false;
			}
			position = m_collectablePositions[index];
			return true;
		}

		public bool ValidPositionIndex(int index)
		{
			return m_collectablePositions != null && index >= 0 && index < m_collectablePositions.Count;
		}

		[FormerlySerializedAs("episodeIndex")]
		[SerializeField]
		private int m_episodeIndex;

		[FormerlySerializedAs("levelIndex")]
		[SerializeField]
		private int m_levelIndex;

		[FormerlySerializedAs("collectablePositions")]
		[SerializeField]
		private List<Vector3> m_collectablePositions;
	}
}
