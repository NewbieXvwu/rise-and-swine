using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class LevelRewardData : MonoBehaviour
	{
		[FormerlySerializedAs("sandboxUnlocks")]
		public List<SandboxUnlock> m_sandboxUnlocks;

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
