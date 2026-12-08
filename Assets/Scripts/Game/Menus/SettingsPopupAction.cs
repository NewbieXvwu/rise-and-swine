using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	/// <summary>
	/// Opens or closes the settings popup. SettingsPopup hides TextDialog's Open
	/// and Close with new methods, which the MethodCaller found by name on the
	/// popup's own type, so this action calls them through a SettingsPopup
	/// rather than TextDialogAction calling TextDialog's.
	/// </summary>
	public sealed class SettingsPopupAction : PressAction
	{
		/// <summary>Which method the button calls. Stored as a number in scenes and prefabs: append new members, never reorder.</summary>
		public enum Kind
		{
			None = 0,
			Close = 1,
			Open = 2,
		}

		[SerializeField]
		private SettingsPopup m_target;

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
				case Kind.Open:
					m_target.Open();
					break;
				default:
					Debug.LogError(nameof(SettingsPopupAction) + " on " + name + " has no kind", this);
					break;
			}
		}
	}
}
