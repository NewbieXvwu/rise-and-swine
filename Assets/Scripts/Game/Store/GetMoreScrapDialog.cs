using RiseAndSwine.Localization;
using RiseAndSwine.Parts;
using RiseAndSwine.Ui;

namespace RiseAndSwine.Store
{
	public class GetMoreScrapDialog : TextDialog
	{
		protected override void Awake()
		{
			base.Awake();
			onOpen += RefreshLocalization;
		}

		protected override void Start()
		{
		}

		private void OnDestroy()
		{
			onOpen -= RefreshLocalization;
		}

		public void SetScrapAmount(int scrapAmount, BasePart.PartTier tier)
		{
			m_buyScrapAmount = scrapAmount;
			m_partTier = tier;
		}

		private void RefreshLocalization()
		{
			for (int i = 0; i < texts.Length; i++)
			{
				texts[i].Text = texts[i].localizationKey;
				TextMeshLocale component = texts[i].textMesh.gameObject.GetComponent<TextMeshLocale>();
				if (component != null)
				{
					component.RefreshTranslation(null);
					string text = texts[i].Text;
					if (texts[i].textMesh.name.Equals("ScrapLabel") && text.Contains("{0}") && text.Contains("{1}"))
					{
						string arg = string.Empty;
						switch (m_partTier)
						{
							case BasePart.PartTier.Common:
								arg = "[common_star]";
								break;
							case BasePart.PartTier.Rare:
								arg = "[rare_star][rare_star]";
								break;
							case BasePart.PartTier.Epic:
								arg = "[epic_star][epic_star][epic_star]";
								break;
							case BasePart.PartTier.Legendary:
								arg = "[legendary_icon]";
								break;
						}
						texts[i].Text = string.Format(text, m_buyScrapAmount, arg);
					}
					component.enabled = false;
					texts[i].EnsureSpriteIcon();
					texts[i].Wrap((!TextMeshHelper.UsesKanjiCharacters()) ? maxCharactersInLine : maxKanjiCharacterInLine);
				}
			}
		}

		private int m_buyScrapAmount;

		private BasePart.PartTier m_partTier;
	}
}
