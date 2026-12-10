using RiseAndSwine.Core;

namespace RiseAndSwine.Localization
{
	/// <summary>Sent when the language changes or its texts are reloaded, with the new language.</summary>
	public struct LocalizationReloaded : EventManager.Event
	{
		public LocalizationReloaded(string currentLanguage)
		{
			this.currentLanguage = currentLanguage;
		}

		public string currentLanguage;
	}
}
