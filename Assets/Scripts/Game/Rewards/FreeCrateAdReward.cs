using System;
using RiseAndSwine.Core;
using RiseAndSwine.Saves;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class FreeCrateAdReward : WPFMonoBehaviour
	{
		private void Awake()
		{
			m_renderers = GetComponentsInChildren<Renderer>(true);
			m_colliders = GetComponentsInChildren<Collider>(true);
			Activate(false);
			if (Singleton<GameConfigurationManager>.Instance.HasData)
			{
				Initialize();
			}
			else
			{
				GameConfigurationManager instance = Singleton<GameConfigurationManager>.Instance;
				instance.OnHasData += new Action(Initialize);
			}
		}

		private void Initialize()
		{
			GameConfigurationManager instance = Singleton<GameConfigurationManager>.Instance;
			instance.OnHasData -= new Action(Initialize);
			string value = Singleton<GameConfigurationManager>.Instance.GetValue<string>("free_crate_ad_reward", "LootCrateType");
			try
			{
				m_reward = (LootCrateType)Enum.Parse(typeof(LootCrateType), value);
			}
			catch (ArgumentException)
			{
				m_reward = LootCrateType.Cardboard;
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
			if (m_currentCrateIcon != null)
			{
				Destroy(m_currentCrateIcon);
			}
			m_currentCrateIcon = LootCrateGraphicSpawner.CreateCrate(m_reward, m_cratePosition, Vector3.zero, Vector3.one, Quaternion.identity);
			LayerHelper.SetLayer(m_currentCrateIcon, gameObject.layer, true);
		}

		private void Activate(bool activate)
		{
			for (int i = 0; i < m_renderers.Length; i++)
			{
				if (m_renderers[i] != null)
				{
					m_renderers[i].enabled = activate;
				}
			}
			for (int j = 0; j < m_colliders.Length; j++)
			{
				if (m_colliders[j] != null)
				{
					m_colliders[j].enabled = activate;
				}
			}
			if (m_currentCrateIcon != null)
			{
				m_currentCrateIcon.SetActive(activate);
			}
		}

		public void ClaimFreeCrate()
		{
			if (GameProgress.IsFreeCrateCooldownActive())
			{
				return;
			}
			GameProgress.StartFreeCrateCooldown(FreeCrateAdReward.CooldownSeconds);
			LootCrate.SpawnLootCrateOpeningDialog(m_reward, 1, WPFMonoBehaviour.hudCamera, null, new LootCrate.AnalyticData("Advertisement", "0", LootCrate.AdWatched.NotApplicaple));
			Activate(false);
		}

		private const int CooldownSeconds = 14400;

		[FormerlySerializedAs("cratePosition")]
		[SerializeField]
		private Transform m_cratePosition;

		[SerializeField]
		private GameObject m_errorPopup;

		private Renderer[] m_renderers;

		private Collider[] m_colliders;

		private LootCrateType m_reward;

		private GameObject m_currentCrateIcon;
	}
}
