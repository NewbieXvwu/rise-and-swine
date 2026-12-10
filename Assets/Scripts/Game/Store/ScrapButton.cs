using System;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Store
{
	public class ScrapButton : SoftCurrencyButton
	{
		public static ScrapButton Instance
		{
			get
			{
				return ScrapButton.instance;
			}
		}

		protected override void ButtonAwake()
		{
			ScrapButton.instance = this;
			if (!Singleton<BuildCustomizationLoader>.Instance.IsOdyssey)
			{
				if (Singleton<DoubleRewardManager>.Instance.HasDoubleReward)
				{
					OnGainedDoubleReward();
				}
				else
				{
					OnDoubleRewardEnded();
				}
			}
		}

		protected override void OnDestroy()
		{
			if (Singleton<DoubleRewardManager>.IsInstantiated())
			{
				DoubleRewardManager doubleRewardManager = Singleton<DoubleRewardManager>.Instance;
				doubleRewardManager.OnRewardClaimed -= new Action(OnGainedDoubleReward);
			}
			// The base leaves PlayerChangedEvent; this method used to hide it, so a
			// destroyed scrap button stayed subscribed. It runs after this class's
			// own cleanup, which keeps running first as before; the two touch
			// different events, so their order does not matter.
			base.OnDestroy();
		}

		protected override void ButtonEnabled()
		{
			EventManager.Connect(new EventManager.OnEvent<WorkshopMenu.CraftingMachineEvent>(OnCraftingMachineEvent));
			UpdateCount(GameProgress.GetInt(ProgressKeys.MachineScrapAmount, 0, GameProgress.Location.Local, null));
			UpdateAmount(true);
		}

		protected override void ButtonDisabled()
		{
			EventManager.Disconnect(new EventManager.OnEvent<WorkshopMenu.CraftingMachineEvent>(OnCraftingMachineEvent));
		}

		protected override int GetCurrencyCount()
		{
			return GameProgress.ScrapCount() - m_scrapCountInsideMachine;
		}

		public override AudioSource[] GetHitSounds()
		{
			return WPFMonoBehaviour.gameData.commonAudioCollection.nutHit;
		}

		public override AudioSource[] GetFlySounds()
		{
			return WPFMonoBehaviour.gameData.commonAudioCollection.nutFly;
		}

		protected override AudioSource GetLoopSound()
		{
			return null;
		}

		protected override void OnUpdate()
		{
		}

		private void OnCraftingMachineEvent(WorkshopMenu.CraftingMachineEvent data)
		{
			WorkshopMenu.CraftingMachineAction action = data.action;
			if (action == WorkshopMenu.CraftingMachineAction.RemoveScrap || action == WorkshopMenu.CraftingMachineAction.AddScrap || action == WorkshopMenu.CraftingMachineAction.ResetScrap)
			{
				UpdateCount(data.scrapAmountInMachine);
			}
		}

		private void UpdateCount(int insideMachineAmount)
		{
			m_scrapCountInsideMachine = insideMachineAmount;
			UpdateAmount(false);
		}

		public void OpenWorkshop()
		{
		}

		private void OnDoubleRewardEnded()
		{
			DoubleRewardManager doubleRewardManager = Singleton<DoubleRewardManager>.Instance;
			doubleRewardManager.OnRewardClaimed += new Action(OnGainedDoubleReward);
		}

		private void OnGainedDoubleReward()
		{
			DoubleRewardManager doubleRewardManager = Singleton<DoubleRewardManager>.Instance;
			doubleRewardManager.OnRewardClaimed -= new Action(OnGainedDoubleReward);
		}

		[FormerlySerializedAs("doubleRewardedPosition")]
		[SerializeField]
		private float m_doubleRewardedPosition;

		[FormerlySerializedAs("regularPosition")]
		[SerializeField]
		private float m_regularPosition;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			ScrapButton.instance = null;
		}

		protected static ScrapButton instance;

		private int m_scrapCountInsideMachine;
	}
}
