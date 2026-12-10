using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;
using GridLayout = RiseAndSwine.Ui.GridLayout;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class ExtraCoinsRewardButton : MonoBehaviour
	{
		// The reward when the game configuration does not set one.
		private const int DefaultRewardAmount = 50;

		private void Awake()
		{
			m_rewardAmount = DefaultRewardAmount;
			if (Singleton<GameConfigurationManager>.IsInstantiated() && Singleton<GameConfigurationManager>.Instance.HasData)
			{
				m_rewardAmount = Singleton<GameConfigurationManager>.Instance.GetValue<int>("extra_coins_video", "coin_reward");
			}
			if (m_labels != null && m_labels.Length > 0)
			{
				string text = string.Format(m_stringFormat, m_rewardAmount);
				TextMeshHelper.UpdateTextMeshes(m_labels, text, false);
			}
		}

		private void OnEnable()
		{
			// The button is a limited freebie, so it simply stays hidden until its
			// cooldown has passed instead of showing an ad error.
			if (m_rewardAmount <= 0 || GameProgress.IsExtraCoinsCooldownActive())
			{
				gameObject.SetActive(false);
				return;
			}
			SetStatus(ExtraCoinsRewardButton.Status.Initialized);
		}

		public void OnPress()
		{
			if (m_rewardAmount <= 0 || GameProgress.IsExtraCoinsCooldownActive())
			{
				return;
			}
			GameProgress.StartExtraCoinsCooldown(ExtraCoinsRewardButton.CooldownSeconds);
			GameProgress.AddSnoutCoins(m_rewardAmount);
			SnoutButton.Instance.AddParticles(gameObject, m_rewardAmount, 1f / (float)m_rewardAmount, 0f, m_particleRandom);
			gameObject.SetActive(false);
			GridLayout component = transform.parent.GetComponent<GridLayout>();
			if (component != null)
			{
				component.UpdateLayout();
			}
		}

		public void SetStatus(Status newStatus)
		{
			if (newStatus != ExtraCoinsRewardButton.Status.Error)
			{
				if (newStatus != ExtraCoinsRewardButton.Status.Initialized)
				{
					if (newStatus == ExtraCoinsRewardButton.Status.Uninitialized)
					{
						m_loadSpinner.SetActive(true);
						m_errorContent.SetActive(false);
						m_buttonContent.SetActive(false);
					}
				}
				else
				{
					m_loadSpinner.SetActive(false);
					m_errorContent.SetActive(false);
					m_buttonContent.SetActive(true);
				}
			}
			else
			{
				m_loadSpinner.SetActive(false);
				m_errorContent.SetActive(true);
				m_buttonContent.SetActive(false);
			}
			m_status = newStatus;
		}

		private const int CooldownSeconds = 1800;

		[FormerlySerializedAs("labels")]
		[SerializeField]
		private TextMeshPro[] m_labels;

		[FormerlySerializedAs("stringFormat")]
		[SerializeField]
		private string m_stringFormat = "{0}";

		[FormerlySerializedAs("loadSpinner")]
		[SerializeField]
		private GameObject m_loadSpinner;

		[FormerlySerializedAs("errorContent")]
		[SerializeField]
		private GameObject m_errorContent;

		[FormerlySerializedAs("buttonContent")]
		[SerializeField]
		private GameObject m_buttonContent;

		private int m_rewardAmount;

		// Cosmetic only: keeps this burst off UnityEngine.Random, whose sequence the
		// next contraption seed shares.
		private readonly System.Random m_particleRandom = new System.Random();

		private Status m_status;

		public enum Status
		{
			Uninitialized,
			Initialized,
			Error
		}
	}
}
