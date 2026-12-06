using RiseAndSwine.Core;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Store
{
	public class UnlockRoadHogsParts : TextDialog
	{
		public string Cost
		{
			set
			{
				enabledOkButtonText.text = value;
				disabledOkButtonText.text = value;
			}
		}

		protected override void OnEnable()
		{
			Singleton<KeyListener>.Instance.GrabFocus(this);
			KeyListener.keyReleased += HandleKeyReleased;
			EventManager.Send(new UIEvent(UIEvent.Type.OpenedPurchaseRoadHogsParts));
			EnableConfirmButton();
			TextDialog.s_dialogOpen = true;
		}

		protected override void OnDisable()
		{
			isOpened = false;
			if (Singleton<KeyListener>.Instance)
			{
				Singleton<KeyListener>.Instance.ReleaseFocus(this);
			}
			KeyListener.keyReleased -= HandleKeyReleased;
			EventManager.Send(new UIEvent(UIEvent.Type.ClosedPurchaseRoadHogsParts));
			TextDialog.s_dialogOpen = false;
		}

		public new void Open()
		{
			base.Open();
		}

		public new void Close()
		{
			base.Close();
		}

		public new void Confirm()
		{
			base.Confirm();
		}

		public new void OpenShop()
		{
			base.OpenShop();
		}

		[SerializeField]
		private TextMeshPro enabledOkButtonText;

		[SerializeField]
		private TextMeshPro disabledOkButtonText;
	}
}
