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
		private void Awake()
		{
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
				GameConfigurationManager instance = Singleton<GameConfigurationManager>.Instance;
				instance.OnHasData -= new Action(Initialize);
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
			int num = Mathf.Clamp(reward, 0, 200);
			ScrapButton.Instance.AddParticles(gameObject, num, 0f, (float)num);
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
			TextMeshPro component = okButton.GetComponent<TextMeshPro>();
			TextMeshLocale component2 = okButton.GetComponent<TextMeshLocale>();
			if (component == null || component2 == null)
			{
				return;
			}
			component2.RefreshTranslation(component.text);
			component2.enabled = false;
			component.text = string.Format(component.text, reward);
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
