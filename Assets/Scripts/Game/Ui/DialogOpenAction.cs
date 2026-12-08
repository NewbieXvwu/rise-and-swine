using UnityEngine;

namespace RiseAndSwine.Ui
{
	/// <summary>
	/// Opens a dialog. DialogAction, which closes one, was migrated as an
	/// action without a Kind; giving it one now would leave its migrated
	/// data at None, so opening is an action of its own.
	/// </summary>
	public sealed class DialogOpenAction : PressAction
	{
		[SerializeField]
		private Dialog m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.Open();
		}
	}
}
