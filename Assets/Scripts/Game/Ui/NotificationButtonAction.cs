using UnityEngine;

namespace RiseAndSwine.Ui
{
	/// <summary>Turns notifications on or off.</summary>
	public sealed class NotificationButtonAction : PressAction
	{
		[SerializeField]
		private NotificationButton m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.ToggleNotifications();
		}
	}
}
