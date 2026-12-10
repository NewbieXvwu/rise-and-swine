using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>Opens the shop from King Pig's feeding screen or leaves it.</summary>
	public sealed class KingPigFeedLevelAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in scenes: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			OpenShop = 1,
			GoBack = 2,
		}

		[SerializeField]
		private KingPigFeedLevel m_target;

		[SerializeField]
		private Kind m_kind;

		public override Component Target => m_target;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.OpenShop:
					m_target.OpenShop();
					break;
				case Kind.GoBack:
					m_target.GoBack();
					break;
				default:
					Debug.LogError(nameof(KingPigFeedLevelAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
