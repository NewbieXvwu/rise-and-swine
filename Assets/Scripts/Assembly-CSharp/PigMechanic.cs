using RiseAndSwine.Modding;
using UnityEngine;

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
		SetTime(m_wrench, "PigMechanicWrench", time);
		SetTime(m_pig, "PigMechanic", time);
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

	private static void SetTime(GameObject target, string clip, float time)
	{
		AnimationPlayback playback = target ? target.GetComponent<AnimationPlayback>() : null;
		if (playback)
		{
			PlaybackState state = playback[clip];
			if (state != null)
			{
				state.Time = time;
			}
			return;
		}
		Animation legacy = target ? target.GetComponent<Animation>() : null;
		if (legacy)
		{
			legacy[clip].time = time;
		}
	}

	private static void Play(GameObject target)
	{
		AnimationPlayback playback = target ? target.GetComponent<AnimationPlayback>() : null;
		if (playback)
		{
			playback.Play();
			return;
		}
		Animation legacy = target ? target.GetComponent<Animation>() : null;
		if (legacy)
		{
			legacy.Play();
		}
	}

	public float m_minWrenchAnimationDelay;

	public float m_maxWrenchAnimationDelay;

	public float m_minBlinkAnimationDelay;

	public float m_maxBlinkAnimationDelay;

	private float m_wrenchAnimationTimer;

	private float m_blinkAnimationTimer;

	private GameObject m_pig;

	private SpriteAnimation m_blinkAnimation;

	private GameObject m_wrench;
}
