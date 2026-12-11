using RiseAndSwine.Core;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Store
{
	// The coin shop that could sell more snout coins is gone, so every "not
	// enough coins" path now shows this message instead of opening a store page.
	public class NotEnoughCoinsPopup : MonoBehaviour
	{
		// The popup sits this far in front of the HUD camera.
		private const float PopupDepth = 3f;

		// The popup is placed this far in front of the HUD camera.
		private const float PopupDistance = 3f;

		private const string PopupResource = "ui/notificationpopup";

		private const string MessageKey = "NOT_ENOUGH_SNOUT_COINS";

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_instance = null;
		}

		private static NotEnoughCoinsPopup s_instance;

		public static void Show()
		{
			if (s_instance == null)
			{
				GameObject prefab = Resources.Load<GameObject>(PopupResource);
				if (prefab == null)
				{
					UnityEngine.Debug.LogError("NotEnoughCoinsPopup: missing Resources/" + PopupResource);
					return;
				}
				GameObject popup = Instantiate(prefab);
				popup.name = "NotEnoughCoinsPopup";
				s_instance = popup.GetComponent<NotEnoughCoinsPopup>();
				if (s_instance == null)
				{
					s_instance = popup.AddComponent<NotEnoughCoinsPopup>();
				}
				s_instance.m_popup = popup.GetComponent<NotificationPopup>();
			}
			if (s_instance.m_popup == null)
			{
				UnityEngine.Debug.LogError("NotEnoughCoinsPopup: popup prefab has no NotificationPopup");
				return;
			}
			s_instance.m_popup.transform.position = WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * PopupDepth;
			s_instance.m_popup.SetText(MessageKey);
			s_instance.m_popup.Open();
		}

		private NotificationPopup m_popup;
	}
}
