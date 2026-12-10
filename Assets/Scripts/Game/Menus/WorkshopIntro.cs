using System;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Presentation;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class WorkshopIntro : MonoBehaviour
	{
		// At most this much scrap flies to the scrap counter as particles.
		private const int MaxScrapParticles = 200;

		private void Awake()
		{
			if (Singleton<GameConfigurationManager>.Instance.HasData)
			{
				Initialize();
			}
			else
			{
				GameConfigurationManager configuration = Singleton<GameConfigurationManager>.Instance;
				configuration.OnHasData += new Action(Initialize);
			}
		}

		private void Start()
		{
			ChangeButtonText();
		}

		private void OnEnable()
		{
			BackgroundMask.Show(true, this, "Popup", transform, Vector3.forward, false);
			EventManager.Send(new UIEvent(UIEvent.Type.OpenedWorkshopIntroduction));
		}

		private void OnDisable()
		{
			BackgroundMask.Show(false, this, string.Empty, null, default(Vector3), false);
			EventManager.Send(new UIEvent(UIEvent.Type.ClosedWorkshopIntroduction));
		}

		private void OnDestroy()
		{
			if (Singleton<GameConfigurationManager>.IsInstantiated())
			{
				GameConfigurationManager configuration = Singleton<GameConfigurationManager>.Instance;
				configuration.OnHasData -= new Action(Initialize);
			}
		}

		private void Initialize()
		{
			GetComponent<TextDialog>().onClose += OnPressOk;
			reward = Singleton<GameConfigurationManager>.Instance.GetValue<int>("part_crafting_prices", "Common");
		}

		private void OnPressOk()
		{
			GetComponent<TextDialog>().onClose -= OnPressOk;
			int scrapReward = Mathf.Clamp(reward, 0, MaxScrapParticles);
			ScrapButton.Instance.AddParticles(gameObject, scrapReward, 0f, (float)scrapReward);
			GameProgress.AddScrap(reward);
			if (WorkshopIntro.OnPressedOk != null)
			{
				WorkshopIntro.OnPressedOk();
			}
		}

		private void ChangeButtonText()
		{
			if (okButton == null)
			{
				return;
			}
			TextMeshPro buttonLabel = okButton.GetComponent<TextMeshPro>();
			TextMeshLocale buttonTextLocale = okButton.GetComponent<TextMeshLocale>();
			if (buttonLabel == null || buttonTextLocale == null)
			{
				return;
			}
			buttonTextLocale.RefreshTranslation(buttonLabel.text);
			buttonTextLocale.enabled = false;
			buttonLabel.text = string.Format(buttonLabel.text, reward);
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			WorkshopIntro.OnPressedOk = null;
		}

		public static Action OnPressedOk;

		[SerializeField]
		private GameObject okButton;

		private int reward;
	}
}
