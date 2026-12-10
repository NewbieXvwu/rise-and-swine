using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>
	/// The level complete screen's objective, cutscene and reward buttons.
	/// The screen's prefab stores the objective, cutscene, race level and
	/// part reward buttons'; LevelComplete gives the bonus level and sandbox
	/// rewards' buttons one at run time (Set), turns the cutscene button to
	/// the mid cutscene (Set) and gives the race level button its level
	/// (SetArgument), as it called MethodCaller.SetMethod and SetParameter on
	/// those buttons before.
	/// </summary>
	public sealed class LevelCompleteAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in prefabs: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			OpenObjectiveTutorial = 1,
			LoadEndingCutscene = 2,
			LoadMidCutscene = 3,
			LoadRaceLevel = 4,
			LoadSandboxLevelSelection = 5,
			LoadJokerLevel = 6,
		}

		[SerializeField]
		private LevelComplete m_target;

		[SerializeField]
		private Kind m_kind;

		// The one argument of every method that takes one: an objective's
		// slot, a race level's identifier or a level's name. One field,
		// because the MethodCaller kept one parameter list whatever its
		// method: SetMethod(target, method) kept the stored first parameter
		// and SetParameter set it. A new MethodCaller parameter held an empty
		// string, and so does a new action (the sandbox button's, which
		// LoadSandboxLevelSelection ignores).
		[SerializeField]
		private string m_argument = string.Empty;

		public override Component Target => m_target;

		/// <summary>Which method a press calls.</summary>
		public Kind CurrentKind => m_kind;

		/// <summary>The argument a press passes to a method that takes one.</summary>
		public string Argument => m_argument;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.OpenObjectiveTutorial:
					m_target.OpenObjectiveTutorial(m_argument);
					break;
				case Kind.LoadEndingCutscene:
					m_target.LoadEndingCutscene();
					break;
				case Kind.LoadMidCutscene:
					m_target.LoadMidCutscene();
					break;
				case Kind.LoadRaceLevel:
					m_target.LoadRaceLevel(m_argument);
					break;
				case Kind.LoadSandboxLevelSelection:
					m_target.LoadSandboxLevelSelection(m_argument);
					break;
				case Kind.LoadJokerLevel:
					m_target.LoadJokerLevel(m_argument);
					break;
				default:
					Debug.LogError(nameof(LevelCompleteAction) + " on " + name + " has no kind", this);
					break;
			}
		}

		/// <summary>
		/// What MethodCaller.SetMethod(target, method) did: sets the target and
		/// the method, and keeps the argument.
		/// </summary>
		public LevelCompleteAction Set(LevelComplete target, Kind kind)
		{
			RequireTarget(target);
			m_target = target;
			m_kind = kind;
			return this;
		}

		/// <summary>
		/// What MethodCaller.SetMethod(target, method, argument) did: sets the
		/// target, the method and the argument.
		/// </summary>
		public LevelCompleteAction Set(LevelComplete target, Kind kind, string argument)
		{
			Set(target, kind);
			m_argument = argument;
			return this;
		}

		/// <summary>What MethodCaller.SetParameter(argument) did: sets the argument and keeps the method.</summary>
		public void SetArgument(string argument)
		{
			m_argument = argument;
		}
	}
}
