using System;
using RiseAndSwine.Ui;
using UnityEngine;
using Sprite = RiseAndSwine.Ui.Sprite;

namespace RiseAndSwine.Localization
{
	/// <summary>The sprite a SpriteLocalizer shows for one locale.</summary>
	[RequireComponent(typeof(Sprite))]
	[Serializable]
	public class LocalizationEntry : IComparable<LocalizationEntry>
	{
		public LocalizationEntry(string locale, string sprite)
		{
			this.locale = locale;
			this.sprite = sprite;
		}

		public int CompareTo(LocalizationEntry other)
		{
			return locale.CompareTo(other.locale);
		}

		public string locale;

		public string sprite;
	}
}
