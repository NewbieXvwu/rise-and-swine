using System;
using System.Collections.Generic;
using System.Globalization;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using UnityEngine;

namespace RiseAndSwine.Core
{
	public class GameData : ScriptableObject
	{
		// The episode and level definition assets (the level and episode
		// definitions note, D2), in registration order: the main episodes in
		// their index order (LegacyEpisodeIds), then the race levels and the
		// sandboxes; the levels episode by episode.
		[SerializeField] private List<EpisodeDefinition> m_episodes = new List<EpisodeDefinition>();
		[SerializeField] private List<LevelDefinition> m_levels = new List<LevelDefinition>();

		public IReadOnlyList<EpisodeDefinition> Episodes => m_episodes;

		public IReadOnlyList<LevelDefinition> Levels => m_levels;

		/// <summary>
		/// The prefab of the part <paramref name="id" />, or null when no
		/// prefab has it (Basket and JetEngine have none). The parts are
		/// registered in <see cref="m_parts" /> order, and a lookup finds the
		/// first prefab of an ID, as the scan of the list did.
		/// </summary>
		public GameObject GetPart(ResourceId id)
		{
			return PartRegistry.For(this).TryGet(id, out PartDefinition part) ? part.Prefab : null;
		}

		/// <summary>
		/// The skins of the part <paramref name="id" />, or null. The pumpkin's
		/// skins only exist once the secret pumpkin was found.
		/// </summary>
		public CustomPartInfo GetCustomPart(ResourceId id)
		{
			foreach (CustomPartInfo customPartInfo in m_customParts)
			{
				if (id != PartIds.Pumpkin || GameProgress.HasKey(ProgressKeys.SecretPumpkin, GameProgress.Location.Local, null))
				{
					if (customPartInfo.Id == id)
					{
						return customPartInfo;
					}
				}
			}
			return null;
		}

		/// <summary>
		/// The skin index of the prefab named <paramref name="partName" />:
		/// 0 for the part's own prefab, its position in the skin list counted
		/// from 1, or -1.
		/// </summary>
		public int GetCustomPartIndex(ResourceId id, string partName)
		{
			GameObject part = GetPart(id);
			if (part != null && part.name.Equals(partName))
			{
				return 0;
			}
			CustomPartInfo customPart = GetCustomPart(id);
			for (int i = 0; i < customPart.PartList.Count; i++)
			{
				if (customPart.PartList[i].name.Equals(partName))
				{
					return i + 1;
				}
			}
			return -1;
		}

		/// <summary>
		/// The prefab of skin <paramref name="customIndex" /> of the part
		/// <paramref name="id" />: the part's own prefab for 0 or less, a skin
		/// counted from 1, or null.
		/// </summary>
		public BasePart GetCustomPart(ResourceId id, int customIndex)
		{
			if (customIndex <= 0)
			{
				GameObject part = GetPart(id);
				return (!(part == null)) ? part.GetComponent<BasePart>() : null;
			}
			CustomPartInfo customPart = GetCustomPart(id);
			if (customIndex > 0 && customIndex - 1 < customPart.PartList.Count)
			{
				return customPart.PartList[customIndex - 1];
			}
			return null;
		}

		public PartReaction GetPartReaction(ResourceId id)
		{
			if (m_partReactions == null)
			{
				if (m_partReactionList == null)
					return null;

				ReadPartReactions();
			}

			// Every part of m_parts has a line in PartReactions.bytes, so only
			// None or a part outside the game's own has none.
			if (!m_partReactions.TryGetValue(id, out PartReaction result))
			{
				Debug.LogError($"{nameof(GameData)}: no part reaction for '{id}'.");
			}
			return result;
		}

		private void ReadPartReactions()
		{
			m_partReactions = new Dictionary<ResourceId, PartReaction>();
			string text = m_partReactionList.text;
			char[] separator = new char[]
			{
				'\n'
			};
			string[] array = text.Split(separator, StringSplitOptions.RemoveEmptyEntries);
			int num = 0;
			foreach (string text2 in array)
			{
				char[] separator2 = new char[]
				{
					' '
				};
				string[] array3 = text2.Split(separator2, StringSplitOptions.RemoveEmptyEntries);
				if (array3.Length >= 3 && num > 0)
				{
					string text3 = array3[0].Trim();
					if (text3 != string.Empty)
					{
						ResourceId partId = PartNameToId(text3);
						if (partId != ResourceId.None)
						{
							float fun = float.Parse(array3[1], CultureInfo.InvariantCulture);
							float fear = float.Parse(array3[2], CultureInfo.InvariantCulture);
							m_partReactions[partId] = new PartReaction(fun, fear);
						}
					}
				}
				num++;
			}
		}

		// The first prefab whose part has this member name (PartReactions.bytes
		// names parts as the part enum did), or None. A part outside the frozen
		// table (a mod's) has no such name, so it is passed over without the
		// error SaveName would log for it.
		private ResourceId PartNameToId(string name)
		{
			ResourceId result = ResourceId.None;
			foreach (GameObject gameObject in m_parts)
			{
				ResourceId partId = gameObject.GetComponent<BasePart>().Id;
				if (LegacyPartIds.TryToLegacy(partId, out _) && LegacyPartIds.SaveName(partId).ToString() == name)
				{
					result = partId;
					break;
				}
			}
			return result;
		}

