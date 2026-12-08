using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>Closes the credits.</summary>
	public sealed class CreditsMenuAction : PressAction
	{
		[SerializeField]
		private CreditsMenu m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.CloseCredits();
		}
	}
}
