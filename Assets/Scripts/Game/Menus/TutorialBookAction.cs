using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>Turns a page of the in-game tutorial book.</summary>
	public sealed class TutorialBookAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in prefabs: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			TurnPageLeft = 1,
			TurnPageRight = 2,
		}

		[SerializeField]
		private TutorialBook m_target;

		[SerializeField]
		private Kind m_kind;

		public override Component Target => m_target;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.TurnPageLeft:
					m_target.TurnPageLeft();
					break;
				case Kind.TurnPageRight:
					m_target.TurnPageRight();
					break;
				default:
					Debug.LogError(nameof(TutorialBookAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
