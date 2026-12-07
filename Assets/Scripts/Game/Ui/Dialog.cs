using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class Dialog : MonoBehaviour
	{
		public event OnClose onClose;

		public event OnOpen onOpen;

		public void Open()
		{
			gameObject.SetActive(true);
			if (onOpen != null)
			{
				onOpen();
			}
		}

		public void Close()
		{
			gameObject.SetActive(false);
			if (onClose != null)
			{
				onClose();
			}
		}

		private void OnEnable()
		{
			Singleton<GuiManager>.Instance.GrabPointer(this);
			Singleton<KeyListener>.Instance.GrabFocus(this);
			KeyListener.keyReleased += HandleKeyReleased;
		}

		private void OnDisable()
		{
			Singleton<GuiManager>.Instance.ReleasePointer(this);
			Singleton<KeyListener>.Instance.ReleaseFocus(this);
			KeyListener.keyReleased -= HandleKeyReleased;
		}

		private void HandleKeyReleased(KeyCode obj)
		{
			if (obj == KeyCode.Escape)
			{
				Close();
			}
		}

		public delegate void OnClose();

		public delegate void OnOpen();
	}
}
