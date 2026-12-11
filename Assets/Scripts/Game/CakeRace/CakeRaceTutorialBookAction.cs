using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.CakeRace
{
	/// <summary>Turns a page of the cake race tutorial book.</summary>
	public sealed class CakeRaceTutorialBookAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in prefabs: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			TurnPageLeft = 1,
			TurnPageRight = 2,
		}

		[SerializeField]
		private CakeRaceTutorialBook m_target;

		[SerializeField]
		private Kind m_kind;

		public override Component Target => m_target;

		/// <summary>Which method a press calls.</summary>
		public Kind CurrentKind => m_kind;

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
					Debug.LogError(nameof(CakeRaceTutorialBookAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
