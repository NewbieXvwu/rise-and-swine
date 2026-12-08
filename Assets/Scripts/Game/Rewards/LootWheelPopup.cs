using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Menus;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class LootWheelPopup : TextDialog
	{
		public bool SpinButtonEnabled
		{
			get
			{
				return m_enabledSpinButton.activeSelf;
			}
			set
			{
				m_enabledSpinButton.SetActive(value);
				m_disabledSpinButton.SetActive(!value);
			}
		}

		public string SpinButtonText
		{
			set
			{
				TextMeshPro[] textMeshes = m_enabledSpinButton.transform.parent.GetComponentsInChildren<TextMeshPro>(true);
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
				return m_enabledDoneButton.activeSelf;
			}
			set
			{
				m_enabledDoneButton.SetActive(value);
				m_disabledDoneButton.SetActive(!value);
			}
		}

		public bool DoneButtonHidden
		{
			get
			{
				return m_enabledDoneButton.activeSelf && m_disabledDoneButton.activeSelf;
			}
			set
			{
				m_enabledDoneButton.SetActive(!value);
				m_disabledDoneButton.SetActive(!value);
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
			m_rendererMaterials = new Dictionary<MeshRenderer, Material[]>();
			MeshRenderer[] renderers = m_enabledSpinButton.transform.parent.GetComponentsInChildren<MeshRenderer>(true);
			for (int i = 0; i < renderers.Length; i++)
			{
				m_rendererMaterials.Add(renderers[i], renderers[i].sharedMaterials);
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
			m_lootWheel.ForceReInit();
			Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.jokerLevelUnlocked);
		}

		public void RefreshSpinButtonTranslation()
		{
			TextMeshLocale[] locales = m_enabledSpinButton.transform.parent.GetComponentsInChildren<TextMeshLocale>(true);
			for (int i = 0; i < locales.Length; i++)
			{
				locales[i].RefreshTranslation(null);
			}
		}

		public void ResetSpinButtonTextMaterials()
		{
			if (m_rendererMaterials == null)
			{
				return;
			}
			foreach (KeyValuePair<MeshRenderer, Material[]> keyValuePair in m_rendererMaterials)
			{
				keyValuePair.Key.sharedMaterials = keyValuePair.Value;
			}
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			LootWheelPopup.s_instance = null;
		}

		private static LootWheelPopup s_instance;

		private Dictionary<MeshRenderer, Material[]> m_rendererMaterials;

		[FormerlySerializedAs("lootWheel")]
		[SerializeField]
		private LootWheel m_lootWheel;

		[FormerlySerializedAs("enabledDoneButton")]
		[SerializeField]
		private GameObject m_enabledDoneButton;

		[FormerlySerializedAs("disabledDoneButton")]
		[SerializeField]
		private GameObject m_disabledDoneButton;

		[FormerlySerializedAs("enabledSpinButton")]
		[SerializeField]
		private GameObject m_enabledSpinButton;

		[FormerlySerializedAs("disabledSpinButton")]
		[SerializeField]
		private GameObject m_disabledSpinButton;

		private ResourceBar m_resourceBar;

		private bool m_scrapWasVisible;

		private bool m_quitting;
	}
}
