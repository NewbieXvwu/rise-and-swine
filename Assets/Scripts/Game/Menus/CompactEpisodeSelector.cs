using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Modding;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using UnityEngine;
using Sprite = RiseAndSwine.Ui.Sprite;

namespace RiseAndSwine.Menus
{
	public class CompactEpisodeSelector : MonoBehaviour
	{
		public bool IsRotated
		{
			get
			{
				return m_isRotated;
			}
		}

		public bool IsRotating
		{
			get
			{
				return m_isRotating;
			}
		}

		public List<GameObject> Episodes
		{
			get
			{
				return m_episodes;
			}
		}

		public static CompactEpisodeSelector Instance
		{
			get
			{
				return CompactEpisodeSelector.instance;
			}
		}

		private List<GameObject> CurrentEpisodes
		{
			get
			{
				if (m_isRotated)
				{
					return m_episodesToggled;
				}
				return m_episodes;
			}
		}

		private int EpisodeCount
		{
			get
			{
				if (m_isRotated)
				{
					return m_episodesToggled.Count;
				}
				return m_episodes.Count;
			}
		}

		private float HorizontalGap
		{
			get
			{
				float screenWidth = 2f * m_hudCamera.orthographicSize * (float)Screen.width / (float)Screen.height;
				float sideInset = EdgeMargin + m_episodeSize.x / 2f + m_scrollButtonMargin;
				float usableWidth = screenWidth - 2f * sideInset;
				float gap = usableWidth / (float)(EpisodeCount - 1);
				if (gap < MinGap)
				{
					MinGap = 6.5f;
					EdgeMargin = 2f;
					sideInset = EdgeMargin + m_episodeSize.x / 2f + m_scrollButtonMargin;
					usableWidth = screenWidth - 2f * sideInset;
					m_episodesPerPage = (int)(usableWidth / MinGap) + 1;
					if (m_episodesPerPage < EpisodeCount && gameData != null && m_episodesPerPage > gameData.m_episodeLevels.Count)
					{
						m_episodesPerPage = gameData.m_episodeLevels.Count;
					}
					gap = MinGap;
				}
				else if (gap > MaxGap)
				{
					gap = MaxGap;
				}
				return gap;
			}
		}

		private float ScrollPivotWidth
		{
			get
			{
				return HorizontalGap * (float)EpisodeCount - m_episodeSize.x / 2f;
			}
		}

		private void Awake()
		{
			m_leftLimit = 0f;
			m_rightLimit = 0f;
			CompactEpisodeSelector.instance = this;
			Singleton<GameManager>.Instance.CreateMenuBackground();
			m_hudCamera = GameObject.FindGameObjectWithTag("HUDCamera").GetComponent<Camera>();
			m_scrollPivot = transform.Find("ScrollPivot").gameObject;
			SetCenterEpisode(null);
			for (int episodeIndex = 0; episodeIndex < m_episodes.Count; episodeIndex++)
			{
				m_episodes[episodeIndex] = Instantiate<GameObject>(m_episodes[episodeIndex]);
				m_episodes[episodeIndex].transform.parent = m_scrollPivot.transform;
				CompactEpisodeTarget episodeTarget = m_episodes[episodeIndex].GetComponent<CompactEpisodeTarget>();
				if (episodeTarget != null)
				{
					episodeTarget.episodeSelector = this;
				}
			}
			for (int toggledIndex = 0; toggledIndex < m_episodesToggled.Count; toggledIndex++)
			{
				m_episodesToggled[toggledIndex] = Instantiate<GameObject>(m_episodesToggled[toggledIndex]);
				m_episodesToggled[toggledIndex].transform.parent = m_scrollPivot.transform;
				m_episodesToggled[toggledIndex].SetActive(false);
				CompactEpisodeTarget toggledTarget = m_episodesToggled[toggledIndex].GetComponent<CompactEpisodeTarget>();
				if (toggledTarget != null)
				{
					toggledTarget.episodeSelector = this;
				}
			}
			if (m_preButtons != null && m_preButtons.Count > 0)
			{
				for (int preButtonIndex = 0; preButtonIndex < m_preButtons.Count; preButtonIndex++)
				{
					m_preButtons[preButtonIndex] = Instantiate<GameObject>(m_preButtons[preButtonIndex]);
					m_preButtons[preButtonIndex].transform.parent = m_scrollPivot.transform;
					CompactEpisodeTarget preButtonTarget = m_preButtons[preButtonIndex].GetComponent<CompactEpisodeTarget>();
					if (preButtonTarget != null)
					{
						preButtonTarget.episodeSelector = this;
					}
				}
			}
			m_screenWidth = Screen.width;
			m_screenHeight = Screen.height;
			isInitialized = true;
			Layout();
		}

