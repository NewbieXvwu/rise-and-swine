using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>Confirms or closes the sandbox unlock dialog, whose Close and Confirm hide TextDialog's.</summary>
	public sealed class SandboxUnlockDialogAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in prefabs: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			Close = 1,
			Confirm = 2,
		}

		[SerializeField]
		private SandboxUnlockDialog m_target;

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
					Debug.LogError(nameof(SandboxUnlockDialogAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
