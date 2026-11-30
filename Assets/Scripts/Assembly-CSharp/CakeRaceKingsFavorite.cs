using System;
using System.Collections.Generic;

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
			PlayFabManager instance = Singleton<PlayFabManager>.Instance;
			instance.OnLogin = (Action<string, string>)Delegate.Combine(instance.OnLogin, new Action<string, string>(OnPlayFabLogin));
		}
		base.SetAsPersistant();
	}

	private void OnPlayFabLogin(string playfabId, string facebookbId)
	{
		FetchRandomSeed();
	}

	private void UpdateRandomPart(int newSeed)
	{
		randomSeed = newSeed;
		var random = new GameplayRandom(randomSeed);
		BasePart.PartTier partTier = (BasePart.PartTier)random.Range(0, 4);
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
		if (isFetchingSeed)
		{
			return;
		}
		isFetchingSeed = true;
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
		isFetchingSeed = false;
	}

	private void OnSeedFetchError(string error)
	{
		isFetchingSeed = false;
	}

	public void ClearCurrentFavorite()
	{
		CurrentFavorite = null;
		FetchRandomSeed();
	}

	private const string RANDOM_SEED_KEY = "kings_favorite_random_seed";

	public Action OnPartAcquired;

	private bool isFetchingSeed;

	private int randomSeed;
}
