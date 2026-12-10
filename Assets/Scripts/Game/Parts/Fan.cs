using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	[RequireComponent(typeof(BoxCollider))]
	public class Fan : WPFMonoBehaviour
	{
		// The blades turn this many degrees per frame for each unit of force, up to
		// MaxSpinForce.
		private const float SpinDegreesPerForce = 10f;

		private const float MaxSpinForce = 10f;

		// Spinning down, the blades stop at 0 or 180 degrees.
		private const float FullTurn = 360f;

		private const float HalfTurn = 180f;

		private const float RightAngle = 90f;

		// The spin-down snaps to rest once fewer degrees than this are left.
		private const float StopAngle = 3f;

		private const float FadeOutSeconds = 0.75f;

		private const float DefaultHearingDistance = 1000f;

		private void Awake()
		{
			boxCollider = (GetComponent<Collider>() as BoxCollider);
			affectedParts = new List<Rigidbody>();
			partsInZone = new List<BasePart>();
			fanRotation = new Vector3(0f, SpinDegreesPerForce);
		}

		private IEnumerator Start()
		{
			while (!Bundle.initialized)
			{
				yield return null;
			}
			audioManager = Singleton<AudioManager>.Instance;
			EventManager.Connect(this, new EventManager.OnEvent<UIEvent>(ReceiveUIEvent));
			fanSound = WPFMonoBehaviour.gameData.commonAudioCollection.environmentFanLoop;
			targetVolume = fanSound.volume;
			InitValues();
			yield break;
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<UIEvent>(ReceiveUIEvent));
		}

		private void InitValues()
		{
			delayedStart += onTime;
			fanTop = FanTop;
			fanUp = FanUp;
			paused = true;
			spinDown = new AnimationCurve();
			initialized = true;
		}

		public Vector3 FanTop
		{
			get
			{
				if (initialized)
				{
					return fanTop;
				}
				if (boxCollider == null)
				{
					boxCollider = (GetComponent<Collider>() as BoxCollider);
				}
				fanTop = transform.position + boxCollider.center.magnitude * FanUp + FanUp * (boxCollider.size.y / 2f);
				return fanTop;
			}
			set
			{
				if (boxCollider == null)
				{
					boxCollider = (GetComponent<Collider>() as BoxCollider);
				}
				float tiltAngle = Vector3.Angle(value - transform.position, Vector3.up);
				if (value.x > transform.position.x)
				{
					tiltAngle = -tiltAngle;
				}
				transform.rotation = Quaternion.Euler(new Vector3(0f, 0f, tiltAngle));
				float magnitude = (value - transform.position).magnitude;
				boxCollider.size = new Vector3(boxCollider.size.x, magnitude);
				boxCollider.center = transform.InverseTransformPoint((value - transform.position).normalized * magnitude / 2f + transform.position);
				fanTop = transform.position + boxCollider.center.magnitude * FanUp + FanUp * (boxCollider.size.y / 2f);
			}
		}

		public Vector3 FanUp
		{
			get
			{
				if (initialized)
				{
					return fanUp;
				}
				fanUp = transform.up;
				return fanUp;
			}
		}

		private bool ShouldAffect(BasePart part)
		{
			if (part is Frame)
			{
				return true;
			}
			if (part is Wings)
			{
				return true;
			}
			if (part is Tail)
			{
				return true;
			}
			if (part is Balloon)
			{
				return true;
			}
			if (part is Pig)
			{
				return part.enclosedInto == null;
			}
			return !part.contraption.PartIsConnected(part);
		}

		private void OnTriggerEnter(Collider other)
		{
			BasePart component = other.GetComponent<BasePart>();
			Rigidbody rigidbody = (!(other.tag == "Dynamic")) ? null : other.GetComponent<Rigidbody>();
			if (rigidbody == null && component != null && ShouldAffect(component))
			{
				rigidbody = component.CachedRigidbody;
			}
			if (rigidbody != null && !affectedParts.Contains(rigidbody))
			{
				affectedParts.Add(rigidbody);
			}
			if (component != null)
			{
				partsInZone.Add(component);
			}
		}

		private void OnTriggerExit(Collider other)
		{
			BasePart component = other.GetComponent<BasePart>();
			Rigidbody rigidbody = other.GetComponent<Rigidbody>();
			rigidbody = ((!(component != null)) ? rigidbody : component.CachedRigidbody);
			if (rigidbody != null && affectedParts.Contains(rigidbody))
			{
				affectedParts.Remove(rigidbody);
			}
			if (component != null)
			{
				partsInZone.Remove(component);
			}
		}

		private void Update()
		{
			if (paused)
			{
				return;
			}
			switch (state)
			{
				case State.Inactive:
					Inactive();
					break;
				case State.DelayedStart:
					DelayedStart();
					break;
				case State.SpinUp:
					SpinUp();
					break;
				case State.SpinDown:
					SpinDown();
					break;
				case State.Spinning:
					Spinning();
					break;
			}
			if (running)
			{
				fanSprite.transform.Rotate(fanRotation * Mathf.Clamp(force, 0f, MaxSpinForce));
			}
		}

		private void FixedUpdate()
		{
			if (!running)
			{
				return;
			}
			for (int i = 0; i < partsInZone.Count; i++)
			{
				if (partsInZone[i] == null)
				{
					partsInZone.RemoveAt(i);
				}
				else if (affectedParts.Contains(partsInZone[i].CachedRigidbody))
				{
					partsInZone.RemoveAt(i);
				}
				else if (partsInZone[i].contraption.PartIsConnected(partsInZone[i]))
				{
					affectedParts.Add(partsInZone[i].CachedRigidbody);
					partsInZone.RemoveAt(i);
				}
			}
			for (int j = 0; j < affectedParts.Count; j++)
			{
				if (affectedParts[j] == null)
				{
					affectedParts.RemoveAt(j);
				}
				else
				{
					Vector3 vector = CalculateForce(affectedParts[j].transform.position);
					affectedParts[j].AddForce(vector);
				}
			}
		}

		private Vector3 CalculateForce(Vector3 position)
		{
			Vector3 vector = NormalizePosition(position);
			float verticalRampValue = verticalRamp.Evaluate(vector.y);
			float horizontalRampValue = horizontalRamp.Evaluate(vector.x);
			return fanUp * (verticalRampValue * horizontalRampValue) * force;
		}

		private Vector3 NormalizePosition(Vector3 position)
		{
			Vector3 vector = FanTop;
			Vector3 onNormal = FanUp;
			Vector3 result = default(Vector3);
			Vector3 b = Vector3.Project(position - vector, onNormal) + vector;
			result.y = Mathf.Clamp01((vector - b).magnitude / boxCollider.size.y);
			result.x = Mathf.Clamp01((position - b).magnitude / (boxCollider.size.x / 2f));
			result.x = Mathf.Abs(result.x -= 1f);
			return result;
		}

		private bool ContraptionInProximity()
		{
			if (contraptionTf == null)
			{
				FindContraption();
			}
			return !(contraptionTf == null) && (contraptionTf.position - transform.position).sqrMagnitude < hearingDistance;
		}

		private void FindContraption()
		{
			if (contraptionTf == null)
			{
				contraptionTf = Camera.main.transform;
			}
			if (contraptionTf == null)
			{
			}
		}

		public void TurnOn()
		{
			StartCoroutine(AudioFadeIn());
			state = State.SpinUp;
			running = true;
			particles.Play();
			ParticleSystem.EmissionModule emission = particles.emission;
			emission.enabled = true;
			counter = 0f;
		}

		public void TurnOff()
		{
			running = false;
			ParticleSystem.EmissionModule emission = particles.emission;
			emission.enabled = false;
			state = State.SpinDown;
			counter = 0f;
			for (int i = 0; i < spinDown.length; i++)
			{
				spinDown.RemoveKey(i);
			}
			spinDown.AddKey(new Keyframe(0f, Mathf.Clamp(force, 0f, MaxSpinForce)));
			spinDown.AddKey(new Keyframe(2f, 0f));
			angleLeft = FullTurn - fanSprite.transform.localRotation.eulerAngles.y;
			angleLeft += ((angleLeft >= HalfTurn) ? 0f : HalfTurn);
			StartCoroutine(AudioFadeOut());
		}

		private void ReceiveUIEvent(UIEvent data)
		{
			UIEvent.Type type = data.type;
			if (type != UIEvent.Type.Building)
			{
				if (type != UIEvent.Type.Play)
				{
					if (type != UIEvent.Type.Pause)
					{
						if (type == UIEvent.Type.ContinueFromPause)
						{
							paused = false;
						}
					}
					else
					{
						paused = true;
					}
				}
				else
				{
					paused = false;
					if (!alwaysOn && delayedStart > 0f)
					{
						state = State.DelayedStart;
					}
					else
					{
						TurnOn();
					}
					FindContraption();
				}
			}
			else
			{
				TurnOff();
				state = State.Inactive;
				fanSprite.transform.localRotation = Quaternion.identity;
				paused = true;
			}
		}

		private void DelayedStart()
		{
			if (counter < delayedStart)
			{
				counter += Time.deltaTime;
			}
			else
			{
				TurnOn();
			}
		}

		private void SpinUp()
		{
			if (counter < startTime)
			{
				counter += Time.deltaTime;
				float spinProgress = counter / startTime;
				force = targetForce * Mathf.Clamp01(spinupRamp.Evaluate(spinProgress));
				if (loopingSound != null)
				{
					loopingSound.GetComponent<AudioSource>().volume = spinProgress;
				}
			}
			else
			{
				state = State.Spinning;
				counter = 0f;
				force = targetForce;
			}
		}

		private void SpinDown()
		{
			if (angleLeft > 0f && !running)
			{
				float rotationStep = spinDown.Evaluate(counter);
				fanSprite.transform.Rotate(new Vector3(0f, 1f) * rotationStep);
				angleLeft -= rotationStep;
				if (angleLeft < StopAngle || counter > 2f)
				{
					if (Mathf.Abs(fanSprite.transform.localRotation.eulerAngles.y - HalfTurn) < RightAngle)
					{
						fanSprite.transform.localRotation = Quaternion.Euler(new Vector3(0f, HalfTurn));
					}
					else
					{
						fanSprite.transform.localRotation = Quaternion.identity;
					}
					angleLeft = 0f;
				}
				counter += Time.deltaTime;
			}
			else
			{
				state = State.Inactive;
				counter = 0f;
				running = false;
			}
		}

		private void Inactive()
		{
			if (counter < offTime)
			{
				counter += Time.deltaTime;
			}
			else
			{
				TurnOn();
			}
		}

		private void Spinning()
		{
			if (alwaysOn)
			{
				return;
			}
			if (counter < onTime)
			{
				counter += Time.deltaTime;
			}
			else
			{
				TurnOff();
			}
		}

		private IEnumerator AudioFadeIn()
		{
			if (ContraptionInProximity())
			{
				Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.environmentFanStart, transform.position);
			}
			yield return new WaitForSeconds(0.5f);
			if (ContraptionInProximity())
			{
				loopingSound = audioManager.SpawnCombinedLoopingEffect(fanSound, gameObject.transform);
			}
			float time = 2f;
			float counter = 0f;
			while (counter < time && loopingSound != null)
			{
				counter += Time.deltaTime;
				loopingSound.GetComponent<AudioSource>().volume = counter / time * targetVolume;
				yield return null;
			}
			if (loopingSound != null)
			{
				loopingSound.GetComponent<AudioSource>().volume = targetVolume;
			}
			yield break;
		}

		private IEnumerator AudioFadeOut()
		{
			float time = FadeOutSeconds;
			float counter = time;
			while (counter > 0f && loopingSound != null)
			{
				counter -= Time.deltaTime;
				loopingSound.GetComponent<AudioSource>().volume = counter / time * targetVolume;
				yield return null;
			}
			if (loopingSound != null)
			{
				audioManager.RemoveCombinedLoopingEffect(fanSound, loopingSound);
				loopingSound = null;
			}
			yield break;
		}

		public GameObject fanSprite;

		public ParticleSystem particles;

		public float targetForce;

		public AnimationCurve verticalRamp;

		public AnimationCurve horizontalRamp;

		public AnimationCurve spinupRamp;

		public bool alwaysOn;

		public float delayedStart;

		public float startTime;

		public float offTime;

		public float onTime;

		public float hearingDistance = DefaultHearingDistance;

		public float counter;

		private float force;

		private bool running;

		private bool paused;

		private List<Rigidbody> affectedParts;

		private List<BasePart> partsInZone;

		private Vector3 fanRotation;

		private BoxCollider boxCollider;

		private AudioSource fanSound;

		private GameObject loopingSound;

		private AudioManager audioManager;

		private Vector3 fanTop;

		private Vector3 fanUp;

		private bool initialized;

		private float targetVolume;

		private Transform contraptionTf;

		private State state;

		private AnimationCurve spinDown;

		private float angleLeft;

		private const string CONTRAPTION_NAME = "Part_Pig_01_SET(Clone)(Clone)";
	}
}
