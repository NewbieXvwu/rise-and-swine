using UnityEngine;

namespace RiseAndSwine.Ui
{
	/// <summary>Closes or confirms a text dialog.</summary>
	public sealed class TextDialogAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in prefabs and scenes: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			Close = 1,
			Confirm = 2,
		}

		[SerializeField]
		private TextDialog m_target;

		[SerializeField]
		private Kind m_kind;

		public override Component Target => m_target;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.Close:
					m_target.Close();
					break;
				case Kind.Confirm:
					m_target.Confirm();
					break;
				default:
					Debug.LogError(nameof(TextDialogAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
