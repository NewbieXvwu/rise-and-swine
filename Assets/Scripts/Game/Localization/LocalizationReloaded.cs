using RiseAndSwine.Core;

namespace RiseAndSwine.Localization
{
	public struct LocalizationReloaded : EventManager.Event
	{
		public LocalizationReloaded(string currentLanguage)
		{
			this.currentLanguage = currentLanguage;
		}

		public string currentLanguage;
	}
}
