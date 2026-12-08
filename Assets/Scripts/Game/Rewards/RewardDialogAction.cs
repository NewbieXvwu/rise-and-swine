using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	/// <summary>
	/// Opens, closes or claims the daily reward dialog.
	/// </summary>
	public sealed class RewardDialogAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in scenes and prefabs: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			ClaimReward = 1,
			Open = 2,
			Close = 3,
		}

		[SerializeField]
		private RewardDialog m_target;

		[SerializeField]
		private Kind m_kind;

		public override Component Target => m_target;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.ClaimReward:
					m_target.ClaimReward();
					break;
				case Kind.Open:
					m_target.Open();
					break;
				case Kind.Close:
					m_target.Close();
					break;
				default:
					Debug.LogError(nameof(RewardDialogAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
