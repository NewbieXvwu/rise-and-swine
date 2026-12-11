using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Online;
using RiseAndSwine.Parts;
using RiseAndSwine.Store;

namespace RiseAndSwine.CakeRace
{
	public class CakeRaceKingsFavorite : Singleton<CakeRaceKingsFavorite>
	{
		public BasePart CurrentFavorite { get; private set; }

		private void Start()
		{
			if (Singleton<PlayFabManager>.Instance.Initialized)
			{
				FetchRandomSeed();
			}
			else
			{
				PlayFabManager playFabManager = Singleton<PlayFabManager>.Instance;
				playFabManager.OnLogin += new Action<string, string>(OnPlayFabLogin);
			}
			SetAsPersistant();
		}

		private void OnPlayFabLogin(string playfabId, string facebookbId)
		{
			FetchRandomSeed();
		}

		private void UpdateRandomPart(int newSeed)
		{
			m_randomSeed = newSeed;
			var random = new GameplayRandom(m_randomSeed);
			BasePart.PartTier partTier = (BasePart.PartTier)random.Range(0, (int)BasePart.PartTier.Legendary);
			List<BasePart> allTierParts = CustomizationManager.GetAllTierParts(partTier, (partTier != BasePart.PartTier.Regular) ? CustomizationManager.PartFlags.Craftable : CustomizationManager.PartFlags.None);
			if (allTierParts.Count > 0)
			{
				int index = random.Range(0, allTierParts.Count);
				CurrentFavorite = allTierParts[index];
			}
			if (OnPartAcquired != null)
			{
				OnPartAcquired();
			}
		}

		private void FetchRandomSeed()
		{
			if (m_isFetchingSeed)
			{
				return;
			}
			m_isFetchingSeed = true;
			Singleton<PlayFabManager>.Instance.GetTitleData(new List<string>
			{
				"kings_favorite_random_seed"
			}, new Action<PlayFabRest.TitleDataResult>(OnSeedFetched), new Action<string>(OnSeedFetchError));
		}

		private void OnSeedFetched(PlayFabRest.TitleDataResult result)
		{
			int newSeed;
			if (result != null && result.Data != null && result.Data.ContainsKey("kings_favorite_random_seed") && int.TryParse(result.Data["kings_favorite_random_seed"], out newSeed))
			{
				UpdateRandomPart(newSeed);
			}
			m_isFetchingSeed = false;
		}

		private void OnSeedFetchError(string error)
		{
			m_isFetchingSeed = false;
		}

		public void ClearCurrentFavorite()
		{
			CurrentFavorite = null;
			FetchRandomSeed();
		}

		public Action OnPartAcquired { get; set; }

		private bool m_isFetchingSeed;

		private int m_randomSeed;
	}
}
