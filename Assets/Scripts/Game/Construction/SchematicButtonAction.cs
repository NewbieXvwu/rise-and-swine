using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	/// <summary>Slides the build screen's saved contraption slots open or shut.</summary>
	public sealed class SchematicButtonAction : PressAction
	{
		[SerializeField]
		private SchematicButton m_target;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.OnPressed();
		}
	}
}
