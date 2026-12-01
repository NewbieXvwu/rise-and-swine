using System;
using System.Collections.Generic;
using Spine.Unity;
using TMPro;
using UnityEngine;

public class TextDialog : WPFMonoBehaviour
{
	public event OnClose onClose;

	public event OnOpen onOpen;

	private event OnConfirm onConfirm;

	public Func<bool> ShowConfirmEnabled
	{
		get
		{
			return showConfirmEnabled;
		}
		set
		{
			showConfirmEnabled = value;
		}
	}

	public string ConfirmButtonText
	{
		get
		{
			if (enabledConfirmButtonTxt != null && enabledConfirmButtonTxt.Length > 0)
			{
				return enabledConfirmButtonTxt[0].text;
			}
			if (enabledConfirmButtonTmp != null && enabledConfirmButtonTmp.Length > 0)
			{
				return enabledConfirmButtonTmp[0].text;
			}
			return string.Empty;
		}
		set
		{
			if (enabledConfirmButtonTxt != null)
			{
				for (int i = 0; i < enabledConfirmButtonTxt.Length; i++)
				{
					enabledConfirmButtonTxt[i].text = value;
					TextUpdatedMessage.Send(enabledConfirmButtonTxt[i]);
				}
			}
			if (disabledConfirmButtonTxt != null)
			{
				for (int j = 0; j < disabledConfirmButtonTxt.Length; j++)
				{
					disabledConfirmButtonTxt[j].text = value;
					TextUpdatedMessage.Send(disabledConfirmButtonTxt[j]);
				}
			}
			if (enabledConfirmButtonTmp != null)
			{
				for (int i = 0; i < enabledConfirmButtonTmp.Length; i++)
				{
					enabledConfirmButtonTmp[i].text = value;
					TextUpdatedMessage.Send(enabledConfirmButtonTmp[i]);
				}
			}
			if (disabledConfirmButtonTmp != null)
			{
				for (int j = 0; j < disabledConfirmButtonTmp.Length; j++)
				{
					disabledConfirmButtonTmp[j].text = value;
					TextUpdatedMessage.Send(disabledConfirmButtonTmp[j]);
				}
			}
		}
	}

	public static bool DialogOpen
	{
		get
		{
			return TextDialog.s_dialogOpen;
		}
	}

	public bool IsOpen
	{
		get
		{
			return isOpened;
		}
	}

	protected virtual void Awake()
	{
		if (enabledConfirmButton)
		{
			enabledConfirmButtonTxt = enabledConfirmButton.GetComponentsInChildren<TextMesh>();
			enabledConfirmButtonTmp = enabledConfirmButton.GetComponentsInChildren<TMP_Text>();
			enabledConfirmButton.SetActive(true);
		}
		if (disabledConfirmButton)
		{
			disabledConfirmButtonTxt = disabledConfirmButton.GetComponentsInChildren<TextMesh>();
			disabledConfirmButtonTmp = disabledConfirmButton.GetComponentsInChildren<TMP_Text>();
			disabledConfirmButton.SetActive(false);
		}
		hidden = false;
		appearAnimation = GetComponent<SkeletonAnimation>();
		compactAppearAnimation = GetComponent<SpineCompactPlayback>();
		Transform transform = base.transform.Find("SkeletonUtility-Root/root/BN_Shake");
		if (transform)
		{
			dialogRoot = transform.gameObject;
		}
	}

	protected virtual void Start()
	{
		for (int i = 0; i < texts.Length; i++)
		{
			texts[i].Text = texts[i].localizationKey;
			TextMeshLocale component = texts[i].textMesh.gameObject.GetComponent<TextMeshLocale>();
			if (component != null)
			{
				component.RefreshTranslation(null);
				component.enabled = false;
				texts[i].Wrap((!TextMeshHelper.UsesKanjiCharacters()) ? maxCharactersInLine : maxKanjiCharacterInLine);
			}
		}
	}

	public virtual void Open()
	{
		if (isOpened)
		{
			return;
		}
		isOpened = true;
		gameObject.SetActive(true);
		UpdateTextMeshSpriteIcons();
		PlayAppearAnimation();
		if (onOpen != null)
		{
			onOpen();
		}
	}

