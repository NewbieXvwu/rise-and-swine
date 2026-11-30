using System.Collections.Generic;
using UnityEngine;

public class AncestorPig : WPFMonoBehaviour
{
	private void Start()
	{
		cachedTransform = base.transform;
		disappearEffect = base.transform.Find("DisappearEffect").GetComponent<ParticleSystem>();
		childPos = base.transform.Find("ChildPos").gameObject;
		graphics = base.transform.Find("Graphics").gameObject;
		eyes = graphics.transform.Find("Eyes").gameObject;
		pupilMover = graphics.transform.Find("PupilMover").gameObject;
		eyeAnimation = eyes.GetComponent<SpriteAnimation>();
		blinkTimer = UnityEngine.Random.Range(3f, 6f);
		EventManager.Connect(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		if (!base.GetComponent<Collider>())
		{
			return;
		}
		float x = base.GetComponent<Collider>().bounds.extents.x;
		float y = base.GetComponent<Collider>().bounds.extents.y;
		collisionPoints = new List<Vector3>();
		collisionPoints.Add(base.transform.position);
		collisionPoints.Add(base.transform.TransformPoint(Vector3.right * x));
		collisionPoints.Add(base.transform.TransformPoint(Vector3.right * -x));
		collisionPoints.Add(base.transform.TransformPoint(Vector3.up * y));
		collisionPoints.Add(base.transform.TransformPoint(Vector3.up * -y));
	}

	private void OnDestroy()
	{
		EventManager.Disconnect(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
	}

	private void Update()
	{
		if (!isSeen)
		{
			cachedTransform.position += Vector3.zero;
			graphics.SetActive(true);
			base.GetComponent<Collider>().enabled = true;
			if (eyeAnimation)
			{
				blinkTimer -= Time.deltaTime;
				if (blinkTimer <= 0f)
				{
					switch (blinkTimes[currentBlinkTime])
					{
						case 1:
							eyeAnimation.Play("FastBlink");
							blinkTimer = 0.4f;
							goto IL_103;
						case 2:
							eyeAnimation.Play("SlowBlink");
							blinkTimer = 0.9f;
							goto IL_103;
					}
					eyeAnimation.Play("Normal");
					blinkTimer = UnityEngine.Random.Range(3f, 6f);
				IL_103:
					currentBlinkTime++;
					if (currentBlinkTime == blinkTimes.Length)
					{
						currentBlinkTime = 0;
					}
				}
				else
				{
					eyeAnimation.Play("Normal");
				}
				if (pig != null)
				{
					Vector3 a = pig.transform.position - base.transform.position;
					if (a.sqrMagnitude > 1f)
					{
						a.Normalize();
					}
					pupilMover.transform.localPosition = 0.035f * a;
				}
			}
		}
	}

	private void OnGameStateChanged(GameStateChanged newState)
	{
		if (newState.state == LevelManager.GameState.Building)
		{
			Recreate();
		}
		if (newState.state == LevelManager.GameState.Running)
		{
			Recreate();
			pig = WPFMonoBehaviour.levelManager.ContraptionRunning.FindPart(BasePart.PartType.Pig).gameObject;
		}
	}

	private void Recreate()
	{
		CreateChild();
		graphics.SetActive(false);
		base.GetComponent<Collider>().enabled = false;
		if (disappearEffect != null)
		{
			disappearEffect.Stop();
		}
		isSeen = false;
		blinkTimer = UnityEngine.Random.Range(3f, 6f);
	}

	private void OnTriggerEnter(Collider c)
	{
		CheckIfSeen(c);
	}

	private void OnTriggerStay(Collider c)
	{
		CheckIfSeen(c);
	}

	private void CheckIfSeen(Collider c)
	{
		LightTrigger component = c.GetComponent<LightTrigger>();
		if (component)
		{
			PointLightSource lightSource = component.LightSource;
			if (!lightSource.isEnabled)
			{
				return;
			}
			if (lightSource && lightSource.lightType == PointLightMask.LightType.PointLight)
			{
				Disappear();
			}
			else if (lightSource.lightType == PointLightMask.LightType.BeamLight)
			{
				if (Vector3.Distance(base.transform.position, lightSource.beamArcCenter) < lightSource.colliderSize)
				{
					Disappear();
				}
				else
				{
					float beamAngle = lightSource.beamAngle;
					Vector3 b = Vector3.up * c.transform.position.y + Vector3.right * c.transform.position.x;
					if (collisionPoints != null && collisionPoints.Count > 0)
					{
						foreach (Vector3 a in collisionPoints)
						{
							Vector3 from = a - b;
							float num = Vector3.Angle(from, lightSource.transform.up);
							float num2 = Vector3.Distance(a, b);
							if (num2 <= lightSource.baseLightSize + lightSource.borderWidth || num < beamAngle * 0.5f)
							{
								Disappear();
							}
						}
					}
					else
					{
						Vector3 a2 = Vector3.up * base.transform.position.y + Vector3.right * base.transform.position.x;
						Vector3 from2 = a2 - b;
						float num = Vector3.Angle(from2, lightSource.transform.up);
						float num2 = Vector3.Distance(a2, b);
						if (num2 <= lightSource.baseLightSize + lightSource.borderWidth || num < beamAngle * 0.5f)
						{
							Disappear();
						}
					}
				}
			}
		}
	}

	private void Disappear()
	{
		if (childObject && childObject.GetComponent<Rigidbody>())
		{
			childObject.GetComponent<Rigidbody>().isKinematic = false;
			childObject.GetComponent<Rigidbody>().WakeUp();
		}
		if (graphics.activeInHierarchy)
		{
			Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.ancientPigDisappear, base.transform.position);
		}
		graphics.SetActive(false);
		base.GetComponent<Collider>().enabled = false;
		disappearEffect.Play();
		isSeen = true;
	}

	public void DestroyChildren()
	{
		if (childObject && childObject.GetComponent<Goal>())
		{
			return;
		}
		if (childObject != null)
		{
			childObject.transform.parent = null;
			UnityEngine.Object.Destroy(childObject);
		}
		if (childPos == null)
		{
			childPos = base.transform.Find("ChildPos").gameObject;
		}
		if (childPos.transform.childCount > 0)
		{
			for (int i = 0; i < childPos.transform.childCount; i++)
			{
				Transform child = childPos.transform.GetChild(i);
				child.parent = null;
				UnityEngine.Object.Destroy(child.gameObject);
			}
		}
	}

	private void CreateChild()
	{
		DestroyChildren();
		if (childPrefab == null)
		{
			SphereCollider sphereCollider = (SphereCollider)base.GetComponent<Collider>();
			float radius = sphereCollider.radius;
			LayerMask layerMask = 1 << LayerMask.NameToLayer("Light");
			RaycastHit raycastHit;
			if (GamePhysics.SphereCast(base.transform.position - Vector3.forward * 2f, radius, Vector3.forward * 3f, out raycastHit, 3.40282347E+38f, ~layerMask.value))
			{
				Challenge componentInParent = raycastHit.collider.GetComponentInParent<Challenge>();
				if (componentInParent)
				{
					childObject = componentInParent.gameObject;
					if (childObject.GetComponent<Rigidbody>())
					{
						childObject.GetComponent<Rigidbody>().isKinematic = true;
					}
					childObject.transform.rotation = Quaternion.identity;
				}
			}
		}
		else
		{
			if (childPos == null)
			{
				childPos = base.transform.Find("ChildPos").gameObject;
			}
			childObject = UnityEngine.Object.Instantiate<GameObject>(childPrefab);
			childObject.name = childPrefab.name;
			childObject.transform.parent = childPos.transform;
			childObject.transform.localScale = Vector3.one;
			childObject.transform.localRotation = Quaternion.identity;
			if (childObject.GetComponent<Rigidbody>())
			{
				childObject.GetComponent<Rigidbody>().isKinematic = true;
			}
		}
		if (childObject)
		{
			childObject.transform.position = base.transform.position + Vector3.up * -childObject.GetComponent<Collider>().bounds.extents.y;
		}
	}

	private void OnDrawGizmos()
	{
	}

	public GameObject childPrefab;

	public GameObject childObject;

	[SerializeField]
	private GameObject childPos;

	private int[] blinkTimes = new int[]
	{
		2,
		2,
		0,
		1,
		2,
		0,
		1,
		2,
		1,
		0,
		2,
		1,
		2,
		0,
		2,
		2,
		2,
		3,
		2,
		1,
		2,
		0,
		1,
		2,
		1,
		0,
		2,
		2,
		2,
		0,
		2,
		1,
		2,
		0,
		2,
		1,
		2,
		0,
		1,
		1,
		3
	};

	private int currentBlinkTime;

	private GameObject graphics;

	private GameObject eyes;

	private GameObject pupilMover;

	private GameObject pig;

	private ParticleSystem disappearEffect;

	private bool isSeen;

	private SpriteAnimation eyeAnimation;

	private float blinkTimer;

	private List<Vector3> collisionPoints;

	private Transform cachedTransform;
}
