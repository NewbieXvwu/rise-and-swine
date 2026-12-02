using System;
using TMPro;
using UnityEngine;

public class RefreshLocalizer : IDisposable
{
	public RefreshLocalizer(TextMesh target)
	{
		this.target = target;
		originalText = target.text;
		originalCharacterSize = TextSharpener.BaseCharacterSize(target);
		originalLineSpacing = target.lineSpacing;
		ReloadLocalization(default(LocalizationReloaded));
		EventManager.Connect(new EventManager.OnEvent<LocalizationReloaded>(ReloadLocalization));
	}

	// The same for a text converted to TextMeshPro (T2).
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
			return (targetText != null) ? (Component)targetText : target;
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
		target = null;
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
		if (targetText != null)
		{
			TMP_FontAsset textFont = Singleton<Localizer>.Instance.GetTextFont(localeName);
			if (textFont)
			{
				Color color = targetText.fontSharedMaterial.GetColor(ShaderUtilities.ID_FaceColor);
				targetText.font = textFont;
				targetText.fontSharedMaterial = WorldText.LocaleMaterial(textFont, color);
				// The same put-back the legacy path does below: code that swaps
				// the renderer's material (TextDialog, LootWheelPopup) must keep
				// TextMeshPro's own material and the renderer in step.
				targetText.GetComponent<Renderer>().sharedMaterial = targetText.fontSharedMaterial;
			}
			localizedText = localeParameters.translation;
			targetText.fontSize = originalFontSize * localeParameters.characterSizeFactor;
			targetText.lineSpacing = WorldText.ToTextMeshProLineSpacing(originalLineSpacing * localeParameters.lineSpacingFactor);
			return;
		}
		Font font = Singleton<Localizer>.Instance.GetFont(localeName);
		if (font)
		{
			Color color = target.GetComponent<Renderer>().material.color;
			target.font = font;
			target.GetComponent<Renderer>().material = font.material;
			target.GetComponent<Renderer>().material.color = color;
		}
		localizedText = localeParameters.translation;
		target.characterSize = originalCharacterSize * localeParameters.characterSizeFactor;
		target.lineSpacing = originalLineSpacing * localeParameters.lineSpacingFactor;
	}

	public void Refresh()
	{
		if (update != null)
		{
			if (targetText != null)
			{
				targetText.text = string.Format(localizedText, update());
			}
			else
			{
				target.text = string.Format(localizedText, update());
			}
		}
	}

	private TextMesh target;

	private TMP_Text targetText;

	private float originalFontSize;

	private string originalText = string.Empty;

	private string localizedText = string.Empty;

	private float originalCharacterSize;

	private float originalLineSpacing;

	private bool disposed;

	private Func<string> update;
}
