using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	/// <summary>Slides the build screen's toolbox open or shut.</summary>
	public sealed class ToolboxButtonAction : PressAction
	{
		[SerializeField]
		private ToolboxButton m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.OnPressed();
		}
	}
}
