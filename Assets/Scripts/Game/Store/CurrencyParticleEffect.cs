using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Store
{
	public class CurrencyParticleEffect : MonoBehaviour
	{
		private void Awake()
		{
			hitAudioSources = new List<AudioSource>();
			flyAudioSources = new List<AudioSource>();
			originalMoveTargetSize = moveTarget.localScale;
		}

		private void OnDisable()
		{
			if (currencyParticles == null)
			{
				return;
			}
			for (int i = 0; i < currencyParticles.Count; i++)
			{
				if (currencyParticles[i].tf != null)
				{
					currencyParticles[i].Destroy();
				}
			}
			currencyParticles = null;
			targetCurrencyButton.UpdateAmount(false);
		}

		public void SetTarget(ICurrencyParticleEffectTarget softCurrencyButton)
		{
			targetCurrencyButton = softCurrencyButton;
		}

		public void AddParticle(Vector3 position, Vector3 velocity, float delay = 0f, System.Random random = null)
		{
			if (delay > 0.01f)
			{
				StartCoroutine(DelayAddParticle(position, velocity, delay, random));
				return;
			}
			if (particlePrefab == null)
			{
				return;
			}
			if (currencyParticles == null)
			{
				currencyParticles = new List<CurrencyParticle>();
			}
			position.z = moveTarget.position.z + 0.1f;
			GameObject gameObject = Instantiate<GameObject>(particlePrefab, position, Quaternion.identity);
			currencyParticles.Add(new CurrencyParticle(gameObject.transform, velocity, random));
			StartCoroutine(DelayFlySound(0.1f, random));
		}

		private IEnumerator DelayFlySound(float delay, System.Random random)
		{
			yield return WaitForRealSeconds(delay);
			PlayRandomParticleFlySound(random);
			yield break;
		}

		public void AddParticle(Transform target, Vector3 velocity, float delay = 0f, System.Random random = null)
		{
			if (delay > 0.01f)
			{
				StartCoroutine(DelayAddParticle(target, velocity, delay, random));
				return;
			}
			AddParticle(target.position, velocity, 0f, random);
		}

		private IEnumerator DelayAddParticle(Vector3 position, Vector3 velocity, float delay, System.Random random)
		{
			yield return WaitForRealSeconds(delay);
			AddParticle(position, velocity, 0f, random);
			yield break;
		}

		private IEnumerator DelayAddParticle(Transform target, Vector3 velocity, float delay, System.Random random)
		{
			yield return WaitForRealSeconds(delay);
			if (target != null)
			{
				AddParticle(target.position, velocity, 0f, random);
			}
			yield break;
		}

		private void Update()
		{
			if (moveTarget == null)
			{
				return;
			}
			moveTarget.localScale = Vector3.Lerp(moveTarget.localScale, originalMoveTargetSize, GameTime.RealTimeDelta * 5f);
			if (currencyParticles == null)
			{
				return;
			}
			int finishedCount = 0;
			for (int i = 0; i < currencyParticles.Count; i++)
			{
				if (currencyParticles[i].tf != null)
				{
					Vector3 vector = moveTarget.position - currencyParticles[i].tf.position;
					float distance = Vector3.Distance(currencyParticles[i].tf.position, moveTarget.position);
					float d = velocityCurve.Evaluate(currencyParticles[i].totalLifeTime);
					currencyParticles[i].velocity = Vector3.Lerp(currencyParticles[i].velocity, vector.normalized * d, GameTime.RealTimeDelta * 4f);
					currencyParticles[i].Update();
					if (distance < 1f)
					{
						PlayRandomCurrencyHitSound(currencyParticles[i].random);
						currencyParticles[i].Destroy();
						finishedCount++;
						targetCurrencyButton.CurrencyParticleAdded(1);
						moveTarget.localScale = originalMoveTargetSize * 1.3f;
						if (collectParticleEffect != null)
						{
							collectParticleEffect.Emit(5);
						}
					}
				}
				else
				{
					finishedCount++;
				}
			}
			if (finishedCount == currencyParticles.Count)
			{
				currencyParticles = null;
				targetCurrencyButton.UpdateAmount(false);
			}
		}

		private void PlayRandomCurrencyHitSound(System.Random random)
		{
			if (lastPlayedHitSound + hitSoundCooldown > Time.realtimeSinceStartup)
			{
				return;
			}
			lastPlayedHitSound = Time.realtimeSinceStartup;
			int activeSoundCount = 0;
			if (hitAudioSources.Count > 0)
			{
				for (int i = hitAudioSources.Count - 1; i >= 0; i--)
				{
					if (hitAudioSources[i] == null)
					{
						hitAudioSources.RemoveAt(i);
						i++;
						break;
					}
					activeSoundCount++;
				}
			}
			if (activeSoundCount < 5)
			{
				hitAudioSources.Add(PlayRandomSound(targetCurrencyButton.GetHitSounds(), random));
			}
		}

		private void PlayRandomParticleFlySound(System.Random random)
		{
			if (lastPlayedFlySound + flySoundCooldown > Time.realtimeSinceStartup)
			{
				return;
			}
			lastPlayedFlySound = Time.realtimeSinceStartup;
			int activeSoundCount = 0;
			if (flyAudioSources.Count > 0)
			{
				for (int i = flyAudioSources.Count - 1; i >= 0; i--)
				{
					if (flyAudioSources[i] == null)
					{
						flyAudioSources.RemoveAt(i);
						i++;
						break;
					}
					activeSoundCount++;
				}
			}
			if (activeSoundCount < 5)
			{
				flyAudioSources.Add(PlayRandomSound(targetCurrencyButton.GetFlySounds(), random));
			}
		}

		private AudioSource PlayRandomSound(AudioSource[] audioSources, System.Random random)
		{
			if (audioSources != null && audioSources.Length > 0)
			{
				// A caller with its own generator keeps this cosmetic pick off the
				// global sequence that the contraption seed comes from.
				int soundIndex = (random != null) ? random.Next(0, audioSources.Length) : UnityEngine.Random.Range(0, audioSources.Length);
				return Singleton<AudioManager>.Instance.Play2dEffect(audioSources[soundIndex]);
			}
			return null;
		}

		private void OnDestroy()
		{
			if (currencyParticles == null)
			{
				return;
			}
			for (int i = 0; i < currencyParticles.Count; i++)
			{
				if (currencyParticles[i] != null && currencyParticles[i].tf != null)
				{
					Destroy(currencyParticles[i].tf.gameObject);
				}
			}
			currencyParticles = null;
		}

		private IEnumerator WaitForRealSeconds(float seconds)
		{
			float stopTime = Time.realtimeSinceStartup + seconds;
			while (stopTime > Time.realtimeSinceStartup)
			{
				yield return null;
			}
			yield break;
		}

		[SerializeField]
		private GameObject particlePrefab;

		[SerializeField]
		private Transform moveTarget;

		[SerializeField]
		private ParticleSystem collectParticleEffect;

		[SerializeField]
		private AnimationCurve velocityCurve;

		private List<CurrencyParticle> currencyParticles;

		private ICurrencyParticleEffectTarget targetCurrencyButton;

		private Vector3 originalMoveTargetSize = Vector3.one;

		private List<AudioSource> hitAudioSources;

		private List<AudioSource> flyAudioSources;

		private float hitSoundCooldown = 0.2f;

		private float lastPlayedHitSound;

		private float flySoundCooldown = 0.2f;

		private float lastPlayedFlySound;

		private class CurrencyParticle
		{
			public CurrencyParticle(Transform _tf, Vector3 _velocity, System.Random _random)
			{
				tf = _tf;
				velocity = _velocity;
				random = _random;
				totalLifeTime = 0f;
			}

			public void Update()
			{
				if (tf)
				{
					tf.position += velocity * GameTime.RealTimeDelta;
				}
				totalLifeTime += GameTime.RealTimeDelta;
			}

			public void Destroy()
			{
				UnityEngine.Object.Destroy(tf.gameObject);
			}

			public System.Random random;

			public Transform tf;

			public Vector3 velocity;

			public float totalLifeTime;
		}
	}
}
