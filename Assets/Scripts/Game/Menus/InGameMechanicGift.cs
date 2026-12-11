using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Localization;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Menus
{
	public class InGameMechanicGift : WPFMonoBehaviour
	{
		// Japanese needs a smaller font on the promo label; the gift is one of
		// three power-ups.
		private const float JapaneseFontScale = 0.8f;
		private const int GiftChoiceCount = 3;

		private void Awake()
		{
			if (Singleton<Localizer>.Instance.CurrentLocale == "ja-JP")
			{
				transform.FindChildRecursively("FreeGiftFrom").GetComponent<TextMeshPro>().fontSize = WorldText.FontSize(JapaneseFontScale);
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
			m_superGlueButton.SetActive(false);
			m_turboChargeButton.SetActive(false);
			m_superMagnetButton.SetActive(false);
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
			int giftChoice = m_random.Next(0, GiftChoiceCount);
			switch (giftChoice)
			{
				default:
					if (!WPFMonoBehaviour.levelManager.LevelAllowsSuperGlue)
					{
						GiveGift();
					}
					else
					{
						m_superGlueButton.SetActive(true);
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
						m_turboChargeButton.SetActive(true);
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
						m_superMagnetButton.SetActive(true);
						GameProgress.AddSuperMagnet(1);
					}
					break;
			}
		}

		private System.Random m_random;

		[FormerlySerializedAs("superGlueButton")]
		[SerializeField]
		private GameObject m_superGlueButton;

		[FormerlySerializedAs("turboChargeButton")]
		[SerializeField]
		private GameObject m_turboChargeButton;

		[FormerlySerializedAs("superMagnetButton")]
		[SerializeField]
		private GameObject m_superMagnetButton;
	}
}
