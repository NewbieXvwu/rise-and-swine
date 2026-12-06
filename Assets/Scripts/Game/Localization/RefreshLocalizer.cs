using System;
using RiseAndSwine.Core;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Localization
{
	public class RefreshLocalizer : IDisposable
	{
		public RefreshLocalizer(TMP_Text target)
		{
			targetText = target;
			originalText = target.text;
			originalFontSize = target.fontSize;
			originalLineSpacing = WorldText.ToTextMeshLineSpacing(target.lineSpacing);
			ReloadLocalization(default(LocalizationReloaded));
			EventManager.Connect(new EventManager.OnEvent<LocalizationReloaded>(ReloadLocalization));
		}

		public Func<string> Update
		{
			get
			{
				return update;
			}
			set
			{
				update = value;
			}
		}

		public Component Target
		{
			get
			{
				return targetText;
			}
		}

		~RefreshLocalizer()
		{
			Dispose();
		}

		public void Dispose()
		{
			if (disposed)
			{
				return;
			}
			EventManager.Disconnect(new EventManager.OnEvent<LocalizationReloaded>(ReloadLocalization));
			targetText = null;
			originalText = null;
			localizedText = null;
			update = null;
			GC.SuppressFinalize(this);
		}

		private void ReloadLocalization(LocalizationReloaded localizationReloaded)
		{
			ApplyLocale(null);
			Refresh();
		}

		private void ApplyLocale(string localeName = null)
		{
			Localizer.LocaleParameters localeParameters = Singleton<Localizer>.Instance.Resolve(originalText, localeName);
			TMP_FontAsset textFont = Singleton<Localizer>.Instance.GetTextFont(localeName);
			if (textFont)
			{
				Material material = targetText.fontSharedMaterial;
				targetText.font = textFont;
				targetText.fontSharedMaterial = WorldText.LocaleMaterial(textFont, material);
				// TextDialog and LootWheelPopup can swap the renderer's material.
				// Reapply it even when TMP already has the requested preset.
				targetText.GetComponent<Renderer>().sharedMaterial = targetText.fontSharedMaterial;
			}
			localizedText = localeParameters.translation;
			targetText.fontSize = originalFontSize * localeParameters.characterSizeFactor;
			targetText.lineSpacing = WorldText.ToTextMeshProLineSpacing(originalLineSpacing * localeParameters.lineSpacingFactor);
		}

		public void Refresh()
		{
			if (update != null)
			{
				targetText.text = string.Format(localizedText, update());
			}
		}

		private TMP_Text targetText;

		private float originalFontSize;

		private string originalText = string.Empty;

		private string localizedText = string.Empty;

		private float originalLineSpacing;

		private bool disposed;

		private Func<string> update;
	}
}
