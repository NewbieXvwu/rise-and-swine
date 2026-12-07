using UnityEngine;
using TMPro;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Ui;

namespace RiseAndSwine.CakeRace
{
	public class CakeRaceLockedDialog : TextDialog
	{
		public new void Close()
		{
			base.Close();
		}

		public void SetLevelRequirement(int levelRequirement)
		{
			Localizer.LocaleParameters localeParameters = Singleton<Localizer>.Instance.Resolve(descriptionKey, null);
			if (localeParameters.translation.Contains("{0}"))
			{
				TextMeshHelper.UpdateTextMeshes(descriptionLabel, string.Format(localeParameters.translation, levelRequirement), false);
			}
			else
			{
				TextMeshHelper.UpdateTextMeshes(descriptionLabel, localeParameters.translation, false);
			}
			TextMeshHelper.Wrap(descriptionLabel, (!TextMeshHelper.UsesKanjiCharacters()) ? 16 : 8);
			TextMeshHelper.UpdateTextMeshes(levelRequirementLabel, levelRequirement.ToString(), false);
		}

		[SerializeField]
		private TMP_Text[] levelRequirementLabel;

		[SerializeField]
		private TMP_Text[] descriptionLabel;

		[SerializeField]
		private string descriptionKey;
	}
}
