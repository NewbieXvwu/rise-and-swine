using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>
	/// Loads a level or a cutscene from an episode's level selection, turns
	/// its page or goes back to the episodes. The cutscene buttons of the
	/// level selection scenes store theirs; LevelSelector adds one to each
	/// unlocked level button at run time (Set) and turns the first level's
	/// into the opening cutscene, or the sixteenth's into the mid cutscene,
	/// while the player has not seen it (SetKind), as it called
	/// MethodCaller.SetMethod on those buttons before.
	/// </summary>
	public sealed class LevelSelectorAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in scenes: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			LoadLevel = 1,
			LoadStarLevel = 2,
			LoadOpeningCutscene = 3,
			LoadMidCutscene = 4,
			LoadEndingCutscene = 5,
			NextPage = 6,
			PreviousPage = 7,
			GoToEpisodeSelection = 8,
		}

		[SerializeField]
		private LevelSelector m_target;

		[SerializeField]
		private Kind m_kind;

		// The first argument of every method that takes one: a level index
		// for LoadLevel and LoadStarLevel, a cutscene name for the cutscene
		// methods. One field, because MethodCaller.SetMethod kept the stored
		// first parameter when it changed the method: the first level button
		// passes its index "0" to LoadOpeningCutscene, which ignores it.
		[SerializeField]
		private string m_levelOrCutscene;

		[SerializeField]
		private bool m_isStartedFromLevelSelection;

		public override Component Target => m_target;

		/// <summary>Which method a press calls.</summary>
		public Kind CurrentKind => m_kind;

		/// <summary>The level index or cutscene name a press passes.</summary>
		public string LevelOrCutscene => m_levelOrCutscene;

		/// <summary>The second argument a press passes to LoadMidCutscene.</summary>
		public bool IsStartedFromLevelSelection => m_isStartedFromLevelSelection;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.LoadLevel:
					m_target.LoadLevel(m_levelOrCutscene);
					break;
				case Kind.LoadStarLevel:
					m_target.LoadStarLevel(m_levelOrCutscene);
					break;
				case Kind.LoadOpeningCutscene:
					m_target.LoadOpeningCutscene(m_levelOrCutscene);
					break;
				case Kind.LoadMidCutscene:
					m_target.LoadMidCutscene(m_levelOrCutscene, m_isStartedFromLevelSelection);
					break;
				case Kind.LoadEndingCutscene:
					m_target.LoadEndingCutscene(m_levelOrCutscene);
					break;
				case Kind.NextPage:
					m_target.NextPage();
					break;
				case Kind.PreviousPage:
					m_target.PreviousPage();
					break;
				case Kind.GoToEpisodeSelection:
					m_target.GoToEpisodeSelection();
					break;
				default:
					Debug.LogError(nameof(LevelSelectorAction) + " on " + name + " has no kind", this);
					break;
			}
		}

		/// <summary>
		/// What MethodCaller.SetMethod(target, method, levelOrCutscene) did:
		/// sets the target, the method and the first argument, and keeps the
		/// second.
		/// </summary>
		public void Set(LevelSelector target, Kind kind, string levelOrCutscene)
		{
			m_target = target;
			m_kind = kind;
			m_levelOrCutscene = levelOrCutscene;
		}

		/// <summary>
		/// What MethodCaller.SetMethod(target, method) did on a button whose
		/// target was set: changes the method and keeps the arguments.
		/// </summary>
		public void SetKind(Kind kind)
		{
			m_kind = kind;
		}
	}
}
