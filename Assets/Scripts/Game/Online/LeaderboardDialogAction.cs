using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Online
{
	/// <summary>
	/// Closes the cake race leaderboard or shows its cups. The dialog hides
	/// TextDialog.Close with new.
	/// </summary>
	public sealed class LeaderboardDialogAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in prefabs: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			Close = 1,
			OpenCupView = 2,
		}

		[SerializeField]
		private LeaderboardDialog m_target;

		[SerializeField]
		private Kind m_kind;

		public override Component Target => m_target;

		/// <summary>Which method a press calls.</summary>
		public Kind CurrentKind => m_kind;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.Close:
					m_target.Close();
					break;
				case Kind.OpenCupView:
					m_target.OpenCupView();
					break;
				default:
					Debug.LogError(nameof(LeaderboardDialogAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
