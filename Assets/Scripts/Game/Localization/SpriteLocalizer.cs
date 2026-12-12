using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Ui;
using UnityEngine;
using Sprite = RiseAndSwine.Ui.Sprite;

namespace RiseAndSwine.Localization
{
	/// <summary>Swaps its Sprite for the one listed for the current locale, and back to the default sprite for a locale it does not list.</summary>
	public class SpriteLocalizer : MonoBehaviour, IEnumerable<LocalizationEntry>, IEnumerable
	{
		private void Awake()
		{
			m_defaultSprite = gameObject.GetComponent<Sprite>().Id;
		}

		private void OnEnable()
		{
			EventManager.Connect(this, new EventManager.OnEvent<LocalizationReloaded>(RefreshSpriteLocale));
			RefreshSpriteLocale(new LocalizationReloaded(Singleton<Localizer>.Instance.CurrentLocale));
		}

		private void OnDisable()
		{
			EventManager.Disconnect(new EventManager.OnEvent<LocalizationReloaded>(RefreshSpriteLocale));
		}

		private void RefreshSpriteLocale(LocalizationReloaded localeChange)
		{
			string currentLanguage = localeChange.currentLanguage;
			string localizedSprite = GetLocalizedSprite(currentLanguage);
			RuntimeSpriteDatabase instance = Singleton<RuntimeSpriteDatabase>.Instance;
			SpriteData data = instance.Find(localizedSprite);
			gameObject.GetComponent<Sprite>().SelectSprite(data, false);
		}

		public IEnumerator<LocalizationEntry> GetEnumerator()
		{
			return m_mapping.GetEnumerator();
		}

		public void AddLocalization(string locale, string sprite = "")
		{
			m_mapping.Add(new LocalizationEntry(locale, sprite));
			m_mapping.Sort();
		}

		public void RemoveLocalization(string locale)
		{
			int? entryIndex = LocaleToIndex(locale);
			m_mapping.RemoveAt(entryIndex.Value);
		}

		public bool ContainsLocalization(string locale)
		{
			return LocaleToIndex(locale) != null;
		}

		public string DefaultSprite
		{
			get
			{
				if (m_defaultSprite == null)
				{
					return gameObject.GetComponent<Sprite>().Id;
				}
				return m_defaultSprite;
			}
		}

		public string GetSprite(string locale)
		{
			if (locale == "en-EN")
			{
				return DefaultSprite;
			}
			int? entryIndex = LocaleToIndex(locale);
			if (entryIndex != null)
			{
				return m_mapping[entryIndex.Value].sprite;
			}
			return null;
		}

		public string GetLocalizedSprite(string locale)
		{
			string sprite = GetSprite(locale);
			if (sprite != null && sprite.Length > 0)
			{
				return sprite;
			}
			return m_defaultSprite;
		}

		public void SetSprite(string locale, string sprite)
		{
			int? entryIndex = LocaleToIndex(locale);
			m_mapping[entryIndex.Value].sprite = sprite;
		}

		IEnumerator IEnumerable.GetEnumerator()
		{
			return GetEnumerator();
		}

		private int? LocaleToIndex(string locale)
		{
			int searchIndex = m_mapping.BinarySearch(new LocalizationEntry(locale, null));
			if (searchIndex >= 0)
			{
				return new int?(searchIndex);
			}
			return null;
		}

		public const string DefaultLocale = "en-EN";

		[SerializeField]
		private List<LocalizationEntry> m_mapping = new List<LocalizationEntry>();

		private string m_defaultSprite;
	}
}
