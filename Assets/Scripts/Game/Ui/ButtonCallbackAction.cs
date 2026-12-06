using UnityEngine;

namespace RiseAndSwine.Ui
{
	/// <summary>Runs the OK callback a ButtonCallback was given.</summary>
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
