using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.CakeRace
{
	[Serializable]
	public struct StartInfo
	{
		public Vector3 Position
		{
			get
			{
				return m_position;
			}
		}

		public List<int> GridData
		{
			get
			{
				return new List<int>(m_gridData);
			}
		}

		public readonly void GetGridSize(out int columns, out int rows)
		{
			columns = 0;
			rows = 0;
			if (m_gridData == null)
			{
				return;
			}
			for (int i = 0; i < m_gridData.Length; i++)
			{
				if (m_gridData[i] > 0)
				{
					rows++;
					columns = Mathf.Max(columns, WPFMonoBehaviour.GetNumberOfHighestBit(m_gridData[i]) + 1);
				}
			}
		}

		[SerializeField]
		private Vector3 m_position;

		[SerializeField]
		private int[] m_gridData;
	}
}
