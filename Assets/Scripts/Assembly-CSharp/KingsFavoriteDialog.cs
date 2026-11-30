using UnityEngine;

public class KingsFavoriteDialog : TextDialog
{
	protected override void Awake()
	{
		base.Awake();
		TextMesh[] textMeshes = descriptionText.GetComponentsInChildren<TextMesh>(true);
		for (int i = 0; i < textMeshes.Length; i++)
		{
			TextMeshLocale localizer = textMeshes[i].GetComponent<TextMeshLocale>();
			if (!(localizer == null))
			{
				localizer.RefreshTranslation(textMeshes[i].text);
				localizer.enabled = false;
				float bonusMultiplier = Singleton<GameConfigurationManager>.Instance.GetValue<float>("cake_race", "kings_favorite_bonus");
				int bonusPercent = 0;
				if (!Mathf.Approximately(bonusMultiplier, 0f))
				{
					bonusPercent = Mathf.RoundToInt((bonusMultiplier - 1f) * 100f);
				}
				textMeshes[i].text = string.Format(textMeshes[i].text, bonusPercent.ToString());
				if (TextMeshHelper.UsesKanjiCharacters())
				{
					TextMeshHelper.Wrap(textMeshes[i], maxKanjiCharacterInLine, false);
				}
				else
				{
					TextMeshHelper.Wrap(textMeshes[i], maxCharactersInLine, false);
				}
			}
		}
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
