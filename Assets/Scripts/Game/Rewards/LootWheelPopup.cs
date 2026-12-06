using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Menus;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	public class LootWheelPopup : TextDialog
	{
		public bool SpinButtonEnabled
		{
			get
			{
				return enabledSpinButton.activeSelf;
			}
			set
			{
				enabledSpinButton.SetActive(value);
				disabledSpinButton.SetActive(!value);
			}
		}

		public string SpinButtonText
		{
			set
			{
				TextMeshPro[] textMeshes = enabledSpinButton.transform.parent.GetComponentsInChildren<TextMeshPro>(true);
				for (int i = 0; i < textMeshes.Length; i++)
				{
					textMeshes[i].text = value;
					TextMeshSpriteIcons.EnsureSpriteIcon(textMeshes[i]);
				}
			}
		}

		public bool DoneButtonEnabled
		{
			get
			{
				return enabledDoneButton.activeSelf;
			}
			set
			{
				enabledDoneButton.SetActive(value);
				disabledDoneButton.SetActive(!value);
			}
		}

		public bool DoneButtonHidden
		{
			get
			{
				return enabledDoneButton.activeSelf && disabledDoneButton.activeSelf;
			}
			set
			{
				enabledDoneButton.SetActive(!value);
				disabledDoneButton.SetActive(!value);
			}
		}

		public new static bool DialogOpen
		{
			get
			{
				return !(LootWheelPopup.s_instance == null) && LootWheelPopup.s_instance.IsOpen;
			}
		}

		protected override void Awake()
		{
			base.Awake();
			if (LootWheelPopup.s_instance != null)
			{
				Destroy(gameObject);
				return;
			}
			rendererMaterials = new Dictionary<MeshRenderer, Material[]>();
			MeshRenderer[] renderers = enabledSpinButton.transform.parent.GetComponentsInChildren<MeshRenderer>(true);
			for (int i = 0; i < renderers.Length; i++)
			{
				rendererMaterials.Add(renderers[i], renderers[i].sharedMaterials);
			}
			EventManager.Connect(new EventManager.OnEvent<LevelUpEvent>(OnLevelUpEvent));
			DontDestroyOnLoad(this);
			LootWheelPopup.s_instance = this;
		}

		protected override void Start()
		{
			base.Start();
			Close();
		}

		protected override void OnEnable()
		{
			base.OnEnable();
			m_resourceBar = ResourceBar.Instance;
			m_scrapWasVisible = m_resourceBar.IsItemActive(ResourceBar.Item.Scrap);
			if (m_scrapWasVisible)
			{
				m_resourceBar.ShowItem(ResourceBar.Item.Scrap, false, true);
			}
			EventManager.Send(new UIEvent(UIEvent.Type.OpenedLootWheel));
		}

		protected override void OnDisable()
		{
			base.OnDisable();
			if (m_quitting)
			{
				return;
			}
			if (m_scrapWasVisible && m_resourceBar != null)
			{
				m_resourceBar.ShowItem(ResourceBar.Item.Scrap, true, true);
			}
			if (Singleton<GameManager>.IsInstantiated() && Singleton<GameConfigurationManager>.IsInstantiated())
			{
				EventManager.Send(new UIEvent(UIEvent.Type.ClosedLootWheel));
			}
		}

		private void OnApplicationQuit()
		{
			m_quitting = true;
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<LevelUpEvent>(OnLevelUpEvent));
		}

		private void OnLevelUpEvent(LevelUpEvent data)
		{
			Open();
		}

		public override void Open()
		{
			const float popupDepthFromHudCamera = 6f;
			base.Open();
			transform.position = WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * popupDepthFromHudCamera;
			lootWheel.ForceReInit();
			Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.jokerLevelUnlocked);
		}

		public void RefreshSpinButtonTranslation()
		{
			TextMeshLocale[] locales = enabledSpinButton.transform.parent.GetComponentsInChildren<TextMeshLocale>(true);
			for (int i = 0; i < locales.Length; i++)
			{
				locales[i].RefreshTranslation(null);
			}
		}

		public void ResetSpinButtonTextMaterials()
		{
			if (rendererMaterials == null)
			{
				return;
			}
			foreach (KeyValuePair<MeshRenderer, Material[]> keyValuePair in rendererMaterials)
			{
				keyValuePair.Key.sharedMaterials = keyValuePair.Value;
			}
		}

		private static LootWheelPopup s_instance;

		private Dictionary<MeshRenderer, Material[]> rendererMaterials;

		[SerializeField]
		private LootWheel lootWheel;

		[SerializeField]
		private GameObject enabledDoneButton;

		[SerializeField]
		private GameObject disabledDoneButton;

		[SerializeField]
		private GameObject enabledSpinButton;

		[SerializeField]
		private GameObject disabledSpinButton;

		private ResourceBar m_resourceBar;

		private bool m_scrapWasVisible;

		private bool m_quitting;
	}
}
