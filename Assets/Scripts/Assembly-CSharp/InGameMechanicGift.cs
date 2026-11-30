using UnityEngine;

public class InGameMechanicGift : WPFMonoBehaviour
{
	private void Awake()
	{
		if (Singleton<Localizer>.Instance.CurrentLocale == "ja-JP")
		{
			base.transform.FindChildRecursively("FreeGiftFrom").GetComponent<TextMesh>().characterSize = 0.8f;
		}
		UnmanagedSprite promo = base.GetComponentInChildren<UnmanagedSprite>();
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
		this.m_random = new System.Random();
	}

	private void SendClose()
	{
		EventManager.Send(new UIEvent(UIEvent.Type.CloseMechanicInfo));
	}

	private void OnEnable()
	{
		Singleton<KeyListener>.Instance.GrabFocus(this);
		KeyListener.keyReleased += this.HandleKeyListenerkeyReleased;
		if (WPFMonoBehaviour.levelManager.gameState != LevelManager.GameState.MechanicGiftScreen)
		{
			return;
		}
		this.superGlueButton.SetActive(false);
		this.turboChargeButton.SetActive(false);
		this.superMagnetButton.SetActive(false);
		if (!WPFMonoBehaviour.levelManager.m_SuperGlueAllowed && !WPFMonoBehaviour.levelManager.m_SuperMagnetAllowed && !WPFMonoBehaviour.levelManager.m_TurboChargeAllowed)
		{
			this.SendClose();
		}
		else
		{
			this.GiveGift();
		}
	}

	private void OnDisable()
	{
		KeyListener.keyReleased -= this.HandleKeyListenerkeyReleased;
		Singleton<KeyListener>.Instance.ReleaseFocus(this);
	}

	private void HandleKeyListenerkeyReleased(KeyCode obj)
	{
		if (obj == KeyCode.Escape)
		{
			this.SendClose();
		}
	}

	private void GiveGift()
	{
		int num = this.m_random.Next(0, 3);
		switch (num)
		{
			default:
				if (!WPFMonoBehaviour.levelManager.m_SuperGlueAllowed)
				{
					this.GiveGift();
				}
				else
				{
					this.superGlueButton.SetActive(true);
					GameProgress.AddSuperGlue(1);
				}
				break;
			case 1:
				if (!WPFMonoBehaviour.levelManager.m_TurboChargeAllowed)
				{
					this.GiveGift();
				}
				else
				{
					this.turboChargeButton.SetActive(true);
					GameProgress.AddTurboCharge(1);
				}
				break;
			case 2:
				if (!WPFMonoBehaviour.levelManager.m_SuperMagnetAllowed)
				{
					this.GiveGift();
				}
				else
				{
					this.superMagnetButton.SetActive(true);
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
