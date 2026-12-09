using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>
	/// Opens, closes or confirms the skull and statue sandboxes' unlock
	/// dialog. SpecialSandboxUnlockDialog hides TextDialog's Open, Close and
	/// Confirm with new methods, which the MethodCaller found by name on the
	/// dialog's own type, so this action calls them through a
	/// SpecialSandboxUnlockDialog rather than TextDialogAction calling
	/// TextDialog's. SandboxSkullLevelButton gives a locked skull or statue
	/// sandbox's button one at run time (Set), where it called
	/// MethodCaller.SetMethod before.
	/// </summary>
	public sealed class SpecialSandboxUnlockDialogAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in prefabs: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			Close = 1,
			Confirm = 2,
			Open = 3,
		}

		[SerializeField]
		private SpecialSandboxUnlockDialog m_target;

		[SerializeField]
		private Kind m_kind;

		public override Component Target => m_target;

		/// <summary>Which method a press calls.</summary>
		public Kind CurrentKind => m_kind;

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
				case Kind.Open:
					m_target.Open();
					break;
				default:
					Debug.LogError(nameof(SpecialSandboxUnlockDialogAction) + " on " + name + " has no kind", this);
					break;
			}
		}

		/// <summary>What MethodCaller.SetMethod(target, method) did; for Button.SetAction.</summary>
		public SpecialSandboxUnlockDialogAction Set(SpecialSandboxUnlockDialog target, Kind kind)
		{
			RequireTarget(target);
			m_target = target;
			m_kind = kind;
			return this;
		}
	}
}
