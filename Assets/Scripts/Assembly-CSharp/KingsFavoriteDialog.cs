using TMPro;
using UnityEngine;

public class KingsFavoriteDialog : TextDialog
{
	protected override void Awake()
	{
		base.Awake();
		// The King's Favourite popup is converted to TextMeshPro; the legacy
		// path stays for any prefab that still has a TextMesh. Both must
		// replace the description's {0} bonus placeholder before wrapping.
		foreach (TMP_Text text in descriptionText.GetComponentsInChildren<TMP_Text>(true))
		{
			ApplyBonus(text.gameObject, text);
		}
		foreach (TextMesh text in descriptionText.GetComponentsInChildren<TextMesh>(true))
		{
			ApplyBonus(text.gameObject, text);
		}
	}

	private void ApplyBonus(GameObject owner, TMP_Text text)
	{
		TextMeshLocale localizer = owner.GetComponent<TextMeshLocale>();
		if (localizer == null)
		{
			return;
		}
		localizer.RefreshTranslation(text.text);
		localizer.enabled = false;
		text.text = string.Format(text.text, BonusPercent().ToString());
		if (TextMeshHelper.UsesKanjiCharacters())
		{
			TextMeshHelper.Wrap(text, maxKanjiCharacterInLine, false);
		}
		else
		{
			TextMeshHelper.Wrap(text, maxCharactersInLine, false);
		}
	}

	private void ApplyBonus(GameObject owner, TextMesh text)
	{
		TextMeshLocale localizer = owner.GetComponent<TextMeshLocale>();
		if (localizer == null)
		{
			return;
		}
		localizer.RefreshTranslation(text.text);
		localizer.enabled = false;
		text.text = string.Format(text.text, BonusPercent().ToString());
		if (TextMeshHelper.UsesKanjiCharacters())
		{
			TextMeshHelper.Wrap(text, maxKanjiCharacterInLine, false);
		}
		else
		{
			TextMeshHelper.Wrap(text, maxCharactersInLine, false);
		}
	}

	private static int BonusPercent()
	{
		float bonusMultiplier = Singleton<GameConfigurationManager>.Instance.GetValue<float>("cake_race", "kings_favorite_bonus");
		if (Mathf.Approximately(bonusMultiplier, 0f))
		{
			return 0;
		}
		return Mathf.RoundToInt((bonusMultiplier - 1f) * 100f);
	}

	protected override void OnEnable()
	{
		base.OnEnable();
		UpdatePart();
	}

	public new void Open()
	{
		base.Open();
	}

	public new void Close()
	{
		base.Close();
	}

	private void UpdatePart()
	{
		if (favoritePart != null)
		{
			Destroy(favoritePart);
		}
		if (Singleton<CakeRaceKingsFavorite>.Instance.CurrentFavorite == null)
		{
			Close();
		}
		BasePart currentFavorite = Singleton<CakeRaceKingsFavorite>.Instance.CurrentFavorite;
		favoritePart = Instantiate<GameObject>(partTierBackgrounds[(int)currentFavorite.m_partTier]);
		favoritePart.transform.parent = partRoot;
		favoritePart.transform.localScale = Vector3.one * 0.7f;
		favoritePart.transform.localPosition = Vector3.zero;
		GameObject partIcon = Instantiate<GameObject>(currentFavorite.m_constructionIconSprite.gameObject);
		partIcon.transform.localScale = Vector3.one;
		partIcon.transform.parent = favoritePart.transform;
		partIcon.transform.localPosition = Vector3.back * 0.1f;
		partIcon.transform.localRotation = Quaternion.identity;
		LayerHelper.SetLayer(favoritePart, base.gameObject.layer, true);
		LayerHelper.SetSortingLayer(favoritePart, "Popup", true);
	}

	[SerializeField]
	private Transform partRoot;

	[SerializeField]
	private GameObject[] partTierBackgrounds;

	[SerializeField]
	private GameObject descriptionText;

	private GameObject favoritePart;
}
