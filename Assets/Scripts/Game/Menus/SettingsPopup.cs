using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Online;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class SettingsPopup : TextDialog
	{
		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			SettingsPopup.AnyOpen = false;
			SettingsPopup.s_optionsBubbleShowed = false;
		}

		// Lets the desktop settings panel show its entry button while this popup is up.
		public static bool AnyOpen { get; private set; }

		protected override void Awake()
		{
			base.Awake();
			if (m_notConnectedBubble != null)
			{
				m_notConnectedBubble.SetActive(!SettingsPopup.s_optionsBubbleShowed);
			}
			EventManager.Connect(this, new EventManager.OnEvent<PlayerChangedEvent>(OnPlayerChanged));
		}

		protected override void OnEnable()
		{
			base.OnEnable();
			SettingsPopup.AnyOpen = true;
			OnPlayerChanged(null);
		}

		protected override void OnDisable()
		{
			base.OnDisable();
			SettingsPopup.AnyOpen = false;
		}

		private void OnPlayerChanged(PlayerChangedEvent data)
		{
			if (m_supportId != null)
			{
				m_supportId.text = ((HatchManager.CurrentPlayer == null) ? string.Empty : HatchManager.CurrentPlayer.HatchCustomerID);
			}
		}

		public new void Open()
		{
			base.Open();
			if (m_notConnectedBubble != null)
			{
				m_notConnectedBubble.SetActive(false);
			}
			SettingsPopup.s_optionsBubbleShowed = true;
		}

		public new void Close()
		{
			base.Close();
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<PlayerChangedEvent>(OnPlayerChanged));
		}

		[SerializeField]
		private TextMeshPro m_supportId;

		[SerializeField]
		private GameObject m_notConnectedBubble;

		private static bool s_optionsBubbleShowed;
	}
}
