using System;
using UnityEngine;

namespace RiseAndSwine.CakeRace
{
	/// <summary>A prefab and where a cake race track places it.</summary>
	[Serializable]
	public struct ObjectLocation
	{
		public Vector3 Position
		{
			get
			{
				return m_position;
			}
		}

		public Quaternion Rotation
		{
			get
			{
				return m_rotation;
			}
		}

		public GameObject Prefab
		{
			get
			{
				return m_prefab;
			}
		}

		[SerializeField]
		private Vector3 m_position;

		[SerializeField]
		private Quaternion m_rotation;

		[SerializeField]
		private GameObject m_prefab;
	}
}