		private void Start()
		{
			if (GameProgress.GetBool("show_content_limit_popup", false, GameProgress.Location.Local, null))
			{
				GameProgress.DeleteKey("show_content_limit_popup", GameProgress.Location.Local);
				LevelInfo.DisplayContentLimitNotification();
			}
			Transform toggleTransform = base.transform.Find("RightButtons/SandboxToggle/SandBox_Toggle(Clone)");
			if (toggleTransform != null)
			{
				m_buttonToggleAnimation = toggleTransform.GetComponent<AnimationPlayback>();
			}
			if (m_buttonToggleAnimation != null)
			{
				PlaybackState toggleState = m_buttonToggleAnimation["Sandbox_Toggle"];
				if (toggleState == null)
				{
					Debug.LogError("CompactEpisodeSelector has no Sandbox_Toggle state.", this);
				}
				else
				{
					toggleState.Enabled = true;
					toggleState.Weight = 1f;
					toggleState.Speed = 0f;
					toggleState.NormalizedTime = ((!m_isRotated) ? 0.5f : 1f);
					m_buttonToggleAnimation.Sample();
					m_buttonToggleAnimation.Stop();
				}
			}
			else
			{
				Debug.LogError("CompactEpisodeSelector has no Sandbox_Toggle playback.", this);
			}
		}

		private void OnEnable()
		{
			KeyListener.keyReleased += HandleKeyListenerkeyReleased;
			KeyListener.mouseScroll += HandleKeyListenerMouseScroll;
		}

		private void OnDisable()
		{
			KeyListener.keyReleased -= HandleKeyListenerkeyReleased;
			KeyListener.mouseScroll -= HandleKeyListenerMouseScroll;
		}

