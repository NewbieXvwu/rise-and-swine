#if UNITY_EDITOR
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Checks the actions LevelSelector gives its level buttons at run time
	/// against what its old MethodCaller.SetMethod calls set on them
	/// (.agents/notes/proposed/architecture/2026-12-04-typed-method-calls.md,
	/// batch 4). For each button it replays those calls, under the conditions
	/// CreateButtons and UnlockLevel test, on a MethodCaller of its own, and
	/// requires the action to call the method the MethodCaller would call,
	/// on the same LevelSelector, with the arguments it would pass, as
	/// PressActionDispatch reads them from Invoke's compiled code. The
	/// PlayMode smoke test runs it on the real episode 1 level selection.
	/// </summary>
	public static class LevelButtonActionCheck
	{
		// The level whose button CreateButtons turns into the mid cutscene.
		private const int MidCutsceneLevel = 15;

		// Null when every level button agrees; otherwise one line per button.
		public static string Check(LevelSelector selector)
		{
			if (selector == null)
			{
				return "LevelButtonActionCheck: no LevelSelector";
			}
			Transform grid = selector.transform.Find("ButtonGrid");
			if (grid == null || grid.childCount != selector.Levels.Count)
			{
				return "LevelButtonActionCheck: the ButtonGrid does not have one button per level";
			}
			List<string> problems = new List<string>();
			for (int index = 0; index < grid.childCount; index++)
			{
				Button button = grid.GetChild(index).GetComponent<Button>();
				string problem = button == null ? "has no Button" : Compare(selector, button, index);
				if (problem != null)
				{
					problems.Add("level button " + index + ": " + problem);
				}
			}
			return problems.Count == 0 ? null : "LevelButtonActionCheck:\n" + string.Join("\n", problems);
		}

		private static string Compare(LevelSelector selector, Button button, int index)
		{
			// LockLevel gives a locked level's button an InactiveButton and
			// UnlockLevel does not; only UnlockLevel called SetMethod.
			bool unlocked = button.GetComponent<InactiveButton>() == null;
			MethodCaller expected = new MethodCaller();
			if (unlocked)
			{
				bool isStarLevel = LevelInfo.IsStarLevel(selector.EpisodeIndex, index);
				expected.SetMethod(selector, (!isStarLevel) ? nameof(LevelSelector.LoadLevel) : nameof(LevelSelector.LoadStarLevel), index.ToString());
				if (index == 0 && !Played(selector.OpeningCutscene))
				{
					expected.SetMethod(expected.TargetObject.GetComponent(expected.TargetComponent), nameof(LevelSelector.LoadOpeningCutscene));
				}
				if (selector.MidCutscene != null && index == MidCutsceneLevel && LevelInfo.IsLevelUnlocked(selector.EpisodeIndex, index) && !Played(selector.MidCutscene))
				{
					expected.SetMethod(expected.TargetObject.GetComponent(expected.TargetComponent), nameof(LevelSelector.LoadMidCutscene));
				}
			}
			if (!string.IsNullOrEmpty(button.MethodToCall.MethodToInvoke))
			{
				return "its MethodCaller calls " + button.MethodToCall.MethodToInvoke + "; a level button's action is called only while its MethodCaller is empty";
			}
			if (button.Action != null && button.GetComponent<LevelSelectorAction>() != button.Action)
			{
				return "its action is not the LevelSelectorAction on its GameObject";
			}
			// Which method the action calls, and with what, comes from
			// Invoke's compiled code, not from its kind's name.
			return PressActionDispatch.Compare(button.Action, expected);
		}

		// Whether the player has watched the cutscene, as CreateButtons reads it.
		private static bool Played(string cutscene)
		{
			return GameProgress.GetInt(ProgressKeys.CutscenePlayed(cutscene), 0, GameProgress.Location.Local, null) != 0;
		}
	}
}
#endif
