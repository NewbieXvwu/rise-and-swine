using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class RotationTutorial : WPFMonoBehaviour
	{
		// The tutorial's pointer, click indicator and rotation icon draw at this
		// render queue.
		private const int TutorialRenderQueue = 3002;

		// The pointer starts this far below the part it points at.
		private const float PointerStartOffset = 0.3f;

		// The tutorial starts once the camera has stopped for a moment.
		private const float CameraSettlePollInterval = 0.2f;
		private const float CameraStillThreshold = 0.05f;

		private void Start()
		{
			if (GameProgress.GetBool(ProgressKeys.RotationTutorialCompleted(Singleton<GameManager>.Instance.CurrentSceneName), false, GameProgress.Location.Local, null))
			{
				m_state = RotationTutorial.State.Stopped;
				return;
			}
			EventManager.Connect(this, new EventManager.OnEvent<GameStateChanged>(ReceiveGameStateChanged));
			m_pointerVisual = Instantiate<GameObject>(m_pointerPrefab);
			m_clickIndicator = Instantiate<GameObject>(m_clickIndicatorPrefab);
			m_rotationIcon = Instantiate<GameObject>(m_rotationIconPrefab);
			m_clickIndicator.SetActive(false);
			SetRenderQueue(m_pointerVisual, TutorialRenderQueue);
			SetRenderQueue(m_clickIndicator, TutorialRenderQueue);
			SetRenderQueue(m_rotationIcon, TutorialRenderQueue);
			m_pointer = new Pointer(m_pointerVisual, m_clickIndicator, m_rotationIcon);
			m_acceptablePartsList = new List<ResourceId>();
			m_acceptablePartsList.Add(PartIds.CokeBottle);
			m_acceptablePartsList.Add(PartIds.SpringBoxingGlove);
			m_acceptablePartsList.Add(PartIds.GrapplingHook);
		}

		private void SetRenderQueue(GameObject parent, int queue)
		{
			if (parent.GetComponent<Renderer>() && parent.GetComponent<Renderer>().sharedMaterial)
			{
				parent.GetComponent<Renderer>().material.renderQueue = queue;
			}
			for (int childIndex = 0; childIndex < parent.transform.childCount; childIndex++)
			{
				SetRenderQueue(parent.transform.GetChild(childIndex).gameObject, queue);
			}
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<GameStateChanged>(ReceiveGameStateChanged));
		}

		public static Vector3 PositionOnSpline(List<Vector3> controlPoints, float t)
		{
			int pointCount = controlPoints.Count;
			int segmentIndex = Mathf.FloorToInt(t * (float)(pointCount - 1));
			Vector3 point0 = controlPoints[Mathf.Clamp(segmentIndex - 1, 0, pointCount - 1)];
			Vector3 point1 = controlPoints[Mathf.Clamp(segmentIndex, 0, pointCount - 1)];
			Vector3 point2 = controlPoints[Mathf.Clamp(segmentIndex + 1, 0, pointCount - 1)];
			Vector3 point3 = controlPoints[Mathf.Clamp(segmentIndex + 2, 0, pointCount - 1)];
			float segmentT = t * (float)(pointCount - 1) - (float)segmentIndex;
			return MathsUtil.CatmullRomInterpolate(point0, point1, point2, point3, segmentT);
		}

		private void Update()
		{
			if (m_state == RotationTutorial.State.Waiting)
			{
				foreach (ResourceId acceptablePartId in m_acceptablePartsList)
				{
					if (WPFMonoBehaviour.levelManager.ContraptionProto.HasPart(acceptablePartId))
					{
						m_startTimer -= Time.deltaTime;
						if (m_startTimer <= 0f)
						{
							SetupTutorial();
						}
					}
				}
			}
			else if (m_state == RotationTutorial.State.Playing)
			{
				if (m_targetPart)
				{
					m_timeline.Update();
					if (m_timeline.IsFinished())
					{
						m_timeline.Start();
					}
					if (m_targetPart.transform.position != m_originalTargetPosition)
					{
						SetupTutorial();
					}
					if (m_targetPart.m_gridRotation == m_originalTargetRotation)
					{
						m_originalTargetRotation = m_targetPart.m_gridRotation;
						m_pointer.Show(false);
						m_startTimer = 1f;
						m_state = RotationTutorial.State.Stopped;
						GameProgress.SetBool(ProgressKeys.RotationTutorialCompleted(Singleton<GameManager>.Instance.CurrentSceneName), true, GameProgress.Location.Local);
					}
				}
				else
				{
					foreach (ResourceId acceptablePartId in m_acceptablePartsList)
					{
						if (WPFMonoBehaviour.levelManager.ContraptionProto.HasPart(acceptablePartId))
						{
							m_startTimer -= Time.deltaTime;
							if (m_startTimer <= 0f)
							{
								SetupTutorial();
							}
						}
						else
						{
							m_pointer.Show(false);
							m_startTimer = 1f;
						}
					}
				}
			}
		}

		private void SetupTutorial()
		{
			foreach (ResourceId acceptablePartId in m_acceptablePartsList)
			{
				m_targetPart = WPFMonoBehaviour.levelManager.ContraptionProto.FindPart(acceptablePartId);
				if (m_targetPart != null)
				{
					break;
				}
			}
			if (m_targetPart == null)
			{
				throw new MissingReferenceException("Could not find a proper part for rotation tutorial.");
			}
			m_originalTargetPosition = m_targetPart.transform.position;
			m_state = RotationTutorial.State.Playing;
			m_timeline = new PointerTimeLine(m_pointer);
			Vector3 screenPosition = WPFMonoBehaviour.ingameCamera.GetComponent<Camera>().WorldToScreenPoint(m_targetPart.transform.position + PointerStartOffset * Vector3.down);
			Vector3 worldPosition = WPFMonoBehaviour.hudCamera.GetComponent<Camera>().ScreenToWorldPoint(screenPosition);
			List<Vector3> pathPoints = new List<Vector3>();
			pathPoints.Add(worldPosition);
			m_timeline.AddEvent(new PointerTimeLine.Move(pathPoints, 0.5f));
			m_timeline.AddEvent(new PointerTimeLine.Press());
			m_timeline.AddEvent(new PointerTimeLine.Wait(0.5f));
			m_timeline.Start();
		}

		private void ReceiveGameStateChanged(GameStateChanged data)
		{
			if (m_state == RotationTutorial.State.Stopped)
			{
				return;
			}
			if (data.state == LevelManager.GameState.Building)
			{
				StartCoroutine(StartTutorial());
			}
			else
			{
				m_state = RotationTutorial.State.Initial;
				m_pointer.Show(false);
			}
		}

		private IEnumerator StartTutorial()
		{
			Vector3 cameraPosition;
			do
			{
				cameraPosition = WPFMonoBehaviour.ingameCamera.transform.position;
				yield return new WaitForSeconds(CameraSettlePollInterval);
			}
			while (Vector3.Distance(WPFMonoBehaviour.ingameCamera.transform.position, cameraPosition) >= CameraStillThreshold);
			if (WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building)
			{
				m_state = RotationTutorial.State.Waiting;
				m_startTimer = 1f;
			}
			yield break;
		}

		public GameObject m_pointerPrefab;

		public GameObject m_clickIndicatorPrefab;

		public GameObject m_rotationIconPrefab;

		private GameObject m_pointerVisual;

		private GameObject m_clickIndicator;

		private GameObject m_rotationIcon;

		private ConstructionUI m_constructionUI;

		private PartSelector m_partselector;

		private Pointer m_pointer;

		private State m_state;

		private BasePart m_targetPart;

		[SerializeField]
		private BasePart.GridRotation m_originalTargetRotation;

		private Vector3 m_originalTargetPosition;

		private PointerTimeLine m_timeline;

		private float m_startTimer = 1f;

		private const string m_rotationTutorialKey = "_Rotation_Tutorial_Completed";

		private List<ResourceId> m_acceptablePartsList;

		private enum State
		{
			Initial,
			Waiting,
			Playing,
			Stopped
		}

		public class Pointer
		{
			// The pointer's resting and pressed scales, and where the rotation
			// icon sits relative to the pointer.
			private const float PointerRestScale = 1.05f;
			private const float PointerPressedScale = 0.85f;
			private const float RotationIconUpOffset = 2.75f;
			private const float RotationIconRightOffset = 0.25f;

			public Pointer(GameObject pointer, GameObject clickIndicator, GameObject rotationIcon)
			{
				m_pointer = pointer;
				m_pointer.transform.localScale = PointerRestScale * Vector3.zero;
				m_clickIndicator = clickIndicator;
				m_rotationIcon = rotationIcon;
			}

			public void SetPressHandler(OnPress onPress)
			{
				this.onPress = onPress;
			}

			public void SetPosition(Vector3 position)
			{
				m_pointer.transform.position = position;
				m_rotationIcon.transform.position = position - RotationIconUpOffset * Vector3.up + RotationIconRightOffset * Vector3.right;
			}

			public void Show(bool show)
			{
				// The pointer and icon are scene roots of their own. When the level
				// is torn down they can be destroyed before LevelManager.OnDestroy
				// sends its last state change here (Tutorial.Pointer has the same
				// checks).
				if (m_pointer)
				{
					m_pointer.SetActive(show);
				}
				if (m_rotationIcon)
				{
					m_rotationIcon.SetActive(show);
				}
				if (!show && m_clickIndicator)
				{
					m_clickIndicator.SetActive(false);
				}
			}

			public void Press()
			{
				m_pressTimer = 0f;
				m_clickIndicatorOn = true;
				if (m_clickIndicator)
				{
					m_clickIndicator.SetActive(true);
					m_clickIndicator.transform.position = m_pointer.transform.position;
				}
				m_pointer.transform.localScale = PointerPressedScale * Vector3.one;
				if (onPress != null)
				{
					onPress();
				}
			}

			public void Release()
			{
				m_pointer.transform.localScale = PointerRestScale * Vector3.one;
			}

			public void Update()
			{
				m_pressTimer += Time.deltaTime;
				if (m_clickIndicatorOn && m_pressTimer >= 0.5f)
				{
					m_clickIndicatorOn = false;
					if (m_clickIndicator)
					{
						m_clickIndicator.SetActive(false);
					}
				}
				m_rotationIcon.transform.Rotate(Vector3.forward, -1f * Time.deltaTime);
			}

			private GameObject m_pointer;

			private GameObject m_clickIndicator;

			private GameObject m_rotationIcon;

			private float m_pressTimer;

			private bool m_clickIndicatorOn;

			private OnPress onPress;

			public delegate void OnPress();
		}

		public class PointerTimeLine
		{
			public PointerTimeLine(Pointer pointer)
			{
				m_pointer = pointer;
			}

			public bool IsFinished()
			{
				return m_finished;
			}

			public void Start()
			{
				m_pointer.Release();
				m_eventIndex = 0;
				if (m_eventIndex < m_events.Count)
				{
					m_events[m_eventIndex].Start();
				}
				m_finished = false;
			}

			public void Update()
			{
				if (m_eventIndex < m_events.Count)
				{
					PointerEvent currentEvent = m_events[m_eventIndex];
					currentEvent.Update();
					if (currentEvent.Finished())
					{
						m_eventIndex++;
						if (m_eventIndex < m_events.Count)
						{
							m_events[m_eventIndex].Start();
						}
						else
						{
							m_finished = true;
						}
					}
				}
				m_pointer.Update();
			}

			public void AddEvent(PointerEvent e)
			{
				e.SetPointer(m_pointer);
				m_events.Add(e);
			}

			private Pointer m_pointer;

			private List<PointerEvent> m_events = new List<PointerEvent>();

			private Vector3 m_position;

			private int m_eventIndex;

			private bool m_finished;

			public class PointerEvent
			{
				public void SetPointer(Pointer pointer)
				{
					m_pointer = pointer;
				}

				public virtual void Start()
				{
				}

				public virtual void Update()
				{
				}

				public virtual bool Finished()
				{
					return m_finished;
				}

				protected Pointer m_pointer;

				protected bool m_finished;
			}

			public class Move : PointerEvent
			{
				public Move(List<Vector3> positions, float time)
				{
					m_time = time;
					m_positions = positions;
				}

				public override void Start()
				{
					m_timer = 0f;
					m_finished = false;
					if (m_positions.Count > 0)
					{
						m_pointer.SetPosition(m_positions[0]);
					}
					m_pointer.Show(true);
				}

				public override void Update()
				{
					m_timer += Time.deltaTime;
					if (m_timer >= m_time)
					{
						m_finished = true;
					}
					float easedProgress = MathsUtil.EaseInOutQuad(m_timer, 0f, 1f, m_time);
					easedProgress = 0.5f * easedProgress + 0.5f * (m_timer / m_time);
					m_pointer.SetPosition(Tutorial.PositionOnSpline(m_positions, easedProgress));
				}

				private float m_time;

				private float m_timer;

				private List<Vector3> m_positions;
			}

			public class Wait : PointerEvent
			{
				public Wait(float time)
				{
					m_time = time;
				}

				public override void Start()
				{
					m_finished = false;
					m_timer = 0f;
				}

				public override void Update()
				{
					m_timer += Time.deltaTime;
					if (m_timer > m_time)
					{
						m_finished = true;
					}
				}

				private float m_time;

				private float m_timer;
			}

			public class Press : PointerEvent
			{
				public override void Start()
				{
					m_pointer.Press();
					m_finished = true;
				}
			}

			public class Release : PointerEvent
			{
				public override void Start()
				{
					m_pointer.Release();
					m_finished = true;
				}
			}

			public class Hide : PointerEvent
			{
				public override void Start()
				{
					m_pointer.Show(false);
					m_finished = true;
				}
			}
		}
	}
}
