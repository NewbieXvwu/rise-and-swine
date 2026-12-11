using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class Tutorial : WPFMonoBehaviour
	{
		// The pointer and its click indicator draw above the popup layer.
		private const int PointerSortingOrder = 3002;

		// The tutorial pointer starts above the button it points at, waits,
		// moves to it, presses, and waits again after releasing.
		private const float PointerStartHeight = 21f;
		private const float InitialPointerWait = 0.1f;
		private const float TutorialMoveDuration = 2.5f;
		private const float AfterPressWait = 0.75f;

		// Dragging a part starts above the part button and takes two moves
		// before the pointer waits and releases.
		private const float DragStartDrop = 3f;
		private const float DragMoveDuration = 1.5f;
		private const float DropMoveDuration = 1.75f;
		private const float DropWait = 0.2f;

		// The play button's path starts high above it and approaches in an arc.
		private const float StartButtonDropHeight = 11f;
		private const float StartButtonApproach = 5.5f;

		// The tutorial starts once the camera has stopped for a moment.
		private const float CameraSettlePollInterval = 0.2f;
		private const float CameraStillThreshold = 0.05f;

		private void Start()
		{
			EventManager.Connect(this, new EventManager.OnEvent<GameStateChanged>(ReceiveGameStateChanged));
			EventManager.Connect(this, new EventManager.OnEvent<UIEvent>(ReceiveUIEvent));
			m_pointerVisual = Instantiate<GameObject>(m_pointerPrefab);
			m_clickIndicator = Instantiate<GameObject>(m_clickIndicatorPrefab);
			m_clickIndicator.SetActive(false);
			m_pointerVisual.GetComponentInChildren<Renderer>().sortingLayerName = "Popup";
			m_clickIndicator.GetComponentInChildren<Renderer>().sortingLayerName = "Popup";
			Tutorial.SetOrderInLayer(m_pointerVisual, PointerSortingOrder);
			Tutorial.SetOrderInLayer(m_clickIndicator, PointerSortingOrder);
			m_pointer = new Pointer(m_pointerVisual, m_clickIndicator);
		}

		public void ReceiveUIEvent(UIEvent data)
		{
			UIEvent.Type eventType = data.type;
			if (eventType != UIEvent.Type.OpenIapMenu)
			{
				if (eventType == UIEvent.Type.CloseIapMenu)
				{
					m_shopIsOpen = false;
				}
			}
			else
			{
				m_shopIsOpen = true;
			}
		}

		public static void SetRenderQueue(GameObject parent, int queue)
		{
			Renderer renderer = parent.GetComponent<Renderer>();
			if (renderer != null && renderer.sharedMaterial != null)
			{
				renderer.material.renderQueue = queue;
			}
			for (int childIndex = 0; childIndex < parent.transform.childCount; childIndex++)
			{
				Tutorial.SetRenderQueue(parent.transform.GetChild(childIndex).gameObject, queue);
			}
		}

		public static void SetOrderInLayer(GameObject parent, int order)
		{
			Renderer renderer = parent.GetComponent<Renderer>();
			if (renderer != null)
			{
				renderer.sortingOrder = order;
			}
			for (int childIndex = 0; childIndex < parent.transform.childCount; childIndex++)
			{
				Tutorial.SetOrderInLayer(parent.transform.GetChild(childIndex).gameObject, order);
			}
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<GameStateChanged>(ReceiveGameStateChanged));
			EventManager.Disconnect(new EventManager.OnEvent<UIEvent>(ReceiveUIEvent));
		}

		public static Vector3 PositionOnSpline(List<Vector3> controlPoints, float t)
		{
			int count = controlPoints.Count;
			int segment = Mathf.FloorToInt(t * (float)(count - 1));
			Vector3 previousPoint = controlPoints[Mathf.Clamp(segment - 1, 0, count - 1)];
			Vector3 startPoint = controlPoints[Mathf.Clamp(segment, 0, count - 1)];
			Vector3 endPoint = controlPoints[Mathf.Clamp(segment + 1, 0, count - 1)];
			Vector3 nextPoint = controlPoints[Mathf.Clamp(segment + 2, 0, count - 1)];
			float segmentFraction = t * (float)(count - 1) - (float)segment;
			return MathsUtil.CatmullRomInterpolate(previousPoint, startPoint, endPoint, nextPoint, segmentFraction);
		}

		private void Update()
		{
			// The toolbox button appears with the building screen: looked for every
			// frame until it does.
			if (m_toolBoxButton == null && GameObject.Find("ToolBoxButton") != null)
			{
				m_toolBoxButton = GameObject.Find("ToolBoxButton").GetComponent<ToolboxButton>();
			}
			if (!m_setupCompleted || m_shopIsOpen)
			{
				return;
			}
			if (WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Building)
			{
				if ((m_state == Tutorial.State.OpenBook || m_state == Tutorial.State.DragPart || m_state == Tutorial.State.Initial) && WPFMonoBehaviour.levelManager.ContraptionProto.FindPig() != null && !m_contraptionStarted)
				{
					m_pointer.Show(false);
					m_state = Tutorial.State.StartContraption;
					m_playing = true;
					m_timeline = m_startContraptionTimeline;
					m_timeline.Start();
				}
				if (!m_playing && (m_state == Tutorial.State.DragPart || m_state == Tutorial.State.Initial) && WPFMonoBehaviour.levelManager.ContraptionProto.Parts.Count == 0 && m_constructionUI && !m_constructionUI.IsDragging())
				{
					m_playing = true;
					m_state = Tutorial.State.DragPart;
					m_timeline = m_dragPartTimeline;
					m_timeline.Start();
				}
				if (m_state == Tutorial.State.StartContraption && WPFMonoBehaviour.levelManager.ContraptionProto.FindPig() == null)
				{
					m_state = Tutorial.State.Initial;
					m_playing = false;
					m_pointer.Show(false);
				}
				if (m_toolBoxButton != null && m_toolBoxButton.ToolboxOpen)
				{
					m_playing = false;
					m_pointer.Show(false);
				}
				if (!m_playing && m_state == Tutorial.State.OpenBook)
				{
					if (!m_tutorialBookOpened)
					{
						m_playing = true;
						m_timeline = m_tutorialTimeline;
						m_timeline.Start();
					}
					else
					{
						m_state = Tutorial.State.Initial;
						m_playing = false;
						m_pointer.Show(false);
					}
				}
			}
			if (!m_playing)
			{
				return;
			}
			m_timeline.Update();
			if (m_timeline.IsFinished())
			{
				m_timeline.Start();
			}
			if ((m_state == Tutorial.State.DragPart || m_state == Tutorial.State.DragPig) && m_constructionUI.IsDragging())
			{
				m_playing = false;
				m_pointer.Show(false);
			}
			if (m_state == Tutorial.State.StartEngine && WPFMonoBehaviour.levelManager.ContraptionRunning && WPFMonoBehaviour.levelManager.ContraptionRunning.SomePoweredPartsEnabled())
			{
				m_playing = false;
				m_pointer.Show(false);
			}
		}

		private void SetupTutorial()
		{
			m_playing = true;
			InGameGUI inGameGUI = WPFMonoBehaviour.levelManager.InGameGUI;
			m_partselector = inGameGUI.BuildMenu.PartSelector;
			m_constructionUI = WPFMonoBehaviour.levelManager.ConstructionUI;
			GameObject tutorialButton = inGameGUI.BuildMenu.TutorialButton;
			GameObject playButton = inGameGUI.BuildMenu.PlayButton;
			if (m_constructionUI == null)
			{
				return;
			}
			m_tutorialTimeline = new PointerTimeLine(m_pointer);
			List<Vector3> tutorialPath = new List<Vector3>();
			tutorialPath.Add(tutorialButton.transform.position + PointerStartHeight * Vector3.down);
			tutorialPath.Add(tutorialButton.transform.position);
			m_tutorialTimeline.AddEvent(new PointerTimeLine.Wait(InitialPointerWait));
			m_tutorialTimeline.AddEvent(new PointerTimeLine.Move(tutorialPath, TutorialMoveDuration));
			m_tutorialTimeline.AddEvent(new PointerTimeLine.Press());
			m_tutorialTimeline.AddEvent(new PointerTimeLine.Wait(0.5f));
			m_tutorialTimeline.AddEvent(new PointerTimeLine.Release());
			m_tutorialTimeline.AddEvent(new PointerTimeLine.Wait(AfterPressWait));
			m_tutorialTimeline.AddEvent(new PointerTimeLine.Hide());
			m_dragPartTimeline = new PointerTimeLine(m_pointer);
			ConstructionUI.PartDesc partDesc = m_constructionUI.FindPartDesc(PartIds.WoodenFrame);
			GameObject partButton = m_partselector.FindPartButton(partDesc);
			Vector3 partButtonPosition = partButton.transform.position;
			Vector3 dropPosition = m_constructionUI.GridPositionToGuiPosition(m_dragTargetX, m_dragTargetY);
			List<Vector3> partDragPath = new List<Vector3>();
			partDragPath.Add(partButtonPosition + DragStartDrop * Vector3.down + 1f * Vector3.left);
			partDragPath.Add(partButtonPosition);
			m_dragPartTimeline.AddEvent(new PointerTimeLine.Move(partDragPath, DragMoveDuration));
			List<Vector3> partMovePath = new List<Vector3>();
			partMovePath.Add(partButtonPosition);
			partMovePath.Add(0.5f * (partButtonPosition + dropPosition) + 0.5f * Vector3.left);
			partMovePath.Add(dropPosition);
			m_dragPartTimeline.AddEvent(new PointerTimeLine.Press());
			m_dragPartTimeline.AddEvent(new PointerTimeLine.Wait(0.5f));
			m_dragPartTimeline.AddEvent(new PointerTimeLine.Move(partMovePath, DropMoveDuration));
			m_dragPartTimeline.AddEvent(new PointerTimeLine.Wait(DropWait));
			m_dragPartTimeline.AddEvent(new PointerTimeLine.Release());
			m_dragPartTimeline.AddEvent(new PointerTimeLine.Wait(0.5f));
			m_dragPartTimeline.AddEvent(new PointerTimeLine.Hide());
			m_dragPartTimeline.AddEvent(new PointerTimeLine.Wait(2f));
			ConstructionUI.PartDesc pigPartDesc = m_constructionUI.FindPartDesc(PartIds.Pig);
			GameObject pigButton = m_partselector.FindPartButton(pigPartDesc);
			Vector3 pigButtonPosition = pigButton.transform.position;
			Vector3 pigDropPosition = m_constructionUI.GridPositionToGuiPosition(m_pigTargetX, m_pigTargetY);
			m_dragPigTimeline = new PointerTimeLine(m_pointer);
			List<Vector3> pigDragPath = new List<Vector3>();
			pigDragPath.Add(pigButtonPosition + DragStartDrop * Vector3.down + 1f * Vector3.left);
			pigDragPath.Add(pigButtonPosition);
			m_dragPigTimeline.AddEvent(new PointerTimeLine.Move(pigDragPath, DragMoveDuration));
			List<Vector3> pigMovePath = new List<Vector3>();
			pigMovePath.Add(pigButtonPosition);
			pigMovePath.Add(0.5f * (pigButtonPosition + pigDropPosition) + 0.5f * Vector3.left);
			pigMovePath.Add(pigDropPosition);
			m_dragPigTimeline.AddEvent(new PointerTimeLine.Press());
			m_dragPigTimeline.AddEvent(new PointerTimeLine.Wait(0.5f));
			m_dragPigTimeline.AddEvent(new PointerTimeLine.Move(pigMovePath, DropMoveDuration));
			m_dragPigTimeline.AddEvent(new PointerTimeLine.Wait(DropWait));
			m_dragPigTimeline.AddEvent(new PointerTimeLine.Release());
			m_dragPigTimeline.AddEvent(new PointerTimeLine.Wait(0.5f));
			m_dragPigTimeline.AddEvent(new PointerTimeLine.Hide());
			m_dragPigTimeline.AddEvent(new PointerTimeLine.Wait(2f));
			m_startContraptionTimeline = new PointerTimeLine(m_pointer);
			List<Vector3> startPath = new List<Vector3>();
			startPath.Add(playButton.transform.position + StartButtonDropHeight * Vector3.down);
			startPath.Add(playButton.transform.position + StartButtonApproach * Vector3.down + 0.5f * Vector3.left);
			startPath.Add(playButton.transform.position);
			m_startContraptionTimeline.AddEvent(new PointerTimeLine.Wait(1f));
			m_startContraptionTimeline.AddEvent(new PointerTimeLine.Move(startPath, 2f));
			m_startContraptionTimeline.AddEvent(new PointerTimeLine.Press());
			m_startContraptionTimeline.AddEvent(new PointerTimeLine.Wait(0.5f));
			m_startContraptionTimeline.AddEvent(new PointerTimeLine.Release());
			m_startContraptionTimeline.AddEvent(new PointerTimeLine.Wait(AfterPressWait));
			m_startContraptionTimeline.AddEvent(new PointerTimeLine.Hide());
			if (!m_tutorialBookOpened)
			{
				m_state = Tutorial.State.OpenBook;
				m_timeline = m_tutorialTimeline;
				m_timeline.Start();
			}
			else if (WPFMonoBehaviour.levelManager.ContraptionProto.Parts.Count == 0)
			{
				m_state = Tutorial.State.DragPart;
				m_timeline = m_dragPartTimeline;
				m_timeline.Start();
			}
			else if (!m_contraptionStarted)
			{
				m_state = Tutorial.State.StartContraption;
				m_timeline = m_startContraptionTimeline;
				m_timeline.Start();
			}
			else
			{
				m_playing = false;
			}
			m_setupCompleted = true;
		}

		private void ReceiveGameStateChanged(GameStateChanged data)
		{
			m_setupCompleted = false;
			if (data.state == LevelManager.GameState.TutorialBook)
			{
				m_state = Tutorial.State.Initial;
				m_playing = false;
				m_pointer.Show(false);
				m_tutorialBookOpened = true;
			}
			else if (data.state == LevelManager.GameState.Building)
			{
				if (!m_finished)
				{
					StartCoroutine(StartTutorial());
				}
			}
			else if (data.state == LevelManager.GameState.Running)
			{
				m_playing = false;
				m_pointer.Show(false);
				m_state = Tutorial.State.Initial;
				m_contraptionStarted = true;
			}
			else
			{
				m_playing = false;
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
				SetupTutorial();
			}
			yield break;
		}

		private IEnumerator StartEngineTutorial()
		{
			yield return new WaitForSeconds(0.5f);
			if (WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Running)
			{
				m_startEnginesTimeLine = new PointerTimeLine(m_pointer);
				GameObject enginesButton = GameObject.Find("300_EnginesButton");
				// Only a contraption with engines has the button: no pointer then.
				if (enginesButton)
				{
					List<Vector3> enginesPath = new List<Vector3>();
					enginesPath.Add(enginesButton.transform.position + StartButtonDropHeight * Vector3.down);
					enginesPath.Add(enginesButton.transform.position + StartButtonApproach * Vector3.down + 0.5f * Vector3.left);
					enginesPath.Add(enginesButton.transform.position);
					m_startEnginesTimeLine.AddEvent(new PointerTimeLine.Wait(1f));
					m_startEnginesTimeLine.AddEvent(new PointerTimeLine.Move(enginesPath, 2f));
					m_startEnginesTimeLine.AddEvent(new PointerTimeLine.Press());
					m_startEnginesTimeLine.AddEvent(new PointerTimeLine.Wait(0.5f));
					m_startEnginesTimeLine.AddEvent(new PointerTimeLine.Release());
					m_startEnginesTimeLine.AddEvent(new PointerTimeLine.Wait(AfterPressWait));
					m_startEnginesTimeLine.AddEvent(new PointerTimeLine.Hide());
					m_timeline = m_startEnginesTimeLine;
					m_timeline.Start();
					m_state = Tutorial.State.StartEngine;
					m_playing = true;
				}
			}
			yield break;
		}

		public GameObject m_pointerPrefab;

		public GameObject m_clickIndicatorPrefab;

		public int m_dragTargetX;

		public int m_dragTargetY = 1;

		public int m_pigTargetX;

		public int m_pigTargetY = 1;

		private bool m_playing;

		private bool m_finished;

		private bool m_setupCompleted;

		private PartSelector m_partselector;

		private ConstructionUI m_constructionUI;

		private GameObject m_pointerVisual;

		private GameObject m_clickIndicator;

		private Pointer m_pointer;

		private PointerTimeLine m_tutorialTimeline;

		private PointerTimeLine m_dragPartTimeline;

		private PointerTimeLine m_dragPigTimeline;

		private PointerTimeLine m_startContraptionTimeline;

		private PointerTimeLine m_startEnginesTimeLine;

		private PointerTimeLine m_timeline;

		private State m_state;

		private bool m_tutorialBookOpened;

		private bool m_contraptionStarted;

		private ToolboxButton m_toolBoxButton;

		private bool m_shopIsOpen;

		private enum State
		{
			Initial,
			OpenBook,
			DragPart,
			DragPig,
			StartContraption,
			StartEngine
		}

		public class Pointer
		{
			// The pointer's resting and pressed scales.
			private const float PointerRestScale = 1.05f;
			private const float PointerPressedScale = 0.85f;

			public Pointer(GameObject pointer, GameObject clickIndicator)
			{
				m_pointer = pointer;
				m_pointer.transform.localScale = PointerRestScale * Vector3.zero;
				m_clickIndicator = clickIndicator;
			}

			public void SetPressHandler(OnPress onPress)
			{
				this.onPress = onPress;
			}

			public void SetPosition(Vector3 position)
			{
				m_pointer.transform.position = position;
			}

			public void Show(bool show)
			{
				if (m_pointer)
				{
					m_pointer.SetActive(show);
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
				m_pressTimer += Time.unscaledDeltaTime;
				if (m_clickIndicatorOn && m_pressTimer >= 0.5f)
				{
					m_clickIndicatorOn = false;
					if (m_clickIndicator)
					{
						m_clickIndicator.SetActive(false);
					}
				}
			}

			private GameObject m_pointer;

			private GameObject m_clickIndicator;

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
					PointerEvent pointerEvent = m_events[m_eventIndex];
					pointerEvent.Update();
					if (pointerEvent.Finished())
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
					m_timer += Time.unscaledDeltaTime;
					if (m_timer >= m_time)
					{
						m_finished = true;
					}
					float pathProgress = MathsUtil.EaseInOutQuad(m_timer, 0f, 1f, m_time);
					pathProgress = 0.5f * pathProgress + 0.5f * (m_timer / m_time);
					m_pointer.SetPosition(Tutorial.PositionOnSpline(m_positions, pathProgress));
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
					m_timer += Time.unscaledDeltaTime;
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
