using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	public class Rope : BasePart
	{
		// A new rope is this many segments, zigzagging by BendAngle degrees with
		// alternating sign so that it starts out slack.
		private const int SegmentCount = 8;

		private const float BendAngle = 74.4f;

		// A rotated part turns the zigzag by a quarter turn.
		private const float QuarterTurn = 90f;

		// A touch without a position cuts the rope in the middle.
		private const int MiddleSegment = SegmentCount / 2;

		// The nearest-segment search starts farther away than any segment in reach.
		private const float NoSegmentDistance = 1000f;

		private const float LineWidth = 0.2f;

		// The original colour, far outside Color's 0 to 1 range; it defines the
		// rope's look, so it stays.
		private const float ColorRed = 255f;

		private const float ColorGreen = 60f;

		private const float ColorBlue = 90f;

		// Points sampled along the spline for each line renderer.
		private const int SplineSamples = 20;

		private const float LastSplineSample = SplineSamples - 1;

		// The rope texture repeats this many times along a whole rope; each piece of
		// a cut rope gets its share.
		private const float TextureRepeats = 20f;

		// ResponseCurve is the logistic curve over -4 to 4, rescaled to run from
		// about 0 to 1: Sigmoid(-4) is 0.01798 and Sigmoid(4) - Sigmoid(-4) is 0.9641.
		private const float ResponseSteepness = 8f;

		private const float SigmoidAtStart = 0.01798f;

		private const float SigmoidSpan = 0.9641f;

		// A rope joined to another snaps its last node onto the next rope's first
		// node once they drift this far apart.
		private const float JoinSnapDistance = 0.1f;

		// How far the rope stretches past its slack length before the pull saturates,
		// and the pull at that stretch.
		private const float MaxStretch = 0.4f;

		private const float MaxPullForce = 750f;

		public override Vector3 Position
		{
			get
			{
				return m_nodes[m_nodes.Count / 2].gameObject.transform.position;
			}
		}

		public bool IsCut()
		{
			return m_ropeCut;
		}

		public bool IsLeftPart(Collider collider)
		{
			if (!m_ropeCut)
			{
				return true;
			}
			for (int nodeIndex = 0; nodeIndex < m_cutIndex; nodeIndex++)
			{
				if (m_nodes[nodeIndex].gameObject.GetComponent<Collider>() == collider)
				{
					return true;
				}
			}
			return false;
		}

		public BasePart LeftPart
		{
			get
			{
				return m_leftPart;
			}
		}

		public BasePart RightPart
		{
			get
			{
				return m_rightPart;
			}
		}

		public GameObject FirstSegment
		{
			get
			{
				return m_nodes[0].gameObject;
			}
		}

		public GameObject LastSegment
		{
			get
			{
				return m_nodes[m_nodes.Count - 1].gameObject;
			}
		}

		public static Vector3 PositionOnSpline(List<Vector3> controlPoints, float t)
		{
			int pointCount = controlPoints.Count;
			int segmentIndex = Mathf.FloorToInt(t * (float)(pointCount - 1));
			Vector3 beforePoint = controlPoints[Mathf.Clamp(segmentIndex - 1, 0, pointCount - 1)];
			Vector3 segmentStart = controlPoints[Mathf.Clamp(segmentIndex, 0, pointCount - 1)];
			Vector3 segmentEnd = controlPoints[Mathf.Clamp(segmentIndex + 1, 0, pointCount - 1)];
			Vector3 afterPoint = controlPoints[Mathf.Clamp(segmentIndex + 2, 0, pointCount - 1)];
			float segmentProgress = t * (float)(pointCount - 1) - (float)segmentIndex;
			return MathsUtil.CatmullRomInterpolate(beforePoint, segmentStart, segmentEnd, afterPoint, segmentProgress);
		}

		public override void Awake()
		{
			base.Awake();
			if (m_gridVisualizationNode)
			{
				m_gridVisualizationNode.SetActive(true);
			}
		}

		private void Start()
		{
			if (CachedRigidbody)
			{
				CachedRigidbody.isKinematic = true;
			}
			m_lineRenderer = GetComponent<LineRenderer>();
			if (!m_lineRenderer)
			{
				m_lineRenderer = gameObject.AddComponent<LineRenderer>();
			}
			m_lineRenderer.useWorldSpace = true;
			m_lineRenderer.startWidth = LineWidth;
			m_lineRenderer.endWidth = LineWidth;
			Color ropeColor = new Color(ColorRed, ColorGreen, ColorBlue);
			m_lineRenderer.startColor = ropeColor;
			m_lineRenderer.endColor = ropeColor;
			m_lineRenderer.sharedMaterial = m_material;
		}

		private void CreateRightSegmentRenderer()
		{
			m_rightSegmentRenderer = new GameObject
			{
				name = "LineRenderer2",
				transform =
				{
					parent = transform
				}
			}.AddComponent<LineRenderer>();
			m_rightSegmentRenderer.useWorldSpace = true;
			m_rightSegmentRenderer.startWidth = LineWidth;
			m_rightSegmentRenderer.endWidth = LineWidth;
			Color ropeColor = new Color(ColorRed, ColorGreen, ColorBlue);
			m_rightSegmentRenderer.startColor = ropeColor;
			m_rightSegmentRenderer.endColor = ropeColor;
			m_rightSegmentRenderer.sharedMaterial = m_material;
		}

		public override void Initialize()
		{
			if (RightPart && RightPart.GetComponent<Rope>())
			{
				Rope.Node lastNode = m_nodes[m_nodes.Count - 1];
				lastNode.gameObject.transform.position = RightPart.GetComponent<Rope>().FirstSegment.transform.position;
				CreateJoint(lastNode.gameObject, RightPart.GetComponent<Rope>().FirstSegment.GetComponent<Rigidbody>());
			}
			contraption.ChangeOneShotPartAmount(BasePart.BaseType(Id), EffectDirection(), 1);
			if (m_gridVisualizationNode)
			{
				m_gridVisualizationNode.SetActive(false);
			}
		}

		public int FindInteractiveSegment(Vector3 position)
		{
			int bestIndex = -1;
			float nearestDistance = NoSegmentDistance;
			for (int nodeIndex = 0; nodeIndex < m_nodes.Count; nodeIndex++)
			{
				Vector3 nodePosition = m_nodes[nodeIndex].gameObject.transform.position;
				nodePosition.z = 0f;
				float distance = Vector3.Distance(nodePosition, position);
				if (distance <= m_interactiveRadius && distance < nearestDistance)
				{
					nearestDistance = distance;
					bestIndex = nodeIndex;
					bestIndex = Mathf.Clamp(bestIndex, 2, m_nodes.Count - 2);
				}
			}
			return bestIndex;
		}

		public override bool IsInInteractiveRadius(Vector3 position)
		{
			return FindInteractiveSegment(position) != -1;
		}

		protected override void OnTouch(bool hasPosition, Vector3 touchPosition)
		{
			if (!m_ropeCut)
			{
				int segmentIndex = -1;
				if (hasPosition)
				{
					segmentIndex = FindInteractiveSegment(touchPosition);
				}
				if (segmentIndex != -1)
				{
					Cut(segmentIndex);
				}
				else
				{
					Cut(MiddleSegment);
				}
			}
		}

		private void Update()
		{
			if (!m_ropeCut)
			{
				RenderRope(m_lineRenderer, 0, m_nodes.Count);
			}
			else
			{
				RenderRope(m_lineRenderer, 0, m_cutIndex);
				RenderRope(m_rightSegmentRenderer, m_cutIndex, m_nodes.Count);
			}
		}

		private void RenderRope(LineRenderer lineRenderer, int startIndex, int endIndex)
		{
			m_splinePoints.Clear();
			Rope leftRope = null;
			if (m_leftPart)
			{
				leftRope = m_leftPart.GetComponent<Rope>();
			}
			for (int nodeIndex = startIndex; nodeIndex < endIndex; nodeIndex++)
			{
				Rigidbody nodeBody = m_nodes[nodeIndex].rigidbody;
				Vector3 nodePosition = nodeBody.gameObject.transform.position;
				if (nodeIndex == 0 && leftRope)
				{
					nodePosition = leftRope.LastSegment.transform.position;
				}
				nodePosition.z = -1f;
				m_splinePoints.Add(nodePosition);
			}
			if (m_splinePoints.Count > 1)
			{
				lineRenderer.positionCount = SplineSamples;
				for (int sampleIndex = 0; sampleIndex < SplineSamples; sampleIndex++)
				{
					float sampleProgress = (float)sampleIndex / LastSplineSample;
					lineRenderer.SetPosition(sampleIndex, Rope.PositionOnSpline(m_splinePoints, sampleProgress));
				}
			}
			else
			{
				lineRenderer.positionCount = 0;
			}
		}

		private Joint CreateJoint(GameObject target, Rigidbody connectedBody)
		{
			HingeJoint hingeJoint = target.AddJoint<HingeJoint>();
			hingeJoint.connectedBody = connectedBody;
			hingeJoint.axis = Vector3.forward;
			hingeJoint.breakForce = float.PositiveInfinity;
			hingeJoint.breakTorque = float.PositiveInfinity;
			hingeJoint.enablePreprocessing = false;
			ConnectJointToBody(hingeJoint, connectedBody);
			return hingeJoint;
		}

		private void ConnectJointToBody(Joint joint, Rigidbody connectedBody)
		{
			joint.connectedBody = connectedBody;
			if (connectedBody != null)
			{
				joint.anchor = connectedBody.position - joint.transform.position;
			}
		}

		public void Create(BasePart leftPart, BasePart rightPart)
		{
			m_leftPart = leftPart;
			m_rightPart = rightPart;
			Vector3 segmentPosition = transform.position - 0.5f * transform.right;
			Quaternion segmentRotation = transform.rotation;
			float bendAngle = BendAngle;
			segmentRotation = Quaternion.AngleAxis(-bendAngle, Vector3.forward);
			if (m_gridRotation != BasePart.GridRotation.Deg_0)
			{
				segmentRotation *= Quaternion.AngleAxis(-QuarterTurn, Vector3.forward);
			}
			int segmentCount = SegmentCount;
			Joint pendingJoint = null;
			if (leftPart && !leftPart.GetComponent<Rope>())
			{
				pendingJoint = CreateJoint(leftPart.gameObject, null);
			}
			for (int segmentIndex = 0; segmentIndex < segmentCount; segmentIndex++)
			{
				if (segmentIndex == segmentCount - 1 && rightPart && !rightPart.GetComponent<Rope>())
				{
					segmentPosition = transform.position + 0.5f * transform.right;
				}
				GameObject segmentObject = Instantiate<GameObject>(m_segment, segmentPosition, segmentRotation);
				Rigidbody segmentBody = segmentObject.GetComponent<Rigidbody>();
				if (pendingJoint != null)
				{
					ConnectJointToBody(pendingJoint, segmentBody);
					pendingJoint = null;
				}
				m_nodes.Add(new Rope.Node(segmentObject, segmentBody, pendingJoint));
				if (segmentIndex == segmentCount - 1 && rightPart && !rightPart.GetComponent<Rope>())
				{
					pendingJoint = CreateJoint(rightPart.gameObject, segmentBody);
				}
				segmentPosition += 0.5f * (segmentRotation * Vector3.right);
				segmentRotation = ((segmentIndex % 2 != 0) ? Quaternion.AngleAxis(-bendAngle, Vector3.forward) : Quaternion.AngleAxis(bendAngle, Vector3.forward));
				if (m_gridRotation != BasePart.GridRotation.Deg_0)
				{
					segmentRotation *= Quaternion.AngleAxis(-QuarterTurn, Vector3.forward);
				}
				segmentObject.transform.parent = transform;
			}
			if (CachedRenderer)
			{
				CachedRenderer.enabled = false;
			}
		}

		private void Cut(int nodeIndex)
		{
			if (!m_ropeCut)
			{
				contraption.ChangeOneShotPartAmount(BasePart.BaseType(Id), EffectDirection(), -1);
				m_ropeCut = true;
				m_cutIndex = nodeIndex;
				CreateRightSegmentRenderer();
				int segmentCount = m_cutIndex;
				m_lineRenderer.material.mainTextureScale = new Vector2(TextureRepeats * (float)(segmentCount - 1) / (float)(m_nodes.Count - 1), 1f);
				segmentCount = m_nodes.Count - segmentCount;
				m_rightSegmentRenderer.material.mainTextureScale = new Vector2(TextureRepeats * (float)(segmentCount - 1) / (float)(m_nodes.Count - 1), 1f);
				contraption.FindComponentsConnectedByRope();
			}
		}

		private float Sigmoid(float t)
		{
			return 1f / (1f + FloatMath.Exp(-t));
		}

		private float ResponseCurve(float t)
		{
			return (Sigmoid(ResponseSteepness * (t - 0.5f)) - SigmoidAtStart) / SigmoidSpan;
		}

		public void FixedUpdate()
		{
			if (m_nodes.Count == 0)
			{
				return;
			}
			float maxEndpointSpeed = Mathf.Max(m_nodes[0].rigidbody.linearVelocity.magnitude, m_nodes[m_nodes.Count - 1].rigidbody.linearVelocity.magnitude);
			Rope rightRope = (!(m_rightPart != null)) ? null : m_rightPart.GetComponent<Rope>();
			if (rightRope)
			{
				Vector3 lastPosition = m_nodes[m_nodes.Count - 1].rigidbody.position;
				Vector3 firstPosition = rightRope.FirstSegment.GetComponent<Rigidbody>().position;
				if (Vector3.Distance(lastPosition, firstPosition) > JoinSnapDistance)
				{
					rightRope.FirstSegment.GetComponent<Rigidbody>().position = lastPosition;
				}
			}
			for (int nodeIndex = 0; nodeIndex < m_nodes.Count; nodeIndex++)
			{
				Rigidbody nodeBody = m_nodes[nodeIndex].rigidbody;
				Rigidbody previousBody;
				if (nodeIndex == 0)
				{
					previousBody = nodeBody;
				}
				else
				{
					previousBody = m_nodes[nodeIndex - 1].rigidbody;
				}
				Rigidbody nextBody;
				if (nodeIndex == m_nodes.Count - 1)
				{
					nextBody = nodeBody;
				}
				else
				{
					nextBody = m_nodes[nodeIndex + 1].rigidbody;
				}
				const float neighbourVelocityWeight = 0.4f;
				const float relativeSpeedDrag = 0.02f;
				const float nodeBaseDamping = 0.5f;
				const float nodeExtraDampingAtRest = 6f;
				const float endpointSpeedDampingFalloff = 4f;
				float relativeSpeed = (nodeBody.linearVelocity - neighbourVelocityWeight * previousBody.linearVelocity - neighbourVelocityWeight * nextBody.linearVelocity).magnitude;
				nodeBody.AddForce(-relativeSpeedDrag * relativeSpeed * relativeSpeed * nodeBody.linearVelocity.normalized, ForceMode.Force);
				nodeBody.linearDamping = nodeBaseDamping + nodeExtraDampingAtRest / (1f + endpointSpeedDampingFalloff * maxEndpointSpeed * maxEndpointSpeed);
			}
			for (int linkIndex = 1; linkIndex < m_nodes.Count; linkIndex++)
			{
				if (!m_ropeCut || linkIndex != m_cutIndex)
				{
					Rigidbody previousBody = m_nodes[linkIndex - 1].rigidbody;
					Rigidbody nextBody = m_nodes[linkIndex].rigidbody;
					Vector3 linkVector = nextBody.gameObject.transform.position - previousBody.gameObject.transform.position;
					float linkDistance = linkVector.magnitude;
					const float tensionStartDistance = 0.5f;
					const float compressionStartDistance = 0.4f;
					if (linkDistance > tensionStartDistance)
					{
						linkDistance -= tensionStartDistance;
						if (linkDistance < 1f)
						{
							const float smallStretchExponent = 0.75f;
							linkDistance = FloatMath.Pow(linkDistance, smallStretchExponent);
						}
						else
						{
							linkDistance = linkDistance * linkDistance;
						}
						const float maxTensionResponse = 2f;
						const float linkTensionScale = 70f;
						linkDistance = Mathf.Clamp(linkDistance, 0f, maxTensionResponse);
						linkVector = linkDistance * linkVector.normalized;
						Vector3 oppositeForce = -linkVector;
						previousBody.AddForce(linkTensionScale * linkVector, ForceMode.Force);
						nextBody.AddForce(linkTensionScale * oppositeForce, ForceMode.Force);
					}
					else if (linkDistance < compressionStartDistance)
					{
						const float linkCompressionScale = 50f;
						previousBody.AddForce(linkCompressionScale * (linkDistance - compressionStartDistance) * linkVector.normalized, ForceMode.Force);
						nextBody.AddForce(-linkCompressionScale * (linkDistance - compressionStartDistance) * linkVector.normalized, ForceMode.Force);
					}
				}
			}
			if (!m_ropeCut)
			{
				PullEndpoints();
			}
		}

		private void PullEndpoints()
		{
			const float innerLinkBreakDistance = 1.25f;
			const float endLinkBreakDistance = 1.75f;
			float totalLength = 0f;
			for (int nodeIndex = 1; nodeIndex < m_nodes.Count; nodeIndex++)
			{
				Rigidbody previousBody = m_nodes[nodeIndex - 1].rigidbody;
				Rigidbody nextBody = m_nodes[nodeIndex].rigidbody;
				if (previousBody && nextBody)
				{
					float linkDistance = Vector3.Distance(previousBody.position, nextBody.position);
					if (nodeIndex > 1 && nodeIndex < m_nodes.Count - 2)
					{
						if (linkDistance > innerLinkBreakDistance)
						{
							Cut(nodeIndex);
							return;
						}
					}
					else if (linkDistance > endLinkBreakDistance)
					{
						Cut(nodeIndex);
						return;
					}
					totalLength += linkDistance;
				}
			}
			const float restLengthPerNode = 0.5f;
			const float endpointSlackMultiplier = 1.18f;
			float restLength = restLengthPerNode * (float)m_nodes.Count;
			float stretchFactor = totalLength / (endpointSlackMultiplier * restLength) - 1f;
			float maxStretch = MaxStretch;
			stretchFactor = maxStretch * ResponseCurve(stretchFactor / maxStretch);
			stretchFactor = Mathf.Clamp(stretchFactor, 0f, maxStretch);
			float stretchDelta = stretchFactor - m_previousStretchFactor;
			m_previousStretchFactor = stretchFactor;
			if (totalLength > endpointSlackMultiplier * restLength)
			{
				Rigidbody endpointBody = m_nodes[0].rigidbody;
				Rigidbody neighbourBody = m_nodes[1].rigidbody;
				Vector3 endpointPosition = endpointBody.position;
				Vector3 neighbourPosition = neighbourBody.position;
				if (stretchDelta < 0f)
				{
					const float stretchRecoveryScale = 0.7f;
					stretchFactor *= stretchRecoveryScale;
				}
				float maxPullForce = MaxPullForce;
				float forceMagnitude = maxPullForce * stretchFactor;
				const float endpointForceCap = 300f;
				forceMagnitude = Mathf.Clamp(forceMagnitude, 0f, endpointForceCap);
				Vector3 pullVector = forceMagnitude * (neighbourPosition - endpointPosition).normalized;
				if (LeftPart)
				{
					endpointBody.AddForceAtPosition(pullVector, endpointPosition, ForceMode.Force);
				}
				endpointBody = m_nodes[m_nodes.Count - 1].rigidbody;
				neighbourBody = m_nodes[m_nodes.Count - 2].rigidbody;
				endpointPosition = endpointBody.position;
				neighbourPosition = neighbourBody.position;
				pullVector = forceMagnitude * (neighbourPosition - endpointPosition).normalized;
				if (RightPart)
				{
					endpointBody.AddForceAtPosition(pullVector, endpointPosition, ForceMode.Force);
				}
			}
		}

		public GameObject m_segment;

		public Material m_material;

		public GameObject m_gridVisualizationNode;

		private BasePart m_leftPart;

		private BasePart m_rightPart;

		private List<Rope.Node> m_nodes = new List<Rope.Node>();

		private LineRenderer m_lineRenderer;

		private LineRenderer m_rightSegmentRenderer;

		private bool m_ropeCut;

		private int m_cutIndex;

		private List<Vector3> m_splinePoints = new List<Vector3>();

		private float m_previousStretchFactor;

		private struct Node
		{
			public Node(GameObject gameObject, Rigidbody rigidbody, Joint joint)
			{
				this.gameObject = gameObject;
				this.rigidbody = rigidbody;
				this.joint = joint;
			}

			public GameObject gameObject;

			public Rigidbody rigidbody;

			public Joint joint;
		}
	}
}
