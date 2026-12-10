using UnityEngine;
using TMPro;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Ui;
using UnityEngine.Serialization;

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
			Localizer.LocaleParameters localeParameters = Singleton<Localizer>.Instance.Resolve(m_descriptionKey, null);
			if (localeParameters.translation.Contains("{0}"))
			{
				TextMeshHelper.UpdateTextMeshes(m_descriptionLabel, string.Format(localeParameters.translation, levelRequirement), false);
			}
			else
			{
				TextMeshHelper.UpdateTextMeshes(m_descriptionLabel, localeParameters.translation, false);
			}
			TextMeshHelper.Wrap(m_descriptionLabel, (!TextMeshHelper.UsesKanjiCharacters()) ? 16 : 8);
			TextMeshHelper.UpdateTextMeshes(m_levelRequirementLabel, levelRequirement.ToString(), false);
		}

		[FormerlySerializedAs("levelRequirementLabel")]
		[SerializeField]
		private TMP_Text[] m_levelRequirementLabel;

		[FormerlySerializedAs("descriptionLabel")]
		[SerializeField]
		private TMP_Text[] m_descriptionLabel;

		[FormerlySerializedAs("descriptionKey")]
		[SerializeField]
		private string m_descriptionKey;
	}
}
