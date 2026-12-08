using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Online
{
	/// <summary>Presses the Facebook login button, which does nothing now.</summary>
	public sealed class FacebookLoginButtonAction : PressAction
	{
		[SerializeField]
		private FacebookLoginButton m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.ButtonPressed();
		}
	}
}
