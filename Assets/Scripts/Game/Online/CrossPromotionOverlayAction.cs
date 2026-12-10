using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Online
{
	/// <summary>Opens a cross promotion link or closes the cross promotion overlay.</summary>
	public sealed class CrossPromotionOverlayAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in prefabs: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			OpenUrl = 1,
			CloseDialog = 2,
		}

		[SerializeField]
		private CrossPromotionOverlay m_target;

		[SerializeField]
		private Kind m_kind;

		// The link OpenUrl opens. Stored as a number, as the MethodCaller
		// stored it before (as text that Enum.Parse read).
		[SerializeField]
		private URLManager.LinkType m_linkType;

		public override Component Target => m_target;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.OpenUrl:
					m_target.OpenUrl(m_linkType);
					break;
				case Kind.CloseDialog:
					m_target.CloseDialog();
					break;
				default:
					Debug.LogError(nameof(CrossPromotionOverlayAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
