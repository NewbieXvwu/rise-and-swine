using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.CakeRace
{
	/// <summary>Starts a cake race, opens the leaderboard or goes back to the main menu.</summary>
	public sealed class CakeRaceMenuAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in scenes: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			GoToMainMenu = 1,
			OpenLeaderboardDialog = 2,
			StartRace = 3,
		}

		[SerializeField]
		private CakeRaceMenu m_target;

		[SerializeField]
		private Kind m_kind;

		public override Component Target => m_target;

		/// <summary>Which method a press calls.</summary>
		public Kind CurrentKind => m_kind;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.GoToMainMenu:
					m_target.GoToMainMenu();
					break;
				case Kind.OpenLeaderboardDialog:
					m_target.OpenLeaderboardDialog();
					break;
				case Kind.StartRace:
					m_target.StartRace();
					break;
				default:
					Debug.LogError(nameof(CakeRaceMenuAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