		private void Update()
		{
			if (m_screenWidth != Screen.width || m_screenHeight != Screen.height)
			{
				m_screenWidth = Screen.width;
				m_screenHeight = Screen.height;
				// Layout() recentres on the saved episode; keep the one on screen instead.
				GameObject previousCenterEpisode = m_centerEpisode;
				Layout();
				if (previousCenterEpisode != null && previousCenterEpisode.activeInHierarchy)
				{
					m_centerEpisode = previousCenterEpisode;
					Vector3 pivotPosition = m_scrollPivot.transform.localPosition;
					pivotPosition.x -= previousCenterEpisode.transform.position.x;
					m_scrollPivot.transform.localPosition = pivotPosition;
					xVelocity = 0f;
					m_deltaX = 0f;
				}
			}
			GuiManager.Pointer pointer = GuiManager.GetPointer();
			if (pointer.down)
			{
				m_initialInputPos = pointer.position;
				m_lastInputPos = pointer.position;
				m_interacting = true;
				RaycastHit hit;
				if (GamePhysics.Raycast(m_hudCamera.ScreenPointToRay(pointer.position), out hit))
				{
					if (hit.collider.transform.name.Equals("SliderToggle"))
					{
						m_interacting = false;
					}
					Transform hitParent = hit.collider.transform.parent;
					CompactEpisodeTarget episodeTarget = hit.collider.transform.GetComponent<CompactEpisodeTarget>();
					if (episodeTarget || (hit.collider.transform.GetComponent<Button>() == null && hitParent && hitParent.GetComponent<CompactEpisodeTarget>()))
					{
						if (episodeTarget)
						{
							SetCenterEpisode(hit.collider.transform.gameObject);
						}
						else
						{
							SetCenterEpisode(hitParent.gameObject);
						}
						if (m_centerEpisode == CurrentEpisodes[0] && m_preButtons != null)
						{
							SetCenterEpisode(m_preButtons[0]);
						}
						else if (m_centerEpisode == CurrentEpisodes[EpisodeCount - 1])
						{
							SetCenterEpisode(CurrentEpisodes[EpisodeCount - 2]);
						}
						if (m_isRotated)
						{
							for (int toggledIndex = 0; toggledIndex < m_episodesToggled.Count; toggledIndex++)
							{
								if (m_centerEpisode == m_episodesToggled[toggledIndex])
								{
									int episodeIndex = Mathf.Clamp(toggledIndex, 0, m_episodesToggled.Count - 1);
									UserSettings.SetInt(CompactEpisodeSelector.CurrentSandboxEpisodeKey, episodeIndex);
								}
							}
						}
					}
				}
			}
			bool dialogOpen = TextDialog.DialogOpen || DailyChallengeDialog.DialogOpen || LootWheelPopup.DialogOpen;
			if (pointer.dragging && m_interacting && !dialogOpen && m_movableEpisodes)
			{
				Vector3 previousPointerWorld = m_hudCamera.ScreenToWorldPoint(m_lastInputPos);
				Vector3 pointerWorld = m_hudCamera.ScreenToWorldPoint(pointer.position);
				m_lastInputPos = pointer.position;
				m_deltaX = pointerWorld.x - previousPointerWorld.x;
				if (Mathf.Abs(m_deltaX) > 0f)
				{
					MoveEpisodes(m_deltaX, true);
				}
				Vector3 initialPointerWorld = m_hudCamera.ScreenToWorldPoint(m_initialInputPos);
				if (!m_focusIsReset && Mathf.Abs(pointerWorld.x - initialPointerWorld.x) > 0.1f)
				{
					m_focusIsReset = true;
				}
				if (m_focusIsReset)
				{
					Singleton<GuiManager>.Instance.ResetFocus();
				}
			}
			if (pointer.up && m_interacting)
			{
				m_focusIsReset = false;
				m_interacting = false;
				m_moveToCenter = true;
			}
			if (!m_interacting && m_movableEpisodes && m_momentumSlide > 0 && m_centerEpisode && Time.unscaledTime >= m_scrollActiveUntil)
			{
				float centerX = m_centerEpisode.transform.position.x;
				if (Mathf.Abs(m_deltaX) > 0.1f)
				{
					MoveEpisodes(m_deltaX, true);
					m_deltaX -= m_deltaX / (float)m_momentumSlide;
				}
				else if (m_centerEpisode != null && m_moveToCenter)
				{
					float step = Mathf.SmoothDamp(centerX, 0f, ref xVelocity, 0.2f);
					MoveEpisodes(step - centerX, false);
				}
			}
			ScaleEpisodes();
		}

		private void SetCenterEpisode(GameObject target)
		{
			if (m_preButtons != null && m_preButtons.Count > 0 && target == m_preButtons[0])
			{
				m_centerEpisode = ((!m_isRotated) ? m_preButtons[0] : m_episodesToggled[0]);
			}
			else
			{
				m_centerEpisode = target;
			}
		}

		public void MoveToTarget(Transform newTarget)
		{
			SetCenterEpisode(newTarget.gameObject);
			m_moveToCenter = true;
			m_interacting = false;
		}

		public void MoveToTargetIndex(int index, bool isSandbox = false)
		{
			if (isSandbox)
			{
				index = Mathf.Clamp(index, 0, m_episodesToggled.Count - 1);
				UserSettings.SetInt(CompactEpisodeSelector.CurrentSandboxEpisodeKey, index);
				if (index == 0 && m_preButtons != null)
				{
					SetCenterEpisode(m_preButtons[0]);
				}
				else
				{
					SetCenterEpisode(m_episodesToggled[index]);
				}
			}
			else
			{
				index = Mathf.Clamp(index, 0, m_episodes.Count - 1);
				UserSettings.SetString(CompactEpisodeSelector.CurrentEpisodeKey, m_episodes[index].name);
				if (index == 0 && m_preButtons != null)
				{
					SetCenterEpisode(m_preButtons[0]);
				}
				else
				{
					SetCenterEpisode(m_episodes[index]);
				}
			}
			m_moveToCenter = true;
			m_interacting = false;
		}