	public virtual void Close()
	{
		isOpened = false;
		gameObject.SetActive(false);
		if (onClose != null)
		{
			onClose();
		}
	}

	public void Confirm()
	{
		if (onConfirm != null)
		{
			onConfirm();
		}
	}

	public void OpenShop()
	{
		NotEnoughCoinsPopup.Show();
	}

	public void SetOnConfirm(OnConfirm onConfirm)
	{
		this.onConfirm = onConfirm;
	}

	protected void EnableConfirmButton()
	{
		if (showConfirmEnabled != null)
		{
			EnableConfirmButton(showConfirmEnabled());
		}
	}

	protected void EnableConfirmButton(bool enable)
	{
		if (enabledConfirmButton && disabledConfirmButton)
		{
			enabledConfirmButton.SetActive(enable);
			disabledConfirmButton.SetActive(!enable);
		}
	}

	protected virtual void OnEnable()
	{
		isOpened = true;
		Singleton<GuiManager>.Instance.GrabPointer(this);
		Singleton<KeyListener>.Instance.GrabFocus(this);
		KeyListener.keyReleased += HandleKeyReleased;
		EnableConfirmButton();
		TextDialog.s_dialogOpen = true;
	}

	protected virtual void OnDisable()
	{
		isOpened = false;
		if (Singleton<GuiManager>.IsInstantiated())
		{
			Singleton<GuiManager>.Instance.ReleasePointer(this);
		}
		if (Singleton<KeyListener>.IsInstantiated())
		{
			Singleton<KeyListener>.Instance.ReleaseFocus(this);
		}
		KeyListener.keyReleased -= HandleKeyReleased;
		TextDialog.s_dialogOpen = false;
	}

	protected void HandleKeyReleased(KeyCode key)
	{
		if (key == KeyCode.Escape)
		{
			Close();
		}
	}

	protected void PlayAppearAnimation()
	{
		if ((appearAnimation != null || compactAppearAnimation != null) && dialogRoot != null)
		{
			List<Renderer> renderers = GetActiveComponents<Renderer>();
			for (int i = 0; i < renderers.Count; i++)
			{
				renderers[i].enabled = false;
			}
			if (compactAppearAnimation != null)
			{
				if (compactAppearAnimation.State == null)
				{
					compactAppearAnimation.Initialize(true);
				}
				compactAppearAnimation.State.ClearTracks();
				compactAppearAnimation.State.SetAnimation(0, "PopUp", false);
			}
			else
			{
				if (appearAnimation.state == null)
				{
					appearAnimation.Initialize(true);
				}
				appearAnimation.state.ClearTracks();
				appearAnimation.state.SetAnimation(0, "PopUp", false);
			}
			StartCoroutine(CoroutineRunner.DelayFrames(delegate
			{
				for (int j = 0; j < renderers.Count; j++)
				{
					if (renderers[j] != null)
					{
						renderers[j].enabled = true;
					}
				}
			}, 1));
		}
	}

	protected void Hide()
	{
		if (hidden)
		{
			return;
		}
		activeColliders = GetActiveComponents<Collider>();
		activeRenderers = GetActiveComponents<Renderer>();
		for (int i = 0; i < activeColliders.Count; i++)
		{
			activeColliders[i].enabled = false;
		}
		for (int j = 0; j < activeRenderers.Count; j++)
		{
			activeRenderers[j].enabled = false;
		}
		hidden = true;
	}

	protected void Show()
	{
		if (activeColliders == null || activeRenderers == null)
		{
		}
		for (int i = 0; i < activeColliders.Count; i++)
		{
			activeColliders[i].enabled = true;
		}
		for (int j = 0; j < activeRenderers.Count; j++)
		{
			activeRenderers[j].enabled = true;
		}
		hidden = false;
	}

