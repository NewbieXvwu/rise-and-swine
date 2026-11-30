using System.Collections;
using UnityEngine;

public class KingPig : BasePart
{
	public override void Awake()
	{
		base.Awake();
		m_currentExpression = Pig.Expressions.Normal;
		m_faceRotation = base.transform.Find("KingPig").Find("Face").GetComponent<FaceRotation>();
		m_pupilMover = m_faceRotation.transform.Find("PupilMover");
		m_faceAnimation = m_faceRotation.transform.Find("Face").GetComponent<SpriteAnimation>();
	}

	private void OnEnable()
	{
		EventManager.Connect<ObjectiveAchieved>(new EventManager.OnEvent<ObjectiveAchieved>(ReceiveObjectiveAchieved));
	}

	private void OnDisable()
	{
		EventManager.Disconnect<ObjectiveAchieved>(new EventManager.OnEvent<ObjectiveAchieved>(ReceiveObjectiveAchieved));
	}

	private void ReceiveObjectiveAchieved(ObjectiveAchieved data)
	{
		base.StartCoroutine(PlayAnimation(Pig.Expressions.Laugh, 2.5f));
	}

	public override bool CanBeEnclosed()
	{
		return true;
	}

	public override void Initialize()
	{
		base.rigidbody.linearDamping = 0.5f;
		base.rigidbody.angularDamping = 1f;
	}

	public override void OnCollisionEnter(Collision collision)
	{
		base.OnCollisionEnter(collision);
		if (collision.relativeVelocity.magnitude >= 6f)
		{
			base.StartCoroutine(PlayAnimation(Pig.Expressions.Hit, 1f));
			starsLoop.Play();
			m_starsTimer = 4f;
		}
		if (collision.relativeVelocity.magnitude > 4f)
		{
			collisionStars.Play();
		}
		if (m_currentExpression == Pig.Expressions.Fear)
		{
			collisionSweat.Play();
		}
	}

	public IEnumerator PlayAnimation(Pig.Expressions exp, float time)
	{
		m_isPlayingAnimation = true;
		SetExpression(exp);
		yield return new WaitForSeconds(time);
		m_isPlayingAnimation = false;
		yield break;
	}

	public IEnumerator PlayAnimation(Pig.Expressions exp)
	{
		string animName = ExpressionToAnimationName(exp);
		if (!string.IsNullOrEmpty(animName))
		{
			SpriteAnimation.Animation anim = m_faceAnimation.GetAnimation(animName);
			float time = anim.frames[anim.frames.Count - 1].endTime;
			m_isPlayingAnimation = true;
			SetExpression(exp);
			yield return new WaitForSeconds(time);
			m_isPlayingAnimation = false;
		}
		yield break;
	}

	private void Update()
	{
		if (m_faceRotation)
		{
			Vector3 targetDirection = Vector3.zero;
			if (followMouse)
			{
				Camera camera = GuiManager.MainOrHudCamera();
				if (camera == null)
				{
					return;
				}
				Vector3 a = camera.ScreenToWorldPoint(InputManager.MousePosition);
				targetDirection = a - base.transform.position;
				targetDirection.z = 0f;
			}
			else
			{
				float num = Mathf.Pow(Mathf.Clamp(Mathf.PerlinNoise(0.6f * Time.time, -1.5234f), 0f, 1f), 1.5f);
				m_phase += num * Time.deltaTime;
				float num2 = Mathf.PerlinNoise(m_phase, 0.123f);
				float num3 = Mathf.PerlinNoise(m_phase, 5.9123f);
				targetDirection = new Vector3(2f * num2 - 1f, 2f * num3 - 1f, 0f);
				targetDirection = Mathf.Pow(targetDirection.magnitude, 1.2f) * targetDirection.normalized;
			}
			m_faceRotation.SetTargetDirection(targetDirection);
		}
		if (!m_isPlayingAnimation)
		{
			m_blinkTimer -= Time.deltaTime;
			bool flag = false;
			if (m_blinkTimer <= 0f && m_currentExpression == Pig.Expressions.Normal)
			{
				m_faceAnimation.Play("Blink");
				m_pupilMover.transform.localPosition = 0.05f * UnityEngine.Random.insideUnitCircle;
				m_blinkTimer = UnityEngine.Random.Range(2.5f, 5f);
				flag = true;
			}
			if (!base.contraption || !base.contraption.IsRunning)
			{
				return;
			}
			Pig.Expressions expression = SelectExpression();
			if (!flag)
			{
				SetExpression(expression);
			}
		}
		if (starsLoop.isPlaying)
		{
			if (m_starsTimer > 0f)
			{
				float num4 = m_starsTimer;
				if (m_starsTimer > 2f)
				{
					num4 *= 2f;
				}
				m_starsTimer -= Time.deltaTime;
			}
			else
			{
				starsLoop.Stop();
			}
		}
		if (!m_faceZFlattened && !base.GetComponent<Joint>())
		{
			m_faceRotation.ScaleFaceZ(0.01f);
			m_faceZFlattened = true;
		}
	}

