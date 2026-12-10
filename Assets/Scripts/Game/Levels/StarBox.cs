using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	/// <summary>A box that gives a star when the contraption collects it.</summary>
	public class StarBox : OneTimeCollectable
	{
		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			StarBox.onCollected = null;
			StarBox.starBoxes = new List<StarBox>();
		}

		public static event Collected onCollected;

		public event Collected onCollect;

		public static List<StarBox> StarBoxes
		{
			get
			{
				return StarBox.starBoxes;
			}
		}

		protected virtual void Awake()
		{
			StarBox.starBoxes.Add(this);
		}

		protected override void OnDestroy()
		{
			base.OnDestroy();
			StarBox.starBoxes.Remove(this);
		}

		public override bool IsDisabled()
		{
			return false;
		}

		protected override string GetNameKey()
		{
			string result = string.Empty;
			if (transform.parent != null && transform.parent.name.Contains("FloatingStarBox"))
			{
				result = transform.parent.name;
			}
			else if (transform.parent && transform.parent.name == "StarBoxes")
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
				int snoutReward = Singleton<GameConfigurationManager>.Instance.GetValue<int>("star_box_snout_value", "amount");
				if (snoutReward > 0 && !Singleton<BuildCustomizationLoader>.Instance.IsOdyssey)
				{
					GameProgress.AddSandboxStar(Singleton<GameManager>.Instance.CurrentSceneName, NameKey, true);
					snoutReward = ((!Singleton<DoubleRewardManager>.Instance.HasDoubleReward) ? snoutReward : (snoutReward * 2));
					GameProgress.AddSnoutCoins(snoutReward);
					Singleton<PlayerProgress>.Instance.AddExperience(PlayerProgress.ExperienceType.StarBoxCollectedSandbox);
					ShowXPParticles();
					for (int i = 0; i < snoutReward; i++)
					{
						SnoutCoinSingle.Spawn(transform.position - Vector3.forward, 1f * (float)i);
					}
				}
				else if (sandboxStarCollectCount < 1)
				{
					GameProgress.AddSandboxStar(Singleton<GameManager>.Instance.CurrentSceneName, NameKey, false);
				}
			}
			if (StarBox.onCollected != null)
			{
				StarBox.onCollected();
			}
			if (onCollect != null)
			{
				onCollect();
			}
		}

		private static List<StarBox> starBoxes = new List<StarBox>();

		/// <summary>Called when a star box is collected.</summary>
		public delegate void Collected();
	}
}
