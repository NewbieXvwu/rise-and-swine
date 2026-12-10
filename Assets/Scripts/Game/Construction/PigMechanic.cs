using RiseAndSwine.Modding;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	/// <summary>The mechanic pig in the build screen: it blinks and swings its wrench on random timers. The timers draw from the global UnityEngine.Random, so do not add or remove draws.</summary>
	public class PigMechanic : MonoBehaviour
	{
		private void Start()
		{
			m_wrenchAnimationTimer = UnityEngine.Random.Range(m_minWrenchAnimationDelay, m_minWrenchAnimationDelay);
			m_blinkAnimationTimer = UnityEngine.Random.Range(m_minBlinkAnimationDelay, m_maxBlinkAnimationDelay);
			m_pig = transform.Find("Pig").gameObject;
			m_blinkAnimation = m_pig.GetComponent<SpriteAnimation>();
			m_wrench = transform.Find("Wrench").gameObject;
		}

		public void SetTime(float time)
		{
			SetTime(m_wrench, time);
			SetTime(m_pig, time);
		}

		public void Play()
		{
			Play(m_wrench);
			Play(m_pig);
		}

		private void Update()
		{
			m_wrenchAnimationTimer -= Time.deltaTime;
			m_blinkAnimationTimer -= Time.deltaTime;
			if (m_wrenchAnimationTimer <= 0f)
			{
				Play(m_wrench);
				Play(m_pig);
				m_wrenchAnimationTimer = UnityEngine.Random.Range(m_minWrenchAnimationDelay, m_minWrenchAnimationDelay);
			}
			if (m_blinkAnimationTimer <= 0f)
			{
				m_blinkAnimationTimer = UnityEngine.Random.Range(m_minBlinkAnimationDelay, m_maxBlinkAnimationDelay);
				m_blinkAnimation.Play("Blink");
			}
		}

		private static void SetTime(GameObject target, float time)
		{
			AnimationPlayback playback = target ? target.GetComponent<AnimationPlayback>() : null;
			if (!playback)
			{
				Debug.LogError($"PigMechanic cannot set time: {PathOf(target)} has no AnimationPlayback.", target);
				return;
			}
			PlaybackState state = playback.GetState(playback.Clip);
			if (state == null)
			{
				return;
			}
			state.Time = time;
		}

		private static void Play(GameObject target)
		{
			AnimationPlayback playback = target ? target.GetComponent<AnimationPlayback>() : null;
			if (playback)
			{
				if (!playback.Play())
				{
					Debug.LogError($"PigMechanic could not play {PathOf(target)}.", target);
				}
				return;
			}
			Debug.LogError($"PigMechanic cannot play: {PathOf(target)} has no AnimationPlayback.", target);
		}

		private static string PathOf(GameObject target)
		{
			if (!target)
			{
				return "<missing>";
			}
			string path = target.name;
			for (Transform parent = target.transform.parent; parent; parent = parent.parent)
			{
				path = parent.name + "/" + path;
			}
			return path;
		}

		[SerializeField]
		private float m_minWrenchAnimationDelay;

		[SerializeField]
		private float m_maxWrenchAnimationDelay;

		[SerializeField]
		private float m_minBlinkAnimationDelay;

		[SerializeField]
		private float m_maxBlinkAnimationDelay;

		private float m_wrenchAnimationTimer;

		private float m_blinkAnimationTimer;

		private GameObject m_pig;

		private SpriteAnimation m_blinkAnimation;

		private GameObject m_wrench;
	}
}
