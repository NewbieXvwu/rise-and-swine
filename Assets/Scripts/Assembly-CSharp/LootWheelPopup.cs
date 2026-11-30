using System.Collections.Generic;
using UnityEngine;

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
			TextMesh[] componentsInChildren = enabledSpinButton.transform.parent.GetComponentsInChildren<TextMesh>(true);
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				componentsInChildren[i].text = value;
				TextMeshSpriteIcons.EnsureSpriteIcon(componentsInChildren[i]);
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
			UnityEngine.Object.Destroy(base.gameObject);
			return;
		}
		rendererMaterialPair = new Dictionary<MeshRenderer, Material[]>();
		MeshRenderer[] componentsInChildren = enabledSpinButton.transform.parent.GetComponentsInChildren<MeshRenderer>(true);
		for (int i = 0; i < componentsInChildren.Length; i++)
		{
			rendererMaterialPair.Add(componentsInChildren[i], componentsInChildren[i].sharedMaterials);
		}
		EventManager.Connect(new EventManager.OnEvent<LevelUpEvent>(OnLevelUpEvent));
		UnityEngine.Object.DontDestroyOnLoad(this);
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
		scrapWasVsibile = ResourceBar.Instance.IsItemActive(ResourceBar.Item.Scrap);
		if (scrapWasVsibile)
		{
			ResourceBar.Instance.ShowItem(ResourceBar.Item.Scrap, false, true);
		}
		EventManager.Send(new UIEvent(UIEvent.Type.OpenedLootWheel));
	}

	protected override void OnDisable()
	{
		base.OnDisable();
		if (scrapWasVsibile)
		{
			ResourceBar.Instance.ShowItem(ResourceBar.Item.Scrap, true, true);
		}
		EventManager.Send(new UIEvent(UIEvent.Type.ClosedLootWheel));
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
		base.Open();
		base.transform.position = WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * 6f;
		lootWheel.ForceReInit();
		Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.jokerLevelUnlocked);
	}

	public void RefreshSpinButtonTranslation()
	{
		TextMeshLocale[] componentsInChildren = enabledSpinButton.transform.parent.GetComponentsInChildren<TextMeshLocale>(true);
		for (int i = 0; i < componentsInChildren.Length; i++)
		{
			componentsInChildren[i].RefreshTranslation(null);
		}
	}

	public void ResetSpinButtonTextMaterials()
	{
		if (rendererMaterialPair == null)
		{
			return;
		}
		foreach (KeyValuePair<MeshRenderer, Material[]> keyValuePair in rendererMaterialPair)
		{
			keyValuePair.Key.sharedMaterials = keyValuePair.Value;
		}
	}

	private static LootWheelPopup s_instance;

	private Dictionary<MeshRenderer, Material[]> rendererMaterialPair;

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

	private bool coinsWasVisible;

	private bool scrapWasVsibile;
}
