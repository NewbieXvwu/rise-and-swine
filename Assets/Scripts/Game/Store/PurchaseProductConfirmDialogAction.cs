using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Store
{
	/// <summary>
	/// Closes or confirms a purchase confirmation. Not a TextDialogAction:
	/// PurchaseProductConfirmDialog hides TextDialog's Close and Confirm with
	/// new methods, which the MethodCaller found by name on the dialog's own
	/// type and a call through a TextDialog reference would skip.
	/// </summary>
	public sealed class PurchaseProductConfirmDialogAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in prefabs: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			Close = 1,
			Confirm = 2,
		}

		[SerializeField]
		private PurchaseProductConfirmDialog m_target;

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
					Debug.LogError(nameof(PurchaseProductConfirmDialogAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
