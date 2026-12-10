using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;

namespace RiseAndSwine.Ui
{
	public class ComplexVisibilityManager : Singleton<ComplexVisibilityManager>
	{
		private void Awake()
		{
			SetAsPersistant();
			EventManager.Connect(this, new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
			EventManager.Connect(this, new EventManager.OnEvent<LevelLoadedEvent>(OnLevelLoaded));
			EventManager.Connect(this, new EventManager.OnEvent<LoadLevelEvent>(OnLoadlevel));
			EventManager.Connect(this, new EventManager.OnEvent<UIEvent>(OnReceivedUIEvent));
			states = new Dictionary<Condition, bool>();
			for (int index = 0; index < Enum.GetNames(typeof(Condition)).Length; index++)
			{
				states.Add((Condition)index, false);
			}
			states[ComplexVisibilityManager.Condition.Always] = true;
			states[ComplexVisibilityManager.Condition.IsOdyssey] = Singleton<BuildCustomizationLoader>.instance.IsOdyssey;
			listeners = new Dictionary<IComplexVisibilityObject, bool>();
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
			EventManager.Disconnect(new EventManager.OnEvent<LevelLoadedEvent>(OnLevelLoaded));
			EventManager.Disconnect(new EventManager.OnEvent<LoadLevelEvent>(OnLoadlevel));
			EventManager.Disconnect(new EventManager.OnEvent<UIEvent>(OnReceivedUIEvent));
		}

		private void OnReceivedUIEvent(UIEvent data)
		{
			UIEvent.Type eventType = data.type;
			switch (eventType)
			{
				case UIEvent.Type.OpenedLootWheel:
					SwitchCondition(ComplexVisibilityManager.Condition.LootWheelOpen, true);
					break;
				case UIEvent.Type.ClosedLootWheel:
					SwitchCondition(ComplexVisibilityManager.Condition.LootWheelOpen, false);
					break;
				case UIEvent.Type.OpenedSnoutCoinShop:
					SwitchCondition(ComplexVisibilityManager.Condition.SnoutCoinShopOpen, true);
					break;
				case UIEvent.Type.ClosedSnoutCoinShop:
					SwitchCondition(ComplexVisibilityManager.Condition.SnoutCoinShopOpen, false);
					break;
				case UIEvent.Type.OpenedLootCrateDialog:
					SwitchCondition(ComplexVisibilityManager.Condition.LootCrateDialogOpen, true);
					break;
				case UIEvent.Type.ClosedLootCrateDialog:
					SwitchCondition(ComplexVisibilityManager.Condition.LootCrateDialogOpen, false);
					break;
				default:
					if (eventType != UIEvent.Type.OpenIapMenu)
					{
						if (eventType == UIEvent.Type.CloseIapMenu)
						{
							SwitchCondition(ComplexVisibilityManager.Condition.ShopOpen, false);
						}
					}
					else
					{
						SwitchCondition(ComplexVisibilityManager.Condition.ShopOpen, true);
					}
					break;
				case UIEvent.Type.OpenedMainMenuPromo:
					SwitchCondition(ComplexVisibilityManager.Condition.MainMenuPromo, true);
					break;
				case UIEvent.Type.ClosedMainMenuPromo:
					SwitchCondition(ComplexVisibilityManager.Condition.MainMenuPromo, false);
					break;
				case UIEvent.Type.OpenedPurchaseConfirmation:
					SwitchCondition(ComplexVisibilityManager.Condition.PurchaseProductConfirmation, true);
					break;
				case UIEvent.Type.ClosedPurchaseConfirmation:
					SwitchCondition(ComplexVisibilityManager.Condition.PurchaseProductConfirmation, false);
					break;
				case UIEvent.Type.OpenedNotificationPopup:
					SwitchCondition(ComplexVisibilityManager.Condition.NotificationPopupOpen, true);
					break;
				case UIEvent.Type.ClosedNotificationPopup:
					SwitchCondition(ComplexVisibilityManager.Condition.NotificationPopupOpen, false);
					break;
				case UIEvent.Type.ShopLockedScreen:
					SwitchCondition(ComplexVisibilityManager.Condition.ShopLockedScreen, true);
					break;
				case UIEvent.Type.ShopUnlockedScreen:
					SwitchCondition(ComplexVisibilityManager.Condition.ShopLockedScreen, false);
					break;
				case UIEvent.Type.OpenedCakeRaceUnlockedPopup:
					SwitchCondition(ComplexVisibilityManager.Condition.CakeRaceUnlockDialogOpen, true);
					break;
				case UIEvent.Type.ClosedCakeRaceUnlockedPopup:
					SwitchCondition(ComplexVisibilityManager.Condition.CakeRaceUnlockDialogOpen, false);
					break;
				case UIEvent.Type.OpenedDailyChallengeDialog:
					SwitchCondition(ComplexVisibilityManager.Condition.DailyChallengeDialogOpen, true);
					break;
				case UIEvent.Type.ClosedDailyChallengeDialog:
					SwitchCondition(ComplexVisibilityManager.Condition.DailyChallengeDialogOpen, false);
					break;
				case UIEvent.Type.OpenedWorkshopIntroduction:
					SwitchCondition(ComplexVisibilityManager.Condition.WorkshopIntroductionOpen, true);
					break;
				case UIEvent.Type.ClosedWorkshopIntroduction:
					SwitchCondition(ComplexVisibilityManager.Condition.WorkshopIntroductionOpen, false);
					break;
				case UIEvent.Type.OpenedPurchaseRoadHogsParts:
					SwitchCondition(ComplexVisibilityManager.Condition.PurchaseRoadHogsPartsOpen, true);
					break;
				case UIEvent.Type.ClosedPurchaseRoadHogsParts:
					SwitchCondition(ComplexVisibilityManager.Condition.PurchaseRoadHogsPartsOpen, false);
					break;
			}
		}

		private void OnLoadlevel(LoadLevelEvent data)
		{
			ChangeGeneralGameState(data.currentGameState, false);
		}

		private void OnLevelLoaded(LevelLoadedEvent data)
		{
			ChangeGeneralGameState(data.currentGameState, true);
		}

		private void ChangeGeneralGameState(GameManager.GameState state, bool newState)
		{
			switch (state)
			{
				case GameManager.GameState.MainMenu:
					SwitchCondition(ComplexVisibilityManager.Condition.InMainMenu, newState);
					break;
				case GameManager.GameState.EpisodeSelection:
					SwitchCondition(ComplexVisibilityManager.Condition.InEpisodeSelection, newState);
					break;
				case GameManager.GameState.LevelSelection:
					SwitchCondition(ComplexVisibilityManager.Condition.InLevelSelection, newState);
					break;
				case GameManager.GameState.Level:
					SwitchCondition(ComplexVisibilityManager.Condition.InLevel, newState);
					break;
				case GameManager.GameState.KingPigFeeding:
					SwitchCondition(ComplexVisibilityManager.Condition.InKingPigFeed, newState);
					break;
				case GameManager.GameState.WorkShop:
					SwitchCondition(ComplexVisibilityManager.Condition.InWorkshop, newState);
					break;
				case GameManager.GameState.CakeRaceMenu:
					SwitchCondition(ComplexVisibilityManager.Condition.InCakeRaceMenu, newState);
					break;
			}
		}

		private void OnGameStateChanged(GameStateChanged data)
		{
			ChangeLevelGameState(data.prevState, false);
			ChangeLevelGameState(data.state, true);
		}

		private void ChangeLevelGameState(LevelManager.GameState state, bool newState)
		{
			if (state != LevelManager.GameState.Completed)
			{
				if (state == LevelManager.GameState.CakeRaceCompleted)
				{
					SwitchCondition(ComplexVisibilityManager.Condition.CakeRaceCompleteScreen, newState);
				}
			}
			else
			{
				SwitchCondition(ComplexVisibilityManager.Condition.LevelCompleteScreen, newState);
			}
		}

		private void SwitchCondition(Condition condition, bool newState)
		{
			if (states[condition] != newState)
			{
				states[condition] = newState;
				Evaluate();
			}
		}

		public void Subscribe(IComplexVisibilityObject listener, bool currentState)
		{
			if (!listeners.ContainsKey(listener))
			{
				listeners.Add(listener, currentState);
			}
			Evaluate();
		}

		public void Unsubscribe(IComplexVisibilityObject listener)
		{
			if (listeners.ContainsKey(listener))
			{
				listeners.Remove(listener);
			}
		}

		public void StateChanged(IComplexVisibilityObject listener, bool newState)
		{
			if (listeners.ContainsKey(listener))
			{
				listeners[listener] = newState;
			}
		}

		private void Evaluate()
		{
			Action notification = null;
			foreach (KeyValuePair<IComplexVisibilityObject, bool> listenerState in listeners)
			{
				bool shouldShow = Evaluate(listenerState.Key.ShowConditions);
				bool shouldHide = Evaluate(listenerState.Key.HideConditions);
				bool visible = shouldShow && !shouldHide;
				if (listenerState.Value != visible)
				{
					IComplexVisibilityObject target = listenerState.Key;
					bool newState = visible;
					notification += new Action(() =>
					{
						listeners[target] = newState;
						target.OnStateChanged(newState);
					});
				}
			}
			if (notification != null)
			{
				notification();
			}
		}

		private bool Evaluate(List<Condition> conditions)
		{
			for (int index = 0; index < conditions.Count; index++)
			{
				if (states[conditions[index]])
				{
					return true;
				}
			}
			return false;
		}

		private Dictionary<Condition, bool> states;

		private Dictionary<IComplexVisibilityObject, bool> listeners;

		public enum Condition
		{
			Always,
			ShopOpen,
			SnoutCoinShopOpen,
			LootWheelOpen,
			LootCrateDialogOpen,
			InMainMenu,
			InEpisodeSelection,
			InLevelSelection,
			InWorkshop,
			InCakeRaceMenu,
			InKingPigFeed,
			InLevel,
			LevelCompleteScreen,
			CakeRaceCompleteScreen,
			MainMenuPromo,
			PurchaseProductConfirmation,
			NotificationPopupOpen,
			ShopLockedScreen,
			IsOdyssey,
			CakeRaceUnlockDialogOpen,
			DailyChallengeDialogOpen,
			WorkshopIntroductionOpen,
			PurchaseRoadHogsPartsOpen
		}
	}
}