		private void MoveEpisodes(float delta, bool checkCenter = true)
		{
			float preButtonLimit = (m_preButtons == null || m_preButtons.Count <= 1) ? 0f : 2f;
			if (m_scrollPivot.transform.localPosition.x > preButtonLimit + m_limitMargin && delta > 0f)
			{
				if (m_preButtons != null && m_preButtons.Count > 1)
				{
					SetCenterEpisode(m_preButtons[0]);
				}
				else
				{
					SetCenterEpisode(CurrentEpisodes[0]);
				}
				m_deltaX = 0f;
			}
			else if (m_scrollPivot.transform.localPosition.x < -ScrollPivotWidth - m_limitMargin && delta < 0f)
			{
				SetCenterEpisode(CurrentEpisodes[EpisodeCount - 2]);
				m_deltaX = 0f;
			}
			else
			{
				m_scrollPivot.transform.localPosition = new Vector3(m_scrollPivot.transform.localPosition.x + delta, m_scrollPivot.transform.localPosition.y, m_scrollPivot.transform.localPosition.z);
			}
			if (checkCenter)
			{
				for (int episodeIndex = 0; episodeIndex < EpisodeCount; episodeIndex++)
				{
					float distanceToCenter = Mathf.Abs(CurrentEpisodes[episodeIndex].transform.position.x);
					if (m_centerEpisode == null || distanceToCenter < Mathf.Abs(m_centerEpisode.transform.position.x))
					{
						int centerIndex = Mathf.Clamp(episodeIndex, 0, EpisodeCount - 2);
						if (centerIndex == 0 && m_preButtons != null)
						{
							SetCenterEpisode(m_preButtons[0]);
						}
						else
						{
							SetCenterEpisode(CurrentEpisodes[centerIndex]);
						}
					}
				}
			}
		}

		private void ScaleEpisodes()
		{
			for (int episodeIndex = 0; episodeIndex < m_episodes.Count; episodeIndex++)
			{
				GameObject episode = m_episodes[episodeIndex];
				float curveTime = 1f / (xMax - xMin) * (Mathf.Abs(episode.transform.position.x) - xMin);
				float scale = Mathf.Clamp01(scalingCurve.Evaluate(curveTime));
				if (float.IsNaN(scale))
				{
					scale = 0f;
				}
				episode.GetComponent<Collider>().enabled = (scale >= 0.98f);
				episode.transform.localScale = new Vector3(scale, scale, 1f);
			}
			for (int toggledIndex = 0; toggledIndex < m_episodesToggled.Count; toggledIndex++)
			{
				GameObject toggledEpisode = m_episodesToggled[toggledIndex];
				float curveTime = 1f / (xMax - xMin) * (Mathf.Abs(toggledEpisode.transform.position.x) - xMin);
				float scale = Mathf.Clamp01(scalingCurve.Evaluate(curveTime));
				if (float.IsNaN(scale))
				{
					scale = 0f;
				}
				toggledEpisode.GetComponent<Collider>().enabled = (scale >= 0.98f);
				toggledEpisode.transform.localScale = new Vector3(scale, scale, 1f);
			}
			if (m_preButtons != null && m_preButtons.Count > 0)
			{
				for (int preButtonIndex = 0; preButtonIndex < m_preButtons.Count; preButtonIndex++)
				{
					float curveTime = 1f / (xMax - xMin) * (Mathf.Abs(m_preButtons[preButtonIndex].transform.position.x) - xMin);
					float scale = Mathf.Clamp01(scalingCurve.Evaluate(curveTime));
					if (float.IsNaN(scale))
					{
						scale = 0f;
					}
					m_preButtons[preButtonIndex].transform.localScale = new Vector3(scale, scale, 1f);
				}
			}
		}

