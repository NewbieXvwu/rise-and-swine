using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Levels
{
	public class TimeChallenge : Challenge
	{
		public override ChallengeType Type
		{
			get
			{
				return Challenge.ChallengeType.Time;
			}
		}

		public override bool IsCompleted()
		{
			const float hundredthsPerSecond = 100f;
			float completionTime = Mathf.Floor(WPFMonoBehaviour.levelManager.CompletionTime * hundredthsPerSecond) / hundredthsPerSecond;
			return completionTime <= TargetTime;
		}

		public override float TimeLimit()
		{
			return TargetTime;
		}

		// Level data and TimeChallenge.prefab store the old name.
		[LevelDataName("m_targetTime")]
		[FormerlySerializedAs("m_targetTime")]
		public float TargetTime;
	}
}
