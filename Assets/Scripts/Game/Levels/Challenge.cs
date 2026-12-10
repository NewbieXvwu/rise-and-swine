using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	/// <summary>The base of a level's star challenges. Each challenge says whether it is completed; the list holds the challenges of the loaded level.</summary>
	public abstract class Challenge : WPFMonoBehaviour
	{
		public static List<Challenge> Challenges
		{
			get
			{
				return Challenge.s_challenges;
			}
		}

		public virtual ChallengeType Type
		{
			get
			{
				return Challenge.ChallengeType.DontUseParts;
			}
		}

		protected virtual void Awake()
		{
			Challenge.s_challenges.Add(this);
			Refresh();
		}

		protected virtual void OnDestroy()
		{
			Challenge.s_challenges.Remove(this);
			Refresh();
		}

		private void Refresh()
		{
			Challenge.s_challenges.Sort(new ChallengeOrder());
			for (int i = 0; i < Challenge.s_challenges.Count; i++)
			{
				Challenge.s_challenges[i].m_challengeNumber = i + 1;
			}
		}

		public int ChallengeNumber
		{
			get
			{
				return m_challengeNumber;
			}
			set
			{
				m_challengeNumber = value;
			}
		}

		public List<IconPlacement> Icons
		{
			get
			{
				return m_icons;
			}
		}

		public abstract bool IsCompleted();

		public virtual float TimeLimit()
		{
			return 0f;
		}

		public List<IconPlacement> m_icons;

		public GameObject m_tutorialBookPage;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			Challenge.s_challenges = new List<Challenge>();
		}

		private static List<Challenge> s_challenges = new List<Challenge>();

		[SerializeField]
		private int m_challengeNumber;

		/// <summary>The kinds of star challenge.</summary>
		public enum ChallengeType
		{
			DontUseParts,
			Time,
			PerfectFlight,
			Transport,
			Box,
			Max
		}

		/// <summary>Orders challenges by GameObject name, the order the level screens list them in.</summary>
		public class ChallengeOrder : IComparer<Challenge>
		{
			public int Compare(Challenge obj1, Challenge obj2)
			{
				return string.Compare(obj1.name, obj2.name);
			}
		}

		/// <summary>Where a challenge's icon is drawn and at what scale.</summary>
		[Serializable]
		public class IconPlacement
		{
			public Vector3 position;

			public float scale = 1f;

			public GameObject icon;
		}
	}
}
