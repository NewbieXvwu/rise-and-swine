using UnityEngine;

namespace RiseAndSwine.Ui
{
	public sealed class ConfirmationPopupAction : PressAction
	{
		// Stored as a number in prefabs: append new members, never reorder.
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
