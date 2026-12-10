using System;
using System.Collections;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	public class LootWheelSpinner
	{
		// One full turn of the wheel, in degrees.
		private const float FullTurnDegrees = 360f;

		// The needle swings this many degrees when a slot edge passes it, at this
		// many full swings per second.
		private const float NeedleSwingDegrees = 80f;

		private const float NeedleSwingRate = 5f;

		public LootWheelSpinner(Rigidbody wheel, Transform needle, LootWheel.WheelSlot[] slots)
		{
			m_wheel = wheel;
			m_needle = needle;
			m_slots = slots;
			m_spinning = false;
			m_needleMovement = new AnimationCurve();
			m_needleMovement.AddKey(new Keyframe(0f, 0f));
			m_needleMovement.AddKey(new Keyframe(1f, 1f));
		}

		public bool IsSpinning
		{
			get
			{
				return m_spinning;
			}
		}

		private float WheelRotation
		{
			get
			{
				return m_wheel.rotation.eulerAngles.z;
			}
			set
			{
				m_wheel.rotation = Quaternion.Euler(new Vector3(0f, 0f, value));
			}
		}

		public void Spin(LootWheel.WheelSlot target, float initialSpin, float velocity, float deceleration, float tickingRate, Action OnSpinEnd)
		{
			const float slotEdgeMarginDegrees = 1.5f;
			float slotSpan = target.RotationBegin - target.RotationEnd;
			if (slotSpan < 0f)
			{
				slotSpan += FullTurnDegrees;
			}
			float offset = UnityEngine.Random.Range(slotEdgeMarginDegrees, slotSpan - slotEdgeMarginDegrees);
			CoroutineRunner.Instance.StartCoroutine(SpinRoutine(initialSpin, velocity, target.RotationBegin - offset, deceleration, tickingRate, OnSpinEnd));
		}

		private IEnumerator SpinRoutine(float initialSpinTime, float angularVelocity, float targetRotation, float deceleration, float tickingRate, Action OnSpinEnd)
		{
			const float minDeceleration = 0.05f;
			m_wheel.interpolation = RigidbodyInterpolation.Interpolate;
			deceleration = Mathf.Max(deceleration, minDeceleration);
			m_spinning = true;
			float decelerationDist = angularVelocity / 2f * (angularVelocity / deceleration + 1f);
			float decelerationAngle;
			if (decelerationDist > targetRotation)
			{
				decelerationAngle = (targetRotation + decelerationDist) % FullTurnDegrees;
			}
			else
			{
				float extraTurns = Mathf.Ceil((targetRotation - decelerationDist) / -FullTurnDegrees);
				decelerationAngle = targetRotation - decelerationDist + extraTurns * FullTurnDegrees;
			}
			CoroutineRunner.Instance.StartCoroutine(PlayTickSounds(tickingRate));
			CoroutineRunner.Instance.StartCoroutine(MoveNeedle());
			yield return CoroutineRunner.Instance.StartCoroutine(InitialSpin(initialSpinTime, angularVelocity));
			yield return CoroutineRunner.Instance.StartCoroutine(SpinTo(decelerationAngle, angularVelocity, deceleration));
			yield return CoroutineRunner.Instance.StartCoroutine(Decelerate(angularVelocity, deceleration));
			m_wheel.interpolation = RigidbodyInterpolation.None;
			m_spinning = false;
			if (OnSpinEnd != null)
			{
				OnSpinEnd();
			}
			yield break;
		}

		private IEnumerator InitialSpin(float spinTime, float angularVelocity)
		{
			m_currentSpinVelocity = angularVelocity;
			while (spinTime > 0f)
			{
				yield return new WaitForFixedUpdate();
				WheelRotation -= angularVelocity;
				spinTime -= Time.deltaTime;
			}
			yield break;
		}

		private IEnumerator SpinTo(float targetRotation, float angularVelocity, float deceleration)
		{
			float targetVelocity;
			int iterations;
			FindVelocity(targetRotation, WheelRotation, angularVelocity - deceleration, angularVelocity, out targetVelocity, out iterations);
			m_currentSpinVelocity = targetVelocity;
			for (int i = 0; i < iterations; i++)
			{
				yield return new WaitForFixedUpdate();
				WheelRotation -= targetVelocity;
			}
			yield break;
		}

		private void FindVelocity(float target, float current, float min, float max, out float velocity, out int iterations)
		{
			velocity = 0f;
			iterations = 0;
			float angularDistance = (current <= target) ? (FullTurnDegrees - (target - current)) : (current - target);
			while (velocity < min || velocity > max)
			{
				iterations = Mathf.CeilToInt(angularDistance / max);
				velocity = angularDistance / (float)iterations;
				angularDistance += FullTurnDegrees;
			}
		}

		private IEnumerator Decelerate(float currentVelocity, float rate)
		{
			while (currentVelocity > 0f)
			{
				yield return new WaitForFixedUpdate();
				WheelRotation -= currentVelocity;
				currentVelocity -= rate;
				m_currentSpinVelocity = currentVelocity;
			}
			yield break;
		}

		private IEnumerator PlayTickSounds(float rate)
		{
			float current = 0f;
			AudioSource[] spinClicks = WPFMonoBehaviour.gameData.commonAudioCollection.lootWheelTickSounds;
			while (m_spinning)
			{
				current += m_currentSpinVelocity * Time.deltaTime;
				if (current > rate)
				{
					Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(spinClicks[UnityEngine.Random.Range(0, spinClicks.Length)]);
					current = 0f;
				}
				yield return null;
			}
			yield break;
		}

		private IEnumerator MoveNeedle()
		{
			const float needleRetriggerProgressLimit = 0.85f;
			Vector3 needleRotation = m_needle.rotation.eulerAngles;
			Vector3 wheelRotation = m_wheel.rotation.eulerAngles;
			float nextTick = NextSlotBegin(wheelRotation.z);
			float initialRotation = needleRotation.z;
			float range = NeedleSwingDegrees;
			float t = 0f;
			float rate = NeedleSwingRate;
			bool rising = false;
			float previousRotation = wheelRotation.z;
			while (m_spinning)
			{
				wheelRotation = m_wheel.rotation.eulerAngles;
				float currentRotation = wheelRotation.z;
				if (InRange(previousRotation, currentRotation, nextTick))
				{
					nextTick = NextSlotBegin(wheelRotation.z);
					rising = (t < needleRetriggerProgressLimit || rising);
				}
				float delta = m_needleMovement.Evaluate(t);
				needleRotation.z = initialRotation + delta * range;
				if (rising)
				{
					t += rate * Time.deltaTime;
					rising = (t < 1f);
					t = Mathf.Clamp01(t);
				}
				else
				{
					t -= rate * Time.deltaTime;
					t = Mathf.Clamp01(t);
				}
				m_needle.rotation = Quaternion.Euler(needleRotation);
				previousRotation = wheelRotation.z;
				yield return null;
			}
			while (t > 0f)
			{
				t -= rate * Time.deltaTime;
				float delta2 = m_needleMovement.Evaluate(t);
				needleRotation.z = initialRotation + delta2 * range;
				m_needle.rotation = Quaternion.Euler(needleRotation);
				yield return null;
			}
			yield break;
		}

		private float NextSlotBegin(float rotation)
		{
			for (int i = 0; i < m_slots.Length; i++)
			{
				float rotationBegin = m_slots[i].RotationBegin;
				float rotationEnd = m_slots[i].RotationEnd;
				if (InRange(rotationBegin, rotationEnd, rotation))
				{
					return rotationEnd;
				}
			}
			return 0f;
		}

		private bool InRange(float begin, float end, float value)
		{
			if (begin < end)
			{
				return (value < begin && value >= 0f) || (value < FullTurnDegrees && value > end);
			}
			return value < begin && value > end;
		}

		private Rigidbody m_wheel;

		private Transform m_needle;

		private AnimationCurve m_needleMovement;

		private bool m_spinning;

		private float m_currentSpinVelocity;

		private LootWheel.WheelSlot[] m_slots;
	}
}
