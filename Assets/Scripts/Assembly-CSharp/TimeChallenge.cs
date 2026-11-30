using UnityEngine;
using UnityEngine.Serialization;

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
		float num = Mathf.Floor(WPFMonoBehaviour.levelManager.CompletionTime * 100f) / 100f;
		return num <= TargetTime;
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
