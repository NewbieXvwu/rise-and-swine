using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>Opens the privacy policy from the credits.</summary>
	public sealed class CreditsScrollerAction : PressAction
	{
		[SerializeField]
		private CreditsScroller m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.LaunchPrivacyPolicy();
		}
	}
}
