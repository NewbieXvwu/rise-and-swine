using System;
using UnityEngine;

public class FreeCrateAdReward : WPFMonoBehaviour
{
	private void Awake()
	{
		renderers = base.GetComponentsInChildren<Renderer>(true);
		colliders = base.GetComponentsInChildren<Collider>(true);
		Activate(false);
		if (Singleton<GameConfigurationManager>.Instance.HasData)
		{
			Initialize();
		}
		else
		{
			GameConfigurationManager instance = Singleton<GameConfigurationManager>.Instance;
			instance.OnHasData = (Action)Delegate.Combine(instance.OnHasData, new Action(Initialize));
		}
	}

	private void Initialize()
	{
		GameConfigurationManager instance = Singleton<GameConfigurationManager>.Instance;
		instance.OnHasData = (Action)Delegate.Remove(instance.OnHasData, new Action(Initialize));
		string value = Singleton<GameConfigurationManager>.Instance.GetValue<string>("free_crate_ad_reward", "LootCrateType");
		try
		{
			reward = (LootCrateType)Enum.Parse(typeof(LootCrateType), value);
		}
		catch (ArgumentException)
		{
			reward = LootCrateType.Cardboard;
		}
		if (GameProgress.IsFreeCrateCooldownActive())
		{
			Activate(false);
			return;
		}
		CreateCrateIcon();
		Activate(true);
	}

	private void CreateCrateIcon()
	{
		if (currentCrateIcon != null)
		{
			UnityEngine.Object.Destroy(currentCrateIcon);
		}
		currentCrateIcon = LootCrateGraphicSpawner.CreateCrate(reward, cratePosition, Vector3.zero, Vector3.one, Quaternion.identity);
		LayerHelper.SetLayer(currentCrateIcon, base.gameObject.layer, true);
	}

	private void Activate(bool activate)
	{
		for (int i = 0; i < renderers.Length; i++)
		{
			if (renderers[i] != null)
			{
				renderers[i].enabled = activate;
			}
		}
		for (int j = 0; j < colliders.Length; j++)
		{
			if (colliders[j] != null)
			{
				colliders[j].enabled = activate;
			}
		}
		if (currentCrateIcon != null)
		{
			currentCrateIcon.SetActive(activate);
		}
	}

	public void ClaimFreeCrate()
	{
		if (GameProgress.IsFreeCrateCooldownActive())
		{
			return;
		}
		GameProgress.StartFreeCrateCooldown(FreeCrateAdReward.CooldownSeconds);
		LootCrate.SpawnLootCrateOpeningDialog(reward, 1, WPFMonoBehaviour.hudCamera, null, new LootCrate.AnalyticData("Advertisement", "0", LootCrate.AdWatched.NotApplicaple));
		Activate(false);
	}

	private const string CRATE_CONFIG_NAME = "free_crate_ad_reward";

	private const string CRATE_TYPE = "LootCrateType";

	private const int CooldownSeconds = 14400;

	[SerializeField]
	private Transform cratePosition;

	[SerializeField]
	private GameObject m_errorPopup;

	private Renderer[] renderers;

	private Collider[] colliders;

	private LootCrateType reward;

	private GameObject currentCrateIcon;
}
