using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Ui;

namespace RiseAndSwine.CakeRace
{
	/// <summary>The dialog that tells the player the cake race is unlocked and can take them there.</summary>
	public class CakeRaceUnlockedDialog : TextDialog
	{
		protected override void Awake()
		{
			base.Awake();
			onClose += HandleClosed;
			m_try = false;
			ResourceBar.Instance.ShowItem(ResourceBar.Item.PlayerProgress, true, false);
		}

		protected override void OnEnable()
		{
			base.OnEnable();
			EventManager.Send(new UIEvent(UIEvent.Type.OpenedCakeRaceUnlockedPopup));
		}

		protected override void OnDisable()
		{
			base.OnDisable();
			EventManager.Send(new UIEvent(UIEvent.Type.ClosedCakeRaceUnlockedPopup));
		}

		private void OnDestroy()
		{
			onClose -= HandleClosed;
		}

		public void TryNow()
		{
			m_try = true;
			Close();
		}

		public new void Close()
		{
			if (m_try)
			{
				ForceCakeRace();
			}
			else
			{
				UnlockCakeRace();
			}
			base.Close();
		}

		private void ForceCakeRace()
		{
			MainMenu mainMenu = FindAnyObjectByType<MainMenu>();
			if (Singleton<GameManager>.Instance.GetGameState() == GameManager.GameState.MainMenu && mainMenu != null)
			{
				mainMenu.ForceCakeRaceButton();
			}
			else
			{
				Singleton<GameManager>.Instance.LoadMainMenu(true);
			}
		}

		private void UnlockCakeRace()
		{
			MainMenu mainMenu = FindAnyObjectByType<MainMenu>();
			if (Singleton<GameManager>.Instance.GetGameState() == GameManager.GameState.MainMenu && mainMenu != null)
			{
				mainMenu.UnlockCakeRaceButton();
			}
		}

		private void HandleClosed()
		{
			Destroy(gameObject);
		}

		private bool m_try;
	}
}
