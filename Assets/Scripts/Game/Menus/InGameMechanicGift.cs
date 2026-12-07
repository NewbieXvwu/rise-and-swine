using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Localization;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class InGameMechanicGift : WPFMonoBehaviour
	{
		private void Awake()
		{
			if (Singleton<Localizer>.Instance.CurrentLocale == "ja-JP")
			{
				transform.FindChildRecursively("FreeGiftFrom").GetComponent<TextMeshPro>().fontSize = WorldText.FontSize(0.8f);
			}
			UnmanagedSprite promo = GetComponentInChildren<UnmanagedSprite>();
			if (promo != null)
			{
				// There is no branded promo artwork to show any more; the gift is
				// simply a free power-up from the mechanic.
				Renderer renderer = promo.GetComponent<Renderer>();
				if (renderer != null)
				{
					renderer.enabled = false;
				}
			}
			m_random = new System.Random();
		}

		private void SendClose()
		{
			EventManager.Send(new UIEvent(UIEvent.Type.CloseMechanicInfo));
		}

		private void OnEnable()
		{
			Singleton<KeyListener>.Instance.GrabFocus(this);
			KeyListener.keyReleased += HandleKeyListenerkeyReleased;
			if (WPFMonoBehaviour.levelManager.gameState != LevelManager.GameState.MechanicGiftScreen)
			{
				return;
			}
			superGlueButton.SetActive(false);
			turboChargeButton.SetActive(false);
			superMagnetButton.SetActive(false);
			if (!WPFMonoBehaviour.levelManager.LevelAllowsSuperGlue && !WPFMonoBehaviour.levelManager.LevelAllowsSuperMagnet && !WPFMonoBehaviour.levelManager.LevelAllowsTurboCharge)
			{
				SendClose();
			}
			else
			{
				GiveGift();
			}
		}

		private void OnDisable()
		{
			KeyListener.keyReleased -= HandleKeyListenerkeyReleased;
			Singleton<KeyListener>.Instance.ReleaseFocus(this);
		}

		private void HandleKeyListenerkeyReleased(KeyCode obj)
		{
			if (obj == KeyCode.Escape)
			{
				SendClose();
			}
		}

		private void GiveGift()
		{
			int giftChoice = m_random.Next(0, 3);
			switch (giftChoice)
			{
				default:
					if (!WPFMonoBehaviour.levelManager.LevelAllowsSuperGlue)
					{
						GiveGift();
					}
					else
					{
						superGlueButton.SetActive(true);
						GameProgress.AddSuperGlue(1);
					}
					break;
				case 1:
					if (!WPFMonoBehaviour.levelManager.LevelAllowsTurboCharge)
					{
						GiveGift();
					}
					else
					{
						turboChargeButton.SetActive(true);
						GameProgress.AddTurboCharge(1);
					}
					break;
				case 2:
					if (!WPFMonoBehaviour.levelManager.LevelAllowsSuperMagnet)
					{
						GiveGift();
					}
					else
					{
						superMagnetButton.SetActive(true);
						GameProgress.AddSuperMagnet(1);
					}
					break;
			}
		}

		private System.Random m_random;

		public GameObject superGlueButton;

		public GameObject turboChargeButton;

		public GameObject superMagnetButton;
	}
}