	private Pig.Expressions SelectExpression()
	{
		Vector3 velocity = base.rigidbody.linearVelocity;
		Pig.Expressions result = Pig.Expressions.Normal;
		if (Time.time > m_expressionSetTime + 1f)
		{
			float num = velocity.magnitude + 0.3f * Mathf.Abs(velocity.y);
			if (num > speedFearThreshold)
			{
				result = Pig.Expressions.Fear;
			}
			float num2 = -velocity.y;
			if (num2 > fallFearThreshold)
			{
				result = Pig.Expressions.Fear;
			}
		}
		else
		{
			result = m_currentExpression;
		}
		return result;
	}

	private string ExpressionToAnimationName(Pig.Expressions exp)
	{
		switch (exp)
		{
			case Pig.Expressions.Normal:
				return "Normal";
			case Pig.Expressions.Laugh:
				return "Laugh";
			case Pig.Expressions.Fear:
				return "Fear_1";
			case Pig.Expressions.Hit:
				return "Hit";
			case Pig.Expressions.Blink:
				return "Blink";
			case Pig.Expressions.Chew:
				return "Chew";
			case Pig.Expressions.WaitForFood:
				return "WaitForFood";
			case Pig.Expressions.Burp:
				return "Burp";
			case Pig.Expressions.Snooze:
				return "Snooze";
			case Pig.Expressions.Panting:
				return "Panting";
		}
		return null;
	}

	public void SetExpression(Pig.Expressions exp)
	{
		if (m_currentExpression != exp)
		{
			AudioSource[] array = null;
			switch (exp)
			{
				case Pig.Expressions.Fear:
					array = FearAudio;
					break;
				case Pig.Expressions.Hit:
					array = HitAudio;
					break;
			}
			string text = ExpressionToAnimationName(exp);
			if (!string.IsNullOrEmpty(text))
			{
				m_faceAnimation.Play(text);
			}
			if (array != null && array.Length > 0)
			{
				if (m_currentSound)
				{
					m_currentSound.Stop();
				}
				m_currentSound = Singleton<AudioManager>.Instance.SpawnOneShotEffect(array, base.transform);
			}
			m_expressionSetTime = Time.time;
			m_currentExpression = exp;
		}
	}

	private IEnumerator PlayEatingAnimationCoroutine(Pig.Expressions exp, float time, Pig.Expressions normalExpression)
	{
		m_isPlayingAnimation = true;
		SetExpression(exp);
		yield return new WaitForSeconds(time);
		m_isPlayingAnimation = false;
		SetExpression(normalExpression);
		yield break;
	}

	public void PlayEatingAnimation(Pig.Expressions expr, float time, Pig.Expressions normalExpression)
	{
		base.StartCoroutine(PlayEatingAnimationCoroutine(expr, 1f, normalExpression));
	}

	public ParticleSystem collisionStars;

	public ParticleSystem collisionSweat;

	public ParticleSystem sweatLoop;

	public ParticleSystem starsLoop;

	public float speedFearThreshold;

	public float fallFearThreshold;

	public bool followMouse;

	private float m_starsTimer;

	private float m_sweatTimer;

	private FaceRotation m_faceRotation;

	private Transform m_pupilMover;

	private float m_phase;

	public AudioSource[] FearAudio;

	public AudioSource[] HitAudio;

	[HideInInspector]
	public Pig.Expressions m_currentExpression;

	public float m_expressionSetTime;

	private SpriteAnimation m_faceAnimation;

	private float m_blinkTimer;

	private bool m_isPlayingAnimation;

	private AudioSource m_currentSound;

	private bool m_faceZFlattened;
}
