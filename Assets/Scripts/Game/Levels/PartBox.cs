using RiseAndSwine.Core;
using RiseAndSwine.Messages;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class PartBox : OneTimeCollectable, IDataLoadedReceiver
	{
		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			PartBox.onCollected = null;
		}

		public static event Collected onCollected;

		public event Collect onCollect;

		public string TutorialShownKey
		{
			get
			{
				// The save name of the serialized enum, not of Id: a value
				// without an ID (MAX, a number no member has) keeps its own key,
				// as ToString() gave it.
				return ProgressKeys.PartTutorialShown(LegacyPartIds.SaveName(partType));
			}
		}

		/// <summary>The resource ID of <see cref="partType" />, the part the box gives.</summary>
		public ResourceId Id
		{
			get
			{
				return LegacyPartIds.ToId(partType);
			}
		}

		public void OnDataLoaded()
		{
			ResourceId id = Id;
			foreach (GameObject gameObject in WPFMonoBehaviour.gameData.m_parts)
			{
				BasePart component = gameObject.GetComponent<BasePart>();
				if (component.Id == id)
				{
					if (partSpriteParent == null)
					{
						partSpriteParent = new GameObject(string.Format("PartVisualisation_{0}", partType));
					}
					GameObject gameObject2 = Instantiate<GameObject>(component.m_constructionIconSprite.gameObject);
					gameObject2.layer = base.gameObject.layer;
					partSprite = gameObject2.transform;
					partSprite.name = "PartVisualisation";
					partSprite.parent = partSpriteParent.transform;
					partSprite.localPosition = Vector3.zero;
					partSprite.localRotation = Quaternion.identity;
					partSprite.GetComponent<Renderer>().enabled = false;
					if (collectAnimation != null)
					{
						AnimationPlayback animation = partSprite.gameObject.AddComponent<AnimationPlayback>();
						animation.PlayAutomatically = false;
						animation.AddClip(collectAnimation, collectAnimation.name);
					}
				}
			}
			if (GameProgress.HasKey(string.Format("{0}_star_{1}", Singleton<GameManager>.Instance.CurrentSceneName, NameKey), GameProgress.Location.Local, null) && !GameProgress.HasKey(string.Format("{0}_part_{1}", Singleton<GameManager>.Instance.CurrentSceneName, NameKey), GameProgress.Location.Local, null))
			{
				GameProgress.AddPartBox(Singleton<GameManager>.Instance.CurrentSceneName, NameKey);
				// The enum overload, as in TutorialShownKey.
				GameProgress.AddSandboxParts(Singleton<GameManager>.Instance.CurrentSceneName, partType, count, true);
			}
		}

		public override bool IsDisabled()
		{
			return false;
		}

		protected override string GetNameKey()
		{
			string result = string.Empty;
			if (transform.parent != null && transform.parent.name.Contains("FloatingPartBox"))
			{
				result = transform.parent.name;
			}
			else if (transform.parent != null && transform.parent.name == "PartBoxes")
			{
				result = name;
			}
			else
			{
				DisableGoal(true);
			}
			return result;
		}

		public override void OnCollected()
		{
			int sandboxStarCollectCount = GameProgress.GetSandboxStarCollectCount(Singleton<GameManager>.Instance.CurrentSceneName, NameKey);
			if (sandboxStarCollectCount <= 1)
			{
				int num = Singleton<GameConfigurationManager>.Instance.GetValue<int>("star_box_snout_value", "amount");
				if (num > 0 && !Singleton<BuildCustomizationLoader>.Instance.IsOdyssey)
				{
					GameProgress.AddSandboxStar(Singleton<GameManager>.Instance.CurrentSceneName, NameKey, true);
					num = ((!Singleton<DoubleRewardManager>.Instance.HasDoubleReward) ? num : (num * 2));
					GameProgress.AddSnoutCoins(num);
					Singleton<PlayerProgress>.Instance.AddExperience(PlayerProgress.ExperienceType.PartBoxCollectedSandbox);
					ShowXPParticles();
					for (int i = 0; i < num; i++)
					{
						SnoutCoinSingle.Spawn(transform.position - Vector3.forward, 1f * (float)i);
					}
				}
				else if (sandboxStarCollectCount < 1)
				{
					GameProgress.AddSandboxStar(Singleton<GameManager>.Instance.CurrentSceneName, NameKey, false);
				}
			}
			if (!isGhost)
			{
				GameProgress.AddPartBox(Singleton<GameManager>.Instance.CurrentSceneName, NameKey);
				GameProgress.AddSandboxParts(Singleton<GameManager>.Instance.CurrentSceneName, partType, count, true);
				if (partSprite != null)
				{
					partSpriteParent.transform.position = transform.position - Vector3.forward * 2f;
					partSprite.GetComponent<Renderer>().enabled = true;
					if (partSprite.GetComponent<AnimationPlayback>() != null && collectAnimation != null)
					{
						partSprite.GetComponent<AnimationPlayback>().Play(collectAnimation.name);
					}
				}
				if (tutoPage != null)
				{
					if (GameProgress.GetBool(TutorialShownKey, false, GameProgress.Location.Local, null))
					{
						showTutorial = false;
					}
					else
					{
						showTutorial = true;
					}
				}
			}
			if (PartBox.onCollected != null)
			{
				PartBox.onCollected();
			}
			if (onCollect != null)
			{
				onCollect(this);
			}
		}

		protected override void OnUIEvent(UIEvent data)
		{
			base.OnUIEvent(data);
			if (showTutorial && data.type == UIEvent.Type.Building)
			{
				WPFMonoBehaviour.levelManager.LevelCompleteTutorialBookPagePrefab = tutoPage;
				EventManager.Send(new UIEvent(UIEvent.Type.OpenTutorial));
				GameProgress.SetBool(TutorialShownKey, true, GameProgress.Location.Local);
				showTutorial = false;
			}
		}

		public BasePart.PartType partType;

		public int count;

		public GameObject tutoPage;

		public AnimationClip collectAnimation;

		private Transform partSprite;

		private GameObject partSpriteParent;

		private bool showTutorial;

		public delegate void Collected();

		public new delegate void Collect(PartBox sender);
	}
}