	public void UpdateTextMeshSpriteIcons()
	{
		TextMesh[] componentsInChildren = gameObject.GetComponentsInChildren<TextMesh>(true);
		for (int i = 0; i < componentsInChildren.Length; i++)
		{
			TextMeshSpriteIcons.EnsureSpriteIcon(componentsInChildren[i]);
		}
		TMP_Text[] converted = gameObject.GetComponentsInChildren<TMP_Text>(true);
		for (int i = 0; i < converted.Length; i++)
		{
			TextMeshSpriteIcons.EnsureSpriteIcon(converted[i]);
		}
	}

	[SerializeField]
	protected int maxCharactersInLine;

	[SerializeField]
	protected int maxKanjiCharacterInLine;

	[SerializeField]
	protected TextKeyPair[] texts;

	[SerializeField]
	private GameObject enabledConfirmButton;

	[SerializeField]
	private GameObject disabledConfirmButton;

	[SerializeField]
	private bool positionSoftCurrencyButton;

	[SerializeField]
	private SoftCurrencyButton.Position softCurrencyPosition;

	private SkeletonAnimation appearAnimation;

	private SpineCompactPlayback compactAppearAnimation;

	private TextMesh[] enabledConfirmButtonTxt;

	private TextMesh[] disabledConfirmButtonTxt;

	// A dialog's texts are TextMesh or, once its area is converted (T2),
	// TextMeshPro.
	private TMP_Text[] enabledConfirmButtonTmp;

	private TMP_Text[] disabledConfirmButtonTmp;

	private Func<bool> showConfirmEnabled;

	private List<Renderer> activeRenderers;

	private List<Collider> activeColliders;

	private bool hidden;

	protected GameObject dialogRoot;

	protected bool isOpened;

	protected static bool s_dialogOpen;

	public delegate void OnClose();

	public delegate void OnOpen();

	public delegate void OnConfirm();

	[Serializable]
	protected struct TextKeyPair
	{
		[SerializeField]
		public string localizationKey;

		// A TextMesh, or a TextMeshPro once the dialog's area is converted
		// (T2); one type again when every dialog is.
		[SerializeField]
		public Component textMesh;

		public string Text
		{
			get
			{
				return (textMesh is TextMesh legacy) ? legacy.text : ((TMP_Text)textMesh).text;
			}
			set
			{
				if (textMesh is TextMesh legacy)
				{
					legacy.text = value;
				}
				else
				{
					((TMP_Text)textMesh).text = value;
				}
			}
		}

		public void Wrap(int maxCharacters)
		{
			if (textMesh is TextMesh legacy)
			{
				TextMeshHelper.Wrap(legacy, maxCharacters, false);
			}
			else
			{
				TextMeshHelper.Wrap((TMP_Text)textMesh, maxCharacters, false);
			}
		}

		public void EnsureSpriteIcon()
		{
			if (textMesh is TextMesh legacy)
			{
				TextMeshSpriteIcons.EnsureSpriteIcon(legacy);
			}
			else
			{
				TextMeshSpriteIcons.EnsureSpriteIcon((TMP_Text)textMesh);
			}
		}
	}

	[Serializable]
	protected class LocalizeSprite
	{
		public static string GetLocalizedSprite(LocalizeSprite[] data, string localeId)
		{
			if (data.Length <= 0)
			{
				return string.Empty;
			}
			string empty = string.Empty;
			for (int i = 0; i < data.Length; i++)
			{
				if (data[i].localizationId.Equals(localeId))
				{
					return data[i].spriteId;
				}
			}
			if (string.IsNullOrEmpty(empty) && !localeId.Equals("en-EN"))
			{
				return TextDialog.LocalizeSprite.GetLocalizedSprite(data, "en-EN");
			}
			return data[0].localizationId;
		}

		[SerializeField]
		public string spriteId;

		[SerializeField]
		private string localizationId;
	}

	[Serializable]
	protected class SpriteScale
	{
		public static bool GetCustomScale(SpriteScale[] data, string spriteId, out Vector2 scale)
		{
			for (int i = 0; i < data.Length; i++)
			{
				if (data[i].spriteId.Equals(spriteId))
				{
					scale = data[i].scale;
					return true;
				}
			}
			scale = Vector2.zero;
			return false;
		}

		[SerializeField]
		public string spriteId;

		[SerializeField]
		private Vector2 scale;
	}
}
