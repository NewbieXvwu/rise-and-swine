using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>
	/// Loads a race level, opens the race leaderboard or goes back to the
	/// episodes. The race level selection scene stores the back and
	/// leaderboard buttons'; RaceLevelButton gives a playable race level's
	/// button one at run time (Set), where it called MethodCaller.SetMethod
	/// before.
	/// </summary>
	public sealed class RaceLevelSelectorAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in scenes: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			GoToEpisodeSelection = 1,
			OpenLeaderboard = 2,
			LoadRaceLevel = 3,
		}

		[SerializeField]
		private RaceLevelSelector m_target;

		[SerializeField]
		private Kind m_kind;

		// The race level LoadRaceLevel loads, by its identifier.
		[SerializeField]
		private string m_identifier;

		public override Component Target => m_target;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.GoToEpisodeSelection:
					m_target.GoToEpisodeSelection();
					break;
				case Kind.OpenLeaderboard:
					m_target.OpenLeaderboard();
					break;
				case Kind.LoadRaceLevel:
					m_target.LoadRaceLevel(m_identifier);
					break;
				default:
					Debug.LogError(nameof(RaceLevelSelectorAction) + " on " + name + " has no kind", this);
					break;
			}
		}

		/// <summary>
		/// What MethodCaller.SetMethod(target, method, identifier) did: sets
		/// the target, the method and the argument.
		/// </summary>
		public RaceLevelSelectorAction Set(RaceLevelSelector target, Kind kind, string identifier)
		{
			RequireTarget(target);
			m_target = target;
			m_kind = kind;
			m_identifier = identifier;
			return this;
		}
	}
}
