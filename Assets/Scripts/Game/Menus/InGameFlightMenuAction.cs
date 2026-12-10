using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>The flight screen's cheat buttons, which complete the level (their methods are empty in this build).</summary>
	public sealed class InGameFlightMenuAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in prefabs: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			CompleteLevelWithOneStar = 1,
			CompleteLevelWithThreeStars = 2,
		}

		[SerializeField]
		private InGameFlightMenu m_target;

		[SerializeField]
		private Kind m_kind;

		public override Component Target => m_target;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.CompleteLevelWithOneStar:
					m_target.CompleteLevelWithOneStar();
					break;
				case Kind.CompleteLevelWithThreeStars:
					m_target.CompleteLevelWithThreeStars();
					break;
				default:
					Debug.LogError(nameof(InGameFlightMenuAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