		[ContextMenu("Layout")]
		private void Layout()
		{
			float horizontalGap = HorizontalGap;
			Sprite episodeSprite = m_episodes[0].GetComponent<Sprite>();
			if (episodeSprite == null)
			{
				UnmanagedSprite unmanagedSprite = m_episodes[0].GetComponent<UnmanagedSprite>();
				if (unmanagedSprite != null)
				{
					m_episodeSize = unmanagedSprite.Size;
				}
			}
			else
			{
				m_episodeSize = m_episodes[0].GetComponent<Sprite>().Size;
			}
			for (int episodeIndex = 0; episodeIndex < m_episodes.Count; episodeIndex++)
			{
				m_episodes[episodeIndex].transform.localPosition = Vector3.right * m_episodeSize.x / 2f + Vector3.right * horizontalGap * (float)episodeIndex;
			}
			for (int toggledIndex = 0; toggledIndex < m_episodesToggled.Count; toggledIndex++)
			{
				m_episodesToggled[toggledIndex].transform.localPosition = Vector3.right * m_episodeSize.x / 2f + Vector3.right * horizontalGap * (float)toggledIndex;
			}
			if (m_preButtons != null && m_preButtons.Count > 0)
			{
				for (int preButtonIndex = 0; preButtonIndex < m_preButtons.Count; preButtonIndex++)
				{
					m_preButtons[preButtonIndex].transform.localPosition = Vector3.left * m_preButtonsOffsets[preButtonIndex] * (float)(preButtonIndex + 1);
				}
			}
			bool toggled = UserSettings.GetBool(CompactEpisodeSelector.IsEpisodeToggledKey, false);
			if (toggled)
			{
				int sandboxEpisodeIndex = UserSettings.GetInt(CompactEpisodeSelector.CurrentSandboxEpisodeKey, 1);
				if (Mathf.Clamp(sandboxEpisodeIndex, 0, m_episodesToggled.Count - 1) == 0 && m_preButtons != null)
				{
					SetCenterEpisode(m_preButtons[0]);
				}
				else
				{
					SetCenterEpisode(m_episodesToggled[Mathf.Clamp(sandboxEpisodeIndex, 0, m_episodesToggled.Count - 1)]);
				}
			}
			else if (m_preButtons != null && m_preButtons.Count > 1)
			{
				SetCenterEpisode(m_preButtons[0]);
			}
			else
			{
				SetCenterEpisode(m_episodes[0]);
			}
			if (m_centerEpisode != null)
			{
				int centerIndex = 0;
				if (toggled)
				{
					for (int toggledIndex = 0; toggledIndex < m_episodesToggled.Count; toggledIndex++)
					{
						if (m_episodesToggled[toggledIndex] == m_centerEpisode)
						{
							centerIndex = Mathf.Clamp(toggledIndex, 0, m_episodesToggled.Count - 1);
						}
					}
				}
				else
				{
					for (int episodeIndex = 0; episodeIndex < m_episodes.Count; episodeIndex++)
					{
						if (m_episodes[episodeIndex] == m_centerEpisode)
						{
							centerIndex = Mathf.Clamp(episodeIndex, 0, m_episodes.Count - 1);
						}
					}
				}
				m_scrollPivot.transform.localPosition = -Vector3.right * m_episodeSize.x / 2f - Vector3.right * horizontalGap * (float)centerIndex + Vector3.up * m_scrollPivot.transform.localPosition.y;
			}
			MoveEpisodes(0f, false);
			m_moveToCenter = true;
			if (toggled)
			{
				SetRotation(1f);
			}
		}

		private bool isInInteractiveArea(Vector2 touchPos)
		{
			return touchPos.y > (float)Screen.height * 0.1f && touchPos.y < (float)Screen.height * 0.8f;
		}

		public void GoToMainMenu()
		{
			SendExitEpisodeSelectionFlurryEvent();
			Singleton<GameManager>.Instance.LoadMainMenu(false);
		}

		private void HandleKeyListenerkeyReleased(KeyCode obj)
		{
			if (obj == KeyCode.Escape)
			{
				GoToMainMenu();
			}
		}

		private void HandleKeyListenerMouseScroll(Vector2 delta)
		{
			bool dialogOpen = TextDialog.DialogOpen || DailyChallengeDialog.DialogOpen || LootWheelPopup.DialogOpen;
			if (dialogOpen || m_interacting || m_isRotating || !m_movableEpisodes || EpisodeCount < 2)
			{
				return;
			}
			if (TrackpadInput.IsPreciseScroll)
			{
				// Trackpad: move with the fingers like a drag, snap once scrolling stops.
				float scrollAxis = (Mathf.Abs(delta.x) <= Mathf.Abs(delta.y)) ? delta.y : delta.x;
				float worldDelta = TrackpadInput.LinesToPixels(scrollAxis) * 2f * m_hudCamera.orthographicSize / (float)Screen.height;
				m_deltaX = 0f;
				MoveEpisodes(worldDelta, true);
				m_moveToCenter = true;
				m_scrollActiveUntil = Time.unscaledTime + 0.12f;
				return;
			}
			int pageStep = m_scrollPager.Feed(delta);
			if (pageStep != 0)
			{
				StepCenterEpisode(pageStep);
			}
		}

