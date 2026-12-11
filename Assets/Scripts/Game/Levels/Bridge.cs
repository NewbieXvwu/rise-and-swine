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
			EventManager.Connect<GameStateChanged>(this, new EventManager.OnEvent<GameStateChanged>(OnGameStateChanged));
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
			Vector3 bridgeSpan = endPoint.position - base.transform.position;
			float spanLength = bridgeSpan.magnitude;
			float desiredStepCount = spanLength / (stepLength + stepGap);
			steps = new List<Transform>();
			for (int childIndex = 0; childIndex < stepParent.childCount; childIndex++)
			{
				Transform stepChild = stepParent.GetChild(childIndex);
				steps.Add(stepChild);
			}
			int excessStepCount = steps.Count - Mathf.FloorToInt(desiredStepCount);
			if (excessStepCount > 0)
			{
				for (int removeIndex = 0; removeIndex < excessStepCount; removeIndex++)
				{
					DestroyImmediate(steps[steps.Count - 1].gameObject);
					steps.RemoveAt(steps.Count - 1);
				}
			}
			int createdStepCount = 0;
			while (steps.Count < Mathf.FloorToInt(desiredStepCount) && createdStepCount <= 100)
			{
				GameObject stepObject = Instantiate<GameObject>(stepPrefab);
				stepObject.transform.parent = stepParent;
				stepObject.name = string.Format("Step{0:000}", steps.Count);
				steps.Add(stepObject.transform);
				createdStepCount++;
			}
			HingeJoint previousJoint = null;
			for (int stepIndex = 0; stepIndex < steps.Count; stepIndex++)
			{
				steps[stepIndex].localPosition = Vector3.right * ((float)stepIndex * (stepLength + stepGap) + (stepLength + stepGap) * 0.5f);
				steps[stepIndex].localRotation = Quaternion.identity;
				HingeJoint stepJoint = steps[stepIndex].GetComponent<HingeJoint>();
				if (previousJoint != null)
				{
					stepJoint.connectedBody = previousJoint.GetComponent<Rigidbody>();
				}
				stepJoint.autoConfigureConnectedAnchor = true;
				previousJoint = stepJoint;
			}
			Transform stepRopeParent = base.transform.Find("StepRopeParent");
			// A rebuild removes the previous ropes, if there are any.
			if (stepRopeParent != null)
			{
				DestroyImmediate(stepRopeParent.gameObject);
			}
			if (stepRopeParent == null)
			{
				stepRopeParent = new GameObject("StepRopeParent").transform;
				stepRopeParent.parent = base.transform;
			}
			stepRopeParent.localPosition = Vector3.zero;
			if (stepRopes == null)
			{
				stepRopes = new List<GameObject>();
			}
			stepRopes.Clear();
			for (int ropeIndex = 0; ropeIndex < steps.Count + 1; ropeIndex++)
			{
				GameObject ropeObject = Instantiate<GameObject>(stepRopePrefab);
				ropeObject.name = string.Format("StepRope{0:000}", ropeIndex);
				ropeObject.transform.parent = stepRopeParent;
				if (ropeIndex < steps.Count)
				{
					ropeObject.transform.position = steps[ropeIndex].position;
				}
				else
				{
					ropeObject.transform.position = endPoint.position;
				}
				stepRopes.Add(ropeObject);
			}
			for (int stepChildIndex = 0; stepChildIndex < stepParent.childCount; stepChildIndex++)
			{
				Transform stepChild = stepParent.GetChild(stepChildIndex);
				HingeJoint childJoint = stepChild.GetComponent<HingeJoint>();
				if (childJoint && stepBreakForces.Count > stepChildIndex)
				{
					childJoint.breakForce = stepBreakForces[stepChildIndex];
					if (stepBreakForces[stepChildIndex] < 0.1f)
					{
						isBroken = true;
					}
				}
			}
			Transform lastStep = steps[steps.Count - 1];
			HingeJoint endPointJoint = endPoint.GetComponent<HingeJoint>();
			endPointJoint.connectedBody = lastStep.GetComponent<Rigidbody>();
			float bridgeAngleDegrees = FloatMath.Atan2(bridgeSpan.y, bridgeSpan.x) * 57.29578f;
			stepParent.localEulerAngles = Vector3.forward * bridgeAngleDegrees;
			endPoint.position = lastStep.position + lastStep.right * (stepLength * 0.5f + stepGap);
			base.transform.rotation = Quaternion.identity;
			if (Application.isPlaying)
			{
				foreach (Transform step in steps)
				{
					BridgeStep bridgeStep = step.GetComponent<BridgeStep>();
					LevelRigidbody levelRigidbody = step.GetComponent<LevelRigidbody>();
					if (levelRigidbody)
					{
						DestroyImmediate(levelRigidbody);
					}
					if (!bridgeStep)
					{
						bridgeStep = step.gameObject.AddComponent<BridgeStep>();
					}
					bridgeStep.Init(false);
				}
				LevelRigidbody endPointRigidbody = endPoint.GetComponent<LevelRigidbody>();
				if (endPointRigidbody)
				{
					DestroyImmediate(endPointRigidbody);
				}
				BridgeStep endPointBridgeStep = endPoint.GetComponent<BridgeStep>();
				if (!endPointBridgeStep)
				{
					endPointBridgeStep = endPoint.gameObject.AddComponent<BridgeStep>();
				}
				endPointBridgeStep.Init(true);
			}
		}

		public void ClearAllSteps()
		{
			stepBreakForces = new List<float>();
			for (int childIndex = 0; childIndex < stepParent.childCount; childIndex++)
			{
				Transform stepChild = stepParent.GetChild(childIndex);
				HingeJoint stepJoint = stepChild.GetComponent<HingeJoint>();
				if (stepJoint)
				{
					stepBreakForces.Add(stepJoint.breakForce);
				}
			}
			for (int childIndex = stepParent.childCount - 1; childIndex >= 0; childIndex--)
			{
				DestroyImmediate(stepParent.GetChild(childIndex).gameObject);
			}
			Transform stepRopeParent = base.transform.Find("StepRopeParent");
			// Ropes are removed only if they were built.
			if (stepRopeParent != null)
			{
				DestroyImmediate(stepRopeParent.gameObject);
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
			for (int ropeIndex = 0; ropeIndex < stepRopes.Count; ropeIndex++)
			{
				if (!(stepRopes[ropeIndex] == null))
				{
					Vector3 ropeStart = transform.position;
					Vector3 ropeEnd = endPoint.position;
					Vector3 stepHalfLength = steps[(ropeIndex >= steps.Count) ? 0 : ropeIndex].right * stepLength * 0.5f;
					if (ropeIndex == 0)
					{
						ropeStart = transform.position;
						ropeEnd = steps[ropeIndex].position - stepHalfLength;
					}
					else
					{
						Vector3 previousStepHalfLength = steps[ropeIndex - 1].right * stepLength * 0.5f;
						if (ropeIndex == steps.Count)
						{
							ropeStart = steps[ropeIndex - 1].position + previousStepHalfLength;
							ropeEnd = endPoint.position;
						}
						else
						{
							ropeStart = steps[ropeIndex - 1].position + previousStepHalfLength;
							ropeEnd = steps[ropeIndex].position - stepHalfLength;
						}
					}
					Vector3 ropeSpan = ropeEnd - ropeStart;
					float ropeAngleDegrees = FloatMath.Atan2(ropeSpan.y, ropeSpan.x) * 57.29578f;
					stepRopes[ropeIndex].transform.position = ropeStart + Vector3.forward * 0.01f;
					stepRopes[ropeIndex].transform.eulerAngles = Vector3.forward * ropeAngleDegrees;
					stepRopes[ropeIndex].transform.localScale = ((ropeSpan.magnitude >= 1f) ? (Vector3.one * 0.01f) : (Vector3.one - Vector3.right * ropeSpan.magnitude));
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
			List<BridgeStep> stepStates = new List<BridgeStep>();
			int existingJointCount = 0;
			for (int stepIndex = 0; stepIndex < steps.Count; stepIndex++)
			{
				HingeJoint stepJoint = steps[stepIndex].GetComponent<HingeJoint>();
				if (stepJoint)
				{
					existingJointCount++;
				}
				BridgeStep bridgeStep = steps[stepIndex].GetComponent<BridgeStep>();
				if (bridgeStep)
				{
					stepStates.Add(bridgeStep);
				}
			}
			if (endPoint.GetComponent<HingeJoint>())
			{
				existingJointCount++;
			}
			if (existingJointCount == steps.Count + 1)
			{
				return;
			}
			for (int stateIndex = 0; stateIndex < stepStates.Count; stateIndex++)
			{
				stepStates[stateIndex].LoadState();
			}
			BridgeStep endPointBridgeStep = endPoint.GetComponent<BridgeStep>();
			if (endPointBridgeStep)
			{
				endPointBridgeStep.LoadState();
			}
		}

		private void OnDrawGizmos()
		{
			if (endPoint == null)
			{
				return;
			}
			Gizmos.color = Color.green;
			for (int stepIndex = 0; stepIndex < steps.Count; stepIndex++)
			{
				Gizmos.color = ((stepIndex % 2 != 0) ? Color.red : Color.green);
				Vector3 stepHalfLength = steps[stepIndex].right * stepLength * 0.5f;
				if (stepIndex == 0)
				{
					Gizmos.DrawLine(transform.position, steps[stepIndex].position - stepHalfLength);
				}
				else
				{
					Vector3 previousStepHalfLength = steps[stepIndex - 1].right * stepLength * 0.5f;
					Gizmos.DrawLine(steps[stepIndex - 1].position + previousStepHalfLength, steps[stepIndex].position - stepHalfLength);
					if (stepIndex == steps.Count - 1)
					{
						Gizmos.color = (((stepIndex + 1) % 2 != 0) ? Color.red : Color.green);
						Gizmos.DrawLine(steps[stepIndex].position + stepHalfLength, endPoint.position);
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