		public bool m_ghostFeatureEnabled;

		public float m_turboChargePowerFactor = 3f;

		public GUIStyle m_buttonStyle;

		public GameObject m_particles;

		public GameObject m_ballonParticles;

		public GameObject m_dustParticles;

		public GameObject m_constructionParticles;

		public Transform m_constructionUIPrefab;

		public Transform m_contraptionPrefab;

		public Transform m_blueprintPrefab;

		public Transform m_hudPrefab;

		public GameObject m_krakSprite;

		public GameObject m_snapSprite;

		public GameObject m_screenDimmer;

		public GameObject m_bangSprite;

		public GameObject m_glueSprite;

		public GameObject m_alienGlueSprite;

		public GameObject m_superMagnetEffect;

		public GameObject m_turboChargeEffect;

		public AudioClip m_audioAmbience;

		public float m_jointConnectionStrengthWeak;

		public float m_jointConnectionStrengthNormal;

		public float m_jointConnectionStrengthHigh;

		public float m_jointConnectionStrengthExtreme;

		public float m_jointConnectionStrengthHighlyExtreme;

		public GameObject singletonSpawner;

		public GameObject effectManager;

		public CommonAudio commonAudioCollection;

		public TextAsset m_partOrderList;

		public TextAsset m_partReactionList;

		public AnimationClip m_partAppearAnimation;

		public GameObject m_partAppearBackground;

		public GoalChallenge m_basicGoal;

		public GoalChallenge m_eggTransportGoal;

		public GoalChallenge m_pumpkinTransportGoal;

		public List<GameObject> m_parts;

		public List<CustomPartInfo> m_customParts;

		public List<GameObject> m_desserts;

		public int m_LevelDessertsCount = 3;

		public GameObject m_BonusDessert;

		public GameObject m_tooltipPrefab;

		public GameObject m_levelUnlockDialog;

		public GameObject m_sandboxUnlockDialog;

		public GameObject m_specialSandboxUnlockDialog;

		public GameObject m_unlockPartTierDialog;

		public GameObject m_genericButtonPrefab;

		public GameObject m_lockedLevelRowPanel;

		public GameObject m_purchaseProductConfirmDialog;

		public GameObject m_purchaseLootcrateConfirmDialog;

		public GameObject m_lpaUnlockDialog;

		public GameObject m_snoutCoinButtonPrefab;

		public GameObject m_scrapButtonPrefab;


		public GameObject m_starCountInfoPrefab;

		public GameObject m_roadHogsUnlockDialog;

		public GameObject m_dailyChallengeDialog;

		public GameObject m_getMoreScrapDialog;

		public DailyChallengeData m_dailyChallengeData;

		public List<GameObject> m_lootCrates;

		public List<GameObject> m_lootCrateLargeIcons;

		public GameObject m_lootcrateOpenDialog;

		public GameObject m_partListing;

		public GameObject m_workshopIntroduction;

		public CakeRaceData m_cakeRaceData;

		public GameObject m_resourceBar;

		public GameObject m_cakeRaceLockedPopup;

		public GameObject m_cakeRaceUnlockedPopup;

		public GameObject m_noFreeCrateSlotsPopup;

		public GameObject m_superGlueIcon;

		public GameObject m_superMagnetIcon;

		public GameObject m_superMechanicIcon;

		public GameObject m_nightVisionIcon;

		public GameObject m_turboChargeIcon;

		public GameObject m_tutorialPointer;

		public GameObject m_tutorialPointerClick;

		public GameObject m_xpParticlesSmall;

		public GameObject m_xpParticlesMedium;

		public GameObject m_xpParticlesLarge;

		public GameObject m_lootCrateGraphicsSpawner;

		public GameObject m_cakeRaceBombParticles;

		public GameObject m_alienPartParticles;

		public GameObject m_heartParticles;

		public GameObject m_kingsFavoriteDialog;

		// Lookups only, never enumerated: no order depends on the ID's hash.
		private Dictionary<ResourceId, PartReaction> m_partReactions;

		public class PartReaction
		{
			public PartReaction(float fun, float fear)
			{
				this.fun = fun;
				this.fear = fear;
			}

			public float fun;

			public float fear;
		}

		public static GameData Current
		{
			get
			{
				if (s_current)
				{
					return s_current;
				}
				s_current = Singleton<GameManager>.Instance.gameData;
				return s_current;
			}
		}

#if UNITY_EDITOR
		// PartSampleTestSupport swaps the GameData the scene reads for a copy
		// whose sounds are stand-ins. The samples run only in the Editor, so
		// the hook is compiled only there and the player IL does not change.
		internal static GameData CurrentForTests
		{
			get => s_current;
			set => s_current = value;
		}
#endif

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_current = null;
		}

		private static GameData s_current;
	}
}
