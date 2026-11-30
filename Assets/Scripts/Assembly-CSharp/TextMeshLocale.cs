using System;
using UnityEngine;

public class TextMeshLocale : MonoBehaviour
{
	public string Postfix
	{
		set
		{
			postfix = value;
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
		Font font = Singleton<Localizer>.Instance.GetFont(localeName);
		if (font)
		{
			Color color = targetTextMesh.GetComponent<Renderer>().material.color;
			targetTextMesh.font = font;
			targetTextMesh.GetComponent<Renderer>().material = font.material;
			targetTextMesh.GetComponent<Renderer>().material.color = color;
		}
		targetTextMesh.text = localeParameters.translation + postfix;
		TextUpdatedMessage.SendUpwards(base.gameObject);
		targetTextMesh.characterSize = originalCharacterSize * localeParameters.characterSizeFactor;
		targetTextMesh.lineSpacing = originalLineSpacing * localeParameters.lineSpacingFactor;
	}

	public void RefreshTranslation(string localeName = null)
	{
		Init();
		originalTextContents = targetTextMesh.text;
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
		targetTextMesh = base.GetComponent<TextMesh>();
		originalCharacterSize = TextSharpener.BaseCharacterSize(targetTextMesh);
		originalLineSpacing = targetTextMesh.lineSpacing;
		originalTextContents = targetTextMesh.text;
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

	private string originalTextContents = string.Empty;

	private float originalCharacterSize;

	private float originalLineSpacing;

	private string postfix = string.Empty;

	private Localizer.LocaleParameters localeParameters;

	private bool isInitialized;
}
