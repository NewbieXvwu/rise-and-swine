using UnityEngine;

namespace CakeRace
{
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
				UnityEngine.Object.Instantiate<ParticleSystem>(collectedEffect, base.transform.position, base.transform.rotation);
			}
			AudioManager instance = Singleton<AudioManager>.Instance;
			instance.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.bonusBoxCollected);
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

		private static int s_cakeCount;

		private int m_cakeIndex;

		private float m_maxDistance;
	}
}
