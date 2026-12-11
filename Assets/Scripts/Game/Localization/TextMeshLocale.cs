using System;
using RiseAndSwine.Core;
using RiseAndSwine.Messages;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Localization
{
	/// <summary>Translates a world text: the text it starts with is the localization key, and the translation, the locale's font and its material replace it, again on every language change.</summary>
	public class TextMeshLocale : MonoBehaviour
	{
		public string Postfix
		{
			set
			{
				postfix = value;
				targetText.text = localeParameters.translation + postfix;
			}
		}

		private void Start()
		{
			ApplyLocale(null);
		}

		private void ApplyLocale(string localeName = null)
		{
			localeParameters = Singleton<Localizer>.Instance.Resolve(originalTextContents, localeName);
			TMP_FontAsset font = Singleton<Localizer>.Instance.GetTextFont(localeName);
			if (font)
			{
				Material material = targetText.fontSharedMaterial;
				targetText.font = font;
				targetText.fontSharedMaterial = WorldText.LocaleMaterial(font, material);
				// LootWheelPopup can restore a stale atlas directly on the renderer.
				// Reapply the material even when TMP already has the requested preset.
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
			originalTextContents = targetText.text;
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
			targetText = GetComponent<TextMeshPro>();
			originalFontSize = targetText.fontSize;
			originalLineSpacing = WorldText.ToTextMeshLineSpacing(targetText.lineSpacing);
			originalTextContents = targetText.text;
			// The owner covers what OnDestroy cannot: RefreshTranslation also runs Init,
			// and callers reach texts on inactive objects (GetComponentsInChildren(true)).
			// Destroyed without ever being active, such a text never got OnDestroy, so
			// the next language change called it and it threw MissingReferenceException,
			// which stopped the texts connected after it from being translated.
			EventManager.Connect(this, new EventManager.OnEvent<LocalizationReloaded>(ReceiveLocalizationReloaded));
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

		private TextMeshPro targetText;

		private float originalFontSize;

		private string originalTextContents = string.Empty;

		private float originalLineSpacing;

		private string postfix = string.Empty;

		private Localizer.LocaleParameters localeParameters;

		private bool isInitialized;
	}
}
