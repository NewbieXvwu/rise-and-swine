using UnityEngine;

namespace RiseAndSwine.Ui
{
	/// <summary>Turns the page of a paged selection.</summary>
	public sealed class PageSelectorAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in scenes: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			NextPage = 1,
			PreviousPage = 2,
		}

		[SerializeField]
		private PageSelector m_target;

		[SerializeField]
		private Kind m_kind;

		public override Component Target => m_target;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.NextPage:
					m_target.NextPage();
					break;
				case Kind.PreviousPage:
					m_target.PreviousPage();
					break;
				default:
					Debug.LogError(nameof(PageSelectorAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