		private void StepCenterEpisode(int step)
		{
			bool hasPreButtons = m_preButtons != null && m_preButtons.Count > 0;
			int currentIndex = 0;
			if (!hasPreButtons || m_centerEpisode != m_preButtons[0])
			{
				currentIndex = Mathf.Max(0, CurrentEpisodes.IndexOf(m_centerEpisode));
			}
			int targetIndex = Mathf.Clamp(currentIndex + step, 0, EpisodeCount - 2);
			if (targetIndex == 0 && hasPreButtons)
			{
				SetCenterEpisode(m_preButtons[0]);
			}
			else
			{
				SetCenterEpisode(CurrentEpisodes[targetIndex]);
			}
			m_deltaX = 0f;
			m_moveToCenter = true;
		}

		public void PrepareRotation()
		{
			if (m_isRotating)
			{
				return;
			}
		}

		public void ReleaseRotation(bool toggleRotation)
		{
			if (m_isRotating)
			{
				return;
			}
			StartCoroutine(RotateSequence(toggleRotation));
		}

		public void SetRotation(float rotation)
		{
			if (!isInitialized)
			{
				return;
			}
			m_currentRotation = rotation;
			bool wasRotated = m_isRotated;
			m_isRotated = (m_currentRotation >= 0f);
			if (wasRotated != m_isRotated)
			{
				OnRotated(m_isRotated);
				UserSettings.SetBool(CompactEpisodeSelector.IsEpisodeToggledKey, m_isRotated);
			}
			float blend = (!m_isRotated) ? (m_currentRotation + 1f) : (1f - m_currentRotation);
			Vector3 hiddenAngles = (!m_isRotated) ? Vector3.zero : (Vector3.up * 90f);
			Vector3 shownAngles = (!m_isRotated) ? (Vector3.up * 90f) : Vector3.zero;
			for (int episodeIndex = 0; episodeIndex < m_episodes.Count; episodeIndex++)
			{
				m_episodes[episodeIndex].transform.localEulerAngles = Vector3.Lerp(hiddenAngles, shownAngles, blend);
				if (m_episodes[episodeIndex].activeInHierarchy && m_isRotated)
				{
					m_episodes[episodeIndex].SetActive(false);
				}
				else if (!m_episodes[episodeIndex].activeInHierarchy && !m_isRotated)
				{
					m_episodes[episodeIndex].SetActive(true);
				}
			}
			for (int toggledIndex = 0; toggledIndex < m_episodesToggled.Count; toggledIndex++)
			{
				m_episodesToggled[toggledIndex].transform.localEulerAngles = Vector3.Lerp(shownAngles, hiddenAngles, blend);
				if (!m_episodesToggled[toggledIndex].activeInHierarchy && m_isRotated)
				{
					m_episodesToggled[toggledIndex].SetActive(true);
				}
				else if (m_episodesToggled[toggledIndex].activeInHierarchy && !m_isRotated)
				{
					m_episodesToggled[toggledIndex].SetActive(false);
				}
			}
		}

		private IEnumerator RotateSequence(bool toggleRotation)
		{
			if (m_isRotating)
			{
				yield break;
			}
			m_isRotating = true;
			float targetRotation = (!m_isRotated) ? -1f : 1f;
			float rotation = m_currentRotation;
			if (toggleRotation)
			{
				targetRotation *= -1f;
			}
			float fromTime = (!m_isRotated) ? 0.5f : 0f;
			float toTime = (!m_isRotated) ? 1f : 0.5f;
			PlaybackState toggleState = null;
			if (m_buttonToggleAnimation != null)
			{
				toggleState = m_buttonToggleAnimation["Sandbox_Toggle"];
				if (toggleState != null)
				{
					toggleState.Enabled = true;
					toggleState.Weight = 1f;
					toggleState.Speed = 0f;
					toggleState.Time = 0f;
				}
			}
			float blend = 0f;
			while (blend < 1f)
			{
				if (m_buttonToggleAnimation != null && toggleState != null)
				{
					toggleState.Time = Mathf.Lerp(fromTime, toTime, blend);
					m_buttonToggleAnimation.Sample();
				}
				rotation = Mathf.Lerp(rotation, targetRotation, blend);
				SetRotation(rotation);
				blend += Time.deltaTime * 5f;
				yield return null;
			}
			if (m_buttonToggleAnimation != null && toggleState != null)
			{
				toggleState.NormalizedTime = toTime;
				m_buttonToggleAnimation.Sample();
				m_buttonToggleAnimation.Stop();
			}
			SetRotation(targetRotation);
			m_isRotating = false;
			yield break;
		}

