using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class LevelRewardData : MonoBehaviour
	{
		public List<SandboxUnlock> SandboxUnlocks => m_sandboxUnlocks;

		[FormerlySerializedAs("sandboxUnlocks")]
		[SerializeField]
		private List<SandboxUnlock> m_sandboxUnlocks;

		[Serializable]
		public class SandboxUnlock
		{
			[FormerlySerializedAs("levelIdentifier")]
			public string LevelIdentifier;

			[FormerlySerializedAs("sandboxIdentifier")]
			public string SandboxIdentifier;
		}
	}
}
