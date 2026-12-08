using UnityEngine;

namespace RiseAndSwine.Ui
{
	/// <summary>Scrolls the build screen's part list.</summary>
	public sealed class ExtendedScrollListAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in prefabs: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			ScrollLeft = 1,
			ScrollRight = 2,
		}

		[SerializeField]
		private ExtendedScrollList m_target;

		[SerializeField]
		private Kind m_kind;

		public override Component Target => m_target;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.ScrollLeft:
					m_target.ScrollLeft();
					break;
				case Kind.ScrollRight:
					m_target.ScrollRight();
					break;
				default:
					Debug.LogError(nameof(ExtendedScrollListAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
