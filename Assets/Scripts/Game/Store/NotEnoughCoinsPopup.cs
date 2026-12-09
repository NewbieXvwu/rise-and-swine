using RiseAndSwine.Core;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Store
{
	// The coin shop that could sell more snout coins is gone, so every "not
	// enough coins" path now shows this message instead of opening a store page.
	public class NotEnoughCoinsPopup : MonoBehaviour
	{
		// The popup is placed this far in front of the HUD camera.
		private const float PopupDistance = 3f;

		private const string PopupResource = "ui/notificationpopup";

		private const string MessageKey = "NOT_ENOUGH_SNOUT_COINS";

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			instance = null;
		}

		private static NotEnoughCoinsPopup instance;

		public static void Show()
		{
			if (instance == null)
			{
				GameObject prefab = Resources.Load<GameObject>(PopupResource);
				if (prefab == null)
				{
					UnityEngine.Debug.LogError("NotEnoughCoinsPopup: missing Resources/" + PopupResource);
					return;
				}
				GameObject popup = Instantiate(prefab);
				popup.name = "NotEnoughCoinsPopup";
				instance = popup.GetComponent<NotEnoughCoinsPopup>();
				if (instance == null)
				{
					instance = popup.AddComponent<NotEnoughCoinsPopup>();
				}
				instance.popup = popup.GetComponent<NotificationPopup>();
			}
			if (instance.popup == null)
			{
				UnityEngine.Debug.LogError("NotEnoughCoinsPopup: popup prefab has no NotificationPopup");
				return;
			}
			instance.popup.transform.position = WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * PopupDistance;
			instance.popup.SetText(MessageKey);
			instance.popup.Open();
		}

		private NotificationPopup popup;
	}
}
