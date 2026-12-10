using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>Calls the workshop menu from its buttons and its two pull chains.</summary>
	public sealed class WorkshopMenuAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in scenes: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			CollectReward = 1,
			OpenShop = 2,
			ResetScrap = 3,
			OpenPartList = 4,
			GoBack = 5,
			ChainPulled = 6,
			CraftSelectedPart = 7,
		}

		[SerializeField]
		private WorkshopMenu m_target;

		[SerializeField]
		private Kind m_kind;

		// CollectReward's argument.
		[SerializeField]
		private bool m_hideProgressBar;

		// ResetScrap's argument.
		[SerializeField]
		private bool m_playAnimation;

		public override Component Target => m_target;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.CollectReward:
					m_target.CollectReward(m_hideProgressBar);
					break;
				case Kind.OpenShop:
					m_target.OpenShop();
					break;
				case Kind.ResetScrap:
					m_target.ResetScrap(m_playAnimation);
					break;
				case Kind.OpenPartList:
					m_target.OpenPartList();
					break;
				case Kind.GoBack:
					m_target.GoBack();
					break;
				case Kind.ChainPulled:
					m_target.ChainPulled();
					break;
				case Kind.CraftSelectedPart:
					m_target.CraftSelectedPart();
					break;
				default:
					Debug.LogError(nameof(WorkshopMenuAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
