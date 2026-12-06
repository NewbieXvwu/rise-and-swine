using UnityEngine;

namespace RiseAndSwine.Ui
{
	/// <summary>Closes a notification popup (its close and OK buttons).</summary>
	public sealed class NotificationPopupAction : PressAction
	{
		[SerializeField]
		private NotificationPopup m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.Close();
		}
	}
}
