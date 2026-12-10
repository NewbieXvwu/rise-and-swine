using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	/// <summary>
	/// Scrolls the part listing to a new part's marker. The scrollbar gives
	/// each marker it makes its action at run time (Set), where it called
	/// MethodCaller.SetMethod before.
	/// </summary>
	public sealed class PartListingScrollbarAction : PressAction
	{
		[SerializeField]
		private PartListingScrollbar m_target;

		// The marker's id, which OnNewPartButtonPressed looks up.
		[SerializeField]
		private int m_buttonId;

		public override Component Target => m_target;

		public override void Invoke()
		{
			m_target.OnNewPartButtonPressed(m_buttonId);
		}

		/// <summary>What MethodCaller.SetMethod(target, method, buttonId) did; for Button.SetAction.</summary>
		public PartListingScrollbarAction Set(PartListingScrollbar target, int buttonId)
		{
			RequireTarget(target);
			m_target = target;
			m_buttonId = buttonId;
			return this;
		}
	}
}
