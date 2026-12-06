using UnityEngine;

namespace RiseAndSwine.Ui
{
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
