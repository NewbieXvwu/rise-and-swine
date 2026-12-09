using System.Collections;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Store
{
	public class SoftCurrencyButton : MonoBehaviour, ICurrencyParticleEffectTarget
	{
		public float ScreenPlacementFromTop
		{
			get
			{
				return screenPlacementFromTop;
			}
		}

		public float ScreenPlacementFromBottom
		{
			get
			{
				return screenPlacementFromBottom;
			}
		}

		public ScreenPlacement Placement
		{
			get
			{
				return screenPlacement;
			}
		}

		public CurrencyParticleEffect CurrencyEffect
		{
			get
			{
				return currencyEffect;
			}
		}

		protected virtual void ButtonAwake()
		{
		}

		private void Awake()
		{
			currencyEffect = GetComponent<CurrencyParticleEffect>();
			screenPlacement = GetComponent<ScreenPlacement>();
			if (currencyEffect)
			{
				currencyEffect.SetTarget(this);
			}
			shinyEffect = transform.Find("SoftCurrencyIcon/Shiny");
			plusIcon = transform.Find("PlusIcon");
			ShowButton(false);
			ButtonAwake();
			EventManager.Connect(new EventManager.OnEvent<PlayerChangedEvent>(OnPlayerChanged));
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<PlayerChangedEvent>(OnPlayerChanged));
		}

		protected virtual void OnPlayerChanged(PlayerChangedEvent data)
		{
			UpdateAmount(true);
		}

		protected virtual void ButtonEnabled()
		{
		}

		private void OnEnable()
		{
			nextUpdate = Time.realtimeSinceStartup + 2f;
			UpdateAmount(true);
			ButtonEnabled();
		}

		protected virtual void ButtonDisabled()
		{
		}

		private void OnDisable()
		{
			isShining = false;
			if (shinyEffect != null)
			{
				shinyEffect.localScale = Vector3.one * 0.001f;
			}
			ButtonDisabled();
		}

		protected virtual int GetCurrencyCount()
		{
			return 0;
		}

		public void UpdateAmount(bool forceUpdate = false)
		{
			if (labels == null || !GameProgress.Initialized)
			{
				return;
			}
			snapCounter = false;
			targetAmount = GetCurrencyCount();
			nextUpdate = Time.realtimeSinceStartup;
			if (forceUpdate)
			{
				currentAmount = targetAmount;
				TextMeshHelper.UpdateTextMeshes(labels, string.Format("{0}", currentAmount), false);
			}
		}

		private IEnumerator ShinyEffect()
		{
			if (isShining || shinyEffect == null)
			{
				yield break;
			}
			isShining = true;
			float fade = 0f;
			while (fade < 1f)
			{
				fade += Time.deltaTime;
				shinyEffect.localEulerAngles = Vector3.forward * fade * 540f;
				if (fade <= 0.5f)
				{
					shinyEffect.localScale = Vector3.Lerp(Vector3.one * 0.001f, Vector3.one, fade * 2f);
				}
				else
				{
					shinyEffect.localScale = Vector3.Lerp(Vector3.one, Vector3.one * 0.001f, (fade - 0.5f) * 2f);
				}
				yield return null;
			}
			shinyEffect.localScale = Vector3.one * 0.001f;
			yield return new WaitForSeconds(UnityEngine.Random.Range(10f, 15f));
			isShining = false;
			yield break;
		}

		public virtual AudioSource[] GetHitSounds()
		{
			return null;
		}

		public virtual AudioSource[] GetFlySounds()
		{
			return null;
		}

		protected virtual AudioSource GetLoopSound()
		{
			return null;
		}

		private void PlayLoopSound()
		{
			if (counterLoopSource == null)
			{
				AudioSource loopSound = GetLoopSound();
				if (loopSound != null)
				{
					counterLoopSource = Singleton<AudioManager>.Instance.SpawnLoopingEffect(loopSound, transform).GetComponent<AudioSource>();
				}
			}
			int amountDifference = targetAmount - currentAmount;
			float b;
			if (amountDifference > 0)
			{
				b = 1.5f;
			}
			else
			{
				b = 0.8f;
			}
			if (counterLoopSource != null)
			{
				counterLoopSource.pitch = Mathf.Lerp(counterLoopSource.pitch, b, Time.deltaTime);
			}
		}

		private void StopLoopSound()
		{
			if (counterLoopSource != null)
			{
				GameObject gameObject = counterLoopSource.gameObject;
				Singleton<AudioManager>.Instance.RemoveLoopingEffect(ref gameObject);
				counterLoopSource.pitch = 1f;
				counterLoopSource = null;
			}
		}

		public static int GetDeltaAmount(int current, int target)
		{
			int difference = Mathf.Abs(target - current);
			int result = 1;
			if (difference > 1000)
			{
				result = UnityEngine.Random.Range(500, 1000);
			}
			else if (difference > 100)
			{
				result = UnityEngine.Random.Range(50, 100);
			}
			else if (difference > 20)
			{
				result = UnityEngine.Random.Range(10, 20);
			}
			else if (difference > 5)
			{
				result = UnityEngine.Random.Range(1, 5);
			}
			return result;
		}

		protected virtual void OnUpdate()
		{
		}

		private void Update()
		{
			if (!isShining)
			{
				StartCoroutine(ShinyEffect());
			}
			if (currentAmount != targetAmount && Time.realtimeSinceStartup >= nextUpdate && labels != null)
			{
				nextUpdate = Time.realtimeSinceStartup + SoftCurrencyButton.updateInterval;
				int deltaAmount = SoftCurrencyButton.GetDeltaAmount(currentAmount, targetAmount);
				if (currentAmount < targetAmount)
				{
					currentAmount += deltaAmount;
				}
				else if (currentAmount > targetAmount)
				{
					currentAmount -= deltaAmount;
				}
				for (int i = 0; i < labels.Length; i++)
				{
					labels[i].text = string.Format("{0}", currentAmount);
				}
			}
			if (targetAmount - currentAmount != 0)
			{
				PlayLoopSound();
			}
			else
			{
				StopLoopSound();
			}
			OnUpdate();
		}

		public virtual void AddParticles(GameObject target, int amount, float delay = 0f, float burstRate = 0f, System.Random random = null)
		{
			// Every burst sets the counter mode for its own coins.
			snapCounter = random != null;
			if (currencyEffect == null)
			{
				return;
			}
			float delayOffset = 0f;
			for (int i = 0; i < amount; i++)
			{
				if (!Mathf.Approximately(burstRate, 0f) && burstRate > 0f)
				{
					delayOffset += 1f / burstRate;
				}
				Vector2 velocity;
				if (random == null)
				{
					velocity = UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(20f, 25f);
				}
				else
				{
					// A caller that can run next to gameplay supplies its own generator:
					// this burst is cosmetic and must not advance the global sequence the
					// contraption seed is drawn from.
					double angle = random.NextDouble() * System.Math.PI * 2.0;
					float distance = 20f + (float)random.NextDouble() * 5f;
					velocity = new Vector2((float)System.Math.Cos(angle), (float)System.Math.Sin(angle)) * distance;
				}
				currencyEffect.AddParticle(target.transform, velocity, delay + delayOffset, random);
			}
		}

		public void CurrencyParticleAdded(int amount = 1)
		{
			targetAmount += amount;
			if (snapCounter)
			{
				// A burst with its own generator shows its total at once: the counter
				// roll picks a random step, which would advance the global sequence the
				// contraption seed comes from.
				currentAmount = targetAmount;
				nextUpdate = Time.realtimeSinceStartup;
				if (labels != null)
				{
					TextMeshHelper.UpdateTextMeshes(labels, string.Format("{0}", currentAmount), false);
				}
			}
		}

		public void EnableButton(bool enable)
		{
			if (plusIcon != null)
			{
				plusIcon.gameObject.SetActive(enable);
			}
			if (GetComponent<Collider>() != null)
			{
				GetComponent<Collider>().enabled = enable;
			}
			if (enable)
			{
				nextUpdate = Time.realtimeSinceStartup + 2f;
			}
		}

		public virtual void ShowButton(bool show = true)
		{
			UpdateAmount(true);
		}

		public void RecoverToPreviousPosition()
		{
		}

		public void SetCurrencyButton(Transform target, Position pos, bool enableButton)
		{
			EnableButton(enableButton);
			ShowButton(true);
		}

		[SerializeField]
		protected float screenPlacementFromTop = 1f;

		[SerializeField]
		protected float screenPlacementFromBottom = 2f;

		[SerializeField]
		protected TextMeshPro[] labels;

		private int targetAmount;

		private int currentAmount;

		public static float updateInterval = 0.02f;

		protected float nextUpdate;

		private ScreenPlacement screenPlacement;

		protected CurrencyParticleEffect currencyEffect;

		private Transform shinyEffect;

		private Transform plusIcon;

		private AudioSource counterLoopSource;

		public Vector3 lastLocalPosition = Vector3.zero;

		private Vector3 previousPosition = Vector3.zero;

		private bool isShining;

		private bool snapCounter;

		public enum Position
		{
			None,
			Top,
			Bottom
		}
	}
}
