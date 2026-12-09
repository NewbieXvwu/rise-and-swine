using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;
using GridLayout = RiseAndSwine.Ui.GridLayout;

namespace RiseAndSwine.Rewards
{
	public class ExtraCoinsRewardButton : MonoBehaviour
	{
		// The reward when the game configuration does not set one.
		private const int DefaultRewardAmount = 50;

		private void Awake()
		{
			rewardAmount = DefaultRewardAmount;
			if (Singleton<GameConfigurationManager>.IsInstantiated() && Singleton<GameConfigurationManager>.Instance.HasData)
			{
				rewardAmount = Singleton<GameConfigurationManager>.Instance.GetValue<int>("extra_coins_video", "coin_reward");
			}
			if (labels != null && labels.Length > 0)
			{
				string text = string.Format(stringFormat, rewardAmount);
				TextMeshHelper.UpdateTextMeshes(labels, text, false);
			}
		}

		private void OnEnable()
		{
			// The button is a limited freebie, so it simply stays hidden until its
			// cooldown has passed instead of showing an ad error.
			if (rewardAmount <= 0 || GameProgress.IsExtraCoinsCooldownActive())
			{
				gameObject.SetActive(false);
				return;
			}
			SetStatus(ExtraCoinsRewardButton.Status.Initialized);
		}

		public void OnPress()
		{
			if (rewardAmount <= 0 || GameProgress.IsExtraCoinsCooldownActive())
			{
				return;
			}
			GameProgress.StartExtraCoinsCooldown(ExtraCoinsRewardButton.CooldownSeconds);
			GameProgress.AddSnoutCoins(rewardAmount);
			SnoutButton.Instance.AddParticles(gameObject, rewardAmount, 1f / (float)rewardAmount, 0f, m_particleRandom);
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
						loadSpinner.SetActive(true);
						errorContent.SetActive(false);
						buttonContent.SetActive(false);
					}
				}
				else
				{
					loadSpinner.SetActive(false);
					errorContent.SetActive(false);
					buttonContent.SetActive(true);
				}
			}
			else
			{
				loadSpinner.SetActive(false);
				errorContent.SetActive(true);
				buttonContent.SetActive(false);
			}
			status = newStatus;
		}

		private const int CooldownSeconds = 1800;

		[SerializeField]
		private TextMeshPro[] labels;

		[SerializeField]
		private string stringFormat = "{0}";

		[SerializeField]
		private GameObject loadSpinner;

		[SerializeField]
		private GameObject errorContent;

		[SerializeField]
		private GameObject buttonContent;

		private int rewardAmount;

		// Cosmetic only: keeps this burst off UnityEngine.Random, whose sequence the
		// next contraption seed shares.
		private readonly System.Random m_particleRandom = new System.Random();

		private Status status;

		public enum Status
		{
			Uninitialized,
			Initialized,
			Error
		}
	}
}