		private void OnRotated(bool rotated)
		{
			int centerIndex = -1;
			for (int episodeIndex = 0; episodeIndex < m_episodes.Count; episodeIndex++)
			{
				if (m_centerEpisode == m_episodes[episodeIndex])
				{
					centerIndex = episodeIndex;
				}
			}
			if (centerIndex < 0)
			{
				for (int toggledIndex = 0; toggledIndex < m_episodesToggled.Count; toggledIndex++)
				{
					if (m_centerEpisode == m_episodesToggled[toggledIndex])
					{
						centerIndex = toggledIndex;
					}
				}
			}
			int clampedIndex = Mathf.Clamp(centerIndex, 0, EpisodeCount - 2);
			if (clampedIndex == 0 && m_preButtons != null)
			{
				SetCenterEpisode(m_preButtons[0]);
			}
			else
			{
				SetCenterEpisode(CurrentEpisodes[clampedIndex]);
			}
		}

		public void SendExitEpisodeSelectionFlurryEvent()
		{
		}

		private void OnDrawGizmos()
		{
			if (m_centerEpisode != null)
			{
				Gizmos.color = Color.blue;
				Gizmos.DrawSphere(m_centerEpisode.transform.position, 0.5f);
				Gizmos.color = Color.yellow;
				Gizmos.DrawSphere(transform.position, 0.5f);
			}
			Gizmos.color = Color.green;
			Gizmos.DrawSphere(new Vector3(m_leftLimit, 0f), 0.5f);
			Gizmos.DrawSphere(new Vector3(m_rightLimit, 0f), 0.5f);
		}

		[SerializeField]
		private GameData gameData;

		[SerializeField]
		private List<GameObject> m_preButtons = new List<GameObject>();

		[SerializeField]
		private List<GameObject> m_episodes = new List<GameObject>();

		[SerializeField]
		private List<GameObject> m_episodesToggled = new List<GameObject>();

		[SerializeField]
		private float Gap;

		[SerializeField]
		private float MinGap = 6f;

		[SerializeField]
		private float MaxGap = 6f;

		[SerializeField]
		private float EdgeMargin = 0.65f;

		[SerializeField]
		private float m_scrollButtonMargin = 0.5f;

		[SerializeField]
		private int m_momentumSlide = 10;

		[SerializeField]
		private float m_limitMargin = 3f;

		[SerializeField]
		private AnimationCurve scalingCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

		[SerializeField]
		private float[] m_preButtonsOffsets;

		private int m_episodesPerPage;

		private int m_screenWidth;

		private int m_screenHeight;

		private Camera m_hudCamera;

		private bool m_interacting;

		private Vector2 m_initialInputPos;

		private Vector2 m_lastInputPos;

		private float m_leftLimit;

		private float m_rightLimit;

		private GameObject m_scrollPivot;

		private float m_scrollPivotWidth;

		private Vector2 m_episodeSize;

		private float m_deltaX;

		private bool m_moveToCenter;

		private bool m_movableEpisodes = true;

		[SerializeField]
		private GameObject m_centerEpisode;

		private bool m_focusIsReset;

		public static string CurrentEpisodeKey = "CurrentEpisode";

		public static string CurrentSandboxEpisodeKey = "CurrentSandboxEpisodeIndex";

		public static string IsEpisodeToggledKey = "IsEpisodeRotatorToggled";

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			CompactEpisodeSelector.instance = null;
		}

		private static CompactEpisodeSelector instance;

		private bool m_isRotated;

		private bool m_isRotating;

		private float m_currentRotation = -1f;

		private bool isInitialized;

		private AnimationPlayback m_buttonToggleAnimation;

		private float xVelocity;

		private float xMin;

		private float xMax = 60f;

		private readonly ScrollPager m_scrollPager = new ScrollPager();

		private float m_scrollActiveUntil;
	}
}
