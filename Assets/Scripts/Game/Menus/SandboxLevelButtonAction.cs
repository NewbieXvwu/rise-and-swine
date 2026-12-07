using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>
	/// Opens a locked sandbox's unlock dialog, or the shop page that sells
	/// the Field of Dreams sandbox. SandboxLevelButton gives its button one
	/// at run time (Set), where it called MethodCaller.SetMethod before.
	/// </summary>
	public sealed class SandboxLevelButtonAction : PressAction
	{
		/// <summary>Which method the button calls. Append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			OpenSandboxUnlockDialog = 1,
			OpenFieldOfDreamsShopPage = 2,
		}

		[SerializeField]
		private SandboxLevelButton m_target;

		[SerializeField]
		private Kind m_kind;

		public override Component Target => m_target;

		/// <summary>Which method a press calls.</summary>
		public Kind CurrentKind => m_kind;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.OpenSandboxUnlockDialog:
					m_target.OpenSandboxUnlockDialog();
					break;
				case Kind.OpenFieldOfDreamsShopPage:
					m_target.OpenFieldOfDreamsShopPage();
					break;
				default:
					Debug.LogError(nameof(SandboxLevelButtonAction) + " on " + name + " has no kind", this);
					break;
			}
		}

		/// <summary>What MethodCaller.SetMethod(target, method) did; for Button.SetAction.</summary>
		public SandboxLevelButtonAction Set(SandboxLevelButton target, Kind kind)
		{
			RequireTarget(target);
			m_target = target;
			m_kind = kind;
			return this;
		}
	}
}
