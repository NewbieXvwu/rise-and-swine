using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using UnityEngine;

namespace RiseAndSwine.CakeRace
{
	/// <summary>A cake in a cake race track. The player or the replayed opponent can collect it; CollectedByOtherPlayer says the opponent got it first.</summary>
	public class Cake : OneTimeCollectable
	{
		public event OnCakeCollectedHandler OnCakeCollected;

		public int CakeIndex
		{
			get
			{
				return m_cakeIndex;
			}
		}

		public bool CollectedByOtherPlayer { get; private set; }

		protected override string GetNameKey()
		{
			return string.Format("Cake{0}", m_cakeIndex);
		}

		private void Awake()
		{
			m_cakeIndex = Cake.s_cakeCount++;
			CollectedByOtherPlayer = false;
		}

		protected override void Start()
		{
			base.Start();
			isDynamic = false;
		}

		protected override void OnDestroy()
		{
			base.OnDestroy();
			Cake.s_cakeCount--;
		}

		public override void Collect()
		{
			if (WPFMonoBehaviour.levelManager.gameState != LevelManager.GameState.Running || collected)
			{
				return;
			}
			if (collectedEffect)
			{
				Instantiate<ParticleSystem>(collectedEffect, transform.position, transform.rotation);
			}
			AudioManager audioManager = Singleton<AudioManager>.Instance;
			audioManager.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.bonusBoxCollected);
			collected = true;
			DisableGoal(true);
			EventManager.Send(default(ObjectiveAchieved));
			OnCollected();
		}

		public override void OnCollected()
		{
			if (OnCakeCollected != null)
			{
				OnCakeCollected(this);
			}
		}

		public void Reset()
		{
			DisableGoal(false);
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			Cake.s_cakeCount = 0;
		}

		private static int s_cakeCount;

		private int m_cakeIndex;
	}
}
