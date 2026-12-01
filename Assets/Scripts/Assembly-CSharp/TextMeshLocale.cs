using System;
using TMPro;
using UnityEngine;

public class TextMeshLocale : MonoBehaviour
{
	public string Postfix
	{
		set
		{
			postfix = value;
			if (targetText != null)
			{
				targetText.text = localeParameters.translation + postfix;
				return;
			}
			targetTextMesh.text = localeParameters.translation + postfix;
		}
	}

	private void Start()
	{
		ApplyLocale(null);
	}

	private void ApplyLocale(string localeName = null)
	{
		localeParameters = Singleton<Localizer>.Instance.Resolve(originalTextContents, localeName);
		if (targetText != null)
		{
			ApplyLocaleToText(localeName);
			return;
		}
		Font font = Singleton<Localizer>.Instance.GetFont(localeName);
		if (font)
		{
			Color color = targetTextMesh.GetComponent<Renderer>().material.color;
			targetTextMesh.font = font;
			targetTextMesh.GetComponent<Renderer>().material = font.material;
			targetTextMesh.GetComponent<Renderer>().material.color = color;
		}
		targetTextMesh.text = localeParameters.translation + postfix;
		TextUpdatedMessage.SendUpwards(gameObject);
		targetTextMesh.characterSize = originalCharacterSize * localeParameters.characterSizeFactor;
		targetTextMesh.lineSpacing = originalLineSpacing * localeParameters.lineSpacingFactor;
	}

	// The same steps, in the same order, for a text converted to TextMeshPro.
	private void ApplyLocaleToText(string localeName)
	{
		TMP_FontAsset font = Singleton<Localizer>.Instance.GetTextFont(localeName);
		if (font)
		{
			Color color = targetText.fontSharedMaterial.GetColor(ShaderUtilities.ID_FaceColor);
			targetText.font = font;
			targetText.fontSharedMaterial = WorldText.LocaleMaterial(font, color);
			// The legacy path sets the renderer's material every time. Code that
			// puts back a renderer's materials it saved earlier (LootWheelPopup's
			// spin button) leaves TextMeshPro's own material unchanged, so the
			// setter above does nothing and the renderer would keep the old
			// font's atlas.
			targetText.renderer.sharedMaterial = targetText.fontSharedMaterial;
		}
		targetText.text = localeParameters.translation + postfix;
		TextUpdatedMessage.SendUpwards(gameObject);
		targetText.fontSize = originalFontSize * localeParameters.characterSizeFactor;
		targetText.lineSpacing = WorldText.ToTextMeshProLineSpacing(originalLineSpacing * localeParameters.lineSpacingFactor);
	}

	public void RefreshTranslation(string localeName = null)
	{
		Init();
		originalTextContents = (targetText != null) ? targetText.text : targetTextMesh.text;
		ApplyLocale(localeName);
	}

	private void Awake()
	{
		Init();
	}

	private void Init()
	{
		if (isInitialized)
		{
			return;
		}
		targetTextMesh = GetComponent<TextMesh>();
		if (targetTextMesh == null)
		{
			targetText = GetComponent<TextMeshPro>();
			originalFontSize = targetText.fontSize;
			originalLineSpacing = WorldText.ToTextMeshLineSpacing(targetText.lineSpacing);
			originalTextContents = targetText.text;
		}
		else
		{
			originalCharacterSize = TextSharpener.BaseCharacterSize(targetTextMesh);
			originalLineSpacing = targetTextMesh.lineSpacing;
			originalTextContents = targetTextMesh.text;
		}
		EventManager.Connect(new EventManager.OnEvent<LocalizationReloaded>(ReceiveLocalizationReloaded));
		isInitialized = true;
	}

	private void OnDestroy()
	{
		EventManager.Disconnect(new EventManager.OnEvent<LocalizationReloaded>(ReceiveLocalizationReloaded));
	}

	private void ReceiveLocalizationReloaded(LocalizationReloaded localizationReloaded)
	{
		ApplyLocale(null);
	}

	private TextMesh targetTextMesh;

	private TextMeshPro targetText;

	private float originalFontSize;

	private string originalTextContents = string.Empty;

	private float originalCharacterSize;

	private float originalLineSpacing;

	private string postfix = string.Empty;

	private Localizer.LocaleParameters localeParameters;

	private bool isInitialized;
}
