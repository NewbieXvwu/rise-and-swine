using System.Collections.Generic;
using RiseAndSwine.Cameras;
using RiseAndSwine.Core;
using RiseAndSwine.Messages;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	[ExecuteInEditMode]
	public class Bridge : ExportAction, IDataLoadedReceiver
	{
		private void Awake()
		{
			EventManager.Connect<GameStateChanged>(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
			if (!LevelLoader.IsLoadingLevel())
			{
				OnDataLoaded();
			}
		}

		private void OnDestroy()
		{
			EventManager.Disconnect<GameStateChanged>(new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
		}

		public void OnDataLoaded()
		{
			stepParent = base.transform.Find("StepParent");
			endPoint = base.transform.Find("EndPoint");
			if (stepPrefab == null || endPoint == null)
			{
				return;
			}
			Vector3 vector = endPoint.position - base.transform.position;
			float magnitude = vector.magnitude;
			float f = magnitude / (stepLength + stepGap);
			steps = new List<Transform>();
			for (int i = 0; i < stepParent.childCount; i++)
			{
				Transform child = stepParent.GetChild(i);
				steps.Add(child);
			}
			int num = steps.Count - Mathf.FloorToInt(f);
			if (num > 0)
			{
				for (int j = 0; j < num; j++)
				{
					DestroyImmediate(steps[steps.Count - 1].gameObject);
					steps.RemoveAt(steps.Count - 1);
				}
			}
			int num2 = 0;
			while (steps.Count < Mathf.FloorToInt(f) && num2 <= 100)
			{
				GameObject gameObject = Instantiate<GameObject>(stepPrefab);
				gameObject.transform.parent = stepParent;
				gameObject.name = string.Format("Step{0:000}", steps.Count);
				steps.Add(gameObject.transform);
				num2++;
			}
			HingeJoint hingeJoint = null;
			for (int k = 0; k < steps.Count; k++)
			{
				steps[k].localPosition = Vector3.right * ((float)k * (stepLength + stepGap) + (stepLength + stepGap) * 0.5f);
				steps[k].localRotation = Quaternion.identity;
				HingeJoint component = steps[k].GetComponent<HingeJoint>();
				if (hingeJoint != null)
				{
					component.connectedBody = hingeJoint.GetComponent<Rigidbody>();
				}
				component.autoConfigureConnectedAnchor = true;
				hingeJoint = component;
			}
			Transform transform = base.transform.Find("StepRopeParent");
			if (transform != null)
			{
				DestroyImmediate(transform.gameObject);
			}
			if (transform == null)
			{
				transform = new GameObject("StepRopeParent").transform;
				transform.parent = base.transform;
			}
			transform.localPosition = Vector3.zero;
			if (stepRopes == null)
			{
				stepRopes = new List<GameObject>();
			}
			stepRopes.Clear();
			for (int l = 0; l < steps.Count + 1; l++)
			{
				GameObject gameObject2 = Instantiate<GameObject>(stepRopePrefab);
				gameObject2.name = string.Format("StepRope{0:000}", l);
				gameObject2.transform.parent = transform;
				if (l < steps.Count)
				{
					gameObject2.transform.position = steps[l].position;
				}
				else
				{
					gameObject2.transform.position = endPoint.position;
				}
				stepRopes.Add(gameObject2);
			}
			for (int m = 0; m < stepParent.childCount; m++)
			{
				Transform child2 = stepParent.GetChild(m);
				HingeJoint component2 = child2.GetComponent<HingeJoint>();
				if (component2 && stepBreakForces.Count > m)
				{
					component2.breakForce = stepBreakForces[m];
					if (stepBreakForces[m] < 0.1f)
					{
						isBroken = true;
					}
				}
			}
			Transform transform2 = steps[steps.Count - 1];
			HingeJoint component3 = endPoint.GetComponent<HingeJoint>();
			component3.connectedBody = transform2.GetComponent<Rigidbody>();
			float d = RiseAndSwine.Core.FloatMath.Atan2(vector.y, vector.x) * 57.29578f;
			stepParent.localEulerAngles = Vector3.forward * d;
			endPoint.position = transform2.position + transform2.right * (stepLength * 0.5f + stepGap);
			base.transform.rotation = Quaternion.identity;
			if (Application.isPlaying)
			{
				foreach (Transform transform3 in steps)
				{
					BridgeStep bridgeStep = transform3.GetComponent<BridgeStep>();
					LevelRigidbody component4 = transform3.GetComponent<LevelRigidbody>();
					if (component4)
					{
						DestroyImmediate(component4);
					}
					if (!bridgeStep)
					{
						bridgeStep = transform3.gameObject.AddComponent<BridgeStep>();
					}
					bridgeStep.Init(false);
				}
				LevelRigidbody component5 = endPoint.GetComponent<LevelRigidbody>();
				if (component5)
				{
					DestroyImmediate(component5);
				}
				BridgeStep bridgeStep2 = endPoint.GetComponent<BridgeStep>();
				if (!bridgeStep2)
				{
					bridgeStep2 = endPoint.gameObject.AddComponent<BridgeStep>();
				}
				bridgeStep2.Init(true);
			}
		}

		public void ClearAllSteps()
		{
			stepBreakForces = new List<float>();
			for (int i = 0; i < stepParent.childCount; i++)
			{
				Transform child = stepParent.GetChild(i);
				HingeJoint component = child.GetComponent<HingeJoint>();
				if (component)
				{
					stepBreakForces.Add(component.breakForce);
				}
			}
			for (int j = stepParent.childCount - 1; j >= 0; j--)
			{
				DestroyImmediate(stepParent.GetChild(j).gameObject);
			}
			Transform transform = base.transform.Find("StepRopeParent");
			if (transform != null)
			{
				DestroyImmediate(transform.gameObject);
			}
		}

		public override void StartActions()
		{
			if (stepParent == null)
			{
				stepParent = transform.Find("StepParent");
			}
			stepParent.rotation = Quaternion.identity;
			ClearAllSteps();
		}

		public override void EndActions()
		{
			OnDataLoaded();
		}

		private void Update()
		{
			if (steps == null || stepRopes == null || endPoint == null)
			{
				return;
			}
			for (int i = 0; i < stepRopes.Count; i++)
			{
				if (!(stepRopes[i] == null))
				{
					Vector3 vector = transform.position;
					Vector3 a = endPoint.position;
					Vector3 b = steps[(i >= steps.Count) ? 0 : i].right * stepLength * 0.5f;
					if (i == 0)
					{
						vector = transform.position;
						a = steps[i].position - b;
					}
					else
					{
						Vector3 b2 = steps[i - 1].right * stepLength * 0.5f;
						if (i == steps.Count)
						{
							vector = steps[i - 1].position + b2;
							a = endPoint.position;
						}
						else
						{
							vector = steps[i - 1].position + b2;
							a = steps[i].position - b;
						}
					}
					Vector3 vector2 = a - vector;
					float d = RiseAndSwine.Core.FloatMath.Atan2(vector2.y, vector2.x) * 57.29578f;
					stepRopes[i].transform.position = vector + Vector3.forward * 0.01f;
					stepRopes[i].transform.eulerAngles = Vector3.forward * d;
					stepRopes[i].transform.localScale = ((vector2.magnitude >= 1f) ? (Vector3.one * 0.01f) : (Vector3.one - Vector3.right * vector2.magnitude));
				}
			}
		}

		private void OnGameStateChanged(GameStateChanged newState)
		{
			if (newState.state == LevelManager.GameState.PreviewMoving && newState.prevState == LevelManager.GameState.Preview)
			{
				LoadStepStates();
			}
			if ((newState.state == LevelManager.GameState.Building || newState.state == LevelManager.GameState.ShowingUnlockedParts) && (newState.prevState == LevelManager.GameState.Running || newState.prevState == LevelManager.GameState.PausedWhileRunning) && !isBroken)
			{
				LoadStepStates();
			}
		}

		private void LoadStepStates()
		{
			List<BridgeStep> list = new List<BridgeStep>();
			int num = 0;
			for (int i = 0; i < steps.Count; i++)
			{
				HingeJoint component = steps[i].GetComponent<HingeJoint>();
				if (component)
				{
					num++;
				}
				BridgeStep component2 = steps[i].GetComponent<BridgeStep>();
				if (component2)
				{
					list.Add(component2);
				}
			}
			if (endPoint.GetComponent<HingeJoint>())
			{
				num++;
			}
			if (num == steps.Count + 1)
			{
				return;
			}
			for (int j = 0; j < list.Count; j++)
			{
				list[j].LoadState();
			}
			BridgeStep component3 = endPoint.GetComponent<BridgeStep>();
			if (component3)
			{
				component3.LoadState();
			}
		}

		private void OnDrawGizmos()
		{
			if (endPoint == null)
			{
				return;
			}
			Gizmos.color = Color.green;
			for (int i = 0; i < steps.Count; i++)
			{
				Gizmos.color = ((i % 2 != 0) ? Color.red : Color.green);
				Vector3 b = steps[i].right * stepLength * 0.5f;
				if (i == 0)
				{
					Gizmos.DrawLine(transform.position, steps[i].position - b);
				}
				else
				{
					Vector3 b2 = steps[i - 1].right * stepLength * 0.5f;
					Gizmos.DrawLine(steps[i - 1].position + b2, steps[i].position - b);
					if (i == steps.Count - 1)
					{
						Gizmos.color = (((i + 1) % 2 != 0) ? Color.red : Color.green);
						Gizmos.DrawLine(steps[i].position + b, endPoint.position);
					}
				}
			}
		}

		public GameObject stepPrefab;

		public GameObject stepRopePrefab;

		public float stepLength = 1f;

		public float stepGap = 0.2f;

		private Transform stepParent;

		private Transform endPoint;

		public List<Transform> steps;

		public List<GameObject> stepRopes;

		[SerializeField]
		private List<float> stepBreakForces;

		private bool isBroken;
	}
}
