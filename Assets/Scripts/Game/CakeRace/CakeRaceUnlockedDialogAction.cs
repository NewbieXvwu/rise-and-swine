using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.CakeRace
{
	/// <summary>
	/// Closes the cake race unlocked dialog, or tries a race right away. The
	/// dialog hides TextDialog.Close with new, so a TextDialogAction would not
	/// reach it.
	/// </summary>
	public sealed class CakeRaceUnlockedDialogAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in prefabs: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			Close = 1,
			TryNow = 2,
		}

		[SerializeField]
		private CakeRaceUnlockedDialog m_target;

		[SerializeField]
		private Kind m_kind;

		public override Component Target => m_target;

		/// <summary>Which method a press calls.</summary>
		public Kind CurrentKind => m_kind;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.Close:
					m_target.Close();
					break;
				case Kind.TryNow:
					m_target.TryNow();
					break;
				default:
					Debug.LogError(nameof(CakeRaceUnlockedDialogAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
