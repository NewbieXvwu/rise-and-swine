using UnityEngine;

namespace RiseAndSwine.Ui
{
	public sealed class ButtonCallbackAction : PressAction
	{
		[SerializeField]
		private ButtonCallback m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.OkButtonPressed();
		}
	}
}
