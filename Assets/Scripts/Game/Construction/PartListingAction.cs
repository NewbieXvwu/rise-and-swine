using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	/// <summary>Closes the part listing, toggles its scope or opens the shop from it.</summary>
	public sealed class PartListingAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in prefabs: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			Close = 1,
			ToggleScope = 2,
			OpenShop = 3,
		}

		[SerializeField]
		private PartListing m_target;

		[SerializeField]
		private Kind m_kind;

		public override Component Target => m_target;

		public override void Invoke()
		{
			switch (m_kind)
			{
				case Kind.Close:
					m_target.Close();
					break;
				case Kind.ToggleScope:
					m_target.ToggleScope();
					break;
				case Kind.OpenShop:
					m_target.OpenShop();
					break;
				default:
					Debug.LogError(nameof(PartListingAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
