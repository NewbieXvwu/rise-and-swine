using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	/// <summary>Opens the daily challenge from its loot crate button.</summary>
	public sealed class DailyChallengeButtonAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in prefabs: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			OnPress = 1,
			CreateNewChallenge = 2,
		}

		[SerializeField]
		private DailyChallengeButton m_target;

		[SerializeField]
		private Kind m_kind;

		public override Component Target => m_target;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.OnPress:
					m_target.OnPress();
					break;
				case Kind.CreateNewChallenge:
					m_target.CreateNewChallenge();
					break;
				default:
					Debug.LogError(nameof(DailyChallengeButtonAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
