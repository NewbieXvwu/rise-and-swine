using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;
using Sprite = RiseAndSwine.Ui.Sprite;

namespace RiseAndSwine.Menus
{
	public class SpecialSandboxUnlockDialog : TextDialog
	{
		public UnlockType Type
		{
			get
			{
				return unlockType;
			}
			set
			{
				unlockType = value;
			}
		}

		public int Collected
		{
			get
			{
				return collected;
			}
			set
			{
				collected = value;
			}
		}

		public int Required
		{
			get
			{
				return required;
			}
			set
			{
				required = value;
			}
		}

		public int Cost
		{
			get
			{
				return cost;
			}
			set
			{
				cost = value;
			}
		}

		protected override void Awake()
		{
			base.Awake();
		}

		protected override void Start()
		{
			if (isOpened)
			{
				return;
			}
			RebuildIcons();
			RebuildTexts();
		}

		public new void Open()
		{
			RebuildIcons();
			RebuildTexts();
			base.Open();
		}

		public new void Close()
		{
			base.Close();
		}

		public new void Confirm()
		{
			base.Confirm();
		}

		public new void OpenShop()
		{
			base.OpenShop();
		}

		public void RebuildIcons()
		{
			if (Singleton<RuntimeSpriteDatabase>.Instance != null)
			{
				RuntimeSpriteDatabase instance = Singleton<RuntimeSpriteDatabase>.Instance;
				UnlockType unlockType = this.unlockType;
				if (unlockType != SpecialSandboxUnlockDialog.UnlockType.Skull)
				{
					if (unlockType == SpecialSandboxUnlockDialog.UnlockType.Statue)
					{
						sandboxLogo.SelectSprite(instance.Find(TextDialog.LocalizeSprite.GetLocalizedSprite(statueEpisodeIcon, Singleton<Localizer>.Instance.CurrentLocale)), true);
					}
				}
				else
				{
					sandboxLogo.SelectSprite(instance.Find(TextDialog.LocalizeSprite.GetLocalizedSprite(skullEpisodeIcon, Singleton<Localizer>.Instance.CurrentLocale)), true);
				}
			}
		}

		public void RebuildTexts()
		{
			string arg = string.Empty;
			string text = string.Format("[snout] {0}", cost);
			UnlockType unlockType = this.unlockType;
			if (unlockType != SpecialSandboxUnlockDialog.UnlockType.Skull)
			{
				if (unlockType == SpecialSandboxUnlockDialog.UnlockType.Statue)
				{
					arg = "[statue]";
				}
			}
			else
			{
				arg = "[skull]";
			}
			string text2 = string.Format("{0} {1}/{2}", arg, collected, required);
			for (int i = 0; i < collectedTexts.Length; i++)
			{
				collectedTexts[i].text = text2;
				TextMeshSpriteIcons.EnsureSpriteIcon(collectedTexts[i]);
			}
			costTextDisabled.text = text;
			TextMeshSpriteIcons.EnsureSpriteIcon(costTextDisabled);
			costTextEnabled.text = text;
			TextMeshSpriteIcons.EnsureSpriteIcon(costTextEnabled);
		}

		[SerializeField]
		private LocalizeSprite[] statueEpisodeIcon;

		[SerializeField]
		private LocalizeSprite[] skullEpisodeIcon;

		private UnlockType unlockType;

		private int collected;

		private int required;

		private int cost;

		[SerializeField]
		private Sprite sandboxLogo;

		[SerializeField]
		private TextMeshPro costTextEnabled;

		[SerializeField]
		private TextMeshPro costTextDisabled;

		[SerializeField]
		private TextMeshPro[] collectedTexts;

		public enum UnlockType
		{
			Statue,
			Skull
		}
	}
}
