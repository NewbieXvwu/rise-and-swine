using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	/// <summary>Starts a reward video, or keeps a video's reward for the level the player retries.</summary>
	public sealed class RewardVideoButtonAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in prefabs: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			StartRewardVideo = 1,
			AddRewardOnRetryLevel = 2,
		}

		[SerializeField]
		private RewardVideoButton m_target;

		[SerializeField]
		private Kind m_kind;

		public override Component Target => m_target;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.StartRewardVideo:
					m_target.StartRewardVideo();
					break;
				case Kind.AddRewardOnRetryLevel:
					m_target.AddRewardOnRetryLevel();
					break;
				default:
					Debug.LogError(nameof(RewardVideoButtonAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
