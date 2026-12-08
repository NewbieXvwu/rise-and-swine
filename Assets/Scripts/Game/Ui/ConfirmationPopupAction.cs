using UnityEngine;

namespace RiseAndSwine.Ui
{
	/// <summary>Dismisses a confirmation popup or quits the game from it.</summary>
	public sealed class ConfirmationPopupAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in prefabs and scenes: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			DismissDialog = 1,
			ExitGame = 2,
		}

		[SerializeField]
		private ConfirmationPopup m_target;

		[SerializeField]
		private Kind m_kind;

		public override Component Target => m_target;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.DismissDialog:
					m_target.DismissDialog();
					break;
				case Kind.ExitGame:
					m_target.ExitGame();
					break;
				default:
					Debug.LogError(nameof(ConfirmationPopupAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
