using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Store
{
	/// <summary>Opens the workshop from the scrap counter.</summary>
	public sealed class ScrapButtonAction : PressAction
	{
		[SerializeField]
		private ScrapButton m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.OpenWorkshop();
		}
	}
}
