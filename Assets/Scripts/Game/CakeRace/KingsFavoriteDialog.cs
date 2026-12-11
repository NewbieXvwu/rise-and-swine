using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Parts;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.CakeRace
{
	public class KingsFavoriteDialog : TextDialog
	{
		// A bonus multiplier is shown as a whole percent; the favorite part is
		// drawn at this scale and this depth.
		private const float PercentScale = 100f;
		private const float PartScale = 0.7f;
		private const float PartDepth = 0.1f;

		protected override void Awake()
		{
			base.Awake();
			foreach (TMP_Text text in m_descriptionText.GetComponentsInChildren<TMP_Text>(true))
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

		private static int BonusPercent()
		{
			float bonusMultiplier = Singleton<GameConfigurationManager>.Instance.GetValue<float>("cake_race", "kings_favorite_bonus");
			if (Mathf.Approximately(bonusMultiplier, 0f))
			{
				return 0;
			}
			return Mathf.RoundToInt((bonusMultiplier - 1f) * PercentScale);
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
			if (m_favoritePart != null)
			{
				Destroy(m_favoritePart);
			}
			if (Singleton<CakeRaceKingsFavorite>.Instance.CurrentFavorite == null)
			{
				Close();
			}
			BasePart currentFavorite = Singleton<CakeRaceKingsFavorite>.Instance.CurrentFavorite;
			m_favoritePart = Instantiate<GameObject>(m_partTierBackgrounds[(int)currentFavorite.m_partTier]);
			m_favoritePart.transform.parent = m_partRoot;
			m_favoritePart.transform.localScale = Vector3.one * PartScale;
			m_favoritePart.transform.localPosition = Vector3.zero;
			GameObject partIcon = Instantiate<GameObject>(currentFavorite.m_constructionIconSprite.gameObject);
			partIcon.transform.localScale = Vector3.one;
			partIcon.transform.parent = m_favoritePart.transform;
			partIcon.transform.localPosition = Vector3.back * PartDepth;
			partIcon.transform.localRotation = Quaternion.identity;
			LayerHelper.SetLayer(m_favoritePart, base.gameObject.layer, true);
			LayerHelper.SetSortingLayer(m_favoritePart, "Popup", true);
		}

		[FormerlySerializedAs("partRoot")]
		[SerializeField]
		private Transform m_partRoot;

		[FormerlySerializedAs("partTierBackgrounds")]
		[SerializeField]
		private GameObject[] m_partTierBackgrounds;

		[FormerlySerializedAs("descriptionText")]
		[SerializeField]
		private GameObject m_descriptionText;

		private GameObject m_favoritePart;
	}
}
