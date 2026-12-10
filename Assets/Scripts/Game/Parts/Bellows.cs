using System;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	/// <summary>The bellows: a touch gives one puff of air in its direction.</summary>
	public class Bellows : BasePropulsion
	{
		// Default of the serialized boost; the prefab's value takes precedence.
		private const float DefaultBoostForce = 10f;

		private float InflateDuration
		{
			get
			{
				return (!m_alienBellow) ? INFLATE_DURATION : ALIEN_INFLATE_DURATION;
			}
		}

		public static bool HasAlienBellows
		{
			get
			{
				return Bellows.m_alienBellowCount > 0;
			}
		}

		public override bool CanBeEnabled()
		{
			return m_isConnected;
		}

		public override bool HasOnOffToggle()
		{
			return false;
		}

		public override bool IsEnabled()
		{
			return m_enabled;
		}

		public override BasePart.Direction EffectDirection()
		{
			return BasePart.Rotate(BasePart.Direction.Right, m_gridRotation);
		}

		public override void InitializeEngine()
		{
			m_isConnected = (contraption.ComponentPartCount(ConnectedComponent) > 1);
		}

		private void Start()
		{
			const float unstartedBoostTime = -1000f;
			m_timeBoostStarted = unstartedBoostTime;
			if (m_alienBellow)
			{
				Bellows.m_alienBellowCount++;
			}
		}

		private void OnDestroy()
		{
			if (m_alienBellow)
			{
				Bellows.m_alienBellowCount--;
			}
		}

		public void FixedUpdate()
		{
			float elapsed = Time.time - m_timeBoostStarted;
			const float timeUntilReinflation = 0.8f;
			if (elapsed > timeUntilReinflation + InflateDuration)
			{
				m_enabled = false;
				return;
			}
			if (elapsed < BOOST_DURATION)
			{
				m_enabled = true;
				float forceFactor = 1f - elapsed / BOOST_DURATION;
				forceFactor = 1f - forceFactor * forceFactor;
				float force = forceFactor * m_boostForce;
				Vector3 thrustDirection = transform.TransformDirection(m_direction);
				const float thrustApplicationOffset = 0.5f;
				Vector3 forcePosition = transform.position + thrustDirection * thrustApplicationOffset;
				Vector3 forceDirection = thrustDirection;
				CachedRigidbody.AddForceAtPosition(force * forceDirection, forcePosition, ForceMode.Force);
			}
			Vector3 scale = Vector3.one;
			scale.y *= Bellows.CompressionScale(elapsed);
			if (scaleTarget != null)
			{
				scaleTarget.localScale = scale;
			}
			else
			{
				transform.localScale = scale;
			}
		}

		protected override void OnTouch()
		{
			if (!m_isConnected)
			{
				return;
			}
			float elapsed = Time.time - m_timeBoostStarted;
			const float timeUntilReinflation = 0.8f;
			if (elapsed < timeUntilReinflation + InflateDuration)
			{
				return;
			}
			m_timeBoostStarted = Time.time;
			if (HasTag("Fart"))
			{
				Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.bellowsFarts, transform.position);
			}
			if (HasTag("Alien_part"))
			{
				Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.alienBellows, transform.position);
			}
			else
			{
				Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.bellowsPuff, transform.position);
			}
			smokeEmitter.Emit(UnityEngine.Random.Range(1, 2));
		}

		public static float CompressionScale(float time)
		{
			float compression = 0f;
			const float timeUntilReinflation = 0.8f;
			if (time < BOOST_DURATION)
			{
				compression = time / BOOST_DURATION;
			}
			else if (time < timeUntilReinflation)
			{
				compression = 1f;
			}
			else if (time < timeUntilReinflation + ((!Bellows.HasAlienBellows) ? INFLATE_DURATION : ALIEN_INFLATE_DURATION))
			{
				compression = 1f - (time - BOOST_DURATION - WAIT_DURATION) / ((!Bellows.HasAlienBellows) ? INFLATE_DURATION : ALIEN_INFLATE_DURATION);
			}
			return Mathf.Lerp(1f, COMPRESSED_SCALE, compression);
		}

		public Vector3 m_direction = Vector3.up;

		public bool m_enabled;

		[SerializeField]
		private bool m_alienBellow;

		public float m_boostForce = DefaultBoostForce;

		public const float BOOST_DURATION = 0.5f;

		public const float WAIT_DURATION = 0.3f;

		public const float INFLATE_DURATION = 0.3f;

		public const float ALIEN_INFLATE_DURATION = 0.15f;

		public const float COMPRESSED_SCALE = 0.3f;

		public ParticleSystem smokeEmitter;

		public Transform scaleTarget;

		protected float m_timeBoostStarted;

		protected float m_currentScale;

		private bool m_isConnected;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			Bellows.m_alienBellowCount = 0;
		}

		private static int m_alienBellowCount;
	}
}
