#if UNITY_EDITOR
using System.Linq;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Checks the cake race menu's leaderboard button against what its
	/// MethodCaller would have held
	/// (.agents/notes/proposed/architecture/2026-12-04-typed-method-calls.md,
	/// batch 7). CakeRaceMenu.OnEnable called MethodCaller.Reset on it during
	/// the tutorial and now takes its action away. What the scene stores is
	/// the action the migration put on the button's GameObject, which stays
	/// there either way, as Invoke's compiled code dispatches it (--verify
	/// checked the migration against the old data). The check sets that up
	/// on a MethodCaller of its own, replays the Reset under the condition
	/// the old code tested, and PressActionDispatch requires the live
	/// button's action to call the same method on the same component, or the
	/// button to have none when the MethodCaller was reset.
	/// </summary>
	public static class CakeRaceMenuButtonActionCheck
	{
		/// <summary>Null when the button agrees; otherwise what differs.</summary>
		public static string Check(CakeRaceMenu menu)
		{
			GameObject owner = menu.LeaderboardButton;
			Button button = owner != null ? owner.GetComponent<Button>() : null;
			if (button == null)
			{
				return "CakeRaceMenuButtonActionCheck: the cake race menu has no leaderboard button";
			}
			string problem = Problem(menu, button);
			return problem == null ? null : "CakeRaceMenuButtonActionCheck: " + menu.name + "'s leaderboard button: " + problem;
		}

		private static string Problem(CakeRaceMenu menu, Button button)
		{
			if (!string.IsNullOrEmpty(button.MethodToCall.MethodToInvoke))
			{
				return "its MethodCaller calls " + button.MethodToCall.MethodToInvoke + "; its action is called only while its MethodCaller is empty";
			}
			if (button.Action != null && button.Action.gameObject != button.gameObject)
			{
				return "its action is on another GameObject";
			}
			PressAction[] actions = button.GetComponents<PressAction>();
			if (actions.Length != 1)
			{
				return "its GameObject has " + actions.Length + " actions; the scene gives it one";
			}
			PressActionDispatch.Call stored = PressActionDispatch.Resolve(actions[0], out string error);
			if (stored == null)
			{
				return actions[0].GetType().Name + ": " + error;
			}
			// The replay names the method it expects the scene to store, so
			// the two cannot disagree unnoticed.
			if (stored.Method.Name != nameof(CakeRaceMenu.OpenLeaderboardDialog) || !ReferenceEquals(stored.Target, menu))
			{
				return "the scene's action calls " + stored.Method.Name + " on " + ((Component)stored.Target).name + ", not the menu's " + nameof(CakeRaceMenu.OpenLeaderboardDialog);
			}
			if (stored.Arguments.Any())
			{
				return "the scene's action passes arguments to a method that takes none";
			}
			var expected = new MethodCaller();
			expected.SetMethod(menu, nameof(CakeRaceMenu.OpenLeaderboardDialog));
			// OnEnable: the tutorial locks the leaderboard.
			if (CakeRaceMenu.IsTutorial)
			{
				expected.Reset();
			}
			return PressActionDispatch.Compare(button.Action, expected);
		}
	}
}
#endif
