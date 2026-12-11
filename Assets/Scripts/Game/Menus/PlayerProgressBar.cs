using System;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Messages;
using RiseAndSwine.Modding;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class PlayerProgressBar : MonoBehaviour, ICurrencyParticleEffectTarget, IEnableButtonReceiver, IDisableButtonReceiver
	{
		// Experience particles fly out in a random direction at a random speed in
		// this range. Particles sent from a target transform spread wider than
		// ones sent from a position.
		private const float TargetParticleMinSpeed = 5f;

		private const float PositionParticleMinSpeed = 20f;

		private const float ParticleMaxSpeed = 25f;

		// The fill meter never shrinks to zero width.
		private const float MinFillRatio = 0.001f;

		// Width of the fill meter at full experience.
		private const float FullFillScale = 15f;

		public static PlayerProgressBar Instance
		{
			get
			{
				return PlayerProgressBar.instance;
			}
		}

		public bool CanLevelUp
		{
			set
			{
				canLevelUp = value;
				if (canLevelUp && currentState == PlayerProgressBar.State.WaitingLevelInactive)
				{
					SetState(PlayerProgressBar.State.WaitingLevelActive);
				}
				else if (!canLevelUp && currentState == PlayerProgressBar.State.WaitingLevelActive)
				{
					SetState(PlayerProgressBar.State.WaitingLevelInactive);
				}
			}
		}

		public bool Visible
		{
			get
			{
				return ResourceBar.Instance.IsItemActive(ResourceBar.Item.PlayerProgress);
			}
		}

		public bool Enabled
		{
			get
			{
				return ResourceBar.Instance.IsItemEnabled(ResourceBar.Item.PlayerProgress);
			}
		}

		private void Awake()
		{
			PlayerProgressBar.instance = this;
			currentState = PlayerProgressBar.State.None;
			SetState(PlayerProgressBar.State.Regular);
			resourceBarItem = GetComponent<ResourceBarItem>();
			effect = GetComponent<CurrencyParticleEffect>();
			effect.SetTarget(this);
			maxFill = experienceFillMeter.localScale.x;
			EventManager.Connect(this, new EventManager.OnEvent<PlayerProgressEvent>(OnPlayerProgress));
			EventManager.Connect(this, new EventManager.OnEvent<UIEvent>(OnReceivedUIEvent));
			EventManager.Connect(this, new EventManager.OnEvent<LevelLoadedEvent>(OnLevelLoaded));
			EventManager.Connect(this, new EventManager.OnEvent<PlayerChangedEvent>(OnPlayerChanged));
		}

		private void OnPlayerChanged(PlayerChangedEvent data)
		{
			delayUpdate = false;
			SetState(PlayerProgressBar.State.Regular);
			UpdateAmount(true);
		}

		private void OnEnable()
		{
			nextUpdate = Time.realtimeSinceStartup + 2f;
			UpdateAmount(true);
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<PlayerProgressEvent>(OnPlayerProgress));
			EventManager.Disconnect(new EventManager.OnEvent<UIEvent>(OnReceivedUIEvent));
			EventManager.Disconnect(new EventManager.OnEvent<LevelLoadedEvent>(OnLevelLoaded));
			EventManager.Disconnect(new EventManager.OnEvent<PlayerChangedEvent>(OnPlayerChanged));
		}

		private void OnPlayerProgress(PlayerProgressEvent data)
		{
			if (!delayUpdate)
			{
				targetExperience = data.experience;
			}
			currentRealExperience = data.experience;
		}

		private void OnReceivedUIEvent(UIEvent data)
		{
			ResourceBar resourceBar = ResourceBar.Existing;
			if (resourceBar == null || !Singleton<GameManager>.IsInstantiated())
			{
				return;
			}
			if (Singleton<GameManager>.Instance.GetGameState() == GameManager.GameState.MainMenu)
			{
				resourceBar.ShowItem(ResourceBar.Item.PlayerProgress, false, false);
				return;
			}
			UIEvent.Type eventType = data.type;
			if (eventType != UIEvent.Type.OpenedLootWheel)
			{
				if (eventType == UIEvent.Type.ClosedLootWheel)
				{
					if (Singleton<PlayerProgress>.Instance.LevelUpPending && resourceBar.IsItemEnabled(ResourceBar.Item.PlayerProgress))
					{
						SetState(PlayerProgressBar.State.WaitingLevelActive);
					}
					else if (Singleton<PlayerProgress>.Instance.LevelUpPending && !resourceBar.IsItemEnabled(ResourceBar.Item.PlayerProgress))
					{
						SetState(PlayerProgressBar.State.WaitingLevelInactive);
					}
					else
					{
						SetState(PlayerProgressBar.State.Regular);
					}
				}
			}
			else
			{
				SetState(PlayerProgressBar.State.Regular);
				UpdateAmount(true);
			}
		}

		private void OnLevelLoaded(LevelLoadedEvent data)
		{
			GameManager.GameState currentGameState = data.currentGameState;
			if (currentGameState == GameManager.GameState.MainMenu)
			{
				UpdateAmount(true);
			}
			UpdateAmount(false);
		}

		public void LevelUp()
		{
			Singleton<PlayerProgress>.Instance.CheckLevelUp();
		}

		public void DelayUpdate()
		{
			delayUpdate = true;
		}

		public void AddParticles(GameObject target, int amount, float delay = 0f, float burstRate = 0f, Action<bool> onFinished = null)
		{
			delayUpdate = false;
			if (effect == null)
			{
				return;
			}
			float particleDelay = 0f;
			for (int i = 0; i < amount; i++)
			{
				if (!Mathf.Approximately(burstRate, 0f) && burstRate > 0f)
				{
					particleDelay += 1f / burstRate;
				}
				effect.AddParticle(target.transform, UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(TargetParticleMinSpeed, ParticleMaxSpeed), delay + particleDelay);
			}
			if (onFinished != null)
			{
				particlesRemaining = amount;
				this.onFinished = onFinished;
			}
		}

		public void AddParticles(Vector3 position, int amount, float delay = 0f, float burstRate = 0f, Action<bool> onFinished = null)
		{
			delayUpdate = false;
			if (effect == null)
			{
				return;
			}
			float particleDelay = 0f;
			for (int i = 0; i < amount; i++)
			{
				if (!Mathf.Approximately(burstRate, 0f) && burstRate > 0f)
				{
					particleDelay += 1f / burstRate;
				}
				effect.AddParticle(position, UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(PositionParticleMinSpeed, ParticleMaxSpeed), delay + particleDelay);
			}
			if (onFinished != null)
			{
				particlesRemaining = amount;
				this.onFinished = onFinished;
			}
		}

		private void Update()
		{
			if (!Singleton<PlayerProgress>.IsInstantiated())
			{
				return;
			}
			if (currentExperience == Singleton<PlayerProgress>.Instance.ExperienceToNextLevel && Singleton<PlayerProgress>.Instance.LevelUpPending && currentState == PlayerProgressBar.State.Regular)
			{
				SetState((!ResourceBar.Instance.IsItemEnabled(ResourceBar.Item.PlayerProgress) || !canLevelUp) ? PlayerProgressBar.State.WaitingLevelInactive : PlayerProgressBar.State.WaitingLevelActive);
			}
			if (currentExperience != targetExperience && Time.realtimeSinceStartup >= nextUpdate && resourceBarItem.IsShowing && currentState == PlayerProgressBar.State.Regular)
			{
				nextUpdate = Time.realtimeSinceStartup + SoftCurrencyButton.updateInterval;
				int deltaAmount = SoftCurrencyButton.GetDeltaAmount(currentExperience, targetExperience);
				if (currentExperience < targetExperience)
				{
					currentExperience += deltaAmount;
				}
				else if (currentExperience > targetExperience)
				{
					currentExperience -= deltaAmount;
				}
				int experienceToNextLevel = Singleton<PlayerProgress>.Instance.ExperienceToNextLevel;
				int level = Singleton<PlayerProgress>.Instance.Level;
				currentExperience = Mathf.Min(currentExperience, experienceToNextLevel);
				TextMeshHelper.UpdateTextMeshes(levelLabel, level.ToString(), false);
				TextMeshHelper.UpdateTextMeshes(experienceLabel, string.Format("{0}/{1}", currentExperience, experienceToNextLevel), false);
				float fillRatio = Mathf.Clamp((float)currentExperience / (float)experienceToNextLevel, MinFillRatio, 1f);
				experienceFillMeter.localScale = Vector3.forward + Vector3.up + Vector3.right * fillRatio * maxFill;
			}
		}

		private void SetLevelUpText()
		{
			TextMeshHelper.UpdateTextMeshes(experienceLabel, "LOOT_WHEEL_TITLE", true);
		}

		private void EnableWobble(bool enable)
		{
			if (enable)
			{
				if (pulseAnimation)
				{
					pulseAnimation.Play();
				}
			}
			else
			{
				if (pulseAnimation)
				{
					pulseAnimation.Stop();
				}
				transform.localScale = Vector3.one;
			}
		}

		private void EnableShine(bool enable)
		{
			shine.SetActive(enable);
		}

		private void SetState(State state)
		{
			if (state == currentState)
			{
				return;
			}
			if (state != PlayerProgressBar.State.Regular)
			{
				if (state != PlayerProgressBar.State.WaitingLevelActive)
				{
					if (state == PlayerProgressBar.State.WaitingLevelInactive)
					{
						EnableWobble(false);
						EnableShine(true);
						SetLevelUpText();
					}
				}
				else
				{
					EnableWobble(true);
					EnableShine(true);
					SetLevelUpText();
				}
			}
			else
			{
				EnableWobble(false);
				EnableShine(false);
			}
			currentState = state;
		}

		public void CurrencyParticleAdded(int amount = 1)
		{
			targetExperience += amount;
			particlesRemaining = Mathf.Clamp(particlesRemaining - amount, 0, int.MaxValue);
			if (onFinished != null && particlesRemaining <= 0)
			{
				onFinished(Visible);
				UpdateAmount(true);
				onFinished = null;
			}
		}

		public void UpdateAmount(bool force = false)
		{
			if (!Singleton<PlayerProgress>.IsInstantiated())
			{
				return;
			}
			nextUpdate = Time.realtimeSinceStartup;
			targetExperience = currentRealExperience;
			if (force && currentState == PlayerProgressBar.State.Regular)
			{
				int experienceToNextLevel = Singleton<PlayerProgress>.Instance.ExperienceToNextLevel;
				currentRealExperience = Singleton<PlayerProgress>.Instance.Experience;
				targetExperience = currentRealExperience;
				currentExperience = targetExperience;
				TextMeshHelper.UpdateTextMeshes(levelLabel, Singleton<PlayerProgress>.Instance.Level.ToString(), false);
				if (Singleton<PlayerProgress>.Instance.LevelUpPending)
				{
					experienceFillMeter.localScale = Vector3.forward + Vector3.up + Vector3.right * maxFill;
					if (ResourceBar.Instance.IsItemEnabled(ResourceBar.Item.PlayerProgress) && canLevelUp)
					{
						SetState(PlayerProgressBar.State.WaitingLevelActive);
					}
					else
					{
						SetState(PlayerProgressBar.State.WaitingLevelInactive);
					}
				}
				else
				{
					TextMeshHelper.UpdateTextMeshes(experienceLabel, string.Format("{0}/{1}", targetExperience, experienceToNextLevel), false);
					float fillRatio = Mathf.Clamp((float)currentExperience / (float)experienceToNextLevel, MinFillRatio, 1f);
					experienceFillMeter.localScale = Vector3.forward + Vector3.up + Vector3.right * fillRatio * maxFill;
				}
			}
		}

		public void OnEnableButton(GameObject sender)
		{
			if (currentState == PlayerProgressBar.State.WaitingLevelInactive)
			{
				SetState(PlayerProgressBar.State.WaitingLevelActive);
			}
		}

		public void OnDisableButton(GameObject sender)
		{
			if (currentState == PlayerProgressBar.State.WaitingLevelActive)
			{
				SetState(PlayerProgressBar.State.WaitingLevelInactive);
			}
		}

		public AudioSource[] GetHitSounds()
		{
			return WPFMonoBehaviour.gameData.commonAudioCollection.xpGain;
		}

		public AudioSource[] GetFlySounds()
		{
			return WPFMonoBehaviour.gameData.commonAudioCollection.nutFly;
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			PlayerProgressBar.instance = null;
		}

		private static PlayerProgressBar instance;

		[SerializeField]
		private Transform experienceFillMeter;

		[SerializeField]
		private TextMeshPro[] experienceLabel;

		[SerializeField]
		private TextMeshPro[] levelLabel;

		[SerializeField]
		private AnimationPlayback pulseAnimation;

		[SerializeField]
		private GameObject shine;

		private float maxFill = FullFillScale;

		private bool delayUpdate;

		private Action<bool> onFinished;

		private bool canLevelUp = true;

		private int particlesRemaining;

		private CurrencyParticleEffect effect;

		private int targetExperience;

		private int currentExperience;

		private int currentRealExperience;

		private float nextUpdate;

		private ResourceBarItem resourceBarItem;

		private State currentState;

		private enum State
		{
			None,
			Regular,
			WaitingLevelActive,
			WaitingLevelInactive
		}
	}
}
