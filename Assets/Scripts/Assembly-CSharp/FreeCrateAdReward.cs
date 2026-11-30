using System;
using UnityEngine;

public class FreeCrateAdReward : WPFMonoBehaviour
{
	private void Awake()
	{
		this.renderers = base.GetComponentsInChildren<Renderer>(true);
		this.colliders = base.GetComponentsInChildren<Collider>(true);
		this.Activate(false);
		if (Singleton<GameConfigurationManager>.Instance.HasData)
		{
			this.Initialize();
		}
		else
		{
			GameConfigurationManager instance = Singleton<GameConfigurationManager>.Instance;
			instance.OnHasData = (Action)Delegate.Combine(instance.OnHasData, new Action(this.Initialize));
		}
	}

	private void Initialize()
	{
		GameConfigurationManager instance = Singleton<GameConfigurationManager>.Instance;
		instance.OnHasData = (Action)Delegate.Remove(instance.OnHasData, new Action(this.Initialize));
		string value = Singleton<GameConfigurationManager>.Instance.GetValue<string>("free_crate_ad_reward", "LootCrateType");
		try
		{
			this.reward = (LootCrateType)Enum.Parse(typeof(LootCrateType), value);
		}
		catch (ArgumentException)
		{
			this.reward = LootCrateType.Cardboard;
		}
		if (GameProgress.IsFreeCrateCooldownActive())
		{
			this.Activate(false);
			return;
		}
		this.CreateCrateIcon();
		this.Activate(true);
	}

	private void CreateCrateIcon()
	{
		if (this.currentCrateIcon != null)
		{
			UnityEngine.Object.Destroy(this.currentCrateIcon);
		}
		this.currentCrateIcon = LootCrateGraphicSpawner.CreateCrate(this.reward, this.cratePosition, Vector3.zero, Vector3.one, Quaternion.identity);
		LayerHelper.SetLayer(this.currentCrateIcon, base.gameObject.layer, true);
	}

	private void Activate(bool activate)
	{
		for (int i = 0; i < this.renderers.Length; i++)
		{
			if (this.renderers[i] != null)
			{
				this.renderers[i].enabled = activate;
			}
		}
		for (int j = 0; j < this.colliders.Length; j++)
		{
			if (this.colliders[j] != null)
			{
				this.colliders[j].enabled = activate;
			}
		}
		if (this.currentCrateIcon != null)
		{
			this.currentCrateIcon.SetActive(activate);
		}
	}

	public void ClaimFreeCrate()
	{
		if (GameProgress.IsFreeCrateCooldownActive())
		{
			return;
		}
		GameProgress.StartFreeCrateCooldown(FreeCrateAdReward.CooldownSeconds);
		LootCrate.SpawnLootCrateOpeningDialog(this.reward, 1, WPFMonoBehaviour.hudCamera, null, new LootCrate.AnalyticData("Advertisement", "0", LootCrate.AdWatched.NotApplicaple));
		this.Activate(false);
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
