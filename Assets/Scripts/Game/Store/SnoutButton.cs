using System;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Messages;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Store
{
	public class SnoutButton : SoftCurrencyButton, IShowButtonReceiver
	{
		public static SnoutButton Instance
		{
			get
			{
				return SnoutButton.instance;
			}
		}

		protected override void ButtonAwake()
		{
			SnoutButton.instance = this;
		}

		protected override void ButtonEnabled()
		{
			ShopManager.onPurchaseSucceeded += OnPurchase;
		}

		protected override void ButtonDisabled()
		{
			ShopManager.onPurchaseSucceeded -= OnPurchase;
		}

		protected override int GetCurrencyCount()
		{
			return GameProgress.SnoutCoinCount();
		}

		public override AudioSource[] GetHitSounds()
		{
			return WPFMonoBehaviour.gameData.commonAudioCollection.snoutCoinHit;
		}

		public override AudioSource[] GetFlySounds()
		{
			return WPFMonoBehaviour.gameData.commonAudioCollection.snoutCoinFly;
		}

		protected override AudioSource GetLoopSound()
		{
			return null;
		}

		protected override void OnUpdate()
		{
		}

		private void OnPurchase(ShopProduct type)
		{
			UpdateAmount(false);
			if (!Singleton<ShopManager>.Instance.SnoutCoinPurchasable(type))
			{
				PlayPurchaseSound();
			}
		}

		private void PlayPurchaseSound()
		{
			if (WPFMonoBehaviour.gameData == null || WPFMonoBehaviour.gameData.commonAudioCollection.snoutCoinPurchase == null)
			{
				return;
			}
			Singleton<AudioManager>.Instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.snoutCoinPurchase);
		}

		public override void AddParticles(GameObject target, int amount, float delay = 0f, float burstRate = 0f, System.Random random = null)
		{
			if (Singleton<BuildCustomizationLoader>.Instance.IsOdyssey)
			{
				return;
			}
			base.AddParticles(target, amount, delay, burstRate, random);
		}

		public override void ShowButton(bool show = true)
		{
			ResourceBar.Instance.ShowItem(ResourceBar.Item.SnoutCoin, !Singleton<BuildCustomizationLoader>.Instance.IsOdyssey && show, true);
		}

		public void OnShowButton(GameObject sender)
		{
			UpdateAmount(true);
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			SnoutButton.instance = null;
		}

		protected static SnoutButton instance;
	}
}
