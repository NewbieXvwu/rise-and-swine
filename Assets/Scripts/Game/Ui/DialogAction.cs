using UnityEngine;

namespace RiseAndSwine.Ui
{
	/// <summary>Closes a dialog.</summary>
	public sealed class DialogAction : PressAction
	{
		[SerializeField]
		private Dialog m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.Close();
		}
	}
}
