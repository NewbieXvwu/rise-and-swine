using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>Leaves a comic cutscene, or opens or follows its music promotion.</summary>
	public sealed class ComicPlayerAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in scenes: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			Continue = 1,
			ShowConfirmationPopup = 2,
			CrossPromoLink = 3,
		}

		[SerializeField]
		private ComicPlayer m_target;

		[SerializeField]
		private Kind m_kind;

		public override Component Target => m_target;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.Continue:
					m_target.Continue();
					break;
				case Kind.ShowConfirmationPopup:
					m_target.ShowConfirmationPopup();
					break;
				case Kind.CrossPromoLink:
					m_target.CrossPromoLink();
					break;
				default:
					Debug.LogError(nameof(ComicPlayerAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
