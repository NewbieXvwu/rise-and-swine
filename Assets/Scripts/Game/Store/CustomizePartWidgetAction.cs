using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Store
{
	/// <summary>Opens the build screen's list of part skins.</summary>
	public sealed class CustomizePartWidgetAction : PressAction
	{
		[SerializeField]
		private CustomizePartWidget m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.OpenPartList();
		}
	}
}
